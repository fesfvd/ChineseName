using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Chinese_Name.diagnostics
{
    /// <summary>Opt-in diagnostic sidecar. It never calls a succession service or writes world data.</summary>
    internal static partial class RuntimeAuditBridge
    {
        internal sealed class Evaluation
        {
            internal JObject Event;
            internal bool Complete;
            internal int Generation;
        }

        private const int RingCapacity = 32;
        private const int MaxSnapshotChars = 24576;
        private const long SegmentBytes = 4 * 1024 * 1024;
        private const int SegmentCount = 4;
        private static readonly string Session = Guid.NewGuid().ToString("N");
        private static readonly string AssemblyId = typeof(RuntimeAuditBridge).Assembly.ManifestModule.ModuleVersionId.ToString("N");
        private static readonly string[] Capabilities =
            new List<string>(MilitaryAuditService.Capabilities) { "performance-v1", "magistrates-v1", "estates-v1" }.ToArray();
        private static readonly Queue<JObject> Decisions = new Queue<JObject>();
        private static readonly Queue<string> Pending = new Queue<string>();
        private static string _root;
        private static bool _enabled;
        private static bool _military;
        private static string _mode;
        private static bool _ready;
        private static bool _transition = true;
        private static MapBox _world;
        private static int _stable;
        private static int _generation;
        private static long _nextPoll;
        private static long _nextArmySample;
        private static long _armyTraceUntil;
        private static long _nextCapture;
        private static long _nextPrune;
        private static long _sequence;
        private static long _captured;
        private static long _throttled;
        private static long _errors;
        private static long _evicted;
        private static long _spoolLost;
        private static long _lastWarning;
        private static string _reason = "initializing";

        internal static void Initialize()
        {
            if (_root != null) return;
            _root = Path.Combine(Application.persistentDataPath, "ChineseName", "runtime-audit");
            UnityEngine.Debug.Log("[CN_RuntimeAudit] read-only bridge installed; opt-in: " + Path.Combine(_root, "enable"));
        }

        internal static void Invalidate()
        {
            try
            {
                _generation++;
                _ready = false;
                _transition = true;
                _stable = 0;
                _reason = "world_transition";
                RuntimePerformanceSampler.Reset();
                MilitaryAuditService.Invalidate();
                Decisions.Clear();
                _nextArmySample = 0;
                _armyTraceUntil = 0;
                _sequence = _captured = _throttled = _errors = _evicted = 0;
                if (_enabled) WriteReady(Now());
            }
            catch (Exception e) { Warn(e); }
        }

        internal static void WarStarted(War war)
        {
            if (_military && _ready && war?.data != null)
            {
                _armyTraceUntil = Math.Max(_armyTraceUntil, Now() + 120000);
                _nextArmySample = 0;
            }
        }

        // MapBox.Update executes while paused; no disk checks on ordinary frames.
        internal static void Pump()
        {
            try
            {
                if (_root == null) return;
                long now = Now();
                bool available = Config.game_loaded && World.world != null &&
                    !SmoothLoader.isLoading() && LineageLedger.WorldReady;
                if (!ReferenceEquals(_world, World.world))
                {
                    _world = World.world;
                    Invalidate();
                }
                if (!available)
                {
                    if (!_transition) Invalidate();
                    _stable = 0;
                    _ready = false;
                    _reason = "world_or_ledger_not_ready";
                }
                else if (++_stable >= 2)
                {
                    _transition = false;
                    _ready = true;
                    _reason = "ready";
                }
                RuntimePerformanceSampler.Frame(available);
                MilitaryAuditService.Configure(_root, Session, _generation, _military && _ready, _military);
                if (_military)
                    using (RuntimePerformance.Measure("Diagnostics.Military")) MilitaryAuditService.Pump(now);
                if (_military && _ready && now >= _nextArmySample)
                {
                    _nextArmySample = now + 1000;
                    if (_armyTraceUntil == 0 || now < _armyTraceUntil)
                    {
                        try { using (RuntimePerformance.Measure("Diagnostics.ArmyOrders")) CaptureArmyOrders(now); }
                        catch (Exception e) { Warn(e); }
                    }
                }
                if (now < _nextPoll)
                {
                    FlushCareer(now);
                    return;
                }
                _nextPoll = now + 1000;
                if (!File.Exists(Path.Combine(_root, "enable")))
                {
                    bool wasEnabled = _enabled;
                    _enabled = false;
                    _military = false;
                    _mode = null;
                    if (wasEnabled)
                    {
                        _ready = false;
                        _reason = "disabled";
                        MilitaryAuditService.Invalidate();
                        Decisions.Clear(); Pending.Clear();
                        DiscardCareer();
                    }
                    MilitaryAuditService.Configure(_root, Session, _generation, false, false);
                    RuntimePerformanceSampler.SetEnabled(false);
                    if (wasEnabled) WriteReady(now);
                    return;
                }
                string modePath = Path.Combine(_root, "mode");
                string mode = File.Exists(modePath) ? File.ReadAllText(modePath).Trim() : "full";
                if (mode != _mode)
                {
                    if (_mode == "full") DiscardCareer();
                    _mode = mode;
                    _military = mode == "full" || mode == "military";
                    _nextArmySample = _armyTraceUntil = 0;
                    RuntimePerformanceSampler.SetEnabled(false);
                    RuntimePerformanceSampler.SetEnabled(mode == "full" || mode == "performance");
                    MilitaryAuditService.Configure(_root, Session, _generation, _military && _ready, _military);
                }
                _enabled = true;
                FlushCareer(now);
                using (RuntimePerformance.Measure("Diagnostics.Heartbeat")) WriteReady(now);
                using (RuntimePerformance.Measure("Diagnostics.Decisions")) FlushPending();
                using (RuntimePerformance.Measure("Diagnostics.Query"))
                    RuntimeAuditProtocol.ProcessNext(_root, Session, _generation, _ready, now, Query);
                if (now >= _nextPrune)
                {
                    _nextPrune = now + 60000;
                    using (RuntimePerformance.Measure("Diagnostics.Prune")) PruneResponses();
                }
            }
            catch (Exception e) { Warn(e); }
            finally
            {
                if (RuntimePerformance.Enabled) RuntimePerformance.EndAudit(RuntimePerformanceSampler.MonotonicMs);
            }
        }

        private static void CaptureArmyOrders(long now)
        {
            var wars = ArmyOrderService.ReadActiveWars();
            if (wars.Count == 0) return;
            if (_armyTraceUntil == 0) _armyTraceUntil = now + 120000;
            foreach (string json in ArmyOrderLines(wars, now))
                AppendSample("army-orders", json, Encoding.UTF8.GetByteCount(json) + 1);
        }

        // 同帧同阵营的军团共用一次序列化。按 UTF-8 字节切分，跨页重复战事头以便单行查阅。
        internal static IEnumerable<string> ArmyOrderLines(List<(object Header, List<object> Armies)> wars, long now)
        {
            var encoded = new Dictionary<object, string>();
            var pages = new List<JArray>();
            var page = new JArray();
            // 留给会话、采样时间、分段序号和外层括号的空间。
            const int capacity = RuntimeAuditProtocol.MaxResponseBytes - 256;
            int used = 0;
            foreach (var war in wars)
            {
                var header = JObject.FromObject(war.Header);
                int headerBytes = Encoding.UTF8.GetByteCount(header.ToString(Formatting.None)) + 16;
                JArray armies = null;
                for (int i = 0; i < Math.Max(1, war.Armies.Count); i++)
                {
                    string row = null;
                    if (war.Armies.Count > 0 && !encoded.TryGetValue(war.Armies[i], out row))
                    {
                        row = JsonConvert.SerializeObject(war.Armies[i], Formatting.None);
                        encoded.Add(war.Armies[i], row);
                    }
                    int bytes = row == null ? 0 : Encoding.UTF8.GetByteCount(row) + 1;
                    if (headerBytes + bytes > capacity)
                        throw new InvalidDataException("single army exceeds trace line budget");
                    if (used + bytes + (armies == null ? headerBytes : 0) > capacity)
                    {
                        pages.Add(page);
                        page = new JArray();
                        used = 0;
                        armies = null;
                    }
                    if (armies == null)
                    {
                        var section = (JObject)header.DeepClone();
                        section["armies"] = armies = new JArray();
                        page.Add(section);
                        used += headerBytes;
                    }
                    if (row != null) armies.Add(new JRaw(row));
                    used += bytes;
                }
            }
            if (page.Count > 0) pages.Add(page);
            for (int i = 0; i < pages.Count; i++)
            {
                var envelope = new JObject
                {
                    ["session"] = Session, ["generation"] = _generation, ["capturedUnixMs"] = now,
                    ["data"] = new JObject { ["wars"] = pages[i] }
                };
                if (pages.Count > 1)
                {
                    envelope["part"] = i + 1;
                    envelope["parts"] = pages.Count;
                }
                yield return envelope.ToString(Formatting.None);
            }
        }

        private static void AppendSample(string stream, string json, long lineBytes)
        {
            string folder = Path.Combine(_root, stream);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "live.jsonl");
            if (File.Exists(path) && new FileInfo(path).Length + lineBytes > SegmentBytes)
            {
                for (int index = SegmentCount - 1; index >= 1; index--)
                {
                    string source = index == 1 ? path : path + "." + (index - 1);
                    string destination = path + "." + index;
                    if (File.Exists(destination)) File.Delete(destination);
                    if (File.Exists(source)) File.Move(source, destination);
                }
            }
            File.AppendAllText(path, json + "\n", new UTF8Encoding(false));
        }

        private static void WriteReady(long now)
        {
            RuntimeAuditProtocol.AtomicJson(Path.Combine(_root, "ready.json"), new {
                protocol = RuntimeAuditProtocol.Version, session = Session, generation = _generation,
                pid = Process.GetCurrentProcess().Id, ready = _ready, heartbeatUnixMs = now,
                reason = _reason, readOnly = true, mode = _mode,
                capabilities = Capabilities,
                assembly = AssemblyId, career = CareerStatus(),
                decisionSource = "passive_kernel_evaluation_not_committed_transaction" });
        }

        private static object Query(RuntimeAuditRequest request)
        {
            if (request.Command == "status")
                return new { year = Date.getCurrentYear(), ledgerReady = LineageLedger.WorldReady,
                    ledgerReadOnly = LineageLedger.ReadOnly, foreignLedgerVersion = LineageLedger.ForeignVersion,
                    kingdoms = World.world.kingdoms.list.Count, clans = World.world.clans.list.Count,
                    magistrateCaptured = _magistrateCaptured, magistrateSequence = _magistrateSequence,
                    magistrateLost = MagistrateEvents.Lost, magistratePending = MagistrateEvents.Count,
                    estateSequence = _estateSequence, estateLost = EstateEvents.Lost + EstateOfficers.Lost,
                    estatePending = EstateEvents.Count + EstateOfficers.Count, careerLosses = CareerLosses(),
                    militaryRules = new { normalWar = LineageRules.NORMAL_WAR_POLICY_ENABLED,
                        warLoyalty = LineageRules.WAR_LOYALTY_ENABLED, veteran = LineageRules.VETERAN_ENABLED },
                    decisionObserved = _sequence, decisionCaptured = _captured, decisionThrottled = _throttled,
                    decisionErrors = _errors, decisionEvicted = _evicted, spoolLost = _spoolLost,
                    decisionSource = "kernel evaluations include UI previews; no commitment inferred",
                    decisionSpool = Path.Combine(_root, "decisions"), maxSpoolBytes = SegmentBytes * SegmentCount };
            if (request.Command == "kingdoms") return Kingdoms(request);
            if (request.Command == "clans") return Clans(request);
            if (request.Command == "performance") return RuntimePerformanceSampler.Read(request);
            if (request.Command == "military-audit") return MilitaryAuditService.Read();
            if (request.Command == "military-stats") return MilitaryStats(request);
            if (request.Command == "army-orders")
                return ArmyOrderService.Read(request.EntityId, request.Offset, request.Limit);
            if (request.Command == "decisions")
            {
                if (request.EntityId.HasValue)
                    throw new InvalidOperationException("kernel inputs have no entity ID; query by sequence, entityUnknown=true");
                var entries = new JArray(); int skipped = 0; int matches = 0;
                int limit = Math.Min(request.Limit, 4);
                foreach (var item in Decisions)
                {
                    if ((long)item["sequence"] <= request.Since) continue;
                    matches++;
                    if (skipped++ < request.Offset || entries.Count >= limit) continue;
                    entries.Add(item.DeepClone());
                }
                return new { entries, matches, offset = request.Offset, limit,
                    hasMore = (long)request.Offset + entries.Count < matches,
                    oldestSequence = Decisions.Count == 0 ? 0 : (long)Decisions.Peek()["sequence"],
                    newestSequence = _sequence, observed = _sequence, captured = _captured,
                    throttled = _throttled, errors = _errors, evicted = _evicted, spoolLost = _spoolLost,
                    retentionGap = _evicted > 0 && (Decisions.Count == 0 || request.Since < (long)Decisions.Peek()["sequence"]),
                    entityUnknown = true, source = "passive_kernel_evaluation_not_committed_transaction" };
            }
            throw new InvalidOperationException("unknown read-only query");
        }

        private static object Kingdoms(RuntimeAuditRequest request)
        {
            var source = World.world.kingdoms.list; var entries = new List<object>(); int matches = 0;
            for (int i = 0; i < source.Count; i++)
            {
                var kingdom = source[i];
                if (kingdom == null || kingdom.data == null || (request.EntityId.HasValue && kingdom.data.id != request.EntityId.Value)) continue;
                int index = matches++;
                if (index < request.Offset || entries.Count >= request.Limit) continue;
                var loyalty = WarLoyaltySystem.Read(kingdom);
                var capacity = RealmCapacityService.Read(kingdom);
                LineageLedger.TryGetCountry(kingdom.data.id, out CountryRecord country);
                var phase = country?.Current()?.phaseState;
                bool currentPhase = phase != null && phase.evidenceVersion >= DynastyPhaseCore.EvidenceVersion;
                long currentLand = -1, currentPopulation = -1;
                if (currentPhase)
                    DynastyPhaseCore.CurrentBaseline(DynastyPhaseSystem.Read(phase), out currentLand, out currentPopulation);
                int prestige = RulerPrestigeService.Read(kingdom);
                entries.Add(new { id = kingdom.data.id, name = Clip(kingdom.data.name),
                    kingId = kingdom.data.kingID, royalClanId = kingdom.data.royal_clan_id,
                    rulerPrestige = new { points = prestige, loyalty = RulerPrestigeCore.Influence(prestige),
                        statsDirty = kingdom.king?.isStatsDirty() },
                    dynasty = new { index = country?.Current()?.index,
                        phase = currentPhase ? (int?)phase.phase : null,
                        observing = phase?.IsObserving() ?? true,
                        evidenceVersion = phase?.evidenceVersion,
                        lastObservedYear = phase?.lastObservedYear,
                        stableLand = phase?.stableLand, stablePopulation = phase?.stablePopulation,
                        currentLand, currentPopulation, currentSamples = phase?.currentObservations?.Count,
                        episodeLand = phase?.episodeLand, episodePopulation = phase?.episodePopulation,
                        peaceYears = phase?.peaceYears, peaceObservedYear = phase?.peaceObservedYear, lastWarYear = phase?.lastWarYear,
                        troughLand = phase?.troughLand, troughPopulation = phase?.troughPopulation,
                        firstImperialClaimYear = phase?.firstImperialClaimYear,
                        phaseLoyalty = DynastyPhaseSystem.LoyaltyFor(kingdom),
                        imperialLoyalty = DynastyPhaseSystem.ImperialLoyaltyFor(kingdom),
                        pacificationLoyalty = DynastyPhaseSystem.PacificationLoyaltyFor(kingdom) },
                    realmCapacity = new {
                        evidence = capacity.Evidence.ToString(), rulerId = capacity.RulerId,
                        stewardshipBeforeMultipliers = capacity.StewardshipBeforeMultipliers,
                        speciesCapacity = capacity.SpeciesCapacity,
                        otherActorCapacity = capacity.OtherActorCapacity,
                        vanillaManagementCapacity = capacity.VanillaManagementCapacity,
                        managementMultiplier = capacity.ManagementMultiplier,
                        vanillaCapacity = capacity.VanillaCapacity,
                        effectiveCapacity = capacity.EffectiveCapacity },
                    warLoyalty = new { applied = LineageRules.WAR_LOYALTY_ENABLED,
                        victory = loyalty.Victory, victoryKnown = loyalty.VictoryKnown,
                        pressure = loyalty.Pressure, pressureKnown = loyalty.Pressure.HasValue } });
            }
            return new { entries, matches, offset = request.Offset, limit = request.Limit,
                hasMore = (long)request.Offset + entries.Count < matches, year = Date.getCurrentYear() };
        }

        private static object Clans(RuntimeAuditRequest request)
        {
            var source = World.world.clans.list; var entries = new List<object>(); int matches = 0;
            for (int i = 0; i < source.Count; i++)
            {
                var clan = source[i];
                if (clan == null || clan.data == null || (request.EntityId.HasValue && clan.data.id != request.EntityId.Value)) continue;
                int index = matches++;
                if (index < request.Offset || entries.Count >= request.Limit) continue;
                entries.Add(new { id = clan.data.id, name = Clip(clan.data.name),
                    chiefId = clan.data.chief_id, founderId = clan.data.founder_actor_id,
                    cachedRegisteredMembers = clan.units.Count, memberCountSemantics = "vanilla_cached_registered_units_may_be_dirty" });
            }
            return new { entries, matches, offset = request.Offset, limit = request.Limit,
                hasMore = (long)request.Offset + entries.Count < matches, year = Date.getCurrentYear() };
        }

        private static object MilitaryStats(RuntimeAuditRequest request)
        {
            long actorId = request.EntityId.Value;
            Actor actor = World.world.units == null ? null : World.world.units.get(actorId);
            if (actor == null || actor.data == null || actor.data.id != actorId || !actor.isAlive())
                return new { actorId, status = "not_found", year = Date.getCurrentYear(), generation = _generation };

            Kingdom kingdom = actor.kingdom;
            City city = actor.city;
            Army army = actor.army;
            if (actor.isStatsDirty())
                return new { actorId, status = "stale_stats", statsDirty = true,
                    year = Date.getCurrentYear(), generation = _generation };

            BaseStats stats = actor.stats;
            if (stats == null)
                return new { actorId, status = "unavailable", reason = "stats_missing",
                    year = Date.getCurrentYear(), generation = _generation };

            bool immortal = actor.hasTrait("immortal");
            float lifespan = stats["lifespan"];
            bool hasLifespan = !immortal && lifespan > 0 && !float.IsInfinity(lifespan);
            VeteranProgress veteran = LineageLedger.WorldReady
                ? LineageLedger.ReadVeteran(actorId) : VeteranProgress.Unknown;
            bool veteranApplied = MilitaryCommandService.TryGetAppliedVeteranTier(actor, out int veteranTier);
            bool militaryApplied = MilitaryCommandService.TryGetAppliedMilitaryTiers(actor,
                out int commandTier, out int sovereignTier);
            bool movementKnown = MilitaryCommandService.TryGetSovereignMovement(actor,
                out bool inCombat, out float movementFactor);
            // Pump runs after MapBox.Update; the vanilla Parallel.ForEach jobs have joined.
            // This is a clean cached attribute read, not a new attribute settlement.
            return new {
                actorId,
                status = "ready",
                year = Date.getCurrentYear(),
                generation = _generation,
                sample = "clean_cached_stats_at_map_update_end",
                sampledFrame = Time.frameCount,
                statsDirty = false,
                name = Clip(actor.data.name),
                age = actor.getAge(),
                ageKnown = true,
                immortal,
                effectiveLifespan = hasLifespan ? (float?)lifespan : null,
                effectiveLifespanKnown = hasLifespan,
                kingdomId = kingdom == null || kingdom.data == null ? -1L : kingdom.data.id,
                cityId = city == null || city.data == null ? -1L : city.data.id,
                armyId = army == null || army.data == null ? -1L : army.data.id,
                isKing = actor.isKing(),
                isCityLeader = actor.isCityLeader(),
                isWarrior = actor.isWarrior(),
                diplomacy = stats["diplomacy"],
                stewardship = stats["stewardship"],
                warfare = stats["warfare"],
                intelligence = stats["intelligence"],
                damage = stats["damage"],
                maximumHealth = actor.getMaxHealth(),
                armor = stats["armor"],
                speed = stats["speed"],
                appliedCommandTier = militaryApplied ? (int?)commandTier : null,
                appliedCommandTierKnown = militaryApplied,
                sovereignBonus = new {
                    appliedTier = militaryApplied ? (int?)sovereignTier : null,
                    appliedKnown = militaryApplied,
                    armor = militaryApplied ? (int?)MilitaryCommandCore.GetSovereignArmor(sovereignTier) : null,
                    outOfCombatSpeedBonus = militaryApplied ? (float?)MilitaryCommandCore.GetSovereignMovement(sovereignTier) : null,
                    movementKnown,
                    inCombat = movementKnown ? (bool?)inCombat : null,
                    movementFactor = movementKnown ? (float?)movementFactor : null },
                veteranBonus = new {
                    firstObservedYear = veteran.FirstObservedYear,
                    completedYears = veteran.CompletedYears,
                    serviceYears = veteran.ServiceYears,
                    earnedTier = veteran.Tier,
                    appliedTier = veteranApplied ? (int?)veteranTier : null,
                    appliedKnown = veteranApplied,
                    damageMultiplier = veteranApplied ? (float?)VeteranCore.DamageBonus(veteranTier) : null,
                    speedMultiplier = veteranApplied ? (float?)VeteranCore.SpeedBonus(veteranTier) : null,
                    armor = veteranApplied ? (int?)VeteranCore.ArmorBonus(veteranTier) : null
                },
                unmodifiedCombatBaseline = actor.isWarrior() && MilitaryCommandService.TryGetUnmodified(actor,
                    out float baseHealth, out float baseDamage)
                    ? (object)new { damage = baseDamage, maximumHealth = baseHealth }
                    : null
            };
        }

        internal static bool CanObserve => _enabled && _ready && _mode != "performance";

        internal static Evaluation Begin(string kind, object request, string source = "kernel_evaluation_may_include_ui_preview")
        {
            if (!CanObserve) return null;
            _sequence++;
            long now = Now();
            if (now < _nextCapture) { _throttled++; return null; }
            _nextCapture = now + 1000;
            try
            {
                var copy = RuntimeAuditSnapshot.Capture(request);
                var entry = new JObject {
                    ["protocol"] = RuntimeAuditProtocol.Version, ["session"] = Session,
                    ["generation"] = _generation, ["sequence"] = _sequence,
                    ["capturedUnixMs"] = now, ["year"] = Date.getCurrentYear(), ["kind"] = kind,
                    ["entityUnknown"] = true, ["source"] = source,
                    ["committedTransaction"] = false, ["request"] = copy.Value,
                    ["collectionCounts"] = copy.CollectionCounts,
                    ["truncated"] = copy.Truncated, ["replayable"] = copy.Complete };
                if (entry.ToString(Formatting.None).Length > MaxSnapshotChars)
                {
                    entry["request"] = JValue.CreateNull(); entry["replayable"] = false;
                    ((JArray)entry["truncated"]).Add(new JObject { ["path"] = "$", ["reason"] = "snapshot_byte_budget" });
                }
                return new Evaluation { Event = entry, Complete = (bool)entry["replayable"], Generation = _generation };
            }
            catch (Exception e) { _errors++; Warn(e); return null; }
        }

        internal static void End(Evaluation evaluation, object result)
        {
            if (evaluation == null || evaluation.Generation != _generation) return;
            try
            {
                var copy = RuntimeAuditSnapshot.Capture(result);
                evaluation.Event["decision"] = copy.Value;
                evaluation.Event["replayable"] = evaluation.Complete && copy.Complete;
                foreach (var marker in copy.Truncated)
                    ((JArray)evaluation.Event["truncated"]).Add(marker.DeepClone());
                if (Decisions.Count >= RingCapacity) { Decisions.Dequeue(); _evicted++; }
                Decisions.Enqueue(evaluation.Event);
                if (Pending.Count >= RingCapacity) { Pending.Dequeue(); _spoolLost++; }
                Pending.Enqueue(evaluation.Event.ToString(Formatting.None));
                _captured++;
            }
            catch (Exception e) { _errors++; Warn(e); }
        }

        internal static void Fail(Evaluation evaluation, Exception error)
        {
            try
            {
                if (evaluation == null || error == null || evaluation.Generation != _generation) return;
                evaluation.Complete = false;
                string message;
                try { message = error.Message; }
                catch { message = "<message unavailable>"; }
                evaluation.Event["kernelException"] = Clip(error.GetType().Name + ": " + message);
                _errors++;
                End(evaluation, null);
            }
            catch { _errors++; } // Diagnostics must never replace the business exception.
        }

        private static void FlushPending()
        {
            if (Pending.Count == 0) return;
            string folder = Path.Combine(_root, "decisions"); Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "evaluations.jsonl");
            int flushed = 0;
            while (Pending.Count > 0 && flushed++ < 4)
            {
                string line = Pending.Peek();
                if (File.Exists(path) && new FileInfo(path).Length + Encoding.UTF8.GetByteCount(line) + 1 > SegmentBytes)
                {
                    string last = path + "." + (SegmentCount - 1);
                    if (File.Exists(last)) File.Delete(last);
                    for (int i = SegmentCount - 2; i >= 1; i--)
                        if (File.Exists(path + "." + i)) File.Move(path + "." + i, path + "." + (i + 1));
                    File.Move(path, path + ".1");
                }
                File.AppendAllText(path, line + "\n", new UTF8Encoding(false)); Pending.Dequeue();
            }
        }

        private static void PruneResponses()
        {
            string folder = Path.Combine(_root, "responses");
            if (!Directory.Exists(folder)) return;
            var files = new DirectoryInfo(folder).GetFiles("*.json");
            if (files.Length <= 256) return;
            Array.Sort(files, (a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));
            for (int i = 0; i < files.Length - 256; i++) files[i].Delete();
        }

        private static string Clip(string value)
        { return value == null ? string.Empty : value.Length <= 256 ? value : value.Substring(0, 256); }
        private static long Now() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        private static void Warn(Exception error)
        {
            try
            {
                long now = Now(); if (now < _lastWarning + 60000) return; _lastWarning = now;
                UnityEngine.Debug.LogWarning("[CN_RuntimeAudit] diagnostic failed: " + error.GetType().Name + ": " + error.Message);
            }
            catch { } // Even a custom Exception.Message or logger can fail.
        }
    }
}
