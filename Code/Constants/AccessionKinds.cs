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
    /// <summary>异姓改朝/篡位开新朝。DynastyEpochs 以它切朝界。</summary>
    internal const string DynastyFounded = "DynastyFounded";

    /// <summary>同朝内的正常继位（父死子继、旁支入继等）。</summary>
    internal const string LawfulAccession = "LawfulAccession";
}
