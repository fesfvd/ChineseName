namespace Chinese_Name.constants;

/// <summary>
/// 立国来源（<see cref="Chinese_Name.debug.CountryRecord.origin"/>）取值的唯一来源。
///
/// 与 <see cref="AccessionKinds"/> 同一套契约：字符串原样入档、只增不改，
/// 中文名只给显示层用，切换写这里，不再散落字面量。
/// 空串表示失载（旧档与无法判定的路径），显示为「来源失载」，绝不补猜。
/// </summary>
internal static class CountryOrigins
{
    /// <summary>自发建国：本国城主以上位者自立（原版 makeNewCivKingdom 的常规路径）。</summary>
    internal const string Founded = "Founded";

    /// <summary>叛乱建国：打清君侧旗号起兵夺地自立（SuccessionEffects.ExecuteRebellion）。</summary>
    internal const string RebellionFounded = "RebellionFounded";

    /// <summary>原版普通叛乱自立。</summary>
    internal const string UprisingFounded = "UprisingFounded";
    internal const string CivilUprisingFounded = "CivilUprisingFounded";

    /// <summary>断统割据自立：前朝无嗣，分地时诸侯据地立国（SuccessionEffects.PerformPartition）。</summary>
    internal const string Seceded = "Seceded";

    /// <summary>创世放置：世界生成时已存在的国，没有本模组可考的立国事件。</summary>
    internal const string DivinePlaced = "DivinePlaced";

    /// <summary>亡国重建：留值不写（宪法 C16 灭国不复辟），只供未来显式路径使用。</summary>
    internal const string Restored = "Restored";

    /// <summary>国史与导出用中文名；空串与未知值都写「来源失载」，不伪造来源。</summary>
    internal static string Text(string pOrigin)
    {
        switch (pOrigin)
        {
            case Founded: return "自立建国";
            case RebellionFounded: return "起兵清君侧，遂立国";
            case UprisingFounded: return "起兵自立";
            case CivilUprisingFounded: return "民变胜后立国";
            case Seceded: return "前朝无嗣，割据自立";
            case DivinePlaced: return "创世放置";
            case Restored: return "亡国重建";
            default: return "来源失载";
        }
    }
}
