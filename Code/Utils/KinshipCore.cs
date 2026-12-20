using System;
using System.Collections.Generic;
using System.Text;

namespace Chinese_Name.utils;

/// <summary>
/// 谱系节点。刻意不引用任何游戏类型，Tools/sim 可以链接同一份源码跑用例。
/// 只记血缘与身份：父、母、性别、出生年、代际、名字。
/// </summary>
public struct KinNode
{
    public long id;
    public long father;
    public long mother;
    public bool female;
    public int birth;       // 出生年；UNKNOWN_BIRTH 表示未知
    public int generation;
    public string name;
    public bool alive;
    public int deathYear;
    public long parent1;
    public long parent2;
    // 发妻/发夫（第一次结成的伴侣）。只作世系图的配偶线索，不参与继承与亲等判定。
    public long partner;
    // 最后一次结成的伴侣。与 partner 一起覆盖「换过伴侣、但中间没有子女」的旧档。
    public long lastPartner;
    // 只在真实出生事件写入；旧档、普通快照与读档恢复保持未知。
    internal bool ritualChild; // 仅在承嗣图标记，出生图不写入此值。
    public int birthEvidenceVersion;
    public long fatherPrimaryPartnerAtBirth;
    public long motherPrimaryPartnerAtBirth;
    public int fatherBirthOrder;
    public int motherBirthOrder;

    public const int UNKNOWN_BIRTH = int.MinValue;

    public KinNode()
    {
        id = -1L;
        father = -1L;
        mother = -1L;
        female = false;
        birth = UNKNOWN_BIRTH;
        generation = 0;
        name = string.Empty;
        alive = true;
        deathYear = UNKNOWN_BIRTH;
        parent1 = -1L;
        parent2 = -1L;
        partner = -1L;
        lastPartner = -1L;
        ritualChild = false;
        birthEvidenceVersion = 0;
        fatherPrimaryPartnerAtBirth = -1L;
        motherPrimaryPartnerAtBirth = -1L;
        fatherBirthOrder = 0;
        motherBirthOrder = 0;
    }
}

/// <summary>
/// 血亲边枚举。父、母、parent1、parent2 四个槽去重后写入 pBuffer（容量 ≥ SlotCount），返回个数。
/// 亲等计算、禁婚判定、世系展示必须共用这一处，避免「有的地方认 parent1、有的地方不认」。
/// 顺序固定为 father → mother → parent1 → parent2，调用方据此判父系（只有 father 槽算父系证据）。
/// </summary>
public static class KinEdges
{
    public const int SlotCount = 4;

    public static int ParentsOf(KinNode pNode, long[] pBuffer)
    {
        int count = Add(pNode.father, pBuffer, 0);
        count = Add(pNode.mother, pBuffer, count);
        count = Add(pNode.parent1, pBuffer, count);
        count = Add(pNode.parent2, pBuffer, count);
        return count;
    }

    private static int Add(long pId, long[] pBuffer, int pCount)
    {
        if (pId < 0L) return pCount;
        for (int i = 0; i < pCount; i++)
        {
            if (pBuffer[i] == pId) return pCount;
        }

        pBuffer[pCount] = pId;
        return pCount + 1;
    }
}

/// <summary>某个人往上第 N 代祖先，以及通往它的路径。</summary>
public struct AncestorStep
{
    public int distance;    // 0 = 本人
    public long via;        // 路径上离本人更近一层的人
    public bool viaFather;  // 最后一步走的是父（true）还是母（false）
    public bool allFather;  // 整条路径是否全程走父（父系），路上出现过母则为 false
}

/// <summary>亲疏档位。判"是不是断代"用它，不要用 direct 一个布尔硬套。</summary>
public enum KinDegree
{
    Unknown = 0,     // 谱系快照缺失
    Direct = 1,      // 子、女、孙、孙女
    Sibling = 2,     // 兄终弟及，同辈
    Collateral = 3,  // 侄、堂、从堂、族、伯叔祖
    Ancestor = 4,    // 继任者是前任的长辈（复辟、夺位）
    Unrelated = 5    // 无共同祖先：改朝、外族
}

/// <summary>两个人之间的亲等判定结果。方向是「继任者相对前任」。</summary>
public struct KinshipResult
{
    public bool known;          // 双方谱系是否齐全
    public bool related;        // 是否找到共同祖先
    public bool direct;         // 直系（子 / 孙）
    public KinDegree degree;
    public string term;         // 继任者是前任的什么：子、弟、堂兄、侄、无共同祖先…
    public string tier;         // 档位：直系 / 同辈 / 父辈 / 侄辈 / 族亲 / 远亲 / 无血缘 / 未知
    public int fromDistance;    // 前任到共同祖先的代数
    public int toDistance;      // 继任者到共同祖先的代数
    public long lcaId;
    public string lcaName;
    public string fromPath;     // 共祖 → 前任
    public string toPath;       // 共祖 → 继任者
    public string note;
}

/// <summary>
/// 谱系图的写时观察者。派生索引（KinIndex）用它把「图变了」变成就地增量更新，
/// 不必每次改动都重扫整棵树。
///
/// 单观察者：同一张图只挂一个派生索引，后挂的顶掉先挂的（缓存只有一份，不会分叉）。
/// 回调发生在 KinGraph 已经写入新值、版本号已经 +1 之后，观察者可以放心读图。
/// </summary>
public interface IKinGraphObserver
{
    /// <summary>某节点被写入。pIsNew 为 true 时 pBefore 是默认值，不要读。</summary>
    void OnNodeChanged(KinNode pBefore, KinNode pAfter, bool pIsNew);

    /// <summary>整张图被清空，派生数据全部作废。</summary>
    void OnCleared();
}

/// <summary>
/// 谱系图。只做「查祖先」这一件事，够算亲等即可。
/// </summary>
public sealed class KinGraph
{
    private readonly Dictionary<long, KinNode> _nodes = new Dictionary<long, KinNode>();
    private readonly List<long> _personIds = new List<long>();
    private int _revision;
    private IKinGraphObserver _observer;
    private readonly Action<long, bool> _onChanged;
    private readonly Action _onCleared;

    public KinGraph() { }

    internal KinGraph(Action<long, bool> pOnChanged, Action pOnCleared)
    {
        _onChanged = pOnChanged;
        _onCleared = pOnCleared;
    }

    public int Count { get { return _nodes.Count; } }
    internal long PersonIdAt(int pIndex) => _personIds[pIndex];

    /// <summary>
    /// 图内容版本号。任何真正改变内容的 Set / Clear 都会 +1。重复写入同一份节点不会推高版本。
    ///
    /// 现在它只承担两件事：给观察者（KinIndex）一个「我又变了」的序号，以及在观察者
    /// 脱钩/被替换时让冷启动能把缓存判死。不再意味着「必须整棵重建」——正常路径下
    /// KinIndex 收到 OnNodeChanged 就地更新，版本号只是它的对账凭据。
    ///
    /// 因此也不拆「结构版本 / 展示版本」（P0-4 评估后不做）：增量更新本身按槽位比较
    /// before/after，拆成两条版本线只会多一条语义分叉，省不下任何工作。
    /// </summary>
    public int Revision { get { return _revision; } }

    /// <summary>挂上唯一观察者；后挂的替换先挂的。</summary>
    public void AttachObserver(IKinGraphObserver pObserver)
    {
        _observer = pObserver;
    }

    /// <summary>只摘掉自己；已被别人替换时什么也不做。</summary>
    public void DetachObserver(IKinGraphObserver pObserver)
    {
        if (ReferenceEquals(_observer, pObserver)) _observer = null;
    }

    public void Set(KinNode pNode)
    {
        if (pNode.id < 0L) return;

        KinNode existing;
        bool existed = _nodes.TryGetValue(pNode.id, out existing);
        if (existed && SameNode(existing, pNode)) return;

        _nodes[pNode.id] = pNode;
        if (!existed) _personIds.Add(pNode.id);
        _revision++;

        _onChanged?.Invoke(pNode.id, !existed);
        if (_observer != null) _observer.OnNodeChanged(existing, pNode, !existed);
    }

    private static bool SameNode(KinNode pLeft, KinNode pRight)
    {
        return pLeft.id == pRight.id && pLeft.father == pRight.father &&
               pLeft.mother == pRight.mother && pLeft.female == pRight.female &&
               pLeft.birth == pRight.birth && pLeft.generation == pRight.generation &&
               pLeft.alive == pRight.alive && pLeft.deathYear == pRight.deathYear &&
               pLeft.parent1 == pRight.parent1 && pLeft.parent2 == pRight.parent2 &&
               pLeft.partner == pRight.partner && pLeft.lastPartner == pRight.lastPartner &&
               pLeft.ritualChild == pRight.ritualChild && pLeft.birthEvidenceVersion == pRight.birthEvidenceVersion &&
               pLeft.fatherPrimaryPartnerAtBirth == pRight.fatherPrimaryPartnerAtBirth &&
               pLeft.motherPrimaryPartnerAtBirth == pRight.motherPrimaryPartnerAtBirth &&
               pLeft.fatherBirthOrder == pRight.fatherBirthOrder &&
               pLeft.motherBirthOrder == pRight.motherBirthOrder &&
               string.Equals(pLeft.name, pRight.name, StringComparison.Ordinal);
    }

    public bool TryGet(long pId, out KinNode pNode)
    {
        return _nodes.TryGetValue(pId, out pNode);
    }

    public bool Contains(long pId)
    {
        return _nodes.ContainsKey(pId);
    }

    public void Clear()
    {
        if (_nodes.Count == 0) return;
        _nodes.Clear();
        _personIds.Clear();
        _revision++;

        _onCleared?.Invoke();
        if (_observer != null) _observer.OnCleared();
    }

    public IEnumerable<KinNode> All()
    {
        foreach (KeyValuePair<long, KinNode> pair in _nodes) yield return pair.Value;
    }

    public bool TryGetChildIds(long pParentId, out List<long> pChildren)
    {
        pChildren = new List<long>();
        if (pParentId < 0L) return false;
        foreach (KinNode node in _nodes.Values)
        {
            if (node.id == pParentId) continue;
            if (node.father == pParentId || node.mother == pParentId ||
                node.parent1 == pParentId || node.parent2 == pParentId) pChildren.Add(node.id);
        }

        return pChildren.Count > 0;
    }

    /// <summary>
    /// 从 pId 出发向上收集祖先，最多 pMaxDepth 代。pMaxDepth < 0 表示遍历图中全部可达祖先。
    /// 返回 id → 步数/路径；BFS 的已访问表同时保证循环/重复父槽不会导致无限遍历。
    /// 同一祖先有多条路径时保留最短的（BFS 首次发现即最短）。
    /// </summary>
    public Dictionary<long, AncestorStep> Ancestors(long pId, int pMaxDepth)
    {
        var result = new Dictionary<long, AncestorStep>();
        foreach (long id in WalkAncestors(pId, pMaxDepth, Read, result)) { }
        return result;
    }

    private KinNode? Read(long pId) => TryGet(pId, out KinNode node) ? node : (KinNode?)null;

    internal static IEnumerable<long> WalkAncestors(long pId, int pMaxDepth, Func<long, KinNode?> pRead,
        Dictionary<long, AncestorStep> pResult)
    {
        if (!pRead(pId).HasValue) yield break;
        Queue<long> queue = new Queue<long>();
        long[] parents = new long[KinEdges.SlotCount];
        pResult[pId] = new AncestorStep { distance = 0, via = pId, viaFather = false, allFather = false };
        queue.Enqueue(pId);

        while (queue.Count > 0)
        {
            long current = queue.Dequeue();
            AncestorStep step = pResult[current];
            yield return current;
            if (pMaxDepth >= 0 && step.distance >= pMaxDepth) continue;
            KinNode? snapshot = pRead(current);
            if (!snapshot.HasValue) continue;
            KinNode node = snapshot.Value;

            // 四个父母槽（父、母、parent1、parent2）一律算血亲边：
            // parent1/parent2 是「性别未知的父母槽」，原版只为未知性别的一方写这里；
            // 只认 father/mother 会让「母未知」的半同胞算不出血缘（宪法 8.7.3 双系同权）。
            // 走父槽才标 viaFather，parent1/parent2 一律不是父系证据。
            int parentCount = KinEdges.ParentsOf(node, parents);
            for (int i = 0; i < parentCount; i++)
            {
                bool viaFather = node.father >= 0L && parents[i] == node.father;
                TryEnqueue(pResult, queue, parents[i], current, step, viaFather);
            }
        }

    }

    private static void TryEnqueue(Dictionary<long, AncestorStep> pResult, Queue<long> pQueue,
                                   long pParentId, long pVia, AncestorStep pStep, bool pViaFather)
    {
        if (pParentId < 0L) return;
        if (pResult.ContainsKey(pParentId)) return;
        if (!pResult.ContainsKey(pVia)) return;

        pResult[pParentId] = new AncestorStep
        {
            distance = pStep.distance + 1,
            via = pVia,
            viaFather = pViaFather,
            // distance == 0 是本人，其后第一步决定这条链是不是父系
            allFather = pStep.distance == 0 ? pViaFather : (pStep.allFather && pViaFather)
        };

        pQueue.Enqueue(pParentId);
    }
}

/// <summary>
/// 亲等判定。把「谁传给了谁」翻译成「继任者是前任的谁」。
///
/// 做法是两边各建一张祖先表，取共同祖先里「两边代数之和最小」的那个，
/// 再由两边的代距决定称谓：
///   代距相同 → 同辈（兄 / 弟 / 堂兄 / 从堂兄 / 族兄）
///   继任者离共祖更近 → 长辈（伯父 / 叔父 / 伯祖）
///   继任者离共祖更远 → 晚辈（侄 / 侄孙）
///
/// 这条判断与继承规则本身无关，只描述「已经发生的事」，
/// 所以能反过来检验规则：一长串「堂兄继位」通常意味着嫡系断得比预期早。
/// </summary>
public static class KinshipRules
{
    // 继位关系必须完整查证双方在当前谱图中的可达祖先；-1 由 Ancestors 解释为不限深度。
    // 其他需要固定窗口的调用继续使用 DEFAULT_DEPTH，不改变其展示口径。
    public const int FULL_DEPTH = -1;
    public const int DEFAULT_DEPTH = 5;

    public static KinshipResult Describe(KinGraph pGraph, long pFromId, long pToId)
    {
        return Describe(pGraph, pFromId, pToId, FULL_DEPTH);
    }

    public static KinshipResult Describe(KinGraph pGraph, long pFromId, long pToId, int pDepth)
    {
        return Describe(pGraph, pFromId, pToId, null, null, pDepth);
    }

    internal static KinshipResult Describe(KinGraph pGraph, long pFromId, long pToId,
        Dictionary<long, AncestorStep> pFromSteps, Dictionary<long, AncestorStep> pToSteps,
        int pDepth = FULL_DEPTH)
    {
        KinshipResult result = new KinshipResult();
        result.term = "未知";
        result.tier = "未知";
        result.lcaId = -1L;
        result.lcaName = string.Empty;
        result.fromPath = string.Empty;
        result.toPath = string.Empty;
        result.note = string.Empty;

        if (pGraph == null) return result;
        if (pFromId < 0L)
        {
            result.note = "首任，无前任";
            return result;
        }

        KinNode from;
        KinNode to;
        if (!pGraph.TryGet(pFromId, out from))
        {
            result.note = "缺少前任的族谱快照";
            return result;
        }

        if (!pGraph.TryGet(pToId, out to))
        {
            result.note = "缺少继任者的族谱快照";
            return result;
        }

        result.known = true;

        if (pFromId == pToId)
        {
            result.related = true;
            result.term = "本人";
            result.tier = "同人";
            result.degree = KinDegree.Sibling;
            result.note = "重复设置同一人为国王";
            return result;
        }

        Dictionary<long, AncestorStep> from_steps = pFromSteps ?? pGraph.Ancestors(pFromId, pDepth);
        Dictionary<long, AncestorStep> to_steps = pToSteps ?? pGraph.Ancestors(pToId, pDepth);

        long lca = -1L;
        int from_distance = 0;
        int to_distance = 0;
        bool paternal = false;
        bool found = false;

        int best_sum = int.MaxValue;
        int best_far = int.MaxValue;

        foreach (KeyValuePair<long, AncestorStep> pair in from_steps)
        {
            AncestorStep to_step;
            if (!to_steps.TryGetValue(pair.Key, out to_step)) continue;

            AncestorStep from_step = pair.Value;
            int a = to_step.distance;       // 继任者到共祖
            int b = from_step.distance;     // 前任到共祖
            int sum = a + b;
            int far = Math.Max(a, b);
            bool both_paternal = from_step.allFather && to_step.allFather;

            bool better;
            if (!found) better = true;
            else if (sum != best_sum) better = sum < best_sum;
            else if (both_paternal != paternal) better = both_paternal;
            else if (far != best_far) better = far < best_far;
            else better = pair.Key < lca;

            if (!better) continue;

            found = true;
            lca = pair.Key;
            from_distance = b;
            to_distance = a;
            paternal = both_paternal;
            best_sum = sum;
            best_far = far;
        }

        if (!found)
        {
            result.related = false;
            result.term = "无共同祖先";
            result.tier = "无血缘";
            result.degree = KinDegree.Unrelated;
            result.note = "两边祖先表无交集（外族、城主继位或谱系断档）";
            return result;
        }

        result.related = true;
        result.lcaId = lca;
        result.fromDistance = from_distance;
        result.toDistance = to_distance;

        KinNode lca_node;
        if (pGraph.TryGet(lca, out lca_node)) result.lcaName = lca_node.name ?? string.Empty;

        result.fromPath = BuildPath(pGraph, pFromId, from_steps, lca);
        result.toPath = BuildPath(pGraph, pToId, to_steps, lca);

        // 距离 0 表示「自己就是共祖」，此时 allFather 没有意义，不能当成母系
        bool from_paternal = from_distance == 0 || from_steps[lca].allFather;
        bool to_paternal = to_distance == 0 || to_steps[lca].allFather;

        result.term = BuildTerm(from, to, from_distance, to_distance, from_paternal, to_paternal);
        result.tier = BuildTier(from_distance, to_distance, from_paternal, to_paternal);
        result.degree = BuildDegree(from_distance, to_distance);
        result.direct = result.degree == KinDegree.Direct;
        result.note = BuildNote(from_distance, to_distance, result.lcaName, from_paternal, to_paternal);

        return result;
    }

    /// <summary>
    /// 亲疏档。兄终弟及是合法继承，不算断代；只有侄、堂、族这类旁支才算。
    /// </summary>
    private static KinDegree BuildDegree(int pFromDistance, int pToDistance)
    {
        if (pFromDistance == 0)
        {
            // 前任就是共祖：继任者是后代
            return pToDistance <= 2 ? KinDegree.Direct : KinDegree.Collateral;
        }

        if (pToDistance == 0) return KinDegree.Ancestor;

        if (pFromDistance == 1 && pToDistance == 1) return KinDegree.Sibling;

        return KinDegree.Collateral;
    }

    /// <summary>直系：继任者是前任的儿子、女儿、孙、孙女；再远就算旁支了。</summary>
    private static string BuildPath(KinGraph pGraph, long pSelfId, Dictionary<long, AncestorStep> pSteps, long pTargetId)
    {
        if (!pSteps.ContainsKey(pTargetId)) return string.Empty;

        // 共祖就是本人（父子、祖孙），路径没有信息量，留空
        if (pTargetId == pSelfId) return string.Empty;

        List<long> chain = new List<long>();
        long current = pTargetId;
        chain.Add(current);

        HashSet<long> visited = new HashSet<long>();
        while (current != pSelfId && visited.Add(current))
        {
            AncestorStep step;
            if (!pSteps.TryGetValue(current, out step)) break;
            if (step.via == current) break;
            current = step.via;
            chain.Add(current);
        }

        // chain 已经是「共祖 → 本人」的方向（via 存的是朝下的孩子），不要再反转；
        // 反转后会变成「本人 → 共祖」，UI 里读起来就是倒着的（用户反馈「继任一线看不懂」）。
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < chain.Count; i++)
        {
            if (i > 0) builder.Append(" → ");
            builder.Append(NameOf(pGraph, chain[i]));
        }

        return builder.ToString();
    }

    private static string NameOf(KinGraph pGraph, long pId)
    {
        KinNode node;
        if (pGraph.TryGet(pId, out node) && !string.IsNullOrEmpty(node.name)) return node.name;
        return "#" + pId;
    }

    private static string BuildTerm(KinNode pFrom, KinNode pTo, int pFromDistance, int pToDistance,
                                    bool pFromPaternal, bool pToPaternal)
    {
        // 前任就是共祖：继任者是前任的后代。
        // 这条链只带「是否同宗」的父系标记（pFromPaternal/pToPaternal），没有经子/经女的路径证据，
        // 所以不称外——宁可按本宗孙辈记，也不凭猜测加「外」。
        if (pFromDistance == 0 && pToDistance > 0) return DescendantTerm(pToDistance, pTo.female, false);

        // 继任者就是共祖：继任者是前任的祖先（隔代复辟、上一辈夺位）
        if (pToDistance == 0 && pFromDistance > 0) return AncestorTerm(pFromDistance, pTo.female);

        int delta = pFromDistance - pToDistance;   // >0 表示继任者辈分更高
        bool paternal = pFromPaternal && pToPaternal;

        if (pFromDistance == 1 && pToDistance == 1) return SiblingTerm(pFrom, pTo);

        if (delta == 1 && pToDistance == 1) return ParentSiblingTerm(pFrom, pTo, paternal);
        if (delta == -1 && pFromDistance == 1) return NiblingTerm(pTo.female);

        if (delta == 0) return CousinTerm(pFromDistance, paternal, pTo.female, IsElder(pFrom, pTo));

        if (delta > 0) return ElderGenerationTerm(delta, pToDistance, paternal, pTo.female);

        return YoungerGenerationTerm(-delta, pFromDistance, paternal, pTo.female);
    }

    private static string SiblingTerm(KinNode pFrom, KinNode pTo)
    {
        bool? elder = IsElder(pFrom, pTo);
        if (!elder.HasValue) return pTo.female ? "姐妹" : "兄弟";

        if (pTo.female) return elder.Value ? "姐" : "妹";
        return elder.Value ? "兄" : "弟";
    }

    private static string ParentSiblingTerm(KinNode pFrom, KinNode pTo, bool pPaternal)
    {
        bool? elder = IsElder(pFrom, pTo);
        bool male = !pTo.female;

        if (pPaternal)
        {
            if (!male) return "姑母";
            if (!elder.HasValue) return "叔伯父";
            return elder.Value ? "伯父" : "叔父";
        }

        return male ? "舅父" : "姨母";
    }

    private static string NiblingTerm(bool pFemale)
    {
        return pFemale ? "侄女" : "侄";
    }

    internal static string CousinTerm(int pDistance, bool pPaternal, bool pFemale, bool? pElder)
    {
        // 五服之外不再排长幼，只说「族亲」
        if (pDistance >= 5) return "五服外族亲";

        string prefix = CousinPrefix(pDistance, pPaternal);
        if (!pElder.HasValue) return prefix + (pFemale ? "姐妹" : "兄弟");

        if (pFemale) return prefix + (pElder.Value ? "姐" : "妹");
        return prefix + (pElder.Value ? "兄" : "弟");
    }

    private static string CousinPrefix(int pDistance, bool pPaternal)
    {
        switch (pDistance)
        {
            case 2: return pPaternal ? "堂" : "表";
            case 3: return pPaternal ? "从堂" : "再从表";
            case 4: return pPaternal ? "族" : "族表";
            default: return "五服外";
        }
    }

    private static string ElderGenerationTerm(int pUp, int pToDistance, bool pPaternal, bool pFemale)
    {
        string prefix = CousinPrefix(Math.Max(2, pToDistance), pPaternal);

        if (pUp == 1)
        {
            if (pToDistance == 1) return pPaternal ? (pFemale ? "姑母" : "叔伯父") : (pFemale ? "姨母" : "舅父");
            return prefix + (pFemale ? "姑" : "伯叔");
        }

        if (pUp == 2)
        {
            if (pToDistance == 1) return pFemale ? "姑祖母" : "伯叔祖";
            return prefix + (pFemale ? "姑祖母" : "伯叔祖");
        }

        return prefix + (pUp + 1) + "世祖辈";
    }

    private static string YoungerGenerationTerm(int pDown, int pFromDistance, bool pPaternal, bool pFemale)
    {
        string prefix = CousinPrefix(Math.Max(2, pFromDistance), pPaternal);

        if (pDown == 1)
        {
            if (pFromDistance <= 1) return NiblingTerm(pFemale);
            return prefix + (pFemale ? "侄女" : "侄");
        }

        if (pDown == 2)
        {
            if (pFromDistance <= 1) return pFemale ? "侄孙女" : "侄孙";
            return prefix + (pFemale ? "侄孙女" : "侄孙");
        }

        return prefix + (pDown + 1) + "世孙辈";
    }

    /// <summary>第 N 代直系祖先的称谓（父/母、祖父/祖母……）。谱系图卡片与导出共用，别再各处抄一张表。</summary>
    public static string AncestorName(int pDistance, bool pFemale)
    {
        return AncestorTerm(pDistance, pFemale);
    }

    /// <summary>
    /// 第 N 代直系后代的称谓（子/女、孙/孙女……）。<paramref name="pMaternal"/> 为真表示
    /// 这一支是经女儿传下来的（女之子 = 外孙，女之孙 = 外曾孙），其余称谓不变。
    /// </summary>
    public static string DescendantName(int pDistance, bool pFemale, bool pMaternal = false)
    {
        return DescendantTerm(pDistance, pFemale, pMaternal);
    }

    /// <summary>嫡庶证据：0=证据不足/1=嫡/2=庶。世系、继承、UI 称谓共用这一处口径。</summary>
    public const int ConsortUnknown = 0;
    public const int ConsortPrimary = 1;
    public const int ConsortSecondary = 2;

    /// <summary>
    /// 嫡妻/嫡夫的确立（宪法 4.3.1）：已经开始生育的伴侣占住这个位置，此后换偶也不改。
    /// 未生育的伴侣从不占位——无子的正妻视同不存在，由第一个为她/他生育的人顶上；
    /// 因此「首位伴侣无子、继娶有子」时，继娶所生仍是嫡出，不是全族皆庶。
    /// 返回占位者 id；本次也定不下来（没有另一方）时返回 -1，嫡庶按证据不足处理，不猜。
    /// </summary>
    public static long ResolveConsort(long pCurrentConsort, long pOtherParent)
    {
        if (pCurrentConsort > 0L) return pCurrentConsort;
        return pOtherParent > 0L ? pOtherParent : -1L;
    }

    /// <summary>
    /// 这个孩子出生时，父/母 pParentId 的主伴侣是不是另一位亲长：是=嫡，不是=庶。
    /// 只认出生事件冻结下来的证据（birthEvidenceVersion &gt; 0）；旧档没记就算证据不足，
    /// 不拿当前伴侣反推（否则后娶的伴侣、改嫁所生都会被算成嫡）。pParentId 既不是父也不是母时按母侧取，
    /// 与世系秩（GenealogyPathFacts）原先的内联口径逐字一致。
    /// </summary>
    public static int ConsortClass(KinNode pChild, long pParentId)
    {
        if (pChild.birthEvidenceVersion <= 0) return ConsortUnknown;
        bool fatherSide = pChild.father == pParentId;
        long other = fatherSide ? pChild.mother : pChild.father;
        long primary = fatherSide
            ? pChild.fatherPrimaryPartnerAtBirth
            : pChild.motherPrimaryPartnerAtBirth;
        if (primary <= 0L || other <= 0L) return ConsortUnknown;
        return primary == other ? ConsortPrimary : ConsortSecondary;
    }

    /// <summary>
    /// 嫡庶的字面（「嫡」/「庶」/空）。家谱子女、世系卡片、亲称呼三处都转调这里，
    /// 不允许各自再判一遍 ConsortClass：词表分叉时同一人会在不同窗口被写成不同的嫡庶。
    /// 证据不足返回空串，由调用方按「不写」处理，不猜。
    /// </summary>
    public static string ConsortLabel(int pConsortClass)
    {
        if (pConsortClass == ConsortPrimary) return "嫡";
        if (pConsortClass == ConsortSecondary) return "庶";
        return string.Empty;
    }

    private static string DescendantTerm(int pDistance, bool pFemale, bool pMaternal)
    {
        if (pDistance <= 1) return pFemale ? "女" : "子";

        // 孙辈以下经女儿传下来的写「外」（外孙、外曾孙、外玄孙……）：宗法里外孙不入本宗，
        // 称谓必须与孙区分开，否则「嫡五孙」会被读成本宗的第五个孙子。
        if (pMaternal) return "外" + DescendantBaseTerm(pDistance, pFemale);
        return DescendantBaseTerm(pDistance, pFemale);
    }

    private static string DescendantBaseTerm(int pDistance, bool pFemale)
    {
        switch (pDistance)
        {
            case 1: return pFemale ? "女" : "子";
            case 2: return pFemale ? "孙女" : "孙";
            case 3: return pFemale ? "曾孙女" : "曾孙";
            case 4: return pFemale ? "玄孙女" : "玄孙";
            case 5: return pFemale ? "来孙女" : "来孙";
            case 6: return pFemale ? "晜孙女" : "晜孙";
            case 7: return pFemale ? "仍孙女" : "仍孙";
            case 8: return pFemale ? "云孙女" : "云孙";
            default: return pDistance + "世孙" + (pFemale ? "女" : string.Empty);
        }
    }

    private static string AncestorTerm(int pDistance, bool pFemale)
    {
        switch (pDistance)
        {
            case 1: return pFemale ? "母" : "父";
            case 2: return pFemale ? "祖母" : "祖父";
            case 3: return pFemale ? "曾祖母" : "曾祖";
            case 4: return pFemale ? "高祖母" : "高祖";
            case 5: return pFemale ? "天祖母" : "天祖";
            case 6: return pFemale ? "烈祖母" : "烈祖";
            case 7: return pFemale ? "太祖母" : "太祖";
            case 8: return pFemale ? "远祖母" : "远祖";
            case 9: return pFemale ? "鼻祖母" : "鼻祖";
            default: return pDistance + "世祖";
        }
    }

    private static string BuildTier(int pFromDistance, int pToDistance,
                                    bool pFromPaternal, bool pToPaternal)
    {
        if (pFromDistance == 0) return pToDistance <= 2 ? "直系" : "直系远支";
        if (pToDistance == 0) return "长辈";

        int delta = pFromDistance - pToDistance;
        if (delta == 0)
        {
            if (pFromDistance == 1) return "同辈";

            // 档位必须和称谓一致：两边都走父系才是「堂」，任一边经母系就是「表」。
            bool paternal = pFromPaternal && pToPaternal;
            if (pFromDistance == 2) return paternal ? "族亲·堂" : "族亲·表";
            if (pFromDistance == 3) return paternal ? "族亲·从堂" : "族亲·再从表";
            if (pFromDistance == 4) return paternal ? "族亲·族" : "族亲·族表";
            return "远亲";
        }

        if (delta > 0) return "长辈";
        if (delta == -1) return "侄辈";
        return "晚辈";
    }

    private static string BuildNote(int pFromDistance, int pToDistance, string pLcaName,
                                    bool pFromPaternal, bool pToPaternal)
    {
        // 直系（前任本人就是共祖）写「共祖：前任本人」没有任何信息量；
        // 关系词（长子/孙/侄…）已经说明了这一层，注文留空。
        // 继任者是前任长辈时同理，注文也不写。
        if (pFromDistance == 0 || pToDistance == 0) return string.Empty;

        StringBuilder builder = new StringBuilder();
        builder.Append("共祖：");
        builder.Append(string.IsNullOrEmpty(pLcaName) ? "（未知名）" : pLcaName);
        builder.Append("（前任 ").Append(DistanceText(pFromDistance))
               .Append("，继任者 ").Append(DistanceText(pToDistance)).Append("）");

        if (!pFromPaternal && !pToPaternal) builder.Append("；母系");
        else if (!pFromPaternal || !pToPaternal) builder.Append("；一侧母系");

        return builder.ToString();
    }

    /// <summary>「0 代前」这种说法没人看得懂，共祖就是本人时直接写本人。</summary>
    private static string DistanceText(int pDistance)
    {
        if (pDistance <= 0) return "本人";
        return pDistance + " 代前";
    }

    /// <summary>继任者是否比前任年长。出生年未知时返回 null，调用方退回中性称谓。</summary>
    private static bool? IsElder(KinNode pFrom, KinNode pTo)
    {
        if (pFrom.birth == KinNode.UNKNOWN_BIRTH || pTo.birth == KinNode.UNKNOWN_BIRTH) return null;
        if (pFrom.birth == pTo.birth) return false;
        return pTo.birth < pFrom.birth;
    }
}
