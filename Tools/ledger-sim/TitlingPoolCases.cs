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
        yield return ("Zong pool holds every qualified king without repeating", TitlingTemplePoolHoldsSixtyKings);
        yield return ("Ancestor pool stops before borrowing a 宗 word", TitlingTemplePoolFallsBackAcrossPools);
        yield return ("Posthumous bank additions are attested and reachable", TitlingPosthumousBankIsAttested);
    }

    /// <summary>
    /// 宗字一朝一位一个字：五十六位「五门皆过」的君主各得一不重号的宗字，第五十七位无号。
    /// 宗字用尽宁可无号，既不从池首重来，也不借祖字。
    /// </summary>
    private static void TitlingTemplePoolHoldsSixtyKings(string folder)
    {
        int capacity = ReignTitling.TempleCapacity;
        Check(capacity >= 50, "temple bank holds fifty names: " + capacity);

        // 五类宗字按类分池：中兴三、功类九、德类十五、守成十三、通用十六，合五十六。
        // 一位君主只进自己那一类，故要凑满全池，须让五类都上场。
        List<ReignTitling.TempleFacts> kings = new List<ReignTitling.TempleFacts>();
        for (int i = 0; i < 3; i++) kings.Add(Facts(isRestored: true));
        for (int i = 0; i < 9; i++) kings.Add(Facts(gong: 70f, de: 60f, merit: 80f));
        for (int i = 0; i < 15; i++) kings.Add(Facts(gong: 60f, de: 70f, merit: 80f));
        while (kings.Count < capacity) kings.Add(Facts());
        Equal(capacity, kings.Count, "the five 宗 classes together hold one pool per name");

        HashSet<string> ancestors = new HashSet<string>(ReignTitling.AncestorWords());
        HashSet<string> used = new HashSet<string>();
        for (int i = 0; i < kings.Count; i++)
        {
            string name = ReignTitling.TempleName(kings[i], used);
            Check(!string.IsNullOrEmpty(name), "a qualified king still gets a 宗 name at " + i);
            Check(!ancestors.Contains(name), "a 宗 name is never a 祖 word: " + name);
            Check(used.Add(name), "temple name never repeats across the pool: " + name);
        }
        Equal(capacity, used.Count, "the pool yields one distinct name per qualified king");

        Equal(string.Empty, ReignTitling.TempleName(Facts(), used), "exhaustion leaves the next king untitled");
    }

    /// <summary>
    /// 祖字三池共十四个：创业之主依次取用，池尽即无号；宁可无号，也不落宗字。
    /// </summary>
    private static void TitlingTemplePoolFallsBackAcrossPools(string folder)
    {
        int capacity = ReignTitling.AncestorCapacity;
        Check(capacity >= 10, "the 祖 pools cover a long line: " + capacity);

        HashSet<string> ancestors = new HashSet<string>(ReignTitling.AncestorWords());
        HashSet<string> used = new HashSet<string>();
        for (int i = 0; i < capacity; i++)
        {
            string name = ReignTitling.TempleName(Facts(rank: 0, isFounder: true), used);
            Check(!string.IsNullOrEmpty(name), "a founder still gets a 祖 name at " + i);
            Check(ancestors.Contains(name), "founder words stay inside the 祖 pools: " + name);
            Check(used.Add(name), "founder names never repeat: " + name);
        }
        Equal(capacity, used.Count, "the three 祖 pools hold exactly " + capacity + " words");

        Equal(string.Empty, ReignTitling.TempleName(Facts(rank: 0, isFounder: true), used),
            "an exhausted 祖 pool never borrows a 宗 word");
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
