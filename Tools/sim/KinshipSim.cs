using System;
using Chinese_Name.utils;

namespace SuccessionSim
{
    /// <summary>
    /// 亲等判定的推演用例。链接的是模组里的 KinshipCore 本体，
    /// 所以这里跑通，等于游戏里「谁传给了谁、算哪门子亲戚」这套判断是自洽的。
    ///
    /// 图谱（全部父系，除 500 那条母系支）：
    ///   0 徐肇
    ///   ├─ 1 徐子安 ── 2 徐伯禽 ── 10 徐承业 ── 100 徐元 ── 1000 徐来孙
    ///   │            │            ├─ 11 徐叔齐 ── 110 徐无咎
    ///   │            │            └─（母 50 ← 500，500 另有一女 51 ── 60 徐表）
    ///   │            └─ 3 徐仲雍 ── 20 徐季札 ── 200 徐孙
    ///   └─ 4 徐子期 ── 5 徐季孙 ── 30 徐子游 ── 301 徐再从 ── 3011 徐五服
    /// </summary>
    internal static partial class Program
    {
        private static void RunKinshipScenarios()
        {
            KinGraph g = BuildKinshipTree();

            ExpectTerm("亲等·传子", KinshipRules.Describe(g, 10, 100), "子");
            ExpectTerm("亲等·传孙", KinshipRules.Describe(g, 10, 1000), "孙");
            ExpectTerm("亲等·兄终弟及", KinshipRules.Describe(g, 10, 11), "弟");
            ExpectTerm("亲等·兄在弟先", KinshipRules.Describe(g, 11, 10), "兄");
            ExpectTerm("亲等·传侄", KinshipRules.Describe(g, 10, 110), "侄");
            ExpectTerm("亲等·堂兄继位", KinshipRules.Describe(g, 10, 20), "堂兄");
            ExpectTerm("亲等·父辈伯父", KinshipRules.Describe(g, 10, 3), "伯父");
            ExpectTerm("亲等·祖辈伯叔祖", KinshipRules.Describe(g, 10, 4), "伯叔祖");
            ExpectTerm("亲等·从堂（同曾祖）", KinshipRules.Describe(g, 10, 30), "从堂弟");
            ExpectTerm("亲等·族亲", KinshipRules.Describe(g, 100, 301), "族兄");
            ExpectTerm("亲等·五服外", KinshipRules.Describe(g, 1000, 3011), "五服外族亲");
            ExpectTerm("亲等·母系表亲", KinshipRules.Describe(g, 10, 60), "表兄");
            ExpectTerm("亲等·无共同祖先", KinshipRules.Describe(g, 10, 9000), "无共同祖先");

            // 姑表：292 的父亲 56 与 424 的母亲 57 是兄妹。称谓是「表弟」，
            // 档位也必须写「表」；旧版只看代数，会同时输出「表弟（族亲·堂）」。
            KinshipResult crossCousin = KinshipRules.Describe(BuildCrossCousinTree(), 292L, 424L);
            ExpectTerm("亲等·姑表弟", crossCousin, "表弟");
            Check("亲等·姑表档位写表", crossCousin.tier == "族亲·表");
            Check("亲等·堂亲档位写堂", KinshipRules.Describe(g, 10, 20).tier == "族亲·堂");
            Check("亲等·姨表档位写表", KinshipRules.Describe(g, 10, 60).tier == "族亲·表");
            Check("亲等·从堂档位", KinshipRules.Describe(g, 10, 30).tier == "族亲·从堂");

            Check("亲等·直系标记", KinshipRules.Describe(g, 10, 100).direct);
            Check("亲等·堂亲不算直系", !KinshipRules.Describe(g, 10, 20).direct);

            // 档位不能只靠「是不是子/孙」二分：兄终弟及是宗法内的正常继承，不是断代
            Check("亲等·弟属同辈", KinshipRules.Describe(g, 10, 11).degree == KinDegree.Sibling);
            Check("亲等·侄属旁支", KinshipRules.Describe(g, 10, 110).degree == KinDegree.Collateral);
            Check("亲等·堂亲属旁支", KinshipRules.Describe(g, 10, 20).degree == KinDegree.Collateral);
            Check("亲等·无血缘属改朝", KinshipRules.Describe(g, 10, 9000).degree == KinDegree.Unrelated);

            // 父传子时共祖就是前任本人：注文留空（关系词已经写明父子），
            // fromPath 为空，toPath 必须从共祖向下写成「前任 → 继任者」。
            KinshipResult child = KinshipRules.Describe(g, 10, 100);
            Check("亲等·父传子不算母系", !child.note.Contains("母系"));
            Check("亲等·共祖为本人时路径留空", child.fromPath.Length == 0);
            Check("亲等·直系注文留空", child.note.Length == 0);
            Check("亲等·直系路径从共祖向下", child.toPath.Length > 0 && child.toPath.Contains("→"));

            KinshipResult far = KinshipRules.Describe(g, 10, 20);
            Check("亲等·共祖落在祖父", far.lcaId == 1L && far.fromDistance == 2 && far.toDistance == 2);

            KinshipResult missing = KinshipRules.Describe(g, 10, 77777);
            Check("亲等·缺快照不误判", !missing.known && !missing.related);

            KinshipResult first = KinshipRules.Describe(g, -1L, 10);
            Check("亲等·首任无前任", !first.known && first.note.Contains("首任"));

            // 出生年未知时不能瞎猜长幼，退回中性称谓
            KinGraph blank = BuildKinshipTree();
            Node(blank, 11, 2, -1, KinNode.UNKNOWN_BIRTH, "徐叔齐");
            ExpectTerm("亲等·长幼未知", KinshipRules.Describe(blank, 10, 11), "兄弟");
        }

        private static KinGraph BuildCrossCousinTree()
        {
            KinGraph g = new KinGraph();
            Node(g, 5, -1, -1, -17, "瞿且锋");
            Node(g, 56, 5, -1, 4, "瞿已坚");
            Node(g, 57, 5, -1, 4, "瞿追汜", true);
            Node(g, 292, 56, -1, 30, "瞿幕");
            Node(g, 424, -1, 57, 42, "瞿玉可");
            return g;
        }

        private static KinGraph BuildKinshipTree()
        {
            KinGraph g = new KinGraph();

            Node(g, 0, -1, -1, -20, "徐肇");
            Node(g, 1, 0, -1, 0, "徐子安");
            Node(g, 4, 0, -1, 4, "徐子期");

            Node(g, 2, 1, -1, 20, "徐伯禽");
            Node(g, 3, 1, -1, 24, "徐仲雍");
            Node(g, 5, 4, -1, 26, "徐季孙");

            Node(g, 10, 2, 50, 44, "徐承业");
            Node(g, 11, 2, 50, 48, "徐叔齐");
            Node(g, 20, 3, -1, 42, "徐季札");
            Node(g, 30, 5, -1, 46, "徐子游");

            // 母系支：承业的母亲 50，与 51 同为 500 之女；51 之子 60
            Node(g, 500, -1, -1, 10, "外祖");
            Node(g, 50, 500, -1, 16, "徐母", true);
            Node(g, 51, 500, -1, 18, "姨母", true);
            Node(g, 60, -1, 51, 40, "徐表");

            Node(g, 100, 10, -1, 66, "徐元");
            Node(g, 110, 11, -1, 70, "徐无咎");
            Node(g, 200, 20, -1, 64, "徐孙");
            Node(g, 301, 30, -1, 64, "徐再从");
            Node(g, 3011, 301, -1, 92, "徐五服");
            Node(g, 1000, 100, -1, 92, "徐来孙");

            Node(g, 9000, -1, -1, 40, "外人");

            return g;
        }

        private static void Node(KinGraph pGraph, long pId, long pFather, long pMother,
                                 int pBirth, string pName, bool pFemale = false)
        {
            pGraph.Set(new KinNode
            {
                id = pId,
                father = pFather,
                mother = pMother,
                female = pFemale,
                birth = pBirth,
                generation = 0,
                name = pName
            });
        }

        private static void ExpectTerm(string pName, KinshipResult pResult, string pExpected)
        {
            if (pResult.term == pExpected)
            {
                _passed++;
                if (_verbose) Console.WriteLine($"  ok   {pName} → {pResult.term}");
                return;
            }

            Fail($"{pName}: 期望「{pExpected}」，实际「{pResult.term}」（共祖 {pResult.lcaName}，{pResult.fromDistance}/{pResult.toDistance}）");
        }
    }
}
