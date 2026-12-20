using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using HarmonyLib;

namespace Chinese_Name.lineage;

/// <summary>分宗抽签和仕宦随行各自决定迁户对象，共用整户安置。</summary>
internal static class ClanBranchMigration
{
    internal static bool Applying { get; private set; }
    private static readonly SortedSet<(double Due, long ChiefId)> Reunions = new();
    private static readonly HashSet<long> QueuedChiefs = new();
    private static readonly Dictionary<long, HashSet<long>> WaitingForCountry = new();
    private static readonly Dictionary<long, long> WaitingCityByChief = new();

    internal static void ResetReunions()
    {
        Reunions.Clear();
        QueuedChiefs.Clear();
        WaitingForCountry.Clear();
        WaitingCityByChief.Clear();
    }

    // 家主已在任地。原城可能只剩未成年子女，不能套用分宗时原城须有成年人的条件。
    internal static void FollowOffice(Actor head, City source, City target)
    {
        if (source == target || source?.data == null || target?.data == null ||
            !LineageLedger.WorldReady || LineageLedger.ReadOnly || Applying ||
            source.kingdom == null || source.kingdom != target.kingdom) return;
        try
        {
            if (!ClanResidenceService.IsLocalOffice(head, target)) return;
            Actor spouse = head.lover;
            if (spouse?.data == null || spouse.city != source || !spouse.isAlive()) spouse = null;
            var dependents = new List<Actor>();
            if (spouse != null) dependents.Add(spouse);
            long headId = head.getID();
            bool IsParent(long id) => id == headId || (spouse != null && id == spouse.getID());
            foreach (Actor child in source.units)
            {
                if (child?.data == null || child == spouse || child.city != source || !child.isAlive() || child.isAdult()) continue;
                long first = child.data.parent_id_1;
                long second = child.data.parent_id_2;
                if (!IsParent(first) && !IsParent(second)) continue;
                // 有在世的另一位监护人时，整户留居，避免拆散孩子和监护人。
                long other = IsParent(first) ? second : first;
                if (other > 0 && !IsParent(other) && World.world.units.get(other)?.isAlive() == true) return;
                dependents.Add(child);
            }
            if (dependents.Count > 0) ClanMigrationHousing.Move(dependents, source, target);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("[CN_Lineage] 仕宦家属随迁异常：" + e.Message);
        }
    }

    internal static void Settle(Clan branch, Actor founder)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || branch?.data == null || founder?.data == null ||
            founder.clan != branch) return;
        ClanRecord record = LineageLedger.FindClan(branch.getID());
        long firstChief = record?.firstChiefId ?? -1L;
        if ((firstChief > 0 ? firstChief : branch.data.founder_actor_id) != founder.getID()) return;
        if (record == null || record.foundedYear != Date.getCurrentYear() || record.locality.migrationYear >= 0) return;
        var history = record.locality;
        int year = Date.getCurrentYear();
        history.migrationYear = year;
        int roll = UnityEngine.Random.Range(0, 100);
        history.migrationRoll = roll;
        history.migrationResult = "Stayed";
        City source = founder.city;
        if (source?.data == null || source.kingdom == null || roll < LineageRules.BRANCH_STAY_PERCENT) return;
        try
        {
            using var observation = ClanResidenceService.Batch();
            Actor servingChief = firstChief > 0 && InMilitaryService(founder) && !founder.isKing() && !founder.isCityLeader()
                ? founder : null;
            List<List<Actor>> households = Households(source, branch, servingChief);
            List<Actor> first = households.Find(x => x.Contains(founder));
            if (first == null) { history.migrationResult = "ProtectedHousehold"; return; }
            bool awaitingChief = servingChief != null;
            List<Actor> travelers = awaitingChief ? first.FindAll(actor => actor != founder) : first;
            bool neighbour = roll < LineageRules.BRANCH_STAY_PERCENT + LineageRules.BRANCH_NEIGHBOUR_PERCENT;
            var adjacent = AccessTools.Field(typeof(City), "neighbours_cities").GetValue(source) as HashSet<City>;
            var destinations = new List<City>();
            var seen = new HashSet<long>();
            IEnumerable<City> candidates = adjacent == null ? Array.Empty<City>() : neighbour ? adjacent : World.world.cities.list;
            foreach (City city in candidates)
            {
                if (city?.data == null || city == source || city.kingdom != source.kingdom || city.isRekt() ||
                    (!neighbour && adjacent.Contains(city))) continue;
                if (seen.Add(city.getID())) destinations.Add(city);
            }
            destinations.Sort((a, b) => a.getID().CompareTo(b.getID()));
            City target = null;
            while (destinations.Count > 0)
            {
                int index = UnityEngine.Random.Range(0, destinations.Count);
                City candidate = destinations[index];
                if (ClanMigrationHousing.Move(travelers, source, candidate, out bool planned)) { target = candidate; break; }
                if (planned) { history.migrationResult = "Failed"; return; }
                int last = destinations.Count - 1;
                destinations[index] = destinations[last];
                destinations.RemoveAt(last);
            }
            if (target == null) { history.migrationResult = "NoDestination"; return; }
            int moved = 0, families = 0;
            if (awaitingChief)
            {
                var reunion = new ClanFamilyReunion { cityId = target.getID() };
                foreach (Actor member in travelers) reunion.familyIds.Add(member.getID());
                history.pendingReunion = reunion;
            }
            moved += travelers.Count;
            families++;
            history.migrationResult = "Moved";
            var fact = new ClanLocalEvent { year = year, kind = "Migration", fromCityId = source.getID(),
                fromCityName = source.name, cityId = target.getID(), cityName = target.name, people = moved, households = families,
                chiefName = awaitingChief ? founder.getName() : null };
            history.events.Add(fact);
            foreach (List<Actor> household in households)
            {
                if (household == first || UnityEngine.Random.Range(0, 100) >= LineageRules.BRANCH_HOUSEHOLD_FOLLOW_PERCENT) continue;
                if (!ClanMigrationHousing.Move(household, source, target)) continue;
                moved += household.Count;
                families++;
                fact.people = moved;
                fact.households = families;
            }
        }
        catch (Exception e)
        {
            if (history.migrationResult != "Moved") history.migrationResult = "Failed";
            ModClass.LogWarning("[CN_Lineage] 分宗迁户保留已完成事实：" + e);
        }
    }

    internal static void QueueReunion(Actor chief)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || chief?.data == null || !chief.isAlive() ||
            chief.clan?.data == null || InMilitaryService(chief)) return;
        long id = chief.getID();
        ClanRecord record = LineageLedger.FindClan(chief.clan.getID());
        if (record?.firstChiefId == id && record.locality.pendingReunion != null)
            ScheduleReunion(id, World.world.getCurWorldTime());
    }

    internal static void RestoreReunions()
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        foreach (ClanRecord record in LineageLedger.Clans())
            if (record.locality.pendingReunion != null)
                QueueReunion(World.world.units.get(record.firstChiefId));
    }

    internal static void EndReunion(Actor chief, Clan priorClan)
    {
        if (chief?.data == null || priorClan?.data == null) return;
        ClanRecord record = LineageLedger.FindClan(priorClan.getID());
        if (record?.firstChiefId != chief.getID() || record.locality.pendingReunion == null) return;
        StopWaitingForCountry(chief.getID());
        record.locality.pendingReunion = null;
    }

    internal static void ReunionChiefCountryChanged(Actor actor)
    {
        if (WaitingCityByChief.Count > 0 && actor?.data != null && WaitingCityByChief.ContainsKey(actor.getID())) QueueReunion(actor);
    }

    internal static void ReunionCityCountryChanged(City city)
    {
        if (WaitingForCountry.Count == 0 || city?.data == null || !WaitingForCountry.Remove(city.getID(), out var chiefs)) return;
        double now = World.world.getCurWorldTime();
        foreach (long id in chiefs)
        {
            WaitingCityByChief.Remove(id);
            ScheduleReunion(id, now);
        }
    }

    internal static void ReunionFamilyMoved(Actor actor, City priorCity)
    {
        if (WaitingForCountry.Count == 0 || actor?.data == null || priorCity?.data == null ||
            !WaitingForCountry.TryGetValue(priorCity.getID(), out var chiefs)) return;
        foreach (long id in chiefs)
        {
            Actor chief = World.world.units.get(id);
            if (chief?.clan?.data == null) continue;
            ClanRecord record = LineageLedger.FindClan(chief.clan.getID());
            if (record?.locality.pendingReunion?.familyIds?.Contains(actor.getID()) == true)
                ScheduleReunion(id, World.world.getCurWorldTime());
        }
    }

    private static void StopWaitingForCountry(long chiefId)
    {
        if (WaitingCityByChief.Remove(chiefId, out long cityId) && WaitingForCountry.TryGetValue(cityId, out var chiefs) &&
            chiefs.Remove(chiefId) && chiefs.Count == 0)
            WaitingForCountry.Remove(cityId);
    }

    private static void ScheduleReunion(long id, double due)
    {
        if (QueuedChiefs.Add(id)) Reunions.Add((due, id));
    }

    internal static void ProcessReunion()
    {
        if (Reunions.Count == 0 || Applying || !LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        var next = Reunions.Min;
        double now = World.world.getCurWorldTime();
        if (next.Due > now) return;
        Reunions.Remove(next);
        QueuedChiefs.Remove(next.ChiefId);
        StopWaitingForCountry(next.ChiefId);

        Actor chief = World.world.units.get(next.ChiefId);
        if (chief?.data == null || !chief.isAlive() || chief.clan?.data == null) return;
        ClanRecord record = LineageLedger.FindClan(chief.clan.getID());
        ClanFamilyReunion reunion = record?.locality.pendingReunion;
        if (record?.firstChiefId != next.ChiefId || reunion == null) return;
        if (InMilitaryService(chief)) return;

        City target = World.world.cities.get(reunion.cityId);
        Actor relative = null;
        if (target?.data != null && !target.isRekt() && reunion.familyIds != null)
            foreach (long id in reunion.familyIds)
            {
                Actor member = World.world.units.get(id);
                if (member?.city != target || !member.isAlive()) continue;
                relative = member;
                break;
            }
        if (relative == null)
        {
            record.locality.pendingReunion = null;
            return;
        }

        City source = chief.city;
        if (source != target && (chief.kingdom == null || chief.kingdom != target.kingdom))
        {
            if (!WaitingForCountry.TryGetValue(reunion.cityId, out var chiefs))
                WaitingForCountry[reunion.cityId] = chiefs = new HashSet<long>();
            chiefs.Add(next.ChiefId);
            WaitingCityByChief[next.ChiefId] = reunion.cityId;
            return;
        }
        if (Protected(chief) || (source != target && !ClanMigrationHousing.JoinFamily(chief, relative)))
        {
            // 只复查受阻的团聚。60 个世界时间单位为一年。
            ScheduleReunion(next.ChiefId, now + 5);
            return;
        }
        record.locality.pendingReunion = null;
        record.locality.events.Add(new ClanLocalEvent { year = Date.getCurrentYear(), kind = "Reunion",
            fromCityId = source?.getID() ?? -1L, fromCityName = source?.name, cityId = target.getID(), cityName = target.name,
            chiefName = chief.getName(), people = 1 });
    }

    internal static List<List<Actor>> Households(City city, Clan branch, Actor servingChief = null)
    {
        var people = new Dictionary<long, Actor>();
        foreach (Actor actor in city.units)
            if (actor?.data != null && actor.isAlive() && actor.city == city) people[actor.getID()] = actor;
        var links = new Dictionary<long, HashSet<long>>();
        void AddLink(long a, long b)
        {
            if (!people.ContainsKey(b)) return;
            if (!links.TryGetValue(a, out var from)) links[a] = from = new HashSet<long>();
            if (!links.TryGetValue(b, out var to)) links[b] = to = new HashSet<long>();
            from.Add(b);
            to.Add(a);
        }
        foreach (Actor actor in people.Values)
        {
            if (actor.lover?.data != null) AddLink(actor.getID(), actor.lover.getID());
            if (actor.isAdult()) continue;
            AddLink(actor.getID(), actor.data.parent_id_1);
            AddLink(actor.getID(), actor.data.parent_id_2);
        }
        var result = new List<List<Actor>>();
        var visited = new HashSet<long>();
        var ordered = new List<long>();
        var queue = new Queue<long>();
        // 只展开连着本支族人的户，保留原来按户内最小人物编号的次序。
        foreach (Actor actor in people.Values)
            if (actor.clan == branch && visited.Add(actor.getID())) queue.Enqueue(actor.getID());
        while (queue.Count > 0)
        {
            long id = queue.Dequeue();
            ordered.Add(id);
            EnqueueNeighbours(id);
        }
        ordered.Sort();
        visited.Clear();
        foreach (long id in ordered)
        {
            if (!visited.Add(id)) continue;
            var family = new List<Actor>();
            queue.Enqueue(id);
            bool adult = false, safe = true;
            while (queue.Count > 0)
            {
                long next = queue.Dequeue();
                Actor actor = people[next]; family.Add(actor);
                bool grown = actor.isAdult();
                adult |= grown;
                if (safe)
                {
                    safe = (actor == servingChief || !Protected(actor)) &&
                        (grown || (!HasOutsideParent(actor.data.parent_id_1) && !HasOutsideParent(actor.data.parent_id_2)));
                }
                EnqueueNeighbours(next);
            }
            if (adult && safe && (servingChief == null || !family.Contains(servingChief) || CanSettleBeforeChief(family, servingChief)))
                result.Add(family);
        }
        return result;

        void EnqueueNeighbours(long id)
        {
            if (!links.TryGetValue(id, out var neighbours)) return;
            foreach (long other in neighbours) if (visited.Add(other)) queue.Enqueue(other);
        }

        bool HasOutsideParent(long id)
        {
            if (id < 0 || people.ContainsKey(id)) return false;
            Actor parent = World.world.units.get(id);
            return parent?.data != null && parent.isAlive();
        }
    }

    private static bool CanSettleBeforeChief(List<Actor> family, Actor chief)
    {
        Actor spouse = chief.lover;
        if (spouse == null || spouse.lover != chief || !spouse.isAdult() || !family.Contains(spouse)) return false;
        long spouseId = spouse.getID();
        foreach (Actor child in family)
        {
            if (child == chief || child == spouse) continue;
            if (child.isAdult() || (child.data.parent_id_1 != spouseId && child.data.parent_id_2 != spouseId)) return false;
        }
        return true;
    }

    private static bool InMilitaryService(Actor actor) => actor.army != null || actor.isWarrior() || MilitaryOfficerService.IsCurrent(actor);

    internal static bool Protected(Actor actor) => actor == null || !actor.isAlive() || actor.isKing() ||
        actor.isCityLeader() || InMilitaryService(actor) || actor.isFighting();

    internal static void ApplyHousehold(Action apply)
    {
        Applying = true;
        try { apply(); }
        finally { Applying = false; }
    }
}
