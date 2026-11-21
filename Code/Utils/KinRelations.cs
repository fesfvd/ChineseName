using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>家谱里的一个人。数值全部来自谱系快照，不引用游戏类型，可直接跑推演。</summary>
public struct KinPerson
{
    public long id;
    public string name;
    public bool female;
    public int birth;      // UNKNOWN_BIRTH 表示未知
    public int death;      // 同上；在世为 UNKNOWN_BIRTH
    public int generation;
    public string rank;    // 子辈「长子」「嫡次女」；同胞「兄」「庶妹」；其余空
                           // 子女位的嫡庶由 KinshipRules.ConsortLabel 加前缀，证据不足时只有排行
    public bool alive;
    public bool known;     // 谱系里有没有这个人
}

/// <summary>一辈夫妻。配偶可能缺（未婚、外族、谱系未采）。</summary>
public struct KinCouple
{
    public KinPerson main;
    public KinPerson spouse;
    // 主位是父还是母。母系婚、入赘、精灵双系的谱里这一辈的主位是母亲，
    // 卷首不能一律写「父 X」——UI 按这一位决定用哪个称谓。
    public bool mainIsFather;
}

/// <summary>
/// 一个人能直接看见的那一小棵树：上三代（每代带配偶）、同胞、配偶、子女。
/// 只做「谁在哪一格」，画成什么形状交给 UI。
/// </summary>
public sealed class KinTree
{
    public KinPerson self;
    public KinCouple[] line = new KinCouple[0];   // 由远及近：曾祖 → 祖 → 父
    public List<KinPerson> siblings = new List<KinPerson>();
    public List<KinPerson> children = new List<KinPerson>();
    public KinPerson spouse;

    public bool HasLine { get { return line != null && line.Length > 0; } }
}

/// <summary>
/// 人物家谱的数据：从谱系快照里摘出上三代、同胞、子女、配偶。
///
/// 排行不存字段、每次按谱系图现算（KinAddress 同一口径）：谱系是流式补进来的，存下来的排行动不动就过期。
/// 配偶优先用传入的 lover_id（游戏里的实际伴侣），取不到才回落到「最小的孩子的另一位家长」。
/// </summary>
public static class KinRelations
{
    public const int LineDepth = 3;

    public static KinTree Of(KinGraph pGraph, long pId)
    {
        return Of(pGraph, pId, -1L);
    }

    public static KinTree Of(KinGraph pGraph, long pId, long pLoverId)
    {
        KinTree tree = new KinTree();
        if (pGraph == null) return tree;
        KinNode self;
        if (!pGraph.TryGet(pId, out self)) return tree;

        tree.self = Person(self, Rank(pGraph, self.id));
        tree.line = Line(pGraph, self);
        tree.children = Children(pGraph, self);
        tree.spouse = Spouse(pGraph, self, pLoverId);

        // 同胞称谓与序次统一由 KinAddress 算：同性别各数一套，本人也占号，
        // 所以本人是男的时弟弟排「二」而不是「长」（Q15/Q18），且与世系图卡片同源。
        KinAddressIndex addresses = KinAddress.Index(pGraph, pId);
        foreach (SiblingEntry entry in SiblingSet.Of(pGraph, pId))
        {
            KinPerson person = Person(pGraph, entry.id, addresses.Sibling(entry.id));
            if (person.known) tree.siblings.Add(person);
        }

        return tree;
    }

    /// <summary>
    /// 上三代夫妻，按由远及近排；缺哪代就少几段（不补空位，UI 自己按数量让位）。
    /// 上溯认父、父不详认母、再退回 parent 槽：只沿父槽会把母系婚（女系、入赘、精灵双系）
    /// 的整条母系祖先丢掉，家谱还会误报「上三代失载」。
    /// </summary>
    public static KinCouple[] Line(KinGraph pGraph, KinNode pSelf)
    {
        List<KinCouple> chain = new List<KinCouple>();
        KinNode child = pSelf;
        for (int depth = 0; depth < LineDepth; depth++)
        {
            long otherId;
            long mainId = FirstParent(pGraph, child, out otherId);
            KinNode main;
            if (mainId < 0L || !pGraph.TryGet(mainId, out main)) break;

            KinCouple couple = new KinCouple();
            couple.main = Person(main, string.Empty);
            // 只有 father 槽才算父系证据（KinEdges.ParentsOf 的顺序约定）；
            // 父槽空着时按主位的性别反推，免得把母亲写成父亲。
            couple.mainIsFather = mainId == child.father || (child.father < 0L && !main.female);

            // 配偶取同一位孩子的另一位亲长：比再扫全图找伴侣稳。
            KinNode other;
            if (otherId >= 0L && pGraph.TryGet(otherId, out other)) couple.spouse = Person(other, string.Empty);
            chain.Add(couple);

            child = main;
        }

        chain.Reverse();
        return chain.ToArray();
    }

    /// <summary>
    /// 一位孩子的两位亲长：主位（父 → 母 → parent1 → parent2 里第一个可用的）写进返回值，
    /// 另一位写进 pOtherId。两者都跳过自环与谱里取不到的人；都取不到返回 -1。
    /// </summary>
    private static long FirstParent(KinGraph pGraph, KinNode pChild, out long pOtherId)
    {
        pOtherId = -1L;
        if (pGraph == null) return -1L;

        long[] slots = new long[KinEdges.SlotCount];
        int count = KinEdges.ParentsOf(pChild, slots);
        long mainId = -1L;
        for (int i = 0; i < count; i++)
        {
            long id = slots[i];
            if (id < 0L || id == pChild.id) continue;
            KinNode node;
            if (!pGraph.TryGet(id, out node)) continue;
            if (mainId < 0L)
            {
                mainId = id;
                continue;
            }
            pOtherId = id;
            break;
        }

        return mainId;
    }

    /// <summary>
    /// 子女按出生年排（未知年份垫底）；排行按同性别各自从 1 数（长子=最年长的儿子），
    /// 与世系图卡片（KinAddress）的序次同口径；嫡庶前缀也转调同一个 ConsortLabel，
    /// 两边对同一人只会写出同一个字（旧档没冻结出生证据时都留空，不猜）。
    /// </summary>
    public static List<KinPerson> Children(KinGraph pGraph, KinNode pSelf)
    {
        List<KinPerson> result = new List<KinPerson>();
        List<long> ids;
        if (!pGraph.TryGetChildIds(pSelf.id, out ids)) return result;

        List<KinNode> kids = new List<KinNode>();
        foreach (long id in ids)
        {
            KinNode node;
            if (!pGraph.TryGet(id, out node)) continue;
            if (node.father != pSelf.id && node.mother != pSelf.id) continue;
            kids.Add(node);
        }

        kids.Sort(delegate (KinNode a, KinNode b) { return KinAddress.CompareBirth(pGraph, a.id, b.id); });

        int sons = 0;
        int daughters = 0;
        foreach (KinNode kid in kids)
        {
            int order = kid.female ? ++daughters : ++sons;
            string consort = KinshipRules.ConsortLabel(KinshipRules.ConsortClass(kid, pSelf.id));
            result.Add(Person(kid, consort + KinTermText.ForBirthOrder(order, kid.female)));
        }

        return result;
    }

    /// <summary>
    /// 配偶：先认游戏里的 lover，再认「最小的孩子的另一位家长」。
    /// 两条都取不到就返回 unknown —— 未婚、外族、或谱系没采到，UI 那一格留白。
    /// </summary>
    public static KinPerson Spouse(KinGraph pGraph, KinNode pSelf, long pLoverId)
    {
        if (pLoverId >= 0L && pLoverId != pSelf.id)
        {
            KinNode lover;
            if (pGraph.TryGet(pLoverId, out lover)) return Person(lover, string.Empty);
        }

        KinNode best = new KinNode();
        bool found = false;
        foreach (KinNode node in pGraph.All())
        {
            if (node.father != pSelf.id && node.mother != pSelf.id) continue;
            long other = node.father == pSelf.id ? node.mother : node.father;
            if (other < 0L || other == pSelf.id) continue;
            if (!found || node.birth > best.birth)
            {
                best = node;
                found = true;
            }
        }

        if (!found) return default(KinPerson);
        long spouseId = best.father == pSelf.id ? best.mother : best.father;
        KinNode spouse;
        if (!pGraph.TryGet(spouseId, out spouse)) return default(KinPerson);
        return Person(spouse, string.Empty);
    }

    /// <summary>
    /// 账本里有据可考的最高祖先：父在则上溯父，否则上溯母；成环或断档即停。
    /// 本纪与家谱的快照入口用它确定「从谁往下展开」——只按账本记下的边，
    /// 不按氏族名反猜 clanId，也不拿现任宗子冒充始祖（D23）。
    /// </summary>
    public static long RootAncestor(KinGraph pGraph, long pId)
    {
        if (pGraph == null || pId < 0L) return pId;

        long cursor = pId;
        HashSet<long> seen = new HashSet<long> { pId };
        while (true)
        {
            KinNode node;
            if (!pGraph.TryGet(cursor, out node)) return cursor;

            long next = node.father >= 0L ? node.father : node.mother;
            if (next < 0L || next == cursor) return cursor;
            if (!pGraph.TryGet(next, out _)) return cursor;
            if (!seen.Add(next)) return cursor;
            cursor = next;
        }
    }

    /// <summary>「长子」「次女」这类排行；没有父也没有母时退回单字「子」「女」。</summary>
    public static string Rank(KinGraph pGraph, long pId)
    {
        KinNode self;
        if (pGraph == null || !pGraph.TryGet(pId, out self)) return string.Empty;

        long anchor = self.father >= 0L ? self.father : self.mother;
        string suffix = self.female ? "女" : "子";
        if (anchor < 0L) return suffix;

        List<KinNode> siblings = new List<KinNode>();
        foreach (KinNode node in pGraph.All())
        {
            if (node.father != anchor && node.mother != anchor) continue;
            siblings.Add(node);
        }

        siblings.Sort(delegate (KinNode a, KinNode b) { return KinAddress.CompareBirth(pGraph, a.id, b.id); });

        int order = 0;
        foreach (KinNode node in siblings)
        {
            if (node.female != self.female) continue;
            order++;
            if (node.id == pId) return KinTermText.ForBirthOrder(order, self.female);
        }

        return suffix;
    }

    /// <summary>生卒：未知写 ？，在世写「今」。</summary>
    public static string Years(KinPerson pPerson)
    {
        if (!pPerson.known) return string.Empty;
        string birth = pPerson.birth == KinNode.UNKNOWN_BIRTH ? "?" : pPerson.birth.ToString();
        if (pPerson.alive) return birth + "–今";
        string death = pPerson.death == KinNode.UNKNOWN_BIRTH ? "?" : pPerson.death.ToString();
        return birth + "–" + death;
    }

    public static KinPerson Person(KinGraph pGraph, long pId, string pRank)
    {
        KinNode node;
        if (pGraph == null || !pGraph.TryGet(pId, out node)) return default(KinPerson);
        return Person(node, pRank);
    }

    private static KinPerson Person(KinNode pNode, string pRank)
    {
        return new KinPerson
        {
            id = pNode.id,
            name = pNode.name,
            female = pNode.female,
            birth = pNode.birth,
            death = pNode.alive ? KinNode.UNKNOWN_BIRTH : pNode.deathYear,
            generation = pNode.generation,
            rank = pRank,
            alive = pNode.alive,
            known = pNode.id >= 0L
        };
    }
}