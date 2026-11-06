namespace Chinese_Name.utils;

/// <summary>
/// 关系词的显示文案。
///
/// 账本里存的是流水号（「第 2 子」），因为落盘那一刻只有排行数字最可靠；
/// 但读的人要的是「次子」。这里把流水号翻译成汉字排行，也顺手兼容旧存档里
/// 已经存成「第 2 子」的历史行——历史字符串是落盘的，改写入端救不了旧数据，
/// 所以显示与导出都必须过一遍 Normalize。
///
/// 纯字符串运算，不碰游戏类型，可直接跑推演。
/// </summary>
public static class KinTermText
{
    private static readonly string[] Digits =
    {
        "零", "一", "二", "三", "四", "五", "六", "七", "八", "九"
    };

    /// <summary>把「第 N 子 / 第 N 女」翻译成「长子 / 次女 / 三子 …」，其它词原样返回。</summary>
    public static string Normalize(string pTerm)
    {
        if (string.IsNullOrEmpty(pTerm)) return pTerm;

        string term = pTerm.Trim();
        if (term.Length < 3 || term[0] != '第') return term;

        int i = 1;
        while (i < term.Length && term[i] == ' ') i++;

        int start = i;
        while (i < term.Length && term[i] >= '0' && term[i] <= '9') i++;
        if (i == start) return term;

        int index;
        if (!int.TryParse(term.Substring(start, i - start), out index)) return term;

        while (i < term.Length && term[i] == ' ') i++;
        if (i != term.Length - 1) return term;

        char tail = term[i];
        if (tail != '子' && tail != '女') return term;

        return ForBirthOrder(index, tail == '女');
    }

    /// <summary>排行 + 性别 → 「长子」「次女」；排行缺失时退回单字「子」「女」。</summary>
    public static string ForBirthOrder(int pIndex, bool pFemale)
    {
        string suffix = pFemale ? "女" : "子";
        if (pIndex < 1) return suffix;

        string ordinal = Ordinal(pIndex);
        if (string.IsNullOrEmpty(ordinal)) return "第 " + pIndex + " " + suffix;

        return ordinal + suffix;
    }

    /// <summary>
    /// 同胞的序次：1 → 长、2 → 二、3 → 三 …、11 → 十一。
    /// 与子女排行不同——子女用「次子」，同胞按汉语习惯说「二兄」「三姊」（Q15/Q18）。
    /// </summary>
    public static string SiblingOrdinal(int pIndex)
    {
        if (pIndex < 1 || pIndex > 99) return string.Empty;
        if (pIndex == 1) return "长";
        if (pIndex < 10) return Digits[pIndex];

        int tens = pIndex / 10;
        int ones = pIndex % 10;
        string head = tens == 1 ? "十" : Digits[tens] + "十";
        return ones == 0 ? head : head + Digits[ones];
    }

    /// <summary>
    /// 1 → 长、2 → 次、3 → 三 …、10 → 十、21 → 二十一。
    /// 长与次只用在排行一二，三以上直接用数字，这是汉语的习惯。
    /// 100 以上不猜，返回空串让调用方退回流水号。
    /// </summary>
    public static string Ordinal(int pIndex)
    {
        if (pIndex < 1 || pIndex > 99) return string.Empty;
        if (pIndex == 1) return "长";
        if (pIndex == 2) return "次";
        if (pIndex < 10) return Digits[pIndex];

        int tens = pIndex / 10;
        int ones = pIndex % 10;

        string head = tens == 1 ? "十" : Digits[tens] + "十";
        return ones == 0 ? head : head + Digits[ones];
    }
}
