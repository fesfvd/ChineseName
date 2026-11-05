using System;
using System.Globalization;
using Chinese_Name.utils;   // KinDegree

namespace Chinese_Name.debug;

/// <summary>
/// 一位君主在位期间的「事功向量」。八个数，全部落在 [-1,1]，由账本里已有事实算出来：
/// 疆域增减、户口增减、战胜战败、战损比、和戎比例、继统正当性、在位长短、天灾。
///
/// 谥法不是三选一（疆土 / 人口 / 战争），而是先给事功打分，再拿分数去谥字库里匹配判据。
/// </summary>
internal struct ReignMetrics
{
    public bool known;
    public int years;
    public float realm;        // 疆域：相对即位时的增减，饱和到 ±1
    public float people;       // 户口：同上
    public float war;          // 战功：胜 - 1.25×败，按战事总数归一
    public float casualty;     // 战损：敌方阵亡占比换算，-1 = 全是我方死，+1 = 大捷
    public float peace;        // 和戎：和议占比；多年无战事也给一半
    public float legitimacy;   // 继统：首任 / 直系高，旁支低，改朝为负
    public float tenure;       // 在位：25 年封顶
    public float disaster;     // 天灾：无战而户口大减
}

/// <summary>一次定谥的中间结果，留着给本纪与测试核对。</summary>
internal sealed class ReignVerdict
{
    public ReignMetrics metrics;
    public float merit;        // 功德分 0..100
    public int grade;          // 2 上谥 / 1 中谥 / 0 下谥
    public int family;         // 1 武功 / 2 文治 / 3 守成 / 4 失德
    public string trait;       // 最突出的一项事功，用于判据文案
    public string phrase;      // 命中的谥法解
}

/// <summary>
/// 功德公式与谥字库。表格驱动：每个谥字带一组权重（疆 民 战 损 和 德 久 灾），
/// 在同一档位里取权重与事功的点积最大者。这样加字只需加一行，不用改判定代码。
/// </summary>
internal static class ReignScore
{
    internal const int Lower = 0;
    internal const int Middle = 1;
    internal const int Upper = 2;

    // 谥字分四族：武功、文治、守成、失德。先按事功定族，再在族内按权重挑字，
    // 免得「慈惠爱民」这种带一堆正权重的字把所有场景都吃掉。
    internal const int FamilyMartial = 1;
    internal const int FamilyCivil = 2;
    internal const int FamilySteady = 3;
    internal const int FamilyDark = 4;

    private sealed class PosthumousWord
    {
        public string Word;
        public int Grade;
        public int Family;
        public string Phrase;
        public float[] Weights;
    }

    // 权重顺序：疆 民 战 损 和 德 久 灾
    private static readonly PosthumousWord[] Words =
    {
        W("武", Upper, "克定祸乱曰武", 0.5f, 0f, 1.2f, 0.5f, 0f, 0.1f, 0.2f, 0f),
        W("襄", Upper, "辟地有德曰襄", 1.3f, 0.2f, 0.5f, 0.2f, 0f, 0f, 0f, 0f),
        W("桓", Upper, "辟土服远曰桓", 0.8f, 0.3f, 0.45f, 0.3f, 0f, 0.1f, 0f, 0f),
        W("庄", Upper, "威而不猛曰庄", 0.6f, 0.2f, 0.4f, 0.3f, 0.2f, 0.3f, 0.2f, 0f),
        W("文", Upper, "慈惠爱民曰文", 0.1f, 0.6f, 0f, 0f, 0.5f, 0.7f, 0.3f, 0f),
        W("景", Upper, "布义行刚曰景", 0.2f, 0.5f, 0.1f, 0.2f, 0.3f, 0.5f, 0.4f, 0f),
        W("宣", Upper, "圣善周闻曰宣", 0.3f, 0.4f, 0.3f, 0.2f, 0.3f, 0.5f, 0.2f, 0f),
        W("昭", Upper, "昭德有劳曰昭", 0.3f, 0.3f, 0.4f, 0.2f, 0.2f, 0.4f, 0.2f, 0f),
        W("明", Upper, "照临四方曰明", 0.2f, 0.4f, 0.2f, 0.1f, 0.4f, 0.6f, 0.2f, 0f),
        W("成", Upper, "安民立政曰成", 0.2f, 0.4f, 0.3f, 0.2f, 0.4f, 0.4f, 0.3f, 0f),
        W("康", Upper, "安乐抚民曰康", 0.1f, 0.5f, 0f, 0f, 0.5f, 0.4f, 0.4f, 0f),
        W("穆", Upper, "布德执义曰穆", 0.1f, 0.3f, 0f, 0.1f, 0.6f, 0.5f, 0.2f, 0f),
        W("惠", Upper, "柔质慈民曰惠", 0f, 0.5f, 0f, 0f, 0.5f, 0.6f, 0.2f, 0f),
        W("懿", Upper, "温柔贤善曰懿", 0.1f, 0.4f, 0f, 0.1f, 0.5f, 0.7f, 0.2f, 0f),
        W("孝", Upper, "慈惠爱亲曰孝", 0f, 0.3f, 0f, 0f, 0.3f, 0.8f, 0.2f, 0f),
        W("忠", Upper, "危身奉上曰忠", 0f, 0.2f, 0.3f, 0.1f, 0.3f, 0.7f, 0.2f, 0f),
        W("义", Upper, "制事合宜曰义", 0.1f, 0.2f, 0.3f, 0.1f, 0.4f, 0.6f, 0.1f, 0f),
        W("礼", Upper, "奉义顺则曰礼", 0f, 0.2f, 0f, 0f, 0.4f, 0.7f, 0.2f, 0f),
        W("信", Upper, "守命共时曰信", 0f, 0.2f, 0.1f, 0f, 0.5f, 0.6f, 0.2f, 0f),
        W("温", Upper, "德性宽和曰温", 0f, 0.3f, 0f, 0f, 0.4f, 0.6f, 0.2f, 0f),
        W("良", Upper, "小心敬慎曰良", 0.1f, 0.3f, 0f, 0f, 0.4f, 0.5f, 0.2f, 0f),
        W("恭", Upper, "执事坚固曰恭", 0f, 0.2f, 0f, 0f, 0.4f, 0.6f, 0.2f, 0f),
        W("俭", Upper, "节俭爱民曰俭", 0f, 0.3f, 0f, 0f, 0.3f, 0.5f, 0.2f, 0f),
        W("让", Upper, "推贤尚善曰让", 0f, 0.2f, 0f, 0f, 0.4f, 0.6f, 0.1f, 0f),
        W("敏", Upper, "应事有功曰敏", 0.1f, 0.2f, 0.2f, 0f, 0.3f, 0.5f, 0.1f, 0f),
        W("哲", Upper, "知人曰哲", 0f, 0.2f, 0.1f, 0f, 0.3f, 0.6f, 0.1f, 0f),
        W("静", Upper, "柔德安众曰静", 0f, 0.3f, 0f, 0f, 0.5f, 0.4f, 0.2f, 0f),
        W("安", Upper, "好和不争曰安", 0f, 0.4f, 0f, 0f, 0.6f, 0.4f, 0.3f, 0f),
        W("定", Upper, "纯行不爽曰定", 0.2f, 0.3f, 0.2f, 0.1f, 0.5f, 0.4f, 0.2f, 0f),
        W("靖", Upper, "宽乐令终曰靖", 0.1f, 0.3f, 0.1f, 0.1f, 0.6f, 0.4f, 0.2f, 0f),
        W("简", Upper, "平易不訾曰简", 0f, 0.3f, 0f, 0f, 0.4f, 0.5f, 0.2f, 0f),
        W("宪", Upper, "博闻多能曰宪", 0f, 0.2f, 0.2f, 0f, 0.3f, 0.6f, 0.2f, 0f),
        W("元", Upper, "能思辩众曰元", 0.3f, 0.4f, 0.3f, 0.2f, 0.3f, 0.4f, 0.3f, 0f),
        W("章", Upper, "法度大明曰章", 0.2f, 0.3f, 0.2f, 0.1f, 0.3f, 0.5f, 0.2f, 0f),
        W("献", Upper, "聪明睿智曰献", 0f, 0.3f, 0f, 0f, 0.4f, 0.6f, 0.1f, 0f),

        W("平", Middle, "治而无眚曰平", 0f, 0.2f, 0f, 0f, 0.3f, 0.2f, 0.2f, 0f),
        W("质", Middle, "名实不爽曰质", 0f, 0.1f, 0f, 0f, 0.2f, 0.2f, 0.1f, 0f),
        W("素", Middle, "达礼不达乐曰素", 0f, 0.1f, 0f, 0f, 0.2f, 0.2f, 0.1f, 0f),
        W("悼", Middle, "年中早夭曰悼", 0f, 0.1f, 0f, 0.1f, 0.2f, 0.2f, 0.1f, 0.3f),
        W("哀", Middle, "恭仁短折曰哀", 0f, 0f, 0f, 0f, 0.1f, 0.2f, 0f, 0.5f),
        W("隐", Middle, "隐拂不成曰隐", 0f, 0.1f, 0f, 0f, 0.2f, 0.1f, 0.1f, 0.4f),
        W("愍", Middle, "在国遭忧曰愍", 0f, 0f, 0f, 0f, 0.1f, 0.2f, 0f, 0.6f),

        W("殇", Lower, "短折不成曰殇", 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f),
        // 失德诸字用负权重：战败、屠戮、失德越重，越贴这些字。
        W("厉", Lower, "杀戮无辜曰厉", 0f, 0f, -0.2f, -0.5f, 0f, -0.5f, 0f, 0.4f),
        W("幽", Lower, "壅遏不通曰幽", 0f, 0f, 0f, -0.3f, 0f, -0.4f, 0f, 0.6f),
        W("炀", Lower, "好内远礼曰炀", 0f, 0f, -0.2f, -0.4f, 0f, -0.3f, 0f, 0.5f),
        W("荒", Lower, "外内从乱曰荒", 0f, 0f, -0.1f, -0.3f, 0f, -0.4f, 0f, 0.7f),
        W("惑", Lower, "以欲忘道曰惑", 0f, 0f, -0.1f, -0.3f, 0f, -0.4f, 0f, 0.6f),
        W("缪", Lower, "名与实爽曰缪", 0f, 0f, -0.1f, -0.3f, 0f, -0.4f, 0f, 0.5f),
        W("刺", Lower, "不思忘爱曰刺", 0f, 0f, -0.2f, -0.3f, 0f, -0.4f, 0f, 0.5f),
        W("躁", Lower, "好变动民曰躁", 0f, 0f, -0.2f, -0.3f, 0f, -0.4f, 0f, 0.5f),
        W("昏", Lower, "乱而不损曰昏", 0f, 0f, -0.1f, -0.3f, 0f, -0.4f, 0f, 0.7f),
    };

    private static readonly string[] TraitLabels = { "疆", "民", "战", "损", "和", "德", "久", "灾" };

    internal static int WordCount { get { return Words.Length; } }

    internal static int UpperCount { get { return Count(Upper); } }
    internal static int MiddleCount { get { return Count(Middle); } }
    internal static int LowerCount { get { return Count(Lower); } }

    private static bool HasFamily(int pGrade, int pFamily)
    {
        for (int i = 0; i < Words.Length; i++)
        {
            if (Words[i].Grade == pGrade && Words[i].Family == pFamily) return true;
        }
        return false;
    }

    private static int Count(int pGrade)
    {
        int n = 0;
        for (int i = 0; i < Words.Length; i++) if (Words[i].Grade == pGrade) n++;
        return n;
    }

    private static PosthumousWord W(string pWord, int pGrade, string pPhrase, params float[] pWeights)
    {
        return new PosthumousWord
        {
            Word = pWord,
            Grade = pGrade,
            Family = FamilyOfWord(pWord),
            Phrase = pPhrase,
            Weights = pWeights,
        };
    }

    private static int FamilyOfWord(string pWord)
    {
        switch (pWord)
        {
            case "武": case "襄": case "桓": case "庄":
                return FamilyMartial;
            case "静": case "安": case "定": case "靖": case "简":
            case "平": case "质": case "素": case "悼": case "哀": case "隐": case "愍":
                return FamilySteady;
            case "殇": case "厉": case "幽": case "炀": case "荒": case "惑":
            case "缪": case "刺": case "躁": case "昏":
                return FamilyDark;
            default:
                return FamilyCivil;
        }
    }

    /// <summary>
    /// 算事功 → 算功德 → 定档。档位不是分数区间硬切，还带两条否决：
    /// 天灾过半或继统极不正、以及在位不足三年又无功德，直接下谥。
    /// </summary>
    internal static ReignVerdict Evaluate(ReignRecord pRecord, int pEndYear)
    {
        ReignVerdict verdict = new ReignVerdict();
        verdict.grade = Middle;
        verdict.phrase = string.Empty;
        verdict.trait = string.Empty;

        ReignMetrics m = new ReignMetrics();
        int years = pEndYear - pRecord.year;
        if (years < 0) years = 0;
        m.years = years;
        m.tenure = Clamp(years / 25f, 0f, 1f);

        int cityDelta = pRecord.endCities - pRecord.reignCities;
        m.realm = Clamp(cityDelta / Math.Max(2f, pRecord.reignCities * 0.5f), -1f, 1f);

        int popDelta = pRecord.endPopulation - pRecord.reignPopulation;
        m.people = Clamp(popDelta / Math.Max(50f, pRecord.reignPopulation), -1f, 1f);

        int wars = pRecord.warWon + pRecord.warLost + pRecord.warPeace;
        m.war = wars > 0
            ? Clamp((pRecord.warWon - 1.25f * pRecord.warLost) / wars, -1f, 1f)
            : 0f;

        int dead = pRecord.deadOurs + pRecord.deadTheirs;
        m.casualty = dead > 0
            ? Clamp(2f * pRecord.deadTheirs / dead - 1f, -1f, 1f)
            : 0f;

        m.peace = wars > 0
            ? Clamp((float)pRecord.warPeace / wars, 0f, 1f)
            : (years >= 5 ? 0.5f : 0f);

        float legitimacy;
        if (pRecord.dynastyGeneration <= 1 && !pRecord.restored) legitimacy = 0.9f;
        else
        {
            // 账本把亲等存成 int，读回来再转一次；坏值走 default，不当成任何一种继统。
            switch ((KinDegree)pRecord.degree)
            {
                case KinDegree.Direct: legitimacy = 0.8f; break;
                case KinDegree.Sibling: legitimacy = 0.5f; break;
                case KinDegree.Collateral: legitimacy = 0.1f; break;
                case KinDegree.Ancestor: legitimacy = 0.3f; break;
                case KinDegree.Unrelated: legitimacy = pRecord.sameClan ? -0.3f : -0.8f; break;
                default: legitimacy = 0f; break;
            }
        }
        if (pRecord.restored && legitimacy > 0.2f) legitimacy = 0.2f;
        m.legitimacy = legitimacy;

        float popRatio = pRecord.reignPopulation > 0
            ? (float)popDelta / pRecord.reignPopulation
            : 0f;
        m.disaster = popRatio < 0f
            ? Clamp((wars > 0 ? -popRatio * 0.4f : -popRatio), 0f, 1f)
            : 0f;

        m.known = true;
        verdict.metrics = m;

        float merit = 50f
            + 20f * m.realm
            + 14f * m.people
            + 16f * m.war
            + 6f * m.casualty
            + 6f * m.legitimacy
            + 4f * m.tenure
            + 3f * m.peace
            - 12f * m.disaster;
        merit = Clamp(merit, 0f, 100f);
        verdict.merit = merit;
        verdict.trait = Strongest(m);

        int grade = merit >= 66f ? Upper : (merit >= 42f ? Middle : Lower);
        if (m.disaster >= 0.5f || m.legitimacy <= -0.5f) grade = Lower;
        else if (years <= 2 && merit < 60f) grade = Lower;
        verdict.grade = grade;
        verdict.family = ChooseFamily(m, grade);
        return verdict;
    }

    /// <summary>
    /// 先定「以什么事功称」，再在族内选字。顺序即优先级：失德最优先（下谥一律进失德族），
    /// 其次辟地、战功、户口，最后才是守成。
    /// </summary>
    private static int ChooseFamily(ReignMetrics m, int pGrade)
    {
        if (pGrade == Lower) return FamilyDark;
        if (m.disaster >= 0.4f || m.war <= -0.5f || m.legitimacy <= -0.5f) return FamilyDark;
        if (m.realm >= 0.5f) return FamilyMartial;    // 辟地：襄、桓
        if (m.war >= 0.25f) return FamilyMartial;
        if (m.people >= 0.25f) return FamilyCivil;
        if (m.legitimacy >= 0.7f && m.tenure >= 0.4f) return FamilySteady;
        return FamilyCivil;
    }

    /// <summary>
    /// 在同一档位里取「权重 × 事功」点积最大的字。平手取字库顺序，保证读档重算结果一致。
    /// </summary>
    internal static string Pick(ReignVerdict pVerdict, out string pPhrase)
    {
        pPhrase = string.Empty;
        if (pVerdict == null) return "平";

        float[] x = Vector(pVerdict.metrics);
        int best = -1;
        float bestFit = float.NegativeInfinity;

        for (int i = 0; i < Words.Length; i++)
        {
            PosthumousWord word = Words[i];
            if (word.Grade != pVerdict.grade) continue;
            // 族内优先；该档没有这一族才退回整档，避免字库不全时无字可用。
            if (pVerdict.family != 0 && word.Family != pVerdict.family && HasFamily(pVerdict.grade, pVerdict.family)) continue;

            float fit = 0f;
            for (int k = 0; k < word.Weights.Length; k++) fit += word.Weights[k] * x[k];
            if (fit > bestFit + 0.0005f)
            {
                bestFit = fit;
                best = i;
            }
        }

        if (best < 0)
        {
            // 字库缺档时的兜底，不让流程抛异常。
            if (pVerdict.grade == Upper) { pPhrase = "布义行刚曰景"; return "景"; }
            if (pVerdict.grade == Lower)
            {
                if (pVerdict.metrics.years <= 2) { pPhrase = "短折不成曰殇"; return "殇"; }
                pPhrase = "恭仁短折曰哀";
                return "哀";
            }
            pPhrase = "治而无眚曰平";
            return "平";
        }

        pPhrase = Words[best].Phrase;
        return Words[best].Word;
    }

    /// <summary>判据文案：谥法解 + 八项事功 + 功德分 + 在位年数。全部写出来，方便玩家核对。</summary>
    internal static string Explain(ReignVerdict pVerdict, string pPhrase)
    {
        if (pVerdict == null) return string.Empty;
        ReignMetrics m = pVerdict.metrics;

        string phrase = string.IsNullOrEmpty(pPhrase) ? "（未命中判据）" : pPhrase;
        return "谥法「" + phrase + "」；功德 " + pVerdict.merit.ToString("0", CultureInfo.InvariantCulture)
            + "（疆 " + F(m.realm)
            + "，民 " + F(m.people)
            + "，战 " + F(m.war)
            + "，损 " + F(m.casualty)
            + "，和 " + F(m.peace)
            + "，德 " + F(m.legitimacy)
            + "，久 " + F(m.tenure)
            + "，灾 " + F(m.disaster)
            + "），在位 " + m.years + " 年。";
    }

    /// <summary>把事功摊成权重向量。</summary>
    private static float[] Vector(ReignMetrics m)
    {
        return new float[]
        {
            m.realm,
            m.people,
            m.war,
            m.casualty,
            m.peace,
            m.legitimacy - 0.8f,   // 以「直系继统」为基准，德要高于常态才算德
            m.tenure - 0.5f,       // 以「在位十余年」为基准，短祚扣分、久任加分
            m.disaster,
        };
    }

    private static string Strongest(ReignMetrics m)
    {
        float[] x = Vector(m);
        int best = 0;
        for (int i = 1; i < x.Length; i++)
        {
            if (x[i] > x[best]) best = i;
        }
        return TraitLabels[best] + "最著";
    }

    private static string F(float pValue)
    {
        return pValue.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static float Clamp(float pValue, float pMin, float pMax)
    {
        if (pValue < pMin) return pMin;
        if (pValue > pMax) return pMax;
        return pValue;
    }
}
