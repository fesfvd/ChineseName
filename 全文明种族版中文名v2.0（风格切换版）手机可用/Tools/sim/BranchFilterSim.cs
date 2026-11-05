using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>只看此支：后代 + 到始祖的父系路径，别的房整支移出画布。</summary>
        private static void RunBranchFilterScenarios()
        {
            KinGraph archive = new KinGraph();
            SetNode(archive, 1, -1, -1, "Root", true);
            SetNode(archive, 2, 1, -1, "A", true);
            SetNode(archive, 3, 1, -1, "B", true);
            SetNode(archive, 4, 2, -1, "A1", true);
            SetNode(archive, 5, 2, -1, "A2", true);
            SetNode(archive, 6, 3, -1, "B1", true);
            SetNode(archive, 7, 4, -1, "A11", true);
            ClanLineageGraph graph = ClanLineageGraph.Build(archive, 1);

            HashSet<long> descendants = BranchFilter.Descendants(graph, 2);
            Check("单支·后代含子与孙", descendants.Count == 3 && descendants.Contains(4) &&
                  descendants.Contains(5) && descendants.Contains(7));
            Check("单支·后代不含本人也不含别房", !descendants.Contains(2) && !descendants.Contains(3) &&
                  !descendants.Contains(6));

            List<long> line = BranchFilter.LineToFounder(graph, 7, 1);
            Check("单支·回始祖的路径是四代", line.Count == 4 && line[0] == 7 && line[1] == 4 &&
                  line[2] == 2 && line[3] == 1);

            HashSet<long> branch = BranchFilter.Branch(graph, 2, 1);
            Check("单支·路径与后代合起来正好五个", branch.Count == 5 && branch.Contains(1) && branch.Contains(2) &&
                  branch.Contains(4) && branch.Contains(5) && branch.Contains(7));
            Check("单支·兄弟那一房被排除", !branch.Contains(3) && !branch.Contains(6));

            ClanLineageScope scope = ClanLineageScope.Build(graph, 1, 0, 6);
            Check("单支·原视野本来是全族", scope.nodes.Count == graph.nodes.Count);
            ClanLineageScope filtered = BranchFilter.Filter(scope, branch);
            Check("单支·裁完只剩这一支", filtered.nodes.Count == 5 && filtered.edges.Count == 4);
            Check("单支·边不悬空", !filtered.edges.Exists(delegate (ClanLineageEdge e)
                  { return !filtered.nodes.Contains(e.parentId) || !filtered.nodes.Contains(e.childId); }));

            ClanLineageScope empty = BranchFilter.Filter(scope, new HashSet<long>());
            Check("单支·空集合得到空视野", empty.nodes.Count == 0 && empty.edges.Count == 0);
        }
    }
}
