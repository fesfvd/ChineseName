using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class LocalAreaLoyaltyService
{
    internal static LocalRevoltReadiness ReadReadiness(City city, out bool combinedOffice)
    {
        LocalOfficeSnapshot offices = LocalOfficeCandidateService.Capture(city);
        combinedOffice = offices.MilitaryOfficer != null && offices.DistinctMilitaryOfficer == null;
        if (!offices.Valid) return LocalRevoltReadiness.Unknown;
        if (offices.IsCapital) return LocalRevoltReadiness.NoEligibleOffice;

        var governorLoyalty = LocalOfficeLoyaltyService.Read(offices, false);
        var officerLoyalty = LocalOfficeLoyaltyService.Read(offices, true);
        return Readiness(offices, governorLoyalty, officerLoyalty);
    }

    internal static LocalRevoltReadiness Readiness(LocalOfficeSnapshot offices,
        LocalOfficeLoyaltyBreakdown? governorLoyalty, LocalOfficeLoyaltyBreakdown? officerLoyalty)
    {
        if (!offices.Valid) return LocalRevoltReadiness.Unknown;
        if (offices.IsCapital) return LocalRevoltReadiness.NoEligibleOffice;
        Actor governor = offices.Governor;
        Actor officer = offices.DistinctMilitaryOfficer;
        bool combinedOffice = offices.MilitaryOfficer != null && officer == null;
        bool governorEligible = (LocalMilitaryRevoltSystem.CanRise(governor, governorLoyalty) ||
            combinedOffice && LocalMilitaryRevoltSystem.CanMobilizeOfficer(offices, officerLoyalty)) &&
            LocalMilitaryRevoltSystem.CanProposeRebellion(governor, offices);
        bool officerEligible = officer != null && LocalMilitaryRevoltSystem.CanMobilizeOfficer(offices, officerLoyalty) &&
            LocalMilitaryRevoltSystem.CanProposeRebellion(officer, offices);
        bool loyaltyUnknown = !governorEligible && !officerEligible &&
            ((governor != null && governorLoyalty?.Total == null) ||
             (offices.MilitaryOfficer != null && officerLoyalty?.Total == null));
        return LocalAreaLoyaltyCore.Evaluate(governorEligible, officerEligible, combinedOffice, loyaltyUnknown);
    }
}
