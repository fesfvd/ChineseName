#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.ui.kit;

namespace LedgerSim;

/// <summary>
/// 单行文本的宽度估算与降级（D70）。
///
/// 传承核查的帝系列在 268 宽栏里只有 100 出头，古制称谓（庙号+谥号+姓名）根本放不下；
/// 之前用 Overflow，名字直接压到右对齐的「在位」上，实机拼出了「8伊」这种两列叠字。
/// 这里把「量宽 → 退简写 → 截断」的规则钉死，避免下次又靠肉眼调宽度。
/// </summary>
internal static partial class Program
{
    private static IEnumerable<(string Name, Action<string> Run)> TextFitCases()
    {
        yield return ("Text fit keeps the full text when it fits",
            TextFitKeepsFull);
        yield return ("Text fit falls back to the short form before truncating",
            TextFitShortFirst);
        yield return ("Text fit truncates with an ellipsis inside the width",
            TextFitTruncates);
        yield return ("Text fit measures CJK and ASCII differently",
            TextFitEstimates);
        yield return ("Text fit measures a supplementary character once",
            TextFitEstimatesSurrogatePair);
        yield return ("Text fit retains a complete surrogate pair at the truncation boundary",
            TextFitKeepsSurrogatePair);
        yield return ("Text fit removes a complete surrogate pair when it cannot fit",
            TextFitRemovesSurrogatePair);
        yield return ("Text fit keeps the first supplementary character in a narrow column",
            TextFitKeepsFirstSurrogatePair);
    }

    private static void TextFitKeepsFull(string folder)
    {
        // 「太祖武成王　伊宰同」在 9 号字下约 81 像素，95 的列宽放得下
        Equal("太祖武成王　伊宰同",
            UiTextFit.Fit("太祖武成王　伊宰同", "太祖武成王", 95f, 9f),
            "full text stays when it already fits");
    }

    private static void TextFitShortFirst(string folder)
    {
        // 带年号括注放不下，但不带年号的简写放得下：必须退简写，不能直接截断
        string full = "太祖武成王（安庆）　伊宰同";
        string shorter = "太祖武成王　伊宰同";
        Check(UiTextFit.Estimate(full, 9f) > 95f, "the full form really is too wide");
        Equal(shorter, UiTextFit.Fit(full, shorter, 95f, 9f),
            "the short form is preferred over an ellipsis");
    }

    private static void TextFitTruncates(string folder)
    {
        string full = "高祖昭皇帝（绍武）　梦高易";
        string fitted = UiTextFit.Fit(full, full, 60f, 9f);

        Check(fitted.EndsWith(UiTextFit.EllipsisMark, StringComparison.Ordinal),
            "an over-wide line ends with an ellipsis");
        Check(fitted.Length < full.Length, "an over-wide line really loses characters");
        Check(UiTextFit.Estimate(fitted, 9f) <= 60f, "the truncated line fits the column");
    }

    private static void TextFitEstimatesSurrogatePair(string folder)
    {
        Equal(9f, UiTextFit.Estimate("𠀀", 9f),
            "a supplementary CJK character is one font size wide");
        Equal(45f, UiTextFit.Estimate("甲乙𠀀丙丁", 9f),
            "a valid pair contributes once in mixed CJK text");
        Check(Math.Abs(UiTextFit.Estimate("A𠀀B", 9f) - 18.9f) < 0.01f,
            "ASCII width is unchanged beside a supplementary character");
        Equal("甲𠀀乙", UiTextFit.Fit("甲𠀀乙", null, 27f, 9f),
            "a full line that fits exactly needs no ellipsis");
    }

    private static void TextFitKeepsSurrogatePair(string folder)
    {
        string fitted = UiTextFit.Fit("甲乙𠀀丙丁", null, 40f, 9f);
        Equal("甲乙𠀀…", fitted,
            "truncation retains the whole pair that fits before the ellipsis");
        Check(UiTextFit.Estimate(fitted, 9f) <= 40f,
            "the retained supplementary character fits within the column");
    }

    private static void TextFitRemovesSurrogatePair(string folder)
    {
        Equal("甲乙…", UiTextFit.Fit("甲乙𠀀丙丁", null, 27f, 9f),
            "the whole pair is removed when the ellipsis leaves no room for it");
    }

    private static void TextFitKeepsFirstSurrogatePair(string folder)
    {
        Equal("𠀀…", UiTextFit.Fit("𠀀甲乙", null, 1f, 9f),
            "the existing minimum-one-character rule keeps a whole supplementary character");
    }

    private static void TextFitEstimates(string folder)
    {
        // 一个汉字按一个字号计，一个半角字符按 0.55 计：9 号字下「汉」=9、「ab」=9.9
        Equal(9f, UiTextFit.Estimate("汉", 9f), "one CJK glyph is one font size wide");
        // 0.55f * 9 在单精度下是 9.900001，不能拿等号比
        Check(Math.Abs(UiTextFit.Estimate("ab", 9f) - 9.9f) < 0.01f,
            "ASCII costs 0.55 of a glyph");
        Equal(0f, UiTextFit.Estimate(string.Empty, 9f), "empty text has no width");
    }
}
#endif
