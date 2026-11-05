#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chinese_Name.debug;

namespace LedgerSim;

/// <summary>
/// 名号调参用：dotnet run -- --dump-names 把四类君主各十二位的庙号、谥号与判据写到 names.txt（UTF-8）。
/// 控制台是 GBK，中文会乱码，所以走文件。不进游戏构建。
/// </summary>
internal static partial class Program
{
    private static void DumpNames()
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 900 };
        string[] labels = { "战功", "文治", "守成", "失德" };
        List<string> lines = new List<string>();
        List<string> distinctPosthumous = new List<string>();

        for (int kind = 0; kind < labels.Length; kind++)
        {
            lines.Add("── " + labels[kind] + " ──");

            for (int i = 0; i < 12; i++)
            {
                ReignRecord record = Sample(kind, 100 + kind * 1000 + i * 10);
                record.seq = ledger.records.Count + 1;
                record.toId = 6000 + ledger.records.Count;
                record.dynastyGeneration = ledger.records.Count + 1;
                record.relation = i % 4 == 3 ? "侄孙" : "长子";
                ReignRecord previous = ledger.records.Count > 0 ? ledger.records[ledger.records.Count - 1] : null;
                ledger.records.Add(record);
                // 上一任的卒年按「他自己在位二十年后」算，别用这一任的年份——四个块之间年份是跳的
                ReignTitling.Grant(ledger, record, previous, previous == null ? record.year : previous.year + 20);

                // 卸任的那位才是刚定谥的人；开国那位要等下一任即位才定谥，这里跳过
                if (previous == null || string.IsNullOrEmpty(previous.posthumous)) continue;
                lines.Add("  " + previous.temple + " · " + previous.posthumous + "王　" + previous.posthumousReason);
                if (distinctPosthumous.IndexOf(previous.posthumous) < 0) distinctPosthumous.Add(previous.posthumous);
            }
        }

        lines.Add(string.Empty);
        lines.Add("谥号种数 " + distinctPosthumous.Count + " / 48 位君主；可选名号 " + ReignScore.CombinationCount
                  + "（单字 " + ReignScore.WordCount + " + 有典 " + ReignScore.PairCount + " + 派生）");
        lines.Add("重号：" + Repeats(ledger));

        File.WriteAllText("names.txt", string.Join(Environment.NewLine, lines), new UTF8Encoding(false));
        Console.WriteLine("names.txt written, " + distinctPosthumous.Count + " distinct posthumous names");
    }

    private static string Repeats(KingdomLedger pLedger)
    {
        Dictionary<string, int> counts = new Dictionary<string, int>();
        for (int i = 0; i < pLedger.records.Count; i++)
        {
            string word = pLedger.records[i] == null ? null : pLedger.records[i].posthumous;
            if (string.IsNullOrEmpty(word)) continue;
            counts[word] = counts.TryGetValue(word, out int n) ? n + 1 : 1;
        }
        List<string> bad = new List<string>();
        foreach (KeyValuePair<string, int> pair in counts) if (pair.Value > 1) bad.Add(pair.Key + "x" + pair.Value);
        return bad.Count == 0 ? "无" : string.Join("、", bad);
    }

    private static ReignRecord Sample(int pKind, int pYear)
    {
        switch (pKind)
        {
            case 0: return Known(cities: 10, endCities: 12, pop: 100, endPop: 150, won: 4, lost: 1, peace: 0, startYear: pYear);
            case 1: return Known(cities: 10, endCities: 10, pop: 100, endPop: 140, won: 0, lost: 0, peace: 0, startYear: pYear);
            case 2: return Known(cities: 10, endCities: 10, pop: 100, endPop: 100, won: 0, lost: 0, peace: 0, startYear: pYear);
            default: return Known(cities: 10, endCities: 9, pop: 100, endPop: 60, won: 0, lost: 2, peace: 0, startYear: pYear);
        }
    }
}
#endif
