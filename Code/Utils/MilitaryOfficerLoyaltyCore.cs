namespace Chinese_Name.utils;

internal enum LocalOfficeStance { Unknown, Compare, Court, Opposition }

/// <summary>已核事实的独立百分点。null 是缺证，0 是已知无修正。</summary>
internal readonly struct MilitaryOfficerLoyaltyInput
{
    internal readonly bool? SameHouseOrClan, AppointedUnderRuler;
    internal readonly int? RulerPrestige, Dynasty, TraitsAndEthos, Victory, WarPressure, ConcentratedCommand;

    internal MilitaryOfficerLoyaltyInput(bool? sameHouseOrClan, bool? appointedUnderRuler,
        int? rulerPrestige, int? dynasty, int? traitsAndEthos, int? victory, int? warPressure,
        int? concentratedCommand)
    {
        SameHouseOrClan = sameHouseOrClan;
        AppointedUnderRuler = appointedUnderRuler;
        RulerPrestige = rulerPrestige;
        Dynasty = dynasty;
        TraitsAndEthos = traitsAndEthos;
        Victory = victory;
        WarPressure = warPressure;
        ConcentratedCommand = concentratedCommand;
    }
}

internal readonly struct MilitaryOfficerLoyaltyBreakdown
{
    internal const int Baseline = 50;
    internal readonly int? Kinship, Appointment, RulerPrestige, Dynasty, TraitsAndEthos, Victory, WarPressure,
        ConcentratedCommand, Total;
    internal readonly LocalOfficeStance Stance;
    internal bool Known => Total.HasValue;

    internal MilitaryOfficerLoyaltyBreakdown(MilitaryOfficerLoyaltyInput input)
    {
        Kinship = input.SameHouseOrClan.HasValue ? input.SameHouseOrClan.Value ? 15 : 0 : null;
        Appointment = input.AppointedUnderRuler.HasValue ? input.AppointedUnderRuler.Value ? 10 : 0 : null;
        RulerPrestige = input.RulerPrestige >= 0 && input.RulerPrestige <= 20 ? input.RulerPrestige : null;
        Dynasty = input.Dynasty;
        TraitsAndEthos = input.TraitsAndEthos >= -15 && input.TraitsAndEthos <= 15 ? input.TraitsAndEthos : null;
        Victory = input.Victory;
        WarPressure = input.WarPressure;
        ConcentratedCommand = input.ConcentratedCommand == 0 ||
            (input.ConcentratedCommand >= -15 && input.ConcentratedCommand <= -5) ? input.ConcentratedCommand : null;
        Total = Baseline + Kinship + Appointment + RulerPrestige + Dynasty + TraitsAndEthos + Victory + WarPressure +
            ConcentratedCommand;
        Stance = !Total.HasValue ? LocalOfficeStance.Unknown :
            Total.Value < 25 ? LocalOfficeStance.Opposition :
            Total.Value >= 55 ? LocalOfficeStance.Court : LocalOfficeStance.Compare;
    }
}

internal static class MilitaryOfficerLoyaltyCore
{
    internal static MilitaryOfficerLoyaltyBreakdown Evaluate(MilitaryOfficerLoyaltyInput input) =>
        new MilitaryOfficerLoyaltyBreakdown(input);
}
