using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.ui;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal sealed class CourtOverview
{
    internal string Name, RegentKind;
    internal CourtPoliticalReview Review;
    internal CourtPerson Ruler, Regent, Heir;
    internal bool HeirDeclared;
    internal int Troops, UnassignedTroops, UnclannedTroops, UncommandedTroops, Year, Population, UnclannedPopulation;
    internal long ResidentFingerprint;
    internal long DesignatedId, DesignatingKingId;
    internal readonly List<CourtPerson> Royals = new(), People = new();
    internal readonly List<CourtCity> Cities = new();
    internal readonly List<CourtClan> Clans = new();
    internal readonly List<CourtArmy> Armies = new();
    internal readonly List<CourtEstate> Estates = new();
    internal readonly Dictionary<long, CourtCity> ByCity = new();
}

internal sealed class CourtEstate
{
    internal int Tier, ClanCount, Population, Governors, Commanders, Troops;
}

internal sealed class CourtCity
{
    internal long Id;
    internal string Name;
    internal City City;
    internal bool IsCapital, Combined;
    internal int? Loyalty;
    internal CourtPerson Governor, Officer;
    internal CourtArmy Army;
    internal LocalOfficeLoyaltyService.CityReading Reading;
    internal int? Regional => Reading?.Regional;
    internal LocalOfficeLoyaltyBreakdown? GovernorLoyalty => Reading?.Governor;
    internal LocalOfficeLoyaltyBreakdown? OfficerLoyalty => Reading?.Officer;
    internal LocalRevoltReadiness Readiness = LocalRevoltReadiness.Unknown;
    internal LocalLoyaltyAlert Alert => Loyalty.HasValue
        ? LocalAreaLoyaltyCore.Alert(Loyalty.Value, Readiness, GovernorLoyalty, OfficerLoyalty) : LocalLoyaltyAlert.Unknown;
    internal readonly List<(string Label, int Points)> RegionalFactors = new();
}

internal sealed class CourtPerson
{
    internal long Id;
    internal Actor Actor;
    internal int Age;
    internal bool Royal;
    internal string Name, Relation, Title, Temperament;
    internal CourtClan Clan;
    internal CourtCity City;
    internal CourtArmy Army;
    internal LocalOfficeLoyaltyBreakdown? Loyalty;
    internal string Branch => Clan?.Branch(Id) ?? UiKit.Localize("cn_lineage_room_unknown", "房支资料不足");
    internal string Marriage
    {
        get
        {
            Actor spouse = Actor.lover;
            return spouse?.data != null && spouse.isAlive() && spouse.lover == Actor
                ? UiKit.Localize("cn_court_spouse", "配偶") + " · " + spouse.getName() + " · " +
                    (spouse.clan?.name ?? UiKit.Localize("cn_court_spouse_clan_unknown", "族属未详"))
                : UiKit.Localize("cn_court_marriage_unknown", "未见现婚记录");
        }
    }

    internal void AddTitle(string title) => Title = string.IsNullOrEmpty(Title) ? title : Title + "兼" + title;
}

internal sealed class CourtArmy
{
    internal long Id;
    internal string Name;
    internal Army Army;
    internal CourtPerson Commander;
    internal CourtCity City;
    internal int Troops;
    internal int? Veterans;
    internal bool IsGuard;
}

internal sealed class CourtClan
{
    internal long Id;
    internal string Name;
    internal Clan Clan;
    internal int Governors, Commanders, Troops, Population, CityCount, Renown;
    internal int PedigreeTier;
    internal string Standing = "";
    internal readonly Dictionary<long, string> ResidentCities = new();
    internal bool Royal, Imperial, InLaw;
    internal readonly List<CourtPerson> Members = new();
    internal readonly List<CourtArmy> Armies = new();
    private Dictionary<long, string> _branches;

    internal IEnumerable<string> Marriages
    {
        get
        {
            foreach (ClanTie tie in LineageLedger.ClanTies(Id))
            {
                if (tie?.kind != ClanTieKind.Marriage) continue;
                long other = tie.fromClanId == Id ? tie.toClanId : tie.fromClanId;
                if (other < 0 || other == Id) continue;
                yield return "通婚 · " + ClanIndexData.PeerName(other) + (tie.year > 0 ? $" · {tie.year}年" : "");
            }
        }
    }

    internal string Branch(long actorId)
    {
        if (_branches == null) ReadBranches();
        return _branches.TryGetValue(actorId, out string branch) ? branch : UiKit.Localize("cn_lineage_room_unknown", "房支资料不足");
    }

    private void ReadBranches()
    {
        _branches = new Dictionary<long, string>();
        ClanLineageGraph graph = ClanChiefTable.CachedClanGraph(Clan);
        if (graph == null || !graph.nodes.ContainsKey(graph.founderId)) return;
        _branches.Add(graph.founderId, UiKit.Localize("cn_court_founder", "本宗始祖"));
        if (!ClanChiefTable.TryResolveDescent(Clan, out var law)) return;
        var rooms = graph.BuildFounderRoomGraph(graph.founderId, law, out var numbers);
        var parents = new Dictionary<long, List<long>>();
        foreach (ClanLineageEdge edge in rooms.edges)
        {
            if (!parents.TryGetValue(edge.childId, out var list)) parents.Add(edge.childId, list = new());
            list.Add(edge.parentId);
        }
        foreach (CourtPerson member in Members)
        {
            if (member.Id == graph.founderId) continue;
            var pending = new Stack<long>();
            var seen = new HashSet<long>();
            var names = new List<string>();
            pending.Push(member.Id);
            while (pending.Count > 0)
            {
                long id = pending.Pop();
                if (!seen.Add(id) || !parents.TryGetValue(id, out var ancestors)) continue;
                foreach (long parent in ancestors)
                {
                    if (parent != graph.founderId) pending.Push(parent);
                    else names.Add((numbers.TryGetValue(id, out int order) ? $"第{order}房 · " : "") +
                        (string.IsNullOrEmpty(rooms.nodes[id].name) ? "失名" : rooms.nodes[id].name) + "一支");
                }
            }
            if (names.Count > 0) _branches[member.Id] = string.Join("、", names);
        }
    }
}

internal sealed class CourtOverviewService
{
    private readonly CourtOverview _court = new();
    private readonly Dictionary<long, CourtPerson> _people = new();
    private readonly Dictionary<long, CourtClan> _clans = new();
    private readonly HashSet<long> _armies = new();
    private Dictionary<long, AncestorStep> _rulerAncestors;

    internal static CourtOverview Read(Kingdom kingdom) => new CourtOverviewService().Capture(kingdom);

    private CourtOverview Capture(Kingdom kingdom)
    {
        _court.Name = kingdom.name;
        _court.Year = Date.getCurrentYear();
        kingdom.data.get(DataS.designated_heir_id, out _court.DesignatedId, -1L);
        kingdom.data.get(DataS.designated_heir_king_id, out _court.DesignatingKingId, -1L);
        _court.Ruler = Person(CurrentKing(kingdom));
        if (_court.Ruler != null) _court.Ruler.Temperament = Traits(_court.Ruler.Actor,
            TraitIds.MERCIFUL, TraitIds.FIERCE, TraitIds.SUSPICIOUS);
        if (_court.Ruler != null) _rulerAncestors = LineageLedger.Graph?.Ancestors(_court.Ruler.Id, KinshipRules.FULL_DEPTH);
        _court.Ruler?.AddTitle(PersonIdentityService.ReadRulerTitle(kingdom));
        _court.Regent = Person(Regent(kingdom, out ReignRecord reign));
        _court.RegentKind = _court.Regent == null ? "" : reign.regentKind == RegentKinds.Mother
            ? UiKit.Localize("cn_court_mother_regent", "母后辅政") : UiKit.Localize("cn_court_elder_regent", "宗亲辅政");
        _court.Regent?.AddTitle(_court.RegentKind);
        _court.Heir = Person(PatriarchalSystem.ReadCourtHeir(kingdom, out _court.HeirDeclared, out var candidates));
        _court.Heir?.AddTitle(_court.HeirDeclared ? UiKit.Localize("trait_cn_heir", "储君") : UiKit.Localize("cn_court_presumed", "推定首位"));
        _court.Review = new CourtPoliticalReview(kingdom, reign, _court.Year);
        var offices = new List<LocalOfficeSnapshot>();
        foreach (City city in kingdom.getCities())
        {
            LocalOfficeSnapshot office = LocalOfficeCandidateService.Capture(city);
            if (office.Kingdom != kingdom || _court.ByCity.ContainsKey(city.getID())) continue;
            offices.Add(office);
            AddCity(office);
        }
        foreach (var office in offices) ReadLoyalty(office);
        CaptureResidents(kingdom);
        _court.Cities.Sort((left, right) => left.IsCapital == right.IsCapital ? left.Id.CompareTo(right.Id) : left.IsCapital ? -1 : 1);
        LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country);
        long founder = country?.Current()?.founderId ?? -1;
        var relatives = new HashSet<long>();
        if (candidates != null)
            foreach (KingdomCandidate candidate in candidates)
            {
                relatives.Add(candidate.Id);
                if (!_people.ContainsKey(candidate.Id)) Person(World.world.units.get(candidate.Id))?.AddTitle(UiKit.Localize("cn_court_royal_kin", "宗亲"));
            }
        var inLaws = MagistrateService.CollectRoyalInLaws(kingdom, _court.HeirDeclared ? _court.Heir?.Actor : null);
        bool reigning = FertilityRanker.IsReigningKing(kingdom.king);
        bool imperial = PersonIdentityService.IsImperial(kingdom);
        foreach (CourtClan clan in _court.Clans)
        {
            clan.Renown = System.Math.Max(0, (int)clan.Clan.getRenown());
            clan.PedigreeTier = ClanRenownCore.Tier(clan.Renown);
            clan.Standing = ClanResidenceService.Standing(LineageLedger.FindClan(clan.Id));
            clan.Royal = reigning && clan == _court.Ruler?.Clan;
            clan.Imperial = clan.Royal && imperial;
            clan.InLaw = !clan.Royal && inLaws.Contains(clan.Id);
        }
        foreach (CourtPerson person in _court.People)
        {
            person.Royal = person == _court.Ruler || founder > 0 && LineageLedger.IsRestorationRoyal(founder, person.Id);
            if (person.Royal || person == _court.Regent || person == _court.Heir ||
                person.Clan?.InLaw == true || relatives.Contains(person.Id))
                _court.Royals.Add(person);
        }
        for (int tier = 5; tier >= 0; tier--)
        {
            var estate = new CourtEstate { Tier = tier };
            foreach (CourtClan clan in _court.Clans)
            {
                if (clan.PedigreeTier != tier) continue;
                if (clan.Population > 0) estate.ClanCount++;
                estate.Population += clan.Population;
                estate.Governors += clan.Governors;
                estate.Commanders += clan.Commanders;
                estate.Troops += clan.Troops;
            }
            if (tier == 0)
            {
                estate.Population = _court.UnclannedPopulation;
                estate.Troops = _court.UnclannedTroops;
                foreach (CourtCity city in _court.Cities)
                {
                    if (city.Governor != null && city.Governor.Clan == null) estate.Governors++;
                    if (city.Officer != null && city.Officer.Clan == null) estate.Commanders++;
                }
            }
            _court.Estates.Add(estate);
        }
        return _court;
    }

    private static Actor CurrentKing(Kingdom kingdom) => kingdom.king?.data != null && kingdom.king.isAlive() &&
        kingdom.king.kingdom == kingdom ? kingdom.king : null;

    private static Actor Regent(Kingdom kingdom, out ReignRecord reign)
    {
        reign = null;
        if (CurrentKing(kingdom) == null || !LineageLedger.TryGetReigningRecord(kingdom, out var term) ||
            term.toId != kingdom.king.getID()) return null;
        reign = term;
        Actor actor = term.regentId > 0 ? World.world.units.get(term.regentId) : null;
        return UsurpationSystem.ActualRegent(actor, kingdom, term) ? actor : null;
    }

    private CourtPerson Person(Actor actor)
    {
        if (actor?.data == null || !actor.isAlive() || actor.isRekt()) return null;
        long id = actor.getID();
        if (_people.TryGetValue(id, out var existing)) return existing;
        var person = new CourtPerson { Id = id, Actor = actor, Name = actor.getName(), Age = (int)actor.getAge() };
        _people.Add(id, person);
        _court.People.Add(person);
        if (actor == actor.kingdom?.king) person.Relation = "本人";
        else if (_court.Ruler != null)
        {
            var kin = KinshipRules.Describe(LineageLedger.Graph, _court.Ruler.Id, id, _rulerAncestors, null);
            person.Relation = kin.related ? "君之" + kin.term : kin.known ? UiKit.Localize("cn_court_no_ancestor", "未见共祖")
                : UiKit.Localize("cn_court_kin_unknown", "亲缘失载");
        }
        if (actor.clan?.data != null && !actor.clan.isRekt())
        {
            long clanId = actor.clan.getID();
            if (!_clans.TryGetValue(clanId, out var clan))
            {
                clan = new CourtClan { Id = clanId, Name = actor.clan.name, Clan = actor.clan };
                _clans.Add(clanId, clan);
                _court.Clans.Add(clan);
            }
            person.Clan = clan;
            clan.Members.Add(person);
        }
        return person;
    }

    private void CaptureResidents(Kingdom kingdom)
    {
        if (World.world?.units?.units_only_alive == null) return;
        var tally = new CourtResidentTally();
        foreach (Actor actor in World.world.units.units_only_alive)
        {
            if (actor?.data == null || !actor.isAlive() || actor.isRekt() || actor.kingdom != kingdom) continue;
            Clan live = actor.clan;
            long clanId = live?.data != null && !live.isRekt() ? live.getID() : -1L;
            long cityId = actor.city?.data != null && actor.city.kingdom == kingdom ? actor.city.getID() : -1L;
            if (!tally.Add(actor.getID(), clanId, cityId)) continue;
            if (clanId < 0) continue;
            long id = live.getID();
            if (!_clans.TryGetValue(id, out CourtClan clan))
            {
                clan = new CourtClan { Id = id, Name = live.name, Clan = live, Renown = (int)live.getRenown() };
                _clans.Add(id, clan);
                _court.Clans.Add(clan);
            }
            clan.Population++;
            if (cityId >= 0) clan.ResidentCities[cityId] = actor.city.name;
        }
        _court.Population = tally.Population;
        _court.UnclannedPopulation = tally.UnclannedPopulation;
        _court.ResidentFingerprint = tally.Fingerprint;
        foreach (var pair in tally.ClanCities)
            if (_clans.TryGetValue(pair.Key, out CourtClan clan)) clan.CityCount = pair.Value.Count;
    }

    private void AddCity(LocalOfficeSnapshot office)
    {
        City city = office.City;
        var row = new CourtCity
        {
            City = city, Id = city.getID(), Name = city.name, IsCapital = office.IsCapital,
            Governor = Person(office.Governor), Officer = Person(office.MilitaryOfficer),
            Combined = office.MilitaryOfficer != null && office.DistinctMilitaryOfficer == null
        };
        _court.Cities.Add(row);
        _court.ByCity.Add(row.Id, row);
        if (row.Governor != null)
        {
            row.Governor.City = row;
            row.Governor.AddTitle(PersonIdentityService.ReadGovernorTitle(city));
            if (row.Governor.Clan != null) row.Governor.Clan.Governors++;
        }
        if (row.Officer != null)
        {
            row.Officer.City = row;
            row.Officer.AddTitle(UiKit.Localize(MilitaryOfficerTitle.LocaleKey(office.MilitaryOfficer),
                MilitaryOfficerTitle.Fallback(office.MilitaryOfficer)));
            if (row.Officer.Clan != null) row.Officer.Clan.Commanders++;
        }
        Army army = office.Army;
        if (army == null || !_armies.Add(army.getID())) return;
        var personnel = ArmyHistoryService.ReadPersonnel(army);
        int[] tiers = personnel.veteranTiers;
        int veterans = tiers[1] + tiers[2] + tiers[3];
        row.Army = new CourtArmy { Army = army, Id = army.getID(), Name = army.name, City = row,
            Commander = row.Officer, IsGuard = CapitalGuardService.IsArmy(army),
            Troops = tiers[0] + veterans + personnel.veteranUnknown,
            Veterans = personnel.veteranUnknown == 0 ? veterans : null };
        _court.Armies.Add(row.Army);
        _court.Troops += row.Army.Troops;
        if (row.Officer != null) row.Officer.Army = row.Army;
        CourtClan clan = row.Officer?.Clan;
        if (clan == null)
        {
            _court.UnassignedTroops += row.Army.Troops;
            if (row.Officer == null) _court.UncommandedTroops += row.Army.Troops;
            else _court.UnclannedTroops += row.Army.Troops;
        }
        else
        {
            clan.Armies.Add(row.Army);
            clan.Troops += row.Army.Troops;
        }
    }

    private static string Traits(Actor actor, params string[] traits)
    {
        var names = new List<string>();
        foreach (string trait in traits)
            if (actor.hasTrait(trait)) names.Add(UiKit.Localize("trait_" + trait, trait));
        return string.Join("、", names);
    }

    private static void AssignOffice(CourtPerson holder, LocalOfficeLoyaltyBreakdown? loyalty)
    {
        if (holder == null) return;
        holder.Loyalty = loyalty;
        holder.Temperament = Traits(holder.Actor, TraitIds.FILIAL, TraitIds.REBEL, TraitIds.LOYAL,
            TraitIds.RISK_TAKING, TraitIds.DELIBERATE, TraitIds.COVETOUS);
    }

    private void ReadLoyalty(LocalOfficeSnapshot office)
    {
        CourtCity row = _court.ByCity[office.City.getID()];
        if (office.Kingdom.isNeutral()) row.Loyalty = 0;
        else if (AssetManager.loyalty_library != null)
        {
            int regional = 0;
            foreach (LoyaltyAsset item in AssetManager.loyalty_library.list)
            {
                int points = item.calc(office.City);
                regional += points;
                if (points == 0) continue;
                string key = item.getTranslationKey(points);
                row.RegionalFactors.Add((UiKit.Localize(key, key), points));
            }
            row.Loyalty = regional;
            if (LineageLedger.WorldReady)
            {
                row.Reading = new LocalOfficeLoyaltyService.CityReading();
                LocalOfficeLoyaltyService.FillReading(row.Reading, office, regional, _court.Troops);
                row.Loyalty = row.Reading.Total;
                row.Readiness = LocalAreaLoyaltyService.Readiness(office, row.GovernorLoyalty, row.OfficerLoyalty);
                AssignOffice(row.Governor, row.GovernorLoyalty);
                if (!row.Combined) AssignOffice(row.Officer, row.OfficerLoyalty);
            }
        }
    }

    internal static bool IsCurrent(Kingdom kingdom, CourtOverview snapshot)
    {
        if (kingdom?.data == null || snapshot == null || Date.getCurrentYear() != snapshot.Year ||
            CurrentKing(kingdom) != snapshot.Ruler?.Actor || Regent(kingdom, out _) != snapshot.Regent?.Actor) return false;
        kingdom.data.get(DataS.designated_heir_id, out long heir, -1L);
        kingdom.data.get(DataS.designated_heir_king_id, out long ruler, -1L);
        if (heir != snapshot.DesignatedId || ruler != snapshot.DesignatingKingId) return false;
        foreach (CourtPerson person in snapshot.People)
            if (person.Actor?.data == null || !person.Actor.isAlive() || person.Actor.getID() != person.Id ||
                person.Actor.kingdom != kingdom || person.Actor.clan != person.Clan?.Clan) return false;
        int count = 0;
        foreach (City city in kingdom.getCities())
        {
            var office = LocalOfficeCandidateService.Capture(city);
            if (office.Kingdom != kingdom) continue;
            if (!snapshot.ByCity.TryGetValue(city.getID(), out CourtCity row) || row.City != city ||
                row.IsCapital != office.IsCapital || row.Governor?.Actor != office.Governor ||
                row.Officer?.Actor != office.MilitaryOfficer || row.Army?.Army != office.Army) return false;
            count++;
        }
        if (count != snapshot.Cities.Count) return false;
        var tally = new CourtResidentTally();
        if (World.world?.units?.units_only_alive != null)
            foreach (Actor actor in World.world.units.units_only_alive)
            {
                if (actor?.data == null || !actor.isAlive() || actor.isRekt() || actor.kingdom != kingdom) continue;
                long clanId = actor.clan?.data != null && !actor.clan.isRekt() ? actor.clan.getID() : -1L;
                long cityId = actor.city?.data != null && actor.city.kingdom == kingdom ? actor.city.getID() : -1L;
                tally.Add(actor.getID(), clanId, cityId);
            }
        if (tally.Population != snapshot.Population || tally.UnclannedPopulation != snapshot.UnclannedPopulation ||
            tally.Fingerprint != snapshot.ResidentFingerprint) return false;
        foreach (CourtClan clan in snapshot.Clans)
            if ((tally.ClanPopulation.TryGetValue(clan.Id, out int residents) ? residents : 0) != clan.Population ||
                clan.Clan?.data == null || clan.Clan.isRekt() || clan.Renown != System.Math.Max(0, (int)clan.Clan.getRenown())) return false;
        foreach (CourtArmy army in snapshot.Armies)
        {
            var personnel = ArmyHistoryService.ReadPersonnel(army.Army);
            int troops = personnel.veteranUnknown;
            foreach (int tier in personnel.veteranTiers) troops += tier;
            if (troops != army.Troops) return false;
        }
        return true;
    }

}
