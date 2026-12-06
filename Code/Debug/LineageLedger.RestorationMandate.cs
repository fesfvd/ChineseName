using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;

namespace Chinese_Name.debug;

// v36：独立事实不随史文裁剪；列表位置为轮次，成员用稳定国朝键，绝不按国名串支。
internal sealed class RestorationMandateStage
{
    public long kingdomId;
    public int dynastyIndex;
    public int startYear = -1;
    public bool legacy = true;
    public bool emperor;
    public List<RestorationScaleSample> samples = new List<RestorationScaleSample>();
    public List<RestorationScaleSample> bestWindow = new List<RestorationScaleSample>();
    internal decimal Stable() => Math.Max(0m, RestorationMandateCore.Stable(bestWindow));
    internal string Key() => kingdomId + "|" + dynastyIndex;
}

internal sealed class RestorationMandateRound
{
    public int firstSuccessYear = -1;
    public int endedYear = -1;
    public bool legacy;
    public bool emperor;
    public decimal stable;
    public int previousDeadline = -1;
    public int deadline = -1;
    public List<string> members = new List<string>();
}

internal sealed class RestorationMandate
{
    public long rootKingdomId;
    public int rootDynastyIndex;
    public int deadlineYear = -1;
    public string provenance = string.Empty;
    public string diagnostic = string.Empty;
    public int migrationFallYear = -1;
    public List<RestorationMandateRound> rounds = new List<RestorationMandateRound>();
    internal string Key() => rootKingdomId + "|" + rootDynastyIndex;
    // 截止经短弱轮次扣减可为任意负值（含-1）；是否有据只由来源事实判断。
    internal bool HasDeadline() => provenance == "ObservedInitial" || provenance == "ObservedRound" ||
        provenance == "LegacyFallPlus50" || provenance == "LegacyRoundFallPlus50";
}

internal sealed class RestorationMandateView
{
    internal bool restorable;
    internal bool active;
    internal bool blockedBySurvivor;
    internal int deadlineYear = -1;
    internal int remainingYears = -1;
}

internal static partial class LineageLedger
{
    private static Dictionary<string, RestorationMandateStage> _mandateStages = new Dictionary<string, RestorationMandateStage>();
    private static Dictionary<string, RestorationMandate> _mandates = new Dictionary<string, RestorationMandate>();
    private static int _mandateObservedYear = -1;

    internal static bool BeginRestorationObservation(int year)
    {
        if (ReadOnly || !_world_ready || year < 0 || year <= _mandateObservedYear) return false;
        _mandateObservedYear = year;
        return true;
    }

    private static void ResetRestorationMandates()
    {
        _mandateStages = new Dictionary<string, RestorationMandateStage>();
        _mandates = new Dictionary<string, RestorationMandate>();
        _mandateObservedYear = -1;
    }

    private static RestorationMandateStage MandateStage(CountryRecord country, DynastyRecord dynasty, bool native = false)
    {
        string key = country.kingdomId + "|" + dynasty.index;
        if (!_mandateStages.TryGetValue(key, out RestorationMandateStage stage))
        {
            stage = new RestorationMandateStage { kingdomId = country.kingdomId, dynastyIndex = dynasty.index,
                startYear = dynasty.foundedYear, legacy = !native };
            _mandateStages.Add(key, stage);
        }
        return stage;
    }

    // 无效成功链不退回“同姓”或“同号”，循环与缺失明确拒绝。
    private static bool MandateRoot(long id, int index, out CountryRecord root, out DynastyRecord dynasty)
    {
        root = null; dynasty = null;
        var seen = new HashSet<string>();
        while (seen.Add(id + "|" + index) && _countries.TryGetValue(id, out root))
        {
            dynasty = RestorationDynasty(root, index);
            if (dynasty == null) return false;
            RestorationClaim claim = root.restoration;
            if (claim?.status != RestorationStatus.Confirmed || claim.claimedDynastyIndex != index) return true;
            if (claim.warId < 0 || claim.confirmedYear < claim.year || claim.sourceKingdomId == id) return false;
            if (!_countries.TryGetValue(claim.sourceKingdomId, out CountryRecord former)) return false;
            DynastyRecord old = RestorationDynasty(former, claim.sourceDynastyIndex);
            if (!IsRestorableDynasty(former, old) || old.founderId != dynasty.founderId) return false;
            id = claim.sourceKingdomId;
            index = claim.sourceDynastyIndex;
        }
        root = null; dynasty = null;
        return false;
    }

    private static RestorationMandate MandateOf(long id, int index)
    {
        if (!MandateRoot(id, index, out CountryRecord root, out DynastyRecord dynasty)) return null;
        string key = root.kingdomId + "|" + dynasty.index;
        if (_mandates.TryGetValue(key, out RestorationMandate value)) return value;
        RestorationMandateStage stage = MandateStage(root, dynasty);
        value = new RestorationMandate { rootKingdomId = root.kingdomId, rootDynastyIndex = dynasty.index };
        if (dynasty.endedYear >= 0)
        {
            value.migrationFallYear = dynasty.endedYear;
            value.deadlineYear = InitialMandateDeadline(dynasty, stage, out bool complete);
            value.provenance = complete ? "ObservedInitial" : "LegacyFallPlus50";
        }
        else value.provenance = "UnknownFallYear";
        _mandates.Add(key, value);
        RequestChronicleFlush();
        return value;
    }

    private static int InitialMandateDeadline(DynastyRecord dynasty, RestorationMandateStage stage, out bool complete)
    {
        complete = stage != null && !stage.legacy && stage.startYear >= 0;
        return complete ? RestorationMandateCore.Deadline(dynasty.endedYear, -1,
            stage.Stable(), dynasty.endedYear - stage.startYear, stage.emperor, false)
            : dynasty.endedYear + LineageRules.RESTORATION_BASE_TERM;
    }

    internal static RestorationMandateView ReadRestorationMandateStatus(
        long sourceKingdomId, int sourceDynastyIndex, int currentYear)
    {
        var view = new RestorationMandateView();
        if (!_countries.TryGetValue(sourceKingdomId, out CountryRecord source)) return view;
        DynastyRecord dynasty = RestorationDynasty(source, sourceDynastyIndex);
        view.restorable = IsRestorableDynasty(source, dynasty);
        if (!view.restorable || !MandateRoot(sourceKingdomId, sourceDynastyIndex, out CountryRecord root, out DynastyRecord rootDynasty))
            return view;

        string key = root.kingdomId + "|" + rootDynasty.index;
        if (_mandates.TryGetValue(key, out RestorationMandate mandate))
        {
            foreach (RestorationMandateRound round in mandate.rounds)
                if (round.endedYear < 0 && round.members.Exists(member =>
                    _mandateStages.TryGetValue(member, out RestorationMandateStage stage) && StageSurvives(stage)))
                {
                    view.blockedBySurvivor = true;
                    break;
                }
            if (!mandate.HasDeadline()) return view;
            view.deadlineYear = mandate.deadlineYear;
        }
        else
        {
            if (rootDynasty.endedYear < 0) return view;
            _mandateStages.TryGetValue(key, out RestorationMandateStage stage);
            view.deadlineYear = InitialMandateDeadline(rootDynasty, stage, out _);
        }
        view.active = !view.blockedBySurvivor && currentYear >= dynasty.endedYear && currentYear < view.deadlineYear;
        if (view.active) view.remainingYears = view.deadlineYear - currentYear;
        return view;
    }

    /// <summary>9.5.16：所有新旗共用此门；不撤已有宣称，不增加叛乱机会。</summary>
    internal static bool CanRaiseRestorationBanner(long sourceId, int sourceIndex, int year, out string reason)
    {
        reason = "Unavailable";
        if (ReadOnly || !_world_ready || year < 0) return false;
        if (!_countries.TryGetValue(sourceId, out CountryRecord source)) { reason = "MissingSource"; return false; }
        DynastyRecord dynasty = RestorationDynasty(source, sourceIndex);
        if (!HasRestorationTerminalKind(dynasty))
        { reason = "SourceNotRestorable"; return false; }
        RestorationMandate mandate = MandateOf(sourceId, sourceIndex);
        if (mandate == null) { reason = "BrokenContinuity"; return false; }
        if (dynasty.endedYear < 0) { reason = "UnknownFallYear"; return false; }
        RefreshMandateRound(mandate);
        foreach (RestorationMandateRound round in mandate.rounds)
            if (round.endedYear < 0) { reason = "SuccessfulStageSurvives"; return false; }
        if (!mandate.HasDeadline()) { reason = "UnknownFallYear"; return false; }
        if (year < dynasty.endedYear) { reason = "BeforeFall"; return false; }
        if (year >= mandate.deadlineYear) { reason = "DeadlineReached"; return false; }
        reason = string.Empty;
        return true;
    }

    private static void StartMandateStage(CountryRecord country, DynastyRecord dynasty, int year)
    {
        if (country == null || dynasty == null) return;
        MandateStage(country, dynasty, year == Date.getCurrentYear());
    }

    private static void ConfirmMandateSuccess(CountryRecord country, int year, bool legacy = false)
    {
        RestorationClaim claim = country.restoration;
        RestorationMandate mandate = MandateOf(claim.sourceKingdomId, claim.sourceDynastyIndex);
        DynastyRecord dynasty = RestorationDynasty(country, claim.claimedDynastyIndex);
        if (mandate == null || dynasty == null) return;
        string key = country.kingdomId + "|" + dynasty.index;
        foreach (RestorationMandateRound existing in mandate.rounds)
            if (existing.members.Contains(key)) return;
        if (!legacy && year != Date.getCurrentYear())
        {
            // 较早战果补结没有同年事务次序：保留成功，不倒造轮序或重写已结轮。
            mandate.diagnostic = "UnknownSuccessOrder";
            legacy = true;
        }
        if (legacy && dynasty.endedYear >= 0)
        {
            // 已终旧史只迁移窗口，不创建有虚构先后顺序的历史轮次。
            if (mandate.rounds.Count == 0)
            {
                MigrateMandateFall(mandate, dynasty.endedYear);
            }
            return;
        }
        RefreshMandateRound(mandate);
        RestorationMandateRound round = mandate.rounds.Find(r => r.endedYear < 0);
        if (round == null)
        {
            round = new RestorationMandateRound { firstSuccessYear = year,
                previousDeadline = mandate.deadlineYear,
                legacy = legacy || year != Date.getCurrentYear() || !mandate.HasDeadline() };
            mandate.rounds.Add(round);
        }
        else if (legacy) round.firstSuccessYear = Math.Min(round.firstSuccessYear, year);
        RestorationMandateStage stage = MandateStage(country, dynasty);
        stage.startYear = year;
        stage.legacy = legacy || year != Date.getCurrentYear();
        stage.samples.Clear(); stage.bestWindow.Clear(); stage.emperor = false;
        round.members.Add(key);
        round.legacy |= stage.legacy;
        RefreshMandateRound(mandate);
        RequestChronicleFlush();
    }

    private static bool StageSurvives(RestorationMandateStage stage)
    {
        return _countries.TryGetValue(stage.kingdomId, out CountryRecord country) &&
            !country.HasEnded() && country.Current()?.index == stage.dynastyIndex &&
            country.Current().endedYear < 0;
    }

    private static void RefreshMandateRound(RestorationMandate mandate)
    {
        foreach (RestorationMandateRound round in mandate.rounds)
        {
            if (round.endedYear >= 0 || round.members.Count == 0) continue;
            int lastEnd = -1;
            bool alive = false, unknown = false;
            foreach (string key in round.members)
            {
                if (!_mandateStages.TryGetValue(key, out RestorationMandateStage stage)) { unknown = true; continue; }
                round.stable = Math.Max(round.stable, stage.Stable());
                round.emperor |= stage.emperor;
                round.legacy |= stage.legacy;
                if (StageSurvives(stage)) { alive = true; continue; }
                if (!_countries.TryGetValue(stage.kingdomId, out CountryRecord country)) { unknown = true; continue; }
                int end = RestorationDynasty(country, stage.dynastyIndex)?.endedYear ?? -1;
                if (end < 0) unknown = true;
                else lastEnd = Math.Max(lastEnd, end);
            }
            if (alive || unknown || lastEnd < round.firstSuccessYear) continue;
            round.endedYear = lastEnd;
            round.deadline = round.legacy
                ? lastEnd + LineageRules.RESTORATION_BASE_TERM
                : RestorationMandateCore.Deadline(lastEnd, round.previousDeadline, round.stable,
                    lastEnd - round.firstSuccessYear, round.emperor, true);
            mandate.deadlineYear = round.deadline;
            mandate.provenance = round.legacy ? "LegacyRoundFallPlus50" : "ObservedRound";
            RequestChronicleFlush();
        }
    }

    private static void EndMandateStage(CountryRecord country, DynastyRecord dynasty)
    {
        if (country == null || dynasty == null) return;
        RestorationClaim claim = country.restoration;
        if (claim != null && claim.claimedDynastyIndex == dynasty.index)
        {
            if (claim.status == RestorationStatus.Confirmed)
            {
                RestorationMandate mandate = MandateOf(country.kingdomId, dynasty.index);
                if (mandate != null) RefreshMandateRound(mandate);
            }
            return;
        }
        if (HasRestorationTerminalKind(dynasty)) MandateOf(country.kingdomId, dynasty.index);
    }

    internal static bool RecordRestorationScale(long id, int index, RestorationScaleSample sample)
    {
        if (ReadOnly || !_world_ready || sample == null || !sample.Valid() ||
            !_countries.TryGetValue(id, out CountryRecord country)) return false;
        DynastyRecord dynasty = RestorationDynasty(country, index);
        if (dynasty == null || country.Current()?.index != index || dynasty.endedYear >= 0) return false;
        RestorationClaim claim = country.restoration;
        if (claim != null && claim.claimedDynastyIndex == index && claim.status != RestorationStatus.Confirmed) return false;
        RestorationMandateStage stage = MandateStage(country, dynasty);
        if (sample.year < stage.startYear || stage.samples.Count > 0 && sample.year <= stage.samples[stage.samples.Count - 1].year) return false;
        // 输入副本，避免调用者后续复用对象改变已冻结样本。
        stage.samples.Add(new RestorationScaleSample { year = sample.year, land = sample.land,
            worldLand = sample.worldLand, population = sample.population, worldPopulation = sample.worldPopulation });
        if (stage.samples.Count > LineageRules.RESTORATION_STABLE_YEARS + 1) stage.samples.RemoveAt(0);
        decimal stable = RestorationMandateCore.Stable(stage.samples);
        if (stable >= 0 && (stage.bestWindow.Count == 0 || stable > stage.Stable()))
            stage.bestWindow = new List<RestorationScaleSample>(stage.samples);
        RequestChronicleFlush();
        return true;
    }

    private static void RecordMandateImperial(long id, int index)
    {
        if (!_countries.TryGetValue(id, out CountryRecord country)) return;
        DynastyRecord dynasty = RestorationDynasty(country, index);
        if (dynasty == null) return;
        RestorationClaim claim = country.restoration;
        if (claim != null && claim.claimedDynastyIndex == index && claim.status != RestorationStatus.Confirmed) return;
        MandateStage(country, dynasty).emperor = true;
        RequestChronicleFlush();
    }

    private static void LoadRestorationMandates(LedgerFileDto dto)
    {
        if (dto.restorationMandateStages != null)
            foreach (RestorationMandateStage stage in dto.restorationMandateStages)
            {
                if (stage == null || stage.kingdomId < 0 || stage.dynastyIndex <= 0) continue;
                stage.samples ??= new List<RestorationScaleSample>();
                stage.bestWindow ??= new List<RestorationScaleSample>();
                _mandateStages[stage.Key()] = stage;
            }
        if (dto.restorationMandates != null)
            foreach (RestorationMandate mandate in dto.restorationMandates)
            {
                if (mandate == null || mandate.rootKingdomId < 0 || mandate.rootDynastyIndex <= 0) continue;
                mandate.rounds ??= new List<RestorationMandateRound>();
                foreach (RestorationMandateRound round in mandate.rounds) round.members ??= new List<string>();
                _mandates[mandate.Key()] = mandate;
            }
        // 老档不复算历史轮序；只将仍存续的已证成功者纳入缺证的进行中轮。
        foreach (CountryRecord country in _countries.Values)
        {
            foreach (DynastyRecord dynasty in country.dynasties)
                if (dynasty != null) MandateStage(country, dynasty);
            RestorationClaim claim = country.restoration;
            if (claim?.status == RestorationStatus.Confirmed && country.Current()?.index == claim.claimedDynastyIndex && !country.HasEnded())
            {
                string key = country.kingdomId + "|" + claim.claimedDynastyIndex;
                RestorationMandate mandate = MandateOf(claim.sourceKingdomId, claim.sourceDynastyIndex);
                bool known = mandate != null && mandate.rounds.Exists(r => r.members.Contains(key));
                if (!known) ConfirmMandateSuccess(country, claim.confirmedYear, true);
            }
        }
        foreach (CountryRecord country in _countries.Values)
        {
            foreach (DynastyRecord dynasty in country.dynasties)
                if (HasRestorationTerminalKind(dynasty)) MandateOf(country.kingdomId, dynasty.index);
            RestorationClaim claim = country.restoration;
            DynastyRecord ended = claim?.status == RestorationStatus.Confirmed
                ? RestorationDynasty(country, claim.claimedDynastyIndex) : null;
            // 国仍在而已换朝，原成功承统阶段同样已经终结。
            if (ended != null && ended.endedYear >= 0)
            {
                RestorationMandate mandate = MandateOf(country.kingdomId, ended.index);
                // 旧档缺轮序只迁移窗口，不把并行历史排成二兴三兴。
                if (mandate != null && mandate.rounds.Count == 0) MigrateMandateFall(mandate, ended.endedYear);
            }
        }
    }

    private static void MigrateMandateFall(RestorationMandate mandate, int year)
    {
        if (year < mandate.migrationFallYear) return;
        mandate.migrationFallYear = year;
        mandate.deadlineYear = year + LineageRules.RESTORATION_BASE_TERM;
        mandate.provenance = "LegacyFallPlus50";
    }
}
