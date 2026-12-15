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
    internal static string BuildPlainText(KingdomLedger pLedger, int pCasualtyFactor = 1)
    {
        return Build(pLedger, false, pCasualtyFactor);
    }

    /// <summary>Markdown 本纪。给会渲染的地方用：标题分卷、每任一段。</summary>
    internal static string BuildMarkdown(KingdomLedger pLedger)
    {
        return Build(pLedger, true);
    }

    /// <summary>按国 id 取账本再排纯文本；账本没记过这个国家时给一句提示，不抛异常。</summary>
    internal static string BuildPlainText(long pKingdomId, int pCasualtyFactor = 1)
    {
        KingdomLedger ledger = Find(pKingdomId);
        return ledger == null ? MissingText(pKingdomId) : Build(ledger, false, pCasualtyFactor);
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
            string text;
            int saved = ChronicleScale.Push(ChronicleScale.ExportFactor);
            try { text = Build(ledger, pMarkdown, ChronicleScale.ExportFactor); }
            finally { ChronicleScale.Pop(saved); }
            return ExportCenter.Write(ExportCenter.Kind.Chronicle, file, text, out pPath) != null;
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
    internal static string BuildCountryHistory(long pKingdomId, bool pMarkdown, int pPolityIndex,
                                               int pCasualtyFactor = 1)
    {
        int[] ignored;
        return BuildCountryHistory(pKingdomId, pMarkdown, pPolityIndex, out ignored, pCasualtyFactor);
    }

    /// <summary>
    /// 同上的导出全文，另给出每一行是纪事还是数据（0 = 纪事，2 = 任期数据，3 = 战事数据）。
    /// 阅读窗按这份结构排版，不去数行首的全角空格——缩进只是给纯文本导出看的版式，不是数据通道。
    /// </summary>
    internal static string BuildCountryHistory(long pKingdomId, bool pMarkdown, int pPolityIndex,
                                               out int[] pDetailByLine, int pCasualtyFactor = 1)
    {
        Dictionary<int, int> ignoredJumps;
        return BuildCountryHistory(pKingdomId, pMarkdown, pPolityIndex, out pDetailByLine,
            out ignoredJumps, pCasualtyFactor);
    }

    /// <summary>
    /// 同上的导出全文，另输出每一行对应的跳转朝次（行号 → polityIndex，供国史窗把「国号沿革」与「朝代」行
    /// 直接渲染为可点击石条，严禁 UI 层用正则反解析正文）。
    /// </summary>
    internal static string BuildCountryHistory(long pKingdomId, bool pMarkdown, int pPolityIndex,
                                               out int[] pDetailByLine,
                                               out Dictionary<int, int> pPolityJumpByLine,
                                               int pCasualtyFactor = 1)
    {
        pDetailByLine = null;
        pPolityJumpByLine = new Dictionary<int, int>();
        CountryHistoryReport report = CountryHistoryReport.Build(pKingdomId, Date.getCurrentYear(),
            pPolityIndex);
        if (!HasCountry(report)) return MissingCountryText(pKingdomId);

        string name = string.IsNullOrEmpty(report.polityName)
            ? (string.IsNullOrEmpty(report.lastName) ? report.firstName : report.lastName)
            : report.polityName;
        if (!string.IsNullOrEmpty(report.restorationHistoricalName)) name = report.restorationHistoricalName;
        if (string.IsNullOrEmpty(name)) name = "第 " + pKingdomId + " 国";
        if (report.polityCount > 1 && report.polityIndex > 0)
            name = name + "（第 " + report.polityIndex + " 朝）";

        StringBuilder text = new StringBuilder(1024);
        // 标题后缀与章节名同源：阅读窗口判书名行也引 ChronicleSections，两处不再各写一份字面量。
        if (pMarkdown)
            text.Append("# 《").Append(name).Append("》").Append(ChronicleSections.TitleSuffix).Append("\n\n");
        else text.Append("《").Append(name).Append("》").Append(ChronicleSections.TitleSuffix).Append("\n\n");

        AppendCountryPreamble(text, pMarkdown, report);
        AppendFoundingAndMilitaryAccounts(text, report);
        AppendCountryRestoration(text, pMarkdown, report);
        AppendCountryNames(text, pMarkdown, report, pPolityJumpByLine);
        AppendCountryDynasties(text, pMarkdown, report, pPolityJumpByLine);
        List<KeyValuePair<int, int>> detailRows = new List<KeyValuePair<int, int>>();
        AppendCountryTimeline(text, pMarkdown, report, detailRows);
        AppendCountryRelations(text, pMarkdown, report);
        AppendCountrySummary(text, pMarkdown, report, pCasualtyFactor > 0 ? pCasualtyFactor : 1);
        pDetailByLine = DetailByLine(text.ToString(), detailRows);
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

            PolityView view = index > 0 && index <= polities.Count ? polities[index - 1] : null;
            string name = view == null
                ? record.Name()
                : (string.IsNullOrEmpty(view.dynastyName) ? view.name : view.dynastyName);
            string reign = polities.Count > 1 && index > 0 ? "（第" + index + "朝）" : string.Empty;

            string file = ExportCenter.FileName("国史_" + (name ?? string.Empty) + reign,
                Date.getCurrentYear(), pMarkdown ? "md" : "txt");
            string text;
            int saved = ChronicleScale.Push(ChronicleScale.ExportFactor);
            try { text = BuildCountryHistory(pKingdomId, pMarkdown, pPolityIndex, ChronicleScale.ExportFactor); }
            finally { ChronicleScale.Pop(saved); }
            return ExportCenter.Write(ExportCenter.Kind.History, file, text, out pPath) != null;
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

    private static void AppendFoundingAndMilitaryAccounts(StringBuilder text, CountryHistoryReport report)
    {
        if (!string.IsNullOrEmpty(report.foundingKinshipText))
            AppendProse(text, report.foundingKinshipText);
        foreach (string account in report.militarySuccessionTexts)
            AppendProse(text, account);
    }

    private static void AppendCountryPreamble(StringBuilder pText, bool pMarkdown,
                                              CountryHistoryReport pReport)
    {
        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Preamble);

        string name = CountryName(pReport);
        // 初号只认账本里的开国名；旧档缺名时写失载，不拿现国名冒充（11.16 历史事实边界）。
        string firstName = (pReport.firstName ?? string.Empty).Trim();
        string opening = firstName.Length == 0
            ? "初号失载"
            : "初号" + ChronicleText.Quoted(RealmName.Derive(firstName));
        if (!string.IsNullOrEmpty(pReport.restorationStatus))
            opening = "初称" + ChronicleText.Quoted(firstName) + "，" + pReport.restorationIdentityText;
        string founding;
        if (pReport.restoration != null && pReport.restorationYear > 0)
            founding = ChronicleEvents.YearText(pReport.restorationYear) + "起兵";
        else if (pReport.foundedKnown && pReport.foundedYear > 0)
            // 立国来源（v19，CountryOrigins）：开国那一年就写明怎么来的。旧档没有这个字段，
            // 写「来源失载」，不拿「受封建国」冒充（原版没有封建，这句话一直是错的）。
            founding = pReport.polityIndex > 1
                ? ChronicleEvents.YearText(pReport.foundedYear) + "立朝"
                : ChronicleEvents.YearText(pReport.foundedYear) + CountryOrigins.Text(pReport.origin);
        else if (pReport.firstSeenYear > 0)
            founding = "始见于" + ChronicleEvents.YearText(pReport.firstSeenYear) + "，建国年失载";
        else
            founding = "始见失载";
        if (pReport.polityIndex > 1 && pReport.foundedKnown && pReport.foundedYear > 0
            && !string.IsNullOrEmpty(pReport.prevPolityRealm)
            && !string.IsNullOrEmpty(pReport.foundingCause)
            && string.IsNullOrEmpty(pReport.restorationStatus))
        {
            string handoff = NewDynastyOpeningText(pReport.foundingCause, pReport.prevPolityRealm);
            if (!string.IsNullOrEmpty(handoff))
            {
                AppendProse(pText, ChronicleText.Quoted(name) + "者，世元"
                    + ChronicleEvents.YearText(pReport.foundedYear) + handoff + "，" + opening + "。");
            }
            else
            {
                AppendProse(pText, "《" + name + "》者，" + founding + "，" + opening + "。");
            }
        }
        else
        {
            // 初号只称国号：国名带「王朝」时「初号魏王朝」一句两个通名（§四 A4）。
            AppendProse(pText, "《" + name + "》者，" + founding + "，" + opening + "。");
        }

        string rulers = pReport.RulerCount > 0
            ? "传" + ChronicleEvents.CountText(pReport.RulerCount) + "主" : "世系失载";
        string span = pReport.SpanYears > 0
            ? "凡" + ChronicleEvents.CountText(pReport.SpanYears) + "年" : "国祚失载";
        AppendProse(pText, rulers + "，" + span + "。");

        if (pReport.endedKnown && pReport.endedYear > 0)
        {
            string handoffEnd = PolityHandoffEndText(pReport);
            if (!string.IsNullOrEmpty(handoffEnd))
            {
                AppendProse(pText, handoffEnd);
            }
            else
            {
                string end = ChronicleEvents.YearText(pReport.endedYear) + "，";
                string causeText = RemovalCauseEndText(pReport);
                if (!string.IsNullOrEmpty(causeText))
                {
                    end += causeText;
                }
                else if (string.IsNullOrEmpty(pReport.endKind) && !pReport.endStatsKnown)
                {
                    end += "终局失载";
                }
                else
                {
                    end += EndKindText(pReport.endKind);
                    string note = EndNote(pReport);
                    if (!string.IsNullOrEmpty(note)) end += "，" + note;
                }
                // 末王并入终结句：原来单起一行「末王 X。」既不成句，也在存续国里没有意义（§四 C3）。
                string lastKing = LastKingText(pReport);
                if (!string.IsNullOrEmpty(lastKing) && lastKing != "失载") end += "，末王" + lastKing;
                if (pReport.endStatsKnown)
                    // 量词不可省：只写「城 0，民 0」不成句，也不合《文风》§五的「城 N 座，民 N 口」。
                    // 民数走 ReignStatsText.Item，导出时才会带上史书虚数倍率；城数是实数，不受影响。
                    end += "，城 " + pReport.endCities + " 座，" + ReignStatsText.Item("民", "口", pReport.endPopulation);
                AppendProse(pText, end + "。");
            }
        }
        else
        {
            AppendProse(pText, "今存。");
        }

        pText.Append('\n');
    }

    private static string NewDynastyOpeningText(string pFoundingCause, string pPrevRealm)
    {
        string prev = ChronicleText.Quoted(pPrevRealm);
        if (pFoundingCause == DynastyFoundingCause.CoupUsurpation) return "篡" + prev + "而立";
        if (pFoundingCause == DynastyFoundingCause.LordSuccession) return "承" + prev + "绝嗣代立而兴";
        if (pFoundingCause == DynastyFoundingCause.SageSuccession) return "承" + prev + "国人推立而兴";
        if (pFoundingCause == DynastyFoundingCause.PartitionSuccession) return "承" + prev + "国裂承统而兴";
        if (pFoundingCause == DynastyFoundingCause.RestorationWithdrawal) return "承" + prev + "改立而兴";
        return string.Empty;
    }

    private static string PolityHandoffEndText(CountryHistoryReport pReport)
    {
        if (pReport == null || string.IsNullOrEmpty(pReport.endedByName)) return string.Empty;
        if (pReport.endKind != CountryEndKind.Usurped && pReport.endKind != CountryEndKind.DynastyFall)
            return string.Empty;

        string nextClause = string.IsNullOrEmpty(pReport.endedNextRealm)
            ? string.Empty
            : "，改国号曰" + ChronicleText.Quoted(pReport.endedNextRealm);
        string lastKing = LastKingText(pReport);
        string kingClause = !string.IsNullOrEmpty(lastKing) && lastKing != "失载"
            ? "，末王" + lastKing + "终"
            : string.Empty;

        if (pReport.endKind == CountryEndKind.Usurped)
        {
            return "世元" + ChronicleEvents.YearText(pReport.endedYear) + "，强臣"
                + pReport.endedByName + "称兵篡国" + nextClause + kingClause + "。";
        }

        // 查找后一朝 foundingCause，以区分领主代立 / 择贤 / 断统承统 / 撤称改立
        string nextCause = string.Empty;
        for (int i = 0; i < pReport.polities.Count; i++)
        {
            PolityView item = pReport.polities[i];
            if (item != null && item.index == pReport.polityIndex + 1)
            {
                nextCause = item.foundingCause ?? string.Empty;
                break;
            }
        }
        string body;
        if (nextCause == DynastyFoundingCause.SageSuccession)
            body = "久无嗣君，国人共推贤者" + pReport.endedByName + "而立";
        else if (nextCause == DynastyFoundingCause.PartitionSuccession)
            body = "久无君而国裂，" + pReport.endedByName + "据土承统";
        else if (nextCause == DynastyFoundingCause.RestorationWithdrawal)
            body = pReport.endedByName + "去复国之号，改立新朝";
        else
            body = "绝嗣无后，诸城共推领主" + pReport.endedByName + "代立";

        return "世元" + ChronicleEvents.YearText(pReport.endedYear) + "，"
            + body + nextClause + kingClause + "。";
    }

    private static string RemovalCauseEndText(CountryHistoryReport pReport)
    {
        if (pReport == null || pReport.endKind != CountryEndKind.Removed) return string.Empty;
        if (pReport.endCause == CountryRemovalCause.Conquered && !string.IsNullOrEmpty(pReport.endRelatedKingdomName))
            return "为" + pReport.endRelatedKingdomName + "所灭";
        if (pReport.endCause == CountryRemovalCause.Annexed)
            return "绝嗣无主，百姓举城归附"
                + (string.IsNullOrEmpty(pReport.endRelatedKingdomName) ? "邻国" : pReport.endRelatedKingdomName)
                + "，国遂除";
        if (pReport.endCause == CountryRemovalCause.Partitioned)
            return "久无君，王纲解纽，诸城各自自立，国遂除";
        if (pReport.endCause == CountryRemovalCause.Disaster)
            return "罹灾而亡";
        return string.Empty;
    }

    /// <summary>国史卷首用的国名：所览政体的国名优先，其次最后记录名，否则首见名。</summary>
    private static string CountryName(CountryHistoryReport pReport)
    {
        if (!string.IsNullOrEmpty(pReport.polityName)) return pReport.polityName;
        string name = string.IsNullOrEmpty(pReport.lastName) ? pReport.firstName : pReport.lastName;
        return string.IsNullOrEmpty(name) ? "无名之国" : name;
    }

    /// <summary>接统独立成段，各段国祚和君任仍据原国原朝；中断年不计作在位。</summary>
    private static void AppendCountryRestoration(StringBuilder pText, bool pMarkdown,
                                                  CountryHistoryReport pReport)
    {
        if (string.IsNullOrEmpty(pReport.restorationStatus)) return;
        bool confirmed = pReport.restorationStatus == RestorationStatus.Confirmed;
        string heading = confirmed ? ChronicleSections.Restoration
            : pReport.restorationStatus == RestorationStatus.Peace ? ChronicleSections.RestorationPeace
            : pReport.restorationStatus == RestorationStatus.Failed || pReport.restorationStatus == RestorationStatus.Withdrawn
                ? ChronicleSections.RestorationFailed : ChronicleSections.RestorationClaim;
        AppendHeading(pText, pMarkdown, 2, heading);
        string claimant = string.IsNullOrEmpty(pReport.restorationClaimantName)
            ? "首领失载，宗室" : "首领" + pReport.restorationClaimantName;
        string source = string.IsNullOrEmpty(pReport.restorationSourceName)
            ? "故朝" : pReport.restorationSourceName;
        string origin = string.IsNullOrEmpty(pReport.restorationOriginName)
            ? string.Empty : "于" + pReport.restorationOriginName;
        AppendProse(pText, ChronicleEvents.YearText(pReport.restorationYear) + "，"
            + claimant + origin + "起兵，奉" + source + "故统。" + pReport.restorationPurposeText);
        AppendProse(pText, pReport.restorationIdentityText);
        foreach (ReignRecord reign in pReport.reigns)
            if (reign != null && reign.dynastyIndex == pReport.polityIndex && reign.restorationRole == "继领")
                AppendProse(pText, (reign.year > 0 ? ChronicleEvents.YearText(reign.year) : "继领年失载")
                    + "，" + NameOf(reign.toName) + "继领义军。");
        if (!confirmed)
        {
            if (pReport.restorationStatus == RestorationStatus.Failed)
                AppendProse(pText, ChronicleEvents.YearText(pReport.restorationResolvedYear) + "，复国未成，故统不续。");
            else if (pReport.restorationStatus == RestorationStatus.Withdrawn)
                AppendProse(pText, ChronicleEvents.YearText(pReport.restorationResolvedYear) + "，" + pReport.restorationWithdrawalText + "。");
            else if (pReport.restorationStatus == RestorationStatus.Peace)
                AppendProse(pText, ChronicleEvents.YearText(pReport.restorationResolvedYear) + "，" + ChronicleEvents.RestorationPeaceText + "。");
            pText.Append('\n');
            return;
        }
        if (pReport.restorationStages.Count == 0)
        {
            if (pReport.restoration != null) AppendProse(pText, pReport.restoration.DatedText());
            AppendProse(pText, "接统前段失载，兴次不考。");
        }
        for (int i = 0; i < pReport.restorationStages.Count; i++)
        {
            RestorationStage stage = pReport.restorationStages[i];
            PolityView polity = stage.polity;
            string ordinal = i == 0 ? "初兴" : ChronicleEvents.CountText(i + 1) + "兴";
            AppendProse(pText, ordinal + "，" + (string.IsNullOrEmpty(stage.historicalName) ? polity.name : stage.historicalName) + "，"
                + CountryHistoryReport.SpanText(polity, pReport.currentYear) + "。");
            if (polity.restoration != null)
                AppendProse(pText, polity.restoration.DatedText());
            if (!string.IsNullOrEmpty(stage.honorText))
                AppendProse(pText, (stage.honorYear > 0 ? ChronicleEvents.YearText(stage.honorYear) : "追尊年失载")
                    + "，" + stage.honorText);
            if (i > 0)
            {
                PolityView previous = pReport.restorationStages[i - 1].polity;
                int start = previous.endedYear + 1;
                int end = polity.foundedYear - 1;
                if (previous.endedKnown && previous.endedYear >= 0 && polity.foundedYear > 0 && end >= start)
                    AppendProse(pText, ChronicleEvents.YearText(start) + "至"
                        + ChronicleEvents.YearText(end) + "，国统中断。");
            }
            // 本段君主已在下文，前段君主任期独立列出；不把异国同朝次并入当前世系。
            if (i == pReport.restorationStages.Count - 1) continue;
            if (stage.reigns.Count == 0) AppendProse(pText, "前段君任失载。");
            foreach (ReignRecord reign in stage.reigns)
            {
                string who = NameOf(reign.toName);
                string span = reign.year > 0 ? ChronicleEvents.YearText(reign.year) : "起年失载";
                int end = reign.reignEndYear > 0 ? reign.reignEndYear : polity.endedYear;
                if (end > 0) span += "至" + ChronicleEvents.YearText(end);
                AppendProse(pText, who + "在位，" + span + "。");
            }
        }
        pText.Append('\n');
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
                // 亡国只有一种说法（§四 B4）：旧档里「原版移除」「国除」「社稷倾」都是同一件事，显示时收成「亡」，不动落盘数据。
                if (note == "原版移除" || note == "国祚告终" || note == "国除" || note == "社稷倾")
                    return string.Empty;   // 与 EndKindText 的「亡」重复，附记让位
                return note;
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
        // 亡国只有一种说法「亡」（§四 B4）；改朝不是亡国，另算。
        if (pKind == CountryEndKind.Removed) return "亡";
        if (pKind == CountryEndKind.DynastyFall) return "改朝";
        if (pKind == CountryEndKind.Usurped) return "被篡";
        return string.IsNullOrEmpty(pKind) ? "亡" : pKind;
    }

    private static void AppendCountryNames(StringBuilder pText, bool pMarkdown,
                                            CountryHistoryReport pReport,
                                            Dictionary<int, int> pPolityJumpByLine)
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

            string span = polity.foundedYear > 0 ? ChronicleEvents.YearText(polity.foundedYear) + "起" : "起年失载";
            if (polity.endedYear > 0 && polity.endedYear != polity.foundedYear)
                span += "至" + ChronicleEvents.YearText(polity.endedYear);
            else if (!polity.endedKnown)
                span += "至今";

            string dynasty = string.IsNullOrEmpty(polity.dynastyName)
                ? string.Empty
                : "，朝代名" + polity.dynastyName;
            if (pPolityJumpByLine != null && polity.index > 0)
                pPolityJumpByLine[LineIndex(pText)] = polity.index;
            AppendProse(pText, "第" + ChronicleEvents.CountText(polity.index) + "朝" + dynasty +
                "，国号" + RealmQuoted(realm) + "，国名" + name + "，" + span
                + "（" + CountryNameSpanYears(polity, pReport.currentYear) + "）。");
            foreach (CountryEvent item in pReport.events)
            {
                if (item == null || item.kind != CountryEventKind.HeavenlyRealm || item.dynastyIndex != polity.index) continue;
                AppendProse(pText, ChronicleEvents.YearText(item.year) + "，天赐国号" + RealmQuoted(item.newName) + "。");
            }
        }
        pText.Append('\n');
    }

    private static string CountryNameSpanYears(PolityView pPolity, int pCurrentYear)
    {
        bool founded = pPolity.foundedYear > 0;
        // 始见年属于整个国家，只能作为首朝的起年下限。
        int start = founded ? pPolity.foundedYear : pPolity.index == 1 ? pPolity.firstSeenYear : -1;
        int end = pPolity.endedKnown ? pPolity.endedYear : pCurrentYear;
        if (start <= 0 || end < start) return "国祚失载";

        string years = ChronicleEvents.CountText(CountryHistoryReport.InclusiveYears(start, end)) + "年";
        return founded ? "国祚" + years : "国祚至少" + years;
    }

    private static void AppendCountryDynasties(StringBuilder pText, bool pMarkdown,
                                                CountryHistoryReport pReport,
                                                Dictionary<int, int> pPolityJumpByLine)
    {
        if (pReport.epochs.Count == 0) return;

        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Dynasties);
        for (int i = 0; i < pReport.epochs.Count; i++)
        {
            DynastyEpoch epoch = pReport.epochs[i];
            string state = epoch.current ? (pReport.endedKnown ? "末朝" : "本朝") : "前朝";
            string start = epoch.startYear > 0 ? "自" + ChronicleEvents.YearText(epoch.startYear) + "起" : "起年失载";
            string dynasty = string.IsNullOrEmpty(epoch.dynastyName)
                ? string.Empty
                : "，朝代名" + epoch.dynastyName;
            if (pPolityJumpByLine != null && epoch.index > 0)
                pPolityJumpByLine[LineIndex(pText)] = epoch.index;
            AppendProse(pText, "第" + ChronicleEvents.CountText(epoch.index) + "朝" + dynasty + "，国号" + RealmQuoted(epoch.realm)
                + "，" + start + "，" + (epoch.Rulers > 0 ? "存录 " + epoch.Rulers + " 主" : "王任失载") + "，" + state + "。");
        }
        pText.Append('\n');
    }

    /// <summary>
    /// 国史纪年：即位、开战、收场、去位落在同一根绝对年时间轴上（CHRONICLE_STYLE 八：行=年）。
    /// 只列四类时刻；得失城与备注不进纪年（v1.37 用户裁决），所以不再从 CountryEvent 取行。
    /// 卷首讲国祚、国号沿革讲改名、朝代讲朝次，这里只写逐年发生的四类事。
    /// </summary>
    private static void AppendCountryTimeline(StringBuilder pText, bool pMarkdown,
                                               CountryHistoryReport pReport,
                                               List<KeyValuePair<int, int>> pDetailRows)
    {
        List<ChronicleLine> lines = new List<ChronicleLine>();
        int order = 0;
        foreach (RestorationStage stage in pReport.restorationStages)
        {
            if (stage.polity.kingdomId == pReport.kingdomId && stage.polity.index == pReport.polityIndex) continue;
            CountryHistoryReport preceding = CountryHistoryReport.Build(stage.polity.kingdomId,
                pReport.currentYear, stage.polity.index);
            CollectCountryAccessions(lines, preceding, ref order);
            CollectImperialHonors(lines, preceding, ref order);
            CollectCountryWars(lines, preceding, ref order);
            CollectCountryAbdications(lines, preceding, ref order);
        }
        CollectCountryAccessions(lines, pReport, ref order);
        CollectImperialHonors(lines, pReport, ref order);
        CollectCountryWars(lines, pReport, ref order);
        CollectCountryAbdications(lines, pReport, ref order);
        if (lines.Count == 0) return;

        // 正文纪年列即位（元年）、去位/崩、开战、收场；谥议附注按授谥年排序。
        // 得失城与备注不再逐年进纪年——它们与战事那两条讲的是同一件事，逐年列会把时间轴淹掉。
        // 全序交给 CompareChronicle（year→seq→rank→order），不裸按字段排，同键才不会被排乱。
        lines.Sort(CompareChronicle);

        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Timeline);
        for (int i = 0; i < lines.Count; i++)
            AppendCountryLine(pText, lines[i].year, lines[i].text, lines[i].detail, pDetailRows);
        pText.Append('\n');
    }

    /// <summary>当前已写正文的行数，也就是下一行的下标。</summary>
    private static int LineIndex(StringBuilder pText)
    {
        int count = 0;
        for (int i = 0; i < pText.Length; i++) if (pText[i] == '\n') count++;
        return count;
    }

    /// <summary>行号 → 级别；行号按落笔前已写的换行数算，与最终 split 的下标一致。</summary>
    private static int[] DetailByLine(string pText, List<KeyValuePair<int, int>> pRows)
    {
        int count = string.IsNullOrEmpty(pText) ? 0 : 1;
        for (int i = 0; i < (pText == null ? 0 : pText.Length); i++) if (pText[i] == '\n') count++;
        int[] result = new int[count];
        if (pRows == null) return result;
        for (int i = 0; i < pRows.Count; i++)
        {
            int line = pRows[i].Key;
            if (line >= 0 && line < result.Length) result[line] = pRows[i].Value;
        }
        return result;
    }

    // 同一年的先后（CHRONICLE_STYLE 三）：先按「这事归哪一任」，再按「任内的阶段」。
    // 键是 (年, 任序, 相位, 写入序)。任序小的是先王，先王的卒自然排在新王的即位之前；
    // 而同一个人同一年即位又崩，任序相同，相位让即位在前——这才是「先立后崩」。
    // 不用全局「卒一律在前」：那样遇到「本年即位、本年崩」就写成先崩后立，读起来是人死而复立。
    private const int RANK_ACCESSION = 0;
    private const int RANK_WAR_START = 1;
    private const int RANK_WAR_END = 4;
    private const int RANK_ABDICATION = 8;
    private const int RANK_DEATH = 9;

    private static void CollectCountryAccessions(List<ChronicleLine> pLines,
                                                  CountryHistoryReport pReport, ref int pOrder)
    {
        for (int i = 0; i < pReport.reigns.Count; i++)
        {
            ReignRecord record = pReport.reigns[i];
            if (record == null || record.year <= 0
                || (pReport.polityIndex > 0 && record.dynastyIndex != pReport.polityIndex)) continue;

            string who = string.IsNullOrEmpty(record.restorationRole) ? CountryKingText(pReport, record) : string.Empty;
            string name = (record.toName ?? string.Empty).Trim();
            if (name.Length > 0 && !who.Contains(name)) who += name;
            if (who.Length == 0) who = "王";
            string era = string.IsNullOrEmpty(record.EffectiveEra) || record.eraStartYear >= 0 ? string.Empty : "，改元" + record.EffectiveEra;
            string phrase = i == 0 ? AccessionPhrase(record, pReport.foundingCause) : AccessionPhrase(record);
            AddCountryLine(pLines, record.year, i, RANK_ACCESSION, pOrder++,
                who + phrase + era, AccessionData(record), DETAIL_REIGN);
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
            if (record == null || record.events == null || record.dynastyIndex != pReport.polityIndex) continue;
            for (int k = 0; k < record.events.Count; k++)
            {
                ReignEvent entry = record.events[k];
                if (entry == null || entry.kind != ReignEvent.WAR || entry.year <= 0) continue;
                AddCountryLine(pLines, entry.year, i, RANK_WAR_START, pOrder++, entry.text);
            }
        }
    }

    private static void CollectImperialHonors(List<ChronicleLine> pLines, CountryHistoryReport pReport, ref int pOrder)
    {
        foreach (CountryEvent item in pReport.events)
        {
            if (item == null || item.kind != CountryEventKind.ImperialHonorGranted || item.year <= 0
                || string.IsNullOrWhiteSpace(item.note)) continue;
            int reignIndex = item.imperialClaimantReignId >= 0
                ? ReignIndexOfId(pReport.reigns, item.imperialClaimantReignId) : -1;
            if (reignIndex < 0) reignIndex = ReignIndexOfYear(pReport.reigns, item.year);
            AddCountryLine(pLines, item.year, reignIndex < 0 ? 0 : reignIndex, RANK_ACCESSION + 1,
                pOrder++, item.note.Trim());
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

        WarParticipantRecord participant = pWar.ParticipantOf(pReport.kingdomId);
        bool dated = participant != null && participant.joinedYear > 0
            || !pWar.startUnknown && pWar.startYear > 0;
        int start = participant != null && participant.joinedYear > 0 ? participant.joinedYear : pWar.startYear;
        bool finished = participant != null ? participant.settled && participant.endYear > 0
            : pWar.ended && pWar.endYear > 0;
        int end = participant != null ? participant.endYear : pWar.endYear;
        // 开战那条归在开战年在位的那一任名下（D114 的战功归因口径），收场那条归收场年那一任。
        int startReign = participant != null && participant.reignId >= 0L
            ? ReignIndexOfId(pReport.reigns, participant.reignId) : -1;
        if (startReign < 0) startReign = ReignIndexOfYear(pReport.reigns, start);
        int endReign = ReignIndexOfYear(pReport.reigns, end);
        if (dated && finished && end == start)
        {
            // 同年起讫合成一条叙事，数据行仍是两条：开战的双方国力在前提，结案的折损与得失在后。
            AddCountryLine(pLines, start, startReign, RANK_WAR_START, pOrder,
                CountryWarStartText(pReport, pWar, attacker, true), WarStartData(pWar, attacker), DETAIL_WAR);
            AddDetailLine(pLines, start, startReign, RANK_WAR_START, pOrder, WarEndData(pWar, attacker),
                DETAIL_WAR);
            pOrder++;
            return;
        }

        if (dated)
            AddCountryLine(pLines, start, startReign, RANK_WAR_START, pOrder++,
                CountryWarStartText(pReport, pWar, attacker, false), WarStartData(pWar, attacker), DETAIL_WAR);
        if (finished)
            AddCountryLine(pLines, end, endReign, RANK_WAR_END, pOrder++,
                CountryWarEndText(pReport, pWar, attacker), WarEndData(pWar, attacker), DETAIL_WAR);
    }

    private static string CountryWarStartText(CountryHistoryReport pReport, WarRecord pWar,
                                              bool pAttacker, bool pIncludeOutcome)
    {
        string opponent = CountryWarOpponent(pWar, pAttacker);
        string name = CountryWarName(pWar);
        // 与结年条同一口径（CHRONICLE_STYLE §3.4）：战名缺载就写「役名失载」，不整段吞掉。
        string called = name.Length == 0 ? "，役名失载" : "，役曰" + ChronicleText.Quoted(name);

        // 只有主攻/发动国能写「某某伐 X」；后加入的盟友写「与 X 战」，不冒领发动者。
        bool mainAttacker = pWar.attackerKingdomId == pReport.kingdomId
            || (pWar.starterKingdomId >= 0L && pWar.starterKingdomId == pReport.kingdomId);
        WarParticipantRecord participant = pWar.ParticipantOf(pReport.kingdomId);
        if (participant != null && participant.reignId >= 0L)
            mainAttacker = pWar.starterKingdomId >= 0L && pWar.starterKingdomId == pReport.kingdomId;
        ReignRecord king = participant != null
            ? pReport.reigns.Find(item => item != null && item.reignId == participant.reignId)
            : ReignAtYear(pReport.reigns, pWar.startYear);
        string kingName = king != null ? (king.toName ?? string.Empty).Trim() : string.Empty;

        // 同一场战争在国史与大事两处渲染，种子只看账本里的国 id / 开战年 / 对手，
        // 所以重开窗口、反复导出都得到同一句（§零.4）。
        int seed = ChronicleText.StableSeed(pReport.kingdomId, 0L,
            pWar.startYear > 0 ? pWar.startYear : pReport.currentYear, "war_start|" + opponent);

        string line;
        if (kingName.Length == 0)
        {
            // 开战年在位的王不可考：不猜谁先动手，也不拿现任王顶替。
            line = ChronicleText.Pick(seed,
                "发动者失载，与" + opponent + "战" + called,
                "发动者失载，与" + opponent + "交兵" + called);
        }
        else if (pAttacker && mainAttacker)
        {
            line = ChronicleText.Pick(seed,
                kingName + "伐" + opponent + called,
                kingName + "兴师伐" + opponent + called,
                kingName + "举兵伐" + opponent + called);
        }
        else if (pAttacker)
        {
            line = ChronicleText.Pick(seed,
                kingName + "与" + opponent + "战" + called,
                kingName + "与" + opponent + "交兵" + called);
        }
        else
        {
            line = ChronicleText.Pick(seed,
                opponent + "来伐" + called + "，" + kingName + "御之",
                opponent + "举兵来侵" + called + "，" + kingName + "御之",
                opponent + "入寇" + called + "，" + kingName + "御之");
        }

        if (pIncludeOutcome) line += "，" + CountryWarOutcomeText(pWar, pAttacker, pReport.currentYear, pReport.kingdomId);
        // 与全史同口径：未收场的战事在开战条就标出来，不留给读者一个悬空的役名。
        else if (!pWar.ended) line += "，" + ChronicleText.WarUnsettled;
        return line;
    }

    private static string CountryWarEndText(CountryHistoryReport pReport, WarRecord pWar,
                                             bool pAttacker)
    {
        string name = CountryWarName(pWar);
        WarParticipantRecord participant = pWar.ParticipantOf(pReport.kingdomId);
        string outcome = CountryWarOutcomeText(pWar, pAttacker, pReport.currentYear, pReport.kingdomId);
        int endYear = participant != null && participant.endYear > 0 ? participant.endYear : pWar.endYear;
        outcome = WithPosthumousWarNote(outcome, PosthumousWarNote(pReport, pWar, endYear));
        if (pWar.startUnknown || pWar.startYear <= 0)
        {
            // 开战年失载：结局条得自带对手，否则孤零零一句「某役罢」不知与谁战。
            string called = name.Length == 0 ? "役名失载" : "役曰" + ChronicleText.Quoted(name);
            return "与" + CountryWarOpponent(pWar, pAttacker) + "战，" + called + "，" + outcome;
        }

        int seed = ChronicleText.StableSeed(pReport.kingdomId, 0L,
            endYear > 0 ? endYear : pReport.currentYear, "war_end|" + name);
        string subject = name.Length == 0 ? "战" : ChronicleText.Quoted(name);
        return ChronicleText.Pick(seed,
            subject + "罢，" + outcome,
            subject + "解，" + outcome,
            subject + "息，" + outcome);
    }

    /// <summary>
    /// 身后结案：战事按 D114 挂在开战年那一任名下，收场却落在该任结束年之后。
    /// 收场条若只写「某役罢，克之」，读者会把它读成收场年在位者的战果；
    /// 补一笔时点（「先王身后乃结」），与开战条点名的先王对齐。
    /// 只给同国的开战任加注；开战任失载或仍在位时不注。
    /// </summary>
    private static string PosthumousWarNote(CountryHistoryReport pReport, WarRecord pWar, int pEndYear)
    {
        if (pReport == null || pWar == null || pEndYear <= 0) return string.Empty;
        if (pReport.reigns == null) return string.Empty;
        WarParticipantRecord participant = pWar.ParticipantOf(pReport.kingdomId);
        if (participant == null || !participant.settled || participant.reignId < 0L) return string.Empty;
        ReignRecord record = pReport.reigns.Find(item => item != null && item.reignId == participant.reignId);
        if (record == null || record.reignEndYear <= 0 || pEndYear <= record.reignEndYear) return string.Empty;
        return ReignTitling.DiedInOffice(record) ? "，先王身后乃结" : "，先王去位后乃结";
    }

    /// <summary>把身后注插在句号之前；未结的收场句（不带句号）直接接。</summary>
    private static string WithPosthumousWarNote(string pOutcome, string pNote)
    {
        if (string.IsNullOrEmpty(pNote)) return pOutcome;
        string outcome = pOutcome ?? string.Empty;
        if (outcome.EndsWith("。", StringComparison.Ordinal))
            return outcome.Substring(0, outcome.Length - 1) + pNote + "。";
        return outcome + pNote;
    }

    private static string CountryWarOutcomeText(WarRecord pWar, bool pAttacker, int pCurrentYear, long pKingdomId)
    {
        WarParticipantRecord participant = pWar.ParticipantOf(pKingdomId);
        string result = participant == null ? WarResultText(pWar, pAttacker, pCurrentYear)
            : !participant.settled ? "至" + ChronicleEvents.YearText(pCurrentYear) + "未结"
            // 胜要分攻守：在攻写「克」，在守写「却敌」——守方打赢写「克之」，克的是谁？（§四 A1）
            : participant.outcome == LineageLedger.WAR_WON ? (pAttacker ? "克之" : "却敌")
            : participant.outcome == LineageLedger.WAR_LOST ? "我师败绩"
            : participant.outcome == LineageLedger.WAR_PEACE ? "罢兵" : "胜负失载";
        // 陷都在事句里点名（「我师败绩，都城营丘陷」），不带数字、不另起一条。
        // 折损搬去数据行（宪法 10.8.17）：叙事句只讲胜负，数字另起一行。
        // 一句里既说「克之」又报伤亡，读起来是战报，不是本纪。
        return result + WarCapitalFallText(pWar, pAttacker) + "。";
    }

    /// <summary>
    /// 本役陷都：我方失都写「都城X陷」，对方失都写「彼都城X陷」；两侧都失就都写出来。
    /// 只写都名，不写陷落年份——句子本身在收场年下，年份由纪年行担着。
    /// </summary>
    private static string WarCapitalFallText(WarRecord pWar, bool pAttacker)
    {
        string ours = pAttacker ? pWar.attackerCapitalLost : pWar.defenderCapitalLost;
        string theirs = pAttacker ? pWar.defenderCapitalLost : pWar.attackerCapitalLost;
        string text = string.Empty;
        if (!string.IsNullOrEmpty(ours)) text += "，都城" + ours.Trim() + "陷";
        if (!string.IsNullOrEmpty(theirs)) text += "，彼都城" + theirs.Trim() + "陷";
        return text;
    }

    /// <summary>国号值加「」隔断单字国号（「任」「齐」紧邻动词易误读）；失载不包引号。</summary>
    private static string RealmQuoted(string pRealm)
    {
        string realm = (pRealm ?? string.Empty).Trim();
        return realm.Length == 0 ? "失载" : ChronicleText.Quoted(realm);
    }

    private static string CountryWarOpponent(WarRecord pWar, bool pAttacker)
    {
        string opponent = pAttacker ? pWar.defenderName : pWar.attackerName;
        return string.IsNullOrEmpty(opponent) ? "邻国" : opponent.Trim();
    }

    /// <summary>
    /// 战名。账本里的战名多数来自原版词库（「陈留保卫战」「虎牢起义」），这些自带地名或事件，
    /// 照原样用；但「明王朝讨伐」这类只有发动方、没有对象的名字读不通——战役叫「讨伐」，
    /// 讨伐谁？（§四 A3）缺宾语的补成「A 伐 B」，两方取国号。
    /// </summary>
    internal static string CountryWarName(WarRecord pWar)
    {
        if (pWar == null || string.IsNullOrEmpty(pWar.name)) return string.Empty;
        string name = pWar.name.Trim();
        if (!NeedsWarObject(name)) return name;

        string attacker = RealmName.FromName(pWar.attackerName ?? string.Empty);
        string defender = RealmName.FromName(pWar.defenderName ?? string.Empty);
        // 缺一方就保留原名：宁可用原版叫法，也不造「明伐」这种半个名字。
        if (attacker.Length == 0 || defender.Length == 0) return name;
        return attacker + "伐" + defender;
    }

    /// <summary>只有动作没有对象的战名。原版词库按「某国＋讨伐」拼名时会出现。</summary>
    private static bool NeedsWarObject(string pName)
    {
        return pName.EndsWith("讨伐", StringComparison.Ordinal)
            || pName.EndsWith("征伐", StringComparison.Ordinal)
            || pName.EndsWith("征讨", StringComparison.Ordinal)
            || pName.EndsWith("问罪", StringComparison.Ordinal);
    }

    private static void CollectCountryAbdications(List<ChronicleLine> pLines,
                                                   CountryHistoryReport pReport, ref int pOrder)
    {
        List<ReignRecord> records = pReport.reigns;
        for (int i = 0; i < records.Count; i++)
        {
            ReignRecord record = records[i];
            if (record == null) continue;
            int endYear = record.reignEndYear;
            string who = CountryKingText(pReport, record);
            if (!string.IsNullOrEmpty(record.toName) && !who.Contains(record.toName)) who += record.toName;
            if (who.Length == 0) who = "王";
            if (endYear > 0 && record.endKind != ReignEndKind.Death)
            {
                string leave = ChronicleText.DepartureSentence(who, record.toId, endYear, record.endKind == ReignEndKind.Deposed, record.endKind);
                int years = ChronicleText.ReignYears(record.year, endYear);
                if (years > 0)
                    leave = leave.TrimEnd('。') + "，在位" + ChronicleEvents.CountText(years) + "年。";
                AddCountryLine(pLines, endYear, i, RANK_ABDICATION, pOrder++, leave, AbdicationData(record), DETAIL_REIGN);
            }
            if (record.deathYear > 0)
            {
                string death = record.deathNarrative;
                if (string.IsNullOrEmpty(death)) death = ChronicleText.DeathSentence(who, string.Empty,
                    new DeathFact { cause = record.deathCause, foe = record.deathFoe },
                    record.deathCity, record.deathAge, 0);
                if (record.endKind == ReignEndKind.Death)
                {
                    int years = ChronicleText.ReignYears(record.year, endYear);
                    if (years > 0)
                        death = death.TrimEnd('。') + "，在位"
                                + ChronicleEvents.CountText(years) + "年。";
                }
                // 崩就是这一任的交割；已去位者不重复写数据（一个任期只有一个末日快照）。
                AddCountryLine(pLines, record.deathYear, i, RANK_DEATH, pOrder++, death,
                    record.endKind == ReignEndKind.Death ? AbdicationData(record) : null, DETAIL_REIGN);
            }
            string discussion = ChronicleText.Posthumous(LineageReport.PosthumousReason(record));
            if (discussion.Length > 0)
                AddDetailLine(pLines, !string.IsNullOrEmpty(record.revisedPosthumous) && record.revisedPosthumousYear > 0
                    ? record.revisedPosthumousYear : record.deathYear > 0 ? record.deathYear : record.year,
                    i, RANK_DEATH, pOrder++, discussion, DETAIL_REIGN);
        }
    }

    /// <summary>
    /// 时间线里的王号：只用「国号 + 谥号 + 王」。庙号单独成列，不拼进王号——
    /// 诸侯王制没有「太祖夏荒王」这种混合称谓，也避免恶谥与祖号挤在同一行。
    /// </summary>
    private static string CountryKingText(CountryHistoryReport pReport, ReignRecord pRecord)
    {
        if (pRecord == null) return string.Empty;
        if (pRecord.IsRebelLeader) return pRecord.restorationRole;
        string country = CountryNameAt(pReport, pRecord.year);
        if (country == "无名之国") country = string.Empty;
        return ChronicleText.WorldTitle(pRecord.Regnal, country, pRecord.realm, pRecord.ImperialTitle);
    }

    /// <summary>任期数据行的级别：编年里的一条记事，紧跟它那句叙事。</summary>
    private const int DETAIL_REIGN = 2;

    /// <summary>战事数据行的级别：那条战事的注，同样紧跟它那句叙事。</summary>
    private const int DETAIL_WAR = 3;

    /// <summary>
    /// 记一条纪年。pReignSeq 是这条事归在哪一任名下（pReport.reigns 的下标），
    /// 排序时先比年、再比任序、最后比相位，理由见上面那组 RANK 常量的注释。
    /// </summary>
    private static void AddCountryLine(List<ChronicleLine> pLines, int pYear, int pReignSeq, int pRank,
                                        int pOrder, string pText)
    {
        AddCountryLine(pLines, pYear, pReignSeq, pRank, pOrder, pText, null, 0);
    }

    /// <summary>
    /// 一条纪事，带它自己的数据行（可为空）。数据行与叙事行同年、同任、同相位、同写入序，
    /// 只靠 detail 级别排在后面——所以「城由几座到几座」永远贴着它解释的那句话，不会漂到别的年份下。
    /// </summary>
    private static void AddCountryLine(List<ChronicleLine> pLines, int pYear, int pReignSeq, int pRank,
                                        int pOrder, string pText, string pDetail, int pLevel)
    {
        if (pYear <= 0 || string.IsNullOrEmpty(pText)) return;
        string body = pText.Trim();
        if (body.Length == 0) return;
        pLines.Add(new ChronicleLine { year = pYear, seq = pReignSeq, rank = pRank, order = pOrder, text = body });
        AddDetailLine(pLines, pYear, pReignSeq, pRank, pOrder, pDetail, pLevel);
    }

    /// <summary>只加一条数据行的场合（如同年起讫的第二行、结案的折损行），不改年、不占写入序。</summary>
    private static void AddDetailLine(List<ChronicleLine> pLines, int pYear, int pReignSeq, int pRank,
                                       int pOrder, string pDetail, int pLevel)
    {
        string detail = (pDetail ?? string.Empty).Trim();
        if (pYear <= 0 || detail.Length == 0 || pLevel <= 0) return;
        pLines.Add(new ChronicleLine
        {
            year = pYear, seq = pReignSeq, rank = pRank, order = pOrder, text = detail, detail = pLevel
        });
    }

    /// <summary>即位年的国势：城、疆、民、兵、都。缺载项整项不写，五项全缺就整行不出。</summary>
    private static string AccessionData(ReignRecord pRecord)
    {
        if (pRecord == null || !pRecord.statsKnown) return null;
        return ReignStatsText.Snapshot(pRecord.reignCities, pRecord.reignLand, pRecord.reignPopulation,
            pRecord.reignTroops, pRecord.reignCapital);
    }

    /// <summary>卸任年的国势：末值加对即位值的括号（+ 增 / − 减 / ±0）。</summary>
    private static string AbdicationData(ReignRecord pRecord)
    {
        if (pRecord == null || !pRecord.statsKnown) return null;
        return ReignStatsText.SnapshotDelta(pRecord.reignCities, pRecord.endCities,
            pRecord.reignLand, pRecord.endLand,
            pRecord.reignPopulation, pRecord.endPopulation,
            pRecord.reignTroops, pRecord.endTroops,
            string.IsNullOrEmpty(pRecord.endCapital) ? pRecord.reignCapital : pRecord.endCapital);
    }

    /// <summary>开战年的双方国力：我兵/城/疆；彼兵/城/疆。任一方读不出就整行不出。</summary>
    private static string WarStartData(WarRecord pWar, bool pAttacker)
    {
        if (pWar == null) return null;
        return ReignStatsText.WarStart(
            pAttacker ? pWar.attackerStartTroops : pWar.defenderStartTroops,
            pAttacker ? pWar.attackerStartCities : pWar.defenderStartCities,
            pAttacker ? pWar.attackerStartLand : pWar.defenderStartLand,
            pAttacker ? pWar.defenderStartTroops : pWar.attackerStartTroops,
            pAttacker ? pWar.defenderStartCities : pWar.attackerStartCities,
            pAttacker ? pWar.defenderStartLand : pWar.attackerStartLand);
    }

    /// <summary>
    /// 结案年的折损与得失。我方的得 = 我方末值 − 初值，我方的失 = 敌方初值 − 末值；
    /// 折损为 0 的项不写（零不是史料），全都无据时整行不出。
    /// </summary>
    private static string WarEndData(WarRecord pWar, bool pAttacker)
    {
        if (pWar == null) return null;
        return ReignStatsText.WarEnd(
            pAttacker ? pWar.deadAttackers : pWar.deadDefenders,
            pAttacker ? pWar.deadDefenders : pWar.deadAttackers,
            pAttacker ? pWar.attackerStartCities : pWar.defenderStartCities,
            pAttacker ? pWar.attackerEndCities : pWar.defenderEndCities,
            pAttacker ? pWar.attackerStartLand : pWar.defenderStartLand,
            pAttacker ? pWar.attackerEndLand : pWar.defenderEndLand,
            pAttacker ? pWar.defenderStartCities : pWar.attackerStartCities,
            pAttacker ? pWar.defenderEndCities : pWar.attackerEndCities,
            pAttacker ? pWar.defenderStartLand : pWar.attackerStartLand,
            pAttacker ? pWar.defenderEndLand : pWar.attackerEndLand);
    }
    /// <summary>某任在账本里的序号；找不到返回 -1。</summary>
    private static int ReignIndexOf(List<ReignRecord> pReigns, ReignRecord pRecord)
    {
        if (pReigns == null || pRecord == null) return -1;
        for (int i = 0; i < pReigns.Count; i++)
        {
            if (ReferenceEquals(pReigns[i], pRecord)) return i;
        }
        return -1;
    }

    /// <summary>某年在位的那一任的序号；那年之后才即位的前任不算，取起始年不大于该年的最后一任。</summary>
    private static int ReignIndexOfYear(List<ReignRecord> pReigns, int pYear)
    {
        ReignRecord record = ReignAtYear(pReigns, pYear);
        int index = ReignIndexOf(pReigns, record);
        return index < 0 ? 0 : index;
    }

    /// <summary>按 reignId 找任序；找不到返回 -1。</summary>
    private static int ReignIndexOfId(List<ReignRecord> pReigns, long pReignId)
    {
        if (pReigns == null) return -1;
        for (int i = 0; i < pReigns.Count; i++)
        {
            ReignRecord record = pReigns[i];
            if (record != null && record.reignId == pReignId) return i;
        }
        return -1;
    }

    /// <summary>即位来路：开国、复辟、改朝、旁支、以某亲继位；没有记录就只写「继位」。</summary>
    internal static string AccessionPhrase(ReignRecord pRecord)
    {
        return AccessionPhrase(pRecord, null);
    }

    /// <summary>结合本朝开朝成因细化即位来路（领主代立／择贤改朝／断统承统／夺位改朝／宗室夺位）。</summary>
    internal static string AccessionPhrase(ReignRecord pRecord, string pFoundingCause)
    {
        if (pRecord.accessionKind == AccessionKinds.CoupWithinDynasty) return "宗室夺位";
        if (pRecord.accessionKind == AccessionKinds.CoupFoundedDynasty) return "夺位改朝";
        if (pRecord.restorationRole == "首领") return "起兵领众";
        if (pRecord.restorationRole == "继领") return "继领义军";
        if (pRecord.restorationRole == "摄政") return "摄理义军";
        if (pRecord.fromId < 0L) return "开国即位";
        if (pRecord.restored) return "复辟";
        if (pRecord.accessionKind == AccessionKinds.Provisional) return "摄政";
        if (AccessionKinds.IsUsurpation(pRecord.accessionKind)) return "篡位";
        if (pRecord.accessionKind == AccessionKinds.DynastyFounded)
        {
            if (pFoundingCause == DynastyFoundingCause.LordSuccession) return "领主代立";
            if (pFoundingCause == DynastyFoundingCause.SageSuccession) return "择贤改朝";
            if (pFoundingCause == DynastyFoundingCause.PartitionSuccession) return "断统承统";
            if (pFoundingCause == DynastyFoundingCause.RestorationWithdrawal) return "撤称改朝";
            return "改朝";
        }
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
            return "至" + ChronicleEvents.YearText(end) + "未结";
        }
        switch (pWar.winner)
        {
            case LineageLedger.WAR_WINNER_ATTACKERS:
                return pAttackerSide ? "克之" : "我师败绩";
            case LineageLedger.WAR_WINNER_DEFENDERS:
                // 守方胜写「却敌」：守方打赢而写「克之」，等于说守方克了谁（§四 A1）。
                return pAttackerSide ? "我师败绩" : "却敌";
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

    private static void AppendCountrySummary(StringBuilder pText, bool pMarkdown,
                                              CountryHistoryReport pReport, int pCasualtyFactor)
    {
        if (pReport.events.Count == 0 && pReport.reigns.Count == 0) return;

        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Power);
        // 逐战表存在时按「役」计；旧档按胜败和合计，不再把 start/outcome 两条事件当两场战争。
        int warCount = pReport.historyWarCount;
        if (warCount > 0)
        {
            AppendProse(pText, "凡战" + ChronicleEvents.CountText(warCount) + "役，"
                + WarTallyText(pReport.warWon, pReport.warLost, pReport.warPeace, "胜负失载") + "。");
        }
        else
        {
            AppendProse(pText, "终其一世，未记战事。");
        }

        if (pReport.deadOurs > 0 || pReport.deadTheirs > 0)
            AppendProse(pText, "我折 " + ((long)pReport.deadOurs * pCasualtyFactor)
                + "，彼折 " + ((long)pReport.deadTheirs * pCasualtyFactor) + "。");

        ReignRecord first = FirstReign(pReport);
        ReignRecord last = LastReign(pReport);
        if (first != null && first.statsKnown && last != null && last.statsKnown)
        {
            // 疆域一行、生民一行、都城一行：一项一逗号，靠行分组不靠列对齐（§8.2）。
            // 没变的量只报终值：「城由 3 座至 3 座」等于没说（§四 E3）。
            string realm = ReignStatsText.TrendPair("城", "座", first.reignCities, last.endCities,
                "疆", "格", first.reignLand, last.endLand);
            if (realm.Length > 0) AppendProse(pText, realm + "。");
            string people = ReignStatsText.TrendPair("民", "口", first.reignPopulation, last.endPopulation,
                "兵", "人", first.reignTroops, last.endTroops);
            if (people.Length > 0) AppendProse(pText, people + "。");
            string capital = string.IsNullOrEmpty(last.endCapital) ? first.reignCapital : last.endCapital;
            if (!string.IsNullOrEmpty(capital)) AppendProse(pText, ReignStatsText.Capital(capital) + "。");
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

    // ── 国史行：汉字纪年，与全书同一套时间轴 ──────────────────────

    private static string CountryYear(int pYear)
    {
        return ChronicleText.Year(pYear);
    }

    private static void AppendCountryLine(StringBuilder pText, int pYear, string pBody)
    {
        AppendCountryLine(pText, pYear, pBody, 0);
    }

    /// <summary>数据行的缩进固定四个全角空格：正文之下只深一层，任期与战事同级（CHRONICLE_STYLE §8.1）。</summary>
    private const string DETAIL_INDENT = "　　　　";

    /// <summary>
    /// 数据行不重写年份与叙事：缩进深一级，只放数字。
    /// 年份已经在上面那行说过，再说一遍会让读者以为这一年另起一事（CHRONICLE_STYLE §8.1）；
    /// 任期与战事的数据行缩进相同——「同级」是版面规矩，二者的区别在 detail 级别与字号，不在缩进。
    /// </summary>
    private static void AppendCountryLine(StringBuilder pText, int pYear, string pBody, int pLevel,
                                          List<KeyValuePair<int, int>> pDetailRows = null)
    {
        string body = string.IsNullOrEmpty(pBody) ? "事失载。" : pBody.Trim();
        if (body.Length > 0 && body[body.Length - 1] != '。') body += "。";
        if (pLevel > 0)
        {
            if (pDetailRows != null) pDetailRows.Add(new KeyValuePair<int, int>(LineIndex(pText), pLevel));
            pText.Append(DETAIL_INDENT).Append(body).Append('\n');
            return;
        }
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

    private static string Build(KingdomLedger pLedger, bool pMarkdown, int pCasualtyFactor = 1)
    {
        StringBuilder text = new StringBuilder(1024);
        string name = NameOf(pLedger);
        CountryRecord namedCountry;
        if (pLedger != null && LineageLedger.TryGetCountry(pLedger.kingdomId, out namedCountry)
            && namedCountry.restoration != null && namedCountry.Current() != null
            && namedCountry.Current().index == namedCountry.restoration.claimedDynastyIndex)
            name = CountryHistoryReport.RestorationHistoricalName(namedCountry.restoration, name);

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
        if (pLedger != null && LineageLedger.TryGetCountry(pLedger.kingdomId, out CountryRecord historyCountry))
        {
            List<PolityView> polities = LineageLedger.PolitiesOf(pLedger.kingdomId);
            for (int position = 0; position < polities.Count; position++)
            {
                CountryHistoryReport report = CountryHistoryReport.Build(pLedger.kingdomId, endYear, position + 1);
                AppendFoundingAndMilitaryAccounts(text, report);
                if (historyCountry.restoration?.claimedDynastyIndex == polities[position].index)
                    AppendCountryRestoration(text, pMarkdown, report);
            }
        }
        if (IsRegisteredLedger(pLedger))
            foreach (PolityView stage in RestorationContinuity.Predecessors(pLedger.kingdomId, DynastyScope.All))
            {
                if (!LineageLedger.TryGet(stage.kingdomId, out KingdomLedger original)) continue;
                int stageEnd = stage.endedKnown && stage.endedYear > 0 ? stage.endedYear : endYear;
                AppendHeading(text, pMarkdown, 2, "前承　" + RestorationContinuity.Label(stage));
                AppendReigns(text, pMarkdown, original, stageEnd, stage.endedKnown, pCasualtyFactor, stage.index,
                    pLedger.kingdomId, RestorationContinuity.ViewDynasty(pLedger.kingdomId, stage.kingdomId, stage.index));
                AppendSupplement(text, pMarkdown, original, stageEnd, stage.index);
                AppendLineage(text, pMarkdown, original, stage.index);
            }
        AppendReigns(text, pMarkdown, pLedger, endYear, ended, pCasualtyFactor > 0 ? pCasualtyFactor : 1);
        AppendSupplement(text, pMarkdown, pLedger, endYear);
        AppendLineage(text, pMarkdown, pLedger);
        return text.ToString();
    }

    /// <summary>
    /// 卷首：国祚一句、疆域战事一句，是史书开篇，不是报表（§四 C3）。
    /// 原来的「国名：」「国号：」「终域：」八行标签念出来不成话，全部改成叙述。
    /// </summary>
    private static void AppendPreamble(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger,
                                        int pEndYear, bool pEnded)
    {
        List<ReignRecord> records = Records(pLedger);
        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Preamble);
        List<DynastyEpoch> epochs = ExportEpochs(pLedger);

        StringBuilder head = new StringBuilder();
        List<PolityView> predecessors = IsRegisteredLedger(pLedger)
            ? RestorationContinuity.Predecessors(pLedger.kingdomId, DynastyScope.All) : new List<PolityView>();
        var allRecords = new List<ReignRecord>();
        foreach (PolityView stage in predecessors) allRecords.AddRange(RestorationContinuity.Slice(stage).records);
        allRecords.AddRange(records);
        head.Append(NameOf(pLedger)).Append("，国号").Append(RealmQuoted(LastRealm(records)));
        if (epochs.Count > 0)
            head.Append("，历").Append(ChronicleEvents.CountText(epochs.Count)).Append("朝");
        if (allRecords.Count > 0)
            head.Append("，传").Append(ChronicleEvents.CountText(allRecords.Count)).Append("主");
        // 国祚并入同一句：「一年至二十九年。」是半句，接在「传四主」后面才成话。
        string span = SpanText(records, pEndYear);
        var stageDurations = new List<string>();
        if (predecessors.Count > 0)
        {
            List<PolityView> local = LineageLedger.PolitiesOf(pLedger.kingdomId);
            if (local.Count == 1)
            {
                int years = RestorationContinuity.Years(RestorationContinuity.Stages(pLedger.kingdomId, local[0].index), pEndYear);
                span += years > 0 ? "，法统累计" + ChronicleEvents.CountText(years) + "年（不计中断）" : "，法统总年失载";
            }
            else foreach (PolityView polity in local)
            {
                List<PolityView> stages = RestorationContinuity.Stages(pLedger.kingdomId, polity.index);
                int years = RestorationContinuity.Years(stages, pEndYear);
                string duration = years > 0 ? (stages.Count > 1 ? "法统累计" : "凡")
                    + ChronicleEvents.CountText(years) + "年" : "年数失载";
                stageDurations.Add(RestorationContinuity.Label(polity) + "，" + duration + "。");
            }
        }
        if (span != "未有记录") head.Append("，").Append(span);
        head.Append('。');
        AppendProse(pText, head.ToString());
        foreach (string duration in stageDurations) AppendProse(pText, duration);

        AppendProse(pText, TallyText(allRecords) + "；" + FinalTerritory(records) + "。");
        pText.Append('\n');
    }

    /// <summary>每任一卷：名讳、名号、庙谥、在位年数、疆域与战事、该任编年。</summary>
    private static void AppendReigns(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger,
                                     int pEndYear, bool pEnded, int pCasualtyFactor, int pOnlyDynasty = 0,
                                     long pTempleKingdomId = -1, int pTempleDynastyIndex = 0)
    {
        List<ReignRecord> records = Records(pLedger);
        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Kings);

        if (records.Count == 0)
        {
            AppendItem(pText, pMarkdown, "未有本纪可考。");
            pText.Append('\n');
            return;
        }

        List<DynastyEpoch> epochs = ExportEpochs(pLedger);
        bool hasDynastyFacts = IsRegisteredLedger(pLedger) && LineageLedger.PolitiesOf(pLedger.kingdomId).Count > 0;
        bool legacy = !IsRegisteredLedger(pLedger);
        int ordinal = 0;
        for (int i = 0; i < records.Count; i++)
        {
            ReignRecord record = records[i];
            if (record == null) continue;

            if (pOnlyDynasty > 0 && record.dynastyIndex != pOnlyDynasty) continue;

            if (hasDynastyFacts && record.dynastyIndex < 1)
            {
                AppendHeading(pText, pMarkdown, 3, "附卷　朝属待考　" + NameOf(record.toName));
                AppendItem(pText, pMarkdown, "在位：" + ReignYears(records, i, pEndYear, false));
                AppendEvents(pText, pMarkdown, record, EndYear(records, i, pEndYear, false));
                pText.Append('\n');
                continue;
            }
            DynastyEpoch epoch = record.dynastyIndex > 0
                ? epochs.Find(candidate => candidate.index == record.dynastyIndex)
                : !hasDynastyFacts ? DynastyEpochs.Find(epochs, i) : null;
            if (epoch == null && hasDynastyFacts)
                AppendItem(pText, pMarkdown, "—— 附卷　朝属待考 ——");
            if (epoch != null && i == epoch.start)
            {
                string epochState = epoch.current ? (pEnded ? "末朝" : "本朝") : "前朝";
                AppendItem(pText, pMarkdown, "—— " + epochState
                    + "　" + epoch.realm + "（" + ChronicleEvents.YearText(epoch.startYear) + "起）——");
            }

            ordinal = record.seq > 0 ? record.seq : i + 1;
            AppendHeading(pText, pMarkdown, 3, "第" + ChronicleEvents.CountText(ordinal) + "任　" + NameOf(record.toName));
            AppendItem(pText, pMarkdown, "名讳：" + NameOf(record.toName));
            AppendItem(pText, pMarkdown, "名号：" + OrFallback(record.Title, "名号失载"));
            string temple = pTempleKingdomId > 0
                ? RestorationContinuity.Temple(pTempleKingdomId, pTempleDynastyIndex, record) : record.EffectiveTemple;
            AppendItem(pText, pMarkdown, "庙号：" + OrFallback(temple, "无庙号"));
            AppendItem(pText, pMarkdown, "王号：" + KingTitle(record, NameOf(pLedger)));
            string discussion = ChronicleText.Posthumous(LineageReport.PosthumousReason(record));
            if (discussion.Length > 0) AppendItem(pText, pMarkdown, discussion);
            AppendItem(pText, pMarkdown, "在位：" + ReignYears(records, i, pEndYear, legacy));
            AppendItem(pText, pMarkdown, "疆域：" + TerritoryText(record));
            AppendItem(pText, pMarkdown, "战事：" + WarText(record, pCasualtyFactor));
            AppendEvents(pText, pMarkdown, record, EndYear(records, i, pEndYear, legacy));
            pText.Append('\n');
        }
    }

    /// <summary>
    /// 卷二补编：只收卷一没有的任外事件——跨任战事收场、空位年、去位后的死亡。
    /// 卷一已经写过的事件不再出现；补编用绝对纪年，与卷一互不复制。
    /// </summary>
    private static void AppendSupplement(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger,
                                          int pEndYear, int pOnlyDynasty = 0)
    {
        List<ReignRecord> records = Records(pLedger);
        if (pOnlyDynasty > 0) records = records.FindAll(r => r != null && r.dynastyIndex == pOnlyDynasty);
        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Supplement);

        List<ChronicleEntry> lines = ChronicleLayout.SupplementEntries(records, pEndYear,
            !IsRegisteredLedger(pLedger));
        if (lines.Count == 0)
        {
            AppendItem(pText, pMarkdown, "未有补编可考。");
            pText.Append('\n');
            return;
        }

        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].dated) AppendDatedLine(pText, pMarkdown, lines[i].year, lines[i].text);
            else AppendProse(pText, lines[i].text);
        }
        pText.Append('\n');
    }

    /// <summary>附卷：世系表。只看账本已有的证据，缺什么写什么失载，不替史书编故事。</summary>
    private static void AppendLineage(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger, int pOnlyDynasty = 0)
    {
        List<ReignRecord> records = Records(pLedger);
        if (pOnlyDynasty > 0) records = records.FindAll(r => r != null && r.dynastyIndex == pOnlyDynasty);
        AppendHeading(pText, pMarkdown, 2, ChronicleSections.Genealogy);

        ReignRecord founder = FirstRecord(records);
        if (founder == null)
        {
            AppendItem(pText, pMarkdown, "未有世系可考。");
            pText.Append('\n');
            return;
        }

        string yearText = founder.year > 0 ? "（" + ChronicleEvents.YearText(founder.year) + "）" : "（元年失载）";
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
        if (pRecord.accessionKind == AccessionKinds.Provisional)
        {
            // 摄政只是临时执政：既不是篡位也不是改朝（宪法 5.4.2／5.5.5）。
            marks.Add("摄政");
        }
        else if (pRecord.degree == (int)KinDegree.Ancestor) marks.Add("夺位");
        else if (AccessionKinds.IsUsurpation(pRecord.accessionKind)) marks.Add("篡位");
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

    internal static void AppendEvents(StringBuilder pText, bool pMarkdown, ReignRecord pRecord, int pEndYear)
    {
        List<ChronicleEntry> events = ChronicleLayout.ReignEntries(pRecord, pEndYear);
        if (events.Count == 0)
        {
            AppendItem(pText, pMarkdown, "是年无大事。");
            return;
        }
        bool eraShown = false;
        for (int i = 0; i < events.Count; i++)
        {
            // 聚合句自带「某年至某年」，版式层不再补年；年号附注仍落在第一条单年事件上。
            if (!events[i].dated)
            {
                AppendProse(pText, events[i].text);
                continue;
            }

            int eraYear = pRecord.EventEraYear(events[i].year);
            bool annotate = !eraShown && eraYear > 0 && events[i].year >= eraYear && events[i].year <= pEndYear;
            AppendEraDatedLine(pText, pMarkdown, pRecord.EffectiveEra, events[i].year, eraYear, pEndYear,
                events[i].text, annotate);
            if (annotate) eraShown = true;
        }
    }

    /// <summary>下一任即位年就是本任的结束年；末任算到当前年。</summary>
    private static int EndYear(List<ReignRecord> pRecords, int pIndex, int pEndYear, bool pLegacy = false)
    {
        return ChronicleLayout.EndYear(pRecords, pIndex, pEndYear, pLegacy);
    }

    private static void AppendEraDatedLine(StringBuilder pText, bool pMarkdown, string pEra,
                                           int pYear, int pStartYear, int pEndYear, string pBody, bool pAnnotate)
    {
        string prefix = ChronicleText.DatedYear(pEra, pYear, pStartYear, pEndYear, pAnnotate);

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
        /// <summary>
        /// 数据行标记（宪法 10.8.17）：0 = 纪事行，2 = 任期数据，3 = 战事数据。
        /// 只用来认「这是数据行」并让它在同序里排到叙事行之后；缩进一律四个全角空格，
        /// 由 AppendCountryLine 统一写，窗口不再按级别分样式。
        /// </summary>
        public int detail;
    }

    private static int CompareChronicle(ChronicleLine pLeft, ChronicleLine pRight)
    {
        int result = pLeft.year.CompareTo(pRight.year);
        if (result != 0) return result;
        result = pLeft.seq.CompareTo(pRight.seq);
        if (result != 0) return result;
        result = pLeft.rank.CompareTo(pRight.rank);
        if (result != 0) return result;
        result = pLeft.order.CompareTo(pRight.order);
        if (result != 0) return result;
        // 同一件事的数据行排在叙事行之后；两条数据行之间按写入序，不按字段重排。
        return pLeft.detail.CompareTo(pRight.detail);
    }

    // ── 统计与文本 ────────────────────────────────────────────────

    private static bool IsRegisteredLedger(KingdomLedger pLedger)
    {
        KingdomLedger registered;
        return pLedger != null && LineageLedger.TryGet(pLedger.kingdomId, out registered)
            && ReferenceEquals(pLedger, registered);
    }

    // 独立输入没有持久朝外键契约，只作旧版只读视图；不修改传入账本。
    private static List<DynastyEpoch> ExportEpochs(KingdomLedger pLedger)
    {
        if (IsRegisteredLedger(pLedger)) return DynastyEpochs.Build(pLedger);
        List<DynastyEpoch> epochs = new List<DynastyEpoch>();
        List<ReignRecord> records = Records(pLedger);
        int start = 0;
        for (int i = 1; i <= records.Count; i++)
        {
            bool inferred = false;
            if (i < records.Count && !DynastyEpochs.StartsEpoch(records[i], out inferred)) continue;
            ReignRecord first = records[start];
            epochs.Add(new DynastyEpoch { index = epochs.Count + 1, start = start, end = i,
                startYear = first == null ? -1 : first.year,
                endYearExclusive = i < records.Count && records[i] != null ? records[i].year + 1 : -1,
                realm = first == null ? string.Empty : first.realm, current = i == records.Count,
                inferred = inferred, founderId = first == null ? -1 : first.toId,
                founderName = first == null ? string.Empty : first.toName });
            start = i;
        }
        return epochs;
    }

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
    /// 本纪「王号」信息位：按有效谥号组王号；未定谥的亡王/未亡王按体例回退
    /// 「国名 + 王」，不写「王号未定」占位（D107/P2）。国史世系用同一套回退。
    /// </summary>
    internal static string KingTitle(ReignRecord pRecord, string pCountryName)
    {
        if (pRecord == null) return "王号未定";
        string regnal = KingTitles.Compose(string.Empty, pRecord.realm, pRecord.TitledPosthumous, pRecord.ImperialTitle);
        if (regnal.Length > 0) return regnal;
        if (pRecord.IsRebelLeader) return pRecord.restorationRole;
        // 没有谥号的亡王退回「国号 + 王」，不是「国名 + 王」：秦国 → 秦王，不写「秦国王」。
        string title = ChronicleText.WorldTitle(string.Empty, pCountryName, pRecord.realm, pRecord.ImperialTitle);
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
        return "自" + ChronicleEvents.YearText(start) + "至" + ChronicleEvents.YearText(end);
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
        if (won + lost + peace == 0) return "未与邻国交兵";
        return "凡战" + ChronicleEvents.CountText(won + lost + peace) + "役，"
               + WarTallyText(won, lost, peace, "胜负失载");
    }

    /// <summary>
    /// 胜负总账的措辞，三处（卷首、国势、单任）共用一套。
    /// 零不记：史书只列所有，不列所无，「零胜一败零和」是报表口吻，不是史笔（§四 E2）。
    /// </summary>
    private static string WarTallyText(int pWon, int pLost, int pPeace, string pEmpty)
    {
        List<string> parts = new List<string>();
        if (pWon > 0) parts.Add("胜" + ChronicleEvents.CountText(pWon));
        if (pLost > 0) parts.Add("败" + ChronicleEvents.CountText(pLost));
        if (pPeace > 0) parts.Add("和" + ChronicleEvents.CountText(pPeace));
        return parts.Count == 0 ? pEmpty : string.Join("，", parts.ToArray());
    }

    private static string FinalTerritory(List<ReignRecord> pRecords)
    {
        for (int i = pRecords.Count - 1; i >= 0; i--)
        {
            ReignRecord record = pRecords[i];
            if (record == null || !record.statsKnown) continue;
            string text = ReignStatsText.Snapshot(record.endCities, record.endLand,
                record.endPopulation, record.endTroops, record.endCapital);
            return text.Length > 0 ? text : "疆域失载";
        }
        return "疆域失载";
    }

    /// <summary>在位年数。末任算到今年：账本不知道谁是今上，但「今年」它知道。</summary>
    private static string ReignYears(List<ReignRecord> pRecords, int pIndex, int pEndYear, bool pLegacy)
    {
        ReignRecord record = pRecords[pIndex];
        int from = record.year;
        int to = EndYear(pRecords, pIndex, pEndYear, pLegacy);
        int span = ChronicleText.ReignYears(from, to);
        return span > 0
            ? ChronicleEvents.CountText(span) + "年（"
              + ChronicleEvents.YearText(from) + "至" + ChronicleEvents.YearText(to) + "）"
            : "任期失载";
    }

    private static string TerritoryText(ReignRecord pRecord)
    {
        // 本纪的「疆域」行是给一个人读的，用箭头读法：即位值 → 卸任值（增减）。
        // 时间线里的数据行则只写实况、不带箭头，两处口径不同是因为读者不同（CHRONICLE_STYLE §8）。
        return ReignStatsText.ReignTerritory(pRecord.statsKnown, pRecord.reignCities, pRecord.endCities,
            pRecord.reignLand, pRecord.endLand, pRecord.reignPopulation, pRecord.endPopulation,
            pRecord.reignTroops, pRecord.endTroops,
            string.IsNullOrEmpty(pRecord.endCapital) ? pRecord.reignCapital : pRecord.endCapital);
    }

    private static string WarText(ReignRecord pRecord, int pCasualtyFactor)
    {
        if (!pRecord.statsKnown) return ReignStatsText.MissingStats;
        return WarText(pRecord.warWon, pRecord.warLost, pRecord.warPeace,
            pRecord.deadOurs, pRecord.deadTheirs, pCasualtyFactor);
    }

    /// <summary>
    /// 战事行的唯一文案（导出与本纪窗口共用）：零不记，胜负用汉字，折损只报非零。
    /// 与卷首、国势同口径。
    /// </summary>
    internal static string WarText(int pWon, int pLost, int pPeace, int pDeadOurs, int pDeadTheirs,
                                  int pCasualtyFactor = 1)
    {
        if (pWon + pLost + pPeace == 0) return "未交兵";
        string text = WarTallyText(pWon, pLost, pPeace, "胜负失载");
        // 双方都未折兵或折损失载时不写「我折 0，彼折 0」——零不是史料。
        if (pDeadOurs >= 0 && pDeadTheirs >= 0
            && pDeadOurs + pDeadTheirs > 0)
            text += "；我折 " + ((long)pDeadOurs * pCasualtyFactor) + "，彼折 " + ((long)pDeadTheirs * pCasualtyFactor);
        return text;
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
