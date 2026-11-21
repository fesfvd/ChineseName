#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.constants;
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

    /// <summary>
    /// 入账路径：即位只发年号，庙号在死后按功（祖）与德（宗）判；一代草头王与未立朝者不得创业。
    /// </summary>
    private static void TitlingTempleRules(string folder)
    {
        KingdomLedger live = new KingdomLedger { kingdomId = 500 };
        ReignRecord first = new ReignRecord { seq = 1, year = 1, toId = 7001, dynastyGeneration = 1 };
        live.records.Add(first);
        ReignTitling.Grant(live, first, null, first.year);
        Check(!string.IsNullOrEmpty(first.era), "accession still gets an era: " + first.era);
        Equal(string.Empty, first.temple, "accession does not grant a temple name");

        // 创业：首任且确为立朝者、朝祚够十年、非恶谥。
        KingdomLedger founding = new KingdomLedger { kingdomId = 501 };
        ReignRecord founder = new ReignRecord
        {
            seq = 1, year = 1, reignEndYear = 30, deathYear = 30, deathAge = 50, posthumous = "武",
            accessionKind = AccessionKinds.DynastyFounded, dynastyGeneration = 1
        };
        founding.records.Add(founder);
        Equal("太祖", ReignTitling.Temple(founding, founder, null), "the founding reign is 太祖 after death");

        // 同族入继的第一任不是「创业」：没有立朝事件就不发祖号。
        KingdomLedger inheritedLedger = new KingdomLedger { kingdomId = 502 };
        ReignRecord inherited = new ReignRecord
        {
            seq = 1, year = 1, reignEndYear = 30, deathYear = 30, deathAge = 50, posthumous = "武",
            accessionKind = AccessionKinds.LawfulAccession, dynastyGeneration = 1
        };
        inheritedLedger.records.Add(inherited);
        Equal(string.Empty, ReignTitling.Temple(inheritedLedger, inherited, null),
            "an inherited first reign is not 创业");

        // 草头王：朝祚不足十年且无继任者。
        KingdomLedger ephemeral = new KingdomLedger { kingdomId = 503 };
        ReignRecord one = new ReignRecord
        {
            seq = 1, year = 100, reignEndYear = 101, deathYear = 101, deathAge = 30, posthumous = "武",
            accessionKind = AccessionKinds.DynastyFounded, dynastyGeneration = 1
        };
        ephemeral.records.Add(one);
        Equal(string.Empty, ReignTitling.Temple(ephemeral, one, null), "one-year 草头王 gets no temple");

        // 已用掉的祖字不再发；本池尽时借其他祖字，不落宗字。
        HashSet<string> used = new HashSet<string> { "太祖" };
        string second = ReignTitling.Temple(founding, founder, used);
        Equal("高祖", second, "a used 太祖 falls to the next 创业 word");
    }

    /// <summary>
    /// 判定表：祖按三事（创业／开拓／定乱），宗按五门加德分与德据；宗字与祖字互不借用。
    /// 事实是手造的，不再过账本——判定本身就该是纯函数。
    /// </summary>
    private static void TitlingTempleTable(string folder)
    {
        string[] ancestors = ReignTitling.AncestorWords();
        HashSet<string> ancestorSet = new HashSet<string>(ancestors);

        // 开拓：倍疆自身即证；半疆须有灭国为证；疆域失载（旧档）时看城增四分之一加灭国。
        Equal("世祖", ReignTitling.TempleName(Facts(landRatio: 1.0f), null), "doubling the realm is 世祖");
        Equal("世祖", ReignTitling.TempleName(Facts(landRatio: 0.6f, annexed: 1), null),
            "half again with an annexation is 世祖");
        Check(!ancestorSet.Contains(ReignTitling.TempleName(Facts(landRatio: 0.6f), null)),
            "half again without an annexation is not a 祖");
        Equal("世祖", ReignTitling.TempleName(Facts(landKnown: false, cityDelta: 6, cityNeed: 6, annexed: 1), null),
            "unknown land with city growth and annexation is 世祖");
        Check(!ancestorSet.Contains(ReignTitling.TempleName(Facts(landKnown: false, cityDelta: 6, cityNeed: 6), null)),
            "unknown land without an annexation is not a 祖");

        // 定乱：以守方赢下内乱才算；失城不算。
        Equal("中祖", ReignTitling.TempleName(Facts(rebDefWins: 1), null), "putting down a rebellion is 中祖");
        Check(!ancestorSet.Contains(ReignTitling.TempleName(Facts(rebDefWins: 1, cityDelta: -1), null)),
            "losing a city voids the 定乱 claim");

        // 复辟不称祖：疆域翻倍也只进中兴宗池。
        Equal("中宗", ReignTitling.TempleName(Facts(isRestored: true, landRatio: 2.0f), null),
            "a second reign is 中宗, never 祖");

        // 共同门：恶谥、亡国、幼主、草头王一概无号。
        Equal(string.Empty, ReignTitling.TempleName(Facts(posthumous: "灵"), null),
            "a dark posthumous word bars any temple");
        Equal(string.Empty, ReignTitling.TempleName(Facts(endKind: "CountryEnded"), null),
            "a country death bars any temple");
        Equal(string.Empty, ReignTitling.TempleName(Facts(endKind: "DynastyFall"), null),
            "a dynasty fall bars any temple");
        Equal(string.Empty, ReignTitling.TempleName(Facts(deathAge: 15), null), "a minor gets no temple");
        Equal(string.Empty, ReignTitling.TempleName(Facts(hasSuccessor: false, dynastyYears: 5), null),
            "a 草头王 gets no temple");

        // 宗五门：在位五年、功德七十、德分六十、德据两项。
        Equal(string.Empty, ReignTitling.TempleName(Facts(years: 4), null), "less than five years earns no 宗");
        Equal(string.Empty, ReignTitling.TempleName(Facts(merit: 69f), null), "a merit below 70 earns no 宗");
        Equal(string.Empty, ReignTitling.TempleName(Facts(de: 59f), null), "a virtue below 60 earns no 宗");
        Equal(string.Empty, ReignTitling.TempleName(Facts(statsKnown: false), null), "unknown facts earn no 宗");
        Equal(string.Empty, ReignTitling.TempleName(Facts(popRatio: 0.1f, cityDelta: -1, landRatio: -0.06f,
            warCount: 1, deadTheirs: 0, deadOurs: 5), null), "fewer than two proofs of virtue earn no 宗");

        // 宗字三分类：功类、德类、守成（两分相等）。
        Equal("武宗", ReignTitling.TempleName(Facts(gong: 75f, de: 61f, merit: 80f), null), "功多者取功类宗字");
        Equal("仁宗", ReignTitling.TempleName(Facts(gong: 60f, de: 70f, merit: 80f), null), "德多者取德类宗字");
        Equal("太宗", ReignTitling.TempleName(Facts(gong: 62f, de: 62f, merit: 80f), null), "相等者取守成宗字");

        // 宗池全尽：宁缺，不借祖字。
        HashSet<string> allZongs = new HashSet<string>(ReignTitling.ZongWords());
        Equal(string.Empty, ReignTitling.TempleName(Facts(), allZongs),
            "an exhausted 宗 pool leaves the king untitled");

        // 祖池全尽（三池共十四个祖字）：祖不落宗。
        HashSet<string> usedAncestors = new HashSet<string>();
        int named = 0;
        for (int i = 0; i <= ancestors.Length; i++)
        {
            string name = ReignTitling.TempleName(Facts(rank: 0, isFounder: true), usedAncestors);
            if (string.IsNullOrEmpty(name)) break;
            Check(ancestorSet.Contains(name), "every founder word comes from the 祖 pools: " + name);
            usedAncestors.Add(name);
            named++;
        }
        Equal(ancestors.Length, named, "the 祖 pools hold " + ancestors.Length + " words");
        Equal(string.Empty, ReignTitling.TempleName(Facts(rank: 0, isFounder: true), usedAncestors),
            "an exhausted 祖 pool never borrows a 宗 word");
    }

    /// <summary>判定表的人造事实：默认是一位「德据够、功德过线」的守成之君。</summary>
    private static ReignTitling.TempleFacts Facts(string posthumous = "武", float merit = 80f, float gong = 62f,
        float de = 62f, int years = 20, int deathAge = 60, string endKind = "", int rank = 1, bool isFounder = false,
        bool isRestored = false, int dynastyYears = 40, bool hasSuccessor = true, bool landKnown = true,
        float landRatio = 0f, int cityDelta = 0, int cityNeed = 6, bool popKnown = true, float popRatio = 0f,
        int warCount = 0, int deadOurs = 0, int deadTheirs = 0, int rebDefWins = 0, int annexed = 0,
        bool statsKnown = true)
    {
        return new ReignTitling.TempleFacts
        {
            statsKnown = statsKnown, posthumous = posthumous, merit = merit, gong = gong, de = de, years = years,
            deathAge = deathAge, endKind = endKind, rank = rank, isFounder = isFounder, isRestored = isRestored,
            dynastyYears = dynastyYears, hasSuccessor = hasSuccessor, landKnown = landKnown, landRatio = landRatio,
            cityDelta = cityDelta, cityNeed = cityNeed, popKnown = popKnown, popRatio = popRatio, warCount = warCount,
            deadOurs = deadOurs, deadTheirs = deadTheirs, rebDefWins = rebDefWins, annexed = annexed
        };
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
            // 三十年太平、城增三座、户口过半：这一朝大多够得上「宗」的门。
            ReignRecord record = Known(cities: 10, endCities: 13, pop: 100, endPop: 160,
                won: 2, lost: 0, peace: 0, startYear: 100 + i * 10);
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
        int titled = 0;
        for (int i = 0; i < ledger.records.Count; i++)
        {
            ReignRecord record = ledger.records[i];
            // 庙号身后按功德判：够格的才得号，但一个都不许重。
            if (!string.IsNullOrEmpty(record.temple))
            {
                titled++;
                Check(temples.Add(record.temple), "temple name never repeats inside one dynasty: " + record.temple);
            }

            if (i == ledger.records.Count - 1) continue;   // 末任还没卸任，尚未定谥
            Check(!string.IsNullOrEmpty(record.posthumous), "outgoing kings all get a posthumous name");
            Check(posthumous.Add(record.posthumous),
                "posthumous name never repeats inside one dynasty: " + record.posthumous);
        }

        Check(titled >= 10, "merit and virtue still name a good share of forty reigns: " + titled);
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

    /// <summary>
    /// 身后结案（2026-11-20）：结算年晚于本任结束年时，王已不在位，句面不得再写「王伐 X」。
    /// 起句改成「王崩后，」/「王去位后，」，主语退成「我师」，并挂 ReignTag.AfterDeath。
    /// </summary>
    private static void TitlingPosthumousWarText(string folder)
    {
        ReignRecord dead = new ReignRecord { year = 171, reignEndYear = 190, endKind = "Death" };

        // 攻方胜：不再写「王伐陈国」，改记身后时点 + 我师。
        ReignTitling.AddWarEvent(dead, 203, LineageLedger.WAR_WON, "陈国", 0, 0,
            ReignTitling.STANCE_ATTACKER);
        string attack = dead.events[0].text;
        Check(attack.Contains("王崩后，我师伐陈国，克之"), "posthumous expedition names the time, not the dead king: " + attack);
        Check(!attack.Contains("王伐"), "a dead king does not launch an expedition: " + attack);
        Check(ReignTag.Has(dead.events[0].tag, ReignTag.AfterDeath), "the event carries the after-death tag");
        Equal(203, dead.events[0].year, "the settlement keeps its absolute year");

        // 守方胜：换主语，也不写「王御之」。
        ReignTitling.AddWarEvent(dead, 204, LineageLedger.WAR_WON, "北狄", 0, 0,
            ReignTitling.STANCE_DEFENDER);
        string defend = dead.events[1].text;
        Check(defend.Contains("王崩后，北狄来伐，我师御之，克"), "posthumous defence drops the king as subject: " + defend);
        Check(!defend.Contains("王御之"), "a dead king does not command the defence: " + defend);

        // 罢兵同走时点前缀。
        ReignTitling.AddWarEvent(dead, 205, LineageLedger.WAR_PEACE, "陈国", 0, 0);
        Check(dead.events[2].text.Contains("王崩后，与陈国罢兵"), "posthumous peace keeps the time marker: " + dead.events[2].text);

        // 任内结算照旧：王在位，写「王伐」，不带身后标记。
        ReignTitling.AddWarEvent(dead, 185, LineageLedger.WAR_WON, "陈国", 0, 0,
            ReignTitling.STANCE_ATTACKER);
        string inReign = dead.events[3].text;
        Check(inReign.Contains("王伐陈国"), "an in-reign war still reads as the king's expedition: " + inReign);
        Check(!ReignTag.Has(dead.events[3].tag, ReignTag.AfterDeath), "in-reign events carry no after-death tag");

        // 去位（非死亡）另起一句，不冒充死亡。
        ReignRecord left = new ReignRecord { year = 100, reignEndYear = 120, endKind = "Replaced" };
        ReignTitling.AddWarEvent(left, 130, LineageLedger.WAR_LOST, "犬戎", 0, 0,
            ReignTitling.STANCE_ATTACKER);
        Check(left.events[0].text.Contains("王去位后，我师伐犬戎，败绩"),
            "a replaced king is not reported as dead: " + left.events[0].text);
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