using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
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
    /// 写盘。落在账本自己的存档目录里（与 cn_lineage_ledger.json 同处），
    /// 这样玩家从存档目录就能找回本纪，不需要知道游戏安装在哪。
    /// 失败（没账本、目录不可写、磁盘满）只记一句警告并返回 false，导出是手动动作，不该带崩页面。
    /// </summary>
    internal static bool TryWrite(long pKingdomId, bool pMarkdown, out string pPath)
    {
        pPath = null;
        KingdomLedger ledger = Find(pKingdomId);
        if (ledger == null) return false;

        string folder = ResolveFolder();
        if (string.IsNullOrEmpty(folder)) return false;

        try
        {
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

            string path = Path.Combine(folder, FileName(ledger, pMarkdown));
            // 带 BOM 的 UTF-8：Windows 老记事本不认无 BOM 的 UTF-8，中文会读成乱码。
            File.WriteAllText(path, Build(ledger, pMarkdown), new UTF8Encoding(true));
            pPath = path;
            return true;
        }
        catch (Exception error)
        {
            ModClass.LogWarning("本纪导出失败：" + error.Message);
            return false;
        }
    }

    private static KingdomLedger Find(long pKingdomId)
    {
        KingdomLedger ledger;
        if (!LineageLedger.TryGet(pKingdomId, out ledger)) return null;
        return ledger;
    }

    /// <summary>
    /// 导出目录：优先用账本已经落过盘的那个目录（存档目录）；
    /// 账本还没存过档时退到 LineageLedger.ExportFolder()，再经 SaveManager.folderPath 归一化。
    /// 模拟器里 SaveManager.folderPath 会校验路径是否落在自己的临时目录内，越界即抛，故测试不会写到真实存档。
    /// </summary>
    private static string ResolveFolder()
    {
        string folder = LineageLedger.Folder;
        if (!string.IsNullOrEmpty(folder)) return folder;

        try
        {
            return SaveManager.folderPath(LineageLedger.ExportFolder());
        }
        catch
        {
            return null;
        }
    }

    /// <summary>文件名：本纪_国名_第N年.md / .txt。国名里的路径非法字符换成全角下划线，免得手机上报错。</summary>
    private static string FileName(KingdomLedger pLedger, bool pMarkdown)
    {
        string name = NameOf(pLedger);
        char[] invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalid.Length; i++) name = name.Replace(invalid[i], '＿');

        return "本纪_" + name + "_第" + Date.getCurrentYear() + "年" + (pMarkdown ? ".md" : ".txt");
    }

    // ── 排版主体 ──────────────────────────────────────────────────

    private static string Build(KingdomLedger pLedger, bool pMarkdown)
    {
        StringBuilder text = new StringBuilder(1024);
        string name = NameOf(pLedger);

        if (pMarkdown) text.Append("# 《").Append(name).Append("》本纪\n\n");
        else text.Append("《").Append(name).Append("》本纪\n\n");

        AppendPreamble(text, pMarkdown, pLedger);
        AppendReigns(text, pMarkdown, pLedger);
        AppendChronicle(text, pMarkdown, pLedger);
        AppendLineage(text, pMarkdown, pLedger);
        return text.ToString();
    }

    /// <summary>卷首统计：国名、国号、起讫、在位人数、战事、终值疆域。</summary>
    private static void AppendPreamble(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger)
    {
        List<ReignRecord> records = Records(pLedger);
        AppendHeading(pText, pMarkdown, 2, "卷首");
        AppendItem(pText, pMarkdown, "国名：" + NameOf(pLedger));
        AppendItem(pText, pMarkdown, "国号：" + OrFallback(LastRealm(records), "失载"));
        AppendItem(pText, pMarkdown, "起讫：" + SpanText(records));
        AppendItem(pText, pMarkdown, "在位：" + records.Count + " 人");
        AppendItem(pText, pMarkdown, "战事：" + TallyText(records));
        AppendItem(pText, pMarkdown, "终域：" + FinalTerritory(records));
        pText.Append('\n');
    }

    /// <summary>每任一卷：名讳、名号、庙谥、在位年数、疆域与战事、该任编年。</summary>
    private static void AppendReigns(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger)
    {
        List<ReignRecord> records = Records(pLedger);
        AppendHeading(pText, pMarkdown, 2, "卷一　诸王");

        if (records.Count == 0)
        {
            AppendItem(pText, pMarkdown, "未有本纪可考。");
            pText.Append('\n');
            return;
        }

        int ordinal = 0;
        for (int i = 0; i < records.Count; i++)
        {
            ReignRecord record = records[i];
            if (record == null) continue;
            ordinal++;
            AppendHeading(pText, pMarkdown, 3, "第" + ChronicleEvents.CountText(ordinal) + "任　" + NameOf(record.toName));
            AppendItem(pText, pMarkdown, "名讳：" + NameOf(record.toName));
            AppendItem(pText, pMarkdown, "名号：" + OrFallback(record.Title, "名号失载"));
            AppendItem(pText, pMarkdown, "庙号：" + OrFallback(record.temple, "无庙号"));
            AppendItem(pText, pMarkdown, "王号：" + OrFallback(record.Regnal, "王号未定"));
            AppendItem(pText, pMarkdown, "在位：" + ReignYears(records, i));
            AppendItem(pText, pMarkdown, "疆域：" + TerritoryText(record));
            AppendItem(pText, pMarkdown, "战事：" + WarText(record));
            AppendEvents(pText, pMarkdown, record, EndYear(records, i));
            pText.Append('\n');
        }
    }

    /// <summary>编年：把各国……不，把历王名下的事件并到一条时间轴上，同年按账本里的先后。</summary>
    private static void AppendChronicle(StringBuilder pText, bool pMarkdown, KingdomLedger pLedger)
    {
        List<ReignRecord> records = Records(pLedger);
        AppendHeading(pText, pMarkdown, 2, "卷二　编年");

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
        AppendHeading(pText, pMarkdown, 2, "附卷　世系");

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

    /// <summary>一行世系：旧主 → 新主、关系词、亲疏与世次，末尾补复辟/夺位/篡位/绝嗣的史笔。</summary>
    private static string LineageText(ReignRecord pRecord)
    {
        StringBuilder line = new StringBuilder(64);
        line.Append(NameOf(pRecord.fromName)).Append(" → ").Append(NameOf(pRecord.toName));
        line.Append('　').Append(OrFallback(pRecord.relation, "关系失载"));

        line.Append("（").Append(DegreeText(pRecord.degree));
        line.Append("；").Append(pRecord.generationKnown ? "第" + ChronicleEvents.CountText(Math.Max(1, pRecord.dynastyGeneration)) + "世" : "谱系失载");
        string tier = (pRecord.tier ?? string.Empty).Trim();
        if (tier.Length > 0 && tier != "—") line.Append("；tier ").Append(tier);
        line.Append('）');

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
        else if (pRecord.degree == (int)KinDegree.Unrelated) marks.Add("篡位");
        if (IsExtinctionEntry(pRecord)) marks.Add("绝嗣");
        if (!pRecord.generationKnown) marks.Add("谱系失载");
        if (marks.Count == 0) return string.Empty;
        return "｜" + string.Join("、", marks.ToArray());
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
    private static int EndYear(List<ReignRecord> pRecords, int pIndex)
    {
        if (pRecords == null || pIndex < 0 || pIndex >= pRecords.Count) return 0;

        int start = pRecords[pIndex].year;
        int end = Date.getCurrentYear();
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

    private static string LastRealm(List<ReignRecord> pRecords)
    {
        for (int i = pRecords.Count - 1; i >= 0; i--)
        {
            ReignRecord record = pRecords[i];
            if (record != null && !string.IsNullOrEmpty(record.realm)) return record.realm.Trim();
        }
        return string.Empty;
    }

    private static string SpanText(List<ReignRecord> pRecords)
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

        // 讫年以「今年」为准：末任还在位时账本不会有下一任，不能把讫年写成末任即位年。
        int now = Date.getCurrentYear();
        if (now > end) end = now;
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
        return "胜 " + won + " · 败 " + lost + " · 和 " + peace;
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
    private static string ReignYears(List<ReignRecord> pRecords, int pIndex)
    {
        ReignRecord record = pRecords[pIndex];
        int from = record.year;
        int to = Date.getCurrentYear();
        for (int i = pIndex + 1; i < pRecords.Count; i++)
        {
            if (pRecords[i] == null) continue;
            to = pRecords[i].year;
            break;
        }
        if (to < from) to = from;

        int span = to - from;
        if (span <= 0) return "不足一年（第 " + from + " 年即位）";
        return span + " 年（第 " + from + " 年 — 第 " + to + " 年）";
    }

    private static string TerritoryText(ReignRecord pRecord)
    {
        if (!pRecord.statsKnown) return "失载（旧档无载）";
        return "城 " + pRecord.reignCities + " → " + pRecord.endCities + "（" + Delta(pRecord.reignCities, pRecord.endCities) + "）；民 "
               + pRecord.reignPopulation + " → " + pRecord.endPopulation + "（" + Delta(pRecord.reignPopulation, pRecord.endPopulation) + "）";
    }

    private static string WarText(ReignRecord pRecord)
    {
        if (!pRecord.statsKnown) return "失载（旧档无载）";
        if (pRecord.warWon + pRecord.warLost + pRecord.warPeace == 0) return "未有战事";
        return "胜 " + pRecord.warWon + " · 败 " + pRecord.warLost + " · 和 " + pRecord.warPeace
               + "；战损：我 " + pRecord.deadOurs + " · 彼 " + pRecord.deadTheirs
               + "（比 " + RatioText(pRecord.deadOurs, pRecord.deadTheirs) + "）";
    }

    private static string Delta(int pFrom, int pTo)
    {
        int delta = pTo - pFrom;
        if (delta == 0) return "±0";
        return delta > 0 ? "+" + delta : delta.ToString();
    }

    /// <summary>
    /// 战损比，我方归一为一。避免用浮点 ToString 受区域设置影响（有的语言小数点写成逗号），
    /// 这里按「十分位」自己拼字，输出恒定是「1 : 2.8」这种形状。
    /// </summary>
    private static string RatioText(int pOurs, int pTheirs)
    {
        if (pOurs <= 0 && pTheirs <= 0) return "未折损";
        if (pOurs <= 0) return "0 : " + pTheirs;

        int tenths = (int)Math.Round(pTheirs * 10.0 / pOurs, MidpointRounding.AwayFromZero);
        if (tenths <= 0) return "1 : 0";
        if (tenths % 10 == 0) return "1 : " + (tenths / 10);
        return "1 : " + (tenths / 10) + "." + (tenths % 10);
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
