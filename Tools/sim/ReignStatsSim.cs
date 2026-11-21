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
            Check("城池缩水带减号", ReignStatsText.Cities(9, 4) == "城 9 座 → 4 座（−5）");
            Check("城池不变写 ±0", ReignStatsText.Cities(7, 7) == "城 7 座 → 7 座（±0）");
            Check("人口增减同口径", ReignStatsText.Population(340, 520) == "民 340 口 → 520 口（+180）");
            Check("疆域格数单独成格", ReignStatsText.Land(5200, 6100) == "疆 5200 格 → 6100 格（+900）");
            Check("在编兵力单独成格", ReignStatsText.Troops(210, 310) == "兵 210 人 → 310 人（+100）");
            Check("缺载整格写破折号不写 0", ReignStatsText.Cities(ReignStatsText.UnknownValue, 5) == "城 —");
            Check("首都只写名不带数", ReignStatsText.Capital("洛邑") == "都 洛邑");
            Check("首都缺载写破折号", ReignStatsText.Capital(null) == "都 —");
            Check("疆域一行拼城格都", ReignStatsText.Territory(12, 17, 5200, 6100, "洛邑") ==
                  "疆域　城 12 座 → 17 座（+5） · 疆 5200 格 → 6100 格（+900） · 都 洛邑");
            Check("旧档无格数与都城时只写城", ReignStatsText.Territory(12, 17, -1, -1, null) ==
                  "疆域　城 12 座 → 17 座（+5）");
            Check("生民一行拼民与兵", ReignStatsText.People(340, 520, 210, 310) ==
                  "生民　民 340 口 → 520 口（+180） · 兵 210 人 → 310 人（+100）");
            Check("旧档无兵力时只写民", ReignStatsText.People(340, 520, -1, -1) ==
                  "生民　民 340 口 → 520 口（+180）");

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

            // ── 五项国势的数据行（宪法 10.8.17/10.8.18，第五版样张）────────────
            Check("即位数据行五项平铺", ReignStatsText.Snapshot(5, 4400, 980, 210, "营丘") ==
                  "城 5 座、疆 4400 格、民 980 口、兵 210 人、都 营丘");
            Check("旧档缺格数与兵力时整项不出", ReignStatsText.Snapshot(5, -1, 980, -1, "营丘") ==
                  "城 5 座、民 980 口、都 营丘");
            Check("五项全缺不留空壳", ReignStatsText.Snapshot(-1, -1, -1, -1, null) == "");
            Check("卸任数据行带对即位值的括号", ReignStatsText.SnapshotDelta(5, 9, 4400, 7300, 980, 1240, 210, 310, "营丘") ==
                  "城 9 座（+4）、疆 7300 格（+2900）、民 1240 口（+260）、兵 310 人（+100）、都 营丘");
            Check("失城失疆带减号", ReignStatsText.SnapshotDelta(9, 4, 7300, 3600, 1240, 820, 310, 140, "营丘") ==
                  "城 4 座（−5）、疆 3600 格（−3700）、民 820 口（−420）、兵 140 人（−170）、都 营丘");
            Check("一端缺载不编假增量", ReignStatsText.SnapshotDelta(-1, 7, -1, 4400, -1, 980, -1, -1, null) ==
                  "城 7 座、疆 4400 格、民 980 口");

            // ── 战事数据行（第五版：开战记实况值，结案只记增减）──────────────
            Check("开战年写双方实况值", ReignStatsText.WarStart(260, 6, 5000, 300, 7, 5800) ==
                  "我兵 260 人、城 6 座、疆 5000 格；彼兵 300 人、城 7 座、疆 5800 格");
            Check("一方读不出整行失载", ReignStatsText.WarStart(260, 6, 5000, -1, 7, 5800) == "战事失载");
            Check("结案只有折损时用逗号", ReignStatsText.WarEnd(120, 340, -1, -1, -1, -1, -1, -1, -1, -1) ==
                  "我折 120，彼折 340");
            Check("结案带得失用分号隔开两方", ReignStatsText.WarEnd(90, 260, 7, 9, 6100, 7300, 3, 1, 2400, 1200) ==
                  "我折 90、得城 2 座、得疆 1200 格；彼折 260、失城 2 座、失疆 1200 格");
            Check("失城那一年得失对称", ReignStatsText.WarEnd(380, 150, 9, 4, 7300, 3600, 11, 16, 8800, 12500) ==
                  "我折 380、失城 5 座、失疆 3700 格；彼折 150、得城 5 座、得疆 3700 格");
            Check("全无凭据不写空行", ReignStatsText.WarEnd(0, 0, -1, -1, -1, -1, -1, -1, -1, -1) == "");
            Check("只折损不写失城零座", ReignStatsText.WarEnd(120, 340, 6, 6, -1, -1, 7, 7, -1, -1) ==
                  "我折 120，彼折 340");

            // ── 本纪「疆域」行（导出与本纪窗口共用，箭头读法）────────────────
            Check("本纪疆域行五项一段", ReignStatsText.ReignTerritory(true,
                      10, 12, 27478, 30000, 1120, 1300, 327, 400, "伊吾") ==
                  "城 10 座 → 12 座（+2） · 疆 27478 格 → 30000 格（+2522） · 民 1120 口 → 1300 口（+180） · 兵 327 人 → 400 人（+73） · 都 伊吾");
            Check("本纪疆域行旧档整行失载", ReignStatsText.ReignTerritory(false,
                      10, 12, -1, -1, 1120, 1300, -1, -1, "伊吾") == "失载（旧档无载）");
            Check("疆格与兵力缺载写破折号不写零", ReignStatsText.ReignTerritory(true,
                      10, 10, -1, -1, 1120, 1120, -1, -1, string.Empty) ==
                  "城 10 座 → 10 座（±0） · 疆 — · 民 1120 口 → 1120 口（±0） · 兵 — · 都 —");

            // ── 国势节的「由…至…」行（§8.2）────────────────────────────────
            Check("国势行写由至与增减", ReignStatsText.Trend("城", "座", 3, 4) == "城由 3 座至 4 座（+1）");
            Check("无变化只写终值", ReignStatsText.Trend("兵", "人", 310, 310) == "兵 310 人");
            Check("末值缺载整项不出", ReignStatsText.Trend("疆", "格", 5200, -1) == "");
            Check("两项一行缺项不占位", ReignStatsText.TrendPair("城", "座", 3, 4, "疆", "格", -1, -1) ==
                  "城由 3 座至 4 座（+1）");
        }
    }
}
