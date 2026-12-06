using System;
using System.Collections.Generic;

namespace Chinese_Name.debug;

internal static class RestorationUnionStage
{
    internal const string DecisionFrozen = "DecisionFrozen";
    internal const string Prepared = "Prepared";
    internal const string WarActive = "WarActive";
    internal const string CitiesTransferred = "CitiesTransferred";
    internal const string WarPurposesClosed = "WarPurposesClosed";
    internal const string LoserEnded = "LoserEnded";
    internal const string Completed = "Completed";
}

internal static class RestorationUnionMode
{
    internal const string Wait = "Wait";
    internal const string Appeasement = "Appeasement";
    internal const string Ordinary = "Ordinary";
    internal const string Comprehensive = "Comprehensive";
}

internal static class RestorationUnionOutcome
{
    internal const string Union = "Union";
    internal const string ThirdPartyExcluded = "ThirdPartyExcluded";
    internal const string Invalidated = "Invalidated";
    internal const string Unknown = "Unknown";
}

internal sealed class RestorationUnionDecision
{
    public long rootKingdomId = -1L;
    public int rootDynastyIndex;
    public long firstKingdomId = -1L;
    public int firstDynastyIndex;
    public long secondKingdomId = -1L;
    public int secondDynastyIndex;
    public int year = -1;
    public string mode = RestorationUnionMode.Ordinary;
    public long firstPowerMillion = -1L;
    public long secondPowerMillion = -1L;
    public long preparedFirstPowerMillion = -1L;
    public long preparedSecondPowerMillion = -1L;
    public bool powerKnown;
    public int acceptanceRoll = -1;
    public int acceptanceThreshold = -1;
    public bool accepted;
    public int routeRoll = -1;
    public int cooldownUntil = -1;
    public bool forcedPeaceCooldown;
}

internal sealed class RestorationUnionTransaction
{
    public long transactionId = -1L;
    public RestorationUnionDecision decision = new RestorationUnionDecision();
    public long warId = -1L;
    public string stage = RestorationUnionStage.DecisionFrozen;
    public string outcome = string.Empty;
    public string terminalReason = string.Empty;
    public int startedYear = -1;
    public int updatedYear = -1;
    public int resolvedYear = -1;
    public long winnerKingdomId = -1L;
    public int winnerDynastyIndex;
    public long loserKingdomId = -1L;
    public int loserDynastyIndex;
    public long lastKingId = -1L;
    public string lastKingName = string.Empty;
    public bool lastKingFrozen;
    public bool imperialPurposeObserved;
    public List<long> frozenCityIds = new List<long>();
    public List<long> transferredCityIds = new List<long>();
    public long lastCityId = -1L;
    public long lastCityPriorKingdomId = -1L;
    public long lastCityNewKingdomId = -1L;
    public long lastCityCapturerKingdomId = -1L;
    public int lastCityRemainingPriorCities = -1;
    public bool lastCityEvidenceKnown;
    internal bool IsTerminal => stage == RestorationUnionStage.Completed;
}

internal readonly struct RestorationUnionFact
{
    internal readonly long RootKingdomId;
    internal readonly int RootDynastyIndex;
    internal readonly long WinnerKingdomId;
    internal readonly int WinnerDynastyIndex;
    internal readonly long LoserKingdomId;
    internal readonly int LoserDynastyIndex;
    internal readonly int Year;
    internal readonly long WarId;
    internal readonly string Mode;
    internal readonly string Outcome;

    internal RestorationUnionFact(RestorationUnionTransaction transaction)
    {
        RootKingdomId = transaction.decision.rootKingdomId;
        RootDynastyIndex = transaction.decision.rootDynastyIndex;
        WinnerKingdomId = transaction.winnerKingdomId;
        WinnerDynastyIndex = transaction.winnerDynastyIndex;
        LoserKingdomId = transaction.loserKingdomId;
        LoserDynastyIndex = transaction.loserDynastyIndex;
        Year = transaction.resolvedYear;
        WarId = transaction.warId;
        Mode = transaction.decision.mode ?? string.Empty;
        Outcome = transaction.outcome ?? string.Empty;
    }
}

internal static partial class LineageLedger
{
    private static List<RestorationUnionTransaction> _restorationUnionTransactions = new List<RestorationUnionTransaction>();
    private static long _nextRestorationUnionTransactionId = 1L;

    internal static void ResetRestorationUnions()
    {
        _restorationUnionTransactions = new List<RestorationUnionTransaction>();
        _nextRestorationUnionTransactionId = 1L;
    }

    internal static IReadOnlyList<RestorationUnionTransaction> ReadRestorationUnionTransactions() => SnapshotRestorationUnions();

    internal static IReadOnlyList<RestorationUnionTransaction> SnapshotRestorationUnions()
    {
        var result = new List<RestorationUnionTransaction>();
        foreach (RestorationUnionTransaction item in _restorationUnionTransactions)
            if (item != null) result.Add(Clone(item));
        return result;
    }

    internal static void LoadRestorationUnions(List<RestorationUnionTransaction> values)
    {
        ResetRestorationUnions();
        if (values == null) return;
        foreach (RestorationUnionTransaction item in values)
        {
            if (item == null || item.transactionId < 0L || item.decision == null) continue;
            if (item.frozenCityIds == null) item.frozenCityIds = new List<long>();
            if (item.transferredCityIds == null) item.transferredCityIds = new List<long>();
            _restorationUnionTransactions.Add(Clone(item));
            if (item.transactionId >= _nextRestorationUnionTransactionId)
                _nextRestorationUnionTransactionId = item.transactionId + 1L;
        }
    }

    internal static bool TryFreezeRestorationUnionDecision(
        long rootKingdomId, int rootDynastyIndex, long firstKingdomId, int firstDynastyIndex,
        long secondKingdomId, int secondDynastyIndex, int year, string mode,
        long firstPowerMillion, long secondPowerMillion, bool powerKnown,
        int acceptanceRoll, int acceptanceThreshold, bool accepted, out long transactionId, int routeRoll = -1)
    {
        transactionId = -1L;
        if (ReadOnly || !_world_ready || rootKingdomId < 0L || rootDynastyIndex <= 0 ||
            firstKingdomId < 0L || secondKingdomId < 0L || firstKingdomId == secondKingdomId ||
            firstDynastyIndex <= 0 || secondDynastyIndex <= 0 || year < 0 || string.IsNullOrEmpty(mode)) return false;
        if (mode != RestorationUnionMode.Wait && mode != RestorationUnionMode.Appeasement &&
            mode != RestorationUnionMode.Ordinary && mode != RestorationUnionMode.Comprehensive) return false;
        bool mayRecruit = mode == RestorationUnionMode.Wait || mode == RestorationUnionMode.Appeasement;
        if (!_countries.TryGetValue(firstKingdomId, out CountryRecord firstCountry) ||
            !_countries.TryGetValue(secondKingdomId, out CountryRecord secondCountry) ||
            !IsValidUnionBranch(firstCountry, firstDynastyIndex, mayRecruit) ||
            !IsValidUnionBranch(secondCountry, secondDynastyIndex, mayRecruit) ||
            !TryReadRestorationRoot(firstCountry.restoration.status == RestorationStatus.Confirmed ? firstKingdomId : firstCountry.restoration.sourceKingdomId,
                firstCountry.restoration.status == RestorationStatus.Confirmed ? firstDynastyIndex : firstCountry.restoration.sourceDynastyIndex, out RestorationRootIdentity firstRoot) ||
            !TryReadRestorationRoot(secondCountry.restoration.status == RestorationStatus.Confirmed ? secondKingdomId : secondCountry.restoration.sourceKingdomId,
                secondCountry.restoration.status == RestorationStatus.Confirmed ? secondDynastyIndex : secondCountry.restoration.sourceDynastyIndex, out RestorationRootIdentity secondRoot) ||
            !firstRoot.Known || !secondRoot.Known || firstRoot.RootKingdomId != rootKingdomId ||
            firstRoot.RootDynastyIndex != rootDynastyIndex || secondRoot.RootKingdomId != rootKingdomId ||
            secondRoot.RootDynastyIndex != rootDynastyIndex) return false;
        if (mode == RestorationUnionMode.Appeasement && firstCountry.restoration.status != RestorationStatus.Confirmed) return false;
        if (firstCountry.restoration.status != RestorationStatus.Confirmed && secondCountry.restoration.status != RestorationStatus.Confirmed) return false;
        foreach (RestorationUnionTransaction existing in _restorationUnionTransactions)
        {
            if (existing?.decision == null) continue;
            bool sameRoot = existing.decision.rootKingdomId == rootKingdomId && existing.decision.rootDynastyIndex == rootDynastyIndex;
            bool samePair = sameRoot && SamePair(existing.decision, firstKingdomId, firstDynastyIndex, secondKingdomId, secondDynastyIndex);
            if (year < existing.decision.year) return false;
            if (samePair && existing.decision.year == year)
            {
                transactionId = existing.transactionId;
                return true;
            }
            if (sameRoot && year >= existing.decision.year && year - existing.decision.year < 5) return false;
            if (samePair && year < existing.decision.cooldownUntil) return false;
            if (!existing.IsTerminal && (HasParty(existing, firstKingdomId) || HasParty(existing, secondKingdomId))) return false;
        }
        if (mode == RestorationUnionMode.Wait ? accepted :
            !powerKnown || firstPowerMillion <= secondPowerMillion || secondPowerMillion < 0L) return false;
        var item = new RestorationUnionTransaction {
            transactionId = _nextRestorationUnionTransactionId++,
            decision = new RestorationUnionDecision {
                rootKingdomId = rootKingdomId, rootDynastyIndex = rootDynastyIndex,
                firstKingdomId = firstKingdomId, firstDynastyIndex = firstDynastyIndex,
                secondKingdomId = secondKingdomId, secondDynastyIndex = secondDynastyIndex,
                year = year, mode = mode, firstPowerMillion = firstPowerMillion,
                secondPowerMillion = secondPowerMillion, powerKnown = powerKnown,
                acceptanceRoll = acceptanceRoll, acceptanceThreshold = acceptanceThreshold, accepted = accepted
                , routeRoll = routeRoll
            },
            updatedYear = year
        };
        _restorationUnionTransactions.Add(item);
        transactionId = item.transactionId;
        TouchUnion();
        return true;
    }

    internal static bool TryResolveRestorationUnionAcceptance(long transactionId, int year,
        long firstPowerMillion, long secondPowerMillion, int roll, int threshold)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) ||
            item.stage != RestorationUnionStage.DecisionFrozen || item.decision.mode != RestorationUnionMode.Appeasement ||
            item.decision.acceptanceRoll >= 0 || item.decision.acceptanceThreshold >= 0 || item.decision.accepted ||
            year <= item.decision.year || secondPowerMillion < 0L || firstPowerMillion <= secondPowerMillion ||
            roll < 0 || roll >= 100 || threshold < 5 || threshold > 90) return false;
        item.decision.acceptanceRoll = roll;
        item.decision.acceptanceThreshold = threshold;
        item.decision.accepted = roll < threshold;
        item.updatedYear = year;
        TouchUnion();
        return true;
    }

    internal static bool TryBeginRestorationUnion(long transactionId, long warId, int year, IReadOnlyList<long> cityIds)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) || warId < 0L || year < 0 ||
            !item.decision.accepted ||
            (item.decision.mode != RestorationUnionMode.Ordinary && item.decision.mode != RestorationUnionMode.Comprehensive)) return false;
        if (item.stage != RestorationUnionStage.DecisionFrozen)
            return item.stage == RestorationUnionStage.WarActive && item.warId == warId;
        item.warId = warId; item.startedYear = year; item.updatedYear = year;
        item.stage = RestorationUnionStage.WarActive; CopyIds(item.frozenCityIds, cityIds); TouchUnion(); return true;
    }

    internal static bool TryPrepareRestorationUnionAppeasement(long transactionId, int year,
        long firstPowerMillion, long secondPowerMillion, IReadOnlyList<long> cityIds)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) || year < 0 || !item.decision.accepted ||
            item.decision.mode != RestorationUnionMode.Appeasement || firstPowerMillion < 0L || secondPowerMillion < 0L ||
            firstPowerMillion <= secondPowerMillion) return false;
        if (item.stage == RestorationUnionStage.Prepared)
            return item.decision.preparedFirstPowerMillion == firstPowerMillion && item.decision.preparedSecondPowerMillion == secondPowerMillion &&
                SameIds(item.frozenCityIds, cityIds);
        if (item.stage != RestorationUnionStage.DecisionFrozen) return false;
        long winnerKingdomId = item.decision.firstKingdomId;
        long loserKingdomId = item.decision.secondKingdomId;
        int winnerDynastyIndex = item.decision.firstDynastyIndex;
        int loserDynastyIndex = item.decision.secondDynastyIndex;
        var frozenCities = new List<long>();
        CopyIds(frozenCities, cityIds);
        if (frozenCities.Count == 0) return false;
        item.decision.preparedFirstPowerMillion = firstPowerMillion;
        item.decision.preparedSecondPowerMillion = secondPowerMillion;
        item.winnerKingdomId = winnerKingdomId;
        item.loserKingdomId = loserKingdomId;
        item.winnerDynastyIndex = winnerDynastyIndex;
        item.loserDynastyIndex = loserDynastyIndex;
        item.frozenCityIds = frozenCities;
        item.startedYear = year; item.updatedYear = year; item.stage = RestorationUnionStage.Prepared;
        TouchUnion(); return true;
    }

    internal static bool TryMarkRestorationUnionTransferred(long transactionId, long cityId, int year)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) || cityId < 0L || year < 0 ||
            (item.stage != RestorationUnionStage.Prepared && item.stage != RestorationUnionStage.CitiesTransferred)) return false;
        if (!item.frozenCityIds.Contains(cityId)) return false;
        if (item.transferredCityIds.Contains(cityId)) return true;
        item.transferredCityIds.Add(cityId);
        if (item.transferredCityIds.Count == item.frozenCityIds.Count)
            item.stage = RestorationUnionStage.CitiesTransferred;
        item.updatedYear = year; TouchUnion(); return true;
    }

    internal static bool TryFreezeRestorationUnionLastKing(long transactionId, long kingdomId,
        long kingId, string kingName, int year)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) || item.IsTerminal || year < 0 ||
            !IsBound(item, kingdomId) || kingId < -1L || kingName == null) return false;
        if (item.lastKingFrozen) return item.lastKingId == kingId && item.lastKingName == kingName;
        item.lastKingId = kingId; item.lastKingName = kingName; item.lastKingFrozen = true;
        item.updatedYear = year; TouchUnion(); return true;
    }

    internal static bool TryObserveRestorationUnionImperialPurpose(long transactionId, int year)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) || item.IsTerminal || year < 0) return false;
        if (item.imperialPurposeObserved) return false;
        item.imperialPurposeObserved = true;
        item.updatedYear = year;
        TouchUnion();
        return true;
    }

    internal static bool TryReadRestorationUnionTransaction(long transactionId, out RestorationUnionTransaction result)
    {
        if (TryGetUnion(transactionId, out RestorationUnionTransaction item))
        {
            result = Clone(item);
            return true;
        }
        result = null;
        return false;
    }

    internal static bool TrySetRestorationUnionMode(long transactionId, string mode, int year)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) || string.IsNullOrEmpty(mode) || year < 0) return false;
        if (item.decision.mode == mode) return true;
        if (item.stage != RestorationUnionStage.WarActive || item.startedYear < 0 || year - item.startedYear < 10 ||
            item.decision.mode != RestorationUnionMode.Ordinary || mode != RestorationUnionMode.Comprehensive) return false;
        item.decision.mode = mode; item.updatedYear = year; TouchUnion(); return true;
    }

    internal static bool TryObserveRestorationUnionCityTransfer(long transactionId, long cityId, long priorKingdomId,
        long newKingdomId, int remainingPriorCities, long capturerKingdomId, bool isCapture,
        bool finalRemovalEvidenceKnown, int year)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) || cityId < 0L || year < 0 ||
            priorKingdomId < 0L || newKingdomId < 0L || remainingPriorCities < 0) return false;
        if (item.IsTerminal) return item.lastCityEvidenceKnown && item.lastCityId == cityId;
        if (item.stage != RestorationUnionStage.WarActive && item.stage != RestorationUnionStage.Prepared &&
            item.stage != RestorationUnionStage.CitiesTransferred) return false;
        if (item.lastCityEvidenceKnown)
            return finalRemovalEvidenceKnown && item.lastCityId == cityId &&
                item.lastCityPriorKingdomId == priorKingdomId && item.lastCityNewKingdomId == newKingdomId &&
                item.lastCityCapturerKingdomId == capturerKingdomId && item.lastCityRemainingPriorCities == remainingPriorCities;
        bool alreadyTransferred = item.transferredCityIds.Contains(cityId);
        if (alreadyTransferred && !finalRemovalEvidenceKnown) return true;
        if (!item.transferredCityIds.Contains(cityId)) item.transferredCityIds.Add(cityId);
        item.updatedYear = year;
        if (!finalRemovalEvidenceKnown)
        {
            TouchUnion();
            return true;
        }
        item.lastCityEvidenceKnown = true; item.lastCityId = cityId; item.lastCityPriorKingdomId = priorKingdomId;
        item.lastCityNewKingdomId = newKingdomId; item.lastCityCapturerKingdomId = capturerKingdomId;
        item.lastCityRemainingPriorCities = remainingPriorCities;
        bool validLastCity = isCapture && remainingPriorCities == 0 && IsBound(item, priorKingdomId) &&
            IsBound(item, newKingdomId) && priorKingdomId != newKingdomId && capturerKingdomId == newKingdomId;
        if (!validLastCity)
        {
            bool thirdParty = isCapture && remainingPriorCities == 0 && IsBound(item, priorKingdomId) &&
                (!IsBound(item, newKingdomId) || !IsBound(item, capturerKingdomId) || capturerKingdomId != newKingdomId);
            item.outcome = thirdParty ? RestorationUnionOutcome.ThirdPartyExcluded : RestorationUnionOutcome.Unknown;
            item.terminalReason = thirdParty ? "ThirdPartyCaptured" : "LastCityEvidenceDoesNotProveMainPartyCapture";
            item.stage = RestorationUnionStage.Completed;
            item.resolvedYear = year;
            item.updatedYear = year;
            item.decision.cooldownUntil = year + 5;
            item.decision.forcedPeaceCooldown = false;
            TouchUnion();
            return true;
        }
        item.winnerKingdomId = newKingdomId;
        item.loserKingdomId = priorKingdomId;
        item.winnerDynastyIndex = newKingdomId == item.decision.firstKingdomId ? item.decision.firstDynastyIndex : item.decision.secondDynastyIndex;
        item.loserDynastyIndex = priorKingdomId == item.decision.firstKingdomId ? item.decision.firstDynastyIndex : item.decision.secondDynastyIndex;
        item.stage = RestorationUnionStage.CitiesTransferred; TouchUnion(); return true;
    }

    internal static bool TryObserveRestorationUnionCityTransfer(long transactionId, long cityId, long priorKingdomId,
        long newKingdomId, int remainingPriorCities, long capturerKingdomId, int year)
    {
        return TryObserveRestorationUnionCityTransfer(transactionId, cityId, priorKingdomId, newKingdomId,
            remainingPriorCities, capturerKingdomId, true, true, year);
    }

    internal static bool TryAdvanceRestorationUnion(long transactionId, string expectedStage, string nextStage, int year)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) || year < 0 || string.IsNullOrEmpty(expectedStage) || string.IsNullOrEmpty(nextStage)) return false;
        if (item.stage == nextStage) return true;
        if (item.stage != expectedStage || !ValidTransition(expectedStage, nextStage) ||
            nextStage == RestorationUnionStage.Completed ||
            (nextStage == RestorationUnionStage.CitiesTransferred &&
             (item.frozenCityIds.Count == 0 || item.transferredCityIds.Count != item.frozenCityIds.Count))) return false;
        item.stage = nextStage; item.updatedYear = year; TouchUnion(); return true;
    }

    internal static bool TryCloseRestorationUnionWarPurpose(long transactionId, int year) =>
        TryAdvanceRestorationUnion(transactionId, RestorationUnionStage.CitiesTransferred, RestorationUnionStage.WarPurposesClosed, year);

    internal static bool TryCompleteRestorationUnion(long transactionId, int year, long winnerKingdomId, long loserKingdomId, string outcome, string reason)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) || year < 0 || winnerKingdomId < 0L || loserKingdomId < 0L || winnerKingdomId == loserKingdomId || string.IsNullOrEmpty(outcome)) return false;
        if (item.IsTerminal) return item.winnerKingdomId == winnerKingdomId && item.loserKingdomId == loserKingdomId && item.outcome == outcome;
        if (item.stage != RestorationUnionStage.LoserEnded || outcome != RestorationUnionOutcome.Union ||
            item.winnerKingdomId != winnerKingdomId || item.loserKingdomId != loserKingdomId) return false;
        if (!IsBound(item, winnerKingdomId) || !IsBound(item, loserKingdomId)) return false;
        if (item.lastCityEvidenceKnown && (item.lastCityPriorKingdomId != loserKingdomId || item.lastCityCapturerKingdomId != winnerKingdomId || item.lastCityRemainingPriorCities != 0)) return false;
        item.outcome = outcome;
        item.terminalReason = reason ?? string.Empty; item.resolvedYear = year; item.updatedYear = year; item.stage = RestorationUnionStage.Completed; TouchUnion(); return true;
    }

    internal static bool TryTerminateRestorationUnion(long transactionId, int year, string outcome,
        string reason, bool forcedPeace)
    {
        if (!TryGetUnion(transactionId, out RestorationUnionTransaction item) || year < 0 || string.IsNullOrEmpty(outcome)) return false;
        if (item.IsTerminal) return item.outcome == outcome && item.terminalReason == (reason ?? string.Empty);
        if (outcome == RestorationUnionOutcome.Union) return false;
        if (outcome != RestorationUnionOutcome.Invalidated && outcome != RestorationUnionOutcome.Unknown &&
            outcome != RestorationUnionOutcome.ThirdPartyExcluded) return false;
        item.outcome = outcome; item.terminalReason = reason ?? string.Empty; item.resolvedYear = year;
        item.updatedYear = year; item.decision.forcedPeaceCooldown = forcedPeace;
        item.decision.cooldownUntil = year + (forcedPeace ? 10 : 5);
        item.stage = RestorationUnionStage.Completed; TouchUnion(); return true;
    }

    internal static bool TryReadActiveRestorationUnionForWar(long warId, out RestorationUnionTransaction result)
    {
        for (int i = 0; i < _restorationUnionTransactions.Count; i++)
        {
            RestorationUnionTransaction item = _restorationUnionTransactions[i];
            if (item != null && item.warId == warId && !item.IsTerminal) { result = Clone(item); return true; }
        }
        result = null; return false;
    }

    internal static bool TryReadActiveRestorationUnionForKingdom(long kingdomId, out RestorationUnionTransaction result)
    {
        for (int i = 0; i < _restorationUnionTransactions.Count; i++)
        {
            RestorationUnionTransaction item = _restorationUnionTransactions[i];
            if (item != null && !item.IsTerminal && (item.decision.firstKingdomId == kingdomId || item.decision.secondKingdomId == kingdomId)) { result = Clone(item); return true; }
        }
        result = null; return false;
    }

    internal static IReadOnlyList<RestorationUnionFact> ReadCompletedRestorationUnions(long rootKingdomId, int rootDynastyIndex)
    {
        var result = new List<RestorationUnionFact>();
        foreach (RestorationUnionTransaction item in _restorationUnionTransactions)
            if (item != null && item.IsTerminal && item.outcome == RestorationUnionOutcome.Union && item.decision.rootKingdomId == rootKingdomId && item.decision.rootDynastyIndex == rootDynastyIndex && item.winnerKingdomId >= 0L && item.loserKingdomId >= 0L && item.resolvedYear >= 0) result.Add(new RestorationUnionFact(item));
        return result;
    }

    internal static IReadOnlyList<RestorationUnionFact> ReadCompletedRestorationUnionsForWinner(long winnerKingdomId, int winnerDynastyIndex)
    {
        var result = new List<RestorationUnionFact>();
        foreach (RestorationUnionTransaction item in _restorationUnionTransactions)
            if (item != null && item.IsTerminal && item.outcome == RestorationUnionOutcome.Union &&
                item.winnerKingdomId == winnerKingdomId && item.winnerDynastyIndex == winnerDynastyIndex)
                result.Add(new RestorationUnionFact(item));
        return result;
    }

    private static bool TryGetUnion(long transactionId, out RestorationUnionTransaction item)
    {
        foreach (RestorationUnionTransaction candidate in _restorationUnionTransactions)
            if (candidate != null && candidate.transactionId == transactionId) { item = candidate; return true; }
        item = null; return false;
    }

    private static bool IsBound(RestorationUnionTransaction item, long kingdomId) =>
        kingdomId >= 0L && (item.decision.firstKingdomId == kingdomId || item.decision.secondKingdomId == kingdomId);

    private static bool HasParty(RestorationUnionTransaction item, long kingdomId) =>
        item.decision.firstKingdomId == kingdomId || item.decision.secondKingdomId == kingdomId;

    private static bool IsValidUnionBranch(CountryRecord country, int dynastyIndex, bool allowLegalUnformed)
    {
        if (country == null || country.HasEnded() || country.Current() is not DynastyRecord current ||
            current.index != dynastyIndex || current.endedYear >= 0 || country.restoration == null ||
            country.restoration.claimedDynastyIndex != dynastyIndex) return false;
        if (country.restoration.status == RestorationStatus.Confirmed) return true;
        if (!allowLegalUnformed || country.restoration.status != RestorationStatus.Claimed ||
            country.restoration.year < 0 || country.restoration.claimantId < 0 ||
            !_countries.TryGetValue(country.restoration.sourceKingdomId, out CountryRecord source)) return false;
        DynastyRecord sourceDynasty = RestorationDynasty(source, country.restoration.sourceDynastyIndex);
        return IsRestorableDynasty(source, sourceDynasty);
    }

    private static bool SamePair(RestorationUnionDecision item, long firstId, int firstIndex, long secondId, int secondIndex) =>
        (item.firstKingdomId == firstId && item.firstDynastyIndex == firstIndex && item.secondKingdomId == secondId && item.secondDynastyIndex == secondIndex) ||
        (item.firstKingdomId == secondId && item.firstDynastyIndex == secondIndex && item.secondKingdomId == firstId && item.secondDynastyIndex == firstIndex);

    private static bool ValidTransition(string current, string next) =>
        current == RestorationUnionStage.DecisionFrozen && next == RestorationUnionStage.Prepared ||
        current == RestorationUnionStage.Prepared && next == RestorationUnionStage.WarActive ||
        current == RestorationUnionStage.Prepared && next == RestorationUnionStage.CitiesTransferred ||
        current == RestorationUnionStage.WarActive && next == RestorationUnionStage.CitiesTransferred ||
        current == RestorationUnionStage.CitiesTransferred && next == RestorationUnionStage.WarPurposesClosed ||
        current == RestorationUnionStage.WarPurposesClosed && next == RestorationUnionStage.LoserEnded ||
        current == RestorationUnionStage.LoserEnded && next == RestorationUnionStage.Completed;

    private static void CopyIds(List<long> destination, IReadOnlyList<long> source)
    {
        destination.Clear(); if (source == null) return;
        for (int i = 0; i < source.Count; i++) if (source[i] >= 0L && !destination.Contains(source[i])) destination.Add(source[i]);
    }

    private static bool SameIds(IReadOnlyList<long> left, IReadOnlyList<long> right)
    {
        if (left == null || right == null || left.Count != right.Count) return false;
        var values = new HashSet<long>(left);
        if (values.Count != left.Count) return false;
        for (int i = 0; i < right.Count; i++) if (!values.Remove(right[i])) return false;
        return values.Count == 0;
    }

    private static RestorationUnionTransaction Clone(RestorationUnionTransaction source)
    {
        var copy = new RestorationUnionTransaction {
            transactionId = source.transactionId, warId = source.warId, stage = source.stage, outcome = source.outcome,
            terminalReason = source.terminalReason, startedYear = source.startedYear, updatedYear = source.updatedYear,
            resolvedYear = source.resolvedYear, winnerKingdomId = source.winnerKingdomId, winnerDynastyIndex = source.winnerDynastyIndex,
            loserKingdomId = source.loserKingdomId, loserDynastyIndex = source.loserDynastyIndex,
            lastCityId = source.lastCityId, lastCityPriorKingdomId = source.lastCityPriorKingdomId, lastCityNewKingdomId = source.lastCityNewKingdomId,
            lastCityCapturerKingdomId = source.lastCityCapturerKingdomId, lastCityRemainingPriorCities = source.lastCityRemainingPriorCities,
            lastCityEvidenceKnown = source.lastCityEvidenceKnown,
            lastKingId = source.lastKingId, lastKingName = source.lastKingName, lastKingFrozen = source.lastKingFrozen,
            imperialPurposeObserved = source.imperialPurposeObserved,
            decision = new RestorationUnionDecision {
                rootKingdomId = source.decision.rootKingdomId, rootDynastyIndex = source.decision.rootDynastyIndex,
                firstKingdomId = source.decision.firstKingdomId, firstDynastyIndex = source.decision.firstDynastyIndex,
                secondKingdomId = source.decision.secondKingdomId, secondDynastyIndex = source.decision.secondDynastyIndex,
                year = source.decision.year, mode = source.decision.mode, firstPowerMillion = source.decision.firstPowerMillion,
                secondPowerMillion = source.decision.secondPowerMillion, powerKnown = source.decision.powerKnown,
                preparedFirstPowerMillion = source.decision.preparedFirstPowerMillion,
                preparedSecondPowerMillion = source.decision.preparedSecondPowerMillion,
                acceptanceRoll = source.decision.acceptanceRoll, acceptanceThreshold = source.decision.acceptanceThreshold,
                accepted = source.decision.accepted, cooldownUntil = source.decision.cooldownUntil, forcedPeaceCooldown = source.decision.forcedPeaceCooldown
                , routeRoll = source.decision.routeRoll
            }
        };
        copy.frozenCityIds.AddRange(source.frozenCityIds ?? new List<long>()); copy.transferredCityIds.AddRange(source.transferredCityIds ?? new List<long>()); return copy;
    }

    private static void TouchUnion()
    {
        _historyRevision++; RequestChronicleFlush();
    }
}


