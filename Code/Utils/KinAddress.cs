using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>
/// 「这个人相对焦点叫什么」的唯一出口。世系图卡片、家谱窗卡片都从这里取，
/// 不再各自查表拼词：同一个人相对同一个焦点只能有一种说法。
///
/// 口径（D44 / D87）：
///   本人   本世；
///   上代   KinshipRules.AncestorName（父/母、祖父/祖母……，按代数与性别）；
///   下代   嫡庶 + 同性别序次 + KinshipRules.DescendantName（嫡长子、庶次女、庶三孙女）；
///          经女儿传下来的加「外」（外孙、外曾孙……），且整枝排在诸孙之后；
///          序次是**房序**：先分「经由儿子」与「经由女儿」（孙在外孙之前），
///          再比其父在上代同性别的排行（长房整枝排在次房之前），同房再比年齿（未知按 ID）；
///          不跨房按年龄混排——长子之孙才是长孙。
///          不随当前视野/折叠变化；五代以上不再排（「长来孙」已不像汉语）；
///          嫡庶看**整条链**：自焦点往下逐层都要嫡出才算「嫡」（嫡长孙 = 嫡长子的嫡子），
///          链上有一层庶出就是「庶」，有未知且无庶出则不写嫡庶（证据不足不猜）；
///          经女之枝（外孙、外曾孙）一律不标嫡庶——「嫡」只沿本宗男性世系，礼书无「嫡外孙」；
///   同代   SiblingSet 的兄/弟/姊/妹，异母/异父加庶，序次把本人也计入（二弟而不是长弟）；
///   其余   LineageTerms.Collateral（旁支，D44 代价③）。
///
/// 纯逻辑：只吃 KinGraph 与两个 ID，不引用游戏类型，Tools/sim 直链。
/// </summary>
public static class KinAddress
{
    /// <summary>上溯/下探上限：与世系图原先写死的 32 代一致。</summary>
    public const int MaxDepth = 32;

    /// <summary>同代序次只排到这一代：再往下人太多，称谓也太长。</summary>
    public const int RankDepth = 5;

    /// <summary>目标相对焦点叫什么；目标/焦点不在谱里返回空串，界面自己决定留白。</summary>
    public static string Of(KinGraph pGraph, long pTargetId, long pFocusId)
    {
        return Index(pGraph, pFocusId).Term(pTargetId);
    }

    /// <summary>
    /// 一次焦点变化建一遍索引（祖先距离、后代分代与同性别序次、同胞称谓）。
    /// 界面每帧只查表，不为每张卡重扫全谱。
    /// </summary>
    public static KinAddressIndex Index(KinGraph pGraph, long pFocusId)
    {
        return new KinAddressIndex(pGraph, pFocusId);
    }

    /// <summary>
    /// 排行/排版共用的出生次序：出生年早的在前，未知年的垫底，同龄或都未知用 ID 破平。
    /// 世系图、家谱窗、称谓索引都调这一处，别再各写一份比较器。
    /// </summary>
    public static int CompareBirth(KinGraph pGraph, long pLeftId, long pRightId)
    {
        if (pLeftId == pRightId) return 0;
        KinNode left = default(KinNode);
        KinNode right = default(KinNode);
        bool hasLeft = pGraph != null && pGraph.TryGet(pLeftId, out left) && left.birth != KinNode.UNKNOWN_BIRTH;
        bool hasRight = pGraph != null && pGraph.TryGet(pRightId, out right) && right.birth != KinNode.UNKNOWN_BIRTH;
        if (hasLeft && hasRight)
        {
            int order = left.birth.CompareTo(right.birth);
            if (order != 0) return order;
        }
        else if (hasLeft) return -1;
        else if (hasRight) return 1;
        return pLeftId.CompareTo(pRightId);
    }
}

/// <summary>
/// 某一焦点下的称谓索引。<see cref="KinAddress.Index"/> 建一次，<see cref="Term"/> 反复查。
/// 数据全部来自构造时的谱系快照；谱系变了要重建（世系图在换焦点/换族时重建）。
/// </summary>
public sealed class KinAddressIndex
{
    private struct DescendantStep
    {
        public int distance;
        public long parentId;

        /// <summary>整链嫡庶：0 证据不足 / 1 自焦点起逐层嫡出 / 2 链上有庶出。</summary>
        public int consort;

        /// <summary>是否经女儿传下来（外孙一支）：称谓带「外」，排序恒在诸孙之后。</summary>
        public bool maternal;

        /// <summary>房序键：路径上每一层的「父之性别 + 父在同性别里的排行」，定长编码后可直接比字符串。</summary>
        public string roomKey;
    }

    private readonly KinGraph _graph;
    private readonly long _focusId;
    private readonly Dictionary<long, AncestorStep> _ancestors;
    private readonly Dictionary<long, DescendantStep> _descendants;
    private readonly Dictionary<long, int> _orders;
    private readonly Dictionary<long, string> _siblings;
    private readonly Dictionary<long, List<long>> _children;

    public KinAddressIndex(KinGraph pGraph, long pFocusId)
    {
        _graph = pGraph;
        _focusId = pFocusId;
        _ancestors = new Dictionary<long, AncestorStep>();
        _descendants = new Dictionary<long, DescendantStep>();
        _orders = new Dictionary<long, int>();
        _siblings = new Dictionary<long, string>();
        _children = new Dictionary<long, List<long>>();

        if (pGraph == null || pFocusId < 0L) return;
        KinNode focus;
        if (!pGraph.TryGet(pFocusId, out focus)) return;

        BuildChildIndex();
        _ancestors = pGraph.Ancestors(pFocusId, KinAddress.MaxDepth);
        CollectDescendants();
        CollectSiblings(focus);
    }

    /// <summary>
    /// 单遍建「父/母 → 子女」索引。旧实现每个节点调 TryGetChildIds，后者每次新建 List
    /// 并全表扫描 _nodes，深树退化成 O(N×K)；这里一次扫完，CollectDescendants 只查表。
    /// 列表顺序与 TryGetChildIds 的扫描顺序一致（按 _nodes 顺序），不改变嫡庶路径判定。
    /// </summary>
    private void BuildChildIndex()
    {
        if (_graph == null) return;
        foreach (KinNode node in _graph.All())
        {
            AddChild(node.father, node.id);
            AddChild(node.mother, node.id);
            AddChild(node.parent1, node.id);
            AddChild(node.parent2, node.id);
        }
    }

    private void AddChild(long pParentId, long pChildId)
    {
        if (pParentId < 0L || pParentId == pChildId) return;

        List<long> children;
        if (!_children.TryGetValue(pParentId, out children))
        {
            children = new List<long>();
            _children[pParentId] = children;
        }
        if (!children.Contains(pChildId)) children.Add(pChildId);
    }

    public long FocusId { get { return _focusId; } }

    /// <summary>焦点是否在谱里（不在时所有称谓都为空串，界面退回世代标签）。</summary>
    public bool Ready { get { return _ancestors.Count > 0; } }

    /// <summary>相对焦点的称谓；不是亲属、或目标/焦点缺失时返回空串。</summary>
    public string Term(long pTargetId)
    {
        // 焦点不在谱里时，任何目标都算不出「相对谁」——宁可空串，也不把谱外的人一律说成旁支。
        if (_graph == null || _focusId < 0L || !Ready) return string.Empty;
        KinNode target;
        if (!_graph.TryGet(pTargetId, out target)) return string.Empty;
        if (pTargetId == _focusId) return LineageTerms.Self;

        AncestorStep step;
        if (_ancestors.TryGetValue(pTargetId, out step) && step.distance > 0)
            return KinshipRules.AncestorName(step.distance, target.female);

        DescendantStep descendant;
        if (_descendants.TryGetValue(pTargetId, out descendant))
            return DescendantTerm(descendant, target);

        string sibling;
        if (_siblings.TryGetValue(pTargetId, out sibling)) return sibling;

        return LineageTerms.Collateral;
    }

    /// <summary>同胞称谓（兄/弟/姊/妹、庶出加庶、带同性别序次）；不是同胞返回空串。</summary>
    public string Sibling(long pTargetId)
    {
        string term;
        return _siblings.TryGetValue(pTargetId, out term) ? term : string.Empty;
    }

    private string DescendantTerm(DescendantStep pStep, KinNode pTarget)
    {
        string baseTerm = KinshipRules.DescendantName(pStep.distance, pTarget.female, pStep.maternal);
        if (pStep.distance > KinAddress.RankDepth) return baseTerm;

        int order;
        string ordinal = _orders.TryGetValue(pTarget.id, out order) ? KinTermText.Ordinal(order) : string.Empty;
        // 外亲不数嫡庶：外孙、外曾孙只按房序与年齿排，不挂「嫡/庶」（宪法 3.5.4）。
        string consort = pStep.maternal ? string.Empty : ConsortPrefix(pStep.consort);
        return consort + ordinal + baseTerm;
    }

    private static string ConsortPrefix(int pConsortClass)
    {
        if (pConsortClass == KinshipRules.ConsortPrimary) return "嫡";
        if (pConsortClass == KinshipRules.ConsortSecondary) return "庶";
        return string.Empty;
    }

    /// <summary>从焦点往下逐层收集后代，记下每一步的父/母（嫡庶要相对它算）。</summary>
    private void CollectDescendants()
    {
        HashSet<long> seen = new HashSet<long> { _focusId };
        List<long> row = new List<long> { _focusId };
        for (int distance = 1; distance <= KinAddress.MaxDepth && row.Count > 0; distance++)
        {
            List<long> next = new List<long>();
            foreach (long parentId in row)
            {
                List<long> children;
                if (!_children.TryGetValue(parentId, out children)) continue;
                foreach (long childId in children)
                {
                    if (!seen.Add(childId)) continue;
                    _descendants[childId] = new DescendantStep
                    {
                        distance = distance,
                        parentId = parentId,
                        consort = ChainConsort(childId, parentId),
                        maternal = IsMaternal(distance, parentId),
                        roomKey = BuildRoomKey(parentId)
                    };
                    next.Add(childId);
                }
            }

            RankRow(next, distance);
            row = next;
        }
    }

    /// <summary>
    /// 同一代里按性别各自从 1 编序次：房序在前的先排，同房再比年齿。
    /// 所以「长孙」永远是长子那一房的第一个孙子，不是这一代里最早出生的那个。
    /// </summary>
    private void RankRow(List<long> pRow, int pDistance)
    {
        if (pDistance > KinAddress.RankDepth || pRow.Count == 0) return;
        List<long> male = new List<long>();
        List<long> female = new List<long>();
        foreach (long id in pRow)
        {
            KinNode node;
            if (!_graph.TryGet(id, out node)) continue;
            if (node.female) female.Add(id);
            else male.Add(id);
        }

        AssignOrder(male);
        AssignOrder(female);
    }

    private void AssignOrder(List<long> pIds)
    {
        if (pIds.Count == 0) return;
        pIds.Sort(CompareRank);
        for (int i = 0; i < pIds.Count; i++) _orders[pIds[i]] = i + 1;
    }

    /// <summary>
    /// 排行比较：先比房序键（长房整枝在同代里都排在次房之前，孙先于外孙），
    /// 同房再比年齿。房序键是定长字符串，逐层拼出来，比较器天然满足全序。
    /// </summary>
    private int CompareRank(long pLeftId, long pRightId)
    {
        int byRoom = string.CompareOrdinal(RoomKeyOf(pLeftId), RoomKeyOf(pRightId));
        if (byRoom != 0) return byRoom;
        return KinAddress.CompareBirth(_graph, pLeftId, pRightId);
    }

    private string RoomKeyOf(long pId)
    {
        DescendantStep step;
        return _descendants.TryGetValue(pId, out step) ? step.roomKey : string.Empty;
    }

    /// <summary>
    /// 把「父之性别 + 父的排行」接到父的房序键后面；排行四位定长，字符串序即数值序。
    /// 四位而不是两位：软水位 144 的大族、长命国王的曾孙辈同性别可能过百，两位会变三位，
    /// 「100」按字符串排在「02」之前，整代排行错乱（审查 S8）。
    /// </summary>
    private string BuildRoomKey(long pParentId)
    {
        DescendantStep parentStep;
        string parentRoom = _descendants.TryGetValue(pParentId, out parentStep)
            ? parentStep.roomKey
            : string.Empty;
        int parentRank;
        int rank = _orders.TryGetValue(pParentId, out parentRank) ? parentRank : 0;
        return parentRoom + ParentSexOrder(pParentId).ToString() + rank.ToString("D4");
    }

    /// <summary>
    /// 这一支是否经女儿传下来：第一层（distance=2）看直接子女是不是女儿，
    /// 更深层随父步继承。只有第一层决定「孙 / 外孙」，再往下整枝都算外家。
    /// </summary>
    private bool IsMaternal(int pDistance, long pParentId)
    {
        if (pDistance <= 1) return false;
        if (pDistance == 2)
        {
            KinNode parent;
            return _graph.TryGet(pParentId, out parent) && parent.female;
        }

        DescendantStep parentStep;
        return _descendants.TryGetValue(pParentId, out parentStep) && parentStep.maternal;
    }

    /// <summary>父的性别序：男 0、女 1；谱里查不到按 0，保证比较器始终有确定的先后。</summary>
    private int ParentSexOrder(long pParentId)
    {
        KinNode parent;
        return _graph.TryGet(pParentId, out parent) && parent.female ? 1 : 0;
    }

    /// <summary>
    /// 整链嫡庶：自己对其父/母嫡出，且父/母在链上也是嫡出，这一代才算「嫡」。
    /// 焦点本人是参照点、不参与判定，视作嫡出起算。
    /// </summary>
    private int ChainConsort(long pChildId, long pParentId)
    {
        KinNode child;
        if (!_graph.TryGet(pChildId, out child)) return KinshipRules.ConsortUnknown;

        int own = KinshipRules.ConsortClass(child, pParentId);
        DescendantStep parentStep;
        int parentChain = _descendants.TryGetValue(pParentId, out parentStep)
            ? parentStep.consort
            : KinshipRules.ConsortPrimary;

        if (own == KinshipRules.ConsortSecondary || parentChain == KinshipRules.ConsortSecondary)
            return KinshipRules.ConsortSecondary;
        if (own == KinshipRules.ConsortPrimary && parentChain == KinshipRules.ConsortPrimary)
            return KinshipRules.ConsortPrimary;
        return KinshipRules.ConsortUnknown;
    }

    /// <summary>同胞称谓表：序次把本人也计入，同性别各数一套（与 SiblingSet/KinRelations 口径一致）。</summary>
    private void CollectSiblings(KinNode pFocus)
    {
        List<SiblingEntry> siblings = SiblingSet.Of(_graph, _focusId);
        if (siblings.Count == 0) return;

        List<long> ranking = new List<long>();
        foreach (SiblingEntry entry in siblings) ranking.Add(entry.id);
        ranking.Add(pFocus.id);
        ranking.Sort(delegate (long left, long right) { return KinAddress.CompareBirth(_graph, left, right); });

        foreach (SiblingEntry entry in siblings)
        {
            int order = 0;
            foreach (long id in ranking)
            {
                KinNode other;
                if (!_graph.TryGet(id, out other) || other.female != entry.female) continue;
                order++;
                if (id == entry.id) break;
            }

            _siblings[entry.id] = SiblingSet.Term(entry, order);
        }
    }
}
