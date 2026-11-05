using System.Text;

namespace Chinese_Name.utils;

/// <summary>
/// 本纪的文本体例：年份、卷次、卷首统计、君主标题、谥法注。
///
/// 全部是纯函数，不碰 Unity、不读游戏状态——本纪窗口只负责把它们拼出来的字摆上屏，
/// 工具链（Tools/sim）也能直接断言。体例参考旧史「卷之一」「元年」「在位二十四年」，
/// 但年份栏用阿拉伯数字（第 364 年这类跨百年的数字写成汉字反而难扫）。
/// </summary>
public static class ChronicleText
{
    /// <summary>国号缺失时的卷名用字。</summary>
    public const string FallbackRealm = "未名";

    private static readonly string[] Digits =
    {
        "零", "一", "二", "三", "四", "五", "六", "七", "八", "九"
    };

    /// <summary>0..999 写成汉字；越界返回「？」。本纪只用到年份差与世次，够用。</summary>
    public static string Number(int pValue)
    {
        if (pValue < 0 || pValue > 999) return "？";
        if (pValue < 10) return Digits[pValue];

        if (pValue < 20)
        {
            int rest = pValue % 10;
            return rest == 0 ? "十" : "十" + Digits[rest];
        }

        if (pValue < 100)
        {
            int rest = pValue % 10;
            return Digits[pValue / 10] + "十" + (rest == 0 ? string.Empty : Digits[rest]);
        }

        int hundreds = pValue / 100;
        int remain = pValue % 100;
        StringBuilder text = new StringBuilder();
        text.Append(Digits[hundreds]).Append("百");

        if (remain == 0) return text.ToString();
        if (remain < 10) return text.Append("零").Append(Digits[remain]).ToString();
        // 110 读「一百一十」不是「一百十」：十位打头时补一个「一」。
        if (remain < 20) return text.Append("一").Append(Number(remain)).ToString();

        return text.Append(Number(remain)).ToString();
    }

    /// <summary>
    /// 卷内纪年：即位当年为「元年」，次年为「二年」。
    /// 事件年份早于即位年（旧档记错年）时也回落「元年」，绝不出现「零年」。
    /// </summary>
    public static string YearLabel(int pYear, int pStartYear)
    {
        int offset = pYear - pStartYear + 1;
        if (offset <= 1) return "元年";
        return Number(offset) + "年";
    }

    /// <summary>卷次：世代 1 起为「一世」，未记录世次（0 或负）归「附卷」。</summary>
    public static string Volume(int pGeneration)
    {
        return pGeneration <= 0 ? "附卷" : Number(pGeneration) + "世";
    }

    /// <summary>
    /// 卷首统计：「国 X　氏 Y　世 N　主 N　年 N　城 N　民 N」。
    /// 缺项用「—」，不写 0——0 座城是事实，缺数据不是。
    /// </summary>
    public static string Stats(string pRealm, string pSurname, int pGenerations, int pRulers,
                               int pYears, int pCities, int pPeople)
    {
        StringBuilder text = new StringBuilder();
        text.Append("国 ").Append(string.IsNullOrEmpty(pRealm) ? FallbackRealm : pRealm);
        text.Append("　氏 ").Append(string.IsNullOrEmpty(pSurname) ? "—" : pSurname);
        text.Append("　世 ").Append(pGenerations > 0 ? Number(pGenerations) : "—");
        text.Append("　主 ").Append(pRulers > 0 ? Number(pRulers) : "—");
        text.Append("　年 ").Append(pYears > 0 ? Number(pYears) : "—");
        text.Append("　城 ").Append(pCities >= 0 ? Number(pCities) : "—");
        text.Append("　民 ").Append(pPeople >= 0 ? Number(pPeople) : "—");
        return text.ToString();
    }

    /// <summary>
    /// 君主标题行：「太祖武王　承光　1–24 年　在位 24 年」。
    /// 在位中的一任没有结束年，改写「第 530 年起在位」。
    /// </summary>
    public static string Reign(string pRegnal, string pEra, int pStartYear, int pEndYear,
                               int pYears, bool pReigning)
    {
        StringBuilder text = new StringBuilder();
        text.Append(string.IsNullOrEmpty(pRegnal) ? "佚名" : pRegnal);

        if (!string.IsNullOrEmpty(pEra)) text.Append("　").Append(pEra);

        if (pReigning) text.Append("　第 ").Append(pStartYear).Append(" 年起在位");
        else text.Append("　").Append(pStartYear).Append('–').Append(pEndYear).Append(" 年");

        if (pYears > 0) text.Append("　在位 ").Append(pYears).Append(" 年");
        return text.ToString();
    }

    /// <summary>编年一行：年栏 + 记事。年栏已由 YearLabel 算好。</summary>
    public static string Event(string pYearLabel, string pText)
    {
        return (pYearLabel ?? string.Empty) + "　" + (pText ?? string.Empty);
    }

    /// <summary>注文：谥法取义。空理由返回空串，调用方据此不占行。</summary>
    public static string Posthumous(string pReason)
    {
        return string.IsNullOrEmpty(pReason) ? string.Empty : "谥法：" + pReason;
    }

    /// <summary>入附卷的条件：无记录，或记载为「权领/复辟」这类非正系。</summary>
    public static bool Annex(bool pRestored, bool pRecorded)
    {
        return !pRecorded || pRestored;
    }
}
