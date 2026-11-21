namespace Chinese_Name.constants;

/// <summary>
/// 特质的 id、组 id 与图标路径的唯一事实源（分则 T1.3：数据键/id 只在这里）。
/// 本文件不引用任何游戏类型，Tools/ledger-sim 会链接它（TraitMask.FromId 用其中的常量），
/// 所以只能写字符串常量与纯字符串判定。
/// </summary>
public static class TraitIds
{
    // ── 分组（人物特质三组、氏族特质两组）─────────────────────────
    public const string GROUP_IDENTITY = "cn_identity";
    public const string GROUP_NATURE = "cn_nature";
    public const string GROUP_VIRTUE = "cn_virtue";
    public const string GROUP_PEDIGREE = "cn_pedigree";
    public const string GROUP_BOUNTY = "cn_bounty";

    // ── 身份（分则 T2，随职位授予/摘除）──────────────────────────
    public const string SOVEREIGN = "cn_sovereign";
    public const string HEIR = "cn_heir";
    public const string CLAN_HEAD = "cn_clan_head";
    public const string GOVERNOR = "cn_governor";

    // ── 婚姻身份（分则 T1.8 / T5.8 / T5.9，2026-11-20）：随配偶的身份授予 ──
    // 命妇两档按夫家门第分：望之妻为 cn_consort，卿/天潢之妻为 cn_consort_high；
    // 国君之妻为国夫人 cn_consort_queen。三者互斥，国夫人优先。
    public const string CONSORT = "cn_consort";
    public const string CONSORT_HIGH = "cn_consort_high";
    public const string CONSORT_QUEEN = "cn_consort_queen";

    // ── 帝制身份（宪法 5.8，2026-11-21）──────────────────────────
    // 皇帝替换国君、皇后替换国夫人、太子替换储君、僭主与皇帝可并存、失鼎随疆域进退。
    public const string EMPEROR = "cn_emperor";
    public const string EMPRESS = "cn_empress";
    public const string CROWN_PRINCE = "cn_crown_prince";
    public const string USURPER = "cn_usurper";
    public const string LOST_MANDATE = "cn_lost_mandate";

    // ── 天生禀性（分则 T3，出生掷骰，终身体）─────────────────────
    public const string SUN_FACE = "cn_sun_face";
    public const string PRODIGY = "cn_prodigy";
    public const string SAINT = "cn_saint";
    public const string PHOENIX = "cn_phoenix";
    public const string FIERCE = "cn_fierce";
    public const string SUSPICIOUS = "cn_suspicious";
    public const string MANDATE = "cn_mandate";     // 天子气
    public const string HEGEMON = "cn_hegemon";     // 霸王

    // ── 后天德行（分则 T4，成年走原版突变池）─────────────────────
    public const string FILIAL = "cn_filial";
    public const string THRIFTY = "cn_thrifty";
    public const string REBEL = "cn_rebel";
    public const string STRATEGIST = "cn_strategist";

    // ── 氏族门第与生育（分则 T5/T6，ClanTrait）───────────────────
    public const string TIER_HUMBLE = "cn_tier_humble";
    public const string TIER_NOTED = "cn_tier_noted";
    public const string TIER_MINISTER = "cn_tier_minister";
    public const string TIER_ROYAL = "cn_tier_royal";
    public const string TIER_IMPERIAL = "cn_tier_imperial";
    public const string FRUITFUL = "cn_fruitful";

    // ── 图标（GameResources/ui/Icons/actor_traits/，不带扩展名）──
    private const string IconDir = "ui/Icons/actor_traits/";
    public const string ICON_SOVEREIGN = IconDir + "iconSovereign";
    public const string ICON_HEIR = IconDir + "iconHeir";
    public const string ICON_CLAN_HEAD = IconDir + "iconClanHead";
    public const string ICON_GOVERNOR = IconDir + "iconGovernor";
    public const string ICON_PRODIGY = IconDir + "iconProdigy";
    public const string ICON_SAINT = IconDir + "iconSaint";
    public const string ICON_PHOENIX = IconDir + "iconPhoenix";
    public const string ICON_SUN_FACE = IconDir + "iconSunFace";
    public const string ICON_FIERCE = IconDir + "iconFierce";
    public const string ICON_SUSPICIOUS = IconDir + "iconSuspicious";
    public const string ICON_FILIAL = IconDir + "iconFilial";
    public const string ICON_THRIFTY = IconDir + "iconThrifty";
    public const string ICON_REBEL = IconDir + "iconRebel";
    public const string ICON_STRATEGIST = IconDir + "iconStrategist";
    public const string ICON_TIER_HUMBLE = IconDir + "iconTierHumble";
    public const string ICON_TIER_NOTED = IconDir + "iconTierNoted";
    public const string ICON_TIER_MINISTER = IconDir + "iconTierMinister";
    public const string ICON_TIER_ROYAL = IconDir + "iconTierRoyal";
    public const string ICON_FRUITFUL = IconDir + "iconFruitful";
    // 命妇两档同属一阶，共用一支花钗图标；国夫人用凤首步摇（docs/art/trait-icons-prompts.md §20/§21）。
    public const string ICON_CONSORT = IconDir + "iconConsort";
    public const string ICON_CONSORT_QUEEN = IconDir + "iconConsortQueen";
    // 帝制五身份 + 帝室 + 两禀性（称帝批，docs/art/trait-icons-prompts.md §22–§29）。
    public const string ICON_EMPEROR = IconDir + "iconEmperor";            // §22 玉玺（狮钮）
    public const string ICON_TIER_IMPERIAL = IconDir + "iconTierImperial"; // §23 三重檐阙楼
    public const string ICON_EMPRESS = IconDir + "iconEmpress";            // §24 凤冠
    public const string ICON_CROWN_PRINCE = IconDir + "iconCrownPrince";   // §25 龙纹玉圭
    public const string ICON_MANDATE = IconDir + "iconMandate";            // §26 云纹盘龙
    public const string ICON_HEGEMON = IconDir + "iconHegemon";            // §27 执戟武士
    public const string ICON_USURPER = IconDir + "iconUsurper";            // §28 黑手举玺
    public const string ICON_LOST_MANDATE = IconDir + "iconLostMandate";   // §29 倾覆之鼎

    /// <summary>婚姻身份：由配偶的职位/门第决定，成婚即授、失位或丧偶即摘（分则 T1.8、T5.8、T5.9）。</summary>
    public static bool IsConsort(string pId)
    {
        return pId == CONSORT || pId == CONSORT_HIGH || pId == CONSORT_QUEEN;
    }

    /// <summary>帝制身份：皇帝、皇后、太子、僭主、失鼎（宪法 5.8、分则 T2.9–T2.13）。</summary>
    public static bool IsImperial(string pId)
    {
        return pId == EMPEROR || pId == EMPRESS || pId == CROWN_PRINCE ||
               pId == USURPER || pId == LOST_MANDATE;
    }

    /// <summary>身份特质：由职位决定授予与摘除；玩家也可手动增删（分则 T1.9、T2.1，对账次年自愈）。</summary>
    public static bool IsIdentity(string pId)
    {
        return pId == SOVEREIGN || pId == HEIR || pId == CLAN_HEAD || pId == GOVERNOR ||
               pId == EMPEROR || pId == EMPRESS || pId == CROWN_PRINCE ||
               pId == USURPER || pId == LOST_MANDATE;
    }

    /// <summary>天生禀性：出生定终身，进 TraitMask（分则 T7.2）。</summary>
    public static bool IsNature(string pId)
    {
        return pId == SUN_FACE || pId == PRODIGY || pId == SAINT ||
               pId == PHOENIX || pId == FIERCE || pId == SUSPICIOUS ||
               pId == MANDATE || pId == HEGEMON;
    }

    /// <summary>后天德行：成年得，进 TraitMask（分则 T7.2）。</summary>
    public static bool IsVirtue(string pId)
    {
        return pId == FILIAL || pId == THRIFTY || pId == REBEL || pId == STRATEGIST;
    }

    /// <summary>门第四档（氏族特质）。</summary>
    public static bool IsPedigreeTier(string pId)
    {
        return pId == TIER_HUMBLE || pId == TIER_NOTED ||
               pId == TIER_MINISTER || pId == TIER_ROYAL || pId == TIER_IMPERIAL;
    }
}
