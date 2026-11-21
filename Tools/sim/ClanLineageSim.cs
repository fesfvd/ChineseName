using System;
using System.Collections.Generic;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 宗法氏族：立族门禁、收族的合法单线、宗祧与五服分宗。
        /// 全部跑纯逻辑（宪法 + 谱系证明 + 迁移计划），不碰游戏对象。
        /// </summary>
        private static void RunClanLineageScenarios()
        {
            // ---------------------------------------------------------- 立族门禁
            ExpectClanFounding("立族·女性可归宗",
                Request(true, true, false, false, false, true),
                ClanFoundingDecisionKind.JoinOrigin);

            ExpectClanFounding("立族·女性不得新立氏族",
                Request(true, false, false, false, false, true),
                ClanFoundingDecisionKind.Reject);

            ExpectClanFounding("立族·女性不得为小宗始祖",
                Request(true, true, true, true, true, true),
                ClanFoundingDecisionKind.Reject);

            ExpectClanFounding("立族·女性可入别支",
                Request(true, true, true, true, false, true),
                ClanFoundingDecisionKind.JoinBranch);

            // 宪法 8.3.7：根族只允许合法太祖立，普通合格男性只能立小宗。
            ExpectClanFounding("立族·合法太祖可立根族",
                Request(false, false, false, false, false, true, true),
                ClanFoundingDecisionKind.FoundNew);

            ExpectClanFounding("立族·非太祖不得立根族",
                Request(false, false, false, false, false, true),
                ClanFoundingDecisionKind.Reject);

            ExpectClanFounding("立族·无资格不得立族",
                Request(false, false, false, false, false, false),
                ClanFoundingDecisionKind.Reject);

            ExpectClanFounding("立族·本宗已满则别子立小宗",
                Request(false, true, true, false, false, true),
                ClanFoundingDecisionKind.FoundSubline);

            // ---------------------------------------------------------- 收族
            // 1 生 2（子）、3（女）；3 与外人 99 生下 4。
            KinGraph line = new KinGraph();
            line.Set(Node(1, -1L, -1L, false, 1));
            line.Set(Node(2, 1L, 60L, false, 2));
            line.Set(Node(3, 1L, 60L, true, 2));
            line.Set(Node(4, 99L, 3L, false, 3));

            GenealogyRepository repo = new GenealogyRepository(line);

            List<long> paternal = new List<long>(repo.LegalDescendants(1L, DescentLaw.Patrilineal, 3));
            Check("收族·父系收女不收女之子女", Contains(paternal, 2L) && Contains(paternal, 3L) &&
                                                !Contains(paternal, 4L));

            // 世系图「只看父系」开关的依据：ClanLineageGraph 的父系世次表与收族同口径。
            // 1 生 2（子）、3（女）；3 与外人 99 生 4；4 生 5。表里留 1/2/3，不留 4/5——
            // 女儿本人的卡片要留着（她仍是某人的女儿），她那一支的后代整支不画。
            KinGraph agnatic_graph = new KinGraph();
            agnatic_graph.Set(Node(1, -1L, -1L, false, 1));
            agnatic_graph.Set(Node(2, 1L, 60L, false, 2));
            agnatic_graph.Set(Node(3, 1L, 60L, true, 2));
            agnatic_graph.Set(Node(4, 99L, 3L, false, 3));
            agnatic_graph.Set(Node(5, 4L, 70L, false, 4));
            Dictionary<long, int> agnatic =
                ClanLineageGraph.Build(agnatic_graph, 1L).BuildGenerationRanks(DescentLaw.Patrilineal);
            Check("世系图·只看父系留女与子、不留女后",
                agnatic.ContainsKey(1L) && agnatic.ContainsKey(2L) && agnatic.ContainsKey(3L) &&
                !agnatic.ContainsKey(4L) && !agnatic.ContainsKey(5L));

            // 起手视图：父系族开父系；双系（平权，精灵）与母系旧档关，起手就是全血缘图。
            // 无族法证据时沿用旧默认（父系）——视图总得给一张，跟「世次可留空」不是同一套口径。
            Check("起手视图·父系族开父系", LineageRuleCore.DefaultAgnaticView(true, DescentLaw.Patrilineal));
            Check("起手视图·双系族不开父系", !LineageRuleCore.DefaultAgnaticView(true, DescentLaw.Bilateral));
            Check("起手视图·母系旧档不开父系", !LineageRuleCore.DefaultAgnaticView(true, DescentLaw.Matrilineal));
            Check("起手视图·无族法证据沿用父系", LineageRuleCore.DefaultAgnaticView(false, DescentLaw.Bilateral));

            // 母系镜像：1 为母，2 子、3 女；3 生 4，2 生 5。沿女（3→4）收，不沿子（2→5）收。
            KinGraph mirror = new KinGraph();
            mirror.Set(Node(1, -1L, -1L, true, 1));
            mirror.Set(Node(2, 60L, 1L, false, 2));
            mirror.Set(Node(3, 60L, 1L, true, 2));
            mirror.Set(Node(4, 99L, 3L, false, 3));
            mirror.Set(Node(5, 2L, 77L, false, 3));

            List<long> maternal = new List<long>(
                new GenealogyRepository(mirror).LegalDescendants(1L, DescentLaw.Matrilineal, 3));
            Check("收族·母系镜像（沿女不沿子）", Contains(maternal, 3L) && Contains(maternal, 4L) &&
                                                   Contains(maternal, 2L) && !Contains(maternal, 5L));

            // 收族保留下收三代的规模边界：第五代不再自动进族。
            KinGraph deep = BuildChain(6);
            GenealogyRepository deep_repo = new GenealogyRepository(deep);
            Check("收族·只向下收三代",
                deep_repo.LegalDescendants(1L, DescentLaw.Patrilineal, 3).Count == 3);

            // ---------------------------------------------------------- 宗祧
            GenealogyProof deep_proof = deep_repo.Prove(1L, 6L, DescentLaw.Patrilineal);
            Check("宗祧·世数取 founder→candidate 的证明深度",
                deep_proof.Kind == RelationKind.Direct && deep_proof.DownDepth == 5);

            // 全局 generation 乱写不影响证明：权威世数只看路径。
            deep.Set(Node(6, 5L, -1L, false, 900));
            GenealogyProof again = new GenealogyRepository(deep).Prove(1L, 6L, DescentLaw.Patrilineal);
            Check("宗祧·Actor 代数乱写不影响世数",
                again.Kind == RelationKind.Direct && again.DownDepth == 5);

            // ---------------------------------------------------------- 分宗
            ExpectSplit("分宗·满五服可分", SplitRequest(5, 5, 0, 1, false, RelationKind.Direct, false),
                ClanSplitDecisionKind.Split);

            ExpectSplit("分宗·未满五服不分", SplitRequest(4, 5, 0, 1, false, RelationKind.Direct, false),
                ClanSplitDecisionKind.Keep);

            ExpectSplit("分宗·宗子直系不分",
                SplitRequest(6, 5, 0, 1, true, RelationKind.Direct, false),
                ClanSplitDecisionKind.Keep);

            ExpectSplit("分宗·谱系不成证明不分",
                SplitRequest(6, 5, 0, 1, false, RelationKind.Unknown, false),
                ClanSplitDecisionKind.Keep);

            ExpectSplit("分宗·本次名额已满不分",
                SplitRequest(6, 5, 1, 1, false, RelationKind.Direct, false),
                ClanSplitDecisionKind.Keep);

            // 宪法 8.5.13：君统直系永不分出（苗修贤一案的根）。
            ExpectSplit("分宗·君统直系不分",
                SplitRequest(6, 5, 0, 1, false, RelationKind.Direct, false, true),
                ClanSplitDecisionKind.Keep);

            // 六代以内全部迁走，不设 depth < 4 硬截断。
            List<long> far = new List<long> { 10L, 11L, 12L, 13L, 14L, 15L };
            ClanBranchPlanner.Plan plan = ClanBranchPlanner.Build(far, 0, 0);
            Check("分宗·六代以内不截断，全部迁走", plan.Move.Count == far.Count && plan.LeftBehind == 0);

            // 新族满员：先到先得，剩下的留在原族，且必须计入 LeftBehind。
            ClanBranchPlanner.Plan capped = ClanBranchPlanner.Build(far, 5, 8);
            Check("分宗·满员停止并报留守人数",
                capped.Move.Count == 3 && capped.LeftBehind == 3 &&
                capped.Move[0] == 10L && capped.Move[2] == 12L);

            ClanBranchPlanner.Plan unlimited = ClanBranchPlanner.Build(far, 99, 0);
            Check("分宗·上限为 0 视为不限", unlimited.Move.Count == far.Count && unlimited.LeftBehind == 0);

            ClanSplitAxisRework();
        }

        /// <summary>
        /// 宪法 8.5.15 换轴后的 6025 案（T-20261119-010 的原形）：
        /// 始祖 1 → 宗子 6025 与弟 6026；6026 → 6592 →  twin 7361/7362。
        /// 房祖＝6592 那一侧的分房点，房内世次从房祖起算；承嗣线 L(r) 只护 r 与 r 的后代。
        /// </summary>
        private static void ClanSplitAxisRework()
        {
            KinGraph tree = new KinGraph();
            tree.Set(Node(1, -1L, -1L, false, 1));
            tree.Set(Node(6025, 1L, 2L, false, 2));
            tree.Set(Node(6026, 1L, 2L, false, 2));
            tree.Set(Node(6592, 6026, 2L, false, 3));
            tree.Set(Node(7361, 6592, 2L, false, 4));
            tree.Set(Node(7362, 6592, 2L, false, 4));
            tree.Set(Node(6593, 6026, 2L, false, 3));
            tree.Set(Node(7000, 6593, 2L, false, 4));
            tree.Set(Node(8000, 7000, 2L, false, 5));

            GenealogyRepository repo = new GenealogyRepository(tree);

            // 宗子 → 旁支：兄弟之子是 Up1/Down2，侄孙是 Up1/Down3。
            GenealogyProof nephew = repo.Prove(6025L, 6592L, DescentLaw.Patrilineal);
            Check("换轴·6025 到 6592 是兄弟之子",
                nephew.Kind == RelationKind.Collateral && nephew.UpDepth == 1 &&
                nephew.DownDepth == 2);

            GenealogyProof grand_nephew = repo.Prove(6025L, 7361L, DescentLaw.Patrilineal);
            Check("换轴·6025 到 7361 是侄孙",
                grand_nephew.Kind == RelationKind.Collateral && grand_nephew.DownDepth == 3);

            // 房内世次：7361 距分房点（6592）两代 → 三世，未满五服。
            int house_generation;
            int house_index;
            GenealogyProof to_founder = repo.Prove(1L, 7361L, DescentLaw.Patrilineal);
            bool house_known = AdoptionCore.ResolveHouse(to_founder.DownDepth,
                grand_nephew.DownDepth, out house_index, out house_generation);
            Check("换轴·7361 房内三世",
                house_known && house_generation == 3 && house_index == 1);

            ExpectSplit("换轴·侄孙未满房内五服不分",
                SplitRequest(house_generation, 5, 0, 1, false, RelationKind.Collateral, false),
                ClanSplitDecisionKind.Keep);

            // 承嗣线 L(r)：r=6592 时，7361/7362 与路径上的 6025/1/6026 都受保护；
            // 6593 支（7000/8000）不在线上，满五服即可分——这就是 v1.42 相对 v1.41 的收窄。
            long[] heir_path = repo.Prove(6025L, 6592L, DescentLaw.Patrilineal).Path;
            Check("承嗣线·7361 受保护",
                AdoptionCore.IsOnHeirLine(7361L, 6592L, heir_path,
                    repo.IsLegalDescendant(6592L, 7361L, DescentLaw.Patrilineal)));
            // 参数顺序钉死：IsLegalDescendant(祖先, 后代)。写反会变成「候选是 r 的祖先」，
            // 即保护 r 的祖先、放过 r 的后代（生产调用点曾踩过这一脚）。
            Check("承嗣线·后代方向·r 是 7361 的祖先",
                repo.IsLegalDescendant(6592L, 7361L, DescentLaw.Patrilineal));
            Check("承嗣线·后代方向·7361 不是 r 的祖先",
                !repo.IsLegalDescendant(7361L, 6592L, DescentLaw.Patrilineal));
            Check("承嗣线·7000 不受保护",
                !AdoptionCore.IsOnHeirLine(7000L, 6592L, heir_path,
                    repo.IsLegalDescendant(6592L, 7000L, DescentLaw.Patrilineal)));
            Check("承嗣线·宗子到 r 的路径也算",
                AdoptionCore.IsOnHeirLine(6026L, 6592L, heir_path, false));
        }

        private static ClanFoundingRequest Request(bool pFemale, bool pHasOrigin, bool pOriginFull,
            bool pHasBranch, bool pBranchFull, bool pEligible, bool pLegitFounder = false)
        {
            ClanFoundingRequest request = new ClanFoundingRequest();
            request.ActorId = 1L;
            request.Female = pFemale;
            request.HasOriginClan = pHasOrigin;
            request.OriginFull = pOriginFull;
            request.HasBranchClan = pHasBranch;
            request.BranchFull = pBranchFull;
            request.EligibleAsFounder = pEligible;
            request.IsLegitFounder = pLegitFounder;
            return request;
        }

        private static ClanSplitRequest SplitRequest(int pGeneration, int pThreshold, int pUsed,
            int pMax, bool pOnChiefLine, RelationKind pRelation, bool pFemale, bool pOnKingship = false)
        {
            ClanSplitRequest request = new ClanSplitRequest();
            request.ChiefId = 2L;
            request.FounderId = 1L;
            request.CandidateRootId = 3L;
            request.GenerationFromFounder = pGeneration;
            request.Threshold = pThreshold;
            request.SplitsUsed = pUsed;
            request.MaxSplits = pMax;
            request.CandidateOnChiefLine = pOnChiefLine;
            request.CandidateRelation = pRelation;
            request.CandidateFemale = pFemale;
            request.CandidateOnKingshipLine = pOnKingship;
            // 8.5.15 起判的是房内世次；这些用例沿用「距房祖 N 世」的旧写法。
            request.HouseKnown = true;
            request.HouseGeneration = pGeneration;
            return request;
        }

        private static void ExpectClanFounding(string pName, ClanFoundingRequest pRequest,
            ClanFoundingDecisionKind pExpected)
        {
            ClanFoundingDecision decision = PatriarchalConstitution.DecideClanFounding(pRequest);
            if (decision.Kind == pExpected)
            {
                _passed++;
                if (_verbose) Console.WriteLine($"  ok   {pName} → {decision.Kind}（{decision.Reason}）");
                return;
            }

            Fail($"{pName}: 期望 {pExpected}，实际 {decision.Kind}（{decision.Reason}）");
        }

        private static void ExpectSplit(string pName, ClanSplitRequest pRequest,
            ClanSplitDecisionKind pExpected)
        {
            ClanSplitDecision decision = PatriarchalConstitution.DecideClanSplit(pRequest);
            if (decision.Kind == pExpected)
            {
                _passed++;
                if (_verbose) Console.WriteLine($"  ok   {pName} → {decision.Kind}（{decision.Reason}）");
                return;
            }

            Fail($"{pName}: 期望 {pExpected}，实际 {decision.Kind}（{decision.Reason}）");
        }

        /// <summary>1 生 2，2 生 3……一条 pLength 人的父系长链。</summary>
        private static KinGraph BuildChain(int pLength)
        {
            KinGraph graph = new KinGraph();
            graph.Set(Node(1L, -1L, -1L, false, 1));
            for (long i = 2L; i <= pLength; i++)
            {
                graph.Set(Node(i, i - 1L, -1L, false, (int)i));
            }

            return graph;
        }

        private static KinNode Node(long pId, long pFather, long pMother, bool pFemale, int pGeneration)
        {
            KinNode node = new KinNode();
            node.id = pId;
            node.father = pFather;
            node.mother = pMother;
            node.female = pFemale;
            node.generation = pGeneration;
            node.name = "#" + pId;
            node.alive = true;
            return node;
        }

        private static bool Contains(List<long> pList, long pId)
        {
            return pList.Contains(pId);
        }
    }
}
