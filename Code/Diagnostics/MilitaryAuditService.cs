using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Chinese_Name.lineage;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Chinese_Name.diagnostics;

/// <summary>Opt-in military evidence. Observes existing transactions; never issues game commands.</summary>
internal static partial class MilitaryAuditService
{
    internal static readonly string[] Capabilities =
        { "military-events-v1", "military-trace-v1", "military-save-link-v1" };
    private static string _root, _session;
    private static bool _enabled;
    private static int _generation = -1;
    private static bool _ready, _hooksInstalled;
    private static long _sequence, _eventsWritten, _tracesWritten, _errors, _lastSampleUnixMs;
    private static long _nextSample, _tracePart;
    private static string _lastError;
    private static Transaction _pendingLoad;
    private static readonly ConditionalWeakTable<SavedMap, Transaction> MapInputs = new();

    internal sealed class Transaction
    {
        internal string Kind, Session, Root;
        internal int Generation;
        internal long Started;
        internal JObject Before;
        internal readonly JObject Context = new();
        internal readonly List<Army> Armies = new();
        internal readonly Dictionary<Army, long> ArmyIds = new();
        internal readonly Dictionary<long, Actor> Members = new();
        internal MapBox World;
        internal City City;
        internal bool Complete = true;
        internal string FilePath;
        internal long FileLength = -1, FileTicks = -1;
        internal object CaptainHistoryEntry;
    }

    internal static void HooksInstalled() => _hooksInstalled = true;

    internal static void Configure(string root, string session, int generation, bool ready, bool enabled = true)
    {
        _enabled = enabled;
        if (!enabled) _pendingLoad = null;
        if (_session != session || _generation != generation)
        {
            _session = session;
            _generation = generation;
            _root = Path.Combine(root, "military", session, generation.ToString());
            _sequence = _eventsWritten = _tracesWritten = _errors = _lastSampleUnixMs = 0;
            _nextSample = _tracePart = 0;
            _lastError = null;
            Labels = new();
        }
        _ready = ready;
    }

    internal static void Invalidate()
    {
        _ready = false;
        _nextSample = 0;
    }

    // The bridge supplies its cached opt-in state with readiness; ordinary frames do no disk polling.
    private static bool CanCapture => _ready && World.world != null;

    internal static object Read() => new
    {
        schema = 1, capabilities = Capabilities, enabled = _enabled, ready = _ready,
        hooksInstalled = _hooksInstalled, root = _root,
        eventsWritten = _eventsWritten, tracesWritten = _tracesWritten,
        errors = _errors, lastError = _lastError, lastSampleUnixMs = _lastSampleUnixMs,
        sequence = _sequence, sampleIntervalMilliseconds = 500,
        pendingLoad = _pendingLoad != null,
        currentScene = ReadScene(),
        coverage = new
        {
            events = "synchronous_before_after_actual_transactions",
            roster = "all_actual_actor_army_links_without_member_or_army_cap",
            trace = "all_live_armies_every_500ms_wall_time_no_expiry",
            retention = "append_only_events_and_gzip_trace_segments_no_rotation_deletion",
            saveLink = "successful_map_write_and_identical_sha256_only",
            scene = "terrain_and_label_draw_callbacks_recorded_pixels_and_occlusion_unproven",
            gaps = "frame_and_worldTime_recorded_no_interpolation"
        }
    };

    internal static Transaction Begin(string kind, City city = null, Army army = null)
    {
        if (!CanCapture) return null;
        try
        {
            var transaction = new Transaction
            {
                Kind = kind, Session = _session, Generation = _generation, Root = _root,
                World = World.world, City = city, Started = Now()
            };
            transaction.Context["cityId"] = city?.data?.id ?? -1;
            transaction.Context["kingdomId"] = city?.kingdom?.data?.id ?? -1;
            if (city?.kingdom != null)
            {
                var cities = new JArray();
                foreach (City owned in city.kingdom.getCities())
                    if (owned?.data != null) cities.Add(owned.data.id);
                transaction.Context["kingdomCityIds"] = cities;
            }
            foreach (Army current in World.world.armies)
            {
                if (current?.data == null) continue;
                if (army != null ? current != army :
                    city != null && ArmyAffiliationService.ReadKingdom(current) != city.kingdom) continue;
                transaction.Armies.Add(current);
                transaction.ArmyIds[current] = current.data.id;
            }
            // New armies can be observed before their manager list has been rebuilt.
            if (army?.data != null && !transaction.Armies.Contains(army))
            {
                transaction.Armies.Add(army);
                transaction.ArmyIds[army] = army.data.id;
            }
            transaction.Before = Snapshot(transaction, false);
            return transaction;
        }
        catch (Exception error) { Fault(error); return null; }
    }

    internal static void End(Transaction transaction, Exception error = null)
    {
        if (transaction == null) return;
        try
        {
            if (transaction.World != World.world || transaction.Session != _session ||
                transaction.Generation != _generation)
            {
                transaction.Complete = false;
                transaction.Context["worldChanged"] = true;
            }
            var tail = transaction.Kind == "save" ? RuntimePerformance.CurrentSaveTail : null;
            double started = tail != null ? RuntimePerformanceSampler.MonotonicMs : 0;
            JObject after = transaction.Complete ? Snapshot(transaction, true) : null;
            if (tail != null && after != null) tail.snapshotMs = RuntimePerformanceSampler.MonotonicMs - started;
            if (transaction.City != null)
            {
                long owner = transaction.City.kingdom?.data?.id ?? -1;
                transaction.Context["cityKingdomIdAfter"] = owner;
                if (transaction.Kind == "capture")
                    transaction.Context["captureCompleted"] =
                        owner != (long)transaction.Context["kingdomId"];
            }
            if (tail != null) started = RuntimePerformanceSampler.MonotonicMs;
            WriteEvent(transaction, after, error);
            if (tail != null) tail.eventWriteMs = RuntimePerformanceSampler.MonotonicMs - started;
        }
        catch (Exception diagnosticError) { Fault(diagnosticError); }
    }

    internal static Transaction BeginSave(string folder, bool compress)
    {
        Transaction transaction = Begin("save");
        if (transaction == null) return null;
        try
        {
            transaction.FilePath = Path.GetFullPath(Path.Combine(folder, compress ? "map.wbox" : "map.wbax"));
            transaction.Context["path"] = transaction.FilePath;
            Stamp(transaction.FilePath, out transaction.FileLength, out transaction.FileTicks);
        }
        catch (Exception error)
        {
            transaction.Complete = false;
            Fault(error);
        }
        return transaction;
    }

    internal static void EndSave(Transaction transaction, Exception error)
    {
        if (transaction == null) return;
        try
        {
            var tail = RuntimePerformance.CurrentSaveTail;
            double started = tail != null ? RuntimePerformanceSampler.MonotonicMs : 0;
            Stamp(transaction.FilePath, out long length, out long ticks);
            bool written = error == null && length >= 0 &&
                (length != transaction.FileLength || ticks != transaction.FileTicks);
            transaction.Context["mapWritten"] = written;
            transaction.Context["mapSha256"] = written ? HashFile(transaction.FilePath) : null;
            if (tail != null && written) tail.fingerprintMs = RuntimePerformanceSampler.MonotonicMs - started;
        }
        catch (Exception diagnosticError)
        {
            transaction.Context["mapWritten"] = false;
            transaction.Complete = false;
            Fault(diagnosticError);
        }
        End(transaction, error);
    }

    internal static Transaction BeginMapRead(string folder, bool workshop = false)
    {
        if (!_enabled) return null;
        try
        {
            // Workshop reads a separate global path; a normal-directory guess cannot prove its input.
            if (workshop || string.IsNullOrEmpty(folder)) return null;
            string file = null;
            foreach (string name in new[] { "map.wbox", "map.wbax", "map.json" })
            {
                string candidate = Path.GetFullPath(Path.Combine(folder, name));
                if (!File.Exists(candidate)) continue;
                file = candidate;
                break;
            }
            if (file == null) return null;
            var read = new Transaction { FilePath = file, Started = Now() };
            read.Context["path"] = file;
            read.Context["mapSha256"] = HashFile(file);
            return read;
        }
        catch (Exception error) { Fault(error); return null; }
    }

    internal static void EndMapRead(Transaction read, SavedMap map, Exception error)
    {
        if (read == null || map == null || error != null) return;
        try
        {
            if ((string)read.Context["mapSha256"] != HashFile(read.FilePath)) return;
            MapInputs.Remove(map);
            MapInputs.Add(map, read);
        }
        catch (Exception diagnosticError) { Fault(diagnosticError); }
    }

    internal static void PrepareLoad(string path, SavedMap map = null)
    {
        _pendingLoad = null;
        if (!_enabled) return;
        try
        {
            _pendingLoad = new Transaction { Kind = "load", Started = Now() };
            _pendingLoad.Context["path"] = path;
            _pendingLoad.Context["mapSha256"] = null;
            _pendingLoad.Context["inputKnown"] = false;
            // Tie the actual deserialized object to its disk read, not just a caller-supplied directory.
            if (map != null && MapInputs.TryGetValue(map, out Transaction read))
            {
                _pendingLoad.Context.Merge(read.Context);
                _pendingLoad.Context["inputKnown"] = true;
                MapInputs.Remove(map);
            }
        }
        catch (Exception error) { _pendingLoad = null; Fault(error); }
    }

    internal static void CancelLoad(Exception error)
    {
        if (error == null) return;
        _pendingLoad = null;
        Fault(error);
    }

    internal static void NewWorld() => _pendingLoad = null;

    internal static Transaction CaptainBegin(Army army, bool fromLoad)
    {
        if (fromLoad) return null;
        Transaction transaction = Begin("captain-change", army: army);
        if (transaction != null)
        {
            transaction.Context["previousCaptainId"] = army?.getCaptain()?.data?.id ?? -1;
            var history = army?.data?.past_captains;
            transaction.Context["historyEntryCountBefore"] = history?.Count ?? 0;
            transaction.CaptainHistoryEntry = history?.Count > 0 ? history[history.Count - 1] : null;
        }
        return transaction;
    }

    internal static void CaptainEnd(Transaction transaction, Army army, Exception error)
    {
        if (transaction == null) return;
        long captain = army?.getCaptain()?.data?.id ?? -1;
        var history = army?.data?.past_captains;
        object latest = history?.Count > 0 ? history[history.Count - 1] : null;
        bool entryAdded = latest != null && !ReferenceEquals(transaction.CaptainHistoryEntry, latest);
        if (error == null && (long)transaction.Context["previousCaptainId"] == captain && !entryAdded) return;
        transaction.Context["captainId"] = captain;
        transaction.Context["historyEntryCountAfter"] = history?.Count ?? 0;
        transaction.Context["historyEntryAdded"] = entryAdded;
        transaction.Context["fromLoad"] = false;
        End(transaction, error);
    }

    internal static void Pump(long now)
    {
        if (!CanCapture) return;
        try
        {
            if (_pendingLoad != null)
            {
                Transaction pending = _pendingLoad;
                _pendingLoad = null;
                Transaction loaded = Begin("load");
                if (loaded != null)
                {
                    loaded.Started = pending.Started;
                    loaded.Context.Merge(pending.Context);
                    loaded.Before = null;
                    End(loaded);
                }
            }
            if (now < _nextSample) return;
            _nextSample = now + 500;
            CaptureTrace(now);
        }
        catch (Exception error) { Fault(error); }
    }

    private static void WriteEvent(Transaction transaction, JObject after, Exception error)
    {
        long sequence = ++_sequence;
        var row = new JObject
        {
            ["schema"] = 1, ["session"] = transaction.Session, ["generation"] = transaction.Generation,
            ["eventId"] = Guid.NewGuid().ToString("N"), ["sequence"] = sequence, ["kind"] = transaction.Kind,
            ["frame"] = Time.frameCount, ["year"] = Date.getCurrentYear(),
            ["worldTime"] = World.world?.getCurWorldTime(),
            ["capturedUnixMs"] = transaction.Started, ["completedUnixMs"] = Now(),
            ["snapshotComplete"] = transaction.Complete, ["error"] = error?.GetType().Name,
            ["context"] = transaction.Context, ["before"] = transaction.Before, ["after"] = after
        };
        string directory = Path.Combine(transaction.Root, "events");
        Directory.CreateDirectory(directory);
        // Unique files are not rotated away while the external reviewer sleeps.
        string target = Path.Combine(directory, sequence.ToString("D12") + "-" + (string)row["eventId"] + ".json");
        string temporary = target + ".tmp";
        File.WriteAllText(temporary, row.ToString(Formatting.None), new UTF8Encoding(false));
        File.Move(temporary, target);
        _eventsWritten++;
    }

    private static void Stamp(string path, out long length, out long ticks)
    {
        var file = path == null ? null : new FileInfo(path);
        length = file?.Exists == true ? file.Length : -1;
        ticks = file?.Exists == true ? file.LastWriteTimeUtc.Ticks : -1;
    }

    private static string HashFile(string path)
    {
        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(source)).Replace("-", "").ToLowerInvariant();
    }

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static void Fault(Exception error)
    {
        _errors++;
        _lastError = error.GetType().Name;
        try { Debug.LogWarning("[CN_MilitaryAudit] collection failed: " + _lastError); }
        catch { }
    }

    internal static void DiagnosticFault(Exception error) => Fault(error);
}
