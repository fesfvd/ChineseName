using System;
using System.Collections.Generic;
using System.Globalization;

namespace Chinese_Name.debug;

/// <summary>
/// 谥法两轴（`docs/design/TITLING_TWO_AXIS.md` §2–§3）：把「治绩」与「私德」拆成两个互不加权的判断。
///
/// <para>A 治绩只定谥等，B 失德只定「能不能落恶字」，C 作为度只判弱主。
/// 三者不混成一个分数——这正是旧 `merit` 的结构性缺陷：一个分数同时承担「治得好不好」
/// 与「人坏不坏」，于是杀几个人就能把一位开国君主压成恶谥。</para>
///
/// <para>本类不引用 `Actor`/`Clan`/`Kingdom`，也不引用 `ReignMetrics`：自带 `Facts`，
/// 由 `ReignScore` 在 P2 做一次映射。这样规则能进 `Tools/sim` 直链推演，改判据不用开游戏。</para>
/// </summary>
internal static class TitlingAxes
{
    // ── 门槛（P5 标定前先钉死在这里，禁止在调用点写魔法数）───────────────
    /// <summary>高功业豁免线：A 达到此值时不得落单恶字（R2），也用于「有功不判恶」（R1）。</summary>
    internal const float DarkFloor = 70f;

    /// <summary>上谥线。66 是旧 `Evaluate` 的值，A 移出四项负权重后必须重标，见设计单 §7 P5。</summary>
    internal const float UpFloor = 66f;

    /// <summary>弱主判据（R4）：在位至少这些年，且无作为、无增长、无大乱。</summary>
    internal const float WeakYears = 15f;
    internal const float WeakRealmMax = 0.10f;
    internal const float WeakPeopleMax = 0.10f;
    internal const float WeakUnrestMax = 0.30f;
    internal const float WeakCalamityMax = 0.30f;

    /// <summary>「猜忌致乱」要求内乱达到这个下限，否则猜忌只是性格，不是失德。</summary>
    internal const float ParanoidUnrestMin = 0.30f;

    /// <summary>低治绩线（R6）：A 低于此值又无失德证据，落「无咎的下谥」，不再一律算中谥。</summary>
    internal const float LowFloor = 30f;

    /// <summary>
    /// R6 的疆域补充条件：A 的疆域项封顶 −18，光靠分数跌不到 30 以下，
    /// 于是「丢了半壁又无失德可指」的君主会稳坐中谥——那正是「有名无实」要说的事。
    /// 户口同跌的走 R5 遭难（更优先），到不了这里。
    /// </summary>
    internal const float LowRealm = -0.5f;

    /// <summary>短祚线（R8）：在位不超过这些年、又无作为无失德，按死因分流，不判隐。</summary>
    internal const int ShortYears = 2;

    // ── 落字路线 ─────────────────────────────────────────────────────
    internal const int RouteNone = 0;      // 无可考：只给殇/伤/冲/平
    internal const int RouteMinor = 1;     // 幼主：殇/伤/冲
    internal const int RouteMourning = 2;  // 终国而失德轻：哀/愍
    internal const int RouteWeak = 3;      // 弱主：隐
    internal const int RoutePraise = 4;    // 美字（A >= DarkFloor；失德只进判据）
    internal const int RouteMiddle = 5;    // 中谥
    internal const int RouteDark = 6;      // 单恶字（B >= 2 且 A < DarkFloor）
    internal const int RouteShort = 7;     // 短祚：愍（战殁/横死）/ 悼（善终）
    internal const int RouteLow = 8;       // 低治绩：下谥里不指罪状的字（虚、野、闻…）

    /// <summary>一次判定的输入。字段与账本一一对应，缺一项就算不出来，不做默认值兜底。</summary>
    internal struct Facts
    {
        public bool known;
        public int years;

        // 事功八项（ReignMetrics 同名）
        public float realm;
        public float people;
        public float war;
        public float casualty;
        public float peace;
        public float legitimacy;
        public float tenure;
        public float building;
        public float diplomacy;
        public float letters;
        public float benevolence;

        // 治下后果（v1.41：不进功分，只按过档降档）
        public float unrest;
        public float calamity;
        public float loss;      // 过：任内从疆域峰值掉下来的比例 (peak-end)/peak

        // 失德证据（B）
        public int destructiveRites;
        public int brokenAlliances;
        public int ascensions;
        public int personalKills;
        public int personalLoot;
        public int madnessRite;
        public bool greedy;
        public bool thief;
        public bool lustful;
        public bool madness;
        public bool paranoid;
        public bool deceitful;
        public bool evil;
        public bool psychopath;

        // 模组禀性与德行（分则 T3/T4，TraitMask bit16–25）。
        // 本批只落事实：不参与 Merit/Vice 计分，评语与谥表另开文风批再消费。
        public bool prodigy;
        public bool saint;
        public bool phoenix;
        public bool sunFace;
        public bool fierce;
        public bool suspicious;
        public bool filial;
        public bool thrifty;
        public bool rebel;
        public bool strategist;

        // 旧恶字门（P2 收编）还在用的两项：性格 + 战败次数
        public bool hotheaded;
        public bool stupid;
        public bool ambitious;
        public int warLost;

        // 作为度（C）：次数，不是比重
        public int warCount;
        public int buildCount;
        public int diplomacyCount;
        public int books;
        public int cultureChanges;

        // 年龄与终局（R5）
        public bool minor;
        public bool child;
        public bool countryEnded;
        public bool violentDeath;   // 战殁 / 横死 / 被弑：短祚分流（R8）用
    }

    internal struct Verdict
    {
        public bool known;
        public float merit;     // 功：治下正面事功之和（疆按峰值，不扣内乱灾异）
        public float vice;      // B 总分（私德，单走恶字/美恶合谥）
        public int viceTier;    // min(3, floor(B))
        public float agency;    // C
        public int fault;       // 过：任内失地 / 内乱 / 灾异，0..3
        public int grade;       // 2 上 / 1 中 / 0 下（功档按过降档后的结果）
        public int route;
    }

    // ── 功德权重（唯一一处；MeritGong / MeritDe / Merit 三者都由它们算出）──────────
    // 宪法 10.8.19 说「祖有功而宗有德」，于是同一个功德分要能按项拆成两份：
    // 功 = 开疆、战功、战损比；德 = 养民、守成、法统、久任、建设、外交、文教、仁政，减去内乱与灾异。
    // 拆法不是另造评分：两份相加再减去底分，逐值等于定谥用的 merit（plan §3.0 的恒等式）。
    internal const float BaseMerit = 50f;
    internal const float WRealm = 18f;      // 功：疆域（城数）
    internal const float WWar = 14f;        // 功：战功
    internal const float WCasualty = 5f;    // 功：战损比
    internal const float WPeople = 16f;     // 德：养民
    internal const float WPeace = 4f;       // 德：罢兵
    internal const float WLegitimacy = 6f;  // 德：法统
    internal const float WTenure = 4f;      // 德：久任
    internal const float WBuilding = 3f;    // 德：建设
    internal const float WDiplomacy = 3f;   // 德：外交
    internal const float WLetters = 4f;     // 德：文教
    internal const float WBenevolence = 3f; // 德：仁政
    internal const float WUnrest = 14f;     // 失德后果：内乱
    internal const float WCalamity = 10f;   // 失德后果：灾异

    /// <summary>
    /// 治绩 A：只有事功与治下后果，没有一项私德。
    /// 与旧 `ReignScore` 的 merit 相比，移出了 atrocity / excess / deceit / chaos 四项，
    /// personalKills 完全不计（亲征击杀是军事作为，不是暴行）。
    /// 庙号「祖以功」读的就是 MeritGong，「宗以德」读的是 MeritDe。
    /// </summary>
    internal static float Merit(Facts pFacts)
    {
        if (!pFacts.known) return 0f;
        return Clamp01To100(MeritGong(pFacts) + MeritDe(pFacts) - BaseMerit);
    }

    /// <summary>功分：开疆、战功、战损比三项。功是事件与结果，不看私德。</summary>
    internal static float MeritGong(Facts pFacts)
    {
        if (!pFacts.known) return 0f;
        return BaseMerit
            + WRealm * pFacts.realm
            + WWar * pFacts.war
            + WCasualty * pFacts.casualty;
    }

    /// <summary>德分：养民守成诸项减去内乱灾异。德是治下后果与仁政，不掺开疆战功。</summary>
    internal static float MeritDe(Facts pFacts)
    {
        if (!pFacts.known) return 0f;
        return BaseMerit
            + WPeople * pFacts.people
            + WPeace * pFacts.peace
            + WLegitimacy * pFacts.legitimacy
            + WTenure * pFacts.tenure
            + WBuilding * pFacts.building
            + WDiplomacy * pFacts.diplomacy
            + WLetters * pFacts.letters
            + WBenevolence * pFacts.benevolence
            - WUnrest * pFacts.unrest
            - WCalamity * pFacts.calamity;
    }

    // ── 功过两轴（v1.41，用户 2026-11-20）────────────────────────────────
    // 功按峰值、过按任内：疆域取任内最高城数，失地只看任内从峰值掉下来的比例；
    // 内乱与灾异不再进功分，只降档；恶字仍只由 B 私德触发，两者不互相抵账。
    internal const int GradeLower = 0;
    internal const int GradeMiddle = 1;
    internal const int GradeUpper = 2;

    /// <summary>功分：正面事功之和（疆按峰值），不扣内乱灾异。0..100。</summary>
    internal static float Gong(Facts pFacts)
    {
        if (!pFacts.known) return 0f;
        return Clamp01To100(BaseMerit
            + WRealm * pFacts.realm
            + WWar * pFacts.war
            + WCasualty * pFacts.casualty
            + WPeople * pFacts.people
            + WPeace * pFacts.peace
            + WLegitimacy * pFacts.legitimacy
            + WTenure * pFacts.tenure
            + WBuilding * pFacts.building
            + WDiplomacy * pFacts.diplomacy
            + WLetters * pFacts.letters
            + WBenevolence * pFacts.benevolence);
    }

    /// <summary>
    /// 过档 0..3：只看任内后果——失地、内乱、灾异。私德不进这里：
    /// 它已由 B 走恶字与美恶合谥，再计一次就是一事两罚。
    /// </summary>
    internal static int FaultTier(Facts pFacts)
    {
        if (!pFacts.known) return 0;
        if (pFacts.unrest >= 0.75f && pFacts.loss >= 0.5f) return 3;
        if (pFacts.unrest >= 0.5f || pFacts.loss >= 0.3f || pFacts.calamity >= 0.5f) return 2;
        if (pFacts.unrest >= 0.3f || pFacts.loss >= 0.15f || pFacts.calamity >= 0.3f) return 1;
        return 0;
    }

    /// <summary>只看功分落在哪一档，不吃过。族属与「功本下档」判定都用它，不能拿降过后的档去反推功。</summary>
    internal static int GongGrade(float pGong)
    {
        return pGong >= UpFloor ? GradeUpper : pGong >= LowFloor ? GradeMiddle : GradeLower;
    }

    /// <summary>功档按过降档：过 0/1 不降，2 降一档，3 降到下档。</summary>
    internal static int GradeOf(float pGong, int pFault)
    {
        int grade = GongGrade(pGong);
        int drop = pFault <= 1 ? 0 : pFault == 2 ? 1 : 2;
        grade -= drop;
        return grade < GradeLower ? GradeLower : grade;
    }

    /// <summary>
    /// 失德 B：逐条计分，档 = min(3, floor(总分))。
    /// 计量单位是「一条独立罪状 = 1.0」：同一条罪状内部再犯按 +0.5 加重、封顶 2.0（= 单独成立就能落恶字）。
    /// 两条硬约束：特质不是行为（单凭 evil 不给恶字，要再加一条）；亲杀永远不单独成档，只作凶虐的加重情节。
    /// </summary>
    internal static float Vice(Facts pFacts)
    {
        if (!pFacts.known) return 0f;
        return RiteVice(pFacts)
            + AllianceVice(pFacts)
            + AscensionVice(pFacts)
            + GreedVice(pFacts)
            + LustVice(pFacts)
            + MadnessVice(pFacts)
            + ParanoiaVice(pFacts)
            + DeceitVice(pFacts)
            + CrueltyVice(pFacts);
    }

    // ── B 的分项：总分用它们相加，恶字也用它们比较「哪条罪状最重」──
    // 同一份证据只能有一个来源，禁止在 DarkWord 里另写一套阈值。

    /// <summary>乱祭毁庙：一次即 1.0，每多一次 +0.5，封顶 2.0（单项满档即可落恶字）。</summary>
    private static float RiteVice(Facts pFacts)
    {
        if (pFacts.destructiveRites < 1) return 0f;
        return Math.Min(2f, 1f + 0.5f * (pFacts.destructiveRites - 1));
    }

    /// <summary>背盟：一次即 1.0，每多一次 +0.5，封顶 2.0。</summary>
    private static float AllianceVice(Facts pFacts)
    {
        if (pFacts.brokenAlliances < 1) return 0f;
        return Math.Min(2f, 1f + 0.5f * (pFacts.brokenAlliances - 1));
    }

    /// <summary>篡弑：一次即 1.0，每多一次 +0.5，封顶 2.0。</summary>
    private static float AscensionVice(Facts pFacts)
    {
        if (pFacts.ascensions < 1) return 0f;
        return Math.Min(2f, 1f + 0.5f * (pFacts.ascensions - 1));
    }

    /// <summary>
    /// 贪财：特质 1.0，聚敛行为（掠夺 >= 500）再 1.0，可叠加到 2.0。
    /// 拆条的依据是 2026-11-14 实机：汉国万若基靠「greedy/thief + 掠夺 868」才够 2 档，
    /// 合成一条会把「有此心无此行」与「真把国人榨干」判成同一档。
    /// </summary>
    private static float GreedVice(Facts pFacts)
    {
        float vice = 0f;
        if (pFacts.greedy || pFacts.thief) vice += 1f;
        if (pFacts.personalLoot >= 500) vice += 1f;
        return vice;
    }

    /// <summary>好内：特质 1.0；若同时致户口耗损（people &lt; -0.2）再 1.0 —— 两项独立罪状，到 2 档。</summary>
    private static float LustVice(Facts pFacts)
    {
        if (!pFacts.lustful) return 0f;
        return pFacts.people < -0.2f ? 2f : 1f;
    }

    /// <summary>疯狂：特质或狂行仪轨 1.0；若已闹出内乱（unrest &gt;= 0.3）再 1.0 —— 狂而致乱是两件事。</summary>
    private static float MadnessVice(Facts pFacts)
    {
        float vice = pFacts.madness || pFacts.madnessRite > 0 ? 1f : 0f;
        if (vice > 0f && pFacts.unrest >= ParanoidUnrestMin) vice += 1f;
        return vice;
    }

    /// <summary>猜忌致乱：0.5 + 1.5×内乱，封顶 2.0。内乱不到 0.3 只是性格，不计失德。</summary>
    private static float ParanoiaVice(Facts pFacts)
    {
        if (!pFacts.paranoid || pFacts.unrest < ParanoidUnrestMin) return 0f;
        return Math.Min(2f, 0.5f + 1.5f * pFacts.unrest);
    }

    /// <summary>诡诈：特质本身 1.0，背盟另计。</summary>
    private static float DeceitVice(Facts pFacts)
    {
        return pFacts.deceitful ? 1f : 0f;
    }

    /// <summary>
    /// 凶虐：evil / psychopath 各 1.0；凶虐已经闹出内乱（unrest &gt;= 0.3）再 1.0；
    /// 亲杀 >= 20 只作加重（+0.5），封顶 2.0。亲杀本身永远不是一条独立罪状。
    /// </summary>
    private static float CrueltyVice(Facts pFacts)
    {
        float cruelty = 0f;
        if (pFacts.evil) cruelty += 1f;
        if (pFacts.psychopath) cruelty += 1f;
        if (cruelty > 0f && pFacts.unrest >= ParanoidUnrestMin) cruelty += 1f;
        if (cruelty > 0f && pFacts.personalKills >= 20) cruelty += 0.5f;
        return Math.Min(2f, cruelty);
    }

    internal static int ViceTier(float pVice)
    {
        if (pVice < 1f) return 0;
        int tier = (int)Math.Floor(pVice);
        return tier > 3 ? 3 : tier;
    }

    /// <summary>作为度 C：有战事 / 有营建 / 有外交 / 有著书改俗 / 得位不正 / 亲征，任一即非零。</summary>
    internal static float Agency(Facts pFacts)
    {
        float agency = 0f;
        if (pFacts.warCount > 0) agency += 1f;
        if (pFacts.buildCount > 0) agency += 1f;
        if (pFacts.diplomacyCount > 0) agency += 1f;
        if (pFacts.books + pFacts.cultureChanges > 0) agency += 1f;
        if (pFacts.ascensions > 0) agency += 1f;
        if (pFacts.personalKills > 0) agency += 0.5f;
        return agency;
    }

    /// <summary>
    /// 按设计单 §3 的矩阵落路线。六条规则写成显式分支，不做权重混合：
    /// R5 遭难优先（幼主无条件）→ R1 无功不判恶 → R2 高功业必须美字
    /// → R4 弱主（隐/声）→ R8 短祚（愍/悼）→ R6 低治绩（下谥）→ 其余中谥。
    /// </summary>
    internal static Verdict Judge(Facts pFacts)
    {
        Verdict verdict = new Verdict();
        verdict.known = pFacts.known;
        if (!pFacts.known)
        {
            verdict.route = RouteNone;
            return verdict;
        }

        verdict.merit = Gong(pFacts);
        verdict.vice = Vice(pFacts);
        verdict.viceTier = ViceTier(verdict.vice);
        verdict.agency = Agency(pFacts);
        verdict.fault = FaultTier(pFacts);
        verdict.grade = GradeOf(verdict.merit, verdict.fault);

        bool dark = verdict.viceTier >= 2 && verdict.merit < DarkFloor;   // R1
        bool praise = verdict.grade == GradeUpper;                         // R2：功到上档且过未降档

        if (pFacts.minor || pFacts.child)
            verdict.route = RouteMinor;                                    // R5 前半：无条件
        else if (pFacts.countryEnded && verdict.viceTier <= 1)
            verdict.route = RouteMourning;                                 // R5 后半：暴君不装可怜
        else if (verdict.viceTier <= 1 && pFacts.people <= -0.3f
            && (pFacts.war <= -0.5f || pFacts.loss >= 0.3f))
            verdict.route = RouteMourning;                                 // R5 第三段：任内失地三成以上又户口大跌
        else if (dark)
            verdict.route = RouteDark;
        else if (praise)
            verdict.route = RoutePraise;
        else if (verdict.viceTier == 0 && IsWeakLord(pFacts, verdict.agency))
            verdict.route = RouteWeak;                                     // R4
        else if (verdict.viceTier == 0 && verdict.agency <= 0f && pFacts.years <= ShortYears)
            verdict.route = RouteShort;                                    // R8：两年而终，判不了优劣
        else if (verdict.viceTier == 0 && (verdict.grade == GradeLower || pFacts.realm <= LowRealm))
            verdict.route = RouteLow;                                      // R6
        else
            verdict.route = RouteMiddle;

        return verdict;
    }

    /// <summary>
    /// R4 的完整判据：无为且无成。人口或疆域有实质增长就不算隐——太平养民本身就是治绩，
    /// 不能因为「没打仗没营建」就当他什么都没做（用户 2026-11-14 的纠正）。
    /// </summary>
    internal static bool IsWeakLord(Facts pFacts, float pAgency)
    {
        if (pAgency > 0f) return false;
        if (pFacts.years < WeakYears) return false;
        // 上界：有实质增长就不是无为（太平养民也是治绩）；下界：失地、户口腰斩是败国，不是无为。
        // 「隐」说的是不显尸国的庸主，把丢了大半疆土的君主也叫隐，等于替他把败仗抹掉。
        if (pFacts.realm > WeakRealmMax || pFacts.people > WeakPeopleMax) return false;
        if (pFacts.realm < -WeakRealmMax || pFacts.people < -WeakPeopleMax) return false;
        if (pFacts.unrest >= WeakUnrestMax || pFacts.calamity >= WeakCalamityMax) return false;
        return true;
    }

    internal static string RouteName(int pRoute)
    {
        switch (pRoute)
        {
            case RouteMinor: return "幼主";
            case RouteMourning: return "遭难";
            case RouteWeak: return "弱主";
            case RoutePraise: return "美字";
            case RouteMiddle: return "中谥";
            case RouteDark: return "恶字";
            case RouteShort: return "短祚";
            case RouteLow: return "下谥";
            default: return "无可考";
        }
    }

    /// <summary>一条恶字候选：分数是这条罪状的 B 分量，证据串是给玩家看的判据。</summary>
    internal struct Candidate
    {
        public float score;
        public string word;
        public string evidence;
    }

    /// <summary>
    /// 恶字候选：按设计单 §3 的恶字表逐条打分，按分数降序、同分按表序（表序即优先级）。
    /// 返回整串而不是只返回第一个——首选字本朝用过时要能退到次选恶字（R9）；
    /// 旧码在那里直接退正面字，于是本该称「炀」的人拿到了「武」，判据整个反转。
    /// 亲杀只在这里出现一次（戾的加重情节），别处不得再拿它判人。
    /// </summary>
    internal static List<Candidate> DarkCandidates(Facts pFacts, Verdict pVerdict)
    {
        List<Candidate> candidates = new List<Candidate>();
        if (!pFacts.known) return candidates;

        float rites = RiteVice(pFacts);
        float alliance = AllianceVice(pFacts);
        float ascension = AscensionVice(pFacts);
        float greed = GreedVice(pFacts);
        float lust = LustVice(pFacts);
        float madness = MadnessVice(pFacts);
        float paranoia = ParanoiaVice(pFacts);
        float deceit = DeceitVice(pFacts);
        float cruelty = CrueltyVice(pFacts);
        bool lostGround = pFacts.realm < -0.2f || pFacts.people < -0.3f;

        // 戾：凶虐且亲杀 >= 20。
        if (cruelty > 0f && pFacts.personalKills >= 20)
            Add(candidates, cruelty, "戾", "凶虐 + 亲杀 " + pFacts.personalKills + " 人");
        // 厉：凶虐而无亲杀，或得位不正。
        if (cruelty > 0f && pFacts.personalKills < 20)
            Add(candidates, cruelty, "厉", "凶虐");
        if (ascension > 0f)
            Add(candidates, ascension, "厉", "篡弑 " + pFacts.ascensions + " 次");
        // 丑：贪财且聚敛成实（特质 1.0 + 行为 1.0）。
        if (greed >= 2f)
            Add(candidates, greed, "丑", "贪财 + 聚敛 " + pFacts.personalLoot);
        // 抗：乱祭毁庙。
        if (rites > 0f)
            Add(candidates, rites, "抗", "乱祭毁庙 " + pFacts.destructiveRites + " 次");
        // 幽：猜忌致乱。
        if (paranoia > 0f)
            Add(candidates, paranoia, "幽", "paranoid + revolt " + F(pFacts.unrest));
        // 携 / 缪：背盟两次以上为携，一次为缪。
        if (deceit > 0f && pFacts.brokenAlliances >= 2)
            Add(candidates, alliance, "携", "背盟 " + pFacts.brokenAlliances + " 次");
        if (deceit > 0f && pFacts.brokenAlliances >= 1)
            Add(candidates, alliance, "缪", "背盟 " + pFacts.brokenAlliances + " 次");
        // 炀：好内致耗，或贪财而户口凋敝。
        if (lust > 0f && (pFacts.people < -0.2f || pVerdict.merit < 45f))
            Add(candidates, lust, "炀", "好内 + 户口 " + F(pFacts.people));
        if (greed > 0f && pFacts.people < -0.2f)
            Add(candidates, greed, "炀", "贪财 + 户口 " + F(pFacts.people));
        // 荒 / 灵：疯狂或凶虐而内乱。失地为荒，未失地为灵。
        // 荒 / 灵的分数要带上内乱的规模，否则会与「凶虐」同分而按表序输给厉：
        // 有内乱有失地的暴君，罪状比单纯凶虐更重。
        if ((madness > 0f || cruelty > 0f) && pFacts.unrest >= ParanoidUnrestMin && lostGround)
            Add(candidates, Math.Max(madness, cruelty) + 0.5f * pFacts.unrest, "荒",
                "内乱 " + F(pFacts.unrest) + " + 失地");
        if (madness > 0f && pFacts.unrest >= ParanoidUnrestMin && !lostGround)
            Add(candidates, madness + 0.5f * pFacts.unrest, "灵",
                "狂悖 + 内乱 " + F(pFacts.unrest));
        // 旧门收编的四条：特质 + 行为，样本里各只出现过 0–1 次，权重最低。
        if (pFacts.hotheaded && pFacts.warLost >= 2)
            Add(candidates, 0.75f, "躁", "刚愎 + 战败 " + pFacts.warLost + " 次");
        if (pFacts.stupid && pFacts.warLost >= 2)
            Add(candidates, 0.75f, "丁", "愚暗 + 战败 " + pFacts.warLost + " 次");
        if (pFacts.ambitious && pFacts.warLost >= 2 && pFacts.realm < -0.3f)
            Add(candidates, 0.75f, "夸", "虚有其志 + 失地 " + F(pFacts.realm));
        if (pFacts.hotheaded && pFacts.cultureChanges >= 3)
            Add(candidates, 0.75f, "易", "刚愎 + 改俗 " + pFacts.cultureChanges + " 次");

        Sort(candidates);
        return candidates;
    }

    /// <summary>恶字首选：分数最高的那条罪状。能不能落恶字仍由 <see cref="Judge"/> 的 R1/R2 决定。</summary>
    internal static string DarkWord(Facts pFacts, Verdict pVerdict, out string pEvidence)
    {
        pEvidence = string.Empty;
        List<Candidate> list = DarkCandidates(pFacts, pVerdict);
        if (list.Count == 0) return string.Empty;
        pEvidence = list[0].evidence;
        return list[0].word;
    }

    /// <summary>加一条候选；同一个字出现两次（厉：凶虐 / 篡弑）只留分高的那条。</summary>
    private static void Add(List<Candidate> pCandidates, float pScore, string pWord, string pEvidence)
    {
        if (pScore <= 0f || pWord.Length == 0) return;
        for (int i = 0; i < pCandidates.Count; i++)
        {
            if (pCandidates[i].word != pWord) continue;
            if (pCandidates[i].score >= pScore) return;
            pCandidates.RemoveAt(i);
            break;
        }
        Candidate item = new Candidate();
        item.score = pScore;
        item.word = pWord;
        item.evidence = pEvidence;
        pCandidates.Add(item);
    }

    /// <summary>按分数降序稳定排序：同分保留表内次序（表序即优先级，不另设权重）。</summary>
    private static void Sort(List<Candidate> pCandidates)
    {
        for (int i = 1; i < pCandidates.Count; i++)
        {
            Candidate key = pCandidates[i];
            int j = i - 1;
            while (j >= 0 && pCandidates[j].score < key.score)
            {
                pCandidates[j + 1] = pCandidates[j];
                j--;
            }
            pCandidates[j + 1] = key;
        }
    }

    private static string F(float pValue)
    {
        return pValue.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static float Clamp01To100(float pValue)
    {
        if (pValue < 0f) return 0f;
        if (pValue > 100f) return 100f;
        return pValue;
    }
}
