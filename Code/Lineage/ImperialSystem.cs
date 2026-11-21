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
    private sealed class PendingWar
    {
        public long emperorId;
        public long challengerId;
        public int outcome;
    }

    private static readonly Dictionary<long, PendingWar> _pending = new Dictionary<long, PendingWar>();
    private static MethodInfo _startWar;

    /// <summary>换图/读档时清掉未结算的正统之战：war id 跨存档没有意义（同 id 可能是另一场仗）。</summary>
    internal static void ResetWorldState()
    {
        _pending.Clear();
    }

    /// <summary>每年一次：清理失效帝号/战事，更新失鼎，判称帝或开战。</summary>
    internal static void Annual()
    {
        if (!LineageLedger.WorldReady) return;
        if (World.world == null || World.world.kingdoms == null) return;

        int year = Date.getCurrentYear();
        List<Kingdom> kingdoms = World.world.kingdoms.list;
        Kingdom emperor = null;
        CountryRecord emperor_record = null;

        for (int i = 0; i < kingdoms.Count; i++)
        {
            Kingdom kingdom = kingdoms[i];
            if (kingdom == null || kingdom.data == null || kingdom.isRekt()) continue;
            CountryRecord record;
            if (!LineageLedger.TryGetCountry(kingdom.getID(), out record) || record == null) continue;

            // 战事在存档/读档或外部结束时会留下悬空标记，这里按「是否仍在交战」清掉。
            if (record.imperialWarId >= 0L && !WarRunning(kingdom, record)) ClearWar(record);

            if (record.regime != ImperialClaimCore.RegimeEmpire) continue;
            if (emperor != null)
            {
                // 只许一帝（5.8.2）：历史脏数据里多出来的帝号一律降回王。
                Dethrone(record, year);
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
            if (record.regime == ImperialClaimCore.RegimeEmpire) Dethrone(record, year);
            else if (record.imperialWarId >= 0L) ClearWar(record);
        }

        if (emperor != null && (emperor.isRekt() || !emperor.hasKing() || emperor.king == null))
        {
            Dethrone(emperor_record, year);
            emperor = null;
            emperor_record = null;
        }

        int world_land = LineageLedger.WorldLand();
        int world_pop = LineageLedger.WorldSapientPopulation();
        if (world_land <= 0 || world_pop <= 0) return;

        if (emperor == null)
        {
            for (int i = 0; i < kingdoms.Count; i++)
            {
                Kingdom kingdom = kingdoms[i];
                CountryRecord record;
                if (!Eligible(kingdom, year, world_land, world_pop, out record)) continue;
                Claim(kingdom, record, year);
                return;
            }
            return;
        }

        UpdateMandate(emperor, emperor_record, world_land, year);

        // 已有战事时不再开第二场：一场正统之战打完再重判（5.8.6）。
        if (emperor_record.imperialWarId >= 0L) return;

        for (int i = 0; i < kingdoms.Count; i++)
        {
            Kingdom kingdom = kingdoms[i];
            if (kingdom == null || ReferenceEquals(kingdom, emperor)) continue;
            CountryRecord record;
            if (!Eligible(kingdom, year, world_land, world_pop, out record)) continue;
            StartOrthodoxWar(emperor, emperor_record, kingdom, record);
            return;
        }
    }

    /// <summary>是否够格称帝：读账本与当年实测，不写任何状态。</summary>
    private static bool Eligible(Kingdom pKingdom, int pYear, int pWorldLand, int pWorldPop,
        out CountryRecord pRecord)
    {
        pRecord = null;
        if (pKingdom == null || pKingdom.data == null || pKingdom.isRekt()) return false;
        if (!pKingdom.hasKing() || pKingdom.king == null || pKingdom.king.data == null) return false;
        if (pKingdom.king.isRekt() || !pKingdom.king.isAlive() || !pKingdom.king.isAdult()) return false;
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
    }

    /// <summary>称帝：写账本事实，不碰称呼与特质（两者另有年度路径）。</summary>
    private static void Claim(Kingdom pKingdom, CountryRecord pRecord, int pYear)
    {
        if (pRecord == null) return;
        pRecord.regime = ImperialClaimCore.RegimeEmpire;
        pRecord.imperialSinceYear = pYear;
        pRecord.imperialLostYear = -1;
        pRecord.lostMandate = false;
        pRecord.imperialCooldownUntil = -1;
        CountImperialReign(pKingdom);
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
    }

    /// <summary>按「是否仍与原对手交战」判断战事是否还活着；对手已亡或已停战即视为结束。</summary>
    private static bool WarRunning(Kingdom pKingdom, CountryRecord pRecord)
    {
        if (pRecord.imperialWarWith < 0L) return false;
        Kingdom other = World.world.kingdoms.get(pRecord.imperialWarWith);
        if (other == null || other.data == null || other.isRekt()) return false;
        try
        {
            return World.world.wars.isInWarWith(pKingdom, other);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>正统之战：挑战者为攻方，原版 normal 战争，不吞并、不裂国（5.8.6）。</summary>
    private static void StartOrthodoxWar(Kingdom pEmperor, CountryRecord pEmperorRecord,
        Kingdom pChallenger, CountryRecord pChallengerRecord)
    {
        try
        {
            if (_startWar == null)
            {
                _startWar = AccessTools.Method(typeof(DiplomacyManager), "startWar",
                    new Type[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset), typeof(bool) });
            }
            if (_startWar == null)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 正统之战开战失败：找不到 DiplomacyManager.startWar。");
                return;
            }

            War war = _startWar.Invoke(World.world.diplomacy,
                new object[] { pChallenger, pEmperor, WarTypeLibrary.normal, true }) as War;
            if (war == null || war.data == null) return;

            long war_id = war.getID();
            pEmperorRecord.imperialWarId = war_id;
            pEmperorRecord.imperialWarWith = pChallenger.getID();
            pChallengerRecord.imperialWarId = war_id;
            pChallengerRecord.imperialWarWith = pEmperor.getID();
            // 首都 id 只记在挑战者一侧：结算时用它判「谁占了谁的都城」。
            pChallengerRecord.imperialWarTargetCapitalId =
                pEmperor.capital != null ? pEmperor.capital.getID() : -1L;
            pChallengerRecord.imperialWarOwnCapitalId =
                pChallenger.capital != null ? pChallenger.capital.getID() : -1L;

            UnityEngine.Debug.Log("[CN_Lineage] " + pChallenger.name + " 于 " +
                Date.getCurrentYear() + " 年向 " + pEmperor.name + " 发起正统之战");
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 正统之战开战失败：" + e.Message);
        }
    }

    /// <summary>endWar 之前取战场事实并定胜负；此时双方城池与首都归属都还没被收场逻辑改动。</summary>
    internal static void BeforeWarEnds(War pWar)
    {
        if (pWar == null || pWar.data == null) return;

        CountryRecord emperor_record;
        CountryRecord challenger_record;
        long war_id = pWar.getID();
        if (!FindWarPair(war_id, out emperor_record, out challenger_record)) return;

        Kingdom emperor = World.world.kingdoms.get(emperor_record.kingdomId);
        Kingdom challenger = World.world.kingdoms.get(challenger_record.kingdomId);

        bool emperor_holds = HoldsCapital(challenger_record.imperialWarOwnCapitalId, emperor);
        bool challenger_holds = HoldsCapital(challenger_record.imperialWarTargetCapitalId, challenger);
        int outcome = ImperialClaimCore.ResolveWar(challenger_holds, emperor_holds,
            challenger != null && !challenger.isRekt() ? challenger.countCities() : 0,
            emperor != null && !emperor.isRekt() ? emperor.countCities() : 0);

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

        CountryRecord emperor_record;
        CountryRecord challenger_record;
        LineageLedger.TryGetCountry(pending.emperorId, out emperor_record);
        LineageLedger.TryGetCountry(pending.challengerId, out challenger_record);
        if (emperor_record == null || challenger_record == null) return;

        int year = Date.getCurrentYear();
        ClearWar(emperor_record);
        ClearWar(challenger_record);

        Kingdom emperor = World.world.kingdoms.get(pending.emperorId);
        Kingdom challenger = World.world.kingdoms.get(pending.challengerId);

        if (emperor == null || emperor.data == null || emperor.isRekt())
        {
            // 帝之国已亡：帝号空悬，次年重判（5.8.7），不直接交给胜者。
            Dethrone(emperor_record, year);
            return;
        }

        if (pending.outcome == ImperialClaimCore.WarChallenger)
        {
            Dethrone(emperor_record, year);
            emperor_record.imperialCooldownUntil = year + LineageRules.IMPERIAL_RECLAIM_COOLDOWN;
            // 胜者当年仍须达标，否则同样空悬。
            if (QualifiesNow(challenger, year)) Claim(challenger, challenger_record, year);
        }
        else
        {
            challenger_record.imperialCooldownUntil = year + LineageRules.IMPERIAL_RECLAIM_COOLDOWN;
        }
    }

    private static bool FindWarPair(long pWarId, out CountryRecord pEmperor, out CountryRecord pChallenger)
    {
        pEmperor = null;
        pChallenger = null;
        IReadOnlyList<CountryRecord> countries = LineageLedger.Countries();
        for (int i = 0; i < countries.Count; i++)
        {
            CountryRecord record = countries[i];
            if (record == null || record.imperialWarId != pWarId) continue;
            if (record.regime == ImperialClaimCore.RegimeEmpire) pEmperor = record;
            else pChallenger = record;
        }
        return pEmperor != null && pChallenger != null;
    }

    private static bool HoldsCapital(long pCityId, Kingdom pKingdom)
    {
        if (pCityId < 0L || pKingdom == null || pKingdom.data == null || pKingdom.isRekt()) return false;
        City city = World.world.cities.get(pCityId);
        return city != null && city.kingdom == pKingdom;
    }

    /// <summary>战后胜者是否仍达标（用当年实测，不读战前缓存）。</summary>
    private static bool QualifiesNow(Kingdom pKingdom, int pYear)
    {
        if (pKingdom == null || pKingdom.data == null || pKingdom.isRekt()) return false;
        if (!pKingdom.hasKing() || pKingdom.king == null || pKingdom.king.data == null) return false;
        if (!pKingdom.king.isAdult()) return false;

        CountryRecord record;
        if (!LineageLedger.TryGetCountry(pKingdom.getID(), out record) || record == null) return false;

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
