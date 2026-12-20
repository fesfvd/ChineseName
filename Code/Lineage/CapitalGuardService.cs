using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.traits;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>京师直属军按忠心选任都尉，在军团串行安全点从首都补兵。</summary>
internal static class CapitalGuardService
{
    private static object _world;
    private static int _lastYear = -1;
    private static double _nextRefill;
    private static readonly Dictionary<Kingdom, Army> ObservedGuards = new();

    internal static bool IsArmy(Army army)
    {
        if (army?.data == null || army.isRekt() || !army.isAlive()) return false;
        City city = army.getCity();
        return city?.data != null && !city.isRekt() && city.army == army &&
            city.kingdom?.capital == city && ArmyAffiliationService.ReadKingdom(army) == city.kingdom;
    }

    // setKingdom 的回调早于职业资产初始化；原版职业标记在该阶段已可安全读取。
    internal static bool IsMember(Actor actor) => actor?.data != null && actor.isAlive() && !actor.isRekt() &&
        actor.is_profession_warrior && IsArmy(actor.army) && actor.kingdom == actor.army.getCity().kingdom;

    internal static Actor Choose(Army army, bool excludeIncumbent = false)
    {
        using (RuntimePerformance.Measure("Officers.CapitalGuardChoose"))
            return ChooseMeasured(army, excludeIncumbent);
    }

    private static Actor ChooseMeasured(Army army, bool excludeIncumbent)
    {
        if (!IsArmy(army)) return null;
        City capital = army.getCity();
        Kingdom kingdom = capital.kingdom;
        Actor incumbent = excludeIncumbent ? null : MilitaryOfficerService.CurrentInArmy(army);
        Actor best = incumbent;
        LocalOfficeLoyaltyBreakdown? current = incumbent == null ? null :
            LocalOfficeLoyaltyService.ReadCandidate(capital, incumbent, null);
        // 缺证现任没有可据以证明严格胜出的对手，保留其真实任期。
        if (incumbent != null && current?.Known != true) return incumbent;
        int bestLoyalty = current?.Total ?? 0;
        if (incumbent != null) MilitaryOfficerService.RefreshStats(incumbent);
        List<Actor> tied = null;
        int candidateCount = 0;
        foreach (Actor candidate in Candidates(kingdom, army))
        {
            candidateCount++;
            if (candidate == incumbent || excludeIncumbent && candidate == army.getCaptain() ||
                !Eligible(candidate, army)) continue;
            LocalOfficeLoyaltyBreakdown? loyalty = LocalOfficeLoyaltyService.ReadCandidate(capital, candidate,
                LineageLedger.HasLordship(candidate.getID()) || LineageLedger.HasGeneralship(candidate.getID()) ? null : false);
            if (loyalty?.Total is not int score) continue;
            MilitaryOfficerService.RefreshStats(candidate);
            float command = candidate.stats["warfare"];
            if (float.IsNaN(command) || float.IsInfinity(command) || command < 0) continue;
            // 只比较最后领先的一组。保留首次出现顺序，缺载军功时仍按原顺序两两裁决。
            if (best != null)
            {
                int order = CapitalGuardSelectionCore.CompareAbility(score, command, bestLoyalty, best.stats["warfare"]);
                if (order > 0) continue;
                if (order == 0)
                {
                    tied ??= new List<Actor>();
                    tied.Add(candidate);
                    continue;
                }
            }
            tied?.Clear();
            best = candidate;
            bestLoyalty = score;
        }
        RuntimePerformance.Count("Officers.CapitalGuardCandidates", candidateCount);
        if (tied == null || tied.Count == 0) return best;
        Dictionary<long, double> merits;
        using (RuntimePerformance.Measure("Officers.CapitalGuardMerits"))
            merits = ReadMerits(kingdom, best, tied);
        RuntimePerformance.Count("Officers.CapitalGuardMeritReads");
        foreach (Actor candidate in tied)
            if (CapitalGuardSelectionCore.CompareTies(Merit(merits, candidate), candidate.getID(),
                Merit(merits, best), best.getID(), incumbent?.getID() ?? -1) < 0) best = candidate;
        return best;
    }

    private static IEnumerable<Actor> Candidates(Kingdom kingdom, Army army)
    {
        var seen = new HashSet<Actor>();
        foreach (Actor member in army.units)
            if (seen.Add(member)) yield return member;
        foreach (City city in kingdom.getCities())
        {
            Actor officer = MilitaryOfficerService.Current(city);
            if (officer != null && seen.Add(officer)) yield return officer;
        }
        if (kingdom.data.royal_clan_id <= 0) yield break;
        Clan royal = KinUtils.LoadClan(kingdom.data.royal_clan_id);
        if (royal == null || royal.isRekt()) yield break;
        foreach (Actor relative in royal.units)
            if (seen.Add(relative)) yield return relative;
    }

    private static bool Eligible(Actor actor, Army guard)
    {
        Kingdom owner = guard.getCity().kingdom;
        if (actor?.data == null || !actor.isAlive() || actor.isRekt() || actor.kingdom != owner ||
            !PoliticalEligibility.CanHoldOffice(actor) || actor.isBaby() || actor == owner.king ||
            LineageLedger.HasOfficeRetirement(actor.getID(), true) || actor.army?.isLocked() == true ||
            LocalOfficeTerm.Avoids(actor, guard.getCity())) return false;
        return actor.army == guard && actor.isWarrior() ||
            MilitaryOfficerService.IsCurrent(actor) && actor.army.getCity()?.army == actor.army ||
            KinUtils.IsRoyalClanOf(owner, actor.clan);
    }

    private static Dictionary<long, double> ReadMerits(Kingdom kingdom, Actor first, List<Actor> tied)
    {
        if (!LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country) || country.Current() == null)
            return new Dictionary<long, double>();
        var actors = new HashSet<long> { first.getID() };
        foreach (Actor candidate in tied) actors.Add(candidate.getID());
        return LingyanGalleryReport.MilitaryScores(kingdom.getID(), country.Current().index, actors);
    }

    private static double? Merit(Dictionary<long, double> scores, Actor actor) =>
        scores.TryGetValue(actor.getID(), out double score) ? score : null;

    private static readonly ConditionalWeakTable<ArmyData, BlockedAppointment> Blocked = new();

    private sealed class BlockedAppointment
    {
        internal object World;
        internal long CityId, KingdomId, IncumbentId, CandidateId;
        internal string Reason;
    }

    internal static void ClearBlockedAppointment(Army army) => Blocked.Remove(army.data);

    internal static bool PrepareAppointment(Army army, Actor candidate, bool relocateIncumbent = true) =>
        PrepareAppointment(army, candidate, out _, relocateIncumbent);

    internal static bool PrepareAppointment(Army army, Actor candidate, out string blockedReason, bool relocateIncumbent = true)
    {
        blockedReason = null;
        if (army?.data == null || candidate?.data == null) return false;
        if (candidate.army == army)
        {
            ClearBlockedAppointment(army);
            return true;
        }
        if (!IsArmy(army)) blockedReason = "guard-changed";
        else if (!Eligible(candidate, army)) blockedReason = "candidate-ineligible";
        else if (army.isLocked()) blockedReason = "guard-locked";
        else if (World.world?.armies?.isUnitsDirty() != false) blockedReason = "roster-pending";
        Actor incumbent = MilitaryOfficerService.CurrentInArmy(army);
        Actor outgoing = blockedReason == null && relocateIncumbent ? incumbent : null;
        Army destination = outgoing == null ? null : FindOfficerDestination(army, candidate, outgoing);
        if (outgoing != null && destination == null) blockedReason = "no-outgoing-destination";
        else if (blockedReason == null && Count(army) - (outgoing == null ? 0 : 1) >= army.getCity().getMaxWarriors())
            blockedReason = "guard-full";
        if (blockedReason != null)
        {
            RecordBlockedAppointment(army, incumbent, candidate, blockedReason, !relocateIncumbent);
            return false;
        }
        ClearBlockedAppointment(army);

        // 所有去向、资格与兵额在第一次改任前确认；串行安全点内完成两人的真实交接。
        // setCaptain 的既有挂接负责关闭旧任和登记新任，不在这里另记一份任期。
        var facts = new AppointmentRoster(army.getCity().kingdom);
        if (outgoing != null)
        {
            City receiver = ArmyAffiliationService.ReadRegistryCity(destination);
            army.setCaptain(null, false);
            if (destination.getCaptain() == candidate) destination.setCaptain(null, false);
            MoveMember(outgoing, destination, receiver, facts);
            destination.setCaptain(outgoing, false);
            MilitaryOfficerService.EnsureSchedule(destination);
            MilitaryOfficerIdentity.Sync(outgoing);
        }
        Army previous = candidate.army;
        if (previous?.getCaptain() == candidate) previous.setCaptain(null, false);
        MoveMember(candidate, army, army.getCity(), facts);
        return true;
    }

    // 建军、原版补缺和年度巡检可能连续碰到同一交接。条件每次按实复核，原因变化才另记。
    private static void RecordBlockedAppointment(Army army, Actor incumbent, Actor candidate, string reason, bool retiring)
    {
        City city = army.getCity();
        if (city?.data == null || city.kingdom?.data == null) return;
        long incumbentId = incumbent?.data?.id ?? -1L;
        if (Blocked.TryGetValue(army.data, out BlockedAppointment previous) &&
            ReferenceEquals(previous.World, World.world) && previous.CityId == city.data.id &&
            previous.KingdomId == city.kingdom.data.id && previous.IncumbentId == incumbentId &&
            previous.CandidateId == candidate.data.id && previous.Reason == reason) return;
        ClearBlockedAppointment(army);
        Blocked.Add(army.data, new BlockedAppointment
        {
            World = World.world, CityId = city.data.id, KingdomId = city.kingdom.data.id,
            IncumbentId = incumbentId, CandidateId = candidate.data.id, Reason = reason
        });
        MilitaryOfficerService.LogOfficerReview(army, city, true, incumbent, candidate, "appointment-blocked", retiring, reason);
    }

    private static Army FindOfficerDestination(Army guard, Actor candidate, Actor outgoing)
    {
        if (!Eligible(outgoing, guard)) return null;
        Army source = candidate.army;
        if (MilitaryOfficerService.IsCurrent(candidate) && CanReceiveOfficer(source, guard, candidate, outgoing)) return source;
        Army best = null;
        foreach (Army army in World.world.armies)
        {
            if (!CanReceiveOfficer(army, guard, candidate, outgoing) || MilitaryOfficerService.CurrentInArmy(army) != null) continue;
            if (best == null || army.getID() < best.getID()) best = army;
        }
        return best;
    }

    private static bool CanReceiveOfficer(Army army, Army guard, Actor incoming, Actor outgoing)
    {
        if (army?.data == null || army == guard || army.isRekt() || !army.isAlive() || army.isLocked() ||
            ArmyAffiliationService.ReadKingdom(army) != guard.getCity().kingdom) return false;
        City registry = ArmyAffiliationService.ReadRegistryCity(army);
        if (registry?.data == null || registry.isRekt() || registry.kingdom != guard.getCity().kingdom ||
            LocalOfficeTerm.Avoids(outgoing, registry)) return false;
        int afterDeparture = Count(army) - (incoming.army == army ? 1 : 0);
        return afterDeparture < registry.getMaxWarriors();
    }

    internal static void ReviewInitial(Army army)
    {
        if (!IsArmy(army)) return;
        Actor selected = Choose(army);
        if (selected == null || selected == army.getCaptain() || !PrepareAppointment(army, selected)) return;
        army.setCaptain(selected, false);
    }

    internal static void Update()
    {
        if (World.world?.armies == null || !LineageLedger.WorldReady || !MilitaryAiCompat.CanChooseOfficers) return;
        if (!ReferenceEquals(_world, World.world))
        {
            _world = World.world;
            _lastYear = -1;
            _nextRefill = 0;
            ObservedGuards.Clear();
        }
        bool newYear = Date.getCurrentYear() != _lastYear;
        if (newYear) _lastYear = Date.getCurrentYear();
        double now = World.world.getCurWorldTime();
        if (!newYear && now < _nextRefill) return;
        _nextRefill = now + 3;
        foreach (Kingdom kingdom in World.world.kingdoms)
        {
            Army guard = kingdom.capital?.army;
            if (!IsArmy(guard)) continue;
            bool changed = !ObservedGuards.TryGetValue(kingdom, out Army previous) || previous != guard;
            ObservedGuards[kingdom] = guard;
            if (changed)
            {
                CapitalGuardIdentity.SyncMembers(previous);
                CapitalGuardIdentity.SyncMembers(guard);
                MilitaryOfficerService.EnsureSchedule(guard);
            }
            if (newYear || changed || Count(guard) < kingdom.capital.getMaxWarriors()) Refill(guard);
        }
    }

    private static int Count(Army army)
    {
        int count = 0;
        foreach (Actor member in ArmyHistoryService.ActiveMembers(army))
            if (member.army == army) count++;
        return count;
    }

    private static bool RegisteredWarrior(Actor actor, City city) => actor?.data != null &&
        actor.city == city && actor.kingdom == city.kingdom && actor.isAlive() && !actor.isRekt() && actor.isWarrior();

    // 两名都尉可能先后换城，按同一份在册人数即时更新双方占额。
    private sealed class AppointmentRoster
    {
        private readonly Dictionary<City, int> _registered = new();

        internal AppointmentRoster(Kingdom owner)
        {
            foreach (Actor actor in owner.units)
            {
                City city = actor?.city;
                if (city == null || !RegisteredWarrior(actor, city) || actor.kingdom != owner) continue;
                _registered[city] = Count(city) + 1;
            }
        }

        private int Count(City city) => city != null && _registered.TryGetValue(city, out int count) ? count : 0;

        internal void Moved(City source, City target, bool wasWarrior)
        {
            if (wasWarrior && source != null && source != target) _registered[source] = Math.Max(0, Count(source) - 1);
            if (!wasWarrior || source != target) _registered[target] = Count(target) + 1;
            target.status.warriors_current = Count(target);
            if (source != null && source != target) source.status.warriors_current = Count(source);
        }
    }

    private static void Refill(Army guard)
    {
        City capital = guard.getCity();
        foreach (Actor member in ArmyHistoryService.ActiveMembers(guard)) FillEquipment(member, capital);
        if (capital.isLocked() || guard.isLocked() || World.world.armies.isUnitsDirty()) return;
        int registered = 0;
        int localMembers = 0;
        var pending = new List<Actor>();
        foreach (Actor actor in capital.units)
        {
            if (!RegisteredWarrior(actor, capital)) continue;
            registered++;
            if (actor.army == guard) localMembers++;
            else if (actor.army == null) pending.Add(actor);
        }
        // 原版征兵看全城在册战士。待编人员归队时只改变军籍，已经占用的城市兵额保持原数。
        capital.status.warriors_current = registered;
        int otherArmyResidents = registered - localMembers - pending.Count;
        int openings = capital.getMaxWarriors() - otherArmyResidents - Math.Max(Count(guard), localMembers);
        if (openings <= 0 || pending.Count == 0) return;
        IEnumerable<Actor> selected = pending;
        if (pending.Count > openings)
            selected = pending.OrderByDescending(SelectionPower).ThenBy(actor => actor.getID()).Take(openings);
        foreach (Actor recruit in selected)
        {
            recruit.setArmy(guard);
            SyncMember(recruit, null, capital);
        }
    }

    private static decimal? SelectionPower(Actor actor)
    {
        MilitaryOfficerService.RefreshStats(actor);
        return SoldierStrength.TryRead(actor, true, out decimal power) ? power : null;
    }

    internal static bool HasOfficerOpening(Army army, City city)
    {
        int capacity = city.getMaxWarriors();
        if (Count(army) >= capacity) return false;
        int registered = 0;
        foreach (Actor actor in city.units)
            if (RegisteredWarrior(actor, city) && ++registered >= capacity) return false;
        return true;
    }

    internal static void TransferOfficer(Actor actor, Army destination, City city) =>
        MoveMember(actor, destination, city, new AppointmentRoster(city.kingdom));

    // 原版补缺与年度调任均在换城后才 setCaptain，原居只供当次任命回调消费。
    private static readonly ConditionalWeakTable<ArmyData, OfficerTransfer> OfficerTransfers = new();

    private sealed class OfficerTransfer
    {
        internal ActorData Officer;
        internal City Source;
        internal City Target;
        internal double Time;
    }

    internal static void FinishTransfer(Army army, bool fromLoad)
    {
        if (!OfficerTransfers.TryGetValue(army.data, out OfficerTransfer transfer)) return;
        OfficerTransfers.Remove(army.data);
        if (fromLoad || army.getCaptain()?.data != transfer.Officer || army.getCity() != transfer.Target ||
            World.world.getCurWorldTime() != transfer.Time) return;
        ClanBranchMigration.FollowOffice(army.getCaptain(), transfer.Source, transfer.Target);
    }

    private static void MoveMember(Actor actor, Army destination, City city, AppointmentRoster facts)
    {
        Army previous = actor.army;
        City sourceCity = actor.city;
        bool wasWarrior = actor.isWarrior();
        if (!wasWarrior) city.makeWarrior(actor);
        actor.setArmy(destination);
        if (actor.city != city) actor.joinCity(city);
        if (actor.army != destination || actor.city != city)
            throw new InvalidOperationException("都尉军籍交接未完成：" + actor.getID());
        facts.Moved(sourceCity, city, wasWarrior);
        SyncMember(actor, previous, city);
        OfficerTransfers.Remove(destination.data);
        if (sourceCity != null && sourceCity != city)
            OfficerTransfers.Add(destination.data, new OfficerTransfer
            {
                Officer = actor.data, Source = sourceCity, Target = city, Time = World.world.getCurWorldTime()
            });
    }

    private static void SyncMember(Actor actor, Army previous, City city)
    {
        CapitalGuardIdentity.Sync(actor);
        MilitaryOfficerIdentity.Sync(actor);
        MilitaryCommandService.MembershipChanged(actor, previous);
        FillEquipment(actor, city);
    }

    private static void FillEquipment(Actor actor, City capital)
    {
        foreach (EquipmentType type in Enum.GetValues(typeof(EquipmentType)))
            if (actor.equipment.getSlot(type).isEmpty()) City.giveItem(actor, capital.getEquipmentList(type), capital);
    }
}
