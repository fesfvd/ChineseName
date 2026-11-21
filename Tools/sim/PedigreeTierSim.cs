using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    /// <summary>
    /// 门第分档推演（分则 T5）：只测 PedigreeTierCore 的判定次序与阈值边界，
    /// 外加历史峰值回放（2026-11-20 统计行口径：最高档 + 首次达成年）。
    /// 不测账本聚合与年度对账时机（那两处靠实机与 run-checks 守）。
    /// </summary>
    internal static partial class Program
    {
        private static void RunPedigreeTier()
        {
            NoRecordMeansNone();
            IncumbentGovernorIsHumble();
            ThresholdsAreExact();
            IncumbentOutranksCumulative();
            FallFromGraceDropsTier();
            NegativeCountsAreSentinel();
            TraitIdsFollowTiers();
            PeakReplay();
        }

        private static void NoRecordMeansNone()
        {
            Check("门第·无政绩无现任不入档", PedigreeTierCore.Compute(0, 0, false, false) == PedigreeTierCore.None);
        }

        private static void IncumbentGovernorIsHumble()
        {
            Check("门第·现任太守即入微", PedigreeTierCore.Compute(0, 0, false, true) == PedigreeTierCore.Humble);
        }

        private static void ThresholdsAreExact()
        {
            Check("门第·一任太守为微", PedigreeTierCore.Compute(0, 1, false, false) == PedigreeTierCore.Humble);
            Check("门第·两任太守仍为微", PedigreeTierCore.Compute(0, 2, false, false) == PedigreeTierCore.Humble);
            Check("门第·三任太守为望", PedigreeTierCore.Compute(0, 3, false, false) == PedigreeTierCore.Noted);
            Check("门第·一世人王为望", PedigreeTierCore.Compute(1, 0, false, false) == PedigreeTierCore.Noted);
            Check("门第·两世人王为卿", PedigreeTierCore.Compute(2, 0, false, false) == PedigreeTierCore.Minister);
        }

        private static void IncumbentOutranksCumulative()
        {
            Check("门第·现任皇家兼两世人王为天潢",
                PedigreeTierCore.Compute(2, 0, true, false) == PedigreeTierCore.Royal);
            // 现任皇家只是进天潢的必要条件之一：累计不够仍按累计档算（T5.3）。
            Check("门第·现任皇家但只一世人王仍为望",
                PedigreeTierCore.Compute(1, 0, true, false) == PedigreeTierCore.Noted);
            Check("门第·现任皇家且无政绩不入档",
                PedigreeTierCore.Compute(0, 0, true, false) == PedigreeTierCore.None);
        }

        private static void FallFromGraceDropsTier()
        {
            int before = PedigreeTierCore.Compute(2, 0, true, false);
            int after = PedigreeTierCore.Compute(2, 0, false, false);
            Check("门第·失位降回累计档", before == PedigreeTierCore.Royal && after == PedigreeTierCore.Minister);
        }

        private static void NegativeCountsAreSentinel()
        {
            Check("门第·负数计数按零处理", PedigreeTierCore.Compute(-1, -1, false, false) == PedigreeTierCore.None);
        }

        private static void TraitIdsFollowTiers()
        {
            Check("门第·none 不授特质", PedigreeTierCore.TraitIdOf(PedigreeTierCore.None) == null);
            Check("门第·四档各有其特质",
                PedigreeTierCore.TraitIdOf(PedigreeTierCore.Humble) == Chinese_Name.constants.TraitIds.TIER_HUMBLE &&
                PedigreeTierCore.TraitIdOf(PedigreeTierCore.Noted) == Chinese_Name.constants.TraitIds.TIER_NOTED &&
                PedigreeTierCore.TraitIdOf(PedigreeTierCore.Minister) == Chinese_Name.constants.TraitIds.TIER_MINISTER &&
                PedigreeTierCore.TraitIdOf(PedigreeTierCore.Royal) == Chinese_Name.constants.TraitIds.TIER_ROYAL);
        }

        /// <summary>
        /// 峰值回放（PedigreeTierCore.Peak）：按年累计任职事件取最高档与首次达成年。
        /// 阈值口径：守 1 入微、守 3 入望、君 1 入望、君 2 入卿、君 2 兼现任皇家入天潢。
        /// </summary>
        private static void PeakReplay()
        {
            int tier;
            int year;
            List<PedigreeEvent> events = new List<PedigreeEvent>();
            Check("峰值·空表与空清单不回放",
                  !PedigreeTierCore.Peak(null, out tier, out year) &&
                  !PedigreeTierCore.Peak(events, out tier, out year) &&
                  tier == PedigreeTierCore.None && year == -1);

            events = new List<PedigreeEvent> { new PedigreeEvent(100, false) };
            Check("峰值·一守入微记当年",
                  PedigreeTierCore.Peak(events, out tier, out year) &&
                  tier == PedigreeTierCore.Humble && year == 100);

            events = new List<PedigreeEvent> { new PedigreeEvent(150, true) };
            Check("峰值·单君入望（就任即现任皇家，但累计不足天潢）",
                  PedigreeTierCore.Peak(events, out tier, out year) &&
                  tier == PedigreeTierCore.Noted && year == 150);

            events = new List<PedigreeEvent>
            {
                new PedigreeEvent(150, true), new PedigreeEvent(200, true)
            };
            Check("峰值·两任入天潢记第二年",
                  PedigreeTierCore.Peak(events, out tier, out year) &&
                  tier == PedigreeTierCore.Royal && year == 200);

            events = new List<PedigreeEvent>
            {
                new PedigreeEvent(100, false), new PedigreeEvent(150, false), new PedigreeEvent(200, false)
            };
            Check("峰值·三守入望记第三年",
                  PedigreeTierCore.Peak(events, out tier, out year) &&
                  tier == PedigreeTierCore.Noted && year == 200);

            events = new List<PedigreeEvent>
            {
                new PedigreeEvent(100, false), new PedigreeEvent(150, false)
            };
            Check("峰值·档位并列保留首达年",
                  PedigreeTierCore.Peak(events, out tier, out year) &&
                  tier == PedigreeTierCore.Humble && year == 100);

            events = new List<PedigreeEvent>
            {
                new PedigreeEvent(100, true), new PedigreeEvent(100, false)
            };
            Check("峰值·同年先君后守（人王事件先进累计）",
                  PedigreeTierCore.Peak(events, out tier, out year) &&
                  tier == PedigreeTierCore.Noted && year == 100);

            events = new List<PedigreeEvent>
            {
                new PedigreeEvent(120, true), new PedigreeEvent(160, true), new PedigreeEvent(200, false)
            };
            Check("峰值·天潢是历史峰值，后续事件不回退",
                  PedigreeTierCore.Peak(events, out tier, out year) &&
                  tier == PedigreeTierCore.Royal && year == 160);

            // 乱序输入：回放自己按年排序，结果与顺序无关。
            events = new List<PedigreeEvent>
            {
                new PedigreeEvent(200, true), new PedigreeEvent(150, true)
            };
            Check("峰值·乱序输入按年重排",
                  PedigreeTierCore.Peak(events, out tier, out year) &&
                  tier == PedigreeTierCore.Royal && year == 200);
        }
    }
}
