namespace Chinese_Name.lineage;

using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using HarmonyLib;

/// <summary>
/// 帝制年度判定与正统之战（宪法 §5.8）：每年量一次全图陆地与智慧人口，判谁够格；
/// 无帝则第一个达标国称帝，有帝则达标国打一场正统之战。帝号只改称呼后缀，
/// 不动国号、朝代、法统与继承（5.8.1）。
///
/// 这里只改账本事实（CountryRecord / ClanRecord），不直接授特质——身份特质统一由
/// TraitLifecycle 年度对账按账本重算，帝号与特质因此不会两处各算一套。
/// </summary>
internal static class ImperialSystem
{
    internal const string ForeignWarExtinction = "foreign_war_extinction";

    private sealed class PendingWar
    {
        public long emperorId;
        public long challengerId;
        public int outcome;
    }

    private static readonly Dictionary<long, PendingWar> _pending = new Dictionary<long, PendingWar>();
    private static MethodInfo _startWar;
    private sealed class NewWarContext
    {
        internal long emperorId, challengerId;
        internal War namedWar;
        internal OrthodoxWarNameContext naming;
    }
    [ThreadStatic] private static NewWarContext _newWar;

    /// <summary>换图/读档时清掉未结算的正统之战：war id 跨存档没有意义（同 id 可能是另一场仗）。</summary>
    internal static void ResetWorldState()
    {
        _pending.Clear();
        _newWar = null;
        ImperialCeremonyEvents.NotifyWorldReset();
    }

    /// <summary>每年一次：清理失效帝号/战事，更新失鼎，判称帝或开战。</summary>
    internal static (int land, int population)? Annual()
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return null;
        if (World.world == null || World.world.kingdoms == null) return null;

        int year = Date.getCurrentYear();
        List<Kingdom> kingdoms = World.world.kingdoms.list;
        Kingdom emperor = null;
        CountryRecord emperor_record = null;
        bool visualDirty = false;
        var liveCountries = new HashSet<long>();

        for (int i = 0; i < kingdoms.Count; i++)
        {
            Kingdom kingdom = kingdoms[i];
            if (kingdom == null || kingdom.data == null || kingdom.isRekt()) continue;
            liveCountries.Add(kingdom.getID());
            CountryRecord record;
            if (!LineageLedger.TryGetCountry(kingdom.getID(), out record) || record == null) continue;

            // 战事在存档/读档或外部结束时会留下悬空标记，这里按「是否仍在交战」清掉。
            if (record.imperialWarId >= 0L && !WaitingForAccession(record) && !WarRunning(kingdom, record))
            { ClearWar(record); visualDirty = true; }

            if (record.regime != ImperialClaimCore.RegimeEmpire) continue;
            if (emperor != null)
            {
                // 只许一帝（5.8.2）：历史脏数据里多出来的帝号一律降回王。
                Dethrone(record, year);
                visualDirty = true;
                continue;
            }
            emperor = kingdom;
            emperor_record = record;
        }

        // 帝之国可能整国消失（不在 kingdoms.list 里），按档案把残余帝号清干净；
        // 已亡之国的战事标记也一并清掉，否则档案会永远挂着一条打不完的仗。
        IReadOnlyList<CountryRecord> countries = LineageLedger.Countries();
        for (int i = 0; i < countries.Count; i++)
        {
            CountryRecord record = countries[i];
            if (record == null) continue;
            if (emperor_record != null && ReferenceEquals(record, emperor_record)) continue;
            if (liveCountries.Contains(record.kingdomId)) continue;
            if (record.regime == ImperialClaimCore.RegimeEmpire)
            { Dethrone(record, year); visualDirty = true; }
            else if (record.imperialWarId >= 0L)
            { ClearWar(record); visualDirty = true; }
        }
        if (visualDirty) ImperialCeremonyEvents.NotifyMapVisualDirty();

        // 帝号随国：在册空位仍保号，不另立第二帝；失鼎与开战等现任事务等正式补位。
        if (emperor != null && (!emperor.hasKing() || emperor.king == null
            || emperor.king.isRekt() || !emperor.king.isAlive() || PatriarchalSystem.IsProvisional(emperor)))
            return null;

        int world_land = LineageLedger.WorldLand();
        int world_pop = LineageLedger.WorldSapientPopulation();
        if (world_land <= 0 || world_pop <= 0) return (world_land, world_pop);

        if (emperor == null)
        {
            foreach (CountryRecord country in countries)
                if (country?.imperialLostYear == year)
                    foreach (CountryEvent item in LineageLedger.CountryEvents(country.kingdomId))
                        if (item.year == year && item.kind == CountryEventKind.ImperialDethroned
                            && item.oldName == ForeignWarExtinction) return (world_land, world_pop);
            for (int i = 0; i < kingdoms.Count; i++)
            {
                Kingdom kingdom = kingdoms[i];
                CountryRecord record;
                if (!Eligible(kingdom, year, world_land, world_pop, out record)) continue;
                Claim(kingdom, record, year);
                break;
            }
            return (world_land, world_pop);
        }

        UpdateMandate(emperor, emperor_record, world_land, year);

        // 已有战事时不再开第二场：一场正统之战打完再重判（5.8.6）。
        if (emperor_record.imperialWarId >= 0L) return (world_land, world_pop);

        for (int i = 0; i < kingdoms.Count; i++)
        {
            Kingdom kingdom = kingdoms[i];
            if (kingdom == null || ReferenceEquals(kingdom, emperor)) continue;
            CountryRecord record;
            if (!Eligible(kingdom, year, world_land, world_pop, out record)) continue;
            StartOrthodoxWar(emperor, emperor_record, kingdom, record);
            break;
        }
        return (world_land, world_pop);
    }

    /// <summary>是否够格称帝：读账本与当年实测，不写任何状态。</summary>
    private static bool Eligible(Kingdom pKingdom, int pYear, int pWorldLand, int pWorldPop,
        out CountryRecord pRecord)
    {
        pRecord = null;
        if (pKingdom == null || pKingdom.data == null || pKingdom.isRekt()) return false;
        if (!pKingdom.hasKing() || pKingdom.king == null || pKingdom.king.data == null) return false;
        if (pKingdom.king.isRekt() || !pKingdom.king.isAlive() || !pKingdom.king.isAdult() ||
            !PoliticalEligibility.CanHoldOffice(pKingdom.king)) return false;
        if (PatriarchalSystem.IsProvisional(pKingdom)) return false;
        if (!LineageLedger.TryGetCountry(pKingdom.getID(), out pRecord) || pRecord == null) return false;
        if (pRecord.regime == ImperialClaimCore.RegimeEmpire) return false;
        if (pRecord.imperialWarId >= 0L) return false;

        // 上面已经挡掉摄理（继承未结）与无君/幼主，故成年与继承已结可以直接传 true。
        int block;
        return ImperialClaimCore.Qualifies(pYear,
            LineageLedger.RealmLand(pKingdom), pWorldLand,
            LineageLedger.RealmPopulation(pKingdom), pWorldPop,
            true, true, pRecord.imperialCooldownUntil >= pYear, out block);
    }

    /// <summary>失鼎滞回：只改旗标与年份，不动帝号（5.8.9）。</summary>
    private static void UpdateMandate(Kingdom pEmperor, CountryRecord pRecord, int pWorldLand, int pYear)
    {
        if (pRecord == null || pWorldLand <= 0) return;
        int land = LineageLedger.RealmLand(pEmperor);
        float ratio = (float)land / pWorldLand;
        bool lost = ImperialClaimCore.NextLostMandate(pRecord.lostMandate, ratio);
        if (lost == pRecord.lostMandate) return;

        pRecord.lostMandate = lost;
        if (lost) pRecord.imperialLostYear = pYear;
        RecordFact(pEmperor, pRecord, lost ? CountryEventKind.ImperialLostMandate
            : CountryEventKind.ImperialRestoredMandate, pYear);
        Publish(pEmperor, lost ? ImperialCeremonyKind.LostMandate : ImperialCeremonyKind.RestoredMandate, pYear);
    }

    /// <summary>称帝：写账本事实，不碰称呼与特质（两者另有年度路径）。</summary>
    private static void Claim(Kingdom pKingdom, CountryRecord pRecord, int pYear, CountryRecord pFormerEmperor = null)
    {
        if (pRecord == null || pRecord.regime == ImperialClaimCore.RegimeEmpire) return;
        pRecord.regime = ImperialClaimCore.RegimeEmpire;
        try { DynastyPhaseSystem.OnImperialClaim(pKingdom, pRecord, pYear); }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_DynastyPhase] 称帝阶段初始化异常：" + e);
        }
        pRecord.imperialSinceYear = pYear;
        pRecord.imperialLostYear = -1;
        pRecord.lostMandate = false;
        pRecord.imperialCooldownUntil = -1;
        CountImperialReign(pKingdom);
        RecordFact(pKingdom, pRecord, CountryEventKind.ImperialClaimed, pYear, pFormerEmperor);
        Publish(pKingdom, ImperialCeremonyKind.Claimed, pYear, pFormerEmperor);
        UnityEngine.Debug.Log("[CN_Lineage] " + (pKingdom != null ? pKingdom.name : "?") + " 于 " + pYear + " 年称帝");
        try
        {
            // 5.8.5：称帝在国史与编年里各留一条（法理类，不占当年额度上限）。
            ChronicleEvents.Register(pKingdom, pYear, ReignEvent.LAW, "称帝，改王号为皇帝。");
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 称帝编年写入失败：" + e.Message);
        }
    }

    /// <summary>去帝号：降回王，保留失鼎年；不动国号与朝代（5.8.8）。</summary>
    private static void Dethrone(CountryRecord pRecord, int pYear)
    {
        if (pRecord == null) return;
        bool was_emperor = pRecord.regime == ImperialClaimCore.RegimeEmpire;
        pRecord.regime = ImperialClaimCore.RegimeKingdom;
        pRecord.lostMandate = false;
        if (was_emperor) pRecord.imperialLostYear = pYear;
        ClearWar(pRecord);
    }

    private static void ClearWar(CountryRecord pRecord)
    {
        pRecord.imperialWarId = -1L;
        pRecord.imperialWarWith = -1L;
        pRecord.imperialWarTargetCapitalId = -1L;
        pRecord.imperialWarOwnCapitalId = -1L;
        pRecord.orthodoxOutcomeAwaitingAccession = 0;
    }

    private static bool WaitingForAccession(CountryRecord country) =>
        country.orthodoxOutcomeAwaitingAccession != 0
        || country.imperialWarWith >= 0L
            && LineageLedger.TryGetCountry(country.imperialWarWith, out CountryRecord other)
            && other.imperialWarId == country.imperialWarId && other.orthodoxOutcomeAwaitingAccession != 0;

    private static bool ForeignWarVacancy(Kingdom kingdom) => kingdom?.data != null
        && (!kingdom.hasKing() || kingdom.king == null || !kingdom.king.isAlive() || PatriarchalSystem.IsProvisional(kingdom))
        && LineageLedger.ImperialVacancyFollowsForeignWar(kingdom);

    /// <summary>按「是否仍与原对手交战」判断战事是否还活着；对手已亡或已停战即视为结束。</summary>
    private static bool WarRunning(Kingdom pKingdom, CountryRecord pRecord)
    {
        if (pRecord.imperialWarWith < 0L) return false;
        Kingdom other = World.world.kingdoms.get(pRecord.imperialWarWith);
        if (other == null || other.data == null || other.isRekt()) return false;
        try
        {
            War war = World.world.wars.get(pRecord.imperialWarId);
            return war != null && !war.hasEnded() && !IsSettled(war)
                && war.isInWarWith(pKingdom, other);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>达标王国发起正统之战；同旗双方已交战时，在现有载体登记帝号目的（5.8.7、9.7.5）。</summary>
    private static void StartOrthodoxWar(Kingdom pEmperor, CountryRecord pEmperorRecord,
        Kingdom pChallenger, CountryRecord pChallengerRecord)
    {
        try
        {
            long emperorId = pEmperor.getID();
            long challengerId = pChallenger.getID();
            War war = World.world.wars.getWar(pChallenger, pEmperor);
            bool existingCarrier = war != null;
            if (existingCarrier)
            {
                if (!RestorationUnionSystem.HasWarPurpose(war, pChallenger, pEmperor) || IsOrthodoxWar(war))
                    return;
                MarkOrthodoxWar(war, emperorId, challengerId);
                war.data.set(DataS.orthodox_war_settled, false);
            }
            else
            {
                war = OpenOrthodoxWar(pEmperor, pChallenger, emperorId, challengerId);
            }
            if (war?.data == null) return;

            long warId = war.getID();
            pEmperorRecord.imperialWarId = warId;
            pEmperorRecord.imperialWarWith = challengerId;
            pChallengerRecord.imperialWarId = warId;
            pChallengerRecord.imperialWarWith = emperorId;
            pChallengerRecord.imperialWarTargetCapitalId = pEmperor.capital?.getID() ?? -1L;
            pChallengerRecord.imperialWarOwnCapitalId = pChallenger.capital?.getID() ?? -1L;

            if (existingCarrier) RestorationUnionSystem.AfterImperialPurposeAttached(war);

            int year = Date.getCurrentYear();
            RecordFact(pChallenger, pChallengerRecord, CountryEventKind.ImperialWarStarted, year, pEmperorRecord);
            Publish(pChallenger, ImperialCeremonyKind.OrthodoxWarStarted, year, pEmperorRecord);

            string action = existingCarrier ? "在同旗战中争夺" + pEmperor.name + "的帝号"
                : "向 " + pEmperor.name + " 发起正统之战";
            UnityEngine.Debug.Log("[CN_Lineage] " + pChallenger.name + " 于 " + year + " 年" + action);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 正统之战开战失败：" + e.Message);
        }
    }

    private static War OpenOrthodoxWar(Kingdom emperor, Kingdom challenger, long emperorId, long challengerId)
    {
        _startWar ??= AccessTools.Method(typeof(DiplomacyManager), "startWar",
            new[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset), typeof(bool) });
        if (_startWar == null)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 正统之战开战失败：找不到 DiplomacyManager.startWar。");
            return null;
        }

        var context = new NewWarContext
        {
            emperorId = emperorId,
            challengerId = challengerId,
            naming = new OrthodoxWarNameContext(RealmName.FromName(challenger.name),
                RealmName.FromName(emperor.name),
                NeoModLoader.General.LM.Get("天干地支-" + Date.getCurrentYear() % 60))
        };
        NewWarContext previous = _newWar;
        _newWar = context;
        try
        {
            var war = _startWar.Invoke(World.world.diplomacy,
                new object[] { challenger, emperor, WarTypeLibrary.normal, true }) as War;
            if (war != null && !ReferenceEquals(context.namedWar, war))
                TryNameNewWar(war, challenger, emperor, WarTypeLibrary.normal);
            return war;
        }
        finally { _newWar = previous; }
    }

    /// <summary>只命名当前显式开战事务的 normal 战争，不能截获复国或其它普通战。</summary>
    internal static bool TryNameNewWar(War pWar, Kingdom pAttacker, Kingdom pDefender, WarTypeAsset pType)
    {
        NewWarContext context = _newWar;
        if (context == null || !LineageLedger.WorldReady || LineageLedger.ReadOnly
            || pType != WarTypeLibrary.normal || pWar?.data == null || pAttacker?.data == null
            || pDefender?.data == null || pAttacker.getID() != context.challengerId
            || pDefender.getID() != context.emperorId) return false;
        if (context.namedWar != null) return ReferenceEquals(context.namedWar, pWar);
        context.namedWar = pWar;
        if (!OrthodoxWarNaming.TryGenerate(context.naming, out string name)) name = "正统之战";
        pWar.data.name = name;
        MarkOrthodoxWar(pWar, context.emperorId, context.challengerId);
        pWar.data.set(DataS.orthodox_war_settled, false);
        return true;
    }

    internal static bool IsOrthodoxWar(War pWar)
    {
        if (pWar?.data == null) return false;
        pWar.data.get(DataS.orthodox_war, out bool marked, false);
        if (marked) return true;
        // 老档只有国家战标。首次用于运行事务时补 WarData，定鼎清国家标后仍可禁和谈。
        if (!LineageLedger.WorldReady || !FindWarPair(pWar, out CountryRecord emperor, out CountryRecord challenger))
            return false;
        if (!LineageLedger.ReadOnly) MarkOrthodoxWar(pWar, emperor.kingdomId, challenger.kingdomId);
        return true;
    }

    private static void MarkOrthodoxWar(War pWar, long pEmperorId, long pChallengerId)
    {
        pWar.data.set(DataS.orthodox_war, true);
        pWar.data.set(DataS.orthodox_war_emperor_id, pEmperorId);
        pWar.data.set(DataS.orthodox_war_challenger_id, pChallengerId);
    }

    private static bool IsSettled(War pWar)
    {
        pWar.data.get(DataS.orthodox_war_settled, out bool settled, false);
        return settled;
    }

    /// <summary>仅由真实攻占的城池易主边界调用；第三国、被毁旧都、和平划转均不定鼎。</summary>
    internal static void OnCityChangedKingdom(City pCity, Kingdom pNewKingdom)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || pCity?.data == null || pCity.isRekt()
            || pNewKingdom?.data == null || pCity.kingdom != pNewKingdom || pNewKingdom.isRekt()
            || !LineageLedger.TryGetCountry(pNewKingdom.getID(), out CountryRecord participant)
            || participant.imperialWarId < 0L) return;
        War war = World.world.wars.get(participant.imperialWarId);
        if (war?.data == null || war.hasEnded() || IsSettled(war)
            || !FindWarPair(war, out CountryRecord emperor, out CountryRecord challenger)) return;
        int outcome;
        if (pNewKingdom.getID() == challenger.kingdomId && pCity.getID() == challenger.imperialWarTargetCapitalId)
            outcome = ImperialClaimCore.WarChallenger;
        else if (pNewKingdom.getID() == emperor.kingdomId && pCity.getID() == challenger.imperialWarOwnCapitalId)
            outcome = ImperialClaimCore.WarEmperor;
        else return;
        SettleWar(war, new PendingWar { emperorId = emperor.kingdomId,
            challengerId = challenger.kingdomId, outcome = outcome });
    }

    /// <summary>endWar 之前取战场事实并定胜负；此时双方城池与首都归属都还没被收场逻辑改动。</summary>
    internal static void BeforeWarEnds(War pWar)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || pWar?.data == null || IsSettled(pWar)) return;

        CountryRecord emperor_record;
        CountryRecord challenger_record;
        long war_id = pWar.getID();
        if (!FindWarPair(pWar, out emperor_record, out challenger_record)) return;
        MarkOrthodoxWar(pWar, emperor_record.kingdomId, challenger_record.kingdomId);

        Kingdom emperor = World.world.kingdoms.get(emperor_record.kingdomId);
        Kingdom challenger = World.world.kingdoms.get(challenger_record.kingdomId);

        bool emperor_alive = IsLivingCountry(emperor, emperor_record);
        bool challenger_alive = IsLivingCountry(challenger, challenger_record);
        bool emperor_holds = emperor_alive && HoldsCapital(challenger_record.imperialWarOwnCapitalId, emperor);
        bool challenger_holds = challenger_alive && HoldsCapital(challenger_record.imperialWarTargetCapitalId, challenger);
        int outcome = !challenger_alive ? ImperialClaimCore.WarEmperor
            : ImperialClaimCore.ResolveWar(challenger_holds, emperor_holds,
                challenger.countCities(), emperor_alive ? emperor.countCities() : 0);

        _pending[war_id] = new PendingWar
        {
            emperorId = emperor_record.kingdomId,
            challengerId = challenger_record.kingdomId,
            outcome = outcome
        };
    }

    /// <summary>endWar 之后按定好的胜负改帝号。战事未记录的（普通战争）直接跳过。</summary>
    internal static void AfterWarEnds(War pWar)
    {
        if (pWar == null) return;

        long war_id = pWar.getID();
        PendingWar pending;
        if (!_pending.TryGetValue(war_id, out pending)) return;
        _pending.Remove(war_id);
        SettleWar(pWar, pending);
    }

    /// <summary>破都与终战共用同一结算；先持久化一次门，订阅者重入不重复落史或播仪式。</summary>
    private static void SettleWar(War pWar, PendingWar pending)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || pWar?.data == null || IsSettled(pWar)) return;

        CountryRecord emperor_record;
        CountryRecord challenger_record;
        LineageLedger.TryGetCountry(pending.emperorId, out emperor_record);
        LineageLedger.TryGetCountry(pending.challengerId, out challenger_record);
        if (emperor_record == null || challenger_record == null) return;

        int year = Date.getCurrentYear();
        MarkOrthodoxWar(pWar, pending.emperorId, pending.challengerId);
        pWar.data.set(DataS.orthodox_war_settled, true);
        long warId = pWar.getID();
        _pending.Remove(warId);
        Kingdom emperor = World.world.kingdoms.get(pending.emperorId);
        if (emperor_record.regime == ImperialClaimCore.RegimeEmpire && IsLivingCountry(emperor, emperor_record)
            && emperor_record.imperialWarId == warId && ForeignWarVacancy(emperor))
        {
            emperor_record.orthodoxOutcomeAwaitingAccession = pending.outcome;
            LineageLedger.RequestChronicleFlush();
            return;
        }
        ResolveWarAward(emperor, emperor_record, challenger_record, warId, pending.outcome, year);
    }

    private static void ResolveWarAward(Kingdom emperor, CountryRecord emperor_record, CountryRecord challenger_record,
        long warId, int outcome, int year)
    {
        if (emperor_record.imperialWarId == warId) ClearWar(emperor_record);
        if (challenger_record.imperialWarId == warId) ClearWar(challenger_record);
        Kingdom challenger = World.world.kingdoms.get(challenger_record.kingdomId);

        if (!IsLivingCountry(emperor, emperor_record) || emperor_record.regime != ImperialClaimCore.RegimeEmpire)
        {
            // 帝之国已亡或在本次承统去号：帝位由年度虚悬入口重判。
            if (emperor_record.regime == ImperialClaimCore.RegimeEmpire) Dethrone(emperor_record, year);
            if (outcome == ImperialClaimCore.WarChallenger && IsLivingCountry(challenger, challenger_record))
            {
                RecordFact(challenger, challenger_record, CountryEventKind.ImperialWarWon, year, emperor_record, "vacant");
                Publish(challenger, ImperialCeremonyKind.OrthodoxWarChallengerWon, year, emperor_record);
            }
            return;
        }

        if (outcome == ImperialClaimCore.WarChallenger)
        {
            RecordFact(emperor, emperor_record, CountryEventKind.ImperialDethroned, year, challenger_record, "defeated");
            Dethrone(emperor_record, year);
            emperor_record.imperialCooldownUntil = year + LineageRules.IMPERIAL_RECLAIM_COOLDOWN;
            DynastyPhaseSystem.RefreshAfterDethrone(emperor);
            // 胜者当年仍须达标，否则同样空悬。
            bool claimed = QualifiesNow(challenger, year);
            if (IsLivingCountry(challenger, challenger_record))
            {
                RecordFact(challenger, challenger_record, CountryEventKind.ImperialWarWon, year,
                    emperor_record, claimed ? "usurped" : "vacant");
                Publish(challenger, ImperialCeremonyKind.OrthodoxWarChallengerWon, year, emperor_record);
            }
            if (claimed) Claim(challenger, challenger_record, year, emperor_record);
        }
        else
        {
            challenger_record.imperialCooldownUntil = year + LineageRules.IMPERIAL_RECLAIM_COOLDOWN;
            RecordFact(emperor, emperor_record, CountryEventKind.ImperialWarWon, year, challenger_record, "defended");
            Publish(emperor, ImperialCeremonyKind.OrthodoxWarEmperorDefended, year, challenger_record);
        }
    }

    internal static void OnSuccession(Kingdom kingdom, CountryRecord empire, int year, bool foreignExtinction)
    {
        long warId = empire.imperialWarId;
        long challengerId = empire.imperialWarWith;
        int outcome = empire.orthodoxOutcomeAwaitingAccession;
        if (foreignExtinction)
        {
            if (warId >= 0L)
            {
                War war = World.world.wars.get(warId);
                if (war?.data != null && !_pending.ContainsKey(warId))
                {
                    MarkOrthodoxWar(war, empire.kingdomId, challengerId);
                    war.data.set(DataS.orthodox_war_settled, true);
                }
                // endWar 前置已取证时，保留它的后置回调，由终战确认是否胜出。
            }
            Dethrone(empire, year);
            RecordFact(kingdom, empire, CountryEventKind.ImperialDethroned, year, null, ForeignWarExtinction);
            Publish(kingdom, ImperialCeremonyKind.EmpireEnded, year);
            DynastyPhaseSystem.RefreshAfterDethrone(kingdom);
        }
        if (warId < 0L || !LineageLedger.TryGetCountry(challengerId, out CountryRecord challenger)) return;
        if (outcome != 0)
            ResolveWarAward(kingdom, empire, challenger, warId, outcome, year);
        else if (foreignExtinction && challenger.imperialWarId == warId)
            ClearWar(challenger);
    }

    internal static void RecordEmpireEnded(Kingdom pKingdom)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || pKingdom == null || pKingdom.data == null) return;
        if (!LineageLedger.TryGetCountry(pKingdom.getID(), out CountryRecord record)
            || record.regime != ImperialClaimCore.RegimeEmpire) return;
        int year = Date.getCurrentYear();
        RecordFact(pKingdom, record, CountryEventKind.ImperialDethroned, year, null, "ended");
        Dethrone(record, year);
        Publish(pKingdom, ImperialCeremonyKind.EmpireEnded, year);
    }

    internal static bool DethroneByPartition(Kingdom pKingdom)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || pKingdom?.data == null ||
            !LineageLedger.TryGetCountry(pKingdom.getID(), out CountryRecord record) ||
            record.regime != ImperialClaimCore.RegimeEmpire) return false;
        int year = Date.getCurrentYear();
        RecordFact(pKingdom, record, CountryEventKind.ImperialDethroned, year, null, "partitioned");
        Dethrone(record, year);
        Publish(pKingdom, ImperialCeremonyKind.EmpireEnded, year);
        return true;
    }

    private static void RecordFact(Kingdom pKingdom, CountryRecord pRecord, string pKind, int pYear,
        CountryRecord pRelated = null, string pOutcome = "")
    {
        long claimantId = -1L, claimantReignId = -1L;
        if (pKind == CountryEventKind.ImperialClaimed && pKingdom?.king?.data != null)
        {
            claimantId = pKingdom.king.getID();
            if (LineageLedger.TryGetReigningRecord(pKingdom, out ReignRecord reign)) claimantReignId = reign.reignId;
        }
        LineageLedger.RecordCountryEvent(pRecord.kingdomId, pKind, pYear,
            pRelated != null ? pRelated.kingdomId : -1L, -1L, string.Empty, pOutcome,
            pKingdom != null ? pKingdom.name : pRecord.Name(), string.Empty,
            pRelated != null ? pRelated.Name() : string.Empty,
            pRecord.Current() != null ? pRecord.Current().index : -1, claimantId, claimantReignId);
    }

    private static void Publish(Kingdom pKingdom, ImperialCeremonyKind pKind, int pYear, CountryRecord pRelated = null)
    {
        ImperialCeremonyEvents.NotifyMapVisualDirty();
        var notice = new ImperialCeremonyNotice
        {
            kind = pKind, year = pYear,
            primaryKingdomId = pKingdom != null ? pKingdom.getID() : -1L,
            primaryKingdomName = pKingdom != null ? pKingdom.name : string.Empty,
            secondaryKingdomId = pRelated != null ? pRelated.kingdomId : -1L,
            secondaryKingdomName = pRelated != null ? pRelated.Name() : string.Empty,
            capitalCityId = pKingdom != null && pKingdom.capital != null ? pKingdom.capital.getID() : -1L
        };
        if (pKingdom != null && pKingdom.capital != null)
        {
            WorldTile tile = pKingdom.capital.getTile();
            if (tile != null)
            {
                notice.worldX = tile.x;
                notice.worldY = tile.y;
                notice.hasWorldPos = true;
            }
        }
        ImperialCeremonyEvents.PublishCeremony(notice);
    }

    private static bool FindWarPair(War pWar, out CountryRecord pEmperor, out CountryRecord pChallenger)
    {
        pEmperor = null;
        pChallenger = null;
        pWar.data.get(DataS.orthodox_war_emperor_id, out long emperorId, -1L);
        pWar.data.get(DataS.orthodox_war_challenger_id, out long challengerId, -1L);
        if (emperorId >= 0L && challengerId >= 0L)
            return LineageLedger.TryGetCountry(emperorId, out pEmperor)
                && LineageLedger.TryGetCountry(challengerId, out pChallenger);
        long pWarId = pWar.getID();
        IReadOnlyList<CountryRecord> countries = LineageLedger.Countries();
        for (int i = 0; i < countries.Count; i++)
        {
            CountryRecord record = countries[i];
            if (record == null || record.imperialWarId != pWarId) continue;
            // 开战旧都只记在挑战方；国除前置可能已清原帝战标并去帝号，不能再靠当前 regime 猜角色。
            if ((record.imperialWarOwnCapitalId >= 0L || record.imperialWarTargetCapitalId >= 0L)
                && LineageLedger.TryGetCountry(record.imperialWarWith, out CountryRecord other))
            { pChallenger = record; pEmperor = other; break; }
            if (record.regime == ImperialClaimCore.RegimeEmpire)
                pEmperor = record;
            else pChallenger = record;
        }
        return pEmperor != null && pChallenger != null;
    }

    private static bool HoldsCapital(long pCityId, Kingdom pKingdom)
    {
        if (pCityId < 0L || pKingdom == null || pKingdom.data == null || pKingdom.isRekt()) return false;
        City city = World.world.cities.get(pCityId);
        return city != null && !city.isRekt() && city.kingdom == pKingdom;
    }

    // 国家终结 prefix 先落账，原版稍后才移除对象；不能把这段窗口里的残存对象当活国。
    private static bool IsLivingCountry(Kingdom kingdom, CountryRecord record) => kingdom?.data != null
        && !kingdom.isRekt() && record != null && !record.HasEnded();

    /// <summary>战后胜者是否仍达标（用当年实测，不读战前缓存）。</summary>
    private static bool QualifiesNow(Kingdom pKingdom, int pYear)
    {
        if (pKingdom == null || pKingdom.data == null || pKingdom.isRekt()) return false;
        if (!pKingdom.hasKing() || pKingdom.king == null || pKingdom.king.data == null) return false;
        if (pKingdom.king.isRekt() || !pKingdom.king.isAlive() || !pKingdom.king.isAdult() ||
            !PoliticalEligibility.CanHoldOffice(pKingdom.king)) return false;

        CountryRecord record;
        if (!LineageLedger.TryGetCountry(pKingdom.getID(), out record) || record == null || record.HasEnded()) return false;

        int world_land = LineageLedger.WorldLand();
        int world_pop = LineageLedger.WorldSapientPopulation();
        int block;
        return ImperialClaimCore.Qualifies(pYear,
            LineageLedger.RealmLand(pKingdom), world_land,
            LineageLedger.RealmPopulation(pKingdom), world_pop,
            true, !PatriarchalSystem.IsProvisional(pKingdom),
            record.imperialCooldownUntil >= pYear, out block);
    }

    /// <summary>帝室门第的事实源：氏族累计出过几位称帝之君，只增不减（5.8.10）。</summary>
    private static void CountImperialReign(Kingdom pKingdom)
    {
        try
        {
            LineageLedger.RecordImperialRuler(pKingdom);
            if (pKingdom == null || !pKingdom.hasKing() || pKingdom.king == null || pKingdom.king.clan == null) return;
            ClanRecord record;
            if (LineageLedger.TryGetClan(pKingdom.king.clan.getID(), out record) && record != null)
                record.imperialReigns++;
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 帝室计数失败：" + e.Message);
        }
    }
}
