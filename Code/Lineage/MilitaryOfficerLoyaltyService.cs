using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class LocalOfficeLoyaltyService
{
    internal static LocalOfficeLoyaltyBreakdown? Read(Army army)
    {
        LocalOfficeSnapshot office = LocalOfficeCandidateService.Capture(army?.getCity());
        return office.Army == army ? Read(office, military: true) : null;
    }

    internal static LocalOfficeLoyaltyBreakdown? Read(City city) => Read(LocalOfficeCandidateService.Capture(city),
        military: false);

    internal static LocalOfficeLoyaltyBreakdown? Read(LocalOfficeSnapshot office, bool military, int? nationalTroops = null)
    {
        Actor holder = military ? office.MilitaryOfficer : office.Governor;
        if (holder == null) return null;
        Kingdom kingdom = office.Kingdom;
        Actor ruler = kingdom.king;
        ReignRecord term = null;
        if (ruler?.data != null && ruler.isAlive() && ruler.kingdom == kingdom &&
            LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord reigning) && reigning.toId == ruler.getID())
            term = reigning;
        int years = term == null ? -1 : RulerPrestigeCore.ReignYears(term.year, Date.getCurrentYear());
        int? phase = term != null &&
            LineageLedger.TryGetDynastyPhase(kingdom.getID(), term.dynastyIndex, out DynastyPhaseRecord state) &&
            state.evidenceVersion == DynastyPhaseCore.EvidenceVersion && state.phase != DynastyPhaseCore.Unknown
            ? DynastyPhaseCore.LoyaltyBonus(state.phase) : null;
        WarLoyaltyCore.Loyalty war = LineageRules.WAR_LOYALTY_ENABLED ? WarLoyaltySystem.Read(kingdom) :
            new WarLoyaltyCore.Loyalty(0, true, 0);
        long? appointer = ReadAppointmentRuler(office, holder, military);
        var personal = ReadPersonalFactors(office, holder, term != null ? ruler : null);
        return LocalOfficeLoyaltyCore.Evaluate(new LocalOfficeLoyaltyInput(
            term == null ? null : SameHouse(holder.clan, ruler.clan),
            term == null || !appointer.HasValue ? null : appointer == ruler.getID(),
            years < 0 || ruler.stats == null ? null : Math.Min(20, RulerPrestigeService.Read(ruler, years) / 2),
            phase, TraitsAndEthos(holder), war.VictoryKnown ? war.Victory : null, war.Pressure,
            military ? Concentration(office, nationalTroops) : 0, personal.Governance, personal.Mood,
            personal.Relations, personal.MinorRuler, RealmCapacityService.OverCapacityLoyalty(office.City)));
    }

    internal static long? ReadAppointmentRuler(LocalOfficeSnapshot office, Actor holder, bool military)
    {
        if (holder == null) return null;
        long kingdomId = office.Kingdom.getID();
        return military
            ? LineageLedger.ReadGeneralshipAppointmentRuler(office.Army.getID(), holder.getID(), kingdomId)
            : LineageLedger.ReadLordshipAppointmentRuler(office.City.getID(), holder.getID(), kingdomId);
    }

    internal static (int? Governance, int? Mood, int? Relations, int? MinorRuler) ReadPersonalFactors(
        LocalOfficeSnapshot office, Actor holder, Actor ruler)
    {
        if (holder?.stats == null) return default;
        int mood = (int)holder.stats["loyalty_mood"];
        if (ruler?.stats == null || AssetManager.traits == null) return (null, mood, null, null);
        int governance = RulerPrestigeService.Governance(ruler) - RulerPrestigeService.Governance(holder);
        int relations = (int)holder.stats["loyalty_traits"] + AssetManager.traits.checkTraitsMod(holder, ruler);
        if (holder.asset != null && ruler.asset != null && holder.asset.id != ruler.asset.id)
            relations += holder.hasXenophobic() || ruler.hasXenophobic() ? -25 : holder.hasXenophiles() ? 20 : 0;
        Culture culture = office.City.culture;
        if (culture != null && culture == office.Kingdom.culture &&
            (culture.hasTrait("patriarchy") && !ruler.isSexMale() ||
             culture.hasTrait("matriarchy") && !ruler.isSexFemale())) relations -= 50;
        return (governance, mood, relations, ruler.getAge() < 18 ? -50 : 0);
    }

    internal static LoyalistResponsePlanner.SupportEvidence ReadSupportEvidence(LocalOfficeSnapshot office,
        Actor holder, Actor contender, long? appointer)
    {
        if (holder?.data == null || contender?.data == null) return default;
        long contenderId = contender.getID();
        KinshipResult kin = KinshipRules.Describe(LineageLedger.Graph, holder.getID(), contenderId);
        bool closeKin = holder != contender && kin.known && kin.related && kin.fromDistance + kin.toDistance <= 3;
        var personal = ReadPersonalFactors(office, holder, contender);
        return new LoyalistResponsePlanner.SupportEvidence(closeKin, appointer == contenderId,
            personal.Governance + personal.Mood + personal.Relations + personal.MinorRuler);
    }

    private static bool? SameHouse(Clan first, Clan second)
    {
        if (first == null || second == null) return false;
        if (first.data == null || second.data == null || first.isRekt() || second.isRekt()) return null;
        if (first == second) return true;
        var firstLine = new HashSet<long>();
        var secondLine = new HashSet<long>();
        bool firstComplete = ReadHouse(first, firstLine);
        bool secondComplete = ReadHouse(second, secondLine);
        if (firstLine.Overlaps(secondLine)) return true;
        return firstComplete && secondComplete ? false : null;
    }

    private static bool ReadHouse(Clan clan, HashSet<long> line)
    {
        long id = clan.getID();
        while (id >= 0 && line.Add(id))
        {
            LineageLedger.TryGetClan(id, out ClanRecord record);
            long recordedParent = record?.parentClanId ?? -1;
            long mapParent = -1;
            int tier = 0;
            if (clan?.data != null)
            {
                clan.data.get(DataS.parent_clan_id, out mapParent, -1L);
                clan.data.get(DataS.clan_tier, out tier, 0);
            }
            // A missing ledger mirror is not a missing branch when the map stores its parent.
            if (mapParent >= 0 && recordedParent >= 0 && mapParent != recordedParent) return false;
            long parent = mapParent >= 0 ? mapParent : recordedParent;
            if (parent < 0)
            {
                if (tier == 2 || record?.foundingCause == ClanFoundingCauses.Subline) return false;
                return tier == 1 || record?.foundedKnown == true && !string.IsNullOrEmpty(record.foundingCause);
            }
            clan = KinUtils.LoadClan(parent);
            id = parent;
        }
        return false;
    }

    private static int? TraitsAndEthos(Actor officer)
    {
        int ethos = 0;
        if (officer.clan != null)
        {
            if (officer.clan.data == null ||
                !LineageLedger.TryGetClan(officer.clan.getID(), out ClanRecord clan)) return null;
            ethos = clan.ethos == TraitIds.ETHOS_CIVIC ? 10 : clan.ethos == TraitIds.ETHOS_WARLORD ? -10 : 0;
        }
        int positive = officer.hasTrait(TraitIds.LOYAL) || officer.hasTrait(TraitIds.ORDERLY) ? 10 : 0;
        int negative = officer.hasTrait(TraitIds.COVETOUS) || officer.hasTrait(TraitIds.DOMINEERING) ? 10 : 0;
        return Math.Max(-15, Math.Min(15, positive - negative + ethos));
    }

    private static int? Concentration(LocalOfficeSnapshot office, int? nationalTroops)
    {
        if (office.City.getLoyalty() >= LineageRules.REBELLION_LOYALTY_FLOOR) return 0;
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
        int tiers = 0, count = 0;
        foreach (Actor actor in ArmyHistoryService.ActiveMembers(army))
        {
            VeteranProgress progress = VeteranService.Read(actor);
            if (progress.FirstObservedYear < 0) return null;
            tiers += progress.Tier;
            count++;
        }
        return count == 0 ? 0 : (double)tiers / (3 * count);
    }
}
