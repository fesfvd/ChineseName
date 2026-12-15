using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal sealed class ImperialKingdomStatus
{
    internal long kingdomId = -1L, kingId = -1L, capitalCityId = -1L, orthodoxWarWithId = -1L;
    internal string kingdomName = string.Empty, kingName = string.Empty, orthodoxWarWithName = string.Empty;
    internal bool alive = false;
    internal int warriors = 0;
    internal int cityCount = 0;
    internal int imperialSinceYear = -1, imperialLostYear = -1;
    internal int dynastyPhase = DynastyPhaseCore.Unknown;
    internal bool dynastyPhaseObserving = true;
    internal ImperialProgressEval eval = null;
    internal ImperialContestSnapshot contest;
    internal ImperialContender standing;
    internal float? MandateShare => contest?.Year == eval.year ? contest.LandShare(kingdomId) : null;
    internal string baselineName;
}

internal sealed class WorldBriefingSnapshot
{
    internal int currentYear = 0;
    internal bool worldReady = false;
    internal ImperialContestSnapshot contest;
    internal ImperialKingdomStatus currentEmpire = null;
    internal readonly List<ImperialKingdomStatus> contenders = new List<ImperialKingdomStatus>();
    internal readonly List<BriefingAlertItem> alerts = new List<BriefingAlertItem>();
    internal readonly List<BriefingProdigyItem> prodigies = new List<BriefingProdigyItem>();
    internal readonly List<BriefingEventItem> recentEvents = new List<BriefingEventItem>();
}

/// <summary>界面统一只读入口；不补建国家、不补证据、不运行继承或年度结算。</summary>
internal static class WorldBriefingReport
{
    internal static bool TryGetEmpireVisualState(long pKingdomId, out bool pIsEmpire,
        out bool pLostMandate, out bool pInOrthodoxWar)
    {
        pIsEmpire = false;
        pLostMandate = false;
        pInOrthodoxWar = false;
        if (!LineageLedger.WorldReady || !LineageLedger.TryGetCountry(pKingdomId, out CountryRecord country)) return false;
        pIsEmpire = country.regime == ImperialClaimCore.RegimeEmpire && !country.HasEnded();
        pLostMandate = pIsEmpire && country.lostMandate;
        pInOrthodoxWar = country.imperialWarId >= 0L;
        return true;
    }

    internal static ImperialKingdomStatus EvaluateKingdom(long pKingdomId) => Evaluate(pKingdomId, Date.getCurrentYear());

    private static ImperialKingdomStatus Evaluate(long pKingdomId, int pYear)
    {
        var result = new ImperialKingdomStatus { kingdomId = pKingdomId,
            eval = new ImperialProgressEval { year = pYear, kingdomId = pKingdomId,
                lostLandRatio = LineageRules.IMPERIAL_LOST_LAND_RATIO, restoreLandRatio = LineageRules.IMPERIAL_RESTORE_LAND_RATIO } };
        if (!LineageLedger.WorldReady) return result;
        LineageLedger.TryGetCountry(pKingdomId, out CountryRecord country);
        Kingdom kingdom = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.get(pKingdomId) : null;
        result.alive = kingdom != null && kingdom.data != null && !kingdom.isRekt() && kingdom.isAlive()
            && !kingdom.wild && kingdom.isCiv() && (country == null || !country.HasEnded());
        result.contest = ImperialSystem.AnnualRanking;
        result.standing = result.contest?.Find(pKingdomId);
        if (result.contest?.Baseline != null && LineageLedger.TryGetCountry(result.contest.Baseline.Id, out CountryRecord baseline))
            result.baselineName = baseline.Name();
        result.kingdomName = result.alive ? kingdom.name : country != null ? country.Name() : string.Empty;
        if (result.alive)
        {
            result.warriors = kingdom.countTotalWarriors();
            result.cityCount = kingdom.countCities();
        }
        Actor king = result.alive && kingdom.hasKing() ? kingdom.king : null;
        bool hasKing = king != null && king.data != null && !king.isRekt() && king.isAlive();
        if (hasKing) { result.kingId = king.data.id; result.kingName = king.data.name ?? string.Empty; }
        if (result.alive && kingdom.capital != null) result.capitalCityId = kingdom.capital.getID();
        if (country != null)
        {
            result.imperialSinceYear = country.imperialSinceYear;
            result.imperialLostYear = country.imperialLostYear;
            result.orthodoxWarWithId = country.imperialWarWith;
            if (LineageLedger.TryGetCountry(country.imperialWarWith, out CountryRecord other)) result.orthodoxWarWithName = other.Name();
        }
        result.eval.pop = result.alive ? LineageLedger.RealmPopulation(kingdom) : 0;
        result.eval.isEmpire = result.alive && country?.regime == ImperialClaimCore.RegimeEmpire;
        result.eval.lostMandate = country?.lostMandate == true;
        result.eval.inOrthodoxWar = country?.imperialWarId >= 0L;
        if (result.alive && country?.Current()?.phaseState is DynastyPhaseRecord phase &&
            phase.evidenceVersion >= DynastyPhaseCore.EvidenceVersion)
        {
            result.dynastyPhase = phase.phase;
            result.dynastyPhaseObserving = phase.IsObserving();
        }
        return result;
    }

    internal static WorldBriefingSnapshot BuildSnapshot(int pTopContenders = 5, int pMaxProdigies = 24, int pRecentYears = 10)
    {
        var result = new WorldBriefingSnapshot { worldReady = LineageLedger.WorldReady && World.world != null && World.world.kingdoms != null };
        if (!result.worldReady) return result;
        result.currentYear = Date.getCurrentYear();
        result.contest = ImperialSystem.AnnualRanking;
        var cities = new List<BriefingCityInput>();
        if (World.world.kingdoms != null)
            foreach (Kingdom kingdom in World.world.kingdoms.list)
            {
                if (kingdom == null || kingdom.data == null || kingdom.isRekt() || !kingdom.isAlive() || kingdom.wild || !kingdom.isCiv()) continue;
                ImperialKingdomStatus status = Evaluate(kingdom.getID(), result.currentYear);
                if (!status.alive) continue;
                if (status.eval.isEmpire)
                {
                    if (result.currentEmpire == null || status.kingdomId < result.currentEmpire.kingdomId) result.currentEmpire = status;
                }
                else result.contenders.Add(status);
                AddAlerts(result, kingdom, status);
                foreach (City city in kingdom.cities)
                {
                    if (city == null || city.data == null || city.isRekt() || city.kingdom != kingdom || city == kingdom.capital) continue;
                    cities.Add(new BriefingCityInput { kingdomId = status.kingdomId, kingdomName = status.kingdomName,
                        cityId = city.getID(), cityName = city.name, loyalty = city.getLoyalty(), warriors = city.countWarriors() });
                }
            }
        result.contenders.Sort((a, b) =>
        {
            int value = SortRank(a).CompareTo(SortRank(b));
            return value != 0 ? value : a.kingdomId.CompareTo(b.kingdomId);
        });
        Trim(result.contenders, pTopContenders);
        result.alerts.AddRange(WorldBriefingCore.AggregateDisloyalCities(cities));
        result.alerts.Sort(WorldBriefingCore.CompareAlerts);
        AddProdigies(result);
        result.prodigies.Sort(WorldBriefingCore.CompareProdigies);
        Trim(result.prodigies, pMaxProdigies);
        var events = new List<BriefingEventItem>();
        foreach (WorldChronicleSection section in WorldChronicle.Build().sections)
            foreach (WorldChronicleEntry entry in section.entries)
                events.Add(new BriefingEventItem { year = entry.year, rank = entry.rank, yearLabel = section.title,
                    text = entry.text, kingdomId = entry.kingdomId, relatedKingdomId = entry.relatedKingdomId,
                    isImperial = entry.rank == WorldChronicle.RankImperial });
        result.recentEvents.AddRange(WorldBriefingCore.FilterRecentEvents(events, result.currentYear, pRecentYears, WorldChronicle.RankOpening));
        return result;
    }

    private static int SortRank(ImperialKingdomStatus status) => status.standing?.Rank > 0 ? status.standing.Rank : int.MaxValue;

    private static void AddAlerts(WorldBriefingSnapshot pResult, Kingdom pKingdom, ImperialKingdomStatus pStatus)
    {
        if (pStatus.kingId < 0L && pKingdom.countCities() > 0)
        {
            pKingdom.data.get(DataS.king_vacant_since, out int since, -1);
            pResult.alerts.Add(Alert(pStatus, BriefingAlertKind.KingVacancy, BriefingSeverity.Critical,
                "vacancy", since >= 0 ? Math.Max(0, pResult.currentYear - since) : 0, LineageRules.KING_VACANCY_MAX_YEARS));
        }
        if (pStatus.eval.isEmpire && (pStatus.eval.inOrthodoxWar || pStatus.eval.lostMandate
            || pStatus.MandateShare < pStatus.eval.lostLandRatio + 0.03f))
            pResult.alerts.Add(Alert(pStatus, BriefingAlertKind.ImperialCrisis,
                pStatus.eval.inOrthodoxWar || pStatus.eval.lostMandate ? BriefingSeverity.Critical : BriefingSeverity.Warning,
                pStatus.eval.inOrthodoxWar ? "orthodox_war" : pStatus.eval.lostMandate ? "lost_mandate" : "land_near_loss"));
        if (pStatus.kingId < 0L || PolityStateStore.Read(pKingdom).IsProvisional || World.world.clans == null) return;
        Clan royal = World.world.clans.get(pKingdom.data.royal_clan_id);
        if (royal == null || royal.data == null || royal.isRekt()) return;
        // A single pass over current members. Proof reads existing graph nodes only, never captures or builds a world closure.
        GenderLaw gender = PatriarchalSystem.ResolveKingdomGender(pKingdom, pKingdom.king);
        DescentLaw descent = PatriarchalSystem.ResolveClanDescent(royal, pKingdom.king);
        int heirs = 0;
        GenealogyRepository evidence = KinIndex.For(LineageLedger.Graph).Repository;
        foreach (Actor actor in royal.units)
        {
            if (actor == null || actor.data == null || actor.clan != royal || actor.kingdom != pKingdom
                || actor.isRekt() || !actor.isAlive() || actor.data.id == pStatus.kingId) continue;
            bool female = actor.data.sex == ActorSex.Female;
            if ((gender == GenderLaw.MaleOnly && female) || (gender == GenderLaw.FemaleOnly && !female)) continue;
            if (evidence.IsLegalDescendant(pStatus.kingId, actor.data.id, descent)) heirs++;
        }
        if (heirs <= 1) pResult.alerts.Add(Alert(pStatus, BriefingAlertKind.SuccessionPeril,
            heirs == 0 ? BriefingSeverity.Critical : BriefingSeverity.Warning, heirs == 0 ? "no_heir" : "sole_heir", heirs));
    }

    private static BriefingAlertItem Alert(ImperialKingdomStatus pStatus, BriefingAlertKind pKind,
        BriefingSeverity pSeverity, string pFlag, int pPrimary = 0, int pSecondary = 0)
    {
        return new BriefingAlertItem { kind = pKind, severity = pSeverity, kingdomId = pStatus.kingdomId,
            kingdomName = pStatus.kingdomName, targetCityId = pStatus.capitalCityId,
            valuePrimary = pPrimary, valueSecondary = pSecondary, flagCode = pFlag };
    }

    private static readonly string[] ProdigyTraits = { TraitIds.HEGEMON, TraitIds.MANDATE, TraitIds.SUN_FACE, TraitIds.PRODIGY, TraitIds.PHOENIX };

    private static void AddProdigies(WorldBriefingSnapshot pResult)
    {
        if (World.world.units == null) return;
        foreach (Actor actor in World.world.units.units_only_alive)
        {
            if (actor == null || actor.data == null || actor.isRekt() || !actor.isAlive() || !actor.isSapient()) continue;
            BriefingProdigyItem item = null;
            foreach (string trait in ProdigyTraits)
            {
                if (!actor.hasTrait(trait)) continue;
                if (item == null) item = new BriefingProdigyItem { actorId = actor.data.id, name = actor.data.name ?? string.Empty,
                    primaryTraitId = trait, age = actor.getAge(), kingdomId = actor.kingdom != null ? actor.kingdom.getID() : -1L,
                    kingdomName = actor.kingdom != null ? actor.kingdom.name : string.Empty,
                    clanId = actor.clan != null ? actor.clan.getID() : -1L, clanName = actor.clan != null ? actor.clan.name : string.Empty,
                    roleKind = actor.isKing() ? "king"
                        : actor.isCityLeader() ? "governor"
                        : MilitaryOfficerService.IsCurrent(actor) ? "officer" : "person" };
                item.traitIds.Add(trait);
            }
            if (item != null) pResult.prodigies.Add(item);
        }
    }

    private static void Trim<T>(List<T> pList, int pLimit)
    {
        int limit = Math.Max(0, pLimit);
        if (pList.Count > limit) pList.RemoveRange(limit, pList.Count - limit);
    }
}
