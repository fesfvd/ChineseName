using System;
using System.Collections.Generic;

namespace Chinese_Name.ui;

/// <summary>
/// 放射布局的二维点。刻意不用 UnityEngine.Vector2：这一层是纯逻辑，
/// 可以脱离游戏程序集单独推演（与 LineageRuleCore / KinshipCore 同一种做法）。
/// </summary>
internal struct ClanTreePoint
{
    internal float X;
    internal float Y;

    internal ClanTreePoint(float pX, float pY)
    {
        X = pX;
        Y = pY;
    }
}

/// <summary>放射布局里的一条连线。pUpward 为 true 表示「子宗指向父宗」的反向边，
/// 绘制时用不同颜色，让「向上溯源」和「向下开枝」一眼分得开。</summary>
internal sealed class ClanTreeRadialEdge
{
    internal long ParentId;
    internal long ChildId;
    internal bool Upward;
}

/// <summary>
/// 「大宗小宗」思维导图的纯放射布局器：不引用任何游戏类型，输入只是一张
/// parent_clan_id 邻接表，输出每个氏族的相对坐标、布局树上的边与整体包围盒。
///
/// 布局模型：
///   · 本宗固定在原点，卡片由窗口放大绘制；
///   · 祖辈沿正上方排成一条直线（父宗、祖父宗……），一眼看出「往上是谁」；
///   · 本宗的后代从下方扇形发散，每支子树按规模分到一段角度，互不穿插；
///   · 父辈的其它子女（本宗的兄弟支）挂在父宗两侧，再往外是各自的子孙；
///   · 每层半径按该层的角度间隙自动撑开，卡片不会在同一环上互相压住。
///
/// 失宗（父宗已不在活族表内）、父子成环、本宗不在表内都必须安全：
/// 宁可退化成兜底环，也不能死循环或抛异常。
/// </summary>
internal sealed class ClanTreeRadialLayout
{
    /// <summary>相邻两层的基准半径差。</summary>
    internal const float RingGap = 190f;

    /// <summary>第一层至少离中心这么远：中心卡片比普通卡片大一圈。</summary>
    internal const float FirstRing = 215f;

    /// <summary>松弛求解的固定迭代数与各项强度；全部为常量，保证同一份数据每次布局一致。</summary>
    internal const int RelaxIterations = 240;

    /// <summary>弹簧每步把卡片拉向本环目标半径的比例。</summary>
    internal const float RelaxSpring = 0.055f;

    /// <summary>角向回拉强度：只防止卡片跑出本支扇区，不强行拉回等角距。</summary>
    internal const float RelaxAnchor = 0.0045f;

    /// <summary>初始半径的确定性抖动幅度（0–6%），让同一个环的两支不会从同一条线上起步。</summary>
    internal const float RelaxSeedJitter = 0.06f;

    /// <summary>两张卡片之间预留的空隙。</summary>
    internal const float CardGap = 14f;

    /// <summary>收尾的纯分离迭代次数：弹簧停下后只解重叠，保证最终没有两张卡片压在一起。</summary>
    internal const int RelaxPolish = 160;

    /// <summary>后代扇面的总角度（度）。</summary>
    internal const float DownSpan = 160f;

    /// <summary>祖先两侧的兄弟支合计占用的角度（度）。</summary>
    internal const float SideSpan = 160f;

    /// <summary>兄弟支与正上方轴线之间留的最小角度，避免压住父宗卡片。</summary>
    internal const float SideInner = 8f;

    /// <summary>屏幕坐标（y 向下）里的正上方；祖辈都排在这条轴上。</summary>
    internal const float UpAngle = 270f;

    /// <summary>后代扇面的中心角，即正下方。</summary>
    internal const float DownAngle = 90f;

    internal readonly Dictionary<long, ClanTreePoint> positions = new Dictionary<long, ClanTreePoint>();

    /// <summary>相对本宗的世差：父宗 -1、祖父宗 -2、子宗 +1、兄弟支 0。只作展示参考。</summary>
    internal readonly Dictionary<long, int> depths = new Dictionary<long, int>();

    /// <summary>布局树上的层距：本宗 0，父宗/子宗 1，兄弟支 2……决定卡片所在环。</summary>
    internal readonly Dictionary<long, int> rings = new Dictionary<long, int>();

    internal readonly List<ClanTreeRadialEdge> edges = new List<ClanTreeRadialEdge>();

    internal float minX;
    internal float maxX;
    internal float minY;
    internal float maxY;
    internal long centerId = -1L;
    internal int maxRing;

    internal int nodeCount { get { return positions.Count; } }
    internal float width { get { return maxX - minX; } }
    internal float height { get { return maxY - minY; } }

    internal static ClanTreeRadialLayout Build(IReadOnlyList<ClanTreeEntry> pEntries, long pSelectedId,
                                              float pCardWidth = 158f, float pCardHeight = 72f,
                                              float pFocusWidth = 210f, float pFocusHeight = 96f)
    {
        ClanTreeRadialLayout result = new ClanTreeRadialLayout();
        if (pEntries == null || pEntries.Count == 0) return result;

        Dictionary<long, ClanTreeEntry> by_id = new Dictionary<long, ClanTreeEntry>();
        for (int i = 0; i < pEntries.Count; i++)
        {
            ClanTreeEntry entry = pEntries[i];
            if (entry == null || entry.Id < 0L || by_id.ContainsKey(entry.Id)) continue;
            by_id.Add(entry.Id, entry);
        }
        if (by_id.Count == 0) return result;

        long center = pSelectedId;
        if (!by_id.ContainsKey(center)) center = FirstRoot(by_id);
        if (!by_id.ContainsKey(center)) center = SmallestId(by_id);
        result.centerId = center;

        ClanTreeAdjacency adjacency = ClanTreeAdjacency.Build(pEntries);
        Plotter plotter = new Plotter(result, by_id, adjacency, center,
                                      pCardWidth, pCardHeight, pFocusWidth, pFocusHeight);
        plotter.Run();
        return result;
    }

    /// <summary>优先挑一个没有有效父宗的族当中心：失宗根不会把布局挂在看不见的地方。</summary>
    private static long FirstRoot(Dictionary<long, ClanTreeEntry> pById)
    {
        long best = -1L;
        foreach (long id in pById.Keys)
        {
            ClanTreeEntry entry = pById[id];
            long parent = entry.ParentId;
            if (parent >= 0L && parent != id && pById.ContainsKey(parent)) continue;
            if (best < 0L || id < best) best = id;
        }
        return best;
    }

    private static long SmallestId(Dictionary<long, ClanTreeEntry> pById)
    {
        long best = -1L;
        foreach (long id in pById.Keys)
            if (best < 0L || id < best) best = id;
        return best;
    }

    /// <summary>把邻接表折算成「以本宗为根」的布局树并摆位。临时数据都留在内部，不污染结果。</summary>
    private sealed class Plotter
    {
        private readonly ClanTreeRadialLayout _out;
        private readonly Dictionary<long, ClanTreeEntry> _byId;
        private readonly ClanTreeAdjacency _adjacency;
        private readonly long _center;
        private readonly float _cardWidth;
        private readonly float _cardHeight;
        private readonly float _focusWidth;
        private readonly float _focusHeight;

        private readonly List<long> _chain = new List<long>();
        private readonly Dictionary<long, int> _chainIndex = new Dictionary<long, int>();
        private Dictionary<long, List<long>> _children = new Dictionary<long, List<long>>();
        private Dictionary<long, long> _layoutParent = new Dictionary<long, long>();
        private Dictionary<long, float> _weights = new Dictionary<long, float>();
        private readonly HashSet<long> _placed = new HashSet<long>();
        private readonly Dictionary<long, int> _rings = new Dictionary<long, int>();
        private readonly Dictionary<long, int> _generations = new Dictionary<long, int>();
        private readonly Dictionary<long, float> _angles = new Dictionary<long, float>();

        internal Plotter(ClanTreeRadialLayout pOut, Dictionary<long, ClanTreeEntry> pById,
                         ClanTreeAdjacency pAdjacency, long pCenter,
                         float pCardWidth, float pCardHeight, float pFocusWidth, float pFocusHeight)
        {
            _out = pOut;
            _byId = pById;
            _adjacency = pAdjacency;
            _center = pCenter;
            _cardWidth = pCardWidth;
            _cardHeight = pCardHeight;
            _focusWidth = pFocusWidth;
            _focusHeight = pFocusHeight;
        }

        internal void Run()
        {
            BuildChain();
            BuildTree();
            _weights = new Dictionary<long, float>();
            Weight(_center);

            _placed.Clear();
            _rings.Clear();
            _generations.Clear();
            _angles.Clear();
            Place(_center, 0, 0, 0f, DownSpan, false);

            PlaceLeftovers();
            Relax();
            BuildEdges();
            ComputeBounds();
        }

        /// <summary>祖先链：本宗 → 父宗 → 祖父宗……，重复遇到同一族即视为成环并停下。</summary>
        private void BuildChain()
        {
            long cursor = _center;
            while (cursor >= 0L && !_chainIndex.ContainsKey(cursor))
            {
                _chainIndex.Add(cursor, _chain.Count);
                _chain.Add(cursor);
                long parent;
                if (!_adjacency.parentOf.TryGetValue(cursor, out parent)) break;
                cursor = parent;
            }
        }

        /// <summary>
        /// 布局树的父子关系：祖先链反向（本宗当父、父宗当子），其余沿用 parent_clan_id。
        /// 这样布局树的根永远是本宗，向上的一条链就是祖先，向下展开的就是后代。
        /// </summary>
        private void BuildTree()
        {
            _layoutParent = new Dictionary<long, long>();
            _layoutParent[_center] = -1L;
            for (int i = 1; i < _chain.Count; i++) _layoutParent[_chain[i]] = _chain[i - 1];
            foreach (long id in _byId.Keys)
            {
                if (id == _center || _chainIndex.ContainsKey(id)) continue;
                long parent;
                if (_adjacency.parentOf.TryGetValue(id, out parent) && _byId.ContainsKey(parent))
                    _layoutParent[id] = parent;
            }

            _children = new Dictionary<long, List<long>>();
            foreach (KeyValuePair<long, long> pair in _layoutParent)
            {
                if (pair.Value < 0L) continue;
                List<long> list;
                if (!_children.TryGetValue(pair.Value, out list))
                {
                    list = new List<long>();
                    _children.Add(pair.Value, list);
                }
                list.Add(pair.Key);
            }
            foreach (List<long> list in _children.Values) list.Sort(CompareByEntry);
        }

        private int CompareByEntry(long pA, long pB)
        {
            return ClanTreeModel.Compare(_byId[pA], _byId[pB]);
        }

        /// <summary>子树规模（节点数），用来按比例分配角度。先写占位再递归，成环也不会无限深。</summary>
        private float Weight(long pId)
        {
            float cached;
            if (_weights.TryGetValue(pId, out cached)) return cached;
            _weights[pId] = 1f;

            float sum = 1f;
            List<long> kids;
            if (_children.TryGetValue(pId, out kids))
            {
                for (int i = 0; i < kids.Count; i++)
                {
                    if (_weights.ContainsKey(kids[i])) continue;
                    sum += Weight(kids[i]);
                }
            }
            _weights[pId] = sum;
            return sum;
        }

        private float WeightOf(long pId)
        {
            float weight;
            return _weights.TryGetValue(pId, out weight) ? weight : 1f;
        }

        private void Place(long pId, int pRing, int pGeneration, float pAngle, float pSpan, bool pChainNode)
        {
            if (!_placed.Add(pId)) return;
            _rings[pId] = pRing;
            _generations[pId] = pGeneration;
            _angles[pId] = pAngle;

            List<long> kids;
            if (!_children.TryGetValue(pId, out kids) || kids.Count == 0) return;

            long chain_kid = -1L;
            int chain_index;
            if (_chainIndex.TryGetValue(pId, out chain_index) && chain_index + 1 < _chain.Count)
                chain_kid = _chain[chain_index + 1];

            if (pId == _center)
            {
                if (chain_kid >= 0L) Place(chain_kid, pRing + 1, pGeneration - 1, UpAngle, SideSpan, true);
                List<long> down = new List<long>();
                for (int i = 0; i < kids.Count; i++)
                    if (kids[i] != chain_kid) down.Add(kids[i]);
                PlaceFan(down, pRing + 1, pGeneration + 1, DownAngle,
                    _chain.Count <= 1 ? 330f : DownSpan);
                return;
            }

            if (chain_kid >= 0L)
            {
                Place(chain_kid, pRing + 1, pGeneration - 1, UpAngle, SideSpan, true);
                List<long> sides = new List<long>();
                for (int i = 0; i < kids.Count; i++)
                    if (kids[i] != chain_kid) sides.Add(kids[i]);
                PlaceSides(sides, pRing + 1, pGeneration + 1);
                return;
            }

            if (pChainNode)
            {
                // 祖先链的顶端：它其余的子女就是这一房最外侧的旁支。
                PlaceSides(kids, pRing + 1, pGeneration + 1);
                return;
            }

            PlaceFan(kids, pRing + 1, pGeneration + 1, pAngle, pSpan);
        }

        private void PlaceFan(List<long> pKids, int pRing, int pGeneration, float pAngle, float pSpan)
        {
            if (pKids == null || pKids.Count == 0) return;
            float total = 0f;
            for (int i = 0; i < pKids.Count; i++) total += Math.Max(1f, WeightOf(pKids[i]));
            if (total <= 0f) total = pKids.Count;

            float cursor = pAngle - pSpan * 0.5f;
            for (int i = 0; i < pKids.Count; i++)
            {
                float weight = Math.Max(1f, WeightOf(pKids[i]));
                float sub = pSpan * weight / total;
                float child_angle = cursor + sub * 0.5f;
                Place(pKids[i], pRing, pGeneration, Normalize(child_angle), Math.Max(6f, sub), false);
                cursor += sub;
            }
        }

        /// <summary>祖先两侧的兄弟支：左右交替分组，再各自在轴线两侧按权重分角度。</summary>
        private void PlaceSides(List<long> pKids, int pRing, int pGeneration)
        {
            if (pKids == null || pKids.Count == 0) return;

            List<long> left = new List<long>();
            List<long> right = new List<long>();
            float left_weight = 0f;
            float right_weight = 0f;
            for (int i = 0; i < pKids.Count; i++)
            {
                float weight = Math.Max(1f, WeightOf(pKids[i]));
                if (left_weight <= right_weight)
                {
                    left.Add(pKids[i]);
                    left_weight += weight;
                }
                else
                {
                    right.Add(pKids[i]);
                    right_weight += weight;
                }
            }
            PlaceSide(left, pRing, pGeneration, -1f, left_weight);
            PlaceSide(right, pRing, pGeneration, 1f, right_weight);
        }

        private void PlaceSide(List<long> pKids, int pRing, int pGeneration, float pSign, float pWeight)
        {
            if (pKids == null || pKids.Count == 0) return;
            float band = SideSpan * 0.5f - SideInner;
            if (band < 1f) band = 1f;
            float total = 0f;
            for (int i = 0; i < pKids.Count; i++) total += Math.Max(1f, WeightOf(pKids[i]));
            if (total <= 0f) total = pWeight > 0f ? pWeight : pKids.Count;

            float cursor = SideInner;
            for (int i = 0; i < pKids.Count; i++)
            {
                float weight = Math.Max(1f, WeightOf(pKids[i]));
                float sub = band * weight / total;
                float offset = cursor + sub * 0.5f;
                float base_angle = pSign < 0f ? 170f : 290f;
                Place(pKids[i], pRing, pGeneration, Normalize(base_angle + offset),
                    Math.Max(6f, sub), false);
                cursor += sub;
            }
        }

        private static float Normalize(float pAngle)
        {
            while (pAngle < 0f) pAngle += 360f;
            while (pAngle >= 360f) pAngle -= 360f;
            return pAngle;
        }

        /// <summary>
        /// 每环的目标半径：只求「尽量靠内」，不再按最小弧长把整环推远。
        /// 谁被推到更外面由碰撞决定，所以同一环的线自然有长有短。
        /// </summary>
        private static float TargetRadius(int pRing)
        {
            return pRing <= 0 ? 0f : FirstRing + (pRing - 1) * RingGap;
        }

        /// <summary>
        /// 定点松弛：弹簧把每支拉向本环目标半径，弱角向锚防止跑出扇区，
        /// 矩形真尺寸碰撞把叠在一起的卡片沿最小重叠轴推开。
        /// 全程无随机数（初始抖动来自 StableJitter(id)），迭代次数固定，同一份数据每次结果一致。
        /// 本宗固定在原点不动。
        /// </summary>
        private void Relax()
        {
            List<long> ids = new List<long>(_rings.Keys);
            ids.Sort();

            int count = ids.Count;
            if (count == 0) return;
            int center_index = -1;
            for (int i = 0; i < count; i++) if (ids[i] == _center) center_index = i;

            float[] x = new float[count];
            float[] y = new float[count];
            float[] target = new float[count];
            float[] seed = new float[count];
            float[] half_width = new float[count];
            float[] half_height = new float[count];

            int max_ring = 0;
            for (int i = 0; i < count; i++)
            {
                long id = ids[i];
                int ring = _rings[id];
                if (ring > max_ring) max_ring = ring;
                target[i] = TargetRadius(ring);
                seed[i] = (float)(_angles[id] * Math.PI / 180.0);
                float start = target[i] * (1f + StableJitter(id) * RelaxSeedJitter);
                x[i] = (float)(start * Math.Cos(seed[i]));
                y[i] = (float)(start * Math.Sin(seed[i]));
                bool focus = i == center_index;
                half_width[i] = (focus ? _focusWidth : _cardWidth) * 0.5f;
                half_height[i] = (focus ? _focusHeight : _cardHeight) * 0.5f;
            }
            _out.maxRing = max_ring;

            for (int step = 0; step < RelaxIterations; step++)
            {
                for (int i = 0; i < count; i++)
                {
                    if (i == center_index) continue;

                    float radius = (float)Math.Sqrt(x[i] * x[i] + y[i] * y[i]);
                    if (radius < 1f) radius = 1f;
                    float pull = RelaxSpring * (target[i] - radius);
                    x[i] += pull * x[i] / radius;
                    y[i] += pull * y[i] / radius;

                    float drift = NormalizeRadians((float)Math.Atan2(y[i], x[i]) - seed[i]);
                    float turn = -RelaxAnchor * drift;
                    float px = x[i];
                    x[i] -= turn * y[i];
                    y[i] += turn * px;
                }
                Separate(x, y, half_width, half_height, center_index);
            }

            // 弹簧停在目标半径后可能仍有余留重叠（挤压的支互相顶住），
            // 再跑一段纯分离，把最后那点压边推开。
            for (int step = 0; step < RelaxPolish; step++)
                Separate(x, y, half_width, half_height, center_index);

            for (int i = 0; i < count; i++)
            {
                long id = ids[i];
                _out.positions[id] = new ClanTreePoint(x[i], y[i]);
                _out.depths[id] = _generations[id];
                _out.rings[id] = _rings[id];
            }
        }

        /// <summary>两遍 AABB 分离：只沿重叠更浅的那条轴推开，避免卡片无谓地横移。</summary>
        private static void Separate(float[] pX, float[] pY, float[] pHalfWidth, float[] pHalfHeight,
                                     int pFixed)
        {
            int count = pX.Length;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    for (int j = i + 1; j < count; j++)
                    {
                        float dx = pX[i] - pX[j];
                        float dy = pY[i] - pY[j];
                        float overlap_x = pHalfWidth[i] + pHalfWidth[j] + CardGap - Math.Abs(dx);
                        if (overlap_x <= 0f) continue;
                        float overlap_y = pHalfHeight[i] + pHalfHeight[j] + CardGap - Math.Abs(dy);
                        if (overlap_y <= 0f) continue;

                        bool along_x = overlap_x <= overlap_y;
                        float sign_x = dx >= 0f ? 1f : -1f;
                        float sign_y = dy >= 0f ? 1f : -1f;
                        float push = (along_x ? overlap_x : overlap_y) + 0.5f;

                        if (i == pFixed || j == pFixed)
                        {
                            float full = i == pFixed ? -push : push;
                            if (along_x) pX[i == pFixed ? j : i] += full * sign_x;
                            else pY[i == pFixed ? j : i] += full * sign_y;
                            continue;
                        }

                        float half = push * 0.5f;
                        if (along_x)
                        {
                            pX[i] += half * sign_x;
                            pX[j] -= half * sign_x;
                        }
                        else
                        {
                            pY[i] += half * sign_y;
                            pY[j] -= half * sign_y;
                        }
                    }
                }
            }
        }

        private static float NormalizeRadians(float pAngle)
        {
            const float two_pi = (float)(Math.PI * 2.0);
            while (pAngle > (float)Math.PI) pAngle -= two_pi;
            while (pAngle < -(float)Math.PI) pAngle += two_pi;
            return pAngle;
        }

        private static float StableJitter(long pId)
        {
            unchecked
            {
                uint hash = (uint)pId;
                hash ^= hash >> 16;
                hash *= 0x7feb352d;
                hash ^= hash >> 15;
                hash *= 0x846ca68b;
                hash ^= hash >> 16;
                return (hash & 0xFFFFu) / 65535f;
            }
        }

        /// <summary>畸形数据里没被布局树覆盖到的节点：登记到最外圈兜底，交给松弛摆位，保证不丢数据。</summary>
        private void PlaceLeftovers()
        {
            List<long> leftovers = new List<long>();
            foreach (long id in _byId.Keys)
                if (!_placed.Contains(id)) leftovers.Add(id);
            if (leftovers.Count == 0) return;
            leftovers.Sort();

            int max_ring = 0;
            foreach (int ring in _rings.Values) if (ring > max_ring) max_ring = ring;
            int leftover_ring = max_ring + 1;

            for (int i = 0; i < leftovers.Count; i++)
            {
                long id = leftovers[i];
                int generation = 0;
                long parent;
                if (_adjacency.parentOf.TryGetValue(id, out parent) && _generations.ContainsKey(parent))
                    generation = _generations[parent] + 1;
                _placed.Add(id);
                _rings[id] = leftover_ring;
                _generations[id] = generation;
                _angles[id] = Normalize(360f * i / leftovers.Count - 90f);
            }
        }

        private void BuildEdges()
        {
            foreach (KeyValuePair<long, long> pair in _layoutParent)
            {
                long parent = pair.Value;
                long child = pair.Key;
                if (parent < 0L) continue;
                if (!_out.positions.ContainsKey(parent) || !_out.positions.ContainsKey(child)) continue;
                ClanTreeRadialEdge edge = new ClanTreeRadialEdge();
                edge.ParentId = parent;
                edge.ChildId = child;
                int index;
                edge.Upward = _chainIndex.TryGetValue(child, out index) && index > 0;
                _out.edges.Add(edge);
            }
        }

        private void ComputeBounds()
        {
            bool first = true;
            foreach (ClanTreePoint point in _out.positions.Values)
            {
                if (first)
                {
                    _out.minX = point.X;
                    _out.maxX = point.X;
                    _out.minY = point.Y;
                    _out.maxY = point.Y;
                    first = false;
                    continue;
                }
                if (point.X < _out.minX) _out.minX = point.X;
                if (point.X > _out.maxX) _out.maxX = point.X;
                if (point.Y < _out.minY) _out.minY = point.Y;
                if (point.Y > _out.maxY) _out.maxY = point.Y;
            }
        }
    }
}
