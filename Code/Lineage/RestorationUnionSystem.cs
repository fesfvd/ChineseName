using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.General;

namespace Chinese_Name.lineage;

internal readonly struct RestorationUnionCityEvidence
{
    internal readonly Kingdom Prior, Receiver, Capturer;

    internal RestorationUnionCityEvidence(Kingdom prior, Kingdom receiver, Kingdom capturer)
    {
        Prior = prior;
        Receiver = receiver;
        Capturer = capturer;
    }
}

internal static class RestorationUnionSystem
{
    private static readonly MethodInfo StartWar = AccessTools.Method(typeof(DiplomacyManager), "startWar",
        new[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset), typeof(bool) });
    private static readonly MethodInfo KingLeft = AccessTools.Method(typeof(Kingdom), "kingLeftEvent", Type.EmptyTypes);

    private sealed class NewWar
    {
        internal Kingdom Attacker, Defender;
        internal RestorationUnionWarNameContext Name;
        internal War Named;
    }

    [ThreadStatic] private static NewWar _newWar;
    [ThreadStatic] private static bool _annual;
    [ThreadStatic] private static long? _removingUnionLoser;

    private static bool Ready => LineageLedger.WorldReady && !LineageLedger.ReadOnly && World.world != null;
    private static bool IsCivilized(Kingdom k) => k?.data != null && k.asset != null && k.isAlive() && !k.isRekt() && k.isCiv();
    private static long Id(Kingdom k) => k?.data == null ? -1 : k.getID();
    private static int Year => Date.getCurrentYear();
    private static Kingdom KingdomAt(long id) => id < 0 ? null : World.world.kingdoms.get(id);

    private sealed class RealmTotals
    {
        internal long Land, Population;
        internal decimal Military;
    }

    private static Dictionary<long, RealmPowerSnapshot> CollectPower()
    {
        var scores = new Dictionary<long, RealmPowerSnapshot>();
        var nations = new Dictionary<long, RealmTotals>();
        var soldiers = new HashSet<long>();
        var armies = new HashSet<long>();
        long worldLand = 0, worldPopulation = 0;
        decimal worldMilitary = 0;
        if (World.world.zone_calculator?.zones == null || World.world.units?.units_only_alive == null ||
            World.world.kingdoms == null || World.world.cities == null) return scores;
        try
        {
            foreach (Kingdom kingdom in World.world.kingdoms.list)
                if (IsCivilized(kingdom)) nations.Add(kingdom.getID(), new RealmTotals());
            foreach (TileZone zone in World.world.zone_calculator.zones)
            {
                if (zone == null) continue;
                worldLand += zone.tiles_with_ground;
                if (nations.TryGetValue(Id(zone.city?.kingdom), out RealmTotals country)) country.Land += zone.tiles_with_ground;
            }
            foreach (Actor actor in World.world.units.units_only_alive)
            {
                if (actor?.data == null || !actor.isAlive() || actor.isRekt() ||
                    actor.asset?.is_boat == true || !actor.isSapient()) continue;
                worldPopulation++;
                if (nations.TryGetValue(Id(actor.kingdom), out RealmTotals country)) country.Population++;
            }
            foreach (City city in World.world.cities)
            {
                if (city?.data == null || city.isRekt() || !nations.TryGetValue(Id(city.kingdom), out RealmTotals country)) continue;
                Army army = city.getArmy();
                if (army?.data == null || !army.isAlive() || army.isRekt() ||
                    army.getCity() != city || army.getKingdom() != city.kingdom || !armies.Add(army.getID())) continue;
                if (army.units == null) return scores;
                foreach (Actor actor in army.units)
                {
                    if (actor?.data == null || !actor.isAlive() || !actor.hasHealth() || actor.isRekt() ||
                        !actor.isWarrior() || actor.army != army || actor.kingdom != city.kingdom || !soldiers.Add(actor.getID())) continue;
                    if (actor.isStatsDirty()) MilitaryOfficerService.RefreshStats(actor);
                    if (!SoldierStrength.TryRead(actor, out decimal q)) return scores;
                    country.Military += q;
                    worldMilitary += q;
                }
            }
            foreach (var entry in nations)
                scores.Add(entry.Key, RealmPowerCore.Compute(new RealmPowerFacts(entry.Value.Land, worldLand,
                    entry.Value.Population, worldPopulation, entry.Value.Military, worldMilitary, true)));
        }
        catch (Exception ex)
        {
            scores.Clear();
            ModClass.LogWarning("[CN_Lineage] 同旗国力采集失载：" + ex.Message);
        }
        return scores;
    }

    private static bool CurrentBranch(Kingdom k, out CountryRecord country, out RestorationBranchFacts facts)
    {
        country = null;
        facts = default;
        if (!IsCivilized(k) || !LineageLedger.TryGetCountry(k.getID(), out country) ||
            country.HasEnded() || country.Current() is not DynastyRecord current || current.endedYear >= 0 ||
            country.restoration is not RestorationClaim claim || claim.claimedDynastyIndex != current.index) return false;
        bool confirmed = claim.status == RestorationStatus.Confirmed;
        if (!confirmed)
        {
            if (claim.status != RestorationStatus.Claimed || claim.year < 0 || claim.claimantId < 0 ||
                !LineageLedger.TryGetCountry(claim.sourceKingdomId, out CountryRecord former) ||
                !LineageLedger.IsRestorableDynasty(former, LineageLedger.RestorationDynasty(former, claim.sourceDynastyIndex)))
                return false;
        }
        long source = confirmed ? k.getID() : claim.sourceKingdomId;
        int index = confirmed ? current.index : claim.sourceDynastyIndex;
        if (!LineageLedger.TryReadRestorationRoot(source, index, out var root)) return false;
        facts = new RestorationBranchFacts(true, root.RootKingdomId, root.RootDynastyIndex, true,
            confirmed ? RestorationBranchStatus.Confirmed : RestorationBranchStatus.LegalUnformed);
        return true;
    }

    internal static bool TryNameNewWar(War war, Kingdom attacker, Kingdom defender, WarTypeAsset type)
    {
        NewWar context = _newWar;
        if (context == null || war?.data == null || type != WarTypeLibrary.normal ||
            context.Attacker != attacker || context.Defender != defender) return false;
        if (context.Named != null) return context.Named == war;
        context.Named = war;
        if (RestorationUnionWarNaming.TryGenerate(context.Name, ImperialSystem.IsOrthodoxWar(war),
            key => LM.Get(key), out string name)) war.data.name = name;
        return true;
    }

    private static War Declare(Kingdom attacker, Kingdom defender, CountryRecord root, int rootIndex, bool total)
    {
        var context = new NewWar { Attacker = attacker, Defender = defender, Name = new RestorationUnionWarNameContext(
            LineageLedger.RestorationDynasty(root, rootIndex)?.realm, attacker.name, defender.name, Year, total) };
        NewWar previous = _newWar;
        try
        {
            _newWar = context;
            return StartWar?.Invoke(World.world.diplomacy, new object[] { attacker, defender, WarTypeLibrary.normal, true }) as War;
        }
        finally { _newWar = previous; }
    }

    internal static void Annual()
    {
        if (!Ready || _annual) return;
        _annual = true;
        try
        {
            Dictionary<long, RealmPowerSnapshot> frame = null;
            Dictionary<long, RealmPowerSnapshot> Frame() => frame ??= CollectPower();
            int year = Year;
            foreach (var item in LineageLedger.ReadRestorationUnionTransactions())
                if (!item.IsTerminal) Resume(item, year);

            var items = LineageLedger.ReadRestorationUnionTransactions();
            var groups = new SortedDictionary<(long, int), List<(Kingdom kingdom, int dynasty, RestorationBranchFacts facts)>>();
            foreach (Kingdom k in World.world.kingdoms.list)
            {
                if (!k.hasCities() || !CurrentBranch(k, out var country, out var facts)) continue;
                var key = (facts.RootKingdomId, facts.RootDynastyIndex);
                if (!groups.TryGetValue(key, out var branches)) groups.Add(key, branches = new());
                branches.Add((k, country.Current().index, facts));
            }
            foreach (var group in groups)
            {
                if (group.Value.Count < 2) continue;
                var branches = group.Value;
                branches.Sort((a, b) => a.kingdom.getID().CompareTo(b.kingdom.getID()));
                RestorationUnionDecision last = null;
                foreach (var item in items)
                    if ((item.decision.rootKingdomId, item.decision.rootDynastyIndex) == group.Key)
                        if (last == null || item.decision.year > last.year) last = item.decision;
                if (last != null && year - last.year < 5) continue;
                var cursor = last == null ? (-1L, -1L) : (Math.Min(last.firstKingdomId, last.secondKingdomId),
                    Math.Max(last.firstKingdomId, last.secondKingdomId));
                (int first, int second, RestorationUnionEligibility eligibility)? wrap = null, next = null;
                for (int i = 0; i < branches.Count && next == null; i++)
                for (int j = i + 1; j < branches.Count && next == null; j++)
                {
                    var a = branches[i]; var b = branches[j];
                    long one = Id(a.kingdom), two = Id(b.kingdom);
                    if (PairBlocked(items, one, two, year)) continue;
                    RestorationUnionEligibility eligibility = RestorationUnionCore.AssessPair(a.facts, b.facts);
                    if (eligibility != RestorationUnionEligibility.RecruitOnly && eligibility != RestorationUnionEligibility.WarEligible) continue;
                    wrap ??= (i, j, eligibility);
                    if ((one, two).CompareTo(cursor) > 0) next = (i, j, eligibility);
                }
                if ((next ?? wrap) is var selected && selected.HasValue)
                    Decide(group.Key, branches[selected.Value.first], branches[selected.Value.second], selected.Value.eligibility, year, Frame);
            }
        }
        catch (Exception ex) { ModClass.LogWarning("[CN_Lineage] 同旗年度续办暂停：" + ex.Message); }
        finally { _annual = false; }
    }

    private static bool PairBlocked(IReadOnlyList<RestorationUnionTransaction> items, long a, long b, int year)
    {
        foreach (var item in items)
        {
            bool first = HasParty(item, a), second = HasParty(item, b);
            if (first && second && year < item.decision.cooldownUntil) return true;
            if ((first || second) && !item.IsTerminal) return true;
        }
        return false;
    }

    private static void Decide((long id, int dynasty) root, (Kingdom kingdom, int dynasty, RestorationBranchFacts facts) first,
        (Kingdom kingdom, int dynasty, RestorationBranchFacts facts) second, RestorationUnionEligibility eligibility,
        int year, Func<Dictionary<long, RealmPowerSnapshot>> frame)
    {
        var powers = frame();
        powers.TryGetValue(Id(first.kingdom), out var left);
        powers.TryGetValue(Id(second.kingdom), out var right);
        var relation = RealmPowerCore.Compare(left, right);
        if (relation == RestorationPowerRelation.SecondStronger) { (first, second) = (second, first); (left, right) = (right, left); }
        string mode = RestorationUnionMode.Wait;
        int routeRoll = -1, roll = -1, chance = -1;
        bool accepted = false;
        if (relation == RestorationPowerRelation.FirstStronger || relation == RestorationPowerRelation.SecondStronger)
        {
            var band = RealmPowerCore.BandOf(left.CompositeMillionths, right.CompositeMillionths);
            Actor a = first.kingdom.king, b = second.kingdom.king;
            War existing = World.world.wars.getWar(first.kingdom, second.kingdom, true);
            var weights = RestorationUnionCore.Weights(band, Tier(a, "diplomacy"), Tier(a, "warfare"), RouteTrait(a));
            routeRoll = UnityEngine.Random.Range(0, 100);
            bool war = eligibility == RestorationUnionEligibility.WarEligible && CanUseWar(first.kingdom, second.kingdom, existing);
            bool recruit = a != null && b != null && first.facts.Status == RestorationBranchStatus.Confirmed;
            if (routeRoll < weights.Recruit)
            {
                if (recruit)
                {
                    mode = RestorationUnionMode.Appeasement;
                    if (!HasAcceptanceConflict(b))
                    {
                        chance = AcceptanceChance(b, band);
                        roll = UnityEngine.Random.Range(0, 100);
                        accepted = roll < chance;
                    }
                }
            }
            else if (war && routeRoll < weights.Recruit + weights.OrdinaryWar + weights.TotalWar)
            {
                mode = existing != null || routeRoll < weights.Recruit + weights.OrdinaryWar
                    ? RestorationUnionMode.Ordinary : RestorationUnionMode.Comprehensive;
                accepted = true;
            }
        }
        bool known = left.Known && right.Known;
        if (!LineageLedger.TryFreezeRestorationUnionDecision(root.id, root.dynasty,
            Id(first.kingdom), first.dynasty, Id(second.kingdom), second.dynasty, year, mode,
            known ? left.CompositeMillionths : -1, known ? right.CompositeMillionths : -1,
            known, roll, chance, accepted, out long transactionId, routeRoll)) return;
        // 接受单在下一安全年度边界用新帧重验；开战不消费下一年度的招抚重验。
        if (mode == RestorationUnionMode.Appeasement && (accepted || chance < 0)) return;
        if (LineageLedger.TryReadRestorationUnionTransaction(transactionId, out var item)) Resume(item, year);
    }

    private static bool Has(Actor a, string trait) => a?.data != null && a.hasTrait(trait);
    private static int Tier(Actor a, string stat) => a?.data == null ? 0 : MilitaryCommandCore.GetWarfareTier(a.stats[stat]);
    private static bool HasAcceptanceConflict(Actor a) => Has(a, TraitIds.MERCIFUL) &&
        (Has(a, TraitIds.VANILLA_CRUEL) || Has(a, TraitIds.VANILLA_BLOODLUST));
    private static int AcceptanceChance(Actor a, RestorationPowerBand band) =>
        RestorationUnionCore.AcceptanceChance(band, Tier(a, "diplomacy"), Tier(a, "warfare"),
            AcceptanceTrait(a), Has(a, TraitIds.STRENGTH_ADMIRING), true);

    private static RestorationLeaderTrait RouteTrait(Actor a)
    {
        var gentle = AcceptanceTrait(a, true);
        var bold = Has(a, TraitIds.RISK_TAKING) ? RestorationLeaderTrait.RiskTaking
            : Has(a, TraitIds.DOMINEERING) ? RestorationLeaderTrait.Domineering
            : Has(a, TraitIds.COVETOUS) ? RestorationLeaderTrait.Covetous
            : Has(a, TraitIds.HEGEMON) ? RestorationLeaderTrait.Hegemon : RestorationLeaderTrait.None;
        return gentle == RestorationLeaderTrait.None ? bold : bold == RestorationLeaderTrait.None ? gentle : RestorationLeaderTrait.None;
    }

    private static RestorationLeaderTrait AcceptanceTrait(Actor a, bool routes = false) =>
        Has(a, TraitIds.MERCIFUL) ? RestorationLeaderTrait.Merciful :
        Has(a, TraitIds.ORDERLY) ? RestorationLeaderTrait.Orderly :
        Has(a, TraitIds.LOYAL) ? RestorationLeaderTrait.Loyal :
        routes && Has(a, TraitIds.DELIBERATE) ? RestorationLeaderTrait.Deliberate :
        !routes && Has(a, TraitIds.RISK_TAKING) ? RestorationLeaderTrait.RiskTaking :
        !routes && Has(a, TraitIds.DOMINEERING) ? RestorationLeaderTrait.Domineering : RestorationLeaderTrait.None;

    private static bool CanUseWar(Kingdom a, Kingdom b, War existing)
    {
        if (existing != null) return !existing.hasEnded() && existing.getAsset() == WarTypeLibrary.normal && MainPair(existing, Id(a), Id(b));
        if (WorldLawLibrary.world_law_diplomacy?.isEnabled() != true ||
            !a.hasCapital() || !b.hasCapital() || Alliance.isSame(a.getAlliance(), b.getAlliance()) ||
            !a.capital.reachableFrom(b.capital) || World.world.wars.getWar(a, b, false) != null) return false;
        return Date.getYearsSince(World.world.diplomacy.getRelation(a, b).data.timestamp_last_war_ended) >=
            SimGlobals.m.minimum_years_between_wars;
    }

    private static bool HasParty(RestorationUnionTransaction item, long id) =>
        id >= 0 && (item.decision.firstKingdomId == id || item.decision.secondKingdomId == id);

    private static bool MainPair(War war, long a, long b) =>
        (Id(war.main_attacker) == a && Id(war.main_defender) == b) ||
        (Id(war.main_attacker) == b && Id(war.main_defender) == a);

    private static void Stop(RestorationUnionTransaction item, int year, string reason, bool forced = false,
        string outcome = RestorationUnionOutcome.Invalidated) =>
        LineageLedger.TryTerminateRestorationUnion(item.transactionId, year, outcome, reason, forced);

    private static bool Bound(Kingdom k, int dynastyIndex, RestorationUnionDecision d)
    {
        return CurrentBranch(k, out var country, out var facts) && country.Current().index == dynastyIndex
            && facts.RootKingdomId == d.rootKingdomId && facts.RootDynastyIndex == d.rootDynastyIndex;
    }

    private static void Resume(RestorationUnionTransaction item, int year)
    {
        var d = item.decision;
        Kingdom first = KingdomAt(d.firstKingdomId), second = KingdomAt(d.secondKingdomId);
        if (item.stage == RestorationUnionStage.Prepared || item.stage == RestorationUnionStage.CitiesTransferred ||
            item.stage == RestorationUnionStage.WarPurposesClosed || item.stage == RestorationUnionStage.LoserEnded)
        {
            ContinueUnion(item, year);
            return;
        }
        if (!Bound(first, d.firstDynastyIndex, d) || !Bound(second, d.secondDynastyIndex, d))
        { Stop(item, year, "BranchDisqualified"); return; }
        bool pendingAcceptance = d.mode == RestorationUnionMode.Appeasement && !d.accepted && d.acceptanceThreshold < 0;
        if (d.mode == RestorationUnionMode.Wait || (!d.accepted && !pendingAcceptance))
        {
            if (d.powerKnown) Stop(item, year, "NoAgreement");
            else Stop(item, year, "PowerUnknown", outcome: RestorationUnionOutcome.Unknown);
            return;
        }
        if (!first.hasCities() || !second.hasCities())
        { Stop(item, year, "LostAllCitiesWithoutUnionEvidence", outcome: RestorationUnionOutcome.Unknown); return; }
        if (item.stage == RestorationUnionStage.WarActive)
        {
            War war = World.world.wars.get(item.warId);
            if (war == null || war.hasEnded() || !MainPair(war, Id(first), Id(second)))
            { Stop(item, year, "WarEndedOrMainPartiesChanged"); return; }
            if (ImperialSystem.IsOrthodoxWar(war)) AfterImperialPurposeAttached(war);
            if (d.mode != RestorationUnionMode.Ordinary || year - item.startedYear < 10) return;
            var powers = CollectPower();
            if (!powers.TryGetValue(Id(first), out var a) || !powers.TryGetValue(Id(second), out var b) || !a.Known || !b.Known) return;
            var band = RealmPowerCore.BandOf(Math.Max(a.CompositeMillionths, b.CompositeMillionths), Math.Min(a.CompositeMillionths, b.CompositeMillionths));
            if ((band == RestorationPowerBand.From150To200 || band == RestorationPowerBand.AtLeast200) &&
                LineageLedger.TrySetRestorationUnionMode(item.transactionId, RestorationUnionMode.Comprehensive, year))
                RecordPurposeEvent(first, second, "RestorationUnionEscalated", "cn_restoration_union_escalated", d.firstDynastyIndex);
            return;
        }
        if (d.mode == RestorationUnionMode.Appeasement)
        {
            if (year <= d.year) return;
            if (pendingAcceptance && (first.king?.data == null || second.king?.data == null ||
                HasAcceptanceConflict(second.king))) return;
            var powers = CollectPower();
            if (!powers.TryGetValue(Id(first), out var a) || !powers.TryGetValue(Id(second), out var b) || !a.Known || !b.Known) return;
            if (RealmPowerCore.Compare(a, b) != RestorationPowerRelation.FirstStronger)
            { Stop(item, year, "PowerNoLongerStronger"); return; }
            if (pendingAcceptance)
            {
                int chance = AcceptanceChance(second.king, RealmPowerCore.BandOf(a.CompositeMillionths, b.CompositeMillionths));
                int roll = UnityEngine.Random.Range(0, 100);
                if (LineageLedger.TryResolveRestorationUnionAcceptance(item.transactionId, year,
                    a.CompositeMillionths, b.CompositeMillionths, roll, chance) && roll >= chance)
                    Stop(item, year, "NoAgreement");
                // Leave acceptance and submission as separate boundaries, like an offer resolved on creation.
                return;
            }
            if (year <= item.updatedYear) return;
            var cities = CityIds(second);
            if (cities.Count > 0 && LineageLedger.TryPrepareRestorationUnionAppeasement(item.transactionId, year,
                a.CompositeMillionths, b.CompositeMillionths, cities))
                if (LineageLedger.TryReadRestorationUnionTransaction(item.transactionId, out var next)) ContinueUnion(next, year);
            return;
        }
        War existing = World.world.wars.getWar(first, second, true);
        if (!CanUseWar(first, second, existing)) { Stop(item, year, "WarNoLongerEligible"); return; }
        if (existing != null && d.mode != RestorationUnionMode.Ordinary)
        { Stop(item, year, "ExistingWarOnlyAcceptsOrdinaryPurpose"); return; }
        LineageLedger.TryGetCountry(d.rootKingdomId, out var root);
        War started = existing ?? Declare(first, second, root, d.rootDynastyIndex, d.mode == RestorationUnionMode.Comprehensive);
        if (started == null || !MainPair(started, Id(first), Id(second))) { Stop(item, year, "WarDidNotOpen"); return; }
        LineageLedger.TryBeginRestorationUnion(item.transactionId, started.getID(), year, Array.Empty<long>());
        if (ImperialSystem.IsOrthodoxWar(started)) AfterImperialPurposeAttached(started);
    }

    internal static bool HasWarPurpose(War war, Kingdom first, Kingdom second) => Ready && war?.data != null &&
        !war.hasEnded() && MainPair(war, Id(first), Id(second)) &&
        LineageLedger.TryReadActiveRestorationUnionForWar(war.getID(), out var item) &&
        item.stage == RestorationUnionStage.WarActive && HasParty(item, Id(first)) && HasParty(item, Id(second));

    // The imperial system owns its criterion and settlement. This observer never changes the carrier or name.
    internal static void AfterImperialPurposeAttached(War war)
    {
        if (!Ready || war?.data == null || !LineageLedger.TryReadActiveRestorationUnionForWar(war.getID(), out var item) ||
            item.stage != RestorationUnionStage.WarActive || !MainPair(war, item.decision.firstKingdomId, item.decision.secondKingdomId) ||
            !LineageLedger.TryObserveRestorationUnionImperialPurpose(item.transactionId, Year)) return;
        var d = item.decision;
        RecordPurposeEvent(KingdomAt(d.firstKingdomId), KingdomAt(d.secondKingdomId),
            "RestorationUnionImperialAdded", "cn_restoration_union_imperial_added", d.firstDynastyIndex);
    }

    private static void RecordPurposeEvent(Kingdom first, Kingdom second, string kind, string key, int dynasty)
    {
        if (first?.data == null || second?.data == null) return;
        LineageLedger.RecordCountryEvent(Id(first), kind, Year, Id(second), -1, null, null,
            first.name, LM.Get(key), second.name, pDynastyIndex: dynasty);
    }

    internal static bool IsFullPurpose(War war, Kingdom party = null) => Ready && war?.data != null && !war.hasEnded() &&
        LineageLedger.TryReadActiveRestorationUnionForWar(war.getID(), out var item) &&
        item.stage == RestorationUnionStage.WarActive && item.decision.mode == RestorationUnionMode.Comprehensive &&
        MainPair(war, item.decision.firstKingdomId, item.decision.secondKingdomId) &&
        (party == null || HasParty(item, Id(party)));

    internal static RestorationUnionCityEvidence BeforeCityTransfer(City city, Kingdom receiver, Kingdom capturer) =>
        Ready ? new RestorationUnionCityEvidence(city?.kingdom, receiver, capturer) : default;

    internal static void AfterCityTransfer(City city, RestorationUnionCityEvidence evidence)
    {
        Kingdom prior = evidence.Prior, receiver = city?.kingdom;
        if (!Ready || city?.data == null || prior?.data == null || receiver?.data == null || receiver != evidence.Receiver ||
            prior == receiver || !LineageLedger.TryReadActiveRestorationUnionForKingdom(Id(prior), out var item) ||
            item.stage != RestorationUnionStage.WarActive || CityIds(prior).Count != 0) return;
        var d = item.decision;
        War war = World.world.wars.get(item.warId);
        if (!Bound(KingdomAt(d.firstKingdomId), d.firstDynastyIndex, d) ||
            !Bound(KingdomAt(d.secondKingdomId), d.secondDynastyIndex, d))
        { Stop(item, Year, "BranchDisqualified"); return; }
        if (war?.data == null || war.hasEnded() || !MainPair(war, d.firstKingdomId, d.secondKingdomId))
        { Stop(item, Year, "LastCityWarNotProven", outcome: RestorationUnionOutcome.Unknown); return; }
        if (LineageLedger.TryObserveRestorationUnionCityTransfer(item.transactionId, city.getID(), Id(prior), Id(receiver),
            0, Id(evidence.Capturer), evidence.Capturer != null, true, Year) &&
            LineageLedger.TryReadRestorationUnionTransaction(item.transactionId, out var observed) &&
            observed.stage == RestorationUnionStage.CitiesTransferred &&
            FreezeLastKing(observed, prior, Year))
            LineageLedger.TryCloseRestorationUnionWarPurpose(observed.transactionId, Year);
    }

    internal static void AfterWarDeparture(War war, Kingdom departing, bool inPeace)
    {
        if (!Ready || war?.data == null || !LineageLedger.TryReadActiveRestorationUnionForWar(war.getID(), out var item) ||
            item.stage != RestorationUnionStage.WarActive || !HasParty(item, Id(departing))) return;
        Stop(item, Year, inPeace ? "PrincipalMadePeace" : "PrincipalLeftWar", inPeace && OrthodoxWarPatch.InPlayerPeacePower);
    }

    internal static void AfterWarClosed(War war)
    {
        if (!Ready || war?.data == null || !war.hasEnded() ||
            !LineageLedger.TryReadActiveRestorationUnionForWar(war.getID(), out var item) || item.stage != RestorationUnionStage.WarActive) return;
        Stop(item, Year, "WarClosedWithoutUnion", OrthodoxWarPatch.InPlayerPeacePower);
    }

    internal static bool TryReadPendingUnionEnd(long loserId, out long winnerId)
        => TryReadPendingUnionEnd(loserId, out winnerId, out _, out _);

    internal static bool TryReadPendingUnionEnd(long loserId, out long winnerId, out long lastKingId, out string lastKingName)
    {
        winnerId = -1L;
        lastKingId = -1L;
        lastKingName = string.Empty;
        if (!Ready || !LineageLedger.TryReadActiveRestorationUnionForKingdom(loserId, out var item) ||
            item.stage != RestorationUnionStage.WarPurposesClosed || loserId != item.loserKingdomId ||
            item.winnerKingdomId < 0 || !item.lastKingFrozen) return false;
        winnerId = item.winnerKingdomId;
        lastKingId = item.lastKingId;
        lastKingName = item.lastKingName;
        return true;
    }

    private static bool FreezeLastKing(RestorationUnionTransaction item, Kingdom loser, int year) => item.lastKingFrozen ||
        LineageLedger.TryFreezeRestorationUnionLastKing(item.transactionId, Id(loser),
            loser.king?.data?.id ?? -1L, loser.king?.data?.name ?? string.Empty, year);

    internal static void BeforeKingdomRemoved(Kingdom loser)
    {
        if (!TryReadPendingUnionEnd(Id(loser), out _) || CityIds(loser).Count != 0) return;
        Actor former = loser.king;
        if (former?.data == null || KingLeft == null) return;
        Kingdom location = former.current_tile?.zone?.city?.kingdom;
        KingLeft.Invoke(loser, null);
        if (former.isAlive() && IsCivilized(location) && location != loser && former.kingdom != location)
            former.joinKingdom(location);
        // Native removal uses the cached unit list, not getUnits(); stale members would be made nomads again.
        if (former.kingdom != loser) World.world.kingdoms.beginChecksUnits();
    }

    internal static void AfterKingdomRemoved(Kingdom loser)
    {
        long id = Id(loser);
        if (!Ready || _removingUnionLoser == id || KingdomAt(id) != null ||
            !LineageLedger.TryReadActiveRestorationUnionForKingdom(id, out var item) ||
            item.stage != RestorationUnionStage.WarPurposesClosed || item.loserKingdomId != id) return;
        ContinueUnion(item, Year);
    }

    private static void ContinueUnion(RestorationUnionTransaction item, int year)
    {
        var d = item.decision;
        long loserId = item.loserKingdomId, winnerId = item.winnerKingdomId;
        if (loserId < 0 || winnerId < 0 || loserId == winnerId) return;
        Kingdom winner = KingdomAt(winnerId), loser = KingdomAt(loserId);
        long id = item.transactionId;
        if ((item.stage == RestorationUnionStage.Prepared || item.stage == RestorationUnionStage.CitiesTransferred) &&
            (!Bound(winner, item.winnerDynastyIndex, d) || !winner.hasCities() || !Bound(loser, item.loserDynastyIndex, d)))
        { Stop(item, year, "BranchDisqualifiedDuringUnion"); return; }
        if (item.stage == RestorationUnionStage.Prepared || item.stage == RestorationUnionStage.CitiesTransferred)
        {
            if (item.frozenCityIds.Count == 0 || World.world.cities.isLocked()) return;
            bool peace = d.mode == RestorationUnionMode.Appeasement;
            foreach (long cityId in item.frozenCityIds)
            {
                City city = World.world.cities.get(cityId);
                if (city?.data == null || city.isRekt() || (city.kingdom != winner && (city.kingdom != loser || !peace)))
                { Stop(item, year, "FrozenCityOwnershipChanged", outcome: RestorationUnionOutcome.Unknown); return; }
            }
            if (!FreezeLastKing(item, loser, year)) return;
            foreach (long cityId in item.frozenCityIds)
            {
                City city = World.world.cities.get(cityId);
                if (city.kingdom == loser && peace) city.joinAnotherKingdom(winner, false, false);
                if (city.kingdom != winner) return;
                LineageLedger.TryMarkRestorationUnionTransferred(id, cityId, year);
            }
            if (CityIds(loser).Count != 0)
            { Stop(item, year, "UnfrozenCityStillOwned", outcome: RestorationUnionOutcome.Unknown); return; }
            if (!LineageLedger.TryCloseRestorationUnionWarPurpose(id, year)) return;
            if (!LineageLedger.TryReadRestorationUnionTransaction(id, out item)) return;
        }
        if (item.stage == RestorationUnionStage.WarPurposesClosed)
        {
            if (loser != null)
            {
                if (!Bound(loser, item.loserDynastyIndex, d) || !Bound(winner, item.winnerDynastyIndex, d) ||
                    CityIds(loser).Count != 0 || World.world.kingdoms.isLocked()) return;
                long? previous = _removingUnionLoser;
                _removingUnionLoser = loserId;
                try { World.world.kingdoms.removeObject(loser); }
                finally { _removingUnionLoser = previous; }
            }
            if (KingdomAt(loserId) != null) return;
            if (!LineageLedger.TryGetCountry(loserId, out var ended) || !ended.HasEnded() ||
                ended.endCause != CountryRemovalCause.RestorationUnion || ended.endRelatedKingdomId != winnerId)
            {
                Stop(item, year, "UnionRemovalEvidenceMissing", outcome: RestorationUnionOutcome.Unknown);
                return;
            }
            if (!LineageLedger.TryAdvanceRestorationUnion(id, RestorationUnionStage.WarPurposesClosed, RestorationUnionStage.LoserEnded, year)) return;
        }
        LineageLedger.TryCompleteRestorationUnion(id, year, winnerId, loserId, RestorationUnionOutcome.Union,
            d.mode == RestorationUnionMode.Appeasement ? "AcceptedWholeRealm" : "MainPrincipalTookLastCity");
    }

    private static List<long> CityIds(Kingdom k)
    {
        var result = new List<long>();
        foreach (City city in k.getCities())
            if (city?.data != null && city.kingdom == k && !city.isRekt()) result.Add(city.getID());
        result.Sort();
        return result;
    }
}
