using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void Kin(ClanLineageGraph pGraph, long pId, long pFather, long pMother, int pBirth, bool pFemale)
        {
            pGraph.nodes[pId] = new KinNode
            {
                id = pId, father = pFather, mother = pMother, parent1 = pFather, parent2 = pMother,
                name = "P" + pId, alive = true, birth = pBirth, deathYear = KinNode.UNKNOWN_BIRTH,
                female = pFemale
            };
        }

        /// <summary>兄弟姐妹：同父同母是同胞，同父异母或同母异父标庶，按出生年排。</summary>
        private static void RunSiblingSetScenarios()
        {
            // 直接搭一张图：Build 只收始祖的后代，而同胞判定要看父母两侧，用合成图更干净。
            ClanLineageGraph graph = new ClanLineageGraph { founderId = 1 };
            Kin(graph, 1, -1, -1, 40, false);
            Kin(graph, 2, -1, -1, 60, true);
            Kin(graph, 10, 1, 2, 100, false);
            Kin(graph, 11, 1, 2, 90, false);
            Kin(graph, 12, 1, 3, 95, false);
            Kin(graph, 13, 1, 2, 105, true);
            Kin(graph, 14, 9, 2, 80, false);

            List<SiblingEntry> siblings = SiblingSet.Of(graph, 10);
            Check("同胞·数量与排序", siblings.Count == 4 && siblings[0].id == 14 && siblings[1].id == 11 &&
                  siblings[2].id == 12 && siblings[3].id == 13);
            SiblingEntry maternal = siblings.Find(delegate (SiblingEntry e) { return e.id == 14L; });
            Check("同胞·同母异父也算", maternal.half && maternal.older);
            Check("同胞·同父异母标庶", siblings.Find(delegate (SiblingEntry e) { return e.id == 12L; }).half);
            SiblingEntry full = siblings.Find(delegate (SiblingEntry e) { return e.id == 11L; });
            Check("同胞·同父同母不算庶", !full.half && full.older);
            SiblingEntry sister = siblings.Find(delegate (SiblingEntry e) { return e.id == 13L; });
            Check("同胞·妹妹写在后面且带女字", !sister.older && sister.female);
            Check("同胞·称谓", SiblingSet.Term(full) == "兄" && SiblingSet.Term(sister) == "妹" &&
                  SiblingSet.Term(maternal) == "庶兄" && SiblingSet.Term(siblings[2]) == "庶兄");
            Check("同胞·父母不明的人没有同胞", SiblingSet.Of(graph, 1).Count == 0);
        }
    }
}
