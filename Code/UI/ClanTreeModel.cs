using System;
using System.Collections.Generic;

namespace Chinese_Name.ui;

/// <summary>
/// 大宗小宗页的纯数据：一个氏族的宗支关系只由 parent_clan_id 决定。
/// 缺失父宗、父宗已灭、父子成环都必须能安全展示，不能让页面空白或死循环。
/// </summary>
internal sealed class ClanTreeEntry
{
    public long Id = -1L;
    public long ParentId = -1L;
    public string ParentName = string.Empty;
    public string Name = string.Empty;
    public string Standing = string.Empty;
    public string Founder = string.Empty;
    public string Chief = string.Empty;
    public string Kingdom = string.Empty;
    public long FounderId = -1L;
    public long ChiefId = -1L;
    public int Tier = 1;
    public int Generation;
    public int Members;

    /// <summary>已灭：账本记了终年（Extinct / Enforced / Disbanded），卡片转灰白。</summary>
    public bool Ended;

    /// <summary>
    /// 现任「宗子」其实是摄理（宪法 6.4，ActingChiefs 里有他、没有合法宗子）。
    /// 摄理不是宗子，卡片不能写「宗子 X」——玩家会以为这一支有人承祀了。
    /// </summary>
    public bool Acting;

    /// <summary>已灭氏族的亡因，取 ClanEndKind 原值；空串按「散族」口径显示。</summary>
    public string EndKind = string.Empty;

    /// <summary>峰值在册人数；仅账本侧的已灭氏族有观测值，活族取当前人数。</summary>
    public int PeakSize = -1;

    /// <summary>
    /// 分出层级（AssignBranchLevels 派生，不落盘）：0 = 根大宗；
    /// 1 = 大宗直分；n ≥ 2 = 小宗再分出去的第 n 代支。
    /// </summary>
    public int BranchLevel;
}

internal sealed class ClanTreeNode
{
    public long Id;
    public long ParentId;
    public string Name;
    public string Founder;
    public string Chief;
    public string Kingdom;
    public long FounderId;
    public long ChiefId;
    public int Tier;
    public int Generation;
    public int Members;
    public int Depth;
    public bool IsRoot;
    public bool IsOrphan;
    public bool IsSelected;
    public bool IsRoyal;
    public bool Ended;
    public string EndKind;
    public int PeakSize;
    public int BranchLevel;
}

/// <summary>
/// parent_clan_id 的邻接表：一个氏族最多一个父宗、任意个直系子宗。
/// 父宗不在表内（失宗）或父指向自己都不算边，这样向下遍历时不会踩空。
/// 子列表按 Tier → Generation → Id 排好序，保证每次打开的放射图角度一致。
/// </summary>
internal sealed class ClanTreeAdjacency
{
    internal readonly Dictionary<long, long> parentOf = new Dictionary<long, long>();
    internal readonly Dictionary<long, List<long>> childrenOf = new Dictionary<long, List<long>>();

    internal static ClanTreeAdjacency Build(IReadOnlyList<ClanTreeEntry> pEntries)
    {
        ClanTreeAdjacency result = new ClanTreeAdjacency();
        if (pEntries == null) return result;

        Dictionary<long, ClanTreeEntry> by_id = new Dictionary<long, ClanTreeEntry>();
        for (int i = 0; i < pEntries.Count; i++)
        {
            ClanTreeEntry entry = pEntries[i];
            if (entry == null || entry.Id < 0L || by_id.ContainsKey(entry.Id)) continue;
            by_id.Add(entry.Id, entry);
        }

        HashSet<long> linked = new HashSet<long>();
        for (int i = 0; i < pEntries.Count; i++)
        {
            ClanTreeEntry entry = pEntries[i];
            if (entry == null || !by_id.ContainsKey(entry.Id)) continue;
            long parent = entry.ParentId;
            if (parent < 0L || parent == entry.Id || !by_id.ContainsKey(parent)) continue;
            if (!linked.Add(entry.Id)) continue;

            result.parentOf[entry.Id] = parent;
            List<long> list;
            if (!result.childrenOf.TryGetValue(parent, out list))
            {
                list = new List<long>();
                result.childrenOf.Add(parent, list);
            }
            list.Add(entry.Id);
        }

        foreach (List<long> list in result.childrenOf.Values)
            list.Sort(delegate(long pA, long pB) { return ClanTreeModel.Compare(by_id[pA], by_id[pB]); });
        return result;
    }
}

/// <summary>
/// 把活着的氏族排成「大宗在上、小宗在下」的扁平树。
/// 返回顺序就是绘制顺序，Depth 决定缩进；不做任何法理判断，只做展示排序。
/// </summary>
internal static class ClanTreeModel
{
    /// <summary>
    /// 大宗/小宗的唯一判据：clan_tier &lt; 2 且未绝。
    /// 概览计数、卡片身份条、档位文案一律走这里——以前三处各判一套，
    /// 结果父宗绝了小宗会在概览里算成大宗、卡片上又不认。
    /// </summary>
    internal static bool IsMajor(ClanTreeEntry pEntry)
    {
        return pEntry != null && !pEntry.Ended && pEntry.Tier < 2;
    }

    internal static List<ClanTreeNode> Build(IReadOnlyList<ClanTreeEntry> pEntries, long pSelectedId)
    {
        List<ClanTreeNode> result = new List<ClanTreeNode>();
        if (pEntries == null || pEntries.Count == 0) return result;

        Dictionary<long, ClanTreeEntry> by_id = new Dictionary<long, ClanTreeEntry>();
        for (int i = 0; i < pEntries.Count; i++)
        {
            ClanTreeEntry entry = pEntries[i];
            if (entry == null || entry.Id < 0L || by_id.ContainsKey(entry.Id)) continue;
            by_id.Add(entry.Id, entry);
        }
        if (by_id.Count == 0) return result;

        Dictionary<long, List<ClanTreeEntry>> children = new Dictionary<long, List<ClanTreeEntry>>();
        List<ClanTreeEntry> roots = new List<ClanTreeEntry>();

        foreach (ClanTreeEntry entry in by_id.Values)
        {
            bool has_parent = entry.ParentId >= 0L && entry.ParentId != entry.Id && by_id.ContainsKey(entry.ParentId);
            if (!has_parent)
            {
                roots.Add(entry);
                continue;
            }

            List<ClanTreeEntry> list;
            if (!children.TryGetValue(entry.ParentId, out list))
            {
                list = new List<ClanTreeEntry>();
                children.Add(entry.ParentId, list);
            }
            list.Add(entry);
        }

        SortEntries(roots);
        foreach (List<ClanTreeEntry> list in children.Values) SortEntries(list);

        HashSet<long> visited = new HashSet<long>();
        List<List<ClanTreeNode>> groups = new List<List<ClanTreeNode>>();

        for (int i = 0; i < roots.Count; i++)
        {
            ClanTreeEntry root = roots[i];
            if (!visited.Add(root.Id)) continue;

            List<ClanTreeNode> group = new List<ClanTreeNode>();
            bool orphan = root.ParentId >= 0L && root.ParentId != root.Id && !by_id.ContainsKey(root.ParentId);
            Walk(root, 0, orphan, children, visited, group, pSelectedId);
            groups.Add(group);
        }

        // 父子成环时没有任何根，剩下的节点也必须显示出来；取第一个未访问节点当根。
        foreach (ClanTreeEntry entry in by_id.Values)
        {
            if (visited.Contains(entry.Id)) continue;
            visited.Add(entry.Id);

            List<ClanTreeNode> group = new List<ClanTreeNode>();
            Walk(entry, 0, true, children, visited, group, pSelectedId);
            groups.Add(group);
        }

        int selected_group = -1;
        for (int i = 0; i < groups.Count; i++)
        {
            if (Contains(groups[i], pSelectedId))
            {
                selected_group = i;
                break;
            }
        }

        if (selected_group > 0)
        {
            List<ClanTreeNode> first = groups[selected_group];
            groups.RemoveAt(selected_group);
            groups.Insert(0, first);
        }

        for (int i = 0; i < groups.Count; i++) result.AddRange(groups[i]);
        return result;
    }

    /// <summary>
    /// 本宗所属的那棵连通树：沿 parent_clan_id 双向遍历，把父宗、兄弟支、子孙都收进来。
    /// 显式 visited 集合兜底父子成环；选中族不在表内时返回空表，由调用方决定怎么退化。
    /// 返回顺序是 BFS 顺序，仅供插入；放射布局会按自己的规则重新摆位。
    /// </summary>
    internal static List<ClanTreeEntry> CollectComponent(IReadOnlyList<ClanTreeEntry> pEntries, long pSelectedId)
    {
        List<ClanTreeEntry> result = new List<ClanTreeEntry>();
        if (pEntries == null || pEntries.Count == 0 || pSelectedId < 0L) return result;

        Dictionary<long, ClanTreeEntry> by_id = new Dictionary<long, ClanTreeEntry>();
        for (int i = 0; i < pEntries.Count; i++)
        {
            ClanTreeEntry entry = pEntries[i];
            if (entry == null || entry.Id < 0L || by_id.ContainsKey(entry.Id)) continue;
            by_id.Add(entry.Id, entry);
        }
        if (!by_id.ContainsKey(pSelectedId)) return result;

        ClanTreeAdjacency adjacency = ClanTreeAdjacency.Build(pEntries);
        Queue<long> queue = new Queue<long>();
        HashSet<long> visited = new HashSet<long>();
        queue.Enqueue(pSelectedId);
        visited.Add(pSelectedId);

        while (queue.Count > 0)
        {
            long id = queue.Dequeue();
            result.Add(by_id[id]);

            long parent;
            if (adjacency.parentOf.TryGetValue(id, out parent) && visited.Add(parent)) queue.Enqueue(parent);

            List<long> children;
            if (!adjacency.childrenOf.TryGetValue(id, out children)) continue;
            for (int i = 0; i < children.Count; i++)
                if (visited.Add(children[i])) queue.Enqueue(children[i]);
        }
        return result;
    }

    /// <summary>
    /// 分出层级派生（纯逻辑，sim 直链）：沿 parent 链上看父宗档位。
    /// 父宗是大宗（tier &lt; 2）→ 本支是「大宗直分」（1）；父宗是小宗 → 父的层级 + 1。
    /// 根宗与父宗不在表内的 → 0（不标层级，不猜）；旧档断链停在哪层就显示哪层。
    /// 父子成环是脏数据：靠行走集终止递归保证不挂死，环上的层级值不保证语义。
    /// </summary>
    internal static void AssignBranchLevels(IReadOnlyList<ClanTreeEntry> pEntries)
    {
        if (pEntries == null) return;

        Dictionary<long, ClanTreeEntry> by_id = new Dictionary<long, ClanTreeEntry>();
        for (int i = 0; i < pEntries.Count; i++)
        {
            ClanTreeEntry entry = pEntries[i];
            if (entry == null || entry.Id < 0L || by_id.ContainsKey(entry.Id)) continue;
            by_id.Add(entry.Id, entry);
        }

        Dictionary<long, int> cache = new Dictionary<long, int>();
        HashSet<long> walking = new HashSet<long>();
        foreach (ClanTreeEntry entry in by_id.Values)
            entry.BranchLevel = LevelOf(entry.Id, by_id, cache, walking);
    }

    private static int LevelOf(long pId, Dictionary<long, ClanTreeEntry> pById,
                               Dictionary<long, int> pCache, HashSet<long> pWalking)
    {
        int cached;
        if (pCache.TryGetValue(pId, out cached)) return cached;

        ClanTreeEntry entry;
        if (!pById.TryGetValue(pId, out entry) || entry == null) return 0;
        // pWalking 已含 pId 说明父子成环：这一环按「不标层级」收尾，靠缓存终止递归。
        if (!pWalking.Add(pId)) return 0;

        int level = 0;
        ClanTreeEntry parent;
        if (entry.ParentId >= 0L && entry.ParentId != pId &&
            pById.TryGetValue(entry.ParentId, out parent) && parent != null)
        {
            level = parent.Tier >= 2 ? LevelOf(parent.Id, pById, pCache, pWalking) + 1 : 1;
        }
        pWalking.Remove(pId);
        pCache[pId] = level;
        return level;
    }

    /// <summary>大宗小宗页的统一排序键：法理层级 → 代次（未知排最后）→ ID。排序与放射子序共用。</summary>
    internal static int Compare(ClanTreeEntry pA, ClanTreeEntry pB)
    {
        if (pA == null) return pB == null ? 0 : 1;
        if (pB == null) return -1;

        int tier = pA.Tier.CompareTo(pB.Tier);
        if (tier != 0) return tier;

        int generation_a = pA.Generation > 0 ? pA.Generation : int.MaxValue - 1;
        int generation_b = pB.Generation > 0 ? pB.Generation : int.MaxValue - 1;
        int generation = generation_a.CompareTo(generation_b);
        if (generation != 0) return generation;

        return pA.Id.CompareTo(pB.Id);
    }

    private static void Walk(ClanTreeEntry pEntry, int pDepth, bool pOrphan,
                             Dictionary<long, List<ClanTreeEntry>> pChildren,
                             HashSet<long> pVisited, List<ClanTreeNode> pOut, long pSelectedId)
    {
        ClanTreeNode node = new ClanTreeNode();
        node.Id = pEntry.Id;
        node.ParentId = pEntry.ParentId;
        node.Name = pEntry.Name ?? string.Empty;
        node.Founder = pEntry.Founder ?? string.Empty;
        node.Chief = pEntry.Chief ?? string.Empty;
        node.Kingdom = pEntry.Kingdom ?? string.Empty;
        node.FounderId = pEntry.FounderId;
        node.ChiefId = pEntry.ChiefId;
        node.Tier = pEntry.Tier;
        node.Generation = pEntry.Generation;
        node.Members = pEntry.Members;
        node.Depth = pDepth;
        node.IsRoot = pDepth == 0;
        node.IsOrphan = pOrphan;
        node.IsSelected = pEntry.Id == pSelectedId;
        node.IsRoyal = !string.IsNullOrEmpty(node.Kingdom);
        node.Ended = pEntry.Ended;
        node.EndKind = pEntry.EndKind ?? string.Empty;
        node.PeakSize = pEntry.PeakSize;
        node.BranchLevel = pEntry.BranchLevel;
        pOut.Add(node);

        List<ClanTreeEntry> list;
        if (!pChildren.TryGetValue(pEntry.Id, out list)) return;

        for (int i = 0; i < list.Count; i++)
        {
            ClanTreeEntry child = list[i];
            if (!pVisited.Add(child.Id)) continue;
            Walk(child, pDepth + 1, false, pChildren, pVisited, pOut, pSelectedId);
        }
    }

    private static bool Contains(List<ClanTreeNode> pGroup, long pId)
    {
        if (pId < 0L) return false;
        for (int i = 0; i < pGroup.Count; i++)
        {
            if (pGroup[i].Id == pId) return true;
        }
        return false;
    }

    private static void SortEntries(List<ClanTreeEntry> pList)
    {
        pList.Sort(Compare);
    }
}
