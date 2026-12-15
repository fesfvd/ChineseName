using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>
/// 焦点链：从一个人出发，沿主父边一路向上收到始祖，向下收全部后代。
///
/// 世系图的「追溯」就靠这一份集合：链上的线加粗提亮，链外的线与卡片一律不动
/// （用户 2026-11-15 裁定不要压暗——这张图的价值在于旁支之间也看得见；
/// 2026-11-20 改纯悬停驱动、移开全暗，触发口径在 ClanLineageCanvas；
/// 2026-11-21 裁定向下恢复全部后代——金线直观显示这一支在整体中的占比，
/// 曾收窄到直属子女一代，一天后按用户复核改回）。
/// 纯逻辑：只吃「子 → 父」一张表，不引用游戏类型，可被 Tools/sim 直链。
/// </summary>
internal static class ClanLineageChain
{
    /// <summary>
    /// 锚点 + 全部祖先 + 全部后代。锚点为负或不在表里时只回它自己（调用方自己判有没有位置）。
    /// 只在「子 → 父」表上走，因此配偶与姻亲不会被顺进来。
    /// </summary>
    internal static HashSet<long> Build(IDictionary<long, long> pParentOf, long pAnchor)
    {
        HashSet<long> chain = new HashSet<long>();
        Populate(pParentOf, ChildrenOf(pParentOf), pAnchor, chain);
        return chain;
    }

    internal static Dictionary<long, List<long>> ChildrenOf(IDictionary<long, long> pParentOf)
    {
        Dictionary<long, List<long>> children = new Dictionary<long, List<long>>();
        if (pParentOf == null) return children;
        foreach (KeyValuePair<long, long> pair in pParentOf)
        {
            if (!children.TryGetValue(pair.Value, out List<long> list))
                children.Add(pair.Value, list = new List<long>());
            list.Add(pair.Key);
        }
        return children;
    }

    internal static void Populate(IDictionary<long, long> pParentOf,
        IDictionary<long, List<long>> pChildrenOf, long pAnchor, HashSet<long> pChain)
    {
        if (pChain == null) return;
        pChain.Clear();
        if (pAnchor < 0L) return;
        pChain.Add(pAnchor);

        // 向上：父表是单链，撞回已入链的人（存档里的环）就停，guard 再兜一层死循环。
        long cursor = pAnchor;
        for (int guard = (pParentOf == null ? 0 : pParentOf.Count) + 1; guard > 0; guard--)
        {
            long parent;
            if (pParentOf == null || !pParentOf.TryGetValue(cursor, out parent)) break;
            if (!pChain.Add(parent)) break;
            cursor = parent;
        }

        // 只从锚点向下遍历，所以祖先的其它后代不会混入这条血脉链。
        if (pChildrenOf == null) return;
        Queue<long> queue = new Queue<long>();
        queue.Enqueue(pAnchor);
        while (queue.Count > 0)
        {
            long id = queue.Dequeue();
            List<long> list;
            if (!pChildrenOf.TryGetValue(id, out list)) continue;
            foreach (long child in list) if (pChain.Add(child)) queue.Enqueue(child);
        }
    }
}
