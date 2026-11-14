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
