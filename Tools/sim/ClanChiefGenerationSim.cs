using System.Collections.Generic;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 宗子表代际（task-2）。世次只认谱系图证明：1 基、始祖 = 1。
        /// 图1 的症状是「第 4 任为第 3 任之孙却显示第 6 世，第 5 任长子显示第 9 世」，
        /// 根因是读了原版 Actor.generation（max(父,母)+1 的生物深度，会混进外嫁/
        /// 入赘配偶的世系）。本文件验证新口径连续、与关系词同源、缺失显式未知，
        /// 且旧档错值（故意写成 6/9）不再参与。
        /// </summary>
        private static void RunClanChiefGenerationScenarios()
        {
            RunChiefGenerationChain();
            RunChiefGenerationRooting();
            RunChiefGenerationMotherLine();
            RunChiefGenerationBiologySlots();
            RunChiefGenerationRelations();
            RunChiefGenerationLookupStates();
        }

        private static void RunChiefGenerationChain()
        {
            KinGraph archive;
            ClanLineageGraph graph = ChiefGenChain(out archive);
            Dictionary<long, int> ranks = graph.BuildGenerationRanks(DescentLaw.Patrilineal);

            Check("世次以谱系图为唯一来源（1 基，始祖 = 1）", ranks.Count == 9 && ranks[1] == 1);
            Check("图1 直系世次连续", ranks[2] == 2 && ranks[3] == 3 && ranks[4] == 4 &&
                  ranks[5] == 5 && ranks[6] == 6);
            Check("第 4 任是第 3 任之孙：世次差 2、不再是第 6 世",
                ranks[5] - ranks[3] == 2 && ranks[5] == 5 && ranks[5] != 6);
            Check("第 5 任是第 4 任长子：世次只进一辈、不再是第 9 世",
                ranks[6] == ranks[5] + 1 && ranks[6] == 6 && ranks[6] != 9);
            Check("旁支按真实深度分层", ranks[10] == 2 && ranks[11] == 3);
            Check("孙女与孙同世", ranks[7] == 3);
            Check("世次表最深 = 6（「传 N 世」口径）", ChiefGenMax(ranks) == 6);

            Dictionary<long, int> again = graph.BuildGenerationRanks(DescentLaw.Patrilineal);
            Check("反复查表幂等且不改图",
                again.Count == ranks.Count && again[6] == 6 && graph.nodes.Count == 9);
        }

        private static void RunChiefGenerationRooting()
        {
            KinGraph archive;
            ClanLineageGraph graph = ChiefGenChain(out archive);
            int rank;

            Dictionary<long, int> fromThird = graph.BuildGenerationRanks(3, DescentLaw.Patrilineal);
            Check("任意族根都能定位世次（以第 3 任为根）",
                fromThird[3] == 1 && fromThird[4] == 2 && fromThird[5] == 3 && fromThird[6] == 4 &&
                !fromThird.ContainsKey(2) && !fromThird.ContainsKey(1));

            Check("单人世次查询 1 基",
                graph.TryGetGenerationRank(1, 6, DescentLaw.Patrilineal, out rank) && rank == 6);
            Check("图外人物显式未知",
                !graph.TryGetGenerationRank(1, 404, DescentLaw.Patrilineal, out rank) && rank == 0);
            Check("祖先不是后代的后裔（方向不反）",
                !graph.TryGetGenerationRank(3, 1, DescentLaw.Patrilineal, out rank) && rank == 0);
            Check("负 id 与缺失根都返回空表",
                graph.BuildGenerationRanks(-1, DescentLaw.Patrilineal).Count == 0 &&
                ClanLineageGraph.Build(archive, 404).BuildGenerationRanks(DescentLaw.Patrilineal).Count == 0);
        }

        private static void RunChiefGenerationMotherLine()
        {
            KinGraph archive = new KinGraph();
            SetNode(archive, 1, -1, -1, "女祖", false);
            SetNode(archive, 2, -1, 1, "女祖之女", false);
            SetNode(archive, 3, -1, 2, "孙女", false);
            SetNode(archive, 4, 3, -1, "孙女之子（父系向下）", false);
            SetNode(archive, 5, -1, 3, "孙女之女", true);
            ClanLineageGraph graph = ClanLineageGraph.Build(archive, 1);

            Dictionary<long, int> matri = graph.BuildGenerationRanks(DescentLaw.Matrilineal);
            Check("母系世次沿母边连续",
                matri[1] == 1 && matri[2] == 2 && matri[3] == 3 && matri[5] == 4);
            Check("母系不把父系子女算进世次", !matri.ContainsKey(4));

            Dictionary<long, int> patr = graph.BuildGenerationRanks(DescentLaw.Patrilineal);
            Check("父系只看父边：母系族谱上只剩始祖", patr.Count == 1 && patr[1] == 1);

            Dictionary<long, int> both = graph.BuildGenerationRanks(DescentLaw.Bilateral);
            Check("双系两边的子女都按最短世次收录",
                both[2] == 2 && both[3] == 3 && both[4] == 4 && both[5] == 4);
        }

        private static void RunChiefGenerationBiologySlots()
        {
            KinGraph archive;
            ClanLineageGraph graph = ChiefGenChain(out archive);

            // 12 只有原生血亲槽 parent1，不是法理后代：图里在、世次显式未知。
            KinNode native = Node(12, -1, -1, "原生槽之子", true);
            native.parent1 = 3;
            archive.Set(native);
            graph = ClanLineageGraph.Build(archive, 1);

            Dictionary<long, int> patr = graph.BuildGenerationRanks(DescentLaw.Patrilineal);
            Dictionary<long, int> both = graph.BuildGenerationRanks(DescentLaw.Bilateral);
            int rank;
            Check("血亲槽不作为法理边（父系/双系都不给世次）",
                graph.nodes.ContainsKey(12) && !patr.ContainsKey(12) && !both.ContainsKey(12));
            Check("血亲槽人物问世次 = 显式未知",
                !graph.TryGetGenerationRank(1, 12, DescentLaw.Patrilineal, out rank) && rank == 0);
        }

        private static void RunChiefGenerationRelations()
        {
            KinGraph archive;
            ClanLineageGraph graph = ChiefGenChain(out archive);
            Dictionary<long, int> ranks = graph.BuildGenerationRanks(DescentLaw.Patrilineal);

            KinshipResult toGrandson = KinshipRules.Describe(archive, 1, 3);
            KinshipResult toGreatGreatGrandson = KinshipRules.Describe(archive, 1, 5);
            KinshipResult toDaughter = KinshipRules.Describe(archive, 1, 7);

            Check("「孙」这一档本来就对：始祖 → 孙",
                toGrandson.related && toGrandson.direct && toGrandson.term == "孙");
            Check("孙女关系词按性别", toDaughter.term == "孙女");
            Check("第 4 代直系仍能算出关系词（1 基第 5 世 = 玄孙档以内）",
                toGreatGreatGrandson.related && toGreatGreatGrandson.term == "玄孙");

            // 图1 的历任链：第 1..5 任 = 1、2、3、5、6。第 4 任是第 3 任之孙（跳过一代），
            // 第 5 任是第 4 任长子。世次差必须与关系词同步：子 = 1，孙 = 2。
            long[] chiefs = { 1L, 2L, 3L, 5L, 6L };
            string[] relations = { "子", "子", "孙", "子" };
            int[] rankDiffs = { 1, 1, 2, 1 };
            bool sequenceOk = true;
            for (int i = 1; i < chiefs.Length; i++)
            {
                KinshipResult relation = KinshipRules.Describe(archive, chiefs[i - 1], chiefs[i]);
                if (relation.term != relations[i - 1]) sequenceOk = false;
                if (ranks[chiefs[i]] - ranks[chiefs[i - 1]] != rankDiffs[i - 1]) sequenceOk = false;
            }

            Check("图1 历任链：第 4 任（第 3 任之孙）与第 5 任（长子）世次、关系词同步", sequenceOk);

            GenealogyRepository repo = new GenealogyRepository(archive);
            GenealogyProof proof = repo.Prove(1, 6, DescentLaw.Patrilineal);
            Check("世次与谱系证明换算一致（DownDepth + 1）",
                proof.Kind == RelationKind.Direct && proof.DownDepth == 5 &&
                LineageRuleCore.GenerationRank(proof.DownDepth) == ranks[6]);
        }

        /// <summary>
        /// 图1 的族谱：1 始祖 → 2 子 → 3 孙 → 4 孙之子 → 5 曾孙（第 4 任，为第 3 任之孙）
        /// → 6 玄孙（第 5 任，第 4 任长子）。旁支 10 次子（父 1）→ 11 次子之子；
        /// 7 是 2 的孙女。原版 generation 故意写成旧档错值（5 → 6、6 → 9），
        /// 新世次不得读到它们。
        /// </summary>
        private static ClanLineageGraph ChiefGenChain(out KinGraph pArchive)
        {
            KinGraph archive = new KinGraph();
            SetNode(archive, 1, -1, -1, "始祖", false);
            SetNode(archive, 2, 1, -1, "子", false);
            SetNode(archive, 3, 2, -1, "孙（第 3 任）", false);
            SetNode(archive, 4, 3, -1, "孙之子", false);
            SetNode(archive, 5, 4, -1, "曾孙（第 4 任）", false);
            SetNode(archive, 6, 5, -1, "玄孙（第 5 任，长子）", true);
            KinNode granddaughter = Node(7, 2, -1, "孙女", true);
            granddaughter.female = true;
            archive.Set(granddaughter);
            SetNode(archive, 10, 1, -1, "次子", true);
            SetNode(archive, 11, 10, -1, "次子之子", true);

            ChiefGenSetGeneration(archive, 5, 6);
            ChiefGenSetGeneration(archive, 6, 9);

            pArchive = archive;
            return ClanLineageGraph.Build(archive, 1);
        }

        /// <summary>
        /// 三态判定：有世次 / 图内但不在法理世系（外系）/ 无谱系证据。
        /// 用户报的「嫡十一孙女 · 世代未记录」就是第二态：外嫁女之女进得了图（母边），
        /// 但父系族法只走父边，走不通；这跟「本谱根本没记族法」是两件事，不能写成同一句。
        /// </summary>
        private static void RunChiefGenerationLookupStates()
        {
            KinGraph archive = new KinGraph();
            SetNode(archive, 1, -1, -1, "始祖", false);
            SetNode(archive, 2, 1, -1, "长子", false);
            SetNode(archive, 3, -1, 2, "外嫁女之女", true);      // 只经母边入图，父系走不通
            ClanLineageGraph graph = ClanLineageGraph.Build(archive, 1);
            Dictionary<long, int> ranks = graph.BuildGenerationRanks(DescentLaw.Patrilineal);
            int rank;

            Check("三态·有世次",
                ClanLineageGraph.Classify(graph, ranks, 2, out rank) == GenerationLookup.Known && rank == 2);
            Check("三态·图内走不通父边＝外系",
                ClanLineageGraph.Classify(graph, ranks, 3, out rank) == GenerationLookup.OutsideLine && rank == 0);
            Check("三态·图外人物是没记，不是外系",
                ClanLineageGraph.Classify(graph, ranks, 404, out rank) == GenerationLookup.NoEvidence && rank == 0);
            Check("三态·无世次表即无证据",
                ClanLineageGraph.Classify(graph, null, 2, out rank) == GenerationLookup.NoEvidence && rank == 0);
            Check("三态·无图即无证据",
                ClanLineageGraph.Classify(null, ranks, 2, out rank) == GenerationLookup.NoEvidence && rank == 0);
            Check("三态·始祖缺失的空图不产世次表（不能把全族误判成外系）",
                ClanLineageGraph.Build(archive, 404).nodes.Count == 0 &&
                ClanLineageGraph.Build(archive, 404).BuildGenerationRanks(DescentLaw.Patrilineal).Count == 0);
        }

        private static void ChiefGenSetGeneration(KinGraph pGraph, long pId, int pGeneration)
        {
            KinNode node;
            if (!pGraph.TryGet(pId, out node)) return;

            node.generation = pGeneration;
            pGraph.Set(node);
        }

        private static int ChiefGenMax(Dictionary<long, int> pRanks)
        {
            int max = 0;
            foreach (int rank in pRanks.Values) if (rank > max) max = rank;
            return max;
        }
    }
}
