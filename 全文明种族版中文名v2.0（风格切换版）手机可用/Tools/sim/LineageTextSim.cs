using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 关系词与名号的文案：旧档里的「第 2 子」要翻成「次子」，谥号单字要补「王」。
        /// 这两条都是纯字符串规则，所以能直接在这里跑，不用起游戏。
        /// </summary>
        private static void RunLineageTextScenarios()
        {
            Check("「第 1 子」读作长子", KinTermText.Normalize("第 1 子") == "长子");
            Check("「第 2 子」读作次子", KinTermText.Normalize("第 2 子") == "次子");
            Check("「第 3 子」读作三子", KinTermText.Normalize("第 3 子") == "三子");
            Check("「第 10 女」读作十女", KinTermText.Normalize("第 10 女") == "十女");
            Check("「第 12 子」读作十二子", KinTermText.Normalize("第 12 子") == "十二子");
            Check("「第 20 子」读作二十子", KinTermText.Normalize("第 20 子") == "二十子");
            Check("「第 21 子」读作二十一子", KinTermText.Normalize("第 21 子") == "二十一子");
            Check("流水号中间多打空格也认", KinTermText.Normalize("第  2  子") == "次子");
            Check("已是汉字排行时原样返回", KinTermText.Normalize("长子") == "长子");
            Check("非排行词原样返回", KinTermText.Normalize("族兄") == "族兄" &&
                  KinTermText.Normalize("首任") == "首任");
            Check("认不出的序号格式不乱改", KinTermText.Normalize("第 2 子（庶）") == "第 2 子（庶）");
            Check("空关系词不抛异常", KinTermText.Normalize(null) == null);

            Check("排行缺失时退回单字", KinTermText.ForBirthOrder(0, false) == "子" &&
                  KinTermText.ForBirthOrder(-1, true) == "女");
            Check("女儿用女字", KinTermText.ForBirthOrder(2, true) == "次女");
            Check("九十九仍是汉字", KinTermText.Ordinal(99) == "九十九");
            Check("三位数不硬翻，退回流水号", KinTermText.Ordinal(100) == string.Empty &&
                  KinTermText.ForBirthOrder(120, false) == "第 120 子");

            Check("名号两空时为空串", KingTitles.Compose(null, "") == string.Empty);
            Check("单字谥补王", KingTitles.Compose("", "宣") == "宣王");
            Check("已带尊号不再叠字", KingTitles.Compose("", "宣王") == "宣王" &&
                  KingTitles.Compose("", "武帝") == "武帝");
            Check("年号与谥号用间隔号连起来", KingTitles.Compose("承业", "武") == "承业 · 武王");
            Check("只有年号时只显年号", KingTitles.Compose("承业", "") == "承业");
            Check("两端空白会被裁掉", KingTitles.Compose(" 承业 ", " 文 ") == "承业 · 文王");
        }
    }
}
