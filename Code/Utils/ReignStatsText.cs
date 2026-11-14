using System;

namespace Chinese_Name.utils;

/// <summary>
/// 在位纪略的三行文案：疆域 / 战事 / 战损。
/// 纯函数、不碰任何游戏类型，所以推演工程能直接跑；数字一律不带千分位，
/// 免得不同语言环境下同一份存档导出两种写法。
///
/// 战损比读法：「1 : 2.8」= 我方每阵亡 1 人，敌方阵亡 2.8 人。
/// </summary>
public static class ReignStatsText
{
    /// <summary>没有可比数字时用它，不要写 0 假装知道。</summary>
    public const string Dash = "—";

    public static string Delta(int pStart, int pEnd)
    {
        int delta = pEnd - pStart;
        if (delta == 0) return "±0";
        return (delta > 0 ? "+" : "-") + Math.Abs(delta);
    }

    public static string Cities(int pStart, int pEnd)
    {
        return "城 " + pStart + " 座 → " + pEnd + " 座（" + Delta(pStart, pEnd) + "）";
    }

    public static string Population(int pStart, int pEnd)
    {
        return "民 " + pStart + " 口 → " + pEnd + " 口（" + Delta(pStart, pEnd) + "）";
    }

    public static string Territory(int pStartCities, int pEndCities, int pStartPopulation, int pEndPopulation)
    {
        return "疆域　" + Cities(pStartCities, pEndCities) + " · " + Population(pStartPopulation, pEndPopulation);
    }

    public static string Wars(int pWon, int pLost, int pPeace, int pOngoing)
    {
        string text = "战事　胜 " + pWon + " · 败 " + pLost + " · 和 " + pPeace;
        if (pOngoing > 0) text += " · 进行中 " + pOngoing;
        if (pWon + pLost + pPeace + pOngoing == 0) text += "　（在位期间无战事）";
        return text;
    }

    public static string Ratio(int pOurs, int pTheirs)
    {
        if (pOurs <= 0 && pTheirs <= 0) return Dash;
        if (pOurs <= 0) return "未折损";
        if (pTheirs <= 0) return "1 : 0";

        // 一位小数，四舍五入往远离零的方向走，和肉眼读法一致；手动拼小数点避免逗号小数点的语言环境
        int tenths = (int)Math.Round(pTheirs * 10.0 / pOurs, MidpointRounding.AwayFromZero);
        return "1 : " + (tenths / 10) + "." + (tenths % 10);
    }

    public static string Losses(int pOurs, int pTheirs)
    {
        return "战损　我方 " + pOurs + " · 敌方 " + pTheirs + " · 比 " + Ratio(pOurs, pTheirs);
    }

    /// <summary>旧档只有「即位快照」，没有卸任快照与战事计数，不能显示成一排 0。</summary>
    public static string Unknown()
    {
        return "在位纪略　本模组记账之后才有统计（旧档无数据）";
    }

    /// <summary>战事跨任时的口径说明，展开区最后一行小字用。</summary>
    public static string Note()
    {
        return "战事计于结束时的在位者名下";
    }
}
