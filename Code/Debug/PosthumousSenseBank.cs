using System;
using System.Collections.Generic;
using N = Chinese_Name.debug.PosthumousNature;
using A = Chinese_Name.debug.PosthumousAxis;

namespace Chinese_Name.debug;

public enum PosthumousNature { Unknown = 0, Praise = 1, Neutral = 2, Mourning = 3, Rebuke = 4 }
public enum PosthumousAxis { Unknown, Martial, Civil, Steady, Longevity, Minor, EarlyOrTragic, CalamityFall, ShortReign, Weak, Dark, Disorder, LowNoEvidence, CivilNeutral, Fault }

// Runtime-only evidence requirements; stable sense IDs and persisted values are unchanged.
public enum PosthumousEligibility { None, Minor, ChildAccession, Unavailable, Midlife, ShortLife, EarlyLife, PeacefulEnd, Longevity, Calamity, NationalCalamity, KilledByEnemy }

public sealed class PosthumousSense
{
    public readonly string Id, Word, Phrase, Source;
    public readonly PosthumousNature Nature;
    public readonly PosthumousAxis Axis;
    public readonly PosthumousEligibility Eligibility;

    internal PosthumousSense(string id, string word, PosthumousNature nature, PosthumousAxis axis, string phrase, string source,
        PosthumousEligibility eligibility = PosthumousEligibility.None)
    {
        Id = id;
        Word = word;
        Nature = nature;
        Axis = axis;
        Phrase = phrase;
        Source = source;
        Eligibility = eligibility;
    }
}

public sealed class PosthumousPairEntry
{
    public readonly string Word, Phrase, Source;
    public readonly PosthumousAxis Axis;
    public readonly int MinScaleTier;
    public readonly bool IsFaultPair, IsImperial;
    public readonly PosthumousEligibility Eligibility;

    internal PosthumousPairEntry(string word, PosthumousAxis axis, string phrase, string source, int minimum, bool fault, bool imperial,
        PosthumousEligibility eligibility = PosthumousEligibility.None)
    {
        Word = word;
        Axis = axis;
        Phrase = phrase;
        Source = source;
        MinScaleTier = minimum;
        IsFaultPair = fault;
        IsImperial = imperial;
        Eligibility = eligibility;
    }
}

public static class PosthumousSenseBank
{
    private const string Zhou = "《逸周书·谥法解》";
    private const string Su = "苏洵《谥法》";
    private const string SuVariant = "苏洵《谥法》靖条通作静、靓";
    private const string Zhao = "《三国志·赵云传》裴注引《云别传》";

    public static readonly IReadOnlyList<PosthumousSense> Senses = Array.AsReadOnly(new PosthumousSense[]
    {
        new PosthumousSense("u6b66", "武", N.Praise, A.Martial, "克定祸乱曰武", Zhou),
        new PosthumousSense("u8944", "襄", N.Praise, A.Martial, "辟地有德曰襄", Zhou),
        new PosthumousSense("u6853", "桓", N.Praise, A.Martial, "辟土服远曰桓", Zhou),
        new PosthumousSense("u5e84", "庄", N.Praise, A.Martial, "兵甲亟作曰庄", Zhou),
        new PosthumousSense("u5a01", "威", N.Praise, A.Martial, "猛以刚果曰威", Zhou),
        new PosthumousSense("u70c8", "烈", N.Praise, A.Martial, "有功安民曰烈", Zhou),
        new PosthumousSense("u7ffc", "翼", N.Praise, A.Martial, "刚克为伐曰翼", Zhou),
        new PosthumousSense("u52c7", "勇", N.Praise, A.Martial, "率义共用曰勇", Su),
        new PosthumousSense("u5709", "圉", N.Praise, A.Martial, "威德刚武曰圉", Zhou),
        new PosthumousSense("u6bc5", "毅", N.Praise, A.Martial, "致果杀敌曰毅", Su),
        new PosthumousSense("zhuang_martial", "壮", N.Praise, A.Martial, "胜敌克乱曰壮", Su),
        new PosthumousSense("u679c", "果", N.Praise, A.Martial, "好力致勇曰果", Su),
        new PosthumousSense("u6587", "文", N.Praise, A.Civil, "经纬天地曰文", Zhou),
        new PosthumousSense("u666f", "景", N.Praise, A.Civil, "布义行刚曰景", Zhou),
        new PosthumousSense("u5ba3", "宣", N.Praise, A.Civil, "圣善周闻曰宣", Zhou),
        new PosthumousSense("u662d", "昭", N.Praise, A.Civil, "昭德有劳曰昭", Zhou),
        new PosthumousSense("u660e", "明", N.Praise, A.Civil, "照临四方曰明", Zhou),
        new PosthumousSense("u6210", "成", N.Praise, A.Civil, "安民立政曰成", Zhou),
        new PosthumousSense("u5eb7", "康", N.Praise, A.Civil, "安乐抚民曰康", Zhou),
        new PosthumousSense("u7a46", "穆", N.Praise, A.Civil, "布德执义曰穆", Zhou),
        new PosthumousSense("u60e0", "惠", N.Praise, A.Civil, "柔质慈民曰惠", Zhou),
        new PosthumousSense("u61ff", "懿", N.Praise, A.Civil, "温柔贤善曰懿", Zhou),
        new PosthumousSense("u5fb7", "德", N.Praise, A.Civil, "绥柔士民曰德", Zhou),
        new PosthumousSense("u5b5d", "孝", N.Praise, A.Civil, "慈惠爱亲曰孝", Zhou),
        new PosthumousSense("u5fe0", "忠", N.Praise, A.Civil, "危身奉上曰忠", Zhou),
        new PosthumousSense("u4e49", "义", N.Praise, A.Civil, "制事合宜曰义", Su),
        new PosthumousSense("u793c", "礼", N.Praise, A.Civil, "奉义顺则曰礼", Su),
        new PosthumousSense("u4fe1", "信", N.Praise, A.Civil, "守命共时曰信", Su),
        new PosthumousSense("u6e29", "温", N.Praise, A.Civil, "德性宽和曰温", Su),
        new PosthumousSense("u826f", "良", N.Praise, A.Civil, "温良好乐曰良", Zhou),
        new PosthumousSense("gong_diligent", "恭", N.Praise, A.Civil, "执事坚固曰恭", Zhou),
        new PosthumousSense("jian_excess", "俭", N.Rebuke, A.LowNoEvidence, "菲薄废礼曰俭", Su),
        new PosthumousSense("u8ba9", "让", N.Praise, A.Civil, "推功尚善曰让", Su),
        new PosthumousSense("jing_diligent", "敬", N.Praise, A.Civil, "夙夜恭事曰敬", Zhou),
        new PosthumousSense("u8083", "肃", N.Praise, A.Civil, "执心决断曰肃", Zhou),
        new PosthumousSense("u6234", "戴", N.Praise, A.Civil, "爱民好治曰戴", Zhou),
        new PosthumousSense("u5143", "元", N.Praise, A.Civil, "能思辩众曰元", Zhou),
        new PosthumousSense("u5baa", "宪", N.Praise, A.Civil, "博闻多能曰宪", Zhou),
        new PosthumousSense("u7ae0", "章", N.Praise, A.Civil, "法度明大曰章", Su),
        new PosthumousSense("u732e", "献", N.Praise, A.Civil, "聪明睿智曰献", Su),
        new PosthumousSense("u5149", "光", N.Praise, A.Civil, "能绍前业曰光", Su),
        new PosthumousSense("u60ab", "悫", N.Praise, A.Civil, "行见中外曰悫", Zhou),
        new PosthumousSense("u5321", "匡", N.Praise, A.Civil, "贞心大度曰匡", Zhou),
        new PosthumousSense("u6b63", "正", N.Praise, A.Civil, "内外宾服曰正", Zhou),
        new PosthumousSense("u76f4", "直", N.Praise, A.Civil, "肇敏行成曰直", Zhou),
        new PosthumousSense("u8282", "节", N.Praise, A.Civil, "好廉自克曰节", Zhou),
        new PosthumousSense("u6bd4", "比", N.Praise, A.Civil, "择善而从曰比", Zhou),
        new PosthumousSense("u957f", "长", N.Praise, A.Civil, "教诲不倦曰长", Zhou),
        new PosthumousSense("u514b", "克", N.Praise, A.Civil, "爱民在刑曰克", Zhou),
        new PosthumousSense("u987a", "顺", N.Praise, A.Civil, "慈和遍服曰顺", Zhou),
        new PosthumousSense("u5ea6", "度", N.Praise, A.Civil, "心能制义曰度", Zhou),
        new PosthumousSense("u575a", "坚", N.Praise, A.Civil, "彰义掩过曰坚", Zhou),
        new PosthumousSense("u8a89", "誉", N.Praise, A.Civil, "状古述今曰誉", Zhou),
        new PosthumousSense("u5546", "商", N.Praise, A.Civil, "昭功宁民曰商", Zhou),
        new PosthumousSense("u4f7f", "使", N.Praise, A.Civil, "治民克尽曰使", Zhou),
        new PosthumousSense("u91d0", "釐", N.Praise, A.Civil, "质渊受谏曰釐", Zhou),
        new PosthumousSense("u614e", "慎", N.Praise, A.Civil, "敏以敬曰慎", Su),
        new PosthumousSense("si_virtue", "思", N.Praise, A.Civil, "道德纯一曰思", Zhou),
        new PosthumousSense("u9759", "静", N.Praise, A.Steady, "宽乐令终曰靖", SuVariant, PosthumousEligibility.PeacefulEnd),
        new PosthumousSense("u5b89", "安", N.Praise, A.Steady, "好和不争曰安", Zhou),
        new PosthumousSense("u5b9a", "定", N.Praise, A.Steady, "纯行不爽曰定", Zhou),
        new PosthumousSense("u9756", "靖", N.Praise, A.Steady, "宽乐令终曰靖", Zhou, PosthumousEligibility.PeacefulEnd),
        new PosthumousSense("u7b80", "简", N.Praise, A.Steady, "平易不訾曰简", Zhou),
        new PosthumousSense("u5937", "夷", N.Praise, A.Steady, "安心好静曰夷", Zhou),
        new PosthumousSense("u9753", "靓", N.Praise, A.Steady, "宽乐令终曰靖", SuVariant, PosthumousEligibility.PeacefulEnd),
        new PosthumousSense("u8003", "考", N.Praise, A.Steady, "大虑行节曰考", Zhou),
        new PosthumousSense("hu_longevity", "胡", N.Praise, A.Steady, "保民耆艾曰胡", Zhou, PosthumousEligibility.Longevity),
        new PosthumousSense("u8d1e", "贞", N.Praise, A.Steady, "清白守节曰贞", Zhou),
        new PosthumousSense("u767d", "白", N.Praise, A.Steady, "内外贞复曰白", Su),
        new PosthumousSense("u539a", "厚", N.Praise, A.Steady, "强毅敦朴曰厚", Su),
        new PosthumousSense("u7eaf", "纯", N.Praise, A.Steady, "中正精粹曰纯", Su),
        new PosthumousSense("u8c26", "谦", N.Praise, A.Steady, "卑而不可逾曰谦", Su),
        new PosthumousSense("u5f3a", "强", N.Praise, A.Steady, "和而不流曰强", Su),
        new PosthumousSense("ping_steady", "平", N.Neutral, A.Steady, "治而无眚曰平", Zhou),
        new PosthumousSense("u8d28", "质", N.Neutral, A.Steady, "名实不爽曰质", Zhou),
        new PosthumousSense("u548c", "和", N.Neutral, A.Steady, "柔远能迩曰和", Su),
        new PosthumousSense("chong_minor", "冲", N.Mourning, A.Minor, "幼少短折曰冲", Su, PosthumousEligibility.ChildAccession),
        new PosthumousSense("huai_early", "怀", N.Mourning, A.EarlyOrTragic, "慈仁短折曰怀", Zhou, PosthumousEligibility.EarlyLife),
        new PosthumousSense("u60bc", "悼", N.Mourning, A.EarlyOrTragic, "年中早夭曰悼", Zhou, PosthumousEligibility.Midlife),
        new PosthumousSense("u54c0", "哀", N.Mourning, A.CalamityFall, "恭仁短折曰哀", Zhou, PosthumousEligibility.EarlyLife),
        new PosthumousSense("you_enemy", "幽", N.Mourning, A.EarlyOrTragic, "韩伐郑，郑幽公被杀", "《史记·郑世家》", PosthumousEligibility.KilledByEnemy),
        new PosthumousSense("u9690", "隐", N.Neutral, A.Weak, "隐拂不成曰隐", Zhou),
        new PosthumousSense("u610d", "愍", N.Mourning, A.CalamityFall, "在国逢难曰愍", Su, PosthumousEligibility.Calamity),
        new PosthumousSense("u9877", "顷", N.Neutral, A.Steady, "甄心动惧曰顷", Zhou),
        new PosthumousSense("u50d6", "僖", N.Neutral, A.Steady, "小心畏忌曰僖", Zhou),
        new PosthumousSense("u613f", "愿", N.Neutral, A.Steady, "思厚不爽曰愿", Zhou),
        new PosthumousSense("u7ecd", "绍", N.Neutral, A.Steady, "疏远继位曰绍", Zhou, PosthumousEligibility.Unavailable),
        new PosthumousSense("u6e63", "湣", N.Mourning, A.CalamityFall, "在国遭忧曰湣", Zhou, PosthumousEligibility.NationalCalamity),
        new PosthumousSense("u58f0", "声", N.Neutral, A.Weak, "不生其国曰声", Zhou),
        new PosthumousSense("u795e", "神", N.Neutral, A.CivilNeutral, "民无能名曰神", Zhou),
        new PosthumousSense("u4ecb", "介", N.Neutral, A.CivilNeutral, "执一不迁曰介", Su),
        new PosthumousSense("u52e4", "勤", N.Neutral, A.CivilNeutral, "能修其官曰勤", Su),
        new PosthumousSense("u53cb", "友", N.Neutral, A.CivilNeutral, "睦于兄弟曰友", Su),
        new PosthumousSense("u9707", "震", N.Neutral, A.CivilNeutral, "治典不杀曰震", Su),
        new PosthumousSense("u7941", "祁", N.Neutral, A.CivilNeutral, "治定不陂曰祁", Su),
        new PosthumousSense("u5106", "儆", N.Neutral, A.CivilNeutral, "众方益平曰儆", Su),
        new PosthumousSense("u6444", "摄", N.Neutral, A.CivilNeutral, "追补前过曰摄", Su, PosthumousEligibility.Unavailable),
        new PosthumousSense("u5e7f", "广", N.Neutral, A.CivilNeutral, "美化及远曰广", Su),
        new PosthumousSense("u60e7", "惧", N.Neutral, A.CivilNeutral, "思愆深远曰惧", Su, PosthumousEligibility.Unavailable),
        new PosthumousSense("u606f", "息", N.Rebuke, A.LowNoEvidence, "谋虑不成曰息", Su),
        new PosthumousSense("u8212", "舒", N.Neutral, A.CivilNeutral, "举事而迟曰舒", Su),
        new PosthumousSense("u6dd1", "淑", N.Neutral, A.CivilNeutral, "言行不回曰淑", Su),
        new PosthumousSense("u521a", "刚", N.Neutral, A.Steady, "追补前过曰刚", Zhou, PosthumousEligibility.Unavailable),
        new PosthumousSense("dao_minor", "悼", N.Mourning, A.Minor, "未中身夭曰悼", Su, PosthumousEligibility.Minor),
        new PosthumousSense("shang_minor", "殇", N.Mourning, A.Minor, "短折不成曰殇", Zhou, PosthumousEligibility.Minor),
        new PosthumousSense("u5389", "厉", N.Rebuke, A.Dark, "杀戮无辜曰厉", Zhou),
        new PosthumousSense("u5e7d", "幽", N.Rebuke, A.Dark, "壅遏不通曰幽", Zhou),
        new PosthumousSense("u7080", "炀", N.Rebuke, A.Dark, "去礼远众曰炀", Zhou),
        new PosthumousSense("u8352", "荒", N.Rebuke, A.Disorder, "外内从乱曰荒", Zhou),
        new PosthumousSense("u7f2a", "缪", N.Rebuke, A.Dark, "名与实爽曰缪", Zhou),
        new PosthumousSense("u523a", "刺", N.Rebuke, A.Dark, "不思忘爱曰刺", Zhou),
        new PosthumousSense("u8e81", "躁", N.Rebuke, A.Dark, "好变动民曰躁", Zhou),
        new PosthumousSense("u623e", "戾", N.Rebuke, A.Dark, "不悔前过曰戾", Zhou),
        new PosthumousSense("u4e11", "丑", N.Rebuke, A.Dark, "怙威肆行曰丑", Zhou),
        new PosthumousSense("u5938", "夸", N.Rebuke, A.Dark, "华言无实曰夸", Zhou),
        new PosthumousSense("u6613", "易", N.Rebuke, A.Dark, "好更改旧曰易", Zhou),
        new PosthumousSense("u6297", "抗", N.Rebuke, A.Dark, "逆天虐民曰抗", Zhou),
        new PosthumousSense("u7ce0", "糠", N.Rebuke, A.Disorder, "凶年无谷曰糠", Zhou),
        new PosthumousSense("u4e01", "丁", N.Rebuke, A.Dark, "述义不克曰丁", Zhou),
        new PosthumousSense("u643a", "携", N.Rebuke, A.Dark, "怠政外交曰携", Su),
        new PosthumousSense("ling_disorder", "灵", N.Rebuke, A.Disorder, "乱而不损曰灵", Zhou),
        new PosthumousSense("u60d1", "惑", N.Rebuke, A.Dark, "满志多穷曰惑", Zhou),
        new PosthumousSense("u8361", "荡", N.Rebuke, A.Dark, "好内远礼曰荡", Su),
        new PosthumousSense("u50ed", "僭", N.Rebuke, A.Dark, "自下陵上曰僭", Su),
        new PosthumousSense("u58a8", "墨", N.Rebuke, A.Dark, "贪以败官曰墨", Su),
        new PosthumousSense("u82db", "苛", N.Rebuke, A.Dark, "烦酷伤民曰苛", Su),
        new PosthumousSense("u4e13", "专", N.Rebuke, A.Dark, "违命自用曰专", Su),
        new PosthumousSense("u8f7b", "轻", N.Rebuke, A.LowNoEvidence, "薄德弱志曰轻", Su),
        new PosthumousSense("u890a", "褊", N.Rebuke, A.Dark, "心隘不容曰褊", Su),
        new PosthumousSense("u4ea2", "亢", N.Rebuke, A.LowNoEvidence, "高而无民曰亢", Su),
        new PosthumousSense("u5e72", "干", N.Rebuke, A.LowNoEvidence, "犯国之纪曰干", Su),
        new PosthumousSense("u865a", "虚", N.Rebuke, A.LowNoEvidence, "凉德薄礼曰虚", Su),
        new PosthumousSense("u91ce", "野", N.Rebuke, A.LowNoEvidence, "敬不中礼曰野", Su),
        new PosthumousSense("u95fb", "闻", N.Rebuke, A.LowNoEvidence, "色取仁而行违曰闻", Su),
        new PosthumousSense("ping_pacify", "平", N.Praise, A.Martial, "克定祸乱为平", Zhao),
        new PosthumousSense("huai_virtue", "怀", N.Praise, A.Civil, "执义扬善曰怀", Zhou),
        new PosthumousSense("zhuang_unfulfilled", "壮", N.Praise, A.Martial, "武而不遂曰壮", Su),
        new PosthumousSense("si_repent", "思", N.Neutral, A.Steady, "追悔前过曰思", Zhou),
        new PosthumousSense("gong_reform", "恭", N.Neutral, A.Steady, "既过能改曰恭", Su),
        new PosthumousSense("ling_rite", "灵", N.Rebuke, A.Dark, "好祭鬼怪曰灵", Zhou),
        new PosthumousSense("xuan_unfulfilled", "宣", N.Praise, A.Civil, "施而不成为宣", Zhou),
        new PosthumousSense("min_battle", "愍", N.Mourning, A.EarlyOrTragic, "在国逢难曰愍", Su, PosthumousEligibility.Calamity),
        new PosthumousSense("dao_short", "悼", N.Mourning, A.ShortReign, "未中身夭曰悼", Su, PosthumousEligibility.ShortLife),
        new PosthumousSense("min_short", "愍", N.Mourning, A.ShortReign, "在国逢难曰愍", Su, PosthumousEligibility.Calamity),
        new PosthumousSense("min_worry_early", "湣", N.Mourning, A.EarlyOrTragic, "在国遭忧曰湣", Zhou, PosthumousEligibility.NationalCalamity),
        new PosthumousSense("min_worry_short", "湣", N.Mourning, A.ShortReign, "在国遭忧曰湣", Zhou, PosthumousEligibility.NationalCalamity),
        new PosthumousSense("jing_watch", "敬", N.Praise, A.Civil, "夙夜警戒曰敬", Zhou),
        new PosthumousSense("jing_law", "敬", N.Praise, A.Civil, "善合法典曰敬", Zhou),
        new PosthumousSense("shang_unmarried", "殇", N.Mourning, A.Minor, "未家短折曰殇", Zhou, PosthumousEligibility.Unavailable),
        new PosthumousSense("si_people", "思", N.Praise, A.Civil, "大省兆民曰思", Zhou),
        new PosthumousSense("ping_order", "平", N.Neutral, A.Steady, "执事有制曰平", Zhou),
        new PosthumousSense("hu_elder", "胡", N.Praise, A.Steady, "弥年寿考曰胡", Zhou, PosthumousEligibility.Longevity),
    });

    // 出处记实际用号，释义是本模型合取的两条义例。
    public static readonly IReadOnlyList<PosthumousPairEntry> Pairs = Array.AsReadOnly(new PosthumousPairEntry[]
    {
        new PosthumousPairEntry("武灵", A.Martial, "克定祸乱曰武；乱而不损曰灵", "《史记·赵世家》赵武灵王", 1, true, false),
        new PosthumousPairEntry("昭襄", A.Martial, "昭德有劳曰昭；辟地有德曰襄", "《史记·秦本纪》秦昭襄王", 2, false, false),
        new PosthumousPairEntry("庄襄", A.Martial, "兵甲亟作曰庄；辟地有德曰襄", "《史记·秦本纪》秦庄襄王", 1, false, false),
        new PosthumousPairEntry("威烈", A.Martial, "猛以刚果曰威；有功安民曰烈", "《史记·周本纪》周威烈王", 1, false, false),
        new PosthumousPairEntry("孝武", A.Martial, "慈惠爱亲曰孝；克定祸乱曰武", "《汉书》汉武帝", 2, false, true),
        new PosthumousPairEntry("武成", A.Martial, "克定祸乱曰武；安民立政曰成", "《史记·燕召公世家》燕武成王", 1, false, false),
        new PosthumousPairEntry("昭烈", A.Martial, "昭德有劳曰昭；有功安民曰烈", "《三国志·先主传》汉昭烈帝刘备", 1, false, false),
        new PosthumousPairEntry("光武", A.Martial, "能绍前业曰光；克定祸乱曰武", "《后汉书》汉光武帝", 2, false, false),
        new PosthumousPairEntry("惠文", A.Civil, "柔质慈民曰惠；经纬天地曰文", "《史记·赵世家》赵惠文王", 1, false, false),
        new PosthumousPairEntry("孝文", A.Civil, "慈惠爱亲曰孝；经纬天地曰文", "《汉书》汉文帝", 1, false, true),
        new PosthumousPairEntry("孝宣", A.Civil, "慈惠爱亲曰孝；圣善周闻曰宣", "《汉书》汉宣帝", 1, false, true),
        new PosthumousPairEntry("孝昭", A.Civil, "慈惠爱亲曰孝；昭德有劳曰昭", "《汉书》汉昭帝", 1, false, true),
        new PosthumousPairEntry("孝成", A.Civil, "慈惠爱亲曰孝；安民立政曰成", "《汉书》汉成帝", 1, false, true),
        new PosthumousPairEntry("孝元", A.Civil, "慈惠爱亲曰孝；能思辩众曰元", "《汉书》汉元帝", 1, false, true),
        new PosthumousPairEntry("桓惠", A.Civil, "辟土服远曰桓；柔质慈民曰惠", "《史记·韩世家》韩桓惠王", 1, false, false),
        new PosthumousPairEntry("安釐", A.Civil, "好和不争曰安；质渊受谏曰釐", "《史记·魏世家》魏安釐王", 1, false, false),
        new PosthumousPairEntry("景湣", A.Civil, "布义行刚曰景；在国遭忧曰湣", "《史记·魏世家》魏景湣王", 1, true, false, PosthumousEligibility.NationalCalamity),
        new PosthumousPairEntry("孝景", A.Steady, "慈惠爱亲曰孝；布义行刚曰景", "《汉书》汉景帝", 1, false, true),
        new PosthumousPairEntry("贞定", A.Steady, "清白守节曰贞；纯行不爽曰定", "《史记·周本纪》周贞定王", 1, false, false),
        new PosthumousPairEntry("慎靓", A.Steady, "敏以敬曰慎；宽乐令终曰靖", "《史记·周本纪》周慎靓王", 1, false, false, PosthumousEligibility.PeacefulEnd),
        new PosthumousPairEntry("考烈", A.Steady, "大虑行节曰考；有功安民曰烈", "《史记·楚世家》楚考烈王", 1, false, false),
        new PosthumousPairEntry("顷襄", A.Civil, "甄心动惧曰顷；辟地有德曰襄", "《史记·楚世家》楚顷襄王", 1, true, false),
        new PosthumousPairEntry("悼襄", A.Civil, "年中早夭曰悼；辟地有德曰襄", "《史记·赵世家》赵悼襄王", 1, true, false, PosthumousEligibility.ShortLife),
        new PosthumousPairEntry("孝平", A.Civil, "慈惠爱亲曰孝；治而无眚曰平", "《汉书》汉平帝", 1, false, true),
        new PosthumousPairEntry("孝哀", A.Civil, "慈惠爱亲曰孝；恭仁短折曰哀", "《汉书》汉哀帝", 1, false, true, PosthumousEligibility.EarlyLife),
        new PosthumousPairEntry("宣武", A.Martial, "圣善周闻曰宣；克定祸乱曰武", "《魏书》北魏宣武帝", 1, false, false),
        new PosthumousPairEntry("武烈", A.Martial, "克定祸乱曰武；有功安民曰烈", "《三国志·孙破虏讨逆传》吴武烈帝", 1, false, false),
        new PosthumousPairEntry("孝桓", A.Martial, "慈惠爱亲曰孝；辟土服远曰桓", "《后汉书》汉桓帝", 1, false, true),
        new PosthumousPairEntry("孝庄", A.Martial, "慈惠爱亲曰孝；兵甲亟作曰庄", "《魏书》北魏孝庄帝", 1, false, true),
        new PosthumousPairEntry("孝惠", A.Civil, "慈惠爱亲曰孝；柔质慈民曰惠", "《汉书》汉惠帝", 1, false, true),
        new PosthumousPairEntry("孝明", A.Civil, "慈惠爱亲曰孝；照临四方曰明", "《后汉书》汉明帝", 1, false, true),
        new PosthumousPairEntry("孝章", A.Civil, "慈惠爱亲曰孝；法度明大曰章", "《后汉书》汉章帝", 1, false, true),
        new PosthumousPairEntry("简文", A.Civil, "平易不訾曰简；经纬天地曰文", "《晋书·简文帝纪》晋简文帝", 1, false, false),
        new PosthumousPairEntry("孝安", A.Steady, "慈惠爱亲曰孝；好和不争曰安", "《后汉书》汉安帝", 1, false, true),
        new PosthumousPairEntry("孝顺", A.Steady, "慈惠爱亲曰孝；慈和遍服曰顺", "《后汉书》汉顺帝", 1, false, true),
        new PosthumousPairEntry("孝献", A.Civil, "慈惠爱亲曰孝；聪明睿智曰献", "《后汉书》汉献帝", 1, false, true),
        new PosthumousPairEntry("孝和", A.Steady, "慈惠爱亲曰孝；柔远能迩曰和", "《后汉书》汉和帝", 1, false, true),
        new PosthumousPairEntry("孝质", A.Steady, "慈惠爱亲曰孝；名实不爽曰质", "《后汉书》汉质帝", 1, false, true),
    });
}
