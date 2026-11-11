#if LEDGER_SIM // build-only: keep the game build free of test code.
using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Newtonsoft.Json.Linq;

namespace LedgerSim;

/// <summary>
/// 审计器自身的回归：先把「合法账本」钉死，再逐条注入一个可证伪的毛病，
/// 断言对应的检查码出现。这样以后改判据有东西拦着，也不会靠真实存档才能测。
///
/// 不测 <c>REALM_LEDGER_MISMATCH</c> 的正面命中：它按设计要读静态账本流水，
/// 跨表对账由 <c>--audit-save</c> 集成时验证（纯用例里硬灌静态账本会把用例变成隐式全局状态）。
/// </summary>
internal static partial class Program
{
    private static IEnumerable<(string Name, Action<string> Run)> AuditSaveCases()
    {
        yield return ("audit: clean v12 ledger passes", AuditClean);
        yield return ("audit: old version fails fast", AuditOldVersion);
        yield return ("audit: missing table is reported", AuditMissingTable);
        yield return ("audit: open dynasty before the last one", AuditOpenDynasty);
        yield return ("audit: dynasty boundary gap", AuditBoundaryGap);
        yield return ("audit: realm must derive from first name", AuditRealmMismatch);
        yield return ("audit: last dynasty cannot be fallen", AuditLastFallen);
        yield return ("audit: war end/start contradictions", AuditWarContradictions);
        yield return ("audit: event after country ended", AuditEventAfterEnd);
        yield return ("audit: country event year order", AuditEventYearOrder);
        yield return ("audit: ledger record without successor", AuditLedgerToId);
        yield return ("audit: duplicate country archive", AuditDuplicateCountry);
        yield return ("audit: raw schema reads version and missing keys", AuditRawSchema);
    }

    /// <summary>合法基线：两朝、朝界同年、国号可由国名剥出、改朝事件恰好一条、逐战起止成对。</summary>
    private static LedgerAuditInput CleanAuditInput()
    {
        LedgerAuditInput input = new LedgerAuditInput { version = LineageLedger.FILE_VERSION };

        CountryRecord country = new CountryRecord { kingdomId = 500L, firstSeenYear = 100 };
        country.nameHistory.Add("天池国");
        country.nameHistory.Add("玄晶国");
        country.dynasties.Add(AuditDynasty(1, "天池", "天池国", 100, 150, CountryEndKind.DynastyFall));
        country.dynasties.Add(AuditDynasty(2, "玄晶", "玄晶国", 150, -1, string.Empty));
        input.countries.Add(country);

        input.countryEvents.Add(AuditEvent(1, 100, CountryEventKind.Founded, 500L));
        CountryEvent changed = AuditEvent(2, 150, CountryEventKind.DynastyChanged, 500L);
        changed.oldName = "天池国";
        changed.newName = "玄晶国";
        input.countryEvents.Add(changed);

        KingdomLedger ledger = new KingdomLedger { kingdomId = 500L, name = "天池国" };
        ledger.records.Add(AuditRecord(1, 100, 7001L, "天池", "LawfulAccession"));
        ledger.records.Add(AuditRecord(2, 150, 7002L, "玄晶", "DynastyFounded"));
        input.kingdoms.Add(ledger);

        WarRecord war = new WarRecord
        {
            id = 9001L,
            name = "天池玄晶之战",
            startYear = 120,
            endYear = 130,
            ended = true,
            startUnknown = false,
            attackerKingdomId = 500L,
            defenderKingdomId = 501L,
            attackerName = "天池国",
            defenderName = "玄晶国",
            winner = 1
        };
        input.wars.Add(war);
        return input;
    }

    private static DynastyRecord AuditDynasty(int pIndex, string pRealm, string pName, int pFoundedYear,
        int pEndedYear, string pEndKind)
    {
        return new DynastyRecord
        {
            index = pIndex,
            realm = pRealm,
            firstName = pName,
            lastName = pName,
            foundedYear = pFoundedYear,
            endedYear = pEndedYear,
            endKind = pEndKind
        };
    }

    private static CountryEvent AuditEvent(int pId, int pYear, string pKind, long pKingdomId)
    {
        return new CountryEvent { id = pId, year = pYear, kind = pKind, kingdomId = pKingdomId };
    }

    private static ReignRecord AuditRecord(int pSeq, int pYear, long pToId, string pRealm, string pAccessionKind)
    {
        return new ReignRecord
        {
            seq = pSeq,
            year = pYear,
            toId = pToId,
            toName = "王" + pToId,
            realm = pRealm,
            accessionKind = pAccessionKind
        };
    }

    private static void AuditClean(string folder)
    {
        List<AuditFinding> findings = LedgerAudit.Run(CleanAuditInput());
        Equal(0, AuditCount(findings, AuditSeverity.Error),
            "clean ledger must have no errors: " + AuditJoin(findings));
        Equal(0, AuditCount(findings, AuditSeverity.Warn),
            "clean ledger must have no warnings: " + AuditJoin(findings));
    }

    private static void AuditOldVersion(string folder)
    {
        LedgerAuditInput input = new LedgerAuditInput { version = 11 };
        List<AuditFinding> findings = LedgerAudit.Run(input);
        Check(AuditHas(findings, "SCHEMA_VERSION"), "old version must fail fast: " + AuditJoin(findings));
        // 版本不对不再往下判，避免旧档字段语义不同造成假警报。
        Equal(1, AuditCount(findings, AuditSeverity.Error), "only the version error should fire");
    }

    private static void AuditMissingTable(string folder)
    {
        LedgerAuditInput input = CleanAuditInput();
        input.missingKeys.Add("wars");
        List<AuditFinding> findings = LedgerAudit.Run(input);
        Check(AuditHas(findings, "SCHEMA_MISSING_TABLE"), "missing table must be reported");
    }

    private static void AuditOpenDynasty(string folder)
    {
        LedgerAuditInput input = CleanAuditInput();
        input.countries[0].dynasties[0].endedYear = -1;
        input.countries[0].dynasties[0].endKind = string.Empty;
        Check(AuditHas(LedgerAudit.Run(input), "DYNASTY_OPEN_BEFORE_LAST"),
            "an unclosed dynasty before the last one must be reported");
    }

    private static void AuditBoundaryGap(string folder)
    {
        LedgerAuditInput input = CleanAuditInput();
        input.countries[0].dynasties[1].foundedYear = 155;
        Check(AuditHas(LedgerAudit.Run(input), "DYNASTY_BOUNDARY_GAP"),
            "dynasty boundary must be the same year");
    }

    private static void AuditRealmMismatch(string folder)
    {
        LedgerAuditInput input = CleanAuditInput();
        input.countries[0].dynasties[1].realm = "周";
        Check(AuditHas(LedgerAudit.Run(input), "DYNASTY_REALM_MISMATCH"),
            "realm must equal RealmName.Derive(firstName)");
    }

    private static void AuditLastFallen(string folder)
    {
        LedgerAuditInput input = CleanAuditInput();
        input.countries[0].dynasties[1].endKind = CountryEndKind.DynastyFall;
        input.countries[0].dynasties[1].endedYear = 180;
        Check(AuditHas(LedgerAudit.Run(input), "DYNASTY_LAST_FALLEN"),
            "the last dynasty cannot be marked as fallen");
    }

    private static void AuditWarContradictions(string folder)
    {
        LedgerAuditInput input = CleanAuditInput();
        WarRecord war = input.wars[0];
        war.startYear = 120;
        war.endYear = 110;
        war.ended = true;
        war.startUnknown = true;
        List<AuditFinding> findings = LedgerAudit.Run(input);
        Check(AuditHas(findings, "WAR_NEGATIVE_SPAN"), "end before start must be reported");
        Check(AuditHas(findings, "WAR_START_SENTINEL"),
            "startUnknown must disagree with a known start year");
    }

    private static void AuditEventAfterEnd(string folder)
    {
        LedgerAuditInput input = CleanAuditInput();
        input.countries.Clear();
        input.countries.Add(AuditEndedCountry());
        input.countryEvents.Clear();
        input.countryEvents.Add(AuditEvent(1, 100, CountryEventKind.Founded, 500L));
        input.countryEvents.Add(AuditEvent(2, 200, CountryEventKind.Ended, 500L));
        input.countryEvents.Add(AuditEvent(3, 201, CountryEventKind.Note, 500L));
        input.kingdoms.Clear();
        Check(AuditHas(LedgerAudit.Run(input), "EVENT_AFTER_END"),
            "a country must not get events after its Ended event");
    }

    private static void AuditEventYearOrder(string folder)
    {
        LedgerAuditInput input = CleanAuditInput();
        input.countryEvents.Clear();
        input.countryEvents.Add(AuditEvent(1, 150, CountryEventKind.Founded, 500L));
        input.countryEvents.Add(AuditEvent(2, 120, CountryEventKind.Note, 500L));
        input.countries[0].dynasties.RemoveAt(1);
        input.kingdoms.Clear();
        Check(AuditHas(LedgerAudit.Run(input), "EVENT_YEAR_ORDER"),
            "event years must not go backwards inside one country");
    }

    private static void AuditLedgerToId(string folder)
    {
        LedgerAuditInput input = CleanAuditInput();
        input.kingdoms[0].records[0].toId = 0L;
        Check(AuditHas(LedgerAudit.Run(input), "LEDGER_TOID"),
            "an accession record must name its successor");
    }

    private static void AuditDuplicateCountry(string folder)
    {
        LedgerAuditInput input = CleanAuditInput();
        input.countries.Add(input.countries[0]);
        Check(AuditHas(LedgerAudit.Run(input), "COUNTRY_DUPLICATE"),
            "duplicate country archives must be reported");
    }

    private static void AuditRawSchema(string folder)
    {
        JObject full = new JObject
        {
            ["version"] = LineageLedger.FILE_VERSION,
            ["nodes"] = new JObject(),
            ["contexts"] = new JObject(),
            ["kingdoms"] = new JObject(),
            ["clanEvents"] = new JObject(),
            ["countries"] = new JArray(),
            ["countryEvents"] = new JArray(),
            ["wars"] = new JArray()
        };
        LedgerAuditInput input = LedgerAudit.ReadSchema(full);
        Equal(LineageLedger.FILE_VERSION, input.version, "raw schema must read the version");
        Equal(0, input.missingKeys.Count, "all eight tables are present");

        full.Remove("countries");
        input = LedgerAudit.ReadSchema(full);
        Equal(1, input.missingKeys.Count, "a removed table must be reported");
        Equal("countries", input.missingKeys[0], "missing key name");
    }

    private static CountryRecord AuditEndedCountry()
    {
        CountryRecord country = new CountryRecord { kingdomId = 500L, firstSeenYear = 100 };
        country.nameHistory.Add("天池国");
        country.dynasties.Add(AuditDynasty(1, "天池", "天池国", 100, 200, CountryEndKind.Removed));
        return country;
    }

    private static int AuditCount(List<AuditFinding> pFindings, AuditSeverity pSeverity)
    {
        int count = 0;
        for (int i = 0; i < pFindings.Count; i++)
            if (pFindings[i].severity == pSeverity) count++;
        return count;
    }

    private static bool AuditHas(List<AuditFinding> pFindings, string pCode)
    {
        for (int i = 0; i < pFindings.Count; i++)
            if (pFindings[i].code == pCode) return true;
        return false;
    }

    private static string AuditJoin(List<AuditFinding> pFindings)
    {
        if (pFindings.Count == 0) return string.Empty;
        List<string> parts = new List<string>(pFindings.Count);
        for (int i = 0; i < pFindings.Count; i++) parts.Add(pFindings[i].Render());
        return string.Join(" | ", parts);
    }
}
#endif
