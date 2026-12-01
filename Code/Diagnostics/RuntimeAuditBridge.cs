using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Chinese_Name.debug;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Chinese_Name.diagnostics
{
    /// <summary>Opt-in diagnostic sidecar. It never calls a succession service or writes world data.</summary>
    internal static class RuntimeAuditBridge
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
        private static readonly Queue<JObject> Decisions = new Queue<JObject>();
        private static readonly Queue<string> Pending = new Queue<string>();
        private static string _root;
        private static bool _enabled;
        private static bool _ready;
        private static bool _transition = true;
        private static MapBox _world;
        private static int _stable;
        private static int _generation;
        private static long _nextPoll;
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
                Decisions.Clear();
                _sequence = _captured = _throttled = _errors = _evicted = 0;
                if (_enabled) WriteReady(Now());
            }
            catch (Exception e) { Warn(e); }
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
                if (now < _nextPoll) return;
                _nextPoll = now + 1000;
                bool enabled = File.Exists(Path.Combine(_root, "enable"));
                if (!enabled)
                {
                    if (_enabled)
                    {
                        _ready = false; _reason = "disabled"; WriteReady(now);
                        Decisions.Clear(); Pending.Clear();
                    }
                    _enabled = false;
                    return;
                }
                _enabled = true;
                WriteReady(now);
                FlushPending();
                RuntimeAuditProtocol.ProcessNext(_root, Session, _generation, _ready, now, Query);
                if (now >= _nextPrune) { _nextPrune = now + 60000; PruneResponses(); }
            }
            catch (Exception e) { Warn(e); }
        }

        private static void WriteReady(long now)
        {
            RuntimeAuditProtocol.AtomicJson(Path.Combine(_root, "ready.json"), new {
                protocol = RuntimeAuditProtocol.Version, session = Session, generation = _generation,
                pid = Process.GetCurrentProcess().Id, ready = _ready, heartbeatUnixMs = now,
                reason = _reason, readOnly = true,
                assembly = typeof(RuntimeAuditBridge).Assembly.ManifestModule.ModuleVersionId.ToString("N"),
                decisionSource = "passive_kernel_evaluation_not_committed_transaction" });
        }

        private static object Query(RuntimeAuditRequest request)
        {
            if (request.Command == "status")
                return new { year = Date.getCurrentYear(), ledgerReady = LineageLedger.WorldReady,
                    ledgerReadOnly = LineageLedger.ReadOnly, foreignLedgerVersion = LineageLedger.ForeignVersion,
                    kingdoms = World.world.kingdoms.list.Count, clans = World.world.clans.list.Count,
                    decisionObserved = _sequence, decisionCaptured = _captured, decisionThrottled = _throttled,
                    decisionErrors = _errors, decisionEvicted = _evicted, spoolLost = _spoolLost,
                    decisionSource = "kernel evaluations include UI previews; no commitment inferred",
                    decisionSpool = Path.Combine(_root, "decisions"), maxSpoolBytes = SegmentBytes * SegmentCount };
            if (request.Command == "kingdoms") return Kingdoms(request);
            if (request.Command == "clans") return Clans(request);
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
                entries.Add(new { id = kingdom.data.id, name = Clip(kingdom.data.name),
                    kingId = kingdom.data.kingID, royalClanId = kingdom.data.royal_clan_id });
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

        internal static Evaluation Begin(string kind, object request)
        {
            if (!_enabled || !_ready) return null;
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
                    ["entityUnknown"] = true, ["source"] = "kernel_evaluation_may_include_ui_preview",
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
