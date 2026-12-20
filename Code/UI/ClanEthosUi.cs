using System;
using System.Globalization;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 氏族家风 UI 只读呈现收口（F5 Wave 2 · UI 3.4 净面石板体系）：
    /// 统一家风名称（复用后端 trait_cn_ethos_*）、克制语义色（全取自 UiPalette）
    /// 与定风/百年更易/四轨现分摘要文案，避免档案窗、世系窄栏与往昔氏族目录三处重复拼接。
    ///
    /// 严格只读：不触碰账本写入接口，不在列表循环触发任何全表扫描。
    /// </summary>
    internal static class ClanEthosUi
    {
        internal static bool HasEthos(string pEthosId)
        {
            return TraitIds.IsEthos(pEthosId);
        }

        internal static string LabelText()
        {
            return L("cn_clan_stat_ethos", "家风");
        }

        internal static string ArchiveLabelText()
        {
            return L("cn_clan_archive_ethos_label", "氏族家风");
        }

        internal static string UnformedText()
        {
            return L("cn_ethos_unformed", "未成");
        }

        internal static string UnformedHintText()
        {
            return L("cn_ethos_unformed_hint", "尚待百年事迹凝结");
        }

        internal static string NoRecordText()
        {
            return L("cn_ethos_no_record", "账本未载本族家风");
        }

        /// <summary>家风全名：直接复用后端已落盘的 trait_cn_ethos_* 双语键。</summary>
        internal static string Name(string pEthosId)
        {
            if (!TraitIds.IsEthos(pEthosId)) return string.Empty;
            string fallback;
            switch (pEthosId)
            {
                case TraitIds.ETHOS_MARTIAL: fallback = "将门世家"; break;
                case TraitIds.ETHOS_SCHOLAR: fallback = "诗礼传家"; break;
                case TraitIds.ETHOS_CIVIC: fallback = "循吏门庭"; break;
                case TraitIds.ETHOS_WARLORD: fallback = "枭雄巨室"; break;
                default: return string.Empty;
            }
            return UiKit.Localize("trait_" + pEthosId, fallback);
        }

        /// <summary>双字简称：用于窄栏「易自XX」与目录宽窗极窄时的徽章降级。</summary>
        internal static string ShortName(string pEthosId)
        {
            switch (pEthosId)
            {
                case TraitIds.ETHOS_MARTIAL: return L("cn_ethos_short_martial", "将门");
                case TraitIds.ETHOS_SCHOLAR: return L("cn_ethos_short_scholar", "诗礼");
                case TraitIds.ETHOS_CIVIC: return L("cn_ethos_short_civic", "循吏");
                case TraitIds.ETHOS_WARLORD: return L("cn_ethos_short_warlord", "枭雄");
                default: return string.Empty;
            }
        }

        /// <summary>四家风克制语义色（全部取自 UiPalette 既有 3.4 净面令牌，不自造裸色）。</summary>
        internal static string Explanation(string ethos)
        {
            switch (ethos)
            {
                case TraitIds.ETHOS_CIVIC: return L("cn_clan_ethos_civic", "家风源于历任太守的治绩。");
                case TraitIds.ETHOS_MARTIAL: return L("cn_clan_ethos_martial", "任将、征战与守城之功传为家风。");
                case TraitIds.ETHOS_SCHOLAR: return L("cn_clan_ethos_scholar", "著书与文治之功传为家风。");
                case TraitIds.ETHOS_WARLORD: return L("cn_clan_ethos_warlord", "起兵、争位与开国的经历影响家风。");
                default: return string.Empty;
            }
        }

        internal static Color Accent(string pEthosId)
        {
            switch (pEthosId)
            {
                case TraitIds.ETHOS_MARTIAL: return UiPalette.MartialInk;
                case TraitIds.ETHOS_SCHOLAR: return UiPalette.CivilInk;
                case TraitIds.ETHOS_CIVIC: return UiPalette.SlabAlive;
                case TraitIds.ETHOS_WARLORD: return UiPalette.BronzeHi;
                default: return UiPalette.SlabInkFaint;
            }
        }

        /// <summary>首次成风年份（第 0 年合法，哨兵 -1 返回空串）。</summary>
        internal static string FormedYearText(int pEthosYear)
        {
            if (pEthosYear < 0) return string.Empty;
            return string.Format(L("cn_ethos_formed_year", "第 {0} 年成风"), pEthosYear);
        }

        /// <summary>百年更易沿革副行；未更易返回空串。</summary>
        internal static string ShiftNote(string pPrevEthos, int pShiftedYear)
        {
            if (!TraitIds.IsEthos(pPrevEthos)) return string.Empty;
            string prevName = Name(pPrevEthos);
            if (pShiftedYear >= 0)
                return string.Format(L("cn_ethos_shifted_note", "原为{0} · 第 {1} 年易风"), prevName, pShiftedYear);
            return string.Format(L("cn_ethos_shifted_no_year", "原为{0}（曾易风）"), prevName);
        }

        /// <summary>268px 窄栏单行统计值：未成写「未成」，已成带定风年或简明易风来源。</summary>
        internal static string CompactStatValue(string pEthos, int pEthosYear, string pPrevEthos)
        {
            if (!TraitIds.IsEthos(pEthos)) return UnformedText();
            string name = Name(pEthos);
            if (TraitIds.IsEthos(pPrevEthos))
                return string.Format(L("cn_ethos_compact_shifted", "{0} · 易自{1}"), name, ShortName(pPrevEthos));
            if (pEthosYear >= 0)
                return string.Format(L("cn_ethos_compact_year", "{0} · {1} 年"), name, pEthosYear);
            return name;
        }

        /// <summary>一行克制史实摘要：四轨现分与有效累计著书数。</summary>
        internal static string FactsDigest(ClanEthosSummary pSummary)
        {
            int books = pSummary.booksAuthored > 0 ? pSummary.booksAuthored : 0;
            string digest = string.Format(
                L("cn_ethos_facts_digest", "将门 {0} · 诗礼 {1} · 循吏 {2} · 枭雄 {3} · 著书 {4} 卷"),
                FormatScore(pSummary.martialScore),
                FormatScore(pSummary.scholarScore),
                FormatScore(pSummary.civicScore),
                FormatScore(pSummary.warlordScore),
                books);
            if (pSummary.bookAuthors > 0 || pSummary.culturalGenerations > 0)
                digest += "\n" + CareerHistoryText29.Format("ethos_books", "有据著者{0}人，著述{1}代，文教事迹见{2}代。",
                    pSummary.bookAuthors, pSummary.bookGenerations, pSummary.culturalGenerations);
            return digest;
        }

        /// <summary>窄栏「家风」行的悬停与触控详情文案。</summary>
        internal static void BuildTooltip(bool pHasSummary, ClanEthosSummary pSummary,
                                          out string pTitle, out string pBody)
        {
            if (!pHasSummary)
            {
                pTitle = LabelText();
                pBody = NoRecordText();
                return;
            }

            if (TraitIds.IsEthos(pSummary.ethos))
            {
                pTitle = LabelText() + " · " + Name(pSummary.ethos);
                string formed = FormedYearText(pSummary.ethosYear);
                string shifted = ShiftNote(pSummary.prevEthos, pSummary.ethosShiftedYear);
                string digest = FactsDigest(pSummary);
                string body = formed;
                if (!string.IsNullOrEmpty(shifted))
                    body = string.IsNullOrEmpty(body) ? shifted : body + "\n" + shifted;
                pBody = string.IsNullOrEmpty(body) ? digest : body + "\n" + digest;
                return;
            }

            pTitle = LabelText() + " · " + UnformedText();
            pBody = UnformedHintText() + "\n" + FactsDigest(pSummary);
        }

        private static string FormatScore(double pScore)
        {
            if (double.IsNaN(pScore) || double.IsInfinity(pScore) || pScore <= 0.0) return "0";
            double rounded = Math.Round(pScore, 1, MidpointRounding.AwayFromZero);
            double whole = Math.Truncate(rounded);
            if (Math.Abs(rounded - whole) < 0.05)
                return ((long)whole).ToString(CultureInfo.InvariantCulture);
            return rounded.ToString("0.0", CultureInfo.InvariantCulture);
        }

        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
