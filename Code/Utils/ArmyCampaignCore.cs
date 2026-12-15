using System;
using System.Collections.Generic;
using System.Linq;

namespace Chinese_Name.utils;

internal enum ArmyCampaignPriority
{
    CriticalThreat,
    ReliefOrDefense,
    PreventiveDefense,
    MainAttack,
    LocalOpportunity
}

internal enum ArmyCampaignRole { None, Main, Vanguard }

internal enum ArmyCampaignPresence { Present, Travelling, Away }

internal readonly struct ArmyCampaignSoldier
{
    internal readonly long Id;
    internal readonly decimal Strength;
    internal ArmyCampaignSoldier(long id, decimal strength) { Id = id; Strength = Math.Max(0m, strength); }
}

internal readonly struct ArmyCampaignArmy
{
    internal readonly long Id;
    internal readonly long? CurrentTaskId;
    internal readonly IReadOnlyList<ArmyCampaignSoldier> Soldiers;
    internal readonly bool CanStandBy;
    // 只登记军团主力已经实际到位的己方驻点，在途目标不算驻点。
    internal readonly long? StationId;
    // 旧令继续占用军团。只有列入已核实路线时，才计入对应任务的可到场兵力。
    internal readonly long? PendingTaskId;

    internal ArmyCampaignArmy(long id, long? currentTaskId, IReadOnlyList<ArmyCampaignSoldier> soldiers,
        bool canStandBy, long? stationId = null, long? pendingTaskId = null)
    {
        Id = id; CurrentTaskId = currentTaskId; Soldiers = soldiers;
        CanStandBy = canStandBy; StationId = stationId; PendingTaskId = pendingTaskId;
    }
}

internal readonly struct ArmyCampaignRoute
{
    internal readonly long ArmyId;
    internal readonly double TravelTime;
    // 调用方已确认改派的收益足以承担放弃原任务的代价。
    internal readonly bool MayRedirect;
    internal ArmyCampaignRoute(long armyId, double travelTime, bool mayRedirect = false)
    { ArmyId = armyId; TravelTime = travelTime; MayRedirect = mayRedirect; }
}

internal readonly struct ArmyCampaignTask
{
    internal readonly long Id;
    internal readonly ArmyCampaignPriority Priority;
    internal readonly decimal MinimumStrength;
    internal bool Mobilize => Priority == ArmyCampaignPriority.MainAttack;
    internal readonly IReadOnlyList<ArmyCampaignRoute> Routes;
    // 自本轮起算的游戏秒。无有据到达时刻的预防守备使用无穷。
    internal readonly double LatestArrival;
    internal readonly long? DefendedStationId;
    internal readonly decimal StationMinimum;

    internal ArmyCampaignTask(long id, ArmyCampaignPriority priority, decimal minimumStrength,
        IReadOnlyList<ArmyCampaignRoute> routes,
        double latestArrival = double.PositiveInfinity, long? defendedStationId = null, decimal stationMinimum = 0m)
    {
        Id = id; Priority = priority; MinimumStrength = Math.Max(0m, minimumStrength);
        Routes = routes;
        LatestArrival = latestArrival; DefendedStationId = defendedStationId;
        StationMinimum = Math.Max(0m, stationMinimum);
    }
}

internal readonly struct ArmyCampaignAssignment
{
    internal readonly long ArmyId;
    internal readonly long? TaskId;
    internal readonly IReadOnlyList<long> SoldierIds;
    internal readonly bool IsMobileReserve;
    // 本地军继续自卫，但该任务尚未足额；不能作为已完成救援或换防。
    internal readonly bool IsLocalDefense;
    internal readonly bool KeepsPendingOrder;
    internal ArmyCampaignAssignment(long armyId, long? taskId, IReadOnlyList<long> soldierIds,
        bool isMobileReserve, bool isLocalDefense = false, bool keepsPendingOrder = false)
    {
        ArmyId = armyId; TaskId = taskId; SoldierIds = soldierIds;
        IsMobileReserve = isMobileReserve; IsLocalDefense = isLocalDefense;
        KeepsPendingOrder = keepsPendingOrder;
    }
}

internal static class ArmyCampaignCore
{
    internal static bool ShouldWaitForRoute(CampaignRoad road) => road == CampaignRoad.Blocked;

    internal static bool KeepAttackWhileRoutePending(bool currentAttackMatches, CampaignRoad road) =>
        currentAttackMatches && road == CampaignRoad.Pending;

    internal static bool PlanAttackWhileRoutePending(ArmyCampaignPriority priority, CampaignRoad road) =>
        priority == ArmyCampaignPriority.MainAttack && road == CampaignRoad.Pending;

    internal static bool ShouldAssembleAttack(bool hasVanguard, bool alreadyAssembling, bool needsAssembly) =>
        hasVanguard && (alreadyAssembling || needsAssembly);

    internal static bool CanStartAttack(bool attackingSide, bool continuing, bool homeThreatened, bool objectiveVisible) =>
        attackingSide || !homeThreatened && (continuing || objectiveVisible);

    internal static decimal CurrentPower(decimal strength, int remaining, int maximum) => maximum > 0
        ? strength * Math.Min(maximum, Math.Max(0, remaining)) / maximum : 0m;

    internal static decimal AttackRequirement(decimal observed, decimal departure) =>
        observed > 0 ? observed + .01m : departure;

    internal static bool RequiresRecovery(decimal current, decimal departure, decimal required, bool contact) =>
        current < required && (contact || current < departure);

    internal static long? SelectVanguard(
        IReadOnlyList<(long ArmyId, decimal Strength, double TravelTime)> assigned, long? continuing)
    {
        if (assigned.Count < 2) return null;
        if (continuing.HasValue && assigned.Any(army => army.ArmyId == continuing.Value)) return continuing;
        return assigned.OrderBy(army => army.TravelTime).ThenByDescending(army => army.Strength)
            .ThenBy(army => army.ArmyId).First().ArmyId;
    }

    internal static bool VanguardAdvanced(int distanceFromAssembly, int distanceToObjective, bool reachedObjective) =>
        distanceFromAssembly > 2 || distanceToObjective <= 2 || reachedObjective;

    internal static bool LeaveAssembly(ArmyCampaignRole role, bool formationReady, bool vanguardAdvanced) =>
        formationReady && (role == ArmyCampaignRole.Vanguard || vanguardAdvanced);

    internal static bool CanRendezvous<TTask>(TTask task, TTask leadTask, ArmyCampaignRole leadRole,
        bool leadCurrent, bool sameRallyPoint) => leadCurrent && sameRallyPoint &&
        leadRole == ArmyCampaignRole.Vanguard && EqualityComparer<TTask>.Default.Equals(task, leadTask);

    internal static bool ArrivedAtRally(int? assignedPoint, int? sharedPoint, bool formationReady, bool leadReady) =>
        sharedPoint.HasValue && assignedPoint == sharedPoint && formationReady && leadReady;

    internal static ArmyCampaignPresence ReadPresence(bool engaged, bool formationArrived, bool memberAtFront,
        bool travelling, bool awaitingRendezvous = false)
    {
        if (engaged || formationArrived && memberAtFront) return ArmyCampaignPresence.Present;
        return travelling || awaitingRendezvous ? ArmyCampaignPresence.Travelling : ArmyCampaignPresence.Away;
    }

    /// <summary>用实际整军分配验证一个候选主攻，守备、换防、旧令与军籍去重均经过同一入口。</summary>
    internal static bool TryAttackArrival(IReadOnlyList<ArmyCampaignArmy> armies,
        IReadOnlyList<ArmyCampaignTask> defenses, ArmyCampaignTask attack, out double arrival, out int armyCount)
    {
        arrival = double.PositiveInfinity;
        armyCount = 0;
        var tasks = defenses.Concat(new[] { attack }).ToArray();
        IReadOnlyList<ArmyCampaignAssignment> assignments = Assign(armies, tasks);
        var strengths = new Dictionary<long, decimal>();
        foreach (ArmyCampaignArmy army in armies.OrderBy(army => army.Id))
            foreach (ArmyCampaignSoldier soldier in army.Soldiers)
                if (!strengths.ContainsKey(soldier.Id)) strengths.Add(soldier.Id, soldier.Strength);
        decimal strength = 0m;
        double latest = 0;
        foreach (ArmyCampaignAssignment assignment in assignments)
        {
            if (assignment.TaskId != attack.Id || assignment.IsLocalDefense) continue;
            armyCount++;
            strength += assignment.SoldierIds.Sum(id => strengths[id]);
            latest = Math.Max(latest, attack.Routes.Where(route => route.ArmyId == assignment.ArmyId)
                .Min(route => route.TravelTime));
        }
        if (strength < attack.MinimumStrength || strength <= 0) return false;
        arrival = latest;
        return true;
    }

    /// <summary>
    /// 按真实军籍去重后分配整军。有效执行军优先；补足同一任务时选足额到场最早的组合，
    /// 同到场时刻选最少军团。未达最低战力的外援释放，本地军以 IsLocalDefense 继续自卫。
    /// 每轮从实际驻点重算守备，援军在途不会被计作已经完成换防。
    /// </summary>
    internal static IReadOnlyList<ArmyCampaignAssignment> Assign(
        IReadOnlyList<ArmyCampaignArmy> armies, IReadOnlyList<ArmyCampaignTask> orderedTasks, bool atWar = true)
    {
        var states = new Dictionary<long, ArmyState>();
        var fulfilled = new HashSet<long>();
        var soldierIds = new HashSet<long>();
        foreach (ArmyCampaignArmy army in armies.OrderBy(army => army.Id))
        {
            if (states.ContainsKey(army.Id)) continue;
            ArmyCampaignSoldier[] roster = army.Soldiers.Where(soldier => soldierIds.Add(soldier.Id)).ToArray();
            states.Add(army.Id, new ArmyState(army, roster));
        }

        if (atWar)
        {
            var tasks = new List<TaskState>();
            var taskIds = new HashSet<long>();
            foreach (ArmyCampaignTask task in orderedTasks)
            {
                if (taskIds.Add(task.Id) && (task.MinimumStrength > 0 || task.Mobilize) && !double.IsNaN(task.LatestArrival))
                    tasks.Add(new TaskState(task, states));
            }
            foreach (TaskState task in tasks)
                foreach (var route in task.Routes)
                    if (route.Army.CurrentTaskId == task.Task.Id) route.Army.CurrentTask = task;

            var stations = tasks.Where(task => task.Task.DefendedStationId.HasValue)
                .GroupBy(task => task.Task.DefendedStationId.Value)
                .ToDictionary(group => group.Key, group => group.OrderBy(task => task.Task.Priority)
                    .ThenBy(task => task.Task.Id).First());
            foreach (TaskState station in stations.Values)
                station.WasHeld = states.Values.Where(army => army.StationId == station.Task.DefendedStationId)
                    .Sum(army => army.Strength) >= station.Task.StationMinimum;

            while (tasks.Count > 0)
            {
                // 较高优先级占用军团后，同档任务的足额行程也可能变化，逐项重算。
                TaskState task = tasks.OrderBy(item => item.Task.Priority)
                    .ThenBy(item => Urgency(item, states, stations))
                    .ThenByDescending(item => item.Routes.Any(route => route.Army.CurrentTask == item))
                    .ThenBy(item => item.Task.Id).First();
                if (Allocate(task, states, stations)) fulfilled.Add(task.Task.Id);
                task.Processed = true;
                tasks.Remove(task);
            }
        }

        return states.Values.OrderBy(army => army.Id).Select(army =>
        {
            bool waiting = atWar && !army.AssignedTaskId.HasValue && army.PendingTaskId is long pending &&
                !fulfilled.Contains(pending);
            bool reserve = atWar && !waiting && !army.AssignedTaskId.HasValue && army.CanStandBy && army.Strength > 0;
            long[] roster = army.AssignedTaskId.HasValue || reserve ? army.Roster : Array.Empty<long>();
            return new ArmyCampaignAssignment(army.Id, army.AssignedTaskId, roster, reserve, army.LocalDefense, waiting);
        }).ToArray();
    }

    private static double Urgency(TaskState task, Dictionary<long, ArmyState> armies,
        Dictionary<long, TaskState> stations)
    {
        if (double.IsPositiveInfinity(task.Task.LatestArrival)) return double.PositiveInfinity;
        var candidates = Candidates(task, armies, stations, Array.Empty<ArmyState>());
        double arrival = Choose(task, candidates, task.Task.MinimumStrength, armies, stations,
            Array.Empty<ArmyState>(), out _);
        // 不可执行的任务不会占用军团，也不以负无穷的虚假余量抢先。
        return double.IsPositiveInfinity(arrival) ? double.PositiveInfinity : task.Task.LatestArrival - arrival;
    }

    private static bool Allocate(TaskState task, Dictionary<long, ArmyState> armies,
        Dictionary<long, TaskState> stations)
    {
        var selected = new List<ArmyState>();
        decimal strength = 0m;
        foreach (var entry in task.Routes)
        {
            ArmyState army = entry.Army;
            if (army.AssignedTaskId.HasValue || army.CurrentTask != task ||
                !MayLeave(army, entry.Route, task, armies, stations, selected)) continue;
            selected.Add(army);
            strength += army.Strength;
            if (strength >= task.Task.MinimumStrength) break;
        }

        List<(ArmyState Army, ArmyCampaignRoute Route)> candidates = Candidates(task, armies, stations, selected);
        double arrival = Choose(task, candidates, task.Task.MinimumStrength - strength,
            armies, stations, selected, out List<ArmyState> additions);
        if (!double.IsPositiveInfinity(arrival))
        {
            selected.AddRange(additions);
            strength += additions.Sum(army => army.Strength);
        }
        if (strength >= task.Task.MinimumStrength)
        {
            if (task.Task.Mobilize)
            {
                Mobilize(task, candidates, armies, stations, selected, strength);
                if (selected.Count == 0) return false;
            }
            foreach (ArmyState army in selected) army.AssignedTaskId = task.Task.Id;
            return true;
        }

        // 迟援和不足额的外援仍可供后续任务使用，本地守军保留原地自卫。
        if (task.Task.DefendedStationId.HasValue)
            foreach (ArmyState army in armies.Values)
                if (!army.AssignedTaskId.HasValue && army.StationId == task.Task.DefendedStationId && army.Strength > 0 &&
                    (!army.PendingTaskId.HasValue || army.PendingTaskId == task.Task.Id ||
                     task.Task.Priority == ArmyCampaignPriority.CriticalThreat))
                { army.AssignedTaskId = task.Task.Id; army.LocalDefense = true; }
        return false;
    }

    private static void Mobilize(TaskState task, List<(ArmyState Army, ArmyCampaignRoute Route)> candidates,
        Dictionary<long, ArmyState> armies, Dictionary<long, TaskState> stations, List<ArmyState> selected, decimal strength)
    {
        foreach (var entry in candidates.OrderByDescending(entry => entry.Army.CurrentTask == task)
                     .ThenBy(entry => entry.Route.TravelTime).ThenByDescending(entry => entry.Army.Strength))
        {
            if (selected.Contains(entry.Army) || !MayLeave(entry.Army, entry.Route, task, armies, stations, selected)) continue;
            selected.Add(entry.Army);
            strength += entry.Army.Strength;
        }
        if (selected.Count < 3) return;
        int reserve = selected.FindLastIndex(army => strength - army.Strength >= task.Task.MinimumStrength);
        if (reserve >= 0) selected.RemoveAt(reserve);
    }

    private static List<(ArmyState Army, ArmyCampaignRoute Route)> Candidates(TaskState task,
        Dictionary<long, ArmyState> armies, Dictionary<long, TaskState> stations, IReadOnlyList<ArmyState> selected)
    {
        var result = new List<(ArmyState Army, ArmyCampaignRoute Route)>();
        var redirects = new List<(ArmyState Army, ArmyCampaignRoute Route)>();
        foreach (var entry in task.Routes)
        {
            ArmyState army = entry.Army;
            if (army.AssignedTaskId.HasValue || selected.Contains(army)) continue;
            bool committed = army.CurrentTask != null && army.CurrentTask != task &&
                !army.CurrentTask.Processed && army.CurrentTask.CanStillFill();
            bool needsGuard = task.Task.Priority == ArmyCampaignPriority.PreventiveDefense && army.CurrentTask?.Task.Mobilize == true;
            if (committed && !entry.Route.MayRedirect && !needsGuard) continue;
            if (MayLeave(army, entry.Route, task, armies, stations, selected))
            {
                if (committed) redirects.Add(entry);
                else result.Add(entry);
            }
        }
        // 可用机动军足额时延续有效旧令；只有缺口存在才动用仍可完成的其他任务。
        decimal missing = task.Task.MinimumStrength - selected.Sum(army => army.Strength);
        if (double.IsPositiveInfinity(Choose(task, result, missing, armies, stations, selected, out _)))
            result.AddRange(redirects);
        return result;
    }

    private static bool MayLeave(ArmyState army, ArmyCampaignRoute route, TaskState destination,
        Dictionary<long, ArmyState> armies, Dictionary<long, TaskState> stations, IReadOnlyList<ArmyState> selected)
    {
        if (!army.StationId.HasValue || army.StationId == destination.Task.DefendedStationId ||
            !stations.TryGetValue(army.StationId.Value, out TaskState station) || !station.WasHeld) return true;
        // 更高档可靠危情可以承担原驻地失守；同档与进攻任务必须等待真实接防。
        if (route.MayRedirect && destination.Task.Priority < station.Task.Priority) return true;
        decimal remaining = 0m;
        foreach (ArmyState other in armies.Values)
        {
            if (other == army || other.StationId != army.StationId || selected.Contains(other)) continue;
            if (!other.AssignedTaskId.HasValue || other.AssignedTaskId == station.Task.Id) remaining += other.Strength;
        }
        return remaining >= station.Task.StationMinimum;
    }

    private static double Choose(TaskState task, IReadOnlyList<(ArmyState Army, ArmyCampaignRoute Route)> routes,
        decimal needed, Dictionary<long, ArmyState> armies, Dictionary<long, TaskState> stations,
        IReadOnlyList<ArmyState> retained, out List<ArmyState> chosen)
    {
        chosen = new List<ArmyState>();
        if (needed <= 0m) return 0;
        foreach (double arrival in routes.Select(entry => entry.Route.TravelTime).Distinct().OrderBy(time => time))
        {
            var eligible = routes.Where(entry => entry.Route.TravelTime <= arrival)
                .OrderByDescending(entry => entry.Army.Strength).ThenBy(entry => entry.Route.TravelTime)
                .ThenBy(entry => entry.Army.Id).ToArray();
            if (AvailableUpperBound(eligible, task, armies, stations, retained) < needed) continue;
            decimal strongest = eligible[0].Army.Strength;
            int minimumCount = (int)Math.Min(eligible.Length, decimal.Ceiling(needed / strongest));
            for (int count = minimumCount; count <= eligible.Length; count++)
            {
                var selected = retained.ToList();
                if (!FindCombination(0, count, needed, eligible, task, armies, stations, selected)) continue;
                chosen = selected.Skip(retained.Count).ToList();
                return arrival;
            }
        }
        return double.PositiveInfinity;
    }

    // 同一驻点的许多军团不能各自把全部留守余量当作可外调兵力。
    // 先按原站总余量剪枝，避免为注定不足的救援枚举大量军团组合。
    private static decimal AvailableUpperBound(IReadOnlyList<(ArmyState Army, ArmyCampaignRoute Route)> routes,
        TaskState task, Dictionary<long, ArmyState> armies, Dictionary<long, TaskState> stations,
        IReadOnlyList<ArmyState> selected)
    {
        decimal available = 0m;
        var constrained = new Dictionary<long, decimal>();
        foreach (var entry in routes)
        {
            ArmyState army = entry.Army;
            if (!army.StationId.HasValue || army.StationId == task.Task.DefendedStationId ||
                !stations.TryGetValue(army.StationId.Value, out TaskState station) || !station.WasHeld ||
                entry.Route.MayRedirect && task.Task.Priority < station.Task.Priority)
            { available += army.Strength; continue; }
            constrained.TryGetValue(army.StationId.Value, out decimal total);
            constrained[army.StationId.Value] = total + army.Strength;
        }
        foreach (var group in constrained)
        {
            TaskState station = stations[group.Key];
            decimal remaining = armies.Values.Where(army => army.StationId == group.Key &&
                    !selected.Contains(army) && (!army.AssignedTaskId.HasValue || army.AssignedTaskId == station.Task.Id))
                .Sum(army => army.Strength);
            available += Math.Min(group.Value, Math.Max(0m, remaining - station.Task.StationMinimum));
        }
        return available;
    }

    // 全国军团为整军分派。按支数搜索并剪去即使取余下最强军也不足的分支，
    // 同时验证每个原驻点留下的真实战力，避免先贪选一军后错过可行组合。
    private static bool FindCombination(int start, int count, decimal needed,
        (ArmyState Army, ArmyCampaignRoute Route)[] routes, TaskState task,
        Dictionary<long, ArmyState> armies, Dictionary<long, TaskState> stations, List<ArmyState> selected)
    {
        if (count == 0) return needed <= 0m;
        if (routes.Length - start < count) return false;
        decimal maximum = 0m;
        for (int index = start; index < start + count; index++) maximum += routes[index].Army.Strength;
        if (maximum < needed) return false;
        for (int index = start; index <= routes.Length - count; index++)
        {
            var entry = routes[index];
            if (!MayLeave(entry.Army, entry.Route, task, armies, stations, selected)) continue;
            selected.Add(entry.Army);
            if (FindCombination(index + 1, count - 1, needed - entry.Army.Strength,
                routes, task, armies, stations, selected)) return true;
            selected.RemoveAt(selected.Count - 1);
        }
        return false;
    }

    private sealed class ArmyState
    {
        internal readonly long Id;
        internal readonly long? CurrentTaskId;
        internal readonly long? StationId;
        internal readonly long? PendingTaskId;
        internal readonly bool CanStandBy;
        internal readonly long[] Roster;
        internal readonly decimal Strength;
        internal TaskState CurrentTask;
        internal long? AssignedTaskId;
        internal bool LocalDefense;
        internal ArmyState(ArmyCampaignArmy army, ArmyCampaignSoldier[] roster)
        {
            Id = army.Id; CurrentTaskId = army.CurrentTaskId; StationId = army.StationId;
            PendingTaskId = army.PendingTaskId;
            CanStandBy = army.CanStandBy; Roster = roster.Select(soldier => soldier.Id).ToArray();
            Strength = roster.Sum(soldier => soldier.Strength);
        }
    }

    private sealed class TaskState
    {
        internal readonly ArmyCampaignTask Task;
        internal readonly List<(ArmyState Army, ArmyCampaignRoute Route)> Routes = new();
        internal bool Processed;
        internal bool WasHeld;
        internal bool CanStillFill() => Routes.Sum(entry => entry.Army.AssignedTaskId.HasValue ? 0m : entry.Army.Strength)
            >= Task.MinimumStrength;
        internal TaskState(ArmyCampaignTask task, Dictionary<long, ArmyState> armies)
        {
            Task = task;
            var routed = new HashSet<long>();
            foreach (ArmyCampaignRoute route in task.Routes.OrderBy(route => route.TravelTime).ThenBy(route => route.ArmyId))
                if (route.TravelTime >= 0 && !double.IsInfinity(route.TravelTime) && route.TravelTime <= task.LatestArrival &&
                    armies.TryGetValue(route.ArmyId, out ArmyState army) && army.Strength > 0 &&
                    (!army.PendingTaskId.HasValue || army.PendingTaskId == task.Id ||
                     task.Priority == ArmyCampaignPriority.CriticalThreat && route.MayRedirect) && routed.Add(army.Id))
                    Routes.Add((army, route));
        }
    }
}
