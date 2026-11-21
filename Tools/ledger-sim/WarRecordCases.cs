#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using Newtonsoft.Json.Linq;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// D107：逐战事实（v10）、亡国本纪讫年、纪年/史笔回归。链接生产账本与导出源码，
    /// 只证明数据层与文本层，不证明 Harmony 的 startWar 挂接。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> WarRecordCases()
    {
        yield return ("v1.13：同役多守方与空位不追认，保存重载保持", RebellionParticipantsAndVacancy);
        yield return ("D107：逐战事实开局/收场往返，双方都可查", WarRecordRoundTrip);
        yield return ("D107：逐战事实按 War.data.id 幂等", WarRecordIdempotent);
        yield return ("D107：国史逐战写成一段，含战名/发动王/起止/胜负/伤亡", WarRecordCountryHistory);
        yield return ("v17：开战/收场双方国力与任期五项入库并往返", RealmStatsSnapshotRoundTrip);
        yield return ("v17：陷都并入本役收场句，不另起一条", CapitalFallFoldedIntoOutcome);
        yield return ("v17：国势节按首末两任写增减", SummaryTrendAcrossReigns);
        yield return ("D107：后加入的盟友写与战，不冒领发动者", WarRecordSecondaryAttacker);
        yield return ("D114：战事按开战年归因，起兵早于建国归首任", WarRecordAttributionAtStart);
        yield return ("D114：无名收场按参战国名单逐国补记且不重复", WarRecordClosedCreditsBothSides);
        yield return ("D107：v9 旧档没有 wars，战事回退旧事件平铺", WarRecordLegacyFallback);
        yield return ("D107：亡国本纪用 endedYear，末朝与在位年数正确", DeadKingdomChronicleEndsAtEndedYear);
        yield return ("D107：十至十九不写一十；附卷去｜与重复改朝；六子补第", ChronicleNumberAndMarkers);
    }

    private static void RebellionParticipantsAndVacancy(string folder)
    {
        Date.CurrentYear = 200;
        Kingdom old = MakeKingdom(880), first = MakeKingdom(881), second = MakeKingdom(882);
        foreach (var kingdom in new[] { old, first, second }) World.world.kingdoms.Add(kingdom);
        Actor gone = Make(8801, "故王", age: 40);
        World.world.units.Add(gone);
        LineageLedger.RecordAccession(old, -1, "", gone, false);
        old.king = null; // 有未闭合旧流水，但现场已经空位。
        War war = WarFixture(old, first, 9801, "争立之役", "");
        war.data.war_type = "rebellion";
        LineageLedger.RecordWarStart(old, first, war);
        war.data.list_defenders.Add(second.getID());
        LineageLedger.RecordWarParticipation(second, war);
        Equal(1, LineageLedger.GetWarsForKingdom(second.getID()).Count, "second defender sees same war");
        Actor next = Make(8802, "新王", age: 30);
        World.world.units.Add(next);
        LineageLedger.RecordAccession(old, gone.data.id, "故王", next, false);
        old.king = next;
        LineageLedger.Save(folder); Reload(folder);
        WarRecord record = LineageLedger.GetWarsForKingdom(old.getID())[0];
        Equal(9801L, record.id, "one war id after load");
        Equal(3, record.participants.Count, "all participants persisted");
        Equal(-1L, record.participants.Find(p => p.kingdomId == old.getID()).reignId, "vacancy stays unknown");
        war.Ended = true; war.data.winner = WarWinner.Attackers;
        LineageLedger.RecordWarClosed(war);
        KingdomLedger ledger; LineageLedger.TryGet(old.getID(), out ledger);
        Equal(0, ledger.records[0].warWon, "old king gets no vacant war");
        Equal(0, ledger.records[1].warWon, "new king gets no retroactive war");
    }

    private static War WarFixture(Kingdom pAttacker, Kingdom pDefender, long pId, string pName,
                                  string pStarter)
    {
        War war = new War
        {
            main_attacker = pAttacker,
            main_defender = pDefender,
            data = new WarData
            {
                id = pId,
                name = pName,
                war_type = "normal",
                main_attacker = pAttacker.getID(),
                main_defender = pDefender.getID(),
                started_by_actor_id = 11L,
                started_by_actor_name = pStarter,
                started_by_kingdom_id = pAttacker.getID(),
                started_by_kingdom_name = pAttacker.name
            }
        };
        war.data.list_attackers.Add(pAttacker.getID());
        war.data.list_defenders.Add(pDefender.getID());
        return war;
    }

    private static void WarRecordRoundTrip(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom attacker = MakeKingdom(701);
        attacker.name = "商";
        Kingdom defender = MakeKingdom(702);
        defender.name = "周";
        World.world.kingdoms.Add(attacker);
        World.world.kingdoms.Add(defender);

        War war = WarFixture(attacker, defender, 9001L, "牧野之战", "商王");
        WarRecord start = LineageLedger.RecordWarStart(attacker, defender, war);
        Check(start != null, "war start is recorded");
        Equal("牧野之战", start.name, "war name");
        Equal(100, start.startYear, "start year");
        Equal(11L, start.starterActorId, "starter actor id");
        Equal("商王", start.starterActorName, "starter actor name");
        Equal(1, LineageLedger.GetWarsForKingdom(701).Count, "attacker sees the war");
        Equal(1, LineageLedger.GetWarsForKingdom(702).Count, "defender sees the war");

        Date.CurrentYear = 105;
        war.data.winner = WarWinner.Attackers;
        war.data.dead_attackers = 10;
        war.data.dead_defenders = 20;
        LineageLedger.RecordWarEnd(attacker, war, LineageLedger.WAR_WON);

        WarRecord end = LineageLedger.GetWarsForKingdom(701)[0];
        Check(end.ended, "war is ended");
        Equal(105, end.endYear, "end year");
        Equal(LineageLedger.WAR_WINNER_ATTACKERS, end.winner, "winner");
        Equal(10, end.deadAttackers, "attacker losses");
        Equal(20, end.deadDefenders, "defender losses");

        LineageLedger.Save(folder);
        Reload(folder);
        List<WarRecord> reloaded = LineageLedger.GetWarsForKingdom(701);
        Equal(1, reloaded.Count, "war survives save/load");
        Equal("牧野之战", reloaded[0].name, "war name survives");
        Equal(105, reloaded[0].endYear, "end year survives");
    }

    private static void WarRecordIdempotent(string folder)
    {
        Date.CurrentYear = 200;
        Kingdom attacker = MakeKingdom(711);
        attacker.name = "甲";
        Kingdom defender = MakeKingdom(712);
        defender.name = "乙";
        World.world.kingdoms.Add(attacker);
        World.world.kingdoms.Add(defender);

        War war = WarFixture(attacker, defender, 9101L, "甲役", "甲王");
        LineageLedger.RecordWarStart(attacker, defender, war);
        LineageLedger.RecordWarStart(attacker, defender, war);
        Equal(1, LineageLedger.GetWarsForKingdom(711).Count, "start is idempotent");

        Date.CurrentYear = 205;
        war.data.winner = WarWinner.Peace;
        LineageLedger.RecordWarEnd(attacker, war, LineageLedger.WAR_PEACE);
        LineageLedger.RecordWarEnd(attacker, war, LineageLedger.WAR_PEACE);
        Equal(1, LineageLedger.GetWarsForKingdom(711).Count, "end is idempotent");
        Equal(205, LineageLedger.GetWarsForKingdom(711)[0].endYear, "end year stays stable");
    }

    /// <summary>
    /// v17：国势五项（城/疆/民/兵/都）在即位与卸任各采一次；战事按攻/守两方在开打与收场各采一次城/疆/兵。
    /// 疆域按辖区实地格数累加（水面不计），兵力只数在编的人；这些值必须随存档往返，
    /// 否则旧档读回来会把「有数」变成「失载」。
    /// </summary>
    private static void CapitalFallFoldedIntoOutcome(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom attacker = MakeKingdom(760);
        attacker.name = "商";
        Kingdom defender = MakeKingdom(761);
        defender.name = "周";
        Actor king = Make(7601, "武丁", age: 40);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(attacker, -1L, string.Empty, king, false);
        attacker.king = king;
        attacker.data.kingID = king.data.id;
        World.world.kingdoms.Add(attacker);
        World.world.kingdoms.Add(defender);

        War war = WarFixture(attacker, defender, 9101L, "营丘之役", "商王");
        LineageLedger.RecordWarStart(attacker, defender, war);

        Date.CurrentYear = 105;
        LineageLedger.NoteCapitalFall(760, 761, "亳");
        war.data.winner = WarWinner.Defenders;
        war.data.dead_attackers = 40;
        war.data.dead_defenders = 10;
        war.Ended = true;
        LineageLedger.RecordWarClosed(war);

        WarRecord record = LineageLedger.GetWarsForKingdom(760)[0];
        Equal("亳", record.attackerCapitalLost, "the lost capital is kept on our side");
        Equal(string.Empty, record.defenderCapitalLost, "the other side lost no capital");

        string text = ChronicleExport.BuildCountryHistory(760);
        Check(text.Contains("我师败绩，都城亳陷"), "capital fall is named in the outcome sentence");
        Check(!text.Contains("彼都城"), "no phantom capital fall for the other side");
    }

    private static void SummaryTrendAcrossReigns(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(770);
        kingdom.name = "商";
        kingdom.Cities = 3;
        kingdom.Population = 700;
        City capital = new City { name = "营丘", kingdom = kingdom };
        kingdom.capital = capital;
        World.world.cities.Add(capital);
        World.world.zone_calculator.zones.Add(new TileZone { city = capital, tiles_with_ground = 3200 });
        for (int i = 0; i < 3; i++)
        {
            Actor soldier = Make(77010 + i, "甲士");
            soldier.army = new Army();
            World.world.units.Add(soldier);
            kingdom.Units.Add(soldier);
        }
        Actor first = Make(7701, "武丁", age: 40);
        World.world.units.Add(first);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, first, false);
        kingdom.king = first;
        kingdom.data.kingID = first.data.id;
        World.world.kingdoms.Add(kingdom);
        LineageLedger.RecordCountryFounded(770, "商", 100, "始封");

        // 在位期间城加两座、疆加一千格、民加二百口、兵加两人。
        City newCity = new City { name = "相", kingdom = kingdom };
        World.world.cities.Add(newCity);
        World.world.zone_calculator.zones.Add(new TileZone { city = newCity, tiles_with_ground = 1000 });
        kingdom.Cities = 5;
        kingdom.Population = 900;
        for (int i = 0; i < 2; i++)
        {
            Actor soldier = Make(77020 + i, "甲士");
            soldier.army = new Army();
            World.world.units.Add(soldier);
            kingdom.Units.Add(soldier);
        }

        Date.CurrentYear = 110;
        Actor second = Make(7702, "太甲", age: 30);
        World.world.units.Add(second);
        LineageLedger.RecordAccession(kingdom, -1L, "武丁", second, false);
        Date.CurrentYear = 120;
        Actor third = Make(7703, "小甲", age: 30);
        World.world.units.Add(third);
        LineageLedger.RecordAccession(kingdom, -1L, "太甲", third, false);

        string text = ChronicleExport.BuildCountryHistory(770);
        Check(text.Contains("城由 3 座至 5 座（+2）"), "summary compares first and last reign: " + text);
        Check(text.Contains("疆由 3200 格至 4200 格（+1000）"), "summary carries the land trend: " + text);
        Check(text.Contains("民由 700 口至 900 口（+200）"), "summary carries the population trend: " + text);
        Check(text.Contains("兵由 3 人至 5 人（+2）"), "summary carries the troop trend: " + text);
        Check(text.Contains("都 营丘"), "summary names the capital: " + text);
    }

    private static void RealmStatsSnapshotRoundTrip(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom attacker = MakeKingdom(750);
        attacker.name = "商";
        attacker.Cities = 6;
        attacker.Population = 700;
        City capital = new City { name = "亳", kingdom = attacker };
        attacker.capital = capital;
        World.world.cities.Add(capital);
        World.world.zone_calculator.zones.Add(new TileZone { city = capital, tiles_with_ground = 5000 });
        for (int i = 0; i < 3; i++)
        {
            Actor soldier = Make(75010 + i, "甲士");
            soldier.army = new Army();
            World.world.units.Add(soldier);
            attacker.Units.Add(soldier);
        }
        Actor king = Make(7501, "武丁", age: 40);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(attacker, -1L, string.Empty, king, false);
        attacker.king = king;
        attacker.data.kingID = king.data.id;
        World.world.kingdoms.Add(attacker);

        Kingdom defender = MakeKingdom(751);
        defender.name = "周";
        City theirCapital = new City { name = "丰", kingdom = defender };
        defender.capital = theirCapital;
        World.world.cities.Add(theirCapital);
        World.world.zone_calculator.zones.Add(new TileZone { city = theirCapital, tiles_with_ground = 2400 });
        World.world.kingdoms.Add(defender);

        War war = WarFixture(attacker, defender, 9801L, "牧野之战", "武丁");
        LineageLedger.RecordWarStart(attacker, defender, war);

        KingdomLedger ledger;
        Check(LineageLedger.TryGet(750, out ledger), "ledger exists");
        ReignRecord reign = ledger.records[ledger.records.Count - 1];
        Equal(6, reign.reignCities, "accession records cities");
        Equal(5000, reign.reignLand, "accession records land in ground tiles");
        Equal(700, reign.reignPopulation, "accession records population");
        Equal(3, reign.reignTroops, "accession records troops in service");
        Equal("亳", reign.reignCapital, "accession records the capital");

        WarRecord record = LineageLedger.GetWarsForKingdom(750)[0];
        Equal(6, record.attackerStartCities, "war start records attacker cities");
        Equal(5000, record.attackerStartLand, "war start records attacker land");
        Equal(3, record.attackerStartTroops, "war start records attacker troops");
        Equal(4, record.defenderStartCities, "war start records defender cities");
        Equal(2400, record.defenderStartLand, "war start records defender land");

        // 收场前敌我都有变化：城加了两座、兵多了两个，守方没动。
        City newCity = new City { name = "相", kingdom = attacker };
        World.world.cities.Add(newCity);
        World.world.zone_calculator.zones.Add(new TileZone { city = newCity, tiles_with_ground = 2300 });
        attacker.Cities = 8;
        for (int i = 0; i < 2; i++)
        {
            Actor soldier = Make(75020 + i, "甲士");
            soldier.army = new Army();
            World.world.units.Add(soldier);
            attacker.Units.Add(soldier);
        }
        Date.CurrentYear = 105;
        war.data.winner = WarWinner.Attackers;
        war.data.dead_attackers = 10;
        war.data.dead_defenders = 20;
        war.Ended = true;
        LineageLedger.RecordWarClosed(war);

        record = LineageLedger.GetWarsForKingdom(750)[0];
        Equal(8, record.attackerEndCities, "war end records attacker cities");
        Equal(7300, record.attackerEndLand, "war end records attacker land");
        Equal(5, record.attackerEndTroops, "war end records attacker troops");
        Equal(4, record.defenderEndCities, "war end records defender cities");

        int[] details;
        string text = ChronicleExport.BuildCountryHistory(750, false, 0, out details);
        string[] rows = text.Split('\n');
        int reignRow = Array.FindIndex(rows, r => r.Contains("城 6 座、疆 5000 格"));
        int warRow = Array.FindIndex(rows, r => r.Contains("我兵 3 人"));
        Check(reignRow >= 0 && details[reignRow] == 2, "the reign data row is marked level 2 (not guessed from indentation)");
        Check(warRow >= 0 && details[warRow] == 3, "the war data row is marked level 3");
        Check(text.Contains("\n　　　　城 6 座、疆 5000 格、民 700 口、兵 3 人、都 亳"),
            "the accession data row carries all five items: " + text);
        Check(text.Contains("\n　　　　我兵 3 人、城 6 座、疆 5000 格；彼兵 0 人、城 4 座、疆 2400 格"),
            "the war opening row carries both sides: " + text);

        // 换一位君主：卸任一侧的五项会写进上一条任期记录，也要能原样读回。
        Actor heir = Make(7502, "太甲", age: 30);
        World.world.units.Add(heir);
        Date.CurrentYear = 110;
        LineageLedger.RecordAccession(attacker, king.data.id, "武丁", heir, false);

        LineageLedger.Save(folder);
        Reload(folder);
        record = LineageLedger.GetWarsForKingdom(750)[0];
        Equal(5000, record.attackerStartLand, "attacker start land survives reload");
        Equal(7300, record.attackerEndLand, "attacker end land survives reload");
        Equal(3, record.attackerStartTroops, "attacker start troops survive reload");
        Equal(5, record.attackerEndTroops, "attacker end troops survive reload");
        Equal(2400, record.defenderStartLand, "defender start land survives reload");

        Check(LineageLedger.TryGet(750, out ledger), "ledger reloads");
        Equal(2, ledger.records.Count, "both reigns survive reload");
        reign = ledger.records[ledger.records.Count - 2];
        Equal(5000, reign.reignLand, "reign land survives reload");
        Equal(3, reign.reignTroops, "reign troops survive reload");
        Equal("亳", reign.reignCapital, "reign capital survives reload");
        Equal(7300, reign.endLand, "reign end land survives reload");
        Equal(5, reign.endTroops, "reign end troops survives reload");
        Equal("亳", reign.endCapital, "reign end capital survives reload");
    }

    private static void WarRecordCountryHistory(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(720);
        kingdom.name = "商";
        Actor king = Make(7201L, "武丁", age: 40);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
        kingdom.data.kingID = 7201L;
        kingdom.king = king;
        World.world.kingdoms.Add(kingdom);
        LineageLedger.RecordCountryFounded(720, "商", 100, "始封");

        Kingdom other = MakeKingdom(721);
        other.name = "周";
        World.world.kingdoms.Add(other);

        War war = WarFixture(kingdom, other, 9201L, "牧野之战", "武丁");
        LineageLedger.RecordWarStart(kingdom, other, war);
        Date.CurrentYear = 105;
        war.data.winner = WarWinner.Attackers;
        war.data.dead_attackers = 10;
        war.data.dead_defenders = 20;
        war.Ended = true; LineageLedger.RecordWarClosed(war);

        string history = ChronicleExport.BuildCountryHistory(720);
        Check(history.Contains("牧野之战"), "war name appears in country history: " + history);
        // 变体句（CHRONICLE_STYLE 变体）：措辞可以换，年份、王名、役名、胜负与伤亡不许换。
        // 纪年按 CHRONICLE_STYLE 三 3.2：开战年一条、收场年一条，不再写成跨年的一段。
        string openLine = LineWith(history, "役曰「牧野之战」");
        OneOf(openLine, "war opens at its own year",
            "一百年，武丁伐周，役曰「牧野之战」。",
            "一百年，武丁兴师伐周，役曰「牧野之战」。",
            "一百年，武丁举兵伐周，役曰「牧野之战」。");
        // 收场句只管胜负，折损另起一行数据（第五版：结案行只记增减，不写在叙事里）。
        string closeLine = LineWith(history, "克之");
        OneOf(closeLine, "war closes at its own year",
            "一百零五年，「牧野之战」罢，克之。",
            "一百零五年，「牧野之战」解，克之。",
            "一百零五年，「牧野之战」息，克之。");
        Check(history.Contains("克之"), "outcome");
        string lossLine = LineWith(history, "我折 10，彼折 20");
        Check(lossLine != null && history.Contains("\n　　　　我折 10，彼折 20"),
            "per-war losses sit on their own indented data row: " + lossLine);
        Check(!history.Contains("｜"), "no mechanical separator");
        Check(history.Contains("凡战一役"), "country summary counts wars, not event rows");
    }

    private static void WarRecordSecondaryAttacker(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom main = MakeKingdom(760);
        main.name = "商";
        Kingdom ally = MakeKingdom(761);
        ally.name = "鲁";
        Kingdom defender = MakeKingdom(762);
        defender.name = "周";
        World.world.kingdoms.Add(main);
        World.world.kingdoms.Add(ally);
        World.world.kingdoms.Add(defender);

        Actor allyKing = Make(7611L, "鲁侯", age: 40);
        World.world.units.Add(allyKing);
        LineageLedger.RecordAccession(ally, -1L, string.Empty, allyKing, false);
        ally.data.kingID = 7611L;
        ally.king = allyKing;
        LineageLedger.RecordCountryFounded(761, "鲁", 100, "始封");

        War war = WarFixture(main, defender, 9301L, "商周之战", "商王");
        war.data.list_attackers.Add(761L); // 鲁为后加入的盟友
        LineageLedger.RecordWarStart(main, defender, war);
        Date.CurrentYear = 105;
        war.data.winner = WarWinner.Attackers;
        war.Ended = true; LineageLedger.RecordWarClosed(war);

        string history = ChronicleExport.BuildCountryHistory(761);
        OneOf(LineWith(history, "鲁侯与周"), "ally reads 与X战",
            "一百年，鲁侯与周战，役曰「商周之战」。",
            "一百年，鲁侯与周交兵，役曰「商周之战」。");
        Check(!history.Contains("鲁侯伐周") && !history.Contains("鲁侯兴师伐周")
            && !history.Contains("鲁侯举兵伐周"), "ally does not claim the launch");
    }


    /// <summary>
    /// D114：战事记在「开战年」在位的君主名下。起兵年早于建国年时（起兵时还没有国）
    /// 归首任——save22 的交趾太祖冯宁钧就是这种：375 年起兵，396 年受封建国，401 年无名收场。
    /// 旧口径记「收场时在位」会落到第二代，开国君主的谥号明细里战与损全是零。
    /// </summary>
    private static void WarRecordAttributionAtStart(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(770);
        kingdom.name = "交趾国";
        Actor founder = Make(7701L, "冯宁钧", age: 40);
        World.world.units.Add(founder);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, founder, false);
        kingdom.data.kingID = 7701L;
        kingdom.king = founder;
        World.world.kingdoms.Add(kingdom);
        LineageLedger.RecordCountryFounded(770, "交趾国", 100, "始封");

        Kingdom invader = MakeKingdom(771);
        invader.name = "漏卧国";
        World.world.kingdoms.Add(invader);

        // 起兵在建国之前：开战年 90 早于首任即位年 100。
        Date.CurrentYear = 90;
        War war = WarFixture(invader, kingdom, 9501L, "建制之役", "漏卧王");
        LineageLedger.RecordWarStart(invader, kingdom, war);

        Date.CurrentYear = 130;
        Actor heir = Make(7702L, "冯选惜", age: 30, father: 7701L, parent1: 7701L);
        World.world.units.Add(heir);
        LineageLedger.RecordAccession(kingdom, 7701L, "冯宁钧", heir, false);
        kingdom.data.kingID = 7702L;
        kingdom.king = heir;

        Date.CurrentYear = 140;
        war.data.winner = WarWinner.Nobody;
        war.data.dead_attackers = 585;
        war.data.dead_defenders = 787;
        LineageLedger.RecordWarOutcome(kingdom, war, LineageLedger.WAR_PEACE);

        KingdomLedger ledger;
        Check(LineageLedger.TryGet(770, out ledger), "country ledger exists");
        ReignRecord first = ledger.records[0];
        ReignRecord second = ledger.records[1];
        Equal(1, first.warPeace, "founder owns the war even though it ended under his heir");
        Equal(0, second.warPeace, "the heir does not get the war");
        Equal(0, first.deadOurs, "defender losses belong to the founder");
        Equal(0, first.deadTheirs, "attacker losses belong to the founder");
        Equal(1, first.warIds.Count, "war id is remembered on the credited reign");
        Check(first.events.Count > 0 && first.events[first.events.Count - 1].year == 140,
            "war chronicle line is dated at the actual settlement year (140)");

        LineageLedger.Save(folder);
        Reload(folder);
        LineageLedger.TryGet(770, out ledger);
        Equal(1, ledger.records[0].warIds.Count, "war id survives save/load");
    }

    /// <summary>
    /// D114：endForSides 传 Nobody 时一个逐国回调都不发（save22 的建制之役即此）。
    /// endWar 收场钩子按逐战事实里的参战国名单逐国补记；同一场战事重复收场、
    /// 或收场后逐国回调再到，都不得重复计数。
    /// </summary>
    private static void WarRecordClosedCreditsBothSides(string folder)
    {
        Date.CurrentYear = 200;
        Kingdom attacker = MakeKingdom(780);
        attacker.name = "甲国";
        Actor attackerKing = Make(7801L, "甲王", age: 40);
        World.world.units.Add(attackerKing);
        LineageLedger.RecordAccession(attacker, -1L, string.Empty, attackerKing, false);
        attacker.data.kingID = 7801L;
        attacker.king = attackerKing;
        World.world.kingdoms.Add(attacker);
        LineageLedger.RecordCountryFounded(780, "甲国", 200, "始封");

        Kingdom defender = MakeKingdom(781);
        defender.name = "乙国";
        Actor defenderKing = Make(7811L, "乙王", age: 40);
        World.world.units.Add(defenderKing);
        LineageLedger.RecordAccession(defender, -1L, string.Empty, defenderKing, false);
        defender.data.kingID = 7811L;
        defender.king = defenderKing;
        World.world.kingdoms.Add(defender);
        LineageLedger.RecordCountryFounded(781, "乙国", 200, "始封");

        War war = WarFixture(attacker, defender, 9601L, "无名之战", "甲王");
        LineageLedger.RecordWarStart(attacker, defender, war);

        Date.CurrentYear = 210;
        war.data.dead_attackers = 30;
        war.data.dead_defenders = 10;
        war.Ended = true; LineageLedger.RecordWarClosed(war);   // winner 停在默认 Nobody

        KingdomLedger attackerLedger;
        KingdomLedger defenderLedger;
        Check(LineageLedger.TryGet(780, out attackerLedger), "attacker ledger exists");
        Check(LineageLedger.TryGet(781, out defenderLedger), "defender ledger exists");
        Equal(1, attackerLedger.records[0].warPeace, "nobody-ended war credits the attacker with peace");
        Equal(0, attackerLedger.records[0].deadOurs, "attacker dead");
        Equal(0, attackerLedger.records[0].deadTheirs, "attacker's enemy dead");
        Equal(1, defenderLedger.records[0].warPeace, "nobody-ended war credits the defender with peace");
        Equal(0, defenderLedger.records[0].deadOurs, "defender dead");
        Equal(0, defenderLedger.records[0].deadTheirs, "defender's enemy dead");

        war.Ended = true; LineageLedger.RecordWarClosed(war);   // 重复收场
        LineageLedger.RecordWarOutcome(attacker, war, LineageLedger.WAR_PEACE); // 收场后回调再到
        Equal(1, attackerLedger.records[0].warPeace, "repeated close/callback does not double count");
        Equal(1, defenderLedger.records[0].warPeace, "defender is not double counted either");
    }

    private static void WarRecordLegacyFallback(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(730);
        kingdom.name = "商";
        Actor king = Make(7301L, "武丁", age: 40);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
        kingdom.data.kingID = 7301L;
        kingdom.king = king;
        World.world.kingdoms.Add(kingdom);
        LineageLedger.RecordCountryFounded(730, "商", 100, "始封");
        ChronicleEvents.Register(kingdom, 103, ReignEvent.WAR, "王伐周，克之。我折 3，彼折 4。");

        LineageLedger.Save(folder);
        JObject json = ReadJson(folder);
        json["version"] = 9;
        json.Remove("wars");
        File.WriteAllText(LedgerPath(folder), json.ToString());

        Reload(folder);
        string history = ChronicleExport.BuildCountryHistory(730);
        Check(history.Contains("王伐周，克之"), "old event fallback still renders: " + history);
        Check(!history.Contains("起年失载"), "no invented WarRecord in a v9 save");
    }

    private static void DeadKingdomChronicleEndsAtEndedYear(string folder)
    {
        Date.CurrentYear = 250;
        KingdomLedger ledger = new KingdomLedger { kingdomId = 740, name = "诃陵国" };
        ledger.records.Add(new ReignRecord
        {
            seq = 1, year = 1, fromId = -1L, toId = 1L, toName = "雨栖蝉",
            realm = "诃陵", statsKnown = false
        });
        ledger.records.Add(new ReignRecord
        {
            seq = 2, year = 20, fromId = 1L, fromName = "雨栖蝉", toId = 2L, toName = "宋炎",
            relation = "长子", degree = (int)KinDegree.Direct, accessionKind = AccessionKinds.DynastyFounded,
            dynastyGeneration = 1, generationKnown = true, realm = "宋", statsKnown = false
        });

        LineageLedger.RecordCountryFounded(740, "诃陵国", 1, "始封");
        LineageLedger.RecordCountryEnded(740, "诃陵国", 20, 2L, "宋炎", 0, 0, true, "国除");

        string markdown = ChronicleExport.BuildMarkdown(ledger);
        Check(markdown.Contains("一年至二十年"),
            "dead country span uses endedYear: " + markdown);
        Check(!markdown.Contains("一年至二百五十年"), "span does not run to today");
        Check(!markdown.Contains("末朝："), "preamble no longer prints form labels");
        Check(markdown.Contains("在位：二十年（一年至二十年）"),
            "first reign is inclusive and ends at endedYear");
        Check(markdown.Contains("在位：一年（二十年至二十年）"),
            "last reign is one year, not hundreds");
    }

    private static void ChronicleNumberAndMarkers(string folder)
    {
        Equal("十八", ChronicleEvents.CountText(18), "ten-to-nineteen omits leading 一");
        Equal("十一", ChronicleEvents.CountText(11), "eleven");
        Equal("一百一十", ChronicleEvents.CountText(110), "hundreds keep the leading 一");
        Equal("十八年", ChronicleEvents.YearText(18), "year text");

        KingdomLedger ledger = new KingdomLedger { kingdomId = 750, name = "测试国" };
        ledger.records.Add(new ReignRecord
        {
            seq = 1, year = 1, fromId = -1L, toId = 1L, toName = "甲",
            degree = (int)KinDegree.Unrelated, accessionKind = AccessionKinds.DynastyFounded,
            dynastyGeneration = 1, generationKnown = true, realm = "甲", statsKnown = false
        });
        ledger.records.Add(new ReignRecord
        {
            seq = 2, year = 10, fromId = 1L, fromName = "甲", toId = 2L, toName = "乙",
            relation = "六子", degree = (int)KinDegree.Direct, accessionKind = AccessionKinds.LawfulAccession,
            dynastyGeneration = 2, generationKnown = true, realm = "甲", statsKnown = false
        });
        ledger.records.Add(new ReignRecord
        {
            seq = 3, year = 20, fromId = 2L, fromName = "乙", toId = 3L, toName = "丙",
            relation = "无共同祖先", degree = (int)KinDegree.Unrelated,
            accessionKind = AccessionKinds.DynastyFounded, dynastyGeneration = 1, generationKnown = true,
            realm = "丙", statsKnown = false, restored = true
        });

        string markdown = ChronicleExport.BuildMarkdown(ledger);
        Check(!markdown.Contains("｜"), "lineage appendix has no vertical-bar separator");
        Check(!markdown.Contains("改朝，第一世，改朝"), "改朝 is not repeated in the marker");
        Check(markdown.Contains("，复辟"), "restoration marker uses a comma: " + markdown);

        Kingdom country = MakeKingdom(751);
        country.name = "测试国";
        Actor first = Make(7511L, "甲", age: 40);
        Actor second = Make(7512L, "乙", father: 7511L, parent1: 7511L, age: 20);
        World.world.units.Add(first);
        World.world.units.Add(second);
        LineageLedger.RecordAccession(country, -1L, string.Empty, first, false);
        LineageLedger.RecordAccession(country, 7511L, "甲", second, false);
        LineageLedger.RecordCountryFounded(751, "测试国", 1, "始封");

        // 谱系图只给「直系」等亲等；六子的排行来自账本关系词，测试直接把它钉成「六子」。
        KingdomLedger countryLedger;
        Check(LineageLedger.TryGet(751, out countryLedger), "country ledger exists");
        countryLedger.records[1].relation = "六子";
        countryLedger.records[1].accessionKind = AccessionKinds.LawfulAccession;
        countryLedger.records[1].degree = (int)KinDegree.Direct;

        string history = ChronicleExport.BuildCountryHistory(751);
        Check(history.Contains("以第六子继位"), "birth order gets 第: " + history);
    }
}
#endif
