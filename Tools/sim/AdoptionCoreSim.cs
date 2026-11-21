using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunAdoptionCore()
        {
            Console.WriteLine();
            Console.WriteLine("== 入继与承嗣候补（宪法 6.6 / 8.5.14，v1.41） ==");

            AdoptionGenerationStaysWithinOneStep();
            AdoptionEligibilityRejectsEachClause();
            AdoptionPickOrdersBySourceThenDistance();
            AdoptionHouseAndHeirLine();
            AdoptionProtectionStopsAtHardLimit();
        }

        /// <summary>昭穆相当 = 恰好前任的下一世（嗣子辈）；同世是兄终弟及、更低是孙继祖，都不许（6.6.3）。</summary>
        private static void AdoptionGenerationStaysWithinOneStep()
        {
            Check("昭穆：低一世（嗣子辈）相当", AdoptionCore.IsAdoptiveGeneration(6, 5));
            Check("昭穆：同世（兄终弟及）不许", !AdoptionCore.IsAdoptiveGeneration(5, 5));
            Check("昭穆：高一世（叔辈）不许", !AdoptionCore.IsAdoptiveGeneration(4, 5));
            Check("昭穆：低两世（孙辈）不许", !AdoptionCore.IsAdoptiveGeneration(7, 5));
            Check("昭穆：世次不可考不许", !AdoptionCore.IsAdoptiveGeneration(0, 5));
            Check("昭穆：前任不可考不许", !AdoptionCore.IsAdoptiveGeneration(5, 0));
        }

        /// <summary>资格判定逐条：任一条不过就不入继（6.6.3）。</summary>
        private static void AdoptionEligibilityRejectsEachClause()
        {
            string reason;
            Check("资格：合格者通过",
                AdoptionCore.Eligible(Adopt(1, 6), 5, HeirGenderMode.Male, out reason));
            ReasonIs("资格：合格无原因", reason, string.Empty);

            Check("资格：已故不许",
                !AdoptionCore.Eligible(Adopt(1, 6, alive: false), 5, HeirGenderMode.Male, out reason));
            ReasonIs("资格：已故原因", reason, "已故");

            Check("资格：未成年不许",
                !AdoptionCore.Eligible(Adopt(1, 6, adult: false), 5, HeirGenderMode.Male, out reason));
            ReasonIs("资格：未成年原因", reason, "未成年");

            Check("资格：父系不收女性",
                !AdoptionCore.Eligible(Adopt(1, 6, female: true), 5, HeirGenderMode.Male, out reason));
            ReasonIs("资格：性别原因", reason, "性别不合宗祧法度");

            Check("资格：母系不收男性",
                !AdoptionCore.Eligible(Adopt(1, 6), 5, HeirGenderMode.Female, out reason));

            Check("资格：平权不限性别",
                AdoptionCore.Eligible(Adopt(1, 6, female: true), 5, HeirGenderMode.Equal, out reason));

            Check("资格：前任世次不可考不许",
                !AdoptionCore.Eligible(Adopt(1, 6), 0, HeirGenderMode.Male, out reason));
            ReasonIs("资格：世次原因", reason, "前任宗子世次不可考");

            Check("资格：候选人世次不可考不许",
                !AdoptionCore.Eligible(Adopt(1, 0), 5, HeirGenderMode.Male, out reason));
            ReasonIs("资格：候选人世次原因", reason, "昭穆不相当");

            Check("资格：无可证共同祖先不许",
                !AdoptionCore.Eligible(Adopt(1, 6, commonAncestor: false), 5, HeirGenderMode.Male, out reason));
            ReasonIs("资格：共同祖先原因", reason, "与大宗无可证共同祖先");

            Check("资格：昭穆不相当不许",
                !AdoptionCore.Eligible(Adopt(1, 8), 5, HeirGenderMode.Male, out reason));
            ReasonIs("资格：昭穆原因", reason, "昭穆不相当");

            Check("资格：所出小宗的现任宗子不许",
                !AdoptionCore.Eligible(Adopt(1, 6, sourceChief: true), 5, HeirGenderMode.Male, out reason));
            ReasonIs("资格：现任宗子原因", reason, "所出小宗的现任宗子");

            Check("资格：本生父唯一男嗣不许",
                !AdoptionCore.Eligible(Adopt(1, 6, soleSon: true), 5, HeirGenderMode.Male, out reason));
            ReasonIs("资格：独子原因", reason, "本生父唯一男嗣");
        }

        /// <summary>排序（6.6.5）：来源档 → 证明距离 → 出生序 → 年长 → id 小；候选一律是前任下一世。</summary>
        private static void AdoptionPickOrdersBySourceThenDistance()
        {
            // 直系小宗永远压过根宗其他支，哪怕其他支更年长、更近。
            List<AdoptionCandidate> pool = new List<AdoptionCandidate>
            {
                Adopt(90, 6, age: 70, distance: 2),
                Adopt(91, 6, age: 20, sourceRank: AdoptionCore.SOURCE_DIRECT_BRANCH)
            };
            Expect("入继：直系小宗先于根宗远支", AdoptionCore.PickBest(pool, 5, HeirGenderMode.Male), 91);

            // 同档：证明距离近的先。
            pool = new List<AdoptionCandidate>
            {
                Adopt(90, 6, age: 60, distance: 6),
                Adopt(91, 6, age: 20, distance: 2)
            };
            Expect("入继：同档先取证明更近者", AdoptionCore.PickBest(pool, 5, HeirGenderMode.Male), 91);

            // 同档同距离：出生序小的先（兄先于弟）。
            pool = new List<AdoptionCandidate>
            {
                Adopt(90, 6, age: 60, distance: 2, birthOrder: 2),
                Adopt(91, 6, age: 20, distance: 2, birthOrder: 1)
            };
            Expect("入继：争位取出生序在前者", AdoptionCore.PickBest(pool, 5, HeirGenderMode.Male), 91);

            // 同档同距离同序：年长的先。
            pool = new List<AdoptionCandidate>
            {
                Adopt(90, 6, age: 40, distance: 2, birthOrder: 1),
                Adopt(91, 6, age: 20, distance: 2, birthOrder: 1)
            };
            Expect("入继：其余同分取年长者", AdoptionCore.PickBest(pool, 5, HeirGenderMode.Male), 90);

            // 全同：id 小者先（确定性）。
            pool = new List<AdoptionCandidate>
            {
                Adopt(92, 6, age: 40, distance: 2, birthOrder: 1),
                Adopt(91, 6, age: 40, distance: 2, birthOrder: 1)
            };
            Expect("入继：其余全同取 id 小者", AdoptionCore.PickBest(pool, 5, HeirGenderMode.Male), 91);

            // 同族里只有同辈（兄终弟及）与更远辈分时不算合格，返回 -1 交摄理（6.4）。
            pool = new List<AdoptionCandidate> { Adopt(1, 5), Adopt(2, 8) };
            Expect("入继：只余同辈与孙辈返回 -1", AdoptionCore.PickBest(pool, 5, HeirGenderMode.Male), -1);

            Expect("入继：空池返回 -1",
                AdoptionCore.PickBest(new List<AdoptionCandidate>(), 5, HeirGenderMode.Male), -1);
        }

        /// <summary>房祖与房内世次（8.5.15）与承嗣线 L(r)（8.5.14，v1.42 收窄）。</summary>
        private static void AdoptionHouseAndHeirLine()
        {
            int index;
            int generation;

            // 房祖本人：D=1 → 第一世。别子之子：D=2 → 二世家。
            Check("房祖：本人为第一世",
                AdoptionCore.ResolveHouse(3, 1, out index, out generation) && index == 3 &&
                generation == 1);
            Check("房祖：别子之子为二世家",
                AdoptionCore.ResolveHouse(2, 2, out index, out generation) && index == 1 &&
                generation == 2);

            // save4 的 101 族形状：距始祖 14 边、距宗子 12 边 → 房祖在第 3 条边、候选 12 世。
            Check("房祖：101 族形状（Q=14,D=12）",
                AdoptionCore.ResolveHouse(14, 12, out index, out generation) && index == 3 &&
                generation == 12);

            // 换轴的设计事实：非本房（共同祖先即始祖）时 D=Q，比旧轴晚一代。
            Check("房祖：非本房晚一代（Q=D=4 → 四世）",
                AdoptionCore.ResolveHouse(4, 4, out index, out generation) && index == 1 &&
                generation == 4);

            // 算不出即房祖不可考：候选即宗子、或两证明不自洽。
            Check("房祖：候选即宗子算不出", !AdoptionCore.ResolveHouse(9, 0, out index, out generation));
            Check("房祖：证明不自洽算不出", !AdoptionCore.ResolveHouse(3, 5, out index, out generation));
            // D > Q：共同祖先在始祖之上（入继 / 归宗来的宗子）。此处算不出房祖，生产层
            // （PatriarchalSystem.BuildSplitRequest）据此显式退回旧轴「距始祖」，不锁族也不猜房祖。
            Check("房祖：共同祖先在始祖之上算不出", !AdoptionCore.ResolveHouse(6, 9, out index, out generation));

            // L(r)：r 本人、宗子到 r 的路径、r 的合法后代都算；旁支不算。
            long[] path = { 6025L, 1L, 6026L, 6592L };
            Check("承嗣线：第一顺位本人", AdoptionCore.IsOnHeirLine(6592L, 6592L, path, false));
            Check("承嗣线：宗子到 r 的路径（共同祖先）",
                AdoptionCore.IsOnHeirLine(1L, 6592L, path, false));
            Check("承嗣线：r 的合法后代（7361）",
                AdoptionCore.IsOnHeirLine(7361L, 6592L, path, true));
            Check("承嗣线：同房旁支不在线上",
                !AdoptionCore.IsOnHeirLine(7000L, 6592L, path, false));
            Check("承嗣线：无第一顺位不保护",
                !AdoptionCore.IsOnHeirLine(7000L, -1L, null, false));
        }

        /// <summary>保护到硬保险丝整体失效（8.5.14），否则大宗永远分不出小宗。</summary>
        private static void AdoptionProtectionStopsAtHardLimit()
        {
            Check("保护：开关关闭即失效", !AdoptionCore.ProtectionActive(false, 1, 100));
            Check("保护：硬线以下生效", AdoptionCore.ProtectionActive(true, 99, 100));
            Check("保护：到硬线失效", !AdoptionCore.ProtectionActive(true, 100, 100));
            Check("保护：硬线以上失效", !AdoptionCore.ProtectionActive(true, 101, 100));
            Check("保护：无上限（软水位 0）恒生效", AdoptionCore.ProtectionActive(true, 5000, 0));
        }

        private static void ReasonIs(string pName, string pActual, string pExpected)
        {
            Check(pName + "（实得 " + (pActual ?? "null") + "）", pActual == pExpected);
        }
        private static AdoptionCandidate Adopt(long pId, int pGeneration, bool alive = true,
            bool adult = true, bool female = false, bool sourceChief = false, bool soleSon = false,
            bool commonAncestor = true, int upDepth = 0, int downDepth = 0, int birthOrder = 1,
            int age = 30, int sourceRank = AdoptionCore.SOURCE_ROOT_CLAN, int distance = -1)
        {
            if (distance >= 0)
            {
                upDepth = 0;
                downDepth = distance;
            }
            return new AdoptionCandidate
            {
                id = pId,
                alive = alive,
                adult = adult,
                female = female,
                isSourceChief = sourceChief,
                isSoleSon = soleSon,
                hasCommonAncestor = commonAncestor,
                generation = pGeneration,
                upDepth = upDepth,
                downDepth = downDepth,
                birthOrder = birthOrder,
                age = age,
                sourceRank = sourceRank
            };
        }
    }
}
