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
    public string rank;    // 子辈「长子」「次女」；同胞「兄」「庶妹」；其余空
    public bool alive;
    public bool known;     // 谱系里有没有这个人
}

/// <summary>一辈夫妻。配偶可能缺（未婚、外族、谱系未采）。</summary>
public struct KinCouple
{
    public KinPerson main;
    public KinPerson spouse;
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
/// 排行不存字段、每次按父系子女表现算：谱系是流式补进来的，存下来的排行动不动就过期。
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

        // 序次按同性别分开数，且本人也占一个号：本人是男的，他的弟弟就排「二」而不是「长」（Q15/Q18）。
        // 与汉语习惯一致——一家兄弟里老大是长兄，老二既可称二兄也可称二弟，取决于是不是比本人早生。
        List<SiblingEntry> siblings = SiblingSet.Of(pGraph, pId);
        List<SiblingEntry> ranking = new List<SiblingEntry>(siblings);
        ranking.Add(new SiblingEntry { id = self.id, birth = self.birth, female = self.female });
        ranking.Sort(CompareOrder);

        foreach (SiblingEntry entry in siblings)
        {
            int order = 0;
            foreach (SiblingEntry other in ranking)
            {
                if (other.female != entry.female) continue;
                order++;
                if (other.id == entry.id) break;
            }

            KinPerson person = Person(pGraph, entry.id, SiblingSet.Term(entry, order));
            if (person.known) tree.siblings.Add(person);
        }

        return tree;
    }

    /// <summary>同胞序次用的排序：先出生年（未知的按 id 垫底），同龄再比 id。</summary>
    private static int CompareOrder(SiblingEntry pA, SiblingEntry pB)
    {
        bool knownA = pA.birth != KinNode.UNKNOWN_BIRTH;
        bool knownB = pB.birth != KinNode.UNKNOWN_BIRTH;
        if (knownA && knownB && pA.birth != pB.birth) return pA.birth.CompareTo(pB.birth);
        if (knownA != knownB) return knownA ? -1 : 1;
        return pA.id.CompareTo(pB.id);
    }

    /// <summary>上三代夫妻，按由远及近排；缺哪代就少几段（不补空位，UI 自己按数量让位）。</summary>
    public static KinCouple[] Line(KinGraph pGraph, KinNode pSelf)
    {
        List<KinCouple> chain = new List<KinCouple>();
        KinNode child = pSelf;
        for (int depth = 0; depth < LineDepth; depth++)
        {
            KinNode father;
            if (!pGraph.TryGet(child.father, out father)) break;

            KinCouple couple = new KinCouple();
            couple.main = Person(father, string.Empty);

            // 这一代的母亲就是下一层那位（child）的母亲；比再扫全图找配偶稳。
            KinNode mother;
            if (pGraph.TryGet(child.mother, out mother)) couple.spouse = Person(mother, string.Empty);
            chain.Add(couple);

            child = father;
        }

        chain.Reverse();
        return chain.ToArray();
    }

    /// <summary>子女按出生年排，未知年份排在后面；排行按「同父」口径算（宗法看父系）。</summary>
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

        kids.Sort(delegate (KinNode a, KinNode b)
        {
            if (a.birth != b.birth && a.birth != KinNode.UNKNOWN_BIRTH && b.birth != KinNode.UNKNOWN_BIRTH)
                return a.birth.CompareTo(b.birth);
            return a.id.CompareTo(b.id);
        });

        for (int i = 0; i < kids.Count; i++)
        {
            KinNode kid = kids[i];
            result.Add(Person(kid, KinTermText.ForBirthOrder(i + 1, kid.female)));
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

        siblings.Sort(delegate (KinNode a, KinNode b)
        {
            if (a.birth != b.birth && a.birth != KinNode.UNKNOWN_BIRTH && b.birth != KinNode.UNKNOWN_BIRTH)
                return a.birth.CompareTo(b.birth);
            return a.id.CompareTo(b.id);
        });

        for (int i = 0; i < siblings.Count; i++)
        {
            if (siblings[i].id == pId) return KinTermText.ForBirthOrder(i + 1, self.female);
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