#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>工作包 A：六类编年事件的文本、年份与挂载。</summary>
    private static IEnumerable<(string Name, Action<string> Run)> ChronicleEventCases()
    {
        yield break;
    }
}
#endif
