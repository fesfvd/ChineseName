using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>
/// 在位纪略的文案：城 / 疆 / 民 / 兵 / 都，加战事与战损。
/// 纯函数、不碰任何游戏类型，所以推演工程能直接跑；数字一律不带千分位，
/// 免得不同语言环境下同一份存档导出两种写法。
///
/// 口径与宪法 10.8.18 一致：城=座数、疆=辖区格数、民=人口、兵=在编兵力。
/// 增减是「本任末 − 上一任末」；取样缺失用 <see cref="UnknownValue"/> 表示，成文「—」，不写 0。
/// 战损比读法：「1 : 2.8」= 我方每阵亡 1 人，敌方阵亡 2.8 人。
/// </summary>
public static class ReignStatsText
{
    /// <summary>没有可比数字时用它，不要写 0 假装知道。</summary>
    public const string Dash = "—";

    /// <summary>快照缺失的哨兵值；与账本 DTO 的缺省一致。</summary>
    public const int UnknownValue = -1;

    public static bool Known(int pValue)
    {
        return pValue >= 0;
    }

    public static string Delta(int pStart, int pEnd)
    {
        int delta = pEnd - pStart;
        if (delta == 0) return "±0";
        // 减号用 U+2212，与导出体例一致（CHRONICLE_STYLE §五）
        return (delta > 0 ? "+" : "−") + Math.Abs(delta);
    }

    /// <summary>
    /// 史书虚数：只有「民」「兵」按 <see cref="ChronicleScale"/> 放大。
    /// 城、疆是实数——把 22 座城写成 880 座，对着地图一眼就穿帮。
    /// </summary>
    private static int Scaled(string pLabel, int pValue)
    {
        return pLabel == "民" || pLabel == "兵" ? ChronicleScale.Of(pValue) : pValue;
    }

    /// <summary>「城 12 座 → 17 座（+5）」；任一端缺载整格写「城 —」，不拿 0 顶替。</summary>
    public static string Metric(string pLabel, string pUnit, int pStart, int pEnd)
    {
        if (!Known(pStart) || !Known(pEnd)) return pLabel + " " + Dash;
        int start = Scaled(pLabel, pStart);
        int end = Scaled(pLabel, pEnd);
        return pLabel + " " + start + " " + pUnit + " → " + end + " " + pUnit + "（" + Delta(start, end) + "）";
    }

    public static string Cities(int pStart, int pEnd)
    {
        return Metric("城", "座", pStart, pEnd);
    }

    public static string Land(int pStart, int pEnd)
    {
        return Metric("疆", "格", pStart, pEnd);
    }

    public static string Population(int pStart, int pEnd)
    {
        return Metric("民", "口", pStart, pEnd);
    }

    public static string Troops(int pStart, int pEnd)
    {
        return Metric("兵", "人", pStart, pEnd);
    }

    /// <summary>首都只写名，不带数；无名写「都 —」，不知道就不装作知道。</summary>
    public static string Capital(string pName)
    {
        return string.IsNullOrEmpty(pName) ? "都 " + Dash : "都 " + pName;
    }

    /// <summary>「疆域　城 … · 疆 … · 都 …」；格数与首都缺载时整段不出现，不写空壳。</summary>
    public static string Territory(int pStartCities, int pEndCities, int pStartLand, int pEndLand, string pCapital)
    {
        string text = "疆域　" + Cities(pStartCities, pEndCities);
        if (Known(pStartLand) || Known(pEndLand)) text += " · " + Land(pStartLand, pEndLand);
        if (!string.IsNullOrEmpty(pCapital)) text += " · " + Capital(pCapital);
        return text;
    }

    /// <summary>
    /// 本纪「疆域」行（导出与本纪窗口共用，唯一源）：即位值 → 末值，五项一段。
    /// 与 <see cref="Territory"/> 的分段写法不同——本纪是逐任对照，读者要同时看见前后两端。
    /// 任一端缺载的项由 <see cref="Metric"/> 写成「城 —」，不拿 0 冒充；整任无载时整行写失载。
    /// </summary>
    public static string ReignTerritory(bool pKnown,
        int pStartCities, int pEndCities, int pStartLand, int pEndLand,
        int pStartPopulation, int pEndPopulation, int pStartTroops, int pEndTroops, string pCapital)
    {
        if (!pKnown) return MissingStats;
        return Cities(pStartCities, pEndCities)
               + " · " + Land(pStartLand, pEndLand)
               + " · " + Population(pStartPopulation, pEndPopulation)
               + " · " + Troops(pStartTroops, pEndTroops)
               + " · " + Capital(pCapital);
    }

    /// <summary>整任国力无载时的说法；导出与本纪窗口共用，别各写一句。</summary>
    public const string MissingStats = "失载（旧档无载）";

    /// <summary>「生民　民 … · 兵 …」；兵力是后加口径，旧档缺载时整段不出现。</summary>
    public static string People(int pStartPopulation, int pEndPopulation, int pStartTroops, int pEndTroops)
    {
        string text = "生民　" + Population(pStartPopulation, pEndPopulation);
        if (Known(pStartTroops) || Known(pEndTroops)) text += " · " + Troops(pStartTroops, pEndTroops);
        return text;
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

    // ── 国势数据行（宪法 10.8.17/10.8.18，CHRONICLE_STYLE §8.1「数据行独立」）──────
    // 纪年行只讲事，数字另起一行、缩进深一级。下面这几个函数就是那一行的全部文字。

    /// <summary>一项实况：「城 5 座」。缺载不写（整项省略），零照写——零是真数。</summary>
    public static string Item(string pLabel, string pUnit, int pValue)
    {
        return pLabel + " " + Scaled(pLabel, pValue) + " " + pUnit;
    }

    /// <summary>
    /// 任期数据（即位行、卸任行）：「城 5 座、疆 4400 格、民 980 口、兵 210 人、都 营丘」。
    /// 缺载的项整项省略（旧档没有格数与兵力），五项全缺返回空串，由调用方写「失载」。
    /// </summary>
    public static string Snapshot(int pCities, int pLand, int pPopulation, int pTroops, string pCapital)
    {
        List<string> parts = new List<string>();
        if (Known(pCities)) parts.Add(Item("城", "座", pCities));
        if (Known(pLand)) parts.Add(Item("疆", "格", pLand));
        if (Known(pPopulation)) parts.Add(Item("民", "口", pPopulation));
        if (Known(pTroops)) parts.Add(Item("兵", "人", pTroops));
        if (!string.IsNullOrEmpty(pCapital)) parts.Add(Capital(pCapital));
        return parts.Count == 0 ? string.Empty : string.Join("、", parts.ToArray());
    }

    /// <summary>
    /// 卸任行：末值加相对即位值的括号，如「城 9 座（+4）、疆 7300 格（+2900）」。
    /// 一端缺载时只写末值不带括号——不能拿 0 算出一个假增量。
    /// </summary>
    public static string SnapshotDelta(int pStartCities, int pEndCities, int pStartLand, int pEndLand,
        int pStartPopulation, int pEndPopulation, int pStartTroops, int pEndTroops, string pCapital)
    {
        List<string> parts = new List<string>();
        AddDelta(parts, "城", "座", pStartCities, pEndCities);
        AddDelta(parts, "疆", "格", pStartLand, pEndLand);
        AddDelta(parts, "民", "口", pStartPopulation, pEndPopulation);
        AddDelta(parts, "兵", "人", pStartTroops, pEndTroops);
        if (!string.IsNullOrEmpty(pCapital)) parts.Add(Capital(pCapital));
        return parts.Count == 0 ? string.Empty : string.Join("、", parts.ToArray());
    }

    private static void AddDelta(List<string> pParts, string pLabel, string pUnit, int pStart, int pEnd)
    {
        if (!Known(pEnd)) return;
        string text = Item(pLabel, pUnit, pEnd);
        if (Known(pStart)) text += "（" + Delta(Scaled(pLabel, pStart), Scaled(pLabel, pEnd)) + "）";
        pParts.Add(text);
    }

    /// <summary>
    /// 开战年的数据行：「我兵 260 人、城 6 座、疆 5000 格；彼兵 300 人、城 7 座、疆 5800 格」。
    /// 任何一方三项有一项读不出，整段写「战事失载」——半边数字配一个空位，
    /// 读者会以为对方一无所知，其实是我们没记（旧档尤其如此）。
    /// </summary>
    public static string WarStart(int pOurTroops, int pOurCities, int pOurLand,
        int pTheirTroops, int pTheirCities, int pTheirLand)
    {
        if (!Complete(pOurTroops, pOurCities, pOurLand)) return "战事失载";
        if (!Complete(pTheirTroops, pTheirCities, pTheirLand)) return "战事失载";
        return Side("我", pOurTroops, pOurCities, pOurLand) + "；"
               + Side("彼", pTheirTroops, pTheirCities, pTheirLand);
    }

    private static bool Complete(int pTroops, int pCities, int pLand)
    {
        return Known(pTroops) && Known(pCities) && Known(pLand);
    }

    private static string Side(string pWho, int pTroops, int pCities, int pLand)
    {
        List<string> parts = new List<string>();
        parts.Add(pWho + Item("兵", "人", pTroops));
        parts.Add(Item("城", "座", pCities));
        parts.Add(Item("疆", "格", pLand));
        return string.Join("、", parts.ToArray());
    }

    /// <summary>
    /// 结案年的数据行：「我折 90、得城 2 座、得疆 1200 格；彼折 260、失城 2 座、失疆 1200 格」。
    /// 一方之内折损在前、得失在后，用顿号；两方之间没有得失用逗号、有得失用分号——
    /// 分号把「谁」隔开，读者不会把彼方的折损算到我方头上。
    /// 为零或无据的项不写（失城 0 座不是史料），两方皆空时返回空串，整行不出。
    /// </summary>
    public static string WarEnd(int pOurDead, int pTheirDead,
        int pOurStartCities, int pOurEndCities, int pOurStartLand, int pOurEndLand,
        int pTheirStartCities, int pTheirEndCities, int pTheirStartLand, int pTheirEndLand)
    {
        string ours = SideLoss("我折", "得", "失", pOurDead,
            pOurStartCities, pOurEndCities, pOurStartLand, pOurEndLand);
        string theirs = SideLoss("彼折", "得", "失", pTheirDead,
            pTheirStartCities, pTheirEndCities, pTheirStartLand, pTheirEndLand);
        if (ours.Length == 0) return theirs;
        if (theirs.Length == 0) return ours;
        bool lands = HasLand(ours) || HasLand(theirs);
        return ours + (lands ? "；" : "，") + theirs;
    }

    /// <summary>
    /// 一方在结案年的一句话：折损 + 净得失。得与失分别算（可能两边都有：割地又失城），
    /// 但同一块地的增与减不会同时为正，所以读起来不会自相矛盾。
    /// 得失的宾语是城与疆，所以动词与宾语分开传：「得」+「城」/「疆」。
    /// </summary>
    private static string SideLoss(string pDeadLabel, string pGainVerb, string pLostVerb, int pDead,
        int pStartCities, int pEndCities, int pStartLand, int pEndLand)
    {
        List<string> parts = new List<string>();
        if (pDead > 0) parts.Add(pDeadLabel + " " + ChronicleScale.Of(pDead));
        AddMove(parts, pGainVerb, "城", "座", pStartCities, pEndCities, false);
        AddMove(parts, pGainVerb, "疆", "格", pStartLand, pEndLand, false);
        AddMove(parts, pLostVerb, "城", "座", pStartCities, pEndCities, true);
        AddMove(parts, pLostVerb, "疆", "格", pStartLand, pEndLand, true);
        return parts.Count == 0 ? string.Empty : string.Join("、", parts.ToArray());
    }

    /// <summary>净变化一项：pLost 为假时取「末 − 初」（得），为真时取「初 − 末」（失）；非正不写。</summary>
    private static void AddMove(List<string> pParts, string pVerb, string pSubject, string pUnit,
        int pStart, int pEnd, bool pLost)
    {
        if (!Known(pStart) || !Known(pEnd)) return;
        int value = pLost ? pStart - pEnd : pEnd - pStart;
        if (value <= 0) return;
        pParts.Add(pVerb + pSubject + " " + value + " " + pUnit);
    }

    private static bool HasLand(string pText)
    {
        return pText.Contains("城") || pText.Contains("疆");
    }

    /// <summary>
    /// 国势节的一项：「城由 3 座至 7 座（+4）」；两端相同只写终值「兵 310 人」（§四 E3）；
    /// 只知末值时写终值；末值缺载返回空串，调用方整项不出。
    /// </summary>
    public static string Trend(string pLabel, string pUnit, int pStart, int pEnd)
    {
        if (!Known(pEnd)) return string.Empty;
        if (!Known(pStart) || pStart == pEnd) return Item(pLabel, pUnit, pEnd);
        int start = Scaled(pLabel, pStart);
        int end = Scaled(pLabel, pEnd);
        return pLabel + "由 " + start + " " + pUnit + "至 " + end + " " + pUnit
               + "（" + Delta(start, end) + "）";
    }

    /// <summary>两项一行，缺项不占位：「城由 3 座至 4 座（+1），疆由 3200 格至 3600 格（+400）」。</summary>
    public static string TrendPair(string pLabel1, string pUnit1, int pStart1, int pEnd1,
        string pLabel2, string pUnit2, int pStart2, int pEnd2)
    {
        string left = Trend(pLabel1, pUnit1, pStart1, pEnd1);
        string right = Trend(pLabel2, pUnit2, pStart2, pEnd2);
        if (left.Length == 0) return right;
        if (right.Length == 0) return left;
        return left + "，" + right;
    }

}
