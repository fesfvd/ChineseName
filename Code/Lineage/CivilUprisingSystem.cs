using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using Newtonsoft.Json;

namespace Chinese_Name.lineage;

/// <summary>单城民变（5.11.6e–f）。城存积怨，起义势力存其首义、战果及立国节点。</summary>
internal static class CivilUprisingSystem
{
    private const int RequiredSupporters = 2;

    private sealed class Uprising
    {
        public long courtId, cityId, leaderId, governorId, capitalId;
        public long[] originalCities, supporterIds;
        public int year;
        public string cityName, leaderName, governorName, armyName, eventName, declaration;
        public bool governorKilled, outbreakRecorded, capitalCaptured, tookCourt, warSettled;
        public long warId = -1;
        public int victoryYear = -1, foundedYear = -1;
        public string stateName;
    }

    private sealed class CachedUprising
    {
        internal Uprising Value;
    }

    private static readonly ConditionalWeakTable<KingdomData, CachedUprising> Uprisings = new();
    private static Uprising _founding;

    internal static bool IsMilitarySide(Kingdom kingdom, Actor actor = null) =>
        IsOpeningSide(kingdom, actor) || Read(kingdom) is { foundedYear: < 0 };

    private static bool IsOpeningSide(Kingdom kingdom, Actor actor) =>
        _founding != null && kingdom?.data != null && kingdom.getID() != _founding.courtId &&
        (actor ?? kingdom.king)?.data?.id == _founding.leaderId;

    internal static bool TryNameOpeningSide(Kingdom kingdom, Actor actor)
    {
        if (!IsOpeningSide(kingdom, actor)) return false;
        kingdom.data.name = _founding.armyName;
        Save(kingdom, _founding);
        return true;
    }

    internal static bool TryNameWar(War war, Kingdom court, Kingdom side, WarTypeAsset type)
    {
        if (war?.data == null || type != WarTypeLibrary.rebellion || Read(side) is not { foundedYear: < 0 } uprising ||
            court?.data?.id != uprising.courtId) return false;
        war.data.name = uprising.eventName;
        return true;
    }

    internal static void ResetDistress(City city)
    {
        if (city?.data == null) return;
        city.data.get(DataS.civil_uprising_distress, out string previous, string.Empty);
        if (!string.IsNullOrEmpty(previous)) city.data.set(DataS.civil_uprising_distress, string.Empty);
    }

    internal static void Annual()
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || World.world?.cities == null) return;
        var sides = new List<Kingdom>();
        foreach (Kingdom kingdom in World.world.kingdoms.list)
            if (Read(kingdom) is { foundedYear: < 0 }) sides.Add(kingdom);
        foreach (Kingdom kingdom in sides) Advance(kingdom, Read(kingdom));

        if (PlotsLibrary.rebellion?.isAllowedByWorldLaws() != true) return;
        int year = Date.getCurrentYear();
        var candidates = new List<City>();
        foreach (City city in World.world.cities)
        {
            if (city?.data == null || city.isRekt() || city.kingdom?.data == null || city.kingdom.isRekt() ||
                city.isCapitalCity() || IsMilitarySide(city.kingdom) || city.kingdom.countCities() <= 1 || !city.kingdom.hasCapital()) continue;
            if (ObserveDistress(city, year)) candidates.Add(city);
        }
        foreach (City city in candidates) TryOpen(city, year);
    }

    private static bool ObserveDistress(City city, int year)
    {
        city.data.get(DataS.civil_uprising_distress, out string prior, string.Empty);
        CivilUprisingDistress distress = Load<CivilUprisingDistress>(prior);
        if (distress?.lastYear == year) return false;
        int? loyalty = LocalOfficeLoyaltyService.ReadRegionalWithoutDynastyPhase(city);
        distress = CivilUprisingDistress.Observe(distress, city.kingdom.getID(), year,
            loyalty, city.getPopulationPeople(), out bool ready);
        if (distress != null) city.data.set(DataS.civil_uprising_distress, JsonConvert.SerializeObject(distress));
        else if (!string.IsNullOrEmpty(prior)) city.data.set(DataS.civil_uprising_distress, string.Empty);
        return ready;
    }

    private static void TryOpen(City city, int year)
    {
        Kingdom court = city.kingdom;
        if (court?.data == null || court.isRekt() || !court.hasCapital() || court.countCities() <= 1 ||
            city.isCapitalCity() || IsMilitarySide(court) || city.leader is not Actor governor ||
            governor.data == null || !governor.isAlive()) return;

        Actor leader = null;
        (float Warfare, float Stewardship, long IdPriority) bestCommand = default;
        var residents = new List<long>();
        foreach (Actor resident in city.units)
        {
            if (resident?.data == null || !resident.isAlive() || !resident.isAdult() || resident.isWarrior() ||
                resident.city != city || resident.kingdom != court || resident == governor || resident.isKing() ||
                resident.hasTrait("pacifist") || MilitaryOfficerService.IsCurrent(resident) ||
                !PoliticalEligibility.CanHoldOffice(resident)) continue;
            residents.Add(resident.getID());
            if (!PatriarchalSystem.CanFoundKingdom(resident)) continue;
            var command = (resident.stats["warfare"], resident.stats["stewardship"], -resident.getID());
            if (leader == null || command.CompareTo(bestCommand) > 0)
            {
                leader = resident;
                bestCommand = command;
            }
        }
        if (leader == null || residents.Count <= RequiredSupporters) return;

        var originalCities = new List<long>();
        foreach (City owned in court.getCities())
            if (owned?.data != null && owned.kingdom == court) originalCities.Add(owned.getID());
        residents.Remove(leader.getID());
        residents.Sort();
        string cityName = city.name;
        var uprising = new Uprising
        {
            courtId = court.getID(), cityId = city.getID(), capitalId = court.capital.getID(),
            leaderId = leader.getID(), governorId = governor.getID(), originalCities = originalCities.ToArray(), year = year,
            supporterIds = residents.GetRange(0, RequiredSupporters).ToArray(),
            cityName = cityName, leaderName = leader.getName(), governorName = governor.getName(),
            armyName = CivilUprisingNaming.ArmyName(cityName), eventName = CivilUprisingNaming.EventName(cityName),
            declaration = CivilUprisingNaming.Declaration(city.getID(), year, RealmCapacityService.OverCapacityLoyalty(city) < 0)
        };
        _founding = uprising;
        try
        {
            SuccessionEffects.FoundCivilUprisingSide(city, leader);
        }
        finally
        {
            _founding = null;
        }
        Kingdom side = city.kingdom;
        if (side?.data != null && side != court && Read(side) == uprising) Advance(side, uprising);
    }

    private static void Advance(Kingdom side, Uprising uprising)
    {
        if (uprising == null || side == null || side.isRekt() || !side.hasCities()) return;
        Kingdom court = World.world.kingdoms.get(uprising.courtId);
        if (!uprising.outbreakRecorded)
        {
            City seed = World.world.cities.get(uprising.cityId);
            if (seed?.kingdom != side) return;
            Actor governor = World.world.units.get(uprising.governorId);
            if (governor?.isAlive() == true)
                uprising.governorKilled = SuccessionEffects.ExecuteLocalClashLoser(governor);
            string text = CivilUprisingNaming.Outbreak(uprising.cityName, uprising.leaderName, uprising.governorName,
                uprising.governorKilled, uprising.armyName, uprising.eventName, uprising.declaration);
            Record(side, uprising, CountryEventKind.CivilUprising, uprising.year, text);
            uprising.outbreakRecorded = true;
            Save(side, uprising);
        }
        if (uprising.victoryYear >= 0)
        {
            FoundState(side, uprising);
            return;
        }
        if (uprising.warSettled || court == null || court.isRekt()) return;
        if (uprising.warId >= 0)
        {
            War existing = World.world.wars.get(uprising.warId);
            if (existing?.hasEnded() == true) ObserveClosure(existing);
            return;
        }
        War war = World.world.wars.getWar(court, side, true) ?? SuccessionEffects.StartMilitaryWar(court, side);
        if (war?.data == null || war.getAsset() != WarTypeLibrary.rebellion ||
            !war.isMainDefender(side) || !war.isMainAttacker(court)) return;
        uprising.warId = war.getID();
        Save(side, uprising);
    }

    internal static void ObserveCapture(City city, Kingdom prior, Kingdom winner)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        if (Read(prior) is { foundedYear: < 0, warSettled: false } fallen && !prior.hasCities())
            FinishWithoutState(prior, fallen, Date.getCurrentYear(), "失其最后一城，起义败。");
        if (city?.kingdom != winner || Read(winner) is not { foundedYear: < 0, warId: >= 0 } uprising ||
            prior?.data?.id != uprising.courtId) return;
        if (city.getID() == uprising.capitalId && !uprising.capitalCaptured)
        {
            uprising.capitalCaptured = true;
            Save(winner, uprising);
        }
        War war = World.world.wars.get(uprising.warId);
        if (war != null && !war.hasEnded() && TakesCourt(winner, uprising))
            World.world.wars.endWar(war, WarWinner.Defenders);
    }

    internal static void ObserveClosure(War war)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || war?.data == null || !war.hasEnded()) return;
        Kingdom side = World.world.kingdoms.get(war.data.main_defender);
        if (Read(side) is not { foundedYear: < 0, warSettled: false } uprising || uprising.warId != war.getID()) return;
        int year = Date.getCurrentYear();
        if (war.data.winner == WarWinner.Defenders && side.hasCities())
        {
            if (uprising.victoryYear < 0)
            {
                uprising.victoryYear = year;
                uprising.tookCourt = TakesCourt(side, uprising);
                Save(side, uprising);
            }
            FoundState(side, uprising);
        }
        else
        {
            string result = war.data.winner == WarWinner.Attackers || !side.hasCities() ? "起义败。" : "战罢，仍称军。";
            FinishWithoutState(side, uprising, year, result);
        }
    }

    private static void FinishWithoutState(Kingdom side, Uprising uprising, int year, string outcome)
    {
        Record(side, uprising, CountryEventKind.CivilUprisingOutcome, year, uprising.armyName + outcome);
        uprising.warSettled = true;
        Save(side, uprising);
    }

    private static bool TakesCourt(Kingdom side, Uprising uprising)
    {
        if (!uprising.capitalCaptured || World.world.cities.get(uprising.capitalId)?.kingdom != side) return false;
        int controlled = 0;
        foreach (long cityId in uprising.originalCities)
            if (World.world.cities.get(cityId)?.kingdom == side) controlled++;
        return controlled >= 2 && controlled > uprising.originalCities.Length / 2;
    }

    private static void FoundState(Kingdom side, Uprising uprising)
    {
        Actor founder = side.king;
        if (uprising.foundedYear >= 0 || !side.hasCities() || !PatriarchalSystem.CanFoundKingdom(founder)) return;
        string name = uprising.stateName ?? RealmNamer.GenerateName(side, candidate => candidate != uprising.armyName);
        if (string.IsNullOrWhiteSpace(name)) return;
        uprising.stateName = name;
        Save(side, uprising);

        int year = uprising.victoryYear;
        side.data.name = name;
        RealmNamer.ResetVanillaHistoryForNewDynasty(side);
        LineageLedger.SetPendingOrigin(CountryOrigins.CivilUprisingFounded, uprising.courtId);
        try
        {
            LineageLedger.RecordCountryFounded(side.getID(), name, year, "民变立国", LineageLedger.ResolveHouseSurname(founder));
            uprising.foundedYear = year;
            uprising.warSettled = true;
            Save(side, uprising);
            PatriarchalSystem.ApplyFounding(side, PatriarchalSystem.EvaluateFounding(founder));
            if (PatriarchalSystem.FindClanOnNewKingdom && !founder.hasClan() && founder.hasCity())
                World.world.clans.newClan(founder, true);
            AccessionCoordinator.RecordAccession(side, -1, null, founder, false,
                pContext: new AccessionContext(year: year));
            string text = CivilUprisingNaming.Founding(uprising.armyName, founder.getName(), RealmName.Derive(name), uprising.tookCourt);
            Record(side, uprising, CountryEventKind.CivilUprisingOutcome, year, text);
        }
        finally { LineageLedger.ClearPendingOrigin(); }
    }

    private static void Record(Kingdom side, Uprising uprising, string kind, int year, string text)
    {
        LineageLedger.RecordCountryEvent(uprising.courtId, kind, year, side.getID(), uprising.cityId,
            uprising.cityName, null, null, text, uprising.armyName);
        LineageLedger.RecordCountryEvent(side.getID(), kind, year, uprising.courtId, uprising.cityId,
            uprising.cityName, null, side.name, text);
        LineageLedger.RequestChronicleFlush();
    }

    private static Uprising Read(Kingdom kingdom)
    {
        if (kingdom?.data == null) return null;
        if (Uprisings.TryGetValue(kingdom.data, out CachedUprising cached)) return cached.Value;
        kingdom.data.get(DataS.civil_uprising, out string json, string.Empty);
        Uprising uprising = Load<Uprising>(json);
        if (uprising != null) Uprisings.GetOrCreateValue(kingdom.data).Value = uprising;
        return uprising;
    }

    private static T Load<T>(string json) where T : class
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonConvert.DeserializeObject<T>(json); }
        catch (JsonException e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 民变状态读入失败：" + e.Message);
            return null;
        }
    }

    private static void Save(Kingdom kingdom, Uprising uprising)
    {
        kingdom.data.set(DataS.civil_uprising, JsonConvert.SerializeObject(uprising));
        Uprisings.GetOrCreateValue(kingdom.data).Value = uprising;
    }
}
