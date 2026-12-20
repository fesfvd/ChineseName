using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Chinese_Name.constants;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

internal sealed class GenealogyNodeBlocks
{
    [JsonProperty(Required = Required.Always)] public string codec;
    [JsonProperty(Required = Required.Always)] public int width;
    [JsonProperty(Required = Required.Always)] public int count;
    [JsonProperty(Required = Required.Always)] public List<GenealogyNodeBlock> blocks;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public List<long> order;
}

internal sealed class GenealogyNodeBlock
{
    [JsonProperty(Required = Required.Always)] public long key;
    [JsonProperty(Required = Required.Always)] public int count;
    [JsonProperty(Required = Required.Always)] public int bytes;
    [JsonProperty(Required = Required.Always)] public byte[] data;
}

internal static partial class LineageLedger
{
    private const string GenealogyCodec = "gzip-json-v1";
    private const int GenealogyBlockWidth = 512;
    private const int MaximumGenealogyBlockBytes = 4 * 1024 * 1024;
    private const int MaximumGenealogyCacheBytes = 32 * 1024 * 1024;
    private const int MaximumLateGenealogyNodes = 12288;
    private const int MaximumLateGenealogyBytes = 8 * 1024 * 1024;
    private const int MinimumPackedNodes = 16384;
    private static readonly UTF8Encoding GenealogyUtf8 = new UTF8Encoding(false, true);

    private static bool ShouldPackGenealogy => LineageRules.PACK_GENEALOGY_SAVES && _graph.Count >= MinimumPackedNodes;

    private static KinGraph CreateLedgerGraph() => new KinGraph((id, isNew) =>
    {
        _genealogyBlocks.Changed(id, isNew);
        if (_ritualGraph != null && _graph.TryGet(id, out var node)) ProjectNode(node);
    }, _genealogyBlocks.Clear);

    internal static bool PrepareGenealogyBlocks(bool pForce = false)
    {
        if (ReadOnly || (!pForce && (!WorldReady || !ShouldPackGenealogy))) return false;
        return _genealogyBlocks.Prepare(_graph);
    }

    internal static void CaptureForMapSave()
    {
        int revision = _graph.Revision;
        CaptureLivingActors();
        if (WorldReady && !ReadOnly && ShouldPackGenealogy)
            _genealogyBlocks.PrepareDuringMapWrite(_graph, _graph.Revision - revision);
    }

    internal static void ReadNodeLayout(LedgerFileDto pData, int pVersion)
    {
        if (!IsPackedVersion(pVersion))
        {
            if (pData.nodeBlocks != null) throw new InvalidDataException("Unexpected genealogy block format.");
            return;
        }

        GenealogyNodeBlocks layout = pData.nodeBlocks;
        if (pData.nodes != null || layout == null || layout.codec != GenealogyCodec ||
            layout.width != GenealogyBlockWidth || layout.count <= 0 || layout.blocks == null ||
            layout.blocks.Count == 0 || layout.blocks.Count > layout.count)
            throw new InvalidDataException("Invalid genealogy block layout.");

        var serializer = JsonSerializer.CreateDefault();
        var nodes = new Dictionary<long, KinNodeDto>();
        var keys = new HashSet<long>();
        byte[] buffer = Array.Empty<byte>();
        foreach (GenealogyNodeBlock block in layout.blocks)
        {
            if (block == null || block.key < 0L || !keys.Add(block.key) || block.count <= 0 ||
                block.count > layout.width || block.count > layout.count - nodes.Count ||
                block.bytes < 2 || block.bytes > MaximumGenealogyBlockBytes ||
                block.data == null || block.data.Length < 18)
                throw new InvalidDataException("Invalid genealogy block dimensions.");

            var tail = block.data.Length - 4;
            uint rawSize = (uint)block.data[tail] | (uint)block.data[tail + 1] << 8 |
                           (uint)block.data[tail + 2] << 16 | (uint)block.data[tail + 3] << 24;
            if (rawSize != (uint)block.bytes) throw new InvalidDataException("Invalid gzip member size.");

            if (buffer.Length < block.bytes) buffer = new byte[block.bytes];
            using (var input = new MemoryStream(block.data, writable: false))
            using (var gzip = new GZipStream(input, CompressionMode.Decompress))
            {
                int length = 0;
                while (length < block.bytes)
                {
                    int read = gzip.Read(buffer, length, block.bytes - length);
                    if (read == 0) throw new InvalidDataException("Truncated genealogy block.");
                    length += read;
                }
                if (gzip.ReadByte() != -1) throw new InvalidDataException("Genealogy block exceeds declared length.");
            }

            using var body = new MemoryStream(buffer, 0, block.bytes, writable: false);
            using var text = new StreamReader(body, GenealogyUtf8, false);
            using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None };
            int count = nodes.Count;
            if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
                throw new InvalidDataException("Expected a genealogy node object.");
            while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
            {
                if (nodes.Count - count >= block.count ||
                    !long.TryParse((string)reader.Value, NumberStyles.None, CultureInfo.InvariantCulture, out long id) ||
                    id / layout.width != block.key || !reader.Read())
                    throw new InvalidDataException("Genealogy node is outside its block.");
                KinNodeDto node = serializer.Deserialize<KinNodeDto>(reader);
                if (node == null || node.id != id || !nodes.TryAdd(id, node))
                    throw new InvalidDataException("Duplicate or mismatched genealogy node ID.");
            }
            if (nodes.Count - count != block.count || reader.TokenType != JsonToken.EndObject || reader.Read())
                throw new InvalidDataException("Invalid genealogy block row count.");
        }
        if (nodes.Count != layout.count) throw new InvalidDataException("Incomplete genealogy block set.");

        if (layout.order != null)
        {
            if (layout.order.Count != nodes.Count) throw new InvalidDataException("Invalid genealogy order length.");
            var ordered = new Dictionary<long, KinNodeDto>(nodes.Count);
            foreach (long id in layout.order)
            {
                if (!nodes.TryGetValue(id, out KinNodeDto node) || !ordered.TryAdd(id, node))
                    throw new InvalidDataException("Invalid genealogy node order.");
            }
            nodes = ordered;
        }
        pData.nodes = nodes;
        pData.nodeBlocks = null;
    }

    private static GenealogyNodeBlock CompressGenealogyBlock(long pKey, KinNode[] pNodes, int pCount, MemoryStream pRaw)
    {
        pRaw.SetLength(0);
        using (var text = new StreamWriter(pRaw, GenealogyUtf8, 8192, leaveOpen: true))
        using (var writer = new JsonTextWriter(text))
        {
            writer.WriteStartObject();
            for (int i = 0; i < pCount; i++)
            {
                ref readonly KinNode node = ref pNodes[i];
                writer.WritePropertyName(node.id.ToString(CultureInfo.InvariantCulture));
                writer.WriteStartObject();
                WriteNodeFields(writer, in node);
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
        }
        if (pRaw.Length > MaximumGenealogyBlockBytes)
            throw new InvalidDataException("Genealogy block exceeds the encoding limit.");
        int size = (int)pRaw.Length;
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            gzip.Write(pRaw.GetBuffer(), 0, size);
        return new GenealogyNodeBlock { key = pKey, count = pCount, bytes = size, data = compressed.ToArray() };
    }

    private sealed class GenealogyBlockCache
    {
        private sealed class Entry
        {
            internal readonly List<long> Ids = new List<long>();
            internal GenealogyNodeBlock Packed;
            internal int Version;
        }

        private readonly Dictionary<long, Entry> _entries = new Dictionary<long, Entry>();
        private readonly Queue<long> _pending = new Queue<long>();
        private readonly HashSet<long> _dirty = new HashSet<long>();
        private readonly List<long> _order = new List<long>();
        private readonly KinNode[] _snapshot = new KinNode[GenealogyBlockWidth];
        private readonly MemoryStream _raw = new MemoryStream();
        private Task<GenealogyNodeBlock> _worker;
        private Task<List<(int version, GenealogyNodeBlock block)>> _mapWrite;
        private int _capturedChanges;
        private Entry _workingEntry;
        private int _workingVersion;
        private int _bytes;
        private long _lastKey = -1L;
        private bool _needsOrder;
        private string _disabledReason;
        private int _discardedBlocks;
        private long _maxPrepareTicks;

        internal void FinishSave(ref PerfProbe.SaveTiming pTiming)
        {
            pTiming.GenealogyPrepareTicks = _maxPrepareTicks;
            pTiming.DiscardedBlocks = _discardedBlocks;
            _maxPrepareTicks = 0;
            _discardedBlocks = 0;
        }

        internal void Changed(long pId, bool pIsNew)
        {
            long key = pId / GenealogyBlockWidth;
            if (!_entries.TryGetValue(key, out Entry entry))
            {
                entry = new Entry();
                _entries.Add(key, entry);
            }
            else if (pIsNew && key != _lastKey) _needsOrder = true;
            if (pIsNew)
            {
                _lastKey = key;
                _order.Add(pId);
                entry.Ids.Add(pId);
            }
            entry.Version++;
            if (_dirty.Add(key)) _pending.Enqueue(key);
        }

        internal void Clear()
        {
            _entries.Clear();
            _pending.Clear();
            _dirty.Clear();
            _order.Clear();
            _workingEntry = null;
            _mapWrite = null;
            _capturedChanges = 0;
            _bytes = 0;
            _lastKey = -1L;
            _needsOrder = false;
            _disabledReason = null;
            _discardedBlocks = 0;
            _maxPrepareTicks = 0;
        }

        internal void Prime(KinGraph pGraph)
        {
            // Pay the first dispatch while the world is still finishing its load.
            if (_worker == null && _bytes == 0 && _disabledReason == null && _pending.Count != 0)
                Advance(pGraph);
        }

        // 普通帧一次只复制一个块，后台只读快照。
        internal bool Prepare(KinGraph pGraph)
        {
            if (_worker != null && !_worker.IsCompleted) return false;
            if (_worker == null && (_disabledReason != null || _pending.Count == 0))
                return _disabledReason == null && _dirty.Count == 0 && pGraph.Count > 0;
#if !CN_SHARE
            long start = Stopwatch.GetTimestamp();
#endif
            bool ready = Advance(pGraph);
#if !CN_SHARE
            _maxPrepareTicks = Math.Max(_maxPrepareTicks, Stopwatch.GetTimestamp() - start);
#endif
            return ready;
        }

        private void CollectCompletedBlock()
        {
            if (_worker != null && _worker.IsCompleted)
            {
                try
                {
                    GenealogyNodeBlock result = _worker.GetAwaiter().GetResult();
                    if (_workingEntry != null && _workingEntry.Version == _workingVersion)
                        Accept(_workingEntry, result);
                    else if (_workingEntry != null && _dirty.Contains(result.key))
                    {
                        _discardedBlocks++;
                        _pending.Enqueue(result.key);
                    }
                }
                catch (Exception error)
                {
                    if (_workingEntry != null)
                    {
                        Disable("worker-error");
                        ModClass.LogWarning("谱系块准备失败，本世界继续使用普通账本：" + error.Message);
                    }
                }
                finally
                {
                    _worker = null;
                    _workingEntry = null;
                }
            }
        }

        private void Accept(Entry entry, GenealogyNodeBlock block)
        {
            _bytes += block.data.Length - (entry.Packed?.data.Length ?? 0);
            if (_bytes > MaximumGenealogyCacheBytes)
            {
                Disable("cache-bytes");
                return;
            }
            entry.Packed = block;
            _dirty.Remove(block.key);
        }

        // 自动保存期间帧泵停转。补录后复制有限的尾块，在原版写地图期间并行压缩。
        internal void PrepareDuringMapWrite(KinGraph graph, int capturedChanges)
        {
            CollectCompletedBlock();
            _capturedChanges = capturedChanges;
            // 上一次地图写入失败时不会进入 ForSave，放弃那次未消费的快照。
            _mapWrite = null;
            if (_disabledReason != null || _dirty.Count == 0) return;
            int remaining = MaximumLateGenealogyNodes;
            var snapshots = new List<(long key, int version, KinNode[] nodes)>();
            foreach (long key in _dirty)
            {
                Entry entry = _entries[key];
                if (entry == _workingEntry && entry.Version == _workingVersion) continue;
                if (entry.Ids.Count > remaining) break;
                var nodes = new KinNode[entry.Ids.Count];
                if (!CopyBlock(graph, entry, nodes)) return;
                snapshots.Add((key, entry.Version, nodes));
                remaining -= nodes.Length;
            }
            if (snapshots.Count == 0) return;
            _mapWrite = Task.Run(() =>
            {
                var results = new List<(int, GenealogyNodeBlock)>();
                using var raw = new MemoryStream();
                foreach (var item in snapshots)
                    results.Add((item.version, CompressGenealogyBlock(item.key, item.nodes, item.nodes.Length, raw)));
                return results;
            });
            _mapWrite.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }

        private void CollectMapWrite(ref PerfProbe.SaveTiming timing)
        {
            timing.GenealogyCaptureChanges = _capturedChanges;
            _capturedChanges = 0;
            var worker = _mapWrite;
            _mapWrite = null;
            if (worker == null || !worker.IsCompleted || _disabledReason != null) return;
            if (worker.IsFaulted)
            {
                ModClass.LogWarning("地图写入期间谱系准备失败：" + worker.Exception.GetBaseException().Message);
                return;
            }
            foreach (var item in worker.Result)
            {
                Entry entry = _entries[item.block.key];
                if (entry.Version != item.version || !_dirty.Contains(item.block.key)) continue;
                Accept(entry, item.block);
                if (_disabledReason != null) return;
                timing.GenealogyParallelNodes += item.block.count;
            }
            // 普通帧正在处理的块由原任务负责重新入队。
            _pending.Clear();
            foreach (long key in _dirty)
                if (_entries[key] != _workingEntry) _pending.Enqueue(key);
        }

        private bool Advance(KinGraph pGraph)
        {
            CollectCompletedBlock();
            if (_worker != null || _disabledReason != null) return false;
            if (_pending.Count == 0) return _dirty.Count == 0 && pGraph.Count > 0;
            long key = _pending.Dequeue();
            Entry entry = _entries[key];
            int count = entry.Ids.Count;
            if (!CopyBlock(pGraph, entry, _snapshot))
            {
                Array.Clear(_snapshot, 0, count);
                Disable("prepare-missing-node");
                return false;
            }
            _workingEntry = entry;
            _workingVersion = entry.Version;
            KinNode[] snapshot = _snapshot;
            MemoryStream raw = _raw;
            _worker = Task.Run(() =>
            {
                try { return CompressGenealogyBlock(key, snapshot, count, raw); }
                finally { Array.Clear(snapshot, 0, count); }
            });
            return false;
        }

        private void Disable(string pReason)
        {
            foreach (Entry entry in _entries.Values) entry.Packed = null;
            _workingEntry = null;
            _bytes = 0;
            _disabledReason = pReason;
        }

        private static bool CopyBlock(KinGraph pGraph, Entry pEntry, KinNode[] pNodes)
        {
            for (int i = 0; i < pEntry.Ids.Count; i++)
                if (!pGraph.TryGet(pEntry.Ids[i], out pNodes[i])) return false;
            return true;
        }

        internal GenealogyNodeBlocks ForSave(KinGraph pGraph, ref PerfProbe.SaveTiming pTiming)
        {
            // 保存可能赶在两次帧泵之间。先收取已完成且版本相符的块，再计算临时编码量。
            CollectCompletedBlock();
            CollectMapWrite(ref pTiming);
            int count = pGraph.Count;
            pTiming.DirtyBlocks = _dirty.Count;
            foreach (long key in _dirty) pTiming.DirtyNodes += _entries[key].Ids.Count;
            pTiming.GenealogyFallback = _disabledReason;
            if (_disabledReason != null) return null;
            if (count == 0) pTiming.GenealogyFallback = "empty";
            else if (_order.Count != count) pTiming.GenealogyFallback = "order-mismatch";
            else if (pTiming.DirtyNodes > Math.Min(count / 10, MaximumLateGenealogyNodes))
                pTiming.GenealogyFallback = "late-nodes";
            if (pTiming.GenealogyFallback != null) return null;

            var blocks = new List<GenealogyNodeBlock>(_entries.Count);
            if (pTiming.DirtyNodes == 0)
            {
                foreach (Entry entry in _entries.Values) blocks.Add(entry.Packed);
            }
            else
            {
                // The worker still owns its buffers. Encode the small save-time remainder separately.
                var snapshot = new KinNode[GenealogyBlockWidth];
                using var raw = new MemoryStream();
                int rawBytes = 0;
                foreach (var blockEntry in _entries)
                {
                    Entry entry = blockEntry.Value;
                    if (!_dirty.Contains(blockEntry.Key))
                    {
                        blocks.Add(entry.Packed);
                        continue;
                    }
                    if (!CopyBlock(pGraph, entry, snapshot))
                    {
                        pTiming.GenealogyFallback = "save-missing-node";
                        return null;
                    }
                    GenealogyNodeBlock packed;
                    try { packed = CompressGenealogyBlock(blockEntry.Key, snapshot, entry.Ids.Count, raw); }
                    catch (Exception error) when (error is InvalidDataException || error is EncoderFallbackException)
                    {
                        Disable("save-encode-error");
                        pTiming.GenealogyFallback = _disabledReason;
                        ModClass.LogWarning("谱系块存档编码失败，本世界继续使用普通账本：" + error.Message);
                        return null;
                    }
                    pTiming.GenealogyEncodedNodes += packed.count;
                    rawBytes += packed.bytes;
                    if (rawBytes > MaximumLateGenealogyBytes)
                    {
                        pTiming.GenealogyFallback = "late-bytes";
                        return null;
                    }
                    blocks.Add(packed);
                }
            }
            return new GenealogyNodeBlocks
            {
                codec = GenealogyCodec,
                width = GenealogyBlockWidth,
                count = count,
                blocks = blocks,
                order = _needsOrder ? _order : null
            };
        }
    }
}
