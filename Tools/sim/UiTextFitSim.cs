using System;
using Chinese_Name.ui.kit;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 单行文本拟合是纯逻辑，可直接钉住。重点在 FitPrefix：帝系前缀
        /// （庙号 + 谥号 + 年号括注）是契约信息，宽度不够只能截姓名，不能退回去掉年号的短串。
        /// </summary>
        private static void RunUiTextFitScenarios()
        {
            const float F = 8f;

            Check("空串不计宽", UiTextFit.Estimate("", F) == 0f);
            Check("CJK 按整字宽计", UiTextFit.Estimate("太祖", F) == 16f);
            Check("半角按 0.55 倍计", Math.Abs(UiTextFit.Estimate("AB", F) - 8.8f) < 0.001f);
            Check("全角空格占一个字", UiTextFit.Estimate("　", F) == 8f);
            Check("字号非正时不计宽", UiTextFit.Estimate("太祖", 0f) == 0f);

            string full = "太祖武成王（建瑞）　阎念迅";
            Check("样本全串宽 104", Math.Abs(UiTextFit.Estimate(full, F) - 104f) < 0.001f);
            Check("样本前缀宽 72", Math.Abs(UiTextFit.Estimate("太祖武成王（建瑞）", F) - 72f) < 0.001f);
            Check("二代样本宽 88", Math.Abs(UiTextFit.Estimate("隋灵王（延平）　阎平奇", F) - 88f) < 0.001f);

            // Fit 的老语义不能动：其余十处调用方依赖「原文 → 备选 → 截断」。
            Check("Fit 放得下返回原文", UiTextFit.Fit("太祖", "太祖", 20f, F) == "太祖");
            Check("Fit 原文放不下时用备选",
                UiTextFit.Fit("太祖武成王（建瑞）　阎念迅", "太祖武成王", 100f, F) == "太祖武成王");
            Check("Fit 备选也放不下时截断",
                UiTextFit.Fit("太祖武成王", "太祖武成王", 32f, F) == "太祖武…");
            Check("Fit 宽度非正时返回原文",
                UiTextFit.Fit("太祖武成王", "短", 0f, F) == "太祖武成王");

            // 页签表宽 227 → 帝系列 109，两个样本都该整串显示（年号括注可见）。
            Check("宽 109 时开国先君整串显示", UiTextFit.FitPrefix("太祖武成王（建瑞）", "　", "阎念迅", 109f, F) == full);
            Check("宽 109 时二代整串显示",
                UiTextFit.FitPrefix("隋灵王（延平）", "　", "阎平奇", 109f, F) == "隋灵王（延平）　阎平奇");
            // 表宽 200 的窄档：前缀保住，只截姓名。
            Check("宽 82 时保住年号、截姓名",
                UiTextFit.FitPrefix("太祖武成王（建瑞）", "　", "阎念迅", 82f, F) == "太祖武成王（建瑞）");
            Check("宽 82 时二代截姓名留年号",
                UiTextFit.FitPrefix("隋灵王（延平）", "　", "阎平奇", 82f, F) == "隋灵王（延平）　阎…");
            Check("宽 100 时只留一个姓名首字",
                UiTextFit.FitPrefix("太祖武成王（建瑞）", "　", "阎念迅", 100f, F) == "太祖武成王（建瑞）　阎…");

            // 前缀本身超宽：单行截断兜底，不越过列宽（完整串仍在 tooltip）。
            string long_prefix = UiTextFit.FitPrefix("太宗文武圣明孝皇帝", "　", "阎念迅", 60f, F);
            Check("前缀超宽时单行截断", long_prefix == "太宗文武圣明…");
            Check("前缀超宽不越列宽", UiTextFit.Estimate(long_prefix, F) <= 60f);

            // 没有谥号（前缀为空）时等价于普通截断；姓名太长才截。
            Check("无前缀时按姓名截断",
                UiTextFit.FitPrefix("", "　", "亚历山大·卡珊德拉", 40f, F) == "亚历山大…");
            Check("空姓名只留前缀", UiTextFit.FitPrefix("太祖武成王", "　", "", 40f, F) == "太祖武成王");
            Check("宽度非正时拼回整串",
                UiTextFit.FitPrefix("太祖武成王", "　", "阎念迅", 0f, F) == "太祖武成王　阎念迅");

            // 卡片姓名两行：每行都不越宽，超出两行才补省略号（世系卡 76 宽、10pt、最多两行）。
            const float N = 10f;
            const float W = 74f;
            Check("Wrap 放得下不换行", UiTextFit.Wrap("阿奈丝", W, N, 2) == "阿奈丝");
            string wrapped = UiTextFit.Wrap("阿奈丝·温德莉亚", W, N, 2);
            string[] wrapped_lines = wrapped.Split('\n');
            Check("Wrap 长名断成两行", wrapped_lines.Length == 2);
            Check("Wrap 每行都不越宽",
                UiTextFit.Estimate(wrapped_lines[0], N) <= W && UiTextFit.Estimate(wrapped_lines[1], N) <= W);
            string overflowed = UiTextFit.Wrap("阿奈丝·温德莉亚安托瓦内特公爵夫人", W, N, 2);
            string[] overflow_lines = overflowed.Split('\n');
            Check("Wrap 超出两行仍只有两行", overflow_lines.Length == 2);
            Check("Wrap 超出行末补省略号", overflow_lines[1].EndsWith(UiTextFit.EllipsisMark));
            Check("Wrap 超出行末也不越宽", UiTextFit.Estimate(overflow_lines[1], N) <= W);
            // 8 字名在 74 宽 10pt 下正好拆成 7 + 1：末行孤字要从上一行借一个字回来。
            Check("Wrap 末行不留孤字", wrapped_lines[1].Length >= 2);
            Check("Wrap 借字后仍不越宽",
                UiTextFit.Estimate(wrapped_lines[0], N) <= W && UiTextFit.Estimate(wrapped_lines[1], N) <= W);
            Check("Wrap 只给一行时等价于截断",
                UiTextFit.Wrap("阿奈丝·温德莉亚", W, N, 1) == UiTextFit.Truncate("阿奈丝·温德莉亚", W, N));
        }
    }
}
