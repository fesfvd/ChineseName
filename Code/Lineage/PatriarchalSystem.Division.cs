using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static partial class PatriarchalSystem
{
    private sealed class House
    {
        internal KinNode ancestor;
        internal int generation;
        internal readonly List<Actor> members = new List<Actor>();
    }

    private static int SplitHouses(Clan clan, Actor requested, bool single, out Actor newChief)
    {
        newChief = null;
        if (!Config.EnableBranchSplit || !LineageLedger.WorldReady || LineageLedger.ReadOnly || !IsUsableClan(clan)) return 0;
        Actor chief = clan.getChief();
        if (chief?.data == null || chief.clan != clan || !chief.isAlive() || IsActingChief(clan, chief))
        {
            ReportNoSplit(clan, "宗子空位或摄理");
            return 0;
        }
        ResolveClanLaws(clan, chief, out var gender, out var descent);
        var members = ClanMembershipService.CollectMembers(clan);
        if (members.Count <= LineageRules.HOUSE_MIN_MEMBERS)
        {
            ReportNoSplit(clan, "旁房人数不足");
            return 0;
        }
        var repository = LineageLedger.Houses;
        long founder = clan.data.founder_actor_id;
        var houses = new SortedDictionary<long, House>();
        foreach (var member in members)
        {
            long id = member.getID();
            if (id == chief.getID()) continue;
            var path = repository.Prove(chief.getID(), id, descent);
            if (path.Kind != RelationKind.Collateral || path.DownDepth < 1) continue;
            var origin = repository.Prove(founder, id, descent);
            if (origin.Kind != RelationKind.Direct || !AdoptionCore.ResolveHouse(origin.DownDepth, path.DownDepth,
                out int offset, out int generation)) continue;
            long ancestorId = origin.Path[offset];
            if (ancestorId != path.Path[path.UpDepth + 1] || !repository.Graph.TryGet(ancestorId, out var ancestor)) continue;
            if (!houses.TryGetValue(ancestorId, out var house))
                houses.Add(ancestorId, house = new House { ancestor = ancestor });
            house.members.Add(member);
            house.generation = Math.Max(house.generation, generation);
        }

        KingshipFacts kings = null;
        int count = 0;
        string reason = "缺少满五世且可独立的旁房";
        foreach (var house in houses.Values)
        {
            if (requested != null && !house.members.Contains(requested)) continue;
            if (house.members.Count < LineageRules.HOUSE_MIN_MEMBERS || house.generation < Config.BranchSplitGeneration) continue;
            var ids = new HashSet<long>();
            var couples = new HashSet<long>();
            foreach (var actor in house.members)
            {
                ids.Add(actor.getID());
                var spouse = actor.lover;
                if (spouse?.lover == actor && spouse.isAlive() && actor.city != null && actor.city == spouse.city)
                    couples.Add(Math.Min(actor.getID(), spouse.getID()));
            }
            bool next = false;
            bool complete = true;
            foreach (var actor in house.members)
            {
                if (actor.clan != clan || !actor.isAlive() || actor.isRekt()) complete = false;
                foreach (long child in repository.LegalChildren(actor.getID(), descent))
                    if (ids.Contains(child)) next = true;
            }
            // 双系重叠、失证和首任以外的其他活支均在动族籍之前核齐。
            foreach (long id in repository.LegalDescendants(house.ancestor.id, descent, -1))
                if (World.world.units.get(id) is Actor relative && relative.clan == clan && relative.isAlive() && !ids.Contains(id))
                    complete = false;
            bool ready = complete && ClanBranchPlanner.Ready(house.generation, Config.BranchSplitGeneration, ids.Count,
                LineageRules.HOUSE_MIN_MEMBERS, couples.Count, LineageRules.HOUSE_MIN_FAMILIES, next);
            if (!ready) continue;
            var first = FirstHouseChief(clan, house, gender, descent);
            if (first?.kingdom == null || house.members.Exists(member => member == chief ||
                repository.IsLegalDescendant(chief.getID(), member.getID(), descent) ||
                repository.IsLegalDescendant(member.getID(), chief.getID(), descent))) continue;
            var remaining = members.FindAll(actor => !ids.Contains(actor.getID()));
            long heir = PreviewFirstHeir(clan, chief, gender, descent, members);
            var heirPath = heir > 0 ? repository.Prove(chief.getID(), heir, descent).Path : null;
            kings ??= CollectKingshipFacts();
            var decision = PatriarchalConstitution.DecideClanSplit(new ClanSplitRequest
            {
                CandidateRelation = RelationKind.Collateral, HouseKnown = true, HouseAncestorId = house.ancestor.id,
                HouseGeneration = house.generation, Threshold = Config.BranchSplitGeneration, HouseReady = ready,
                OriginReady = PreviewFirstHeir(clan, chief, gender, descent, remaining) > 0,
                CandidateFemale = first.data.sex == ActorSex.Female,
                CandidateOnChiefLine = ids.Contains(chief.getID()) || repository.IsLegalDescendant(house.ancestor.id, chief.getID(), descent),
                CandidateOnKingshipLine = house.members.Exists(actor => IsOnKingshipLine(actor, kings)),
                CandidateOnHeirLine = Config.EnableHeirPresumptionProtection && heir > 0 &&
                    house.members.Exists(actor => AdoptionCore.IsOnHeirLine(actor.getID(), heir, heirPath,
                        repository.IsLegalDescendant(heir, actor.getID(), descent)))
            });
            if (decision.Kind != ClanSplitDecisionKind.Split) { reason = decision.Reason; continue; }
            if (!ClanBranchEffects.Split(clan, first, house.ancestor, house.members))
            {
                reason = "建小宗失败";
                break;
            }
            newChief = first;
            count++;
            if (single) break;
            members = ClanMembershipService.CollectMembers(clan);
        }
        if (count == 0) ReportNoSplit(clan, reason);
        return count;
    }

    private static Actor FirstHouseChief(Clan clan, House house, GenderLaw gender, DescentLaw descent)
    {
        var eligible = house.members.FindAll(actor => actor.isAdult() && actor.data.sex == ActorSex.Male &&
            PoliticalEligibility.CanHoldOffice(actor) && SuccessionKernel.SexAllowed(false, gender));
        var ancestor = eligible.Find(actor => actor.getID() == house.ancestor.id);
        if (ancestor != null) return ancestor;
        var candidates = new List<ChiefCandidate>();
        CollectClanPools(clan, house.ancestor.id, gender, descent, candidates, new List<ActingPick>(), eligible);
        var decision = SuccessionKernel.SelectChief(new ChiefRequest { PreviousId = house.ancestor.id,
            Gender = gender, Descent = descent, Candidates = candidates, ActingCandidates = new List<long>() });
        return decision.Outcome == ChiefOutcome.Chief ? World.world.units.get(decision.ChiefId) : null;
    }

    internal static void InstallBranchChief(Clan branch, Actor first)
    {
        ChiefTransfers[branch.getID()] = new ChiefDecision { Outcome = ChiefOutcome.Chief, ChiefId = first.getID() };
        try { branch.setChief(first); }
        finally { ChiefTransfers.Remove(branch.getID()); }
    }
}
