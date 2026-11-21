namespace Chinese_Name.utils;

/// <summary>
/// 诊断快照的写盘节流（D161）：按上次写盘耗时放大间隔，写盘最多占 5% 的墙钟时间。
///
/// 账本（cn_lineage_ledger.diag.json）与宗子表（cn_lineage_chief_terms.diag.json）两处
/// 各写一份快照，节流必须共用同一套公式：倍数改一处，两个快照的稀写节奏才不会分叉。
/// 纯整数运算，不碰 Unity 与游戏类型，可直链进 Tools/ledger-sim。
/// </summary>
internal static class DiagnosticPacing
{
    /// <summary>起步窗口：窗口内的事件仍在内存里，等下一次 Flush 或 Save 一并落盘。</summary>
    internal const int MinIntervalMs = 1500;

    /// <summary>上限：再大的账本也只保证 30 秒内落一次诊断快照。</summary>
    internal const int MaxIntervalMs = 30000;

    /// <summary>写盘耗时到间隔的倍数：20 倍即写盘最多占 5% 的墙钟时间。</summary>
    internal const int CostFactor = 20;

    /// <summary>下次写盘间隔：0 或负代价（未计到）落回起步窗口，极大代价封顶。</summary>
    internal static int Next(int pCostMs)
    {
        if (pCostMs <= 0) return MinIntervalMs;
        long next = (long)pCostMs * CostFactor;
        if (next <= MinIntervalMs) return MinIntervalMs;
        if (next >= MaxIntervalMs) return MaxIntervalMs;
        return (int)next;
    }
}
