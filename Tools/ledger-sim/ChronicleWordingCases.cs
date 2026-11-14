#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// D146 国史/全史/君主表文案回归：终结句按终结方式分派、死因列只放死因、
    /// 世界全史从元年编年（首年有事件与无事件两支）。
    /// 链接真实 ChronicleExport / ExportTables / WorldChronicle，不复制被测逻辑。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> ChronicleWordingCases()
    {
        yield return ("国史：改朝的前朝写改朝，不写终局失载", CountryEndDynastyFallKeepsItsWord);
        yield return ("国史：终结方式与城民都失载才写终局失载", CountryEndUnknownKindFallsBack);
        yield return ("国史：国除缺城民统计仍写亡", CountryEndRemovedWithoutStats);
        yield return ("君主表：无死亡记录的君主死因列留空", ReignDeathCauseLeftBlank);
        yield return ("世界全史：第一年有事件即用元年标题", WorldChronicleYearOneWithEvent);
        yield return ("世界全史：第一年无事件补卷首元年节", WorldChronicleOpeningYear);
        yield return ("世界总览：起讫同年只写一次年，失载照旧占位", WorldOverviewSpan);
    }

    /// <summary>前朝政体在 CountryHistoryReport 里结构性没有城民快照，但终结方式已知，不能读成失载。</summary>
    private static void CountryEndDynastyFallKeepsItsWord(string folder)
    {
        PolityKingdom(1201L, 12011L, 12012L, "郑国", 200, 250);
        Date.CurrentYear = 300;

        string text = ChronicleExport.BuildCountryHistory(1201L, false, 1);
        string endLine = LineWith(text, "改朝");
        Check(endLine != null, "前朝终结句应存在");
        Check(endLine != null && endLine.Contains("二百五十年，改朝"), "终结句按 EndKindText 写改朝");
        Check(!text.Contains("终局失载"), "改朝有终结词，不得再写终局失载");
        Check(text.Contains("末王太祖"), "前朝终结句仍写末王");
    }

    /// <summary>旧档：改了朝却丢了终结方式，且前朝无城民快照——这才是「终局失载」的适用面。</summary>
    private static void CountryEndUnknownKindFallsBack(string folder)
    {
        PolityKingdom(1202L, 12021L, 12022L, "梁国", 200, 250);
        Date.CurrentYear = 300;

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(1202L, out record), "国家档案应存在");
        Check(record != null && record.dynasties.Count > 0, "前朝档案应存在");
        record.dynasties[0].endKind = string.Empty;

        string text = ChronicleExport.BuildCountryHistory(1202L, false, 1);
        string endLine = LineWith(text, "终局失载");
        Check(endLine != null, "终结方式与城民都缺时写终局失载");
        Check(endLine != null && !endLine.Contains("改朝"), "失载时不得编造终结方式");
        Check(endLine != null && !endLine.Contains("，亡"), "失载时不得编造亡国");
    }

    /// <summary>国除是已知终结方式：城民统计缺失只少一段统计，不把「亡」换成失载。</summary>
    private static void CountryEndRemovedWithoutStats(string folder)
    {
        Date.CurrentYear = 700;
        LineageLedger.RecordCountryFounded(1203L, "宋国", 600, string.Empty);
        LineageLedger.RecordCountryEnded(1203L, "宋国", 700, 3L, "宋炎", -1, -1, false, "国除");

        string text = ChronicleExport.BuildCountryHistory(1203L, false);
        Check(text.Contains("七百年，亡"), "国除写亡");
        Check(!text.Contains("终局失载"), "终结方式已知时不写终局失载");
    }

    /// <summary>死因列只放死因：没有死亡记录就留空，不拿「在位」冒充。</summary>
    private static void ReignDeathCauseLeftBlank(string folder)
    {
        Date.CurrentYear = 250;
        Kingdom kingdom = MakeKingdom(1204L);
        kingdom.name = "甲国";
        Actor king = Make(12041L, "甲君", age: 40);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
        kingdom.king = king;
        World.world.kingdoms.Add(kingdom);

        string csv = ExportTables.ReignsCsv();
        string row = LineWith(csv, "1204,");
        Check(row != null, "君主表应有该国一行");
        string[] fields = row == null ? new string[0] : row.Split(',');
        Equal(13, fields.Length, "君主表一行 13 列");
        Equal(string.Empty, fields.Length > 9 ? fields[9] : "<缺列>", "无死亡记录时死因列留空");
        Equal(string.Empty, fields.Length > 10 ? fields[10] : "<缺列>", "无死亡记录时卒年列留空");
        Check(fields.Length > 9 && fields[9] != "在位" && fields[9] != "去位",
            "死因列不拿「在位/去位」冒充");
    }

    /// <summary>第一年就有事：该节标题必须是「元年」，不是 Year() 的「一年」，也不另补卷首。</summary>
    private static void WorldChronicleYearOneWithEvent(string folder)
    {
        LineageLedger.RecordCountryFounded(1205L, "甲国", 1, string.Empty);

        WorldChronicleBook book = WorldChronicle.Build();
        Equal(1, book.sections.Count, "第一年有事件时只有一节");
        Equal(1, book.sections[0].year, "该节即第一年");
        Equal("元年", book.sections[0].title, "第一年写元年");
        Equal(1, book.itemCount, "不另补卷首占位条");
        Equal("元年\n　　甲国立国。", book.PlainText(), "正文不带年份，年份只在节标题");
    }

    /// <summary>第一年无大事：补一节卷首「元年」定场句，只记世界开头，不编事件。</summary>
    private static void WorldChronicleOpeningYear(string folder)
    {
        LineageLedger.RecordCountryFounded(1206L, "甲国", 15, string.Empty);

        WorldChronicleBook book = WorldChronicle.Build();
        Equal(2, book.sections.Count, "卷首元年节加立国年");
        Equal(1, book.sections[0].year, "卷首节在元年");
        Equal("元年", book.sections[0].title, "卷首节标题写元年");
        Equal(1, book.sections[0].entries.Count, "卷首节只有定场句");
        Equal(WorldChronicle.OpeningNotice, book.sections[0].entries[0].text, "定场句取单一事实源常量");
        Equal(WorldChronicle.RankOpening, book.sections[0].entries[0].rank, "定场句用卷首专用排序档");
        Equal(2, book.itemCount, "卷首定场句计入条目数");
        Equal("元年\n　　世界初开，尚无纪事。\n\n十五年\n　　甲国立国。", book.PlainText(), "全史正文布局");
    }

    /// <summary>
    /// 世界总览「已亡之国」的起讫列：同年不写成「X — X」；跨年照写起止；
    /// 任一端失载照旧写「失载 — X」。
    /// </summary>
    private static void WorldOverviewSpan(string folder)
    {
        Date.CurrentYear = 513;

        LineageLedger.RecordCountryFounded(1207L, "甲国", 500, string.Empty);
        LineageLedger.RecordCountryEnded(1207L, "甲国", 500, 12071L, "甲末王", 1, 10, true, "国除");

        LineageLedger.RecordCountryFounded(1208L, "乙国", 480, string.Empty);
        LineageLedger.RecordCountryEnded(1208L, "乙国", 505, 12081L, "乙末王", 1, 10, true, "国除");

        LineageLedger.RecordCountryFounded(1209L, "丙国", 470, string.Empty);
        LineageLedger.RecordCountryEnded(1209L, "丙国", 490, 12091L, "丙末王", 1, 10, true, "国除");
        CountryRecord noStart;
        Check(LineageLedger.TryGetCountry(1209L, out noStart), "丙国档案应存在");
        if (noStart != null) noStart.Root().foundedYear = 0;

        string text = ExportTables.Overview(513);

        string same = LineWith(text, "甲国");
        Check(same != null, "同年而亡之国应在已亡之国");
        Check(same != null && same.Contains("五百年　　一年"), "同年起讫只写一次年: " + same);
        Check(same != null && !same.Contains(" — "), "同年不写破折号: " + same);

        string cross = LineWith(text, "乙国");
        Check(cross != null && cross.Contains("四百八十年 — 五百零五年"), "跨年照写起止: " + cross);

        string oneEnd = LineWith(text, "丙国");
        Check(oneEnd != null && oneEnd.Contains("失载 — 四百九十年"), "起年失载保留占位: " + oneEnd);
    }
}
#endif
