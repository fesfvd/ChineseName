#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>工作包 C：本纪导出器（纯文本 / Markdown）。</summary>
    private static IEnumerable<(string Name, Action<string> Run)> ChronicleExportCases()
    {
        yield return ("Markdown chronicle has a title, one paragraph per reign and a prose lineage", ExportMarkdownSections);
        yield return ("Plain-text chronicle carries no Markdown marks", ExportPlainTextHasNoMarks);
        yield return ("Empty ledger and unknown kingdom id export readable placeholders", ExportEmptyAndMissing);
        yield return ("Export writes inside the save folder and reads back", ExportWritesIntoFolder);
        yield return ("卷一 keeps its own events; 卷二 only takes out-of-reign events", ExportOrdersChronology);
        yield return ("Ordinary builds aggregate by decade in the exported chronicle", ExportAggregatesBuilds);
        yield return ("Legacy record without stats exports 失载 instead of zeros", ExportLegacyRecord);
        yield return ("D104：本纪导出按朝分段，卷首点明本朝", ExportSplitsDynasties);
    }

    // ── 卷一/卷二/附卷：一份现成的三国账本 ──────────────────────────

    private static void ExportMarkdownSections(string folder)
    {
        KingdomLedger ledger = ExportLedger();
        string markdown = ChronicleExport.BuildMarkdown(ledger);

        Check(markdown.Contains("# 《测试王国》本纪"), "H1 title names the kingdom: " + FirstLine(markdown));
        Check(markdown.Contains("卷首"), "chapter 1: preamble");
        Check(markdown.Contains("测试王国，国号"), "preamble names the kingdom");
        Check(markdown.Contains("国号「承」"), "preamble keeps the realm name");
        Check(markdown.Contains("十二年至"), "preamble opens at the first accession");
        Check(markdown.Contains("二百五十年"), "preamble closes at the current year");
        Check(markdown.Contains("传三主"), "preamble counts the reigns");
        Check(markdown.Contains("凡战五役，胜三，败一，和一"), "preamble sums every war, zeroes omitted");
        Check(!markdown.Contains("零胜") && !markdown.Contains("零败") && !markdown.Contains("零和"),
            "no zero tallies leak into the preamble");
        Check(markdown.Contains("城 9 座、民 310 口"), "preamble closes on the last snapshot");

        Equal(3, ExportCount(markdown, "### 第"), "each reign gets its own paragraph");
        Check(markdown.Contains("### 第一任"), "first reign heading");
        Check(markdown.Contains("### 第二任"), "second reign heading");
        Check(markdown.Contains("### 第三任"), "third reign heading");
        Check(markdown.Contains("名讳：继业"), "reign paragraph names the king");
        Check(markdown.Contains("名号：承武 · 承孝武王"), "reign paragraph carries era and realm-aware royal title");
        Check(markdown.Contains("庙号：太祖"), "reign paragraph carries the temple name");
        Check(markdown.Contains("王号：承孝武王"), "royal title reads realm + posthumous + 王");
        Check(markdown.Contains("在位：二十九年"), "reign length is inclusive, same as country history");

        // 节内后续事件保留绝对年，不重复此前已出现的年号附注。
        Check(markdown.Contains("二十三年，宗室作乱，讨平之。"),
            "event keeps absolute year 23 and its exact recorded text");
        Check(markdown.Contains("卷 二") || markdown.Contains("卷二"), "chapter 2: supplement");
        Check(markdown.Contains("未有补编可考。"), "the fixture has no out-of-span event");
        Check(markdown.Contains("附卷"), "appendix: lineage");
        Check(markdown.Contains("承业传继业"), "lineage reads predecessor to successor in prose");
        Check(markdown.Contains("长子"), "lineage keeps the relationship word");
        Check(markdown.Contains("直系"), "lineage keeps the kinship degree");
        Check(!markdown.Contains("tier "), "lineage hides the internal tier");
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
        Check(plain.Contains("二十三年，宗室作乱，讨平之。"),
            "plain export keeps absolute year 23 and its exact recorded text");
        Check(plain.Contains("承业传继业"), "plain export keeps the lineage prose");
    }

    private static void ExportEmptyAndMissing(string folder)
    {
        KingdomLedger empty = new KingdomLedger { kingdomId = 601, name = "空国" };

        string emptyMarkdown = ChronicleExport.BuildMarkdown(empty);
        Check(emptyMarkdown.Length > 0, "empty ledger still exports something");
        Check(emptyMarkdown.Contains("《空国》本纪"), "empty ledger keeps the book title");
        Check(emptyMarkdown.Contains("国号失载"), "empty ledger says the realm is unknown");
        Check(emptyMarkdown.Contains("空国，国号失载"), "empty ledger has no span");
        Check(emptyMarkdown.Contains("疆域失载"), "empty ledger has no territory");
        Check(emptyMarkdown.Contains("未有本纪可考。"), "empty ledger says there is no reign");
        Check(emptyMarkdown.Contains("未有补编可考。"), "empty ledger says there is no supplement");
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

        // 两份文件都必须落在模组导出根下、各自的动作目录里：导出不能写到真实存档或游戏根目录。
        // 单件导出自己开动作（ExportCenter.Write 隐式 BeginRun），plain 与 markdown 各得一个时间戳目录。
        string plainDir = Path.GetDirectoryName(ownedPlain) ?? string.Empty;
        string markdownDir = Path.GetDirectoryName(ownedMarkdown) ?? string.Empty;
        Check(Path.GetFileName(plainDir) == ExportCenter.Kind.Chronicle
              && Path.GetFileName(markdownDir) == ExportCenter.Kind.Chronicle,
            "both exports land in the chronicle category folder");
        Check(ActionRootPattern.IsMatch(Path.GetFileName(Path.GetDirectoryName(plainDir) ?? string.Empty))
              && ActionRootPattern.IsMatch(Path.GetFileName(Path.GetDirectoryName(markdownDir) ?? string.Empty)),
            "each single export gets its own timestamped action folder");

        string noPath;
        Check(!ChronicleExport.TryWrite(999999L, false, out noPath), "unknown kingdom id writes nothing");
        Equal<string>(null, noPath, "no path is reported for a failed export");
    }

    private static void ExportOrdersChronology(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 602, name = "编年国" };

        ReignRecord first = new ReignRecord
        {
            seq = 1, year = 10, reignEndYear = 21, endKind = "Death", toId = 6201, toName = "甲王"
        };
        // 故意乱序插入：导出必须自己按年排，不能信写入顺序。
        first.events.Add(new ReignEvent(40, ReignEvent.WAR, "战五。"));
        first.events.Add(new ReignEvent(20, ReignEvent.BUILD, "城二。"));
        first.events.Add(new ReignEvent(30, ReignEvent.LAW, "律四。"));
        first.events.Add(new ReignEvent(22, ReignEvent.DISASTER, "甲事。"));
        ledger.records.Add(first);

        ReignRecord second = new ReignRecord
        {
            seq = 2, year = 23, reignEndYear = 100, endKind = "Death", toId = 6202, toName = "乙王"
        };
        second.events.Add(new ReignEvent(15, ReignEvent.DIVISION, "灾一。"));
        second.events.Add(new ReignEvent(25, ReignEvent.DIPLOMACY, "盟三。"));
        second.events.Add(new ReignEvent(22, ReignEvent.PEOPLE, "乙事。"));
        ledger.records.Add(second);

        string markdown = ChronicleExport.BuildMarkdown(ledger);

        // 卷一：任内事件按年；跨任的 22/30/40 不留在甲王节，即位前的 15 不留在乙王节。
        int firstStart = markdown.IndexOf("### 第一任", StringComparison.Ordinal);
        int secondStart = markdown.IndexOf("### 第二任", StringComparison.Ordinal);
        Check(firstStart >= 0 && secondStart > firstStart, "reign paragraphs appear in order");
        string firstReign = markdown.Substring(firstStart, secondStart - firstStart);
        Check(firstReign.Contains("城二。"), "the first reign keeps its in-span event");
        Check(!firstReign.Contains("甲事。") && !firstReign.Contains("律四。") && !firstReign.Contains("战五。"),
            "the first reign drops events after its end year");

        // 卷二补编：只收任外事件，按年；同年按账本先后，甲王（seq 1）在乙王（seq 2）之前。
        int chronicleStart = markdown.IndexOf("卷二", StringComparison.Ordinal);
        Check(chronicleStart >= 0 && chronicleStart > secondStart, "supplement chapter exists");

        string secondReign = markdown.Substring(secondStart, chronicleStart - secondStart);
        Check(secondReign.Contains("盟三。"), "the second reign keeps its in-span event");
        Check(!secondReign.Contains("灾一。") && !secondReign.Contains("乙事。"),
            "the second reign drops events before its accession");
        string chronicle = markdown.Substring(chronicleStart);

        int year15 = chronicle.IndexOf("灾一。", StringComparison.Ordinal);
        int year22First = chronicle.IndexOf("甲事。", StringComparison.Ordinal);
        int year22Second = chronicle.IndexOf("乙事。", StringComparison.Ordinal);
        int year30 = chronicle.IndexOf("律四。", StringComparison.Ordinal);
        int year40 = chronicle.IndexOf("战五。", StringComparison.Ordinal);

        Check(year15 >= 0 && year22First > year15 && year22Second > year22First
              && year30 > year22Second && year40 > year30,
            "the supplement orders out-of-reign events by year, then by reign seq");
        Check(!chronicle.Contains("城二。") && !chronicle.Contains("盟三。"),
            "in-reign events never appear twice in the supplement");

        Check(chronicle.Contains(ChronicleEvents.YearText(22) + "，甲事。"),
            "supplement events keep their classical year prefix");
        Equal(1, ExportCount(markdown, "城二。"), "the in-reign event is written once");
        Equal(1, ExportCount(markdown, "战五。"), "the cross-reign event is written once");
    }

    private static void ExportAggregatesBuilds(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 604, name = "营建国" };
        ReignRecord record = new ReignRecord
        {
            seq = 1, year = 10, reignEndYear = 50, endKind = "Death", toName = "营建王"
        };
        record.events.Add(new ReignEvent(12, ReignEvent.BUILD, "筑新城甲。", ReignTag.NewCity));
        record.events.Add(new ReignEvent(14, ReignEvent.BUILD, "于乙起市集。",
            ReignTag.WithBuildType(ReignTag.None, ReignTag.BuildTypeMarket)));
        record.events.Add(new ReignEvent(16, ReignEvent.BUILD, "于丁起神庙。",
            ReignTag.WithBuildType(ReignTag.None, ReignTag.BuildTypeTemple)));
        record.events.Add(new ReignEvent(18, ReignEvent.BUILD, "于丙起码头。",
            ReignTag.WithBuildType(ReignTag.None, ReignTag.BuildTypeDocks)));
        ledger.records.Add(record);

        string plain = ChronicleExport.BuildPlainText(ledger);
        Check(plain.Contains("筑新城甲。"), "a new city stays a single line");
        Check(plain.Contains("于丁起神庙。"), "a temple stays a single line");
        Check(plain.Contains("十四年至十八年，起市集一所、码头一座。"),
            "ordinary builds collapse into one decade sentence: " + plain);
        Check(!plain.Contains("于乙起市集。") && !plain.Contains("于丙起码头。"),
            "the folded build lines do not survive individually");
        Check(plain.Contains("卷二　补编") && plain.Contains("未有补编可考。"),
            "a reign with no out-of-span event leaves the supplement empty");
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
        Check(markdown.Contains("王号：旧档王"), "a king without a posthumous title falls back to realm + 王, not country + 王");
        Check(markdown.Contains("是年无大事。"), "a reign without events says so");
        Check(markdown.Contains("疆域失载"), "preamble also refuses to invent a territory");
        Check(markdown.Contains("五年"), "span still opens at the only accession");

        string plain = ChronicleExport.BuildPlainText(ledger);
        Check(plain.Length > 0 && plain.Contains("旧王"), "legacy record exports as plain text too");
    }

    // ── 夹具与小工具 ──────────────────────────────────────────────

    private static KingdomLedger ExportLedger()
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 600, name = "测试王国" };

        ReignRecord first = new ReignRecord
        {
            seq = 1, year = 12, reignEndYear = 40, endSnapshotFinalized = true, dynastyIndex = 1, fromId = -1L, fromName = "（无记录）", toId = 6001L, toName = "承业",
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
            seq = 2, year = 40, reignEndYear = 60, endSnapshotFinalized = true, dynastyIndex = 1, fromId = 6001L, fromName = "承业", toId = 6002L, toName = "继业",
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
            seq = 3, year = 60, dynastyIndex = 1, fromId = 6002L, fromName = "继业", toId = 6003L, toName = "承嗣",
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

    private static void ExportSplitsDynasties(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 621, name = "测试王国" };
        ledger.records.Add(new ReignRecord
        {
            seq = 1, year = 100, fromId = -1L, toId = 1L, toName = "太祖", realm = "天池",
            accessionKind = AccessionKinds.LawfulAccession, dynastyGeneration = 1, statsKnown = false
        });
        ledger.records.Add(new ReignRecord
        {
            seq = 2, year = 130, fromId = 1L, toId = 2L, toName = "太宗", realm = "天池",
            accessionKind = AccessionKinds.LawfulAccession, dynastyGeneration = 2, statsKnown = false
        });
        ledger.records.Add(new ReignRecord
        {
            seq = 3, year = 160, fromId = 2L, toId = 3L, toName = "玄晶", realm = "玄晶",
            accessionKind = AccessionKinds.DynastyFounded, dynastyGeneration = 1, statsKnown = false
        });

        string plain = ChronicleExport.BuildPlainText(ledger);
        Check(plain.Contains("历二朝"), "preamble counts dynasties: " + plain);
        Check(!plain.Contains("本朝："), "preamble no longer prints form labels");
        Check(plain.Contains("前朝　天池"), "export marks the old dynasty");
        Check(plain.Contains("本朝　玄晶"), "export marks the current dynasty");
        Equal(1, ExportCount(plain, "第一任"), "reign ordinals are continuous across country history");
        Check(plain.Contains("第三任"), "new dynasty retains country ordinal");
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
