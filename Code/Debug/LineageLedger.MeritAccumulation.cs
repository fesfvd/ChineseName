using System;
using System.Collections.Generic;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>凌烟阁独立敕定条目（宪法 10.13.10，DTO v26）；与太庙两庑 templeMeritDecrees 完全隔离。</summary>
internal sealed class LingyanDecree
{
    public long actorId = -1L;
    public string actorName = string.Empty;
    public int action;   // 0=自动 1=赐入阁/定序 2=黜出阁
    public int wing;     // 0=自动 1=文治 2=武功
    public int rank;     // 0=自动顺排 1..24=指定席次
    public string note = string.Empty;
}

/// <summary>v25 及更早旧档升至 v26 时生成的一次性只读旧规迁移快照；绝不参与现行 60 分自动排名。</summary>
internal sealed class LegacyMeritSnapshot
{
    public long actorId = -1L;
    public string actorName = string.Empty;
    public int wing;
    public int ruleVersion = 1;
    public string summary = string.Empty;
}

/// <summary>凌烟阁自动正榜留史。只记录已实际观测到的入榜年份与最高席次。</summary>
internal sealed class LingyanHonorRecord
{
    public long actorId = -1L;
    public string actorName = string.Empty;
    public int firstYear = -1;
    public int bestRank = -1;
}

/// <summary>物理城市治绩状态账（DTO v26）：跨换任、易手、改朝与读档持续保存人口基线、恢复票据与木石高水位。</summary>
internal sealed class CityMeritState
{
    public long cityId = -1L;
    public string cityName = string.Empty;
    public bool baselineReady;
    public int lastYear = -1;
    public int lastPop;
    public long lastGovernorId = -1L;
    public long lastKingdomId = -1L;
    public int lastDynastyIndex = -1;
    public bool lastAtWar;
    public int lastCollectionVersion;
    public MeritCityMaterialState material = new MeritCityMaterialState();
    public List<MeritRecoveryTicket> recoveryTickets = new List<MeritRecoveryTicket>();
}

/// <summary>按（国、朝、人、城）聚合的文治累计项（人口势差 N 与木石保障 G）。</summary>
internal sealed class CivilMeritEntry
{
    public long kingdomId = -1L;
    public int dynastyIndex = -1;
    public long actorId = -1L;
    public string actorName = string.Empty;
    public long cityId = -1L;
    public string cityName = string.Empty;
    public double popScore;
    public double materialScore; // 固定 5*Δu 落盘单位；评分换算不回写。
    public bool hasNegativePop;
    public int segments;
    public int trackedStartYear = -1;
    public bool hasUntrackedGap;
    public MeritCoverageIssue coverageIssues;
    public int meritCollectionVersion;
    public List<MeritObservationSpan> observedSpans = new List<MeritObservationSpan>();
}

internal sealed class SiegeTermShare
{
    public long generalshipId = -1L;
    public long actorId = -1L;
    public string actorName = string.Empty;
    public long kingdomId = -1L;
    public int dynastyIndex = -1;
    public double share;
}

/// <summary>一次经确认的成功攻城份额结算记录（DTO v26，总额守恒 1.0 含无归属权重）。</summary>
internal sealed class SiegeCreditRecord
{
    public long id = -1L;
    public int year = -1;
    public long cityId = -1L;
    public string cityName = string.Empty;
    public long defenderKingdomId = -1L;
    public long winnerKingdomId = -1L;
    public List<long> warIds = new List<long>();
    public double unattributedShare;
    public bool observedForSuppression29;
    public List<SiegeTermShare> contributions = new List<SiegeTermShare>();
}

internal static partial class LineageLedger
{
    private struct SiegePresenceSample
    {
        public long generalshipId;
        public long actorId;
        public string actorName;
        public long kingdomId;
        public int dynastyIndex;
        public bool attributed;
    }

    private sealed class ActiveSiegeEpisode
    {
        public long cityId = -1L;
        public long defenderKingdomId = -1L;
        public long attackerId = -1L;
        public bool failed;
        public bool hasObservedProgress;
        public float lastObservedTicks;
        public DefenseParticipation29 defense29 = new DefenseParticipation29();
        public Dictionary<long, double> termWeights = new Dictionary<long, double>();
        public Dictionary<long, SiegeTermShare> termMeta = new Dictionary<long, SiegeTermShare>();
        public double unattributedWeight;
        public readonly Dictionary<long, SiegePresenceSample> tickPresence = new Dictionary<long, SiegePresenceSample>();
    }

    private static int _meritTrackingStartYear = -1;
    private static long _nextSiegeId = 1L;
    private static readonly List<CityMeritState> _cityMeritStates = new List<CityMeritState>();
    private static readonly Dictionary<long, CityMeritState> _cityMeritById = new Dictionary<long, CityMeritState>();
    private static readonly List<CivilMeritEntry> _civilMeritEntries = new List<CivilMeritEntry>();
    private static readonly Dictionary<string, CivilMeritEntry> _civilMeritByKey = new Dictionary<string, CivilMeritEntry>();
    private static readonly List<SiegeCreditRecord> _siegeCredits = new List<SiegeCreditRecord>();
    private static readonly Dictionary<long, List<int>> _siegesByActor = new();
    private static readonly List<string> _siegeDedupeKeys = new List<string>();
    private static readonly HashSet<string> _siegeDedupeKeySet = new HashSet<string>();
    private static readonly List<long> _strictKillVictimIds = new List<long>();
    private static readonly HashSet<long> _strictKillVictimSet = new HashSet<long>();

    // 运行期攻城过程态（不落盘；世界切换或 Reset 时清空）
    private static readonly Dictionary<long, ActiveSiegeEpisode> _activeSieges = new Dictionary<long, ActiveSiegeEpisode>();
    private static readonly HashSet<long> _committingSiegeCities = new HashSet<long>();
    private sealed class CityMeritBoundary
    {
        internal int depth;
    }
    private static readonly Dictionary<long, CityMeritBoundary> _cityMeritBoundaries = new Dictionary<long, CityMeritBoundary>();

    public static int MeritTrackingStartYear { get { return _meritTrackingStartYear; } }

    private static void ResetMeritAccumulation()
    {
        _meritTrackingStartYear = -1;
        _nextSiegeId = 1L;
        _cityMeritStates.Clear();
        _cityMeritById.Clear();
        _civilMeritEntries.Clear();
        _civilMeritByKey.Clear();
        _siegeCredits.Clear();
        _siegesByActor.Clear();
        _siegeDedupeKeys.Clear();
        _siegeDedupeKeySet.Clear();
        _strictKillVictimIds.Clear();
        _strictKillVictimSet.Clear();
        _activeSieges.Clear();
        _committingSiegeCities.Clear();
        _cityMeritBoundaries.Clear();
        ResetMeritHealth();
    }

    private static void LoadMeritAccumulation(LedgerFileDto data)
    {
        if (data == null) return;
        _meritTrackingStartYear = data.meritTrackingStartYear;
        _nextSiegeId = Math.Max(1L, data.nextSiegeId);
        LoadMeritHealth(data.meritCollectionIssues);

        if (data.cityMeritStates != null)
        {
            foreach (CityMeritState st in data.cityMeritStates)
            {
                if (st == null || st.cityId < 0L || _cityMeritById.ContainsKey(st.cityId)) continue;
                if (st.material == null) st.material = new MeritCityMaterialState();
                if (st.material.streak == null) st.material.streak = new List<double>();
                if (st.recoveryTickets == null) st.recoveryTickets = new List<MeritRecoveryTicket>();
                _cityMeritStates.Add(st);
                _cityMeritById[st.cityId] = st;
            }
        }

        if (data.civilMeritEntries != null)
        {
            foreach (CivilMeritEntry entry in data.civilMeritEntries)
            {
                if (entry == null || entry.actorId < 0L || entry.kingdomId < 0L || entry.cityId < 0L) continue;
                string key = CivilMeritKey(entry.kingdomId, entry.dynastyIndex, entry.actorId, entry.cityId);
                if (_civilMeritByKey.ContainsKey(key)) continue;
                if (entry.observedSpans == null) entry.observedSpans = new List<MeritObservationSpan>();
                _civilMeritEntries.Add(entry);
                _civilMeritByKey[key] = entry;
            }
        }

        if (data.siegeCredits != null)
        {
            foreach (SiegeCreditRecord s in data.siegeCredits)
            {
                if (s == null || s.cityId < 0L) continue;
                if (s.id < 0L) s.id = _nextSiegeId++;
                if (s.id >= _nextSiegeId) _nextSiegeId = checked(s.id + 1L);
                if (s.warIds == null) s.warIds = new List<long>();
                if (s.contributions == null) s.contributions = new List<SiegeTermShare>();
                AddSiegeCredit(s);
            }
        }

        if (data.siegeDedupeKeys != null)
        {
            foreach (string key in data.siegeDedupeKeys)
            {
                if (string.IsNullOrEmpty(key) || !_siegeDedupeKeySet.Add(key)) continue;
                _siegeDedupeKeys.Add(key);
            }
        }

        if (data.strictKillVictimIds != null)
        {
            foreach (long vid in data.strictKillVictimIds)
            {
                if (vid < 0L || !_strictKillVictimSet.Add(vid)) continue;
                _strictKillVictimIds.Add(vid);
            }
        }
    }

    /// <summary>v25 及更早旧档升至 v26 时，对可复现的旧规功臣结果生成一次性只读快照。</summary>
    private static void MigrateLegacyMeritSnapshots(int pLoadedVersion)
    {
        if (pLoadedVersion <= 0 || pLoadedVersion >= 26) return;
        int currentYear = Date.getCurrentYear();
        foreach (CountryRecord country in _countries.Values)
        {
            if (country == null || country.dynasties == null) continue;
            KingdomLedger ledger;
            _kingdoms.TryGetValue(country.kingdomId, out ledger);
            var polities = PolitiesOf(country.kingdomId);
            foreach (DynastyRecord dynasty in country.dynasties)
            {
                if (dynasty == null || dynasty.index <= 0) continue;
                if (dynasty.legacyMeritSnapshots == null) dynasty.legacyMeritSnapshots = new List<LegacyMeritSnapshot>();
                if (dynasty.legacyMeritSnapshots.Count > 0) continue;

                var source = new TempleHallSource
                {
                    kingdomId = country.kingdomId,
                    readOnly = true,
                    ledger = ledger,
                    country = country,
                    graph = _graph,
                    polities = polities,
                    lordships = _lordships,
                    currentLords = new Dictionary<long, long>(),
                    clans = new List<ClanRecord>(_clans.Values),
                    chiefs = new List<ClanChiefTerm>(ClanChiefArchive.All()),
                    generalships = _generalships,
                    wars = _wars,
                    meritTrackingStartYear = -1
                };
                TempleHallReport temp = TempleHallReport.Build(source, dynasty.index, currentYear);
                if (!temp.available || temp.people.Count == 0) continue;
                List<MeritLegacyItem> legacy = MeritHallCore.EvaluateLegacySnapshot(temp.people);
                foreach (MeritLegacyItem item in legacy)
                {
                    dynasty.legacyMeritSnapshots.Add(new LegacyMeritSnapshot
                    {
                        actorId = item.actorId,
                        actorName = item.actorName ?? string.Empty,
                        wing = (int)item.wing,
                        ruleVersion = 1,
                        summary = item.summary ?? string.Empty
                    });
                }
            }
        }
    }

    public static List<CityMeritState> CopyCityMeritStates()
    {
        var copy = new List<CityMeritState>(_cityMeritStates.Count);
        foreach (CityMeritState s in _cityMeritStates)
        {
            var m = s.material ?? new MeritCityMaterialState();
            var c = new CityMeritState
            {
                cityId = s.cityId, cityName = s.cityName ?? string.Empty,
                baselineReady = s.baselineReady, lastYear = s.lastYear, lastPop = s.lastPop,
                lastGovernorId = s.lastGovernorId, lastKingdomId = s.lastKingdomId,
                lastDynastyIndex = s.lastDynastyIndex, lastAtWar = s.lastAtWar,
                lastCollectionVersion = s.lastCollectionVersion,
                material = new MeritCityMaterialState
                {
                    peakPopSeen = m.peakPopSeen, highWatermark = m.highWatermark,
                    initialized = m.initialized, streakGovernorId = m.streakGovernorId,
                    streakKingdomId = m.streakKingdomId, streakDynastyIndex = m.streakDynastyIndex,
                    lastSampleYear = m.lastSampleYear,
                    streak = m.streak != null ? new List<double>(m.streak) : new List<double>()
                }
            };
            if (s.recoveryTickets != null) foreach (MeritRecoveryTicket t in s.recoveryTickets)
                if (t != null) c.recoveryTickets.Add(new MeritRecoveryTicket
                { remaining = t.remaining, rate = t.rate, ruleVersion = t.ruleVersion });
            copy.Add(c);
        }
        return copy;
    }

    public static List<CivilMeritEntry> CopyCivilMeritEntries()
    {
        var copy = new List<CivilMeritEntry>(_civilMeritEntries.Count);
        foreach (CivilMeritEntry e in _civilMeritEntries)
        {
            var entryCopy = new CivilMeritEntry
            {
                kingdomId = e.kingdomId, dynastyIndex = e.dynastyIndex,
                actorId = e.actorId, actorName = e.actorName ?? string.Empty,
                cityId = e.cityId, cityName = e.cityName ?? string.Empty,
                popScore = e.popScore, materialScore = e.materialScore,
                hasNegativePop = e.hasNegativePop, segments = e.segments,
                trackedStartYear = e.trackedStartYear, hasUntrackedGap = e.hasUntrackedGap,
                coverageIssues = e.coverageIssues, meritCollectionVersion = e.meritCollectionVersion
            };
            if (e.observedSpans != null) foreach (MeritObservationSpan span in e.observedSpans)
                if (span != null) entryCopy.observedSpans.Add(new MeritObservationSpan { firstYear = span.firstYear, lastYear = span.lastYear });
            copy.Add(entryCopy);
        }
        return copy;
    }

    private static void AddSiegeCredit(SiegeCreditRecord siege)
    {
        int row = _siegeCredits.Count;
        _siegeCredits.Add(siege);
        foreach (SiegeTermShare share in siege.contributions)
        {
            if (share == null || share.actorId < 0) continue;
            if (!_siegesByActor.TryGetValue(share.actorId, out var rows))
                _siegesByActor.Add(share.actorId, rows = new List<int>());
            if (rows.Count == 0 || rows[rows.Count - 1] != row) rows.Add(row);
        }
    }

    // 多位入围者可能同攻一城。按账本行号合并，保留原始累加顺序和整场分功记录。
    private static IEnumerable<SiegeCreditRecord> SiegesForActors(HashSet<long> actors)
    {
        var rows = new SortedSet<int>();
        foreach (long actor in actors)
            if (_siegesByActor.TryGetValue(actor, out var matches)) rows.UnionWith(matches);
        foreach (int row in rows) yield return _siegeCredits[row];
    }

    public static List<SiegeCreditRecord> CopySiegeCredits() => CopySiegeCredits(null);

    internal static List<SiegeCreditRecord> CopySiegeCredits(HashSet<long> generalshipIds, HashSet<long> actors = null)
    {
        var copy = new List<SiegeCreditRecord>(generalshipIds == null && actors == null ? _siegeCredits.Count : 0);
        if (generalshipIds?.Count == 0) return copy;
        foreach (SiegeCreditRecord s in actors == null ? _siegeCredits : SiegesForActors(actors))
        {
            if (generalshipIds != null &&
                s.contributions?.Exists(share => share != null && generalshipIds.Contains(share.generalshipId)) != true)
                continue;
            var r = new SiegeCreditRecord
            {
                id = s.id, year = s.year, cityId = s.cityId, cityName = s.cityName ?? string.Empty,
                defenderKingdomId = s.defenderKingdomId, winnerKingdomId = s.winnerKingdomId,
                warIds = s.warIds != null ? new List<long>(s.warIds) : new List<long>(),
                unattributedShare = s.unattributedShare, observedForSuppression29 = s.observedForSuppression29
            };
            if (s.contributions != null) foreach (SiegeTermShare sh in s.contributions)
                if (sh != null) r.contributions.Add(new SiegeTermShare
                {
                    generalshipId = sh.generalshipId, actorId = sh.actorId,
                    actorName = sh.actorName ?? string.Empty,
                    kingdomId = sh.kingdomId, dynastyIndex = sh.dynastyIndex, share = sh.share
                });
            copy.Add(r);
        }
        return copy;
    }

    private static void RecordStrictKill(GeneralshipRecord record, Actor victim)
    {
        if (record == null || victim == null || victim.data == null) return;
        if (!victim.isWarrior()) return;
        if (!_strictKillVictimSet.Add(victim.data.id)) return;
        _strictKillVictimIds.Add(victim.data.id);
        record.strictWarriorKills++;
        if (victim.is_army_captain) record.strictCaptainsSlain++;
    }

    // ------------------------------------------------------------ 文治：物理城市年度与边界观测

    public static void ObserveAnnualCityMerits()
    {
        if (ReadOnly || !WorldReady || World.world == null || World.world.cities == null) return;
        int year = Date.getCurrentYear();
        if (_meritTrackingStartYear <= 0 && year > 0) _meritTrackingStartYear = year;
        foreach (City city in World.world.cities)
        {
            try { ObserveCityInternal(city, true, true, year); }
            catch (Exception error) { RecordMeritCollectionFailure(city, MeritCollectionPhase.AnnualCity, error); }
        }
    }

    public static void ObserveCityLeaderChanging(City city)
    {
        if (ReadOnly || !WorldReady || city == null || city.data == null) return;
        BeginCityMeritBoundary(city);
    }

    public static void ObserveCityLeaderChanged(City city)
    {
        if (ReadOnly || !WorldReady || city == null || city.data == null) return;
        EndCityMeritBoundary(city);
    }

    public static void ObserveCityTransferring(City city)
    {
        if (ReadOnly || !WorldReady || city == null || city.data == null) return;
        BeginCityMeritBoundary(city);
    }

    public static void ObserveCityTransferred(City city)
    {
        if (ReadOnly || !WorldReady || city == null || city.data == null) return;
        EndCityMeritBoundary(city);
    }

    private static void BeginCityMeritBoundary(City city)
    {
        long id = city.getID();
        CityMeritBoundary boundary;
        if (_cityMeritBoundaries.TryGetValue(id, out boundary)) { boundary.depth++; return; }
        int year = Date.getCurrentYear();
        ObserveCityInternal(city, true, false, year, true);
        _cityMeritBoundaries[id] = new CityMeritBoundary { depth = 1 };
    }

    private static void EndCityMeritBoundary(City city)
    {
        long id = city.getID();
        CityMeritBoundary boundary;
        bool observed = _cityMeritBoundaries.TryGetValue(id, out boundary);
        if (observed && --boundary.depth > 0) return;
        _cityMeritBoundaries.Remove(id);
        ObserveCityInternal(city, false, false, Date.getCurrentYear(), observed);
    }

    public static void ObserveCityDestroyed(City city)
    {
        if (ReadOnly || !WorldReady || city == null || city.data == null) return;
        AbortCityCapture(city);
        ObserveCityInternal(city, true, false, Date.getCurrentYear());
    }

    public static void ObserveKingdomWarBoundary(long kingdomId)
    {
        if (ReadOnly || !WorldReady || kingdomId < 0L || World.world == null || World.world.cities == null) return;
        int year = Date.getCurrentYear();
        foreach (City city in World.world.cities)
        {
            if (city == null || city.data == null || city.kingdom == null || city.kingdom.getID() != kingdomId) continue;
            try { ObserveCityInternal(city, true, false, year); }
            catch (Exception error) { RecordMeritCollectionFailure(city, MeritCollectionPhase.WarBoundary, error); }
        }
    }

    private static void ObserveDynastyBoundary(long kingdomId, bool afterOpen)
    {
        if (ReadOnly || !WorldReady || kingdomId < 0L || World.world == null || World.world.cities == null) return;
        int year = Date.getCurrentYear();
        foreach (City city in World.world.cities)
        {
            if (city == null || city.data == null || city.kingdom == null || city.kingdom.getID() != kingdomId) continue;
            try
            {
                if (afterOpen) EndCityMeritBoundary(city);
                else BeginCityMeritBoundary(city);
            }
            catch (Exception error) { RecordMeritCollectionFailure(city, MeritCollectionPhase.DynastyBoundary, error); }
        }
    }

    private static void ObserveCityInternal(City city, bool comparable, bool annualMaterial, int year, bool observedBoundary = false)
    {
        if (city == null || city.data == null) return;
        long cityId = city.getID();
        if (cityId < 0L) return;
        if (_meritTrackingStartYear <= 0 && year > 0) _meritTrackingStartYear = year;

        CityMeritState state;
        if (!_cityMeritById.TryGetValue(cityId, out state))
        {
            state = new CityMeritState { cityId = cityId, cityName = city.name ?? string.Empty };
            _cityMeritStates.Add(state);
            _cityMeritById[cityId] = state;
        }
        if (!string.IsNullOrEmpty(city.name)) state.cityName = city.name;

        int curPop = Math.Max(0, city.getPopulationPeople());
        Kingdom k = city.kingdom;
        long curKingdomId = k != null && k.data != null ? k.getID() : -1L;
        CountryRecord country;
        DynastyRecord dynasty = curKingdomId >= 0L && TryGetCountry(curKingdomId, out country) ? country.Current() : null;
        int curDynastyIndex = dynasty != null ? dynasty.index : -1;
        Actor leader = city.leader;
        long curGovId = leader != null && leader.data != null && leader.isAlive() && (k == null || k.king != leader)
            ? leader.data.id : -1L;
        string curGovName = curGovId >= 0L ? SafeActorName(leader) : string.Empty;
        bool curAtWar = IsKingdomAtWar(k);

        if (!state.baselineReady)
        {
            state.baselineReady = true;
            state.lastYear = year;
            state.lastPop = curPop;
            state.lastGovernorId = curGovId;
            state.lastKingdomId = curKingdomId;
            state.lastDynastyIndex = curDynastyIndex;
            state.lastAtWar = curAtWar;
            state.lastCollectionVersion = _meritCollectorReady ? MeritCoverageCore.CollectionVersion : 0;
            if (curGovId >= 0L && curKingdomId >= 0L && curDynastyIndex > 0)
                EnsureCivilEntry(curKingdomId, curDynastyIndex, curGovId, curGovName,
                    cityId, state.cityName, year, state.lastCollectionVersion);
            if (annualMaterial)
            {
                MeritAccumulationCore.ApplyMaterialSample(state.material,
                    city.getResourcesAmount("wood"), city.getResourcesAmount("stone"),
                    curPop, curGovId, curKingdomId, curDynastyIndex, false, year);
            }
            else if (curPop > state.material.peakPopSeen)
            {
                state.material.peakPopSeen = curPop;
            }
            return;
        }

        // 结算上一段归属（使用上一段冻结的治理者、国朝与战争状态）
        bool hasPrevGov = state.lastGovernorId >= 0L && state.lastKingdomId >= 0L && state.lastDynastyIndex > 0;
        bool samplingGap = state.lastYear > 0 && year > 0 && year - state.lastYear > 1;
        bool sameOwner = state.lastGovernorId == curGovId && state.lastKingdomId == curKingdomId
            && state.lastDynastyIndex == curDynastyIndex;
        bool frozenOwnerAtBoundary = observedBoundary && comparable && leader != null && leader.data != null
            && leader.data.id == state.lastGovernorId && state.lastKingdomId == curKingdomId
            && state.lastDynastyIndex == curDynastyIndex;
        bool unknownBoundary = comparable ? !sameOwner && !frozenOwnerAtBoundary : !observedBoundary;
        bool segComparable = comparable && !samplingGap && (sameOwner || frozenOwnerAtBoundary);
        MeritPopStepResult popRes = MeritAccumulationCore.ApplyPopulationSegment(
            state.recoveryTickets, state.lastPop, curPop, hasPrevGov, state.lastAtWar, segComparable);

        if (hasPrevGov)
        {
            string prevName = ActorNameFromGraph(state.lastGovernorId, state.lastGovernorId == curGovId ? curGovName : string.Empty);
            CivilMeritEntry entry = EnsureCivilEntry(state.lastKingdomId, state.lastDynastyIndex,
                state.lastGovernorId, prevName, cityId, state.cityName, state.lastYear, state.lastCollectionVersion);
            if (!samplingGap && !unknownBoundary && state.lastCollectionVersion >= MeritCoverageCore.CollectionVersion)
                MeritCoverageCore.MergeObservation(entry.observedSpans, state.lastYear, year);
            if (samplingGap || unknownBoundary)
            {
                entry.hasUntrackedGap = true;
                entry.coverageIssues |= samplingGap ? MeritCoverageIssue.SamplingGap : MeritCoverageIssue.ObservationUnknown;
            }
            if (Math.Abs(popRes.awarded) > 1e-9)
            {
                entry.popScore += popRes.awarded;
                if (popRes.hasNegative) entry.hasNegativePop = true;
                _historyRevision++;
            }
            if (segComparable && (curPop != state.lastPop || year != state.lastYear)) entry.segments++;
        }

        state.lastYear = year;
        state.lastPop = curPop;
        state.lastGovernorId = curGovId;
        state.lastKingdomId = curKingdomId;
        state.lastDynastyIndex = curDynastyIndex;
        state.lastAtWar = curAtWar;
        state.lastCollectionVersion = _meritCollectorReady ? MeritCoverageCore.CollectionVersion : 0;
        CivilMeritEntry currentEntry = curGovId >= 0L && curKingdomId >= 0L && curDynastyIndex > 0
            ? EnsureCivilEntry(curKingdomId, curDynastyIndex, curGovId, curGovName,
                cityId, state.cityName, year, state.lastCollectionVersion) : null;

        if (annualMaterial)
        {
            MeritMaterialStepResult matRes = MeritAccumulationCore.ApplyMaterialSample(state.material,
                city.getResourcesAmount("wood"), city.getResourcesAmount("stone"),
                curPop, curGovId, curKingdomId, curDynastyIndex, segComparable, year);
            if (currentEntry != null)
            {
                if (matRes.awarded > 1e-9)
                {
                    currentEntry.materialScore = Math.Min(MeritHallRules.CivilMaterialStoredCap, currentEntry.materialScore + matRes.awarded);
                    _historyRevision++;
                }
            }
        }
    }

    private static CivilMeritEntry EnsureCivilEntry(long kingdomId, int dynastyIndex, long actorId, string actorName,
        long cityId, string cityName, int year, int collectionVersion)
    {
        string key = CivilMeritKey(kingdomId, dynastyIndex, actorId, cityId);
        CivilMeritEntry entry;
        if (!_civilMeritByKey.TryGetValue(key, out entry))
        {
            entry = new CivilMeritEntry
            {
                kingdomId = kingdomId, dynastyIndex = dynastyIndex,
                actorId = actorId, actorName = actorName ?? string.Empty,
                cityId = cityId, cityName = cityName ?? string.Empty,
                trackedStartYear = year, meritCollectionVersion = collectionVersion
            };
            _civilMeritEntries.Add(entry);
            _civilMeritByKey[key] = entry;
        }
        else
        {
            // 聚合中任何旧口径片段都不能被后来的健康采样冲掉。
            entry.meritCollectionVersion = Math.Min(entry.meritCollectionVersion, collectionVersion);
            if (string.IsNullOrEmpty(entry.actorName) && !string.IsNullOrEmpty(actorName)) entry.actorName = actorName;
            if (string.IsNullOrEmpty(entry.cityName) && !string.IsNullOrEmpty(cityName)) entry.cityName = cityName;
        }
        if (collectionVersion >= MeritCoverageCore.CollectionVersion)
            MeritCoverageCore.MergeObservation(entry.observedSpans, year, year);
        return entry;
    }

    private static string CivilMeritKey(long kingdomId, int dynastyIndex, long actorId, long cityId)
    {
        return kingdomId + "|" + dynastyIndex + "|" + actorId + "|" + cityId;
    }

    private static bool IsKingdomAtWar(Kingdom k)
    {
        if (k == null || k.data == null) return false;
        foreach (War war in k.getWars())
            if (war != null && war.data != null && !war.hasEnded()) return true;
        return false;
    }

    private static string ActorNameFromGraph(long actorId, string fallback)
    {
        if (!string.IsNullOrEmpty(fallback)) return fallback;
        KinNode node;
        return _graph != null && _graph.TryGet(actorId, out node) && !string.IsNullOrEmpty(node.name)
            ? node.name : string.Empty;
    }

    // ------------------------------------------------------------ 武功：攻城在场份额采集与结算

    /// <summary>与原版 City.clearCurrentCaptureAmounts 同步清空当前区域重算周期内的攻城在场名单。</summary>
    public static void ClearCityCapturePresence(City city)
    {
        if (city == null || city.data == null) return;
        ActiveSiegeEpisode ep;
        if (_activeSieges.TryGetValue(city.getID(), out ep))
            ep.tickPresence.Clear();
    }

    public static void RecordCityCapturePresence(City city, Actor actor, City armyAttackTarget)
    {
        if (ReadOnly || !WorldReady || city == null || city.data == null || actor == null || actor.data == null) return;
        Kingdom faction = actor.kingdom;
        if (faction == null || city.kingdom == null || faction == city.kingdom
            || !faction.isCiv() || !faction.isEnemy(city.kingdom)) return;
        long cityId = city.getID();
        if (cityId < 0L) return;

        ActiveSiegeEpisode ep;
        if (!_activeSieges.TryGetValue(cityId, out ep))
        {
            ep = new ActiveSiegeEpisode
            {
                cityId = cityId,
                defenderKingdomId = city.kingdom.getID()
            };
            _activeSieges[cityId] = ep;
        }

        var sample = new SiegePresenceSample
        {
            generalshipId = -1L,
            actorId = -1L,
            actorName = string.Empty,
            kingdomId = faction.getID(),
            dynastyIndex = -1,
            attributed = false
        };
        Army army = actor.army;
        if (army != null && army.data != null && armyAttackTarget == city)
        {
            Actor captain = army.getCaptain();
            GeneralshipRecord active;
            if (captain != null && captain.data != null && captain.isAlive()
                && _activeGeneralshipByArmy.TryGetValue(army.getID(), out active)
                && active.actorId == captain.data.id && active.kingdomId == sample.kingdomId && active.dynastyIndex > 0)
            {
                sample.attributed = true;
                sample.generalshipId = active.id;
                sample.actorId = active.actorId;
                sample.actorName = active.actorName ?? string.Empty;
                sample.dynastyIndex = active.dynastyIndex;
            }
        }
        ep.tickPresence[actor.data.id] = sample;
    }

    public static void RecordCityCaptureProgress(City city, Kingdom capturingBy, float deltaTicks, float afterTicks)
    {
        if (ReadOnly || !WorldReady || city == null || city.data == null || capturingBy == null || capturingBy.data == null) return;
        if (city.kingdom == null || city.kingdom == capturingBy) return;
        long cityId = city.getID();
        long defenderId = city.kingdom.getID();
        long attackerId = capturingBy.getID();
        if (cityId < 0L || defenderId < 0L || attackerId < 0L) return;

        ActiveSiegeEpisode ep;
        if (deltaTicks <= 0f)
        {
            if (_activeSieges.TryGetValue(cityId, out ep) && ep.hasObservedProgress)
                ep.lastObservedTicks = afterTicks;
            return;
        }
        if (!_activeSieges.TryGetValue(cityId, out ep) || ep.defenderKingdomId != defenderId)
        {
            ep = new ActiveSiegeEpisode
            {
                cityId = cityId,
                defenderKingdomId = defenderId
            };
            _activeSieges[cityId] = ep;
        }
        if (ep.failed) return;
        Kingdom priorAttacker = LiveSiegeKingdom(ep.attackerId);
        bool lostAttacker = ep.hasObservedProgress && priorAttacker == null;
        if (!ep.hasObservedProgress || lostAttacker || (ep.attackerId != attackerId && capturingBy.isEnemy(priorAttacker)))
        {
            if (lostAttacker)
                foreach (SiegeTermShare term in ep.termMeta.Values)
                    AddSiegeTermIssue(term, cityId, MeritCollectionPhase.SiegeIdentity, MeritCoverageIssue.ObservationUnknown, Date.getCurrentYear());
            ep.termWeights.Clear();
            ep.termMeta.Clear();
            ep.defense29 = new DefenseParticipation29();
            // 采集前或敌对阵营接手前已有的进度，保留为未归属份额。
            ep.unattributedWeight = Math.Max(0f, afterTicks - deltaTicks);
        }
        ep.attackerId = attackerId;
        ep.hasObservedProgress = true;
        ep.lastObservedTicks = afterTicks;
        ep.defense29.peakTicks = Math.Max(ep.defense29.peakTicks, afterTicks);

        var contributors = new List<SiegePresenceSample>();
        int unknown = 0;
        foreach (SiegePresenceSample s in ep.tickPresence.Values)
        {
            Kingdom presence = LiveSiegeKingdom(s.kingdomId);
            if (presence == null)
            {
                unknown++;
                if (s.attributed)
                    AddMeritIssue(true, cityId, s.kingdomId, s.dynastyIndex, s.actorId, s.generalshipId,
                        MeritCollectionPhase.SiegeIdentity, MeritCoverageIssue.ObservationUnknown, Date.getCurrentYear());
            }
            else if (IsSiegeContributor(presence, capturingBy, city.kingdom)) contributors.Add(s);
        }
        int n = contributors.Count + unknown;

        if (n <= 0)
        {
            ep.unattributedWeight += deltaTicks;
        }
        else
        {
            double each = deltaTicks / n;
            ep.unattributedWeight += unknown * each;
            foreach (SiegePresenceSample s in contributors)
            {
                if (s.attributed && s.generalshipId >= 0L)
                {
                    double cur;
                    ep.termWeights.TryGetValue(s.generalshipId, out cur);
                    ep.termWeights[s.generalshipId] = cur + each;
                    if (!ep.termMeta.ContainsKey(s.generalshipId))
                    {
                        ep.termMeta[s.generalshipId] = new SiegeTermShare
                        {
                            generalshipId = s.generalshipId,
                            actorId = s.actorId,
                            actorName = s.actorName,
                            kingdomId = s.kingdomId,
                            dynastyIndex = s.dynastyIndex
                        };
                    }
                }
                else
                {
                    ep.unattributedWeight += each;
                }
            }
        }
        // 注：不在此处清空 tickPresence —— 原版 updateCapture 每 0.1s 复用 _capturing_units，
        // 直到下一次 SimObjectsZones 调 clearCurrentCaptureAmounts 时才由 ClearCityCapturePresence 同步清槽。
    }

    private static bool IsSiegeContributor(Kingdom presence, Kingdom capturingBy, Kingdom defender)
    {
        return presence != defender && presence.isEnemy(defender)
            && (presence == capturingBy || !capturingBy.isEnemy(presence));
    }

    private static Kingdom LiveSiegeKingdom(long id)
    {
        if (id < 0 || World.world == null || World.world.kingdoms == null) return null;
        Kingdom kingdom = World.world.kingdoms.get(id);
        return kingdom != null && kingdom.data != null && kingdom.data.id == id && kingdom.isAlive() ? kingdom : null;
    }

    public static bool BeginCityCaptureCommit(City city, Kingdom capturingBy = null,
        float currentTicks = -1f, float beforeTicks = -1f)
    {
        if (ReadOnly || !WorldReady || city == null || city.data == null) return false;
        long cityId = city.getID();
        if (!_committingSiegeCities.Add(cityId)) return false;
        ActiveSiegeEpisode ep;
        try
        {
            if (_activeSieges.TryGetValue(cityId, out ep) && ep.hasObservedProgress)
                beforeTicks = Math.Max(beforeTicks, ep.lastObservedTicks);
            if (beforeTicks >= 0f && currentTicks > beforeTicks && capturingBy != null)
                RecordCityCaptureProgress(city, capturingBy, currentTicks - beforeTicks, currentTicks);
            return true;
        }
        catch { _committingSiegeCities.Remove(cityId); throw; }
    }

    public static void EndCityCaptureCommit(City city, Kingdom prevDefender, Kingdom newOwner)
    {
        long cityId = city != null && city.data != null ? city.getID() : -1L;
        if (!_committingSiegeCities.Remove(cityId)) return;
        if (ReadOnly || !WorldReady || cityId < 0L) return;

        ActiveSiegeEpisode ep;
        if (!_activeSieges.TryGetValue(cityId, out ep)) return;
        if (ep.failed) { _activeSieges.Remove(cityId); return; }

        // 锁城或未实际易手：不结算成功攻城功，撤销当前尝试。
        if (prevDefender == null || newOwner == null || prevDefender == newOwner
            || city.kingdom == prevDefender || city.kingdom == null)
        {
            _activeSieges.Remove(cityId);
            return;
        }

        MeritSiegeSettlement settled = MeritAccumulationCore.SettleSiege(ep.termWeights, ep.unattributedWeight);
        if (settled.termShares.Count == 0) { _activeSieges.Remove(cityId); return; }

        long defenderId = prevDefender.getID();
        var activeWarIdsByKingdom = new Dictionary<long, List<long>>();
        var allWarIds = new HashSet<long>();
        var finalShares = new List<SiegeTermShare>();
        var blockedKingdoms = new HashSet<long>();
        var paidKingdoms = new HashSet<long>();
        double paidShare = 0.0;

        foreach (KeyValuePair<long, double> kv in settled.termShares)
        {
            SiegeTermShare meta;
            if (!ep.termMeta.TryGetValue(kv.Key, out meta) || meta.kingdomId < 0L || meta.dynastyIndex <= 0) continue;
            List<long> kWars;
            if (!activeWarIdsByKingdom.TryGetValue(meta.kingdomId, out kWars))
            {
                kWars = ActiveWarIdsBetween(meta.kingdomId, defenderId);
                activeWarIdsByKingdom[meta.kingdomId] = kWars;
                bool dup = kWars.Count == 0;
                if (!dup)
                {
                    foreach (long wid in kWars)
                        if (_siegeDedupeKeySet.Contains(MeritAccumulationCore.SiegeDedupeKey(meta.kingdomId, cityId, wid)))
                        { dup = true; break; }
                }
                if (dup) blockedKingdoms.Add(meta.kingdomId);
            }
            if (blockedKingdoms.Contains(meta.kingdomId)) continue;
            paidKingdoms.Add(meta.kingdomId);
            paidShare += kv.Value;
            foreach (long wid in kWars) allWarIds.Add(wid);
            finalShares.Add(new SiegeTermShare
            {
                generalshipId = meta.generalshipId,
                actorId = meta.actorId,
                actorName = meta.actorName ?? string.Empty,
                kingdomId = meta.kingdomId,
                dynastyIndex = meta.dynastyIndex,
                share = kv.Value
            });
        }

        if (finalShares.Count == 0) { _activeSieges.Remove(cityId); return; }
        // 先完成可失败的原版读值与记录构造，再一起发布流水和去重键。
        var dedupeKeys = new List<string>();
        foreach (long kid in paidKingdoms)
        {
            List<long> kWars = activeWarIdsByKingdom[kid];
            foreach (long wid in kWars)
            {
                string key = MeritAccumulationCore.SiegeDedupeKey(kid, cityId, wid);
                dedupeKeys.Add(key);
            }
        }

        var record = new SiegeCreditRecord
        {
            id = _nextSiegeId,
            year = Date.getCurrentYear(),
            cityId = cityId,
            cityName = city.name ?? string.Empty,
            defenderKingdomId = defenderId,
            winnerKingdomId = city.kingdom.getID(),
            warIds = new List<long>(allWarIds),
            unattributedShare = Math.Max(0.0, 1.0 - paidShare),
            observedForSuppression29 = DefenseMerit29Enabled,
            contributions = finalShares
        };
        long nextId = checked(_nextSiegeId + 1L);
        foreach (string key in dedupeKeys)
            if (_siegeDedupeKeySet.Add(key)) _siegeDedupeKeys.Add(key);
        AddSiegeCredit(record);
        _nextSiegeId = nextId;
        _activeSieges.Remove(cityId);
        _historyRevision++;
        CreditRecovery29(city, record);
    }

    public static void AbortCityCapture(City city, bool progressExhausted = false)
    {
        if (city == null || city.data == null) return;
        long cityId = city.getID();
        if (_committingSiegeCities.Contains(cityId)) return; // 每城独立，嵌套提交不能清掉外层城市。
        if (_activeSieges.Remove(cityId, out ActiveSiegeEpisode episode) && WorldReady && !ReadOnly)
            SettleRepelledSiege29(city, episode, progressExhausted);
    }

    private static List<long> ActiveWarIdsBetween(long kingdomA, long kingdomB)
    {
        var ids = new List<long>();
        if (kingdomA < 0L || kingdomB < 0L || kingdomA == kingdomB) return ids;
        if (World.world != null && World.world.wars != null)
        {
            Kingdom ka = World.world.kingdoms != null ? World.world.kingdoms.get(kingdomA) : null;
            Kingdom kb = World.world.kingdoms != null ? World.world.kingdoms.get(kingdomB) : null;
            if (ka != null && kb != null)
            {
                foreach (War w in ka.getWars())
                {
                    if (w == null || w.data == null || w.hasEnded() || w.data.id < 0L) continue;
                    bool inA = (w.data.list_attackers != null && w.data.list_attackers.Contains(kingdomA))
                        || (w.data.list_defenders != null && w.data.list_defenders.Contains(kingdomA));
                    bool inB = (w.data.list_attackers != null && w.data.list_attackers.Contains(kingdomB))
                        || (w.data.list_defenders != null && w.data.list_defenders.Contains(kingdomB));
                    bool sameSide = (w.data.list_attackers != null && w.data.list_attackers.Contains(kingdomA) && w.data.list_attackers.Contains(kingdomB))
                        || (w.data.list_defenders != null && w.data.list_defenders.Contains(kingdomA) && w.data.list_defenders.Contains(kingdomB));
                    if (inA && inB && !sameSide && !ids.Contains(w.data.id)) ids.Add(w.data.id);
                }
            }
        }
        if (ids.Count == 0)
        {
            // 兼容替身与只经账本写入战争的测试夹具
            foreach (WarRecord w in _wars)
            {
                if (w == null || w.ended || w.id < 0L) continue;
                bool aAtk = w.attackerIds != null && w.attackerIds.Contains(kingdomA);
                bool aDef = w.defenderIds != null && w.defenderIds.Contains(kingdomA);
                bool bAtk = w.attackerIds != null && w.attackerIds.Contains(kingdomB);
                bool bDef = w.defenderIds != null && w.defenderIds.Contains(kingdomB);
                if (((aAtk && bDef) || (aDef && bAtk)) && !ids.Contains(w.id)) ids.Add(w.id);
            }
        }
        return ids;
    }

    // ------------------------------------------------------------ 凌烟阁独立敕定（宪法 10.13.10）

    /// <summary>年度观察自动正榜，保存首次观测入阁年与历来最高席次。</summary>
    internal static void ObserveLingyanHonors()
    {
        if (!WorldReady || ReadOnly) return;
        int year = Date.getCurrentYear();
        long earlierHonorId = _nextHonor29Id;
        ObserveSuppressionMerit29(year);
        bool changed = false;
        TempleHallFactIndex facts = null;
        foreach (CountryRecord country in _countries.Values)
        {
            if (country == null || country.dynasties == null || country.dynasties.Count == 0) continue;
            Kingdom liveKingdom = World.world?.kingdoms?.get(country.kingdomId);
            if (liveKingdom == null || liveKingdom.data == null || liveKingdom.isRekt() || !liveKingdom.isAlive()) continue;
            DynastyRecord dynasty = country.Current();
            if (dynasty == null || dynasty.index <= 0 || dynasty.endedYear >= 0) continue;
            // 所有国家在这次同步观察中共用一份历史事实，实时国属仍由各国评定读取。
            if (facts == null)
                using (RuntimePerformance.Measure("Yearly.Lingyan.Facts"))
                    facts = TempleHallReport.CaptureAnnualLingyanFacts();
            LingyanGalleryReport report;
            using (RuntimePerformance.Measure("Yearly.Lingyan.Evaluate"))
                report = LingyanGalleryReport.BuildAnnual(country.kingdomId, dynasty.index, facts);
            if (!report.available || report.context != LingyanContext.Current || report.merits == null) continue;
            using (RuntimePerformance.Measure("Yearly.Lingyan.Honors"))
                GrantAnnualHonors29(report, year);
            using (RuntimePerformance.Measure("Yearly.Lingyan.Peerage"))
                ObservePeerageGrants29(report, liveKingdom, year);
            CaptureAnnualHonorObservation29(report);
            if (dynasty.lingyanHonors == null) dynasty.lingyanHonors = new List<LingyanHonorRecord>();
            foreach (MeritCandidate candidate in report.merits.ranking)
            {
                if (candidate == null || candidate.deceased || candidate.actorId < 0 || candidate.galleryRank <= 0) continue;
                changed |= RecordLingyanHonor(dynasty, candidate, year);
            }
        }
        _lastAnnualHonor29Year = year;
        if (changed) _historyRevision++;
        if (changed || _nextHonor29Id != earlierHonorId) RequestChronicleFlush();
    }

    internal static IReadOnlyList<LingyanHonorRecord> LingyanHonors(long kingdomId, int dynastyIndex)
    {
        DynastyRecord dynasty = TempleDynasty(kingdomId, dynastyIndex);
        if (dynasty == null || dynasty.lingyanHonors == null) return new List<LingyanHonorRecord>();
        var result = new List<LingyanHonorRecord>(dynasty.lingyanHonors);
        result.RemoveAll(p => p == null || p.actorId < 0);
        result.Sort((a, b) => a.firstYear != b.firstYear ? a.firstYear.CompareTo(b.firstYear) : a.actorId.CompareTo(b.actorId));
        return result;
    }

    private static bool RecordLingyanHonor(DynastyRecord dynasty, MeritCandidate candidate, int year)
    {
        if (dynasty == null || candidate == null || candidate.actorId < 0 || candidate.galleryRank <= 0) return false;
        if (dynasty.lingyanHonors == null) dynasty.lingyanHonors = new List<LingyanHonorRecord>();
        LingyanHonorRecord honor = dynasty.lingyanHonors.Find(p => p != null && p.actorId == candidate.actorId);
        if (honor == null)
        {
            dynasty.lingyanHonors.Add(new LingyanHonorRecord { actorId = candidate.actorId,
                actorName = candidate.actorName ?? string.Empty, firstYear = year, bestRank = candidate.galleryRank });
            return true;
        }
        bool changed = false;
        // 已有哨兵表示历史不可考；后续年度观察不能补猜首次年份。
        if (honor.firstYear >= 0 && year >= 0 && year < honor.firstYear) { honor.firstYear = year; changed = true; }
        if (honor.bestRank <= 0 || candidate.galleryRank < honor.bestRank) { honor.bestRank = candidate.galleryRank; changed = true; }
        if (!string.IsNullOrEmpty(candidate.actorName) && honor.actorName != candidate.actorName)
        { honor.actorName = candidate.actorName; changed = true; }
        return changed;
    }

    public static bool ClearLingyanDecree(long kingdomId, int dynastyIndex, long actorId, out string error)
    {
        return TrySetLingyanDecree(kingdomId, dynastyIndex, actorId, 0, 0, 0, string.Empty, out error);
    }

    public static bool TrySetLingyanDecree(long kingdomId, int dynastyIndex, long actorId,
        int action, int wing, int rank, string note, out string error)
    {
        error = string.Empty;
        if (ReadOnly || !WorldReady) { error = "temple_read_only"; return false; }
        DynastyRecord dynasty = TempleDynasty(kingdomId, dynastyIndex);
        if (dynasty == null) { error = "temple_dynasty_not_found"; return false; }
        LingyanGalleryReport report = LingyanGalleryReport.Build(kingdomId, dynastyIndex);
        MeritDecreeValidation validation = MeritHallCore.ValidateLingyanDecree(
            report.people, report.decrees, actorId, action, wing, rank, report.context);
        if (!validation.valid) { error = validation.error; return false; }

        List<LingyanDecree> decrees = dynasty.lingyanDecrees ?? new List<LingyanDecree>();
        decrees.RemoveAll(d => d != null && d.actorId == actorId);
        // 续统朝段的 Auto 覆盖故朝敕令，避免删除本段后使旧敕令复活。
        if (action != 0 || RestorationContinuity.Stages(kingdomId, dynastyIndex).Count > 1)
        {
            MeritPersonFact target = report.people.Find(p => p.actorId == actorId);
            decrees.Add(new LingyanDecree
            {
                actorId = actorId,
                actorName = target != null ? (target.actorName ?? string.Empty) : string.Empty,
                action = action,
                wing = wing,
                rank = action == 1 ? rank : 0,
                note = note ?? string.Empty
            });
        }
        dynasty.lingyanDecrees = decrees;
        if (action == 1)
        {
            LingyanGalleryReport updated = LingyanGalleryReport.Build(kingdomId, dynastyIndex);
            MeritCandidate honoree = updated.merits == null ? null : updated.merits.ranking.Find(p => p.actorId == actorId);
            RecordLingyanHonor(dynasty, honoree, updated.context == LingyanContext.Current ? Date.getCurrentYear() : -1);
            (long originKingdom, int originDynasty) = HonorOrigin29(kingdomId, dynastyIndex);
            GrantGalleryHonor29(updated, honoree, originKingdom, originDynasty, Date.getCurrentYear(), HonorSource29.GalleryDecree);
        }
        _historyRevision++;
        RequestChronicleFlush();
        return true;
    }
}
