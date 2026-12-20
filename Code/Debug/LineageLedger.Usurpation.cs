using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

internal static class CoupStates
{
    internal const string Preparing = "Preparing";
    internal const string ResolutionDecided = "ResolutionDecided";
    internal const string EffectsApplied = "EffectsApplied";
    internal const string Recorded = "Recorded";
    internal const string Cancelled = "Cancelled";
    internal static bool Terminal(string state) => state == Recorded || state == Cancelled;
}

internal sealed class CoupAttempt
{
    public long attemptId = -1, plotId = -1, kingdomId = -1, targetReignId = -1;
    public long instigatorId = -1, targetActorId = -1, resultingReignId = -1;
    public Dictionary<long, long> plotClans;
    public int dynastyIndex = -1, startedYear = -1, resolvedYear = -1;
    public string state = CoupStates.Preparing;
    public bool won, killPredecessor, royalKinProven;
    public string royalKinEvidence = string.Empty, oldName = string.Empty, newName = string.Empty;
    public string oldRealm = string.Empty, newRealm = string.Empty, houseSurname = string.Empty;
    public double successPercent = -1, successRoll = -1, killPercent = -1, killRoll = -1;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public CapitalGuardStatus? capitalGuardStatus;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public long? capitalGuardOfficerId;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public double? capitalGuardPoints;
    public int candidateTotal = -1, rulerTotal = -1, candidateWar = -1, rulerWar = -1;
    public int cityTroops = -1, capitalTroops = -1;
    public bool actualRegent, hasTerritory;
    public bool oldReignEnded, oldKingRemoved, newKingInstalled, accessionRecorded;
    public bool polityApplied, nameApplied, executionApplied, politicalFactRecorded;
    public string instigatorName = string.Empty, targetName = string.Empty;
    public string instigatorIdentity = string.Empty, targetTitle = string.Empty;
    public string diagnostic = string.Empty;
}

internal sealed class CoupCountryState
{
    public long kingdomId = -1, reviewedReignId = -1, activeAttemptId = -1;
    public int nextReviewYear = -1, cooldownUntilYear = -1;
    public int cancelledReviewYear = -2;
}

internal sealed class DynastyPhaseObservation
{
    public int year = -1;
    public long land = -1, population = -1, worldLand = -1, worldPopulation = -1;
    public long landRegions = -1;
    public bool imperial, lostMandate, peaceKnown, atWar;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public bool? overCapacity;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public bool? widespreadUnrest;
}

internal sealed class DynastyPhaseRecord
{
    public int phase, pendingPhase, confirmationYears;
    public int lastObservedYear = -1, initializedYear = -1, evidenceVersion;
    public int pacificationStartedYear = -1;
    public string initializationSource = string.Empty;
    public List<DynastyPhaseObservation> observations = new List<DynastyPhaseObservation>();

    public int firstImperialClaimYear = -1;
    public long stableLand = -1, stablePopulation = -1, troughLand = -1, troughPopulation = -1;
    // V5 keeps the historical fields above intact and owns a separate current window/episode.
    public List<DynastyPhaseObservation> currentObservations = new List<DynastyPhaseObservation>();
    public long episodeLand = -1, episodePopulation = -1;
    public int regime = -1, peaceObservedYear = -1, peaceYears, lastWarYear = -1;

    internal bool IsObserving() => evidenceVersion < DynastyPhaseCore.EvidenceVersion ||
        phase == DynastyPhaseCore.Inherited || phase == DynastyPhaseCore.Unknown;

    internal DynastyPhaseRecord Inherit(int year) => new DynastyPhaseRecord
    {
        phase = DynastyPhaseCore.InheritPhase(phase),
        initializedYear = year,
        evidenceVersion = DynastyPhaseCore.EvidenceVersion,
        initializationSource = "NewDynasty"
    };

    internal void Migrate(DynastyRecord dynasty, int verifiedClaimYear, bool imperial = false)
    {
        if (dynasty == null || dynasty.endedYear >= 0 || evidenceVersion >= DynastyPhaseCore.EvidenceVersion) return;
        int priorVersion = evidenceVersion;
        if (priorVersion == 5)
        {
            // V5 has genuine scale and peace observations. Its unfinished candidate
            // may use the former rule, and its local-government evidence is unknown.
            pendingPhase = DynastyPhaseCore.Unknown;
            confirmationYears = 0;
            evidenceVersion = DynastyPhaseCore.EvidenceVersion;
            return;
        }
        if (initializationSource == "ObservedFirstImperialClaim" && initializedYear >= 0 &&
            (dynasty.foundedYear < 0 || initializedYear >= dynasty.foundedYear) &&
            (dynasty.endedYear < 0 || initializedYear <= dynasty.endedYear) &&
            (verifiedClaimYear < 0 || initializedYear < verifiedClaimYear))
            verifiedClaimYear = initializedYear;
        if (firstImperialClaimYear < 0) firstImperialClaimYear = verifiedClaimYear;
        // Copy real observations only. Replaying Observe here would manufacture
        // confirmation years and peaceful coverage under rules the old game never ran.
        var source = observations?.FindAll(p => p != null && p.year >= 0 &&
            (lastObservedYear < 0 || p.year <= lastObservedYear) &&
            (dynasty.foundedYear < 0 || p.year >= dynasty.foundedYear) &&
            !(initializationSource == "InheritedDynasty" && p.year == dynasty.foundedYear) &&
            (firstImperialClaimYear < 0 || p.year >= firstImperialClaimYear))
            ?? new List<DynastyPhaseObservation>();
        source.Sort((a, b) => a.year.CompareTo(b.year));
        currentObservations = new List<DynastyPhaseObservation>();
        int previousYear = -1;
        foreach (DynastyPhaseObservation point in source)
        {
            if (point.year != previousYear + 1) currentObservations.Clear();
            if (point.year == previousYear) { previousYear = point.year; continue; }
            currentObservations.Add(new DynastyPhaseObservation
            {
                year = point.year, land = point.land, population = point.population,
                landRegions = priorVersion >= 3 ? point.landRegions : -1,
                worldLand = point.worldLand, worldPopulation = point.worldPopulation
            });
            previousYear = point.year;
        }
        if (lastObservedYear < 0) lastObservedYear = previousYear;
        if (previousYear != lastObservedYear) currentObservations.Clear();
        int surplus = currentObservations.Count - LineageRules.DYNASTY_PHASE_CURRENT_YEARS;
        if (surplus > 0) currentObservations.RemoveRange(0, surplus);
        phase = imperial && DynastyPhaseCore.InPacification(firstImperialClaimYear, lastObservedYear)
            ? DynastyPhaseCore.Pacification : DynastyPhaseCore.Inherited;
        pendingPhase = DynastyPhaseCore.Unknown;
        confirmationYears = 0;
        episodeLand = episodePopulation = -1;
        regime = imperial ? 1 : 0;
        peaceObservedYear = -1;
        peaceYears = 0;
        evidenceVersion = DynastyPhaseCore.EvidenceVersion;
    }
}

/// <summary>游戏边界；事务顺序、持久步骤和全部账本写入只在生产账本实现一次。</summary>
internal interface ICoupWorld
{
    Actor FindActor(long id);
    bool CanCommit(CoupAttempt attempt);
    void FreezeLocalResponse(Kingdom kingdom, CoupAttempt attempt);
    bool RemoveKing(Kingdom kingdom);
    bool InstallKing(Kingdom kingdom, Actor actor);
    void PrepareAccession(Kingdom kingdom, Actor actor);
    bool Execute(Actor actor);
    void ApplyPolity(Kingdom kingdom, Actor actor, bool newDynasty);
    void AnnounceAccession(Kingdom kingdom);
}

internal static partial class LineageLedger
{
    private static readonly Dictionary<long, CoupAttempt> _coupAttempts = new Dictionary<long, CoupAttempt>();
    private static long _nextCoupAttemptId = 1;
    private static Actor _coupExecutionVictim;
    private static DeathFact _coupExecutionDeath;

    private static bool ExecuteCoupVictim(Kingdom kingdom, CoupAttempt attempt, Actor actor, ICoupWorld world)
    {
        if (actor?.data == null || !actor.isAlive()) return false;
        _coupExecutionVictim = actor;
        _coupExecutionDeath = new DeathFact { year = Date.getCurrentYear(), age = actor.getAge(),
            city = actor.city?.name ?? string.Empty, cause = ChronicleText.DeathCauseSlain,
            force = kingdom.name, killer = kingdom.king?.data?.name ?? string.Empty };
        try
        {
            world.Execute(actor);
        }
        finally
        {
            try
            {
                if (!actor.isAlive())
                {
                    FreezeHistoricalDeath(actor, _coupExecutionDeath);
                    attempt.executionApplied = true;
                    MarkCoupStateDirty();
                }
            }
            finally { _coupExecutionVictim = null; _coupExecutionDeath = default; }
        }
        return attempt.executionApplied;
    }

    private static void ResetCoupState()
    {
        _coupAttempts.Clear();
        _nextCoupAttemptId = 1;
        _coupExecutionVictim = null;
        _coupExecutionDeath = default;
    }

    internal static bool TryGetCoupCountryState(long kingdomId, out CoupCountryState state)
    {
        state = null;
        CountryRecord country;
        return _countries.TryGetValue(kingdomId, out country) && country != null
            && (state = country.coupState) != null;
    }

    internal static IEnumerable<CoupAttempt> CancelledCoups(long kingdomId, int dynastyIndex)
    {
        foreach (CoupAttempt attempt in _coupAttempts.Values)
            if (attempt.kingdomId == kingdomId && attempt.dynastyIndex == dynastyIndex &&
                attempt.state == CoupStates.Cancelled && !attempt.oldReignEnded)
                yield return attempt;
    }

    internal static bool HasCancelledCoupSince(long kingdomId, long reignId, int sinceYear)
    {
        if (!WorldReady || kingdomId < 0 || reignId < 0) return false;
        foreach (CoupAttempt attempt in _coupAttempts.Values)
        {
            if (attempt.kingdomId == kingdomId && attempt.targetReignId == reignId &&
                attempt.state == CoupStates.Cancelled && attempt.startedYear >= sinceYear &&
                (attempt.resolvedYear < 0 || attempt.resolvedYear >= sinceYear))
                return true;
        }
        return false;
    }

    internal static CoupCountryState EnsureCoupCountryState(long kingdomId)
    {
        if (ReadOnly || !WorldReady || kingdomId < 0) return null;
        CountryRecord country;
        if (!_countries.TryGetValue(kingdomId, out country) || country == null || country.HasEnded()) return null;
        if (country.coupState == null)
        {
            country.coupState = new CoupCountryState { kingdomId = kingdomId };
            MarkCoupStateDirty();
        }
        return country.coupState;
    }

    internal static bool TryGetCoupAttempt(long attemptId, out CoupAttempt attempt) =>
        _coupAttempts.TryGetValue(attemptId, out attempt);

    internal static bool TryStartCoup(CoupAttempt proposed, out CoupAttempt created)
    {
        created = null;
        if (proposed == null || ReadOnly || !WorldReady || proposed.targetReignId < 0
            || proposed.instigatorId < 0 || proposed.targetActorId < 0 || proposed.instigatorId == proposed.targetActorId
            || proposed.startedYear < 0 || proposed.state != CoupStates.Preparing) return false;
        CountryRecord country;
        if (!_countries.TryGetValue(proposed.kingdomId, out country) || country.Current() == null
            || country.Current().index != proposed.dynastyIndex || country.HasEnded()) return false;
        ReignRecord target = FindCoupReign(proposed.kingdomId, proposed.targetReignId);
        if (target == null || target.toId != proposed.targetActorId || target.reignEndYear >= 0) return false;
        CoupCountryState state = EnsureCoupCountryState(proposed.kingdomId);
        if (state == null || state.activeAttemptId >= 0 || proposed.startedYear < state.cooldownUntilYear) return false;
        // 复制输入：调用方继续修改原proposal不会绕过已保存决议。
        created = JsonConvert.DeserializeObject<CoupAttempt>(JsonConvert.SerializeObject(proposed));
        Actor instigator = World.world?.units?.get(created.instigatorId);
        Actor ruler = World.world?.units?.get(created.targetActorId);
        created.instigatorName = instigator?.data?.name ?? string.Empty;
        created.targetName = ruler?.data?.name ?? string.Empty;
        created.targetTitle = country.regime == ImperialClaimCore.RegimeEmpire ? "帝" : "王";
        KinshipResult relation = KinshipRules.Describe(_graph, created.targetActorId, created.instigatorId);
        if (relation.known && relation.related && !string.IsNullOrEmpty(relation.term))
            created.instigatorIdentity = relation.term == "弟" ? (created.targetTitle == "帝" ? "皇弟" : "王弟")
                : "现君之" + relation.term;
        else if (instigator?.city != null && instigator.isCityLeader() && instigator.city.kingdom == instigator.kingdom)
            created.instigatorIdentity = "本国领主";
        created.attemptId = _nextCoupAttemptId++;
        _coupAttempts.Add(created.attemptId, created);
        state.activeAttemptId = created.attemptId;
        MarkCoupStateDirty();
        return true;
    }

    internal static bool CancelCoup(long attemptId, string reason)
    {
        CoupAttempt attempt;
        if (ReadOnly || !WorldReady || !TryGetCoupAttempt(attemptId, out attempt)
            || attempt.state != CoupStates.Preparing) return false;
        return CancelCoupBeforeEffects(attempt, reason);
    }

    private static bool CancelCoupBeforeEffects(CoupAttempt attempt, string reason)
    {
        attempt.state = CoupStates.Cancelled;
        attempt.diagnostic = reason ?? string.Empty;
        if (TryGetCoupCountryState(attempt.kingdomId, out CoupCountryState schedule) &&
            schedule.reviewedReignId == attempt.targetReignId)
            schedule.cancelledReviewYear = schedule.nextReviewYear;
        MarkCoupStateDirty();
        return true;
    }

    internal static void MarkCoupStateDirty()
    {
        if (ReadOnly || !WorldReady) return;
        foreach (CountryRecord country in _countries.Values)
        {
            CoupCountryState state = country.coupState;
            CoupAttempt attempt;
            if (state != null && state.activeAttemptId >= 0
                && _coupAttempts.TryGetValue(state.activeAttemptId, out attempt) && CoupStates.Terminal(attempt.state))
                state.activeAttemptId = -1;
        }
        _historyRevision++;
        RequestChronicleFlush();
    }

    internal static bool TryGetDynastyPhase(long kingdomId, int dynastyIndex, out DynastyPhaseRecord phase)
    {
        phase = null;
        DynastyRecord dynasty = FindPhaseDynasty(kingdomId, dynastyIndex);
        return dynasty != null && (phase = dynasty.phaseState) != null;
    }

    internal static DynastyPhaseRecord EnsureDynastyPhase(long kingdomId, int dynastyIndex)
    {
        if (ReadOnly || !WorldReady || kingdomId < 0 || dynastyIndex <= 0) return null;
        DynastyRecord dynasty = FindPhaseDynasty(kingdomId, dynastyIndex);
        if (dynasty == null || dynasty.endedYear >= 0) return null;
        if (dynasty.phaseState == null)
        {
            dynasty.phaseState = new DynastyPhaseRecord();
            MarkDynastyPhaseDirty();
        }
        return dynasty.phaseState;
    }

    private static DynastyRecord FindPhaseDynasty(long kingdomId, int dynastyIndex)
    {
        CountryRecord country;
        if (dynastyIndex <= 0 || !_countries.TryGetValue(kingdomId, out country) || country?.dynasties == null) return null;
        return country.dynasties.Find(d => d != null && d.index == dynastyIndex);
    }

    internal static void MarkDynastyPhaseDirty()
    {
        if (ReadOnly || !WorldReady) return;
        _historyRevision++;
        RequestChronicleFlush();
    }

    private static void ObserveDynastyPhaseWar(long kingdomId, int year)
    {
        if (ReadOnly || !WorldReady || year < 0 ||
            !_countries.TryGetValue(kingdomId, out CountryRecord country) || country.HasEnded()) return;
        DynastyRecord dynasty = country.Current();
        if (dynasty == null || dynasty.endedYear >= 0) return;
        DynastyPhaseRecord phase = EnsureDynastyPhase(kingdomId, dynasty.index);
        if (phase == null) return;
        phase.Migrate(dynasty, FirstProvenImperialClaim(kingdomId, dynasty.index),
            country.regime == ImperialClaimCore.RegimeEmpire);
        if (phase.lastWarYear >= year && phase.peaceYears == 0) return;
        phase.lastWarYear = Math.Max(phase.lastWarYear, year);
        phase.peaceYears = 0;
        if (phase.pendingPhase == DynastyPhaseCore.Peace)
        {
            phase.pendingPhase = DynastyPhaseCore.Unknown;
            phase.confirmationYears = 0;
        }
        MarkDynastyPhaseDirty();
    }

    private static void LoadCoupState(LedgerFileDto dto)
    {
        _coupAttempts.Clear();
        _nextCoupAttemptId = Math.Max(1, dto.nextCoupAttemptId);
        // v36缺少所有新字段；不根据旧Usurped或旧史伪造案件/排期/阶段。
        if (dto.version < 37) return;
        if (dto.coupAttempts != null)
            foreach (CoupAttempt attempt in dto.coupAttempts)
            {
                if (attempt == null || attempt.attemptId < 0 || attempt.kingdomId < 0) continue;
                if (_coupAttempts.ContainsKey(attempt.attemptId)) throw new InvalidOperationException("重复谋位案件身份");
                _coupAttempts.Add(attempt.attemptId, attempt);
                _nextCoupAttemptId = Math.Max(_nextCoupAttemptId, attempt.attemptId + 1);
                if (attempt.state == CoupStates.Cancelled &&
                    _countries.TryGetValue(attempt.kingdomId, out CountryRecord cancelledCountry) &&
                    cancelledCountry.coupState is CoupCountryState schedule &&
                    schedule.reviewedReignId == attempt.targetReignId && schedule.nextReviewYear >= 0 &&
                    attempt.startedYear >= (long)schedule.nextReviewYear - LineageRules.USURPATION_REVIEW_YEARS &&
                    attempt.startedYear < schedule.nextReviewYear)
                    schedule.cancelledReviewYear = schedule.nextReviewYear;
            }
        foreach (CountryRecord country in _countries.Values)
        {
            CoupCountryState state = country.coupState;
            if (state != null && state.activeAttemptId >= 0)
            {
                CoupAttempt attempt;
                if (!_coupAttempts.TryGetValue(state.activeAttemptId, out attempt) || attempt.kingdomId != country.kingdomId)
                    throw new InvalidOperationException("活跃谋位案件引用失配");
                if (CoupStates.Terminal(attempt.state)) state.activeAttemptId = -1;
            }
            if (country.dynasties != null)
                foreach (DynastyRecord dynasty in country.dynasties)
                {
                    if (dynasty == null || dynasty.endedYear >= 0 || country.HasEnded() ||
                        dynasty != country.Current()) continue;
                    int claimYear = FirstProvenImperialClaim(country.kingdomId, dynasty.index);
                    if (dynasty.phaseState == null && claimYear >= 0)
                        dynasty.phaseState = new DynastyPhaseRecord();
                    DynastyPhaseRecord phase = dynasty.phaseState;
                    if (phase == null) continue;
                    phase.Migrate(dynasty, claimYear, country.regime == ImperialClaimCore.RegimeEmpire);
                    List<DynastyPhaseObservation> samples = phase.observations;
                    int surplus = (samples?.Count ?? 0) - LineageRules.DYNASTY_PHASE_OBSERVATIONS;
                    if (surplus > 0) samples.RemoveRange(0, surplus);
                    samples = phase.currentObservations;
                    surplus = (samples?.Count ?? 0) - LineageRules.DYNASTY_PHASE_CURRENT_YEARS;
                    if (surplus > 0) samples.RemoveRange(0, surplus);
                }
        }
    }

    internal static int FirstProvenImperialClaim(long kingdomId, int dynastyIndex)
    {
        int year = -1;
        foreach (CountryEvent item in CountryEvents(kingdomId))
            if (item != null && item.kind == CountryEventKind.ImperialClaimed &&
                item.dynastyIndex == dynastyIndex && item.year >= 0 && (year < 0 || item.year < year))
                year = item.year;
        return year;
    }

    private static ReignRecord FindCoupReign(long kingdomId, long reignId)
    {
        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(kingdomId, out ledger) || ledger.records == null) return null;
        return ledger.records.Find(r => r != null && r.reignId == reignId);
    }

    private static bool CoupConflict(CoupAttempt attempt, string reason)
    {
        attempt.diagnostic = reason;
        MarkCoupStateDirty();
        return false;
    }

    private static bool HasCoupDeposition(ReignRecord reign, CoupAttempt attempt) =>
        reign != null && reign.reignEndYear == attempt.resolvedYear && reign.endKind == ReignEndKind.Deposed
        && reign.endSource == "ActiveCoup:" + attempt.attemptId;

    // 恢复中的空席归本案，直到主谋失效或账本已转入另一任。
    internal static bool CoupOwnsVacancy(Kingdom kingdom)
    {
        if (ReadOnly || !WorldReady || kingdom?.data == null || kingdom.king != null ||
            !TryGetCoupCountryState(kingdom.getID(), out CoupCountryState state) ||
            !TryGetCoupAttempt(state.activeAttemptId, out CoupAttempt attempt) ||
            attempt.state != CoupStates.ResolutionDecided || !attempt.won ||
            !TryGetLastRecord(kingdom, out ReignRecord latest) || latest.reignId != attempt.targetReignId ||
            !HasCoupDeposition(latest, attempt))
            return false;
        Actor actor = World.world?.units?.get(attempt.instigatorId);
        return KinUtils.IsAvailable(actor) && actor.isAlive() && actor.kingdom == kingdom;
    }

    /// <summary>只消费已落盘决议；没有随机、择人、分地或清君侧。</summary>
    internal static bool ApplyCoupEffects(Kingdom kingdom, CoupAttempt attempt, ICoupWorld world)
    {
        if (ReadOnly || !WorldReady || kingdom?.data == null || world == null || attempt == null) return false;
        CoupAttempt stored;
        if (!TryGetCoupAttempt(attempt.attemptId, out stored) || !ReferenceEquals(stored, attempt)
            || kingdom.getID() != attempt.kingdomId) return false;
        if (attempt.state == CoupStates.Recorded) return true;
        if (attempt.state != CoupStates.ResolutionDecided && attempt.state != CoupStates.EffectsApplied) return false;
        if (attempt.resolvedYear < attempt.startedYear || attempt.resolvedYear > Date.getCurrentYear()) return false;
        CoupCountryState state;
        if (!TryGetCoupCountryState(attempt.kingdomId, out state) || state.activeAttemptId != attempt.attemptId) return false;
        ReignRecord target = FindCoupReign(attempt.kingdomId, attempt.targetReignId);
        if (target == null || target.toId != attempt.targetActorId || target.dynastyIndex != attempt.dynastyIndex)
            return CoupConflict(attempt, "目标任期证据失配");
        ReignRecord latest;
        if (!TryGetLastRecord(kingdom, out latest)) return CoupConflict(attempt, "当前任期失载");
        bool targetIsLatest = latest.reignId == target.reignId;
        bool installedIsLatest = latest.coupAttemptId == attempt.attemptId && latest.toId == attempt.instigatorId
            && latest.reignEndYear < 0 && (attempt.resultingReignId < 0 || latest.reignId == attempt.resultingReignId);
        if (!targetIsLatest && !installedIsLatest) return CoupConflict(attempt, "当前任期已变，停止恢复");
        CountryRecord country;
        if (!TryGetCountry(attempt.kingdomId, out country) || country.HasEnded() || country.Current() == null
            || country.Current().index != latest.dynastyIndex) return CoupConflict(attempt, "当前朝次已变，停止恢复");
        Actor ruler = kingdom.king;
        long rulerId = ruler?.data == null ? -1 : ruler.data.id;
        Actor instigator = world.FindActor(attempt.instigatorId);
        Actor predecessor = world.FindActor(attempt.targetActorId);
        bool deposited = HasCoupDeposition(target, attempt);
        if (rulerId != attempt.targetActorId && rulerId != attempt.instigatorId
            && !(rulerId < 0 && deposited)) return CoupConflict(attempt, "现君已变，停止恢复");
        if (!attempt.won && (rulerId != attempt.targetActorId || !targetIsLatest || target.reignEndYear >= 0
            || predecessor == null || !predecessor.isAlive())) return CoupConflict(attempt, "失败案件现君失配");
        if (attempt.won && targetIsLatest && target.reignEndYear >= 0 && !deposited)
            return CoupConflict(attempt, "旧任已由其他事实结束");
        if (attempt.won && rulerId == attempt.targetActorId && !targetIsLatest)
            return CoupConflict(attempt, "目标人物已另开任期，停止恢复");
        if (attempt.won && rulerId == attempt.instigatorId && attempt.accessionRecorded && !installedIsLatest)
            return CoupConflict(attempt, "新君任期已变，停止恢复");
        bool effectsStarted = deposited || installedIsLatest || attempt.executionApplied;
        if (!effectsStarted)
        {
            if (rulerId != attempt.targetActorId || target.reignEndYear >= 0)
                return CoupConflict(attempt, "首次执行缺少原在位君主");
            if (!world.CanCommit(attempt))
                return CancelCoupBeforeEffects(attempt, "公开决议资格已失效，未执行废立或处决");
        }
        state.cooldownUntilYear = Math.Max(state.cooldownUntilYear, attempt.resolvedYear + LineageRules.USURPATION_COOLDOWN_YEARS);
        MarkCoupStateDirty();
        if (!attempt.won)
        {
            if (!attempt.executionApplied && !ExecuteCoupVictim(kingdom, attempt, instigator, world))
                return CoupConflict(attempt, "主谋处决尚未获真实死亡证据");
        }
        else
        {
            if (instigator == null || instigator.data == null || !instigator.isAlive() || instigator.kingdom != kingdom)
                return CoupConflict(attempt, "主谋已失效，停止恢复");
            if (!attempt.royalKinProven && (string.IsNullOrEmpty(attempt.newName) || string.IsNullOrEmpty(attempt.newRealm)
                || attempt.newRealm != RealmName.Derive(attempt.newName))) return CoupConflict(attempt, "新国号决议失载");
            if (!attempt.royalKinProven && targetIsLatest &&
                !IsCoupRealmNameAvailable(country, attempt.oldName, attempt.newName))
                return CoupConflict(attempt, "冻结国号与本朝或所奉故朝冲突");
            if (string.IsNullOrEmpty(attempt.royalKinEvidence)) return CoupConflict(attempt, "宗属分类证据失载");
            if (attempt.actualRegent && string.IsNullOrEmpty(attempt.instigatorIdentity))
                attempt.instigatorIdentity = "辅政";
            if (!deposited)
            {
                if (attempt.royalKinProven) world.FreezeLocalResponse(kingdom, attempt);
                if (rulerId == attempt.targetActorId && (predecessor == null || !predecessor.isAlive()))
                    return CoupConflict(attempt, "公开决议目标已自然失效");
                EndReignRecord(kingdom, target, attempt.resolvedYear, ReignEndKind.Deposed, "ActiveCoup:" + attempt.attemptId);
                if (!HasCoupDeposition(target, attempt)) return CoupConflict(attempt, "旧任未完成废黜入账");
            }
            attempt.oldReignEnded = true;
            MarkCoupStateDirty();
            if (rulerId == attempt.targetActorId)
            {
                if (!world.RemoveKing(kingdom) || kingdom.king == predecessor) return CoupConflict(attempt, "旧君卸任未完成");
                attempt.oldKingRemoved = true;
                MarkCoupStateDirty();
            }
            else if (rulerId == attempt.instigatorId) attempt.oldKingRemoved = true;
            if (kingdom.king != instigator)
            {
                if (!world.InstallKing(kingdom, instigator) || kingdom.king != instigator)
                    return CoupConflict(attempt, "新君就位未完成");
            }
            attempt.newKingInstalled = true;
            MarkCoupStateDirty();
            if (!attempt.accessionRecorded)
            {
                world.PrepareAccession(kingdom, instigator);
                AccessionCoordinator.RecordAccession(kingdom, attempt.targetActorId, target.toName, instigator, false,
                    pContext: AccessionContextBridge.Current.ForCoup(attempt));
                ReignRecord installed;
                if (!TryGetReigningRecord(kingdom, out installed) || installed.toId != attempt.instigatorId
                    || installed.coupAttemptId != attempt.attemptId || !AccessionKinds.IsActiveCoup(installed.accessionKind)) return CoupConflict(attempt, "新任入账未完成");
                attempt.resultingReignId = installed.reignId;
                attempt.accessionRecorded = true;
                MarkCoupStateDirty();
            }
            if (!attempt.nameApplied)
            {
                if (!attempt.royalKinProven)
                {
                    kingdom.setName(attempt.newName, false);
                    RealmNamer.ResetVanillaHistoryForNewDynasty(kingdom);
                    RecordCountryDynastyChanged(attempt.kingdomId, attempt.oldRealm, attempt.oldName, attempt.newName,
                        attempt.resolvedYear, "主谋夺位，改朝更号", CountryEndKind.Usurped, attempt.houseSurname);
                }
                attempt.nameApplied = true;
                MarkCoupStateDirty();
            }
            if (!attempt.polityApplied)
            {
                world.ApplyPolity(kingdom, instigator, !attempt.royalKinProven);
                attempt.polityApplied = true;
                MarkCoupStateDirty();
            }
            if (attempt.killPredecessor && !attempt.executionApplied && !ExecuteCoupVictim(kingdom, attempt, predecessor, world))
                return CoupConflict(attempt, "旧君处决尚未获真实死亡证据");
        }
        attempt.state = CoupStates.EffectsApplied;
        MarkCoupStateDirty();
        if (!attempt.politicalFactRecorded)
        {
            string kind = attempt.won ? "CoupSucceeded" : "CoupFailed";
            string note = attempt.won ? "主谋夺位，旧君被废" : "谋位不克，主谋伏诛";
            KingdomLedger ledger = Get(attempt.kingdomId, kingdom.name);
            LedgerEvent fact = ledger.ledgerEvents.Find(e => e != null && e.kind == kind && e.transactionId == attempt.attemptId);
            if (fact == null) fact = RecordLedgerEvent(kingdom, kind, attempt.targetActorId, attempt.instigatorId, note);
            if (fact == null) return false;
            fact.transactionId = attempt.attemptId;
            fact.year = attempt.resolvedYear;
            if (attempt.won && attempt.royalKinProven)
            {
                string actor = string.IsNullOrEmpty(attempt.instigatorName) ? "主谋失载" : attempt.instigatorName;
                string identity = string.IsNullOrEmpty(attempt.instigatorIdentity) ? actor : attempt.instigatorIdentity + actor;
                string predecessorName = string.IsNullOrEmpty(attempt.targetTitle) ? target.toName : attempt.targetTitle;
                RecordCountryEvent(attempt.kingdomId, CountryEventKind.CoupWithinDynasty, attempt.resolvedYear,
                    -1L, -1L, null, predecessorName, attempt.oldName,
                    identity + (attempt.killPredecessor ? "弑旧君而自立" : "废旧君而自立"),
                    pDynastyIndex: attempt.dynastyIndex, pCoupAttemptId: attempt.attemptId);
            }
            attempt.politicalFactRecorded = true;
        }
        attempt.state = CoupStates.Recorded;
        attempt.diagnostic = string.Empty;
        MarkCoupStateDirty();
        if (attempt.won) world.AnnounceAccession(kingdom);
        return true;
    }
}
