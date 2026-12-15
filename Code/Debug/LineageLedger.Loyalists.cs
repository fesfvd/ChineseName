using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal sealed class LoyalistCityFact
{
    public long cityId = -1, leaderId = -1, supportedActorId = -1;
    public int? troops;
    public bool alive, canFound, courtKin, oppositionKin, courtAppointment, oppositionAppointment, mobilized;
    public int commitment, participation, action, side;
    public long? courtScore, oppositionScore;
    public string supportReason, actionReason;
    public long governorId = -1, militaryOfficerId = -1, clashWinnerId = -1, clashLoserId = -1;
    public int? governorStance, officerStance, officerLoyalty, officeDisposition;
    public int initiatorOffice;
    public decimal? governorStrength, officerStrength;
    public bool clashSettled, clashExecuted, suppressedRevolt;
    public int? localCityLoyalty, governorLoyalty, evaluatedYear;
    public long? governorTargetId, officerTargetId;
    public LocalRevoltAuthorityInput? localAuthorityInput;
    public LocalRevoltAuthorityDecision? localAuthorityDecision;
    public string localTransferResult;
    public long? localSupportStrength;
}

internal sealed class MilitarySuccessionCase
{
    public long id = -1, coupId = -1, plotId = -1, kingdomId = -1, targetReignId = -1;
    public long courtActorId = -1, supportedActorId = -1, leaderId = -1, seedCityId = -1;
    public long capitalId = -1, rebelKingdomId = -1, warId = -1, resultingReignId = -1;
    public int dynastyIndex = -1, year = -1, settledYear = -1;
    public int? courtPrestige, oppositionPrestige;
    public bool courtTitle, oppositionTitle, planned, withinDynasty, closureObserved;
    public bool courtOccupied;
    public bool transferStarted;
    public int? localResponseYear, localSeedYear;
    public bool? localAllianceReviewed;
    public bool? localRestoration;
    public List<long> localPlotSupporterIds;
    public Dictionary<long, long> plotClans;
    public string result = string.Empty, newName = string.Empty, houseSurname = string.Empty;
    public List<long> originalCities = new List<long>();
    public List<long> capturedCities = new List<long>();
    public List<LoyalistCityFact> cities = new List<LoyalistCityFact>();
}

internal static partial class LineageLedger
{
    private static readonly List<MilitarySuccessionCase> _militarySuccessions = new List<MilitarySuccessionCase>();
    private static readonly List<MilitarySuccessionCase> _openMilitaryCases = new List<MilitarySuccessionCase>();
    private static long _nextMilitarySuccessionId = 1;

    internal static IEnumerable<MilitarySuccessionCase> MilitarySuccessions(long kingdomId) =>
        _militarySuccessions.FindAll(item => item.kingdomId == kingdomId);

    internal static MilitarySuccessionCase FindMilitarySuccessionByWar(long warId) =>
        warId < 0 ? null : _militarySuccessions.Find(item => item.warId == warId);

    internal static MilitarySuccessionCase FindMilitarySuccessionByCoup(long coupId) =>
        coupId < 0 ? null : _militarySuccessions.Find(item => item.coupId == coupId);

    // 活案清单供恢复遍历，以 ID 隔离失效的旧世界对象。
    internal static MilitarySuccessionCase[] PendingMilitarySuccessions()
    {
        _openMilitaryCases.RemoveAll(item => item.result.Length != 0 && item.result != "VictoryPendingTransfer");
        return _openMilitaryCases.ToArray();
    }

    internal static bool ControlsLocalMajority(MilitarySuccessionCase item, Func<long, bool> controls)
    {
        if (item.localRestoration == true || !item.capturedCities.Contains(item.capitalId) || !controls(item.capitalId)) return false;
        int controlled = 0;
        foreach (long cityId in item.originalCities)
            if (controls(cityId)) controlled++;
        return controlled >= 2 && controlled > item.originalCities.Count / 2;
    }

    internal static void AddMilitarySuccession(MilitarySuccessionCase item)
    {
        item.id = _nextMilitarySuccessionId++;
        _militarySuccessions.Add(item);
        _openMilitaryCases.Add(item);
        MarkMilitarySuccessionDirty();
    }

    internal static void MarkMilitarySuccessionDirty()
    {
        _historyRevision++;
        RequestChronicleFlush();
    }

    private static void ResetMilitarySuccessions()
    {
        _militarySuccessions.Clear();
        _openMilitaryCases.Clear();
        _nextMilitarySuccessionId = 1;
    }

    private static void LoadMilitarySuccessions(LedgerFileDto dto)
    {
        _nextMilitarySuccessionId = Math.Max(1, dto.nextMilitarySuccessionId);
        var ids = new HashSet<long>();
        foreach (MilitarySuccessionCase item in dto.militarySuccessions ?? new List<MilitarySuccessionCase>())
        {
            if (item == null || item.id < 1 || !ids.Add(item.id))
                throw new InvalidOperationException("地方争位案件身份失配");
            _militarySuccessions.Add(item);
            if (item.result.Length == 0 || item.result == "VictoryPendingTransfer") _openMilitaryCases.Add(item);
            _nextMilitarySuccessionId = Math.Max(_nextMilitarySuccessionId, item.id + 1);
        }
    }

    internal static string FreezeMilitaryDynastyName(Kingdom kingdom)
    {
        _countries.TryGetValue(kingdom.getID(), out CountryRecord country);
        return AccessionCoordinator.GenerateNewDynastyName(kingdom, country, null);
    }

    internal static bool MilitaryOwnsVacancy(Kingdom kingdom)
    {
        if (!WorldReady || ReadOnly || kingdom?.data == null || kingdom.king != null ||
            !TryGetLastRecord(kingdom, out ReignRecord latest)) return false;
        return _openMilitaryCases.Exists(item => item.kingdomId == kingdom.getID() &&
            item.result == "VictoryPendingTransfer" && latest.endSource == MilitaryEndSource(item) &&
            World.world?.units?.get(item.supportedActorId)?.isAlive() == true);
    }

    internal static string MilitaryEndSource(MilitarySuccessionCase item) => "MilitarySuccession:" + item.id;

    internal static bool ApplyMilitaryTransfer(Kingdom kingdom, Actor successor, MilitarySuccessionCase item,
        ReignRecord latest, ICoupWorld world)
    {
        if (item.localRestoration == true || item.result != "VictoryPendingTransfer" || item.warId < 0 || !item.closureObserved ||
            !item.courtOccupied || item.settledYear < item.year ||
            (IsLocalRevoltCase(item.id) ? !item.capturedCities.Contains(item.capitalId) : item.capturedCities.Count < 2) ||
            successor?.data?.id != item.supportedActorId || !successor.isAlive() || successor.kingdom != kingdom)
            return false;
        bool installed = latest.militarySuccessionId == item.id && latest.toId == successor.getID() &&
            latest.reignEndYear < 0;
        if (!installed)
        {
            if (latest.reignId != item.targetReignId || latest.dynastyIndex != item.dynastyIndex ||
                (latest.reignEndYear >= 0 && latest.endSource != MilitaryEndSource(item))) return false;
            if (kingdom.king != null && kingdom.king.getID() != latest.toId && kingdom.king != successor) return false;
            if (latest.reignEndYear < 0)
                EndReignRecord(kingdom, latest, item.settledYear, ReignEndKind.Deposed, MilitaryEndSource(item));
            if (latest.endSource != MilitaryEndSource(item)) return false;
            if (kingdom.king != successor)
            {
                if (kingdom.king != null && !world.RemoveKing(kingdom)) return false;
                if (!world.InstallKing(kingdom, successor)) return false;
            }
            world.PrepareAccession(kingdom, successor);
            AccessionCoordinator.RecordAccession(kingdom, latest.toId, latest.toName, successor, false,
                pContext: AccessionContextBridge.Current.ForMilitary(item));
            if (!TryGetReigningRecord(kingdom, out latest) || latest.militarySuccessionId != item.id) return false;
        }
        if (kingdom.king != successor) return false;
        world.ApplyPolity(kingdom, successor, !item.withinDynasty);
        item.resultingReignId = latest.reignId;
        item.result = item.coupId >= 0 ? "Restored" : "Acceded";
        MarkMilitarySuccessionDirty();
        world.AnnounceAccession(kingdom);
        return true;
    }
}
