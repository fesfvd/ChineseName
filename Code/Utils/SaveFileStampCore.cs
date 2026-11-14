namespace Chinese_Name.utils;

/// <summary>
/// 「这次存档的地图文件是否真的写到磁盘」的判据（纯逻辑，不引用游戏类型）。
///
/// 背景：原版 <c>SaveManager.saveMapData</c> 在写盘失败时删掉临时文件后
/// **照旧返回 SavedMap**，所以补丁的 <c>__result != null</c> 无法判断成功。成功路径必过
/// <c>Toolbox.MoveSafely(tmp, 地图文件)</c>，于是目标地图文件的存在性、长度与写入时间
/// 至少有一项会前进；失败路径则一项都不动。
///
/// 目标文件名由 <c>pCompress</c> 决定：手动存档写 <c>map.wbox</c>，自动存档
/// （<c>saveWorldToDirectory(..., pCompress:false, ...)</c>）写 <c>map.wbax</c>。
/// 判据刻意保守：拿不准时返回 false（不写账本），宁可账本停在上一代，也不写进一个
/// 没确认落盘的槽，制造「地图旧、账本新」的时空错位。
/// </summary>
public struct SaveFileStamp
{
    public bool Exists;
    public long Length;
    public long WriteTicksUtc;

    public SaveFileStamp(bool pExists, long pLength, long pWriteTicksUtc)
    {
        Exists = pExists;
        Length = pLength;
        WriteTicksUtc = pWriteTicksUtc;
    }
}

public static class SaveFileStampCore
{
    /// <summary>压缩存档的地图文件名（手动存档）。</summary>
    public const string MAP_FILE_NAME_COMPRESSED = "map.wbox";

    /// <summary>非压缩存档的地图文件名（自动存档）。</summary>
    public const string MAP_FILE_NAME_UNCOMPRESSED = "map.wbax";

    /// <summary>与原版 saveMapData 的 pCompress 分支同口径：true 写 wbox，false 写 wbax。</summary>
    public static string MapFileName(bool pCompress)
    {
        return pCompress ? MAP_FILE_NAME_COMPRESSED : MAP_FILE_NAME_UNCOMPRESSED;
    }

    /// <summary>
    /// 写盘后是否与写盘前不同。文件不存在一律视为未写入。
    /// 时间戳只要**变了**就算写入，不要求前进：系统时钟回拨、网络盘/虚拟机的粗粒度时间戳
    /// 都可能让 mtime 倒退，那种情况下「倒退」同样是重写过的证据，判成未写入会把整代账本
    /// 静默丢掉（审查 S4）。长度变化仍作为兜底（时间戳粒度太粗时可能完全相同）。
    /// </summary>
    public static bool WrittenAfter(SaveFileStamp pBefore, SaveFileStamp pAfter)
    {
        if (!pAfter.Exists) return false;
        if (!pBefore.Exists) return true;
        if (pAfter.WriteTicksUtc != pBefore.WriteTicksUtc) return true;
        return pAfter.Length != pBefore.Length;
    }
}
