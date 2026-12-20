using System;
using System.Collections.Generic;

namespace Chinese_Name.diagnostics
{
    /// <summary>
    /// Bounded, wall-clock frame statistics. No Unity, game, disk, forced GC or business getters.
    /// Caller supplies monotonic milliseconds; query snapshots are detached from the live counters.
    /// </summary>
    internal static partial class RuntimePerformance
    {
        internal const int WindowSeconds = 60;
        internal const int RetainedWindows = 20;
        internal const int MaxScopes = 80;
        private const int MaxFrameScopes = 48;
        private const int MaxCounters = 32;
        private const int MaxReportedFrameScopes = 8;
        private const double SlowFrameThresholdMs = 1000.0;
        private const double FrameScopeThresholdMs = 250.0;
        internal enum Context { Playing, Paused, Background, Loading, Saving, Transition }
        private static readonly string[] ContextNames = { "playing", "paused", "background", "loading", "saving", "transition" };
        private static readonly object Gate = new object();
        internal enum Phase
        {
            Simulation, Actors, Armies, Path, MapLayers, Cities, Buildings, Tiles, Visibility, Render,
            Chronicle, ChronicleSave, GodTools, Toolkit, Overhaul, Companion, Unlock
        }
        private static readonly string[] PhaseNames = Enum.GetNames(typeof(Phase));
        private static readonly Timing[] FramePhases = new Timing[PhaseNames.Length];
        private static readonly Timing[] PlayingPhases = new Timing[PhaseNames.Length];
        private static readonly Timing[] AllPhases = new Timing[PhaseNames.Length];
        private static long _phaseChildren;
        private static int _mainThread;

        // 同一线程同步嵌套。子调用已计入其自身项目，父调用只取剩余时间。
        internal readonly struct PhaseTimer
        {
            private readonly long _start, _children, _epoch;
            private readonly Phase _phase;

            internal PhaseTimer(Phase phase, long start)
            {
                _phase = phase;
                _start = start;
                _children = _phaseChildren;
                _epoch = _captureEpoch;
            }

            internal void Finish(long end)
            {
                if (_start == 0 || !_enabled || _epoch != _captureEpoch || end < _start) return;
                long elapsed = end - _start;
                long own = elapsed - (_phaseChildren - _children);
                if (own < 0) return;
                _phaseChildren += own;
                ref Timing row = ref FramePhases[(int)_phase];
                double ms = PerfProbe.Milliseconds(own);
                row.Total += ms;
                row.Max = Math.Max(row.Max, ms);
                row.Count++;
            }
        }

        internal static PhaseTimer StartPhase(Phase phase) =>
            _enabled && Environment.CurrentManagedThreadId == _mainThread
                ? new PhaseTimer(phase, System.Diagnostics.Stopwatch.GetTimestamp()) : default;

        private static void AccumulatePhases(Timing[] totals)
        {
            for (int i = 0; i < totals.Length; i++)
            {
                ref Timing total = ref totals[i];
                total.Count += FramePhases[i].Count;
                total.Total += FramePhases[i].Total;
                total.Max = Math.Max(total.Max, FramePhases[i].Max);
            }
        }

        private static object ReadPhases(Timing[] totals)
        {
            var result = new Dictionary<string, object>();
            for (int i = 0; i < totals.Length; i++)
            {
                Timing t = totals[i];
                if (t.Count > 0) result.Add(PhaseNames[i], new { calls = t.Count,
                    totalMs = Math.Round(t.Total, 3), maxMs = Math.Round(t.Max, 3) });
            }
            return result;
        }
        private static readonly Queue<object> History = new Queue<object>();
        private static readonly Distribution All = new Distribution();
        private static readonly Distribution[] ByContext = {
            new Distribution(), new Distribution(), new Distribution(),
            new Distribution(), new Distribution(), new Distribution()
        };
        private static readonly Dictionary<string, Timing> Scopes = new Dictionary<string, Timing>(MaxScopes);
        private static readonly Dictionary<string, long> Counters = new Dictionary<string, long>(MaxCounters);
        private static long _counterOverflow;
        private static readonly Dictionary<string, Timing> FrameScopes = new Dictionary<string, Timing>(MaxFrameScopes);
        private static readonly SlowFrame[] Worst = new SlowFrame[8];
        private static volatile bool _enabled;
        private static bool _baseline, _saving, _interrupted;
        private static double _previousMs, _startMs;
        private static Context _previousContext;
        private static long _startUnixMs, _sequence, _scopeOverflow, _saveAttempts, _saveCompleted;
        private static long _captureEpoch;
        private static int _startYear, _endYear, _worstCount;
        private static long _frameSequence;
        private static double _frameStartMs;
        private static int _frameScopeOverflow;
        private static bool _frameOpen;
        private static double? _auditEndMs, _saveStartMs, _saveEndMs;
        private static int _frameSaveAttempts;
        private static SaveTail _saveTail;
        private static MemorySample _memoryStart, _memoryLast;
        private static long? _heapMin, _heapMax, _privateMax, _workingMax;
        private static object _lastSave;
        private static double _slowestProofMs;
        private static object _slowestProof;
        private static string _fault;

        // Resources unavailable on this runtime remain null, never zero substitutes.
        internal sealed class MemorySample
        {
            public long sampledUnixMs;
            public long? managedHeapBytes, workingSetBytes, privateBytes;
            public long? unityAllocatedBytes, unityReservedBytes, unityUnusedReservedBytes;
            public double? processCpuPercent;
            public int? gc0, gc1, gc2;
            public string processMemorySource;
            public string error;
        }
        private struct Timing
        {
            internal long Count;
            internal double Total, Max, Last;
        }
        private struct SlowFrame
        {
            public double durationMs;
            public long endedUnixMs;
            public int year;
            public string context;
            public long frameSequence;
            public double? updateMs;
            public double? previousAuditMs, otherBetweenUpdatesMs;
            public double? beforeSaveMs, afterSaveMs;
            public object saveTail;
            public object[] scopes;
            public int scopeOverflow;
        }

        // 仅成功落账的单次保存建表。后续回调持有本帧的对象，换图后无法写入下一帧。
        internal sealed class SaveTail
        {
            internal double? fingerprintMs, snapshotMs, eventWriteMs, cleanupMs;
            internal double? autoReturned, simulationStart, simulationEnd;

            internal object Read(double start, double end)
            {
                double? returned = autoReturned >= start && autoReturned <= end ? autoReturned : null;
                bool simulated = simulationStart >= returned && simulationEnd >= simulationStart && simulationEnd <= end;
                double? simulationMs = simulated ? simulationEnd - simulationStart : null;
                return new {
                    fingerprintMs, snapshotMs, eventWriteMs, cleanupMs,
                    autoOtherMs = returned - start - fingerprintMs.GetValueOrDefault() - snapshotMs.GetValueOrDefault()
                        - eventWriteMs.GetValueOrDefault() - cleanupMs.GetValueOrDefault(),
                    simulationMs, updateOtherMs = end - returned - simulationMs.GetValueOrDefault()
                };
            }
        }

        internal static SaveTail CurrentSaveTail => _enabled && _frameOpen && _frameSaveAttempts == 1 ? _saveTail : null;

        internal static void EndAutoSave(double started, double ended)
        {
            var tail = CurrentSaveTail;
            if (tail != null && started >= _frameStartMs && started <= _saveStartMs && ended >= _saveEndMs)
                tail.autoReturned = ended;
        }

        static partial void ReadEnabled(ref bool enabled) => enabled = _enabled;
        static partial void ReadEpoch(ref long epoch)
        {
            if (!_enabled) return;
            lock (Gate) if (_enabled) epoch = _captureEpoch;
        }

        internal static void SetEnabled(bool enabled)
        {
            lock (Gate)
            {
                if ((_enabled == enabled && _fault == null) || (enabled && _fault != null)) return;
                long sequence = _sequence;
                _enabled = enabled;
                Reset();
                // A diagnostics toggle is not a world change. Preserve sequence
                // progress and expose an epoch change so collectors report the gap.
                _sequence = sequence;
            }
        }

        internal static void Reset()
        {
            lock (Gate)
            {
                History.Clear();
                _sequence = 0;
                _captureEpoch++;
                _phaseChildren = 0;
                Array.Clear(FramePhases, 0, FramePhases.Length);
                _frameSequence = 0;
                _baseline = _saving = _interrupted = false;
                _auditEndMs = _saveStartMs = _saveEndMs = null;
                _frameSaveAttempts = 0;
                _saveTail = null;
                _lastSave = null;
                _fault = null;
                _memoryStart = _memoryLast = null;
                _frameOpen = false;
                FrameScopes.Clear();
                _frameScopeOverflow = 0;
                ClearWindow();
            }
        }

        static partial void ReportFault(Exception error)
        {
            // Diagnosis must never replace a game exception or turn into repeated hot-path logging.
            lock (Gate) { _enabled = false; _fault = error.GetType().Name; _baseline = false; }
        }

        static partial void RecordSaveAttempt(double nowMs) => BeginSave(nowMs);

        internal static void BeginSave(double nowMs)
        {
            if (!_enabled) return;
            lock (Gate)
            {
                _saving = true;
                _saveAttempts++;
                if (_frameOpen && ++_frameSaveAttempts == 1) _saveStartMs = nowMs;
            }
        }

        internal static void EndAudit(double nowMs)
        {
            if (!_enabled) return;
            lock (Gate)
                if (_baseline && !_frameOpen && nowMs >= _previousMs) _auditEndMs = nowMs;
        }

        internal static void ContextChanged()
        {
            if (!_enabled) return;
            lock (Gate) { _interrupted = true; }
        }

        static partial void RecordSave(object details)
        {
            if (!_enabled) return;
            lock (Gate) { _lastSave = details; _saveCompleted++; }
        }

        /// <summary>MapBox.Update 前缀：为本次更新建立有界同帧上下文。</summary>
        internal static void BeginFrame(double monotonicMs)
        {
            if (!_enabled || double.IsNaN(monotonicMs) || double.IsInfinity(monotonicMs)) return;
            lock (Gate)
            {
                if (!_enabled) return;
                // 帧尾的采集已占用下一个时间间隔，保留其明细直到下次 Frame。
                if (_frameOpen)
                {
                    _frameScopeOverflow = 0;
                    FrameScopes.Clear();
                }
                _frameOpen = true;
                _mainThread = Environment.CurrentManagedThreadId;
                _frameSaveAttempts = 0;
                _saveTail = null;
                _saveStartMs = _saveEndMs = null;
                _frameStartMs = monotonicMs;
                _frameSequence++;
            }
        }

        internal static void RecordSlowProof(long captureEpoch, double elapsedMs, object details)
        {
            lock (Gate)
            {
                if (!_enabled || captureEpoch != _captureEpoch || elapsedMs <= _slowestProofMs) return;
                _slowestProofMs = elapsedMs;
                _slowestProof = new { frameSequence = _frameSequence, elapsedMs, details };
            }
        }

        static partial void RecordCount(string name, int amount)
        {
            if (!_enabled || string.IsNullOrEmpty(name) || name.Length > 64 || amount < 0) return;
            lock (Gate)
            {
                if (!_enabled) return;
                if (!Counters.TryGetValue(name, out long previous) && Counters.Count >= MaxCounters)
                {
                    _counterOverflow++;
                    return;
                }
                Counters[name] = previous + amount;
            }
        }

        static partial void RecordScope(string name, double milliseconds, long captureEpoch)
        {
            if (!_enabled || name == null || name.Length > 96 ||
                milliseconds < 0 || double.IsNaN(milliseconds) || double.IsInfinity(milliseconds)) return;
            lock (Gate)
            {
                if (captureEpoch >= 0 && captureEpoch != _captureEpoch) return;
                if (_frameOpen && name == "Save.Total" && _frameSaveAttempts == 1)
                {
                    _saveEndMs = _saveStartMs + milliseconds;
                    _saveTail = new SaveTail();
                }
                if (!Scopes.TryGetValue(name, out Timing timing) && Scopes.Count >= MaxScopes)
                { _scopeOverflow++; return; }
                timing.Count++;
                timing.Total += milliseconds;
                timing.Max = Math.Max(timing.Max, milliseconds);
                timing.Last = milliseconds;
                Scopes[name] = timing;

                if (_frameOpen || (_baseline && name.StartsWith("Diagnostics.", StringComparison.Ordinal)))
                {
                    if (!FrameScopes.TryGetValue(name, out Timing frameTiming) &&
                        FrameScopes.Count >= MaxFrameScopes)
                    {
                        _frameScopeOverflow++;
                    }
                    else
                    {
                        frameTiming.Count++;
                        frameTiming.Total += milliseconds;
                        frameTiming.Max = Math.Max(frameTiming.Max, milliseconds);
                        frameTiming.Last = milliseconds;
                        FrameScopes[name] = frameTiming;
                    }
                }
            }
        }

        internal static void Memory(MemorySample sample)
        {
            if (!_enabled || sample == null) return;
            lock (Gate)
            {
                if (_memoryStart == null) _memoryStart = sample;
                _memoryLast = sample;
                _heapMin = Min(_heapMin, sample.managedHeapBytes);
                _heapMax = Max(_heapMax, sample.managedHeapBytes);
                _privateMax = Max(_privateMax, sample.privateBytes);
                _workingMax = Max(_workingMax, sample.workingSetBytes);
            }
        }

        internal static void Frame(double monotonicMs, long unixMs, Context context, int year)
        {
            if (!_enabled) return;
            lock (Gate)
            {
                double? updateMs = _frameOpen ? monotonicMs - _frameStartMs : (double?)null;
                if (updateMs.HasValue &&
                    (double.IsNaN(updateMs.Value) || double.IsInfinity(updateMs.Value) || updateMs.Value < 0))
                    updateMs = null;
                long frameSequence = _frameSequence;
                int frameScopeOverflow = _frameScopeOverflow;
                object[] frameScopes = null;
                if (updateMs >= FrameScopeThresholdMs || (_baseline && monotonicMs - _previousMs >= FrameScopeThresholdMs))
                    frameScopes = ReadFrameScopes();
                _frameOpen = false;
                FrameScopes.Clear();
                _frameScopeOverflow = 0;
                bool slowRecorded = false;

                if (!_baseline)
                {
                    _baseline = true;
                    _startMs = _previousMs = monotonicMs;
                    _startUnixMs = unixMs;
                    _startYear = year;
                }
                else
                {
                    double ms = monotonicMs - _previousMs;
                    if (ms > 0 && !double.IsInfinity(ms) && !double.IsNaN(ms))
                    {
                        Context interval = _interrupted ? Context.Transition : _saving ? Context.Saving :
                            context == _previousContext ? context : Context.Transition;
                        All.Add(ms);
                        AccumulatePhases(AllPhases);
                        if (interval == Context.Playing) AccumulatePhases(PlayingPhases);
                        ByContext[(int)interval].Add(ms);
                        if (ms >= 50 || (updateMs.HasValue && updateMs.Value >= SlowFrameThresholdMs))
                        {
                            RememberSlow(ms, unixMs, interval, year, frameSequence,
                                updateMs, frameScopes, frameScopeOverflow);
                            slowRecorded = true;
                        }
                    }
                    _previousMs = monotonicMs;
                }
                if (!slowRecorded && updateMs.HasValue && updateMs.Value >= FrameScopeThresholdMs)
                {
                    RememberSlow(updateMs.Value, unixMs, context, year, frameSequence,
                        updateMs, frameScopes, frameScopeOverflow);
                }
                _previousContext = context;
                Array.Clear(FramePhases, 0, FramePhases.Length);
                _auditEndMs = null;
                _saving = false;
                _interrupted = false;
                _endYear = year;
                if (monotonicMs - _startMs < WindowSeconds * 1000) return;
                object completed = Snapshot(monotonicMs, unixMs, false);
                if (History.Count >= RetainedWindows) History.Dequeue();
                History.Enqueue(completed);
                _sequence++;
                ClearWindow();
                _startMs = monotonicMs;
                _startUnixMs = unixMs;
                _startYear = year;
            }
        }

        internal static object Read(long since, int offset, int limit, double nowMs, long unixMs, object settings = null)
        {
            lock (Gate)
            {
                var entries = new List<object>();
                long oldest = _sequence - History.Count + 1;
                int matches = 0;
                long sequence = oldest;
                foreach (object window in History)
                {
                    if (sequence++ <= since) continue;
                    if (matches++ < offset || entries.Count >= Math.Min(limit, RetainedWindows)) continue;
                    entries.Add(window);
                }
                return new {
                    schema = 1, captureEpoch = _captureEpoch,
                    state = _fault != null ? "faulted" : !_enabled ? "disabled" : !_baseline ? "warming_up" : "collecting",
                    fault = _fault, source = "MapBox.Update_end_to_end_wall_clock_not_presented_GPU_frames",
                    settings,
                    windowSeconds = WindowSeconds, retentionWindows = RetainedWindows,
                    oldestSequence = History.Count == 0 ? 0 : oldest, newestSequence = _sequence,
                    retentionGap = History.Count > 0 && since < oldest - 1,
                    entries, matches, offset, hasMore = (long)offset + entries.Count < matches,
                    current = _baseline ? Snapshot(nowMs, unixMs, true) : null,
                    lastCompletedSave = _lastSave,
                    limitations = new {
                        percentiles = "histogram_upper_bounds_0.5ms_through_512ms_then_powers_of_two",
                        low1Percent = "estimated_reciprocal_mean_slowest_1_percent_histogram_bin_means",
                        scopes = "inclusive_elapsed_may_overlap_do_not_sum_as_frame_CPU",
                        gc = "collection_count_deltas_not_pause_duration_or_allocation_rate",
                        gpuFrameMs = (double?)null, gpuReason = "no_GPU_timing_provider",
                        allocationBytesPerSecond = (double?)null, allocationReason = "no_all_thread_allocation_counter",
                        coverage = "intervals_between_observer_callbacks_only; transitions_separate; observer_overhead_included"
                    }
                };
            }
        }

        private static object Snapshot(double nowMs, long unixMs, bool partial)
        {
            var contexts = new Dictionary<string, object>();
            for (int i = 0; i < ByContext.Length; i++) contexts[ContextNames[i]] = ByContext[i].Read();
            var timings = new List<object>();
            foreach (var pair in Scopes)
            {
                Timing t = pair.Value;
                timings.Add(new { name = pair.Key, count = t.Count, totalMs = t.Total,
                    averageMs = t.Total / t.Count, maxMs = t.Max, lastMs = t.Last });
            }
            var worst = new SlowFrame[_worstCount];
            Array.Copy(Worst, worst, _worstCount);
            return new {
                sequence = _sequence + 1, partial, startedUnixMs = _startUnixMs, endedUnixMs = unixMs,
                wallMs = Math.Max(0, nowMs - _startMs), startYear = _startYear, endYear = _endYear,
                all = All.Read(), contexts, worstFrames = worst, scopes = timings, scopeOverflow = _scopeOverflow,
                phases = ReadPhases(AllPhases), playingPhases = ReadPhases(PlayingPhases),
                counters = new Dictionary<string, long>(Counters), counterOverflow = _counterOverflow,
                slowestProof = _slowestProof,
                saveAttempts = _saveAttempts, completedSaves = _saveCompleted,
                memory = new { first = _memoryStart, last = _memoryLast,
                    managedHeapMinBytes = _heapMin, managedHeapMaxBytes = _heapMax,
                    privateMaxBytes = _privateMax, workingSetMaxBytes = _workingMax,
                    gc0 = Delta(_memoryStart?.gc0, _memoryLast?.gc0),
                    gc1 = Delta(_memoryStart?.gc1, _memoryLast?.gc1),
                    gc2 = Delta(_memoryStart?.gc2, _memoryLast?.gc2) }
            };
        }

        private static void ClearWindow()
        {
            All.Clear();
            Array.Clear(AllPhases, 0, AllPhases.Length);
            Array.Clear(PlayingPhases, 0, PlayingPhases.Length);
            foreach (var stats in ByContext) stats.Clear();
            Scopes.Clear();
            Counters.Clear();
            _slowestProof = null;
            _slowestProofMs = 0;
            _counterOverflow = 0;
            FrameScopes.Clear();
            _frameOpen = false;
            _frameScopeOverflow = 0;
            _scopeOverflow = _saveAttempts = _saveCompleted = 0;
            _worstCount = 0;
            _memoryStart = _memoryLast;
            _heapMin = _heapMax = _memoryLast?.managedHeapBytes;
            _privateMax = _memoryLast?.privateBytes;
            _workingMax = _memoryLast?.workingSetBytes;
        }

        private static void RememberSlow(double ms, long unixMs, Context context, int year,
            long frameSequence, double? updateMs, object[] frameScopes, int frameScopeOverflow)
        {
            int insert = _worstCount;
            while (insert > 0 && Worst[insert - 1].durationMs < ms) insert--;
            if (insert >= Worst.Length) return;
            int last = Math.Min(_worstCount, Worst.Length - 1);
            for (int i = last; i > insert; i--) Worst[i] = Worst[i - 1];
            bool auditKnown = updateMs.HasValue && _auditEndMs >= _previousMs && _auditEndMs <= _frameStartMs;
            bool saveKnown = _frameSaveAttempts == 1 && _saveStartMs >= _frameStartMs &&
                _saveEndMs <= _frameStartMs + updateMs;
            Worst[insert] = new SlowFrame {
                durationMs = ms, endedUnixMs = unixMs, year = year,
                previousAuditMs = auditKnown ? _auditEndMs - _previousMs : null,
                otherBetweenUpdatesMs = auditKnown ? _frameStartMs - _auditEndMs : null,
                beforeSaveMs = saveKnown ? _saveStartMs - _frameStartMs : null,
                afterSaveMs = saveKnown ? _frameStartMs + updateMs - _saveEndMs : null,
                saveTail = saveKnown ? _saveTail?.Read(_saveEndMs.Value, _frameStartMs + updateMs.Value) : null,
                context = ContextNames[(int)context], frameSequence = frameSequence,
                updateMs = updateMs, scopes = frameScopes, scopeOverflow = frameScopeOverflow
            };
            if (_worstCount < Worst.Length) _worstCount++;
        }

        private static object[] ReadFrameScopes()
        {
            var items = new List<KeyValuePair<string, Timing>>(FrameScopes.Count);
            foreach (var pair in FrameScopes) items.Add(pair);
            items.Sort((a, b) => b.Value.Total.CompareTo(a.Value.Total));
            int count = Math.Min(MaxReportedFrameScopes, items.Count);
            var result = new object[count];
            for (int i = 0; i < count; i++)
            {
                Timing timing = items[i].Value;
                result[i] = new {
                    name = items[i].Key, count = timing.Count, totalMs = timing.Total,
                    averageMs = timing.Count > 0 ? timing.Total / timing.Count : 0,
                    maxMs = timing.Max, lastMs = timing.Last
                };
            }
            return result;
        }

        private static long? Min(long? a, long? b) => !a.HasValue ? b : !b.HasValue ? a : Math.Min(a.Value, b.Value);
        private static long? Max(long? a, long? b) => !a.HasValue ? b : !b.HasValue ? a : Math.Max(a.Value, b.Value);
        private static int? Delta(int? a, int? b) => a.HasValue && b.HasValue && b.Value >= a.Value ? b.Value - a.Value : (int?)null;

        private sealed class Distribution
        {
            private const int FineBins = 1024;
            private readonly long[] _counts = new long[FineBins + 9];
            private readonly double[] _sums = new double[FineBins + 9];
            private long _count, _over33, _over50, _over100, _over250, _over1000;
            private double _sum, _max;
            internal void Add(double ms)
            {
                int bin;
                if (ms <= 512) bin = Math.Max(0, (int)Math.Ceiling(ms * 2) - 1);
                else
                {
                    bin = FineBins;
                    double upper = 1024;
                    while (ms > upper && bin < _counts.Length - 1) { upper *= 2; bin++; }
                }
                _counts[bin]++; _sums[bin] += ms;
                _count++; _sum += ms; _max = Math.Max(_max, ms);
                if (ms > 1000.0 / 30) _over33++;
                if (ms > 50) _over50++;
                if (ms > 100) _over100++;
                if (ms > 250) _over250++;
                if (ms > 1000) _over1000++;
            }
            internal object Read() => new {
                frames = _count, observedMs = _sum, averageFps = _sum > 0 ? (double?)(_count * 1000.0 / _sum) : null,
                averageMs = _count > 0 ? (double?)(_sum / _count) : null,
                p50MsUpper = Quantile(.5), p95MsUpper = Quantile(.95), p99MsUpper = Quantile(.99),
                low1PercentFpsEstimate = LowOne(), maxMs = _count > 0 ? (double?)_max : null,
                over33Ms = _over33, over50Ms = _over50, over100Ms = _over100,
                over250Ms = _over250, over1000Ms = _over1000
            };
            private double? Quantile(double fraction)
            {
                if (_count == 0) return null;
                long target = (long)Math.Ceiling(_count * fraction), n = 0;
                for (int i = 0; i < _counts.Length; i++)
                {
                    n += _counts[i];
                    if (n >= target) return i < FineBins ? (i + 1) * .5 :
                        i == _counts.Length - 1 ? _max : Math.Min(_max, 1024.0 * Math.Pow(2, i - FineBins));
                }
                return null;
            }
            private double? LowOne()
            {
                if (_count == 0) return null;
                double needed = Math.Max(1, Math.Ceiling(_count * .01)), left = needed, sum = 0;
                for (int i = _counts.Length - 1; i >= 0 && left > 0; i--)
                {
                    if (_counts[i] == 0) continue;
                    double take = Math.Min(left, _counts[i]);
                    sum += _sums[i] * take / _counts[i]; left -= take;
                }
                return sum > 0 ? (double?)(needed * 1000 / sum) : null;
            }
            internal void Clear()
            {
                Array.Clear(_counts, 0, _counts.Length);
                Array.Clear(_sums, 0, _sums.Length);
                _count = _over33 = _over50 = _over100 = _over250 = _over1000 = 0;
                _sum = _max = 0;
            }
        }
    }
}
