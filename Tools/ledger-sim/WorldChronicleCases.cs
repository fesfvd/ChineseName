#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// 世界全史（世界尺度大事记）纯逻辑回归：只收立国/亡国/改朝/分裂/大战五类，
    /// 裂国三条只留子国一条，战争起年失载不补假年份，按年分节、同年按档排序。
    /// 链接真实 Code/Debug/WorldChronicle.cs，不复制被测逻辑。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> WorldChronicleCases()
    {
        yield return ("世界全史：空账本成空书，正文空串", WorldChronicleEmptyLedger);
        yield return ("世界全史：只收五类，改名/得失城/备注不进", WorldChronicleFiltersNonChronicleEvents);
        yield return ("世界全史：裂国只写子国一条，同年子国 Founded 不重复", WorldChronicleSplitOnce);
        yield return ("世界全史：国除才写亡国并带末王，改朝之亡不进", WorldChronicleEndedOnlyWhenRemoved);
        yield return ("世界全史：大战开战/收场与胜负伤亡", WorldChronicleWars);
        yield return ("世界全史：战争起年失载不补假年份", WorldChronicleWarStartUnknownSkipped);
        yield return ("世界全史：同年按立国→分裂→改朝→开战→收场→亡国排", WorldChronicleSameYearRankOrder);
        yield return ("世界全史：分节标题用汉字纪年，正文可导出", WorldChronicleYearTitleAndPlainText);
    }

    private static void WorldChronicleEmptyLedger(string folder)
    {
        WorldChronicleBook book = WorldChronicle.Build();
        Check(book.IsEmpty, "empty ledger: book must be empty");
        Equal(0, book.sections.Count, "empty ledger: no sections");
        Equal(0, book.itemCount, "empty ledger: no items");
        Equal(string.Empty, book.PlainText(), "empty ledger: PlainText is empty");
    }

    private static void WorldChronicleFiltersNonChronicleEvents(string folder)
    {
        Date.CurrentYear = 42;
        // 城池转属写 CityLost + CityTaken，改名写 Renamed，备注写 Note——都不是全史五类。
        LineageLedger.RecordCountryCityTransfer(9001L, "边城", 101L, "甲国", 102L, "乙国", 42, "");
        LineageLedger.RecordCountryRenamed(101L, "甲国", "甲新国", 43, "");
        LineageLedger.RecordCountryEvent(101L, CountryEventKind.Note, 44, -1L, -1L, null,
            string.Empty, "甲新国", "备注");

        WorldChronicleBook book = WorldChronicle.Build();
        Check(book.IsEmpty, "rename/city transfer/note must not enter world chronicle");
        Equal(0, book.itemCount, "no items from non-chronicle events");
        Equal(string.Empty, book.PlainText(), "non-chronicle events produce empty text");
    }

    private static void WorldChronicleSplitOnce(string folder)
    {
        Date.CurrentYear = 30;
        LineageLedger.RecordCountryFounded(201L, "母国", 10, "");
        // 裂国一次写三条：子国 Founded、母国 SplitOff、子国 SplitFrom；全史只留子国视角。
        Check(LineageLedger.RecordCountrySplit(201L, "母国", 202L, "子国", 30, ""), "split recorded");

        WorldChronicleBook book = WorldChronicle.Build();
        Equal(2, book.itemCount, "parent founding plus one split line, child founding folded in");

        WorldChronicleSection splitYear = FindWorldChronicleSection(book, 30);
        Check(splitYear != null, "split year section exists");
        Equal(1, splitYear.entries.Count, "one line for the whole split event");
        Equal(WorldChronicle.RankSplit, splitYear.entries[0].rank, "split rank");
        Equal("子国自母国分出。", splitYear.entries[0].text, "split sentence");

        string text = book.PlainText();
        Check(!text.Contains("子国立国"), "child founding is not repeated");
        Check(text.Contains("母国立国。"), "parent founding stays");
    }

    private static void WorldChronicleEndedOnlyWhenRemoved(string folder)
    {
        Date.CurrentYear = 20;
        LineageLedger.RecordCountryFounded(301L, "宋国", 10, "");
        LineageLedger.RecordCountryEnded(301L, "宋国", 20, 7L, "宋炎", 0, 0, true, "国除");

        LineageLedger.RecordCountryFounded(302L, "郑国", 10, "");
        LineageLedger.RecordCountryEnded(302L, "郑国", 20, 8L, "郑伯", 0, 0, true, "改朝");
        // 前朝之亡（DynastyFall）国家不亡，全史不得写「郑国亡」。
        CountryRecord fallen;
        Check(LineageLedger.TryGetCountry(302L, out fallen), "fallen country exists");
        fallen.Current().endKind = CountryEndKind.DynastyFall;

        WorldChronicleBook book = WorldChronicle.Build();
        Equal(3, book.itemCount, "two foundings plus one removed country");

        string text = book.PlainText();
        Check(text.Contains("宋国亡，末王宋炎。"), "removed country names its last king");
        Check(!text.Contains("郑国亡"), "dynasty fall is not a country death");
    }

    private static void WorldChronicleWars(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom attacker = MakeKingdom(401L);
        attacker.name = "商";
        Kingdom defender = MakeKingdom(402L);
        defender.name = "周";
        World.world.kingdoms.Add(attacker);
        World.world.kingdoms.Add(defender);

        War first = WarFixture(attacker, defender, 9401L, "牧野之战", "商王");
        LineageLedger.RecordWarStart(attacker, defender, first);
        Date.CurrentYear = 105;
        first.data.winner = WarWinner.Attackers;
        first.data.dead_attackers = 10;
        first.data.dead_defenders = 20;
        first.Ended = true;
        LineageLedger.RecordWarClosed(first);

        Date.CurrentYear = 110;
        War second = WarFixture(attacker, defender, 9402L, "守土之战", "商王");
        LineageLedger.RecordWarStart(attacker, defender, second);
        Date.CurrentYear = 111;
        second.data.winner = WarWinner.Defenders;
        second.Ended = true;
        LineageLedger.RecordWarClosed(second);

        Date.CurrentYear = 120;
        War third = WarFixture(attacker, defender, 9403L, "弭兵之役", "商王");
        LineageLedger.RecordWarStart(attacker, defender, third);
        Date.CurrentYear = 121;
        third.data.winner = WarWinner.Peace;
        third.Ended = true;
        LineageLedger.RecordWarClosed(third);

        WorldChronicleBook book = WorldChronicle.Build();
        Equal(6, book.itemCount, "three wars produce one start and one end line each");

        string text = book.PlainText();
        Check(text.Contains("商伐周，役曰「牧野之战」。"), "war start carries the war title");
        Check(text.Contains("「牧野之战」罢，商克之。两国死者30人。"), "attacker win with casualties");
        Check(text.Contains("「守土之战」罢，周却敌。"), "defender win");
        Check(text.Contains("「弭兵之役」罢，罢兵。"), "peace ending");

        // 开战年 100/110/120、收场年 105/111/121 各归各节，不给收场补开战年。
        WorldChronicleSection startYear = FindWorldChronicleSection(book, 100);
        WorldChronicleSection endYear = FindWorldChronicleSection(book, 105);
        Check(startYear != null && endYear != null, "war start and end land in their own years");
        Equal(WorldChronicle.RankWarStart, startYear.entries[0].rank, "start line rank at year 100");
        Equal(WorldChronicle.RankWarEnd, endYear.entries[0].rank, "end line rank at year 105");
    }

    private static void WorldChronicleWarStartUnknownSkipped(string folder)
    {
        Date.CurrentYear = 120;
        Kingdom attacker = MakeKingdom(411L);
        attacker.name = "秦";
        Kingdom defender = MakeKingdom(412L);
        defender.name = "赵";
        World.world.kingdoms.Add(attacker);
        World.world.kingdoms.Add(defender);

        // 没走 RecordWarStart：账本里这一役起年 -1 且 startUnknown，收场年真实。
        War ghost = WarFixture(attacker, defender, 9411L, "长平之役", "");
        ghost.data.winner = WarWinner.Peace;
        ghost.Ended = true;
        LineageLedger.RecordWarClosed(ghost);

        WorldChronicleBook book = WorldChronicle.Build();
        Equal(1, book.itemCount, "unknown start year yields no start line");
        WorldChronicleSection section = FindWorldChronicleSection(book, 120);
        Check(section != null, "real end year section exists");
        Equal(WorldChronicle.RankWarEnd, section.entries[0].rank, "only the ending line is written");
        Check(!book.PlainText().Contains("役曰"), "no start line with a guessed year");
    }

    private static void WorldChronicleSameYearRankOrder(string folder)
    {
        Date.CurrentYear = 60;
        LineageLedger.RecordCountryFounded(501L, "甲国", 60, "");
        LineageLedger.RecordCountrySplit(502L, "母国", 503L, "子国", 60, "");
        LineageLedger.RecordCountryFounded(504L, "旧国", 10, "");
        LineageLedger.RecordCountryDynastyChanged(504L, "旧号", "旧国", "新国", 60, "");

        Kingdom attacker = MakeKingdom(511L);
        attacker.name = "商";
        Kingdom defender = MakeKingdom(512L);
        defender.name = "周";
        World.world.kingdoms.Add(attacker);
        World.world.kingdoms.Add(defender);
        War war = WarFixture(attacker, defender, 9511L, "某役", "商王");
        LineageLedger.RecordWarStart(attacker, defender, war);
        war.data.winner = WarWinner.Peace;
        war.Ended = true;
        LineageLedger.RecordWarClosed(war);

        LineageLedger.RecordCountryFounded(505L, "亡国", 10, "");
        LineageLedger.RecordCountryEnded(505L, "亡国", 60, 9L, "末王", 0, 0, true, "国除");

        WorldChronicleBook book = WorldChronicle.Build();
        WorldChronicleSection section = FindWorldChronicleSection(book, 60);
        Check(section != null, "year 60 section exists");
        int[] expected =
        {
            WorldChronicle.RankFounded, WorldChronicle.RankSplit, WorldChronicle.RankDynasty,
            WorldChronicle.RankWarStart, WorldChronicle.RankWarEnd, WorldChronicle.RankEnded
        };
        Equal(expected.Length, section.entries.Count, "six lines in year 60");
        for (int i = 0; i < expected.Length; i++)
        {
            Equal(expected[i], section.entries[i].rank, "rank order at position " + i);
        }
        Check(book.PlainText().Contains("旧国改国号为「新」。"), "dynasty change uses the new realm in quotes");
    }

    private static void WorldChronicleYearTitleAndPlainText(string folder)
    {
        Date.CurrentYear = 27;
        LineageLedger.RecordCountryFounded(601L, "甲国", 27, "");

        WorldChronicleBook book = WorldChronicle.Build();
        Equal(1, book.sections.Count, "one section");
        Equal(27, book.sections[0].year, "section year");
        Equal("二十七年", book.sections[0].title, "year title uses Chinese numerals");
        Equal("二十七年\n　　甲国立国。", book.PlainText(), "plain text layout");
    }

    private static WorldChronicleSection FindWorldChronicleSection(WorldChronicleBook pBook, int pYear)
    {
        for (int i = 0; i < pBook.sections.Count; i++)
        {
            if (pBook.sections[i].year == pYear) return pBook.sections[i];
        }
        return null;
    }
}
#endif
