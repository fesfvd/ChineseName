namespace Chinese_Name.utils;

internal enum LocalOfficeKind { Unknown, Governor, Officer }
internal enum DualOfficerDisposition { Pending, SingleOfficer, Joint, Clash, Blocked }

/// <summary>各轴用同一案件口径归一至 0–1，缺证保留 null。</summary>
internal readonly struct LocalOfficeStrength
{
    internal readonly double? Troops, Warfare, Veterans, Prestige;

    internal LocalOfficeStrength(double? troops, double? warfare, double? veterans, double? prestige)
    {
        Troops = troops;
        Warfare = warfare;
        Veterans = veterans;
        Prestige = prestige;
    }
}

internal readonly struct OfficerSideInput
{
    internal readonly long ActorId;
    internal readonly LocalOfficeStance Stance;
    internal readonly bool Eligible;
    internal readonly LocalOfficeStrength Strength;

    internal OfficerSideInput(long actorId, LocalOfficeStance stance, bool eligible, LocalOfficeStrength strength)
    {
        ActorId = actorId;
        Stance = stance;
        Eligible = eligible;
        Strength = strength;
    }
}

internal readonly struct DualOfficerCaseInput
{
    internal readonly OfficerSideInput? Governor, Officer;
    internal readonly LocalOfficeKind InitiatorOffice;

    internal DualOfficerCaseInput(OfficerSideInput? governor, OfficerSideInput? officer, LocalOfficeKind initiatorOffice)
    {
        Governor = governor;
        Officer = officer;
        InitiatorOffice = initiatorOffice;
    }
}

internal readonly struct DualOfficerResolution
{
    internal readonly DualOfficerDisposition Disposition;
    internal readonly long? RepresentativeId, WinnerId, LoserId;
    internal readonly LocalOfficeStance Stance;
    internal readonly decimal? GovernorScore, OfficerScore;

    internal DualOfficerResolution(DualOfficerDisposition disposition, long? representativeId = null,
        LocalOfficeStance stance = LocalOfficeStance.Unknown, long? winnerId = null, long? loserId = null,
        decimal? governorScore = null, decimal? officerScore = null)
    {
        Disposition = disposition;
        RepresentativeId = representativeId;
        Stance = stance;
        WinnerId = winnerId;
        LoserId = loserId;
        GovernorScore = governorScore;
        OfficerScore = officerScore;
    }
}

internal static class DualOfficerCoupCore
{
    internal static DualOfficerResolution Resolve(DualOfficerCaseInput input)
    {
        if (input.InitiatorOffice == LocalOfficeKind.Unknown)
            return ResolveResponse(input.Governor, input.Officer);
        if (input.InitiatorOffice != LocalOfficeKind.Governor && input.InitiatorOffice != LocalOfficeKind.Officer)
            return default;
        bool governorInitiated = input.InitiatorOffice == LocalOfficeKind.Governor;
        OfficerSideInput? initiator = governorInitiated ? input.Governor : input.Officer;
        OfficerSideInput? other = governorInitiated ? input.Officer : input.Governor;
        if (!initiator.HasValue || !initiator.Value.Eligible || initiator.Value.ActorId <= 0)
            return new DualOfficerResolution(DualOfficerDisposition.Blocked);

        OfficerSideInput first = initiator.Value;
        if (!Decided(first.Stance)) return default;
        if (!other.HasValue || other.Value.ActorId == first.ActorId)
            return new DualOfficerResolution(DualOfficerDisposition.SingleOfficer, first.ActorId, first.Stance);
        OfficerSideInput second = other.Value;
        if (second.ActorId <= 0 || !second.Eligible || !Decided(second.Stance)) return default;
        if (first.Stance == second.Stance)
            return new DualOfficerResolution(DualOfficerDisposition.Joint, first.ActorId, first.Stance);

        decimal? governorScore = Score(input.Governor.Value.Strength);
        decimal? officerScore = Score(input.Officer.Value.Strength);
        if (!governorScore.HasValue || !officerScore.HasValue)
            return new DualOfficerResolution(DualOfficerDisposition.Pending, governorScore: governorScore,
                officerScore: officerScore);
        bool governorWon = governorScore > officerScore || (governorScore == officerScore && !governorInitiated);
        OfficerSideInput winner = governorWon ? input.Governor.Value : input.Officer.Value;
        OfficerSideInput loser = governorWon ? input.Officer.Value : input.Governor.Value;
        return new DualOfficerResolution(DualOfficerDisposition.Clash, winner.ActorId, winner.Stance,
            winner.ActorId, loser.ActorId, governorScore, officerScore);
    }

    private static DualOfficerResolution ResolveResponse(OfficerSideInput? governor, OfficerSideInput? officer)
    {
        if (!governor.HasValue) return Resolve(new DualOfficerCaseInput(null, officer, LocalOfficeKind.Officer));
        if (!officer.HasValue) return Resolve(new DualOfficerCaseInput(governor, null, LocalOfficeKind.Governor));
        if (governor.Value.ActorId != officer.Value.ActorId && governor.Value.Stance != officer.Value.Stance)
            return default;
        bool officerRepresents = officer.Value.Eligible && (!governor.Value.Eligible ||
            officer.Value.ActorId < governor.Value.ActorId);
        return Resolve(new DualOfficerCaseInput(governor, officer,
            officerRepresents ? LocalOfficeKind.Officer : LocalOfficeKind.Governor));
    }

    internal static long? PickVacancyRepresentative(OfficerSideInput? governor, OfficerSideInput? officer)
    {
        bool hasGovernor = governor.HasValue && governor.Value.Eligible && governor.Value.ActorId > 0;
        bool hasOfficer = officer.HasValue && officer.Value.Eligible && officer.Value.ActorId > 0;
        if (!hasGovernor) return hasOfficer ? officer.Value.ActorId : null;
        if (!hasOfficer || governor.Value.ActorId == officer.Value.ActorId) return governor.Value.ActorId;
        decimal? governorScore = Score(governor.Value.Strength);
        decimal? officerScore = Score(officer.Value.Strength);
        if (!governorScore.HasValue || !officerScore.HasValue) return null;
        if (governorScore == officerScore)
            return System.Math.Min(governor.Value.ActorId, officer.Value.ActorId);
        return governorScore > officerScore ? governor.Value.ActorId : officer.Value.ActorId;
    }

    private static bool Decided(LocalOfficeStance stance) =>
        stance == LocalOfficeStance.Court || stance == LocalOfficeStance.Opposition;

    private static decimal? Axis(double? value) =>
        value >= 0 && value <= 1 ? (decimal)value.Value : null;

    private static decimal? Score(LocalOfficeStrength strength) =>
        Axis(strength.Troops) * 50 + Axis(strength.Warfare) * 25 +
        Axis(strength.Veterans) * 15 + Axis(strength.Prestige) * 10;
}
