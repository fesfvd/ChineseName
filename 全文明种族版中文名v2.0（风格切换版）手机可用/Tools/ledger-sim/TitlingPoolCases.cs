#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>工作包 C：谥法字库与庙号池（有出处 / 一朝不重号）。</summary>
    private static IEnumerable<(string Name, Action<string> Run)> TitlingPoolCases()
    {
        yield break;
    }
}
#endif
