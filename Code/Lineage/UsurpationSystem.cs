using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>资格派生缓存；排期/单案/休止唯一保存在账本。年度绝不开案。</summary>
internal static class UsurpationSystem
{
    private sealed class CountryCache
    {
        internal long reignId;
        internal int dynastyIndex;
        internal readonly HashSet<long> candidates = new HashSet<long>();
    }
    private static object _world, _graph;
    private static int _lastYear = -1;
    private static readonly Dictionary<long, CountryCache> Cache = new Dictionary<long, CountryCache>();
    private sealed class ProtectionCache
    {
        internal long reignId, founderId;
        internal int eventCount, reignCount;
        internal bool known, immune;
    }
    private static readonly Dictionary<long, ProtectionCache> Protections = new Dictionary<long, ProtectionCache>();

    internal static void ResetWorldState()
    {
        _world = null; _graph = null; _lastYear = -1; Cache.Clear(); Protections.Clear();
    }

    private static bool Ready()
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || World.world?.kingdoms == null) return false;
        if (!ReferenceEquals(_world, World.world) || !ReferenceEquals(_graph, LineageLedger.Graph))
        {
            Cache.Clear(); Protections.Clear(); _lastYear = -1; _world = World.world; _graph = LineageLedger.Graph;
        }
        return true;
    }

    internal static void Annual()
    {
        if (!Ready()) return;
        int year = Date.getCurrentYear();
        if (_lastYear == year) return;
        _lastYear = year;
        foreach (Kingdom kingdom in World.world.kingdoms.list)
        {
            if (kingdom?.data == null || kingdom.isRekt()) continue;
            ResumeActive(kingdom);
            if (!TryTarget(kingdom, out ReignRecord reign, out DynastyRecord dynasty)) continue;
            long id = kingdom.getID();
            CoupCountryState state = LineageLedger.EnsureCoupCountryState(id);
            if (state == null) continue;
            Cache.TryGetValue(id, out CountryCache previous);
            if (previous != null && (previous.reignId != reign.reignId || previous.dynastyIndex != dynasty.index))
                Cache.Remove(id);
            bool changedRuler = state.reviewedReignId != reign.reignId;
            if (!UsurpationCore.ReviewDue(year, reign.year, state.cooldownUntilYear,
                state.nextReviewYear, changedRuler ? -1 : state.reviewedReignId, state.activeAttemptId))
            {
                // 读档丢失派生值时可按已保存复核事实重建，不改排期、不抽案。
                if (!Cache.ContainsKey(id) && !changedRuler && state.reviewedReignId >= 0 &&
                    year >= state.cooldownUntilYear && state.activeAttemptId < 0)
                    Cache[id] = state.cancelledReviewYear == state.nextReviewYear
                        ? new CountryCache { reignId = reign.reignId, dynastyIndex = dynasty.index }
                        : BuildCache(kingdom, reign, dynasty);
                continue;
            }
            Cache[id] = BuildCache(kingdom, reign, dynasty);
            state.reviewedReignId = reign.reignId;
            state.nextReviewYear = year > int.MaxValue - LineageRules.USURPATION_REVIEW_YEARS
                ? int.MaxValue : year + LineageRules.USURPATION_REVIEW_YEARS;
            LineageLedger.MarkCoupStateDirty();
        }
    }

    private static CountryCache BuildCache(Kingdom kingdom, ReignRecord reign, DynastyRecord dynasty)
    {
        var result = new CountryCache { reignId = reign.reignId, dynastyIndex = dynasty.index };
        if (!Protection(kingdom, reign, dynasty, out bool protectedRuler) || protectedRuler) return result;
        var ids = new HashSet<long>();
        KinGraph graph = LineageLedger.Graph;
        KinIndex index = KinIndex.For(graph);
        if (graph.TryGet(kingdom.king.getID(), out KinNode ruler))
        {
            foreach (long parent in new[] { ruler.father, ruler.mother })
            {
                AddChildren(index, parent, ids); // 兄弟姐妹
                if (graph.TryGet(parent, out KinNode p))
                {
                    if (parent == ruler.father)
                    { AddChildren(index, p.father, ids); AddChildren(index, p.mother, ids); } // 叔伯姑
                }
            }
            // 仅兄弟姐妹的子女，不扩展成全世界/全闭包扫描。
            var siblings = new HashSet<long>();
            AddChildren(index, ruler.father, siblings); AddChildren(index, ruler.mother, siblings);
            siblings.Remove(ruler.id);
            foreach (long sibling in siblings) AddChildren(index, sibling, ids);
        }
        foreach (City city in kingdom.cities)
            if (city?.leader?.data != null) ids.Add(city.leader.getID());
        if (reign.regentId >= 0) ids.Add(reign.regentId);
        foreach (long candidateId in ids)
        {
            Actor actor = World.world.units.get(candidateId);
            if (CurrentEligible(actor, kingdom, reign, dynasty, true)) result.candidates.Add(candidateId);
        }
        return result;
    }

    private static void AddChildren(KinIndex index, long parent, HashSet<long> ids)
    {
        if (parent < 0) return;
        if (index.TryGetChildren(parent, DescentLaw.Bilateral, out IReadOnlyList<long> children))
            foreach (long id in children) ids.Add(id);
    }

    internal static bool CanAttempt(Actor actor)
    {
        if (!Ready() || actor?.kingdom?.data == null || actor.data == null) return false;
        Kingdom kingdom = actor.kingdom;
        long kingdomId = kingdom.getID();
        if (!Cache.TryGetValue(kingdomId, out CountryCache cache) || !cache.candidates.Contains(actor.getID())) return false;
        if (!LineageLedger.TryGetCoupCountryState(kingdomId, out CoupCountryState state) ||
            state.activeAttemptId >= 0 || Date.getCurrentYear() < state.cooldownUntilYear) return false;
        if (!TryTarget(kingdom, out ReignRecord reign, out DynastyRecord dynasty) ||
            cache.reignId != reign.reignId || cache.dynastyIndex != dynasty.index) return false;
        return CurrentEligible(actor, kingdom, reign, dynasty, true);
    }

    private static bool TryTarget(Kingdom kingdom, out ReignRecord reign, out DynastyRecord dynasty)
    {
        reign = null; dynasty = null;
        if (kingdom?.data == null || kingdom.isRekt() || kingdom.king?.data == null ||
            !kingdom.king.isAlive() || !LineageLedger.TryGetReigningRecord(kingdom, out reign) || reign.reignId < 0 ||
            !LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country) || country.HasEnded()) return false;
        dynasty = country.Current();
        return dynasty != null && dynasty.index == reign.dynastyIndex &&
            Date.getCurrentYear() - (long)reign.year >= LineageRules.USURPATION_FIRST_REVIEW_YEARS;
    }

    // 不以帝号/特质猜称帝者：事件年只能唯一落在一任的严格内部，边界同年无序则待证。
    private static bool Protection(Kingdom kingdom, ReignRecord reign, DynastyRecord dynasty, out bool immune)
    {
        IReadOnlyList<CountryEvent> events = LineageLedger.CountryEvents(kingdom.getID());
        IReadOnlyList<ReignRecord> reigns = LineageLedger.ReignRecordsOf(kingdom.getID());
        long id = kingdom.getID();
        if (Protections.TryGetValue(id, out ProtectionCache cached) && cached.reignId == reign.reignId &&
            cached.founderId == dynasty.founderId && cached.eventCount == events.Count && cached.reignCount == reigns.Count)
        { immune = cached.immune; return cached.known; }
        bool known = DeriveProtection(kingdom, reign, dynasty, events, reigns, out immune);
        Protections[id] = new ProtectionCache { reignId = reign.reignId, founderId = dynasty.founderId,
            eventCount = events.Count, reignCount = reigns.Count, known = known, immune = immune };
        return known;
    }

    private static bool DeriveProtection(Kingdom kingdom, ReignRecord reign, DynastyRecord dynasty,
        IReadOnlyList<CountryEvent> events, IReadOnlyList<ReignRecord> reigns, out bool immune)
    {
        immune = false;
        if (dynasty.founderId < 0 || dynasty.inferred) return false;
        if (dynasty.founderId == reign.toId) { immune = true; return true; }
        if (!LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country)) return false;
        bool hasClaim = false;
        bool ambiguous = false;
        foreach (CountryEvent fact in events)
        {
            if (fact?.kind != CountryEventKind.ImperialClaimed) continue;
            hasClaim = true;
            if (fact.imperialClaimantId >= 0L)
            {
                if (fact.imperialClaimantId == reign.toId) { immune = true; return true; }
                continue;
            }
            ReignRecord claimant = null;
            foreach (ReignRecord record in reigns)
            {
                if (record == null || record.year > fact.year ||
                    (record.reignEndYear >= 0 && record.reignEndYear < fact.year)) continue;
                if (claimant != null) { claimant = null; break; }
                claimant = record;
            }
            if (claimant == null || fact.year == claimant.year || fact.year == claimant.reignEndYear)
            { ambiguous = true; continue; }
            if (claimant.toId == reign.toId) { immune = true; return true; }
        }
        // 旧帝国仅有 sinceYear 无有证事件，无法证明谁亲自称帝。
        return !ambiguous && (hasClaim || (country.imperialSinceYear < 0 && country.regime != ImperialClaimCore.RegimeEmpire));
    }

    private static bool CurrentEligible(Actor actor, Kingdom kingdom, ReignRecord reign, DynastyRecord dynasty, bool checkMotive)
    {
        if (actor?.data == null) return false;
        bool known = Protection(kingdom, reign, dynasty, out bool immune);
        bool near = NearKin(kingdom.king.getID(), actor.getID());
        return UsurpationCore.Eligible(actor.isAlive(), actor.isAdult(), actor.kingdom == kingdom,
            actor.hasClan(), actor == kingdom.king, near, IsLord(actor, kingdom) || ActualRegent(actor, kingdom, reign),
            known, !checkMotive || Motive(actor, kingdom.king), immune);
    }

    private static bool NearKin(long rulerId, long candidateId)
    {
        // 深谱系不进阴谋热路径：这里只读最多两层父母槽，断点不推断。
        KinGraph graph = LineageLedger.Graph;
        if (!graph.TryGet(rulerId, out KinNode ruler) || !graph.TryGet(candidateId, out KinNode candidate)) return false;
        return Siblings(ruler, candidate) || ParentSibling(graph, ruler, candidate) || ParentSibling(graph, candidate, ruler);
    }
    private static bool Siblings(KinNode a, KinNode b) => a.id != b.id &&
        ((a.father >= 0 && a.father == b.father) || (a.mother >= 0 && a.mother == b.mother));
    private static bool ParentSibling(KinGraph graph, KinNode child, KinNode other) =>
        graph.TryGet(child.father, out KinNode father) && Siblings(father, other);

    internal static bool ActualRegent(Actor actor, Kingdom kingdom, ReignRecord reign)
    {
        if (actor?.data == null || !actor.isAlive() || actor.kingdom != kingdom || kingdom.king == null ||
            kingdom.king.isAdult() || reign.toId != kingdom.king.getID() || reign.regentId != actor.getID() ||
            (reign.regentKind != RegentKinds.Mother && reign.regentKind != RegentKinds.ClanElder)) return false;
        kingdom.data.get(DataS.regent_id, out long id, -1L);
        kingdom.data.get(DataS.regent_kind, out string kind, string.Empty);
        return id == actor.getID() && kind == reign.regentKind;
    }
    internal static bool IsLord(Actor actor, Kingdom kingdom) => actor?.city?.data != null &&
        actor.city.kingdom == kingdom && actor.city.leader == actor && !actor.city.isRekt();
    internal static int Total(Actor actor) => actor.diplomacy + actor.warfare + actor.stewardship + actor.intelligence;

    internal static double IntentMultiplier(Actor actor)
    {
        Kingdom kingdom = actor.kingdom;
        if (!TryTarget(kingdom, out ReignRecord reign, out DynastyRecord dynasty)) return 0;

        Actor ruler = kingdom.king;
        bool regent = ActualRegent(actor, kingdom, reign);
        bool filialToRoyalKin = actor.hasTrait(TraitIds.FILIAL) &&
            LineageLedger.IsRestorationRoyal(dynasty.founderId, actor.getID()) &&
            LineageLedger.IsRestorationRoyal(dynasty.founderId, ruler.getID());
        bool orderly = actor.hasTrait(TraitIds.ORDERLY) &&
            PatriarchalSystem.TryPreviewKing(kingdom, null, out Actor heir) && heir != null;
        bool deliberate = actor.hasTrait(TraitIds.DELIBERATE);
        bool riskTaking = actor.hasTrait(TraitIds.RISK_TAKING);
        double successPercent = LineageRules.USURPATION_UNFAVORABLE_BELOW;
        if (deliberate || riskTaking)
        {
            ReadMilitaryContext(actor, kingdom, out bool hasTerritory, out int cityTroops, out int capitalTroops);
            successPercent = UsurpationCore.SuccessPercent(actor.warfare, ruler.warfare,
                regent, hasTerritory, cityTroops, capitalTroops);
        }
        return UsurpationCore.IntentMultiplier(actor.hasTrait(TraitIds.COVETOUS),
            regent && actor.hasTrait(TraitIds.DOMINEERING), actor.hasTrait(TraitIds.LOYAL), filialToRoyalKin,
            orderly, deliberate, riskTaking, actor.hasTrait(TraitIds.STRENGTH_ADMIRING), successPercent, Total(ruler));
    }

    internal static void ReadMilitaryContext(Actor actor, Kingdom kingdom,
        out bool hasTerritory, out int cityTroops, out int capitalTroops)
    {
        hasTerritory = IsLord(actor, kingdom);
        capitalTroops = hasTerritory && kingdom.capital != null ? kingdom.capital.countWarriors() : 0;
        cityTroops = !hasTerritory ? 0 : actor.city == kingdom.capital ? capitalTroops : actor.city.countWarriors();
    }
    private static bool Motive(Actor actor, Actor ruler) =>
        UsurpationCore.HasMotive(Total(ruler), Total(actor), ruler.warfare, actor.warfare);

    internal static bool ValidatePreparing(CoupAttempt attempt, out Kingdom kingdom, out Actor actor)
    {
        kingdom = null; actor = null;
        if (!Ready() || attempt == null) return false;
        kingdom = World.world.kingdoms.get(attempt.kingdomId);
        actor = World.world.units.get(attempt.instigatorId);
        if (!TryTarget(kingdom, out ReignRecord reign, out DynastyRecord dynasty) ||
            reign.reignId != attempt.targetReignId || reign.toId != attempt.targetActorId ||
            dynasty.index != attempt.dynastyIndex ||
            !LineageLedger.TryGetCoupCountryState(attempt.kingdomId, out CoupCountryState state) ||
            state.activeAttemptId != attempt.attemptId || Date.getCurrentYear() < state.cooldownUntilYear) return false;
        return CurrentEligible(actor, kingdom, reign, dynasty, true);
    }

    internal static void CancelPreparing(CoupAttempt attempt, string reason)
    {
        if (attempt == null || !LineageLedger.CancelCoup(attempt.attemptId, reason)) return;
        // 空集合仍是本轮已复核缓存，年度不会把“取消”当缓存遗失立即重建补抽。
        Cache[attempt.kingdomId] = new CountryCache { reignId = attempt.targetReignId,
            dynastyIndex = attempt.dynastyIndex };
    }

    private static void ResumeActive(Kingdom kingdom)
    {
        if (!LineageLedger.TryGetCoupCountryState(kingdom.getID(), out CoupCountryState state) ||
            !LineageLedger.TryGetCoupAttempt(state.activeAttemptId, out CoupAttempt attempt)) return;
        if (attempt.state == CoupStates.Preparing)
        {
            bool valid = ValidatePreparing(attempt, out _, out Actor actor);
            if (valid && actor?.plot?.data != null && actor.plot.getID() == attempt.plotId) return;
            CancelPreparing(attempt, "准备资格或原版阴谋失效；取消，不处死不补抽");
            if (actor?.plot?.data != null && actor.plot.getID() == attempt.plotId)
                actor.plot.finishPlot(PlotState.Cancelled, actor);
        }
        else if (attempt.state == CoupStates.ResolutionDecided || attempt.state == CoupStates.EffectsApplied)
        {
            if (SuccessionEffects.ApplyActiveCoup(kingdom, attempt))
            {
                Plot plot = World.world.plots.get(attempt.plotId);
                UsurpationPlots.FinishRecorded(plot, World.world.units.get(attempt.instigatorId), attempt);
            }
        }
    }
}
