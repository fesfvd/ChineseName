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
        if (pAnchor < 0L) return chain;
        chain.Add(pAnchor);

        // 向上：父表是单链，撞回已入链的人（存档里的环）就停，guard 再兜一层死循环。
        long cursor = pAnchor;
        for (int guard = pParentOf.Count + 1; guard > 0; guard--)
        {
            long parent;
            if (!pParentOf.TryGetValue(cursor, out parent)) break;
            if (!chain.Add(parent)) break;
            cursor = parent;
        }

        // 向下：先倒排一次「父 → 子」，再从锚点广度优先。只从锚点出发，
        // 所以「祖先的其它后代」（叔伯、堂亲）不会混进链里——那是旁支，不是这个人的血脉。
        Dictionary<long, List<long>> children = new Dictionary<long, List<long>>();
        foreach (KeyValuePair<long, long> pair in pParentOf)
        {
            List<long> list;
            if (!children.TryGetValue(pair.Value, out list))
            {
                list = new List<long>();
                children.Add(pair.Value, list);
            }
            list.Add(pair.Key);
        }
        Queue<long> queue = new Queue<long>();
        queue.Enqueue(pAnchor);
        while (queue.Count > 0)
        {
            long id = queue.Dequeue();
            List<long> list;
            if (!children.TryGetValue(id, out list)) continue;
            foreach (long child in list) if (chain.Add(child)) queue.Enqueue(child);
        }
        return chain;
    }
}
