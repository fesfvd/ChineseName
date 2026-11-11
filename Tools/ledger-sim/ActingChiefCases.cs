#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace LedgerSim;

/// <summary>
/// 摄理者流水（D58）。宗祧无合法宗子时，空位期由内核按 6.4.1 选尊长摄理，性别按族法；
/// 「哪一任算摄理」必须与游戏里同一份实现，所以直接推演 ActingChiefs 的任期编码。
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
        yield return ("D117：皇家空位期由男性尊长摄理，补王同年转正后不再标摄理",
            RoyalVacancyActingThenPromotion);
        yield return ("D117：同人两任摄理，转正只撤当前任期，早年任期仍标",
            PromotionKeepsEarlierActingTerms);
        yield return ("D117：旧档只有裸 id 仍能读出，清理一人不误伤他人",
            LegacyBareIdStillReadable);
        yield return ("D117：普通氏族尊长摄理照旧，合法继位只撤自己的任期",
            CommonClanActingUnaffected);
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

    /// <summary>
    /// D117：皇家空位期的账本表现。旧路径把选人交回原版 getNextChief（按年龄取族内最年长，
    /// 可能是女性），再被记成终身摄理；新路径由内核按 6.5.1 只选男性尊长，补王后同一任期转正。
    /// </summary>
    private static void RoyalVacancyActingThenPromotion(string folder)
    {
        // y130 老王崩、王位 SuccessionPending：内核选男性尊长 101 摄理，不写 last_chief_*。
        string raw = ActingChiefs.Append(string.Empty, 101L, 130);
        ChiefTerm regent = new ChiefTerm { Id = 101L, StartYear = 130 };
        Check(DisplaysAsActing(raw, regent), "空位期由男性尊长摄理");
        Check(!ActingChiefs.Contains(raw, 102L, 130),
            "女性 102 不摄理：6.5.1 的性别闸门必须体现在流水里");

        // 读档补设/补丁重入会重复记账：同一任期只能留一条，否则流水被撑满。
        raw = ActingChiefs.Append(raw, 101L, 130);
        Equal("101@130", raw, "同一任期重复记账只留一条");

        // 同年新王正是这位尊长：after_king_set 补齐册立，清掉当前任期的摄理标记。
        raw = ActingChiefs.Remove(raw, regent.Id, regent.StartYear);

        Equal(string.Empty, raw, "转正后摄理流水清空");
        Check(!DisplaysAsActing(raw, regent), "新王的本任期显示为合法宗子，不再挂摄理");
    }

    /// <summary>
    /// D117：同一人两任摄理（早年被立、后来又摄理）时，转正只撤当前任期；
    /// 旧实现按 id 命中，会把这个人所有任期一起洗掉或一起标错。
    /// </summary>
    private static void PromotionKeepsEarlierActingTerms(string folder)
    {
        string raw = ActingChiefs.Append(string.Empty, 101L, 100);
        raw = ActingChiefs.Append(raw, 101L, 130);
        ChiefTerm early = new ChiefTerm { Id = 101L, StartYear = 100 };
        ChiefTerm current = new ChiefTerm { Id = 101L, StartYear = 130 };
        Check(DisplaysAsActing(raw, early) && DisplaysAsActing(raw, current),
            "同一人的两任摄理都按任期标记");

        raw = ActingChiefs.Remove(raw, 101L, 130);

        Equal("101@100", raw, "只撤 130 年这一任");
        Check(DisplaysAsActing(raw, early), "早年的摄理任期仍是摄理");
        Check(!DisplaysAsActing(raw, current), "当前任期已转正");
    }

    /// <summary>
    /// D117：旧档是契约。旧格式的 acting_chiefs 只有裸 id，必须仍能读出；
    /// 清理一个任期不能把别人的旧标记一起删掉。
    /// </summary>
    private static void LegacyBareIdStillReadable(string folder)
    {
        string raw = "101;202";
        Check(ActingChiefs.Contains(raw, 101L, 130), "裸 id 无任期信息，任意年都按摄理读出");
        Check(ActingChiefs.Contains(raw, 202L, 140), "另一个裸 id 同样可读");
        Check(ActingChiefs.Contains(raw, 101L), "旧的两参查询保持可用");

        string trimmed = ActingChiefs.Remove(raw, 101L, 130);
        Equal("202", trimmed, "清理一人只删他自己的裸 id");
        Check(ActingChiefs.Contains(trimmed, 202L, 140), "他人的旧标记原样保留");

        // 新旧混档：带年份的只匹配当年，裸 id 仍按人匹配。
        string mixed = "101;202@140;303@150";
        Check(ActingChiefs.Contains(mixed, 202L, 140), "带年份的同年命中");
        Check(!ActingChiefs.Contains(mixed, 202L, 141), "带年份的异年不命中");
        Check(ActingChiefs.Contains(mixed, 101L, 141), "裸 id 仍按人命中");
    }

    /// <summary>
    /// D117：普通氏族无合法人时仍由尊长摄理（本次修复只动皇家空位期）；
    /// 后来的合法宗子到位只清自己的任期，不能把前任摄理洗成合法。
    /// </summary>
    private static void CommonClanActingUnaffected(string folder)
    {
        ChiefTerm former = new ChiefTerm { Id = 200L, StartYear = 120 };
        ChiefTerm regent = new ChiefTerm { Id = 201L, StartYear = 130 };
        ChiefTerm heir = new ChiefTerm { Id = 202L, StartYear = 131 };

        string raw = ActingChiefs.Append(string.Empty, 201L, 130);
        // 合法继承人 202 到位：clearActingTerm 对没摄理过的人必须是空操作。
        raw = ActingChiefs.Remove(raw, 202L, 131);

        Check(DisplaysAsActing(raw, regent), "普通氏族的尊长摄理照旧");
        Check(!DisplaysAsActing(raw, heir), "合法继位的 202 不标摄理");
        Check(!DisplaysAsActing(raw, former), "更早的合法宗子 200 不标摄理");
        Equal("201@130", raw, "清理未摄理者不产生副作用");
    }

    /// <summary>UI 的实际判据：按这一任的起始年查摄理流水（旧档裸 id 仍按人命中）。</summary>
    private static bool DisplaysAsActing(string pRaw, ChiefTerm pTerm)
    {
        return ActingChiefs.Contains(pRaw, pTerm.Id, pTerm.StartYear);
    }

    private sealed class ChiefTerm
    {
        public long Id;
        public int StartYear;
    }
}
#endif