using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>
/// 本纪导出器（宗正史局 C2）。把一国账本排成一部可读的史书，交给 UI「导出本纪」落成两个文件：
/// 纯文本（.txt，手机记事本直接看）与 Markdown（.md，可贴进文档、攻略或聊天窗）。
///
/// 与 LineageReport 的分工有意错开：LineageReport 是页面文本层，直接读游戏里的 Kingdom，
/// 带核查行结构与「传承核查」导出；本类只认账本（KingdomLedger），不碰任何 uGUI/UI 类型，
/// 因此既能被游戏内 UI 调用，也能被 Tools/ledger-sim 的用例直接驱动。
///
/// 史笔三戒：
///   一、旧档缺快照就写「失载」，不拿 0 冒充事实（statsKnown 的意义就在这里）；
///   二、事件文本在发生当年已经拼好，这里只补纪年，不改写原话；
///   三、排序一律「先年、后序」，不让插入次序或字典序左右史实。
/// </summary>
internal static class ChronicleExport
{
    private static readonly List<ReignRecord> EmptyRecords = new List<ReignRecord>();

    // ── 出口 ──────────────────────────────────────────────────────

    /// <summary>纯文本本纪。逐行排好、不带任何标记符号，手机记事本读得懂。</summary>
    internal static string BuildPlainText(KingdomLedger pLedger)
    {
        return Build(pLedger, false);
    }

    /// <summary>Markdown 本纪。给会渲染的地方用：标题分卷、每任一段。</summary>
    internal static string BuildMarkdown(KingdomLedger pLedger)
    {
        return Build(pLedger, true);
    }

    /// <summary>按国 id 取账本再排纯文本；账本没记过这个国家时给一句提示，不抛异常。</summary>
    internal static string BuildPlainText(long pKingdomId)
    {
        KingdomLedger ledger = Find(pKingdomId);
        return ledger == null ? MissingText(pKingdomId) : Build(ledger, false);
    }

    /// <summary>按国 id 取账本再排 Markdown；同上。</summary>
    internal static string BuildMarkdown(long pKingdomId)
    {
        KingdomLedger ledger = Find(pKingdomId);
        return ledger == null ? MissingText(pKingdomId) : Build(ledger, true);
    }

    /// <summary>
    /// 写盘。走导出中心（D110）：落在 <c>&lt;存档目录&gt;/中文名导出/03-本纪/</c>，
    /// 文件名统一「本纪_国名_第N年.扩展名」。失败只记一句警告并返回 false——
    /// 导出是手动动作，不该带崩页面。
    /// </summary>
    internal static bool TryWrite(long pKingdomId, bool pMarkdown, out string pPath)
    {
        pPath = null;
        KingdomLedger ledger = Find(pKingdomId);
        if (ledger == null) return false;

        string file = ExportCenter.FileName("本纪_" + NameOf(ledger), Date.getCurrentYear(),
            pMarkdown ? "md" : "txt");
        try
        {
            return ExportCenter.Write(ExportCenter.Kind.Chronicle, file, Build(ledger, pMarkdown),
                out pPath) != null;
        }
        catch (Exception error)
        {
            ModClass.LogWarning("本纪导出失败：" + error.Message);
            return false;
        }
    }

    /// <summary>按国 id 排国家史纯文本；亡国后仍可导出（D103/D）。</summary>
    internal static string BuildCountryHistory(long pKingdomId)
    {
        return BuildCountryHistory(pKingdomId, false);
    }

    /// <summary>按国 id 排国家史 Markdown；未知国家给一句提示，不抛。</summary>
    internal static string BuildCountryHistory(long pKingdomId, bool pMarkdown)
    {
        return BuildCountryHistory(pKingdomId, pMarkdown, 0);
    }

    /// <summary>
    /// 按政体排国家史（D109）：pPolityIndex 自 1 起，0/越界取本朝。
    /// 前朝只写那一朝的纪年；国号沿革与朝代总表仍按整国铺。
    /// </summary>
    internal static string BuildCountryHistory(long pKingdomId, bool pMarkdown, int pPolityIndex)
    {
        CountryHistoryReport report = CountryHistoryReport.Build(pKingdomId, Date.getCurrentYear(),
            pPolityIndex);
        if (!HasCountry(report)) return MissingCountryText(pKingdomId);

        string name = string.IsNullOrEmpty(report.polityName)
            ? (string.IsNullOrEmpty(report.lastName) ? report.firstName : report.lastName)
            : report.polityName;
        if (string.IsNullOrEmpty(name)) name = "第 " + pKingdomId + " 国";
        if (report.polityCount > 1 && report.polityIndex > 0)
            name = name + "（第 " + report.polityIndex + " 朝）";

        StringBuilder text = new StringBuilder(1024);
        // 标题后缀与章节名同源：阅读窗口判书名行也引 ChronicleSections，两处不再各写一份字面量。
        if (pMarkdown)
            text.Append("# 《").Append(name).Append("》").Append(ChronicleSections.TitleSuffix).Append("\n\n");
        else text.Append("《").Append(name).Append("》").Append(ChronicleSections.TitleSuffix).Append("\n\n");

        AppendCountryPreamble(text, pMarkdown, report);
        AppendCountryNames(text, pMarkdown, report);
        AppendCountryDynasties(text, pMarkdown, report);
        AppendCountryTimeline(text, pMarkdown, report);
        AppendCountryRelations(text, pMarkdown, report);
        AppendCountrySummary(text, pMarkdown, report);
        return text.ToString();
    }

    /// <summary>写国家史文件；失败只记一句警告，导出是手动动作，不该带崩页面。</summary>
    internal static bool TryWriteCountryHistory(long pKingdomId, bool pMarkdown, out string pPath)
    {
        return TryWriteCountryHistory(pKingdomId, pMarkdown, 0, out pPath);
    }

    /// <summary>
    /// 写某一朝的国家史。走导出中心，落在 <c>国史/</c>；文件名带朝次，避免同国两朝互相覆盖。
    /// </summary>
    internal static bool TryWriteCountryHistory(long pKingdomId, bool pMarkdown, int pPolityIndex,
                                                out string pPath)
    {
        pPath = null;

        CountryRecord record;
        if (!LineageLedger.TryGetCountry(pKingdomId, out record) || record == null) return false;

        try
        {
            List<PolityView> polities = LineageLedger.PolitiesOf(pKingdomId);
            int index = pPolityIndex <= 0 || pPolityIndex > polities.Count
                ? polities.Count
                : pPolityIndex;

            string name = index > 0 && index <= polities.Count
                ? polities[index - 1].name
                : record.Name();
            string reign = polities.Count > 1 && index > 0 ? "（第" + index + "朝）" : string.Empty;

            string file = ExportCenter.FileName("国史_" + (name ?? string.Empty) + reign,
                Date.getCurrentYear(), pMarkdown ? "md" : "txt");
            return ExportCenter.Write(ExportCenter.Kind.History, file,
                BuildCountryHistory(pKingdomId, pMarkdown, pPolityIndex), out pPath) != null;
        }
        catch (Exception error)
        {
            ModClass.LogWarning("国家史导出失败：" + error.Message);
            return false;
        }
    }

    private static KingdomLedger Find(long pKingdomId)
    {
        KingdomLedger ledger;
        if (!LineageLedger.TryGet(pKingdomId, out ledger)) return null;
        return ledger;
    }

    private static bool HasCountry(CountryHistoryReport pReport)
    {
        if (pReport == null) return false;
        return !string.IsNullOrEmpty(pReport.lastName)
            || !string.IsNullOrEmpty(pReport.firstName)
            || pReport.events.Count > 0;
    }

    private static string SafeFilePart(string pName)
    {
        if (string.IsNullOrEmpty(pName)) return "无名之国";
        char[] invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalid.Length; i++) pName = pName.Replace(invalid[i], '＿');
        string result = pName.Trim();
        return result.Length == 0 ? "无名之国" : result;
    }

    private static void AppendCountryPreamble(StringBuilder pText, bool pMarkdown,
                                              CountryHistoryReport pReport)
    {
        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Preamble);

        string name = CountryName(pReport);
        string first = OrFallback(pReport.firstName, name);
        string founding;
        if (pReport.foundedKnown && pReport.foundedYear > 0)
            founding = pReport.polityIndex > 1
                ? "第 " + pReport.foundedYear + " 年立朝"
                : "第 " + pReport.foundedYear + " 年受封建国";
        else if (pReport.firstSeenYear > 0)
            founding = "始见于第 " + pReport.firstSeenYear + " 年，建国年失载";
        else
            founding = "始见失载";
        AppendProse(pText, "《" + name + "》者，" + founding + "，初号" + first + "。");

        string rulers = pReport.reigns.Count > 0 ? "传 " + pReport.reigns.Count + " 主" : "世系失载";
        string span = pReport.SpanYears > 0 ? "凡 " + pReport.SpanYears + " 年" : "国祚失载";
        AppendProse(pText, rulers + "，" + span + "。");

        if (pReport.endedKnown && pReport.endedYear > 0)
        {
            string end = "第 " + pReport.endedYear + " 年，" + EndKindText(pReport.endKind);
            string note = EndNote(pReport);
            if (!string.IsNullOrEmpty(note)) end += "，" + note;
            if (pReport.endStatsKnown)
                end += "，城 " + pReport.endCities + "，民 " + pReport.endPopulation;
            else
                end += "，终局失载";
            AppendProse(pText, end + "。");
        }
        else
        {
            AppendProse(pText, "今存。");
        }

        string lastKing = LastKingText(pReport);
        if (!string.IsNullOrEmpty(lastKing) && lastKing != "失载")
            AppendProse(pText, "末王 " + lastKing + "。");

        pText.Append('\n');
    }

    /// <summary>国史卷首用的国名：所览政体的国名优先，其次最后记录名，否则首见名。</summary>
    private static string CountryName(CountryHistoryReport pReport)
    {
        if (!string.IsNullOrEmpty(pReport.polityName)) return pReport.polityName;
        string name = string.IsNullOrEmpty(pReport.lastName) ? pReport.firstName : pReport.lastName;
        return string.IsNullOrEmpty(name) ? "无名之国" : name;
    }

    /// <summary>某年时的国名：按改名事件回溯；没有年份就退回最后记录的国名。</summary>
    private static string CountryNameAt(CountryHistoryReport pReport, int pYear)
    {
        string name = pReport.firstName;
        for (int i = 0; i < pReport.events.Count; i++)
        {
            CountryEvent item = pReport.events[i];
            if (item == null || item.kind != CountryEventKind.Renamed) continue;
            if (item.year > 0 && pYear > 0 && item.year <= pYear)
                name = item.newName;
        }
        return string.IsNullOrEmpty(name) ? CountryName(pReport) : name;
    }

    /// <summary>终结事件的当时附记（如「末城陷落」），没有则返回空。</summary>
    private static string EndNote(CountryHistoryReport pReport)
    {
        for (int i = 0; i < pReport.events.Count; i++)
        {
            CountryEvent item = pReport.events[i];
            if (item != null && item.kind == CountryEventKind.Ended
                && !string.IsNullOrEmpty(item.note))
            {
                string note = item.note.Trim();
                // 旧档曾把实现词写进终结附记；显示时收回史书语汇，不改写落盘数据。
                return note == "原版移除" ? "国祚告终" : note;
            }
        }
        return string.Empty;
    }

    private static string LastKingText(CountryHistoryReport pReport)
    {
        return CountryHistoryReport.LastKingName(pReport.lastKingName, pReport.reigns, "失载");
    }

    private static string EndKindText(string pKind)
    {
        if (pKind == CountryEndKind.Removed) return "国除";
        if (pKind == CountryEndKind.DynastyFall) return "改朝";
        return string.IsNullOrEmpty(pKind) ? "国亡" : pKind;
    }

    private static void AppendCountryNames(StringBuilder pText, bool pMarkdown,
                                            CountryHistoryReport pReport)
    {
        // 沿革是整国口径：朝表按国家铺，不随政体切片。用事件拼会只剩本朝那几年。
        if (pReport.polities.Count == 0) return;

        AppendHeading(pText, pMarkdown, 2, ChronicleSections.CountryNames);
        for (int i = 0; i < pReport.polities.Count; i++)
        {
            PolityView polity = pReport.polities[i];
            if (polity == null) continue;

            string realm = string.IsNullOrEmpty(polity.realm) ? "失载" : polity.realm;
            string name = string.IsNullOrEmpty(polity.firstName) ? "失载" : polity.firstName;
            if (!string.IsNullOrEmpty(polity.name) && polity.name != polity.firstName)
                name += " → " + polity.name;

            string span = polity.foundedYear > 0 ? "第 " + polity.foundedYear + " 年起" : "起年失载";
            if (polity.endedYear > 0) span += " — 第 " + polity.endedYear + " 年";

            AppendProse(pText, "第 " + polity.index + " 朝，国号" + realm + "，国名" + name + "，" + span + "。");
        }
        pText.Append('\n');
    }

    private static void AppendCountryDynasties(StringBuilder pText, bool pMarkdown,
                                                CountryHistoryReport pReport)
    {
        if (pReport.epochs.Count == 0) return;

        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Dynasties);
        for (int i = 0; i < pReport.epochs.Count; i++)
        {
            DynastyEpoch epoch = pReport.epochs[i];
            string state = epoch.current ? (pReport.endedKnown ? "末朝" : "本朝") : "前朝";
            string start = epoch.startYear > 0 ? "自第 " + epoch.startYear + " 年起" : "起年失载";
            AppendProse(pText, "第 " + epoch.index + " 朝，" + OrFallback(epoch.realm, "国号失载")
                + "，" + start + "，传 " + epoch.Rulers + " 主，" + state + "。");
        }
        pText.Append('\n');
    }

    /// <summary>
    /// 国史纪年：世系、战事、大事落在同一根绝对年时间轴上（CHRONICLE_STYLE 八：行=年）。
    /// 打了仗才有战损、才有失城、才有去位，拆成三节会把因果读断，所以只铺一条线；
    /// 卷首讲国祚、国号沿革讲改名、朝代讲朝次，这里只写逐年发生的事。
    /// </summary>
    private static void AppendCountryTimeline(StringBuilder pText, bool pMarkdown,
                                               CountryHistoryReport pReport)
    {
        List<ChronicleLine> lines = new List<ChronicleLine>();
        int order = 0;
        CollectCountryAccessions(lines, pReport, ref order);
        CollectCountryWars(lines, pReport, ref order);
        CollectCountryEvents(lines, pReport, ref order);
        CollectCountryAbdications(lines, pReport, ref order);
        if (lines.Count == 0) return;

        // 全序交给 CompareChronicle（year→seq→rank→order），不裸按字段排，同键才不会被排乱。
        lines.Sort(CompareChronicle);

        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Timeline);
        for (int i = 0; i < lines.Count; i++)
            AppendCountryLine(pText, lines[i].year, lines[i].text);
        pText.Append('\n');
    }

    // 同一年的先后（CHRONICLE_STYLE 三）：即位 → 开战/战损 → 得失城 → 人物/其他 → 战争结束 → 去位。
    // 一条史实一行，seq 恒 0，靠 rank 让同年的事读起来有因果次序。
    private const int RANK_ACCESSION = 0;
    private const int RANK_WAR_START = 1;
    private const int RANK_CITY = 2;
    private const int RANK_EVENT = 3;
    private const int RANK_WAR_END = 4;
    private const int RANK_ABDICATION = 5;

    private static void CollectCountryAccessions(List<ChronicleLine> pLines,
                                                  CountryHistoryReport pReport, ref int pOrder)
    {
        for (int i = 0; i < pReport.reigns.Count; i++)
        {
            ReignRecord record = pReport.reigns[i];
            if (record == null || record.year <= 0) continue;

            string who = CountryKingText(pReport, record);
            string name = (record.toName ?? string.Empty).Trim();
            if (name.Length > 0 && !who.Contains(name)) who += name;
            if (who.Length == 0) who = "王";
            string era = string.IsNullOrEmpty(record.era) ? string.Empty : "，改元" + record.era;
            AddCountryLine(pLines, record.year, RANK_ACCESSION, pOrder++,
                who + AccessionPhrase(record) + era);
        }
    }

    private static void CollectCountryWars(List<ChronicleLine> pLines,
                                            CountryHistoryReport pReport, ref int pOrder)
    {
        if (pReport.warRecords != null && pReport.warRecords.Count > 0)
        {
            for (int i = 0; i < pReport.warRecords.Count; i++)
                CollectCountryWar(pLines, pReport, pReport.warRecords[i], ref pOrder);
            return;
        }

        // 旧档没有 WarRecord：回退 WAR 事件原文，不解析旧文本硬造战名与发动者。
        // 有战录时不再读 WAR 事件，否则开战、收场各写两遍（CHRONICLE_STYLE 六）。
        for (int i = 0; i < pReport.reigns.Count; i++)
        {
            ReignRecord record = pReport.reigns[i];
            if (record == null || record.events == null) continue;
            for (int k = 0; k < record.events.Count; k++)
            {
                ReignEvent entry = record.events[k];
                if (entry == null || entry.kind != ReignEvent.WAR || entry.year <= 0) continue;
                AddCountryLine(pLines, entry.year, RANK_WAR_START, pOrder++, entry.text);
            }
        }
    }

    /// <summary>
    /// 一场战争在纪年上占两条：开战年一条（谁打谁、役名），收场年一条（役名、胜负、伤亡）。
    /// 同年起讫合成一条，免得同一行年下把开战与克之拆成两句。开战年失载时只留收场一条。
    /// </summary>
    private static void CollectCountryWar(List<ChronicleLine> pLines, CountryHistoryReport pReport,
                                           WarRecord pWar, ref int pOrder)
    {
        if (pWar == null) return;
        bool attacker = IsWarSide(pWar.attackerIds, pWar.attackerKingdomId, pReport.kingdomId);
        bool defender = IsWarSide(pWar.defenderIds, pWar.defenderKingdomId, pReport.kingdomId);
        if (!attacker && !defender) return;

        bool dated = !pWar.startUnknown && pWar.startYear > 0;
        bool finished = pWar.ended && pWar.endYear > 0;
        if (dated && finished && pWar.endYear == pWar.startYear)
        {
            AddCountryLine(pLines, pWar.startYear, RANK_WAR_START, pOrder++,
                CountryWarStartText(pReport, pWar, attacker, true));
            return;
        }

        if (dated)
            AddCountryLine(pLines, pWar.startYear, RANK_WAR_START, pOrder++,
                CountryWarStartText(pReport, pWar, attacker, !finished));
        if (finished)
            AddCountryLine(pLines, pWar.endYear, RANK_WAR_END, pOrder++,
                CountryWarEndText(pReport, pWar, attacker));
    }

    private static string CountryWarStartText(CountryHistoryReport pReport, WarRecord pWar,
                                              bool pAttacker, bool pIncludeOutcome)
    {
        string opponent = CountryWarOpponent(pWar, pAttacker);
        string name = CountryWarName(pWar);
        string called = name.Length == 0 ? string.Empty : "，役曰" + name;

        // 只有主攻/发动国能写「某某伐 X」；后加入的盟友写「与 X 战」，不冒领发动者。
        bool mainAttacker = pWar.attackerKingdomId == pReport.kingdomId
            || (pWar.starterKingdomId >= 0L && pWar.starterKingdomId == pReport.kingdomId);
        ReignRecord king = ReignAtYear(pReport.reigns, pWar.startYear);
        string kingName = king != null ? (king.toName ?? string.Empty).Trim() : string.Empty;

        string line;
        if (kingName.Length == 0)
        {
            // 开战年在位的王不可考：不猜谁先动手，也不拿现任王顶替。
            line = "发动者失载，与" + opponent + "战" + called;
        }
        else if (pAttacker && mainAttacker)
        {
            line = kingName + "伐" + opponent + called;
        }
        else if (pAttacker)
        {
            line = kingName + "与" + opponent + "战" + called;
        }
        else
        {
            line = opponent + "来伐" + called + "，" + kingName + "御之";
        }

        if (pIncludeOutcome) line += "，" + CountryWarOutcomeText(pWar, pAttacker, pReport.currentYear);
        return line;
    }

    private static string CountryWarEndText(CountryHistoryReport pReport, WarRecord pWar,
                                             bool pAttacker)
    {
        string name = CountryWarName(pWar);
        string outcome = CountryWarOutcomeText(pWar, pAttacker, pReport.currentYear);
        if (pWar.startUnknown || pWar.startYear <= 0)
        {
            // 开战年失载：结局条得自带对手，否则孤零零一句「某役罢」不知与谁战。
            string called = name.Length == 0 ? "役名失载" : "役曰" + name;
            return "与" + CountryWarOpponent(pWar, pAttacker) + "战，" + called + "，" + outcome;
        }
        return (name.Length == 0 ? "战" : name) + "罢，" + outcome;
    }

    private static string CountryWarOutcomeText(WarRecord pWar, bool pAttacker, int pCurrentYear)
    {
        string outcome = WarResultText(pWar, pAttacker, pCurrentYear) + "。";
        if (pWar.deadAttackers > 0 || pWar.deadDefenders > 0)
        {
            int ours = pAttacker ? pWar.deadAttackers : pWar.deadDefenders;
            int theirs = pAttacker ? pWar.deadDefenders : pWar.deadAttackers;
            outcome += "我折 " + ours + "，彼折 " + theirs + "。";
        }
        return outcome;
    }

    private static string CountryWarOpponent(WarRecord pWar, bool pAttacker)
    {
        string opponent = pAttacker ? pWar.defenderName : pWar.attackerName;
        return string.IsNullOrEmpty(opponent) ? "邻国" : opponent.Trim();
    }

    private static string CountryWarName(WarRecord pWar)
    {
        if (pWar == null || string.IsNullOrEmpty(pWar.name)) return string.Empty;
        return pWar.name.Trim();
    }

    private static void CollectCountryEvents(List<ChronicleLine> pLines,
                                              CountryHistoryReport pReport, ref int pOrder)
    {
        for (int i = 0; i < pReport.events.Count; i++)
        {
            CountryEvent item = pReport.events[i];
            if (item == null || item.year <= 0 || !IsCountryDetailEvent(item)) continue;
            // 开国/改朝由卷首与朝代节讲；得失城只在纪年留一条，不再另开大事节（CHRONICLE_STYLE 六）。
            bool city = item.kind == CountryEventKind.CityLost || item.kind == CountryEventKind.CityTaken;
            AddCountryLine(pLines, item.year, city ? RANK_CITY : RANK_EVENT, pOrder++,
                CountryEventText(item));
        }
    }

    private static void CollectCountryAbdications(List<ChronicleLine> pLines,
                                                   CountryHistoryReport pReport, ref int pOrder)
    {
        List<ReignRecord> records = pReport.reigns;
        for (int i = 0; i < records.Count; i++)
        {
            ReignRecord record = records[i];
            if (record == null) continue;

            int endYear = CountryReignEndYear(pReport, i);
            int year = record.deathYear > 0 ? record.deathYear : endYear;
            string leave = CountryAbdicationText(record, endYear, i == records.Count - 1, pReport);
            if (year <= 0 || leave.Length == 0) continue;

            string who = CountryKingText(pReport, record);
            if (who.Length == 0) who = "王";
            AddCountryLine(pLines, year, RANK_ABDICATION, pOrder++, who + leave);
        }
    }

    /// <summary>一任的收尾年：下一任即位年优先，其次亡国年，最后本年。</summary>
    private static int CountryReignEndYear(CountryHistoryReport pReport, int pIndex)
    {
        List<ReignRecord> records = pReport.reigns;
        if (pIndex + 1 < records.Count && records[pIndex + 1] != null && records[pIndex + 1].year > 0)
            return records[pIndex + 1].year;
        if (pReport.endedKnown && pReport.endedYear > 0) return pReport.endedYear;
        return pReport.currentYear;
    }

    /// <summary>
    /// 去位一句，不含行首年份（年表行首已有「第 N 年」）。
    /// 「今在位」与「去位失载」都没有可断的年，纪年里不占一行，否则会读成「第 N 年今在位」。
    /// </summary>
    private static string CountryAbdicationText(ReignRecord pRecord, int pEndYear, bool pLast,
                                                 CountryHistoryReport pReport)
    {
        if (pRecord.deathYear <= 0)
        {
            if (pLast && !pReport.endedKnown) return string.Empty;
            if (pEndYear <= 0) return string.Empty;
        }

        string body;
        if (pRecord.deathYear > 0)
        {
            string cause = ChronicleText.DeathCauseWord(pRecord.deathCause);
            if (cause.Length == 0) cause = "卒";

            // 「于某城」只接单字/短动词（崩、卒、遇弑、遇疫）；战殁与被害自带地点或方式，
            // 再补一个「于某城」会读成「于江州殁于阵」。
            bool placeable = cause == "崩" || cause == "卒" || cause == "薨"
                             || cause == "遇弑" || cause == "遇疫";
            string place = placeable && !string.IsNullOrEmpty(pRecord.deathCity)
                ? "于" + pRecord.deathCity
                : string.Empty;
            string age = pRecord.deathAge > 0 ? "，享年" + ChronicleText.Number(pRecord.deathAge) : string.Empty;
            // 「崩于亳」而不是「于亳崩」：地点跟在死法后，与 CHRONICLE_STYLE §四 的读法一致。
            body = cause + place + age;
        }
        else
        {
            body = "去位";
        }

        // 在位年数按去位/死亡那年算，含即位当年（与旧世系的「在位 N 年」一致）。
        int spanYear = pRecord.deathYear > 0 ? pRecord.deathYear : pEndYear;
        if (pRecord.year > 0 && spanYear >= pRecord.year)
            body += "，在位 " + (spanYear - pRecord.year + 1) + " 年";
        return body;
    }

    /// <summary>
    /// 时间线里的王号：庙号 + 帝号。帝号按即位当年的国号回退（WorldTitle 内部处理），
    /// 与旧世系同源，不另造一套称谓。
    /// </summary>
    private static string CountryKingText(CountryHistoryReport pReport, ReignRecord pRecord)
    {
        if (pRecord == null) return string.Empty;
        string country = CountryNameAt(pReport, pRecord.year);
        if (country == "无名之国") country = string.Empty;
        string title = ChronicleText.WorldTitle(pRecord.Regnal, country, pRecord.realm);
        if (string.IsNullOrEmpty(pRecord.temple)) return title;
        return pRecord.temple + title;
    }

    private static void AddCountryLine(List<ChronicleLine> pLines, int pYear, int pRank, int pOrder,
                                        string pText)
    {
        if (pYear <= 0 || string.IsNullOrEmpty(pText)) return;
        string body = pText.Trim();
        if (body.Length == 0) return;
        pLines.Add(new ChronicleLine { year = pYear, seq = 0, rank = pRank, order = pOrder, text = body });
    }

    /// <summary>即位来路：开国、复国、改朝、旁支、以某亲继位；没有记录就只写「继位」。</summary>
    private static string AccessionPhrase(ReignRecord pRecord)
    {
        if (pRecord.fromId < 0L) return "开国即位";
        if (pRecord.restored) return "复国";
        if (pRecord.accessionKind == AccessionKinds.DynastyFounded) return "改朝";
        if (pRecord.degree == (int)KinDegree.Collateral) return "以旁支入继";
        if (!string.IsNullOrEmpty(pRecord.relation))
            return "以" + BirthOrdinal(pRecord.relation) + "继位";
        return "继位";
    }

    /// <summary>「六子」补成「第六子」；「长子/次子」保持原样（D107/P2）。</summary>
    private static string BirthOrdinal(string pRelation)
    {
        string relation = (pRelation ?? string.Empty).Trim();
        if (relation.Length < 2) return relation;
        char tail = relation[relation.Length - 1];
        if (tail != '子' && tail != '女') return relation;
        char head = relation[0];
        return head >= '二' && head <= '十' ? "第" + relation : relation;
    }

    private static bool IsWarSide(List<long> pIds, long pMainId, long pKingdomId)
    {
        if (pMainId == pKingdomId) return true;
        if (pIds == null) return false;
        for (int i = 0; i < pIds.Count; i++) if (pIds[i] == pKingdomId) return true;
        return false;
    }

    private static ReignRecord ReignAtYear(List<ReignRecord> pReigns, int pYear)
    {
        if (pReigns == null || pYear <= 0) return null;
        ReignRecord best = null;
        for (int i = 0; i < pReigns.Count; i++)
        {
            ReignRecord record = pReigns[i];
            if (record == null || record.year <= 0 || record.year > pYear) continue;
            if (best == null || record.year >= best.year) best = record;
        }
        return best;
    }

    private static string WarResultText(WarRecord pWar, bool pAttackerSide, int pCurrentYear)
    {
        if (!pWar.ended)
        {
            int end = pWar.endYear > 0 ? pWar.endYear : pCurrentYear;
            return "至第 " + end + " 年未结";
        }
        switch (pWar.winner)
        {
            case LineageLedger.WAR_WINNER_ATTACKERS:
                return pAttackerSide ? "克之" : "王师败绩";
            case LineageLedger.WAR_WINNER_DEFENDERS:
                return pAttackerSide ? "王师败绩" : "克之";
            case LineageLedger.WAR_WINNER_PEACE:
            case LineageLedger.WAR_WINNER_NOBODY:
                return "罢兵";
            case LineageLedger.WAR_WINNER_MERGED:
                return "国并";
            default:
                return "胜负失载";
        }
    }

    private static void AppendCountryRelations(StringBuilder pText, bool pMarkdown,
                                                CountryHistoryReport pReport)
    {
        if (pReport.relations.Count == 0) return;

        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Relations);
        for (int i = 0; i < pReport.relations.Count; i++)
        {
            CountryRelation relation = pReport.relations[i];
            string name = string.IsNullOrEmpty(relation.name)
                ? "第 " + relation.kingdomId + " 国"
                : relation.name;
            string line = relation.kind == CountryEventKind.SplitFrom
                ? CountryYear(relation.year) + "，自" + name + "分出"
                : CountryYear(relation.year) + "，分出" + name;
            if (!relation.current) line += "，其后亡";
            AppendProse(pText, line + "。");
        }
        pText.Append('\n');
    }

    /// <summary>细节事件只收未被卷首/国号沿革/朝代/邦国关系收走的那些（开国、改朝、分裂、国除另有专节），避免同一条写两遍。</summary>
    private static bool IsCountryDetailEvent(CountryEvent pEvent)
    {
        return pEvent.kind != CountryEventKind.Founded
            && pEvent.kind != CountryEventKind.Renamed
            && pEvent.kind != CountryEventKind.DynastyChanged
            && pEvent.kind != CountryEventKind.SplitFrom
            && pEvent.kind != CountryEventKind.SplitOff
            && pEvent.kind != CountryEventKind.Ended;
    }

    private static string CountryEventText(CountryEvent pEvent)
    {
        if (pEvent.kind == CountryEventKind.CityLost)
        {
            string lost = "失" + OrFallback(pEvent.cityName, "某城");
            if (pEvent.relatedKingdomId >= 0L)
                lost += "于" + RelatedCountryName(pEvent.relatedKingdomId);
            return lost;
        }

        if (pEvent.kind == CountryEventKind.CityTaken)
        {
            string taken = "取" + OrFallback(pEvent.cityName, "某城");
            if (pEvent.relatedKingdomId >= 0L)
                taken = "自" + RelatedCountryName(pEvent.relatedKingdomId) + taken;
            return taken;
        }

        if (pEvent.kind == CountryEventKind.Note)
            return OrFallback(pEvent.note, "附记失载");

        string detail = pEvent.newName ?? string.Empty;
        if (!string.IsNullOrEmpty(pEvent.note))
            detail = detail.Length == 0 ? pEvent.note : detail + "，" + pEvent.note;

        string kind = CountryHistoryReport.KindText(pEvent.kind);
        return detail.Length == 0 ? kind : kind + "，" + detail;
    }

    private static string RelatedCountryName(long pKingdomId)
    {
        CountryRecord related;
        if (LineageLedger.TryGetCountry(pKingdomId, out related) && related != null)
        {
            string name = related.Name();
            if (!string.IsNullOrEmpty(name)) return name;
        }
        return "第 " + pKingdomId + " 国";
    }

    private static void AppendCountrySummary(StringBuilder pText, bool pMarkdown,
                                              CountryHistoryReport pReport)
    {
        if (pReport.events.Count == 0 && pReport.reigns.Count == 0) return;

        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Power);
        // 逐战表存在时按「役」计；旧档按胜败和合计，不再把 start/outcome 两条事件当两场战争。
        int warCount = pReport.warRecords != null && pReport.warRecords.Count > 0
            ? pReport.warRecords.Count
            : pReport.warWon + pReport.warLost + pReport.warPeace;
        if (warCount > 0)
        {
            AppendProse(pText, "凡战 " + warCount + " 役，胜 " + pReport.warWon
                + "，败 " + pReport.warLost + "，和 " + pReport.warPeace + "。");
        }
        else
        {
            AppendProse(pText, "终其一世，未记战事。");
        }

        if (pReport.deadOurs > 0 || pReport.deadTheirs > 0)
            AppendProse(pText, "我折 " + pReport.deadOurs + "，彼折 " + pReport.deadTheirs + "。");

        ReignRecord first = FirstReign(pReport);
        ReignRecord last = LastReign(pReport);
        if (first != null && first.statsKnown && last != null && last.statsKnown)
        {
            AppendProse(pText, "城由 " + first.reignCities + " 至 " + last.endCities
                + "，民由 " + first.reignPopulation + " 至 " + last.endPopulation + "。");
        }
        else
        {
            AppendProse(pText, "城民失载。");
        }
        pText.Append('\n');
    }

    private static ReignRecord FirstReign(CountryHistoryReport pReport)
    {
        for (int i = 0; i < pReport.reigns.Count; i++)
            if (pReport.reigns[i] != null) return pReport.reigns[i];
        return null;
    }

    private static ReignRecord LastReign(CountryHistoryReport pReport)
    {
        for (int i = pReport.reigns.Count - 1; i >= 0; i--)
            if (pReport.reigns[i] != null) return pReport.reigns[i];
        return null;
    }

    // ── 国史行：阿拉伯年份，与卷首一致 ─────────────────────────────

    private static string CountryYear(int pYear)
    {
        return pYear > 0 ? "第 " + pYear + " 年" : "是年";
    }

    private static void AppendCountryLine(StringBuilder pText, int pYear, string pBody)
    {
        string body = string.IsNullOrEmpty(pBody) ? "事失载。" : pBody.Trim();
        if (body.Length > 0 && body[body.Length - 1] != '。') body += "。";
        AppendProse(pText, CountryYear(pYear) + "，" + body);
    }

    private static void AppendProse(StringBuilder pText, string pLine)
    {
        if (string.IsNullOrEmpty(pLine)) return;
        pText.Append("　　").Append(pLine).Append('\n');
    }

    private static string MissingCountryText(long pKingdomId)
    {
        return "未找到第 " + pKingdomId + " 国的国史：或许它还未曾留下记录。";
    }

    // ── 排版主体 ──────────────────────────────────────────────────

    private static string Build(KingdomLedger pLedger, bool pMarkdown)
    {
        StringBuilder text = new StringBuilder(1024);
        string name = NameOf(pLedger);

        if (pMarkdown) text.Append("# 《").Append(name).Append("》本纪\n\n");
        else text.Append("《").Append(name).Append("》本纪\n\n");

        // 亡国本纪不能拿「今天」当讫年：取国家档案冻结的 endedYear（D107/P1）。
        // 存续中的国家仍以当前年为讫年。
        int endYear = Date.getCurrentYear();
        bool ended = false;
        CountryRecord country;
        if (pLedger != null && LineageLedger.TryGetCountry(pLedger.kingdomId, out country)
            && country != null && country.HasEnded() && country.EndedYear() > 0)
        {
            endYear = country.EndedYear();
            ended = true;
        }

        AppendPreamble(text, pMarkdown, pLedger, endYear, ended);
        AppendReigns(text, pMarkdown, pLedger, endYear, ended);
        AppendChronicle(text, pMarkdown, pLedger);
        AppendLineage(text, pMarkdown, pLedger);
        return text.ToString();
    }

    /// <summary>卷首统计：国名、国号、起讫、在位人数、战事、终值疆域。</summary>
    private static void AppendPreamble(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger,
                                        int pEndYear, bool pEnded)
    {
        List<ReignRecord> records = Records(pLedger);
        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Preamble);
        List<DynastyEpoch> epochs = DynastyEpochs.Build(pLedger);
        DynastyEpoch current = epochs.Count > 0 ? epochs[epochs.Count - 1] : null;

        AppendItem(pText, pMarkdown, "国名：" + NameOf(pLedger));
        AppendItem(pText, pMarkdown, "国号：" + OrFallback(LastRealm(records), "失载"));
        AppendItem(pText, pMarkdown, "历朝：" + (epochs.Count == 0 ? "失载" : epochs.Count + " 朝"));
        AppendItem(pText, pMarkdown, (pEnded ? "末朝：" : "本朝：") + (current == null
            ? "失载"
            : current.realm + "（第 " + current.startYear + " 年起，主 " + current.Rulers + " 人）"));
        AppendItem(pText, pMarkdown, "起讫：" + SpanText(records, pEndYear));
        AppendItem(pText, pMarkdown, "在位：" + records.Count + " 人");
        AppendItem(pText, pMarkdown, "战事：" + TallyText(records));
        AppendItem(pText, pMarkdown, "终域：" + FinalTerritory(records));
        pText.Append('\n');
    }

    /// <summary>每任一卷：名讳、名号、庙谥、在位年数、疆域与战事、该任编年。</summary>
    private static void AppendReigns(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger,
                                     int pEndYear, bool pEnded)
    {
        List<ReignRecord> records = Records(pLedger);
        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Kings);

        if (records.Count == 0)
        {
            AppendItem(pText, pMarkdown, "未有本纪可考。");
            pText.Append('\n');
            return;
        }

        List<DynastyEpoch> epochs = DynastyEpochs.Build(pLedger);
        int epoch_index = 0;
        int ordinal = 0;
        for (int i = 0; i < records.Count; i++)
        {
            ReignRecord record = records[i];
            if (record == null) continue;

            while (epoch_index < epochs.Count && i >= epochs[epoch_index].end) epoch_index++;
            DynastyEpoch epoch = epoch_index < epochs.Count ? epochs[epoch_index] : null;
            if (epoch != null && i == epoch.start)
            {
                ordinal = 0;
                string epochState = epoch.current ? (pEnded ? "末朝" : "本朝") : "前朝";
                AppendItem(pText, pMarkdown, "—— " + epochState
                    + "　" + epoch.realm + "（第 " + epoch.startYear + " 年起）——");
            }

            ordinal++;
            AppendHeading(pText, pMarkdown, 3, "第" + ChronicleEvents.CountText(ordinal) + "任　" + NameOf(record.toName));
            AppendItem(pText, pMarkdown, "名讳：" + NameOf(record.toName));
            AppendItem(pText, pMarkdown, "名号：" + OrFallback(record.Title, "名号失载"));
            AppendItem(pText, pMarkdown, "庙号：" + OrFallback(record.temple, "无庙号"));
            AppendItem(pText, pMarkdown, "王号：" + KingTitle(record, NameOf(pLedger)));
            AppendItem(pText, pMarkdown, "在位：" + ReignYears(records, i, pEndYear));
            AppendItem(pText, pMarkdown, "疆域：" + TerritoryText(record));
            AppendItem(pText, pMarkdown, "战事：" + WarText(record));
            AppendEvents(pText, pMarkdown, record, EndYear(records, i, pEndYear));
            pText.Append('\n');
        }
    }

    /// <summary>编年：把各国……不，把历王名下的事件并到一条时间轴上，同年按账本里的先后。</summary>
    private static void AppendChronicle(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger)
    {
        List<ReignRecord> records = Records(pLedger);
        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Annals);

        List<ChronicleLine> lines = CollectEvents(records);
        if (lines.Count == 0)
        {
            AppendItem(pText, pMarkdown, "未有编年可考。");
            pText.Append('\n');
            return;
        }

        // List.Sort 不稳定：比较器给了（年, seq, 记录序, 事件序）全序，同年同 seq 的两条也能定先后。
        lines.Sort(CompareChronicle);
        for (int i = 0; i < lines.Count; i++)
        {
            // 卷二是一条跨任的绝对时间轴，统一用绝对纪年；年号纪年留给每任卷内。
            AppendDatedLine(pText, pMarkdown, lines[i].year, lines[i].text);
        }
        pText.Append('\n');
    }

    /// <summary>附卷：世系表。只看账本已有的证据，缺什么写什么失载，不替史书编故事。</summary>
    private static void AppendLineage(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger)
    {
        List<ReignRecord> records = Records(pLedger);
        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Genealogy);

        ReignRecord founder = FirstRecord(records);
        if (founder == null)
        {
            AppendItem(pText, pMarkdown, "未有世系可考。");
            pText.Append('\n');
            return;
        }

        string yearText = founder.year > 0 ? "（第 " + founder.year + " 年）" : "（元年失载）";
        AppendItem(pText, pMarkdown, "开国：" + NameOf(founder.toName) + yearText);

        for (int i = 1; i < records.Count; i++)
        {
            ReignRecord record = records[i];
            if (record == null) continue;
            AppendItem(pText, pMarkdown, LineageText(record));
        }
        pText.Append('\n');
    }

    /// <summary>一行世系：旧主传新主、关系词、亲疏与世次，末尾补复辟/夺位/篡位/绝嗣的史笔。</summary>
    private static string LineageText(ReignRecord pRecord)
    {
        StringBuilder line = new StringBuilder(64);
        line.Append(NameOf(pRecord.fromName)).Append("传").Append(NameOf(pRecord.toName));
        line.Append('　').Append(OrFallback(pRecord.relation, "关系失载"));
        line.Append("，").Append(DegreeText(pRecord.degree));
        line.Append("，").Append(pRecord.generationKnown
            ? "第" + ChronicleEvents.CountText(Math.Max(1, pRecord.dynastyGeneration)) + "世"
            : "谱系失载");
        return line.Append(MarkerText(pRecord)).ToString();
    }

    /// <summary>
    /// 绝嗣的史笔。账本没有单列「绝嗣」布尔，只留了继位档位（tier）。
    /// 依 LineageRuleCore 的档位定义：tier 3 = 本国城主入继（族内已无人），tier 8 = 父系绝嗣后立女，
    /// 两者都算「绝嗣立后」，据档位补一笔；其余档位不妄断。
    /// </summary>
    private static string MarkerText(ReignRecord pRecord)
    {
        List<string> marks = new List<string>();
        if (pRecord.restored) marks.Add("复辟");
        if (pRecord.degree == (int)KinDegree.Ancestor) marks.Add("夺位");
        else if (pRecord.accessionKind == AccessionKinds.DynastyFounded)
        {
            // 亲疏栏已写「改朝」时不重复；异姓但非改朝的才补「改朝」。
            if (pRecord.degree != (int)KinDegree.Unrelated) marks.Add("改朝");
        }
        else if (pRecord.degree == (int)KinDegree.Unrelated) marks.Add("篡位");
        if (IsExtinctionEntry(pRecord)) marks.Add("绝嗣");
        if (!pRecord.generationKnown) marks.Add("谱系失载");
        if (marks.Count == 0) return string.Empty;
        // 史笔用逗号承接，去掉机械的「｜」；亲疏栏已写「改朝」时不重复（D107/P2）。
        return "，" + string.Join("，", marks.ToArray());
    }

    private static bool IsExtinctionEntry(ReignRecord pRecord)
    {
        string tier = (pRecord.tier ?? string.Empty).Trim();
        return tier == "3" || tier == "8";
    }

    private static string DegreeText(int pDegree)
    {
        if (pDegree == (int)KinDegree.Direct) return "直系";
        if (pDegree == (int)KinDegree.Sibling) return "同辈";
        if (pDegree == (int)KinDegree.Collateral) return "旁支";
        if (pDegree == (int)KinDegree.Ancestor) return "长辈";
        if (pDegree == (int)KinDegree.Unrelated) return "改朝";
        return "亲疏失载";
    }

    // ── 该任编年 ──────────────────────────────────────────────────

    private static void AppendEvents(StringBuilder pText, bool pMarkdown, ReignRecord pRecord, int pEndYear)
    {
        List<ReignEvent> events = ReignEvent.SortedCopy(pRecord.events);
        if (events.Count == 0)
        {
            AppendItem(pText, pMarkdown, "是年无大事。");
            return;
        }
        for (int i = 0; i < events.Count; i++)
        {
            AppendEraDatedLine(pText, pMarkdown, pRecord.era, events[i].year, pRecord.year, pEndYear,
                events[i].text);
        }
    }

    /// <summary>下一任即位年就是本任的结束年；末任算到当前年。</summary>
    private static int EndYear(List<ReignRecord> pRecords, int pIndex, int pEndYear)
    {
        if (pRecords == null || pIndex < 0 || pIndex >= pRecords.Count) return 0;

        int start = pRecords[pIndex].year;
        int end = pEndYear;
        if (pIndex + 1 < pRecords.Count) end = pRecords[pIndex + 1].year;
        return end > start ? end : start;
    }

    private static void AppendEraDatedLine(StringBuilder pText, bool pMarkdown, string pEra,
                                           int pYear, int pStartYear, int pEndYear, string pBody)
    {
        int displayYear = pEndYear > pStartYear && pYear >= pEndYear ? pEndYear - 1 : pYear;
        string prefix = pStartYear > 0
            ? ChronicleText.EraYear(pEra, displayYear, pStartYear)
            : (pYear > 0 ? ChronicleEvents.YearText(pYear) : "是年");

        string body = string.IsNullOrEmpty(pBody) ? "事失载。" : pBody;
        if (pMarkdown) pText.Append(prefix).Append('，').Append(body).Append('\n');
        else pText.Append("　　").Append(prefix).Append('，').Append(body).Append('\n');
    }

    private static void AppendDatedLine(StringBuilder pText, bool pMarkdown, int pYear, string pBody)
    {
        string prefix = pYear > 0 ? ChronicleEvents.YearText(pYear) : "是年";
        string body = string.IsNullOrEmpty(pBody) ? "事失载。" : pBody;
        if (pMarkdown) pText.Append(prefix).Append('，').Append(body).Append('\n');
        else pText.Append("　　").Append(prefix).Append('，').Append(body).Append('\n');
    }

    // ── 编年合并 ──────────────────────────────────────────────────

    private sealed class ChronicleLine
    {
        public int year;
        public int seq;
        public int rank;
        public int order;
        public string text = string.Empty;
    }

    private static List<ChronicleLine> CollectEvents(List<ReignRecord> pRecords)
    {
        List<ChronicleLine> lines = new List<ChronicleLine>();
        for (int i = 0; i < pRecords.Count; i++)
        {
            ReignRecord record = pRecords[i];
            if (record == null || record.events == null) continue;
            for (int k = 0; k < record.events.Count; k++)
            {
                ReignEvent entry = record.events[k];
                if (entry == null) continue;
                lines.Add(new ChronicleLine
                {
                    year = entry.year,
                    seq = record.seq,
                    rank = i,
                    order = k,
                    text = entry.text
                });
            }
        }
        return lines;
    }

    private static int CompareChronicle(ChronicleLine pLeft, ChronicleLine pRight)
    {
        int result = pLeft.year.CompareTo(pRight.year);
        if (result != 0) return result;
        result = pLeft.seq.CompareTo(pRight.seq);
        if (result != 0) return result;
        result = pLeft.rank.CompareTo(pRight.rank);
        if (result != 0) return result;
        return pLeft.order.CompareTo(pRight.order);
    }

    // ── 统计与文本 ────────────────────────────────────────────────

    private static List<ReignRecord> Records(KingdomLedger pLedger)
    {
        if (pLedger == null || pLedger.records == null) return EmptyRecords;
        return pLedger.records;
    }

    private static ReignRecord FirstRecord(List<ReignRecord> pRecords)
    {
        for (int i = 0; i < pRecords.Count; i++)
        {
            if (pRecords[i] != null) return pRecords[i];
        }
        return null;
    }

    private static string NameOf(KingdomLedger pLedger)
    {
        if (pLedger == null || string.IsNullOrEmpty(pLedger.name)) return "无名之国";
        string name = pLedger.name.Trim();
        return name.Length == 0 ? "无名之国" : name;
    }

    private static string NameOf(string pName)
    {
        if (string.IsNullOrEmpty(pName)) return "（名讳失载）";
        string name = pName.Trim();
        return name.Length == 0 ? "（名讳失载）" : name;
    }

    private static string OrFallback(string pValue, string pFallback)
    {
        if (string.IsNullOrEmpty(pValue)) return pFallback;
        string value = pValue.Trim();
        return value.Length == 0 ? pFallback : value;
    }

    /// <summary>
    /// 本纪「王号」信息位：有 Regnal 用 Regnal；未定谥的亡王/未亡王按体例回退
    /// 「国名 + 王」，不写「王号未定」占位（D107/P2）。国史世系用同一套回退。
    /// </summary>
    private static string KingTitle(ReignRecord pRecord, string pCountryName)
    {
        if (pRecord == null) return "王号未定";
        if (!string.IsNullOrEmpty(pRecord.Regnal)) return pRecord.Regnal.Trim();
        // 没有谥号的亡王退回「国号 + 王」，不是「国名 + 王」：秦国 → 秦王，不写「秦国王」。
        string title = ChronicleText.WorldTitle(string.Empty, pCountryName, pRecord.realm);
        return title.Length == 0 ? "王号未定" : title;
    }

    private static string LastRealm(List<ReignRecord> pRecords)
    {
        for (int i = pRecords.Count - 1; i >= 0; i--)
        {
            ReignRecord record = pRecords[i];
            if (record != null && !string.IsNullOrEmpty(record.realm)) return record.realm.Trim();
        }
        return string.Empty;
    }

    private static string SpanText(List<ReignRecord> pRecords, int pEndYear)
    {
        if (pRecords.Count == 0) return "未有记录";

        int start = 0;
        int end = 0;
        bool first = true;
        for (int i = 0; i < pRecords.Count; i++)
        {
            ReignRecord record = pRecords[i];
            if (record == null) continue;
            if (first)
            {
                start = record.year;
                end = record.year;
                first = false;
            }
            else
            {
                if (record.year < start) start = record.year;
                if (record.year > end) end = record.year;
            }
        }
        if (first) return "未有记录";

        // 讫年由调用方给：存续国=今年，亡国=国家档案冻结的 endedYear（D107/P1）。
        if (pEndYear > end) end = pEndYear;
        return "第 " + start + " 年 — 第 " + end + " 年";
    }

    private static string TallyText(List<ReignRecord> pRecords)
    {
        int won = 0;
        int lost = 0;
        int peace = 0;
        for (int i = 0; i < pRecords.Count; i++)
        {
            ReignRecord record = pRecords[i];
            if (record == null || !record.statsKnown) continue;
            won += record.warWon;
            lost += record.warLost;
            peace += record.warPeace;
        }
        if (won + lost + peace == 0) return "未有战事";
        return "胜 " + won + "，败 " + lost + "，和 " + peace;
    }

    private static string FinalTerritory(List<ReignRecord> pRecords)
    {
        for (int i = pRecords.Count - 1; i >= 0; i--)
        {
            ReignRecord record = pRecords[i];
            if (record == null || !record.statsKnown) continue;
            return "城 " + record.endCities + " 座，民 " + record.endPopulation + " 口";
        }
        return "疆域失载";
    }

    /// <summary>在位年数。末任算到今年：账本不知道谁是今上，但「今年」它知道。</summary>
    private static string ReignYears(List<ReignRecord> pRecords, int pIndex, int pEndYear)
    {
        ReignRecord record = pRecords[pIndex];
        int from = record.year;
        int to = pEndYear;
        for (int i = pIndex + 1; i < pRecords.Count; i++)
        {
            if (pRecords[i] == null) continue;
            to = pRecords[i].year;
            break;
        }
        if (to < from) to = from;

        // 含头尾，与国史世系同一口径：第 1 年至第 29 年记 29 年（D107/P1）。
        int span = to - from + 1;
        if (span <= 0) return "不足一年（第 " + from + " 年即位）";
        return span + " 年（第 " + from + " 年 — 第 " + to + " 年）";
    }

    private static string TerritoryText(ReignRecord pRecord)
    {
        if (!pRecord.statsKnown) return "失载（旧档无载）";
        return "城由 " + pRecord.reignCities + " 至 " + pRecord.endCities
               + "，民由 " + pRecord.reignPopulation + " 至 " + pRecord.endPopulation;
    }

    private static string WarText(ReignRecord pRecord)
    {
        if (!pRecord.statsKnown) return "失载（旧档无载）";
        if (pRecord.warWon + pRecord.warLost + pRecord.warPeace == 0) return "未有战事";
        return "胜 " + pRecord.warWon + "，败 " + pRecord.warLost + "，和 " + pRecord.warPeace
               + "；我折 " + pRecord.deadOurs + "，彼折 " + pRecord.deadTheirs;
    }

    private static string MissingText(long pKingdomId)
    {
        return "未找到第 " + pKingdomId + " 国的本纪：或许它还未曾留下记录。";
    }

    // ── 行文小工具 ────────────────────────────────────────────────

    /// <summary>卷题。Markdown 用 # 分级，纯文本只写题名——记事本里「#」是噪音。</summary>
    private static void AppendHeading(StringBuilder pText, bool pMarkdown, int pLevel, string pTitle)
    {
        if (pMarkdown)
        {
            for (int i = 0; i < pLevel; i++) pText.Append('#');
            pText.Append(' ').Append(pTitle).Append('\n').Append('\n');
        }
        else
        {
            pText.Append(pTitle).Append('\n');
        }
    }

    private static void AppendItem(StringBuilder pText, bool pMarkdown, string pLine)
    {
        if (pMarkdown) pText.Append("- ").Append(pLine).Append('\n');
        else pText.Append('　').Append(pLine).Append('\n');
    }
}
