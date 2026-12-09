using System.Collections.Generic;
using System.Linq;

namespace Chinese_Name.utils;

internal enum ArmyCampaignPriority
{
    CriticalThreat,
    ReliefOrDefense,
    MainAttack,
    LocalOpportunity
}

internal readonly struct ArmyCampaignArmy
{
    internal readonly long Id;
    internal readonly long? CurrentTaskId;
    internal readonly IReadOnlyList<long> SoldierIds;
    internal readonly bool CanStandBy;

    internal ArmyCampaignArmy(long id, long? currentTaskId, IReadOnlyList<long> soldierIds, bool canStandBy)
    {
        Id = id;
        CurrentTaskId = currentTaskId;
        SoldierIds = soldierIds;
        CanStandBy = canStandBy;
    }
}

internal readonly struct ArmyCampaignRoute
{
    internal readonly long ArmyId;
    internal readonly double TravelTime;
    // 调用方已确认改派的收益足以承担放弃原任务的代价。
    internal readonly bool MayRedirect;

    internal ArmyCampaignRoute(long armyId, double travelTime, bool mayRedirect = false)
    {
        ArmyId = armyId;
        TravelTime = travelTime;
        MayRedirect = mayRedirect;
    }
}

internal readonly struct ArmyCampaignTask
{
    internal readonly long Id;
    internal readonly ArmyCampaignPriority Priority;
    internal readonly int MinimumStrength;
    internal readonly int DesiredStrength;
    // 只提供能及时抵达、并且适合这项任务的军团路线。
    internal readonly IReadOnlyList<ArmyCampaignRoute> Routes;

    // 扣除当地可用兵力后的独立兵员数，满足 0 <= minimumStrength <= desiredStrength。
    internal ArmyCampaignTask(long id, ArmyCampaignPriority priority, int minimumStrength,
        int desiredStrength, IReadOnlyList<ArmyCampaignRoute> routes)
    {
        Id = id;
        Priority = priority;
        MinimumStrength = minimumStrength;
        DesiredStrength = desiredStrength;
        Routes = routes;
    }
}

internal readonly struct ArmyCampaignAssignment
{
    internal readonly long ArmyId;
    internal readonly long? TaskId;
    internal readonly IReadOnlyList<long> SoldierIds;
    internal readonly bool IsMobileReserve;

    internal ArmyCampaignAssignment(long armyId, long? taskId, IReadOnlyList<long> soldierIds, bool isMobileReserve)
    {
        ArmyId = armyId;
        TaskId = taskId;
        SoldierIds = soldierIds;
        IsMobileReserve = isMobileReserve;
    }
}

internal static class ArmyCampaignCore
{
    /// <summary>
    /// 输入为一国同一时点的候选和成员名单。调用方指定主攻方向并排定同类别候选。
    /// 返回整份替换快照，空任务表示解除原任务。机动军只从未承诺且能待援的军团中产生。
    /// 正常输入每军、每任务、每军任务组合各一条记录，士兵以其实际所属军团为准。
    /// 如果快照重复列入士兵，按军团 ID 从小到大只计一次。
    /// </summary>
    internal static IReadOnlyList<ArmyCampaignAssignment> Assign(
        IReadOnlyList<ArmyCampaignArmy> armies, IReadOnlyList<ArmyCampaignTask> orderedTasks, bool atWar = true)
    {
        var states = new Dictionary<long, ArmyState>();
        var listedSoldiers = new HashSet<long>();
        foreach (ArmyCampaignArmy army in armies.OrderBy(army => army.Id))
        {
            if (states.ContainsKey(army.Id))
                continue;

            long[] roster = army.SoldierIds.Where(listedSoldiers.Add).ToArray();
            states.Add(army.Id, new ArmyState(army, roster));
        }

        if (atWar)
        {
            var taskIds = new HashSet<long>();
            var tasks = new List<TaskState>();
            foreach (ArmyCampaignTask task in orderedTasks.OrderBy(task => task.Priority))
            {
                if (!taskIds.Add(task.Id) || task.DesiredStrength <= 0)
                    continue;

                var state = new TaskState(task, states);
                if (state.Routes.Count == 0 || state.Routes.Sum(entry => (long)entry.Army.Strength) < task.MinimumStrength)
                    continue;

                tasks.Add(state);
                foreach (var entry in state.Routes)
                {
                    if (entry.Army.CurrentTaskId == task.Id)
                        entry.Army.CurrentTask = state;
                }
            }

            foreach (TaskState task in tasks)
                Allocate(task);
        }

        return states.Values.OrderBy(army => army.Id).Select(army =>
        {
            bool reserve = atWar && !army.AssignedTaskId.HasValue && army.CanStandBy && army.Strength > 0;
            var roster = army.AssignedTaskId.HasValue || reserve ? army.Roster : System.Array.Empty<long>();
            return new ArmyCampaignAssignment(army.Id, army.AssignedTaskId, roster, reserve);
        }).ToArray();
    }

    private static void Allocate(TaskState task)
    {
        var selected = new List<ArmyState>();
        long strength = 0;
        foreach (var entry in task.Routes)
        {
            if (!entry.Army.AssignedTaskId.HasValue && entry.Army.CurrentTask == task)
            {
                selected.Add(entry.Army);
                strength += entry.Army.Strength;
            }
        }

        foreach (var entry in task.Routes)
        {
            if (strength >= task.Task.DesiredStrength)
                break;

            ArmyState army = entry.Army;
            if (!army.AssignedTaskId.HasValue && army.CurrentTask != task &&
                (army.CurrentTask == null || army.CurrentTask.Processed || !army.CurrentTask.CanStillFill()))
            {
                selected.Add(army);
                strength += army.Strength;
            }
        }

        foreach (var entry in task.Routes)
        {
            if (strength >= task.Task.MinimumStrength)
                break;

            ArmyState army = entry.Army;
            if (!army.AssignedTaskId.HasValue && army.CurrentTask != null &&
                army.CurrentTask != task && !army.CurrentTask.Processed &&
                army.CurrentTask.CanStillFill() && entry.Route.MayRedirect)
            {
                selected.Add(army);
                strength += army.Strength;
            }
        }

        // 达不到最低兵力时，试选结果全部退回，后续任务仍可使用。
        if (strength >= task.Task.MinimumStrength)
        {
            foreach (ArmyState army in selected)
                army.AssignedTaskId = task.Task.Id;
        }

        task.Processed = true;
    }

    private sealed class ArmyState
    {
        internal readonly long Id;
        internal readonly long? CurrentTaskId;
        internal readonly bool CanStandBy;
        internal readonly long[] Roster;
        internal int Strength => Roster.Length;
        internal TaskState CurrentTask;
        internal long? AssignedTaskId;

        internal ArmyState(ArmyCampaignArmy army, long[] roster)
        {
            Id = army.Id;
            CurrentTaskId = army.CurrentTaskId;
            CanStandBy = army.CanStandBy;
            Roster = roster;
        }
    }

    private sealed class TaskState
    {
        internal readonly ArmyCampaignTask Task;
        internal readonly List<(ArmyState Army, ArmyCampaignRoute Route)> Routes = new();
        internal bool Processed;

        // 先前的关键任务可能已经拿走原任务赖以继续的援军。
        internal bool CanStillFill() =>
            Routes.Sum(entry => entry.Army.AssignedTaskId.HasValue ? 0L : entry.Army.Strength) >= Task.MinimumStrength;

        internal TaskState(ArmyCampaignTask task, Dictionary<long, ArmyState> armies)
        {
            Task = task;
            var routedArmies = new HashSet<long>();
            foreach (ArmyCampaignRoute route in task.Routes.OrderBy(route => route.TravelTime).ThenBy(route => route.ArmyId))
            {
                if (route.TravelTime >= 0 && !double.IsPositiveInfinity(route.TravelTime) &&
                    armies.TryGetValue(route.ArmyId, out ArmyState army) && army.Strength > 0 &&
                    routedArmies.Add(army.Id))
                    Routes.Add((army, route));
            }
        }
    }
}
