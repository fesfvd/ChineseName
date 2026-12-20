namespace Chinese_Name.lineage;

using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using HarmonyLib;

/// <summary>
/// 每年按各国实际国力评定争统，按列榜各国辖地评定失鼎。帝号只改称呼后缀，
/// 不动国号、朝代、法统与继承（5.8.1）。
///
/// 这里只改账本事实（CountryRecord / ClanRecord），不直接授特质——身份特质统一由
/// TraitLifecycle 年度对账按账本重算，帝号与特质因此不会两处各算一套。
/// </summary>
internal static class ImperialSystem
{
    internal const string ForeignWarExtinction = "foreign_war_extinction";
    internal const string DynastyChanged = "dynasty_changed";
    private const int IncumbentWar = 1, VacantWar = 2;
    internal static ImperialContestSnapshot AnnualRanking { get; private set; }
    private static (int land, int population) _worldTotals;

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
        internal int kind;
        internal long attackerCapital, defenderCapital;
        internal War namedWar;
        internal OrthodoxWarNameContext naming;
    }
    [ThreadStatic] private static NewWarContext _newWar;

    /// <summary>换图/读档时清掉未结算的正统之战：war id 跨存档没有意义（同 id 可能是另一场仗）。</summary>
    internal static void ResetWorldState()
    {
        _pending.Clear();
        _newWar = null;
        AnnualRanking = null;
        _worldTotals = default;
        ImperialCeremonyEvents.NotifyWorldReset();
    }

    internal static (int land, int population)? Annual()
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return null;
        if (World.world == null || World.world.kingdoms == null) return null;

        int year = Date.getCurrentYear();
        if (AnnualRanking?.Year == year) return _worldTotals;
        List<Kingdom> kingdoms = World.world.kingdoms.list;
        Kingdom emperor = null;
        CountryRecord emperor_record = null;
        bool visualDirty = false;
        var liveCountries = new HashSet<long>();
        if (World.world.wars != null)
            foreach (War war in World.world.wars)
                if (war?.data != null && !war.hasEnded()) IsOrthodoxWar(war);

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

        var facts = RealmPowerSnapshotService.Collect(ranking: true);
        _worldTotals = (facts.WorldLand, facts.WorldPopulation);
        AnnualRanking = BuildRanking(kingdoms, facts, emperor_record?.kingdomId ?? -1, year);
        string emperorBlock = emperor == null ? null : EligibilityBlock(emperor, emperor_record, year, false);
        if (emperor != null && emperorBlock == null && AnnualRanking.LandShare(emperor.getID()) is float share)
            UpdateMandate(emperor, emperor_record, share, year);
        AssessContest(AnnualRanking, emperor, emperor_record, emperorBlock, countries);
        return _worldTotals;
    }

    private static ImperialContestSnapshot BuildRanking(List<Kingdom> kingdoms, RealmPowerCollection facts,
        long emperorId, int year)
    {
        var countries = new List<(Kingdom kingdom, RealmPowerCollection.Totals totals)>();
        long land = 0, population = 0;
        decimal military = 0;
        foreach (Kingdom kingdom in kingdoms)
        {
            var country = facts.For(kingdom);
            if (country == null || !kingdom.hasCities()) continue;
            countries.Add((kingdom, country));
            land += country.Land;
            population += country.Population;
            military += country.Military;
        }
        bool known = facts.Known && facts.RankingComplete && land > 0 && population > 0;
        var entries = new List<ImperialContender>(countries.Count);
        foreach (var (kingdom, totals) in countries)
        {
            long id = kingdom.getID();
            var power = RealmPowerCore.Compute(new RealmPowerFacts(totals.Land, land, totals.Population,
                population, totals.Military, military, known));
            LineageLedger.TryGetCountry(id, out CountryRecord record);
            entries.Add(new ImperialContender { Id = id, Land = totals.Land, Power = power.CompositeMillionths, HasSoldiers = totals.HasSoldiers,
                Block = EligibilityBlock(kingdom, record, year, id != emperorId) });
        }
        return ImperialContenderCore.Rank(year, emperorId, entries, known, military > 0m);
    }

    private static void AssessContest(ImperialContestSnapshot ranking, Kingdom emperor, CountryRecord empire,
        string emperorBlock, IReadOnlyList<CountryRecord> countries)
    {
        int year = ranking.Year;
        if (World.world.wars == null) { ranking.Block = "power_unknown"; return; }
        foreach (War war in World.world.wars)
            if (war?.data != null && !war.hasEnded() && IsOrthodoxWar(war))
            { ranking.Block = "war_active"; return; }
        int lastEnd = LineageLedger.LastOrthodoxWarEndYear;
        if (lastEnd >= 0 && year - lastEnd <= LineageRules.IMPERIAL_REST_YEARS)
        { ranking.Block = "postwar_rest"; return; }
        foreach (CountryRecord country in countries)
        {
            if (country == null) continue;
            if (country.orthodoxOutcomeAwaitingAccession != 0) { ranking.Block = "succession"; return; }
            if (emperor == null && country.imperialLostYear == year)
                foreach (CountryEvent item in LineageLedger.CountryEvents(country.kingdomId))
                    if (item.year == year && item.kind == CountryEventKind.ImperialDethroned)
                    { ranking.Block = "next_year"; return; }
        }
        ranking.Block ??= emperorBlock;
        if (ranking.Block != null) return;
        if (emperor == null)
        {
            ImperialContender first = ranking.Baseline;
            if (first.Block != null) { ranking.Block = first.Block; return; }
            Kingdom attacker = World.world.kingdoms.get(first.Id);
            LineageLedger.TryGetCountry(first.Id, out CountryRecord attackerRecord);
            if (!ranking.ContestedVacancy) { Claim(attacker, attackerRecord, year); return; }
            ImperialContender second = ranking.Ranking[1];
            Kingdom defender = World.world.kingdoms.get(second.Id);
            LineageLedger.TryGetCountry(second.Id, out CountryRecord defenderRecord);
            ranking.Block = second.Block ?? ContestBlock(defender, defenderRecord, attacker, attackerRecord, VacantWar, first, out _);
            return;
        }
        foreach (ImperialContender entry in ranking.Ranking)
        {
            if (!entry.Candidate) continue;
            LineageLedger.TryGetCountry(entry.Id, out CountryRecord challenger);
            entry.Block = ContestBlock(emperor, empire, World.world.kingdoms.get(entry.Id), challenger, IncumbentWar, entry, out _);
        }
    }

    private static string EligibilityBlock(Kingdom kingdom, CountryRecord record, int year, bool cooldown)
    {
        if (cooldown && !ImperialClaimCore.YearReached(year)) return "too_early";
        if (!IsLivingCountry(kingdom, record) || !kingdom.hasCities() || CivilUprisingSystem.IsMilitarySide(kingdom))
            return "country_unavailable";
        if (!kingdom.hasKing() || kingdom.king?.data == null || kingdom.king.isRekt() ||
            !kingdom.king.isAlive() || !kingdom.king.isAdult() || !PoliticalEligibility.CanHoldOffice(kingdom.king))
            return "ruler";
        if (PatriarchalSystem.IsProvisional(kingdom)) return "succession";
        if (cooldown && record.imperialCooldownUntil >= year) return "cooldown";
        return null;
    }

    /// <summary>失鼎滞回：只改旗标与年份，不动帝号（5.8.9）。</summary>
    private static void UpdateMandate(Kingdom pEmperor, CountryRecord pRecord, float ratio, int pYear)
    {
        bool lost = ImperialClaimCore.NextLostMandate(pRecord.lostMandate, ratio);
        if (lost == pRecord.lostMandate) return;

        pRecord.lostMandate = lost;
        if (lost) pRecord.imperialLostYear = pYear;
        RecordFact(pEmperor, pRecord, lost ? CountryEventKind.ImperialLostMandate
            : CountryEventKind.ImperialRestoredMandate, pYear);
        Publish(pEmperor, lost ? ImperialCeremonyKind.LostMandate : ImperialCeremonyKind.RestoredMandate, pYear);
    }

    /// <summary>称帝：写账本事实，不碰称呼与特质（两者另有年度路径）。</summary>
    private static void Claim(Kingdom pKingdom, CountryRecord pRecord, int pYear)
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
        RecordFact(pKingdom, pRecord, CountryEventKind.ImperialClaimed, pYear);
        Publish(pKingdom, ImperialCeremonyKind.Claimed, pYear);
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

    private static string ContestBlock(Kingdom defender, CountryRecord defenderRecord,
        Kingdom attacker, CountryRecord attackerRecord, int kind, ImperialContender entry, out War war)
    {
        war = null;
        int year = Date.getCurrentYear();
        string block = EligibilityBlock(attacker, attackerRecord, year, true) ??
            EligibilityBlock(defender, defenderRecord, year, kind == VacantWar);
        if (block != null) return block;
        if (!attacker.hasCapital() || !defender.hasCapital()) return "capital_missing";
        war = World.world.wars.getWar(attacker, defender, false);
        if (war != null)
        {
            if (kind != IncumbentWar || !RestorationUnionSystem.HasWarPurpose(war, attacker, defender) ||
                IsOrthodoxWar(war)) return "conflicting_war";
        }
        else
        {
            if (WorldLawLibrary.world_law_diplomacy?.isEnabled() != true) return "diplomacy_disabled";
            if (Alliance.isSame(attacker.getAlliance(), defender.getAlliance())) return "same_alliance";
            if (!attacker.capital.reachableFrom(defender.capital)) return "unreachable";
            var relation = World.world.diplomacy.getRelation(attacker, defender);
            if (relation?.data == null) return "diplomacy_unavailable";
            if (Date.getYearsSince(relation.data.timestamp_last_war_ended) < SimGlobals.m.minimum_years_between_wars)
                return "truce";
            if (World.world.wars.hasWars(attacker) || World.world.wars.hasWars(defender)) return "conflicting_war";
            if (!entry.HasSoldiers) return "no_military";
        }
        return null;
    }

    internal static bool CanPursueContest(Actor actor, Kingdom target, bool vacant, out War carrier)
    {
        carrier = null;
        Kingdom origin = actor?.kingdom;
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || origin?.data == null || origin.king != actor ||
            target?.data == null || World.world?.wars == null || AnnualRanking == null || vacant != AnnualRanking.ContestedVacancy) return false;
        long targetId = ImperialContenderCore.Target(AnnualRanking, origin.getID(), Date.getCurrentYear());
        if (targetId < 0 || targetId != target.getID() || World.world.kingdoms.get(targetId) != target ||
            !LineageLedger.TryGetCountry(origin.getID(), out var author) || !LineageLedger.TryGetCountry(targetId, out var opponent) ||
            (opponent.regime == ImperialClaimCore.RegimeEmpire) == vacant) return false;
        return ContestBlock(target, opponent, origin, author, vacant ? VacantWar : IncumbentWar,
            AnnualRanking.Find(origin.getID()), out carrier) == null;
    }

    internal static bool TryDeclareContest(Actor actor, Kingdom target, bool vacant)
    {
        if (!CanPursueContest(actor, target, vacant, out War war)) return false;
        Kingdom attacker = actor.kingdom, defender = target;
        long attackerId = attacker.getID(), defenderId = defender.getID();
        LineageLedger.TryGetCountry(attackerId, out var attackerRecord);
        LineageLedger.TryGetCountry(defenderId, out var defenderRecord);
        long attackerCapital = attacker.capital.getID(), defenderCapital = defender.capital.getID();
        int kind = vacant ? VacantWar : IncumbentWar;
        int year = Date.getCurrentYear();
        bool existingCarrier = war != null;
        if (!existingCarrier) war = OpenOrthodoxWar(defender, attacker, kind, attackerCapital, defenderCapital);
        if (war?.data == null) return false;

        AnnualRanking.Block = "war_active";
        MarkOrthodoxWar(war, defenderId, attackerId, kind, attackerCapital, defenderCapital);
        war.data.set(DataS.orthodox_war_settled, false);
        long warId = war.getID();
        defenderRecord.imperialWarId = attackerRecord.imperialWarId = warId;
        defenderRecord.imperialWarWith = attackerId;
        attackerRecord.imperialWarWith = defenderId;
        attackerRecord.imperialWarTargetCapitalId = defenderCapital;
        attackerRecord.imperialWarOwnCapitalId = attackerCapital;
        try
        {
            if (existingCarrier) RestorationUnionSystem.AfterImperialPurposeAttached(war);
            RecordFact(attacker, attackerRecord, CountryEventKind.ImperialWarStarted, year, defenderRecord,
                kind == VacantWar ? "vacant_contest" : "");
            Publish(attacker, kind == VacantWar ? ImperialCeremonyKind.VacantWarStarted :
                ImperialCeremonyKind.OrthodoxWarStarted, year, defenderRecord);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 争统开战记事失败：" + e.Message);
        }
        return true;
    }

    private static War OpenOrthodoxWar(Kingdom emperor, Kingdom challenger, int kind, long attackerCapital, long defenderCapital)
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
            emperorId = emperor.getID(),
            challengerId = challenger.getID(),
            kind = kind, attackerCapital = attackerCapital, defenderCapital = defenderCapital,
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
            return ConfirmOpenedWar(war ?? World.world.wars.getWar(challenger, emperor, true), challenger, emperor);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 争统开战异常：" + e.Message);
            return ConfirmOpenedWar(World.world.wars.getWar(challenger, emperor, true), challenger, emperor);
        }
        finally { _newWar = previous; }
    }

    private static War ConfirmOpenedWar(War war, Kingdom attacker, Kingdom defender)
    {
        if (war?.data == null || war.hasEnded() || war.main_attacker != attacker || war.main_defender != defender)
            return null;
        TryNameNewWar(war, attacker, defender, WarTypeLibrary.normal);
        return war;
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
        string name;
        if (context.kind == VacantWar)
            name = context.naming.ChallengerShort + context.naming.EmperorShort + "争统之战";
        else if (!OrthodoxWarNaming.TryGenerate(context.naming, out name)) name = "正统之战";
        pWar.data.name = name;
        MarkOrthodoxWar(pWar, context.emperorId, context.challengerId, context.kind,
            context.attackerCapital, context.defenderCapital);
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
        if (!LineageLedger.ReadOnly) MarkOrthodoxWar(pWar, emperor.kingdomId, challenger.kingdomId, IncumbentWar,
            challenger.imperialWarOwnCapitalId, challenger.imperialWarTargetCapitalId);
        return true;
    }

    private static void MarkOrthodoxWar(War pWar, long pEmperorId, long pChallengerId, int kind = IncumbentWar,
        long attackerCapital = -1, long defenderCapital = -1)
    {
        pWar.data.set(DataS.orthodox_war, true);
        pWar.data.set(DataS.orthodox_war_kind, kind);
        pWar.data.set(kind == VacantWar ? DataS.orthodox_war_defender_id : DataS.orthodox_war_emperor_id, pEmperorId);
        pWar.data.set(kind == VacantWar ? DataS.orthodox_war_attacker_id : DataS.orthodox_war_challenger_id, pChallengerId);
        if (attackerCapital >= 0) pWar.data.set(DataS.orthodox_war_attacker_capital, attackerCapital);
        if (defenderCapital >= 0) pWar.data.set(DataS.orthodox_war_defender_capital, defenderCapital);
    }

    private static bool IsVacantContest(War war)
    {
        war.data.get(DataS.orthodox_war_kind, out int kind, 0);
        return kind == VacantWar;
    }

    private static bool IsSettled(War pWar)
    {
        pWar.data.get(DataS.orthodox_war_settled, out bool settled, false);
        return settled;
    }

    internal static bool CanNegotiateContest(War war, int year)
    {
        if (war?.data == null || war.hasEnded() || !IsSettled(war) || !IsOrthodoxWar(war)) return false;
        Kingdom attacker = war.main_attacker, defender = war.main_defender;
        if (attacker?.data == null || defender?.data == null || attacker == defender) return false;
        if (!FindWarPair(war, out var first, out var second)) return false;
        if (first.kingdomId == defender.getID()) (first, second) = (second, first);
        return first.kingdomId == attacker.getID() && second.kingdomId == defender.getID() &&
            first.orthodoxOutcomeAwaitingAccession == 0 && second.orthodoxOutcomeAwaitingAccession == 0 &&
            EligibilityBlock(attacker, first, year, false) == null && EligibilityBlock(defender, second, year, false) == null;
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
        ReadCapitals(war, challenger, out long attackerCapital, out long defenderCapital);
        if (pNewKingdom.getID() == challenger.kingdomId && pCity.getID() == defenderCapital)
            outcome = ImperialClaimCore.WarChallenger;
        else if (pNewKingdom.getID() == emperor.kingdomId && pCity.getID() == attackerCapital)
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
        bool vacant = IsVacantContest(pWar);
        ReadCapitals(pWar, challenger_record, out long attackerCapital, out long defenderCapital);
        MarkOrthodoxWar(pWar, emperor_record.kingdomId, challenger_record.kingdomId,
            vacant ? VacantWar : IncumbentWar, attackerCapital, defenderCapital);

        Kingdom emperor = World.world.kingdoms.get(emperor_record.kingdomId);
        Kingdom challenger = World.world.kingdoms.get(challenger_record.kingdomId);

        bool emperor_alive = IsLivingCountry(emperor, emperor_record) && (!vacant || emperor.hasCities());
        bool challenger_alive = IsLivingCountry(challenger, challenger_record) && (!vacant || challenger.hasCities());
        bool emperor_holds = emperor_alive && HoldsCapital(attackerCapital, emperor);
        bool challenger_holds = challenger_alive && HoldsCapital(defenderCapital, challenger);
        // A proven vacant-contest capture already settles synchronously at the city-transfer boundary.
        int outcome = vacant ? ImperialContenderCore.ResolveVacancy(challenger_alive, emperor_alive, false, false,
                challenger_alive ? challenger.countCities() : 0, emperor_alive ? emperor.countCities() : 0)
            : !challenger_alive ? ImperialClaimCore.WarEmperor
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
        if (pWar?.data == null || !pWar.hasEnded() || !IsOrthodoxWar(pWar)) return;
        int year = Date.getCurrentYear();
        LineageLedger.RecordOrthodoxWarEnd(year);
        if (AnnualRanking?.Year == year) AnnualRanking.Block = "postwar_rest";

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
        bool vacant = IsVacantContest(pWar);
        ReadCapitals(pWar, challenger_record, out long attackerCapital, out long defenderCapital);
        MarkOrthodoxWar(pWar, pending.emperorId, pending.challengerId, vacant ? VacantWar : IncumbentWar,
            attackerCapital, defenderCapital);
        long winnerId = pending.outcome == ImperialClaimCore.WarChallenger ? pending.challengerId
            : pending.outcome == ImperialClaimCore.WarEmperor ? pending.emperorId : -1L;
        pWar.data.set(DataS.orthodox_war_winner_id, winnerId);
        pWar.data.set(DataS.orthodox_war_settled_year, year);
        pWar.data.set(DataS.orthodox_war_settled, true);
        long warId = pWar.getID();
        _pending.Remove(warId);
        Kingdom emperor = World.world.kingdoms.get(pending.emperorId);
        if (vacant)
        {
            ResolveVacantAward(emperor, emperor_record, challenger_record, warId, pending.outcome, year);
            return;
        }
        if (emperor_record.regime == ImperialClaimCore.RegimeEmpire && IsLivingCountry(emperor, emperor_record)
            && emperor_record.imperialWarId == warId && ForeignWarVacancy(emperor))
        {
            emperor_record.orthodoxOutcomeAwaitingAccession = pending.outcome;
            LineageLedger.RequestChronicleFlush();
            return;
        }
        ResolveWarAward(emperor, emperor_record, challenger_record, warId, pending.outcome, year);
    }

    private static void ResolveVacantAward(Kingdom defender, CountryRecord defenderRecord, CountryRecord attackerRecord,
        long warId, int outcome, int year)
    {
        if (defenderRecord.imperialWarId == warId) ClearWar(defenderRecord);
        if (attackerRecord.imperialWarId == warId) ClearWar(attackerRecord);
        Kingdom attacker = World.world.kingdoms.get(attackerRecord.kingdomId);
        if (outcome == ImperialClaimCore.WarNone)
        {
            RecordFact(attacker, attackerRecord, CountryEventKind.ImperialWarWon, year, defenderRecord, "vacant_draw");
            Publish(attacker, ImperialCeremonyKind.VacantWarUnresolved, year, defenderRecord);
            return;
        }
        bool attackerWon = outcome == ImperialClaimCore.WarChallenger;
        CountryRecord winner = attackerWon ? attackerRecord : defenderRecord;
        CountryRecord loser = attackerWon ? defenderRecord : attackerRecord;
        Kingdom winnerKingdom = attackerWon ? attacker : defender;
        loser.imperialCooldownUntil = year + LineageRules.IMPERIAL_RECLAIM_COOLDOWN;
        RecordFact(winnerKingdom, winner, CountryEventKind.ImperialWarWon, year, loser, "vacant_unclaimed");
        Publish(winnerKingdom, ImperialCeremonyKind.VacantWarWon, year, loser);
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
            if (IsLivingCountry(challenger, challenger_record))
            {
                RecordFact(challenger, challenger_record, CountryEventKind.ImperialWarWon, year, emperor_record, "vacant");
                Publish(challenger, ImperialCeremonyKind.OrthodoxWarChallengerWon, year, emperor_record);
            }
        }
        else
        {
            challenger_record.imperialCooldownUntil = year + LineageRules.IMPERIAL_RECLAIM_COOLDOWN;
            RecordFact(emperor, emperor_record, CountryEventKind.ImperialWarWon, year, challenger_record, "defended");
            Publish(emperor, ImperialCeremonyKind.OrthodoxWarEmperorDefended, year, challenger_record);
        }
    }

    internal static void OnSuccession(Kingdom kingdom, CountryRecord empire, int year, string vacancyReason)
    {
        long warId = empire.imperialWarId;
        long challengerId = empire.imperialWarWith;
        int outcome = empire.orthodoxOutcomeAwaitingAccession;
        if (vacancyReason != null)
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
            RecordFact(kingdom, empire, CountryEventKind.ImperialDethroned, year, null, vacancyReason);
            if (AnnualRanking?.Year == year && AnnualRanking.Block == null) AnnualRanking.Block = "next_year";
            Publish(kingdom, ImperialCeremonyKind.EmpireEnded, year);
            DynastyPhaseSystem.RefreshAfterDethrone(kingdom);
        }
        if (warId < 0L || !LineageLedger.TryGetCountry(challengerId, out CountryRecord challenger)) return;
        if (outcome != 0)
            ResolveWarAward(kingdom, empire, challenger, warId, outcome, year);
        else if (vacancyReason != null && challenger.imperialWarId == warId)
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
        bool vacant = IsVacantContest(pWar);
        pWar.data.get(vacant ? DataS.orthodox_war_defender_id : DataS.orthodox_war_emperor_id, out long emperorId, -1L);
        pWar.data.get(vacant ? DataS.orthodox_war_attacker_id : DataS.orthodox_war_challenger_id, out long challengerId, -1L);
        if (emperorId >= 0L && challengerId >= 0L)
            return LineageLedger.TryGetCountry(emperorId, out pEmperor)
                && LineageLedger.TryGetCountry(challengerId, out pChallenger);
        if (vacant) return false;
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

    private static void ReadCapitals(War war, CountryRecord attacker, out long own, out long target)
    {
        war.data.get(DataS.orthodox_war_attacker_capital, out own, attacker.imperialWarOwnCapitalId);
        war.data.get(DataS.orthodox_war_defender_capital, out target, attacker.imperialWarTargetCapitalId);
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
