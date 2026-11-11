#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>调参用：读账本、按 v14 重算名号，输出谥号/庙号统计。只读存档，不写回。</summary>
    private static int AuditTitles(string pFolder)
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
            LineageLedger.RecomputeAllTitles();

            int total = 0, moral = 0, lower = 0, minorMoral = 0, adultPity = 0;
            int founderMoral = 0, secondMoral = 0, nonFounderZu = 0, multiZu = 0;
            int oneReign = 0, oneReignTemple = 0, oneReignDouble = 0, emptyTemple = 0;
            int dupTemple = 0, dupPosthumous = 0;
            List<string> examples = new List<string>();
            List<string> dupExamples = new List<string>();

            foreach (CountryRecord country in LineageLedger.Countries())
            {
                if (country == null) continue;
                KingdomLedger ledger;
                if (!LineageLedger.TryGet(country.kingdomId, out ledger) || ledger == null) continue;
                List<DynastyEpoch> epochs = DynastyEpochs.Build(ledger);
                for (int e = 0; e < epochs.Count; e++)
                {
                    DynastyEpoch epoch = epochs[e];
                    HashSet<string> temples = new HashSet<string>();
                    HashSet<string> posts = new HashSet<string>();
                    int zuCount = 0;
                    int count = epoch.end - epoch.start;
                    for (int i = epoch.start; i < epoch.end; i++)
                    {
                        ReignRecord record = ledger.records[i];
                        if (record == null) continue;
                        bool ended = record.endKind == "CountryEnded" || record.endKind == "DynastyFall";
                        bool dead = record.deathYear > 0 || record.deathActorId > 0;
                        if (!dead && !ended) continue;   // 在世/去位未死：不计入名号指标
                        total++;
                        string word = record.posthumous ?? string.Empty;
                        string last = word.Length == 0 ? string.Empty : word.Substring(word.Length - 1);
                        bool isMoral = "厉幽炀荒丑灵糠".IndexOf(last, StringComparison.Ordinal) >= 0;
                        bool isPity = "殇伤冲".IndexOf(last, StringComparison.Ordinal) >= 0;
                        if (isMoral) moral++;
                        if (isMoral || isPity) lower++;
                        if (isMoral && record.deathAge > 0 && record.deathAge < 20) minorMoral++;
                        if (isPity && record.deathAge >= 20) adultPity++;
                        bool founderTemple = record.temple.Length > 0
                            && "太祖高祖烈祖显祖圣祖成祖".IndexOf(record.temple, StringComparison.Ordinal) >= 0;
                        if (i == epoch.start && isMoral && founderTemple) founderMoral++;
                        if (i == epoch.start + 1 && isMoral) secondMoral++;
                        if (string.IsNullOrEmpty(record.temple)) emptyTemple++;
                        if (record.temple.Length > 0 && "太祖高祖烈祖显祖圣祖成祖".IndexOf(record.temple, StringComparison.Ordinal) >= 0)
                        {
                            zuCount++;
                            if (i != epoch.start) nonFounderZu++;
                        }
                        if (i == epoch.start && count <= 1)
                        {
                            oneReign++;
                            if (record.temple.Length > 0)
                            {
                                oneReignTemple++;
                                int years = record.reignEndYear > 0 && record.year > 0
                                    ? record.reignEndYear - record.year + 1 : 0;
                                examples.Add(country.Name() + "·" + record.temple + word + "王 "
                                    + years + "年");
                            }
                        }
                        if (count <= 1 && word.Length >= 2) oneReignDouble++;
                        if (record.temple.Length > 0 && !temples.Add(record.temple)) dupTemple++;
                        if (word.Length > 0 && !posts.Add(word))
                        {
                            dupPosthumous++;
                            dupExamples.Add(country.Name() + "·" + record.temple + word + "王 "
                                + record.year + "-" + record.reignEndYear);
                        }
                    }
                    if (zuCount > 1) multiZu++;
                }
            }

            StringBuilder text = new StringBuilder(4096);
            text.AppendLine("# 名号审计（v14 重算）");
            text.AppendLine();
            text.AppendLine("- 存档：" + pFolder);
            text.AppendLine("- 已终结任数：" + total);
            text.AppendLine();
            text.AppendLine("| 指标 | 数值 |");
            text.AppendLine("|---|---:|");
            text.AppendLine("| 恶谥（厉幽炀荒丑灵糠） | " + moral + " |");
            text.AppendLine("| 下谥（恶谥+殇伤冲） | " + lower + " |");
            text.AppendLine("| 幼主（死<20）得恶谥 | " + minorMoral + " |");
            text.AppendLine("| 成人（死>=20）得殇伤冲 | " + adultPity + " |");
            text.AppendLine("| 开国得恶谥 | " + founderMoral + " |");
            text.AppendLine("| 第二任得恶谥 | " + secondMoral + " |");
            text.AppendLine("| 非开国得祖号 | " + nonFounderZu + " |");
            text.AppendLine("| 一朝多祖 | " + multiZu + " |");
            text.AppendLine("| 一任朝 | " + oneReign + " |");
            text.AppendLine("| 一任朝有庙号 | " + oneReignTemple + " |");
            text.AppendLine("| 一任朝双谥 | " + oneReignDouble + " |");
            text.AppendLine("| 无庙号 | " + emptyTemple + " |");
            text.AppendLine("| 同朝庙号重复 | " + dupTemple + " |");
            text.AppendLine("| 同朝谥号重复 | " + dupPosthumous + " |");
            text.AppendLine();
            text.AppendLine("## 一任朝有庙号示例");
            for (int i = 0; i < examples.Count && i < 20; i++) text.AppendLine("- " + examples[i]);
            text.AppendLine();
            text.AppendLine("## 同朝重谥示例");
            for (int i = 0; i < dupExamples.Count && i < 20; i++) text.AppendLine("- " + dupExamples[i]);

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "_tmp", "title_audit");
            Directory.CreateDirectory(outDir);
            string outPath = Path.Combine(outDir, "title_audit.md");
            File.WriteAllText(outPath, text.ToString(), new UTF8Encoding(false));
            Console.WriteLine(outPath);
        }
        return 0;
    }
}
#endif
