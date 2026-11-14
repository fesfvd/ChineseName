#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.debug;

namespace LedgerSim;

/// <summary>
/// 名号与编年的纯逻辑用例。全部直接构造 ReignRecord，不经过游戏对象——
/// 这几条规则（年号唯一、庙号按世系、谥号按事实）本来就不该依赖 World。
/// </summary>
internal static partial class Program
{
    private static void TitlingEraIsUnique(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 500 };

        for (int i = 0; i < 5; i++)
        {
            ReignRecord record = new ReignRecord { seq = i + 1, year = 100 + i * 10, toId = 7000 + i, dynastyGeneration = i + 1 };
            ledger.records.Add(record);
            ReignTitling.Grant(ledger, record, i == 0 ? null : ledger.records[i - 1], record.year);
        }

        HashSet<string> seen = new HashSet<string>();
        for (int i = 0; i < ledger.records.Count; i++)
        {
            string era = ledger.records[i].era;
            Equal(2, era.Length, "era is two characters: " + era);
            Check(seen.Add(era), "era is unique inside the kingdom: " + era);
        }

        // 同一 input 重算必须得到同一个年号：读档不能因为随机源不同而改名
        KingdomLedger replay = new KingdomLedger { kingdomId = 500 };
        ReignRecord first = new ReignRecord { seq = 1, year = 100, toId = 7000, dynastyGeneration = 1 };
        replay.records.Add(first);
        ReignTitling.Grant(replay, first, null, first.year);
        Equal(ledger.records[0].era, first.era, "era generation is deterministic");
    }

    private static void TitlingTempleRules(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 500 };
        ReignRecord founder = new ReignRecord { year = 1, reignEndYear = 20, deathAge = 50, posthumous = "武" };
        ReignRecord second = new ReignRecord { year = 20, reignEndYear = 30, deathAge = 40, posthumous = "文" };
        ReignRecord later = new ReignRecord { year = 30, reignEndYear = 45, deathAge = 40, posthumous = "成" };
        ReignRecord restored = new ReignRecord { year = 45, reignEndYear = 70, deathAge = 50, posthumous = "宣", restored = true };
        ledger.records.Add(founder);
        ledger.records.Add(second);
        ledger.records.Add(later);
        ledger.records.Add(restored);

        Equal("太祖", ReignTitling.Temple(ledger, founder, null), "founder is 太祖");
        Equal("太宗", ReignTitling.Temple(ledger, second, null), "adult second ruler is 太宗");
        Equal("显宗", ReignTitling.Temple(ledger, later, null), "later stable ruler gets a 宗号");
        Equal("中宗", ReignTitling.Temple(ledger, restored, null), "restoration is 中宗");

        // 兄终弟及仍是第二任：不得因为 generation 还是 1 就发高祖。
        KingdomLedger siblingLedger = new KingdomLedger { kingdomId = 502 };
        ReignRecord first = new ReignRecord { year = 1, reignEndYear = 20, deathAge = 50, posthumous = "武" };
        ReignRecord sibling = new ReignRecord { year = 20, reignEndYear = 30, deathAge = 40, posthumous = "文", dynastyGeneration = 1 };
        siblingLedger.records.Add(first);
        siblingLedger.records.Add(sibling);
        Equal("太宗", ReignTitling.Temple(siblingLedger, sibling, null), "sibling second ruler is 太宗, not 高祖");

        HashSet<string> used = new HashSet<string> { "太祖" };
        Equal("太宗", ReignTitling.Temple(ledger, second, used), "used founder temple is skipped");

        ReignRecord bad = new ReignRecord { year = 30, reignEndYear = 45, deathAge = 40, posthumous = "殇" };
        KingdomLedger badLedger = new KingdomLedger { kingdomId = 503 };
        badLedger.records.Add(new ReignRecord { year = 1, reignEndYear = 20, deathAge = 50, posthumous = "武" });
        badLedger.records.Add(new ReignRecord { year = 20, reignEndYear = 30, deathAge = 40, posthumous = "文" });
        badLedger.records.Add(bad);
        Equal(string.Empty, ReignTitling.Temple(badLedger, bad, null), "殇/伤 gets no temple");

        KingdomLedger ephemeral = new KingdomLedger { kingdomId = 504 };
        ReignRecord one = new ReignRecord { year = 100, reignEndYear = 101, deathAge = 30, posthumous = "武" };
        ephemeral.records.Add(one);
        Equal(string.Empty, ReignTitling.Temple(ephemeral, one, null), "one-year 草头王 gets no temple");
    }

    private static void TitlingPosthumousRules(string folder)
    {
        string reason;

        // 战功最著：五战四胜、开疆两城 —— 武功上谥，功德 83 分未过双谥线，读作单谥「武」。
        ReignRecord martial = Known(cities: 10, endCities: 12, pop: 100, endPop: 150,
            won: 4, lost: 1, peace: 0, startYear: 100);
        Equal("武", ReignTitling.Posthumous(martial, 130, out reason), "conquest reads a single word 武");
        Check(reason.Contains("刚强直理"), "reason quotes the 谥法 entry: " + reason);
        Check(reason.Contains("战 0.55"), "reason quotes the war metric: " + reason);
        Check(!ReignScore.IsPremium(ReignScore.Evaluate(martial, 130)),
            "an 83-point reign stays at one word");

        // 三城全取 —— 辟地有德曰襄
        ReignRecord annex = Known(cities: 10, endCities: 13, pop: 100, endPop: 150,
            won: 4, lost: 1, peace: 0, startYear: 100);
        Equal("昭襄", ReignTitling.Posthumous(annex, 130, out reason), "annexation is 昭襄");
        Check(reason.Contains("秦昭襄王"), "annexation cites 秦昭襄王: " + reason);
        Check(ReignScore.IsPremium(ReignScore.Evaluate(annex, 130)),
            "a 87-point reign earns the second word");

        // 无战而拓地四城，仍以辟地称
        ReignRecord expansion = Known(cities: 10, endCities: 14, pop: 100, endPop: 160,
            won: 0, lost: 0, peace: 0, startYear: 100);
        Equal("武成", ReignTitling.Posthumous(expansion, 140, out reason), "bloodless expansion is 武成");

        // 败绩丧地：可称哀/愍/悼，但不自动落成厉/炀/丑
        ReignRecord defeat = Known(cities: 10, endCities: 9, pop: 100, endPop: 60,
            won: 0, lost: 2, peace: 0, startYear: 100);
        string defeatWord = ReignTitling.Posthumous(defeat, 120, out reason);
        Check(ReignScore.Evaluate(defeat, 120).grade == ReignScore.Middle, "defeat stays middle, not a dark lower");
        Check("哀愍悼怀平".IndexOf(defeatWord, StringComparison.Ordinal) >= 0,
            "defeat reads as mourning, not 厉/炀/丑: " + defeatWord);

        // 户口腰斩、只余和议：可称哀/愍，不自动判恶
        ReignRecord collapse = Known(cities: 10, endCities: 7, pop: 100, endPop: 40,
            won: 0, lost: 0, peace: 1, startYear: 100);
        Check(ReignScore.Evaluate(collapse, 120).grade == ReignScore.Middle, "collapse stays middle");
        ReignTitling.Posthumous(collapse, 120, out reason);
        Check("哀愍悼怀平".IndexOf(ReignTitling.Posthumous(collapse, 120, out reason), StringComparison.Ordinal) >= 0,
            "collapse reads as mourning: " + reason);

        // 户口增长而无战：文治上谥
        ReignRecord growth = Known(cities: 10, endCities: 10, pop: 100, endPop: 140,
            won: 0, lost: 0, peace: 0, startYear: 100);
        Equal("文", ReignTitling.Posthumous(growth, 150, out reason), "growth without war is the single word 文");

        // 无功无过、户口不增、在位长久：P3 起判弱主「隐」，不再是守成平谥（设计单 R4）
        ReignRecord idle = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        string idleWord = ReignTitling.Posthumous(idle, 140, out reason);
        Equal("隐", idleWord, "long idle reign without growth reads 隐: " + reason);
        // 户口略增即为守成：同一份无为记录加上 20% 户口，就该拿守成平谥
        ReignRecord mild = Known(cities: 10, endCities: 10, pop: 100, endPop: 120,
            won: 0, lost: 0, peace: 0, startYear: 100);
        string mildWord = ReignTitling.Posthumous(mild, 140, out reason);
        Check("和安靖定静".IndexOf(mildWord, StringComparison.Ordinal) >= 0,
            "long mild reign stays a steady middle word: " + mildWord);
        // 短祚但年龄未知：P3 起按 R8 分流到悼/愍，仍然不落殇、也不判恶
        ReignVerdict shortIdle = ReignScore.Evaluate(idle, 101);
        Check(shortIdle.family != ReignScore.FamilyDark, "short reign without age does not fall to a dark word");
        Equal(TitlingAxes.RouteShort, shortIdle.route, "short reign routes to 短祚");
        Check("殇伤冲".IndexOf(ReignTitling.Posthumous(idle, 101, out reason), StringComparison.Ordinal) < 0,
            "unknown age is never 殇: " + reason);
        Equal(ReignScore.Middle, shortIdle.grade, "short idle reign stays middle");

        ReignRecord unknown = new ReignRecord { year = 100, statsKnown = false };
        Equal("平", ReignTitling.Posthumous(unknown, 140, out reason), "missing data is 平");
        Check(reason.Contains("失载"), "missing data says so: " + reason);

        // 字库本身：单字九十以上、双谥二十条以上，三档都有字可用
        Check(ReignScore.WordCount >= 90, "word bank holds at least 90 words: " + ReignScore.WordCount);
        Check(ReignScore.PairCount >= 20, "attested double posthumous pairs: " + ReignScore.PairCount);
        Check(ReignScore.UpperCount >= 20 && ReignScore.MiddleCount >= 5 && ReignScore.LowerCount >= 5,
            "every grade has words: " + ReignScore.UpperCount + "/" + ReignScore.MiddleCount + "/" + ReignScore.LowerCount);

        // 功德随疆域单调：同样的底子，多两城一定不比少两城差
        float small = ReignScore.Evaluate(Known(cities: 10, endCities: 11, pop: 100, endPop: 120,
            won: 2, lost: 1, peace: 0, startYear: 100), 130).merit;
        float large = ReignScore.Evaluate(Known(cities: 10, endCities: 13, pop: 100, endPop: 120,
            won: 2, lost: 1, peace: 0, startYear: 100), 130).merit;
        Check(large > small, "merit grows with territory: " + small.ToString("0.0") + " -> " + large.ToString("0.0"));

        // 定谥可复现
        ReignVerdict once = ReignScore.Evaluate(martial, 130);
        ReignVerdict twice = ReignScore.Evaluate(martial, 130);
        Check(once.grade == twice.grade && Math.Abs(once.merit - twice.merit) < 0.001f, "verdict is deterministic");
    }


    /// <summary>
    /// 一个王朝四十位君主：庙号与谥号都不许重号。
    /// 旧实现让直系在「世宗/高宗」之间轮转，一个王朝会出现一堆世宗——这条用例就是钉死它。
    /// </summary>
    private static void TitlingNeverRepeatsInsideDynasty(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 502 };

        for (int i = 0; i < 40; i++)
        {
            ReignRecord record = Known(cities: 10, endCities: 10 + (i % 3), pop: 100, endPop: 100 + (i % 4) * 10,
                won: i % 2, lost: 0, peace: 0, startYear: 100 + i * 10);
            record.seq = i + 1;
            record.toId = 9000 + i;
            record.dynastyGeneration = i + 1;
            record.relation = i % 5 == 4 ? "侄孙" : "长子";
            record.reignEndYear = record.year + 10;
            ledger.records.Add(record);
            ReignTitling.Grant(ledger, record, i == 0 ? null : ledger.records[i - 1], record.year + 10);
            if (i > 0)
            {
                string reason;
                ReignRecord previous = ledger.records[i - 1];
                previous.posthumous = ReignTitling.Posthumous(previous, record.year,
                    ReignTitling.UsedPosthumous(ledger, previous), out reason);
                previous.posthumousReason = reason;
                previous.temple = ReignTitling.Temple(ledger, previous,
                    ReignTitling.UsedTemples(ledger, previous));
                previous.posthumousFinalized = true;
            }
        }

        HashSet<string> temples = new HashSet<string>();
        HashSet<string> posthumous = new HashSet<string>();
        for (int i = 0; i < ledger.records.Count; i++)
        {
            ReignRecord record = ledger.records[i];
            Check(!string.IsNullOrEmpty(record.temple), "every king gets a temple name");
            Check(temples.Add(record.temple), "temple name never repeats inside one dynasty: " + record.temple);

            if (i == ledger.records.Count - 1) continue;   // 末任还没卸任，尚未定谥
            Check(!string.IsNullOrEmpty(record.posthumous), "outgoing kings all get a posthumous name");
            Check(posthumous.Add(record.posthumous),
                "posthumous name never repeats inside one dynasty: " + record.posthumous);
        }

        Check(temples.Count >= 38, "forty reigns spread over the temple pool: " + temples.Count);
        Check(posthumous.Count >= 38, "thirty-nine reigns spread over the name pool: " + posthumous.Count);
    }

    /// <summary>史实双谥用完之后必须能派生出新号，且两个字都有谥法解、判据里都写出来。</summary>
    private static void TitlingDerivedPairsAreReadable(string folder)
    {
        Check(ReignScore.CombinationCount >= 800,
            "name bank expands well past the attested pairs: " + ReignScore.CombinationCount);

        // 只有功德过线的上谥才走双谥：开疆三城（87 分）这一路
        ReignRecord annex = Known(cities: 10, endCities: 13, pop: 100, endPop: 150,
            won: 4, lost: 1, peace: 0, startYear: 100);
        ReignVerdict verdict = ReignScore.Evaluate(annex, 130);
        Check(ReignScore.IsPremium(verdict), "derived pairs only start from a premium verdict");

        // 这条事功本来会命中「孝武」「昭襄」「庄襄」「宣武」「武烈」，先把它们占掉
        HashSet<string> used = new HashSet<string> { "孝武", "昭襄", "庄襄", "宣武", "武烈", "武灵", "威烈", "昭烈" };

        string phrase;
        string source;
        string derived = ReignScore.Pick(verdict, used, out phrase, out source);

        Equal(2, derived.Length, "used-up attested pairs fall back to a derived pair: " + derived);
        Check(ReignScore.HasWord(derived.Substring(0, 1)), "prefix has a 谥法 entry: " + derived);
        Check(ReignScore.HasWord(derived.Substring(1, 1)), "main word has a 谥法 entry: " + derived);
        Check(phrase.Contains("；"), "derived pair quotes both entries: " + phrase);
        Check(string.IsNullOrEmpty(source), "derived pairs do not invent a historical source");

        // 再占掉这个派生号，应当换一个前缀而不是重号
        used.Add(derived);
        string next = ReignScore.Pick(verdict, used, out phrase, out source);
        Check(next != derived, "the next king gets a different derived name: " + next);
    }

    private static void TitlingGrantWritesBackToPrevious(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 501 };
        ReignRecord first = Known(cities: 10, endCities: 12, pop: 100, endPop: 150,
            won: 4, lost: 1, peace: 0, startYear: 100);
        first.seq = 1;
        first.toId = 8101;
        first.dynastyGeneration = 1;
        ledger.records.Add(first);

        ReignRecord second = new ReignRecord { seq = 2, year = 130, toId = 8102, dynastyGeneration = 2, statsKnown = true };
        ledger.records.Add(second);
        ReignTitling.Grant(ledger, second, first, 130);

        Equal(string.Empty, first.posthumous, "handover alone does not prove death");
        Equal(string.Empty, first.posthumousReason, "no premature death verdict");
        Equal(string.Empty, first.Regnal, "living retired king has no posthumous title");
        Check(second.events.Exists(e => e.kind == ReignEvent.ACCESSION), "accession becomes an event");
        Check(second.events[0].text.Contains(second.era), "accession event quotes the era");

        // 年号与庙号随存档走
        Equal(second.era, ReignTitling.UsedEras(ledger, 0, ledger.records.Count).Contains(second.era)
            ? second.era : string.Empty, "era is registered in the ledger");
    }

    private static void TitlingWarEventText(string folder)
    {
        ReignRecord record = new ReignRecord { year = 100 };

        // 我攻：胜写「王伐 X，克之」，败写「王伐 X，败绩」。
        ReignTitling.AddWarEvent(record, 105, LineageLedger.WAR_WON, "西羌", 12, 340,
            ReignTitling.STANCE_ATTACKER);
        Equal(1, record.events.Count, "one event per outcome");
        Check(record.events[0].text.Contains("王伐西羌"), "attacker win reads as an expedition: " + record.events[0].text);
        Check(record.events[0].text.Contains("我折 12"), "losses are quoted: " + record.events[0].text);

        // 我守：胜不得写「伐 X」——旧实现把守方胜利写成攻方，是事实错误。
        ReignTitling.AddWarEvent(record, 106, LineageLedger.WAR_WON, "北狄", 5, 9,
            ReignTitling.STANCE_DEFENDER);
        Check(record.events[1].text.Contains("北狄来伐"), "defender win reads as a defence: " + record.events[1].text);
        Check(record.events[1].text.Contains("王御之"), "defender win names the ruler: " + record.events[1].text);
        Check(!record.events[1].text.Contains("伐北狄"), "defender win is not written as an expedition: " + record.events[1].text);

        // 盟友/第三方：只写「与 X 战」，不冒充攻守。
        ReignTitling.AddWarEvent(record, 107, LineageLedger.WAR_LOST, "犬戎", 0, 0,
            ReignTitling.STANCE_ALLY);
        Check(record.events[2].text.Contains("王与犬戎战"), "ally reads as a shared war: " + record.events[2].text);
        Check(!record.events[2].text.Contains("伐犬戎"), "ally is not written as an expedition: " + record.events[2].text);

        // 未知立场：不声称攻守；旧事件/判定失败走这一路。
        ReignTitling.AddWarEvent(record, 108, LineageLedger.WAR_WON, "南蛮", 0, 0);
        Check(record.events[3].text.Contains("与南蛮战"), "unknown stance stays neutral: " + record.events[3].text);
        Check(!record.events[3].text.Contains("伐南蛮"), "unknown stance does not claim an attack: " + record.events[3].text);

        ReignTitling.AddWarEvent(record, 109, LineageLedger.WAR_PEACE, string.Empty, 0, 0);
        Check(record.events[4].text.Contains("邻国"), "unknown opponent falls back: " + record.events[4].text);
    }

    private static ReignRecord Known(int cities, int endCities, int pop, int endPop,
                                     int won, int lost, int peace, int startYear)
    {
        return new ReignRecord
        {
            year = startYear,
            statsKnown = true,
            reignCities = cities,
            endCities = endCities,
            reignPopulation = pop,
            endPopulation = endPop,
            warWon = won,
            warLost = lost,
            warPeace = peace
        };
    }
}
#endif