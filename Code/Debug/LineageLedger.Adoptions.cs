using System.Collections.Generic;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

internal sealed class HouseAdoptionRecord
{
    public long childId = -1, fatherId = -1, motherId = -1;
    public long fromClanId = -1, toClanId = -1;
    public int year = -1;
    public string cause;
}

internal static partial class LineageLedger
{
    private static readonly List<HouseAdoptionRecord> _adoptions = new List<HouseAdoptionRecord>();
    private static readonly Dictionary<long, HouseAdoptionRecord> _byAdoptee = new Dictionary<long, HouseAdoptionRecord>();
    private static readonly Dictionary<long, long> _adoptedChild = new Dictionary<long, long>();
    private static KinGraph _ritualGraph;

    internal static KinGraph HouseGraph => _ritualGraph ?? _graph;
    internal static GenealogyRepository Houses => KinIndex.For(HouseGraph).Repository;
    internal static int RecordedBirths(long id) => DeathBirthCount(id);
    internal static bool IsAdopted(long id) => _byAdoptee.ContainsKey(id);
    internal static bool HasAdoptedChild(long id) => _adoptedChild.ContainsKey(id);

    internal static HouseAdoptionRecord AdoptionOf(long id) =>
        _byAdoptee.TryGetValue(id, out var item) ? item : null;

    internal static HouseAdoptionRecord AdoptionBy(long id) =>
        _adoptedChild.TryGetValue(id, out long childId) ? AdoptionOf(childId) : null;

    internal static IEnumerable<HouseAdoptionRecord> AdoptionsOfClan(long id)
    {
        foreach (var item in _adoptions)
            if (item.fromClanId == id || item.toClanId == id) yield return item;
    }

    private static void ClearAdoptions()
    {
        _adoptions.Clear();
        _byAdoptee.Clear();
        _adoptedChild.Clear();
        _ritualGraph = null;
    }

    private static void RestoreAdoptions(List<HouseAdoptionRecord> records, int version)
    {
        ClearAdoptions();
        if (version < 89) return;
        if (records == null) throw new JsonSerializationException("缺少立嗣记录");
        foreach (var item in records)
            if (!AppendAdoption(item)) throw new JsonSerializationException("立嗣记录冲突或缺少亲属证据");
    }

    // 出生图只向承嗣图单向同步。首次立嗣才建图，以后只更新有变化的人。
    private static void ProjectNode(KinNode node)
    {
        if (_byAdoptee.TryGetValue(node.id, out var item))
        {
            node.father = node.parent1 = item.fatherId;
            node.mother = node.parent2 = item.motherId;
            node.ritualChild = true;
            node.fatherBirthOrder = node.motherBirthOrder = 0;
            node.birthEvidenceVersion = 0;
        }
        _ritualGraph.Set(node);
    }

    private static bool ValidParent(long parent, KinNode child, bool female)
    {
        if (parent == -1) return true;
        if (parent <= 0 || parent == child.parent1 || parent == child.parent2 || parent == child.id || parent == child.father || parent == child.mother ||
            HasAdoptedChild(parent) || !_graph.TryGet(parent, out var node) || node.female != female) return false;
        var graph = _ritualGraph ?? _graph;
        var pending = new Stack<long>();
        var seen = new HashSet<long>();
        var parents = new long[KinEdges.SlotCount];
        pending.Push(parent);
        while (pending.Count > 0)
        {
            long id = pending.Pop();
            if (id == child.id) return false;
            if (!seen.Add(id) || !graph.TryGet(id, out var ancestor)) continue;
            int count = KinEdges.ParentsOf(ancestor, parents);
            for (int i = 0; i < count; i++) pending.Push(parents[i]);
        }
        return true;
    }

    private static bool AppendAdoption(HouseAdoptionRecord item)
    {
        if (item == null || item.childId <= 0 || item.year < 0 || item.fromClanId < 0 || item.toClanId < 0 ||
            (item.fatherId <= 0 && item.motherId <= 0) || IsAdopted(item.childId) ||
            !_graph.TryGet(item.childId, out var child) || !ValidParent(item.fatherId, child, false) ||
            !ValidParent(item.motherId, child, true)) return false;
        _adoptions.Add(item);
        _byAdoptee.Add(item.childId, item);
        if (item.fatherId > 0) _adoptedChild.Add(item.fatherId, item.childId);
        if (item.motherId > 0) _adoptedChild.Add(item.motherId, item.childId);
        if (_ritualGraph == null)
        {
            _ritualGraph = new KinGraph();
            foreach (var node in _graph.All()) ProjectNode(node);
        }
        else ProjectNode(child);
        return true;
    }

    internal static bool TryRecordAdoption(HouseAdoptionRecord item)
    {
        if (!WorldReady || ReadOnly || !AppendAdoption(item)) return false;
        _historyRevision++;
        RequestChronicleFlush();
        ObservePeerageBirth29(item.childId, item.fatherId, item.motherId, item.year);
        return true;
    }
}
