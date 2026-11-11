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

    /// <summary>
    /// 国号调参用：dotnet run -- --dump-realms 拿 word_libraries 里全部国名 / 城名 / 国名后缀
    /// 真跑一遍 RealmName，把字数分布、重号、抽样写到 realms.txt（UTF-8）。控制台是 GBK，中文会乱码。
    /// </summary>
    private static void DumpRealms()
    {
        string library = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "word_libraries"));
        if (!Directory.Exists(library))
        {
            Console.WriteLine("word_libraries not found at " + library);
            return;
        }

        List<string> suffixes = new List<string>();
        foreach (string file in Directory.GetFiles(library, "*国名后缀.txt", SearchOption.AllDirectories))
        {
            suffixes.AddRange(ReadWords(file));
        }

        List<string> names = new List<string>();
        foreach (string file in Directory.GetFiles(library, "*国名.txt", SearchOption.AllDirectories))
        {
            foreach (string word in ReadWords(file))
            {
                names.Add(word);
                // 游戏里国名是「国名 + 国名后缀」拼出来的，所以两种都要过一遍
                foreach (string suffix in suffixes) names.Add(word + suffix);
            }
        }

        Dictionary<string, int> counts = new Dictionary<string, int>();
        Dictionary<string, string> first = new Dictionary<string, string>();
        int[] histogram = new int[4];
        List<string> lines = new List<string>();

        for (int i = 0; i < names.Count; i++)
        {
            string realm = RealmName.FromName(names[i]);
            if (string.IsNullOrEmpty(realm)) continue;

            int length = realm.Length;
            histogram[length < 3 ? length : 3]++;

            counts[realm] = counts.TryGetValue(realm, out int n) ? n + 1 : 1;
            if (!first.ContainsKey(realm)) first[realm] = names[i];
        }

        List<KeyValuePair<string, int>> ranked = new List<KeyValuePair<string, int>>(counts);
        ranked.Sort((a, b) => b.Value.CompareTo(a.Value));

        lines.Add("国号派生实测：word_libraries 全部「国名」与「国名+国名后缀」");
        lines.Add("样本 " + names.Count + " 条，得国号 " + counts.Count + " 个");
        lines.Add("字数：一字 " + histogram[1] + "，两字 " + histogram[2] + "，三字以上 " + histogram[3]);
        lines.Add(string.Empty);
        lines.Add("── 重号最多的二十个（同号不同国，史书也这样：两个「秦」隔着几百年） ──");
        for (int i = 0; i < ranked.Count && i < 20; i++)
        {
            lines.Add("  " + ranked[i].Key + " ×" + ranked[i].Value + "　例：" + first[ranked[i].Key]);
        }

        lines.Add(string.Empty);
        lines.Add("── 抽样四十条（原名 → 国号） ──");
        int step = Math.Max(1, names.Count / 40);
        for (int i = 0; i < names.Count && lines.Count < 200; i += step)
        {
            lines.Add("  " + names[i] + " → " + RealmName.FromName(names[i]));
        }

        lines.Add(string.Empty);
        lines.Add("── 城名当国号（开国取都城） ──");
        foreach (string file in Directory.GetFiles(library, "*城名.txt", SearchOption.AllDirectories))
        {
            List<string> cities = ReadWords(file);
            for (int i = 0; i < cities.Count && i < 60; i += 10)
            {
                lines.Add("  " + cities[i] + " → " + RealmName.FromName(cities[i]));
            }
        }

        lines.Add(string.Empty);
        lines.Add("── 国名剥号（国号只从国名来，不取族姓、不取都城） ──");
        string[] kingdoms =
        {
            "琉璃甸国", "金狼庭国", "黑水靺鞨国", "乌秅国", "乌贪訾离国",
            "吐火罗国", "元帝国", "陈帝国", "齐朝", "大唐国", "天池灵境"
        };
        foreach (string kingdom in kingdoms)
        {
            lines.Add("  " + kingdom + " → " + RealmName.Derive(kingdom));
        }

        File.WriteAllText("realms.txt", string.Join(Environment.NewLine, lines), new UTF8Encoding(false));
        Console.WriteLine("realms.txt written, " + counts.Count + " distinct realm names from " + names.Count + " samples");
    }

    private static List<string> ReadWords(string pFile)
    {
        List<string> words = new List<string>();
        foreach (string line in File.ReadAllLines(pFile, Encoding.UTF8))
        {
            string word = line.Trim();
            if (word.Length > 0 && !word.StartsWith("#")) words.Add(word);
        }

        return words;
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
