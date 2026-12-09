namespace Chinese_Name.utils;

internal enum ArmyOrderPhase
{
    Unmanaged,
    Rally,
    March,
    Regroup,
    Combat,
    Blocked,
    HandedOff,
    Cancelled
}

internal enum ArmyOrderRouteState
{
    Pending,
    Ready,
    Blocked,
    Invalidated
}

internal enum ArmyOrderReason
{
    None,
    Ineligible,
    NoParticipants,
    SourceCompleted,
    NewCommand,
    CombatActive,
    CombatEnded,
    RoutePending,
    RouteBlocked,
    RouteInvalidated,
    MetricsUnknown,
    Assembling,
    Advancing,
    AssemblyTimedOut,
    CohesionLost,
    NoProgress,
    SegmentComplete,
    ObjectiveReached
}

/// <summary>同一有效出征集合的观测值；未知位置者仍计入 Participants。</summary>
internal struct ArmyOrderInput
{
    internal bool Eligible;
    internal bool HasCommand;
    internal bool HasDeparted;
    internal bool SourceChanged;
    internal bool SourceAlreadyHandedOff;
    internal bool BodyInCombat;
    internal bool MetricsKnown;
    internal bool IsFinalSegment;
    internal ArmyOrderRouteState RouteState;
    internal int Participants;
    internal int RallyCount;
    internal int CohesiveCount;
    internal int MarchingParticipants;
    internal int EndCount;
    internal double AssemblyTime;
    internal double DispersedTime;
    internal double NoProgressTime;
}

/// <summary>由规则层注入初值；空间量均为实际可行走路程。</summary>
internal struct ArmyOrderSettings
{
    internal float CohesionRatio;
    internal float EndRatio;
    internal double AssemblyRatio;
    internal double AssemblyLimit;
    internal double RegroupLimit;
    internal double DispersalLimit;
    internal double NoProgressLimit;
}

internal readonly struct ArmyOrderDecision
{
    internal readonly ArmyOrderPhase Phase;
    internal readonly bool AdvanceSegment;
    internal readonly bool Replan;
    internal readonly ArmyOrderReason Reason;

    internal ArmyOrderDecision(ArmyOrderPhase phase, ArmyOrderReason reason,
        bool advanceSegment = false, bool replan = false)
    {
        Phase = phase;
        Reason = reason;
        AdvanceSegment = advanceSegment;
        Replan = replan;
    }
}

/// <summary>宪法 2.11.16：只决定军团执行状态，不分配军籍、不读写游戏对象。</summary>
internal static class ArmyOrderCore
{
    internal static ArmyOrderDecision Evaluate(ArmyOrderPhase current, ArmyOrderInput input,
        ArmyOrderSettings settings)
    {
        if (!input.Eligible)
            return new ArmyOrderDecision(ArmyOrderPhase.Cancelled, ArmyOrderReason.Ineligible);
        if (input.Participants <= 0)
            return new ArmyOrderDecision(ArmyOrderPhase.Cancelled, ArmyOrderReason.NoParticipants);
        if (!input.SourceChanged &&
            (input.SourceAlreadyHandedOff || current == ArmyOrderPhase.HandedOff))
            return new ArmyOrderDecision(ArmyOrderPhase.HandedOff, ArmyOrderReason.SourceCompleted);
        if (!input.SourceChanged && current == ArmyOrderPhase.Cancelled)
            return new ArmyOrderDecision(ArmyOrderPhase.Cancelled, ArmyOrderReason.Ineligible);

        // 个别成员自卫由角色执行；服务只在主体实际接战时提供此信号。
        if (input.BodyInCombat)
            return new ArmyOrderDecision(ArmyOrderPhase.Combat, ArmyOrderReason.CombatActive);
        if (current == ArmyOrderPhase.Combat)
            return new ArmyOrderDecision(ArmyOrderPhase.Regroup, ArmyOrderReason.CombatEnded);

        // Invalidated 是新的地形/目标证据。调用方消费后置 Pending 或查询结果，
        // 不能把同一失效事件逐帧重发。普通受阻和超时均不自行重找路。
        if (input.RouteState == ArmyOrderRouteState.Invalidated)
            return new ArmyOrderDecision(ArmyOrderPhase.Blocked, ArmyOrderReason.RouteInvalidated,
                replan: true);
        if (input.RouteState == ArmyOrderRouteState.Pending)
            return new ArmyOrderDecision(ArmyOrderPhase.Blocked, ArmyOrderReason.RoutePending);
        if (input.RouteState == ArmyOrderRouteState.Blocked)
            return new ArmyOrderDecision(ArmyOrderPhase.Blocked, ArmyOrderReason.RouteBlocked);
        if (!input.MetricsKnown || !ValidMetrics(input))
            return new ArmyOrderDecision(ArmyOrderPhase.Blocked, ArmyOrderReason.MetricsUnknown);
        if (!input.HasCommand || input.SourceChanged || current == ArmyOrderPhase.Unmanaged)
            return new ArmyOrderDecision(ArmyOrderPhase.Rally, ArmyOrderReason.NewCommand);

        float denominator = input.Participants;
        float marching = input.MarchingParticipants > 0 ? input.MarchingParticipants : denominator;
        float cohesiveRatio = input.CohesiveCount / marching;
        float endRatio = input.EndCount / (input.IsFinalSegment ? denominator : marching);

        if (current == ArmyOrderPhase.March && endRatio >= settings.EndRatio)
        {
            if (input.IsFinalSegment)
                return new ArmyOrderDecision(ArmyOrderPhase.HandedOff, ArmyOrderReason.ObjectiveReached);
            return new ArmyOrderDecision(ArmyOrderPhase.March, ArmyOrderReason.SegmentComplete,
                advanceSegment: true);
        }
        if (current == ArmyOrderPhase.Rally || current == ArmyOrderPhase.Regroup)
        {
            bool regrouping = current == ArmyOrderPhase.Regroup;
            double limit = regrouping ? settings.RegroupLimit : settings.AssemblyLimit;
            if (input.AssemblyTime >= limit)
                return new ArmyOrderDecision(ArmyOrderPhase.March, ArmyOrderReason.AssemblyTimedOut);
            bool ready = regrouping ? input.RallyCount / marching >= settings.CohesionRatio :
                (double)input.RallyCount / input.Participants >= settings.AssemblyRatio;
            if (input.AssemblyTime >= 0 && ready)
                return new ArmyOrderDecision(ArmyOrderPhase.March, ArmyOrderReason.Advancing);
            return new ArmyOrderDecision(current, ArmyOrderReason.Assembling);
        }
        if (input.NoProgressTime >= settings.NoProgressLimit)
            return new ArmyOrderDecision(ArmyOrderPhase.Blocked, ArmyOrderReason.NoProgress);
        if (current == ArmyOrderPhase.Blocked)
            return new ArmyOrderDecision(input.HasDeparted ? ArmyOrderPhase.Regroup : ArmyOrderPhase.Rally,
                ArmyOrderReason.Assembling);
        if (current == ArmyOrderPhase.March)
        {
            if (cohesiveRatio < settings.CohesionRatio && input.DispersedTime >= settings.DispersalLimit)
                return new ArmyOrderDecision(ArmyOrderPhase.Regroup, ArmyOrderReason.CohesionLost);
            return new ArmyOrderDecision(ArmyOrderPhase.March, ArmyOrderReason.Advancing);
        }
        return new ArmyOrderDecision(ArmyOrderPhase.Rally, ArmyOrderReason.Assembling);
    }

    private static bool ValidMetrics(ArmyOrderInput input)
    {
        return input.RallyCount >= 0 && input.RallyCount <= input.Participants &&
               input.CohesiveCount >= 0 && input.CohesiveCount <= input.Participants &&
               input.EndCount >= 0 && input.EndCount <= input.Participants;
    }
}
