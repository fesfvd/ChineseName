#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using Newtonsoft.Json.Linq;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// D103 国家史数据层：v9 国家档案与国家级事件。链接的是生产账本源码，
    /// 只证明持久化、幂等、关系双侧与生命周期隔离，不证明 Harmony 挂接。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> CountryHistoryCases()
    {
        yield return ("D103：v8 旧档缺国家集合按空表读入，保存升级 v9", CountryLegacyV8Defaults);
        yield return ("D103：建国/改名/改朝/终结字段完整往返", CountryLifecycleRoundTrip);
        yield return ("D109：两次改朝分成三段政体，国祚各算各的", CountryPolitySplit);
        yield return ("D109：改朝后灭国，前朝仍在表里，本朝记国除", CountryPolitySurvivesEnd);
        yield return ("D109：国史按政体切片，前朝不继承新朝君主", CountryPolityReportSlice);
        yield return ("D109：v10 旧档按 accessionKind 补前朝，只补一遍", CountryPolityMigration);
        yield return ("D113：v12 国号错位档载入时按国名自愈", CountryRealmSelfHeal);
        yield return ("D103：同键重复投递只落一条，事件 id 跨重开不重号", CountryEventDeduplication);
        yield return ("D103：裂国母子双侧成对，子国 Founded 与建国回调同键", CountrySplitRelations);
        yield return ("D103：城池转属双侧记录，重复投递与无主城不误记", CountryCityTransfers);
        yield return ("D103：国家终结快照冻结且幂等，亡国后可按 id 读取", CountryEndedSnapshot);
        yield return ("D103：流水裁剪不触国家档案与关系（法统事件上限 4000）", CountryTrimKeepsHistory);
        yield return ("D103：换世界期间写入被拒，Reset 清空国家档案", CountryWorldChangeGuard);
        yield return ("D103：被动观测不伪造建国与改名", CountryObservationIsNotHistory);
        yield return ("D103：国家档案与事件按 kingdomId 只读过滤", CountryReadFiltering);
        yield return ("D103：ledger-only 国家史报告含存续、沿革、关系与终局", CountryHistoryReportFromLedger);
        yield return ("D103：国家史纯文本导出含卷首、纪年与关系", CountryHistoryExportText);
        yield return ("D106：国史纪年把即位、战事与去位并成一条年表", CountryHistoryNarrative);
        yield return ("D116：国史纪年只列即位、去位、开战与收场", CountryTimelineField);
        yield return ("D197：身后结案的收场条注明先王身后乃结", CountryPosthumousWarNote);
        yield return ("D105：目录行复用国史年祚/末王/可考性口径", CountryIndexLightRules);
    }

    private static void CountryLegacyV8Defaults(string folder)
    {
        // 手写 v8 结构：没有 countries/countryEvents。生成它会把新集合一起写进去，掩盖迁移问题。
        File.WriteAllText(LedgerPath(folder),
            "{\"version\":8,\"nodes\":{},\"contexts\":{},\"kingdoms\":[{\"kingdomId\":501," +
            "\"name\":\"旧国\",\"records\":[],\"ledgerEvents\":[]}],\"clanEvents\":[]}");
        Reload(folder);

        Equal(0, LineageLedger.Countries().Count, "v8 has no country records");
        Equal(0, LineageLedger.CountryEvents(501).Count, "v8 has no country events");
        Check(LineageLedger.TryGet(501, out KingdomLedger ledger), "v8 kingdom still loads");
        Equal("旧国", ledger.name, "v8 kingdom name intact");
        Check(!LineageLedger.TryGetCountry(501, out _),
            "an existing kingdom must not be promoted into a country record");

        LineageLedger.Save(folder);
        JObject json = ReadJson(folder);
        Equal(LineageLedger.FILE_VERSION, json.Value<int>("version"), "v8 upgrades to the current version");
        Equal(0, ((JArray)json["countries"]).Count, "empty country table is written");
        Equal(0, ((JArray)json["countryEvents"]).Count, "empty country event table is written");

        Reload(folder);
        Equal(0, LineageLedger.Countries().Count, "upgraded v9 file reloads with an empty country table");
        Check(LineageLedger.TryGet(501, out KingdomLedger upgraded), "upgraded v9 keeps the v8 kingdom");
        Equal("旧国", upgraded.name, "upgraded v9 keeps the kingdom name");
    }

    private static void CountryLifecycleRoundTrip(string folder)
    {
        Date.CurrentYear = 250;
        LineageLedger.ObserveCountry(502, "陈");
        LineageLedger.RecordCountryFounded(502, "陈", 250, "始封");

        Date.CurrentYear = 260;
        LineageLedger.RecordCountryRenamed(502, "陈", "齐", 260, "徙封");
        Date.CurrentYear = 270;
        // 生产顺序：先改名（RealmNamer），再记改朝。旧名必须在改名之前取到，
        // 否则前朝会被贴上下一朝的国名（D111 修的就是这个）。
        string outgoing = "齐";
        LineageLedger.RecordCountryRenamed(502, "齐", "田齐", 270, "田氏代齐");
        LineageLedger.RecordCountryDynastyChanged(502, string.Empty, outgoing,
            "田齐", 270, "田氏代齐，前朝告终");

        Check(LineageLedger.TryGetCountry(502, out CountryRecord record), "country record exists");
        Equal(250, record.firstSeenYear, "first seen year");
        Equal(270, record.CurrentFoundedYear(), "the new dynasty starts its own era at the change year");
        Check((record.CurrentFoundedYear() > 0), "the new dynasty's founding year is known");
        Check(!record.HasEnded(), "a dynasty change does not end the country");
        Equal(-1, record.EndedYear(), "living country keeps the end sentinel");
        Equal("陈", record.FirstName(), "first recorded name");
        Equal("田齐", record.Name(), "last recorded name");
        Equal(3, record.nameHistory.Count, "rename history accumulates");
        Equal("陈", record.nameHistory[0], "history keeps the first name");
        Equal("齐", record.nameHistory[1], "history keeps the middle name");
        Equal("田齐", record.nameHistory[2], "history keeps the latest name");

        // D109：前一政体作为独立政体入表，国祚到改朝年为止。
        Equal(1, FallenCount(record), "the fallen dynasty is archived as its own polity");
        Equal(250, Fallen(record, 0).foundedYear, "the fallen polity keeps its own founding year");
        Equal(270, Fallen(record, 0).endedYear, "the fallen polity ends at the change year");
        Equal("齐", Fallen(record, 0).lastName, "the fallen dynasty keeps its own ending name");
        Equal("陈", Fallen(record, 0).firstName, "the fallen dynasty keeps its starting name");
        Check(!Fallen(record, 0).inferred, "a recorded change is not marked as derived");
        Equal("田齐", record.Current().realm, "the new dynasty's realm derives from the new name");

        List<PolityView> polities = LineageLedger.PolitiesOf(502);
        Equal(2, polities.Count, "two polities for one country");
        Equal(1, polities[0].index, "the fallen polity comes first");
        Check(!polities[0].current, "the fallen polity is not the current one");
        Equal(CountryEndKind.DynastyFall, polities[0].endKind, "the fallen polity ended by dynasty change");
        Check(polities[1].current, "the last polity is the current one");
        Equal(270, polities[1].foundedYear, "the current polity starts at the change year");
        Equal(21, CountryHistoryReport.PolityYears(polities[0], 300), "the fallen polity spans 250..270");
        Equal(31, CountryHistoryReport.PolityYears(polities[1], 300), "the current polity spans 270..300");

        List<CountryEvent> events = CountryEventsOf(502);
        Equal(4, events.Count, "one founding, two renames and one dynasty change");
        Equal(CountryEventKind.Founded, events[0].kind, "founding kind");
        Equal(CountryEventKind.Renamed, events[1].kind, "first rename kind");
        Equal("陈", events[1].oldName, "first rename old name");
        Equal("齐", events[1].newName, "first rename new name");
        Equal(CountryEventKind.Renamed, events[2].kind, "second rename kind");
        Equal(CountryEventKind.DynastyChanged, events[3].kind, "dynasty change kind");
        Equal(1, events[0].id, "first event id");
        Equal(4, events[3].id, "last event id");

        // 重复投递不得补出第二个前朝。
        LineageLedger.RecordCountryDynastyChanged(502, string.Empty, outgoing,
            "田齐", 270, "重复投递");
        Equal(1, FallenCount(record), "a repeated dynasty change adds no second polity");

        LineageLedger.Save(folder);
        JObject json = ReadJson(folder);
        Equal(LineageLedger.FILE_VERSION, json.Value<int>("version"), "country history saves the current version");
        Equal(1, ((JArray)json["countries"]).Count, "one country record written");
        Equal(4, ((JArray)json["countryEvents"]).Count, "four country events written");

        Reload(folder);
        Check(LineageLedger.TryGetCountry(502, out CountryRecord reloaded), "country reloads by id");
        Equal(250, reloaded.firstSeenYear, "first seen year round-trips");
        Equal(270, reloaded.CurrentFoundedYear(), "the current dynasty's era round-trips");
        Check((reloaded.CurrentFoundedYear() > 0), "founded flag round-trips");
        Check(!reloaded.HasEnded(), "living state round-trips");
        Equal("田齐", reloaded.Name(), "last name round-trips");
        Equal(3, reloaded.nameHistory.Count, "name history round-trips");
        Equal(1, FallenCount(reloaded), "the fallen polity round-trips");
        Equal("田齐", reloaded.Current().realm, "the current dynasty's realm round-trips");
        Equal(250, Fallen(reloaded, 0).foundedYear, "the fallen polity's founding year round-trips");
        List<CountryEvent> again = CountryEventsOf(502);
        Equal(4, again.Count, "events round-trip");
        Equal(1, again[0].id, "event ids keep their identity");
        Equal(4, again[3].id, "event ids stay ordered");
        Equal("陈", again[1].oldName, "rename old name round-trips");
        Equal("齐", again[1].newName, "rename new name round-trips");
    }

    /// <summary>
    /// 造一个有两朝的国：pFirstYear 受封建国、pChangeYear 改朝。
    /// 走生产入口（RecordAccession / RecordCountryFounded / RecordCountryDynastyChanged），
    /// 不手写账本结构。
    /// </summary>
    private static Kingdom PolityKingdom(long pKingdomId, long pFirstKing, long pSecondKing,
        string pName, int pFirstYear, int pChangeYear)
    {
        Date.CurrentYear = pFirstYear;
        Kingdom kingdom = MakeKingdom(pKingdomId);
        kingdom.name = pName;

        Actor first = Make(pFirstKing, "太祖", age: 40);
        World.world.units.Add(first);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, first, false);
        kingdom.data.kingID = pFirstKing;
        kingdom.king = first;
        World.world.kingdoms.Add(kingdom);
        LineageLedger.RecordCountryFounded(pKingdomId, pName, pFirstYear, "始封");

        Date.CurrentYear = pChangeYear;
        // 旧国号与旧国名必须在立新君之前取：RecordAccession 会写入本任国号。
        string outgoingRealm = LineageLedger.CurrentDynastyRealm(pKingdomId);
        string outgoingName = kingdom.name;

        Actor second = Make(pSecondKing, "新太祖", age: 30);
        World.world.units.Add(second);
        LineageLedger.CurrentAccessionKind = AccessionKinds.DynastyFounded;
        LineageLedger.RecordAccession(kingdom, pFirstKing, "太祖", second, false);
        LineageLedger.CurrentAccessionKind = string.Empty;
        kingdom.king = second;

        LineageLedger.RecordCountryDynastyChanged(pKingdomId, outgoingRealm, outgoingName,
            kingdom.name, pChangeYear, "改朝");
        return kingdom;
    }

    /// <summary>D109：两次改朝 → 三段政体，国祚分段各算各的。</summary>
    private static void CountryPolitySplit(string folder)
    {
        Kingdom kingdom = PolityKingdom(820, 8201, 8202, "陈", 200, 250);

        Date.CurrentYear = 300;
        string outgoingRealm = LineageLedger.CurrentDynastyRealm(820);
        string outgoingName = kingdom.name;

        Actor third = Make(8203, "再太祖", age: 25);
        World.world.units.Add(third);
        LineageLedger.CurrentAccessionKind = AccessionKinds.DynastyFounded;
        LineageLedger.RecordAccession(kingdom, 8202L, "新太祖", third, false);
        LineageLedger.CurrentAccessionKind = string.Empty;
        kingdom.king = third;
        LineageLedger.RecordCountryDynastyChanged(820, outgoingRealm, outgoingName,
            kingdom.name, 300, "再改朝");

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(820, out record), "country record exists");
        Equal(2, FallenCount(record), "two fallen polities archived");
        Equal(200, Fallen(record, 0).foundedYear, "first polity keeps its own founding");
        Equal(250, Fallen(record, 0).endedYear, "first polity ends at the first change");
        Equal(250, Fallen(record, 1).foundedYear, "second polity starts at the first change");
        Equal(300, Fallen(record, 1).endedYear, "second polity ends at the second change");
        Equal(300, record.CurrentFoundedYear(), "the current era starts at the second change");

        List<PolityView> polities = LineageLedger.PolitiesOf(820);
        Equal(3, polities.Count, "three polities for two changes");
        Equal(51, CountryHistoryReport.PolityYears(polities[0], 350), "200..250 is 51 years");
        Equal(51, CountryHistoryReport.PolityYears(polities[1], 350), "250..300 is 51 years");
        Equal(51, CountryHistoryReport.PolityYears(polities[2], 350), "300..350 is 51 years");
        Equal(820L, polities[2].kingdomId, "every polity keeps the country id");
    }

    /// <summary>D109：改朝之后再灭国，前朝仍在表里，本朝记国除。</summary>
    private static void CountryPolitySurvivesEnd(string folder)
    {
        PolityKingdom(821, 8211, 8212, "卫", 200, 250);

        Date.CurrentYear = 260;
        LineageLedger.RecordCountryEnded(821, "卫", 260, 8212L, "新太祖", 1, 50, true, "末城陷落");

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(821, out record), "country record exists");
        Equal(1, FallenCount(record), "the fallen dynasty survives the country's end");
        Equal(250, Fallen(record, 0).endedYear, "the fallen dynasty keeps its own end year");
        Check(record.HasEnded(), "the country itself ended");
        Equal(260, record.EndedYear(), "the country ends at the removal year");
        Equal(CountryEndKind.Removed, record.EndKind(), "removal is not a dynasty change");
        Equal(1, record.endCities, "the removal snapshot is kept on the current polity");

        List<PolityView> polities = LineageLedger.PolitiesOf(821);
        Equal(2, polities.Count, "the fallen polity is still listed after removal");
        Equal(CountryEndKind.Removed, polities[1].endKind, "the current polity ends by removal");
    }

    /// <summary>D109：国史切片按朝，前朝不继承新朝的君王与大事。</summary>
    private static void CountryPolityReportSlice(string folder)
    {
        PolityKingdom(822, 8221, 8222, "郑", 200, 250);

        CountryHistoryReport past = CountryHistoryReport.Build(822, 300, 1);
        Equal(1, past.polityIndex, "the requested polity index is kept");
        Equal(2, past.polityCount, "the report knows how many polities exist");
        Equal(200, past.foundedYear, "the fallen polity starts at its own founding year");
        Equal(250, past.endedYear, "the fallen polity ends at the change year");
        Check(past.endedKnown, "the fallen polity is closed");
        Equal(0, past.reignOffset, "the first polity starts at the first reign");
        Equal(1, past.reigns.Count, "the fallen polity owns only its own reign");

        CountryHistoryReport current = CountryHistoryReport.Build(822, 300, 2);
        Equal(250, current.foundedYear, "the current polity starts at the change year");
        Check(!current.endedKnown, "the current polity is still open");
        Equal(1, current.reignOffset, "the current polity's reign is the country's second");
        Equal(1, current.reigns.Count, "the current polity owns only its own reign");

        bool past_has_founding = false;
        for (int i = 0; i < past.events.Count; i++)
            if (past.events[i].kind == CountryEventKind.Founded) past_has_founding = true;
        Check(past_has_founding, "the fallen polity keeps its founding event");

        bool current_has_founding = false;
        for (int i = 0; i < current.events.Count; i++)
            if (current.events[i].kind == CountryEventKind.Founded) current_has_founding = true;
        Check(!current_has_founding, "the current polity does not inherit the old founding event");

        string text = ChronicleExport.BuildCountryHistory(822, false, 1);
        Check(text.Contains("第 1 朝"), "the exported title names the dynasty: " + text);
    }

    /// <summary>
    /// v11 → v12：pastPolities 折成朝表，并纠回 v11 存的错名。
    ///
    /// 旧实现（D109）在 RenameKingdom 之后取旧名，所以 pastPolities[i].name 实际是
    /// 第 i+1 朝的国名。真实名按 nameHistory 一一定名。
    /// </summary>
    private static void CountryPolityMigration(string folder)
    {
        // 手写 v11 结构：老国名「宋」、改朝后「新宋」，pastPolities 里错存成「新宋」。
        File.WriteAllText(LedgerPath(folder),
            "{\"version\":11,\"nodes\":{},\"contexts\":{},\"kingdoms\":[],\"clanEvents\":[]," +
            "\"countryEvents\":[],\"wars\":[]," +
            "\"countries\":[{\"kingdomId\":823,\"firstName\":\"宋\",\"lastName\":\"新宋\"," +
            "\"nameHistory\":[\"宋\",\"新宋\"],\"firstSeenYear\":200," +
            "\"foundedYear\":250,\"foundedKnown\":true,\"endedYear\":-1,\"endedKnown\":false," +
            "\"endKind\":\"\",\"lastKingId\":-1,\"lastKingName\":\"\"," +
            "\"endCities\":-1,\"endPopulation\":-1,\"endStatsKnown\":false," +
            "\"pastPolities\":[{\"name\":\"新宋\",\"realm\":\"宋\",\"foundedYear\":200," +
            "\"endedYear\":250,\"lastKingName\":\"\",\"derived\":false}]}]}");
        Reload(folder);

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(823, out record), "v11 country reloads");
        Equal(1, FallenCount(record), "pastPolities becomes one fallen dynasty");
        Check(Fallen(record, 0).inferred, "migrated entries are marked");
        Equal("宋", Fallen(record, 0).firstName, "the fallen dynasty gets its real starting name");
        Equal("新宋", Fallen(record, 0).lastName, "the fallen dynasty keeps its ending name");
        Equal(200, Fallen(record, 0).foundedYear, "founding year comes from the old polity");
        Equal(250, Fallen(record, 0).endedYear, "end year comes from the old polity");
        Equal(250, record.CurrentFoundedYear(), "the current era is re-anchored at the change year");
        Equal("新宋", record.Name(), "the country keeps its current name");

        // 迁移只做一遍：再读一次不重复补。
        LineageLedger.Save(folder);
        Reload(folder);
        Check(LineageLedger.TryGetCountry(823, out record), "migrated country reloads");
        Equal(1, FallenCount(record), "migration does not duplicate on the next load");
        Equal("宋", Fallen(record, 0).firstName, "the corrected name survives a reload");
    }

    /// <summary>
    /// D113：v12 早期写入路径把新朝国号取在改名之前，落盘后每朝国号都等于前一朝国名的号
    /// （真实档 save22：「国号秦、国名哀牢国」）。国号只由该朝起始国名剥出（宪法 11.13.2），
    /// 读档时必须按国名重算，并把继位流水与本朝国号一起对齐；修完再存一遍，落盘即自洽。
    /// </summary>
    private static void CountryRealmSelfHeal(string folder)
    {
        Date.CurrentYear = 250;
        Kingdom kingdom = MakeKingdom(840);
        kingdom.name = "陈";
        Actor firstKing = Make(8401, "太祖", age: 40);
        World.world.units.Add(firstKing);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, firstKing, false);
        kingdom.data.kingID = 8401L;
        kingdom.king = firstKing;
        World.world.kingdoms.Add(kingdom);
        LineageLedger.RecordCountryFounded(840, "陈", 250, "始封");

        Date.CurrentYear = 260;
        LineageLedger.RecordCountryRenamed(840, "陈", "齐", 260, "徙封");
        Date.CurrentYear = 270;
        LineageLedger.RecordCountryRenamed(840, "齐", "田齐", 270, "田氏代齐");
        Actor secondKing = Make(8402, "新太祖", age: 30);
        World.world.units.Add(secondKing);
        LineageLedger.CurrentAccessionKind = AccessionKinds.DynastyFounded;
        LineageLedger.RecordAccession(kingdom, 8401L, "太祖", secondKing, false);
        LineageLedger.CurrentAccessionKind = string.Empty;
        kingdom.king = secondKing;
        LineageLedger.RecordCountryDynastyChanged(840, "陈", "齐", "田齐", 270, "田氏代齐");
        LineageLedger.Save(folder);

        // 篡改落盘：第二朝国号停在改名前的「齐」，与它的起始国名「田齐」对不上。
        JObject json = ReadJson(folder);
        JObject country = null;
        foreach (JObject item in (JArray)json["countries"])
        {
            if (item.Value<long>("kingdomId") == 840L) { country = item; break; }
        }
        Check(country != null, "the country record is written to json");
        JArray dynasties = (JArray)country["dynasties"];
        Equal(2, dynasties.Count, "two dynasties written");
        dynasties[1]["realm"] = "齐";

        // 同一处错位也钉进了继位流水（SyncLastReignRealm 当年补的是改名前的号）。
        foreach (JObject item in (JArray)json["kingdoms"])
        {
            if (item.Value<long>("kingdomId") != 840L) continue;
            JArray records = (JArray)item["records"];
            records[records.Count - 1]["realm"] = "齐";
            break;
        }
        File.WriteAllText(LedgerPath(folder), json.ToString());

        Reload(folder);

        // 自愈要留痕：存档侧要知道落盘还是旧的（要等下一次保存才写新号）。
        bool warned = false;
        foreach (string warning in Chinese_Name.ModClass.Warnings)
        {
            if (warning.Contains("国家 840")) { warned = true; break; }
        }
        Check(warned, "the self-heal leaves a warning for the stale save");
        Chinese_Name.ModClass.Warnings.Clear();

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(840, out record), "the country reloads");
        Equal("田齐", record.dynasties[1].realm, "the loader re-derives the stale realm from the first name");
        Equal("田齐", LineageLedger.CurrentDynastyRealm(840), "the public realm read agrees");

        KingdomLedger ledger;
        Check(LineageLedger.TryGet(840, out ledger), "the kingdom ledger reloads");
        Equal("田齐", ledger.records[ledger.records.Count - 1].realm,
            "the reign ledger is rebased to the repaired realm");
        Equal("陈", record.dynasties[0].realm, "the fallen dynasty keeps its own realm");

        // 自愈只在内存里；再存一遍，落盘才自洽。
        LineageLedger.Save(folder);
        JObject rewritten = ReadJson(folder);
        JObject saved = null;
        foreach (JObject item in (JArray)rewritten["countries"])
        {
            if (item.Value<long>("kingdomId") == 840L) { saved = item; break; }
        }
        Check(saved != null, "the repaired country is written back");
        Equal("田齐", ((JArray)saved["dynasties"])[1].Value<string>("realm"),
            "the repaired realm is persisted");
    }

    private static void CountryEventDeduplication(string folder)
    {
        Date.CurrentYear = 300;
        LineageLedger.RecordCountryFounded(503, "卫", 300, "首次");
        LineageLedger.RecordCountryFounded(503, "卫", 300, "换个说法");
        Equal(1, LineageLedger.CountryEvents(503).Count, "same founding fact lands once");

        LineageLedger.RecordCountryRenamed(503, "卫", "郑", 310, "甲");
        LineageLedger.RecordCountryRenamed(503, "卫", "郑", 310, "乙");
        Equal(2, LineageLedger.CountryEvents(503).Count, "same rename fact lands once");

        LineageLedger.RecordCountryRenamed(503, "郑", "韩", 311, "不同年份是另一条事实");
        Equal(3, LineageLedger.CountryEvents(503).Count, "a different year is a different fact");

        // 迟到的重复投递：310 年那条改名在 311 年改名之后才重放，不得把最后国名改回去。
        Check(LineageLedger.RecordCountryRenamed(503, "卫", "郑", 310, "迟到重复") == null,
            "late duplicate rename is rejected");
        Check(LineageLedger.TryGetCountry(503, out CountryRecord afterLate), "country exists after late duplicate");
        Equal("韩", afterLate.Name(), "late duplicate does not roll the name back");
        Equal(3, afterLate.nameHistory.Count, "late duplicate does not append history");
        Equal(3, LineageLedger.CountryEvents(503).Count, "late duplicate adds no event");

        LineageLedger.RecordCountryCityTransfer(7, "新郑", 503, "韩", 504, "宋", 311, "投诚");
        LineageLedger.RecordCountryCityTransfer(7, "新郑", 503, "韩", 504, "宋", 311, "重复投递");
        Equal(4, LineageLedger.CountryEvents(503).Count, "repeat delivery does not duplicate the city loss");
        Equal(1, LineageLedger.CountryEvents(504).Count, "opposite side also lands once");

        List<CountryEvent> events = CountryEventsOf(503);
        HashSet<int> ids = new HashSet<int>();
        foreach (CountryEvent item in events) ids.Add(item.id);
        Equal(events.Count, ids.Count, "event ids are unique");

        // ids are global across countries, so the next id follows the maximum on either side.
        int maxId = events[events.Count - 1].id;
        foreach (CountryEvent item in CountryEventsOf(504))
        {
            if (item.id > maxId) maxId = item.id;
        }

        LineageLedger.Save(folder);
        Reload(folder);
        LineageLedger.RecordCountryRenamed(503, "韩", "魏", 312, "重开后再记一条");
        List<CountryEvent> after = CountryEventsOf(503);
        Equal(5, after.Count, "new event after reload");
        Equal(maxId + 1, after[after.Count - 1].id, "event id continues from the loaded global maximum");
        HashSet<int> afterIds = new HashSet<int>();
        foreach (CountryEvent item in after) afterIds.Add(item.id);
        Equal(after.Count, afterIds.Count, "reload does not reuse an event id");
    }

    private static void CountrySplitRelations(string folder)
    {
        Date.CurrentYear = 400;
        LineageLedger.ObserveCountry(600, "周");
        LineageLedger.RecordCountryFounded(600, "周", 300, "受命");
        LineageLedger.RecordCountrySplit(600, "周", 601, "晋", 400, "曲沃代翼");
        LineageLedger.RecordCountrySplit(600, "周", 602, "楚", 400, "子爵僭越");

        List<CountryEvent> parent = CountryEventsOf(600);
        Equal(3, parent.Count, "parent has founding and two splinter events");
        Equal(2, CountKind(parent, CountryEventKind.SplitOff), "both children are recorded on the parent");
        Check(parent.Exists(item => item.kind == CountryEventKind.SplitOff && item.relatedKingdomId == 601L),
            "first child relation");
        Check(parent.Exists(item => item.kind == CountryEventKind.SplitOff && item.relatedKingdomId == 602L),
            "second child relation");

        List<CountryEvent> first = CountryEventsOf(601);
        Equal(2, first.Count, "first child has founding and split relation");
        Equal(CountryEventKind.Founded, first[0].kind, "child founding is recorded");
        Equal(-1L, first[0].relatedKingdomId, "child founding keeps the founding-callback key");
        Equal(CountryEventKind.SplitFrom, first[1].kind, "child records where it split from");
        Equal(600L, first[1].relatedKingdomId, "child points back to the parent");

        // KingdomFoundingPatch fires for makeOwnKingdom too (V4): same founding fact must not duplicate.
        LineageLedger.RecordCountryFounded(601, "晋", 400, "建国回调");
        Equal(2, CountryEventsOf(601).Count, "founding callback does not duplicate the split child");

        Check(LineageLedger.TryGetCountry(601, out CountryRecord child), "child country record exists");
        Equal(400, child.CurrentFoundedYear(), "split child founding year");
        Equal(400, child.firstSeenYear, "split child first seen year");

        LineageLedger.Save(folder);
        Reload(folder);
        Equal(3, CountryEventsOf(600).Count, "parent relations round-trip");
        Equal(2, CountryEventsOf(601).Count, "child relations round-trip");
        Check(LineageLedger.TryGetCountry(601, out CountryRecord reloadedChild), "child record reloads");
        Equal(400, reloadedChild.CurrentFoundedYear(), "child founding year round-trips");
    }

    private static void CountryCityTransfers(string folder)
    {
        Date.CurrentYear = 500;
        LineageLedger.RecordCountryCityTransfer(9, "郢", 610, "楚", 611, "秦", 500, "拔郢");

        List<CountryEvent> lost = CountryEventsOf(610);
        Equal(1, lost.Count, "old owner records one loss");
        Equal(CountryEventKind.CityLost, lost[0].kind, "loss kind");
        Equal(611L, lost[0].relatedKingdomId, "loss points at the new owner");
        Equal(9L, lost[0].cityId, "loss carries the city id");
        Equal("郢", lost[0].cityName, "loss carries the city name");

        List<CountryEvent> taken = CountryEventsOf(611);
        Equal(1, taken.Count, "new owner records one gain");
        Equal(CountryEventKind.CityTaken, taken[0].kind, "gain kind");
        Equal(610L, taken[0].relatedKingdomId, "gain points back at the old owner");

        LineageLedger.RecordCountryCityTransfer(9, "郢", 610, "楚", 611, "秦", 500, "重复");
        Equal(1, CountryEventsOf(610).Count, "duplicate loss dedupes");
        Equal(1, CountryEventsOf(611).Count, "duplicate gain dedupes");

        LineageLedger.RecordCountryCityTransfer(10, "陈城", -1, null, 611, "秦", 501, "置县");
        Equal(2, CountryEventsOf(611).Count, "neutral city only produces a gain");
        Equal(1, CountryEventsOf(610).Count, "neutral city does not touch the old owner");

        LineageLedger.RecordCountryCityTransfer(11, "寿春", 610, "楚", -1, null, 502, "城随国灭");
        Equal(2, CountryEventsOf(610).Count, "city lost to no one only produces a loss");

        Check(!LineageLedger.RecordCountryCityTransfer(12, "无主", -1, null, -1, null, 503, "无变化"),
            "neither side means no event at all");

        LineageLedger.Save(folder);
        Reload(folder);
        Equal(2, CountryEventsOf(610).Count, "city losses round-trip");
        Equal(2, CountryEventsOf(611).Count, "city gains round-trip");
    }

    private static void CountryEndedSnapshot(string folder)
    {
        Date.CurrentYear = 600;
        LineageLedger.RecordCountryFounded(620, "燕", 550, "始封");
        CountryRecord record = LineageLedger.RecordCountryEnded(620, "燕", 600, 6201L, "燕王喜",
            1, 42, true, "末城陷落");
        Check(record != null, "end writes a country record");
        Equal(600, record.EndedYear(), "end year frozen");
        Check(record.HasEnded(), "end flag set");
        Equal(CountryEndKind.Removed, record.EndKind(), "the only end kind is the original removal");
        Equal(6201L, record.lastKingId, "last king id frozen");
        Equal("燕王喜", record.lastKingName, "last king name frozen");
        Equal(1, record.endCities, "end city count frozen");
        Equal(42, record.endPopulation, "end population frozen");
        Check(record.endStatsKnown, "end stats are marked known");
        Check((record.CurrentFoundedYear() > 0), "end does not erase founding facts");

        Equal(2, CountryEventsOf(620).Count, "founding and ending are both recorded");
        Equal(CountryEventKind.Ended, CountryEventsOf(620)[1].kind, "ending kind");

        // A repeated removal callback must not rewrite the frozen facts.
        CountryRecord again = LineageLedger.RecordCountryEnded(620, "燕", 601, 9999L, "别人",
            5, 500, true, "重复");
        Check(ReferenceEquals(record, again), "repeat returns the same record");
        Equal(600, record.EndedYear(), "repeat keeps the end year");
        Equal(6201L, record.lastKingId, "repeat keeps the last king");
        Equal(1, record.endCities, "repeat keeps the end cities");
        Equal(42, record.endPopulation, "repeat keeps the end population");
        Equal(2, CountryEventsOf(620).Count, "repeat ending dedupes");

        LineageLedger.RecordCountryFounded(621, "赵", 590, "始封");
        Check(LineageLedger.TryGetCountry(621, out CountryRecord living), "living country exists");
        Check(!living.HasEnded(), "living country is not ended");
        Equal(-1, living.EndedYear(), "living country keeps the end year sentinel");
        Equal(-1, living.endCities, "unknown end cities stay a sentinel");
        Equal(-1, living.endPopulation, "unknown end population stays a sentinel");

        LineageLedger.Save(folder);
        Reload(folder);
        Check(LineageLedger.TryGetCountry(620, out CountryRecord reloaded),
            "ended country is readable without a live Kingdom object");
        Equal(600, reloaded.EndedYear(), "end year round-trips");
        Equal(CountryEndKind.Removed, reloaded.EndKind(), "end kind round-trips");
        Equal("燕王喜", reloaded.lastKingName, "last king round-trips");
        Equal(1, reloaded.endCities, "end cities round-trip");
        Equal(42, reloaded.endPopulation, "end population round-trips");
    }

    private static void CountryTrimKeepsHistory(string folder)
    {
        // 继位记录上限 800（D161）；法统事件上限随常量（D161：4000），两边各多写一条触发裁剪。
        StringBuilder records = new StringBuilder();
        for (int i = 1; i <= 801; i++)
        {
            if (i > 1) records.Append(',');
            records.Append("{\"seq\":").Append(i).Append(",\"year\":").Append(i)
                .Append(",\"toId\":").Append(7000 + i).Append(",\"toName\":\"王").Append(i)
                .Append("\",\"events\":[]}");
        }

        StringBuilder ledgerEvents = new StringBuilder();
        int eventFixture = LineageLedger.MAX_LEDGER_EVENTS + 1;
        for (int i = 1; i <= eventFixture; i++)
        {
            if (i > 1) ledgerEvents.Append(',');
            ledgerEvents.Append("{\"seq\":").Append(i).Append(",\"year\":").Append(i)
                .Append(",\"kind\":\"LawfulAccession\",\"kingdomId\":700,\"fromId\":-1," +
                        "\"toId\":").Append(7000 + i).Append(",\"note\":\"\"}");
        }

        File.WriteAllText(LedgerPath(folder),
            "{\"version\":9,\"nodes\":{},\"contexts\":{},\"kingdoms\":[{\"kingdomId\":700," +
            "\"name\":\"长国\",\"records\":[" + records.ToString() + "],\"ledgerEvents\":[" +
            ledgerEvents.ToString() + "]}]," +
            "\"clanEvents\":[],\"countries\":[{\"kingdomId\":700,\"firstName\":\"长国\"," +
            "\"lastName\":\"长国\",\"nameHistory\":[\"长国\"],\"firstSeenYear\":100," +
            "\"foundedYear\":100,\"foundedKnown\":true,\"endedYear\":-1,\"endedKnown\":false," +
            "\"endKind\":\"\",\"lastKingId\":-1,\"lastKingName\":\"\",\"endCities\":-1," +
            "\"endPopulation\":-1,\"endStatsKnown\":false}],\"countryEvents\":[{\"id\":7," +
            "\"year\":100,\"kind\":\"Founded\",\"kingdomId\":700,\"relatedKingdomId\":-1," +
            "\"cityId\":-1,\"cityName\":\"\",\"oldName\":\"\",\"newName\":\"长国\",\"note\":\"\"}]}");
        Reload(folder);

        Check(LineageLedger.TryGet(700, out KingdomLedger ledger), "long kingdom loads");
        Equal(801, ledger.records.Count, "fixture starts above the reign cap");
        Equal(eventFixture, ledger.ledgerEvents.Count, "fixture starts above the lawful-event cap");
        Equal(1, LineageLedger.Countries().Count, "country record loaded");
        Equal(1, LineageLedger.CountryEvents(700).Count, "country event loaded");

        Actor king = Make(7999, "新王", age: 30);
        World.world.units.Add(king);
        Date.CurrentYear = 800;
        LineageLedger.RecordAccession(MakeKingdom(700), -1L, string.Empty, king, false);

        Check(LineageLedger.TryGet(700, out ledger), "kingdom remains after trim");
        Equal(800, ledger.records.Count, "reign records are trimmed to the cap");
        Equal(LineageLedger.MAX_LEDGER_EVENTS, ledger.ledgerEvents.Count, "lawful events are trimmed to the cap");
        Equal(1, LineageLedger.Countries().Count, "trimming does not drop country records");
        Equal(1, LineageLedger.CountryEvents(700).Count, "trimming does not drop country events");
        Check(LineageLedger.TryGetCountry(700, out CountryRecord record), "country still readable");
        Equal("长国", record.FirstName(), "country facts survive trimming");
        Check((record.CurrentFoundedYear() > 0), "founding fact survives trimming");
    }

    private static void CountryWorldChangeGuard(string folder)
    {
        Date.CurrentYear = 900;
        LineageLedger.RecordCountryFounded(800, "旧国", 900, "旧世界");
        Equal(1, LineageLedger.Countries().Count, "old world country exists");

        LineageLedger.BeginWorldChange();
        Check(!LineageLedger.WorldReady, "world is switching");
        Check(LineageLedger.ObserveCountry(801, "新国") == null, "observation is rejected");
        Check(LineageLedger.RecordCountryFounded(801, "新国", 900, null) == null, "founding is rejected");
        Check(LineageLedger.RecordCountryRenamed(800, "旧国", "改名", 900, null) == null, "rename is rejected");
        Check(LineageLedger.RecordCountryDynastyChanged(800, string.Empty, "旧国",
            "新朝", 900, null) == null, "dynasty change is rejected");
        Check(!LineageLedger.RecordCountrySplit(800, "旧国", 801, "新国", 900, null), "split is rejected");
        Check(!LineageLedger.RecordCountryCityTransfer(1, "城", 800, "旧国", 801, "新国", 900, null),
            "city transfer is rejected");
        Check(LineageLedger.RecordCountryEnded(800, "旧国", 900, -1L, string.Empty, -1, -1, false, null) == null,
            "ending is rejected");
        Equal(1, LineageLedger.Countries().Count, "no country is added during a world change");
        Equal(1, LineageLedger.CountryEvents(800).Count, "no event is added during a world change");
        Check(LineageLedger.TryGetCountry(800, out _), "old-world reads stay available");

        LineageLedger.FinishWorldChange();
        Check(LineageLedger.RecordCountryFounded(801, "新国", 900, null) != null,
            "writes resume after the world is ready");
        Equal(2, LineageLedger.Countries().Count, "new-world country is accepted after ready");

        LineageLedger.Reset();
        Equal(0, LineageLedger.Countries().Count, "Reset clears countries");
        Equal(0, LineageLedger.CountryEvents(800).Count, "Reset clears country events");
    }

    private static void CountryObservationIsNotHistory(string folder)
    {
        Date.CurrentYear = 1000;
        LineageLedger.ObserveCountry(810, "甲");
        Date.CurrentYear = 1010;
        LineageLedger.ObserveCountry(810, "乙");

        Check(LineageLedger.TryGetCountry(810, out CountryRecord record), "observed country exists");
        Equal(1000, record.firstSeenYear, "first seen year stays at the first observation");
        Equal("甲", record.FirstName(), "first name is the first observed name");
        Equal("乙", record.Name(), "last name follows observation");
        Check(!(record.CurrentFoundedYear() > 0), "observation does not invent a founding");
        Equal(-1, record.CurrentFoundedYear(), "founding year stays unknown");
        Equal(0, record.nameHistory.Count, "observation does not invent a rename");
        Equal(0, LineageLedger.CountryEvents(810).Count, "observation writes no event");

        // A backfilled event may move the first-seen year earlier, but still must not claim a founding.
        LineageLedger.RecordCountryEvent(810, CountryEventKind.Note, 950, -1L, -1L,
            null, null, "乙", "earlier note");
        Check(LineageLedger.TryGetCountry(810, out record), "country remains after the note");
        Equal(950, record.firstSeenYear, "earlier evidence moves first seen back");
        Check(!(record.CurrentFoundedYear() > 0), "earlier evidence still does not invent a founding year");
        Equal(0, record.nameHistory.Count, "notes do not create name history");

        // When a rename is the first evidence of a country, the old name is the earliest recorded name.
        LineageLedger.RecordCountryRenamed(811, "旧名", "新名", 1020, "首次证据");
        Check(LineageLedger.TryGetCountry(811, out CountryRecord renamed), "rename created the record");
        Equal("旧名", renamed.FirstName(), "first name takes the older rename evidence");
        Equal("新名", renamed.Name(), "last name takes the current rename evidence");
        Equal(2, renamed.nameHistory.Count, "rename history keeps both names");

        LineageLedger.Save(folder);
        Reload(folder);
        Check(LineageLedger.TryGetCountry(810, out CountryRecord persisted), "observation persists");
        Equal("乙", persisted.Name(), "observed name round-trips");
        Equal(0, persisted.nameHistory.Count, "observation still creates no history after reload");
        Equal(1, LineageLedger.CountryEvents(810).Count, "note event round-trips");
    }

    private static void CountryReadFiltering(string folder)
    {
        Date.CurrentYear = 1100;
        LineageLedger.RecordCountryFounded(820, "甲国", 1100, "始封");
        LineageLedger.RecordCountryFounded(821, "乙国", 1100, "始封");
        LineageLedger.RecordCountryCityTransfer(5, "边城", 820, "甲国", 821, "乙国", 1100, "边城易手");

        Equal(2, LineageLedger.Countries().Count, "two country records");
        Equal(2, LineageLedger.CountryEvents(820).Count, "first country has founding and loss");
        Equal(2, LineageLedger.CountryEvents(821).Count, "second country has founding and gain");
        Check(!LineageLedger.TryGetCountry(999, out _), "unknown country is not found");
        Check(!LineageLedger.TryGetCountry(-1L, out _), "negative id is rejected");
        Equal(0, LineageLedger.CountryEvents(-1L).Count, "negative id has no events");

        LineageLedger.Save(folder);
        Reload(folder);
        Equal(2, LineageLedger.Countries().Count, "filtering stays after reload");
        Equal(2, LineageLedger.CountryEvents(820).Count, "filtered events stay after reload");
    }

    private static void CountryHistoryReportFromLedger(string folder)
    {
        Date.CurrentYear = 500;
        LineageLedger.RecordCountryFounded(830, "陈", 400, "始封");
        LineageLedger.RecordCountryRenamed(830, "陈", "齐", 450, "徙封");
        LineageLedger.RecordCountrySplit(830, "齐", 831, "晋", 460, "曲沃代翼");
        LineageLedger.RecordCountryCityTransfer(5, "郢", 830, "齐", 831, "晋", 470, "拔郢");
        LineageLedger.RecordCountryEnded(830, "齐", 500, 8301L, "齐王", 1, 42, true, "末城陷落");

        CountryHistoryReport report = CountryHistoryReport.Build(830, 500);
        Equal(830L, report.kingdomId, "report carries the country id");
        Equal("陈", report.firstName, "report keeps the first name");
        Equal("齐", report.lastName, "report keeps the last name");
        Equal(2, report.nameHistory.Count, "name history is copied");
        Equal(400, report.foundedYear, "founded year");
        Check(report.foundedKnown, "founded fact");
        Equal(500, report.endedYear, "ended year");
        Check(report.endedKnown, "ended fact");
        Equal(400, report.SpanStart, "span starts at the founding year");
        Equal(500, report.SpanEnd, "span ends at the end year");
        Equal(101, report.SpanYears, "400..500 inclusive = 101 years");
        Check(!report.PartialKnown, "complete facts are not marked partial");
        Check(LineageLedger.TryGetCountry(830, out CountryRecord record), "raw record for the light index");
        Equal("齐", record.Name(), "raw record keeps the last name");
        List<PolityView> single = LineageLedger.PolitiesOf(830);
        Equal(1, single.Count, "a country without a dynasty change has one polity");
        Equal("四百年 — 五百年（一百零一年）", CountryHistoryReport.SpanText(single[0], 500),
            "catalog span uses the same inclusive years");
        Check(!CountryHistoryReport.IsPolityPartial(single[0]), "catalog completeness uses the same rule");
        Equal(5, report.events.Count, "five structural events");
        Equal(1, report.relations.Count, "one split relation");
        Equal(CountryEventKind.SplitOff, report.relations[0].kind, "parent side relation");
        Equal(831L, report.relations[0].kingdomId, "relation points at the child");
        Equal(1, report.endCities, "end city snapshot");
        Equal(42, report.endPopulation, "end population snapshot");
        Check(report.endStatsKnown, "end stats are known");
        Equal("改名", CountryHistoryReport.KindText(CountryEventKind.Renamed), "kind text");
    }

    /// <summary>
    /// 目录行只借国史的轻量口径：政体年祚、末王名、部分可考。
    /// 不建完整报告（不扫事件/关系），但三条规则必须和详情/导出同源——现在同源单位是「政体」。
    /// </summary>
    private static void CountryIndexLightRules(string folder)
    {
        Date.CurrentYear = 400;
        LineageLedger.RecordCountryFounded(850, "陈", 400, "始封");
        LineageLedger.RecordCountryEnded(850, "陈", 500, 8501L, "陈王", 2, 30, true, "终");
        Check(LineageLedger.TryGetCountry(850, out CountryRecord exact), "exact record");
        List<PolityView> exact_polity = LineageLedger.PolitiesOf(850);
        Equal(101, CountryHistoryReport.PolityYears(exact_polity[0], 500), "founded..ended inclusive");
        Check(!CountryHistoryReport.IsPolityPartial(exact_polity[0]), "founded + end stats = complete");
        Equal("陈王", exact_polity[0].lastKingName, "frozen last king wins");
        Equal("陈王", CountryHistoryReport.LastKingName(exact, "失载"), "record overload agrees");

        Date.CurrentYear = 420;
        LineageLedger.ObserveCountry(851, "始见国");
        LineageLedger.RecordCountryEnded(851, "始见国", 500, -1L, "", 1, 10, true, "终");
        Check(LineageLedger.TryGetCountry(851, out CountryRecord seen), "seen-only record");
        Check(!(seen.CurrentFoundedYear() > 0), "no founding event");
        List<PolityView> seen_polity = LineageLedger.PolitiesOf(851);
        Equal(81, CountryHistoryReport.PolityYears(seen_polity[0], 500),
            "first-seen span is a lower bound");
        Check(CountryHistoryReport.IsPolityPartial(seen_polity[0]), "no founding = partial");

        Date.CurrentYear = 450;
        LineageLedger.RecordCountryFounded(852, "存续国", 450, "始封");
        Check(LineageLedger.TryGetCountry(852, out CountryRecord living), "living record");
        List<PolityView> living_polity = LineageLedger.PolitiesOf(852);
        Equal(1, CountryHistoryReport.PolityYears(living_polity[0], 450), "an open polity counts its era year");
        Equal("失载", CountryHistoryReport.LastKingName(living, "失载"), "no last king = caller fallback");

        PolityView noStart = new PolityView { endedKnown = true, endedYear = 500 };
        Equal(-1, CountryHistoryReport.PolityYears(noStart, 500), "no start yields unknown span");
        Equal("失载", CountryHistoryReport.LastKingName(string.Empty, null, "失载"),
            "null reigns fallback");
        Equal("末王", CountryHistoryReport.LastKingName(string.Empty,
                new List<ReignRecord> { new ReignRecord { toName = "末王" } }, "失载"),
            "report overload uses the last reign name");

        // 旧档记录没有冻结末王名时，退到账本最后一条继位记录。
        Date.CurrentYear = 460;
        LineageLedger.ObserveCountry(853, "记录国");
        Kingdom kingdom = MakeKingdom(853);
        Actor king = Make(8531, "记账王", age: 40);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1, string.Empty, king, false);
        LineageLedger.RecordCountryEnded(853, "记录国", 500, -1L, "", 1, 10, true, "终");
        Check(LineageLedger.TryGetCountry(853, out CountryRecord fallback), "fallback record");
        Equal("记账王", CountryHistoryReport.LastKingName(fallback, "失载"),
            "country record falls back to the last reign");

        LineageLedger.Save(folder);
    }

    private static void CountryHistoryExportText(string folder)
    {
        Date.CurrentYear = 700;
        LineageLedger.RecordCountryFounded(840, "宋", 600, "始封");
        // 纪年只列即位/去位/开战/收场，所以这里先给国家一位开国君主，时间轴才有可读的行。
        Kingdom kingdom = MakeKingdom(840);
        kingdom.name = "宋";
        Actor king = Make(8401L, "商王", age: 40);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
        LineageLedger.RecordCountryRenamed(840, "宋", "商", 650, "改号");
        LineageLedger.RecordCountrySplit(840, "商", 841, "卫", 660, "分封");
        LineageLedger.RecordCountryCityTransfer(5, "郢", 840, "商", 841, "卫", 670, "拔郢");
        LineageLedger.RecordCountryEnded(840, "商", 700, 8401L, "商王", 1, 30, true, "末城陷落");

        string text = ChronicleExport.BuildCountryHistory(840);
        Check(text.Contains("《商》者"), "title opens the narrative");
        Check(text.Contains("六百年自立建国"), "founding line follows the recorded origin");
        Check(!text.Contains("受封建国"), "the old feudal wording is gone");
        Check(text.Contains("七百年，亡"), "ending line uses in-world wording");
        Check(!text.Contains("原版移除"), "internal end kind is not shown");
        Check(text.Contains("国号沿革"), "name history section");
        Check(text.Contains("国名宋 → 商"), "realm section lists the dynasty names");
        Check(text.Contains("第一朝"), "realm section numbers the dynasty");
        Check(text.Contains("邦国关系"), "relations section");
        Check(text.Contains("\n纪年\n"), "succession, wars and events share one timeline section");
        Check(!text.Contains("\n大事\n") && !text.Contains("\n世系\n") && !text.Contains("\n战事\n"),
            "the three old sections are gone");
        // 纪年只列即位、去位、开战、收场；得失城留在账本，不再逐年进纪年（2026-11-18 用户裁决）。
        Check(LineWith(text, "郢") == null && !text.Contains("郢"),
            "the city loss no longer crowds the timeline: " + text);
        List<CountryEvent> events = CountryEventsOf(840);
        Check(CountKind(events, CountryEventKind.CityLost) + CountKind(events, CountryEventKind.CityTaken) == 1,
            "the city loss is still recorded in the ledger");
        Check(text.Contains("末城陷落"), "ending note is kept");
        // 卷首末句是叙述，不是报表：末王并入终结句，城/民带量词（《文风》§四 C3、§五）。
        Check(text.Contains("末王商王，城 1 座，民 30 口"), "ending line folds in the last king with measure words");
        Check(!text.Contains("末王 "), "the last king no longer sits on a dangling line of its own");
        Check(text.Contains("国势"), "summary section is renamed");
        Check(!text.Contains("编年摘要"), "old summary label is gone");

        Check(ChronicleExport.BuildCountryHistory(9999).Contains("未找到"),
            "unknown country exports a readable placeholder");

        // 旧档终结附记曾把实现词写进 note；显示时必须收回史书语汇。
        LineageLedger.RecordCountryFounded(842, "陈", 600, "始封");
        LineageLedger.RecordCountryEnded(842, "陈", 700, -1L, string.Empty, -1, -1, false, "原版移除");
        string legacy = ChronicleExport.BuildCountryHistory(842);
        Check(legacy.Contains("七百年，亡") && !legacy.Contains("原版移除"), "legacy end note is translated");
        Check(!legacy.Contains("原版移除"), "legacy end note does not leak");

        LineageLedger.Save(folder);
        string path;
        Check(ChronicleExport.TryWriteCountryHistory(840, false, out path), "country history writes to disk");
        Check(!string.IsNullOrEmpty(path) && File.Exists(path), "country history file exists");
        Check(File.ReadAllText(path).Contains("国家史"), "written file carries the country history");
    }

    /// <summary>D106：国史纪年要按年写即位、起兵、崩与继位，不再把世系与战事拆成两节报数字。</summary>
    private static void CountryHistoryNarrative(string folder)
    {
        Date.CurrentYear = 610;
        LineageLedger.RecordCountryFounded(860, "宋", 600, "始封");
        Kingdom kingdom = MakeKingdom(860);
        kingdom.name = "宋";
        kingdom.capital = new City { name = "亳" };

        Actor founder = Make(8601L, "子乙", age: 50);
        founder.clan = new Clan { name = "商氏", surname = "商" };
        World.world.units.Add(founder);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, founder, false);

        KingdomLedger ledger;
        Check(LineageLedger.TryGet(860, out ledger), "ledger exists");
        ReignRecord first = ledger.records[ledger.records.Count - 1];
        first.deathYear = 650;
        first.deathCity = "亳";
        first.deathCause = ChronicleText.DeathCauseNatural;
        first.deathAge = 50;
        first.warWon = 1;
        first.deadOurs = 3;
        first.deadTheirs = 5;
        first.endCities = 3;
        first.endPopulation = 100;
        ReignTitling.AddWarEvent(first, 640, LineageLedger.WAR_WON, "周", 3, 5,
            ReignTitling.STANCE_ATTACKER);

        // 同朝内改名：国号一朝一号，帝号不随改名而变（D111）。
        Date.CurrentYear = 645;
        kingdom.name = "商";
        LineageLedger.RecordCountryRenamed(860, "宋", "商", 645, "改号");

        Date.CurrentYear = 651;
        Actor son = Make(8602L, "子丙", father: 8601L, parent1: 8601L, age: 30);
        son.clan = new Clan { name = "商氏", surname = "商" };
        World.world.units.Add(son);
        LineageLedger.CaptureBeforeDestroy(founder);
        LineageLedger.RecordAccession(kingdom, 8601L, "子乙", son, false);

        ReignRecord second = ledger.records[ledger.records.Count - 1];
        second.posthumous = "武";
        second.deathYear = 700;
        second.deathCity = "亳";
        second.deathCause = ChronicleText.DeathCauseSlain;
        second.deathAge = 49;
        second.endCities = 1;
        second.endPopulation = 30;

        LineageLedger.RecordCountryEnded(860, "商", 700, 8602L, "子丙", 1, 30, true, "末城陷落");
        Date.CurrentYear = 700;

        string text = ChronicleExport.BuildCountryHistory(860);
        Check(text.Contains("\n纪年\n"), "one timeline section replaces succession, wars and events");
        Check(text.Contains("子乙"), "first ruler is listed");
        Check(text.Contains("子丙"), "second ruler is listed");
        Check(text.Contains("宋武王"), "the ruler is titled by his dynasty\u0027s realm");
        Check(!text.Contains("商武王"), "a mid-dynasty rename does not retitle the rulers");
        Check(text.Contains("继位"), "simple succession is not skipped");
        Check(text.Contains("王伐周"), "war names the opponent and stance");
        Check(text.Contains("七百年，亡"), "ending is in-world");
        Check(!text.Contains("原版移除"), "no internal end kind");
        Check(text.Contains("国势"), "summary section");
        Check(text.Contains("传二主"), "ruler count in the preamble");

        // 纪年是一条绝对年时间轴：即位 → 起兵 → 崩 → 继位 → 末王死，先后必须与年一致。
        int from = text.IndexOf("\n纪年\n");
        // 没有邦交的国家不出「邦国关系」节，切段就落到下一节「国势」上。
        int to = text.IndexOf("\n邦国关系\n");
        if (to < 0) to = text.IndexOf("\n国势\n");
        Check(from >= 0 && to > from, "the timeline section exists: " + text);
        string timeline = text.Substring(from, to - from);
        int accession = timeline.IndexOf("开国即位");
        int war = timeline.IndexOf("王伐周");
        int death = timeline.IndexOf("崩于亳，享年五十");
        int heir = timeline.IndexOf("继位");
        int last = timeline.IndexOf("享年四十九");
        Check(accession >= 0 && accession < war && war < death && death < heir && heir < last,
            "the timeline reads year by year: " + timeline);
        Equal(1, Count(timeline, "王伐周"), "the war is written once in the timeline");
        Check(timeline.Contains("六百四十年，") && timeline.Contains("六百五十年，"),
            "every timeline row carries its own year");

        LineageLedger.Save(folder);
    }

    /// <summary>
    /// D116：国史纪年把一场战争拆成开战年、收场年两条，与即位、去位落在同一条时间轴上；
    /// 得失城留在账本不再进纪年（2026-11-18 用户裁决）；有战录时不再读旧 WAR 事件，同一条史实只写一次（CHRONICLE_STYLE 三、六）。
    /// </summary>
    private static void CountryTimelineField(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(880);
        kingdom.name = "商";
        Actor king = Make(8801L, "武丁", age: 40);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
        kingdom.data.kingID = 8801L;
        kingdom.king = king;
        World.world.kingdoms.Add(kingdom);
        LineageLedger.RecordCountryFounded(880, "商", 100, "始封");

        Kingdom other = MakeKingdom(881);
        other.name = "周";
        World.world.kingdoms.Add(other);
        LineageLedger.RecordCountryFounded(881, "周", 100, "始封");

        War war = WarFixture(kingdom, other, 9701L, "牧野之战", "武丁");
        LineageLedger.RecordWarStart(kingdom, other, war);

        // 旧档同年还留着 WAR 事件副本：有战录时它必须让位给开战/收场两条，不能各写一遍。
        KingdomLedger ledger;
        Check(LineageLedger.TryGet(880, out ledger), "timeline ledger exists");
        ReignRecord first = ledger.records[ledger.records.Count - 1];
        ReignTitling.AddWarEvent(first, 100, LineageLedger.WAR_WON, "周", 10, 20,
            ReignTitling.STANCE_ATTACKER);

        Date.CurrentYear = 105;
        war.data.winner = WarWinner.Attackers;
        war.data.dead_attackers = 10;
        war.data.dead_defenders = 20;
        war.Ended = true; LineageLedger.RecordWarClosed(war);
        LineageLedger.RecordCountryCityTransfer(5, "郢", 880, "商", 881, "周", 105, "拔郢");

        string text = ChronicleExport.BuildCountryHistory(880);
        Check(text.Contains("\n纪年\n"), "one timeline section: " + text);
        Check(!text.Contains("\n世系\n") && !text.Contains("\n战事\n") && !text.Contains("\n大事\n"),
            "the three old sections are gone");

        // 变体句只换措辞：先按事实词定位三行，再断言年份前缀与先后次序。
        string openLine = LineWith(text, "役曰「牧野之战」");
        string endLine = LineWith(text, "克之");
        string lossLine = LineWith(text, "我折 10，彼折 20");
        Check(openLine != null && openLine.StartsWith("一百年，", StringComparison.Ordinal)
            && openLine.Contains("武丁") && openLine.Contains("周"),
            "the war opens at the founding year, with the launching king: " + openLine);
        Check(LineWith(text, "郢") == null && !text.Contains("郢"),
            "the city loss stays out of the timeline: " + text);
        Check(CountKind(CountryEventsOf(880), CountryEventKind.CityLost) == 1,
            "the city loss is still in the ledger");
        Check(endLine != null && endLine.StartsWith("一百零五年，", StringComparison.Ordinal)
            && endLine.Contains("牧野之战"), "the outcome closes the war at its own year: " + endLine);
        Check(lossLine != null && text.Contains("\n　　　　我折 10，彼折 20"),
            "losses are a data row under the outcome: " + lossLine);

        int accession = text.IndexOf("武丁开国即位");
        int start = openLine == null ? -1 : text.IndexOf(openLine);
        int end = endLine == null ? -1 : text.IndexOf(endLine);
        int loss = lossLine == null ? -1 : text.IndexOf(lossLine);
        Check(accession >= 0 && accession < start, "the accession opens the founding year: " + text);
        Check(start >= 0 && start < end, "the war opens before it closes");
        Check(end >= 0 && end < loss, "the loss row follows the outcome it explains");
        Check(!text.Contains("一百年至一百零五年"), "a timeline row carries one year, not a span");
        Check(!text.Contains("王伐周"), "the legacy WAR event does not double the war");
        Check(text.Contains("凡战一役"), "the summary still counts one war");

        LineageLedger.Save(folder);
    }

    /// <summary>
    /// 身后结案（2026-11-20）：战事按 D114 挂在开战年那一任名下，收场却晚于该任结束年。
    /// 收场条要补一笔时点（「先王身后乃结」），本纪 EVENT 也不得再写「王伐 X」。
    /// </summary>
    private static void CountryPosthumousWarNote(string folder)
    {
        Date.CurrentYear = 200;
        Kingdom kingdom = MakeKingdom(890);
        kingdom.name = "商";
        Actor king = Make(8901L, "太甲", age: 40);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
        kingdom.data.kingID = 8901L;
        kingdom.king = king;
        World.world.kingdoms.Add(kingdom);
        LineageLedger.RecordCountryFounded(890, "商", 200, "始封");

        Kingdom other = MakeKingdom(891);
        other.name = "周";
        World.world.kingdoms.Add(other);
        LineageLedger.RecordCountryFounded(891, "周", 200, "始封");

        War war = WarFixture(kingdom, other, 9705L, "光复", "太甲");
        LineageLedger.RecordWarStart(kingdom, other, war);

        // 王崩于 205，战事拖到 220 才收场：收场时他已在位之外。
        Date.CurrentYear = 205;
        LineageLedger.EndReign(kingdom, king, "Death");
        Date.CurrentYear = 206;
        Actor heir = Make(8902L, "太戊", father: 8901L, parent1: 8901L, age: 20);
        World.world.units.Add(heir);
        LineageLedger.RecordAccession(kingdom, 8901L, "太甲", heir, false);

        Date.CurrentYear = 220;
        war.data.winner = WarWinner.Attackers;
        war.data.dead_attackers = 10;
        war.data.dead_defenders = 20;
        war.Ended = true;
        LineageLedger.RecordWarClosed(war);

        // 本纪事件：结算落在 190/205 之后，句面改「王崩后」，不得写「王伐」。
        KingdomLedger ledger;
        Check(LineageLedger.TryGet(890, out ledger), "posthumous ledger exists");
        ReignRecord first = ledger.records[0];
        ReignEvent warEvent = first.events.Find(item => item != null && item.kind == ReignEvent.WAR);
        Check(warEvent != null, "the settlement is written into the starting reign");
        Check(warEvent.text.Contains("王崩后，我师伐周"), "the dead king is not the subject: " + warEvent.text);
        Check(!warEvent.text.Contains("王伐周"), "no expedition is attributed to the dead king: " + warEvent.text);
        Check(ReignTag.Has(warEvent.tag, ReignTag.AfterDeath), "the event is tagged as settled after death");
        Equal(220, warEvent.year, "the event keeps the settlement year");

        // 国史纪年：开战条点名先王，收场条注明身后乃结。
        string text = ChronicleExport.BuildCountryHistory(890);
        Check(text.Contains("太甲"), "the opening line still names the late king: " + text);
        Check(text.Contains("先王身后乃结"), "the outcome line marks the posthumous settlement: " + text);
        Check(text.Contains("先王身后乃结。"), "the note closes the sentence");

        LineageLedger.Save(folder);
    }

    /// <summary>已终朝数（朝表末项恒为本朝，不计数）。</summary>
    private static int FallenCount(CountryRecord pRecord)
    {
        if (pRecord == null || pRecord.dynasties == null || pRecord.dynasties.Count == 0) return 0;
        return pRecord.dynasties.Count - 1;
    }

    /// <summary>取第 i 个已终朝（0 起）。</summary>
    private static DynastyRecord Fallen(CountryRecord pRecord, int pIndex)
    {
        return pRecord.dynasties[pIndex];
    }

    private static List<CountryEvent> CountryEventsOf(long pKingdomId)
    {
        return new List<CountryEvent>(LineageLedger.CountryEvents(pKingdomId));
    }

    private static int CountKind(List<CountryEvent> pEvents, string pKind)
    {
        int count = 0;
        foreach (CountryEvent item in pEvents)
        {
            if (item.kind == pKind) count++;
        }
        return count;
    }
}
#endif
