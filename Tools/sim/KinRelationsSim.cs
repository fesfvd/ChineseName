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
            // 同性别各自从 1 数（长子=最年长的儿子）：10 是长子，11 是长女，12 是次女。
            Check("家谱·子女排行按出生年", tree.children.Count == 3 &&
                  tree.children[0].rank == "长子" && tree.children[1].rank == "长女" &&
                  tree.children[2].rank == "次女");
            Check("家谱·配偶取最小孩子的另一位家长", tree.spouse.id == 21L && tree.spouse.known);
            Check("家谱·显式 lover 优先", KinRelations.Of(graph, 7, 20L).spouse.id == 20L);
            Check("家谱·上三代不足三格不补空", KinRelations.Of(graph, 1).line.Length == 0);
            // 父 5 的子女只有 7/8/9，按出生年 9(98)、7(100)、8(103) 排；排行按同性别各数一套：
            // 女只有 9 → 长女；男 7 先于 8 → 长子（旧口径混合编号时会错写成次子）。
            Check("家谱·排行按父系子女表", KinRelations.Rank(graph, 9) == "长女" &&
                  KinRelations.Rank(graph, 7) == "长子");

            KinPerson dead = tree.line[2].main;
            Check("家谱·生卒写全", KinRelations.Years(dead) == "80–110");
            Check("家谱·在世写今", KinRelations.Years(tree.self) == "100–今");
            KinPerson unknownYear = new KinPerson { known = true, birth = KinNode.UNKNOWN_BIRTH, alive = false, death = 50 };
            Check("家谱·未知年写问号", KinRelations.Years(unknownYear) == "?–50");
            Check("家谱·查无此人返回空树", !KinRelations.Of(graph, 999).self.known);

            RunDeadKinScenarios();
            RunKinFocusScenarios();
        }

        /// <summary>
        /// Q49：焦点是死者时，谱系仍要给出本人、姓名、生卒、性别与已知亲属。
        /// 树只读账本快照，不要求地图上还有活 Actor。
        /// </summary>
        private static void RunDeadKinScenarios()
        {
            // 始祖 100 已故，子 101（已故）→ 孙 102（在世）；101 有妻 200、女 103（已故）。
            KinGraph graph = new KinGraph();
            Seed(graph, 100, -1, -1, 1, false, false, 30);
            Seed(graph, 101, 100, -1, 20, false, false, 55);
            Seed(graph, 200, -1, -1, 18, true, true);
            Seed(graph, 102, 101, 200, 40, false, true);
            Seed(graph, 103, 101, 200, 44, true, false, 60);

            KinTree tree = KinRelations.Of(graph, 100);
            Check("家谱·死者本人可查", tree.self.known && tree.self.id == 100L && !tree.self.alive);
            Check("家谱·死者有名有卒年", tree.self.name == "P100" && tree.self.birth == 1 && tree.self.death == 30);
            Check("家谱·死者写卒年", KinRelations.Years(tree.self) == "1–30");
            Check("家谱·死者性别保留", !tree.self.female);
            Check("家谱·死者子女仍在", tree.children.Count == 1 && tree.children[0].id == 101L);
            Check("家谱·死者无祖先不占行", tree.line.Length == 0);

            // 从已故的 101 看：父 100 已故、配偶 200 在世、子女 102/103。
            KinTree middle = KinRelations.Of(graph, 101);
            Check("家谱·死者上溯父母", middle.line.Length == 1 && middle.line[0].main.id == 100L);
            Check("家谱·死者配偶仍可推", middle.spouse.known && middle.spouse.id == 200L && middle.spouse.alive);
            Check("家谱·死者子女排行", middle.children.Count == 2 && middle.children[0].rank == "长子" &&
                  middle.children[1].rank == "长女");

            // 已故的女儿 103 仍有排行与卒年。
            KinNode daughter;
            Check("家谱·死者女儿节点在册", graph.TryGet(103L, out daughter) && daughter.female && !daughter.alive);
            Check("家谱·死者女儿卒年", KinRelations.Years(KinRelations.Person(graph, 103L, string.Empty)) == "44–60");

            // 账本里没有的人：返回未知，不伪造姓名/生卒（界面据此提示「档案缺失」）。
            KinTree missing = KinRelations.Of(graph, 99999L);
            Check("家谱·缺失 ID 返回未知", !missing.self.known && missing.children.Count == 0 &&
                  missing.line.Length == 0 && string.IsNullOrEmpty(missing.self.name));
            Check("家谱·缺失 ID 生卒为空", KinRelations.Years(missing.self) == string.Empty);
        }

        /// <summary>焦点钉：面板没换人时保持卡片点开的焦点，真换人才跟随。</summary>
        private static void RunKinFocusScenarios()
        {
            Check("家谱焦点·面板换人才解钉", KinFocus.ReleasePin(7L, 8L));
            Check("家谱焦点·面板没换不解钉", !KinFocus.ReleasePin(7L, 7L));

            // 面板选 7，卡片点开祖先 5 并钉住：焦点仍是 5（Q38）。
            Expect("家谱焦点·钉住祖先不弹回", KinFocus.Resolve(7L, 7L, 5L, 5L), 5L);
            // 面板真换成 8：钉子作废，跟随 8。
            Expect("家谱焦点·面板换人跟随", KinFocus.Resolve(7L, 8L, 5L, 5L), 8L);
            // 没有钉子：始终跟随面板。
            Expect("家谱焦点·无钉跟随面板", KinFocus.Resolve(7L, 7L, -1L, 7L), 7L);
            // 钉住的焦点已被切走（_pinned 与当前焦点不一致）：跟随面板，不回到旧钉。
            Expect("家谱焦点·钉子失效跟随面板", KinFocus.Resolve(7L, 7L, 5L, 9L), 7L);
            // 死者焦点同样是合法 ID：面板选 7、焦点 5 且钉住，解析结果不失真。
            Expect("家谱焦点·死者焦点不被清空", KinFocus.Resolve(7L, 7L, -1L, 5L), 7L);
            // 面板清空（关窗前）：保持当前焦点，不跳到 -1。
            Expect("家谱焦点·无面板选中保持焦点", KinFocus.Resolve(-1L, -1L, -1L, 5L), 5L);
        }
    }
}