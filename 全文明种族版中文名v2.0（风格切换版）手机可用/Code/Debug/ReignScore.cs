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
    public string source;      // 双谥的出处（「秦昭襄王」这种），单谥为空
}

/// <summary>
/// 功德公式与谥字库。
///
/// 两套数据：<see cref="Words"/> 是单谥字（下谥一律单字，依史例：周厉王、隋炀帝、汉灵帝），
/// <see cref="Pairs"/> 是双谥（上谥与中谥用，全部取自史书里真出现过的组合，如秦昭襄王、赵武灵王、
/// 汉孝文帝、赵惠文王）。双谥不是随手拼两个字，而是整条记录带出处、带权重，
/// 加一条就多一种有典可查的名号。
/// </summary>
internal static class ReignScore
{
    internal const int Lower = 0;
    internal const int Middle = 1;
    internal const int Upper = 2;

    // 谥字分四族：武功、文治、守成、失德。先按事功定族，再在族内按权重挑字/挑双谥，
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

    /// <summary>双谥：两个字连读，整条有出处。Phrase 取两字谥法解，合起来写进判据。</summary>
    private sealed class PosthumousPair
    {
        public string Text;
        public string Source;
        public int Grade;
        public int Family;
        public string Phrase;
        public float[] Weights;
    }

    // 权重顺序：疆 民 战 损 和 德 久 灾
    private static readonly PosthumousWord[] Words =
    {
        // ── 上谥 · 武功 ───────────────────────────────────────────────
        W("武", Upper, "刚强直理曰武；克定祸乱曰武", 0.5f, 0f, 1.2f, 0.5f, 0f, 0.1f, 0.2f, 0f),
        W("襄", Upper, "辟地有德曰襄；甲胄有劳曰襄", 1.3f, 0.2f, 0.5f, 0.2f, 0f, 0f, 0f, 0f),
        W("桓", Upper, "辟土服远曰桓；辟土兼国曰桓", 0.8f, 0.3f, 0.45f, 0.3f, 0f, 0.1f, 0f, 0f),
        W("庄", Upper, "兵甲亟作曰庄；胜敌志强曰庄", 0.6f, 0.2f, 0.4f, 0.3f, 0.2f, 0.3f, 0.2f, 0f),
        W("威", Upper, "猛以刚果曰威；强毅执正曰威", 0.5f, 0.1f, 0.8f, 0.3f, 0f, 0.2f, 0.1f, 0f),
        W("烈", Upper, "有功安民曰烈；秉德遵业曰烈", 0.4f, 0.3f, 0.7f, 0.3f, 0.1f, 0.4f, 0.2f, 0f),
        W("翼", Upper, "刚克为伐曰翼；思虑深远曰翼", 0.3f, 0.1f, 0.6f, 0.3f, 0f, 0.3f, 0.1f, 0f),
        W("勇", Upper, "胜敌壮志曰勇", 0.3f, 0.1f, 0.8f, 0.3f, 0f, 0.2f, 0.1f, 0f),
        W("圉", Upper, "威德刚武曰圉", 0.4f, 0.1f, 0.6f, 0.2f, 0f, 0.2f, 0.1f, 0f),

        // ── 上谥 · 文治 ───────────────────────────────────────────────
        W("文", Upper, "经纬天地曰文；慈惠爱民曰文", 0.1f, 0.6f, 0f, 0f, 0.5f, 0.7f, 0.3f, 0f),
        W("景", Upper, "布义行刚曰景；由义而济曰景", 0.2f, 0.5f, 0.1f, 0.2f, 0.3f, 0.5f, 0.4f, 0f),
        W("宣", Upper, "圣善周闻曰宣；施而不成曰宣", 0.3f, 0.4f, 0.3f, 0.2f, 0.3f, 0.5f, 0.2f, 0f),
        W("昭", Upper, "昭德有劳曰昭；容仪恭美曰昭", 0.3f, 0.3f, 0.4f, 0.2f, 0.2f, 0.4f, 0.2f, 0f),
        W("明", Upper, "照临四方曰明；谮诉不行曰明", 0.2f, 0.4f, 0.2f, 0.1f, 0.4f, 0.6f, 0.2f, 0f),
        W("成", Upper, "安民立政曰成", 0.2f, 0.4f, 0.3f, 0.2f, 0.4f, 0.4f, 0.3f, 0f),
        W("康", Upper, "安乐抚民曰康；合民安乐曰康", 0.1f, 0.5f, 0f, 0f, 0.5f, 0.4f, 0.4f, 0f),
        W("穆", Upper, "布德执义曰穆；中情见貌曰穆", 0.1f, 0.3f, 0f, 0.1f, 0.6f, 0.5f, 0.2f, 0f),
        W("惠", Upper, "柔质慈民曰惠；爱民好与曰惠", 0f, 0.5f, 0f, 0f, 0.5f, 0.6f, 0.2f, 0f),
        W("懿", Upper, "柔克为懿；温柔贤善曰懿", 0.1f, 0.4f, 0f, 0.1f, 0.5f, 0.7f, 0.2f, 0f),
        W("孝", Upper, "慈惠爱亲曰孝；秉德不回曰孝", 0f, 0.3f, 0f, 0f, 0.3f, 0.8f, 0.2f, 0f),
        W("忠", Upper, "危身奉上曰忠", 0f, 0.2f, 0.3f, 0.1f, 0.3f, 0.7f, 0.2f, 0f),
        W("义", Upper, "制事合宜曰义", 0.1f, 0.2f, 0.3f, 0.1f, 0.4f, 0.6f, 0.1f, 0f),
        W("礼", Upper, "奉义顺则曰礼", 0f, 0.2f, 0f, 0f, 0.4f, 0.7f, 0.2f, 0f),
        W("信", Upper, "守命共时曰信", 0f, 0.2f, 0.1f, 0f, 0.5f, 0.6f, 0.2f, 0f),
        W("温", Upper, "德性宽和曰温", 0f, 0.3f, 0f, 0f, 0.4f, 0.6f, 0.2f, 0f),
        W("良", Upper, "温良好乐曰良", 0.1f, 0.3f, 0f, 0f, 0.4f, 0.5f, 0.2f, 0f),
        W("恭", Upper, "执事坚固曰恭；夙夜恭事曰恭", 0f, 0.2f, 0f, 0f, 0.4f, 0.6f, 0.2f, 0f),
        W("俭", Upper, "节俭爱民曰俭", 0f, 0.3f, 0f, 0f, 0.3f, 0.5f, 0.2f, 0f),
        W("让", Upper, "推贤尚善曰让", 0f, 0.2f, 0f, 0f, 0.4f, 0.6f, 0.1f, 0f),
        W("敬", Upper, "夙夜警戒曰敬；善合法典曰敬", 0.1f, 0.2f, 0.1f, 0f, 0.5f, 0.7f, 0.2f, 0f),
        W("肃", Upper, "执心决断曰肃；刚德克就曰肃", 0.1f, 0.2f, 0.2f, 0f, 0.3f, 0.7f, 0.2f, 0f),
        W("戴", Upper, "爱民好治曰戴；典礼不愆曰戴", 0f, 0.3f, 0f, 0f, 0.4f, 0.6f, 0.2f, 0f),
        W("元", Upper, "能思辩众曰元；行义说民曰元", 0.3f, 0.4f, 0.3f, 0.2f, 0.3f, 0.4f, 0.3f, 0f),
        W("宪", Upper, "博闻多能曰宪", 0f, 0.2f, 0.2f, 0f, 0.3f, 0.6f, 0.2f, 0f),
        W("章", Upper, "法度大明曰章", 0.2f, 0.3f, 0.2f, 0.1f, 0.3f, 0.5f, 0.2f, 0f),
        W("献", Upper, "聪明睿智曰献；向惠内德曰献", 0f, 0.3f, 0f, 0f, 0.4f, 0.6f, 0.1f, 0f),
        W("光", Upper, "能绍前业曰光；功格上下曰光", 0.3f, 0.4f, 0.4f, 0.2f, 0.3f, 0.5f, 0.3f, 0f),
        W("悫", Upper, "行见中外曰悫", 0f, 0.2f, 0f, 0f, 0.3f, 0.6f, 0.1f, 0f),
        W("匡", Upper, "贞心大度曰匡", 0.1f, 0.2f, 0.2f, 0f, 0.3f, 0.5f, 0.1f, 0f),
        W("正", Upper, "内外宾服曰正", 0.1f, 0.2f, 0.1f, 0f, 0.4f, 0.6f, 0.1f, 0f),
        W("直", Upper, "肇敏行成曰直", 0.1f, 0.2f, 0.2f, 0.1f, 0.3f, 0.5f, 0.1f, 0f),
        W("节", Upper, "好廉自克曰节", 0f, 0.2f, 0f, 0f, 0.3f, 0.6f, 0.1f, 0f),
        W("比", Upper, "择善而从曰比", 0f, 0.1f, 0f, 0f, 0.3f, 0.4f, 0.1f, 0f),
        W("长", Upper, "教诲不倦曰长", 0f, 0.3f, 0f, 0f, 0.4f, 0.5f, 0.2f, 0f),
        W("克", Upper, "爱民在刑曰克", 0.1f, 0.3f, 0.2f, 0.1f, 0.2f, 0.4f, 0.1f, 0f),
        W("顺", Upper, "慈和遍服曰顺", 0f, 0.3f, 0f, 0f, 0.4f, 0.5f, 0.1f, 0f),
        W("度", Upper, "心能制义曰度", 0.1f, 0.2f, 0.1f, 0f, 0.3f, 0.5f, 0.1f, 0f),
        W("坚", Upper, "彰义掩过曰坚", 0.1f, 0.2f, 0.1f, 0f, 0.3f, 0.5f, 0.2f, 0f),
        W("誉", Upper, "状古述今曰誉", 0f, 0.2f, 0f, 0f, 0.3f, 0.4f, 0.1f, 0f),
        W("商", Upper, "昭功宁民曰商", 0.1f, 0.3f, 0.2f, 0f, 0.3f, 0.4f, 0.1f, 0f),
        W("使", Upper, "治民克尽曰使", 0f, 0.3f, 0f, 0f, 0.3f, 0.4f, 0.1f, 0f),
        W("釐", Upper, "质渊受谏曰釐", 0.1f, 0.5f, 0f, 0f, 0.5f, 0.6f, 0.2f, 0f),
        W("慎", Upper, "敏以敬慎曰慎", 0.1f, 0.2f, 0f, 0f, 0.4f, 0.5f, 0.2f, 0f),

        // ── 上谥 · 守成 ───────────────────────────────────────────────
        W("静", Upper, "柔德安众曰静", 0f, 0.3f, 0f, 0f, 0.5f, 0.4f, 0.2f, 0f),
        W("安", Upper, "好和不争曰安", 0f, 0.4f, 0f, 0f, 0.6f, 0.4f, 0.3f, 0f),
        W("定", Upper, "纯行不爽曰定；大虑静民曰定", 0.2f, 0.3f, 0.2f, 0.1f, 0.5f, 0.4f, 0.2f, 0f),
        W("靖", Upper, "宽乐令终曰靖；柔德安众曰靖", 0.1f, 0.3f, 0.1f, 0.1f, 0.6f, 0.4f, 0.2f, 0f),
        W("简", Upper, "平易不訾曰简；壹德不解曰简", 0f, 0.3f, 0f, 0f, 0.4f, 0.5f, 0.2f, 0f),
        W("夷", Upper, "克杀秉政曰夷；安心好静曰夷", 0.1f, 0.3f, 0.1f, 0.1f, 0.4f, 0.4f, 0.2f, 0f),
        W("靓", Upper, "柔德考众曰靓", 0f, 0.3f, 0f, 0f, 0.5f, 0.4f, 0.2f, 0f),

        // ── 中谥 ─────────────────────────────────────────────────────
        W("平", Middle, "治而无眚曰平；执事有制曰平", 0f, 0.2f, 0f, 0f, 0.3f, 0.2f, 0.2f, 0f),
        W("质", Middle, "名实不爽曰质", 0f, 0.1f, 0f, 0f, 0.2f, 0.2f, 0.1f, 0f),
        W("和", Middle, "柔远能迩曰和；号令悦民曰和", 0f, 0.2f, 0f, 0f, 0.4f, 0.3f, 0.1f, 0f),
        W("冲", Middle, "幼少在位曰冲", 0f, 0f, 0f, 0f, 0.1f, 0.1f, 0f, 0.3f),
        W("怀", Middle, "执义扬善曰怀；慈仁短折曰怀", 0f, 0.2f, 0f, 0f, 0.3f, 0.3f, 0.1f, 0.2f),
        W("悼", Middle, "年中早夭曰悼；恐惧从处曰悼", 0f, 0.1f, 0f, 0.1f, 0.2f, 0.2f, 0.1f, 0.3f),
        W("哀", Middle, "蚤孤短折曰哀；恭仁短折曰哀", 0f, 0f, 0f, 0f, 0.1f, 0.2f, 0f, 0.5f),
        W("隐", Middle, "隐拂不成曰隐；不显尸国曰隐", 0f, 0.1f, 0f, 0f, 0.2f, 0.1f, 0.1f, 0.4f),
        W("愍", Middle, "在国逢难曰愍；使民悲伤曰愍", 0f, 0f, 0f, 0f, 0.1f, 0.2f, 0f, 0.6f),
        W("顷", Middle, "甄心动惧曰顷", 0f, 0.1f, 0f, 0f, 0.2f, 0.1f, 0.1f, 0.3f),
        W("僖", Middle, "有过为僖；小心畏忌曰僖", 0f, 0.1f, 0f, 0f, 0.2f, 0.2f, 0.1f, 0.2f),
        W("愿", Middle, "思厚不爽曰愿", 0f, 0.1f, 0f, 0f, 0.2f, 0.2f, 0.1f, 0.1f),
        W("绍", Middle, "疏远继位曰绍", 0f, 0.1f, 0f, 0f, 0.2f, 0.1f, 0.1f, 0.2f),
        W("湣", Middle, "在国逢难曰湣；使民悲伤曰湣", 0f, 0.2f, 0f, 0f, 0.2f, 0.3f, 0.1f, 0.3f),
        W("声", Middle, "不生其国曰声", 0f, 0.1f, 0f, 0f, 0.2f, 0.1f, 0.1f, 0.2f),

        // ── 下谥（一律单字：史书里的恶谥绝大多数是单字）────────────────
        W("殇", Lower, "短折不成曰殇", 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f),
        W("厉", Lower, "杀戮无辜曰厉", 0f, 0f, -0.2f, -0.5f, 0f, -0.5f, 0f, 0.4f),
        W("幽", Lower, "壅遏不通曰幽；动祭乱常曰幽", 0f, 0f, 0f, -0.3f, 0f, -0.4f, 0f, 0.6f),
        W("炀", Lower, "去礼远众曰炀；好内怠政曰炀", 0f, 0f, -0.2f, -0.4f, 0f, -0.3f, 0f, 0.5f),
        W("荒", Lower, "外内从乱曰荒；好乐怠政曰荒", 0f, 0f, -0.1f, -0.3f, 0f, -0.4f, 0f, 0.7f),
        W("缪", Lower, "名与实爽曰缪", 0f, 0f, -0.1f, -0.3f, 0f, -0.4f, 0f, 0.5f),
        W("刺", Lower, "不思忘爱曰刺；愎狠遂过曰刺", 0f, 0f, -0.2f, -0.3f, 0f, -0.4f, 0f, 0.5f),
        W("躁", Lower, "好变动民曰躁", 0f, 0f, -0.2f, -0.3f, 0f, -0.4f, 0f, 0.5f),
        W("戾", Lower, "不悔前过曰戾", 0f, 0f, -0.1f, -0.3f, 0f, -0.4f, 0f, 0.4f),
        W("丑", Lower, "怙威肆行曰丑", 0f, 0f, -0.2f, -0.4f, 0f, -0.5f, 0f, 0.5f),
        W("夸", Lower, "华言无实曰夸", 0f, 0f, -0.1f, -0.2f, 0f, -0.3f, 0f, 0.4f),
        W("易", Lower, "好更改旧曰易", 0f, 0f, -0.1f, -0.1f, 0f, -0.3f, 0f, 0.4f),
        W("抗", Lower, "逆天虐民曰抗", 0f, 0f, -0.2f, -0.4f, 0f, -0.5f, 0f, 0.5f),
        W("糠", Lower, "凶年无谷曰糠", 0f, 0f, 0f, -0.2f, 0f, -0.3f, 0f, 0.6f),
        W("丁", Lower, "述义不克曰丁；迷而不悌曰丁", 0f, 0f, -0.1f, -0.2f, 0f, -0.4f, 0f, 0.4f),
        W("携", Lower, "息政外交曰携", 0f, 0f, -0.1f, -0.2f, 0f, -0.4f, 0f, 0.4f),
    };

    // 双谥全部有典：战国诸侯王与两汉帝王。Text 是连读，Source 是出处，判据里一并写出。
    private static readonly PosthumousPair[] Pairs =
    {
        // ── 上谥 · 武功 ───────────────────────────────────────────────
        P("武灵", "赵武灵王", Upper, FamilyMartial, "辟土服远曰桓；刚强直理曰武", 0.8f, 0.1f, 1f, 0.4f, 0f, 0.2f, 0.2f, 0f),
        P("昭襄", "秦昭襄王", Upper, FamilyMartial, "辟地有德曰襄；昭德有劳曰昭", 1.1f, 0.2f, 0.7f, 0.3f, 0f, 0.2f, 0.1f, 0f),
        P("庄襄", "秦庄襄王", Upper, FamilyMartial, "辟地有德曰襄；兵甲亟作曰庄", 0.9f, 0.2f, 0.8f, 0.3f, 0.1f, 0.3f, 0.1f, 0f),
        P("威烈", "周威烈王", Upper, FamilyMartial, "有功安民曰烈；猛以刚果曰威", 0.5f, 0.2f, 1f, 0.4f, 0f, 0.3f, 0.1f, 0f),
        P("孝武", "汉武帝", Upper, FamilyMartial, "刚强直理曰武；慈惠爱亲曰孝", 0.7f, 0.3f, 0.9f, 0.3f, 0.1f, 0.4f, 0.2f, 0f),
        P("武成", "燕武成王", Upper, FamilyMartial, "安民立政曰成；克定祸乱曰武", 0.8f, 0.3f, 0.6f, 0.3f, 0.3f, 0.3f, 0.2f, 0f),
        P("昭烈", "汉昭烈帝刘备", Upper, FamilyMartial, "有功安民曰烈；昭德有劳曰昭", 0.5f, 0.3f, 0.8f, 0.3f, 0.1f, 0.5f, 0.2f, 0f),
        P("光武", "汉光武帝", Upper, FamilyMartial, "能绍前业曰光；克定祸乱曰武", 0.7f, 0.4f, 0.9f, 0.3f, 0.1f, 0.5f, 0.2f, 0f),

        // ── 上谥 · 文治 ───────────────────────────────────────────────
        P("惠文", "赵惠文王", Upper, FamilyCivil, "慈惠爱民曰文；柔质慈民曰惠", 0.2f, 0.6f, 0.1f, 0.1f, 0.4f, 0.5f, 0.3f, 0f),
        P("孝文", "汉文帝", Upper, FamilyCivil, "慈惠爱民曰文；慈惠爱亲曰孝", 0.1f, 0.7f, 0f, 0f, 0.5f, 0.6f, 0.3f, 0f),
        P("孝宣", "汉宣帝", Upper, FamilyCivil, "圣善周闻曰宣；慈惠爱亲曰孝", 0.3f, 0.6f, 0.2f, 0.1f, 0.4f, 0.6f, 0.3f, 0f),
        P("孝昭", "汉昭帝", Upper, FamilyCivil, "昭德有劳曰昭；慈惠爱亲曰孝", 0.1f, 0.5f, 0.1f, 0f, 0.5f, 0.5f, 0.2f, 0f),
        P("孝成", "汉成帝", Upper, FamilyCivil, "安民立政曰成；慈惠爱亲曰孝", 0.2f, 0.6f, 0.2f, 0.1f, 0.4f, 0.5f, 0.3f, 0f),
        P("孝元", "汉元帝", Upper, FamilyCivil, "能思辩众曰元；慈惠爱亲曰孝", 0.1f, 0.6f, 0.1f, 0f, 0.5f, 0.6f, 0.3f, 0f),
        P("桓惠", "韩桓惠王", Upper, FamilyCivil, "辟土服远曰桓；柔质慈民曰惠", 0.5f, 0.5f, 0.3f, 0.2f, 0.3f, 0.4f, 0.2f, 0f),
        P("安釐", "魏安釐王", Upper, FamilyCivil, "好和不争曰安；质渊受谏曰釐", 0.1f, 0.6f, 0f, 0f, 0.6f, 0.5f, 0.3f, 0f),
        P("景湣", "魏景湣王", Upper, FamilyCivil, "布义行刚曰景；在国逢难曰湣", 0.2f, 0.6f, 0.1f, 0.1f, 0.4f, 0.5f, 0.3f, 0.1f),

        // ── 上谥 · 守成 ───────────────────────────────────────────────
        P("孝景", "汉景帝", Upper, FamilySteady, "布义行刚曰景；慈惠爱亲曰孝", 0.1f, 0.6f, 0.1f, 0f, 0.5f, 0.5f, 0.3f, 0f),
        P("贞定", "周贞定王", Upper, FamilySteady, "纯行不爽曰定；清白守节曰贞", 0.2f, 0.4f, 0.1f, 0f, 0.6f, 0.4f, 0.3f, 0f),
        P("慎靓", "周慎靓王", Upper, FamilySteady, "柔德考众曰靓；敏以敬慎曰慎", 0f, 0.4f, 0f, 0f, 0.6f, 0.4f, 0.3f, 0f),
        P("考烈", "楚考烈王", Upper, FamilySteady, "有功安民曰烈；考，成也", 0.3f, 0.4f, 0.3f, 0.1f, 0.5f, 0.4f, 0.2f, 0f),

        // ── 中谥 ─────────────────────────────────────────────────────
        P("顷襄", "楚顷襄王", Middle, FamilyCivil, "辟地有德曰襄；甄心动惧曰顷", 0.4f, 0.3f, 0.2f, 0.2f, 0.3f, 0.2f, 0.1f, 0.1f),
        P("悼襄", "赵悼襄王", Middle, FamilyCivil, "辟地有德曰襄；年中早夭曰悼", 0.3f, 0.2f, 0.2f, 0.2f, 0.2f, 0.2f, 0.1f, 0.2f),
        P("孝平", "汉平帝", Middle, FamilyCivil, "治而无眚曰平；慈惠爱亲曰孝", 0f, 0.3f, 0f, 0f, 0.4f, 0.3f, 0.1f, 0.1f),
        P("孝哀", "汉哀帝", Middle, FamilyCivil, "蚤孤短折曰哀；慈惠爱亲曰孝", 0f, 0.1f, 0f, 0f, 0.2f, 0.2f, 0f, 0.3f),
    };

    private static readonly string[] TraitLabels = { "疆", "民", "战", "损", "和", "德", "久", "灾" };

    internal static int WordCount { get { return Words.Length; } }
    internal static int PairCount { get { return Pairs.Length; } }

    internal static int UpperCount { get { return Count(Upper); } }
    internal static int MiddleCount { get { return Count(Middle); } }
    internal static int LowerCount { get { return Count(Lower); } }

    private static bool HasFamily(int pGrade, int pFamily)
    {
        for (int i = 0; i < Words.Length; i++)
        {
            if (Words[i].Grade == pGrade && Words[i].Family == pFamily) return true;
        }
        for (int i = 0; i < Pairs.Length; i++)
        {
            if (Pairs[i].Grade == pGrade && Pairs[i].Family == pFamily) return true;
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

    // 双谥的准入：每个名号都绑着它当年凭什么得这两个字。只看点积会让权重大的名号通吃
    // （「光武」会盖住所有武功之主），所以先过一遍史实门槛，再比贴合度。
    private static bool Gate(string pText, ReignMetrics m)
    {
        switch (pText)
        {
            case "光武": return m.legitimacy <= 0.2f;                                  // 中兴复国
            case "昭襄": return m.realm >= 0.4f && m.war >= 0.3f;                      // 辟地兼战功
            case "孝武": return m.realm >= 0.4f && m.war >= 0.3f;
            case "武灵": return m.war >= 0.4f;
            case "威烈": return m.war >= 0.4f;
            case "昭烈": return m.war >= 0.3f;
            case "庄襄": return m.realm >= 0.4f;
            case "武成": return m.realm >= 0.3f && m.peace >= 0.3f;
            case "惠文": return m.people >= 0.3f;
            case "孝宣": return m.people >= 0.3f;
            case "孝成": return m.people >= 0.3f;
            case "孝元": return m.people >= 0.3f;
            case "景湣": return m.people >= 0.3f;
            case "桓惠": return m.people >= 0.25f && m.realm >= 0.2f;
            case "孝文": return m.people >= 0.25f && m.peace >= 0.3f;
            case "孝景": return m.people >= 0.25f && m.peace >= 0.3f;
            case "孝昭": return m.people >= 0.2f && m.peace >= 0.3f;
            case "安釐": return m.peace >= 0.5f;
            case "贞定": return m.peace >= 0.5f;
            case "慎靓": return m.peace >= 0.5f && m.realm <= 0.2f;
            case "考烈": return m.realm >= 0.2f && m.war >= 0.2f;
            case "顷襄": return m.realm >= 0.2f && m.war <= 0f;
            case "悼襄": return m.realm >= 0.2f && m.war <= 0f;
            case "孝平": return m.peace >= 0.4f;
            case "孝哀": return m.disaster >= 0.2f;
            default: return true;
        }
    }

    private static PosthumousPair P(string pText, string pSource, int pGrade, int pFamily, string pPhrase, params float[] pWeights)
    {
        return new PosthumousPair
        {
            Text = pText,
            Source = pSource,
            Grade = pGrade,
            Family = pFamily,
            Phrase = pPhrase,
            Weights = pWeights,
        };
    }

    private static int FamilyOfWord(string pWord)
    {
        switch (pWord)
        {
            case "武": case "襄": case "桓": case "庄": case "威": case "烈": case "翼":
            case "勇": case "圉":
                return FamilyMartial;
            case "静": case "安": case "定": case "靖": case "简": case "夷":
            case "靓": case "声":
            case "平": case "质": case "和": case "冲": case "怀": case "悼": case "哀":
            case "隐": case "愍": case "顷": case "僖": case "愿": case "绍":
                return FamilySteady;
            case "殇": case "厉": case "幽": case "炀": case "荒": case "缪":
            case "刺": case "躁": case "戾": case "丑": case "夸": case "易":
            case "抗": case "糠": case "丁": case "携":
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
        verdict.source = string.Empty;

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
    /// 上谥、中谥优先取有典的双谥（同档同族里点积最大），下谥与幼主取单字。
    /// 平手取字库顺序，保证读档重算结果一致。pSource 回传双谥出处。
    /// </summary>
    internal static string Pick(ReignVerdict pVerdict, out string pPhrase)
    {
        string source;
        return Pick(pVerdict, out pPhrase, out source);
    }

    internal static string Pick(ReignVerdict pVerdict, out string pPhrase, out string pSource)
    {
        pPhrase = string.Empty;
        pSource = string.Empty;
        if (pVerdict == null) return "平";

        float[] x = Vector(pVerdict.metrics);

        if (pVerdict.grade != Lower)
        {
            int bestPair = -1;
            float bestPairFit = float.NegativeInfinity;
            for (int i = 0; i < Pairs.Length; i++)
            {
                PosthumousPair pair = Pairs[i];
                if (pair.Grade != pVerdict.grade) continue;
                if (pVerdict.family != 0 && pair.Family != pVerdict.family && HasFamily(pVerdict.grade, pVerdict.family)) continue;
                if (!Gate(pair.Text, pVerdict.metrics)) continue;

                float fit = Dot(pair.Weights, x);
                if (fit > bestPairFit + 0.0005f)
                {
                    bestPairFit = fit;
                    bestPair = i;
                }
            }
            if (bestPair >= 0)
            {
                pPhrase = Pairs[bestPair].Phrase;
                pSource = Pairs[bestPair].Source;
                return Pairs[bestPair].Text;
            }
        }

        int best = -1;
        float bestFit = float.NegativeInfinity;
        for (int i = 0; i < Words.Length; i++)
        {
            PosthumousWord word = Words[i];
            if (word.Grade != pVerdict.grade) continue;
            // 族内优先；该档没有这一族才退回整档，避免字库不全时无字可用。
            if (pVerdict.family != 0 && word.Family != pVerdict.family && HasFamily(pVerdict.grade, pVerdict.family)) continue;

            float fit = Dot(word.Weights, x);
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

    private static float Dot(float[] pWeights, float[] pVector)
    {
        float sum = 0f;
        for (int i = 0; i < pWeights.Length; i++) sum += pWeights[i] * pVector[i];
        return sum;
    }

    /// <summary>判据文案：谥法解 + 双谥出处 + 八项事功 + 功德分 + 在位年数。全部写出来，方便玩家核对。</summary>
    internal static string Explain(ReignVerdict pVerdict, string pPhrase)
    {
        return Explain(pVerdict, pPhrase, string.Empty);
    }

    internal static string Explain(ReignVerdict pVerdict, string pPhrase, string pSource)
    {
        if (pVerdict == null) return string.Empty;
        ReignMetrics m = pVerdict.metrics;

        string phrase = string.IsNullOrEmpty(pPhrase) ? "（未命中判据）" : pPhrase;
        string source = string.IsNullOrEmpty(pSource) ? string.Empty : "（双谥出典：" + pSource + "）";
        return "谥法「" + phrase + "」" + source + "；功德 " + pVerdict.merit.ToString("0", CultureInfo.InvariantCulture)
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
