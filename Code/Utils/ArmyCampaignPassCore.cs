using System;
using System.Collections.Generic;
using System.Linq;

namespace Chinese_Name.utils;

/// <summary>关口证明使用普通陆路的八邻拓扑。一个世界中的邻格编号固定，通行状态可变。</summary>
internal interface IArmyPassMap
{
    bool CanTraverse(int tile);
    int PassNeighbour(int tile, int direction);
}

internal readonly struct ArmyCampaignPass
{
    internal readonly int Tile;
    internal readonly IReadOnlyList<int> ProtectedCityTiles;
    internal ArmyCampaignPass(int tile, IReadOnlyList<int> protectedCityTiles)
    { Tile = tile; ProtectedCityTiles = protectedCityTiles; }
}

/// <summary>
/// 一个物理陆地分量只建一棵八邻割点树，各国以自己的敌源、城址和驻守资格分类。
/// 节点存为连续值类型，父子用索引相连；地形变化由持有者废弃整个旧版本。
/// </summary>
internal sealed class ArmyPassTopology
{
    private readonly IArmyPassMap _map;
    private readonly int[] _index;
    private readonly Dictionary<int, int> _sparseIndex;
    private readonly List<Node> _nodes = new();
    private readonly List<int> _stack = new();
    private readonly List<int> _cuts = new();
    private int _verification;
    internal readonly int Centre;
    internal bool IsComplete { get; private set; }
    internal bool IsValid { get; private set; } = true;
    internal int NodeCount => _nodes.Count;
    internal IEnumerable<int> DiscoveredTiles
    {
        get { for (int i = 0; i < _nodes.Count; i++) yield return _nodes[i].Tile; }
    }

    private struct Node
    {
        internal int Tile;
        internal int Low;
        internal int End;
        internal int Parent;
        internal int FirstSeparated;
        internal int NextSeparated;
        internal byte Direction;
        internal byte Edges;
    }

    internal ArmyPassTopology(IArmyPassMap map, int centre, int tileCount = 0)
    {
        _map = map;
        Centre = centre;
        if (tileCount > 0) _index = new int[tileCount];
        else _sparseIndex = new Dictionary<int, int>();
        if (!map.CanTraverse(centre)) { IsComplete = true; return; }
        Push(centre, -1);
    }

    internal bool Contains(int tile) => Find(tile) >= 0;

    private int Find(int tile)
    {
        if (_index != null) return tile >= 0 && tile < _index.Length ? _index[tile] - 1 : -1;
        return _sparseIndex.TryGetValue(tile, out int index) ? index : -1;
    }

    internal int Step(int budget)
    {
        int used = 0;
        while (!IsComplete && used < budget)
        {
            used++;
            if (_stack.Count > 0) Traverse();
            else if (_verification < _nodes.Count) Verify(_nodes[_verification++]);
            else IsComplete = true;
        }
        return used;
    }

    private void Push(int tile, int parent)
    {
        int index = _nodes.Count;
        _nodes.Add(new Node { Tile = tile, Parent = parent, Low = index + 1,
            FirstSeparated = -1, NextSeparated = -1 });
        if (_index != null) _index[tile] = index + 1;
        else _sparseIndex.Add(tile, index);
        _stack.Add(index);
    }

    private void Traverse()
    {
        int index = _stack[_stack.Count - 1];
        Node node = _nodes[index];
        if (node.Direction < 8)
        {
            int direction = node.Direction++;
            int next = Edge(node.Tile, direction);
            if (next >= 0) node.Edges |= (byte)(1 << direction);
            _nodes[index] = node;
            if (next < 0) return;
            int neighbour = Find(next);
            if (neighbour < 0) Push(next, index);
            else if (neighbour != node.Parent)
            {
                node.Low = Math.Min(node.Low, neighbour + 1);
                _nodes[index] = node;
            }
            return;
        }
        node.End = _nodes.Count;
        _stack.RemoveAt(_stack.Count - 1);
        if (node.FirstSeparated >= 0 && (node.Parent >= 0 ||
            _nodes[node.FirstSeparated].NextSeparated >= 0)) _cuts.Add(index);
        if (node.Parent >= 0)
        {
            Node parent = _nodes[node.Parent];
            parent.Low = Math.Min(parent.Low, node.Low);
            if (node.Low >= node.Parent + 1)
            {
                node.NextSeparated = parent.FirstSeparated;
                parent.FirstSeparated = index;
            }
            _nodes[node.Parent] = parent;
        }
        _nodes[index] = node;
    }

    private int Edge(int tile, int direction)
    {
        int next = _map.PassNeighbour(tile, direction);
        return next >= 0 && _map.CanTraverse(next) ? next : -1;
    }

    private void Verify(Node node)
    {
        if (!_map.CanTraverse(node.Tile)) { IsValid = false; IsComplete = true; return; }
        for (int direction = 0; direction < 8; direction++)
            if (((node.Edges >> direction) & 1) != (Edge(node.Tile, direction) >= 0 ? 1 : 0))
            { IsValid = false; IsComplete = true; return; }
    }

    /// <summary>重分类只读树的区间和实际割点，不再遍历地格；所有权每次以 mayStation 重核。</summary>
    internal IReadOnlyList<ArmyCampaignPass> Classify(IEnumerable<int> enemyTiles,
        IEnumerable<int> friendlyCityTiles, Func<int, bool> mayStation)
    {
        if (!IsComplete || !IsValid) return Array.Empty<ArmyCampaignPass>();
        int[] sources = enemyTiles.Select(Find).Where(index => index >= 0).Distinct().OrderBy(index => index).ToArray();
        int[] cities = friendlyCityTiles.Select(Find).Where(index => index >= 0).Distinct().ToArray();
        if (sources.Length == 0 || cities.Length < 2) return Array.Empty<ArmyCampaignPass>();
        var result = new List<ArmyCampaignPass>();
        foreach (int index in _cuts)
        {
            Node node = _nodes[index];
            if (Array.BinarySearch(sources, index) >= 0 || !mayStation(node.Tile)) continue;
            int remainder = sources.Length;
            for (int child = node.FirstSeparated; child >= 0; child = _nodes[child].NextSeparated)
                remainder -= CountSources(sources, child, _nodes[child].End);
            List<int> protectedCities = null;
            foreach (int city in cities)
            {
                if (city == index) continue;
                int count = remainder;
                for (int child = node.FirstSeparated; child >= 0; child = _nodes[child].NextSeparated)
                    if (city >= child && city < _nodes[child].End)
                    { count = CountSources(sources, child, _nodes[child].End); break; }
                if (count != 0) continue;
                if (protectedCities == null) protectedCities = new List<int>();
                protectedCities.Add(_nodes[city].Tile);
            }
            if (protectedCities?.Count >= 2) result.Add(new ArmyCampaignPass(node.Tile, protectedCities));
        }
        return result;
    }

    private static int CountSources(int[] sources, int first, int end) => LowerBound(sources, end) - LowerBound(sources, first);
    private static int LowerBound(int[] values, int target)
    {
        int first = 0, last = values.Length;
        while (first < last)
        {
            int middle = first + (last - first) / 2;
            if (values[middle] < target) first = middle + 1;
            else last = middle;
        }
        return first;
    }
}

/// <summary>有完整路线场的旧调用入口；拓扑与分类均由共享核心完成。</summary>
internal sealed class ArmyCampaignPassSearch
{
    private readonly ArmyPassTopology _topology;
    private readonly int[] _sources;
    private readonly int[] _cities;
    private readonly Func<int, bool> _mayStation;
    private IReadOnlyList<ArmyCampaignPass> _candidates = Array.Empty<ArmyCampaignPass>();
    internal bool IsComplete { get; private set; }
    internal bool IsValid => _topology?.IsValid == true;
    internal IReadOnlyList<ArmyCampaignPass> Candidates => IsComplete && IsValid ? _candidates : Array.Empty<ArmyCampaignPass>();

    internal ArmyCampaignPassSearch(IArmyPassMap map, ArmyRouteField completeField,
        IEnumerable<int> enemyTiles, IEnumerable<int> friendlyCityTiles, Func<int, bool> mayStation)
    {
        if (!completeField.IsComplete || completeField.Radius != int.MaxValue) { IsComplete = true; return; }
        _topology = new ArmyPassTopology(map, completeField.Centre);
        _sources = enemyTiles.ToArray();
        _cities = friendlyCityTiles.ToArray();
        _mayStation = mayStation;
    }

    internal int Step(int budget)
    {
        if (IsComplete) return 0;
        int used = _topology.Step(budget);
        if (_topology.IsComplete)
        {
            _candidates = _topology.Classify(_sources, _cities, _mayStation);
            IsComplete = true;
        }
        return used;
    }
}
