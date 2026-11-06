using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void Seed(KinGraph pGraph, long pId, long pFather, long pMother,
                                    int pBirth, bool pFemale, bool pAlive = true, int pDeath = -1)
        {
            pGraph.Set(new KinNode
            {
                id = pId, father = pFather, mother = pMother, parent1 = pFather, parent2 = pMother,
                name = "P" + pId, alive = pAlive, birth = pBirth,
                deathYear = pDeath, female = pFemale
            });
        }

        /// <summary>
        /// 人物家谱：上三代夫妻、同胞称谓、子女排行、配偶推断。
        /// 谱系是纯数据结构，可以直接在推演里搭一张三代同堂的图。
        /// </summary>
        private static void RunKinRelationsScenarios()
        {
            // 曾祖 1 + 曾祖母 2 → 祖 3 + 祖母 4 → 父 5 + 母 6 → 本人 7，另有胞弟 8、庶妹 9、子 10/11、女 12。
            KinGraph graph = new KinGraph();
            Seed(graph, 1, -1, -1, 40, false, false, 80);
            Seed(graph, 2, -1, -1, 42, true, false, 82);
            Seed(graph, 3, 1, 2, 60, false, false, 95);
            Seed(graph, 4, -1, -1, 62, true, false, 97);
            Seed(graph, 5, 3, 4, 80, false, false, 110);
            Seed(graph, 6, -1, -1, 82, true, true);
            Seed(graph, 7, 5, 6, 100, false, true);
            Seed(graph, 8, 5, 6, 103, false, true);
            Seed(graph, 9, 5, 13, 98, true, true);
            Seed(graph, 10, 7, 20, 120, false, true);
            Seed(graph, 11, 7, 20, 124, true, true);
            Seed(graph, 12, 7, 21, 130, true, true);
            Seed(graph, 13, -1, -1, 78, true, true);
            Seed(graph, 20, -1, -1, 101, true, true);
            Seed(graph, 21, -1, -1, 105, true, true);

            KinTree tree = KinRelations.Of(graph, 7);
            Check("家谱·本人", tree.self.known && tree.self.name == "P7" && tree.self.alive);
            Check("家谱·上三代由远及近", tree.line.Length == 3 &&
                  tree.line[0].main.id == 1L && tree.line[1].main.id == 3L && tree.line[2].main.id == 5L);
            Check("家谱·每代带配偶", tree.line[0].spouse.id == 2L && tree.line[1].spouse.id == 4L &&
                  tree.line[2].spouse.id == 6L && tree.line[2].spouse.alive);
            // 9 生于 98（比本人早，同父异母），8 生于 103（同父同母）；按出生年排。
            // 序次按同性别各自数，长只给该性别头一个（Q15/Q18）：女 9 是头一个 → 庶长姊，
            // 男 7 在前、8 是第二个 → 二弟。
            Check("家谱·同胞四个方向", tree.siblings.Count == 2 &&
                  tree.siblings[0].rank == "庶长姊" && tree.siblings[1].rank == "二弟");   // 女 9 是第一女，男 8 排在本人之后 → 二
            Check("家谱·同胞序次按性别分开数", tree.siblings[0].rank != tree.siblings[1].rank);
            Check("家谱·子女排行按出生年", tree.children.Count == 3 &&
                  tree.children[0].rank == "长子" && tree.children[1].rank == "次女" &&
                  tree.children[2].rank == "三女");
            Check("家谱·配偶取最小孩子的另一位家长", tree.spouse.id == 21L && tree.spouse.known);
            Check("家谱·显式 lover 优先", KinRelations.Of(graph, 7, 20L).spouse.id == 20L);
            Check("家谱·上三代不足三格不补空", KinRelations.Of(graph, 1).line.Length == 0);
            // 父 5 的子女只有 7/8/9，按出生年 9(98)、7(100)、8(103) 排。
            Check("家谱·排行按父系子女表", KinRelations.Rank(graph, 9) == "长女" &&
                  KinRelations.Rank(graph, 7) == "次子");

            KinPerson dead = tree.line[2].main;
            Check("家谱·生卒写全", KinRelations.Years(dead) == "80–110");
            Check("家谱·在世写今", KinRelations.Years(tree.self) == "100–今");
            KinPerson unknownYear = new KinPerson { known = true, birth = KinNode.UNKNOWN_BIRTH, alive = false, death = 50 };
            Check("家谱·未知年写问号", KinRelations.Years(unknownYear) == "?–50");
            Check("家谱·查无此人返回空树", !KinRelations.Of(graph, 999).self.known);
        }
    }
}