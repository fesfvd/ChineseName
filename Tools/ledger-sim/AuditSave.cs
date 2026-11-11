#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chinese_Name;
using Chinese_Name.debug;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LedgerSim;

internal enum AuditSeverity
{
    Error,
    Warn
}

internal sealed class AuditFinding
{
    public AuditSeverity severity;
    public string code = string.Empty;
    public long kingdomId = -1L;
    public string message = string.Empty;

    public string Render()
    {
        string who = kingdomId > 0L ? "[国家 " + kingdomId + "] " : string.Empty;
        return "[" + (severity == AuditSeverity.Error ? "错误" : "警告") + "][" + code + "] "
               + who + message;
    }
}

/// <summary>
/// 审计输入：既装原始 JSON 的结构事实（版本/缺键/重复键），也装 <see cref="LineageLedger"/>
/// 读进来的强类型表。纯函数 <see cref="LedgerAudit.Run"/> 只认这个结构，用例不必落盘。
/// </summary>
internal sealed class LedgerAuditInput
{
    public int version = -1;
    public List<string> missingKeys = new List<string>();
    public List<string> malformedCountries = new List<string>();
    public List<long> duplicateCountryIds = new List<long>();
    public List<long> duplicateWarIds = new List<long>();

    public List<CountryRecord> countries = new List<CountryRecord>();
    public List<CountryEvent> countryEvents = new List<CountryEvent>();
    public List<WarRecord> wars = new List<WarRecord>();
    public List<KingdomLedger> kingdoms = new List<KingdomLedger>();
}

/// <summary>
/// 新档账本审计（只认 LineageLedger.FILE_VERSION，不兼容旧档）。
///
/// 为什么硬切 v12：旧档兼容由模组自己的一次性迁移负责，审计器若也替旧档兜底，
/// 两边迟早各写一套「什么算合法」。用户口径只验新档（2026-11-08），旧档直接报版本错。
///
/// 检查的是**账本内部可证伪的事实**：朝表衔接、国号与国名自洽、国家事件与朝界对齐、
/// 逐战起止成对、引用不悬空。不读地图/存档内存，所以「活国是否仍在世界」这类问题
/// 留给 audit-world.py 与实机清单，两边不重复。
/// </summary>
internal static class LedgerAudit
{
    /// <summary>v12 落盘固定写出的八张表；缺一张说明文件来自旧版模组或被手工裁剪。</summary>
    public static readonly string[] RequiredKeys =
    {
        "version", "nodes", "contexts", "kingdoms", "clanEvents", "countries", "countryEvents", "wars"
    };

    private static readonly HashSet<string> KnownEventKinds = new HashSet<string>
    {
        CountryEventKind.Founded,
        CountryEventKind.Renamed,
        CountryEventKind.DynastyChanged,
        CountryEventKind.SplitFrom,
        CountryEventKind.SplitOff,
        CountryEventKind.CityLost,
        CountryEventKind.CityTaken,
        CountryEventKind.Ended,
        CountryEventKind.Note
    };

    /// <summary>从原始 JSON 取结构事实；不做规则判断（交给 <see cref="Run"/>）。</summary>
    public static LedgerAuditInput ReadSchema(JObject pRoot)
    {
        LedgerAuditInput input = new LedgerAuditInput();
        if (pRoot == null) return input;

        JToken version = pRoot["version"];
        input.version = version != null && version.Type == JTokenType.Integer ? version.Value<int>() : -1;

        for (int i = 0; i < RequiredKeys.Length; i++)
        {
            if (pRoot[RequiredKeys[i]] == null) input.missingKeys.Add(RequiredKeys[i]);
        }

        JArray countries = pRoot["countries"] as JArray;
        if (countries != null)
        {
            HashSet<long> seen = new HashSet<long>();
            for (int i = 0; i < countries.Count; i++)
            {
                JObject item = countries[i] as JObject;
                if (item == null) continue;
                JToken idToken = item["kingdomId"];
                long id = idToken != null && idToken.Type == JTokenType.Integer ? idToken.Value<long>() : -1L;
                if (id <= 0L)
                {
                    input.malformedCountries.Add("第 " + (i + 1) + " 条国家档案缺 kingdomId");
                    continue;
                }
                if (!seen.Add(id)) input.duplicateCountryIds.Add(id);
                if (item["dynasties"] == null)
                    input.malformedCountries.Add("国家 " + id + " 缺 dynasties 朝表");
            }
        }

        JArray wars = pRoot["wars"] as JArray;
        if (wars != null)
        {
            HashSet<long> seen = new HashSet<long>();
            for (int i = 0; i < wars.Count; i++)
            {
                JObject item = wars[i] as JObject;
                if (item == null) continue;
                JToken idToken = item["id"];
                long id = idToken != null && idToken.Type == JTokenType.Integer ? idToken.Value<long>() : -1L;
                if (id > 0L && !seen.Add(id)) input.duplicateWarIds.Add(id);
            }
        }

        return input;
    }

    /// <summary>只读审计；返回按严重度排序的 finding 列表。无副作用，用例直接调用。</summary>
    public static List<AuditFinding> Run(LedgerAuditInput pInput)
    {
        List<AuditFinding> findings = new List<AuditFinding>();
        if (pInput == null) return findings;

        CheckSchema(pInput, findings);
        // 版本不对时不再往下判：旧档的字段语义不同，硬套 v12 规则只会制造假警报。
        if (pInput.version != LineageLedger.FILE_VERSION) return findings;

        Dictionary<long, CountryRecord> countries = IndexCountries(pInput, findings);
        CheckCountries(countries, findings);
        CheckCountryEvents(pInput, countries, findings);
        CheckKingdoms(pInput, countries, findings);
        CheckWars(pInput, findings);

        findings.Sort(Compare);
        return findings;
    }

    private static void CheckSchema(LedgerAuditInput pInput, List<AuditFinding> pFindings)
    {
        if (pInput.version != LineageLedger.FILE_VERSION)
        {
            Add(pFindings, AuditSeverity.Error, "SCHEMA_VERSION",
                "账本版本 " + (pInput.version < 0 ? "缺失/非整数" : pInput.version.ToString())
                + "，审计器只认 v" + LineageLedger.FILE_VERSION + "（旧档请先用模组迁移）");
        }
        for (int i = 0; i < pInput.missingKeys.Count; i++)
        {
            Add(pFindings, AuditSeverity.Error, "SCHEMA_MISSING_TABLE",
                "缺落盘表：" + pInput.missingKeys[i]);
        }
        for (int i = 0; i < pInput.malformedCountries.Count; i++)
        {
            Add(pFindings, AuditSeverity.Error, "SCHEMA_COUNTRY", pInput.malformedCountries[i]);
        }
        for (int i = 0; i < pInput.duplicateCountryIds.Count; i++)
        {
            Add(pFindings, AuditSeverity.Error, "SCHEMA_DUPLICATE_COUNTRY",
                "国家档案重复，读档只会保留最后一条：" + pInput.duplicateCountryIds[i],
                pInput.duplicateCountryIds[i]);
        }
        for (int i = 0; i < pInput.duplicateWarIds.Count; i++)
        {
            Add(pFindings, AuditSeverity.Error, "SCHEMA_DUPLICATE_WAR",
                "逐战事实重复：" + pInput.duplicateWarIds[i]);
        }
    }

    private static Dictionary<long, CountryRecord> IndexCountries(LedgerAuditInput pInput,
        List<AuditFinding> pFindings)
    {
        Dictionary<long, CountryRecord> map = new Dictionary<long, CountryRecord>();
        for (int i = 0; i < pInput.countries.Count; i++)
        {
            CountryRecord country = pInput.countries[i];
            if (country == null) continue;
            if (country.kingdomId <= 0L)
            {
                Add(pFindings, AuditSeverity.Error, "COUNTRY_ID", "国家档案 kingdomId 非法：" + country.kingdomId);
                continue;
            }
            if (map.ContainsKey(country.kingdomId))
            {
                Add(pFindings, AuditSeverity.Error, "COUNTRY_DUPLICATE",
                    "国家档案重复：" + country.kingdomId, country.kingdomId);
                continue;
            }
            map[country.kingdomId] = country;
        }
        return map;
    }

    private static void CheckCountries(Dictionary<long, CountryRecord> pCountries,
        List<AuditFinding> pFindings)
    {
        foreach (KeyValuePair<long, CountryRecord> pair in pCountries)
        {
            CountryRecord country = pair.Value;
            long id = pair.Key;
            List<DynastyRecord> dynasties = country.dynasties;
            if (dynasties == null || dynasties.Count == 0)
            {
                Add(pFindings, AuditSeverity.Error, "DYNASTY_EMPTY",
                    "国家档案没有朝表（v12 契约：末项恒为本朝）", id);
                continue;
            }

            bool hasInferred = false;
            for (int i = 0; i < dynasties.Count; i++)
            {
                DynastyRecord dynasty = dynasties[i];
                if (dynasty == null)
                {
                    Add(pFindings, AuditSeverity.Error, "DYNASTY_NULL", "朝表第 " + (i + 1) + " 条为空", id);
                    continue;
                }
                hasInferred |= dynasty.inferred;
                bool last = i == dynasties.Count - 1;

                if (dynasty.index != i + 1)
                {
                    Add(pFindings, AuditSeverity.Error, "DYNASTY_INDEX",
                        "朝次与列表序不符：第 " + (i + 1) + " 条 index=" + dynasty.index, id);
                }
                if (string.IsNullOrEmpty(dynasty.firstName) && string.IsNullOrEmpty(dynasty.lastName))
                {
                    Add(pFindings, AuditSeverity.Warn, "DYNASTY_NAME_EMPTY",
                        "第 " + dynasty.index + " 朝没有国名", id);
                }
                if (!dynasty.inferred && !string.IsNullOrEmpty(dynasty.realm)
                    && !string.IsNullOrEmpty(dynasty.firstName))
                {
                    string derived = RealmName.Derive(dynasty.firstName);
                    if (!string.Equals(derived, dynasty.realm, StringComparison.Ordinal))
                    {
                        Add(pFindings, AuditSeverity.Error, "DYNASTY_REALM_MISMATCH",
                            "第 " + dynasty.index + " 朝国号「" + dynasty.realm + "」与国名「"
                            + dynasty.firstName + "」剥出的「" + derived + "」不一致（宪法 11.13.2）", id);
                    }
                }
                if (dynasty.foundedYear < -1 || dynasty.endedYear < -1)
                {
                    Add(pFindings, AuditSeverity.Error, "DYNASTY_YEAR_SENTINEL",
                        "第 " + dynasty.index + " 朝年份哨兵非法：founded=" + dynasty.foundedYear
                        + " ended=" + dynasty.endedYear, id);
                }

                if (last)
                {
                    if (dynasty.endKind == CountryEndKind.DynastyFall)
                    {
                        Add(pFindings, AuditSeverity.Error, "DYNASTY_LAST_FALLEN",
                            "末朝标成改朝（DynastyFall）却仍是本朝：改朝必须续开新朝（11.12.1）", id);
                    }
                    if (!string.IsNullOrEmpty(dynasty.endKind) && dynasty.endedYear <= 0)
                    {
                        Add(pFindings, AuditSeverity.Error, "DYNASTY_LAST_END_YEAR",
                            "末朝有终局类别「" + dynasty.endKind + "」但终年缺失", id);
                    }
                    if (dynasty.endedYear > 0 && string.IsNullOrEmpty(dynasty.endKind))
                    {
                        Add(pFindings, AuditSeverity.Error, "DYNASTY_LAST_END_KIND",
                            "末朝有终年 " + dynasty.endedYear + " 却没有终局类别", id);
                    }
                }
                else
                {
                    if (dynasty.endedYear <= 0)
                    {
                        Add(pFindings, AuditSeverity.Error, "DYNASTY_OPEN_BEFORE_LAST",
                            "第 " + dynasty.index + " 朝不是末朝却未封朝（结尾年缺失）", id);
                    }
                    else if (dynasty.endKind != CountryEndKind.DynastyFall)
                    {
                        Add(pFindings, AuditSeverity.Error, "DYNASTY_END_KIND",
                            "第 " + dynasty.index + " 朝终局类别应为 DynastyFall，实际「"
                            + (dynasty.endKind ?? string.Empty) + "」", id);
                    }
                }

                if (dynasty.foundedYear > 0 && dynasty.endedYear > 0
                    && dynasty.endedYear < dynasty.foundedYear)
                {
                    Add(pFindings, AuditSeverity.Error, "DYNASTY_NEGATIVE_REIGN",
                        "第 " + dynasty.index + " 朝终年早于元年：" + dynasty.foundedYear + "→"
                        + dynasty.endedYear, id);
                }

                if (!last && dynasties[i + 1] != null)
                {
                    int nextFounded = dynasties[i + 1].foundedYear;
                    if (dynasty.endedYear > 0 && nextFounded > 0 && nextFounded != dynasty.endedYear)
                    {
                        Add(pFindings, AuditSeverity.Error, "DYNASTY_BOUNDARY_GAP",
                            "第 " + dynasty.index + " 朝终于 " + dynasty.endedYear
                            + "，下一朝却起于 " + nextFounded + "（改朝必须同年断代）", id);
                    }
                }
            }

            CheckCountryEnding(country, id, pFindings);
            CheckRealmWithLedger(country, id, pFindings, hasInferred);
        }
    }

    private static void CheckCountryEnding(CountryRecord pCountry, long pId,
        List<AuditFinding> pFindings)
    {
        DynastyRecord last = pCountry.Current();
        if (last == null) return;

        bool ended = last.endedYear > 0 && !string.IsNullOrEmpty(last.endKind)
                     && last.endKind != CountryEndKind.DynastyFall;
        if (ended && last.endKind != CountryEndKind.Removed)
        {
            Add(pFindings, AuditSeverity.Error, "COUNTRY_END_KIND",
                "国家已终（" + last.endKind + "），v12 只允许 Removed", pId);
        }
    }

    private static void CheckRealmWithLedger(CountryRecord pCountry, long pId,
        List<AuditFinding> pFindings, bool pHasInferred)
    {
        if (pHasInferred) return; // 迁移档的国号允许按旧证据推导，不当成本档错误。

        string countryRealm = pCountry.Realm();
        if (string.IsNullOrEmpty(countryRealm))
        {
            Add(pFindings, AuditSeverity.Warn, "REALM_EMPTY",
                "本朝国号为空（读路径会退回继位流水；若该国从无改朝可接受，但导出会少一号）", pId);
            return;
        }

        KingdomLedger ledger;
        if (!LineageLedger.TryGet(pId, out ledger) || ledger == null || ledger.records == null
            || ledger.records.Count == 0)
        {
            return;
        }
        for (int i = ledger.records.Count - 1; i >= 0; i--)
        {
            ReignRecord record = ledger.records[i];
            if (record == null || string.IsNullOrEmpty(record.realm)) continue;
            if (!string.Equals(record.realm, countryRealm, StringComparison.Ordinal))
            {
                Add(pFindings, AuditSeverity.Error, "REALM_LEDGER_MISMATCH",
                    "本朝国号「" + countryRealm + "」与最后一任流水国号「" + record.realm
                    + "」不一致（SyncLastReignRealm 应已回填）");
            }
            break;
        }
    }

    private static void CheckCountryEvents(LedgerAuditInput pInput,
        Dictionary<long, CountryRecord> pCountries, List<AuditFinding> pFindings)
    {
        Dictionary<long, List<CountryEvent>> byCountry = new Dictionary<long, List<CountryEvent>>();
        for (int i = 0; i < pInput.countryEvents.Count; i++)
        {
            CountryEvent item = pInput.countryEvents[i];
            if (item == null) continue;
            if (item.kingdomId <= 0L)
            {
                Add(pFindings, AuditSeverity.Error, "EVENT_KINGDOM", "国家事件缺 kingdomId（kind=" + item.kind + "）");
                continue;
            }
            List<CountryEvent> list;
            if (!byCountry.TryGetValue(item.kingdomId, out list))
            {
                list = new List<CountryEvent>();
                byCountry[item.kingdomId] = list;
            }
            list.Add(item);

            if (!KnownEventKinds.Contains(item.kind ?? string.Empty))
            {
                Add(pFindings, AuditSeverity.Warn, "EVENT_KIND_UNKNOWN",
                    "未知国家事件类别：「" + item.kind + "」", item.kingdomId);
            }
            if (!pCountries.ContainsKey(item.kingdomId))
            {
                Add(pFindings, AuditSeverity.Error, "EVENT_NO_COUNTRY",
                    "国家事件指向不存在的档案：" + item.kingdomId, item.kingdomId);
            }
        }

        foreach (KeyValuePair<long, List<CountryEvent>> pair in byCountry)
        {
            List<CountryEvent> events = pair.Value;
            long id = pair.Key;
            bool ended = false;
            int endedAt = -1;
            int lastYear = int.MinValue;
            int lastEndedIndex = -1;
            for (int i = 0; i < events.Count; i++)
            {
                CountryEvent item = events[i];
                if (item.year < lastYear)
                {
                    Add(pFindings, AuditSeverity.Error, "EVENT_YEAR_ORDER",
                        "国家事件年份倒序：第 " + (i + 1) + " 条 " + item.year + " < 上一条 " + lastYear, id);
                }
                lastYear = item.year;
                if (item.kind == CountryEventKind.Ended)
                {
                    if (ended)
                    {
                        Add(pFindings, AuditSeverity.Error, "EVENT_ENDED_DUPLICATE",
                            "国家终结事件重复（年份 " + item.year + "）", id);
                    }
                    ended = true;
                    endedAt = i;
                    lastEndedIndex = i;
                }
                else if (ended && i > lastEndedIndex)
                {
                    Add(pFindings, AuditSeverity.Error, "EVENT_AFTER_END",
                        "国家已终结，却在 " + item.year + " 年仍有事件「" + item.kind + "」", id);
                }
            }

            CountryRecord country;
            if (!pCountries.TryGetValue(id, out country) || country == null) continue;
            int changed = 0;
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i].kind == CountryEventKind.DynastyChanged && events[i].year > 0) changed++;
            }
            bool inferred = false;
            List<DynastyRecord> dynasties = country.dynasties;
            if (dynasties != null)
            {
                for (int i = 0; i < dynasties.Count; i++)
                    if (dynasties[i] != null && dynasties[i].inferred) inferred = true;
            }
            if (inferred) continue;
            int expected = dynasties == null || dynasties.Count == 0 ? 0 : dynasties.Count - 1;
            if (changed != expected)
            {
                Add(pFindings, AuditSeverity.Error, "EVENT_DYNASTY_COUNT",
                    "改朝事件 " + changed + " 条，朝表却有 " + (expected + 1) + " 朝（应相等）", id);
            }
            if (ended && endedAt >= 0)
            {
                Add(pFindings, AuditSeverity.Warn, "COUNTRY_ENDED_INFO",
                    "国家已终结（第 " + (endedAt + 1) + " 条事件），请核对 map 侧是否已移除", id);
            }
        }
    }

    private static void CheckKingdoms(LedgerAuditInput pInput,
        Dictionary<long, CountryRecord> pCountries, List<AuditFinding> pFindings)
    {
        HashSet<long> seen = new HashSet<long>();
        for (int i = 0; i < pInput.kingdoms.Count; i++)
        {
            KingdomLedger ledger = pInput.kingdoms[i];
            if (ledger == null) continue;
            long id = ledger.kingdomId;
            if (id <= 0L)
            {
                Add(pFindings, AuditSeverity.Error, "LEDGER_ID", "继位流水 kingdomId 非法：" + id);
                continue;
            }
            if (!seen.Add(id))
            {
                Add(pFindings, AuditSeverity.Error, "LEDGER_DUPLICATE", "继位流水重复：" + id, id);
                continue;
            }
            if (!pCountries.ContainsKey(id))
            {
                Add(pFindings, AuditSeverity.Warn, "LEDGER_NO_COUNTRY",
                    "有继位流水却没有国家档案（活国应有档案）", id);
            }
            if (ledger.records == null)
            {
                Add(pFindings, AuditSeverity.Error, "LEDGER_RECORDS_NULL", "继位流水 records 为空引用", id);
                continue;
            }
            for (int k = 0; k < ledger.records.Count; k++)
            {
                ReignRecord record = ledger.records[k];
                if (record == null)
                {
                    Add(pFindings, AuditSeverity.Error, "LEDGER_RECORD_NULL", "第 " + (k + 1) + " 条继位流水为空", id);
                    continue;
                }
                if (record.toId <= 0L)
                {
                    Add(pFindings, AuditSeverity.Error, "LEDGER_TOID",
                        "第 " + (k + 1) + " 条继位流水没有继任者 id", id);
                }
                if (record.seq != k + 1)
                {
                    Add(pFindings, AuditSeverity.Warn, "LEDGER_SEQ",
                        "第 " + (k + 1) + " 条继位流水 seq=" + record.seq + " 与列表序不符", id);
                }
                if (string.IsNullOrEmpty(record.accessionKind))
                {
                    Add(pFindings, AuditSeverity.Warn, "LEDGER_ACCESSION_KIND",
                        "第 " + (k + 1) + " 条继位流水缺来路（accessionKind）", id);
                }
            }
        }
    }

    private static void CheckWars(LedgerAuditInput pInput, List<AuditFinding> pFindings)
    {
        HashSet<long> seen = new HashSet<long>();
        for (int i = 0; i < pInput.wars.Count; i++)
        {
            WarRecord war = pInput.wars[i];
            if (war == null) continue;
            long id = war.id;
            if (id <= 0L)
            {
                Add(pFindings, AuditSeverity.Error, "WAR_ID", "逐战事实 id 非法：" + id);
                continue;
            }
            if (!seen.Add(id))
            {
                Add(pFindings, AuditSeverity.Error, "WAR_DUPLICATE", "逐战事实重复：" + id);
                continue;
            }
            if (war.endYear > 0 && !war.ended)
            {
                Add(pFindings, AuditSeverity.Error, "WAR_END_FLAG",
                    "战事有终年 " + war.endYear + " 却未标 ended");
            }
            if (war.ended && war.endYear <= 0)
            {
                Add(pFindings, AuditSeverity.Error, "WAR_END_YEAR",
                    "战事标 ended 却没有终年");
            }
            if (war.startUnknown != (war.startYear < 0))
            {
                Add(pFindings, AuditSeverity.Error, "WAR_START_SENTINEL",
                    "战事起年哨兵自相矛盾：startYear=" + war.startYear
                    + " startUnknown=" + war.startUnknown);
            }
            if (war.startYear > 0 && war.endYear > 0 && war.endYear < war.startYear)
            {
                Add(pFindings, AuditSeverity.Error, "WAR_NEGATIVE_SPAN",
                    "战事终年早于起年：" + war.startYear + "→" + war.endYear);
            }
            if (war.ended && war.winner < -1)
            {
                Add(pFindings, AuditSeverity.Error, "WAR_WINNER",
                    "战事胜负值非法：" + war.winner);
            }
            else if (war.ended && war.winner == -1)
            {
                Add(pFindings, AuditSeverity.Warn, "WAR_WINNER_UNKNOWN",
                    "战事已收场但胜负失载（winner=-1）");
            }
            if (war.ended && war.startUnknown)
            {
                Add(pFindings, AuditSeverity.Warn, "WAR_START_MISSING",
                    "战事收场了但开战未被钩子记到（startUnknown），国史只能从收场年写");
            }
            if (war.attackerKingdomId < 0L && war.defenderKingdomId < 0L)
            {
                Add(pFindings, AuditSeverity.Warn, "WAR_SIDES",
                    "战事双方主国都失载（id=" + id + "）");
            }
        }
    }

    /// <summary>报告排序：错误在前，其次按国家 id，再按检查码（同一次运行的输出稳定可 diff）。</summary>
    public static int Compare(AuditFinding pLeft, AuditFinding pRight)
    {
        int bySeverity = pLeft.severity.CompareTo(pRight.severity);
        if (bySeverity != 0) return bySeverity;
        int byKingdom = pLeft.kingdomId.CompareTo(pRight.kingdomId);
        if (byKingdom != 0) return byKingdom;
        return string.CompareOrdinal(pLeft.code, pRight.code);
    }

    private static void Add(List<AuditFinding> pFindings, AuditSeverity pSeverity, string pCode,
        string pMessage, long pKingdomId = -1L)
    {
        pFindings.Add(new AuditFinding
        {
            severity = pSeverity,
            code = pCode,
            message = pMessage,
            kingdomId = pKingdomId
        });
    }
}

/// <summary>
/// CLI 入口：<c>ledger-sim --audit-save &lt;存档目录&gt; [--json]</c>。
///
/// 只读：把账本复制进 OwnedSandbox 再 Load，绝不会碰玩家存档目录。
/// 为什么先读原始 JSON 再 Load：<see cref="LineageLedger.Load"/> 不校验版本且会跑迁移/补朝，
/// 旧档会被悄悄「修好」；审计必须先把版本与表结构当事实记下来。
/// </summary>
internal static partial class Program
{
    private static int AuditSave(string pFolder, bool pJsonStdout)
    {
        if (!Directory.Exists(pFolder))
        {
            Console.WriteLine("存档目录不存在：" + pFolder);
            return 2;
        }

        string ledgerPath = Path.Combine(pFolder, LineageLedger.FILE_NAME);
        if (!File.Exists(ledgerPath))
        {
            Console.WriteLine("目录里没有 " + LineageLedger.FILE_NAME + "：" + pFolder);
            return 2;
        }

        string text;
        try
        {
            text = File.ReadAllText(ledgerPath);
        }
        catch (Exception pError)
        {
            Console.WriteLine("读账本失败：" + pError.Message);
            return 2;
        }

        JObject root;
        try
        {
            root = JObject.Parse(text);
        }
        catch (Exception pError)
        {
            // 解析失败也要留报告：CI 里不能只剩一句 stderr，报告要能归档。
            List<AuditFinding> parseOnly = new List<AuditFinding>();
            parseOnly.Add(new AuditFinding
            {
                severity = AuditSeverity.Error,
                code = "SCHEMA_PARSE",
                message = "账本 JSON 解析失败：" + pError.Message
            });
            return WriteAuditReport(pFolder, -1, parseOnly, pJsonStdout);
        }

        LedgerAuditInput input = LedgerAudit.ReadSchema(root);
        List<AuditFinding> findings = new List<AuditFinding>();
        if (input.version == LineageLedger.FILE_VERSION && input.missingKeys.Count == 0)
        {
            using (OwnedSandbox sandbox = new OwnedSandbox())
            {
                string caseFolder = sandbox.NewCaseFolder();
                File.Copy(ledgerPath, Path.Combine(caseFolder, LineageLedger.FILE_NAME));
                try
                {
                    LineageLedger.Reset();
                    World.world = new World();
                    ModClass.Warnings.Clear();
                    LineageLedger.Load(caseFolder);

                    input.countries.AddRange(LineageLedger.Countries());
                    for (int i = 0; i < input.countries.Count; i++)
                    {
                        CountryRecord country = input.countries[i];
                        if (country == null) continue;
                        input.countryEvents.AddRange(LineageLedger.CountryEvents(country.kingdomId));
                        KingdomLedger ledger;
                        if (LineageLedger.TryGet(country.kingdomId, out ledger) && ledger != null)
                            input.kingdoms.Add(ledger);
                    }
                    input.wars.AddRange(LineageLedger.Wars());

                    // Load 里被 try/catch 吞掉的字段问题只剩这些警告，必须进报告，不能只打日志。
                    for (int i = 0; i < ModClass.Warnings.Count; i++)
                    {
                        findings.Add(new AuditFinding
                        {
                            severity = AuditSeverity.Warn,
                            code = "LEDGER_LOAD_WARNING",
                            message = ModClass.Warnings[i]
                        });
                    }
                }
                catch (Exception pError)
                {
                    findings.Add(new AuditFinding
                    {
                        severity = AuditSeverity.Error,
                        code = "LEDGER_LOAD_FAILED",
                        message = "读账本抛异常：" + pError.Message
                    });
                }
                finally
                {
                    LineageLedger.Reset();
                    World.world = new World();
                }
            }
        }

        findings.AddRange(LedgerAudit.Run(input));
        return WriteAuditReport(pFolder, input.version, findings, pJsonStdout);
    }

    private static int WriteAuditReport(string pFolder, int pVersion, List<AuditFinding> pFindings,
        bool pJsonStdout)
    {
        pFindings.Sort(LedgerAudit.Compare);

        int errors = 0;
        int warns = 0;
        for (int i = 0; i < pFindings.Count; i++)
        {
            if (pFindings[i].severity == AuditSeverity.Error) errors++;
            else warns++;
        }
        bool pass = errors == 0;

        string folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(pFolder)));
        string outDir = Path.Combine(Directory.GetCurrentDirectory(), "_tmp", "audit_save");
        Directory.CreateDirectory(outDir);
        string mdPath = Path.Combine(outDir, folderName + "_audit.md");
        string jsonPath = Path.Combine(outDir, folderName + "_audit.json");
        string auditedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

        StringBuilder markdown = new StringBuilder(4096);
        markdown.AppendLine("# 账本审计：" + folderName);
        markdown.AppendLine();
        markdown.AppendLine("- 存档目录：" + Path.GetFullPath(pFolder));
        markdown.AppendLine("- 账本版本：" + (pVersion < 0 ? "未知/非法" : pVersion.ToString()));
        markdown.AppendLine("- 审计时间（UTC）：" + auditedAt);
        markdown.AppendLine("- 结果：" + (pass ? "通过" : "不通过")
                             + "（错误 " + errors + "，警告 " + warns + "）");
        markdown.AppendLine();
        AppendFindingSection(markdown, "错误", pFindings, AuditSeverity.Error);
        AppendFindingSection(markdown, "警告", pFindings, AuditSeverity.Warn);
        markdown.AppendLine("## 审计边界");
        markdown.AppendLine();
        markdown.AppendLine("- 只验当前文件版本 v" + LineageLedger.FILE_VERSION
                            + "；旧档请先用模组迁移。");
        markdown.AppendLine("- 只读账本 JSON 与账本内部事实，不读地图/存档内存。");
        markdown.AppendLine("- 「国家本体是否仍在世界」由 Tools/scripts/audit-world.py 与实机清单负责。");
        File.WriteAllText(mdPath, markdown.ToString(), new UTF8Encoding(true));

        JObject report = new JObject();
        report["saveFolder"] = Path.GetFullPath(pFolder);
        report["auditedAtUtc"] = auditedAt;
        report["ledgerVersion"] = pVersion;
        report["pass"] = pass;
        report["errorCount"] = errors;
        report["warnCount"] = warns;
        JArray items = new JArray();
        for (int i = 0; i < pFindings.Count; i++)
        {
            JObject item = new JObject();
            item["severity"] = pFindings[i].severity == AuditSeverity.Error ? "error" : "warning";
            item["code"] = pFindings[i].code;
            item["kingdomId"] = pFindings[i].kingdomId;
            item["message"] = pFindings[i].message;
            items.Add(item);
        }
        report["findings"] = items;
        string json = report.ToString(Formatting.Indented);
        File.WriteAllText(jsonPath, json + Environment.NewLine, new UTF8Encoding(true));

        Console.WriteLine("账本审计：" + pFolder);
        Console.WriteLine("版本：" + (pVersion < 0 ? "未知/非法" : pVersion.ToString()));
        Console.WriteLine("结果：" + (pass ? "通过" : "不通过")
                          + "（错误 " + errors + "，警告 " + warns + "）");
        int shown = 0;
        for (int i = 0; i < pFindings.Count; i++)
        {
            if (shown >= 40)
            {
                Console.WriteLine("  …其余 " + (pFindings.Count - shown) + " 条见报告");
                break;
            }
            Console.WriteLine("  " + pFindings[i].Render());
            shown++;
        }
        Console.WriteLine("报告：" + mdPath);
        if (pJsonStdout) Console.WriteLine(report.ToString(Formatting.None));
        return pass ? 0 : 1;
    }

    private static void AppendFindingSection(StringBuilder pOut, string pTitle,
        List<AuditFinding> pFindings, AuditSeverity pSeverity)
    {
        int count = 0;
        for (int i = 0; i < pFindings.Count; i++)
            if (pFindings[i].severity == pSeverity) count++;

        pOut.AppendLine("## " + pTitle + "（" + count + "）");
        pOut.AppendLine();
        if (count == 0)
        {
            pOut.AppendLine("（无）");
            pOut.AppendLine();
            return;
        }
        for (int i = 0; i < pFindings.Count; i++)
        {
            if (pFindings[i].severity != pSeverity) continue;
            pOut.AppendLine("- " + pFindings[i].Render());
        }
        pOut.AppendLine();
    }
}
#endif

