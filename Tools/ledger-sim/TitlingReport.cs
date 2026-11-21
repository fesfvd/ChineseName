#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// 谥号两轴（v1.41）的存档对照：读账本，先抄下存档里的旧谥号，再按当前代码全量重算，
    /// 逐任列出「旧 → 新」以及峰值、功课、过档。只读存档，结果写 _tmp/titling_report/。
    /// 不是回归用例（依赖外部存档），用 --titling-report &lt;存档目录&gt; 手动跑。
    /// </summary>
    private static int TitlingReport(string pFolder)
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

        using (OwnedSandbox sandbox = new OwnedSandbox())
        {
            string caseFolder = sandbox.NewCaseFolder();
            File.Copy(ledgerPath, Path.Combine(caseFolder, LineageLedger.FILE_NAME));
            LineageLedger.Reset();
            World.world = new World();
            LineageLedger.Load(caseFolder);

            var oldWords = new Dictionary<ReignRecord, string>();
            int estimated = 0;
            foreach (CountryRecord country in LineageLedger.Countries())
            {
                KingdomLedger ledger;
                if (country == null || !LineageLedger.TryGet(country.kingdomId, out ledger) || ledger == null) continue;
                foreach (ReignRecord record in ledger.records)
                {
                    if (record == null) continue;
                    oldWords[record] = record.posthumous ?? string.Empty;
                    if (record.peakCitiesEstimated) estimated++;
                }
            }

            LineageLedger.RecomputeAllTitles();

            var lines = new List<string>();
            var changed = new List<string>();
            int total = 0, same = 0;
            foreach (CountryRecord country in LineageLedger.Countries())
            {
                KingdomLedger ledger;
                if (country == null || !LineageLedger.TryGet(country.kingdomId, out ledger) || ledger == null) continue;
                foreach (ReignRecord record in ledger.records)
                {
                    if (record == null) continue;
                    if (!record.posthumousFinalized || record.posthumous.Length == 0) continue;
                    string oldWord;
                    if (!oldWords.TryGetValue(record, out oldWord)) oldWord = string.Empty;
                    int endYear = record.reignEndYear > 0 ? record.reignEndYear : record.year;
                    ReignVerdict v = ReignScore.Evaluate(record, endYear);
                    int peak = v.metrics.peakCities;
                    total++;
                    if (oldWord == record.posthumous) same++;
                    string row = "| " + country.Name() + "·" + record.toName + " | " + record.year + "-" + record.reignEndYear
                        + " | " + oldWord + " | " + record.posthumous
                        + " | " + peak + (record.peakCitiesEstimated ? "*" : string.Empty)
                        + " | " + (int)Math.Round(v.merit) + " | " + v.fault + " | " + GradeName(v.grade) + " | " + v.route
                        + " | " + v.family + (v.faultPair ? "·合" : string.Empty)
                        + " | " + v.metrics.war.ToString("0.00") + "/" + v.metrics.unrest.ToString("0.00")
                        + "/" + v.metrics.loss.ToString("0.00") + " |";
                    lines.Add(row);
                    if (oldWord != record.posthumous)
                        changed.Add(country.Name() + "·" + record.toName + " " + record.year + "-" + record.reignEndYear
                            + "：" + (oldWord.Length == 0 ? "（无）" : oldWord) + " → " + record.posthumous
                            + "（峰 " + peak + "，功 " + (int)Math.Round(v.merit) + "，过 " + v.fault + "）"
                            + "；谥据 " + record.posthumousReason);
                }
            }

            StringBuilder text = new StringBuilder(8192);
            text.AppendLine("# 谥号两轴对照（v1.41）");
            text.AppendLine();
            text.AppendLine("- 存档：" + pFolder);
            text.AppendLine("- 已定谥任数：" + total + "，未变 " + same + "，改判 " + changed.Count);
            text.AppendLine("- 峰值由国事回放估算的任数：" + estimated);
            text.AppendLine();
            text.AppendLine("## 改判清单");
            for (int i = 0; i < changed.Count; i++) text.AppendLine("- " + changed[i]);
            text.AppendLine();
            text.AppendLine("| 国·君 | 在位 | 旧谥 | 新谥 | 峰值 | 功课 | 过档 | 新档 | 路线 | 族 | 战/乱/失 |");
            text.AppendLine("|---|---|---|---|---:|---:|---:|---|---:|---|---|");
            foreach (string row in lines) text.AppendLine(row);

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "_tmp", "titling_report");
            Directory.CreateDirectory(outDir);
            string outPath = Path.Combine(outDir, "titling_report.md");
            File.WriteAllText(outPath, text.ToString(), new UTF8Encoding(false));
            Console.WriteLine(outPath);
            Console.WriteLine("SUMMARY total=" + total + " same=" + same + " changed=" + changed.Count + " estimatedPeak=" + estimated);
            for (int i = 0; i < changed.Count && i < 20; i++) Console.WriteLine("  " + changed[i]);
        }
        return 0;
    }

    private static string GradeName(int pGrade)
    {
        if (pGrade == ReignScore.Upper) return "上";
        if (pGrade == ReignScore.Middle) return "中";
        return "下";
    }
}
#endif
