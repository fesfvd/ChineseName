using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using Planner = Chinese_Name.lineage.LoyalistResponsePlanner;

namespace Chinese_Name.lineage;

/// <summary>资格派生缓存；排期/单案/休止唯一保存在账本。年度绝不开案。</summary>
internal static class UsurpationSystem
{
    private sealed class CountryCache
    {
        internal long reignId;
        internal int dynastyIndex;
        internal readonly HashSet<long> candidates = new HashSet<long>();
    }
    private static object _world, _graph;
    private static int _lastYear = -1;
    private static readonly Dictionary<long, CountryCache> Cache = new Dictionary<long, CountryCache>();
    private sealed class ProtectionCache
    {
        internal long reignId, founderId;
        internal int eventCount, reignCount;
        internal bool known, immune;
    }
    private static readonly Dictionary<long, ProtectionCache> Protections = new Dictionary<long, ProtectionCache>();

    internal static void ResetWorldState()
    {
        _world = null; _graph = null; _lastYear = -1; Cache.Clear(); Protections.Clear();
    }

    private static bool Ready()
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || World.world?.kingdoms == null) return false;
        if (!ReferenceEquals(_world, World.world) || !ReferenceEquals(_graph, LineageLedger.Graph))
        {
            Cache.Clear(); Protections.Clear(); _lastYear = -1; _world = World.world; _graph = LineageLedger.Graph;
        }
        return true;
    }

    internal static void Annual()
    {
        if (!Ready()) return;
        int year = Date.getCurrentYear();
        if (_lastYear == year) return;
        _lastYear = year;
        foreach (Kingdom kingdom in World.world.kingdoms.list)
        {
            if (kingdom?.data == null || kingdom.isRekt()) continue;
            ResumeActive(kingdom);
            if (!TryTarget(kingdom, out ReignRecord reign, out DynastyRecord dynasty)) continue;
            long id = kingdom.getID();
            CoupCountryState state = LineageLedger.EnsureCoupCountryState(id);
            if (state == null) continue;
            Cache.TryGetValue(id, out CountryCache previous);
            if (previous != null && (previous.reignId != reign.reignId || previous.dynastyIndex != dynasty.index))
                Cache.Remove(id);
            bool changedRuler = state.reviewedReignId != reign.reignId;
            if (!UsurpationCore.ReviewDue(year, reign.year, state.cooldownUntilYear,
                state.nextReviewYear, changedRuler ? -1 : state.reviewedReignId, state.activeAttemptId))
            {
                // 读档丢失派生值时可按已保存复核事实重建，不改排期、不抽案。
                if (!Cache.ContainsKey(id) && !changedRuler && state.reviewedReignId >= 0 &&
                    year >= state.cooldownUntilYear && state.activeAttemptId < 0)
                    Cache[id] = state.cancelledReviewYear == state.nextReviewYear
                        ? new CountryCache { reignId = reign.reignId, dynastyIndex = dynasty.index }
                        : BuildCache(kingdom, reign, dynasty);
                continue;
            }
            Cache[id] = BuildCache(kingdom, reign, dynasty);
            state.reviewedReignId = reign.reignId;
            state.nextReviewYear = year > int.MaxValue - LineageRules.USURPATION_REVIEW_YEARS
                ? int.MaxValue : year + LineageRules.USURPATION_REVIEW_YEARS;
            LineageLedger.MarkCoupStateDirty();
        }
    }

    private static CountryCache BuildCache(Kingdom kingdom, ReignRecord reign, DynastyRecord dynasty)
    {
        var result = new CountryCache { reignId = reign.reignId, dynastyIndex = dynasty.index };
        if (!Protection(kingdom, reign, dynasty, out bool protectedRuler) || protectedRuler) return result;
        if (!TrySuccessionFacts(kingdom, reign, out KingdomSuccessionRequest request)) return result;
        bool hasLawfulChild = HasLawfulChild(kingdom, request, ReignYears(reign));
        foreach (Actor actor in kingdom.getUnits())
        {
            if (CurrentEligible(actor, kingdom, reign, dynasty, request, hasLawfulChild, out _))
                result.candidates.Add(actor.getID());
        }
        return result;
    }

    internal static bool CanAttempt(Actor actor)
    {
        if (!Ready() || actor?.kingdom?.data == null || actor.data == null) return false;
        Kingdom kingdom = actor.kingdom;
        long kingdomId = kingdom.getID();
        if (!Cache.TryGetValue(kingdomId, out CountryCache cache) || !cache.candidates.Contains(actor.getID())) return false;
        if (!LineageLedger.TryGetCoupCountryState(kingdomId, out CoupCountryState state) ||
            state.activeAttemptId >= 0 || Date.getCurrentYear() < state.cooldownUntilYear) return false;
        if (!TryTarget(kingdom, out ReignRecord reign, out DynastyRecord dynasty) ||
            cache.reignId != reign.reignId || cache.dynastyIndex != dynasty.index) return false;
        return CurrentEligible(actor, kingdom, reign, dynasty, out _);
    }

    private static bool TryTarget(Kingdom kingdom, out ReignRecord reign, out DynastyRecord dynasty)
    {
        reign = null; dynasty = null;
        if (kingdom?.data == null || kingdom.isRekt() || kingdom.king?.data == null ||
            !kingdom.king.isAlive() || !LineageLedger.TryGetReigningRecord(kingdom, out reign) || reign.reignId < 0 ||
            !LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country) || country.HasEnded()) return false;
        dynasty = country.Current();
        return dynasty != null && dynasty.index == reign.dynastyIndex &&
            Date.getCurrentYear() - (long)reign.year >= LineageRules.USURPATION_FIRST_REVIEW_YEARS;
    }

    // 不以帝号/特质猜称帝者：事件年只能唯一落在一任的严格内部，边界同年无序则待证。
    private static bool Protection(Kingdom kingdom, ReignRecord reign, DynastyRecord dynasty, out bool immune)
    {
        IReadOnlyList<CountryEvent> events = LineageLedger.CountryEvents(kingdom.getID());
        IReadOnlyList<ReignRecord> reigns = LineageLedger.ReignRecordsOf(kingdom.getID());
        long id = kingdom.getID();
        if (Protections.TryGetValue(id, out ProtectionCache cached) && cached.reignId == reign.reignId &&
            cached.founderId == dynasty.founderId && cached.eventCount == events.Count && cached.reignCount == reigns.Count)
        { immune = cached.immune; return cached.known; }
        bool known = DeriveProtection(kingdom, reign, dynasty, events, reigns, out immune);
        Protections[id] = new ProtectionCache { reignId = reign.reignId, founderId = dynasty.founderId,
            eventCount = events.Count, reignCount = reigns.Count, known = known, immune = immune };
        return known;
    }

    private static bool DeriveProtection(Kingdom kingdom, ReignRecord reign, DynastyRecord dynasty,
        IReadOnlyList<CountryEvent> events, IReadOnlyList<ReignRecord> reigns, out bool immune)
    {
        immune = false;
        if (dynasty.founderId < 0 || dynasty.inferred) return false;
        if (dynasty.founderId == reign.toId) { immune = true; return true; }
        if (!LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country)) return false;
        bool hasClaim = false;
        bool ambiguous = false;
        foreach (CountryEvent fact in events)
        {
            if (fact?.kind != CountryEventKind.ImperialClaimed) continue;
            hasClaim = true;
            if (fact.imperialClaimantId >= 0L)
            {
                if (fact.imperialClaimantId == reign.toId) { immune = true; return true; }
                continue;
            }
            ReignRecord claimant = null;
            foreach (ReignRecord record in reigns)
            {
                if (record == null || record.year > fact.year ||
                    (record.reignEndYear >= 0 && record.reignEndYear < fact.year)) continue;
                if (claimant != null) { claimant = null; break; }
                claimant = record;
            }
            if (claimant == null || fact.year == claimant.year || fact.year == claimant.reignEndYear)
            { ambiguous = true; continue; }
            if (claimant.toId == reign.toId) { immune = true; return true; }
        }
        // 旧帝国仅有 sinceYear 无有证事件，无法证明谁亲自称帝。
        return !ambiguous && (hasClaim || (country.imperialSinceYear < 0 && country.regime != ImperialClaimCore.RegimeEmpire));
    }

    private static bool TrySuccessionFacts(Kingdom kingdom, ReignRecord reign, out KingdomSuccessionRequest request)
    {
        request = null;
        Actor ruler = kingdom.king;
        if (string.IsNullOrEmpty(kingdom.getSpecies()) ||
            !LineageLedger.Graph.TryGet(reign.toId, out _) ||
            PatriarchalSystem.IsProvisional(kingdom)) return false;
        GenderLaw gender = PatriarchalSystem.ResolveKingdomGender(kingdom, ruler);
        PatriarchalSystem.ResolveLineLaws(ruler, out GenderLaw personalGender, out DescentLaw descent);
        if (personalGender != gender)
            descent = gender == GenderLaw.Equal ? DescentLaw.Bilateral :
                gender == GenderLaw.FemaleOnly ? DescentLaw.Matrilineal : DescentLaw.Patrilineal;
        request = new KingdomSuccessionRequest { PreviousId = reign.toId, Gender = gender, Descent = descent };
        return true;
    }

    private static KingdomCandidate ReadHeir(Actor actor, Kingdom kingdom, KingdomSuccessionRequest request)
    {
        if (actor?.data == null || actor.kingdom != kingdom || actor.isRekt() || actor.isKing() ||
            !PoliticalEligibility.CanHoldOffice(actor) || !actor.isUnitFitToRule()) return null;
        return new KingdomCandidate
        {
            Id = actor.getID(), Alive = actor.isAlive(), InKingdom = true, Eligible = true,
            Female = actor.data.sex == ActorSex.Female,
            Proof = GenealogyArchive.Prove(request.PreviousId, actor.getID(), request.Descent)
        };
    }

    private static bool HasLawfulChild(Kingdom kingdom, KingdomSuccessionRequest request, int reignYears)
    {
        if (!RulerPrestigeCore.IsLongReign(reignYears) ||
            !KinIndex.For(LineageLedger.Graph).TryGetChildren(request.PreviousId, request.Descent, out var children))
            return false;
        foreach (long id in children)
        {
            KingdomCandidate child = ReadHeir(World.world.units.get(id), kingdom, request);
            if (SuccessionKernel.EligibleKingTier(child, request) > 0) return true;
        }
        return false;
    }

    private static bool CurrentEligible(Actor actor, Kingdom kingdom, ReignRecord reign, DynastyRecord dynasty,
        out string evidence)
    {
        evidence = string.Empty;
        return TrySuccessionFacts(kingdom, reign, out KingdomSuccessionRequest request) &&
            CurrentEligible(actor, kingdom, reign, dynasty, request,
                HasLawfulChild(kingdom, request, ReignYears(reign)), out evidence);
    }

    private static bool CurrentEligible(Actor actor, Kingdom kingdom, ReignRecord reign, DynastyRecord dynasty,
        KingdomSuccessionRequest request, bool hasLawfulChild, out string evidence)
    {
        evidence = string.Empty;
        if (actor?.data == null || actor == kingdom.king || !actor.isAlive() || !actor.isAdult() ||
            actor.kingdom != kingdom || !actor.hasClan() || IsLord(actor, kingdom) ||
            !Motive(actor, kingdom.king)) return false;

        bool known = Protection(kingdom, reign, dynasty, out bool immune);
        bool female = actor.data.sex == ActorSex.Female;
        bool elf = actor.asset?.id == "elf";
        if (!known || immune || (female && !elf)) return false;

        KingdomCandidate heir = ReadHeir(actor, kingdom, request);
        int tier = SuccessionKernel.EligibleKingTier(heir, request);
        if (tier <= 0) return false;
        GenealogyProof royalProof = GenealogyArchive.Prove(dynasty.founderId, heir.Id, request.Descent);
        bool royal = heir.Id == dynasty.founderId ||
            (royalProof.Kind == RelationKind.Direct && royalProof.DownDepth >= 1);
        int years = ReignYears(reign);
        bool ownChild = heir.Proof.Kind == RelationKind.Direct && heir.Proof.DownDepth == 1;
        if (!UsurpationCore.Eligible(actor.isAlive(), actor.isAdult(), actor.kingdom == kingdom,
            actor.hasClan(), actor == kingdom.king, female, elf, IsLord(actor, kingdom), royal, tier > 0, years,
            ownChild, hasLawfulChild, known, Motive(actor, kingdom.king), immune)) return false;

        evidence = "founder=" + dynasty.founderId + ";kind=" + royalProof.Kind +
            ";law=" + request.Gender + "/" + request.Descent +
            ";tier=" + tier + ";reignYears=" + years + ";ownChild=" + ownChild;
        return true;
    }

    private static int ReignYears(ReignRecord reign) =>
        RulerPrestigeCore.ReignYears(reign.year, Date.getCurrentYear());

    internal static int ReadRulerPrestige(Actor ruler, ReignRecord reign, int observedYear) =>
        RulerPrestigeService.Details(ruler, reign, observedYear)?.Score ?? 0;

    internal static (double Percent, CapitalGuardModifier Guard) ReadSuccess(
        Actor actor, Kingdom kingdom, ReignRecord reign)
    {
        CapitalGuardModifier guard = ReadCapitalGuard(actor, kingdom, reign);
        double percent = UsurpationCore.SuccessPercent(actor.warfare, kingdom.king.warfare,
            ActualRegent(actor, kingdom, reign), ReadRulerPrestige(kingdom.king, reign, Date.getCurrentYear()),
            UsurpationCore.TraitBonuses(actor.hasTrait).CoupBonus, guard.Points);
        return (percent, guard);
    }

    private static CapitalGuardModifier ReadCapitalGuard(Actor instigator, Kingdom kingdom, ReignRecord reign)
    {
        City capital = kingdom.capital;
        LocalOfficeSnapshot offices = LocalOfficeCandidateService.Capture(capital);
        if (!offices.IsCapital || offices.Kingdom != kingdom)
            return new CapitalGuardModifier(CapitalGuardStatus.Unknown);
        if (capital.army == null)
            return new CapitalGuardModifier(CapitalGuardStatus.NoArmy);
        if (offices.Army == null || World.world.armies.isUnitsDirty())
            return new CapitalGuardModifier(CapitalGuardStatus.Unknown, offices.MilitaryOfficer?.getID());

        int troops = LocalOfficeLoyaltyService.ActiveTroops(offices.Army);
        long? officerId = offices.MilitaryOfficer?.getID();
        LocalOfficeStance stance = troops > 0 && officerId.HasValue
            ? CapitalOfficerStance(offices, instigator, reign, troops) : LocalOfficeStance.Unknown;
        double? bonus = stance is LocalOfficeStance.Court or LocalOfficeStance.Opposition
            ? CapitalGuardCore.ScaleBonus(troops, LocalOfficeLoyaltyService.NationalTroops(kingdom),
                LocalOfficeLoyaltyService.ArmyVeterans(offices.Army))
            : null;
        return CapitalGuardCore.Evaluate(new CapitalGuardInput(true, troops > 0, officerId, stance, bonus));
    }

    private static LocalOfficeStance CapitalOfficerStance(LocalOfficeSnapshot offices, Actor instigator,
        ReignRecord reign, int troops)
    {
        Actor officer = offices.MilitaryOfficer;
        Actor ruler = offices.Kingdom.king;
        Plot plot = instigator.plot;
        bool committed = UsurpationPlots.IsOurs(plot) &&
            (officer == instigator || plot.units?.Contains(officer) == true);
        if (!PatriarchalSystem.TryPreviewKing(offices.Kingdom, ruler, out Actor heir) && !committed)
            return LocalOfficeStance.Unknown;
        int year = Date.getCurrentYear();
        var court = new Planner.Candidate(ruler.getID(), ReadRulerPrestige(ruler, reign, year), true);
        var opposition = new Planner.Candidate(instigator.getID(), ReadRulerPrestige(instigator, null, year),
            instigator == heir);
        long? appointer = LocalOfficeLoyaltyService.ReadAppointmentRuler(offices, officer, military: true);
        var courtSupport = LocalOfficeLoyaltyService.ReadSupportEvidence(offices, officer, ruler, appointer);
        var oppositionSupport = LocalOfficeLoyaltyService.ReadSupportEvidence(offices, officer, instigator, appointer, challenger: true);
        if (!committed && (!courtSupport.PersonalFactors.HasValue || !oppositionSupport.PersonalFactors.HasValue))
            return LocalOfficeStance.Unknown;
        var response = Planner.PlanCity(court, opposition, new Planner.City(offices.City.getID(), officer.getID(),
            troops, committed ? Planner.Side.Opposition : Planner.Side.None, courtSupport: courtSupport,
            oppositionSupport: oppositionSupport, canMobilize: false));
        return response.SupportedSide switch
        {
            Planner.Side.Court => LocalOfficeStance.Court,
            Planner.Side.Opposition => LocalOfficeStance.Opposition,
            _ when response.SupportReason == Planner.SupportReason.NarrowMargin => LocalOfficeStance.Compare,
            _ => LocalOfficeStance.Unknown
        };
    }

    internal static bool ActualRegent(Actor actor, Kingdom kingdom, ReignRecord reign)
    {
        if (actor?.data == null || !actor.isAlive() || actor.kingdom != kingdom || kingdom.king == null ||
            kingdom.king.isAdult() || reign.toId != kingdom.king.getID() || reign.regentId != actor.getID() ||
            (reign.regentKind != RegentKinds.Mother && reign.regentKind != RegentKinds.ClanElder)) return false;
        kingdom.data.get(DataS.regent_id, out long id, -1L);
        kingdom.data.get(DataS.regent_kind, out string kind, string.Empty);
        return id == actor.getID() && kind == reign.regentKind;
    }
    internal static bool IsLord(Actor actor, Kingdom kingdom)
    {
        if (actor?.kingdom == kingdom && MilitaryOfficerService.IsCurrent(actor)) return true;
        City city = actor?.city;
        return city?.data != null && city.kingdom == kingdom && !city.isRekt() && city.leader == actor;
    }
    internal static int Total(Actor actor) => actor.diplomacy + actor.warfare + actor.stewardship + actor.intelligence;

    internal static double IntentMultiplier(Actor actor)
    {
        Kingdom kingdom = actor.kingdom;
        if (!TryTarget(kingdom, out ReignRecord reign, out DynastyRecord dynasty)) return 0;

        Actor ruler = kingdom.king;
        bool regent = ActualRegent(actor, kingdom, reign);
        bool filialToRoyalKin = actor.hasTrait(TraitIds.FILIAL) &&
            LineageLedger.IsRestorationRoyal(dynasty.founderId, actor.getID()) &&
            LineageLedger.IsRestorationRoyal(dynasty.founderId, ruler.getID());
        bool orderly = actor.hasTrait(TraitIds.ORDERLY) &&
            PatriarchalSystem.TryPreviewKing(kingdom, null, out Actor heir) && heir != null;
        bool deliberate = actor.hasTrait(TraitIds.DELIBERATE);
        bool riskTaking = actor.hasTrait(TraitIds.RISK_TAKING);
        double successPercent = LineageRules.USURPATION_UNFAVORABLE_BELOW;
        if (deliberate || riskTaking)
        {
            successPercent = ReadSuccess(actor, kingdom, reign).Percent;
        }
        return RoyalLoyaltyFactor(RoyalLoyalty(actor, kingdom)) * UsurpationCore.IntentMultiplier(
            actor.hasTrait(TraitIds.COVETOUS),
            regent && actor.hasTrait(TraitIds.DOMINEERING), actor.hasTrait(TraitIds.LOYAL), filialToRoyalKin,
            orderly, deliberate, riskTaking, actor.hasTrait(TraitIds.STRENGTH_ADMIRING), successPercent, Total(ruler));
    }

    private static bool Motive(Actor actor, Actor ruler) =>
        UsurpationCore.HasMotive(Total(ruler), Total(actor), ruler.warfare, actor.warfare);

    /// <summary>宗室个人忠心：沿用 2.11.15 同一账本，但不计亲情与任职项；宗亲身份不自动换忠心，孝悌只按 5.10.5 意愿抑制。</summary>
    internal static int? RoyalLoyalty(Actor actor, Kingdom kingdom)
    {
        Actor ruler = kingdom?.king;
        if (actor?.stats == null || ruler?.stats == null || ruler.data == null) return null;
        var input = new LocalOfficeLoyaltyInput(0, false, 0,
            LocalOfficeLoyaltyCore.Favor(ruler.stats["diplomacy"], ruler.hasTrait(TraitIds.MERCIFUL),
                ruler.hasTrait(TraitIds.FIERCE)), 0, 100, 0,
            subjectTraits: LocalOfficeLoyaltyService.SubjectTraitsAndEthos(actor),
            rulerTraits: LoyaltyTraitLedger.Ruler(ruler),
            abilityGap: LoyaltyTraitLedger.AbilityGap(actor, ruler),
            cultureRelation: RoyalCultureRelation(actor, kingdom),
            mood: (int)actor.stats["loyalty_mood"],
            minorRuler: ruler.getAge() < 18 ? -50 : 0);
        return LocalOfficeLoyaltyCore.Evaluate(input).Total;
    }

    private static int RoyalCultureRelation(Actor actor, Kingdom kingdom)
    {
        Actor ruler = kingdom.king;
        int relation = 0;
        if (actor.asset != null && ruler.asset != null && actor.asset.id != ruler.asset.id)
            relation += actor.hasXenophobic() || ruler.hasXenophobic() ? -25 : actor.hasXenophiles() ? 20 : 0;
        Culture culture = (actor.city ?? kingdom.capital)?.culture;
        if (culture != null && culture == kingdom.culture &&
            (culture.hasTrait("patriarchy") && !ruler.isSexMale() ||
             culture.hasTrait("matriarchy") && !ruler.isSexFemale())) relation -= 50;
        return relation;
    }

    private static double RoyalLoyaltyFactor(int? loyalty) =>
        loyalty is int value && value < LocalOfficeLoyaltyBreakdown.OppositionThreshold ? 2 :
        loyalty is int court && court >= LocalOfficeLoyaltyBreakdown.CourtThreshold ? 0.25 : 1;

    internal static bool ValidatePreparing(CoupAttempt attempt, out Kingdom kingdom, out Actor actor) =>
        ValidatePreparing(attempt, out kingdom, out actor, out _);

    internal static bool ValidatePreparing(CoupAttempt attempt, out Kingdom kingdom, out Actor actor,
        out string evidence)
    {
        kingdom = null;
        actor = null;
        evidence = string.Empty;
        if (!Ready() || attempt == null) return false;
        kingdom = World.world.kingdoms.get(attempt.kingdomId);
        actor = World.world.units.get(attempt.instigatorId);
        return ValidateCase(kingdom, attempt, actor, true, out evidence);
    }

    // 仅供事务首次不可逆操作前调用。已发生副作用时由事务按冻结结果恢复。
    internal static bool ValidateBeforeEffects(Kingdom kingdom, CoupAttempt attempt)
    {
        if (!Ready() || attempt?.state != CoupStates.ResolutionDecided ||
            (attempt.won && !attempt.royalKinProven)) return false;
        Actor actor = World.world.units.get(attempt.instigatorId);
        return ValidateCase(kingdom, attempt, actor, false, out _);
    }

    private static bool ValidateCase(Kingdom kingdom, CoupAttempt attempt, Actor actor,
        bool requireCooldown, out string evidence)
    {
        evidence = string.Empty;
        return TryTarget(kingdom, out ReignRecord reign, out DynastyRecord dynasty) &&
            kingdom.getID() == attempt.kingdomId && reign.reignId == attempt.targetReignId &&
            reign.toId == attempt.targetActorId && dynasty.index == attempt.dynastyIndex &&
            LineageLedger.TryGetCoupCountryState(attempt.kingdomId, out CoupCountryState state) &&
            state.activeAttemptId == attempt.attemptId &&
            (!requireCooldown || Date.getCurrentYear() >= state.cooldownUntilYear) &&
            CurrentEligible(actor, kingdom, reign, dynasty, out evidence);
    }

    internal static void CancelPreparing(CoupAttempt attempt, string reason)
    {
        if (attempt == null || !LineageLedger.CancelCoup(attempt.attemptId, reason)) return;
        // 空集合仍是本轮已复核缓存，年度不会把“取消”当缓存遗失立即重建补抽。
        Cache[attempt.kingdomId] = new CountryCache { reignId = attempt.targetReignId,
            dynastyIndex = attempt.dynastyIndex };
    }

    private static void ResumeActive(Kingdom kingdom)
    {
        if (!LineageLedger.TryGetCoupCountryState(kingdom.getID(), out CoupCountryState state) ||
            !LineageLedger.TryGetCoupAttempt(state.activeAttemptId, out CoupAttempt attempt)) return;
        if (attempt.state == CoupStates.Preparing)
        {
            bool valid = ValidatePreparing(attempt, out _, out Actor actor);
            if (valid && actor?.plot?.data != null && actor.plot.getID() == attempt.plotId) return;
            CancelPreparing(attempt, "准备资格或原版阴谋失效；取消，不处死不补抽");
            if (actor?.plot?.data != null && actor.plot.getID() == attempt.plotId)
                actor.plot.finishPlot(PlotState.Cancelled, actor);
        }
        else if (attempt.state == CoupStates.ResolutionDecided || attempt.state == CoupStates.EffectsApplied)
        {
            if (SuccessionEffects.ApplyActiveCoup(kingdom, attempt))
            {
                Plot plot = World.world.plots.get(attempt.plotId);
                UsurpationPlots.FinishRecorded(plot, World.world.units.get(attempt.instigatorId), attempt);
            }
        }
    }
}
