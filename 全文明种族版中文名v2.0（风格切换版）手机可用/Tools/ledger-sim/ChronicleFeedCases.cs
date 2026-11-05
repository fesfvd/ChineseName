#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>工作包 B：原版播报接管（映射 / 去重 / 无国不抛 / 开关）。</summary>
    private static IEnumerable<(string Name, Action<string> Run)> ChronicleFeedCases()
    {
        yield break;
    }
}
#endif
