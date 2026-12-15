using System;
using System.Collections.Generic;
using System.Globalization;
using Chinese_Name.utils;
using Chinese_Name.constants;   // KinDegree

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
    public float merit;        // 与 ReignVerdict.merit 同值，供个人证据门引用
    public float realm;        // 疆域：任内峰值相对即位时的增减，饱和到 ±1（v1.41）
    public int peakCities;     // 任内最高城数（v20 账本字段；旧档由国事回放补）
    public int reignCities;    // 即位城数，只用于谥据写「峰值比即位多几城」
    public float loss;         // 过：从疆域峰值掉下来的比例 (peak-end)/peak
    public float people;       // 户口：同上
    public float war;          // 战功：胜 - 1.25×败，按战事总数归一
    public float casualty;     // 战损：敌方阵亡占比换算，-1 = 全是我方死，+1 = 大捷
    public float peace;        // 和戎：和议占比；多年无战事也给一半
    public float legitimacy;   // 继统：首任 / 直系高，旁支低，改朝为负
    public float tenure;       // 在位：25 年封顶
    public float disaster;     // 天灾：无战而户口大减

    // ── 事件层（v14）：从 ReignRecord.events 的 tag 一次统计 ──
    public float unrest;       // 内乱严重度，已按在位年衰减
    public float calamity;     // 灾异严重度，已按在位年衰减
    public float building;     // 营建密度
    public float diplomacy;    // 外交密度
    public float letters;      // 文教：著书 + 创制 + 改俗
    public float benevolence;  // 仁政：慈惠仪轨 + 温和特质
    public float atrocity;     // 暴行：破坏仪轨 + 恶行
    public float excess;       // 奢靡：贪财/好内 + 户口下降
    public float deceit;       // 诈伪：绝盟 + 诡诈特质
    public float chaos;        // 昏乱：疯狂/猜忌 + 内乱

    // ── 个人层（v14）：死亡时快照 ──
    public int ageAtDeath;
    public int ageAtAccession;
    public bool ageKnown;
    public bool minor;         // 死时 <20
    public bool child;         // 即位 <=12
    public bool countryEnded;  // 本任终国/终朝
    public int personalKills;
    public int personalLoot;
    public int traitMask;
    public int books;
    public int cultureChanges;
    public int destructiveRites;
    public int mercifulRites;
    public int brokenAlliances;
    public int ascensions;
    public int madnessRite;    // 狂悖仪轨次数（v14 起落快照；此前只是局部计数）
    public int revolts;
    public int disasters;
    public int newCities;
    public int famines;
    public int plagues;
    public bool violentDeath;  // 战殁 / 横死 / 被弑 / 兵害：短祚分流（R8）用
}

/// <summary>一次定谥的中间结果，留着给本纪与测试核对。</summary>
internal sealed class ReignVerdict
{
    public ReignMetrics metrics;
    public TitlingAxes.Facts facts;   // 与 metrics 同源：庙号判据（祖以功、宗以德）直接读它
    public float merit;        // 功德分 0..100
    public int grade;          // 2 上谥 / 1 中谥 / 0 下谥
    public int family;         // 1 武功 / 2 文治 / 3 守成 / 4 失德
    public string trait;       // 最突出的一项事功，用于判据文案
    public string phrase;      // 命中的谥法解
    public string source;      // 双谥的出处（「秦昭襄王」这种），单谥为空
    public string forcedWord;  // 恶字路线首选的字；空则走正常选字
    public string[] darkWords; // 恶字路线的全部候选（按罪状轻重），本朝用过时按序退（R9）
    public string evidence;    // forcedWord 的证据链，随判据一起落盘
    public float conduct;      // B 失德总分（判据文案用，P4 接）
    public int viceTier;       // B 的档：0..3
    public int fault;          // 过档：0..3（v1.41）
    public bool faultPair;     // 功过合谥：本档仍给「功字 + 贬字」
    public int route;          // TitlingAxes.Route*，调试与推演用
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
    internal const int FamilyMourning = 5;   // 殇/伤/哀/悼/怀/愍/冲：年龄与遭难
    internal const int FamilyDisorder = 6;  // 灵/荒：内乱
    internal const int FamilyCalamity = 7;  // 糠：饥荒
    internal const int FamilyWeak = 8;      // 隐/声：无为而君权旁落（R4）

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
        // 本轮补字（P0）：五字取自苏洵《谥法》，皆「以武立功」一类，故随武功。
        A("毅", Upper, FamilyMartial, "致果杀敌曰毅；强而能断曰毅", "苏洵《谥法》「致果杀敌曰毅」", 0.2f, 0.1f, 0.8f, 0.3f, 0f, 0.4f, 0.1f, 0f),
        A("壮", Upper, FamilyMartial, "胜敌克乱曰壮；武而不遂曰壮", "苏洵《谥法》「胜敌克乱曰壮」", 0.2f, 0.1f, 0.7f, 0.3f, 0.1f, 0.2f, 0.1f, 0f),
        A("果", Upper, FamilyMartial, "好力致勇曰果", "苏洵《谥法》「好力致勇曰果」", 0.1f, 0f, 0.7f, 0.3f, 0f, 0.1f, 0f, 0f),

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
        // 思取《逸周书》美义（道德纯一 / 大省兆民），与「追悔前过」同出而义相反；美义属文治，故列上谥。
        A("思", Upper, FamilyCivil, "道德纯一曰思；大省兆民曰思", "《逸周书·谥法解》「道德纯一曰思」", 0.1f, 0.2f, 0f, 0f, 0.3f, 0.4f, 0.2f, 0f),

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
        // 本轮补字（P0）：守节、敦朴之属，不动兵而国不倾，故列守成。贞字旧只作「贞定」的注脚，今补为单字。
        A("贞", Upper, FamilySteady, "清白守节曰贞；固节干事曰贞", "苏洵《谥法》「清白守节曰贞」", 0.1f, 0.3f, 0.1f, 0f, 0.5f, 0.6f, 0.3f, 0f),
        A("白", Upper, FamilySteady, "内外贞复曰白；涅而不缁曰白", "苏洵《谥法》「内外贞复曰白」", 0f, 0.2f, 0f, 0f, 0.4f, 0.6f, 0.2f, 0f),
        A("厚", Upper, FamilySteady, "强毅敦朴曰厚；思虑不爽曰厚", "苏洵《谥法》「强毅敦朴曰厚」", 0.1f, 0.3f, 0f, 0f, 0.4f, 0.5f, 0.2f, 0f),
        A("纯", Upper, FamilySteady, "中正精粹曰纯", "苏洵《谥法》「中正精粹曰纯」", 0f, 0.2f, 0f, 0f, 0.4f, 0.6f, 0.2f, 0f),
        A("谦", Upper, FamilySteady, "卑而不可逾曰谦", "苏洵《谥法》「卑而不可逾曰谦」", 0f, 0.2f, 0f, 0f, 0.4f, 0.5f, 0.2f, 0f),
        // 强取苏洵三义（和而不流 / 中立不倚 / 守道不变），是《中庸》的德，不是武力，故列守成。
        A("强", Upper, FamilySteady, "和而不流曰强；中立不倚曰强；守道不变曰强", "苏洵《谥法》「和而不流曰强」", 0.1f, 0.2f, 0f, 0f, 0.5f, 0.5f, 0.2f, 0f),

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
        // 靖只保留上谥（柔德安众曰靖）；中谥重复条删除，避免同字两档、判据取错。
        // 「民无能名曰神」：无善可称，亦无可指之恶，依《谥法解》列中谥。
        // 神只作单字——它进不了 SteadySuffixes，PrefixesFor 不配「孝」，免得造出「孝神」。
        A("神", Middle, FamilyCivil, "民无能名曰神", "《逸周书·谥法解》「民无能名曰神」", 0.1f, 0.2f, 0f, 0f, 0.2f, 0.2f, 0.2f, 0f),
        // 本轮补字（P0）：十四字皆「无大功亦无大过」——守官、慎行、悔过、庸常之属。
        // 权重一律压低且平铺，排在同档旧字之后：点积相同时先来者胜，旧朝的定谥次序不变。
        A("介", Middle, FamilyCivil, "执一不迁曰介", "苏洵《谥法》「执一不迁曰介」", 0f, 0.1f, 0f, 0f, 0.1f, 0.2f, 0.1f, 0f),
        A("勤", Middle, FamilyCivil, "能修其官曰勤", "苏洵《谥法》「能修其官曰勤」", 0f, 0.1f, 0f, 0f, 0.1f, 0.2f, 0.1f, 0f),
        A("友", Middle, FamilyCivil, "睦于兄弟曰友", "苏洵《谥法》「睦于兄弟曰友」", 0f, 0.1f, 0f, 0f, 0.2f, 0.2f, 0.1f, 0f),
        A("震", Middle, FamilyCivil, "治典不杀曰震", "苏洵《谥法》「治典不杀曰震」", 0f, 0.1f, 0f, 0f, 0.1f, 0.2f, 0f, 0f),
        A("祁", Middle, FamilyCivil, "治定不陂曰祁", "苏洵《谥法》「治定不陂曰祁」", 0f, 0.1f, 0f, 0f, 0.2f, 0.1f, 0.1f, 0f),
        A("儆", Middle, FamilyCivil, "众方益平曰儆", "苏洵《谥法》「众方益平曰儆」", 0f, 0.1f, 0f, 0f, 0.2f, 0.1f, 0f, 0f),
        A("摄", Middle, FamilyCivil, "追补前过曰摄", "苏洵《谥法》「追补前过曰摄」", 0f, 0.1f, 0f, 0f, 0.1f, 0.2f, 0.1f, 0.1f),
        A("广", Middle, FamilyCivil, "美化及远曰广；所闻能行曰广", "苏洵《谥法》「美化及远曰广」", 0.1f, 0.2f, 0f, 0f, 0.2f, 0.1f, 0.1f, 0f),
        A("惧", Middle, FamilyCivil, "思愆深远曰惧", "苏洵《谥法》「思愆深远曰惧」", 0f, 0f, 0f, 0f, 0.1f, 0.2f, 0.1f, 0.1f),
        A("息", Middle, FamilyCivil, "谋虑不成曰息", "苏洵《谥法》「谋虑不成曰息」", 0f, 0f, 0f, 0f, 0.1f, 0.1f, 0.1f, 0.1f),
        A("舒", Middle, FamilyCivil, "举事而迟曰舒", "苏洵《谥法》「举事而迟曰舒」", 0f, 0.1f, 0f, 0f, 0.1f, 0.1f, 0.2f, 0.1f),
        A("淑", Middle, FamilyCivil, "言行不回曰淑", "苏洵《谥法》「言行不回曰淑」", 0f, 0.1f, 0f, 0f, 0.2f, 0.2f, 0.1f, 0f),
        // 刚取《逸周书》「追补前过曰刚」，是悔过补阙，不是武功；「强毅果敢」一义归入上谥武字，刚只留中谥。
        A("刚", Middle, FamilyCivil, "追补前过曰刚；勤善以补过曰刚", "《逸周书·谥法解》「追补前过曰刚」", 0f, 0.1f, 0f, 0f, 0.1f, 0.2f, 0.1f, 0f),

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
        A("灵", Lower, FamilyDisorder, "乱而不损曰灵；好祭鬼怪曰灵", "《逸周书·谥法解》「乱而不损曰灵」", 0f, -0.1f, -0.1f, -0.2f, 0f, -0.3f, 0f, 0.5f),
        A("伤", Lower, FamilyMourning, "未家短折曰伤", "《逸周书·谥法解》「未家短折曰伤」", 0f, 0f, 0f, 0f, 0f, -0.2f, 0f, 0.6f),
        // 本轮补字（P0）：《逸周书》可考的恶谥只到「惑」为止，其余十字取自苏洵《谥法》卷四，
        // 都是「败德」一类，故仍归失德族。下谥只作单字，不进任何派生构词表。
        A("惑", Lower, FamilyDark, "满志多穷曰惑", "《逸周书·谥法解》「满志多穷曰惑」", 0f, 0f, -0.2f, -0.2f, 0f, -0.4f, 0f, 0.5f),
        A("荡", Lower, FamilyDark, "好内远礼曰荡；狂而无据曰荡", "苏洵《谥法》「好内远礼曰荡」", 0f, -0.1f, -0.1f, -0.3f, 0f, -0.5f, 0f, 0.6f),
        A("僭", Lower, FamilyDark, "言行相违曰僭；自下陵上曰僭", "苏洵《谥法》「自下陵上曰僭」", -0.2f, -0.1f, -0.2f, -0.3f, 0f, -0.5f, 0f, 0.6f),
        A("墨", Lower, FamilyDark, "贪以败官曰墨", "苏洵《谥法》「贪以败官曰墨」", 0f, -0.2f, 0f, -0.3f, 0f, -0.5f, 0f, 0.5f),
        A("苛", Lower, FamilyDark, "烦酷伤民曰苛", "苏洵《谥法》「烦酷伤民曰苛」", 0f, -0.3f, 0f, -0.4f, 0f, -0.4f, 0f, 0.6f),
        A("专", Lower, FamilyDark, "违命自用曰专", "苏洵《谥法》「违命自用曰专」", -0.1f, -0.1f, -0.2f, -0.2f, 0f, -0.4f, 0f, 0.5f),
        A("轻", Lower, FamilyDark, "薄德弱志曰轻", "苏洵《谥法》「薄德弱志曰轻」", -0.1f, -0.1f, -0.2f, -0.2f, 0f, -0.4f, 0f, 0.4f),
        A("褊", Lower, FamilyDark, "心隘不容曰褊", "苏洵《谥法》「心隘不容曰褊」", 0f, -0.1f, 0f, -0.2f, -0.1f, -0.4f, 0f, 0.4f),
        A("亢", Lower, FamilyDark, "高而无民曰亢；知存而不知亡曰亢", "苏洵《谥法》「高而无民曰亢」", -0.1f, -0.3f, 0f, -0.2f, 0f, -0.4f, 0f, 0.6f),
        A("干", Lower, FamilyDark, "犯国之纪曰干", "苏洵《谥法》「犯国之纪曰干」", -0.2f, -0.1f, -0.2f, -0.2f, 0f, -0.4f, 0f, 0.5f),
        A("虚", Lower, FamilyDark, "凉德薄礼曰虚", "苏洵《谥法》「凉德薄礼曰虚」", 0f, -0.1f, 0f, -0.1f, -0.2f, -0.4f, 0f, 0.4f),
        // 野取苏洵「敬不中礼」（质胜其文只是朴，敬不中礼才是失），与俭/夸/携/躁同列下谥。
        A("野", Lower, FamilyDark, "质胜其文曰野；敬不中礼曰野", "苏洵《谥法》「敬不中礼曰野」", 0f, -0.1f, 0f, -0.2f, 0f, -0.4f, 0f, 0.5f),
        A("闻", Lower, FamilyDark, "色取仁而行违曰闻", "苏洵《谥法》「色取仁而行违曰闻」", 0f, -0.1f, 0f, -0.1f, -0.1f, -0.4f, 0f, 0.4f),
    };

    // 双谥全部有典：战国诸侯王与两汉帝王。Text 是连读，Source 是出处，判据里一并写出。
    private static readonly PosthumousPair[] Pairs =
    {
        // ── 上谥 · 武功 ───────────────────────────────────────────────
        // 赵武灵王是美恶合谥：武 + 灵；灵取「乱而不损」，不是桓。
        P("武灵", "赵武灵王", Middle, FamilyMartial, "刚强直理曰武；乱而不损曰灵", 0.8f, 0.1f, 1f, 0.4f, 0f, 0.2f, 0.2f, 0f),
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
        P("景湣", "魏景湣王", Middle, FamilyCivil, "布义行刚曰景；在国逢难曰湣", 0.2f, 0.6f, 0.1f, 0.1f, 0.4f, 0.5f, 0.3f, 0.1f),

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
    internal static readonly string[] AttestedAdditions =
    {
        // 第一批：五字。
        "灵", "伤", "神", "考", "胡",
        // P0 补字：武功三、文治一、守成六、中谥十三、下谥十三，共三十六字（刚/强/野/思 分档经复核调整）。
        "毅", "壮", "刚", "果", "强",
        "贞", "白", "厚", "纯", "谦",
        "思", "介", "勤", "友", "震", "祁", "儆", "摄", "广", "惧", "息", "舒", "淑", "野",
        "惑", "荡", "僭", "墨", "苛", "专", "轻", "褊", "亢", "干", "虚", "闻",
    };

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

    /// <summary>按双谥文字取判据/档位；用例核对「武灵」不能写成「桓」、「景湣」不能列上谥。</summary>
    internal static string PairPhrase(string pText)
    {
        for (int i = 0; i < Pairs.Length; i++) if (Pairs[i].Text == pText) return Pairs[i].Phrase;
        return string.Empty;
    }

    internal static int PairGrade(string pText)
    {
        for (int i = 0; i < Pairs.Length; i++) if (Pairs[i].Text == pText) return Pairs[i].Grade;
        return -1;
    }

    /// <summary>只分类冻结自动谥号；有典双谥优先，其余仅认既有文治派生规则。</summary>
    internal static bool IsLiteraryPosthumous(string automaticWord)
    {
        if (string.IsNullOrEmpty(automaticWord) || automaticWord.Length > 2) return false;
        if (automaticWord.Length == 1)
        {
            foreach (PosthumousWord word in Words)
                if (word.Word == automaticWord) return word.Grade == Upper && word.Family == FamilyCivil;
            return false;
        }
        foreach (PosthumousPair pair in Pairs)
            if (pair.Text == automaticWord) return pair.Grade == Upper && pair.Family == FamilyCivil;

        string prefix = automaticWord[0].ToString();
        string suffix = automaticWord[1].ToString();
        if (prefix == suffix || IsFaultPair(automaticWord) || !Contains(CivilSuffixes, suffix)) return false;
        foreach (PosthumousWord word in Words)
        {
            if (word.Word != suffix) continue;
            if (word.Grade != Upper || word.Family != FamilyCivil) return false;
            string[] prefixes = PrefixesFor(suffix, Upper);
            return prefixes != null && Contains(prefixes, prefix);
        }
        return false;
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
            case "孝武": return m.realm >= 0.4f && m.war >= 0.6f;
            case "武灵": return m.war >= 0.4f && m.unrest >= 0.3f;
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
            // 顷襄/悼襄：史实是「曾辟地、终失地」的君主（楚顷襄王失郢、赵悼襄王丧地）。
            // 除了「无战功而疆域自缩」，也放行「功过型」——开疆之后又大失地（loss 达 1/4）。
            case "顷襄": return m.realm >= 0.2f && (m.war <= 0.05f || m.loss >= 0.25f);
            case "悼襄": return m.realm >= 0.2f && (m.war <= 0.05f || m.loss >= 0.25f)
                                && (m.ageAtDeath <= 0f || m.ageAtDeath <= 45f);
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
            case "毅": case "壮": case "果":
                return FamilyMartial;
            case "静": case "安": case "定": case "靖": case "简": case "夷":
            case "靓":
            case "平": case "质": case "和":
            case "湣": case "顷": case "僖": case "愿": case "绍":
            case "贞": case "白": case "厚": case "纯": case "谦": case "强":
            case "考": case "胡":
                return FamilySteady;
            case "殇": case "伤": case "冲": case "怀": case "悼": case "哀": case "愍":
                return FamilyMourning;
            case "灵": case "荒":
                return FamilyDisorder;
            case "糠":
                return FamilyCalamity;
            case "隐": case "声":
                return FamilyWeak;
            case "厉": case "幽": case "炀": case "缪":
            case "刺": case "躁": case "戾": case "丑": case "夸": case "易":
            case "抗": case "丁": case "携":
            case "惑": case "荡": case "僭": case "墨": case "苛": case "专":
            case "轻": case "褊": case "亢": case "干": case "虚": case "闻": case "野":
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
        verdict.forcedWord = string.Empty;
        verdict.evidence = string.Empty;

        ReignMetrics m = Measure(pRecord, pEndYear, null);

        // 定谥的判断全部交给 TitlingAxes（设计单 §3）：A 定谥等、B 定能不能落恶字、C 判弱主。
        // 这里只做一次映射与一次分派，不再自己算功德、也不再自己判恶字。
        TitlingAxes.Facts facts = ToFacts(pRecord, m);
        TitlingAxes.Verdict decision = TitlingAxes.Judge(facts);

        verdict.merit = decision.merit;
        m.merit = decision.merit;
        verdict.metrics = m;
        verdict.facts = facts;
        verdict.trait = Strongest(m);
        verdict.conduct = decision.vice;
        verdict.viceTier = decision.viceTier;
        verdict.route = decision.route;

        switch (decision.route)
        {
            case TitlingAxes.RouteMinor:
            case TitlingAxes.RouteMourning:
                verdict.grade = Middle;
                verdict.family = FamilyMourning;
                break;

            case TitlingAxes.RouteDark:
                {
                    List<TitlingAxes.Candidate> candidates = TitlingAxes.DarkCandidates(facts, decision);
                    if (candidates.Count > 0)
                    {
                        string word = candidates[0].word;
                        verdict.evidence = candidates[0].evidence;
                        verdict.forcedWord = word;
                        // R9：整串候选一起带下去，本朝用过首选就退次选，不退美字。
                        string[] pool = new string[candidates.Count];
                        for (int i = 0; i < candidates.Count; i++) pool[i] = candidates[i].word;
                        verdict.darkWords = pool;
                        verdict.grade = Lower;
                        verdict.family = FamilyDark;
                    }
                    else
                    {
                        // 路线判成恶字却给不出字：退回美字，不猜、不兜底造字。
                        verdict.grade = decision.merit >= TitlingAxes.UpFloor ? Upper : Middle;
                        verdict.family = PositiveFamily(m);
                    }
                    break;
                }

            case TitlingAxes.RouteWeak:
                // 弱主（隐 / 声）：无战事、无营建、无外交、无著述，人口与疆域也没实质增长。
                verdict.grade = Middle;
                verdict.family = FamilyWeak;
                verdict.evidence = "无为：无战事、营建、外交、著述，在位 " + m.years + " 年";
                break;

            case TitlingAxes.RouteShort:
                // 短祚（在位数年而终）：两年之内判不了优劣，按身死之状分流（R8）。
                verdict.grade = Middle;
                verdict.family = FamilyMourning;
                verdict.evidence = (m.violentDeath ? "在位 " + m.years + " 年，殁于非命" : "在位 " + m.years + " 年，善终")
                    + "：祚短不足以论治";
                break;

            case TitlingAxes.RouteLow:
                // 功档在下：过重改族（灵/荒），否则落不指罪状的下谥。判据文案在落档处统一写。
                ApplyUnderlying(verdict, m, decision);
                break;

            case TitlingAxes.RoutePraise:
                // R2：A 到线就给美字。内乱与灾异已经按 -14/-10 扣在 A 里，
                // 不能再让后果门把它改判成荒、灵——否则「有功不判恶」在这条路上失效
                // （设计单 §6 ①：九十七分的开国之君最后称幽王）。
                verdict.grade = Upper;
                verdict.family = PositiveFamily(m);
                break;

            default:
                ApplyUnderlying(verdict, m, decision);
                break;
        }
        return verdict;
    }

    /// <summary>
    /// 谥据里的峰值片段：只在任内确实打下过更多城时写，避免把「疆域未动」也标成拓地。
    /// </summary>
    private static string PeakNote(ReignMetrics pMetrics)
    {
        if (pMetrics.peakCities <= pMetrics.reignCities) return string.Empty;
        return "（峰值 " + pMetrics.peakCities.ToString(CultureInfo.InvariantCulture)
            + " 城，即位 " + pMetrics.reignCities.ToString(CultureInfo.InvariantCulture) + " 城）";
    }

    /// <summary>
    /// 功过两轴的落档（v1.41）：功档已由 TitlingAxes.GradeOf 算好，这里只把「过」落成族与
    /// 双谥资格——功本下档又逢重过，族改失德（灵/荒）；本档而逢重过，仍记功、给功过合谥；
    /// 其余按功档落档，饥荒另立灾异族。私德不在这里出场（B 走恶字路线）。
    /// </summary>
    private static void ApplyUnderlying(ReignVerdict pVerdict, ReignMetrics pMetrics, TitlingAxes.Verdict pDecision)
    {
        pVerdict.fault = pDecision.fault;
        int gongGrade = TitlingAxes.GongGrade(pDecision.merit);
        if (gongGrade == Lower && pDecision.fault >= 2)
        {
            // 功本在下档又逢重过：族改失德，由 PickSpecial 在灵/荒里按轻重选。
            pVerdict.grade = Middle;
            pVerdict.family = FamilyDisorder;
            return;
        }
        if (pDecision.grade == Lower)
        {
            // 功中/下而被过降档：仍记「事功不立」，不给美字，也不改指罪状。
            pVerdict.grade = Lower;
            pVerdict.family = 0;
            pVerdict.evidence = "功课 " + pDecision.merit.ToString("0", CultureInfo.InvariantCulture)
                + PeakNote(pMetrics)
                + "（" + GradeName(gongGrade) + "档，过 " + pDecision.fault + " 档"
                + (pMetrics.loss >= 0.01f
                    ? "，失地 " + (pMetrics.loss * 100f).ToString("0", CultureInfo.InvariantCulture) + "%"
                    : "，内乱 " + F(pMetrics.unrest))
                + "）：事功不立";
            return;
        }

        pVerdict.grade = pDecision.grade;
        if (pMetrics.famines > 0 && pMetrics.people < -0.2f)
        {
            pVerdict.grade = Middle;
            pVerdict.family = FamilyCalamity;
            return;
        }
        pVerdict.family = PositiveFamily(pMetrics);
        if (pDecision.fault >= 2)
        {
            // 功本在上档、过在任内：降一档仍记功，给「功字 + 贬字」的美恶合谥。
            pVerdict.faultPair = true;
            pVerdict.evidence = "功课 " + pDecision.merit.ToString("0", CultureInfo.InvariantCulture)
                + PeakNote(pMetrics)
                + "（" + GradeName(TitlingAxes.GongGrade(pDecision.merit)) + "档），过 " + pDecision.fault + " 档"
                + (pMetrics.loss >= 0.01f
                    ? "：失地 " + (pMetrics.loss * 100f).ToString("0", CultureInfo.InvariantCulture) + "%"
                    : "：内乱 " + F(pMetrics.unrest));
        }
    }

    /// <summary>
    /// ReignMetrics → TitlingAxes.Facts 的唯一映射点。以后多一项证据只改这里，
    /// 判断规则里不出现 ReignMetrics，这样规则能进 Tools/sim 直链推演。
    /// </summary>
    private static TitlingAxes.Facts ToFacts(ReignRecord pRecord, ReignMetrics m)
    {
        int traits = m.traitMask;
        TitlingAxes.Facts facts = new TitlingAxes.Facts();
        facts.known = m.known;
        facts.years = m.years;
        facts.realm = m.realm;
        facts.loss = m.loss;
        facts.people = m.people;
        facts.war = m.war;
        facts.casualty = m.casualty;
        facts.peace = m.peace;
        facts.legitimacy = m.legitimacy;
        facts.tenure = m.tenure;
        facts.building = m.building;
        facts.diplomacy = m.diplomacy;
        facts.letters = m.letters;
        facts.benevolence = m.benevolence;
        facts.unrest = m.unrest;
        facts.calamity = m.calamity;

        facts.destructiveRites = m.destructiveRites;
        facts.brokenAlliances = m.brokenAlliances;
        facts.ascensions = m.ascensions;
        facts.personalKills = m.personalKills;
        facts.personalLoot = m.personalLoot;
        facts.madnessRite = m.madnessRite;

        facts.greedy = TraitMask.Has(traits, TraitMask.Greedy);
        facts.thief = TraitMask.Has(traits, TraitMask.Thief);
        facts.lustful = TraitMask.Has(traits, TraitMask.Lustful);
        facts.madness = TraitMask.Has(traits, TraitMask.Madness);
        facts.paranoid = TraitMask.Has(traits, TraitMask.Paranoid);
        facts.deceitful = TraitMask.Has(traits, TraitMask.Deceitful);
        facts.evil = TraitMask.Has(traits, TraitMask.Evil);
        facts.psychopath = TraitMask.Has(traits, TraitMask.Psychopath);
        facts.hotheaded = TraitMask.Has(traits, TraitMask.Hotheaded);
        facts.stupid = TraitMask.Has(traits, TraitMask.Stupid);
        facts.ambitious = TraitMask.Has(traits, TraitMask.Ambitious);

        // 模组禀性与德行：只落事实，Merit/Vice 不看它们（分则 T7.3）。
        facts.prodigy = TraitMask.Has(traits, TraitMask.Prodigy);
        facts.saint = TraitMask.Has(traits, TraitMask.Saint);
        facts.phoenix = TraitMask.Has(traits, TraitMask.Phoenix);
        facts.sunFace = TraitMask.Has(traits, TraitMask.SunFace);
        facts.fierce = TraitMask.Has(traits, TraitMask.Fierce);
        facts.suspicious = TraitMask.Has(traits, TraitMask.Suspicious);
        facts.filial = TraitMask.Has(traits, TraitMask.Filial);
        facts.thrifty = TraitMask.Has(traits, TraitMask.Thrifty);
        facts.rebel = TraitMask.Has(traits, TraitMask.Rebel);
        facts.strategist = TraitMask.Has(traits, TraitMask.Strategist);

        // m.building / m.diplomacy 存的是密度不是次数；C 只问「有没有做过」，密度 >0 等价于至少一次。
        facts.buildCount = m.building > 0f ? 1 : 0;
        facts.diplomacyCount = m.diplomacy > 0f ? 1 : 0;
        facts.warCount = pRecord.warWon + pRecord.warLost + pRecord.warPeace;
        facts.warLost = pRecord.warLost;
        facts.books = m.books;
        facts.cultureChanges = m.cultureChanges;

        facts.minor = m.minor;
        facts.child = m.child;
        facts.countryEnded = m.countryEnded;
        facts.violentDeath = m.violentDeath;
        return facts;
    }

    /// <summary>
    /// 从事件流一次统计。新事件看 tag；旧档 tag=0 时按 kind/text 回退，
    /// 不把 v13 旧账本误判成「无内乱、无灾异」。
    /// </summary>
    private static void CountEvents(ReignRecord pRecord, ref ReignMetrics m, int pYears, PosthumousInput input)
    {
        if (pRecord == null || pRecord.events == null) return;
        int cityRevolt = 0, civil = 0;
        HashSet<int> breakYears = null;
        int famine = 0, plague = 0, otherDisaster = 0;
        int books = 0, alliances = 0, broken = 0, stop = 0;
        int newLang = 0, newRel = 0, newCul = 0, changeLang = 0, changeCul = 0, changeRel = 0;
        int ascension = 0, causeRebellion = 0, destructive = 0, merciful = 0, madnessRite = 0;
        int buildCount = 0, diplomacyCount = 0;

        for (int i = 0; i < pRecord.events.Count; i++)
        {
            ReignEvent e = pRecord.events[i];
            if (e == null) continue;
            if (e.kind == ReignEvent.BUILD) buildCount++;
            bool allianceBreak = ReignTag.Has(e.tag, ReignTag.AllianceDestroy);
            if (e.kind == ReignEvent.DIPLOMACY && !allianceBreak) diplomacyCount++;

            int tag = e.tag;
            if (tag != 0)
            {
                if (ReignTag.Has(tag, ReignTag.CityRevolt)) cityRevolt++;
                if (ReignTag.Has(tag, ReignTag.CivilWar)) civil++;
                if (ReignTag.Has(tag, ReignTag.Famine)) famine++;
                if (ReignTag.Has(tag, ReignTag.Plague)) plague++;
                if (ReignTag.Has(tag, ReignTag.OtherDisaster)) otherDisaster++;
                if (ReignTag.Has(tag, ReignTag.Book)) books++;
                if (ReignTag.Has(tag, ReignTag.NewCity)) m.newCities++;
                if (ReignTag.Has(tag, ReignTag.AllianceCreate) || ReignTag.Has(tag, ReignTag.AllianceJoin)) alliances++;
                if (ReignTag.Has(tag, ReignTag.AllianceDestroy) && (breakYears ??= new HashSet<int>()).Add(e.year)) broken++;
                if (ReignTag.Has(tag, ReignTag.StopWar)) stop++;
                if (ReignTag.Has(tag, ReignTag.NewLanguage)) newLang++;
                if (ReignTag.Has(tag, ReignTag.NewReligion)) newRel++;
                if (ReignTag.Has(tag, ReignTag.NewCulture)) newCul++;
                if (ReignTag.Has(tag, ReignTag.ChangeLanguage)) changeLang++;
                if (ReignTag.Has(tag, ReignTag.ChangeCulture)) changeCul++;
                if (ReignTag.Has(tag, ReignTag.ChangeReligion)) changeRel++;
                if (ReignTag.Has(tag, ReignTag.ClanAscension)) ascension++;
                if (ReignTag.Has(tag, ReignTag.CauseRebellion)) causeRebellion++;
                if (ReignTag.Has(tag, ReignTag.DestructiveRite)) destructive++;
                if (ReignTag.Has(tag, ReignTag.MercifulRite)) merciful++;
                if (ReignTag.Has(tag, ReignTag.MadnessRite)) madnessRite++;
                continue;
            }

            // v13 回退：只看 kind 与已写死的短句，不解析玩家可见长文。
            string text = e.text ?? string.Empty;
            if (e.kind == ReignEvent.DISASTER)
            {
                if (text.IndexOf("饥", StringComparison.Ordinal) >= 0) famine++;
                else if (text.IndexOf("疫", StringComparison.Ordinal) >= 0) plague++;
                else otherDisaster++;
            }
            else if (e.kind == ReignEvent.REVOLT)
            {
                if (text.IndexOf("清君侧", StringComparison.Ordinal) >= 0
                    || text.IndexOf("裂国", StringComparison.Ordinal) >= 0
                    || text.IndexOf("碎国", StringComparison.Ordinal) >= 0
                    || text.IndexOf("割据", StringComparison.Ordinal) >= 0
                    || text.IndexOf("内战", StringComparison.Ordinal) >= 0
                    || text.IndexOf("诸城自立", StringComparison.Ordinal) >= 0
                    || text.IndexOf("诸城叛", StringComparison.Ordinal) >= 0
                    || text.IndexOf("诸城分王", StringComparison.Ordinal) >= 0
                    || text.IndexOf("裂土为王", StringComparison.Ordinal) >= 0
                    || text.IndexOf("王冠碎", StringComparison.Ordinal) >= 0
                    || text.IndexOf("社稷崩", StringComparison.Ordinal) >= 0
                    || text.IndexOf("王纲解纽", StringComparison.Ordinal) >= 0
                    || text.IndexOf("内叛", StringComparison.Ordinal) >= 0)
                    civil++;
                else cityRevolt++;
            }
            else if (e.kind == ReignEvent.DIPLOMACY)
            {
                if (text.IndexOf("绝盟", StringComparison.Ordinal) >= 0
                    || text.IndexOf("散盟", StringComparison.Ordinal) >= 0
                    || text.IndexOf("解盟", StringComparison.Ordinal) >= 0
                    || text.IndexOf("盟散", StringComparison.Ordinal) >= 0
                    || text.IndexOf("盟解", StringComparison.Ordinal) >= 0
                    || text.IndexOf("盟罢", StringComparison.Ordinal) >= 0)
                {
                    diplomacyCount--;
                    if ((breakYears ??= new HashSet<int>()).Add(e.year)) broken++;
                }
                else if (text.IndexOf("盟", StringComparison.Ordinal) >= 0) alliances++;
                else if (text.IndexOf("罢兵", StringComparison.Ordinal) >= 0
                    || text.IndexOf("和", StringComparison.Ordinal) >= 0) stop++;
            }
        }

        float decay = 1f + pYears / 20f;
        m.unrest = Clamp((cityRevolt * 0.3f + civil * 0.8f) / decay, 0f, 1f);
        m.calamity = Clamp((famine * 0.7f + plague * 0.4f) / decay, 0f, 1f);
        m.building = Clamp(buildCount / (1f + pYears / 3f), 0f, 1f);
        m.diplomacy = Clamp((alliances + stop) / (1f + pYears / 5f), 0f, 1f);

        m.books = books;
        m.cultureChanges = newLang + newRel + newCul + changeLang + changeCul + changeRel;
        m.destructiveRites = destructive;
        m.mercifulRites = merciful;
        m.brokenAlliances = broken;
        m.ascensions = ascension;
        m.madnessRite = madnessRite;
        m.revolts = cityRevolt + civil;
        m.disasters = famine + plague + otherDisaster;
        m.famines = famine;
        m.plagues = plague;

        int traits = pRecord.traitMask;
        bool evil = TraitMask.Has(traits, TraitMask.Evil) || TraitMask.Has(traits, TraitMask.Psychopath);
        bool content = TraitMask.Has(traits, TraitMask.Content);
        bool honest = TraitMask.Has(traits, TraitMask.Honest);
        bool peaceful = TraitMask.Has(traits, TraitMask.Peaceful);
        bool lustful = TraitMask.Has(traits, TraitMask.Lustful);
        bool greedy = TraitMask.Has(traits, TraitMask.Greedy);
        bool thief = TraitMask.Has(traits, TraitMask.Thief);
        bool deceitful = TraitMask.Has(traits, TraitMask.Deceitful);
        bool paranoid = TraitMask.Has(traits, TraitMask.Paranoid);
        bool madness = TraitMask.Has(traits, TraitMask.Madness);

        int creates = newLang + newRel + newCul;
        if (input != null)
        {
            input.cityRevolt = cityRevolt;
            input.civilWar = civil;
            input.famine = famine;
            input.plague = plague;
            input.otherDisaster = otherDisaster;
            input.builds = buildCount;
            input.newCities = m.newCities;
            input.books = books;
            input.cultureCreated = creates;
            input.cultureChanged = changeLang + changeCul + changeRel;
            input.diplomacy = Math.Max(diplomacyCount, alliances + stop);
            input.mercifulRites = merciful;
            input.ascensions = ascension;
            input.destructiveRites = destructive;
            input.brokenAlliances = broken;
            input.madnessRite = madnessRite;
        }
        m.letters = Clamp((books + creates * 2f + m.cultureChanges * 0.5f) / 6f, 0f, 1f);
        m.benevolence = Clamp((merciful + (content ? 1 : 0) + (honest ? 1 : 0) + (peaceful ? 1 : 0)) / 3f, 0f, 1f);
        m.atrocity = Clamp((destructive + causeRebellion + ascension + (evil && pRecord.personalKills >= 10 ? 1 : 0)) / 3f, 0f, 1f);
        m.excess = Clamp(((lustful ? 1 : 0) + (greedy ? 1 : 0) + (thief ? 1 : 0) + (pRecord.personalLoot >= 500 ? 1 : 0)) / 3f, 0f, 1f);
        m.deceit = Clamp((broken + (deceitful ? 1 : 0)) / 2f, 0f, 1f);
        m.chaos = Clamp(((madness ? 1 : 0) + (madnessRite > 0 ? 0.5f : 0)
            + (paranoid && m.unrest >= 0.3f ? 0.5f : 0)) / 2f, 0f, 1f);
    }

    internal static TitlingAxes.Facts TempleAxes(ReignRecord record, int endYear)
    {
        return ToFacts(record, Measure(record, endYear, null));
    }

    internal static PosthumousInput PosthumousFacts(ReignRecord record, int endYear)
    {
        var input = new PosthumousInput();
        if (record == null)
        {
            input.statsKnown = false;
            return input;
        }
        ReignMetrics m = Measure(record, endYear, input);
        input.reignId = record.reignId;
        input.reignWorldLand = record.reignWorldLand;
        input.reignWorldPop = record.reignWorldPop;
        input.endWorldLand = record.endWorldLand;
        input.endWorldPop = record.endWorldPop;
        input.reignLand = record.reignLand;
        input.peakLand = record.peakLand;
        input.endLand = record.endLand;
        input.reignCities = record.reignCities;
        input.peakCities = m.peakCities;
        input.endCities = record.endCities;
        input.reignPopulation = record.reignPopulation;
        input.endPopulation = record.endPopulation;
        input.offspringCount = record.offspringCount;
        input.livingOffspringCount = record.livingOffspringCount;
        input.years = Math.Max(0, m.years);
        input.deathAge = record.deathAge;
        input.accessionAge = record.deathAge > 0 && record.deathYear > 0 && record.year > 0
            ? record.deathAge - (record.deathYear - record.year) : m.ageAtAccession;
        input.deathCause = record.deathCause;
        input.traitMask = record.traitMask;
        input.legitimacy = m.legitimacy;
        input.warWon = record.warWon;
        input.warLost = record.warLost;
        input.warPeace = record.warPeace;
        input.deadOurs = record.deadOurs;
        input.deadTheirs = record.deadTheirs;
        input.personalKills = record.personalKills;
        input.personalLoot = record.personalLoot;
        input.isUsurper = AccessionKinds.IsUsurpation(record.accessionKind);
        input.activeUsurpation = AccessionKinds.IsActiveCoup(record.accessionKind);
        input.imperial = record.imperial;
        input.restored = record.restored;
        input.revival = record.revivalYear >= 0 && record.revivalYear >= record.year && record.revivalYear <= endYear;
        input.countryEnded = record.endKind == ReignEndKind.CountryEnded;
        input.statsKnown = record.statsKnown;
        input.contemporaryScaleQualified = record.contemporaryScaleQualified;
        return input;
    }

    private static ReignMetrics Measure(ReignRecord pRecord, int pEndYear, PosthumousInput input)
    {
        ReignMetrics m = new ReignMetrics();
        int years = pRecord.Duration(pEndYear);
        m.years = years;
        m.tenure = Clamp(years / 25f, 0f, 1f);

        // 功按峰值（v1.41）：疆域取任内最高城数，不拿首尾两次快照相减——
        // 首尾相减会把「打到十七城、晚年丢回十城」读成「一寸未拓」。
        int peak = pRecord.peakCities >= 0 ? pRecord.peakCities : pRecord.endCities;
        // 峰值不会低于即位时的规模：旧档缺逐年快照时，不能把「丢了大半疆土」读成「疆域纹丝未动」。
        if (pRecord.reignCities > peak) peak = pRecord.reignCities;
        // 也不会低于卸任时的规模：卸任那年落的城赶不上年度快照（save4 有 4 例），
        // 读成「峰值小于末值」会同时把疆域记成负、把失地记成正。
        if (pRecord.endCities > peak) peak = pRecord.endCities;
        m.peakCities = peak;
        m.reignCities = pRecord.reignCities;
        int cityDelta = peak - pRecord.reignCities;
        m.realm = Clamp(cityDelta / Math.Max(2f, pRecord.reignCities * 0.5f), -1f, 1f);
        m.loss = peak > 0 ? Clamp((peak - pRecord.endCities) / (float)peak, 0f, 1f) : 0f;

        int popDelta = pRecord.endPopulation - pRecord.reignPopulation;
        m.people = Clamp(popDelta / Math.Max(50f, pRecord.reignPopulation), -1f, 1f);

        // 「战」是净胜率（胜 1、败 -1.25），和局只说明打过、不折算胜绩。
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

        // 法统只取正分：得位不正是不利条件，不是「失德」；不再由它直接判恶谥。
        float legitimacy;
        if (pRecord.dynastyGeneration <= 1 && !pRecord.restored) legitimacy = 1.0f;
        else
        {
            switch ((KinDegree)pRecord.degree)
            {
                case KinDegree.Direct: legitimacy = 0.8f; break;
                case KinDegree.Sibling: legitimacy = 0.5f; break;
                case KinDegree.Collateral: legitimacy = 0.2f; break;
                case KinDegree.Ancestor: legitimacy = 0.3f; break;
                case KinDegree.Unrelated: legitimacy = 0f; break;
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

        m.personalKills = pRecord.personalKills;
        m.personalLoot = pRecord.personalLoot;
        m.traitMask = pRecord.traitMask;
        CountEvents(pRecord, ref m, years, input);
        if (m.calamity <= 0f && m.disaster > 0f) m.calamity = Clamp(m.disaster * 0.5f, 0f, 1f);

        m.ageAtDeath = pRecord.deathAge;
        m.ageKnown = pRecord.deathAge > 0;
        m.minor = m.ageKnown && pRecord.deathAge < 20;
        m.ageAtAccession = m.ageKnown && years > 0 ? pRecord.deathAge - years + 1 : -1;
        // 冲只给「幼少而在位未长成」：成年后死的幼主不再称冲。
        m.child = m.ageKnown && m.ageAtAccession > 0 && m.ageAtAccession <= 12
            && pRecord.deathAge > 0 && pRecord.deathAge < 20;
        m.countryEnded = ReignEndKind.IsCountryEnd(pRecord.endKind);
        // 死因只有文本，没有枚举：R8 的短祚分流要分「战死」与「善终」两类。
        m.violentDeath = pRecord.deathCause == ChronicleText.DeathCauseBattle
            || pRecord.deathCause == ChronicleText.DeathCauseViolent
            || pRecord.deathCause == ChronicleText.DeathCauseSlain
            || pRecord.deathCause == ChronicleText.DeathCauseRaid
            || pRecord.deathCause == ChronicleText.DeathCauseBeast;

        m.known = true;

        return m;
    }

    private static int PositiveFamily(ReignMetrics m)
    {
        if (m.realm >= 0.5f || m.war >= 0.25f) return FamilyMartial;
        if (m.people >= 0.25f || m.building >= 0.5f || m.letters >= 0.5f) return FamilyCivil;
        if (m.peace >= 0.5f || m.tenure >= 0.6f || m.unrest <= 0.1f) return FamilySteady;
        return FamilyCivil;
    }

    /// <summary>
    /// 选谥。顺序：① 有典双谥（同档同族、过门槛、本王朝没用过）；② 派生双谥（主评字 + 兼容前缀）；
    /// ③ 单字；④ 实在用完才允许重名。pUsed 是本王朝已用过的谥号，保证一位君主一个号。
    /// 平手取字库顺序，读档重算结果一致。
    /// </summary>
    internal static string Pick(ReignVerdict pVerdict, HashSet<string> pUsed, out string pPhrase, out string pSource)
    {
        return Pick(pVerdict, pUsed, null, out pPhrase, out pSource);
    }

    /// <summary>
    /// 同上，另带全图已用谥字计数（字 → 用过几次）。R7 在点积近并列时取用得最少的字，
    /// 治的正是「一个槽位九个人都叫隐、全世界两百多个荒」。计数由账本现扫，不进存档。
    /// </summary>
    internal static string Pick(ReignVerdict pVerdict, HashSet<string> pUsed, Dictionary<string, int> pGlobal,
                                out string pPhrase, out string pSource)
    {
        pPhrase = string.Empty;
        pSource = string.Empty;
        if (pVerdict == null) return "平";

        // 年龄门优先于恶谥证据：幼主有特质/内乱证据也不能写成荒、灵、厉。
        // 这是 D125 的硬约束；此前 forcedWord 先行，未成年会绕过年龄门。
        if (pVerdict.metrics.minor)
            return PickSpecial(pVerdict, pUsed, out pPhrase);

        // 个人证据门直接命中恶谥：按罪状轻重逐条试，本朝用过就退次选恶字（R9）。
        // 旧码在这一步直接退正面字，于是判「炀」的人拿到了「武」——判据整个反过来。
        if (!string.IsNullOrEmpty(pVerdict.forcedWord))
        {
            string[] pool = pVerdict.darkWords;
            if (pool == null || pool.Length == 0) pool = new[] { pVerdict.forcedWord };
            for (int i = 0; i < pool.Length; i++)
            {
                if (string.IsNullOrEmpty(pool[i])) continue;
                if (pUsed != null && pUsed.Contains(pool[i])) continue;
                pPhrase = PhraseOf(pool[i]);
                return pool[i];
            }
            // 这批罪状字全用过：退「不指罪状」的下谥（虚、野、闻…），也不退美字。
            string quiet = PickQuietLower(pUsed, pGlobal, out pPhrase);
            if (quiet.Length > 0) return quiet;
            pPhrase = "治而无眚曰平";
            return "平";
        }

        // 年龄/亡国/内乱/饥荒四类特殊门：不参与上中下档的常规选字。
        if (pVerdict.family == FamilyMourning || pVerdict.family == FamilyDisorder
            || pVerdict.family == FamilyCalamity)
            return PickSpecial(pVerdict, pUsed, out pPhrase);

        float[] x = Vector(pVerdict.metrics);
        int[] ranked = RankedWords(pVerdict, x);

        // 谥法长短按功德分层，不是一律双字：
        //   下谥、中谥一律单字（周厉王、隋炀帝、周平王、周桓王）；
        //   上谥平常也单字（楚武王），只有功德极盛（84 分以上）才加一字（秦昭襄王、赵武灵王）。
        // 双谥是殊荣，不是默认；一朝的君主该有长有短，正如史书里的国别差异。
        // R2 的例外：功业到美字线、失德却也够两条——给有典的美恶合谥（赵武灵王：武+灵）。
        // 记功也记乱，才是「有功不判恶」的正确读法；没有典就退纯美字，不造「武炀」这种没出处的字。
        if (pVerdict.route == TitlingAxes.RoutePraise && pVerdict.viceTier >= 2)
        {
            string mixed = PickMixedPair(pVerdict, x, pUsed, out pPhrase, out pSource);
            if (mixed != null) return mixed;
        }

        bool premium = IsPremium(pVerdict);

        // 功过合谥（v1.41）：功成而过重、档位已被降下来的君主，仍给「功字 + 贬字」——
        // 白弃玄这类「拓地十七城、晚年内乱失地」的人，只给灵/荒等于把前半生抹掉。
        if (pVerdict.faultPair)
        {
            string faultPair = PickFaultPair(pVerdict, x, pUsed, pGlobal, out pPhrase, out pSource);
            if (faultPair != null) return faultPair;
            // 有典的「美 + 贬」只有武灵一条，本朝先用掉了：退到同族最不溢美的单字
            // （壮「武而不遂」、毅、果），仍记武功，也不把后半生的乱写成纯美谥。
            int quiet = PickQuietFault(pVerdict, ranked, pUsed, x);
            if (quiet >= 0)
            {
                pPhrase = Words[quiet].Phrase;
                pSource = string.Empty;
                return Words[quiet].Word;
            }
        }

        if (premium)
        {
            string doubled = PickDouble(pVerdict, x, ranked, pUsed, pGlobal, out pPhrase, out pSource);
            if (doubled != null) return doubled;
        }

        int singlePick = PickSingle(ranked, pUsed, pGlobal, x);
        if (singlePick >= 0)
        {
            pPhrase = Words[singlePick].Phrase;
            return Words[singlePick].Word;
        }

        // 单字用尽（一朝几十位君主）才升格双谥：宁可加长，也不重号。
        if (!premium)
        {
            string doubled = PickDouble(pVerdict, x, ranked, pUsed, pGlobal, out pPhrase, out pSource);
            if (doubled != null) return doubled;
        }

        // 本档本族用尽：先换一个未用的正面字，宁可跨档，也不重号。
        string unused = FirstUnusedPositive(pUsed, out pPhrase);
        if (unused.Length > 0) return unused;

        // 一个王朝几乎用尽全部正面字才会走到这里：宁可重名，也不让谥号空着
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

    /// <summary>
    /// 特殊门选字：年龄（殇/伤/冲/哀/悼/怀/愍）、内乱（灵/荒）、饥荒（糠）。
    /// 顺序按证据强弱，不按功德分；同朝用过就退下一个，最后退「平」。
    /// </summary>
    private static string PickSpecial(ReignVerdict pVerdict, HashSet<string> pUsed, out string pPhrase)
    {
        pPhrase = string.Empty;
        ReignMetrics m = pVerdict.metrics;
        string[] order;
        // 年龄门最优先：幼主即使有内乱/饥荒/亡国证据，也只给殇伤哀悼怀愍冲，
        // 不能因 family 落在 Disorder/Calamity 就先写成荒/灵/糠。
        if (m.minor)
        {
            List<string> mourning = new List<string>();
            if (m.ageAtDeath > 0 && m.ageAtDeath < 18)
            {
                mourning.Add("殇");
                mourning.Add("伤");
            }
            else
            {
                mourning.Add("伤");
                mourning.Add("殇");
            }
            mourning.Add("哀");
            mourning.Add("悼");
            mourning.Add("怀");
            mourning.Add("愍");
            // 冲只给「幼少在位、未长成」：19 岁而即位的幼主不能再称冲。
            if (m.child) mourning.Add("冲");
            mourning.Add("平");
            order = mourning.ToArray();
        }
        else if (pVerdict.route == TitlingAxes.RouteShort)
        {
            // R8：短祚按身死之状分流——殁于非命称愍，善终称悼。两年之内判不了「无为」。
            order = m.violentDeath
                ? new[] { "愍", "悼", "哀", "怀", "平" }
                : new[] { "悼", "愍", "哀", "怀", "平" };
        }
        else if (pVerdict.family == FamilyDisorder)
        {
            order = m.realm >= -0.2f && m.people >= -0.3f
                ? new[] { "灵", "荒", "平" }
                : new[] { "荒", "灵", "平" };
        }
        else if (pVerdict.family == FamilyCalamity)
        {
            order = m.famines > 0
                ? new[] { "糠", "哀", "愍", "平" }
                : new[] { "哀", "愍", "平" };
        }
        else if (m.countryEnded)
        {
            order = new[] { "哀", "愍", "悼", "怀", "平" };
        }
        else
        {
            order = new[] { "哀", "悼", "怀", "愍", "平" };
        }

        for (int i = 0; i < order.Length; i++)
        {
            if (pUsed != null && pUsed.Contains(order[i])) continue;
            pPhrase = PhraseOf(order[i]);
            return order[i];
        }
        string unused = FirstUnusedPositive(pUsed, out pPhrase);
        if (unused.Length > 0) return unused;
        pPhrase = "治而无眚曰平";
        return "平";
    }

    /// <summary>跨档兜底：只从正面族取一个未用字，避免长朝把「平」重成三四个。</summary>
    private static string FirstUnusedPositive(HashSet<string> pUsed, out string pPhrase)
    {
        pPhrase = string.Empty;
        for (int i = 0; i < Words.Length; i++)
        {
            if (Words[i].Family >= FamilyDark) continue;
            if (pUsed != null && pUsed.Contains(Words[i].Word)) continue;
            pPhrase = Words[i].Phrase;
            return Words[i].Word;
        }
        return string.Empty;
    }

    /// <summary>
    /// 谥法长短的分层线：功德 84 分以上才配双谥。史书里双谥是殊荣——
    /// 秦昭襄王、赵武灵王之外，同代诸侯多是单字的楚武王、燕文公。
    /// </summary>
    internal const float DoubleThreshold = 84f;

    /// <summary>这一任配不配双谥：只有上谥且功德极盛才算。</summary>
    internal const int DoubleMinYears = 8;

    internal static bool IsPremium(ReignVerdict pVerdict)
    {
        if (pVerdict == null || pVerdict.grade != Upper || pVerdict.merit < DoubleThreshold) return false;
        ReignMetrics m = pVerdict.metrics;
        return m.years >= DoubleMinYears && m.unrest < 0.3f && m.calamity < 0.3f;
    }

    /// <summary>
    /// 双谥的体量门（v1.41，用户 2026-11-20）：昭襄/孝武/光武是拓地兼大捷的名号，只给峰值 ≥12 城者；
    /// 庄襄/威烈/武成与其余有典双谥，峰值 6 城起；5 城以下一律单谥。空串即「派生双谥」的默认门。
    /// </summary>
    private static int MinPeakForPair(string pText)
    {
        switch (pText)
        {
            case "昭襄":
            case "孝武":
            case "光武":
                return 12;
            default:
                return 6;
        }
    }

    /// <summary>
    /// 过重而合谥已用尽时的退路：在同族同档的未用字里取贴合度**最低**的一个。
    /// 贴合度最低即最不溢美（壮「武而不遂曰壮」、毅「强而能断」、果「好力致勇」），
    /// 不挑「烈」「威」这种把内乱与失地一笔勾销的字。
    /// </summary>
    private static int PickQuietFault(ReignVerdict pVerdict, int[] pRanked, HashSet<string> pUsed, float[] pVector)
    {
        int best = -1;
        float bestFit = float.PositiveInfinity;
        for (int r = 0; r < pRanked.Length; r++)
        {
            PosthumousWord word = Words[pRanked[r]];
            if (word.Family != pVerdict.family) continue;
            if (pUsed != null && pUsed.Contains(word.Word)) continue;
            float fit = Dot(word.Weights, pVector);
            if (fit < bestFit - 0.0005f)
            {
                bestFit = fit;
                best = pRanked[r];
            }
        }
        return best;
    }

    /// <summary>全图同一双谥最多两次（v1.41）：双谥不再只在「本朝」去重。</summary>
    private static int CountGlobal(Dictionary<string, int> pGlobal, string pText)
    {
        if (pGlobal == null || string.IsNullOrEmpty(pText)) return 0;
        int n;
        return pGlobal.TryGetValue(pText, out n) ? n : 0;
    }

    /// <summary>
    /// 功过合谥（v1.41）：功档被过降了一档，但功业仍立得住，给「功字 + 贬字」的有典双谥（武灵）。
    /// 只取既有 Pairs，不造新词；贬字本来就写在这条合谥里，不再另判罪名。
    /// </summary>
    private static string PickFaultPair(ReignVerdict pVerdict, float[] pVector, HashSet<string> pUsed,
                                        Dictionary<string, int> pGlobal,
                                        out string pPhrase, out string pSource)
    {
        pPhrase = string.Empty;
        pSource = string.Empty;

        int best = -1;
        float bestFit = float.NegativeInfinity;
        for (int i = 0; i < Pairs.Length; i++)
        {
            PosthumousPair pair = Pairs[i];
            if (pair.Grade != pVerdict.grade) continue;
            if (!IsFaultPair(pair.Text)) continue;                    // 美+贬 或 贬+美
            if (pVerdict.family != 0 && !PairFitsFamily(pair, pVerdict.family)) continue;
            if (pUsed != null && pUsed.Contains(pair.Text)) continue;
            if (CountGlobal(pGlobal, pair.Text) >= 2) continue;        // 与 PickDouble 同口径：全图同谥最多两次
            if (!Gate(pair.Text, pVerdict.metrics)) continue;

            float fit = Dot(pair.Weights, pVector);
            if (fit > bestFit + 0.0005f)
            {
                bestFit = fit;
                best = i;
            }
        }
        if (best < 0) return null;
        pPhrase = Pairs[best].Phrase;
        pSource = Pairs[best].Source;
        return Pairs[best].Text;
    }

    /// <summary>
    /// R2 例外：美恶合谥。只在 Pairs 里找本来就有的组合（武灵、昭襄这类），按贴合度取最好的，
    /// 并且要求「乱而不损」——内乱过了 0.5 就不算「不损」，那是荒、灵的地界，不给合谥。
    /// </summary>
    private static string PickMixedPair(ReignVerdict pVerdict, float[] pVector, HashSet<string> pUsed,
                                        out string pPhrase, out string pSource)
    {
        pPhrase = string.Empty;
        pSource = string.Empty;
        if (pVerdict.metrics.unrest >= 0.5f || pVerdict.metrics.calamity >= 0.5f) return null;

        int best = -1;
        float bestFit = float.NegativeInfinity;
        for (int i = 0; i < Pairs.Length; i++)
        {
            PosthumousPair pair = Pairs[i];
            if (!IsBadForTemple(pair.Text)) continue;           // 只要「美 + 贬」的合谥
            if (pUsed != null && pUsed.Contains(pair.Text)) continue;
            if (!Gate(pair.Text, pVerdict.metrics)) continue;
            float fit = Dot(pair.Weights, pVector);
            if (fit > bestFit + 0.0005f)
            {
                bestFit = fit;
                best = i;
            }
        }
        if (best < 0) return null;
        pPhrase = Pairs[best].Phrase;
        pSource = Pairs[best].Source;
        return Pairs[best].Text;
    }

    /// <summary>
    /// 双谥：先取有典的（孝武、昭襄、武成），用尽再按构词表派生（昭武、明武、宣武）。
    /// 下谥不参与；一路都不成返回 null，交给单谥。
    /// </summary>
    private static string PickDouble(ReignVerdict pVerdict, float[] pVector, int[] pRanked,
                                     HashSet<string> pUsed, Dictionary<string, int> pGlobal,
                                     out string pPhrase, out string pSource)
    {
        pPhrase = string.Empty;
        pSource = string.Empty;
        if (pVerdict.grade == Lower) return null;

        // 体量门（v1.41）：五城以下不给双谥；全图同谥已出两次就不出第三次。
        int peak = pVerdict.metrics.peakCities;
        if (peak < MinPeakForPair(string.Empty)) return null;

        int bestPair = -1;
        float bestPairFit = float.NegativeInfinity;
        for (int i = 0; i < Pairs.Length; i++)
        {
            PosthumousPair pair = Pairs[i];
            if (pair.Grade != pVerdict.grade) continue;
            if (pVerdict.family != 0 && pair.Family != pVerdict.family && HasFamily(pVerdict.grade, pVerdict.family)) continue;
            if (!Gate(pair.Text, pVerdict.metrics)) continue;
            if (pUsed != null && pUsed.Contains(pair.Text)) continue;
            if (peak < MinPeakForPair(pair.Text)) continue;
            if (CountGlobal(pGlobal, pair.Text) >= 2) continue;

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
                    if (CountGlobal(pGlobal, name) >= 2) continue;
                    pPhrase = PhraseOf(prefixes[i]) + "；" + word.Phrase;
                    pSource = string.Empty;
                    return name;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 灾异字（湣愍哀悼冲绍殇怀）：只有真遭了灾、短折或得位不正才配得上。
    /// 隐、声不在此列：它们是弱主族（FamilyWeak），由 R4 的「无为且无成」统一放行，
    /// 若还压着灾异门，四十年不营不战的老实君主就永远拿不到「隐」（P3 用例抓到的错选）。
    /// </summary>
    private static readonly string[] CalamityWords =
    {
        "湣", "愍", "哀", "悼", "冲", "绍", "殇", "怀",
    };

    /// <summary>
    /// 下谥里「不指具体罪状」的十三个字（R6 / R9 用）：虚、野、闻、干、亢说的是有名无实、事功不立，
    /// 不是贪、虐、乱祭。有证据才能用的字（灵荒糠 + 恶字表的戾厉幽炀携缪…）一律不进这个池，
    /// 否则等于无凭据给人安罪名。
    /// </summary>
    private static readonly string[] LowNoEvidence =
    {
        "惑", "荡", "僭", "墨", "苛", "专", "轻", "褊", "亢", "干", "虚", "野", "闻",
    };

    /// <summary>R7 的并列带宽：点积差在这以内算「一样合适」，改按全图用得最少取字。</summary>
    internal const float NearTie = 0.5f;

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
        // 族属优先是本条规则的全部意义：不能因为「这一档恰好没这个族的字」就把武功之君
        // 判成「神」「广」这类文治字。档位缺族时先放宽档（见下），连族都没有才放宽族。
        bool useFamily = pVerdict.family != 0;
        for (int i = 0; i < Words.Length; i++)
        {
            if (Words[i].Grade != pVerdict.grade) continue;
            // 低治绩的下谥只从「不指罪状」的那几个里取：说事功不立，不说他贪、他虐（R6）。
            if (pVerdict.grade == Lower && !Contains(LowNoEvidence, Words[i].Word)) continue;
            // 常规美谥/平谥不混入殇伤、灵荒、糠、恶谥；这些只走各自的证据门。
            if (pVerdict.family >= FamilyMartial && pVerdict.family <= FamilySteady
                && Words[i].Family >= FamilyMourning) continue;
            if (useFamily && Words[i].Family != pVerdict.family) continue;
            if (Eligible(Words[i], pVerdict.metrics)) indexes.Add(i);
            else deferred.Add(i);
        }

        // 该档这一族被门槛清空：先放宽档（中谥的武功族只有「武灵」一条合谥，没有单字；
        // 合谥被本朝用掉后，退到同族的上谥单字壮、毅、果，仍写武功，不拿「舒」「神」顶替）；
        // 连同族字都没有，才放宽族，别让名号空着。
        if (indexes.Count == 0 && deferred.Count == 0 && useFamily)
        {
            for (int i = 0; i < Words.Length; i++)
            {
                if (Words[i].Family != pVerdict.family) continue;
                if (Words[i].Family >= FamilyMourning) continue;
                indexes.Add(i);
            }
            if (indexes.Count == 0)
            {
                for (int i = 0; i < Words.Length; i++)
                {
                    if (Words[i].Grade == pVerdict.grade) indexes.Add(i);
                }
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

    /// <summary>
    /// R7：先按贴合度找最好的未用字；点积差不超过 <see cref="NearTie"/> 的算「一样合适」，
    /// 取全图用得最少的那个——否则长朝九个「隐」、全世界两百多个「荒」，字号集中到没有辨识度。
    /// 没有全图计数时退回字库次序（平手按表序，读档重算结果一致）。
    /// </summary>
    private static int PickSingle(int[] pRanked, HashSet<string> pUsed, Dictionary<string, int> pGlobal, float[] pVector)
    {
        int best = -1;
        float bestFit = 0f;
        for (int r = 0; r < pRanked.Length; r++)
        {
            if (pUsed != null && pUsed.Contains(Words[pRanked[r]].Word)) continue;
            float fit = Dot(Words[pRanked[r]].Weights, pVector);
            if (best < 0)
            {
                best = pRanked[r];
                bestFit = fit;
                continue;
            }
            // 已按贴合度降序，出了并列带就不必再看
            if (fit < bestFit - NearTie) break;
            if (Count(pGlobal, Words[pRanked[r]].Word) < Count(pGlobal, Words[best].Word)) best = pRanked[r];
        }
        return best;
    }

    /// <summary>恶字整批用过之后退的字：下谥里不指罪状的那几个，宁可「名实不符」，也不给反过来的美字。</summary>
    private static string PickQuietLower(HashSet<string> pUsed, Dictionary<string, int> pGlobal, out string pPhrase)
    {
        pPhrase = string.Empty;
        int best = -1;
        for (int i = 0; i < Words.Length; i++)
        {
            if (!Contains(LowNoEvidence, Words[i].Word)) continue;
            if (pUsed != null && pUsed.Contains(Words[i].Word)) continue;
            if (best < 0 || Count(pGlobal, Words[i].Word) < Count(pGlobal, Words[best].Word)) best = i;
        }
        if (best < 0) return string.Empty;
        pPhrase = Words[best].Phrase;
        return Words[best].Word;
    }

    private static int Count(Dictionary<string, int> pUsage, string pWord)
    {
        if (pUsage == null || string.IsNullOrEmpty(pWord)) return 0;
        int n;
        return pUsage.TryGetValue(pWord, out n) ? n : 0;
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

    /// <summary>某个字能配出的派生前缀；不能作主评时为空。用例据此把所有派生号一次占掉，单字与双谥的边界才验得干净。</summary>
    internal static string[] Prefixes(string pWord, int pGrade)
    {
        return PrefixesFor(pWord, pGrade);
    }

    /// <summary>这个字在不在字库里（用例据此验证派生双谥的两个字都有谥法解）。</summary>
    internal static bool HasWord(string pWord)
    {
        return PhraseOf(pWord).Length > 0;
    }

    /// <summary>
    /// 恶谥/下谥：用于庙号兼容判断；按末字判，双谥「武灵」也算。
    /// 判据取自字库族属（失德/殇悼/乱政/灾异），不再另列一张字符表：
    /// 旧写法漏了 13 个失德字（惑荡僭墨苛专轻褊亢干虚野闻）——它们进恶字路线计分，
    /// 却不参与功过合谥与庙号判定，两条判据各说各话。
    /// </summary>
    internal static bool IsBadForTemple(string pWord)
    {
        if (string.IsNullOrEmpty(pWord)) return false;
        return IsBadFamily(FamilyOfWord(pWord[pWord.Length - 1].ToString()));
    }

    internal static bool IsLegacyTempleRebuke(string word)
    {
        return !string.IsNullOrEmpty(word)
            && "哀悼怀愍湣殇伤冲".IndexOf(word[word.Length - 1]) < 0 && IsBadForTemple(word);
    }

    /// <summary>贬族四类。弱主族（隐/声）不算恶谥：那是「无为」，不是过失。</summary>
    private static bool IsBadFamily(int pFamily)
    {
        return pFamily == FamilyDark || pFamily == FamilyMourning ||
               pFamily == FamilyDisorder || pFamily == FamilyCalamity;
    }

    /// <summary>用例用：字库里每个字的族必须与按字判读的族一致（W 走族表、A 显式写族，两条路不得分叉）。</summary>
    internal static string InconsistentFamily()
    {
        string bad = string.Empty;
        for (int i = 0; i < Words.Length; i++)
        {
            if (Words[i].Family == FamilyOfWord(Words[i].Word)) continue;
            bad += (bad.Length == 0 ? string.Empty : " ") + Words[i].Word + ":" + Words[i].Family + "/" + FamilyOfWord(Words[i].Word);
        }
        return bad.Length == 0 ? null : bad;
    }

    /// <summary>功过合谥的「先衰」字：史书里有典、贬在前的连读谥（顷襄、悼襄、景湣）。</summary>
    private static readonly string[] FaultHeads = { "顷", "悼", "湣" };

    /// <summary>功过合谥：史书里「有功有过」之君的连读谥，两种次序都算。
    /// 美+贬（武灵）按末字判；贬+美（顷襄、悼襄）按首字判。</summary>
    internal static bool IsFaultPair(string pText)
    {
        if (string.IsNullOrEmpty(pText) || pText.Length != 2) return false;
        if (IsBadForTemple(pText)) return true;
        char head = pText[0];
        for (int i = 0; i < FaultHeads.Length; i++)
        {
            if (FaultHeads[i].Length == 1 && FaultHeads[i][0] == head) return true;
        }
        return false;
    }

    /// <summary>功过合谥按「功字」配族：美+贬取首字（武灵→武，武功），贬+美取末字（顷襄→襄，武功）。
    /// 表里原有的 Family 是主评字的族，不动它（改标签会让旧朝谥号整批重排）。</summary>
    private static bool PairFitsFamily(PosthumousPair pPair, int pFamily)
    {
        if (pFamily == 0 || pPair.Family == pFamily) return true;
        string text = pPair.Text;
        if (string.IsNullOrEmpty(text) || text.Length != 2) return false;
        char merit = IsBadForTemple(text) ? text[0] : text[1];
        return FamilyOfWord(merit.ToString()) == pFamily;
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
            + "；杀 " + m.personalKills
            + "，掠 " + m.personalLoot
            + "，内乱 " + F(m.unrest)
            + "，灾异 " + F(m.calamity)
            + "，文教 " + F(m.letters)
            + "，暴行 " + F(m.atrocity)
            + (string.IsNullOrEmpty(pVerdict.evidence) ? string.Empty : "；证据：" + pVerdict.evidence)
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

    /// <summary>功档的说法只在判据文案里出现；判定一律走 TitlingAxes.GongGrade 的整数。</summary>
    private static string GradeName(int pGrade)
    {
        if (pGrade >= TitlingAxes.GradeUpper) return "上";
        return pGrade >= TitlingAxes.GradeMiddle ? "中" : "下";
    }

    private static float Clamp(float pValue, float pMin, float pMax)
    {
        if (pValue < pMin) return pMin;
        if (pValue > pMax) return pMax;
        return pValue;
    }
}
