#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>D146 传承核查文案：统计口径、关系列、内部标识、量词。用例全部读真实导出文本。</summary>
    private static IEnumerable<(string Name, Action<string> Run)> LineageReportTextCases()
    {
        yield return ("D146：本朝序号按朝内任次、全史按通任，统计行与表不再各说一套", ReportSeqFollowsScope);
        yield return ("D146：关系列与旁支写谱系称谓，不写「无共同祖先」原始证据", ReportRelationUsesChronicleLabel);
        yield return ("D146：法统事件不打印裸 actor id 与事务 id", ReportLawEventsHideInternalIds);
        yield return ("D146：辅政记录 note 写中文摄理类型", ReportRegentNoteIsChinese);
        yield return ("D146：空位原因码写进 note 前翻成中文", ReportPendingNoteIsChinese);
        yield return ("D146：在位纪略的城与民带量词", ReportReignStatsHaveMeasureWords);
    }

    private static void ReportSeqFollowsScope(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(9601);
        kingdom.data.past_rulers.Add(new LeaderEntry { id = 99991L, name = "史前王", timestamp_ago = 500.0 });

        Actor first = Make(96011L, "太祖", age: 50);
        World.world.units.Add(first);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, first, false);

        Actor second = Make(96012L, "世宗", father: 96011L, parent1: 96011L, age: 30);
        World.world.units.Add(second);
        Date.CurrentYear = 130;
        LineageLedger.RecordAccession(kingdom, 96011L, "太祖", second, false);

        Actor usurper = Make(96013L, "新太祖", age: 40);
        World.world.units.Add(usurper);
        Date.CurrentYear = 160;
        LineageLedger.CurrentAccessionKind = AccessionKinds.DynastyFounded;
        try { LineageLedger.RecordAccession(kingdom, 96012L, "世宗", usurper, false); }
        finally { LineageLedger.CurrentAccessionKind = string.Empty; }
        kingdom.king = usurper;
        Date.CurrentYear = 170;

        string current = ReadReport(LineageReport.Export(kingdom, DynastyScope.Current));
        string[] currentRows = ReportTableRows(current);
        Equal(1, currentRows.Length, "current scope lists only the reigning dynasty");
        Equal("1", currentRows[0], "current scope numbers the reign inside its dynasty");
        string currentHistory = SectionTo(current, "本纪（编年）", "旁支与改朝逐条");
        Check(Regex.IsMatch(currentHistory, "(?m)^\\[1\\] "), "本纪 uses the in-dynasty number");
        Check(!Regex.IsMatch(currentHistory, "(?m)^\\[3\\] "), "global volume must not leak into 本纪");
        string stats = LineWith(current, "统计：");
        Check(stats != null && stats.Contains("继位 1 次"), "统计 line counts the scope: " + stats);

        string all = ReadReport(LineageReport.Export(kingdom, DynastyScope.All));
        string[] allRows = ReportTableRows(all);
        Equal(4, allRows.Length, "all scope adds the backfilled ruler");
        Equal("—", allRows[0], "backfilled row has no reign number");
        Equal("1", allRows[1], "all scope numbers the founding dynasty from one");
        Equal("2", allRows[2], "second reign of the founding dynasty");
        Equal("1", allRows[3], "new dynasty restarts its ordinal in all scope too (constitution 10.8.2)");
        string allHistory = SectionTo(all, "本纪（编年）", "旁支与改朝逐条");
        Check(Regex.IsMatch(allHistory, "(?m)^\\[1\\] "), "本纪 numbers the founding dynasty from one");
        Check(Regex.IsMatch(allHistory, "(?m)^\\[2\\] "), "本纪 second reign of the founding dynasty");
        Check(!Regex.IsMatch(allHistory, "(?m)^\\[3\\] "), "本纪 restarts at the new dynasty instead of continuing");
    }

    private static void ReportRelationUsesChronicleLabel(string folder)
    {
        Date.CurrentYear = 200;
        Kingdom kingdom = MakeKingdom(9602);
        Actor first = Make(96021L, "太祖", age: 50);
        World.world.units.Add(first);
        Date.CurrentYear = 100;
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, first, false);

        Actor second = Make(96022L, "世宗", father: 96021L, parent1: 96021L, age: 30);
        World.world.units.Add(second);
        Date.CurrentYear = 130;
        LineageLedger.RecordAccession(kingdom, 96021L, "太祖", second, false);

        KingdomLedger ledger;
        Check(LineageLedger.TryGet(kingdom.getID(), out ledger), "ledger exists");
        ReignRecord record = ledger.records[1];
        record.relation = "无共同祖先";
        record.degree = (int)KinDegree.Unrelated;
        record.sameClan = false;
        record.tier = "无血缘";
        record.note = "两边祖先表无交集，无共祖可考";

        string foreign = ReadReport(LineageReport.Export(kingdom, DynastyScope.Current));
        Equal("异姓", ReportTableCell(foreign, "2", 4), "表格关系列 uses the chronicle label");
        Check(Section(foreign, "旁支与改朝逐条").Contains("关系：异姓"),
            "旁支关系 uses the chronicle label too");
        Check(LineWith(foreign, "先君：太祖　关系：异姓") != null, "本纪先君关系 uses the same label");
        Check(!foreign.Contains("关系：无共同祖先"), "bare relation prose must not reach the export");
        Check(!foreign.Contains("（无血缘）"), "tier is not repeated after the label");

        record.sameClan = true;
        string sameClan = ReadReport(LineageReport.Export(kingdom, DynastyScope.Current));
        Equal("同族疏属", ReportTableCell(sameClan, "2", 4), "same-clan stranger gets its own label");
        Check(Section(sameClan, "旁支与改朝逐条").Contains("关系：同族疏属"),
            "旁支关系 follows the same-clan branch");
        Check(!sameClan.Contains("关系：无共同祖先"), "same-clan export still hides the raw evidence");
    }

    private static void ReportLawEventsHideInternalIds(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(9603);
        Actor first = Make(96031L, "太祖", age: 50);
        World.world.units.Add(first);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, first, false);

        Actor second = Make(96032L, "世宗", father: 96031L, parent1: 96031L, age: 30);
        World.world.units.Add(second);
        Date.CurrentYear = 130;
        LineageLedger.RecordAccession(kingdom, 96031L, "太祖", second, false);

        Actor usurper = Make(96033L, "新太祖", age: 40);
        World.world.units.Add(usurper);
        Date.CurrentYear = 160;
        LineageLedger.CurrentAccessionKind = AccessionKinds.DynastyFounded;
        try { LineageLedger.RecordAccession(kingdom, 96032L, "世宗", usurper, false); }
        finally { LineageLedger.CurrentAccessionKind = string.Empty; }

        bool carriesIds = false;
        foreach (LedgerEvent item in LineageLedger.LedgerEvents(kingdom.getID()))
            if (item.fromId >= 0L && item.toId >= 0L) carriesIds = true;
        Check(carriesIds, "the ledger still stores raw actor ids for law events");

        Date.CurrentYear = 170;
        string text = ReadReport(LineageReport.Export(kingdom, DynastyScope.All));
        string events = Section(text, "法统事件");
        Check(!events.Contains("tx="), "transaction id must stay internal");
        Check(!Regex.IsMatch(events, @"-?\d+ → -?\d+"), "actor ids must not be printed as an arrow pair");
        Check(LineWith(text, "旧朝结束：世宗") != null, "改朝 keeps its event note");
        Check(LineWith(text, "正常继位") != null, "lawful accession event is still listed");
        Check(LineWith(text, "新朝太祖") != null, "dynasty founding event is still listed");
    }

    private static void ReportRegentNoteIsChinese(string folder)
    {
        Date.CurrentYear = 300;
        Kingdom kingdom = MakeKingdom(9604);
        kingdom.data.set(DataS.regent_id, 96042L);
        kingdom.data.set(DataS.regent_kind, RegentKinds.Mother);

        Actor minor = Make(96041L, "幼主", age: 6);
        World.world.units.Add(minor);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, minor, false);

        LedgerEvent regency = null;
        foreach (LedgerEvent item in LineageLedger.LedgerEvents(kingdom.getID()))
            if (item.kind == "RegencyRecorded") regency = item;
        Check(regency != null, "regency event is recorded");
        Equal("幼主在位，辅政记录：母后", regency.note, "账本 note 写中文摄理类型");

        string text = ReadReport(LineageReport.Export(kingdom, DynastyScope.Current));
        Check(text.Contains("幼主在位，辅政记录：母后"), "导出 note 写中文摄理类型");
        Check(!text.Contains("Mother"), "regent enum must not reach the export");
        Check(LineWith(text, "幼主") != null, "状态列 still marks the minor reign");
    }

    private static void ReportPendingNoteIsChinese(string folder)
    {
        Date.CurrentYear = 250;
        Kingdom kingdom = MakeKingdom(9605);
        LineageLedger.RecordPending(kingdom, 96051L, "LORDS_NOT_ELIGIBLE");
        LineageLedger.RecordPending(kingdom, 96051L, "NO_QUALIFIED_MALE");

        IReadOnlyList<LedgerEvent> events = LineageLedger.LedgerEvents(kingdom.getID());
        Equal(2, events.Count, "two pending events are recorded");
        Equal("诸城主皆不合格", events[0].note, "城主不合格的原因写中文");
        Equal("无合格继承人", events[1].note, "无合格继承人的原因写中文");

        string text = ReadReport(LineageReport.Export(kingdom, DynastyScope.Current));
        Check(text.Contains("诸城主皆不合格") && text.Contains("无合格继承人"),
            "导出保留两条中文原因");
        Check(!text.Contains("LORDS_NOT_ELIGIBLE") && !text.Contains("NO_QUALIFIED_MALE"),
            "reason codes must not reach the export");
        Check(LineWith(text, "王位空悬") != null, "kind label is still rendered");
    }

    private static void ReportReignStatsHaveMeasureWords(string folder)
    {
        Date.CurrentYear = 130;
        Kingdom kingdom = MakeKingdom(9606);
        Actor first = Make(96061L, "太祖", age: 50);
        World.world.units.Add(first);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, first, false);

        Actor second = Make(96062L, "世宗", father: 96061L, parent1: 96061L, age: 30);
        World.world.units.Add(second);
        Date.CurrentYear = 160;
        LineageLedger.RecordAccession(kingdom, 96061L, "太祖", second, false);

        KingdomLedger ledger;
        Check(LineageLedger.TryGet(kingdom.getID(), out ledger), "ledger exists");
        ReignRecord record = ledger.records[1];
        record.statsKnown = true;
        record.reignCities = 4;
        record.reignPopulation = 9;
        record.endCities = 3;
        record.endPopulation = 6;
        record.warWon = 0;
        record.warLost = 0;
        record.warPeace = 0;
        record.deadOurs = 0;
        record.deadTheirs = 0;
        Date.CurrentYear = 170;

        string text = ReadReport(LineageReport.Export(kingdom, DynastyScope.Current));
        Check(LineWith(text, "城 4 座 → 3 座（−1）") != null, "城池带「座」量词");
        Check(LineWith(text, "民 9 口 → 6 口（−3）") != null, "人口写成「民 N 口」");
        Check(!text.Contains("城 4 → 3"), "old unquantified city wording must be gone");
        Check(!text.Contains("人口 9 → 6"), "old population wording must be gone");
    }

    private static string ReadReport(string pPath)
    {
        Check(!string.IsNullOrEmpty(pPath), "report path is returned");
        Check(File.Exists(pPath), "report file exists: " + pPath);
        return File.ReadAllText(pPath).TrimStart('\uFEFF');
    }

    /// <summary>表格「序号」列（跳过朝界标题与空行，遇到下一节即止）。</summary>
    private static string[] ReportTableRows(string pText)
    {
        string[] lines = pText.Split('\n');
        bool inTable = false;
        List<string> cells = new List<string>();
        foreach (string raw in lines)
        {
            string line = raw.TrimEnd('\r');
            string trimmed = line.Trim();
            if (!inTable)
            {
                if (trimmed.StartsWith("序号\t", StringComparison.Ordinal)) inTable = true;
                continue;
            }

            if (trimmed.StartsWith("法统事件", StringComparison.Ordinal)
                || trimmed.StartsWith("在位纪略", StringComparison.Ordinal)
                || trimmed.StartsWith("本纪（编年）", StringComparison.Ordinal)
                || trimmed.StartsWith("旁支与改朝逐条", StringComparison.Ordinal)) break;
            if (trimmed.Length == 0 || trimmed.StartsWith("【", StringComparison.Ordinal)) continue;
            if (trimmed.StartsWith("----", StringComparison.Ordinal)) continue;

            cells.Add(line.Split('\t')[0]);
        }
        return cells.ToArray();
    }

    private static string ReportTableCell(string pText, string pSeq, int pColumn)
    {
        Match match = Regex.Match(pText, "(?m)^" + Regex.Escape(pSeq) + "\\t[^\\n]*");
        Check(match.Success, "table row " + pSeq + " exists");
        string[] cells = match.Value.TrimEnd('\r').Split('\t');
        Check(cells.Length > pColumn, "table row " + pSeq + " has column " + pColumn);
        return cells[pColumn];
    }

    private static string Section(string pText, string pHeader)
    {
        int start = pText.IndexOf(pHeader, StringComparison.Ordinal);
        return start < 0 ? string.Empty : pText.Substring(start);
    }

    private static string SectionTo(string pText, string pHeader, string pStopHeader)
    {
        int start = pText.IndexOf(pHeader, StringComparison.Ordinal);
        if (start < 0) return string.Empty;
        int stop = pText.IndexOf(pStopHeader, start, StringComparison.Ordinal);
        return stop < 0 ? pText.Substring(start) : pText.Substring(start, stop - start);
    }
}
#endif
