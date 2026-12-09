namespace Chinese_Name.utils;

internal enum LocalOfficeStance { Unknown, Compare, Court, Opposition }

/// <summary>已核事实的独立百分点。null 是缺证，0 是已知无修正。</summary>
internal readonly struct LocalOfficeLoyaltyInput
{
    internal readonly bool? SameHouseOrClan, AppointedUnderRuler;
    internal readonly int? RulerPrestige, Dynasty, TraitsAndEthos, Victory, WarPressure, ConcentratedCommand;
    internal readonly int? Governance, Mood, PersonalRelations, MinorRuler, RealmCapacity;

    internal LocalOfficeLoyaltyInput(bool? sameHouseOrClan, bool? appointedUnderRuler,
        int? rulerPrestige, int? dynasty, int? traitsAndEthos, int? victory, int? warPressure,
        int? concentratedCommand, int? governance = 0, int? mood = 0, int? personalRelations = 0,
        int? minorRuler = 0, int? realmCapacity = 0)
    {
        SameHouseOrClan = sameHouseOrClan;
        AppointedUnderRuler = appointedUnderRuler;
        RulerPrestige = rulerPrestige;
        Dynasty = dynasty;
        TraitsAndEthos = traitsAndEthos;
        Victory = victory;
        WarPressure = warPressure;
        ConcentratedCommand = concentratedCommand;
        Governance = governance;
        Mood = mood;
        PersonalRelations = personalRelations;
        MinorRuler = minorRuler;
        RealmCapacity = realmCapacity;
    }
}

internal readonly struct LocalOfficeLoyaltyBreakdown
{
    internal const int Baseline = 50;
    internal readonly int? Kinship, Appointment, RulerPrestige, Dynasty, TraitsAndEthos, Victory, WarPressure,
        ConcentratedCommand, Governance, Mood, PersonalRelations, MinorRuler, RealmCapacity, Total;
    internal readonly LocalOfficeStance Stance;
    internal bool Known => Total.HasValue;
    internal int KnownSubtotal => Baseline + (Kinship ?? 0) + (Appointment ?? 0) + (RulerPrestige ?? 0) +
        (Dynasty ?? 0) + (TraitsAndEthos ?? 0) + (Victory ?? 0) + (WarPressure ?? 0) +
        (ConcentratedCommand ?? 0) + (Governance ?? 0) + (Mood ?? 0) + (PersonalRelations ?? 0) +
        (MinorRuler ?? 0) + (RealmCapacity ?? 0);

    internal LocalOfficeLoyaltyBreakdown(LocalOfficeLoyaltyInput input)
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
        Governance = input.Governance;
        Mood = input.Mood;
        PersonalRelations = input.PersonalRelations;
        MinorRuler = input.MinorRuler;
        RealmCapacity = input.RealmCapacity;
        Total = Baseline + Kinship + Appointment + RulerPrestige + Dynasty + TraitsAndEthos + Victory + WarPressure +
            ConcentratedCommand + Governance + Mood + PersonalRelations + MinorRuler + RealmCapacity;
        Stance = !Total.HasValue ? LocalOfficeStance.Unknown :
            Total.Value < 25 ? LocalOfficeStance.Opposition :
            Total.Value >= 55 ? LocalOfficeStance.Court : LocalOfficeStance.Compare;
    }
}

internal static class LocalOfficeLoyaltyCore
{
    internal static LocalOfficeLoyaltyBreakdown Evaluate(LocalOfficeLoyaltyInput input) =>
        new LocalOfficeLoyaltyBreakdown(input);
}
