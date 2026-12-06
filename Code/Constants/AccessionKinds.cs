namespace Chinese_Name.constants;

/// <summary>
/// 继位来路（ReignRecord.accessionKind）取值的唯一来源。
///
/// 这些字符串会原样写进存档账本，是旧档契约的一部分：
///   - 只增不改：新增来路新写一个值，绝不动已有字符串，否则旧档按字符串比对朝界会全错；
///   - 判朝界、判史笔、写账本都引这里，不许再散落字面量。
/// </summary>
internal static class AccessionKinds
{
    /// <summary>异姓改朝／择贤改朝／断统承统开新朝。DynastyEpochs 以它切朝界。</summary>
    internal const string DynastyFounded = "DynastyFounded";

    /// <summary>
    /// 旧档篡位来路。现行领主代立用 DynastyFounded，主动夺位另用 CoupFoundedDynasty。
    /// </summary>
    internal const string Usurped = "Usurped";

    internal const string CoupWithinDynasty = "CoupWithinDynasty";
    internal const string CoupFoundedDynasty = "CoupFoundedDynasty";

    internal static bool EndsDynastyByUsurpation(string kind) => kind == Usurped || kind == CoupFoundedDynasty;

    internal static bool IsActiveCoup(string kind) => kind == CoupWithinDynasty || kind == CoupFoundedDynasty;
    internal static bool IsUsurpation(string kind) => kind == Usurped || IsActiveCoup(kind);

    /// <summary>同朝内的正常继位（父死子继、旁支入继等）。</summary>
    internal const string LawfulAccession = "LawfulAccession";

    /// <summary>
    /// 空悬期满的临时执政（宪法 5.4.2／5.5.5，v1.35）：把王位交给境内现成的男城主维持秩序。
    /// 不切朝界、不算承统、不换太祖；政权层记 Provisional。旧档里不存在该值，只增不改。
    /// </summary>
    internal const string Provisional = "Provisional";

    /// <summary>
    /// 是否切朝：旧两值及非宗室主动夺位；宗室夺位续朝（宪法5.10.9）。
    /// 判朝界一律走这里，不要在调用处逐个比字符串。
    /// </summary>
    internal static bool StartsDynasty(string pKind)
    {
        return pKind == DynastyFounded || pKind == Usurped || pKind == CoupFoundedDynasty;
    }
}

internal static class DynastyFoundingCause
{
    internal const string Founded = "Founded";
    internal const string LordSuccession = "LordSuccession";
    internal const string SageSuccession = "SageSuccession";
    internal const string PartitionSuccession = "PartitionSuccession";
    internal const string CoupUsurpation = "CoupUsurpation";
    internal const string RestorationWithdrawal = "RestorationWithdrawal";
}
