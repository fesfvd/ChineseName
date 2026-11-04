using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>同代人数过载时的「…」折叠：每层只留近焦点的若干个，其余收进标记。</summary>
        private static void RunClanLineageCollapseScenarios()
        {
            KinGraph archive = new KinGraph();
            SetNode(archive, 1, -1, -1, "Root", true);
            for (int i = 0; i < 20; i++) SetNode(archive, 100 + i, 1, -1, "Kid", true);
            ClanLineageGraph graph = ClanLineageGraph.Build(archive, 1);

            ClanLineageScope scope = ClanLineageScope.Build(graph, 1, 0, 1);
            Check("折叠用例的视野含始祖与二十个孩子", scope.nodes.Count == 21);
            ClanLineageLayout before = ClanLineageLayout.Build(scope.nodes, scope.edges, 64f, 108f, 18f);
            Check("未折叠时一层铺开占满二十个位置", before.positions.Count == 21);

            Dictionary<int, int> extra = new Dictionary<int, int>();
            ClanLineageCollapse collapsed = ClanLineageCollapse.Apply(graph, scope, before, 5, extra);
            int markers = 0;
            int markerSum = 0;
            long firstMarker = 0L;
            foreach (long id in collapsed.nodes)
            {
                if (!collapsed.IsMarker(id)) continue;
                markers++;
                markerSum += collapsed.MarkerCount(id);
                firstMarker = id;
            }
            Check("超出额度的人被收进折叠标记", markers == 2 && markerSum == 15 && collapsed.hiddenCount == 15);
            Check("折叠后仍保留额度内的人与标记本身", collapsed.nodes.Count == 1 + 5 + markers);
            Check("折叠标记 id 为负数且不与人 id 冲突", firstMarker <= ClanLineageCollapse.MarkerBase);
            Check("标记记录了它属于哪一层", collapsed.MarkerLayer(firstMarker) == 1);

            bool edgesValid = true;
            HashSet<long> known = new HashSet<long>(collapsed.nodes);
            foreach (ClanLineageEdge edge in collapsed.edges)
                if (!known.Contains(edge.parentId) || !known.Contains(edge.childId)) edgesValid = false;
            Check("折叠后的边不会指向被藏起来的人", edgesValid && collapsed.edges.Count == 7);

            ClanLineageLayout after = ClanLineageLayout.Build(collapsed.nodes, collapsed.edges, 64f, 108f, 18f);
            Check("折叠后的图更窄", after.width < before.width && after.positions.Count == collapsed.nodes.Count);

            extra[1] = 1;
            ClanLineageCollapse expanded = ClanLineageCollapse.Apply(graph, scope, before, 5, extra);
            Check("再点一次标记会多放出一批", expanded.hiddenCount == 10);

            extra[1] = 9;
            Check("额度足够后不再折叠", ClanLineageCollapse.Apply(graph, scope, before, 5, extra).hiddenCount == 0);

            ClanLineageScope small = ClanLineageScope.Build(graph, 100, 1, 0);
            ClanLineageLayout smallLayout = ClanLineageLayout.Build(small.nodes, small.edges, 64f, 108f, 18f);
            ClanLineageCollapse untouched = ClanLineageCollapse.Apply(graph, small, smallLayout,
                ClanLineageCollapse.DefaultCap, null);
            Check("人少的一层不折叠", untouched.hiddenCount == 0 && untouched.nodes.Count == small.nodes.Count);

            ClanLineageCollapse fallback = ClanLineageCollapse.Apply(graph, null, null,
                ClanLineageCollapse.DefaultCap, null);
            Check("空视野时退回整张图", fallback.nodes.Count == graph.nodes.Count &&
                  fallback.edges.Count == graph.edges.Count);
        }
    }
}
