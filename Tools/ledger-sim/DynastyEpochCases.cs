#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    private static IEnumerable<(string Name, Action<string> Run)> DynastyEpochCases()
    {
        yield return ("D104：改朝切出新朝，朝界年与国号正确", EpochSplitsOnDynastyFounded);
        yield return ("D104：旧档按无共同祖先与世次推朝界，同族入继不切", EpochInfersLegacyBoundary);
        yield return ("D104：复辟与兄终弟及不切朝", EpochIgnoresRestoredAndSibling);
        yield return ("D104：朝界随账本存读往返保持", EpochsSurviveReload);
        yield return ("D104：名号池按朝重置，两朝各有太祖", TitlingResetsAcrossDynasties);
        yield return ("D104：本纪默认只出本朝，全史保留前朝", ReportScopesToCurrentDynasty);
        yield return ("D103：亡国本纪走 ledger-only，没有活 Kingdom 也能读", HistoryReportReadsWithoutLiveKingdom);
    }

    private static void EpochSplitsOnDynastyFounded(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 1201, name = "天池国" };
        ledger.records.Add(EpochRecord(1, 100, -1L, "太祖", "天池", AccessionKinds.LawfulAccession, 1));
        ledger.records.Add(EpochRecord(2, 130, 1001L, "太宗", "天池", AccessionKinds.LawfulAccession, 2));
        ledger.records.Add(EpochRecord(3, 160, 1002L, "玄晶", "玄晶", AccessionKinds.DynastyFounded, 1));
        ledger.records.Add(EpochRecord(4, 180, 1003L, "玄晶二世", "玄晶", AccessionKinds.LawfulAccession, 2));

        List<DynastyEpoch> epochs = DynastyEpochs.Build(ledger);
        Equal(2, epochs.Count, "two dynasties");
        Equal(0, epochs[0].start, "first dynasty starts at record 0");
        Equal(2, epochs[0].end, "first dynasty ends before the usurper");
        Equal(100, epochs[0].startYear, "first dynasty start year");
        Equal(160, epochs[0].endYearExclusive, "first dynasty ends at the usurpation year");
        Equal("天池", epochs[0].realm, "first dynasty realm");
        Equal(2, epochs[1].start, "second dynasty starts at the usurper");
        Equal(4, epochs[1].end, "second dynasty runs to the end");
        Equal(-1, epochs[1].endYearExclusive, "current dynasty has no end year");
        Equal("玄晶", epochs[1].realm, "second dynasty realm");
        Check(epochs[1].current, "last epoch is current");
        Equal(41, epochs[1].Duration(200), "current dynasty counts the founding year: 160..200 = 41");
    }

    private static void EpochInfersLegacyBoundary(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 1202, name = "旧国" };
        ReignRecord first = EpochRecord(1, 100, -1L, "甲", "甲", string.Empty, 1);
        ReignRecord same_clan = EpochRecord(2, 120, 1001L, "乙", "甲", string.Empty, 1);
        same_clan.degree = (int)KinDegree.Unrelated;
        same_clan.sameClan = true;
        ReignRecord other_clan = EpochRecord(3, 140, 1002L, "丙", "丙", string.Empty, 1);
        other_clan.degree = (int)KinDegree.Unrelated;
        other_clan.sameClan = false;
        ledger.records.Add(first);
        ledger.records.Add(same_clan);
        ledger.records.Add(other_clan);

        List<DynastyEpoch> epochs = DynastyEpochs.Build(ledger);
        Equal(2, epochs.Count, "same-clan entry stays; different-clan entry starts a new dynasty");
        Equal(0, epochs[0].start, "first dynasty starts at record 0");
        Equal(2, epochs[0].end, "same-clan entry stays in the first dynasty");
        Equal(2, epochs[1].start, "different-clan entry starts the second dynasty");
        Check(epochs[1].inferred, "legacy boundary is marked inferred");
    }

    private static void EpochIgnoresRestoredAndSibling(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 1203, name = "复国" };
        ReignRecord first = EpochRecord(1, 100, -1L, "太祖", "复", AccessionKinds.LawfulAccession, 1);
        ReignRecord brother = EpochRecord(2, 120, 1001L, "弟", "复", AccessionKinds.LawfulAccession, 1);
        brother.degree = (int)KinDegree.Sibling;
        ReignRecord restored = EpochRecord(3, 140, 1002L, "复辟", "复", AccessionKinds.LawfulAccession, 2);
        restored.restored = true;
        ledger.records.Add(first);
        ledger.records.Add(brother);
        ledger.records.Add(restored);

        Equal(1, DynastyEpochs.Build(ledger).Count, "sibling and restored kings keep one dynasty");
    }

    private static void EpochsSurviveReload(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 1204, name = "天池国" };
        ledger.records.Add(EpochRecord(1, 100, -1L, "太祖", "天池", AccessionKinds.LawfulAccession, 1));
        ledger.records.Add(EpochRecord(2, 160, 1001L, "玄晶", "玄晶", AccessionKinds.DynastyFounded, 1));
        LineageLedger.Get(1204, "天池国").records.AddRange(ledger.records);
        LineageLedger.Save(folder);
        Reload(folder);

        Check(LineageLedger.TryGet(1204, out KingdomLedger reloaded), "ledger reloads");
        List<DynastyEpoch> epochs = DynastyEpochs.Build(reloaded);
        Equal(2, epochs.Count, "dynasties survive save/load");
        Equal(160, epochs[1].startYear, "second dynasty start year survives");
    }

    private static void TitlingResetsAcrossDynasties(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 1210, name = "天池国" };
        ReignRecord first = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        first.seq = 1;
        first.toId = 2001L;
        first.realm = "天池";
        first.accessionKind = AccessionKinds.LawfulAccession;
        first.dynastyGeneration = 1;
        first.reignEndYear = 130;
        ledger.records.Add(first);
        ReignTitling.Grant(ledger, first, null, first.year);

        ReignRecord second = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 130);
        second.seq = 2;
        second.toId = 2002L;
        second.realm = "天池";
        second.accessionKind = AccessionKinds.LawfulAccession;
        second.dynastyGeneration = 2;
        second.reignEndYear = 160;
        ledger.records.Add(second);
        ReignTitling.Grant(ledger, second, first, second.year);

        ReignRecord usurper = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 160);
        usurper.seq = 3;
        usurper.toId = 2003L;
        usurper.realm = "玄晶";
        usurper.accessionKind = AccessionKinds.DynastyFounded;
        usurper.dynastyGeneration = 1;
        usurper.reignEndYear = 190;
        ledger.records.Add(usurper);
        ReignTitling.Grant(ledger, usurper, second, usurper.year);

        // 即位只发年号，庙号留到身后按功德判——三位都还活着，故一概无号。
        Equal(string.Empty, first.temple, "accession grants no temple name");
        Equal(string.Empty, second.temple, "accession grants no temple name");
        Equal(string.Empty, usurper.temple, "accession grants no temple name");

        first.accessionKind = AccessionKinds.DynastyFounded;
        Equal("太祖", ReignTitling.Temple(ledger, first, null), "the first dynasty founder is 太祖 after death");
        Equal(string.Empty, ReignTitling.Temple(ledger, second, null), "a plain second reign earns no 宗 name");
        Equal("太祖", ReignTitling.Temple(ledger, usurper, null), "the new dynasty founder is 太祖 again");
        Equal(string.Empty, second.posthumous, "handover leaves living old king untitled");
        Equal(1, ReignTitling.UsedEras(ledger, 2, 3).Count, "new dynasty era pool holds exactly its own era");
        Check(ReignTitling.UsedEras(ledger, 2, 3).Contains(usurper.era), "new era is in the new pool");
    }

    private static void ReportScopesToCurrentDynasty(string folder)
    {
        Date.CurrentYear = 200;
        Kingdom kingdom = MakeKingdom(1220);
        kingdom.Cities = 4;
        kingdom.Population = 400;
        kingdom.data.past_rulers.Add(new LeaderEntry { id = 9999L, name = "史前王", timestamp_ago = 100.0 });

        kingdom.capital = new City { name = "天池" };
        Actor founder = Make(2101L, "太祖", age: 50);
        founder.clan = new Clan { name = "天池氏", surname = "天池" };
        World.world.units.Add(founder);
        Date.CurrentYear = 100;
        LineageLedger.CurrentHouseSurname = "天池";
        try { LineageLedger.RecordAccession(kingdom, -1L, string.Empty, founder, false); }
        finally { LineageLedger.CurrentHouseSurname = string.Empty; }

        Actor son = Make(2102L, "太宗", father: 2101L, parent1: 2101L, age: 30);
        son.clan = new Clan { name = "天池氏", surname = "天池" };
        World.world.units.Add(son);
        Date.CurrentYear = 130;
        LineageLedger.CaptureBeforeDestroy(founder);
        LineageLedger.RecordAccession(kingdom, 2101L, "太祖", son, false);

        kingdom.capital = new City { name = "玄晶城" };
        Actor usurper = Make(2103L, "玄晶", age: 40);
        usurper.clan = new Clan { name = "玄晶氏", surname = "玄晶" };
        World.world.units.Add(usurper);
        Date.CurrentYear = 160;
        LineageLedger.CaptureBeforeDestroy(son);
        LineageLedger.CurrentAccessionKind = AccessionKinds.DynastyFounded;
        LineageLedger.CurrentHouseSurname = "玄晶";
        try { LineageLedger.RecordAccession(kingdom, 2102L, "太宗", usurper, false); }
        finally
        {
            LineageLedger.CurrentAccessionKind = string.Empty;
            LineageLedger.CurrentHouseSurname = string.Empty;
        }

        Actor current = Make(2104L, "玄晶二世", father: 2103L, parent1: 2103L, age: 20);
        current.clan = new Clan { name = "玄晶氏", surname = "玄晶" };
        World.world.units.Add(current);
        Date.CurrentYear = 180;
        LineageLedger.CaptureBeforeDestroy(usurper);
        LineageLedger.RecordAccession(kingdom, 2103L, "玄晶", current, false);
        kingdom.king = current;
        Date.CurrentYear = 200;

        List<LedgerRow> current_rows = LineageReport.Build(kingdom, out LedgerSummary current_summary,
            DynastyScope.Current);
        Equal(2, current_rows.Count, "current scope keeps only the current dynasty");
        Equal("玄晶", current_rows[0].toName, "current scope starts at the usurper");
        Equal(1, current_rows[0].volume, "dynasty volume restarts at the usurper (constitution 10.8.2)");
        Equal(2, current_rows[1].volume, "second volume of the dynasty");
        Check(current_rows[0].dynastyFirst, "first row of the dynasty");
        Equal(2, current_summary.totalDynasties, "two dynasties in the ledger");
        Equal(1, current_summary.dynasties, "current view covers one dynasty");
        Equal(2, current_summary.dynastyIndex, "current dynasty index");
        Equal(2, current_summary.spans, "current dynasty spans two generations");
        Equal(41, current_summary.dynastyYears, "current dynasty 160..200 = 41 years");
        Check(!current_rows.Exists(delegate(LedgerRow row) { return row.toName == "史前王"; }),
            "past rulers from the old dynasty are not shown in current scope");

        List<LedgerRow> all_rows = LineageReport.Build(kingdom, out LedgerSummary all_summary,
            DynastyScope.All);
        Equal(5, all_rows.Count, "all scope keeps past backfill plus both dynasties");
        Check(!all_rows[0].recorded, "past backfill stays first");
        Equal(1, all_rows[1].volume, "first dynasty first volume");
        Equal(1, all_rows[3].volume, "new dynasty restarts ordinal (constitution 10.8.2)");
        Equal(2, all_rows[3].dynastyIndex, "second dynasty index");
        Check(all_rows[3].dynastyFirst, "second dynasty starts here");
        Check(all_rows[4].reigning, "last row is the living king");
        Equal(2, all_summary.dynasties, "all scope covers two dynasties");
        Equal(101, all_summary.years, "state span 100..200 = 101 years");

        // 10.8.7：朝标题写朝代名（姓＋氏＋国号＋国），旧档无姓才退回国号。
        Equal("天池氏测试国", all_rows[1].dynastyName, "全史行带朝代名");
        Equal("天池氏测试国", all_rows[1].DynastyLabel, "朝标题不写裸国号");
        // 新朝国号由改名回调写入，本夹具不跑回调：只剩姓时按 10.8.7 退化规则写「某氏」。
        Equal("玄晶氏", all_rows[3].DynastyLabel, "改朝后朝标题跟新朝的王室姓");
        string all_text = ReadReport(LineageReport.Export(kingdom, DynastyScope.All));
        Check(all_text.Contains("前朝 · 天池氏测试国"), "全史导出的朝标题写朝代名");
    }

    private static void HistoryReportReadsWithoutLiveKingdom(string folder)
    {
        Date.CurrentYear = 200;
        KingdomLedger ledger = LineageLedger.Get(1221, "天池国");
        ledger.records.Add(EpochRecord(1, 100, -1L, "太祖", "天池", AccessionKinds.LawfulAccession, 1));
        ledger.records.Add(EpochRecord(2, 130, 1001L, "太宗", "天池", AccessionKinds.LawfulAccession, 2));
        ledger.records.Add(EpochRecord(3, 160, 1002L, "玄晶", "玄晶", AccessionKinds.DynastyFounded, 1));
        ledger.records.Add(EpochRecord(4, 180, 1003L, "玄晶二世", "玄晶", AccessionKinds.LawfulAccession, 2));
        LineageLedger.RecordCountryFounded(1221, "天池国", 100, "");
        LineageLedger.RecordCountryDynastyChanged(1221, "天池", "天池国", "玄晶国", 160, "");
        for (int i = 0; i < ledger.records.Count; i++) ledger.records[i].dynastyIndex = i < 2 ? 1 : 2;
        LineageLedger.RecordCountryEnded(1221, "天池国", 200, 1004L, "玄晶二世", 4, 400, true, "末城陷落");

        List<LedgerRow> rows = LineageReport.BuildHistory(1221, out LedgerSummary summary,
            DynastyScope.All);
        Equal(4, rows.Count, "history mode reads every reign from the ledger");
        Equal("太祖", rows[0].toName, "history starts at the founder");
        Check(!rows[0].reigning && !rows[3].reigning, "no row is live in history mode");
        Equal("玄晶二世", summary.currentKing, "history current king falls back to the last reign");
        Equal(2, summary.dynasties, "history keeps both dynasties");
        Equal(101, summary.years, "history span uses the end year");
    }

    private static ReignRecord EpochRecord(int pSeq, int pYear, long pFrom, string pName,
        string pRealm, string pKind, int pGeneration)
    {
        return new ReignRecord
        {
            seq = pSeq,
            year = pYear,
            fromId = pFrom,
            toId = 1000L + pSeq,
            toName = pName,
            realm = pRealm,
            accessionKind = pKind,
            dynastyGeneration = pGeneration,
            degree = (int)KinDegree.Direct,
            sameClan = true
        };
    }
}
#endif
