using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 轨道计划的两件事：① 三条兄弟组横线在 x 上互相压着时，必须落在三条不同的 y 上，
        /// 而 x 不重叠的第四组要能共用轨道——「并线」正是旧代码把超过容量的组夹到同一条 y 的后果；
        /// ② 生产常量（80 宽 / 172 层距 / 104 高）下，代沟只能被撑高、不能低于旧口径，
        /// 且每条轨道都落在「父卡下沿—子卡上沿」之间。旧用例全用 64/86，这两个常量零覆盖。
        /// </summary>
        private static void Scenario_ClanLineageTracks()
        {
            Dictionary<long, ClanLineagePosition> row = new Dictionary<long, ClanLineagePosition>();
            List<ClanLineageEdge> edges = new List<ClanLineageEdge>();
            for (int group = 0; group < 4; group++)
            {
                long parent = 1 + group;
                // 前三组的父卡与子卡 x 互相压着；第四组挪到右边，与谁都不重叠。
                float baseX = group < 3 ? 100f : 900f;
                row[parent] = Position(parent, baseX, 52f, 1);
                for (int k = 0; k < 2; k++)
                {
                    long child = 100 + group * 10 + k;
                    float x = group < 3 ? 60f + group * 10f + k * 20f : 880f + k * 40f;
                    row[child] = Position(child, x, 208f, 2);
                    edges.Add(new ClanLineageEdge { parentId = parent, childId = child, kind = LineageParentKind.Father });
                }
            }

            ClanLineageTrackPlan plan = ClanLineageTracks.Plan(edges, row);
            Check("压叠的三组各占一条轨道", plan.laneCount.Length == 3 && plan.laneCount[1] == 3 && plan.maxLanes == 3);
            ClanLineageTrack first = null;
            ClanLineageTrack second = null;
            ClanLineageTrack third = null;
            ClanLineageTrack fourth = null;
            bool found = plan.TryGet(1, out first);
            found &= plan.TryGet(2, out second);
            found &= plan.TryGet(3, out third);
            found &= plan.TryGet(4, out fourth);
            Check("轨道计划按父级可查", found && first.children.Count == 2);
            Check("x 不重叠的第四组共用第一条轨道", found && fourth.lane == 0 && first.lane == 0);
            Check("三条压叠组轨道号互不相同", found && second.lane == 1 && third.lane == 2);
            Check("轨道数换算代沟 = (N-1)*间距+上下余量", ClanLineageTrackPlan.GapFor(1) == 0f &&
                  ClanLineageTrackPlan.GapFor(3) == 28f && ClanLineageTrackPlan.GapFor(2) == 22f);

            ClanLineageTracks.Assign(plan, row, 104f);
            float top = 52f + 104f * 0.5f + ClanLineageTrackPlan.TopPad;
            Check("轨道从父卡下沿起排、按间距递增", found && first.y == top && second.y == top + 6f &&
                  third.y == top + 12f && fourth.y == first.y);
            Check("轨道不越过子卡上沿", found && third.y <= 208f - 52f - ClanLineageTrackPlan.BottomPad);

            // 端到端：生产常量 + 自适应，代沟只增不减，height 与层 y 自洽。
            KinGraph archive = new KinGraph();
            SetNode(archive, 1, -1, -1, "Founder", true);
            SetNode(archive, 2, 1, -1, "Eldest", true);
            SetNode(archive, 3, 1, -1, "Second", true);
            for (int i = 0; i < 6; i++) SetNode(archive, 100 + i, 2, -1, "Brood", true);
            for (int i = 0; i < 3; i++) SetNode(archive, 200 + i, 3, -1, "Line", true);
            ClanLineageGraph graph = ClanLineageGraph.Build(archive, 1);
            ClanLineageLayout adaptive = ClanLineageLayout.Build(graph.nodes.Keys, graph.edges,
                80f, 172f, 24f, 104f, true);
            ClanLineageLayout plain = ClanLineageLayout.Build(graph.nodes.Keys, graph.edges,
                80f, 172f, 24f, 104f, false);
            Check("自适应布局产出轨道计划", adaptive.tracks != null && adaptive.tracks.tracks.Count > 0);
            int layers = adaptive.layerY.Length;
            bool steps = layers == adaptive.layerStep.Length && layers > 1;
            for (int layer = 0; layer < layers; layer++)
            {
                steps &= adaptive.layerStep[layer] >= 172f;
                steps &= adaptive.layerY[layer] == (layer == 0 ? 52f : adaptive.layerY[layer - 1] + adaptive.layerStep[layer - 1]);
            }
            Check("代沟不低于旧口径且逐层累加", steps);
            Check("高卡片包围盒含全高", adaptive.height == adaptive.layerY[layers - 1] + 52f &&
                  plain.height == (layers - 1) * 172f + 104f && plain.layerStep[0] == 172f);
            bool placed = true;
            foreach (ClanLineageTrack track in adaptive.tracks.tracks)
            {
                ClanLineagePosition parent = adaptive.positions[track.parentId];
                float low = parent.y + 52f + ClanLineageTrackPlan.TopPad;
                float high = float.MaxValue;
                foreach (long id in track.children) high = System.Math.Min(high, adaptive.positions[id].y - 56f);
                placed &= track.y >= low - 0.001f && track.y <= high + 0.001f;
            }
            Check("每条横线落在自家代沟内", placed);
        }

        /// <summary>
        /// 焦点链：向上收到始祖、向下收全部后代（2026-11-21 裁定恢复——金线直观显示
        /// 这一支在整体中的占比）。祖宗的其它后代（叔伯、堂亲）不算这个人的血脉，
        /// 链外不压暗靠的正是这份区分。
        /// </summary>
        private static void Scenario_ClanLineageChain()
        {
            Dictionary<long, long> parentOf = new Dictionary<long, long>
            {
                { 2, 1 }, { 3, 1 }, { 4, 2 }, { 5, 4 }, { 6, 3 }, { 9, 4 }
            };
            HashSet<long> branch = ClanLineageChain.Build(parentOf, 5);
            Check("链含锚点与全部祖先", branch.Contains(5) && branch.Contains(4) && branch.Contains(2) && branch.Contains(1));
            Check("链不含旁支与叔伯后代", !branch.Contains(3) && !branch.Contains(6) && !branch.Contains(9));

            HashSet<long> mid = ClanLineageChain.Build(parentOf, 2);
            Check("中层收本人全部后代（含孙辈）", mid.Count == 5 && mid.Contains(1) &&
                  mid.Contains(4) && mid.Contains(5) && mid.Contains(9));
            Check("中层仍不含旁支兄弟与其后代", !mid.Contains(3) && !mid.Contains(6));

            HashSet<long> whole = ClanLineageChain.Build(parentOf, 1);
            Check("从始祖出发收全部子孙", whole.Count == 7);

            HashSet<long> leafUp = ClanLineageChain.Build(parentOf, 6);
            Check("从末端只回一条祖先线", leafUp.Count == 3 && leafUp.Contains(6) && leafUp.Contains(3) &&
                  !leafUp.Contains(5) && !leafUp.Contains(4));

            HashSet<long> unknown = ClanLineageChain.Build(parentOf, 404);
            Check("表外人只回自己", unknown.Count == 1 && unknown.Contains(404));
            Check("负锚点空链", ClanLineageChain.Build(parentOf, -1L).Count == 0);
            Check("空表也回锚点自己", ClanLineageChain.Build(new Dictionary<long, long>(), 7L).Count == 1);

            // 存档里的环（A 的父是 B、B 的父是 A）不能把链建死。
            Dictionary<long, long> cycle = new Dictionary<long, long> { { 7, 8 }, { 8, 7 } };
            HashSet<long> loop = ClanLineageChain.Build(cycle, 7);
            Check("环上两人成链且不死循环", loop.Count == 2 && loop.Contains(7) && loop.Contains(8));
        }

        private static ClanLineagePosition Position(long pId, float pX, float pY, int pLayer)
        {
            return new ClanLineagePosition { id = pId, x = pX, y = pY, layer = pLayer };
        }
    }
}
