using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunClanLineageGraphScenarios()
        {
            KinGraph archive = new KinGraph();
            SetNode(archive, 1, -1, -1, "Founder", true);
            SetNode(archive, 2, 1, -1, "Child A", true);
            SetNode(archive, 3, 1, -1, "Child B", true);
            SetNode(archive, 4, 2, -1, "Grandchild", false);
            SetNode(archive, 5, 3, 4, "Intermarried", true);
            SetNode(archive, 6, 900, 5, "Unknown spouse parent", true);
            SetNode(archive, 7, 7, 4, "Corrupt self-loop", true);
            SetNode(archive, 8, -1, -1, "Unrelated", true);
            SetNode(archive, 900, 901, -1, "External spouse", true);
            SetNode(archive, 901, -1, -1, "External ancestor", true);
            SetNode(archive, 902, 900, -1, "External half-sibling", true);
            KinNode unknownParentChild = Node(9, -1, -1, "Unknown-slot child", true);
            unknownParentChild.parent1 = 3;
            unknownParentChild.parent2 = 4;
            archive.Set(unknownParentChild);
            KinNode duplicateParentChild = Node(10, 3, 4, "Duplicate parent slots", true);
            duplicateParentChild.parent1 = 3;
            duplicateParentChild.parent2 = 4;
            archive.Set(duplicateParentChild);
            KinNode nativeGrandchild = Node(11, -1, -1, "Native-slot grandchild", true);
            nativeGrandchild.parent2 = 9;
            archive.Set(nativeGrandchild);
            KinNode dead;
            archive.TryGet(4, out dead);
            dead.deathYear = 123;
            archive.Set(dead);

            ClanLineageGraph graph = ClanLineageGraph.Build(archive, 1);
            Check("族谱图以创始人为根", graph.founderId == 1 && graph.nodes.ContainsKey(1));
            Check("族谱图包含跨氏族后代", graph.nodes.ContainsKey(4) && graph.nodes.ContainsKey(5));
            Check("族谱图人物只出现一次", graph.nodes.Count == 10);
            Check("死亡快照和后代完整保留", !graph.nodes[4].alive && graph.nodes[4].deathYear == 123 &&
                  graph.nodes.ContainsKey(6));
            Check("双亲边均保留", HasEdge(graph, 3, 5, LineageParentKind.Father) &&
                  HasEdge(graph, 4, 5, LineageParentKind.Mother));
            Check("未知性别原生父母双槽建边", HasEdge(graph, 3, 9, LineageParentKind.Parent) &&
                  HasEdge(graph, 4, 9, LineageParentKind.Parent) && graph.nodes.ContainsKey(11));
            Check("已知性别优先且四槽不重复", CountEdges(graph, 3, 10) == 1 && CountEdges(graph, 4, 10) == 1 &&
                  HasEdge(graph, 3, 10, LineageParentKind.Father) && HasEdge(graph, 4, 10, LineageParentKind.Mother));
            Check("外部配偶及其家系不引入", !graph.nodes.ContainsKey(900) && !graph.nodes.ContainsKey(901) &&
                  !graph.nodes.ContainsKey(902) && !graph.nodes.ContainsKey(8));
            Check("真实自环仅删除坏边", graph.nodes.ContainsKey(7) && CountEdges(graph, 7, 7) == 0 &&
                  HasEdge(graph, 4, 7, LineageParentKind.Mother) && graph.rejectedEdgeCount == 1);
            ClanLineageLayout layout = ClanLineageLayout.Build(graph);
            Check("原生槽后代按可靠边完整分层", layout.positions[9].layer == 3 && layout.positions[11].layer == 4);
            Check("正常多代与环修复后布局有效", ValidLineageLayout(graph, layout, 64f, 14f));

            ClanLineageGraph missing = ClanLineageGraph.Build(archive, 404);
            ClanLineageLayout empty = ClanLineageLayout.Build(missing);
            Check("缺失创始人时返回空图布局", missing.founderId == 404 && missing.nodes.Count == 0 &&
                  missing.edges.Count == 0 && empty.positions.Count == 0 && empty.width == 0f && empty.height == 0f);
            Check("空账本与负根返回空图", ClanLineageGraph.Build(null, 1).nodes.Count == 0 &&
                  ClanLineageGraph.Build(archive, -1).nodes.Count == 0);

            // 始祖节点缺失时，占位根应当直接叠加到原账本上，而不是先复制整张图。
            KinGraph orphanArchive = new KinGraph();
            orphanArchive.Set(Node(405, 404, -1, "占位始祖之子", true));
            ClanLineageGraph overridden = ClanLineageGraph.Build(orphanArchive, 404,
                new KinNode { id = 404, name = "占位始祖", alive = false });
            Check("占位始祖仍能展开其后代", overridden.nodes.Count == 2 &&
                  overridden.nodes.ContainsKey(405) && overridden.nodes[404].name == "占位始祖");
            Check("占位始祖不修改原账本", !orphanArchive.Contains(404));
            Scenario_ClanLineageCycles();
            Scenario_ClanLineageLayout();
            Scenario_AdoptedLayerHints();
            Scenario_ClanLineageTracks();
            Scenario_ClanLineageChain();
        }

        private static void Scenario_ClanLineageCycles()
        {
            KinGraph archive = new KinGraph();
            SetNode(archive, 1, 2, -1, "A", true);
            SetNode(archive, 2, 1, -1, "B", true);
            ClanLineageGraph graph = ClanLineageGraph.Build(archive, 1);
            ClanLineageLayout layout = ClanLineageLayout.Build(graph);
            Check("两点返祖环被删除", graph.nodes.Count == 2 && graph.rejectedEdgeCount == 1 &&
                  graph.edges.Count == 1 && HasEdge(graph, 1, 2, LineageParentKind.Father));
            Check("两点环布局终止并覆盖节点", ValidLineageLayout(graph, layout, 64f, 14f));
            KinNode original;
            archive.TryGet(1, out original);
            Check("去环不修改账本快照", original.father == 2 && graph.nodes[1].father == 2);

            SetNode(archive, 1, 3, -1, "A", true);
            SetNode(archive, 3, 2, -1, "C", true);
            graph = ClanLineageGraph.Build(archive, 1);
            Check("三点环只拒绝返祖边", graph.nodes.Count == 3 && graph.edges.Count == 2 &&
                  graph.rejectedEdgeCount == 1 && CountEdges(graph, 3, 1) == 0);
            KinGraph reversed = new KinGraph();
            List<KinNode> nodes = new List<KinNode>(archive.All());
            nodes.Reverse();
            foreach (KinNode node in nodes) reversed.Set(node);
            ClanLineageGraph other = ClanLineageGraph.Build(reversed, 1);
            bool stable = graph.edges.Count == other.edges.Count && graph.rejectedEdgeCount == other.rejectedEdgeCount;
            for (int i = 0; stable && i < graph.edges.Count; i++)
                stable = graph.edges[i].parentId == other.edges[i].parentId &&
                         graph.edges[i].childId == other.edges[i].childId && graph.edges[i].kind == other.edges[i].kind;
            Check("乱序坏环删边稳定", stable);
            Check("多点环布局有效", ValidLineageLayout(graph, ClanLineageLayout.Build(graph), 64f, 14f));

            KinGraph self = new KinGraph();
            SetNode(self, 0, 0, -1, "Self", true);
            ClanLineageGraph single = ClanLineageGraph.Build(self, 0);
            ClanLineageLayout one = ClanLineageLayout.Build(single);
            Check("零ID根自环仍保留根", single.nodes.Count == 1 && single.edges.Count == 0 && single.rejectedEdgeCount == 1);
            Check("单节点坐标为包围盒中心", one.positions[0].x == 32f && one.positions[0].y == 32f &&
                  one.width == 64f && one.height == 64f);
        }

        private static void Scenario_ClanLineageLayout()
        {
            KinGraph archive = new KinGraph();
            SetNode(archive, 100, -1, -1, "Root", true);
            SetNode(archive, 50, 100, -1, "Parent A", true);
            SetNode(archive, 200, 100, 50, "Parent B", true);
            SetNode(archive, 10, 50, 200, "Two-parent child", true);
            for (int i = 0; i < 80; i++) SetNode(archive, 1000 + i, 100, -1, "Wide", true);
            long parent = 10;
            for (int i = 0; i < 700; i++)
            {
                long child = 10000 + i;
                SetNode(archive, child, parent, -1, "Deep", true);
                parent = child;
            }

            ClanLineageLayout first = ClanLineageLayout.Build(ClanLineageGraph.Build(archive, 100));
            KinGraph shuffled = new KinGraph();
            List<KinNode> nodes = new List<KinNode>(archive.All());
            nodes.Reverse();
            foreach (KinNode node in nodes) shuffled.Set(node);
            ClanLineageLayout second = ClanLineageLayout.Build(ClanLineageGraph.Build(shuffled, 100));
            ClanLineagePosition a = first.positions[10];
            ClanLineagePosition b = first.positions[50];
            ClanLineagePosition c = first.positions[200];
            Check("双亲子代低于双方父母", a.layer == 3 && a.layer > b.layer && a.layer > c.layer &&
                  a.y > b.y && a.y > c.y);
            Check("层级取最长边深度而非ID或代际", b.layer == 1 && c.layer == 2);
            Check("深链超过512层不截断", first.positions[10699].layer == 703);
            Check("宽支布局全覆盖", first.positions.Count == 784 && first.width > 0f && first.height > 0f);
            bool stable = first.positions.Count == second.positions.Count;
            foreach (KeyValuePair<long, ClanLineagePosition> pair in first.positions)
            {
                ClanLineagePosition other;
                if (!second.positions.TryGetValue(pair.Key, out other) || pair.Value.x != other.x ||
                    pair.Value.y != other.y || pair.Value.layer != other.layer) stable = false;
            }
            Check("乱序输入布局稳定", stable);

            ClanLineageGraph graph = ClanLineageGraph.Build(archive, 100);
            Check("深宽图不重叠且所有子层低于父母", ValidLineageLayout(graph, first, 64f, 14f));
            ClanLineageLayout custom = ClanLineageLayout.Build(graph, 40f, 60f, 9f);
            Check("自定义尺寸间距与包围盒有效", ValidLineageLayout(graph, custom, 40f, 9f) &&
                  custom.positions[10].y - custom.positions[200].y == 60f);

            KinGraph centered = new KinGraph();
            SetNode(centered, 1, -1, -1, "Root", true);
            SetNode(centered, 10, 1, -1, "Left", true);
            SetNode(centered, 20, 1, -1, "Right", true);
            SetNode(centered, 30, 10, 20, "Center", true);
            SetNode(centered, 40, 10, -1, "Left child", true);
            SetNode(centered, 2, 20, -1, "Right child", true);
            ClanLineageGraph centerGraph = ClanLineageGraph.Build(centered, 1);
            ClanLineageLayout centerLayout = ClanLineageLayout.Build(centerGraph);
            Check("按父母中心排序减少分支交叉", centerLayout.positions[40].x < centerLayout.positions[30].x &&
                  centerLayout.positions[30].x < centerLayout.positions[2].x);
            Check("对称双亲后代居中", System.Math.Abs(centerLayout.positions[30].x -
                  (centerLayout.positions[10].x + centerLayout.positions[20].x) * 0.5f) < 0.001f);
            Check("父母中心排序后仍保留兄弟间距", ValidLineageLayout(centerGraph, centerLayout, 64f, 14f));
        }

        /// <summary>
        /// 入继占位按昭穆世次落层（宪法 6.6 / 8.5.14）：他在谱上没有父母边，拓扑分层只会给
        /// 第 0 层，必须由 pLayerHints 把他放回本世；空出的中间层保留（缺的那几世），
        /// 末尾的空层去掉，提示里多出来的陌生 id 一律忽略。
        /// </summary>
        private static void Scenario_AdoptedLayerHints()
        {
            KinGraph archive = new KinGraph();
            SetNode(archive, 1, -1, -1, "Root", true);
            SetNode(archive, 2, 1, -1, "Gen 2", true);
            SetNode(archive, 3, 2, -1, "Gen 3", true);
            ClanLineageGraph graph = ClanLineageGraph.Build(archive, 1);
            // 画布侧同样是手工补节点：入继者不在始祖的后代闭包内，但确实在册。
            graph.nodes[99] = Node(99, -1, -1, "Adopted", true);
            Dictionary<long, int> hints = new Dictionary<long, int> { { 99, 2 } };
            ClanLineageLayout layout = ClanLineageLayout.Build(graph.nodes.Keys, graph.edges,
                64f, 86f, 14f, 0f, true, hints);
            Check("入继占位落在昭穆本世", layout.positions.ContainsKey(99) && layout.positions[99].layer == 2 &&
                  layout.positions[3].layer == 2 && layout.positions[99].y == layout.positions[3].y);
            Check("入继占位不打乱别人世次", layout.positions[1].layer == 0 && layout.positions[2].layer == 1);
            Check("入继占位与本世并排不重叠", ValidLineageLayout(graph, layout, 64f, 14f));

            // 世次深于世系：中间空层是「确实缺的那几世」，保留；末尾空层不画。
            hints[99] = 5;
            ClanLineageLayout deep = ClanLineageLayout.Build(graph.nodes.Keys, graph.edges,
                64f, 86f, 14f, 0f, true, hints);
            Check("入继世次深于世系时仍落本世", deep.positions[99].layer == 5 &&
                  deep.positions[3].layer == 2 && deep.positions[99].y > deep.positions[3].y);
            Check("缺的中间世次留空层", deep.layerY.Length == 6);

            // 提示不得把父节点搬到子节点之下：搬完再扫一遍边，子节点顺延。
            KinGraph chain = new KinGraph();
            SetNode(chain, 1, -1, -1, "Root", true);
            SetNode(chain, 7, 1, -1, "Moved", true);
            SetNode(chain, 8, 7, -1, "Child", true);
            ClanLineageGraph chainGraph = ClanLineageGraph.Build(chain, 1);
            ClanLineageLayout moved = ClanLineageLayout.Build(chainGraph.nodes.Keys, chainGraph.edges,
                64f, 86f, 14f, 0f, true, new Dictionary<long, int> { { 7, 3 } });
            Check("提示搬层后子节点仍在父下", moved.positions[7].layer == 3 && moved.positions[8].layer == 4);

            // 提示里带图上没有的 id（切了视野、族已更替）：忽略，不抛不补节点。
            Dictionary<long, int> strangers = new Dictionary<long, int> { { 99, 2 }, { 12345, 4 } };
            ClanLineageLayout ignored = ClanLineageLayout.Build(graph.nodes.Keys, graph.edges,
                64f, 86f, 14f, 0f, true, strangers);
            Check("陌生入继 id 不补节点", ignored.positions.Count == graph.nodes.Count &&
                  !ignored.positions.ContainsKey(12345));
            Check("空提示与不传提示一致", ClanLineageLayout.Build(graph.nodes.Keys, graph.edges).positions.Count ==
                  ClanLineageLayout.Build(graph.nodes.Keys, graph.edges, 64f, 86f, 14f, 0f, true,
                      new Dictionary<long, int>()).positions.Count);
        }

        private static bool ValidLineageLayout(ClanLineageGraph pGraph, ClanLineageLayout pLayout,
                                                float pNodeWidth, float pSiblingGap)
        {
            if (pLayout.positions.Count != pGraph.nodes.Count) return false;
            Dictionary<int, List<float>> rows = new Dictionary<int, List<float>>();
            float half = pNodeWidth * 0.5f;
            foreach (KeyValuePair<long, ClanLineagePosition> pair in pLayout.positions)
            {
                ClanLineagePosition position = pair.Value;
                if (position.id != pair.Key || !pGraph.nodes.ContainsKey(pair.Key) || position.layer < 0 ||
                    float.IsNaN(position.x) || float.IsInfinity(position.x) ||
                    float.IsNaN(position.y) || float.IsInfinity(position.y) ||
                    position.x < half - 0.001f || position.y < half - 0.001f ||
                    position.x + half > pLayout.width + 0.001f ||
                    position.y + half > pLayout.height + 0.001f) return false;
                List<float> row;
                if (!rows.TryGetValue(position.layer, out row)) rows.Add(position.layer, row = new List<float>());
                row.Add(position.x);
            }
            foreach (List<float> row in rows.Values)
            {
                row.Sort();
                for (int i = 1; i < row.Count; i++)
                    if (row[i] - row[i - 1] < pNodeWidth + pSiblingGap - 0.001f) return false;
            }
            foreach (ClanLineageEdge edge in pGraph.edges)
            {
                ClanLineagePosition parent;
                ClanLineagePosition child;
                if (!pLayout.positions.TryGetValue(edge.parentId, out parent) ||
                    !pLayout.positions.TryGetValue(edge.childId, out child) ||
                    child.layer <= parent.layer || child.y - parent.y < pNodeWidth) return false;
            }
            return true;
        }

        private static void SetNode(KinGraph pGraph, long pId, long pFather, long pMother,
                                    string pName, bool pAlive)
        {
            pGraph.Set(Node(pId, pFather, pMother, pName, pAlive));
        }

        private static KinNode Node(long pId, long pFather, long pMother, string pName, bool pAlive)
        {
            return new KinNode
            {
                id = pId, father = pFather, mother = pMother, parent1 = -1, parent2 = -1,
                female = false, birth = KinNode.UNKNOWN_BIRTH, generation = 0,
                name = pName, alive = pAlive
            };
        }

        private static int CountEdges(ClanLineageGraph pGraph, long pParent, long pChild)
        {
            int count = 0;
            foreach (ClanLineageEdge edge in pGraph.edges)
                if (edge.parentId == pParent && edge.childId == pChild) count++;
            return count;
        }

        private static bool HasEdge(ClanLineageGraph pGraph, long pParent, long pChild,
                                    LineageParentKind pKind)
        {
            foreach (ClanLineageEdge edge in pGraph.edges)
                if (edge.parentId == pParent && edge.childId == pChild && edge.kind == pKind) return true;
            return false;
        }
    }
}
