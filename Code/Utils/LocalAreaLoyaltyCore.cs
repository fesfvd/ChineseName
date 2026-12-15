using System;

namespace Chinese_Name.utils;

internal enum LocalRevoltReadiness
{
    NoEligibleOffice,
    Unknown,
    Governor,
    MilitaryOfficer,
    Both,
    CombinedOffice
}

internal enum LocalLoyaltyAlert
{
    None,
    CanRise,
    Disloyal,
    Opposition,
    Unknown
}

internal static class LocalAreaLoyaltyCore
{
    internal static int IntegrationRelief(LocalIdentityReading reading, int language, int culture, int religion,
        int subspecies, int species)
    {
        if (!reading.Known) return 0;
        return Relief(language, reading.Language, 30, 0) + Relief(culture, reading.Culture, 60, 5)
            + Relief(religion, reading.Religion, 90, 5) + Relief(subspecies, reading.Subspecies, 120, 10)
            + Relief(species, reading.Species, 150, 15);

        int Relief(int points, double years, int duration, int lastingPenalty)
        {
            if (points >= 0) return 0;
            int natural = (int)(-points * reading.HomeYears / 150);
            int reducible = -points - lastingPenalty;
            if (years >= duration) return Math.Max(natural, reducible);
            int remaining = (reducible * (duration - (int)years) + duration / 2) / duration;
            return Math.Max(natural, reducible - Math.Max(1, remaining));
        }
    }

    internal static LocalLoyaltyAlert Alert(int total, LocalRevoltReadiness readiness,
        LocalOfficeLoyaltyBreakdown? governor, LocalOfficeLoyaltyBreakdown? officer)
    {
        if (readiness is LocalRevoltReadiness.Governor or LocalRevoltReadiness.MilitaryOfficer
            or LocalRevoltReadiness.Both or LocalRevoltReadiness.CombinedOffice) return LocalLoyaltyAlert.CanRise;
        if (total < 0) return LocalLoyaltyAlert.Disloyal;
        if (governor?.Stance == LocalOfficeStance.Opposition || officer?.Stance == LocalOfficeStance.Opposition)
            return LocalLoyaltyAlert.Opposition;
        if (readiness == LocalRevoltReadiness.Unknown || governor?.Stance == LocalOfficeStance.Unknown ||
            officer?.Stance == LocalOfficeStance.Unknown) return LocalLoyaltyAlert.Unknown;
        return LocalLoyaltyAlert.None;
    }

    internal static int? Contribution(LocalOfficeLoyaltyBreakdown? loyalty) =>
        loyalty?.Total is int total ? Math.Min(0, total - LocalOfficeLoyaltyBreakdown.OppositionThreshold) : null;

    internal static int Total(int regional, LocalOfficeLoyaltyBreakdown? governor,
        LocalOfficeLoyaltyBreakdown? officer, bool combinedOffice) =>
        regional + (Contribution(governor) ?? 0) + (combinedOffice ? 0 : Contribution(officer) ?? 0);

    internal static LocalRevoltReadiness Evaluate(bool governorEligible, bool officerEligible, bool sameHolder,
        bool loyaltyUnknown)
    {
        if (governorEligible && officerEligible) return LocalRevoltReadiness.Both;
        if (governorEligible) return sameHolder ? LocalRevoltReadiness.CombinedOffice : LocalRevoltReadiness.Governor;
        if (officerEligible) return LocalRevoltReadiness.MilitaryOfficer;
        return loyaltyUnknown ? LocalRevoltReadiness.Unknown : LocalRevoltReadiness.NoEligibleOffice;
    }
}
