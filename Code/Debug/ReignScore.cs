using System;
using System.Collections.Generic;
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
/// 三层数据：<see cref="Words"/> 是单谥字（下谥一律单字，依史例：周厉王、隋炀帝、汉灵帝）；
/// <see cref="Pairs"/> 是**有典双谥**（整条带出处，如秦昭襄王、赵武灵王、汉孝文帝）；
/// 其余双谥由「前缀字 + 主评字」按兼容表派生（见 <see cref="MartialPrefixes"/> 一族）。
///
/// 派生不是乱拼：前缀与主评的搭配规则是从史书双谥的构词法反推的（昭襄、庄襄、孝武、武成、惠文），
/// 两个字的谥法解都会写进判据。史实双谥先选，用过了才派生——同一个王国内不出现重名。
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

    /// <summary>
    /// 单谥字。Source 只在本轮补典的字上非空（《逸周书·谥法解》之外的可考注疏）；
    /// 旧字一律留空——这张表只是判定用的内存数据，不进存档，加字段不动账本版本。
    /// </summary>
    private sealed class PosthumousWord
    {
        public string Word;
        public int Grade;
        public int Family;
        public string Phrase;
        public string Source;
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
        W("德", Upper, "绥柔士民曰德；谏争不威曰德", 0.1f, 0.3f, 0.1f, 0.1f, 0.4f, 0.7f, 0.2f, 0f),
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
        // 本轮补典：考、胡并见《逸周书·谥法解》，旧表未收单字。「考，成也」旧只作双谥考烈的注脚，
        // 今补为单字；「保民耆艾曰胡」取养老安民之义，故与考同列守成。
        A("考", Upper, FamilySteady, "考，成也", "《逸周书·谥法解》「考，成也」", 0.1f, 0.2f, 0f, 0f, 0.3f, 0.4f, 0.2f, 0f),
        A("胡", Upper, FamilySteady, "保民耆艾曰胡；弥年寿考曰胡", "《逸周书·谥法解》「保民耆艾曰胡」", 0.1f, 0.3f, 0f, 0f, 0.4f, 0.4f, 0.5f, 0f),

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
        W("靖", Middle, "宽乐令终曰靖；柔德安众曰靖", 0.1f, 0.3f, 0f, 0f, 0.2f, 0.1f, 0.2f, 0f),
        // 「民无能名曰神」：无善可称，亦无可指之恶，依《谥法解》列中谥。
        // 神只作单字——它进不了 SteadySuffixes，PrefixesFor 不配「孝」，免得造出「孝神」。
        A("神", Middle, FamilyCivil, "民无能名曰神", "《逸周书·谥法解》「民无能名曰神」", 0.1f, 0.2f, 0f, 0f, 0.2f, 0.2f, 0.2f, 0f),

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
        // 本轮补典：灵、伤并见《逸周书·谥法解》。灵是史书常见恶谥（晋灵公、汉灵帝），
        // 旧表反缺；伤取「未家短折」，与殇、哀同列下谥，下谥不派生，只作单字。
        A("灵", Lower, FamilyDark, "乱而不损曰灵；好祭鬼怪曰灵", "《逸周书·谥法解》「乱而不损曰灵」", 0f, -0.1f, -0.1f, -0.2f, 0f, -0.3f, 0f, 0.5f),
        A("伤", Lower, FamilyDark, "未家短折曰伤", "《逸周书·谥法解》「未家短折曰伤」", 0f, 0f, 0f, 0f, 0f, -0.2f, 0f, 0.6f),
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

        // ── 本轮补典 · 有典双谥 ───────────────────────────────────────
        // 旧二十五条不动，补的十三条一律追加在后：点积相同时先来者胜，旧用例的定谥次序不变。
        // 每条都是历代实有的谥号，两个字都在上面的字库里，Phrase 照两字谥法解连读。
        P("宣武", "北魏宣武帝", Upper, FamilyMartial, "圣善周闻曰宣；克定祸乱曰武", 0.7f, 0.3f, 0.9f, 0.3f, 0f, 0.3f, 0.2f, 0f),
        P("武烈", "吴武烈帝", Upper, FamilyMartial, "有功安民曰烈；克定祸乱曰武", 0.5f, 0.2f, 0.9f, 0.3f, 0f, 0.3f, 0.1f, 0f),
        P("孝桓", "汉桓帝", Upper, FamilyMartial, "辟土服远曰桓；慈惠爱亲曰孝", 0.5f, 0.3f, 0.6f, 0.2f, 0f, 0.3f, 0.1f, 0f),
        P("孝庄", "北魏孝庄帝", Upper, FamilyMartial, "兵甲亟作曰庄；慈惠爱亲曰孝", 0.4f, 0.3f, 0.5f, 0.2f, 0.1f, 0.3f, 0.1f, 0f),
        P("孝惠", "汉惠帝", Upper, FamilyCivil, "柔质慈民曰惠；慈惠爱亲曰孝", 0.1f, 0.6f, 0f, 0f, 0.5f, 0.5f, 0.2f, 0f),
        P("孝明", "汉明帝", Upper, FamilyCivil, "照临四方曰明；慈惠爱亲曰孝", 0.2f, 0.5f, 0.1f, 0f, 0.4f, 0.5f, 0.2f, 0f),
        P("孝章", "汉章帝", Upper, FamilyCivil, "法度大明曰章；慈惠爱亲曰孝", 0.1f, 0.6f, 0.1f, 0.2f, 0.4f, 0.4f, 0.2f, 0f),
        P("简文", "晋简文帝", Upper, FamilyCivil, "平易不訾曰简；慈惠爱民曰文", 0.1f, 0.4f, 0f, 0f, 0.5f, 0.5f, 0.2f, 0f),
        P("孝安", "汉安帝", Upper, FamilySteady, "好和不争曰安；慈惠爱亲曰孝", 0.1f, 0.4f, 0f, 0f, 0.5f, 0.4f, 0.3f, 0.1f),
        P("孝顺", "汉顺帝", Upper, FamilySteady, "慈和遍服曰顺；慈惠爱亲曰孝", 0.1f, 0.4f, 0f, 0f, 0.5f, 0.4f, 0.3f, 0.1f),
        P("孝献", "汉献帝", Middle, FamilyCivil, "聪明睿智曰献；慈惠爱亲曰孝", 0f, 0.2f, 0f, 0f, 0.3f, 0.2f, 0.1f, 0.2f),
        P("孝和", "汉和帝", Middle, FamilySteady, "柔远能迩曰和；慈惠爱亲曰孝", 0f, 0.2f, 0f, 0f, 0.4f, 0.3f, 0.1f, 0f),
        P("孝质", "汉质帝", Middle, FamilySteady, "名实不爽曰质；慈惠爱亲曰孝", 0f, 0.1f, 0f, 0f, 0.2f, 0.2f, 0.1f, 0.2f),
    };

    // ── 派生双谥的构词表 ────────────────────────────────────────────────
    // 史书双谥是有限的（战国两汉就那二十几个），可玩家要推演一两千年、几十个国家，
    // 只靠史实条目必然重名。所以把双谥拆成「前缀字 + 主评字」：主评字仍由事功选出，
    // 前缀字从与它相配的褒义字里取，造出的读法回到「昭襄」「孝武」「武成」这一路构词法。
    //
    // 搭配规则（照史书构词法归纳，不是自由拼）：
    //   · 武功族主评（武襄桓庄威烈翼勇圉）配美德/文治前缀 —— 昭襄、庄襄、孝武、惠武；
    //   · 文治守成族主评（文景宣昭明成康…）配武功/开疆前缀 —— 武成、惠文、光宣；
    //   · 守成族主评（静安定靖简…）配美德前缀 —— 孝和、昭定、孝哀。
    //   · 下谥一律单字，不参与派生。
    private static readonly string[] MartialPrefixes =
    {
        "孝", "昭", "明", "宣", "景", "成", "康", "章", "穆", "懿",
        "敬", "慎", "恭", "肃", "惠", "和", "安", "顺", "德", "宪",
        "简", "平", "光", "元", "定", "静", "献", "温", "良"
    };

    private static readonly string[] CivilPrefixes =
    {
        "武", "襄", "烈", "威", "庄", "桓", "昭", "光", "孝", "德",
        "宪", "平", "献", "明", "宣", "景", "成", "康"
    };

    /// <summary>中谥的唯一配法：汉制帝谥统冠孝字（孝和、孝安、孝质）。</summary>
    private static readonly string[] SinglePrefix = { "孝" };

    /// <summary>「文」作主评时只配美德前缀：武文、桓文这类读法不像谥号。</summary>
    private static readonly string[] CivilPrefixesForWen =
    {
        "昭", "光", "孝", "德", "宪", "平", "献", "明", "宣", "景", "成", "康"
    };

    private static readonly string[] SteadyPrefixes =
    {
        "孝", "昭", "明", "宣", "景", "成", "康", "章", "穆", "懿",
        "敬", "慎", "恭", "肃", "惠", "和", "安", "顺", "德", "宪",
        "简", "平", "光", "元", "定", "静"
    };

    private static readonly string[] MartialSuffixes =
    { "武", "襄", "桓", "庄", "威", "烈", "翼" };

    /// <summary>能当「主评」出现在双谥后半的字。生僻或读不通的字（比、誉、商、使…）只作单谥。</summary>
    private static readonly string[] CivilSuffixes =
    {
        "文", "景", "宣", "昭", "明", "成", "康", "穆", "惠", "懿",
        "孝", "忠", "义", "礼", "信", "温", "良", "恭", "俭", "让",
        "敬", "肃", "元", "宪", "章", "献", "光", "正", "直", "节",
        "顺", "度", "慎", "悫", "匡", "戴", "釐"
    };

    private static readonly string[] SteadySuffixes =
    {
        "静", "安", "定", "靖", "简", "夷", "靓", "平", "质", "和", "冲",
        "怀", "悼", "哀", "隐", "愍", "顷", "僖", "愿", "绍", "湣", "声"
    };

    /// <summary>中谥用尽时可借用的温和上谥（只用于守成君主，不进上谥的正常排序）。</summary>
    private static readonly string[] MildFallback = { "安", "定", "静", "简", "夷", "靓" };

    private static readonly string[] TraitLabels = { "疆", "民", "战", "损", "和", "德", "久", "灾" };

    internal static int WordCount { get { return Words.Length; } }
    internal static int PairCount { get { return Pairs.Length; } }

    /// <summary>本轮补典的单字（皆有出处）。用例与文档据此逐字核对，旧字不动。</summary>
    internal static readonly string[] AttestedAdditions = { "灵", "伤", "神", "考", "胡" };

    /// <summary>单谥字的出处；旧字未单列出处，返回空串。</summary>
    internal static string WordSource(string pWord)
    {
        if (string.IsNullOrEmpty(pWord)) return string.Empty;
        for (int i = 0; i < Words.Length; i++)
        {
            if (Words[i].Word == pWord) return Words[i].Source ?? string.Empty;
        }
        return string.Empty;
    }

    /// <summary>某一档的全部单谥字，用例用来验「新字确实进了这一档」。</summary>
    internal static string[] WordsInGrade(int pGrade)
    {
        List<string> words = new List<string>();
        for (int i = 0; i < Words.Length; i++)
        {
            if (Words[i].Grade == pGrade) words.Add(Words[i].Word);
        }
        return words.ToArray();
    }

    /// <summary>有典双谥的第 i 条文字；越界返回空串。</summary>
    internal static string PairText(int pIndex)
    {
        return pIndex >= 0 && pIndex < Pairs.Length ? Pairs[pIndex].Text : string.Empty;
    }

    /// <summary>有典双谥的第 i 条史实出处；越界返回空串。</summary>
    internal static string PairSource(int pIndex)
    {
        return pIndex >= 0 && pIndex < Pairs.Length ? Pairs[pIndex].Source : string.Empty;
    }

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

    /// <summary>
    /// 补典用构造：族与出处都显式写死，不经 FamilyOfWord 猜。新增字只停在这一层，
    /// 旧 W() 保持原样——一个字族归属若改了，旧朝的谥号会整批重排，那是不该有的回归。
    /// </summary>
    private static PosthumousWord A(string pWord, int pGrade, int pFamily, string pPhrase, string pSource, params float[] pWeights)
    {
        return new PosthumousWord
        {
            Word = pWord,
            Grade = pGrade,
            Family = pFamily,
            Phrase = pPhrase,
            Source = pSource,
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
            // 本轮补的十三条有典双谥：每条都绑史实，门槛按各自得谥的缘由定。
            // 门槛同时保证它们只在旧条目用尽、或事功确实另成一路时才顶上，不打乱旧用例的定谥。
            case "宣武": return m.realm >= 0.6f && m.war >= 0.5f;                   // 北魏宣武帝：拓边兼大捷
            case "武烈": return m.realm >= 0.5f && m.war >= 0.45f;                  // 吴武烈帝：创业未半而武功著
            case "孝桓": return m.people >= 0.25f && m.war >= 0.1f && m.war <= 0.5f; // 汉桓帝：承平之世小有边功
            case "孝庄": return m.war >= 0.3f && m.war <= 0.5f;                    // 北魏孝庄帝：有战功而无大辟地
            case "孝惠": return m.people >= 0.2f && m.war <= 0.05f && m.tenure < 0.6f && m.legitimacy >= 0.6f; // 汉惠帝：守成早世
            case "孝明": return m.realm >= 0.15f && m.war >= 0.2f && m.peace >= 0.2f; // 汉明帝：拓边而能息兵
            case "孝章": return m.people >= 0.3f && m.casualty >= 0.15f && m.peace >= 0.3f; // 汉章帝：户口蕃息
            case "简文": return m.people >= 0.15f && m.war <= 0f && m.tenure <= 0.4f && m.legitimacy >= 0.5f; // 晋简文帝：在位短而无兵事
            case "孝安": return m.peace >= 0.5f && m.disaster >= 0.15f && m.war <= 0.1f; // 汉安帝：和议与灾异并见
            case "孝顺": return m.peace >= 0.55f && m.disaster >= 0.1f && m.people >= 0.1f; // 汉顺帝：偏安而户口不失
            case "孝献": return m.legitimacy <= 0.1f;                              // 汉献帝：失国之势
            case "孝和": return m.peace >= 0.4f && m.war <= 0.05f && m.disaster <= 0.1f; // 汉和帝：守成无兵
            case "孝质": return m.disaster >= 0.3f && m.legitimacy <= 0.3f;        // 汉质帝：幼冲遇变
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
            case "隐": case "愍": case "湣": case "顷": case "僖": case "愿": case "绍":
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

        // 「战」是净胜率（胜 1、败 -1.25），和局只说明打过、不折算胜绩：守成之君不能靠
        // 「只余和议」抬成武功族（见 TitlingCases「户口腰斩、只余和议也是下谥」）。
        // 参战本身记在「和」与「凡战 N 役」里，战功归因见 D114。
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
    /// 选谥。顺序：① 有典双谥（同档同族、过门槛、本王朝没用过）；② 派生双谥（主评字 + 兼容前缀）；
    /// ③ 单字；④ 实在用完才允许重名。pUsed 是本王朝已用过的谥号，保证一位君主一个号。
    /// 平手取字库顺序，读档重算结果一致。
    /// </summary>
    internal static string Pick(ReignVerdict pVerdict, HashSet<string> pUsed, out string pPhrase, out string pSource)
    {
        pPhrase = string.Empty;
        pSource = string.Empty;
        if (pVerdict == null) return "平";

        float[] x = Vector(pVerdict.metrics);
        int[] ranked = RankedWords(pVerdict, x);

        // 谥法长短按功德分层，不是一律双字：
        //   下谥、中谥一律单字（周厉王、隋炀帝、周平王、周桓王）；
        //   上谥平常也单字（楚武王），只有功德极盛（84 分以上）才加一字（秦昭襄王、赵武灵王）。
        // 双谥是殊荣，不是默认；一朝的君主该有长有短，正如史书里的国别差异。
        bool premium = IsPremium(pVerdict);

        if (premium)
        {
            string doubled = PickDouble(pVerdict, x, ranked, pUsed, out pPhrase, out pSource);
            if (doubled != null) return doubled;
        }

        for (int r = 0; r < ranked.Length; r++)
        {
            string single = Words[ranked[r]].Word;
            if (pUsed != null && pUsed.Contains(single)) continue;
            pPhrase = Words[ranked[r]].Phrase;
            return single;
        }

        // 单字用尽（一朝几十位君主）才升格双谥：宁可加长，也不重号。
        if (!premium)
        {
            string doubled = PickDouble(pVerdict, x, ranked, pUsed, out pPhrase, out pSource);
            if (doubled != null) return doubled;
        }

        // 一个王朝上百位君主才会走到这里：宁可重名，也不让谥号空着
        if (ranked.Length > 0)
        {
            pPhrase = Words[ranked[0]].Phrase;
            return Words[ranked[0]].Word;
        }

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

    internal static string Pick(ReignVerdict pVerdict, out string pPhrase, out string pSource)
    {
        return Pick(pVerdict, null, out pPhrase, out pSource);
    }

    internal static string Pick(ReignVerdict pVerdict, out string pPhrase)
    {
        string source;
        return Pick(pVerdict, null, out pPhrase, out source);
    }

    /// <summary>
    /// 谥法长短的分层线：功德 84 分以上才配双谥。史书里双谥是殊荣——
    /// 秦昭襄王、赵武灵王之外，同代诸侯多是单字的楚武王、燕文公。
    /// </summary>
    internal const float DoubleThreshold = 84f;

    /// <summary>这一任配不配双谥：只有上谥且功德极盛才算。</summary>
    internal static bool IsPremium(ReignVerdict pVerdict)
    {
        return pVerdict != null && pVerdict.grade == Upper && pVerdict.merit >= DoubleThreshold;
    }

    /// <summary>
    /// 双谥：先取有典的（孝武、昭襄、武成），用尽再按构词表派生（昭武、明武、宣武）。
    /// 下谥不参与；一路都不成返回 null，交给单谥。
    /// </summary>
    private static string PickDouble(ReignVerdict pVerdict, float[] pVector, int[] pRanked,
                                     HashSet<string> pUsed, out string pPhrase, out string pSource)
    {
        pPhrase = string.Empty;
        pSource = string.Empty;
        if (pVerdict.grade == Lower) return null;

        int bestPair = -1;
        float bestPairFit = float.NegativeInfinity;
        for (int i = 0; i < Pairs.Length; i++)
        {
            PosthumousPair pair = Pairs[i];
            if (pair.Grade != pVerdict.grade) continue;
            if (pVerdict.family != 0 && pair.Family != pVerdict.family && HasFamily(pVerdict.grade, pVerdict.family)) continue;
            if (!Gate(pair.Text, pVerdict.metrics)) continue;
            if (pUsed != null && pUsed.Contains(pair.Text)) continue;

            float fit = Dot(pair.Weights, pVector);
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

        // 派生双谥：主评字不变，只换一个还没用过的前缀（昭武、明武、宣武……）
        // 三遍：① 主评字这一朝没用过 ② 允许重复主评 ③ 才轮到不合事功的灾异字（孝湣、孝哀）
        for (int pass = 0; pass < 3; pass++)
        {
            // 第二遍主评字都建过了：按「这个主评用过几次」轮着来，别一朝全是「…安王」
            int[] order = pass == 1 ? OrderBySuffixCount(pRanked, pUsed) : pRanked;
            for (int r = 0; r < order.Length; r++)
            {
                PosthumousWord word = Words[order[r]];
                if (pass == 0 && UsedSuffix(pUsed, word.Word)) continue;
                if (pass < 2 && !Eligible(word, pVerdict.metrics)) continue;
                string[] prefixes = PrefixesFor(word.Word, word.Grade);
                if (prefixes == null) continue;
                for (int i = 0; i < prefixes.Length; i++)
                {
                    if (prefixes[i] == word.Word) continue;
                    string name = prefixes[i] + word.Word;
                    if (pUsed != null && pUsed.Contains(name)) continue;
                    pPhrase = PhraseOf(prefixes[i]) + "；" + word.Phrase;
                    pSource = string.Empty;
                    return name;
                }
            }
        }

        return null;
    }

    /// <summary>灾异字（湣愍哀悼隐冲声绍殇怀）：只有真遭了灾、短折或得位不正才配得上。</summary>
    private static readonly string[] CalamityWords =
    {
        "湣", "愍", "哀", "悼", "隐", "冲", "声", "绍", "殇", "怀",
    };

    private static bool Eligible(PosthumousWord pWord, ReignMetrics pMetrics)
    {
        if (!Contains(CalamityWords, pWord.Word)) return true;
        return pMetrics.disaster >= 0.15f || pMetrics.years <= 6
            || pMetrics.legitimacy <= -0.3f || pMetrics.people <= -0.3f;
    }

    /// <summary>按贴合度排好序的单字下标：同档同族优先，该档缺族才退回整档。</summary>
    private static int[] RankedWords(ReignVerdict pVerdict, float[] pVector)
    {
        List<int> indexes = new List<int>();
        List<int> deferred = new List<int>();
        bool useFamily = pVerdict.family != 0 && HasWordFamily(pVerdict.grade, pVerdict.family);
        for (int i = 0; i < Words.Length; i++)
        {
            if (Words[i].Grade != pVerdict.grade) continue;
            if (useFamily && Words[i].Family != pVerdict.family) continue;
            if (Eligible(Words[i], pVerdict.metrics)) indexes.Add(i);
            else deferred.Add(i);
        }

        // 该档这一族被门槛清空：放宽族，别让名号空着
        if (indexes.Count == 0 && deferred.Count == 0 && useFamily)
        {
            for (int i = 0; i < Words.Length; i++)
            {
                if (Words[i].Grade == pVerdict.grade) indexes.Add(i);
            }
        }

        SortByFit(indexes, pVector);

        // 中谥只有十来个字，一朝几十位君主不够用：先用「安、定、静、简、夷、靓」这类
        // 温和上谥顶上（汉安帝、汉顺帝都是无大功无大过的守成之君），最后才轮到灾异字
        if (pVerdict.grade == Middle)
        {
            List<int> mild = new List<int>();
            for (int i = 0; i < Words.Length; i++)
            {
                if (Words[i].Grade != Upper) continue;
                if (!Contains(MildFallback, Words[i].Word)) continue;
                mild.Add(i);
            }
            SortByFit(mild, pVector);
            for (int i = 0; i < mild.Count; i++) indexes.Add(mild[i]);
        }

        // 灾异字排在后面：先给「平、和、靖」，实在用尽才轮到「湣、哀」
        SortByFit(deferred, pVector);
        for (int i = 0; i < deferred.Count; i++) indexes.Add(deferred[i]);
        return indexes.ToArray();
    }

    /// <summary>插入排序：字库几十条，稳定、够快，也不用引入 System.Linq。</summary>
    private static void SortByFit(List<int> pIndexes, float[] pVector)
    {
        for (int i = 1; i < pIndexes.Count; i++)
        {
            int key = pIndexes[i];
            float keyFit = Dot(Words[key].Weights, pVector);
            int j = i - 1;
            while (j >= 0 && Dot(Words[pIndexes[j]].Weights, pVector) < keyFit - 0.0005f)
            {
                pIndexes[j + 1] = pIndexes[j];
                j--;
            }
            pIndexes[j + 1] = key;
        }
    }

    /// <summary>按「这个主评字被用过几次」稳定升序重排，用得少的先上。</summary>
    private static int[] OrderBySuffixCount(int[] pRanked, HashSet<string> pUsed)
    {
        int[] order = new int[pRanked.Length];
        for (int i = 0; i < pRanked.Length; i++) order[i] = pRanked[i];
        for (int i = 1; i < order.Length; i++)
        {
            int key = order[i];
            int keyCount = SuffixCount(pUsed, Words[key].Word);
            int j = i - 1;
            while (j >= 0 && SuffixCount(pUsed, Words[order[j]].Word) > keyCount)
            {
                order[j + 1] = order[j];
                j--;
            }
            order[j + 1] = key;
        }
        return order;
    }

    private static int SuffixCount(HashSet<string> pUsed, string pWord)
    {
        if (pUsed == null) return 0;
        int n = 0;
        foreach (string name in pUsed)
        {
            if (name != null && name.Length > 0 && name[name.Length - 1].ToString() == pWord) n++;
        }
        return n;
    }

    /// <summary>这一朝已经有人拿这个字当过主评（谥号末字）了。</summary>
    private static bool UsedSuffix(HashSet<string> pUsed, string pWord)
    {
        if (pUsed == null) return false;
        foreach (string name in pUsed)
        {
            if (name != null && name.Length > 0 && name[name.Length - 1].ToString() == pWord) return true;
        }
        return false;
    }

    /// <summary>这一档的字库里有没有这一族。有典双谥跨族，不能拿它当「字库支持这一族」的证据。</summary>
    private static bool HasWordFamily(int pGrade, int pFamily)
    {
        for (int i = 0; i < Words.Length; i++)
        {
            if (Words[i].Grade == pGrade && Words[i].Family == pFamily) return true;
        }
        return false;
    }

    /// <summary>中谥只走汉制「孝某」一种配法，下谥一律单谥，其余按主评字所属族取前缀表。</summary>
    private static string[] PrefixesFor(string pWord, int pGrade)
    {
        // 中谥只给能作主评的字配「孝」；神这类补典字只作单谥，不造「孝神」。
        if (pGrade == Middle) return pWord == "孝" || !Contains(SteadySuffixes, pWord) ? null : SinglePrefix;
        if (pGrade != Upper) return null;
        if (Contains(MartialSuffixes, pWord)) return MartialPrefixes;
        if (pWord == "文") return CivilPrefixesForWen;
        if (Contains(CivilSuffixes, pWord)) return CivilPrefixes;
        if (Contains(SteadySuffixes, pWord)) return SteadyPrefixes;
        return null;
    }

    private static bool Contains(string[] pArray, string pValue)
    {
        for (int i = 0; i < pArray.Length; i++) if (pArray[i] == pValue) return true;
        return false;
    }

    /// <summary>单字的谥法解；字库外的字返回空串（判据里不写空引号）。</summary>
    private static string PhraseOf(string pWord)
    {
        for (int i = 0; i < Words.Length; i++) if (Words[i].Word == pWord) return Words[i].Phrase;
        return string.Empty;
    }

    /// <summary>这个字在不在字库里（用例据此验证派生双谥的两个字都有谥法解）。</summary>
    /// <summary>某个字能配出的派生前缀；不能作主评时为空。用例据此把所有派生号一次占掉，单字与双谥的边界才验得干净。</summary>
    internal static string[] Prefixes(string pWord, int pGrade)
    {
        return PrefixesFor(pWord, pGrade);
    }

    internal static bool HasWord(string pWord)
    {
        return PhraseOf(pWord).Length > 0;
    }

    /// <summary>可选名号总数：单字 + 有典双谥 + 派生双谥。用例守住「不会很快用完」。</summary>
    internal static int CombinationCount
    {
        get
        {
            int n = Words.Length + Pairs.Length;
            for (int i = 0; i < Words.Length; i++)
            {
                if (Words[i].Grade == Lower) continue;
                string[] prefixes = PrefixesFor(Words[i].Word, Words[i].Grade);
                if (prefixes == null) continue;
                for (int k = 0; k < prefixes.Length; k++) if (prefixes[k] != Words[i].Word) n++;
            }
            return n;
        }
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
