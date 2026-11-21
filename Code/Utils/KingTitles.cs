namespace Chinese_Name.utils;

/// <summary>
/// 君王名号（年号 · 谥号）的拼法。
///
/// 目标是「周宣王」那种读法：谥号是单字（宣、武、文）时补一个「王」字，
/// 已经写成「宣王」「武帝」的不再叠。年号在前、谥号在后，中间用间隔号分开：
/// 「承业 · 宣王」。
///
/// 年号与谥号的生成规则见 `Code/Debug/ReignTitling.cs` 与 `ReignScore.cs`；
/// 两个都为空时返回空串，界面据此整列隐藏，不占地方。
/// </summary>
public static class KingTitles
{
    private const string Separator = " · ";

    public static string Compose(string pEra, string pPosthumous)
    {
        return Compose(pEra, string.Empty, pPosthumous, false);
    }

    /// <summary>
    /// 名号 = 年号 · 王号全称。王号全称按史书读法是「国号 + 谥号 + 王」：
    /// 楚武王、秦惠文王、赵武灵王——国号在前，谥号居中，收尾尊号。
    /// 国号失载（旧档、开局第一任）时退回「谥号 + 王」，不硬造国号。
    /// </summary>
    public static string Compose(string pEra, string pRealm, string pPosthumous)
    {
        return Compose(pEra, pRealm, pPosthumous, false);
    }

    /// <summary>同上；pImperial=true 时收尾用「帝」而不是「王」（帝号随国不随朝，5.8.8）。</summary>
    public static string Compose(string pEra, string pRealm, string pPosthumous, bool pImperial)
    {
        string era = (pEra ?? string.Empty).Trim();
        string posthumous = WithHonorific((pRealm ?? string.Empty).Trim(),
            (pPosthumous ?? string.Empty).Trim(), pImperial ? "帝" : "王");

        if (era.Length > 0 && posthumous.Length > 0) return era + Separator + posthumous;
        if (era.Length > 0) return era;
        return posthumous;
    }

    /// <summary>
    /// 王号全称。单字谥补「王」；已带「王」「帝」「君」「后」的不再叠。
    /// 国号只加在真正的王号前面——谥号为空时什么都不写，界面据此整列隐藏。
    /// </summary>
    private static string WithHonorific(string pRealm, string pPosthumous, string pSuffix)
    {
        if (pPosthumous.Length == 0) return pPosthumous;

        string title;
        char last = pPosthumous[pPosthumous.Length - 1];
        if (last == '王' || last == '帝' || last == '君' || last == '后') title = pPosthumous;
        else title = pPosthumous + pSuffix;

        return pRealm.Length == 0 ? title : pRealm + title;
    }
}
