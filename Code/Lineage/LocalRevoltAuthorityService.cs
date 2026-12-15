using System;
using Chinese_Name.debug;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name.lineage;

internal static class LocalRevoltAuthorityService
{
    private static readonly AccessTools.FieldRef<MapBox, MapStats> MapStatistics =
        AccessTools.FieldRefAccess<MapBox, MapStats>(AccessTools.Field(typeof(MapBox), "map_stats"));

    internal static LocalRevoltAuthorityInput Read(LocalOfficeSnapshot office, Actor governorTarget,
        bool governorTargetHasLegalTitle, int? maxOfficeTroops = null)
    {
        if (!office.Valid) return default;
        Actor governor = office.Governor;
        Actor officer = office.DistinctMilitaryOfficer;
        var input = new LocalRevoltAuthorityInput();
        if (governor != null)
        {
            if (governor.stats != null && Finite(governor.stats["diplomacy"]) && Finite(governor.stats["stewardship"]))
                input.Governance = RulerPrestigeService.Governance(governor);
            input.TenureYears = CurrentTenure(office.City, governor);
            input.TargetSupport = TargetSupport(office, governor, governorTarget, governorTargetHasLegalTitle);
        }
        if (officer != null)
        {
            input.ActiveTroops = LocalOfficeLoyaltyService.ActiveTroops(office.Army);
            input.MaxOfficeTroops = maxOfficeTroops ?? MaxOfficeTroops(office.Kingdom);
            if (officer.stats != null && Finite(officer.warfare)) input.Warfare = Math.Max(0, officer.warfare);
            input.VeteranStrength = VeteranService.Strength(officer);
            input.Prestige = ReadPrestige(officer);
        }
        return input;
    }

    internal static int MaxOfficeTroops(Kingdom kingdom)
    {
        int maximum = 0;
        foreach (City city in kingdom.getCities())
        {
            if (city?.kingdom != kingdom || MilitaryOfficerService.Current(city) == null) continue;
            maximum = Math.Max(maximum, LocalOfficeLoyaltyService.ActiveTroops(city.army));
        }
        return maximum;
    }

    internal static ulong DrawKey(long crisisId, long cityId, long governorId, long officerId,
        long governorTargetId, long officerTargetId)
    {
        MapBox world = World.world;
        long worldSeed = world == null ? 0 : MapStatistics(world)?.life_dna ?? 0;
        return LocalRevoltAuthorityCore.DrawKey(worldSeed, crisisId, cityId, governorId, officerId,
            governorTargetId, officerTargetId);
    }

    private static int? CurrentTenure(City city, Actor governor)
    {
        var past = city.data.past_rulers;
        if (past == null || past.Count == 0) return null;
        LeaderEntry latest = past[past.Count - 1];
        double now = World.world.getCurWorldTime();
        if (latest?.id != governor.getID() || !Finite(latest.timestamp_ago) || latest.timestamp_ago < 0 ||
            latest.timestamp_ago > now || latest.timestamp_end > 0 && latest.timestamp_end >= latest.timestamp_ago)
            return null;
        return Date.getYearsSince(latest.timestamp_ago);
    }

    private static int? TargetSupport(LocalOfficeSnapshot office, Actor governor, Actor target, bool hasLegalTitle)
    {
        if (target?.data == null) return null;
        int? kinship = LocalOfficeLoyaltyService.Kinship(governor, target);
        long? appointer = LocalOfficeLoyaltyService.ReadAppointmentRuler(office, governor, military: false);
        bool? firstAppointed = appointer.HasValue ? appointer == target.getID() : null;
        int? prestige = LocalOfficeLoyaltyCore.LocalPrestige(ReadPrestige(target), LocalOfficeLoyaltyService.Reach(office));
        return LoyalistResponsePlanner.AuthoritySupport(prestige, hasLegalTitle, kinship, firstAppointed);
    }

    private static int? ReadPrestige(Actor actor)
    {
        if (actor?.stats == null || !Finite(actor.stats["stewardship"]) || !Finite(actor.stats["warfare"]) ||
            !Finite(actor.stats["diplomacy"])) return null;
        return RulerPrestigeService.Personal(actor);
    }

    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
