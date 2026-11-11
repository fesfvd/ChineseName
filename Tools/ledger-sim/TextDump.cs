#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chinese_Name;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// 存档级文本审查：读真实 <c>cn_lineage_ledger.json</c>，把所有国家的国史与本纪
    /// 按当前文风排出来，写成一个可逐段阅读的文本文件。
    ///
    /// 覆盖：账本派生的国史/本纪全文（含旧事件原文）。
    /// 不覆盖：世界播报（运行时消息，未持久化）、UI 截断/字体/滚动——这些仍走实机清单。
    /// </summary>
    private static int DumpChronicleText(string pFolder, int pYear)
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

        // LedgerSim 的 SaveManager 只允许读自己的 GUID 沙箱；把真实账本复制进临时沙箱，
        // 既保持只读，也避免工具误写玩家存档。
        using (OwnedSandbox sandbox = new OwnedSandbox())
        {
            string caseFolder = sandbox.NewCaseFolder();
            File.Copy(ledgerPath, Path.Combine(caseFolder, LineageLedger.FILE_NAME));

            LineageLedger.Reset();
            World.world = new World();
            LineageLedger.Load(caseFolder);
            // 旧档只作测试样本：dump 时按 v14 规则重算，不保留旧谥号/庙号。
            LineageLedger.RecomputeAllTitles();
            Date.CurrentYear = pYear > 0 ? pYear : LatestLedgerYear();

            IReadOnlyList<CountryRecord> countries = LineageLedger.Countries();
            StringBuilder text = new StringBuilder(8192);
            text.AppendLine("文本审查：" + pFolder);
            text.AppendLine("年份：" + Date.CurrentYear + "（可用第三个参数覆盖）");
            text.AppendLine("国家数：" + countries.Count);
            text.AppendLine();

            for (int i = 0; i < countries.Count; i++)
            {
                CountryRecord country = countries[i];
                if (country == null) continue;

                text.AppendLine("===== 国史 · 第 " + country.kingdomId + " 国 =====");
                text.AppendLine(ChronicleExport.BuildCountryHistory(country.kingdomId));
                text.AppendLine();
                text.AppendLine("===== 本纪 · 第 " + country.kingdomId + " 国 =====");
                text.AppendLine(ChronicleExport.BuildPlainText(country.kingdomId));
                text.AppendLine();
            }

            AppendStyleAudit(text, text.ToString());

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "_tmp", "text_audit");
            Directory.CreateDirectory(outDir);
            string outPath = Path.Combine(outDir, "文本审查_第" + Date.CurrentYear + "年.txt");
            File.WriteAllText(outPath, text.ToString(), new UTF8Encoding(true));
            Console.WriteLine(outPath);
        }
        return 0;
    }

    /// <summary>账本里能读到的最大年份；没有事件时返回 1。当前年仍应由调用方确认。</summary>
    private static int LatestLedgerYear()
    {
        int year = 0;
        IReadOnlyList<CountryRecord> countries = LineageLedger.Countries();
        for (int i = 0; i < countries.Count; i++)
        {
            CountryRecord country = countries[i];
            if (country == null) continue;
            year = Max(year, country.firstSeenYear, country.CurrentFoundedYear(), country.EndedYear());

            IReadOnlyList<CountryEvent> countryEvents = LineageLedger.CountryEvents(country.kingdomId);
            for (int k = 0; k < countryEvents.Count; k++)
                if (countryEvents[k] != null) year = Max(year, countryEvents[k].year);

            KingdomLedger ledger;
            if (!LineageLedger.TryGet(country.kingdomId, out ledger) || ledger == null) continue;
            if (ledger.records != null)
            {
                for (int k = 0; k < ledger.records.Count; k++)
                {
                    ReignRecord record = ledger.records[k];
                    if (record == null) continue;
                    year = Max(year, record.year, record.deathYear);
                    if (record.events == null) continue;
                    for (int n = 0; n < record.events.Count; n++)
                        if (record.events[n] != null) year = Max(year, record.events[n].year);
                }
            }
        }
        return year > 0 ? year + 1 : 1;
    }

    private static int Max(int pCurrent, params int[] pValues)
    {
        int max = pCurrent;
        for (int i = 0; i < pValues.Length; i++)
            if (pValues[i] > max) max = pValues[i];
        return max;
    }

    /// <summary>只报确定该改的旧文风/实现词；命中数由人复核，不自动改文本。</summary>
    private static void AppendStyleAudit(StringBuilder pOut, string pAll)
    {
        string[] patterns = { "原版移除", "筑城", "立为宗子", "tier ", "→", "｜", "一十" };
        pOut.AppendLine("===== 可疑模式 =====");
        bool clean = true;
        for (int i = 0; i < patterns.Length; i++)
        {
            int count = Count(pAll, patterns[i]);
            if (count == 0) continue;
            clean = false;
            pOut.AppendLine(patterns[i] + " × " + count);
        }
        if (clean) pOut.AppendLine("无");
    }

    private static int Count(string pText, string pNeedle)
    {
        if (string.IsNullOrEmpty(pText) || string.IsNullOrEmpty(pNeedle)) return 0;
        if (pNeedle == "一十") return CountMisplacedTeen(pText);
        int count = 0;
        int index = 0;
        while ((index = pText.IndexOf(pNeedle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += pNeedle.Length;
        }
        return count;
    }

    /// <summary>
    /// 「一十八」是病，但「一百一十八 / 一千零一十」是正常汉语。只有前面不是
    /// 百/千/万/零的「一十」才算纪年写错（D107）。
    /// </summary>
    private static int CountMisplacedTeen(string pText)
    {
        int count = 0;
        int index = 0;
        while ((index = pText.IndexOf("一十", index, StringComparison.Ordinal)) >= 0)
        {
            bool higherPlace = index > 0 && (pText[index - 1] == '百' || pText[index - 1] == '千'
                || pText[index - 1] == '万' || pText[index - 1] == '零');
            if (!higherPlace) count++;
            index += 2;
        }
        return count;
    }
}
#endif
