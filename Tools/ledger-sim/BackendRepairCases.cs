#if LEDGER_SIM
using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using Newtonsoft.Json.Linq;
namespace LedgerSim;
internal static partial class Program
{
    private static IEnumerable<(string Name, Action<string> Run)> BackendRepairCases()
    {
        yield return ("F12 circular rename preserves dynasty origin", CircularRenameOrigin);
        yield return ("F01 fully trimmed dynasty stays empty and keeps stable identity", TrimmedDynastyIdentity);
        yield return ("F01 polity queries never create missing facts", PolityQueryIsReadOnly);
        yield return ("F08 single country peace does not close whole war", DepartureDoesNotCloseWar);
        yield return ("F08 late war credit preserves ended reign snapshot", LateWarPreservesSnapshot);
        yield return ("F09 retirement never grants a posthumous name", RetirementHasNoPosthumous);
        yield return ("F11 CSV freezes tenure and keeps retirement death separate", CsvRetirementContract);
        yield return ("F11 CSV unknown dynasty stays empty and country names stay frozen", CsvIdentityAndNames);
        yield return ("F01 actual 421 accessions trim a whole dynasty and survive reload", ActualAccessionTrim);
        yield return ("F01 same-year dynasty changes keep identities; legacy ambiguity stays unknown", SameYearDynastyIdentity);
        yield return ("F04 birth evidence survives touch save reload and rejects transition writes", BirthEvidencePersistence);
        yield return ("F09 retired king dies after original country ends without extending reign", HistoricalRetirementDeath);
        yield return ("F08 countries leave independently and final reversal preserves their outcomes", MultiCountryDeparture);
        yield return ("F09 death classification rejects stale attackers and unknown evidence", DeathClassificationContract);
        yield return ("F01 unknown middle reign is not swallowed and empty ledger retains dynasties", UnknownAndEmptyDynasty);
        yield return ("F09 cancelled deaths and unknown historical facts do not create evidence", CancelledAndUnknownDeath);
        yield return ("F11 final-year event keeps its actual year", FinalYearKeepsActualYear);
        yield return ("F08 endWar early return cannot close a live war", WarEarlyReturnGuard);
        yield return ("F08 dynasty war selection follows participant reign identity", WarDynastySelection);
    }
    private static void CircularRenameOrigin(string folder)
    {
        LineageLedger.RecordCountryFounded(810, "陈国", 10, "");
        LineageLedger.RecordCountryRenamed(810, "陈国", "齐国", 20, "");
        LineageLedger.RecordCountryRenamed(810, "齐国", "陈国", 30, "");
        LineageLedger.TryGetCountry(810, out CountryRecord country);
        Equal("陈国", country.Current().firstName, "circular rename origin");
        Equal("陈", country.Current().realm, "circular rename realm");
        LineageLedger.Save(folder); Reload(folder);
        LineageLedger.TryGetCountry(810, out country);
        Equal("陈国", country.Current().firstName, "origin survives reload");
    }
    private static void TrimmedDynastyIdentity(string folder)
    {
        // Literal v12 fixture: first dynasty has no surviving reign. Unique year evidence maps retained rows to #2.
        File.WriteAllText(LedgerPath(folder), "{\"version\":12,\"countries\":[{\"kingdomId\":811,\"dynasties\":[{\"index\":1,\"firstName\":\"陈国\",\"lastName\":\"陈国\",\"realm\":\"陈\",\"foundedYear\":10,\"endedYear\":100,\"endKind\":\"DynastyFall\"},{\"index\":2,\"firstName\":\"齐国\",\"lastName\":\"齐国\",\"realm\":\"齐\",\"foundedYear\":100}]}],\"kingdoms\":[{\"kingdomId\":811,\"name\":\"齐国\",\"records\":[{\"seq\":1,\"year\":120,\"toId\":8111,\"toName\":\"齐王\",\"realm\":\"齐\",\"accessionKind\":\"LawfulAccession\"}]}]}");
        Reload(folder);
        Equal("", LineageLedger.PolitiesOf(811)[0].lastKingName, "trimmed first dynasty has no surviving king");
        Equal(0, CountryHistoryReport.Build(811, 150, 1).reigns.Count, "old dynasty cannot borrow new reigns");
        Equal(1, CountryHistoryReport.Build(811, 150, 2).reigns.Count, "retained dynasty owns its reign");
        LineageLedger.TryGet(811, out KingdomLedger ledger);
        Equal(2, DynastyEpochs.EpochOf(ledger, ledger.records[0]).index, "stable dynasty index");
    }
    private static void PolityQueryIsReadOnly(string folder)
    {
        LineageLedger.RecordCountryFounded(812, "陈国", 10, "");
        LineageLedger.TryGetCountry(812, out CountryRecord country);
        country.dynasties.Clear();
        LineageLedger.PolitiesOf(812);
        Equal(0, country.dynasties.Count, "query may not migrate or create facts");
    }
    private static void DepartureDoesNotCloseWar(string folder)
    {
        var a = DeathKingdom(813, 8131, "甲国", "甲王", 40);
        var b = DeathKingdom(814, 8141, "乙国", "乙王", 40);
        War war = WarFixture(a.Kingdom, b.Kingdom, 9813, "甲乙之战", "甲王");
        LineageLedger.RecordWarStart(a.Kingdom, b.Kingdom, war);
        Date.CurrentYear++;
        LineageLedger.RecordWarOutcome(a.Kingdom, war, LineageLedger.WAR_PEACE);
        Check(!LineageLedger.Wars()[0].ended, "one country's departure is not whole war closure");
    }
    private static void LateWarPreservesSnapshot(string folder)
    {
        var a = DeathKingdom(815, 8151, "甲国", "甲王", 40);
        var b = DeathKingdom(816, 8161, "乙国", "乙王", 40);
        War war = WarFixture(a.Kingdom, b.Kingdom, 9815, "迟战", "甲王");
        LineageLedger.RecordWarStart(a.Kingdom, b.Kingdom, war);
        Date.CurrentYear++;
        Actor heir = Make(8152, "新王", father: 8151);
        World.world.units.Add(heir);
        LineageLedger.RecordAccession(a.Kingdom, 8151, "甲王", heir, false);
        a.Kingdom.king = heir;
        int cities = a.Record.endCities;
        int population = a.Record.endPopulation;
        a.Kingdom.Cities = 20; a.Kingdom.Population = 999;
        Date.CurrentYear++;
        war.data.winner = WarWinner.Attackers;
        war.Ended = true; LineageLedger.RecordWarClosed(war);
        Equal(cities, a.Record.endCities, "late result cannot rewrite old cities");
        Equal(population, a.Record.endPopulation, "late result cannot rewrite old population");
    }
    private static void RetirementHasNoPosthumous(string folder)
    {
        var a = DeathKingdom(817, 8171, "甲国", "甲王", 40);
        Actor heir = Make(8172, "新王", father: 8171);
        World.world.units.Add(heir);
        Date.CurrentYear++;
        LineageLedger.RecordAccession(a.Kingdom, 8171, "甲王", heir, false);
        Equal("", a.Record.posthumous, "living retired king has no posthumous");
    }
    private static void CsvRetirementContract(string folder)
    {
        Date.CurrentYear = 100;
        var a = DeathKingdom(818, 8181, "陈国", "退位者", 40);
        Date.CurrentYear = 130;
        LineageLedger.EndReign(a.Kingdom, a.King, "Abdicated");
        a.Kingdom.king = null;
        Date.CurrentYear = 140;
        Actor heir = Make(8182, "后王", father: 8181);
        LineageLedger.RecordAccession(a.Kingdom, 8181, "退位者", heir, false);
        a.Kingdom.king = heir;
        Date.CurrentYear = 150;
        a.King.Alive = false;
        LineageLedger.FreezeHistoricalDeath(a.King, new DeathFact { cause = ChronicleText.DeathCauseNatural, year = 150, age = 90, city = "旧居" });
        string[] row = LineWith(ExportTables.ReignsCsv(), ",退位者,").Split(',');
        Equal("130", row[7], "CSV retirement end remains 130, not next accession 140/death 150");
        Equal("31", row[8], "CSV includes 100..130");
        Equal("150", row[10], "CSV death is independent");
        Check(row[9] != "在位", "retired record is not reigning");
    }
    private static void CsvIdentityAndNames(string folder)
    {
        var a = DeathKingdom(819, 8191, "陈国", "身份失载", 40);
        a.Record.dynastyIndex = -1;
        string[] row = LineWith(ExportTables.ReignsCsv(), ",身份失载,").Split(',');
        Equal("", row[2], "unknown foreign key cannot be guessed from epoch count");
        LineageLedger.RecordCountryCityTransfer(8199, "边城", 819, "陈国", 820, "齐国", 250, "");
        LineageLedger.RecordCountryRenamed(820, "齐国", "汉国", 260, "");
        string csv = ExportTables.CountryEventsCsv();
        Check(csv.Contains("相关国名"), "country event table includes frozen related name");
        string lost = LineWith(csv, ",失城,");
        Check(lost != null && lost.Contains("齐国") && !lost.Contains("汉国"), "related name uses transfer scene");
    }
    private static void ActualAccessionTrim(string folder)
    {
        Kingdom kingdom = MakeKingdom(830); kingdom.name = "陈国";
        Actor previous = null;
        long firstRetainedId = -1;
        // 401 行时代的设计：比上限多 21 行，好让第一朝被整段裁掉。上限 400→800 后同步放大。
        for (int i = 0; i < 821; i++)
        {
            Date.CurrentYear = 100 + i;
            Actor king = Make(83000 + i, "王" + i, father: previous == null ? -1 : previous.data.id);
            World.world.units.Add(king);
            LineageLedger.CurrentAccessionKind = i == 10 ? AccessionKinds.DynastyFounded : AccessionKinds.LawfulAccession;
            LineageLedger.RecordAccession(kingdom, previous == null ? -1 : previous.data.id, previous == null ? "" : previous.data.name, king, false);
            kingdom.king = king;
            if (i == 10)
            {
                kingdom.name = "齐国";
                LineageLedger.RecordCountryDynastyChanged(830, "陈", "陈国", "齐国", Date.CurrentYear, "");
            }
            if (i == 21) { LineageLedger.TryGet(830, out KingdomLedger interim); firstRetainedId = interim.records[interim.records.Count - 1].reignId; }
            previous = king;
        }
        LineageLedger.CurrentAccessionKind = "";
        LineageLedger.TryGet(830, out KingdomLedger ledger);
        // D161：每国继位记录上限 400→800，裁剪仍只丢最旧的。
        Equal(800, ledger.records.Count, "actual production Trim keeps 800 rows");
        Equal(firstRetainedId, ledger.records[0].reignId, "stable id is not seq after trim");
        Equal(2, ledger.records[0].dynastyIndex, "all retained rows belong to second dynasty");
        Equal(0, CountryHistoryReport.Build(830, 520, 1).reigns.Count, "fully trimmed dynasty stays empty");
        Equal("", LineageLedger.PolitiesOf(830)[0].lastKingName, "trimmed dynasty does not borrow last king");
        LineageLedger.Save(folder); Reload(folder);
        LineageLedger.TryGet(830, out ledger);
        Equal(800, ledger.records.Count, "all 800 persist");
        Equal(firstRetainedId, ledger.records[0].reignId, "stable id persists");
        foreach (ReignRecord row in ledger.records) { Equal(2, row.dynastyIndex, "no cross-dynasty migration"); Equal("齐", row.realm, "realm stays aligned"); }
        long highest = ledger.records[799].reignId;
        Date.CurrentYear = 521;
        Actor next = Make(83999, "后继", father: 83420);
        LineageLedger.RecordAccession(kingdom, 83420, "王420", next, false);
        Check(ledger.records[799].reignId > highest, "counter restores above saved maximum");
    }
    private static void SameYearDynastyIdentity(string folder)
    {
        Date.CurrentYear = 100;
        var a = DeathKingdom(831, 8311, "陈国", "陈王", 40);
        for (int i = 0; i < 2; i++)
        {
            string old = i == 0 ? "陈国" : "齐国";
            string name = i == 0 ? "齐国" : "汉国";
            Actor successor = Make(8312 + i, name + "王");
            LineageLedger.CurrentAccessionKind = AccessionKinds.DynastyFounded;
            LineageLedger.RecordAccession(a.Kingdom, 8311 + i, old + "王", successor, false);
            a.Kingdom.king = successor;
            a.Kingdom.name = name;
            LineageLedger.RecordCountryDynastyChanged(831, RealmName.FromName(old), old, name, 100, "");
            LineageLedger.RecordCountryDynastyChanged(831, RealmName.FromName(old), old, name, 100, "重复");
        }
        LineageLedger.CurrentAccessionKind = "";
        Equal(3, LineageLedger.PolitiesOf(831).Count, "same-year completion is idempotent");
        LineageLedger.Save(folder); Reload(folder);
        LineageLedger.TryGet(831, out KingdomLedger ledger);
        for (int i = 0; i < 3; i++) Equal(i + 1, ledger.records[i].dynastyIndex, "stable same-year identity");
        JObject legacy = ReadJson(folder); legacy["version"] = 12;
        foreach (JToken row in legacy["kingdoms"][0]["records"]) { ((JObject)row).Remove("dynastyIndex"); ((JObject)row).Remove("dynastySource"); }
        foreach (JToken dynasty in legacy["countries"][0]["dynasties"]) ((JObject)dynasty).Remove("founderId");
        File.WriteAllText(LedgerPath(folder), legacy.ToString()); Reload(folder);
        LineageLedger.TryGet(831, out ledger);
        foreach (ReignRecord row in ledger.records) Equal(-1, row.dynastyIndex, "same-year legacy ambiguity must not guess by list order");
        LineageLedger.Save(folder); Reload(folder);
        LineageLedger.TryGet(831, out ledger);
        Equal(-1, ledger.records[2].dynastyIndex, "unknown survives v13 resave");
    }
    private static void BirthEvidencePersistence(string folder)
    {
        Actor child = Make(8321, "子", father: 8322, mother: 8323); LineageLedger.Touch(child);
        LineageLedger.RecordBirthEvidence(8321, 8323, 8322, 2, 3);
        LineageLedger.RecordBirthEvidence(8321, 999, 998, 8, 9);
        child.PartnerId = 999; LineageLedger.Touch(child);
        LineageLedger.BeginWorldChange(); LineageLedger.RecordBirthEvidence(8321, 999, 999, 9, 9);
        LineageLedger.Save(folder); Reload(folder);
        KinNode node = Node(8321);
        // v2 起这里存的是「嫡妻/嫡夫」（首个生育的伴侣），不再是首位伴侣（宪法 4.3.1 / D189）。
        Equal(2, node.birthEvidenceVersion, "version roundtrip (v2 = consort at birth)");
        Equal(8323L, node.fatherPrimaryPartnerAtBirth, "father-side partner frozen");
        Equal(8322L, node.motherPrimaryPartnerAtBirth, "mother-side partner frozen");
        Equal(2, node.fatherBirthOrder, "father-side order frozen"); Equal(3, node.motherBirthOrder, "mother-side order frozen");
        Actor old = Make(8324, "旧人"); old.PartnerId = 8325; LineageLedger.Touch(old);
        Equal(0, Node(8324).birthEvidenceVersion, "live partner cannot backfill birth evidence");
    }
    private static void HistoricalRetirementDeath(string folder)
    {
        Date.CurrentYear = 100;
        var a = DeathKingdom(833, 8331, "陈国", "退休王", 40);
        Date.CurrentYear = 130; LineageLedger.EndReign(a.Kingdom, a.King, "Abdicated");
        a.Kingdom.king = null;
        LineageLedger.RecordCountryEnded(833, "陈国", 140, 8331, "退休王", 0, 0, true, "");
        LineageLedger.Save(folder); Reload(folder);
        LineageLedger.TryGet(833, out KingdomLedger ledger); ReignRecord row = ledger.records[0];
        Date.CurrentYear = 150; a.King.Alive = false; a.King.city = null;
        DeathFact fact = new DeathFact { cause = ChronicleText.DeathCauseUnknown, year = 149, age = 89, city = "旧都" };
        LineageLedger.BeginWorldChange(); Equal(0, LineageLedger.FreezeHistoricalDeath(a.King, fact), "world transition rejects historical death");
        LineageLedger.FinishWorldChange(); Equal(1, LineageLedger.FreezeHistoricalDeath(a.King, fact), "history index restored after reload");
        Equal(130, row.reignEndYear, "death does not prolong retirement"); Equal(31, row.Duration(999), "inclusive frozen tenure");
        Equal(149, row.deathYear, "source fact beats present year"); Equal("旧都", row.deathCity, "source city survives cleared actor city");
        Equal(4, row.endCities, "country's destruction does not overwrite retired snapshot");
        Check(row.posthumousFinalized, "death finalizes posthumous"); Check(row.posthumousReason.Contains("31"), "verdict uses tenure not lifetime");
        Equal(0, LineageLedger.FreezeHistoricalDeath(a.King, fact), "death is idempotent");
        LineageLedger.Save(folder); Reload(folder); LineageLedger.TryGet(833, out ledger);
        Equal(130, ledger.records[0].reignEndYear, "historical end survives reload"); Equal(149, ledger.records[0].deathYear, "historical death survives reload");
    }
    private static void MultiCountryDeparture(string folder)
    {
        var a = DeathKingdom(834, 8341, "甲国", "甲王", 40);
        var b = DeathKingdom(835, 8351, "乙国", "乙王", 40);
        var c = DeathKingdom(836, 8361, "丙国", "丙王", 40);
        War war = WarFixture(a.Kingdom, b.Kingdom, 9834, "三国之役", "甲王"); war.data.list_attackers.Add(836);
        WarRecord record = LineageLedger.RecordWarStart(a.Kingdom, b.Kingdom, war);
        Date.CurrentYear = 260; war.data.dead_attackers = 10; war.data.dead_defenders = 30;
        LineageLedger.RecordWarDeparture(c.Kingdom, war, LineageLedger.WAR_PEACE);
        Check(!record.ended, "one ally leaving does not close war");
        LineageLedger.Save(folder); Reload(folder);
        Date.CurrentYear = 270; war.data.winner = WarWinner.Defenders;
        war.Ended = true; LineageLedger.RecordWarClosed(war); war.Ended = true; LineageLedger.RecordWarClosed(war);
        record = LineageLedger.Wars()[0];
        WarParticipantRecord departed = record.participants.Find(p => p.kingdomId == 836);
        Equal(LineageLedger.WAR_PEACE, departed.outcome, "early peace survives final side defeat"); Equal(260, departed.endYear, "early exit year remains frozen");
        LineageLedger.TryGet(834, out KingdomLedger al); LineageLedger.TryGet(835, out KingdomLedger bl); LineageLedger.TryGet(836, out KingdomLedger cl);
        Equal(1, al.records[0].warLost, "removed live kingdom still receives loss by ledger identity");
        Equal(1, bl.records[0].warWon, "winning country credited"); Equal(1, cl.records[0].warPeace, "departed country counted once");
        Equal(0, cl.records[0].deadOurs, "side casualties are not national losses");
        Equal(10, departed.deadOurs, "departure freezes side casualty snapshot");
    }
    private static void DeathClassificationContract(string folder)
    {
        string Classify(string kind, bool attacker, bool actor, bool civil, bool victimKnown, bool killerKnown, bool same, bool war, bool plague)
            => DeathClassification.Classify(kind, attacker, actor, civil, victimKnown, killerKnown, same, war, plague);
        Equal(ChronicleText.DeathCauseNatural, Classify("Age", true, true, true, true, true, true, false, false), "age ignores stale attacker");
        Equal(ChronicleText.DeathCausePlague, Classify("Plague", true, true, true, true, true, true, false, false), "plague ignores stale attacker");
        Equal(ChronicleText.DeathCausePlague, Classify("AshFever", true, true, true, true, true, true, false, false), "ash fever is plague");
        Equal(ChronicleText.DeathCauseIllness, Classify("Tumor", true, true, true, true, true, true, false, false), "tumor is illness");
        Equal(ChronicleText.DeathCauseViolent, Classify("Starvation", true, true, true, true, true, true, false, false), "starvation is violent death");
        Equal(ChronicleText.DeathCauseViolent, Classify("Poison", true, true, true, true, true, true, false, false), "poison is violent death");
        Equal(ChronicleText.DeathCauseViolent, Classify("Drowning", true, true, true, true, true, true, false, false), "drowning is violent death");
        Equal(ChronicleText.DeathCauseViolent, Classify("Fire", true, true, true, true, true, true, false, false), "fire is violent death");
        Equal(ChronicleText.DeathCauseBeast, Classify("Eaten", true, true, true, true, true, true, false, false), "eaten is beast");
        Equal(ChronicleText.DeathCauseUnknown, Classify("None", true, true, true, true, true, true, false, false), "none carries no cause");
        Equal(ChronicleText.DeathCauseUnknown, Classify("Other", false, false, false, true, false, false, false, true), "plague trait alone is not fatal cause");
        Equal(ChronicleText.DeathCauseUnknown, Classify("Other", true, false, false, true, false, false, false, false), "building is not beast");
        Equal(ChronicleText.DeathCauseBeast, Classify("Other", true, true, false, true, false, false, false, false), "noncivil actor is beast");
        Equal(ChronicleText.DeathCauseUnknown, Classify("Other", true, true, true, false, false, true, false, false), "two missing kingdoms do not prove same polity");
        Equal(ChronicleText.DeathCauseSlain, Classify("Other", true, true, true, true, true, true, false, false), "known same kingdom proves regicide");
        Equal(ChronicleText.DeathCauseBattle, Classify("Other", true, true, true, true, true, false, true, false), "vanilla hostility input including total war controls battle");
    }

    private static void UnknownAndEmptyDynasty(string folder)
    {
        var a = DeathKingdom(840, 8401, "陈国", "甲", 40);
        LineageLedger.TryGet(840, out KingdomLedger ledger);
        ReignRecord unknown = new ReignRecord { seq = 2, toId = 8402, toName = "房秩待考", year = 260, dynastyIndex = -1 };
        ReignRecord last = new ReignRecord { seq = 3, toId = 8403, toName = "乙", year = 270, dynastyIndex = 1 };
        ledger.records.Add(unknown); ledger.records.Add(last);
        Check(DynastyEpochs.EpochOf(ledger, unknown) == null, "unknown row inside a range still has no dynasty");
        Equal(2, DynastyEpochs.Build(ledger)[0].Rulers, "ruler count filters unknown row");
        CountryHistoryReport report = CountryHistoryReport.Build(840, 280, 1);
        Equal(2, report.reigns.Count, "country report never absorbs unknown row");
        string output = ChronicleExport.BuildPlainText(ledger);
        Check(!output.Contains("名讳：房秩待考"), "chronicle dynasty does not absorb unknown middle row");
        ledger.records.Clear();
        Equal(1, DynastyEpochs.Build(ledger).Count, "empty ledger keeps full dynasty entity");
        Equal(0, DynastyEpochs.Build(ledger)[0].Rulers, "empty dynasty reports zero retained rulers");
    }
    private static void CancelledAndUnknownDeath(string folder)
    {
        var a = DeathKingdom(841, 8411, "陈国", "甲", 40);
        ChronicleDeath.Begin(a.Kingdom, a.King, DeathFact.Of(ChronicleText.DeathCauseNatural));
        Check(!ChronicleDeath.Active, "alive cancelled death cannot open committed death scope");
        Equal(-1L, a.Record.deathActorId, "cancelled death writes no death identity");
        ChronicleDeath.End();
        LineageLedger.EndReign(a.Kingdom, a.King, "Abdicated");
        a.King.Alive = false;
        LineageLedger.FreezeHistoricalDeath(a.King, new DeathFact { cause = ChronicleText.DeathCauseUnknown });
        Equal(-1, a.Record.deathYear, "historical missing year stays unknown");
        Equal(-1, a.Record.deathAge, "historical missing age stays unknown");
        Check(!a.Record.deathNarrative.Contains("享年"), "missing age is not fabricated");
    }
    private static void FinalYearKeepsActualYear(string folder)
    {
        Date.CurrentYear = 376;
        var a = DeathKingdom(842, 8421, "陈国", "甲", 40);
        a.Record.era = "承光";
        Date.CurrentYear = 418;
        LineageLedger.EndReign(a.Kingdom, a.King, "Abdicated");
        a.Record.events.Add(new ReignEvent(418, ReignEvent.BUILD, "末年建宫。"));
        Equal(43, a.Record.Duration(999), "376..418 inclusive is 43 years");
        LineageLedger.TryGet(842, out KingdomLedger ledger);
        string plain = ChronicleExport.BuildPlainText(ledger);
        string eventLine = LineWith(plain, "末年建宫。");
        Check(eventLine != null && eventLine.Contains("四百一十八年") && !eventLine.Contains("四百一十七年"), "event remains actual final year 418: " + eventLine);
    }
    private static void WarEarlyReturnGuard(string folder)
    {
        var a = DeathKingdom(843, 8431, "甲国", "甲", 40);
        var b = DeathKingdom(844, 8441, "乙国", "乙", 40);
        War war = WarFixture(a.Kingdom, b.Kingdom, 9843, "未结役", "甲");
        WarRecord record = LineageLedger.RecordWarStart(a.Kingdom, b.Kingdom, war);
        LineageLedger.RecordWarClosed(war);
        Check(!record.ended, "without native hasEnded evidence, early-return postfix cannot close war");
        Equal(0, a.Record.warPeace, "early return cannot credit a result");
    }

    private static void WarDynastySelection(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(845); kingdom.name = "陈国";
        World.world.kingdoms.Add(kingdom);
        Actor founder = Make(8451, "太祖"); World.world.units.Add(founder);
        LineageLedger.RecordAccession(kingdom, -1, "", founder, false); kingdom.king = founder;
        LineageLedger.RecordCountryFounded(845, "陈国", 100, "");
        War oldWar = WarFixture(kingdom, MakeKingdom(846), 9845, "前朝始战", "太祖");
        LineageLedger.RecordWarStart(kingdom, oldWar.getMainDefender(), oldWar);
        Date.CurrentYear = 130;
        Actor usurper = Make(8452, "新朝太祖"); World.world.units.Add(usurper);
        LineageLedger.CurrentAccessionKind = AccessionKinds.DynastyFounded;
        LineageLedger.RecordAccession(kingdom, 8451, "太祖", usurper, false); kingdom.king = usurper;
        kingdom.name = "齐国"; LineageLedger.RecordCountryDynastyChanged(845, "陈", "陈国", "齐国", 130, "");
        Actor newHeir = Make(8453, "新朝二世", father: 8452); World.world.units.Add(newHeir);
        LineageLedger.CurrentAccessionKind = AccessionKinds.LawfulAccession;
        Date.CurrentYear = 150; LineageLedger.RecordAccession(kingdom, 8452, "新朝太祖", newHeir, false); kingdom.king = newHeir;
        LineageLedger.CurrentAccessionKind = "";
        War newWar = WarFixture(kingdom, MakeKingdom(847), 9847, "本朝新战", "新朝二世");
        WarRecord newRecord = LineageLedger.RecordWarStart(kingdom, newWar.getMainDefender(), newWar);
        LineageLedger.TryGet(845, out KingdomLedger ledger);
        Equal(2, LineageLedger.PolitiesOf(845).Count, "fixture has exactly two dynasties");
        Equal(2, ledger.records[2].dynastyIndex, "lawful heir stays in polity 2");
        Equal(ledger.records[2].reignId, newRecord.participants.Find(p => p.kingdomId == 845).reignId, "new war anchors to lawful heir");
        WarParticipantRecord oldParticipant = LineageLedger.GetWarsForKingdom(845).Find(w => w.id == 9845).participants.Find(x => x.kingdomId == 845);
        Check(oldParticipant != null && oldParticipant.reignId == ledger.records[0].reignId, "old war participant anchored to first reign");
        Check(CountryHistoryReport.Build(845, 160, 1).warRecords.Exists(w => w.id == 9845), "old war remains with polity 1");
        Check(!CountryHistoryReport.Build(845, 160, 2).warRecords.Exists(w => w.id == 9845), "old war does not appear in polity 2");
        Check(CountryHistoryReport.Build(845, 160, 2).warRecords.Exists(w => w.id == 9847), "new war belongs to polity 2");
        LineageLedger.RecordWarParticipation(kingdom, oldWar); // participant already anchored, not reassigned
        oldWar.Ended = true; oldWar.data.winner = WarWinner.Attackers;
        Date.CurrentYear = 170; LineageLedger.RecordWarClosed(oldWar);
        Check(CountryHistoryReport.Build(845, 160, 1).warRecords.Exists(w => w.id == 9845), "late result does not move old war to current polity");

        // Existing participant without an accession identity stays unknown; no time-window fallback.
        WarRecord unknown = LineageLedger.RecordWarStart(kingdom, MakeKingdom(848),
            WarFixture(kingdom, MakeKingdom(848), 9848, "身份失载", "新朝二世"));
        unknown.startYear = 101;
        unknown.participants.Find(p => p.kingdomId == 845).reignId = -1;
        Check(!CountryHistoryReport.Build(845, 180, 1).warRecords.Exists(w => w.id == 9848), "unknown participant does not inherit old polity from startYear");
        Check(!CountryHistoryReport.Build(845, 180, 2).warRecords.Exists(w => w.id == 9848), "unknown participant does not inherit current polity");
        unknown.participants.Clear();
        Check(CountryHistoryReport.Build(845, 180, 1).warRecords.Exists(w => w.id == 9848), "legacy no-participant war retains historical time fallback");
        unknown.participants.Add(new WarParticipantRecord { kingdomId = 845, reignId = ledger.records[1].reignId, joinedYear = 150 });
        Check(CountryHistoryReport.Build(845, 180, 2).warRecords.Exists(w => w.id == 9848), "new polity joining old war uses its participant reign");
        Check(!CountryHistoryReport.Build(845, 180, 1).warRecords.Exists(w => w.id == 9848), "old start year cannot steal current participant's war");
    }

}
#endif
