using System;
using Chinese_Name.constants;

namespace Chinese_Name.utils;

internal enum CapitalGuardStatus { Unknown, Ineligible, NoArmy, NoOfficer, Neutral, Court, Opposition }

internal readonly struct CapitalGuardInput
{
    internal readonly bool Eligible;
    internal readonly bool? HasActiveArmy;
    internal readonly long? OfficerId;
    internal readonly LocalOfficeStance Stance;
    // 由可核的相对兵力与老兵程度折算；缺少可信折算口径或必要事实时为 null。
    internal readonly double? EvidenceBonusPoints;

    internal CapitalGuardInput(bool eligible, bool? hasActiveArmy, long? officerId, LocalOfficeStance stance,
        double? evidenceBonusPoints)
    {
        Eligible = eligible;
        HasActiveArmy = hasActiveArmy;
        OfficerId = officerId;
        Stance = stance;
        EvidenceBonusPoints = evidenceBonusPoints;
    }
}

internal readonly struct CapitalGuardModifier
{
    internal readonly CapitalGuardStatus Status;
    internal readonly long? OfficerId;
    internal readonly double Points;
    internal bool Known => Status != CapitalGuardStatus.Unknown;

    internal CapitalGuardModifier(CapitalGuardStatus status, long? officerId = null, double points = 0)
    {
        Status = status;
        OfficerId = officerId;
        Points = points;
    }
}

internal static class CapitalGuardCore
{
    internal static CapitalGuardModifier Evaluate(CapitalGuardInput input)
    {
        if (!input.Eligible) return new CapitalGuardModifier(CapitalGuardStatus.Ineligible);
        if (input.HasActiveArmy == false) return new CapitalGuardModifier(CapitalGuardStatus.NoArmy);
        if (input.HasActiveArmy != true) return new CapitalGuardModifier(CapitalGuardStatus.Unknown, input.OfficerId);
        if (!input.OfficerId.HasValue) return new CapitalGuardModifier(CapitalGuardStatus.NoOfficer);
        if (input.OfficerId <= 0 || input.Stance == LocalOfficeStance.Unknown)
            return new CapitalGuardModifier(CapitalGuardStatus.Unknown, input.OfficerId);
        if (input.Stance == LocalOfficeStance.Compare)
            return new CapitalGuardModifier(CapitalGuardStatus.Neutral, input.OfficerId);
        if (!(input.EvidenceBonusPoints >= 0 && input.EvidenceBonusPoints < double.PositiveInfinity))
            return new CapitalGuardModifier(CapitalGuardStatus.Unknown, input.OfficerId);

        const double baseline = 15;
        const double maximum = 25;
        double points = Math.Min(maximum, baseline + input.EvidenceBonusPoints.Value);
        if (input.Stance == LocalOfficeStance.Court)
            return new CapitalGuardModifier(CapitalGuardStatus.Court, input.OfficerId, -points);
        return input.Stance == LocalOfficeStance.Opposition
            ? new CapitalGuardModifier(CapitalGuardStatus.Opposition, input.OfficerId, points)
            : new CapitalGuardModifier(CapitalGuardStatus.Unknown, input.OfficerId);
    }

    /// <summary>5.10.7。调用方传入尚未限幅的基础、武力、摄政与特质合计。</summary>
    internal static double ApplySuccessPercent(double raw, int rulerResistance, CapitalGuardModifier guard)
    {
        double unopposed = Math.Max(LineageRules.USURPATION_SUCCESS_MIN,
            Math.Min(LineageRules.USURPATION_SUCCESS_MAX, raw + guard.Points));
        return Math.Max(0, unopposed - rulerResistance);
    }
}
