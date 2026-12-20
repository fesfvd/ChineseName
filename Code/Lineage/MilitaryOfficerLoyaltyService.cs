using System;
using System.Runtime.CompilerServices;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class LocalOfficeLoyaltyService
{
    internal sealed class CityReading
    {
        internal int Regional, Capacity, DynastyPhase;
        internal bool Combined;
        internal LocalOfficeLoyaltyBreakdown? Governor, Officer;
        internal int Total => LocalAreaLoyaltyCore.Total(Regional, Governor, Officer, Combined);
    }

    private static readonly ConditionalWeakTable<City, CityReading> CityReadings = new();

    internal static CityReading LastReading(City city) =>
        city != null && CityReadings.TryGetValue(city, out CityReading reading) ? reading : null;

    internal static int? ReadRegionalWithoutDynastyPhase(City city)
    {
        if (city?.kingdom == null || city.isRekt() || city.isCapitalCity()) return null;
        city.getLoyalty(true);
        CityReading reading = LastReading(city);
        return reading == null ? null : reading.Regional - reading.DynastyPhase;
    }

    internal static CityReading EvaluateCity(City city, int regional)
    {
        LocalOfficeSnapshot offices = LocalOfficeCandidateService.Capture(city);
        if (!offices.Valid || !LineageLedger.WorldReady)
        {
            CityReadings.Remove(city);
            return null;
        }

        CityReading reading = CityReadings.GetOrCreateValue(city);
        FillReading(reading, offices, regional);
        return reading;
    }

    internal static void FillReading(CityReading reading, LocalOfficeSnapshot offices, int regional, int? nationalTroops = null)
    {
        reading.Capacity = RealmCapacityService.OverCapacityLoyalty(offices.City);
        reading.Regional = regional + reading.Capacity;
        reading.DynastyPhase = DynastyPhaseSystem.LoyaltyFor(offices.Kingdom);
        reading.Combined = offices.MilitaryOfficer != null && offices.DistinctMilitaryOfficer == null;
        reading.Governor = Read(offices, military: false);
        reading.Officer = Read(offices, true, nationalTroops, reading.Regional);
    }

    internal static LocalOfficeLoyaltyBreakdown? Read(Army army)
    {
        LocalOfficeSnapshot office = LocalOfficeCandidateService.Capture(army?.getCity());
        return office.Army == army ? Read(office, military: true) : null;
    }

    internal static LocalOfficeLoyaltyBreakdown? Read(City city) => Read(LocalOfficeCandidateService.Capture(city),
        military: false);

    internal static LocalOfficeLoyaltyBreakdown? Read(LocalOfficeSnapshot office, bool military,
        int? nationalTroops = null, int? regional = null)
    {
        Actor holder = military ? office.MilitaryOfficer : office.Governor;
        if (holder == null) return null;
        return ReadHolder(office, holder, military, nationalTroops, null, regional);
    }

    /// <summary>禁军选任使用同一忠心模型；非现任者明确无知遇取零，有任职而提拔者失载保留未知。</summary>
    internal static LocalOfficeLoyaltyBreakdown? ReadCandidate(City capital, Actor holder, bool? appointment)
    {
        if (holder?.data == null || capital?.kingdom != holder.kingdom) return null;
        if (MilitaryOfficerService.IsCurrent(holder))
            return Read(LocalOfficeCandidateService.Capture(holder.army.getCity()), true);
        if (holder.city?.leader == holder)
            return Read(LocalOfficeCandidateService.Capture(holder.city), false);
        LocalOfficeSnapshot office = LocalOfficeCandidateService.Capture(capital);
        return office.Valid ? ReadHolder(office, holder, false, null, appointment) : null;
    }

    private static LocalOfficeLoyaltyBreakdown ReadHolder(LocalOfficeSnapshot office, Actor holder,
        bool military, int? nationalTroops, bool? appointment, int? regional = null)
    {
        Kingdom kingdom = office.Kingdom;
        Actor ruler = kingdom.king;
        int? prestige = RulerPrestigeService.Details(kingdom)?.Score;
        int? reach = Reach(office);
        long? appointer = ReadAppointmentRuler(office, holder, military);
        var personal = ReadPersonalFactors(office, holder, prestige.HasValue ? ruler : null);
        return LocalOfficeLoyaltyCore.Evaluate(new LocalOfficeLoyaltyInput(
            prestige.HasValue ? Kinship(holder, ruler) : null,
            prestige.HasValue ? appointment ?? (appointer.HasValue ? appointer == ruler.getID() : null) : null,
            prestige, personal.Favor, prestige.HasValue ? Control(ruler, reach) : null, reach, Risk(holder),
            subjectTraits: personal.SubjectTraits, rulerTraits: personal.RulerTraits,
            abilityGap: personal.AbilityGap, cultureRelation: personal.CultureRelation,
            concentratedCommand: military ? Concentration(office, nationalTroops, regional) : 0,
            mood: personal.Mood, minorRuler: personal.MinorRuler));
    }

    internal static int? Reach(LocalOfficeSnapshot office)
    {
        if (office.IsCapital) return 100;
        City capital = office.Kingdom?.capital;
        if (capital?.data == null || capital.isRekt() || capital.kingdom != office.Kingdom ||
            MapBox.width <= 0 || MapBox.height <= 0) return null;
        WorldTile origin = capital.getTile(), destination = office.City.getTile();
        if (origin == null || destination == null) return null;
        double horizontal = origin.x - destination.x, vertical = origin.y - destination.y;
        double ratio = Math.Sqrt((horizontal * horizontal + vertical * vertical) /
            ((double)MapBox.width * MapBox.width + (double)MapBox.height * MapBox.height));
        return LocalOfficeLoyaltyCore.Reach(ratio, ratio >= .45 ? office.City.isConnectedToCapital() : null);
    }

    internal static int? Kinship(Actor holder, Actor ruler) => LocalOfficeLoyaltyCore.Kinship(
        LineageLedger.Graph, holder.getID(), ruler.getID(), holder.hasTrait(TraitIds.FILIAL), holder.hasTrait(TraitIds.REBEL));

    private static int Risk(Actor holder) => (holder.hasTrait(TraitIds.RISK_TAKING) ? 6 : 0) -
        (holder.hasTrait(TraitIds.DELIBERATE) ? 6 : 0);

    private static int? Control(Actor ruler, int? reach) => ruler?.stats == null ? null :
        LocalOfficeLoyaltyCore.Control(ruler.stats["stewardship"], ruler.hasTrait(TraitIds.SUSPICIOUS), reach);

    internal static long? ReadAppointmentRuler(LocalOfficeSnapshot office, Actor holder, bool military)
    {
        if (holder == null) return null;
        long kingdomId = office.Kingdom.getID();
        return military
            ? LineageLedger.ReadGeneralshipAppointmentRuler(office.Army.getID(), holder.getID(), kingdomId)
            : LineageLedger.ReadLordshipAppointmentRuler(office.City.getID(), holder.getID(), kingdomId);
    }

    private static (int? Favor, int? Mood, int? SubjectTraits, int? RulerTraits, int? AbilityGap,
        int? CultureRelation, int? MinorRuler) ReadPersonalFactors(LocalOfficeSnapshot office, Actor holder, Actor ruler)
    {
        if (holder?.stats == null) return default;
        int mood = (int)holder.stats["loyalty_mood"];
        int? subjectTraits = SubjectTraitsAndEthos(holder);
        if (ruler?.stats == null) return (null, mood, subjectTraits, null, null, null, null);
        int? favor = LocalOfficeLoyaltyCore.Favor(ruler.stats["diplomacy"], ruler.hasTrait(TraitIds.MERCIFUL),
            ruler.hasTrait(TraitIds.FIERCE));
        int cultureRelation = 0;
        if (holder.asset != null && ruler.asset != null && holder.asset.id != ruler.asset.id)
            cultureRelation += holder.hasXenophobic() || ruler.hasXenophobic() ? -25 : holder.hasXenophiles() ? 20 : 0;
        Culture culture = office.City.culture;
        if (culture != null && culture == office.Kingdom.culture &&
            (culture.hasTrait("patriarchy") && !ruler.isSexMale() ||
             culture.hasTrait("matriarchy") && !ruler.isSexFemale())) cultureRelation -= 50;
        return (favor, mood, subjectTraits, LoyaltyTraitLedger.Ruler(ruler),
            LoyaltyTraitLedger.AbilityGap(holder, ruler), cultureRelation, ruler.getAge() < 18 ? -50 : 0);
    }

    internal static LoyalistResponsePlanner.SupportEvidence ReadSupportEvidence(LocalOfficeSnapshot office,
        Actor holder, Actor contender, long? appointer, bool challenger = false, bool protectsDynasty = false)
    {
        if (holder?.data == null || contender?.data == null) return default;
        int? reach = Reach(office);
        var personal = ReadPersonalFactors(office, holder, contender);
        int? action = challenger ? LocalOfficeLoyaltyCore.ActionModifier(Risk(holder), Control(office.Kingdom.king, reach),
            holder == contender && holder.hasTrait(TraitIds.COVETOUS), protectsDynasty) : 0;
        return new LoyalistResponsePlanner.SupportEvidence(Kinship(holder, contender), appointer == contender.getID(),
            personal.Favor + personal.Mood + personal.SubjectTraits + personal.RulerTraits +
            personal.AbilityGap + personal.CultureRelation + personal.MinorRuler, reach, action);
    }

    internal static int? SubjectTraitsAndEthos(Actor officer)
    {
        if (officer?.data == null) return null;
        int ethos = 0;
        if (officer.clan != null)
        {
            if (officer.clan.data == null ||
                !LineageLedger.TryGetClan(officer.clan.getID(), out ClanRecord clan)) return null;
            ethos = clan.ethos == TraitIds.ETHOS_CIVIC ? -5 : clan.ethos == TraitIds.ETHOS_WARLORD ? -10 : 0;
        }
        return Math.Min(LoyaltyTraitCore.SubjectPositiveCap, LoyaltyTraitLedger.Subject(officer) + ethos);
    }

    internal static int? Concentration(LocalOfficeSnapshot office, int? nationalTroops, int? regional)
    {
        if (!regional.HasValue)
        {
            office.City.getLoyalty();
            regional = LastReading(office.City)?.Regional;
            if (!regional.HasValue) return null;
        }
        if (regional >= LineageRules.REBELLION_LOYALTY_FLOOR) return 0;
        int troops = ActiveTroops(office.Army);
        if (troops == 0) return 0;
        int national = nationalTroops ?? NationalTroops(office.Kingdom);
        if (national < troops) return null;
        if ((long)troops * 3 < national) return 0;
        double? veterans = ArmyVeterans(office.Army);
        return veterans.HasValue ? -(5 + (int)Math.Round(5.0 * troops / national + 5 * veterans.Value,
            MidpointRounding.AwayFromZero)) : null;
    }

    internal static int ActiveTroops(Army army)
    {
        int count = 0;
        foreach (Actor actor in ArmyHistoryService.ActiveMembers(army)) count++;
        return count;
    }

    internal static int NationalTroops(Kingdom kingdom)
    {
        int count = 0;
        foreach (City city in kingdom.getCities())
        {
            Army army = city?.army;
            if (army?.data != null && army.getCity() == city && army.getKingdom() == kingdom)
                count += ActiveTroops(army);
        }
        return count;
    }

    internal static double? ArmyVeterans(Army army)
    {
        if (!LineageRules.VETERAN_ENABLED) return 0;
        double strength = 0;
        int count = 0;
        foreach (Actor actor in ArmyHistoryService.ActiveMembers(army))
        {
            double? contribution = VeteranService.Strength(actor);
            if (!contribution.HasValue) return null;
            strength += contribution.Value;
            count++;
        }
        return count == 0 ? 0 : strength / count;
    }
}
