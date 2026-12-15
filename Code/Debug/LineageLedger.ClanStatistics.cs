using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>本族实际族籍与任职事实的只读快照；人数均按人物身份去重。</summary>
internal sealed class ClanStatistics
{
    internal readonly HashSet<long> memberIds = new HashSet<long>();
    internal bool membershipComplete;
    internal int living;
    internal int historicalKings;
    internal int currentKings;
    internal int historicalLords;
    internal int currentLords;
    internal int historicalGenerals;
    internal int currentGenerals;
    internal int historicalEmperors;
    internal int currentEmperors;
}

internal static partial class LineageLedger
{
    /// <summary>
    /// 实际入族后记一次身份。离族、分宗与死亡不删除旧族的历史，
    /// 新族只收实际入族者，不复制旧族成员或按血缘补造族籍。
    /// </summary>
    internal static void RecordClanMembership(Actor actor)
    {
        if (ReadOnly || !WorldReady || actor == null || actor.data == null || actor.data.id < 0L
            || actor.clan == null || actor.clan.data == null || actor.clan.getID() < 0L) return;

        Clan clan = actor.clan;
        ClanRecord record = EnsureClan(clan, clan.data.founder_actor_id,
            clan.data.founder_actor_name, false);
        if (record == null || record.ended) return;
        if (record.memberIds == null) record.memberIds = new HashSet<long>();
        if (record.memberIds.Add(actor.data.id)) _historyRevision++;
    }

    internal static long UniqueRecordedClan(long actorId)
    {
        if (actorId <= 0) return -1;
        long clanId = -1;
        foreach (ClanRecord record in _clans.Values)
        {
            if (record.founderId != actorId && record.memberIds?.Contains(actorId) != true) continue;
            if (clanId > 0) return -1;
            clanId = record.clanId;
        }
        return clanId;
    }

    /// <summary>
    /// 只在帝位已实际结算后记录本人本任曾享帝号，族属在首次有据观察本人帝位时冻结。
    /// 当前仍为皇帝可采集当前事实；已经结束的旧任不按今属倒填。
    /// </summary>
    internal static void RecordImperialRuler(Kingdom kingdom)
    {
        if (ReadOnly || !WorldReady || kingdom == null || kingdom.data == null || kingdom.isRekt()
            || !TryGetCountry(kingdom.getID(), out CountryRecord country) || country == null
            || country.HasEnded() || country.regime != ImperialClaimCore.RegimeEmpire
            || !TryGetReigningRecord(kingdom, out ReignRecord reign)
            || reign.accessionKind == AccessionKinds.Provisional) return;

        Actor king = kingdom.king;
        if (king == null || king.data == null || king.isRekt() || !king.isAlive()
            || king.kingdom != kingdom || reign.reignId < 0L) return;
        for (int i = _reignFacts.Count - 1; i >= 0; i--)
        {
            ReignFact fact = _reignFacts[i];
            if (fact == null || fact.reignId != reign.reignId || fact.kingdomId != kingdom.getID()
                || fact.actorId != king.data.id) continue;
            long clanId = king.clan != null && king.clan.data != null ? king.clan.getID() : -1L;
            if (fact.imperial && (fact.imperialClanId >= 0L || clanId < 0L)) return;
            fact.imperial = true;
            fact.imperialClanId = clanId;
            _historyRevision++;
            return;
        }
    }

    /// <summary>
    /// 旧档只承接明确的任期帝号或精确指向该任的称帝事件。
    /// 不按当前国制、姓氏或后来的族籍追认旧任。
    /// </summary>
    internal static void RestoreImperialFacts()
    {
        var facts = new Dictionary<long, ReignFact>();
        foreach (ReignFact fact in _reignFacts)
            if (fact != null && fact.reignId >= 0L) facts[fact.reignId] = fact;

        foreach (KingdomLedger ledger in _kingdoms.Values)
        {
            if (ledger == null || ledger.records == null) continue;
            foreach (ReignRecord reign in ledger.records)
            {
                if (reign == null || reign.reignId < 0L || reign.toId < 0L) continue;
                if (!facts.TryGetValue(reign.reignId, out ReignFact fact))
                {
                    // 旧读取入口可直接消费帝号正文；缺事实表时保留这份明证，不回猜族籍。
                    if (!reign.imperial) continue;
                    fact = new ReignFact { reignId = reign.reignId, kingdomId = ledger.kingdomId,
                        actorId = reign.toId, year = reign.year };
                    LoadReignFact(fact);
                    facts[reign.reignId] = fact;
                }
                if (fact.kingdomId != ledger.kingdomId || fact.actorId != reign.toId) continue;
                if (reign.accessionKind == AccessionKinds.Provisional) fact.provisional = true;
                if (reign.imperial && !fact.provisional) fact.imperial = true;
            }
        }
        foreach (CountryEvent item in _countryEvents)
        {
            if (item == null || item.kind != CountryEventKind.ImperialClaimed
                || item.imperialClaimantReignId < 0L || item.imperialClaimantId < 0L
                || !facts.TryGetValue(item.imperialClaimantReignId, out ReignFact fact)
                || fact.kingdomId != item.kingdomId || fact.actorId != item.imperialClaimantId) continue;
            fact.imperial = true;
        }
    }

    /// <summary>
    /// 统计只读实际族籍及冻结的任职族属，不从始祖血缘闭包推断成员。
    /// 历任按就任时族属，在任按当前族属；转族者两种归属可以不同。
    /// 国君包含皇帝；旧档人口仅为可考下限。
    /// </summary>
    internal static ClanStatistics ReadClanStatistics(long clanId)
    {
        var result = new ClanStatistics();
        if (clanId < 0L) return result;

        ClanRecord clan = FindClan(clanId);
        if (clan != null)
        {
            result.membershipComplete = clan.memberHistoryComplete;
            if (clan.memberIds != null)
                foreach (long id in clan.memberIds)
                    if (id >= 0L) result.memberIds.Add(id);
            if (clan.founderId >= 0L) result.memberIds.Add(clan.founderId);
        }
        foreach (ClanChiefTerm term in ClanChiefArchive.Terms(clanId))
            if (term != null && term.chiefId >= 0L) result.memberIds.Add(term.chiefId);

        var kings = new HashSet<long>();
        var lords = new HashSet<long>();
        var generals = new HashSet<long>();
        var emperors = new HashSet<long>();
        foreach (ReignFact fact in _reignFacts)
        {
            if (fact == null || fact.actorId < 0L || fact.provisional) continue;
            if (fact.clanId == clanId)
            {
                kings.Add(fact.actorId);
                result.memberIds.Add(fact.actorId);
            }
            if (fact.imperial && fact.imperialClanId == clanId)
            {
                emperors.Add(fact.actorId);
                kings.Add(fact.actorId);
                result.memberIds.Add(fact.actorId);
            }
        }
        foreach (LordshipRecord term in _lordships)
            if (term != null && term.clanId == clanId && term.actorId >= 0L)
            {
                lords.Add(term.actorId);
                result.memberIds.Add(term.actorId);
            }
        foreach (GeneralshipRecord term in _generalships)
            if (term != null && term.clanId == clanId && term.actorId >= 0L)
            {
                generals.Add(term.actorId);
                result.memberIds.Add(term.actorId);
            }

        // 已终族不因原版移除之前残留的对象再次产生“在任”或“现存”。
        if ((clan == null || !clan.ended) && World.world != null)
        {
            var living = new HashSet<long>();
            if (World.world.units != null)
                foreach (Actor actor in World.world.units.units_only_alive)
                    if (IsStatisticClanMember(actor, clanId))
                    {
                        living.Add(actor.data.id);
                        result.memberIds.Add(actor.data.id);
                    }
            result.living = living.Count;

            var currentKings = new HashSet<long>();
            var currentLords = new HashSet<long>();
            var currentGenerals = new HashSet<long>();
            var currentEmperors = new HashSet<long>();
            if (World.world.kingdoms != null)
                foreach (Kingdom kingdom in World.world.kingdoms.list)
                {
                    if (kingdom == null || kingdom.data == null || kingdom.isRekt()) continue;
                    Actor king = kingdom.king;
                    // 原版 setKing 不写 data.kingID：真实指针才是保存前也有效的在任事实。
                    if (!IsStatisticClanMember(king, clanId) || king.kingdom != kingdom) continue;
                    bool hasReign = TryGetReigningRecord(kingdom, out ReignRecord reign);
                    if (hasReign && reign.accessionKind == AccessionKinds.Provisional) continue;
                    if (TryGetCountry(kingdom.getID(), out CountryRecord country) && country != null
                        && country.HasEnded()) continue;
                    currentKings.Add(king.data.id);
                    if (country != null && country.regime == ImperialClaimCore.RegimeEmpire
                        && hasReign)
                        currentEmperors.Add(king.data.id);
                }
            if (World.world.cities != null)
                foreach (City city in World.world.cities)
                {
                    if (city == null || city.data == null || city.isRekt() || city.kingdom == null
                        || city.kingdom.data == null || city.kingdom.isRekt()) continue;
                    Actor lord = city.leader;
                    if (IsStatisticClanMember(lord, clanId) && lord.kingdom == city.kingdom
                        && lord.data.id == city.data.leaderID)
                        currentLords.Add(lord.data.id);
                }
            if (World.world.armies != null)
                foreach (Army army in World.world.armies.list)
                {
                    if (army == null || army.data == null || army.isRekt()) continue;
                    Actor captain = army.getCaptain();
                    if (!IsStatisticClanMember(captain, clanId) || captain.army != army
                        || captain.data.id != army.data.id_captain) continue;
                    City city = army.getCity();
                    if (city == null || city.data == null || city.isRekt() || city.kingdom == null
                        || city.kingdom.data == null || city.kingdom.isRekt()
                        || captain.kingdom != city.kingdom) continue;
                    currentGenerals.Add(captain.data.id);
                }

            result.memberIds.UnionWith(currentKings);
            result.memberIds.UnionWith(currentLords);
            result.memberIds.UnionWith(currentGenerals);
            result.memberIds.UnionWith(currentEmperors);
            result.currentKings = currentKings.Count;
            result.currentLords = currentLords.Count;
            result.currentGenerals = currentGenerals.Count;
            result.currentEmperors = currentEmperors.Count;
        }

        result.historicalKings = kings.Count;
        result.historicalLords = lords.Count;
        result.historicalGenerals = generals.Count;
        result.historicalEmperors = emperors.Count;
        return result;
    }

    private static bool IsStatisticClanMember(Actor actor, long clanId) =>
        actor != null && actor.data != null && actor.data.id >= 0L && !actor.isRekt()
        && actor.isAlive() && actor.clan != null && actor.clan.data != null
        && actor.clan.getID() == clanId;
}
