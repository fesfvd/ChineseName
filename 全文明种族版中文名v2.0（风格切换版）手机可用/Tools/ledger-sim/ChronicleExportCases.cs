#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>工作包 C：本纪导出器（纯文本 / Markdown）。</summary>
    private static IEnumerable<(string Name, Action<string> Run)> ChronicleExportCases()
    {
        yield break;
    }
}
#endif
