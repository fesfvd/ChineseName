namespace Chinese_Name.constants;

using System.Collections.Generic;
using Chinese_Name.utils;

/// <summary>
/// 宗法规则的取舍开关。改这里比改补丁逻辑安全。
/// 注意：本文件会被 Tools/sim 链接编译，只能写不依赖游戏类型的纯逻辑。
/// </summary>
public static class LineageRules
{
    /// <summary>
    /// 男女平权继承的种族。精灵按西幻设定，男女继承权等同，只看长幼。
    /// 想扩展直接往集合里加种族 id（如 "fairy"）。
    /// </summary>
    public static readonly HashSet<string> EQUAL_SUCCESSION_SPECIES = new HashSet<string>
    {
        "elf"
    };

    /// <summary>
    /// 继承权的性别方向。种族平权优先级最高（文化随机到 patriarchy/matriarchy 也不改），
    /// 其次是文化的母系特质，其余一律父系。
    /// </summary>
    public static HeirGenderMode ResolveGenderMode(bool pCultureMatriarchy, string pSpeciesId)
    {
        if (!string.IsNullOrEmpty(pSpeciesId) && EQUAL_SUCCESSION_SPECIES.Contains(pSpeciesId))
        {
            return HeirGenderMode.Equal;
        }

        if (pCultureMatriarchy) return HeirGenderMode.Female;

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

    /// <summary>
    /// 成人优先用于同一继承档内部；有合格子女时子女档优先于成年旁支。
    /// 无可继承子女时，后续亲属档仍优先成人，避免无摄政系统直接立幼主。
    /// </summary>
    public static readonly bool ADULT_FIRST = true;

    /// <summary>
    /// 是否废除兽人的「破碎王冠」（继位时按氏族分封裂国）。
    /// 宗法追求的是王朝延续，继位即裂国与之直接冲突，默认废除。
    /// </summary>
    public static readonly bool DISABLE_SHATTERED_CROWN = true;

    /// <summary>
    /// 单次收族的成员上限，防止一个巨型氏族在建国瞬间吃掉半座城。
    /// </summary>
    public static readonly int MAX_RECRUIT = 40;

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
    // 这里压成 24 / 48 / 96 三档，并给没有规模特质的氏族一个 48 的兜底。

    public static readonly int CLAN_SIZE_SMALL = 24;    // 原 best_five
    public static readonly int CLAN_SIZE_MEDIUM = 48;   // 原 divine_dozen
    public static readonly int CLAN_SIZE_LARGE = 96;    // 原 we_are_legion
    public static readonly int CLAN_SIZE_DEFAULT = 48;  // 无规模特质时的上限

    // ── 开国与宗主 ──────────────────────────────────────────────

    /// <summary>
    /// 开国之君须为男性。原版五条建国路径都没有性别门槛（裂国、破碎王冠、叛乱、神启、开局第一文明），
    /// 女性开国等于女子为太祖，其后代也从母族，王朝第一代就错。
    /// 关闭则回到原版：谁当城主谁就能建国。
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

    /// <summary>五服别族总开关。</summary>
    public static readonly bool ENABLE_BRANCH_SPLIT = true;

    // ── 继承内核接管（P3）───────────────────────────────────────
    /// <summary>
    /// 王位继承总开关。开启：无王流程由 KingdomBehCheckKing.execute 的 prefix 整体接管，
    /// 按宪法 11.9–11.11 由纯规则内核（SuccessionKernel）决定，SuccessionEffects 统一写世界；
    /// 两个 SuccessionTool 退化为只读适配器，setKing 加闸门，trySetRoyalClan 受控，
    /// 女性 veto 不再承担最终决策。关闭：完整回退旧路径（pick_king + veto + 城主兜底），
    /// 不允许停在「veto 继续空转」的半状态。
    /// 必须是 static readonly 而不是 const：const 会被编译期折叠成无法访问的分支（CS0162）。
    /// 补丁层不许直接读本文件（守门脚本会拦），一律经 PatriarchalSystem.KernelTakeover。
    /// </summary>
    public static readonly bool SUCCESSION_KERNEL_TAKEOVER = true;

    /// <summary>
    /// 宗祧内核总开关（P4）。开启：`Clan.getNextChief` 走 `SuccessionKernel.SelectChief`，
    /// 合法宗子只按纵向档位出人；没有合法男性宗子时记 NoChief、由原版尊长摄理，
    /// 不把摄理者写成合法宗子。关闭：回退旧 `PatriarchalConstitution` 宗祧路径。
    /// </summary>
    public static readonly bool CHIEF_KERNEL_TAKEOVER = true;

    // ── 改朝：群雄逐鹿（宪法 11.11）────────────────────────────
    // 血亲档位为空、要靠领主或择贤改朝时，先掷一次；命中则非首都诸城按原版
    // checkKingdomChaos 各自立国，旧国只余首都。这不是继承档位，是改朝的分支。
    // 概率按城数分档（宪法 11.11.4，v1.9）：疆域越大、城越多，和平交接越不可能。
    /// <summary>群雄逐鹿概率：≥4 城（多城之国，兵强马壮）。</summary>
    public static readonly float SCHISM_CHANCE_MANY = 0.85f;

    /// <summary>群雄逐鹿概率：2–3 城（小国，尚有可裂之城）。</summary>
    public static readonly float SCHISM_CHANCE_FEW = 0.70f;

    /// <summary>
    /// 群雄逐鹿概率分档（宪法 11.11.4）：1 城无城可裂记 0；2–3 城 <see cref="SCHISM_CHANCE_FEW"/>；
    /// ≥4 城 <see cref="SCHISM_CHANCE_MANY"/>。城数取当前王国城数，不按国势另调。
    /// </summary>
    public static float SchismChance(int pCityCount)
    {
        if (pCityCount >= 4) return SCHISM_CHANCE_MANY;
        if (pCityCount >= 2) return SCHISM_CHANCE_FEW;
        return 0f;
    }

    /// <summary>
    /// 清君侧开战的最多强藩家数（宪法 11.11.6）：按城内兵力取最强的 1–2 家真开战，其余和平独立。
    /// </summary>
    public static readonly int SCHISM_WAR_REBELS = 2;

    /// <summary>每次宗子更替最多分出几支，防止一次炸出十几个小族。</summary>
    public static readonly int MAX_BRANCH_SPLIT_PER_CHIEF = 1;
}
