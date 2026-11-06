using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>一个同胞：谁、排行、男女、是不是同父异母（庶）。</summary>
public struct SiblingEntry
{
    public long id;
    public int birth;
    public bool female;
    public bool half;
    public bool older;
}

/// <summary>
/// 同父或同母的其它子女，按出生年排序。
/// 同父异母标「庶」：宗法里这是嫡庶之别，不能和同母的一视同仁。
/// 纯逻辑，不引用游戏类型。
/// </summary>
public static class SiblingSet
{
    /// <summary>氏族世系图用的入口：只在该族后代闭包里找。</summary>
    public static List<SiblingEntry> Of(ClanLineageGraph pGraph, long pId)
    {
        if (pGraph == null) return new List<SiblingEntry>();
        KinNode self;
        if (!pGraph.nodes.TryGetValue(pId, out self)) return new List<SiblingEntry>();
        return Collect(pGraph.nodes.Values, self);
    }

    /// <summary>人物家谱用的入口：账本全图，同胞可能已经不在本族（出嫁、分宗）。</summary>
    public static List<SiblingEntry> Of(KinGraph pGraph, long pId)
    {
        if (pGraph == null) return new List<SiblingEntry>();
        KinNode self;
        if (!pGraph.TryGet(pId, out self)) return new List<SiblingEntry>();
        return Collect(pGraph.All(), self);
    }

    private static List<SiblingEntry> Collect(IEnumerable<KinNode> pNodes, KinNode pSelf)
    {
        List<SiblingEntry> result = new List<SiblingEntry>();
        bool hasFather = pSelf.father >= 0L;
        bool hasMother = pSelf.mother >= 0L;
        if (!hasFather && !hasMother) return result;

        foreach (KinNode node in pNodes)
        {
            if (node.id == pSelf.id) continue;
            bool sameFather = hasFather && node.father == pSelf.father;
            bool sameMother = hasMother && node.mother == pSelf.mother;
            if (!sameFather && !sameMother) continue;
            bool half = !(sameFather && sameMother);
            result.Add(new SiblingEntry
            {
                id = node.id,
                birth = node.birth,
                female = node.female,
                half = half,
                older = pSelf.birth != KinNode.UNKNOWN_BIRTH && node.birth != KinNode.UNKNOWN_BIRTH
                    ? node.birth < pSelf.birth : pSelf.id > node.id
            });
        }

        result.Sort(delegate (SiblingEntry a, SiblingEntry b)
        {
            if (a.birth != b.birth && a.birth != KinNode.UNKNOWN_BIRTH && b.birth != KinNode.UNKNOWN_BIRTH)
                return a.birth.CompareTo(b.birth);
            return a.id.CompareTo(b.id);
        });
        return result;
    }

    /// <summary>兄 / 弟 / 姊 / 妹，庶出加「庶」。</summary>
    public static string Term(SiblingEntry pEntry)
    {
        return pEntry.half ? "庶" + Base(pEntry) : Base(pEntry);
    }

    /// <summary>
    /// 同胞称谓带序次：长兄 / 二兄 / 三弟 / 长姊（Q15/Q18）。
    /// 序次按同性别各自计数——兄与姊不共用一个序号，否则「二姊」会排到兄弟后面去。
    /// 庶出仍把「庶」打在最前，序次跟在后面（庶二兄）。
    /// </summary>
    public static string Term(SiblingEntry pEntry, int pOrder)
    {
        string baseTerm = Base(pEntry);
        string ordinal = KinTermText.SiblingOrdinal(pOrder);
        string text = ordinal.Length > 0 ? ordinal + baseTerm : baseTerm;
        return pEntry.half ? "庶" + text : text;
    }

    private static string Base(SiblingEntry pEntry)
    {
        return pEntry.female ? (pEntry.older ? "姊" : "妹") : (pEntry.older ? "兄" : "弟");
    }
}