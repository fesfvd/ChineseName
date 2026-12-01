namespace Chinese_Name.utils;

/// <summary>
/// 史书虚数倍率：导出史书时把人口、兵力、阵亡按倍数放大。
///
/// 为什么要放大：WorldBox 一个世界只有两三千人、一城百来口，直接写进史书是
/// 「民 2585 口、两国死者 93 人」——像村口械斗，不是王国兴亡。史书毕竟是给后人
/// 读的叙事文本，玩家拿它当底稿写史，数字得落在古代政权的量级上。
///
/// 为什么只放大这三样：城数、疆格是**实数**。把「城 22 座」放大成 880 座，
/// 地图上还是 22 座城，一读就穿；人口兵力才是史书里本来就取约数的项。
///
/// 为什么只作用于导出：阅读窗口里的数字要与游戏内面板对得上，玩家在窗口看到
/// 「民 103400 口」而 HUD 写 2585，只会以为算出错。所以窗口走 1 倍，
/// 导出入口临时压入 <see cref="ExportFactor"/>，出完立刻恢复。
/// 这条分叉是用户 2026-11-24 定的（验收单 §83「导出与阅读视图同文」由此失效）。
/// </summary>
public static class ChronicleScale
{
    /// <summary>导出倍率。40 → 全图 2585 人成 10.3 万口、一城约 4700 人、一战阵亡三千七。</summary>
    public const int ExportFactor = 40;

    /// <summary>当前倍率；1 = 照实写（窗口、工具链、推演都用这个）。</summary>
    private static int _factor = 1;

    public static int Factor => _factor;

    /// <summary>按当前倍率换算。0 与负数（缺载哨兵）原样返回，不许把「无载」乘成「无载×40」。</summary>
    public static int Of(int pValue)
    {
        return pValue > 0 ? pValue * _factor : pValue;
    }

    /// <summary>压入一个倍率，返回旧值。必须与 <see cref="Pop"/> 成对，用 try/finally 保底。</summary>
    public static int Push(int pFactor)
    {
        int old = _factor;
        _factor = pFactor > 0 ? pFactor : 1;
        return old;
    }

    public static void Pop(int pPrevious)
    {
        _factor = pPrevious > 0 ? pPrevious : 1;
    }
}
