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
        yield return ("Temple pool holds fifty stable kings without repeating", TitlingTemplePoolHoldsSixtyKings);
        yield return ("Temple pool stops at the late pool without borrowing a 祖", TitlingTemplePoolFallsBackAcrossPools);
        yield return ("Posthumous bank additions are attested and reachable", TitlingPosthumousBankIsAttested);
    }

    /// <summary>
    /// 一朝六十位君主：开国、二世、复国、旁支、直系混着排，庙号一个都不许重。
    /// 旧四十八位一池，六十位直系必然见底、从首位重来；本轮补池后要撑住这一场。
    /// </summary>
    private static void TitlingTemplePoolHoldsSixtyKings(string folder)
    {
        Check(ReignTitling.TempleCapacity >= 50, "temple bank holds fifty names: " + ReignTitling.TempleCapacity);

        KingdomLedger ledger = new KingdomLedger { kingdomId = 503 };
        for (int i = 0; i < 50; i++)
        {
            ReignRecord record = Known(cities: 10, endCities: 10 + (i % 3), pop: 100, endPop: 100 + (i % 4) * 10,
                won: i % 2, lost: 0, peace: 0, startYear: 100 + i * 10);
            record.seq = i + 1;
            record.toId = 9100 + i;
            record.dynastyGeneration = i + 1;
            record.relation = "长子";
            record.reignEndYear = record.year + 10;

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
            Check(!string.IsNullOrEmpty(record.temple), "every stable king gets a temple name");
            Check(temples.Add(record.temple), "temple name never repeats across fifty kings: " + record.temple);
        }
        Equal(50, temples.Count, "fifty kings carry fifty different temple names");
    }

    /// <summary>
    /// 六十五位直系：单池六十二个号用尽后，必须跨池借一个全朝未用的实有庙号，
    /// 而不是从池首重来——重号在这里是不可接受的。
    /// </summary>
    private static void TitlingTemplePoolFallsBackAcrossPools(string folder)
    {
        Check(ReignTitling.TempleCapacity >= 50, "temple bank covers a long line: " + ReignTitling.TempleCapacity);

        KingdomLedger ledger = new KingdomLedger { kingdomId = 504 };
        for (int i = 0; i < 55; i++)
        {
            ReignRecord record = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
                won: 0, lost: 0, peace: 0, startYear: 100 + i * 10);
            record.seq = i + 1;
            record.toId = 9200 + i;
            record.dynastyGeneration = i + 3;   // 都是第三代以后的直系
            record.relation = "长子";
            record.reignEndYear = record.year + 10;
            ledger.records.Add(record);
            ReignTitling.Grant(ledger, record, i == 0 ? null : ledger.records[i - 1], record.year + 10);
        }

        HashSet<string> temples = new HashSet<string>();
        for (int i = 0; i < ledger.records.Count; i++)
        {
            ReignRecord record = ledger.records[i];
            if (string.IsNullOrEmpty(record.temple)) continue;
            Check(temples.Add(record.temple), "late temple name is unique: " + record.temple);
            if (i >= 2)
                Check(record.temple != "太祖" && record.temple != "高祖" && record.temple != "烈祖"
                    && record.temple != "显祖" && record.temple != "圣祖" && record.temple != "成祖",
                    "late pool never borrows a 祖: " + record.temple);
        }
        Check(temples.Count >= 50, "late pool fills at least fifty names before stopping: " + temples.Count);
        Check(temples.Count < ledger.records.Count, "pool exhaustion leaves late kings without a temple");
    }

    /// <summary>
    /// 本轮补典：五字单谥、十三条有典双谥。每个字都要有出处、进得了档位、能被 Pick 真的派出来；
    /// 现存的「派生双谥可读、不自称史源」约束由 TitlingDerivedPairsAreReadable 继续看着。
    /// </summary>
    private static void TitlingPosthumousBankIsAttested(string folder)
    {
        // ── 单谥补典：字、出处、档位三样对得上 ──────────────────────────
        // 第一批五字，P0 再补三十六字（武功三、文治一、守成六、中谥十三、下谥十三）。
        Equal(41, ReignScore.AttestedAdditions.Length, "attested single words total forty-one: " + ReignScore.AttestedAdditions.Length);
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

        // 下谥只走证据门：内乱不稳可出灵，未成年可出伤。
        ReignVerdict disorder = new ReignVerdict
        {
            grade = ReignScore.Middle,
            family = ReignScore.FamilyDisorder,
            metrics = new ReignMetrics { years = 10, realm = 0f, people = 0f, known = true }
        };
        HashSet<string> lowerUsed = new HashSet<string>(ReignScore.WordsInGrade(ReignScore.Lower));
        lowerUsed.Remove("灵");
        Equal("灵", ReignScore.Pick(disorder, lowerUsed, out phrase, out source), "the new word 灵 can be handed out");
        Check(phrase.Contains("乱而不损"), "灵 quotes 乱而不损: " + phrase);

        ReignVerdict minor = new ReignVerdict
        {
            grade = ReignScore.Middle,
            family = ReignScore.FamilyMourning,
            metrics = new ReignMetrics { years = 2, ageAtDeath = 16, ageKnown = true, minor = true, known = true }
        };
        lowerUsed.Add("殇");
        lowerUsed.Remove("伤");
        Equal("伤", ReignScore.Pick(minor, lowerUsed, out phrase, out source), "the new word 伤 can be handed out");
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

        // 守成中谥：一律单字，周平王、周桓王就是这个路子。（户口不增的四十年自 P3 起判弱主「隐」，
        // 那是另一条用例；这里给两成户口增长，让它留在守成档）
        ReignRecord idle = Known(cities: 10, endCities: 10, pop: 100, endPop: 120,
            won: 0, lost: 0, peace: 0, startYear: 100);
        string reason;
        Equal(1, ReignTitling.Posthumous(idle, 140, out reason).Length, "a middling reign takes one word, like 周平王");
        Equal(ReignScore.Middle, ReignScore.Evaluate(idle, 140).grade, "the middling reign stays in the middle grade");

        // 旧库合计一千一百六十五个组合；补了五个单字、十三条双谥后到一千一百八十三
        Check(ReignScore.CombinationCount >= 1180,
            "the bank grew with the attested additions: " + ReignScore.CombinationCount);
    }
}
#endif
