#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>工作包 C：本纪导出器（纯文本 / Markdown）。</summary>
    private static IEnumerable<(string Name, Action<string> Run)> ChronicleExportCases()
    {
        yield return ("Markdown chronicle has a title, one paragraph per reign and a lineage arrow", ExportMarkdownSections);
        yield return ("Plain-text chronicle carries no Markdown marks", ExportPlainTextHasNoMarks);
        yield return ("Empty ledger and unknown kingdom id export readable placeholders", ExportEmptyAndMissing);
        yield return ("Export writes inside the save folder and reads back", ExportWritesIntoFolder);
        yield return ("Chronicle merges events by year and orders same-year ties by reign seq", ExportOrdersChronology);
        yield return ("Legacy record without stats exports 失载 instead of zeros", ExportLegacyRecord);
    }

    // ── 卷一/卷二/附卷：一份现成的三国账本 ──────────────────────────

    private static void ExportMarkdownSections(string folder)
    {
        KingdomLedger ledger = ExportLedger();
        string markdown = ChronicleExport.BuildMarkdown(ledger);

        Check(markdown.Contains("# 《测试王国》本纪"), "H1 title names the kingdom: " + FirstLine(markdown));
        Check(markdown.Contains("卷首"), "chapter 1: preamble");
        Check(markdown.Contains("国名：测试王国"), "preamble names the kingdom");
        Check(markdown.Contains("国号：承"), "preamble keeps the realm name");
        Check(markdown.Contains("起讫：第 12 年"), "preamble opens at the first accession");
        Check(markdown.Contains("第 250 年"), "preamble closes at the current year");
        Check(markdown.Contains("在位：3 人"), "preamble counts the reigns");
        Check(markdown.Contains("战事：胜 3 · 败 1 · 和 1"), "preamble sums every war");
        Check(markdown.Contains("终域：城 9 座，民 310 口"), "preamble closes on the last snapshot");

        Equal(3, ExportCount(markdown, "### 第"), "each reign gets its own paragraph");
        Check(markdown.Contains("### 第一任"), "first reign heading");
        Check(markdown.Contains("### 第二任"), "second reign heading");
        Check(markdown.Contains("### 第三任"), "third reign heading");
        Check(markdown.Contains("名讳：继业"), "reign paragraph names the king");
        Check(markdown.Contains("名号：承武 · 承孝武王"), "reign paragraph carries era and realm-aware royal title");
        Check(markdown.Contains("庙号：太祖"), "reign paragraph carries the temple name");
        Check(markdown.Contains("王号：承孝武王"), "royal title reads realm + posthumous + 王");
        Check(markdown.Contains("在位：28 年"), "reign length runs to the next accession");

        // 事件行必须按年号纪年起头：「承武十二年，宗室作乱，讨平之。」
        Check(markdown.Contains(ChronicleText.EraYear("承武", 23, 12) + "，宗室作乱，讨平之。"),
            "event lines start with an era year");
        Check(markdown.Contains("卷 二") || markdown.Contains("卷二"), "chapter 2: chronicle");
        Check(markdown.Contains("附卷"), "appendix: lineage");
        Check(markdown.Contains("承业 → 继业"), "lineage draws an arrow from predecessor to successor");
        Check(markdown.Contains("长子"), "lineage keeps the relationship word");
        Check(markdown.Contains("直系"), "lineage keeps the kinship degree");
        Check(markdown.Contains("tier 1"), "lineage quotes the succession tier");
        Check(markdown.Contains("复辟"), "lineage marks a restored king");
        Check(markdown.Contains("绝嗣"), "lineage marks an extinction succession");
    }

    private static void ExportPlainTextHasNoMarks(string folder)
    {
        string plain = ChronicleExport.BuildPlainText(ExportLedger());

        Check(plain.Length > 0, "plain export is not empty");
        Check(!plain.Contains("#"), "plain export has no heading marks");
        Check(!plain.Contains("*"), "plain export has no emphasis marks");
        Check(!plain.Contains("`"), "plain export has no code marks");
        Check(!plain.Contains("[]("), "plain export has no link marks");
        Check(plain.Contains("《测试王国》本纪"), "plain export keeps the book title");
        Check(plain.Contains("第一任"), "plain export still numbers the reigns");
        Check(plain.Contains(ChronicleText.EraYear("承武", 23, 12) + "，宗室作乱，讨平之。"),
            "plain export keeps the era-dated event line");
        Check(plain.Contains("承业 → 继业"), "plain export keeps the lineage arrow");
    }

    private static void ExportEmptyAndMissing(string folder)
    {
        KingdomLedger empty = new KingdomLedger { kingdomId = 601, name = "空国" };

        string emptyMarkdown = ChronicleExport.BuildMarkdown(empty);
        Check(emptyMarkdown.Length > 0, "empty ledger still exports something");
        Check(emptyMarkdown.Contains("《空国》本纪"), "empty ledger keeps the book title");
        Check(emptyMarkdown.Contains("国号：失载"), "empty ledger says the realm is unknown");
        Check(emptyMarkdown.Contains("起讫：未有记录"), "empty ledger has no span");
        Check(emptyMarkdown.Contains("终域：疆域失载"), "empty ledger has no territory");
        Check(emptyMarkdown.Contains("未有本纪可考。"), "empty ledger says there is no reign");
        Check(emptyMarkdown.Contains("未有编年可考。"), "empty ledger says there is no chronicle");
        Check(emptyMarkdown.Contains("未有世系可考。"), "empty ledger says there is no lineage");

        string emptyPlain = ChronicleExport.BuildPlainText(empty);
        Check(emptyPlain.Length > 0, "empty ledger exports plain text too");
        Check(!emptyPlain.Contains("#"), "empty plain export has no marks");

        string noLedgerMd = ChronicleExport.BuildMarkdown(999999L);
        Check(noLedgerMd.Length > 0, "unknown kingdom id still returns a readable note");
        Check(noLedgerMd.Contains("未找到"), "unknown kingdom id says so: " + noLedgerMd);

        string noLedgerPlain = ChronicleExport.BuildPlainText(999999L);
        Check(noLedgerPlain.Length > 0, "unknown kingdom id returns plain text too");
        Check(noLedgerPlain.Contains("未找到"), "unknown kingdom id plain text says so");

        string nullMarkdown = ChronicleExport.BuildMarkdown((KingdomLedger)null);
        Check(nullMarkdown.Length > 0, "null ledger still returns something");
        Check(!nullMarkdown.Contains("策划"), "null ledger does not invent a story");
    }

    private static void ExportWritesIntoFolder(string folder)
    {
        Kingdom kingdom = MakeKingdom(610);
        Actor king = Make(6101, "开国之君", age: 40);
        king.clan = new Clan { name = "测试氏" };
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1, "", king, false);

        KingdomLedger ledger;
        Check(LineageLedger.TryGet(610, out ledger), "ledger exists after the accession");
        ledger.records[0].events.Add(new ReignEvent(Date.getCurrentYear(), ReignEvent.BUILD, "筑宫室。"));
        LineageLedger.Save(folder);

        string plainPath;
        Check(ChronicleExport.TryWrite(610, false, out plainPath), "plain export writes to disk");
        string ownedPlain = OwnedSandbox.Current.RequireOwned(plainPath);
        Check(File.Exists(ownedPlain), "plain file exists: " + ownedPlain);
        Check(ownedPlain.EndsWith(".txt"), "plain export uses the txt suffix: " + ownedPlain);
        Check(ownedPlain.Contains("本纪_"), "plain file is named as a chronicle: " + ownedPlain);

        string body = File.ReadAllText(ownedPlain).TrimStart('\uFEFF');
        Check(body.Contains("第一任"), "written plain file keeps the reign paragraph");
        Check(body.Contains("筑宫室。"), "written plain file keeps the event");

        string markdownPath;
        Check(ChronicleExport.TryWrite(610, true, out markdownPath), "markdown export writes to disk");
        string ownedMarkdown = OwnedSandbox.Current.RequireOwned(markdownPath);
        Check(File.Exists(ownedMarkdown), "markdown file exists: " + ownedMarkdown);
        Check(ownedMarkdown.EndsWith(".md"), "markdown export uses the md suffix: " + ownedMarkdown);
        Check(!ReferenceEquals(plainPath, markdownPath) && plainPath != markdownPath,
            "the two exports do not overwrite each other");
        Check(File.ReadAllText(ownedMarkdown).TrimStart('\uFEFF').Contains("# "),
            "written markdown file keeps its heading");

        // 两份文件都必须落在本用例的存档目录里：导出不能写到真实存档或游戏根目录。
        string expectedFolder = ExportFold(folder);
        Equal(expectedFolder, ExportFold(Path.GetDirectoryName(ownedPlain) ?? string.Empty), "plain export lands in the save folder");
        Equal(expectedFolder, ExportFold(Path.GetDirectoryName(ownedMarkdown) ?? string.Empty), "markdown export lands in the save folder");

        string noPath;
        Check(!ChronicleExport.TryWrite(999999L, false, out noPath), "unknown kingdom id writes nothing");
        Equal<string>(null, noPath, "no path is reported for a failed export");
    }

    private static void ExportOrdersChronology(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 602, name = "编年国" };

        ReignRecord first = new ReignRecord { seq = 1, year = 10, toId = 6201, toName = "甲王" };
        // 故意乱序插入：导出必须自己按年排，不能信写入顺序。
        first.events.Add(new ReignEvent(40, ReignEvent.WAR, "战五。"));
        first.events.Add(new ReignEvent(20, ReignEvent.BUILD, "城二。"));
        first.events.Add(new ReignEvent(30, ReignEvent.LAW, "律四。"));
        first.events.Add(new ReignEvent(22, ReignEvent.DISASTER, "甲事。"));
        ledger.records.Add(first);

        ReignRecord second = new ReignRecord { seq = 2, year = 35, toId = 6202, toName = "乙王" };
        second.events.Add(new ReignEvent(15, ReignEvent.DIVISION, "灾一。"));
        second.events.Add(new ReignEvent(25, ReignEvent.DIPLOMACY, "盟三。"));
        second.events.Add(new ReignEvent(22, ReignEvent.PEOPLE, "乙事。"));
        ledger.records.Add(second);

        string markdown = ChronicleExport.BuildMarkdown(ledger);

        // 该任卷内：先年，同年保持插入先后（即位在前、战事在后是史书的次序）。
        int firstStart = markdown.IndexOf("### 第一任", StringComparison.Ordinal);
        int secondStart = markdown.IndexOf("### 第二任", StringComparison.Ordinal);
        Check(firstStart >= 0 && secondStart > firstStart, "reign paragraphs appear in order");
        string firstReign = markdown.Substring(firstStart, secondStart - firstStart);
        int inOrder20 = firstReign.IndexOf("城二。", StringComparison.Ordinal);
        int inOrder22 = firstReign.IndexOf("甲事。", StringComparison.Ordinal);
        int inOrder30 = firstReign.IndexOf("律四。", StringComparison.Ordinal);
        int inOrder40 = firstReign.IndexOf("战五。", StringComparison.Ordinal);
        Check(inOrder20 >= 0 && inOrder22 > inOrder20 && inOrder30 > inOrder22 && inOrder40 > inOrder30,
            "a reign lists its events by year, regardless of insertion order");

        // 编年：跨任合并，仍按年；同年按账本 seq，甲王（seq 1）在乙王（seq 2）之前。
        int chronicleStart = markdown.IndexOf("卷二", StringComparison.Ordinal);
        Check(chronicleStart >= 0, "chronicle chapter exists");
        string chronicle = markdown.Substring(chronicleStart);

        int year15 = chronicle.IndexOf("灾一。", StringComparison.Ordinal);
        int year20 = chronicle.IndexOf("城二。", StringComparison.Ordinal);
        int year22First = chronicle.IndexOf("甲事。", StringComparison.Ordinal);
        int year22Second = chronicle.IndexOf("乙事。", StringComparison.Ordinal);
        int year25 = chronicle.IndexOf("盟三。", StringComparison.Ordinal);
        int year30 = chronicle.IndexOf("律四。", StringComparison.Ordinal);
        int year40 = chronicle.IndexOf("战五。", StringComparison.Ordinal);

        Check(year15 >= 0 && year20 > year15 && year22First > year20 && year22Second > year22First
              && year25 > year22Second && year30 > year25 && year40 > year30,
            "chronicle orders every event by year, then by reign seq");

        Check(chronicle.Contains(ChronicleEvents.YearText(20) + "，城二。"),
            "chronicle prefixes the event with a classical year");
        Check(chronicle.Contains(ChronicleEvents.YearText(22) + "，甲事。"),
            "same-year events keep their classical year prefix");
    }

    private static void ExportLegacyRecord(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 603, name = "旧档国" };
        ledger.records.Add(new ReignRecord { seq = 1, year = 5, toName = "旧王", statsKnown = false });

        string markdown = ChronicleExport.BuildMarkdown(ledger);
        Check(markdown.Contains("### 第一任"), "a lone legacy record still gets a reign paragraph");
        Check(markdown.Contains("疆域：失载"), "missing snapshots read 失载, not a row of zeros");
        Check(markdown.Contains("战事：失载"), "missing war tallies read 失载");
        Check(markdown.Contains("名号：名号失载"), "missing titles read 失载");
        Check(markdown.Contains("庙号：无庙号"), "a king without a temple name says so");
        Check(markdown.Contains("王号：王号未定"), "a king who has not stepped down has no royal title");
        Check(markdown.Contains("是年无大事。"), "a reign without events says so");
        Check(markdown.Contains("终域：疆域失载"), "preamble also refuses to invent a territory");
        Check(markdown.Contains("起讫：第 5 年"), "span still opens at the only accession");

        string plain = ChronicleExport.BuildPlainText(ledger);
        Check(plain.Length > 0 && plain.Contains("旧王"), "legacy record exports as plain text too");
    }

    // ── 夹具与小工具 ──────────────────────────────────────────────

    private static KingdomLedger ExportLedger()
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 600, name = "测试王国" };

        ReignRecord first = new ReignRecord
        {
            seq = 1, year = 12, fromId = -1L, fromName = "（无记录）", toId = 6001L, toName = "承业",
            relation = "首任", tier = "—", degree = (int)KinDegree.Unrelated,
            dynastyGeneration = 1, generationKnown = true, realm = "承",
            statsKnown = true,
            reignCities = 4, reignPopulation = 123, endCities = 6, endPopulation = 200,
            warWon = 2, warLost = 1, warPeace = 0, deadOurs = 30, deadTheirs = 60,
            era = "承武", temple = "太祖", posthumous = "孝武"
        };
        first.events.Add(new ReignEvent(17, ReignEvent.ACCESSION, "即位，改元承武。"));
        first.events.Add(new ReignEvent(20, ReignEvent.WAR, "伐西羌，克之。"));
        first.events.Add(new ReignEvent(23, ReignEvent.REVOLT, "宗室作乱，讨平之。"));
        first.events.Add(new ReignEvent(26, ReignEvent.TERRITORY, "城6→8，民200→260。"));
        first.events.Add(new ReignEvent(29, ReignEvent.DIVISION, "诸子分封，国分为三。"));
        ledger.records.Add(first);

        ReignRecord second = new ReignRecord
        {
            seq = 2, year = 40, fromId = 6001L, fromName = "承业", toId = 6002L, toName = "继业",
            relation = "长子", tier = "1", degree = (int)KinDegree.Direct,
            dynastyGeneration = 2, generationKnown = true, realm = "承",
            statsKnown = true,
            reignCities = 6, reignPopulation = 200, endCities = 9, endPopulation = 300,
            warWon = 1, warLost = 0, warPeace = 1, deadOurs = 20, deadTheirs = 50,
            era = "继武", temple = "太宗", posthumous = "文"
        };
        second.events.Add(new ReignEvent(41, ReignEvent.ACCESSION, "即位，改元继武。"));
        second.events.Add(new ReignEvent(44, ReignEvent.DISASTER, "大旱，民饥。"));
        second.events.Add(new ReignEvent(47, ReignEvent.BUILD, "筑城于东鄙。"));
        second.events.Add(new ReignEvent(49, ReignEvent.DIPLOMACY, "遣使结盟。"));
        second.events.Add(new ReignEvent(50, ReignEvent.LAW, "定田律。"));
        second.events.Add(new ReignEvent(52, ReignEvent.PEOPLE, "流民归附。"));
        ledger.records.Add(second);

        ReignRecord third = new ReignRecord
        {
            seq = 3, year = 60, fromId = 6002L, fromName = "继业", toId = 6003L, toName = "承嗣",
            relation = "侄孙", tier = "3", degree = (int)KinDegree.Collateral,
            dynastyGeneration = 3, generationKnown = true, realm = "承",
            restored = true,
            statsKnown = true,
            reignCities = 9, reignPopulation = 300, endCities = 9, endPopulation = 310,
            warWon = 0, warLost = 0, warPeace = 0,
            era = "承光", temple = "世宗", posthumous = "昭"
        };
        third.events.Add(new ReignEvent(61, ReignEvent.ACCESSION, "即位，改元承光。"));
        ledger.records.Add(third);

        return ledger;
    }

    private static int ExportCount(string pHaystack, string pNeedle)
    {
        int count = 0;
        int index = 0;
        while ((index = pHaystack.IndexOf(pNeedle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += pNeedle.Length;
        }
        return count;
    }

    private static string ExportFold(string pFolder)
    {
        return pFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static string FirstLine(string pText)
    {
        if (string.IsNullOrEmpty(pText)) return string.Empty;
        int end = pText.IndexOf('\n');
        return end < 0 ? pText : pText.Substring(0, end);
    }
}
#endif
