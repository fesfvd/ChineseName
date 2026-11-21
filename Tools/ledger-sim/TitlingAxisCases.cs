#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

/// <summary>
/// P3（选字层）用例：设计单 docs/design/TITLING_TWO_AXIS.md §6 的实机反例，
/// 外加 R6/R7/R8/R9 各自的边界。断言写「路线 + 落字」，不只断言分数——
/// 玩家看到的是字，分数只是中间量。
/// </summary>
internal static partial class Program
{
    private static IEnumerable<(string Name, Action<string> Run)> TitlingAxisCases()
    {
        yield return ("P3: 无为无成四十年判弱主（隐）", P3WeakLord);
        yield return ("P3: 人口实增的守成之君不判弱主", P3SteadyGrowth);
        yield return ("P3: 短祚按死因分流，不判隐", P3ShortReign);
        yield return ("P3: 低治绩无失德落不指罪状的下谥", P3LowMerit);
        yield return ("P3: 恶字重号只退恶字，不退美字", P3DarkReuse);
        yield return ("P3: 功到线即美字，猜忌不再改判幽王", P3PraiseBeatsVice);
        yield return ("P3: 亲杀只作武功，不作暴行", P3PersonalKills);
        yield return ("P3: 有功有乱落美恶合谥（武灵）", P3MixedPair);
        yield return ("P3: 贪财特质 + 聚敛行为仍到 2 档", P3GreedTier);
        yield return ("P3: 近并列按全图稀有度取字", P3GlobalRarity);
        yield return ("P4: 疆域按任内峰值取功，失地只记过", P3PeakRealm);
        yield return ("P4: 旧档无峰值快照时按即位规模兜底", P3LegacyNoPeak);
        yield return ("P4: 五城小国功再高也不给双谥", P3PairVolumeGate);
        yield return ("P4: 全图同一双谥满两次就换字", P3PairGlobalCap);
        yield return ("P4: 峰值不低于卸任城数", P3PeakNeverBelowEnd);
    }

    /// <summary>③ 傀儡：在位四十年，无战、无作、无外交，户口不增。</summary>
    private static void P3WeakLord(string folder)
    {
        ReignRecord record = Known(cities: 10, endCities: 10, pop: 100, endPop: 102,
            won: 0, lost: 0, peace: 0, startYear: 100);
        record.reignEndYear = 140;
        record.deathAge = 62;
        ReignVerdict v = ReignScore.Evaluate(record, 140);
        Equal(TitlingAxes.RouteWeak, v.route, "no war, no building, no growth reads as weak lord");
        Equal(ReignScore.FamilyWeak, v.family, "weak lord has its own family");
        string word = ReignTitling.Posthumous(record, 140, out string reason);
        Check(word == "隐" || word == "声", "weak lord reads 隐/声: " + word);
        Check(reason.Contains("无为"), "evidence spells out the inactivity: " + reason);
    }

    /// <summary>③b 太平守成：同样的无为，但户口涨了三成 —— 那是治理成果，不判隐。</summary>
    private static void P3SteadyGrowth(string folder)
    {
        ReignRecord record = Known(cities: 10, endCities: 10, pop: 100, endPop: 130,
            won: 0, lost: 0, peace: 0, startYear: 100);
        record.reignEndYear = 140;
        record.deathAge = 62;
        ReignVerdict v = ReignScore.Evaluate(record, 140);
        Check(v.route != TitlingAxes.RouteWeak, "population growth is not a puppet: " + TitlingAxes.RouteName(v.route));
        string word = ReignTitling.Posthumous(record, 140, out _);
        Check(word != "隐" && word != "声", "a growing realm is not called 隐: " + word);
    }

    /// <summary>⑨ / R8：在位一两年就死的，判不了优劣；按战殁与善终分流到愍、悼。</summary>
    private static void P3ShortReign(string folder)
    {
        ReignRecord natural = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        natural.reignEndYear = 101;
        natural.deathAge = 30;
        natural.deathCause = ChronicleText.DeathCauseUnknown;
        ReignVerdict calm = ReignScore.Evaluate(natural, 101);
        Equal(TitlingAxes.RouteShort, calm.route, "one-year reign routes to short");
        string calmWord = ReignTitling.Posthumous(natural, 101, out _);
        Check(calmWord == "悼" || calmWord == "愍", "natural short reign reads 悼: " + calmWord);

        ReignRecord slain = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        slain.reignEndYear = 101;
        slain.deathAge = 30;
        slain.deathCause = "战殁";
        ReignVerdict violent = ReignScore.Evaluate(slain, 101);
        Equal(TitlingAxes.RouteShort, violent.route, "one-year violent death routes to short");
        string slainWord = ReignTitling.Posthumous(slain, 101, out _);
        Check(slainWord == "愍" || slainWord == "悼", "violent short reign reads 愍: " + slainWord);
    }

    /// <summary>R6：事功不立又无失德可指 —— 落「虚、野、闻」这类不指罪状的下谥，不再算中谥。</summary>
    private static void P3LowMerit(string folder)
    {
        ReignRecord record = Known(cities: 10, endCities: 3, pop: 100, endPop: 85,
            won: 0, lost: 0, peace: 0, startYear: 100);
        record.reignEndYear = 115;
        record.deathAge = 50;
        ReignVerdict v = ReignScore.Evaluate(record, 115);
        Equal(TitlingAxes.RouteLow, v.route, "lost most cities without a vice reads as low merit");
        Equal(ReignScore.Lower, v.grade, "low merit sits in the lower grade");
        string word = ReignTitling.Posthumous(record, 115, out string reason);
        Check("惑荡僭墨苛专轻褊亢干虚野闻".IndexOf(word, StringComparison.Ordinal) >= 0,
            "low merit takes a word that does not accuse: " + word);
        Check(reason.Contains("事功不立"), "evidence says the works did not stand: " + reason);
    }

    /// <summary>⑧ / R9：同一份好内证据，本朝「炀」已占 —— 退也只能退恶字，不能给「武」。</summary>
    private static void P3DarkReuse(string folder)
    {
        ReignRecord record = Known(cities: 10, endCities: 10, pop: 100, endPop: 70,
            won: 0, lost: 0, peace: 0, startYear: 100);
        record.reignEndYear = 115;
        record.deathAge = 45;
        record.traitMask = TraitMask.Lustful;
        Equal("炀", ReignTitling.Posthumous(record, 115, out _), "lustful + population loss reads 炀");
        string reused = ReignTitling.Posthumous(record, 115, new HashSet<string> { "炀" }, out _);
        Check(reused != "武" && reused != "文" && reused != "成", "a dark verdict never retreats to a praise word: " + reused);
        Check("丑戾厉幽荒灵携缪抗夸躁丁易惑荡僭墨苛专轻褊亢干虚野闻".IndexOf(reused, StringComparison.Ordinal) >= 0,
            "the fallback stays inside the dark words: " + reused);
    }

    /// <summary>
    /// ① 截图那一任：功到上档、任内五次内乱 —— v1.41 起功力按峰值算（疆 1.0），
    /// 内乱只入过档：功上过重降一档，功不被抹掉，给「武 + 贬字」的美恶合谥，仍不给纯恶字。
    /// </summary>
    private static void P3PraiseBeatsVice(string folder)
    {
        ReignRecord record = Known(cities: 10, endCities: 40, pop: 100, endPop: 500,
            won: 6, lost: 0, peace: 2, startYear: 100);
        record.reignEndYear = 161;
        record.deathAge = 80;
        record.traitMask = TraitMask.Paranoid;
        for (int i = 0; i < 5; i++)
            record.events.Add(new ReignEvent(110 + i * 5, ReignEvent.REVOLT, "国中裂。", ReignTag.CivilWar));
        ReignVerdict v = ReignScore.Evaluate(record, 161);
        Equal(TitlingAxes.RouteMiddle, v.route, "功上而过重：降档走中谥路线，不走恶字");
        Equal(ReignScore.Middle, v.grade, "功上过重降一档到中");
        Equal(2, v.fault, "五次内乱记过二档");
        string word = ReignTitling.Posthumous(record, 161, out string reason);
        Check(word.Length == 2 && "武文成景宣".IndexOf(word[0], StringComparison.Ordinal) >= 0,
            "功过各记一笔，给美恶合谥: " + word);
        Check(word != "幽" && word != "荒", "a demoted reign is never a pure blame word: " + word);
        Check(reason.Contains("过 2 档"), "reason spells out the fault tier: " + reason);
    }

    /// <summary>④ 亲征名将：亲杀四十，无毁庙无背盟 —— 是武功，不是暴行。</summary>
    private static void P3PersonalKills(string folder)
    {
        ReignRecord record = Known(cities: 10, endCities: 20, pop: 100, endPop: 200,
            won: 5, lost: 1, peace: 0, startYear: 100);
        record.reignEndYear = 130;
        record.deathAge = 55;
        record.personalKills = 40;
        ReignVerdict v = ReignScore.Evaluate(record, 130);
        Equal(0, v.viceTier, "personal kills alone are not a vice");
        string word = ReignTitling.Posthumous(record, 130, out _);
        Check(word != "戾" && word != "厉", "a general who fought himself is not a tyrant: " + word);
    }

    /// <summary>⑤ 赵武灵王式：功到美字线，失德两条且乱而未损 —— 落有典的「武灵」。</summary>
    private static void P3MixedPair(string folder)
    {
        // 好内要成两档得配上户口实损（people < -0.2）；内乱按 1.6/(1+45/20)=0.49 落在
        // 「乱而不损」这条带内 —— 再高半分就是荒、灵的地界，合谥不再成立。
        ReignRecord record = Known(cities: 10, endCities: 20, pop: 100, endPop: 70,
            won: 5, lost: 0, peace: 0, startYear: 100);
        record.reignEndYear = 145;
        record.deathAge = 70;
        record.traitMask = TraitMask.Lustful;
        for (int i = 0; i < 2; i++)
            record.events.Add(new ReignEvent(115 + i * 5, ReignEvent.REVOLT, "国中裂。", ReignTag.CivilWar));
        ReignVerdict v = ReignScore.Evaluate(record, 145);
        Equal(TitlingAxes.RoutePraise, v.route, "merit still outranks vice");
        Check(v.viceTier >= 2, "two vices are on record: " + v.viceTier);
        string word = ReignTitling.Posthumous(record, 145, out _);
        Check(word.Length == 2 && ReignScore.IsBadForTemple(word),
            "a documented praise-and-blame pair is used: " + word);
    }

    /// <summary>⑩ 贪财一百三十一年、掠夺八百六十八 —— 拆表后必须仍是 2 档。</summary>
    private static void P3GreedTier(string folder)
    {
        ReignRecord record = Known(cities: 10, endCities: 10, pop: 100, endPop: 80,
            won: 1, lost: 1, peace: 0, startYear: 100);
        record.reignEndYear = 231;
        record.deathAge = 137;
        record.traitMask = TraitMask.Greedy;
        record.personalLoot = 868;
        ReignVerdict v = ReignScore.Evaluate(record, 231);
        Check(v.viceTier >= 2, "greed trait plus hoarding is two vices: " + v.viceTier);
        string word = ReignTitling.Posthumous(record, 231, out _);
        Check(word == "丑" || word == "炀", "the hoarder reads 丑/炀: " + word);
    }

    /// <summary>R7：贴合度近并列时，给全图用得最少的字，而不是永远给表序第一个。</summary>
    private static void P3GlobalRarity(string folder)
    {
        ReignRecord record = Known(cities: 10, endCities: 10, pop: 100, endPop: 120,
            won: 0, lost: 0, peace: 0, startYear: 100);
        record.reignEndYear = 120;
        record.deathAge = 55;
        ReignVerdict v = ReignScore.Evaluate(record, 120);
        Equal(ReignScore.Middle, v.grade, "a plain keeper sits in the middle grade");

        string plain = ReignTitling.Posthumous(record, 120, out _);
        Dictionary<string, int> usage = new Dictionary<string, int>();
        usage[plain] = 99;
        string rarer = ReignTitling.Posthumous(record, 120, null, usage, out _);
        Check(rarer != plain, "the most-used word gives way to a rarer one: " + plain + " -> " + rarer);
    }

    /// <summary>
    /// P4 截图那一任（白弃玄）：171 年 10 城即位，180 年打到 17 城，190 年死时只剩 10 城。
    /// 功按峰值 17 城算（疆 1.0、战 1.0、民 1.0），过按任内丢 41% 记 2 档 ——
    /// 功劳不被结局抹掉，失地也不被峰值抹掉，两条轴各记各的。
    /// </summary>
    private static void P3PeakRealm(string folder)
    {
        ReignRecord record = Known(cities: 10, endCities: 10, pop: 100, endPop: 500,
            won: 6, lost: 0, peace: 2, startYear: 171);
        record.reignEndYear = 190;
        record.deathAge = 87;
        record.peakCities = 17;
        for (int i = 0; i < 2; i++)
            record.events.Add(new ReignEvent(185 + i * 4, ReignEvent.REVOLT, "国中裂。", ReignTag.CivilWar));
        ReignVerdict v = ReignScore.Evaluate(record, 190);
        Equal(17, v.metrics.peakCities, "peak snapshot is the one v20 records");
        Check(Math.Abs(v.metrics.realm - 1f) < 0.001f, "realm is measured from the peak, not from the last day: " + v.metrics.realm);
        Check(Math.Abs(v.metrics.loss - 7f / 17f) < 0.001f, "loss keeps the 41% given back: " + v.metrics.loss);
        Equal(2, v.fault, "losing 41% of the peak is a second-tier fault");
        Equal(ReignScore.Middle, v.grade, "high merit demoted once for the fault");
        string word = ReignTitling.Posthumous(record, 190, out string reason);
        Check(word.Length == 2 && ReignScore.IsBadForTemple(word),
            "merit and fault each get a word: " + word);
        Check(reason.Contains("失地"), "reason states the land given back: " + reason);
    }

    /// <summary>
    /// 旧档没有逐年快照（peakCities = -1）：峰值取「即位规模」与「末值」的较大者。
    /// 10 城即位、3 城终局 —— 疆域一项记 0（不是「寸土未拓」的负分），丢的七成走另一轴。
    /// </summary>
    private static void P3LegacyNoPeak(string folder)
    {
        ReignRecord record = Known(cities: 10, endCities: 3, pop: 100, endPop: 100,
            won: 0, lost: 2, peace: 0, startYear: 100);
        record.reignEndYear = 120;
        record.deathAge = 45;
        ReignVerdict v = ReignScore.Evaluate(record, 120);
        Equal(10, v.metrics.peakCities, "a legacy record never peaks below its accession size");
        Check(Math.Abs(v.metrics.realm) < 0.001f, "no yearly history means no territorial credit: " + v.metrics.realm);
        Check(Math.Abs(v.metrics.loss - 0.7f) < 0.001f, "the 70% lost is still on record: " + v.metrics.loss);
        Equal(2, v.fault, "losing 70% is at least a second-tier fault");
        Equal(ReignScore.Lower, v.grade, "a middling merit demoted to the lower grade");
        Equal(TitlingAxes.RouteLow, v.route, "the lower grade routes to a one-word blame title");
        Check(ReignTitling.Posthumous(record, 120, out _).Length == 1, "lower grade stays a single word");
    }

    /// <summary>
    /// 卸任当年落的城赶不上年度快照：峰值记 4、末值 5。峰值必须抬到 5，
    /// 否则疆域记成负分（4 − 4）、失地记成 0 甚至倒挂。
    /// </summary>
    private static void P3PeakNeverBelowEnd(string folder)
    {
        ReignRecord record = Known(cities: 4, endCities: 5, pop: 100, endPop: 200,
            won: 0, lost: 0, peace: 0, startYear: 100);
        record.reignEndYear = 120;
        record.deathAge = 45;
        record.peakCities = 4;
        ReignVerdict v = ReignScore.Evaluate(record, 120);
        Equal(5, v.metrics.peakCities, "the peak never ends below the last day");
        Check(v.metrics.loss <= 0f, "no land is counted lost when the peak is the last day: " + v.metrics.loss);
        Check(v.metrics.realm >= 0f, "one city gained is not a negative realm: " + v.metrics.realm);
    }

    /// <summary>P4 体量门：五城小国即使功到上档也不给双谥；十二城才有双谥的资格。</summary>
    private static void P3PairVolumeGate(string folder)
    {
        ReignRecord small = Known(cities: 3, endCities: 5, pop: 100, endPop: 400,
            won: 8, lost: 0, peace: 0, startYear: 100);
        small.reignEndYear = 140;
        small.deathAge = 65;
        Equal(ReignScore.Upper, ReignScore.Evaluate(small, 140).grade, "the small realm still earns the upper grade");
        string smallWord = ReignTitling.Posthumous(small, 140, out _);
        Equal(1, smallWord.Length, "five cities is below the pair threshold: " + smallWord);

        ReignRecord large = Known(cities: 8, endCities: 12, pop: 100, endPop: 400,
            won: 8, lost: 0, peace: 0, startYear: 100);
        large.reignEndYear = 140;
        large.deathAge = 65;
        string largeWord = ReignTitling.Posthumous(large, 140, out _);
        Equal(2, largeWord.Length, "twelve cities is worth two words: " + largeWord);
    }

    /// <summary>P4 全图上限：同一个双谥全图已用两次，第三任必须换字（不与他国重号）。</summary>
    private static void P3PairGlobalCap(string folder)
    {
        ReignRecord record = Known(cities: 8, endCities: 12, pop: 100, endPop: 400,
            won: 8, lost: 0, peace: 0, startYear: 100);
        record.reignEndYear = 140;
        record.deathAge = 65;
        string first = ReignTitling.Posthumous(record, 140, out _);
        Equal(2, first.Length, "baseline pick is a pair: " + first);
        Dictionary<string, int> usage = new Dictionary<string, int>();
        usage[first] = 2;
        string third = ReignTitling.Posthumous(record, 140, null, usage, out _);
        Check(third != first, "a pair already used twice gives way: " + first + " -> " + third);
    }
}
#endif
