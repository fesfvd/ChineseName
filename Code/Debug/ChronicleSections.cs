namespace Chinese_Name.debug;

/// <summary>
/// 本纪/国史章节名的唯一来源。
///
/// 导出器只许用这里的常量拼卷题，阅读窗口只许用 <see cref="IsSection"/> 判卷题；
/// 两边再各写一份字面量，改章节名时就必然漏掉一处（P2 审查发现的就是这种漂移）。
/// 卷题里的空格是全角空格，与史书排版一致，不要换成半角。
/// </summary>
internal static class ChronicleSections
{
    internal const string Preamble = "卷首";
    internal const string CountryNames = "国号沿革";
    internal const string Dynasties = "朝代";
    internal const string Restoration = "复国接统";
    internal const string RestorationClaim = "复国宣称";
    internal const string RestorationFailed = "复国未成";
    internal const string RestorationPeace = "复国和议";
    internal const string Timeline = "纪年";
    internal const string Notes = "纪年附记";
    internal const string Relations = "邦国关系";
    internal const string Power = "国势";

    // 本纪三卷（国史不铺，但阅读窗口要能认出并加粗）。
    internal const string Kings = "卷一　诸王";
    internal const string Supplement = "卷二　补编";
    internal const string Genealogy = "附卷　世系";

    /// <summary>国史标题后缀：「《国名》国家史」。UI 靠它判书名行，不另抄字面量。</summary>
    internal const string TitleSuffix = "国家史";

    /// <summary>是否是独立成行的卷题。空行/正文返回 false。</summary>
    internal static bool IsSection(string pLine)
    {
        if (string.IsNullOrEmpty(pLine)) return false;
        return pLine == Preamble || pLine == CountryNames || pLine == Dynasties
            || pLine == Timeline || pLine == Notes || pLine == Relations || pLine == Power
            || pLine == Restoration || pLine == RestorationClaim || pLine == RestorationFailed || pLine == RestorationPeace
            || pLine == Kings || pLine == Supplement || pLine == Genealogy;
    }
}
