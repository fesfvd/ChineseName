using System;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 本纪的文本体例：年份、卷次、卷首统计、君主行、谥法注。
        /// 这些字会原样进玩家的卷轴，数字写法错一个字整卷都读不顺，所以全部写死断言。
        /// </summary>
        private static void RunChronicleTextScenarios()
        {
            Check("本纪·数字个位", ChronicleText.Number(7) == "七");
            Check("本纪·数字十", ChronicleText.Number(10) == "十");
            Check("本纪·数字十七", ChronicleText.Number(17) == "十七");
            Check("本纪·数字二十", ChronicleText.Number(20) == "二十");
            Check("本纪·数字九十九", ChronicleText.Number(99) == "九十九");
            Check("本纪·数字一百零五", ChronicleText.Number(105) == "一百零五");
            Check("本纪·数字一百一十", ChronicleText.Number(110) == "一百一十");
            Check("本纪·数字越界空着", ChronicleText.Number(-1) == "？" && ChronicleText.Number(1000) == "？");

            Check("本纪·即位当年称元年", ChronicleText.YearLabel(364, 364) == "元年");
            Check("本纪·次年为二年", ChronicleText.YearLabel(365, 364) == "二年");
            Check("本纪·在位末年换算", ChronicleText.YearLabel(411, 364) == "四十八年");
            Check("本纪·早于即位年也回落元年", ChronicleText.YearLabel(300, 364) == "元年");

            Check("本纪·卷次用世代", ChronicleText.Volume(1) == "一世" && ChronicleText.Volume(8) == "八世");
            Check("本纪·无世次入附卷", ChronicleText.Volume(0) == "附卷" && ChronicleText.Volume(-2) == "附卷");

            string stats = ChronicleText.Stats("延祐", "长孙", 8, 8, 191, 17, 520);
            Check("本纪·卷首统计齐备", stats == "国 延祐　氏 长孙　世 八　主 八　年 一百九十一　城 十七　民 五百二十");
            Check("本纪·卷首缺项用破折号", ChronicleText.Stats(null, null, 0, 0, 0, -1, -1) == "国 未名　氏 —　世 —　主 —　年 —　城 —　民 —");

            string reign = ChronicleText.Reign("太祖武王", "承光", 1, 24, 24, false);
            Check("本纪·君主行含名号年号与在位", reign == "太祖武王　承光　1–24 年　在位 24 年");
            Check("本纪·在位中不写结束年", ChronicleText.Reign("中宗光王", "光复", 131, 0, 0, true) == "中宗光王　光复　第 131 年起在位");
            Check("本纪·无名号写佚名", ChronicleText.Reign(null, null, 5, 9, 5, false) == "佚名　5–9 年　在位 5 年");

            Check("本纪·编年行年栏在前", ChronicleText.Event("三年", "伐西羌，克二城。") == "三年　伐西羌，克二城。");
            Check("本纪·谥法注", ChronicleText.Posthumous("克定祸乱曰武") == "谥法：克定祸乱曰武");
            Check("本纪·无谥法理由不占行", ChronicleText.Posthumous(null) == string.Empty);

            Check("本纪·权领入附卷", ChronicleText.Annex(true, true));
            Check("本纪·无记录入附卷", ChronicleText.Annex(false, false));
            Check("本纪·正系不入附卷", !ChronicleText.Annex(false, true));
        }
    }
}
