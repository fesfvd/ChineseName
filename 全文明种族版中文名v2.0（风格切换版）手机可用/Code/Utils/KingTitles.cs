namespace Chinese_Name.utils;

/// <summary>
/// 君王名号（年号 · 谥号）的拼法。
///
/// 目标是「周宣王」那种读法：谥号是单字（宣、武、文）时补一个「王」字，
/// 已经写成「宣王」「武帝」的不再叠。年号在前、谥号在后，中间用间隔号分开：
/// 「承业 · 宣王」。
///
/// 本轮只拼字符串——年号与谥号都还没有生成规则（见 docs/KINGDOM_LINEAGE_PLAN.md），
/// 两个都为空时返回空串，界面据此整列隐藏，不占地方。
/// </summary>
public static class KingTitles
{
    private const string Separator = " · ";

    public static string Compose(string pEra, string pPosthumous)
    {
        string era = (pEra ?? string.Empty).Trim();
        string posthumous = WithHonorific((pPosthumous ?? string.Empty).Trim());

        if (era.Length > 0 && posthumous.Length > 0) return era + Separator + posthumous;
        if (era.Length > 0) return era;
        return posthumous;
    }

    /// <summary>单字谥补「王」；「宣王」「武帝」「孝文后」这类已带尊号的保持原样。</summary>
    private static string WithHonorific(string pPosthumous)
    {
        if (pPosthumous.Length == 0) return pPosthumous;

        char last = pPosthumous[pPosthumous.Length - 1];
        if (last == '王' || last == '帝' || last == '君' || last == '后') return pPosthumous;

        return pPosthumous + "王";
    }
}
