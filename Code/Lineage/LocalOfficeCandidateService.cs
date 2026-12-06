using System.Reflection;
using HarmonyLib;

namespace Chinese_Name.lineage;

/// <summary>当前职务与原始兵力事实。各玩法自行核验门槛和兵力归权。</summary>
internal readonly struct LocalOfficeSnapshot
{
    internal readonly City City;
    internal readonly Kingdom Kingdom;
    internal readonly Army Army;
    internal readonly Actor Governor, MilitaryOfficer;
    internal readonly int? CityWarriors;

    internal LocalOfficeSnapshot(City city, Kingdom kingdom, Army army, Actor governor, Actor militaryOfficer,
        int? cityWarriors)
    {
        City = city;
        Kingdom = kingdom;
        Army = army;
        Governor = governor;
        MilitaryOfficer = militaryOfficer;
        CityWarriors = cityWarriors;
    }

    internal bool Valid => City != null;
    internal bool IsCapital => Valid && Kingdom.capital == City;
    internal Actor DistinctMilitaryOfficer =>
        Governor != null && MilitaryOfficer != null && MilitaryOfficer.getID() == Governor.getID()
            ? null : MilitaryOfficer;
}

internal static class LocalOfficeCandidateService
{
    private static readonly FieldInfo CityKingdom = AccessTools.Field(typeof(City), "kingdom");

    internal static LocalOfficeSnapshot Capture(City city)
    {
        if (city?.data == null || city.isRekt()) return default;
        var kingdom = CityKingdom?.GetValue(city) as Kingdom;
        if (kingdom?.data == null || kingdom.isRekt()) return default;

        Actor governor = city.leader;
        if (governor?.getData() is not { id: > 0 } || governor.isRekt() || !governor.isAlive() ||
            governor.kingdom != kingdom || governor.city != city || !PoliticalEligibility.CanHoldOffice(governor))
            governor = null;

        Army army = city.army;
        if (army?.data == null || army.isRekt() || army.getCity() != city || army.getKingdom() != kingdom) army = null;
        Actor militaryOfficer = army == null ? null : MilitaryOfficerService.Current(city);
        return new LocalOfficeSnapshot(city, kingdom, army, governor, militaryOfficer, city.countWarriors());
    }
}
