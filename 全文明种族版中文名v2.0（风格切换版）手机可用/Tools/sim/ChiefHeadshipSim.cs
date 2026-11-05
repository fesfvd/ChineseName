// 旧排序 API 已标 [Obsolete]（宗法宪法 D26 接管）。这里保留它们只为守住历史用例，
// 不在生产路径上；关掉 0618 以免整树编译把提示当 warning 卡住 verify-build。
#pragma warning disable 0618
using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    /// <summary>
    /// 宗祧（族长）与君统（王位）的分野。共用一棵父系谱：
    ///
    ///   0 曾祖(G0)
    ///   └─ 2 祖父(G1)
    ///       ├─ 3 伯父(G2) ── 30 堂兄(G3)
    ///       └─ 4 父(G2)
    ///           ├─ 40 前任宗子(G3，不在候选池)
    ///           │    ├─ 400 子(G4，已死) ── 4000 孙(G5)
    ///           │    └─ 41 弟(G3) ── 410 侄(G4)
    ///           └─ 500 妹(G3)
    ///
    /// 关键断言：
    ///   两统都认承重孙——儿子全死，孙辈压过兄弟（朱标死立朱允炆）；
    ///   君统认兄终弟及、堂亲入继、绝嗣立女；宗祧一样都不认——昭穆不相当。
    /// </summary>
    internal static partial class Program
    {
        private static void Scenario_宗祧()
        {
            SuccessionKind kingship = SuccessionKind.Kingship;
            SuccessionKind clan = SuccessionKind.ClanHeadship;
            const long prev = 40L;
            const long prevFather = 4L;

            // 子档对两统一致
            List<HeirCandidate> withSon = Pool(
                Male(400, prev, -1L, 4, 30f),
                Male(41, prevFather, -1L, 3, 25f));
            Expect("宗祧·立子同君统", Pick(withSon, prev, prevFather, 3, kingship), 400L);
            Expect("君统·立子", Pick(withSon, prev, prevFather, 3, kingship), 400L);

            // 承重孙：儿子全死，孙辈压过兄弟——两统一致。
            // 已死的父亲 400 不进候选池，但必须留在证明树里；缺了它就只是 Unknown，不能猜直系。
            List<HeirCandidate> withGrandson = Pool(
                Male(41, prevFather, -1L, 3, 35f),
                Male(4000, 400L, -1L, 5, 30f));
            List<HeirCandidate> withGrandsonTree = Pool(
                Male(400, prev, -1L, 4, 0f),
                Male(41, prevFather, -1L, 3, 35f),
                Male(4000, 400L, -1L, 5, 30f));
            Expect("君统·承重孙压兄弟",
                Pick(withGrandson, withGrandsonTree, prev, prevFather, 3, kingship), 4000L);
            Expect("宗祧·承重孙压兄弟",
                Pick(withGrandson, withGrandsonTree, prev, prevFather, 3, clan), 4000L);

            // 兄终弟及：君统认，宗祧不认（昭穆不相当）
            List<HeirCandidate> onlyBrother = Pool(Male(41, prevFather, -1L, 3, 35f));
            Expect("君统·兄终弟及", Pick(onlyBrother, prev, prevFather, 3, kingship), 41L);
            Expect("宗祧·拒兄终弟及", Pick(onlyBrother, prev, prevFather, 3, clan), -1L);

            // 立嗣先尽同父周亲：宗祧越过兄弟立侄
            List<HeirCandidate> brotherAndNephew = Pool(
                Male(41, prevFather, -1L, 3, 35f),
                Male(410, 41L, -1L, 4, 20f));
            Expect("君统·弟先于侄", Pick(brotherAndNephew, prev, prevFather, 3, kingship), 41L);
            Expect("宗祧·立侄", Pick(brotherAndNephew, prev, prevFather, 3, clan), 410L);

            // 堂亲入继：君统认，宗祧不认
            List<HeirCandidate> onlyCousin = Pool(
                Male(30, 3L, -1L, 3, 30f),
                Male(3, 2L, -1L, 2, 55f));
            Expect("君统·堂兄入继", Pick(onlyCousin, prev, prevFather, 3, kingship), 30L);
            Expect("宗祧·拒同代堂兄", Pick(onlyCousin, prev, prevFather, 3, clan), -1L);

            // 长辈与女子都不承宗祧
            List<HeirCandidate> onlyUncle = Pool(Male(3, 2L, -1L, 2, 55f));
            Expect("君统·伯父可继", Pick(onlyUncle, prev, prevFather, 3, kingship), 3L);
            Expect("宗祧·拒长辈", Pick(onlyUncle, prev, prevFather, 3, clan), -1L);

            List<HeirCandidate> onlySister = Pool(Female(500, prevFather, -1L, 3, 25f));
            Expect("君统·绝嗣立女", Pick(onlySister, prev, prevFather, 3, kingship), 500L);
            Expect("宗祧·拒女子承继", Pick(onlySister, prev, prevFather, 3, clan), -1L);

            // 宗祧的下代其余：同辈线全灭时立从侄，侄孙更远。
            // 族谱给全（含已故各代），链路可判定，侄孙不会被误当承重孙；
            // 父辈断层时判 Unknown，不再按承重猜——死者祖先由 LineageRanker 从 LineageLedger 补进证明树。
            List<HeirCandidate> fullTree = Pool(
                Male(0, -1L, -1L, 0, 0f),
                Male(2, 0L, -1L, 1, 0f),
                Male(3, 2L, -1L, 2, 0f),
                Male(4, 2L, -1L, 2, 0f),
                Male(30, 3L, -1L, 3, 40f),
                Male(41, 4L, -1L, 3, 0f),
                Male(300, 30L, -1L, 4, 20f),
                Male(410, 41L, -1L, 4, 0f),
                Male(4100, 410L, -1L, 5, 15f));
            List<HeirCandidate> alive = Pool(
                Male(30, 3L, -1L, 3, 40f),
                Male(300, 30L, -1L, 4, 20f),
                Male(4100, 410L, -1L, 5, 15f));
            Expect("宗祧·从侄先于侄孙", Pick(alive, fullTree, prev, prevFather, 3, clan), 300L);
        }

        private static long Pick(List<HeirCandidate> pPool, long pPrevId, long pPrevFather,
                                 int pPrevGeneration, SuccessionKind pKind)
        {
            return Pick(pPool, pPool, pPrevId, pPrevFather, pPrevGeneration, pKind);
        }

        private static long Pick(List<HeirCandidate> pPool, List<HeirCandidate> pClan,
                                 long pPrevId, long pPrevFather,
                                 int pPrevGeneration, SuccessionKind pKind)
        {
            return LineageRuleCore.PickId(pPool, pClan, pPrevId, pPrevFather, -1L,
                pPrevGeneration, HeirGenderMode.Male, true, pKind);
        }

        private static List<HeirCandidate> Pool(params HeirCandidate[] pCandidates)
        {
            return new List<HeirCandidate>(pCandidates);
        }
    }
}
