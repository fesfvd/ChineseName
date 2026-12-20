using System;
using System.Collections.Generic;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>
/// 导出数据表与总览（D110）。只读账本，不碰活 Kingdom：亡国后仍能导，读档前后一致。
///
/// 分工：给人看的段落走 txt（<see cref="Overview"/>），给表格软件的走 csv，
/// 完整结构不用这里再抄一遍——原始账本 json 随档导出。
/// 全部输出按 id / 年份排序，同一档重复导出得到同一份文件，方便比对。
/// </summary>
internal static class ExportTables
{
    // ---------------------------------------------------------------- 世界总览

    /// <summary>世界总览：纪年、规模、存续之国、已亡之国三段。</summary>
    internal static string Overview(int pYear)
    {
        List<CountryRecord> countries = SortedCountries();

        int alive = 0;
        int dead = 0;
        int polities = 0;
        int usurped = 0;
        int reigns = 0;
        var origins = new Dictionary<string, int>();
        for (int i = 0; i < countries.Count; i++)
        {
            CountryRecord record = countries[i];
            List<PolityView> list = LineageLedger.PolitiesOf(record.kingdomId);
            polities += list.Count;
            for (int k = 0; k < list.Count; k++)
                if (list[k] != null && list[k].endKind == CountryEndKind.Usurped) usurped++;

            bool ended = list.Count > 0 && list[list.Count - 1].endedKnown;
            if (ended) dead++;
            else alive++;

            KingdomLedger ledger;
            if (LineageLedger.TryGet(record.kingdomId, out ledger) && ledger != null && ledger.records != null)
                reigns += ledger.records.Count;

            // 立国来源（v19）：只统计，不改别处口径；旧档空串归「来源失载」。
            string origin = string.IsNullOrEmpty(record.origin) ? string.Empty : record.origin;
            int slot;
            if (!origins.TryGetValue(origin, out slot)) { origins[origin] = 1; }
            else { origins[origin] = slot + 1; }
        }

        IReadOnlyList<WarRecord> wars = LineageLedger.Wars();
        int ongoing = 0;
        for (int i = 0; i < wars.Count; i++)
            if (wars[i] != null && !wars[i].ended) ongoing++;

        StringBuilder text = new StringBuilder(2048);
        text.Append("《世界总览》").Append(ChronicleText.Year(pYear)).Append("\n");
        text.Append("====================\n");
        text.Append("纪年：第 ").Append(pYear).Append(" 年\n");
        text.Append("国家：共 ").Append(countries.Count)
            .Append("（存续 ").Append(alive).Append("，已亡 ").Append(dead).Append("）\n");
        text.Append("政体：").Append(polities).Append("（被篡 ").Append(usurped).Append('）').Append('\n');
        text.Append("君主人次：").Append(reigns).Append('\n');
        text.Append("战事：").Append(wars.Count).Append("（未结 ").Append(ongoing).Append("）\n");
        text.Append("立国来源：").Append(OriginSummary(origins)).Append('\n');
        text.Append("体例：国祚按政体算，改朝另起元年；「之王」是账本最后记到的那位君主。\n");

        AppendAlive(text, countries, pYear);
        AppendDead(text, countries, pYear);
        return text.ToString();
    }

    /// <summary>立国来源计数（v19）：按固定顺序列，未出现的不写，空串记「来源失载」。</summary>
    private static string OriginSummary(Dictionary<string, int> pOrigins)
    {
        var order = new[]
        {
            CountryOrigins.DivinePlaced, CountryOrigins.Founded, CountryOrigins.RebellionFounded,
            CountryOrigins.UprisingFounded, CountryOrigins.Seceded, CountryOrigins.Restored, string.Empty
        };
        var text = new StringBuilder(128);
        for (int i = 0; i < order.Length; i++)
        {
            int count;
            if (!pOrigins.TryGetValue(order[i], out count) || count <= 0) continue;
            if (text.Length > 0) text.Append('，');
            text.Append(CountryOrigins.Text(order[i])).Append(' ').Append(count);
        }
        return text.Length == 0 ? "来源失载" : text.ToString();
    }

    private static void AppendAlive(StringBuilder pText, List<CountryRecord> pCountries, int pYear)
    {
        List<PolityView> rows = new List<PolityView>();
        for (int i = 0; i < pCountries.Count; i++)
        {
            List<PolityView> list = LineageLedger.PolitiesOf(pCountries[i].kingdomId);
            if (list.Count == 0) continue;
            PolityView current = list[list.Count - 1];
            if (!current.endedKnown) rows.Add(current);
        }
        if (rows.Count == 0) return;

        rows.Sort(delegate(PolityView pLeft, PolityView pRight)
        {
            int by_years = CountryHistoryReport.PolityYears(pRight, pYear)
                .CompareTo(CountryHistoryReport.PolityYears(pLeft, pYear));
            return by_years != 0 ? by_years : string.Compare(pLeft.name, pRight.name, StringComparison.Ordinal);
        });

        pText.Append("\n一、存续之国\n");
        pText.Append("　　国名　国号　本朝起年　本朝国祚　之王\n");
        for (int i = 0; i < rows.Count; i++)
        {
            PolityView row = rows[i];
            int years = CountryHistoryReport.PolityYears(row, pYear);
            pText.Append("　　").Append(Name(row.name)).Append("　　")
                .Append(Name(row.realm)).Append("　　")
                .Append(row.foundedYear > 0 ? ChronicleEvents.YearText(row.foundedYear) : "失载").Append("　　")
                .Append(years > 0 ? ChronicleEvents.CountText(years) + "年" : "失载").Append("　　")
                .Append(Name(row.lastKingName)).Append('\n');
        }
    }

    private static void AppendDead(StringBuilder pText, List<CountryRecord> pCountries, int pYear)
    {
        List<PolityView> rows = new List<PolityView>();
        for (int i = 0; i < pCountries.Count; i++)
        {
            List<PolityView> list = LineageLedger.PolitiesOf(pCountries[i].kingdomId);
            if (list.Count == 0) continue;
            PolityView current = list[list.Count - 1];
            if (current.endedKnown) rows.Add(current);
        }
        if (rows.Count == 0) return;

        rows.Sort(delegate(PolityView pLeft, PolityView pRight)
        {
            int by_year = EndYear(pRight).CompareTo(EndYear(pLeft));
            return by_year != 0 ? by_year : string.Compare(pLeft.name, pRight.name, StringComparison.Ordinal);
        });

        pText.Append("\n二、已亡之国\n");
        pText.Append("　　国名　起讫　国祚　末王　终局\n");
        for (int i = 0; i < rows.Count; i++)
        {
            PolityView row = rows[i];
            int years = CountryHistoryReport.PolityYears(row, pYear);
            string span = SpanText(row.foundedYear, row.endedYear);
            pText.Append("　　").Append(Name(row.name)).Append("　　")
                .Append(span).Append("　　")
                .Append(years > 0 ? ChronicleEvents.CountText(years) + "年" : "失载").Append("　　")
                .Append(Name(row.lastKingName)).Append("　　")
                .Append(EndKindText(row.endKind)).Append('\n');
        }
    }

    /// <summary>
    /// 起讫列：同年只写一次年，不拼「X — X」；任一端失载仍写「失载 — X」/「X — 失载」。
    /// 国祚另有专列，这里不重复算年数。
    /// </summary>
    private static string SpanText(int pStartYear, int pEndYear)
    {
        string start = pStartYear > 0 ? ChronicleEvents.YearText(pStartYear) : "失载";
        if (pStartYear > 0 && pStartYear == pEndYear) return start;
        return start + " — " + (pEndYear > 0 ? ChronicleEvents.YearText(pEndYear) : "失载");
    }

    // ---------------------------------------------------------------- 数据表

    /// <summary>政体表：一国一朝一行（含本朝）。国祚按政体算。</summary>
    internal static string PolitiesCsv()
    {
        StringBuilder text = new StringBuilder(1024);
        text.Append("国id,国名,朝次,国号,起年,终年,国祚年,末王,终局,可考,朝段性质,太祖,接续故朝,接统年,接统者\n");

        List<CountryRecord> countries = SortedCountries();
        for (int i = 0; i < countries.Count; i++)
        {
            CountryRecord record = countries[i];
            List<PolityView> list = LineageLedger.PolitiesOf(record.kingdomId);
            for (int k = 0; k < list.Count; k++)
            {
                PolityView polity = list[k];
                RestorationAccession restoration = polity.restoration;
                int years = CountryHistoryReport.PolityYears(polity, Date.getCurrentYear());
                text.Append(record.kingdomId).Append(',')
                    .Append(Csv(polity.name)).Append(',')
                    .Append(polity.index).Append(',')
                    .Append(Csv(polity.realm)).Append(',')
                    .Append(polity.foundedYear > 0 ? polity.foundedYear.ToString() : string.Empty).Append(',')
                    .Append(polity.endedKnown && polity.endedYear > 0 ? polity.endedYear.ToString() : string.Empty).Append(',')
                    .Append(years > 0 ? years.ToString() : string.Empty).Append(',')
                    .Append(Csv(polity.lastKingName)).Append(',')
                    .Append(Csv(polity.endedKnown ? EndKindText(polity.endKind) : "存续")).Append(',')
                    .Append(CountryHistoryReport.IsPolityPartial(polity) ? "部分" : "完整").Append(',')
                    .Append(restoration == null ? string.Empty : RestorationAccession.Label).Append(',')
                    .Append(Csv(polity.founderName)).Append(',')
                    .Append(Csv(restoration == null ? string.Empty : Name(restoration.sourceName))).Append(',')
                    .Append(restoration != null && restoration.year > 0 ? restoration.year.ToString() : string.Empty).Append(',')
                    .Append(Csv(restoration == null ? string.Empty : Name(restoration.successorName)))
                    .Append('\n');
            }
        }
        return text.ToString();
    }

    /// <summary>君主表：一任一行，带朝次、在位年、死因与卒地。</summary>
    internal static string ReignsCsv()
    {
        StringBuilder text = new StringBuilder(2048);
        text.Append("国id,国名,朝次,任次,名号,姓名,即位年,去位年,在位年,死因,卒年,享年,卒地,复国起任身份,接统改元年,接统后在位年,实际接统年,谥议\n");

        List<CountryRecord> countries = SortedCountries();
        for (int i = 0; i < countries.Count; i++)
        {
            CountryRecord record = countries[i];
            KingdomLedger ledger;
            if (!LineageLedger.TryGet(record.kingdomId, out ledger) || ledger == null) continue;

            List<ReignRecord> records = ledger.records;
            if (records == null) continue;
            string country = Name(record.Name());
            int restorationDynasty = record.restoration?.claimedDynastyIndex ?? -1;
            RestorationAccession restoration = LineageLedger.ReadRestorationAccession(record, restorationDynasty);

            for (int k = 0; k < records.Count; k++)
            {
                ReignRecord reign = records[k];
                if (reign == null) continue;

                int fallbackYear = k + 1 < records.Count && records[k + 1] != null && records[k + 1].year > 0
                    ? records[k + 1].year
                    : (record.HasEnded() && record.EndedYear() > 0 ? record.EndedYear() : Date.getCurrentYear());
                int endYear = reign.EndYear(fallbackYear);
                int years = reign.Duration(fallbackYear);

                text.Append(record.kingdomId).Append(',')
                    .Append(Csv(country)).Append(',')
                    .Append(reign.dynastyIndex > 0 ? reign.dynastyIndex.ToString() : string.Empty).Append(',')
                    .Append(k + 1).Append(',')
                    .Append(Csv(string.IsNullOrEmpty(reign.EffectivePosthumous) ? string.Empty
                        : ChronicleExport.KingTitle(reign, country))).Append(',')
                    .Append(Csv(reign.toName)).Append(',')
                    .Append(reign.year > 0 ? reign.year.ToString() : string.Empty).Append(',')
                    .Append(endYear > 0 ? endYear.ToString() : string.Empty).Append(',')
                    .Append(years > 0 ? years.ToString() : string.Empty).Append(',')
                    .Append(Csv(DeathText(reign))).Append(',')
                    .Append(reign.deathYear > 0 ? reign.deathYear.ToString() : string.Empty).Append(',')
                    .Append(reign.deathAge > 0 ? reign.deathAge.ToString() : string.Empty).Append(',')
                    .Append(Csv(reign.deathCity)).Append(',')
                    .Append(Csv(reign.restorationRole)).Append(',')
                    .Append(reign.eraStartYear >= 0 ? reign.eraStartYear.ToString() : string.Empty).Append(',')
                    .Append(reign.eraStartYear >= 0 && endYear >= reign.eraStartYear
                        ? (endYear - reign.eraStartYear + 1).ToString() : string.Empty).Append(',')
                    .Append(restoration != null && restoration.year > 0 && reign.dynastyIndex == restorationDynasty &&
                        restoration.MatchesReign(reign) ? restoration.year.ToString() : string.Empty).Append(',')
                    .Append(Csv(LineageReport.PosthumousReason(reign))).Append('\n');
            }
        }
        return text.ToString();
    }

    /// <summary>逐战表：一场一行，胜负与双方阵亡照账本写，不推算。</summary>
    internal static string WarsCsv()
    {
        StringBuilder text = new StringBuilder(1024);
        text.Append("战id,战名,类型,攻方,守方,起年,终年,胜负,攻方阵亡,守方阵亡,逐国参战与结局,易手次数,涉及城数,逐城记事,并入战id,并入战名,战末有据归属\n");

        IReadOnlyList<WarRecord> wars = LineageLedger.Wars();
        List<WarRecord> rows = new List<WarRecord>();
        for (int i = 0; i < wars.Count; i++) if (wars[i] != null) rows.Add(wars[i]);
        rows.Sort(delegate(WarRecord pLeft, WarRecord pRight) { return pLeft.id.CompareTo(pRight.id); });

        for (int i = 0; i < rows.Count; i++)
        {
            WarRecord war = rows[i];
            text.Append(war.id).Append(',')
                .Append(Csv(war.name)).Append(',')
                .Append(Csv(war.warType)).Append(',')
                .Append(Csv(war.attackerName)).Append(',')
                .Append(Csv(war.defenderName)).Append(',')
                .Append(!war.startUnknown && war.startYear > 0 ? war.startYear.ToString() : string.Empty).Append(',')
                .Append(war.ended && war.endYear > 0 ? war.endYear.ToString() : string.Empty).Append(',')
                .Append(Csv(WinnerText(war))).Append(',')
                .Append(war.deadAttackers).Append(',')
                .Append(war.deadDefenders).Append(',')
                .Append(Csv(string.Join("；", WarParticipantLines(war, true)))).Append(',');
            List<string> cityLines = WarCityLines(war.id, out int cityCount);
            if (cityLines.Count == 0) text.Append(",,");
            else text.Append(cityLines.Count).Append(',').Append(cityCount).Append(',').Append(Csv(string.Join("；", cityLines)));
            text.Append(',').Append(war.mergedIntoWarId >= 0 ? war.mergedIntoWarId.ToString() : string.Empty)
                .Append(',').Append(Csv(war.mergedIntoWarName))
                .Append(',').Append(Csv(string.Join("；", WarFinalCityLines(war)))).Append('\n');
        }
        return text.ToString();
    }

    internal static List<string> WarParticipantLines(WarRecord pWar, bool includeIds = false)
    {
        var entries = new List<string>();
        foreach (WarParticipantRecord participant in pWar.participants)
        {
            if (participant == null) continue;
            string joined = ChronicleExport.WarCountryName(pWar, participant, participant.kingdomId, false);
            string departed = ChronicleExport.WarCountryName(pWar, participant, participant.kingdomId, true);
            string identity = joined == departed ? joined : joined + "，后称" + departed;
            int joinYear = CountryHistoryReport.WarJoinYear(pWar, participant);
            string join = joinYear > 0 ? ChronicleEvents.YearText(joinYear) + "参战" : "入战年失载";
            int exitYear = CountryHistoryReport.WarExitYear(pWar, participant);
            string result = ChronicleExport.WarParticipantResult(participant, departed);
            if (!ChronicleExport.HasIndividualWarOutcome(pWar, participant))
                result = participant.outcomeFromWarWinner ? "按全役胜负结算" : null;
            string exit = exitYear > 0 ? ChronicleEvents.YearText(exitYear) + "离战，" + (result ?? "结局失载")
                : pWar.ended ? "离战年失载" : "战未已";
            string side = participant.stance == ReignTitling.STANCE_ATTACKER ? "攻方"
                : participant.stance == ReignTitling.STANCE_DEFENDER ? "守方" : "阵营失载";
            entries.Add(identity + "（" + side + (includeIds ? "，国" + participant.kingdomId : "") + "）" + join + "，" + exit);
        }
        return entries;
    }

    internal static List<string> WarCityLines(long warId, out int cityCount)
    {
        var transfers = new List<CountryEvent>(LineageLedger.GetWarCityTransfers(warId));
        transfers.Sort((left, right) => left.cityTransferId.CompareTo(right.cityTransferId));
        var entries = new List<string>();
        var cities = new HashSet<long>();
        var ownership = new Dictionary<(long, long), CountryEvent>();
        foreach (CountryEvent change in transfers)
        {
            cities.Add(change.cityId);
            ownership.TryGetValue((change.cityId, change.relatedKingdomId), out CountryEvent loss);
            ownership.Remove((change.cityId, change.relatedKingdomId));
            ownership[(change.cityId, change.kingdomId)] = change;
            entries.Add(ChronicleEvents.YearText(change.year) + "，" + ChronicleExport.CityTransferText(change,
                ChronicleExport.CityName(change), change.recoveredByKingdomId >= 0 || loss != null,
                change.recoveredFormerCapital ?? loss?.cityWasCapital == true));
        }
        cityCount = cities.Count;
        return entries;
    }

    internal static List<string> WarFinalCityLines(WarRecord war)
    {
        var entries = new List<string>();
        if (war.finalCityOwners == null) return entries;
        foreach (WarCityFinalOwner owner in war.finalCityOwners)
        {
            if (owner == null || string.IsNullOrWhiteSpace(owner.cityName) || string.IsNullOrWhiteSpace(owner.kingdomName)) continue;
            entries.Add(owner.cityName + "属" + owner.kingdomName);
        }
        return entries;
    }

    /// <summary>国家事件表：建国、改名、改朝、裂国、城转属、亡国，一条一行。</summary>
    internal static string CountryEventsCsv()
    {
        StringBuilder text = new StringBuilder(1024);
        text.Append("国id,年,类型,旧名,新名,相关国id,城id,城名,附记,相关国名,复国接统者,转属id,战id,原为都城,转属性质,攻城国id,攻城国名\n");

        List<CountryRecord> countries = SortedCountries();
        for (int i = 0; i < countries.Count; i++)
        {
            long id = countries[i].kingdomId;
            IReadOnlyList<CountryEvent> events = LineageLedger.CountryEvents(id);
            for (int k = 0; k < events.Count; k++)
            {
                CountryEvent item = LineageLedger.ReadRestorationEvent(events[k]);
                if (item == null) continue;
                RestorationAccession restoration = null;
                if (item.kind == CountryEventKind.RestorationConfirmed)
                {
                    CountryRecord faction = countries[i];
                    if (faction.restoration?.sourceKingdomId != item.relatedKingdomId)
                        LineageLedger.TryGetCountry(item.relatedKingdomId, out faction);
                    RestorationClaim claim = faction?.restoration;
                    if (claim != null && claim.confirmedYear == item.year &&
                        (faction.kingdomId == id ? claim.sourceKingdomId == item.relatedKingdomId : claim.sourceKingdomId == id))
                        restoration = LineageLedger.ReadRestorationAccession(faction, claim.claimedDynastyIndex);
                }
                text.Append(item.kingdomId).Append(',')
                    .Append(item.year).Append(',')
                    .Append(Csv(CountryHistoryReport.KindText(item.kind))).Append(',')
                    .Append(Csv(item.oldName)).Append(',')
                    .Append(Csv(item.newName)).Append(',')
                    .Append(item.relatedKingdomId >= 0L ? item.relatedKingdomId.ToString() : string.Empty).Append(',')
                    .Append(item.cityId >= 0L ? item.cityId.ToString() : string.Empty).Append(',')
                    .Append(Csv(item.cityName)).Append(',')
                    .Append(Csv(item.note)).Append(',')
                    .Append(Csv(item.relatedKingdomName)).Append(',')
                    .Append(Csv(restoration == null ? string.Empty : Name(restoration.successorName))).Append(',')
                    .Append(item.cityTransferId > 0 ? item.cityTransferId.ToString() : string.Empty).Append(',')
                    .Append(item.warId >= 0 ? item.warId.ToString() : string.Empty).Append(',')
                    .Append(item.cityWasCapital.HasValue ? (item.cityWasCapital.Value ? "是" : "否") : string.Empty).Append(',')
                    .Append(Csv(item.cityTransferKind)).Append(',')
                    .Append(item.capturingKingdomId >= 0 ? item.capturingKingdomId.ToString() : string.Empty).Append(',')
                    .Append(Csv(item.capturingKingdomName)).Append('\n');
            }
        }
        return text.ToString();
    }

    // ---------------------------------------------------------------- 小工具

    /// <summary>全部国家档案，按 id 排序：同一档重复导出得到同一顺序。</summary>
    internal static List<CountryRecord> SortedCountries()
    {
        List<CountryRecord> list = new List<CountryRecord>();
        IReadOnlyList<CountryRecord> all = LineageLedger.Countries();
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].kingdomId >= 0L) list.Add(all[i]);
        list.Sort(delegate(CountryRecord pLeft, CountryRecord pRight)
        {
            return pLeft.kingdomId.CompareTo(pRight.kingdomId);
        });
        return list;
    }

    private static int EndYear(PolityView pPolity)
    {
        if (pPolity == null || !pPolity.endedKnown || pPolity.endedYear <= 0) return int.MinValue;
        return pPolity.endedYear;
    }

    /// <summary>死因列只放死因：没有死亡记录就留空，不拿「去位/在位」冒充。</summary>
    private static string DeathText(ReignRecord pReign)
    {
        if (pReign.deathYear <= 0) return string.Empty;
        string word = ChronicleText.DeathCauseWord(pReign.deathCause, pReign.deathFoe);
        return string.IsNullOrEmpty(word) ? "卒" : word;
    }

    private static string WinnerText(WarRecord pWar)
    {
        if (!pWar.ended) return "未结";
        switch (pWar.winner)
        {
            case LineageLedger.WAR_WINNER_ATTACKERS: return "攻方胜";
            case LineageLedger.WAR_WINNER_DEFENDERS: return "守方胜";
            case LineageLedger.WAR_WINNER_PEACE: return "和";
            case LineageLedger.WAR_WINNER_MERGED: return "并";
            case LineageLedger.WAR_WINNER_NOBODY: return "无胜负";
            default: return "失载";
        }
    }

    private static string EndKindText(string pKind)
    {
        if (pKind == CountryEndKind.Removed) return "国除";
        if (pKind == CountryEndKind.DynastyFall) return "改朝";
        if (pKind == CountryEndKind.Usurped) return "被篡";
        return string.IsNullOrEmpty(pKind) ? "失载" : pKind;
    }

    private static string Name(string pName)
    {
        return string.IsNullOrEmpty(pName) ? "—" : pName.Trim();
    }

    /// <summary>CSV 转义：含逗号、引号、换行的值加引号，内部引号翻倍。</summary>
    private static string Csv(string pValue)
    {
        string value = pValue ?? string.Empty;
        bool quote = value.IndexOf(',') >= 0 || value.IndexOf('"') >= 0
                     || value.IndexOf('\n') >= 0 || value.IndexOf('\r') >= 0;
        if (!quote) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
