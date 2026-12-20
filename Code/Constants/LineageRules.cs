namespace Chinese_Name.constants;

using System.Collections.Generic;
using Chinese_Name.utils;

/// <summary>
/// 宗法规则的取舍开关。改这里比改补丁逻辑安全。
/// 注意：本文件会被 Tools/sim 链接编译，只能写不依赖游戏类型的纯逻辑。
/// </summary>
public static class LineageRules
{
    // 宪法 2.11.18：京师直属军待遇，同类百分比从基值加算。
    public const float CAPITAL_GUARD_HEALTH = 0.15f;
    public const float CAPITAL_GUARD_DAMAGE = 0.12f;
    public const float CAPITAL_GUARD_STAMINA = 0.15f;
    public const float CAPITAL_GUARD_SPEED = 0.05f;
    public const float CAPITAL_GUARD_ATTACK_SPEED = 0.05f;
    public const float CAPITAL_GUARD_ARMOR = 2f;
    // 宪法 2.11.12：服役满 1、3、5 年晋档，参战另记。
    public static bool VETERAN_ENABLED = true;
    public static bool NORMAL_WAR_POLICY_ENABLED = true;
    public static bool WAR_LOYALTY_ENABLED = true;
    // 宪法 2.11.16。启动时决定是否启用实验行军。
    public static bool ARMY_ORDERS_ENABLED = false;
    public static bool ARMY_CAMPAIGN_ENABLED;
    public static bool ARMY_FORMATION_ENABLED => ARMY_CAMPAIGN_ENABLED;
    public const float ARMY_ORDER_TICK = .5f;
    public const int ARMY_ORDER_SEGMENT_LENGTH = 24;
    public const int ARMY_ORDER_RALLY_RADIUS = 8;
    public const int ARMY_ORDER_COHESION_RADIUS = 12;
    public const int FIRELINE_CAPTAIN_RADIUS = 12;
    public const int ARMY_ORDER_FIELD_RADIUS = 96;
    public const double ARMY_ORDER_COHESION_RATIO = .8d;
    public const double ARMY_ORDER_END_RATIO = .8d;
    public const double ARMY_ORDER_ASSEMBLY_RATIO = .9d;
    public const double ARMY_ORDER_ASSEMBLY_SECONDS = 60d;
    public const double ARMY_ORDER_REGROUP_SECONDS = 10d;
    public const double ARMY_ORDER_DISPERSAL_SECONDS = 2d;
    public const float ARMY_ORDER_CAPTAIN_SPEED = 1.03f;
    public const int ARMY_ORDER_CAPTAIN_LEAD = 4;
    public const int ARMY_ORDER_NARROW_WAIT_DISTANCE = 6;
    public const double ARMY_ORDER_NO_PROGRESS = 45d;
    public const int ARMY_ORDER_SEARCH_BUDGET = 2048;
    public const int ARMY_ORDER_SEARCH_LIMIT = 65536;
    public const int ARMY_ORDER_COMBAT_MIN = 2;
    public const double ARMY_ORDER_COMBAT_RATIO = .25d;
    public const int ARMY_ORDER_CONTACT_RADIUS = 4;

    // 宪法 2.11、5.10、5.11：最终能力的首版固定门槛。
    public static readonly int[] ABILITY_TIER_THRESHOLDS = { 10, 20, 30, 40, 60 };
    public const int MILITARY_COMMAND_HEGEMON_MIN_TIER = 4;
    public static readonly float[] MILITARY_COMMAND_DAMAGE = { 0f, .05f, .12f, .22f, .35f, .50f };
    public static readonly float[] MILITARY_COMMAND_HEALTH = { 0f, .08f, .16f, .28f, .42f, .60f };
    public static readonly float[] MILITARY_COMMAND_SPEED = { 0f, 0f, 0f, .05f, .10f, .15f };
    public static readonly int[] SOVEREIGN_ARMOR = { 0, 1, 2, 3, 4, 6 };
    public static readonly float[] SOVEREIGN_MOVEMENT = { 0f, .03f, .06f, .09f, .12f, .15f };
    public static readonly int[] REALM_CAPACITY_THRESHOLDS = { 20, 30, 40, 60 };
    public static readonly double[] REALM_CAPACITY_MULTIPLIERS = { 1d, 1.25d, 1.5d, 1.75d, 2d };
    public const int RULER_GOVERNANCE_MAX = 30;

    // 特质分则 T3.9。
    public const int HEGEMON_MELEE_TARGETS = 5;
    public const float HEGEMON_MELEE_RADIUS = 1.5f;

    // 宪法 5.10。
    public const int USURPATION_PLOT_WEIGHT = 1;
    public const int USURPATION_RESERVE_WEIGHT = 9;
    public const int TRAIT_RATE_USURPATION_PERSONALITY = 2;
    public const int USURPATION_WEAK_RULER_TOTAL = 32;
    public const int USURPATION_WEAK_CANDIDATE_TOTAL = 40;
    public const int USURPATION_WEAK_TOTAL_LEAD = 12;
    public const int USURPATION_STRONG_TOTAL = 64;
    public const int USURPATION_STRONG_TOTAL_LEAD = 20;
    public const int USURPATION_WAR_MIN = 30;
    public const int USURPATION_WAR_LEAD = 15;
    public const double USURPATION_AMBITIOUS = 3.0;
    public const double USURPATION_DOMINEERING = 2.0;
    public const double USURPATION_LOYAL = .10;
    public const double USURPATION_FILIAL = .05;
    public const double USURPATION_ORDERLY = .25;
    public const double USURPATION_DELIBERATE = .5;
    public const double USURPATION_RISK_TAKING = 2;
    public const double USURPATION_STRENGTH_ADMIRING = .5;
    public const int USURPATION_ADMIRED_RULER_TOTAL = 64;
    public const double USURPATION_UNFAVORABLE_BELOW = 20;
    public const int USURPATION_FIRST_REVIEW_YEARS = 1;
    public const int USURPATION_REVIEW_YEARS = 10;
    public const int USURPATION_COOLDOWN_YEARS = 10;
    public const double USURPATION_SUCCESS_BASE = 20;
    public const double USURPATION_WAR_LIMIT = 20;
    public const double USURPATION_REGENT_BONUS = 25;
    public const double USURPATION_TROOP_FACTOR = 20;
    public const double USURPATION_SUCCESS_MIN = 5;
    public const double USURPATION_SUCCESS_MAX = 80;
    public const double USURPATION_TOP_TRAIT_BONUS = 8;
    public const double USURPATION_OTHER_TRAIT_BONUS = 4;
    public const double REBELLION_HEGEMON_WEIGHT = 2;
    public const double REBELLION_EXCEPTIONAL_TRAIT_WEIGHT = 1.5;
    public const double USURPATION_KILL_ORDINARY = 10;
    public const double USURPATION_KILL_CRUEL = 40;
    public const double USURPATION_KILL_BENEVOLENT = 2;

    // 宪法 5.11：阶段服务只引用此处，不复制阈值。
    public const int DYNASTY_PHASE_HISTORY_YEARS = 5;
    public const int DYNASTY_PHASE_OBSERVATIONS = 6;
    public const int DYNASTY_PHASE_CURRENT_YEARS = 30;
    public const int DYNASTY_PHASE_PEACE_YEARS = 5;
    public const decimal DYNASTY_PHASE_EMPIRE_LAND = .50m;
    public const int DYNASTY_PHASE_EMPIRE_POP_NUMERATOR = 2;
    public const int DYNASTY_PHASE_EMPIRE_POP_DENOMINATOR = 3;
    public const int DYNASTY_PHASE_CONFIRMATION_YEARS = 3;
    public const int DYNASTY_PHASE_PACIFICATION_MIN_YEARS = 30;
    public const int DYNASTY_PHASE_LOYALTY_PACIFICATION = 30;
    public const int DYNASTY_PHASE_LOYALTY_IMPERIAL = 15;
    public const int DYNASTY_PHASE_LOYALTY_PROSPERITY = 20;
    public const int DYNASTY_PHASE_LOYALTY_CONSOLIDATION = 10;
    public const int DYNASTY_PHASE_LOYALTY_REDUCED = 5;
    public const int DYNASTY_PHASE_LOYALTY_DECLINE = -10;
    public const int DYNASTY_PHASE_LOYALTY_REVIVAL = 15;
    public const int DYNASTY_PHASE_LOYALTY_CRISIS = -20;
    public const int DYNASTY_PHASE_LOYALTY_INHERITED = 5;
    public const decimal DYNASTY_PHASE_CRISIS_LAND = .50m;
    public const decimal DYNASTY_PHASE_CRISIS_POPULATION = .40m;
    public const decimal DYNASTY_PHASE_DECLINE_LAND = .80m;
    public const decimal DYNASTY_PHASE_DECLINE_POPULATION = .70m;
    public const decimal DYNASTY_PHASE_DECLINE_LAND_CHANGE = -.15m;
    public const decimal DYNASTY_PHASE_DECLINE_POPULATION_CHANGE = -.20m;
    public const decimal DYNASTY_PHASE_REVIVAL_CHANGE = .15m;
    public const decimal DYNASTY_PHASE_PROSPERITY_CHANGE = .20m;
    public const decimal DYNASTY_PHASE_STABLE_CHANGE = .05m;

    // ── 氏族家风（分则 T8）：权重、定风/更易门槛与成员微调 ────
    public const int ETHOS_MIN_YEARS = 80;
    public const double ETHOS_THRESHOLD = 100.0;
    public const double ETHOS_LEAD_RATIO = 1.25;
    public const int ETHOS_SHIFT_MIN_YEARS = 100;
    public const double ETHOS_SHIFT_RATIO = 1.50;
    public const double ETHOS_GENERALSHIP_WEIGHT = 8.0;
    public const double ETHOS_SIEGE_WEIGHT = 25.0;
    public const double ETHOS_STRICT_KILL_WEIGHT = 0.5;
    public const double ETHOS_FALLEN_GENERAL_WEIGHT = 15.0;
    public const double ETHOS_BOOK_WEIGHT = 15.0;
    public const double ETHOS_BOOK_AUTHOR_WEIGHT = 10.0;
    public const double ETHOS_BOOK_GENERATION_WEIGHT = 20.0;
    public const int ETHOS_BOOK_READERS_PER_TIER = 5;
    public const int ETHOS_BOOK_PROPAGATION_PER_TIER = 5;
    public const int ETHOS_BOOK_PROPAGATION_MAX = 15;
    public const double ETHOS_LITERARY_REIGN_WEIGHT = 15.0;
    public const double ETHOS_WISE_REIGN_WEIGHT = 10.0;
    public const double ETHOS_LORDSHIP_WEIGHT = 10.0;
    public const double ETHOS_CIVIL_MERIT_WEIGHT = 1.5;
    public const double ETHOS_NEGATIVE_CIVIL_MERIT_WEIGHT = 2.0;
    public const double ETHOS_USURPED_REIGN_WEIGHT = 60.0;
    public const double ETHOS_FAILED_COUP_WEIGHT = 15.0;
    public const double ETHOS_REBELLION_FOUNDING_WEIGHT = 40.0;
    public const double ETHOS_REBEL_DYNASTY_WEIGHT = 40.0;
    public const double ETHOS_HEGEMON_REIGN_WEIGHT = 25.0;
    public const double ETHOS_PLOT_SUPPORT_WEIGHT = 10.0;
    public const float ETHOS_MARTIAL_WARFARE = 2f;
    public const float ETHOS_MARTIAL_DAMAGE = 0.05f;
    public const float ETHOS_SCHOLAR_INTELLIGENCE = 2f;
    public const float ETHOS_SCHOLAR_DIPLOMACY = 1f;
    public const float ETHOS_CIVIC_STEWARDSHIP = 2f;
    public const float ETHOS_CIVIC_CITIES = 2f;
    public const float ETHOS_CIVIC_DIPLOMACY = 1f;
    public const float ETHOS_WARLORD_WARFARE = 1f;
    public const float ETHOS_WARLORD_DIPLOMACY = -1f;

    /// <summary>宪法9.5.3：已有叛乱优先从本国有据宗室选首领的百分比。</summary>
    public const int RESTORATION_ROYAL_PERCENT = 50;
    public const int RESTORATION_BASE_TERM = 50;
    public const int RESTORATION_MAX_TERM = 500;
    public const int RESTORATION_SCALE_YEARS = 250;
    public const int RESTORATION_AGE_MAX = 100;
    public const int RESTORATION_EMPEROR_YEARS = 100;
    public const int RESTORATION_STABLE_YEARS = 5;
    public const int RESTORATION_SHORT_YEARS = 20;
    public const decimal RESTORATION_WEAK_SCALE = .05m;
    public const decimal RESTORATION_LAND_WEIGHT = .60m;

    /// <summary>
    /// 男女平权继承的种族。精灵按西幻设定，男女继承权等同，只看长幼。
    /// 想扩展直接往集合里加种族 id（如 "fairy"）。
    /// </summary>
    public static readonly HashSet<string> EQUAL_SUCCESSION_SPECIES = new HashSet<string>
    {
        "elf"
    };

    /// <summary>
    /// 继承权的性别方向。法度只由种族决定（宪法 2.4.1 / v1.28）：
    /// 精灵平权，其余一律父系。文化不再参与判定——母系法度已废止，
    /// 免得「各城皆女太守 → 父系国永久无君」（宪法 2.3.2、11.32）。
    /// </summary>
    public static HeirGenderMode ResolveGenderMode(string pSpeciesId)
    {
        if (!string.IsNullOrEmpty(pSpeciesId) && EQUAL_SUCCESSION_SPECIES.Contains(pSpeciesId))
        {
            return HeirGenderMode.Equal;
        }

        return HeirGenderMode.Male;
    }

    /// <summary>
    /// 出生时固化的法理上下文证据版本。旧档没有此键时按 0 处理，
    /// 运行时只能保守地回退到 Unknown，不能猜成直系。
    /// </summary>
    public const int LINE_EVIDENCE_VERSION = 1;

    /// <summary>
    /// 性能埋点总开关。默认关闭：关闭时每次 PerfProbe.Measure 只花一次 bool 判断，
    /// 不取时间戳、不分配。排查卡顿时改 true，日志走 Player.log 的 [CN_PERF] 行。
    ///
    /// 必须是 static readonly 而不是 const：const 会被编译期折叠，
    /// 埋在里面的分支就成了「无法访问的代码」（CS0162），而本项目要求 0 warning。
    /// </summary>
    public static readonly bool PERF_LOG = false;

    internal static bool PACK_GENEALOGY_SAVES;

    /// <summary>
    /// 编年文案接管开关。关闭时游戏播报仍说原版白话（"Kingdom X declared war on Y"），
    /// 我们的编年数据照常采集；打开后 HistoryHud 里同一条播报改由 ChronicleFeed 出文言。
    ///
    /// 默认开启，并暴露为模组设置「编年与史官 → 历史播报：文言」：
    /// NameModeSettings.Initialize 从 default_config.json 读 chronicle.takeover，
    /// SetChronicleTakeover 运行时切换。必须是 static（不是 const）：const 会被编译期折叠，
    /// 分支成为「无法访问的代码」并触发 CS0162，而本项目要求 0 warning。
    /// 开关只在 Code/Debug/ChronicleFeed.cs 里读；Code/Patches 不读 LineageRules（守门脚本会拦）。
    /// </summary>
    public static bool CHRONICLE_TAKEOVER = true;

    public static bool HEAVENLY_PEN_ENABLED = false;

    /// <summary>仅控制帝制地图显影与仪式表现，不影响判定、账本或只读报告。</summary>
    public static bool IMPERIAL_VISUALS_ENABLED = true;

    /// <summary>
    /// 字辈（昭穆）开关。打开后新生的族人按氏族字辈诗在姓后插一个字；关闭则完全回到
    /// 2.3.0 的命名结果。默认开启，暴露为模组设置「命名模式 → 字辈：昭穆」。
    ///
    /// 必须是 static 不能是 const：const 会被编译期折叠，分支成为「无法访问的代码」并触发
    /// CS0162，而本项目要求 0 warning。开关只在 Code/Naming/GenerationName.cs 里读；
    /// Code/Patches 不读 LineageRules（守门脚本会拦），补丁只调 GenerationName.Apply。
    /// </summary>
    public static bool GENERATION_CHAR = true;

    /// <summary>
    /// 成人优先用于同一继承档内部；有合格子女时子女档优先于成年旁支。
    /// 无可继承子女时，后续亲属档仍优先成人，避免无摄政系统直接立幼主。
    /// </summary>
    public static readonly bool ADULT_FIRST = true;

    /// <summary>
    /// 强藩争立的忠诚门槛：城的忠诚低于此值才算离心、才参与分地规划。
    /// 取值依据原版 LoyaltyLibrary 的 29 项实测量级（非拍脑袋）：
    ///   负值主力是 leader_diplomacy（−60）、distance（地图对角 −45，无封顶）、
    ///   connected_to_capital（−35）、population（封顶 −30）、culture/language/religion
    ///   （−25/−20/−30）、species（−50）、clan（−20）、loyalty_baby_king（−50）、cities（超数×25）；
    ///   正值主力是首都 +1000、新征服 +300 递减、king_diplomacy（+60）、king_rule（+40 封顶）、
    ///   同文三项 +15。
    /// 一次改朝会让全城净跌 60–80（king_rule 归零 −40、王室换姓 clan −20、新君外交差额），
    /// 所以 0 与 -10 都等于「改朝即全境可叛」。−50 对应「跌穿一半、确实重伤」的城，
    /// 强藩大城（人口超首都 + 远 + 异氏，约 −100）仍会起兵。
    /// 只影响「哪些城够格当种子/归附」，不改规划算法与宪法 11.18 的分档。
    /// </summary>
    public static int REBELLION_LOYALTY_FLOOR = -50;

    /// <summary>
    /// 是否废除兽人的「破碎王冠」（继位时按氏族分封裂国）。
    /// 宗法追求的是王朝延续，继位即裂国与之直接冲突，默认废除。
    /// </summary>
    public static readonly bool DISABLE_SHATTERED_CROWN = true;

    /// <summary>
    /// 绝嗣立后。皇家氏族无人可继时，先找女系后代及其子女，再退到本国城主，
    /// 不让「没有继承人」直接变成「国家裂开」。
    /// 关闭则完全交回原版：多城王国会在国王死后诸城自立。
    /// </summary>
    public static readonly bool EXTINCTION_FALLBACK = true;

    /// <summary>
    /// 是否把「入族即同姓」应用到所有入族路径（含读档、神族事件）。
    /// 关闭后只有出生与收族会校正姓氏。
    /// </summary>
    public static readonly bool NORMALIZE_SURNAME_ON_CLAN_JOIN = true;

    // ── 氏族规模 ────────────────────────────────────────────────
    // 原版三档是 5 / 12 / 1000，中间断层太大，且默认无上限。
    // 这里是**软水位**：48 / 96 / 192，无规模特质兜底 96。
    // 软水位不再是入族门槛（宪法 8.1.5 / 8.4.4）：越过软水位只把族标记为待分家，
    // 到硬保险丝（软水位 × 1.5 = 72 / 144 / 288）才拒收非直系新生儿。

    public static readonly int CLAN_SIZE_SMALL = 48;    // 原 best_five
    public static readonly int CLAN_SIZE_MEDIUM = 96;   // 原 divine_dozen
    public static readonly int CLAN_SIZE_LARGE = 192;   // 原 we_are_legion
    public static readonly int CLAN_SIZE_DEFAULT = 96;  // 无规模特质时的软水位

    /// <summary>
    /// 宗族巡检节拍（游戏年）。越软水位的族每 10 年处理一次分家，
    /// 按整房审定，一次巡检可分多个成熟房。
    /// </summary>
    public static readonly int CLAN_SWEEP_INTERVAL_YEARS = 10;

    /// <summary>全量复算节拍（游戏年）：每 60 年、以及每次读档后首次年度，重扫全部活族（宪法 8.5.2）。</summary>
    public static readonly int CLAN_FULL_RECALC_INTERVAL_YEARS = 60;

    // ── 出生性别 ────────────────────────────────────────────────
    // 原版 BabyMaker.makeBaby 是「显式指定 → 50% 按城市/物种男女存量拉平 → 50% 纯随机」，
    // 稳态约 50/50 略偏女（宪法 2.8.1 修订前）。这里只留比例，不再拉平。

    /// <summary>出生时每 100 名女婴对应的男婴数（宪法 2.8.1）。只被 BirthSexCore 读，补丁层经它间接使用。</summary>
    public static readonly int BIRTH_MALE_PER_HUNDRED = 105;

    // ── 开国与宗主 ──────────────────────────────────────────────

    /// <summary>
    /// 开国之君须为男性。原版五条建国路径都没有性别门槛（裂国、破碎王冠、叛乱、神启、开局第一文明），
    /// 女性开国等于女子为太祖，其后代也从母族，王朝第一代就错。
    /// 关闭即禁止一切开国（门禁只认 Dynastic；Provision 不算），世界将不再产生新文明，
    /// 仅供紧急回退/测试，不是「回到原版」。
    /// </summary>
    public static readonly bool MALE_ONLY_FOUNDING = true;

    /// <summary>
    /// 新国建立时立即给开国之君立族。原版要等 AI 下一帧才补族，
    /// 中间那一帧 royal_clan_id 是 -1，皇家氏族空缺，传承关系判不出来。
    /// </summary>
    public static readonly bool FOUND_CLAN_ON_NEW_KINGDOM = true;

    /// <summary>
    /// 大宗即君统：皇家氏族的宗子就是国君，不从族内另选。
    /// 原版两者完全独立（族内最年长者当宗子），会出现「国王不是宗主」。
    /// </summary>
    public static readonly bool ROYAL_CHIEF_IS_KING = true;

    // ── 五服别族 ────────────────────────────────────────────────
    // 距始祖满五世的旁支分出，另立小宗。满员别支是被动分家，这是礼制分家。

    /// <summary>距始祖满几世分出小宗。1 = 始祖本身，5 = 五世。</summary>
    public static readonly int BRANCH_SPLIT_GENERATION = 5;
    public const int HOUSE_MIN_MEMBERS = 10;
    public const int HOUSE_MIN_FAMILIES = 2;
    public const int ADOPTION_AGE = 50;
    public const int ADOPTION_EXTENDED_AGE = 55;

    /// <summary>五服别族总开关。</summary>
    public static readonly bool ENABLE_BRANCH_SPLIT = true;

    // ── 继承内核接管（P3）───────────────────────────────────────
    /// <summary>
    /// 王位继承总开关。开启：无王流程由 KingdomBehCheckKing.execute 的 prefix 整体接管，
    /// 按宪法 11.9–11.11、11.18、11.21 由纯规则内核（SuccessionKernel）决定，SuccessionEffects 统一写世界；
    /// 两个 SuccessionTool 退化为只读适配器，setKing 加闸门，trySetRoyalClan 受控，
    /// 女性 veto 不再承担最终决策。关闭：完整回退旧路径（pick_king + veto + 城主兜底），
    /// 不允许停在「veto 继续空转」的半状态。
    /// 必须是 static readonly 而不是 const：const 会被编译期折叠成无法访问的分支（CS0162）。
    /// 补丁层不许直接读本文件（守门脚本会拦），一律经 PatriarchalSystem.KernelTakeover。
    /// 关闭时的旧路径（PatriarchalSystem.TrySelectKing / TrySelectFromLeaders / ExtinctionFinder /
    /// KingdomSuccessionPatch 旧 wiring）只作对照实现，发布配置下不可达，也不再随宪法演进（11.18 起新旧口径不同）。
    /// </summary>
    public static readonly bool SUCCESSION_KERNEL_TAKEOVER = true;

    /// <summary>
    /// 宗祧内核总开关（P4）。开启：`Clan.getNextChief` 走 `SuccessionKernel.SelectChief`，
    /// 合法宗子只按纵向档位与族法性别出人；没有合法宗子时记 NoChief、由内核按 6.4.1
    /// 选尊长摄理，不把摄理者写成合法宗子。关闭：回退旧 `PatriarchalConstitution` 宗祧路径。
    /// </summary>
    public static readonly bool CHIEF_KERNEL_TAKEOVER = true;

    // ── 承嗣候补保护与小宗入继（宪法 8.5.14 / 6.6，v1.41）────────

    /// <summary>
    /// 承嗣候补保护开关（宪法 8.5.14）。开启：现任宗子同房（大宗承重房）与宗祧下一辈旁亲
    /// 也不分出小宗；到硬保险丝时整体失效。关闭即回到 v1.40「只护宗子直系」。
    /// </summary>
    public static readonly bool ENABLE_HEIR_PRESUMPTION_PROTECTION = true;

    /// <summary>
    /// 小宗入继开关（宪法 6.6 / 9.1.7）。开启：宗祧或君统无合法候选人时，先按 6.6.3
    /// 从同宗小宗入继一人，再谈摄理/临时执政。关闭即回到 v1.40（直接摄理）。
    /// </summary>
    public static readonly bool ENABLE_CLAN_ADOPTION = true;

    // ── 婚姻禁限（宪法 8.7）─────────────────────────────────────

    /// <summary>
    /// 血亲禁婚总开关（宪法 8.7.7）。关闭即完全回到原版 canFallInLoveWith 门，
    /// 只剩原版 isRelatedTo（同 family 对象或直接父母子女）。
    /// 补丁层不直接读本文件，一律经 PatriarchalSystem.KinshipMarriageBan。
    /// </summary>
    public static readonly bool ENABLE_KINSHIP_MARRIAGE_BAN = true;

    /// <summary>
    /// 旁系禁婚代数（宪法 8.7.2）：两人到共同祖先的步数取大者，≤ 本值即禁；本人为 0。
    /// 2 = 同胞、叔侄、堂表（现行婚姻法「三代以内旁系」）；直系不看代数，不受本值约束。
    /// </summary>
    public static readonly int MARRIAGE_BAN_MAX_DISTANCE = 2;

    /// <summary>
    /// 王位空悬年限（宪法 5.5，v1.24）：空悬满这么多个游戏年，不再无限等事件，
    /// 强制按 11.18 规划一次群雄逐鹿。0 或负数表示不设上限（回到 v1.23 的无限等待）。
    /// </summary>
    public static readonly int KING_VACANCY_MAX_YEARS = 10;

    // ── 文化接管（宪法 2.6 / v1.25）─────────────────────────────

    /// <summary>
    /// 文化接管总开关（宪法 2.6.7）。开启：所有文化剥离 `matriarchy`、精灵王国换用「平权」文化、
    /// 原版 `BehChangeKingdomCulture` 被拦下。关闭：三条行为全部停用，回到原版。
    /// 补丁层不直接读本文件，一律经 PatriarchalSystem.CultureTakeover。
    /// </summary>
    public static readonly bool ENABLE_CULTURE_TAKEOVER = true;

    /// <summary>平权文化的名字（宪法 2.6.2）：全世界唯一，按名字 + 原始种族识别，不用持久键。</summary>
    public const string EQUAL_CULTURE_NAME = "平权";

    /// <summary>
    /// 兵役性别开关（宪法 2.9.6）。开启：父系种族的文化必带 `conscription_male_only`、
    /// 平权种族两条都不带；关闭：兵役特质回到原版随机分配（征募门仍在原版 City 里）。
    /// 补丁层不直接读本文件，一律经 PatriarchalSystem.ConscriptionLaw。
    /// </summary>
    public static readonly bool ENABLE_CONSCRIPTION_LAW = true;

    // ── 太守任命（宪法 2.7 / v1.28）─────────────────────────────

    /// <summary>
    /// 城主任命接管开关（宪法 2.7.7）。开启：CityBehCheckLeader.execute 由宗法内核先算，
    /// 资格硬门 + 确定性次序任命太守；关闭：整段放行，回到原版任选。
    /// 补丁层不直接读本文件，一律经 PatriarchalSystem.MagistrateTakeover。
    /// </summary>
    public static readonly bool ENABLE_MAGISTRATE_TAKEOVER = true;

    // ── 个人特质（分则 docs/PATRIARCHAL_TRAITS.md）────────────────
    // 概率与数值全部在这里，Code/Traits/* 读取；Code/Patches 不许直接读（守门脚本会拦）。

    // 都尉实职固定倍率（分则 T2.14）；择将旁路排除身份与本军军令，不摘授真实属性。
    public static readonly float MILITARY_OFFICER_DAMAGE = 0.10f;
    public static readonly float MILITARY_OFFICER_HEALTH = 0.20f;

    /// <summary>
    /// 天生禀性的遗传权重（原版 fertile 是 7、attractive 是 3）。
    /// 取 12 略高于原版：家族底色看得见，但不至于把原版特质挤出抽签池
    /// （BabyHelper.addTraitsFromParentToList 按 rate_birth + rate_inherit 加权）。
    /// </summary>
    public const int TRAIT_INHERIT_RATE = 12;
    public const int TRAIT_BONUS_INHERIT_RATE = TRAIT_INHERIT_RATE / 3;

    /// <summary>
    /// personality_* 键一档的量。原版这些键 normalize 到 0–1（BaseStatsLibrary），
    /// 原版自身写 -0.5f 就是一档（ActorTraitLibrary 的沉猜类）。
    /// </summary>
    public static readonly float TRAIT_PERSONALITY_STEP = 0.5f;
    public static readonly float ETHOS_WARLORD_AGGRESSION = TRAIT_PERSONALITY_STEP;

    // 出生掷骰（千分比）。按稀有度从高到低掷，先得者胜自然成立。
    public const float TRAIT_CHANCE_SUN_FACE = 0.5f / 5;
    public const float TRAIT_CHANCE_PRODIGY = 1.5f / 3;
    public const float TRAIT_CHANCE_SAINT = 8f / 3;
    public const float TRAIT_CHANCE_PHOENIX = 2f / 3;
    public static readonly int TRAIT_CHANCE_FIERCE = 40;         // 刚戾
    public static readonly int TRAIT_CHANCE_SUSPICIOUS = 40;     // 沉猜

    // 成年德行的抽签权重（进 pot_traits_growup，原版每年成年按此权重抽）。
    public static readonly int TRAIT_RATE_FILIAL = 8;     // 孝悌
    public static readonly int TRAIT_RATE_THRIFTY = 8;    // 勤俭
    public static readonly int TRAIT_RATE_REBEL = 5;      // 悖逆
    public static readonly int TRAIT_RATE_STRATEGIST = 2; // 雄才大略
    public const float TRAIT_STRATEGIST_GROWUP_ACCEPTANCE = 1f / 3;

    // 瓜瓞绵绵（氏族特质，手动授予）。原版 fertile 是 birth_rate 4 + multiplier_offspring 0.8。
    // 2026-11-20 定稿（用户裁决「成活优先」）：删 birth_rate（它只决定同胎多胞胎数，
    // BabyMaker.cs:136 只读母方），上限 +2（人类基准 5 → 7），成活与少量寿命加码。
    // save2 实测三族无生育优势的根因是住房：全存档床位缺 673，普通族人撞不到 offspring 上限，
    // 已由 HousingSlotsPatch 抬床位数解决；本特质只负责「抬高个人上限 + 少死婴」。
    public static readonly float TRAIT_FRUITFUL_OFFSPRING_CAP = 2f;
    public static readonly float TRAIT_FRUITFUL_HEALTH = 0.3f;
    public static readonly float TRAIT_FRUITFUL_LIFESPAN = 3f;

    // ── 真实寿命（2026-11-20 用户裁决）────────────────────────────
    // 开：一切人形亚种的 lifespan 夹到 [MIN, MAX]，上帝造种族时不再掷出 5 / 150 这类跳变；
    // 关：完全恢复原版随机。配置项是 SWITCH（default_config.json 的「寿命与人口」组）。
    public static bool REALISTIC_LIFESPAN = true;
    public static readonly float REALISTIC_LIFESPAN_MIN = 70f;
    public static readonly float REALISTIC_LIFESPAN_MAX = 85f;

    // ── 老死窗口（2026-11-20 用户裁决：基准人类约八十岁寿终）────────
    // 过了 lifespan 不再按原版 sigmoid 慢慢爬（save2 实死均值 1.36 × 寿命 ≈ 一百岁），
    // 而是在 [lifespan, lifespan × (1+GRACE)] 内按幂曲线加速，到硬上限必死。
    // 人类 lifespan 75 → 窗口 75–81；精灵 150 → 150–162（按比例，不写死 80）。
    public static readonly float OLD_AGE_GRACE = 0.08f;
    public static readonly float OLD_AGE_CURVE_POWER = 3f;

    // ── 婚姻身份特质（分则 T5.8 / T5.9，2026-11-20 用户裁决）────────
    // 命妇两档寿命统一 +5，国夫人 +8；子女上限保底按档：命妇 3、命妇（上）4、国夫人 5，
    // 只在 CONSORT_FLOOR_MAX_AGE 岁前生效（之后任其按原版年龄衰减）。
    public static readonly float CONSORT_LIFESPAN = 5f;
    public static readonly float CONSORT_QUEEN_LIFESPAN = 8f;
    public static readonly int CONSORT_FLOOR_LOW = 3;
    public static readonly int CONSORT_FLOOR_HIGH = 4;
    public static readonly int CONSORT_FLOOR_QUEEN = 5;
    public static readonly int CONSORT_FLOOR_MAX_AGE = 45;

    // 2.9 已定声望尺度；当前仅供纯计算，年度结算和特质接线按施工案后续批次。
    public const int RENOWN_TIER_NOTED = 25;
    public const int RENOWN_TIER_ESTABLISHED = 50;
    public const int RENOWN_TIER_HIGH = 100;
    public const int RENOWN_TIER_FIRST = 200;
    public const int RENOWN_QUIET_YEARS = 10;
    public const int RENOWN_RETAIN_PERCENT = 85;
    public const int RENOWN_BRANCH_PERCENT = 25;
    public const int RENOWN_BRANCH_CAP = 100;

    public const int BRANCH_STAY_PERCENT = 40;
    public const int BRANCH_NEIGHBOUR_PERCENT = 42;
    public const int BRANCH_HOUSEHOLD_FOLLOW_PERCENT = 30;
    public const int CLAN_ROOT_YEARS = 20;
    public const int CLAN_OFFICE_ROOT_YEARS = 10;

    // 门第分档阈值（分则 T5，批 2 使用）。累计口径含现任。
    public static readonly int PEDIGREE_LORDSHIPS_HUMBLE = 1;   // 微：累计太守 ≥1
    public static readonly int PEDIGREE_LORDSHIPS_NOTED = 3;    // 望：累计太守 ≥3
    public static readonly int PEDIGREE_REIGNS_NOTED = 1;       // 望：累计人王 ≥1
    public static readonly int PEDIGREE_REIGNS_MINISTER = 2;    // 卿：累计人王 ≥2
    public static readonly int PEDIGREE_REIGNS_ROYAL = 2;       // 天潢：现任皇家且累计人王 ≥2
    public static readonly int PEDIGREE_IMPERIAL_REIGNS = 1;    // 帝室：累计称帝 ≥1（压天潢）

    // ── 帝制与称帝（宪法 5.8，2026-11-21 用户裁决）────────────────
    // 天子气只加四维、不减免年限（用户 m00210：降年限对几百年后出生者无效）。
    public static readonly int IMPERIAL_MIN_YEAR = 100;
    public const int IMPERIAL_CHALLENGE_PERCENT = 50;
    public const int IMPERIAL_SETTLED_LAND_PERCENT = 50;
    public const int IMPERIAL_REST_YEARS = 2;
    public const int IMPERIAL_MAX_CONTENDERS = 4;
    public static readonly float IMPERIAL_LAND_RATIO = 0.40f;
    public static readonly float IMPERIAL_POP_RATIO = 0.50f;
    public static readonly float IMPERIAL_LOST_LAND_RATIO = 0.35f;   // 失鼎：跌破此线授
    public static readonly float IMPERIAL_RESTORE_LAND_RATIO = 0.45f; // 复鼎：回到此线摘
    public static readonly int IMPERIAL_RECLAIM_COOLDOWN = 20;       // 正统之战败者冷却年数

    // 2.9 爵制。战功直授等级仍在试算。
    public static readonly bool PEERAGE_ANNUAL_ENABLED = true;
    public static readonly bool PEERAGE_DECREE_ENABLED = true;
    public static readonly bool PEERAGE_PROMOTION_ENABLED = true;
    public static readonly bool PEERAGE_KILL_GRANTS_ENABLED = false;

    // 帝制身份数值（分则 T2.10、T2.9）
    public static readonly float EMPRESS_LIFESPAN = 12f;
    public static readonly int EMPRESS_OFFSPRING_FLOOR = 6;

    // 出生掷骰：天子气 0.5‰；霸王 0.25‰（每 4000 人 1 个，全批最稀）。
    public const float TRAIT_CHANCE_MANDATE = 0.5f / 5;
    public const float TRAIT_CHANCE_HEGEMON = 0.25f / 5;
    public const float TRAIT_REGEN_INTERVAL = 3f;
    public const float TRAIT_REGEN_HEGEMON = 0.05f;
    public const float TRAIT_REGEN_MANDATE = 0.02f;
    public const float TRAIT_REGEN_SUN_FACE = 0.04f;
}
