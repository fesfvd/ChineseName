using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 在位纪略的文案：疆域增减、战事计数、战损比。全是整数与字符串规则，
        /// 可以直接在这里跑；其中的边界（没有数字时不许写 0）是最容易被改坏的部分。
        /// </summary>
        private static void RunReignStatsScenarios()
        {
            Check("城池增长带正号", ReignStatsText.Cities(12, 17) == "城 12 座 → 17 座（+5）");
            Check("城池缩水带负号", ReignStatsText.Cities(9, 4) == "城 9 座 → 4 座（-5）");
            Check("城池不变写 ±0", ReignStatsText.Cities(7, 7) == "城 7 座 → 7 座（±0）");
            Check("人口增减同口径", ReignStatsText.Population(340, 520) == "民 340 口 → 520 口（+180）");
            Check("疆域一行拼两段", ReignStatsText.Territory(12, 17, 340, 520) ==
                  "疆域　城 12 座 → 17 座（+5） · 民 340 口 → 520 口（+180）");

            Check("四项全零时明说无战事", ReignStatsText.Wars(0, 0, 0, 0) ==
                  "战事　胜 0 · 败 0 · 和 0　（在位期间无战事）");
            Check("有进行中的战事则补一格", ReignStatsText.Wars(3, 1, 2, 1) ==
                  "战事　胜 3 · 败 1 · 和 2 · 进行中 1");
            Check("没有进行中就不显那一格", ReignStatsText.Wars(3, 1, 2, 0) == "战事　胜 3 · 败 1 · 和 2");

            Check("双方无损不写比例", ReignStatsText.Ratio(0, 0) == "—");
            Check("我方无损不写无穷大将", ReignStatsText.Ratio(0, 12) == "未折损");
            Check("敌方全灭仍写 1 : 0", ReignStatsText.Ratio(40, 0) == "1 : 0");
            Check("一比一保留一位小数", ReignStatsText.Ratio(30, 30) == "1 : 1.0");
            Check("占优时一位小数", ReignStatsText.Ratio(120, 340) == "1 : 2.8");
            Check("劣势时也是一位小数", ReignStatsText.Ratio(50, 12) == "1 : 0.2");
            Check("四舍五入进位", ReignStatsText.Ratio(3, 8) == "1 : 2.7");
            Check("战损一行含比例", ReignStatsText.Losses(120, 340) ==
                  "战损　我方 120 · 敌方 340 · 比 1 : 2.8");

            Check("旧档明说无数据而不是写 0", ReignStatsText.Unknown().Contains("旧档无数据"));
            Check("战事归属口径写在文案里", ReignStatsText.Note().Contains("结束时的在位者"));
        }
    }
}
