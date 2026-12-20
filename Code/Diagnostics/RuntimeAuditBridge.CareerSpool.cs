using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace Chinese_Name.diagnostics;

internal static partial class RuntimeAuditBridge
{
    private const long CareerPumpIntervalMs = 25;
    private static readonly CareerQueue EstateEvents = new("estates", 1024);
    private static readonly CareerQueue EstateOfficers = new("estates", 4096);
    private static readonly CareerQueue MagistrateEvents = new("magistrates", 1024);
    private static readonly CareerQueue[] CareerQueues = { EstateEvents, MagistrateEvents, EstateOfficers };
    private static long _nextCareerPump;
    private static int _nextCareerQueue;

    private static void FlushCareer(long now)
    {
        if (!_enabled || _mode != "full" || now < _nextCareerPump) return;

        // One batch per turn, sharing turns among the channels even under sustained load.
        for (int i = 0; i < CareerQueues.Length; i++)
        {
            var queue = CareerQueues[_nextCareerQueue];
            _nextCareerQueue = (_nextCareerQueue + 1) % CareerQueues.Length;
            if (queue.Count == 0 || queue.RetryAfter > now) continue;
            _nextCareerPump = now + CareerPumpIntervalMs;
            using (RuntimePerformance.Measure("Diagnostics.Career")) queue.Flush(_root, now);
            return;
        }
    }

    private static void DiscardCareer()
    {
        foreach (var queue in CareerQueues) queue.Discard();
    }

    private static object CareerStatus() => new
    {
        magistrateCaptured = _magistrateCaptured, magistrateSequence = _magistrateSequence,
        magistrateLost = MagistrateEvents.Lost, magistratePending = MagistrateEvents.Count,
        estateSequence = _estateSequence, estateLost = EstateEvents.Lost + EstateOfficers.Lost,
        estatePending = EstateEvents.Count + EstateOfficers.Count,
        careerLosses = CareerLosses()
    };

    private static object CareerLosses() => new
    {
        critical = EstateEvents.Status(), officers = EstateOfficers.Status(), magistrates = MagistrateEvents.Status()
    };

    private sealed class CareerQueue
    {
        private const int BatchRecords = 64;
        private const int BatchBytes = 128 * 1024;
        private static readonly long BatchTicks = Math.Max(1, Stopwatch.Frequency / 500);
        private readonly Queue<object> _pending = new();
        private readonly string _stream;
        private readonly int _capacity;
        private MemoryStream _batch;
        private byte[] _nextLine;
        private int _batchCount;
        private long _overflow, _oversize, _serialization, _disabled, _writeFailures;
        internal long CaptureLost, TransitionLost;
        internal long RetryAfter { get; private set; }
        internal int Count => _pending.Count + _batchCount + (_nextLine != null ? 1 : 0);
        internal long Lost => _overflow + _oversize + _serialization + _disabled + CaptureLost + TransitionLost;

        internal CareerQueue(string stream, int capacity)
        {
            _stream = stream;
            _capacity = capacity;
        }

        internal bool Enqueue(object record)
        {
            if (Count >= _capacity)
            {
                _overflow++;
                return false;
            }
            _pending.Enqueue(record);
            return true;
        }

        internal void Discard()
        {
            _disabled += Count;
            _pending.Clear();
            _nextLine = null;
            _batch = null;
            _batchCount = 0;
            RetryAfter = 0;
        }

        internal void DiscardOne() => _disabled++;

        internal object Status() => new
        {
            pending = Count, lost = Lost, overflow = _overflow, oversize = _oversize, serialization = _serialization,
            disabled = _disabled, capture = CaptureLost, transition = TransitionLost, writeFailures = _writeFailures
        };

        internal void Flush(string root, long now)
        {
            if (_batch == null) PrepareBatch();
            if (_batch == null) return;

            try
            {
                AppendBatch(root, _stream, _batch.GetBuffer(), (int)_batch.Length);
                _batch = null;
                _batchCount = 0;
                RetryAfter = 0;
            }
            catch (Exception error)
            {
                // Retry the same lines, so the reader can deduplicate if a partial write landed.
                _writeFailures++;
                RetryAfter = now + 1000;
                Warn(error);
            }
        }

        private void PrepareBatch()
        {
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < BatchRecords && (_pending.Count > 0 || _nextLine != null); i++)
            {
                if (i > 0 && Stopwatch.GetTimestamp() - start >= BatchTicks) break;
                if (_nextLine == null) _nextLine = Serialize(_pending.Dequeue());
                if (_nextLine == null) continue;
                if (_batch != null && _batch.Length + _nextLine.Length > BatchBytes) break;
                _batch ??= new MemoryStream(Math.Max(4096, _nextLine.Length));
                _batch.Write(_nextLine, 0, _nextLine.Length);
                _nextLine = null;
                _batchCount++;
                if (_batch.Length >= BatchBytes) break;
            }
        }

        private byte[] Serialize(object record)
        {
            try
            {
                string json = JsonConvert.SerializeObject(record, Formatting.None);
                if (Encoding.UTF8.GetByteCount(json) < SegmentBytes) return Encoding.UTF8.GetBytes(json + "\n");
                _oversize++;
            }
            catch (Exception error) { _serialization++; Warn(error); }
            return null;
        }

        private static void AppendBatch(string root, string stream, byte[] buffer, int length)
        {
            string folder = Path.Combine(root, stream);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "live.jsonl");
            var active = new FileInfo(path);
            if (active.Exists && active.Length > SegmentBytes - length)
                Rotate(root, stream, path);

            using var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > 0)
            {
                file.Seek(-1, SeekOrigin.End);
                // Isolate a truncated tail left by a failed write or process exit.
                if (file.ReadByte() != '\n') file.WriteByte((byte)'\n');
            }
            file.Write(buffer, 0, length);
        }

        private static void Rotate(string root, string stream, string path)
        {
            string oldest = path + "." + (SegmentCount - 1);
            if (File.Exists(oldest))
            {
                string handoff = Path.Combine(root, "career29", "pending", stream);
                Directory.CreateDirectory(handoff);
                File.Move(oldest, Path.Combine(handoff, Session + "-" + Guid.NewGuid().ToString("N") + ".jsonl"));
            }
            for (int i = SegmentCount - 2; i >= 1; i--)
                if (File.Exists(path + "." + i)) File.Move(path + "." + i, path + "." + (i + 1));
            File.Move(path, path + ".1");
        }
    }
}
