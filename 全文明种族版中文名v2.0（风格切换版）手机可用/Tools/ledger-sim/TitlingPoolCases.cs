#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.debug;

namespace LedgerSim;

/// <summary>
/// 名号池的容量与出处用例。与 TitlingCases 的规则用例分开：那一组钉死「一位君主该叫什么」，
/// 这一组钉死「一朝六十位君主不重号」与「补进字库的每个字都有出处」。
/// </summary>
internal static partial class Program
{
    /// <summary>工作包 C：谥法字库与庙号池（有出处 / 一朝不重号）。</summary>
    private static IEnumerable<(string Name, Action<string> Run)> TitlingPoolCases()
    {
        yield return ("Temple pool holds sixty kings without repeating", TitlingTemplePoolHoldsSixtyKings);
        yield return ("Temple pool borrows across pools when one pool is spent", TitlingTemplePoolFallsBackAcrossPools);
        yield return ("Posthumous bank additions are attested and reachable", TitlingPosthumousBankIsAttested);
    }

    /// <summary>
    /// 一朝六十位君主：开国、二世、复国、旁支、直系混着排，庙号一个都不许重。
    /// 旧四十八位一池，六十位直系必然见底、从首位重来；本轮补池后要撑住这一场。
    /// </summary>
    private static void TitlingTemplePoolHoldsSixtyKings(string folder)
    {
        Check(ReignTitling.TempleCapacity >= 60, "temple bank holds sixty names: " + ReignTitling.TempleCapacity);

        KingdomLedger ledger = new KingdomLedger { kingdomId = 503 };
        for (int i = 0; i < 60; i++)
        {
            ReignRecord record = Known(cities: 10, endCities: 10 + (i % 3), pop: 100, endPop: 100 + (i % 4) * 10,
                won: i % 2, lost: 0, peace: 0, startYear: 100 + i * 10);
            record.seq = i + 1;
            record.toId = 9100 + i;
            record.dynastyGeneration = i + 1;
            record.relation = "长子";

            if (i == 0)
            {
                record.dynastyGeneration = 1;
                record.relation = "首任";
            }
            else if (i == 1)
            {
                record.dynastyGeneration = 2;
            }
            else if (i <= 4)
            {
                // 三次复国：走复国池
                record.dynastyGeneration = 5 + i;
                record.restored = true;
            }
            else if (i <= 14)
            {
                // 十位旁支入继：走旁支池
                record.relation = "侄孙";
            }

            ledger.records.Add(record);
            ReignTitling.Grant(ledger, record, i == 0 ? null : ledger.records[i - 1], record.year + 10);
        }

        HashSet<string> temples = new HashSet<string>();
        for (int i = 0; i < ledger.records.Count; i++)
        {
            ReignRecord record = ledger.records[i];
            Check(!string.IsNullOrEmpty(record.temple), "every king in the sixty gets a temple name");
            Check(temples.Add(record.temple), "temple name never repeats across sixty kings: " + record.temple);
        }
        Equal(60, temples.Count, "sixty kings carry sixty different temple names");
    }

    /// <summary>
    /// 六十五位直系：单池六十二个号用尽后，必须跨池借一个全朝未用的实有庙号，
    /// 而不是从池首重来——重号在这里是不可接受的。
    /// </summary>
    private static void TitlingTemplePoolFallsBackAcrossPools(string folder)
    {
        Check(ReignTitling.TempleCapacity >= 65, "temple bank covers a sixty-five reign line: " + ReignTitling.TempleCapacity);

        KingdomLedger ledger = new KingdomLedger { kingdomId = 504 };
        for (int i = 0; i < 65; i++)
        {
            ReignRecord record = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
                won: 0, lost: 0, peace: 0, startYear: 100 + i * 10);
            record.seq = i + 1;
            record.toId = 9200 + i;
            record.dynastyGeneration = i + 3;   // 都是第三代以后的直系
            record.relation = "长子";
            ledger.records.Add(record);
            ReignTitling.Grant(ledger, record, i == 0 ? null : ledger.records[i - 1], record.year + 10);
        }

        HashSet<string> temples = new HashSet<string>();
        for (int i = 0; i < ledger.records.Count; i++)
        {
            Check(!string.IsNullOrEmpty(ledger.records[i].temple), "every king past the pool still gets a temple name");
            Check(temples.Add(ledger.records[i].temple), "borrowed temple name is unique: " + ledger.records[i].temple);
        }
        Equal(65, temples.Count, "sixty-five kings carry sixty-five different temple names");
        // 跨池先借祖号：太祖还没人用，第六十三位应当拿它
        Check(temples.Contains("太祖"), "the overflow borrows a founder temple name first");
    }

    /// <summary>
    /// 本轮补典：五字单谥、十三条有典双谥。每个字都要有出处、进得了档位、能被 Pick 真的派出来；
    /// 现存的「派生双谥可读、不自称史源」约束由 TitlingDerivedPairsAreReadable 继续看着。
    /// </summary>
    private static void TitlingPosthumousBankIsAttested(string folder)
    {
        // ── 单谥补典：字、出处、档位三样对得上 ──────────────────────────
        Equal(5, ReignScore.AttestedAdditions.Length, "this round added five attested single words: " + ReignScore.AttestedAdditions.Length);
        for (int i = 0; i < ReignScore.AttestedAdditions.Length; i++)
        {
            string word = ReignScore.AttestedAdditions[i];
            Check(ReignScore.HasWord(word), "added word is in the bank: " + word);
            Check(!string.IsNullOrEmpty(ReignScore.WordSource(word)), "added word cites a source: " + word);
            bool graded = false;
            for (int grade = ReignScore.Lower; grade <= ReignScore.Upper; grade++)
            {
                if (Array.IndexOf(ReignScore.WordsInGrade(grade), word) >= 0) graded = true;
            }
            Check(graded, "added word sits in one grade: " + word);
        }

        // ── 有典双谥：每一条都得有史实人物作注 ──────────────────────────
        Check(ReignScore.PairCount >= 38, "attested pairs grew to thirty-eight: " + ReignScore.PairCount);
        for (int i = 0; i < ReignScore.PairCount; i++)
        {
            string pair = ReignScore.PairText(i);
            Equal(2, pair.Length, "attested pair is two characters: " + pair);
            Check(!string.IsNullOrEmpty(ReignScore.PairSource(i)), "attested pair cites a source: " + pair);
        }

        string phrase;
        string source;

        // 武功最盛：旧号尽被占去，北魏宣武帝这条新典顶上
        ReignRecord conqueror = Known(cities: 10, endCities: 15, pop: 100, endPop: 150,
            won: 4, lost: 0, peace: 0, startYear: 100);
        ReignVerdict high = ReignScore.Evaluate(conqueror, 130);
        HashSet<string> highUsed = new HashSet<string> { "孝武", "昭襄", "庄襄", "威烈", "武灵", "昭烈", "光武", "武成" };
        Equal("宣武", ReignScore.Pick(high, highUsed, out phrase, out source), "the attested pair 宣武 tops the martial bank");
        Check(source.Contains("北魏宣武帝"), "宣武 cites 北魏宣武帝: " + source);
        Check(phrase.Contains("圣善周闻"), "宣武 quotes the 谥法 entry: " + phrase);

        // 下谥：灵、伤都是新字，把旧下谥字占掉后应当轮到它们
        ReignRecord fallen = Known(cities: 10, endCities: 9, pop: 100, endPop: 60,
            won: 0, lost: 2, peace: 0, startYear: 100);
        ReignVerdict low = ReignScore.Evaluate(fallen, 120);
        Equal(ReignScore.Lower, low.grade, "the fallen reign is judged lower");

        HashSet<string> lowerUsed = new HashSet<string>(ReignScore.WordsInGrade(ReignScore.Lower));
        lowerUsed.Remove("灵");
        Equal("灵", ReignScore.Pick(low, lowerUsed, out phrase, out source), "the new word 灵 can be handed out");
        Check(phrase.Contains("乱而不损"), "灵 quotes 乱而不损: " + phrase);

        lowerUsed.Add("灵");
        lowerUsed.Remove("伤");
        Equal("伤", ReignScore.Pick(low, lowerUsed, out phrase, out source), "the new word 伤 can be handed out");
        Check(phrase.Contains("未家短折"), "伤 quotes 未家短折: " + phrase);

        // 中谥：神只作单字，不得派生出「孝神」
        ReignRecord quiet = Known(cities: 10, endCities: 10, pop: 100, endPop: 125,
            won: 0, lost: 0, peace: 0, startYear: 100);
        ReignVerdict middle = ReignScore.Evaluate(quiet, 120);
        Equal(ReignScore.Middle, middle.grade, "the quiet reign is judged middle");
        Equal(ReignScore.FamilyCivil, middle.family, "the quiet reign is judged civil");

        HashSet<string> middleUsed = new HashSet<string>(ReignScore.WordsInGrade(ReignScore.Middle));
        middleUsed.Remove("神");
        for (int i = 0; i < ReignScore.PairCount; i++) middleUsed.Add(ReignScore.PairText(i));
        // 中谥的候选不止本档字，还借用「安、定、静、简、夷、靓」这些温和上谥；
        // 每个字又能配一组派生前缀。把全部派生号一次占掉，才轮得到「神」作单字，
        // 也顺带证明「神」不会被派生成「孝神」。
        for (int grade = ReignScore.Lower; grade <= ReignScore.Upper; grade++)
        {
            string[] words = ReignScore.WordsInGrade(grade);
            for (int i = 0; i < words.Length; i++)
            {
                string[] prefixes = ReignScore.Prefixes(words[i], grade);
                if (prefixes == null) continue;
                for (int k = 0; k < prefixes.Length; k++) middleUsed.Add(prefixes[k] + words[i]);
            }
        }
        Equal("神", ReignScore.Pick(middle, middleUsed, out phrase, out source), "the new word 神 can be handed out as one word");
        Check(phrase.Contains("民无能名"), "神 quotes 民无能名: " + phrase);
        Check(string.IsNullOrEmpty(source), "single words do not claim a historical source");

        // 守成中谥：汉和帝这条新典要真的接住旧用例里的那一手定谥
        ReignRecord idle = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        string reason;
        Equal("孝和", ReignTitling.Posthumous(idle, 140, out reason), "the attested pair 孝和 keeps the handover title");
        Check(reason.Contains("汉和帝"), "孝和 cites 汉和帝: " + reason);

        // 旧库合计一千一百六十五个组合；补了五个单字、十三条双谥后到一千一百八十三
        Check(ReignScore.CombinationCount >= 1180,
            "the bank grew with the attested additions: " + ReignScore.CombinationCount);
    }
}
#endif
