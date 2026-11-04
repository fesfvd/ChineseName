using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunClanLineageScopeScenarios()
        {
            KinGraph archive = new KinGraph();
            SetNode(archive, 1, -1, -1, "Founder", true);
            SetNode(archive, 2, 1, -1, "Elder", true);
            SetNode(archive, 3, 1, -1, "Younger", true);
            SetNode(archive, 4, 2, -1, "Grandchild A", true);
            SetNode(archive, 5, 2, -1, "Grandchild B", true);
            SetNode(archive, 6, 4, -1, "Great-grandchild A", true);
            SetNode(archive, 7, 5, -1, "Great-grandchild B", true);
            SetNode(archive, 8, 3, -1, "Cousin", true);
            ClanLineageGraph graph = ClanLineageGraph.Build(archive, 1);

            ClanLineageScope tight = ClanLineageScope.Build(graph, 4, 1, 1);
            Check("焦点视野取上下一代的诱导子图", tight.nodes.Count == 3 &&
                  tight.Contains(4) && tight.Contains(2) && tight.Contains(6) &&
                  !tight.Contains(1) && !tight.Contains(5));
            Check("焦点视野只保留内部边", tight.edges.Count == 2 && HasEdge(tight.edges, 2, 4) &&
                  HasEdge(tight.edges, 4, 6));
            Check("边界祖先与后代数量可统计", tight.HiddenParentCount(2) == 1 &&
                  tight.HiddenChildCount(2) == 1 && tight.HiddenParentCount(4) == 0);

            ClanLineageScope only = ClanLineageScope.Build(graph, 4, 0, 0);
            Check("零代视野只有焦点本人", only.nodes.Count == 1 && only.Contains(4) && only.edges.Count == 0 &&
                  only.HiddenParentCount(4) == 1 && only.HiddenChildCount(4) == 1);

            ClanLineageScope wide = ClanLineageScope.Build(graph, 4, 2, 2);
            Check("两代视野覆盖祖父母与已知孙辈且不含旁系", wide.nodes.Count == 4 && wide.Contains(1) &&
                  wide.Contains(2) && wide.Contains(4) && wide.Contains(6) &&
                  !wide.Contains(5) && !wide.Contains(3) && !wide.Contains(7));

            ClanLineageScope downOnly = ClanLineageScope.Build(graph, 1, 0, 1);
            Check("只向下取一代", downOnly.nodes.Count == 3 && downOnly.Contains(1) &&
                  downOnly.Contains(2) && downOnly.Contains(3) && downOnly.HiddenChildCount(1) == 0);

            ClanLineageScope deep = ClanLineageScope.Build(graph, 4, 99, 99);
            Check("深度上限被夹住", deep.up == ClanLineageScope.MaxDepth &&
                  deep.down == ClanLineageScope.MaxDepth);
            Check("深度上限足以从始祖覆盖全族", ClanLineageScope.Build(graph, 1, ClanLineageScope.MaxDepth,
                  ClanLineageScope.MaxDepth).nodes.Count == graph.nodes.Count);

            ClanLineageScope missing = ClanLineageScope.Build(graph, 404, 2, 2);
            Check("焦点不在图中时返回空视野", missing.nodes.Count == 0 && missing.edges.Count == 0);
            Check("空图与空参数安全", ClanLineageScope.Build(null, 1, 2, 2).nodes.Count == 0 &&
                  ClanLineageScope.Build(graph, 1, -3, -1).up == 0 &&
                  ClanLineageScope.Build(graph, 1, -3, -1).down == 0);

            ClanLineageLayout layout = ClanLineageLayout.Build(tight.nodes, tight.edges, 64f, 108f, 18f);
            Check("子图布局覆盖全部视野节点", layout.positions.Count == tight.nodes.Count &&
                  layout.positions.ContainsKey(4) && layout.positions.ContainsKey(2) &&
                  layout.positions.ContainsKey(6));
            Check("子图布局按亲子关系分层", layout.positions[2].layer == 0 &&
                  layout.positions[4].layer == 1 && layout.positions[6].layer == 2);
            bool inside = true;
            foreach (ClanLineagePosition position in layout.positions.Values)
                if (position.x < 32f - 0.001f || position.y < 32f - 0.001f ||
                    position.x + 32f > layout.width + 0.001f ||
                    position.y + 32f > layout.height + 0.001f) inside = false;
            Check("子图布局包围盒容纳全部节点", layout.width >= 64f && layout.height >= 64f && inside);

            ClanLineageLayout emptyLayout = ClanLineageLayout.Build(new HashSet<long>(), new List<ClanLineageEdge>());
            Check("空子图布局为空", emptyLayout.positions.Count == 0 && emptyLayout.width == 0f);
        }

        private static bool HasEdge(List<ClanLineageEdge> pEdges, long pParent, long pChild)
        {
            foreach (ClanLineageEdge edge in pEdges)
                if (edge.parentId == pParent && edge.childId == pChild) return true;
            return false;
        }
    }
}
