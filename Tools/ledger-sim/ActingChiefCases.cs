#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace LedgerSim;

/// <summary>
/// 摄理者流水（D58）。宗祧不立女，女性由原版回退选出时只摄理、不进宗子表；
/// 「哪些 id 算摄理」这件事必须与游戏里同一份实现，所以直接推演 ActingChiefs。
/// </summary>
internal static partial class Program
{
    private static IEnumerable<(string Name, Action<string> Run)> ActingChiefCases()
    {
        yield return ("Acting chief register appends and dedupes by id",
            ActingChiefAppendDedupe);
        yield return ("Acting chief register drops the oldest entries past capacity",
            ActingChiefCapacity);
        yield return ("Acting chief lookup is exact, never a substring match",
            ActingChiefLookupExact);
        yield return ("Acting chief register tolerates empty and padded raw data",
            ActingChiefEmpty);
    }

    private static void ActingChiefAppendDedupe(string folder)
    {
        string raw = ActingChiefs.Append(string.Empty, 11L);
        Equal("11", raw, "first acting chief is written alone");

        raw = ActingChiefs.Append(raw, 12L);
        Equal("11;12", raw, "second acting chief is appended after the first");

        // 读档补设、复位会重复 setChief：同一人只能留一条，否则流水被撑满、
        // 真正的早期摄理者会被挤掉。
        raw = ActingChiefs.Append(raw, 11L);
        Equal("12;11", raw, "the same chief is moved to the tail, not duplicated");
        Equal(2, ActingChiefs.Count(raw), "count ignores the duplicate");
    }

    private static void ActingChiefCapacity(string folder)
    {
        string raw = string.Empty;
        for (int i = 1; i <= ActingChiefs.Capacity + 5; i++) raw = ActingChiefs.Append(raw, i);

        Equal(ActingChiefs.Capacity, ActingChiefs.Count(raw), "register never exceeds the past_chiefs cap");
        Check(!ActingChiefs.Contains(raw, 1L), "the oldest entries are dropped first");
        Check(ActingChiefs.Contains(raw, ActingChiefs.Capacity + 5L), "the newest entry is always kept");
    }

    private static void ActingChiefLookupExact(string folder)
    {
        string raw = "7;70;700";

        Check(ActingChiefs.Contains(raw, 7L), "exact id matches");
        Check(!ActingChiefs.Contains("70;700", 7L), "a shorter id is not matched inside a longer one");
        Check(!ActingChiefs.Contains(raw, 0L), "invalid ids never match");
    }

    private static void ActingChiefEmpty(string folder)
    {
        Equal(0, ActingChiefs.Count(string.Empty), "empty register has no entries");
        Check(!ActingChiefs.Contains(null, 5L), "null register matches nothing");

        // 旧档或坏档里可能留有空段：解析时跳过，不能让 ";;" 变成一个 0 号摄理者。
        string raw = ActingChiefs.Append(" 3 ;; 4 ", 5L);
        Equal("3;4;5", raw, "blank segments are dropped and ids are trimmed");
    }
}
#endif