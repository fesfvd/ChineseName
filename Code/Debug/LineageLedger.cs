using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using Newtonsoft.Json;
using UnityEngine;

namespace Chinese_Name.debug;

internal sealed class ImperialHonor
{
    public int year = -1;
    public long grantorId = -1L;
    public long grantorReignId = -1L;
    public string grantorName = string.Empty;
    public string posthumous = string.Empty;
}

/// <summary>
/// 一次王位交接。记的是「已经发生的事」，不参与继承决策。
/// 关系（relation）在交接那一刻算好并保存，因为前任的 Actor 之后会被销毁，
/// 事后补算不出来。
/// </summary>
internal sealed class ReignRecord
{
    public long militarySuccessionId = -1L;
    public int seq;
    public long coupAttemptId = -1L; // v37: exact active-coup provenance; legacy remains unknown
    public long reignId = -1L;                  // v13：全世界稳定任期身份，不随裁剪重排
    public int dynastyIndex = -1;               // v13：所属朝；无法唯一证明时 -1
    public string dynastySource = string.Empty;
    public int reignEndYear = -1;
    public string endKind = string.Empty;        // Abdicated / Replaced / Death / CountryEnded / Unknown
    public bool endSnapshotFinalized;
    public string endSource = string.Empty;      // 现场或旧档推导来源
    public string accessionKind = string.Empty;   // P5：LawfulAccession / DynastyFounded
    public long regentId = -1L;                   // P5：幼主辅政（仅记录）
    public string regentKind = string.Empty;
    public int year;
    public long fromId = -1L;
    public string fromName = string.Empty;
    public long toId = -1L;
    public string toName = string.Empty;
    public string clanName = string.Empty;
    public bool sameClan;
    public string relation = string.Empty;
    public string tier = string.Empty;
    public int degree;              // KinDegree：直系 / 同辈 / 旁支 / 长辈 / 改朝
    public int fromDistance;
    public int toDistance;
    public long lcaId = -1L;
    public string lcaName = string.Empty;
    public string fromPath = string.Empty;
    public string toPath = string.Empty;
    // 0 = 旧方向（本人 → 共祖，显示时要反转）；1 = 新方向（共祖 → 本人）。
    public int pathVersion;
    public string note = string.Empty;

    // 王朝内第几世。首位 = 1；改朝（无共同祖先）重置为 1；谱系缺失时沿用前任并置 generationKnown = false
    public int dynastyGeneration = 1;
    public bool generationKnown = true;

    // 同一人第二次在位
    public bool restored;
    public int revivalYear = -1;

    // ── 国号：一朝一号，改朝换号（见 RealmName）。同朝继位沿用，不随人换
    public string realm = string.Empty;

    // v21：卸任当时该国是否已称帝（帝号随国不随朝）。只影响王号收尾用「帝」还是「王」。
    public bool imperial;

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public ImperialHonor imperialHonor;
    [JsonIgnore] public bool ImperialTitle => imperial || imperialHonor != null;
    [JsonIgnore] public string TitledPosthumous => ReignTitling.TitledPosthumous(this);

    // ── 名号三件套：即位定年号与庙号，卸任定谥号（见 ReignTitling）
    public string era = string.Empty;
    public string restorationRole = string.Empty; // 冻结本任开始时的身份
    public int eraStartYear = -1; // 复国接统另记；普通及旧档沿任期起年
    [JsonIgnore] public int EraYear => eraStartYear >= 0 ? eraStartYear : year;
    [JsonIgnore] public bool IsRebelLeader => !string.IsNullOrEmpty(restorationRole) && eraStartYear < 0;
    internal int EventEraYear(int eventYear) => EventEraStart(year, eraStartYear, eventYear);
    internal static int EventEraStart(int termYear, int eraStart, int eventYear) =>
        eraStart < 0 ? termYear : eventYear <= eraStart ? -1 : eraStart;
    public string temple = string.Empty; // 自动结果；敕定不覆盖此事实
    public int templeDecreeMode;
    public string decreedTemple = string.Empty;
    [JsonIgnore] public string EffectiveTemple { get { return templeDecreeMode == TempleDecreeMode.Revoked
        ? string.Empty : templeDecreeMode == TempleDecreeMode.Decreed ? (decreedTemple ?? string.Empty) : (temple ?? string.Empty); } }
    [JsonIgnore] public bool HasTempleDecree { get { return templeDecreeMode != TempleDecreeMode.Auto; } }
    public string posthumous = string.Empty;
    public string posthumousReason = string.Empty;
    public int posthumousNature;
    public string posthumousSenseId = string.Empty;
    public int posthumousLiterary = -1;
    public string revisedPosthumous = string.Empty;
    public string revisedPosthumousReason = string.Empty;
    public int revisedPosthumousYear = -1;
    public string revisedPosthumousActor = string.Empty;
    public int revisedPosthumousKind;
    public int eraDecreeMode;
    public string decreedEra = string.Empty;
    public int posthumousDecreeMode;
    public string decreedPosthumous = string.Empty;
    [JsonIgnore] public bool HasEraDecree => eraDecreeMode == HeavenlyPenCore.Decreed;
    [JsonIgnore] public bool HasPosthumousDecree => posthumousDecreeMode == HeavenlyPenCore.Decreed;
    [JsonIgnore] public string EffectiveEra => HasEraDecree && !string.IsNullOrEmpty(decreedEra) ? decreedEra : era ?? string.Empty;
    [JsonIgnore] public string EffectivePosthumous => HasPosthumousDecree && !string.IsNullOrEmpty(decreedPosthumous)
        ? decreedPosthumous : !string.IsNullOrEmpty(revisedPosthumous) ? revisedPosthumous : posthumous ?? string.Empty;

    // ── 编年：哪一年发生了什么。文本在发生当时拼好，事后不再重算
    public List<ReignEvent> events = new List<ReignEvent>();

    // 即位时的国力快照，供日后定谥时算得失
    public int reignCities;
    public int reignPopulation;

    // 疆域峰值（v20）：任内城数的最高点。定谥的「功」按它算，不按首尾快照算。
    // 旧档没有此字段，读入即 -1，由 MigratePeakCities 按国事事件回放补一次并标 estimated。
    public int peakCities = -1;
    public int reignWorldLand = -1;
    public int reignWorldPop = -1;
    public int peakLand = -1;
    public int endWorldLand = -1;
    public int endWorldPop = -1;
    // v38：只存本任同维连年窗口与锁存资格；旧档缺字段时等待实际观察。
    public int contemporaryLastYear = -1;
    public int contemporaryLandYears;
    public int contemporaryPopYears;
    public bool contemporaryScaleQualified;
    public int offspringCount = -1;
    public int livingOffspringCount = -1;
    public bool peakCitiesEstimated;
    // ── 五项国势（v17，宪法 10.8.18）：即位数与卸任数各自冻结。
    // 旧档没有这三项，读入即 -1 / 空串，界面写「失载」；不得用 0 冒充事实。
    public int reignLand = -1;                  // 疆域格数（辖区实地，不含水面）
    public int reignTroops = -1;                // 在编兵力（actor.army != null 的单位数）
    public string reignCapital = string.Empty;  // 即位时都城名

    // ── 死亡事实（v8）：在 Actor 销毁前冻结。只记「确有其据」的字段，
    // 缺失一律给哨兵（-1 / 空串），绝不用首都当死亡城、不用当年减即位年当享年。
    public long deathActorId = -1L;
    public int deathYear = -1;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public long? deathForeignWarId;
    public int deathAge = -1;
    public string deathCity = string.Empty;
    public string deathCause = string.Empty;          // 自然死亡 / 战殁 / 兵害 / 被弑 / 兽害 / 疫 / 病殁 / 横死 / 未知
    // v22：兽害细分（D213）。档位仍是「兽害」，这两项只决定正文用词与死因短词：
    // beast 走兽 / vermin 鼠虫 / undead 枯骨 / demon 魔物 / other 异类。
    // 旧档没有这两项，读入为空，句子保持 D213 之前冻结的「为猛兽所害」，不改写旧文。
    public string deathFoe = string.Empty;
    public string deathFoeId = string.Empty;          // 凶手资产 id，只供事后核查，不进正文
    public string deathNarrative = string.Empty;      // 冻结时写定的最终句，此后不再改写
    // 死亡时已经定谥并冻结：下一任 Grant 不得覆盖（死亡与交接先后任意，只出一个结果）
    public bool posthumousFinalized;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public PosthumousInput frozenCoupPosthumous;
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool posthumousFromOwnLine;

    // ── 在位纪略：卸任时的国力快照 + 在位期间战事与战损
    // 旧档没有这些字段，statsKnown = false：界面写「无可考」，不要显示成一排 0
    public bool statsKnown;
    public int endCities;
    public int endPopulation;
    // 卸任时的另三项（v17）；sentinel 同上，缺即失载
    public int endLand = -1;
    public int endTroops = -1;
    public string endCapital = string.Empty;
    public int warWon;
    public int warLost;
    public int warPeace;
    public int deadOurs;
    public int deadTheirs;

    // ── 个人层（v14）：死亡时从 Actor.data 快照，只存 int，不存列表 ──
    public int personalKills;
    public int personalLoot;
    public int personalLevel;
    public int traitMask;      // TraitMask 位标记；0 = 未采集/旧档

    // 已计入本任的战事 id（D114）：战事收场可能同时对同一国触发多次（离战时的 madePeace、
    // 逐国回调、endWar 收场钩子），按 id 去重，一场战事只在这个任上记一次。旧档没有该列表，按空表处理。
    public List<long> warIds = new List<long>();
    public PrestigeBaseline prestigeBaseline;
    public int? prestigePopulationPoints;
    public int? prestigeTerritoryPoints;
    [JsonIgnore] internal LineageLedger.PrestigeEvidence? prestigeWars;

    public int EndYear(int fallbackYear) { return reignEndYear > 0 ? reignEndYear : fallbackYear; }
    public int Duration(int fallbackYear)
    {
        if (year <= 0 || EndYear(fallbackYear) <= 0) return -1;
        return Math.Max(1, EndYear(fallbackYear) - year + 1);
    }

    /// <summary>名号：年号 · 国号+谥号+王。拼法见 KingTitles；年号与王号都空时返回空串。</summary>
    public string Title
    {
        get { return KingTitles.Compose(EffectiveEra, realm, TitledPosthumous, ImperialTitle); }
    }

    /// <summary>「太祖昭襄王」这种读法（双谥 + 王）。年号单独成牌，不挤在正名里。</summary>
    public string Regnal
    {
        get { return ReignTitling.Regnal(this); }
    }
}

internal sealed class KingdomLedger
{
    public long kingdomId;
    public string name = string.Empty;
    public List<ReignRecord> records = new List<ReignRecord>();

    /// <summary>
    /// 下一任的序号（v16）。seq 是「本国第几任」的绝对值，写入时定，裁剪不重排——
    /// 旧档 seq 是裁剪后的列表位置（第 801 任写着 1），只能从现有最大值续号，补不回已丢的名次。
    /// 0 = 旧档未载，装载时按 records 的最大 seq 归一。
    /// </summary>
    public int nextSeq = 1;

    // P5：法统一级的流水（即位、改朝、裂国、空悬）。records 只记「谁接了谁」，
    // 这里记「这一次交接按什么规则发生」——两者分开，UI 不再自己猜。
    public List<LedgerEvent> ledgerEvents = new List<LedgerEvent>();
}

/// <summary>
/// 一条法统事件。旧档没有这个列表；反序列化缺字段时按默认值处理，不影响读档。
/// kind 取值：LawfulAccession / DynastyFounded / DynastyEnded / DynasticSchism /
/// SuccessionPending / ChiefAccession / NoChief / BranchSplit / MigrationWarning。
/// </summary>
internal sealed class LedgerEvent
{
    public int seq;
    public int dynastyIndex = -1; // v33：发生时朝次；旧事件不补填。
    public int year;
    public string kind = string.Empty;
    public long kingdomId = -1L;
    public long clanId = -1L;
    public long fromId = -1L;
    public long toId = -1L;
    public string note = string.Empty;
    public long transactionId = -1L;
    /// <summary>旧档兼容字段：旧版群雄逐鹿事件写过 0.70/0.85 全国骰值（FILE_VERSION 14 及以前），读档保留原值。
    /// 现行规则（宪法 11.18）是确定性规划：新事件固定 -1f 落盘、无正数写入，读方也不再看它。</summary>
    public float roll = -1f;
    /// <summary>群雄逐鹿时「清君侧」开战家数。旧档无此字段，按 0 读。</summary>
    public int wars;
    public string cities = string.Empty;
    public string newKingdoms = string.Empty;
}

/// <summary>
/// 国家档案（v9 / v12）：一个存档内一个 kingdomId 一条，国家终结后仍保留。
/// 只记源头钩子确认过的事实；旧档首次观测只写 firstSeenYear，不伪称建国年。
///
/// v12 朝实体化（D111）：**国家之下唯一的一段段统治就是「朝」**，全部落在
/// <see cref="dynasties"/>；末项恒为本朝。四层术语固定：国家（kingdomId）→ 朝（DynastyRecord）
/// → 国号（realm）/ 国名（firstName / lastName）。旧版的 pastPolities、foundedYear、
/// endedYear 等字段一律删除，需要时由 <see cref="Current"/> / <see cref="Root"/> 现算，
/// 不再留第二份事实（宪法 11.13）。
/// </summary>
internal sealed class CountryRecord
{
    public long kingdomId;

    // 有序国名沿革：建国初始名 + 改名事件累积，只增不猜；为空表示目前只见过一个名字。
    public List<string> nameHistory = new List<string>();

    public int firstSeenYear = -1;                // 始见年（旧档=首次观测年，非建国年）

    // 立国来源（v19，CountryOrigins 常量）；空串＝失载，旧档不回填、不推断。
    public string origin = string.Empty;

    // 来源国：叛乱建国／割据自立时的母国；无则 -1。
    public long originKingdomId = -1L;

    // v24：显式复国宣称与逐国战争结果；旧档缺字段为 null，不按姓名或血缘追认。
    public RestorationClaim restoration;
    public CoupCountryState coupState; // v37：未知排期保留-1，不因载入刷新。

    // v24：国除源头冻结的旗帜/国色；旧档失载为 null，不生成伪历史标识。
    public RestorationBanner banner;

    // 全部朝代，按先后排列，末项恒为本朝。建国前也有一条（元年不可考），
    // 这样「已经观测到国名、但还不知道哪年立国」不会被当成没有朝。
    public List<DynastyRecord> dynasties = new List<DynastyRecord>();

    // 终局快照：removeObject 时冻结。统计不可考时保持 -1，不显示成 0。
    public long lastKingId = -1L;
    public string lastKingName = string.Empty;
    public int endCities = -1;
    public int endPopulation = -1;
    public bool endStatsKnown;
    public string endCause = string.Empty;
    public long endRelatedKingdomId = -1L;
    public string endRelatedKingdomName = string.Empty;

    // ── 帝制（v21，宪法 5.8）────────────────────────────────────
    // regime 0=王、1=帝；旧档缺字段按 0 读入，不追认历史帝号（5.8.9）。
    public int regime;
    public int imperialSinceYear = -1;        // 称帝年；-1 未称
    public int imperialLostYear = -1;         // 最近一次失鼎年；-1 无
    public long imperialWarWith = -1L;        // 正统之战对手 kingdom id；无战 -1
    public long imperialWarId = -1L;          // 该战的原版 War id，endWar 结算用
    public long imperialWarTargetCapitalId = -1L; // 宣战当年对方首都 City id（判「占首都」，只写在挑战者一侧）
    public long imperialWarOwnCapitalId = -1L;    // 宣战当年本方首都 City id（同上）
    public int imperialCooldownUntil = -1;    // 败者不得再称的到期年（含）；-1 无
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public int orthodoxOutcomeAwaitingAccession;
    public bool lostMandate;                  // 失鼎：疆域 <0.35 授、>0.45 摘，帝号不摘

    // ── 旧档承接（v11 及更早）──────────────────────────────────────
    // 只在读档时接收，迁移后清空，保存时不写出（NullValueHandling.Ignore）。
    // 这些字段不参与任何运行时判断——迁移是唯一读者。

    [JsonProperty("firstName", NullValueHandling = NullValueHandling.Ignore)]
    public string legacyFirstName;

    [JsonProperty("lastName", NullValueHandling = NullValueHandling.Ignore)]
    public string legacyLastName;

    [JsonProperty("foundedYear", NullValueHandling = NullValueHandling.Ignore)]
    public int legacyFoundedYear = -1;

    [JsonProperty("foundedKnown", NullValueHandling = NullValueHandling.Ignore)]
    public bool legacyFoundedKnown;

    [JsonProperty("endedYear", NullValueHandling = NullValueHandling.Ignore)]
    public int legacyEndedYear = -1;

    [JsonProperty("endedKnown", NullValueHandling = NullValueHandling.Ignore)]
    public bool legacyEndedKnown;

    [JsonProperty("endKind", NullValueHandling = NullValueHandling.Ignore)]
    public string legacyEndKind;

    [JsonProperty("pastPolities", NullValueHandling = NullValueHandling.Ignore)]
    public List<LegacyPolity> legacyPolities;

    // ── 读法（方法不会被序列化，避免计算属性写回存档）──────────────

    /// <summary>本朝；没有朝时返回 null。</summary>
    public DynastyRecord Current()
    {
        if (dynasties == null || dynasties.Count == 0) return null;
        return dynasties[dynasties.Count - 1];
    }

    /// <summary>首朝（国家起年所在的那一朝）；没有朝时返回 null。</summary>
    public DynastyRecord Root()
    {
        if (dynasties == null || dynasties.Count == 0) return null;
        return dynasties[0];
    }

    /// <summary>国家当前国名（本朝终局名）；缺朝时退回沿革末项。</summary>
    public string Name()
    {
        DynastyRecord current = Current();
        if (current != null && !string.IsNullOrEmpty(current.lastName)) return current.lastName;
        if (current != null && !string.IsNullOrEmpty(current.firstName)) return current.firstName;
        if (nameHistory != null && nameHistory.Count > 0) return nameHistory[nameHistory.Count - 1];
        return string.Empty;
    }

    /// <summary>国家首个国名（首朝起始名）；缺朝时退回沿革首项。</summary>
    public string FirstName()
    {
        DynastyRecord root = Root();
        if (root != null && !string.IsNullOrEmpty(root.firstName)) return root.firstName;
        if (nameHistory != null && nameHistory.Count > 0) return nameHistory[0];
        return string.Empty;
    }

    /// <summary>本朝国号；缺朝时为空。</summary>
    public string Realm()
    {
        DynastyRecord current = Current();
        return current == null ? string.Empty : (current.realm ?? string.Empty);
    }

    /// <summary>国家起年（首朝元年）；不可考返回 -1。</summary>
    public int FoundedYear()
    {
        DynastyRecord root = Root();
        return root == null ? -1 : root.foundedYear;
    }

    /// <summary>本朝元年；不可考返回 -1。</summary>
    public int CurrentFoundedYear()
    {
        DynastyRecord current = Current();
        return current == null ? -1 : current.foundedYear;
    }

    /// <summary>国家终年；存续中返回 -1。</summary>
    public int EndedYear()
    {
        DynastyRecord current = Current();
        return current == null ? -1 : current.endedYear;
    }

    /// <summary>国家是否已终结（国除）。改朝不算。</summary>
    public bool HasEnded()
    {
        DynastyRecord current = Current();
        // 被篡与被取代都只是前朝之亡，国家仍在（宪法 10.8.10）。
        return current != null && current.endedYear > 0 && !string.IsNullOrEmpty(current.endKind)
               && current.endKind != CountryEndKind.DynastyFall
               && current.endKind != CountryEndKind.Usurped;
    }

    /// <summary>本朝终局类别；存续中为空。</summary>
    public string EndKind()
    {
        DynastyRecord current = Current();
        return current == null ? string.Empty : (current.endKind ?? string.Empty);
    }

    /// <summary>迁移完成后丢掉承接字段，保存时不再写出。</summary>
    internal void ClearLegacy()
    {
        legacyFirstName = null;
        legacyLastName = null;
        legacyFoundedYear = -1;
        legacyFoundedKnown = false;
        legacyEndedYear = -1;
        legacyEndedKnown = false;
        legacyEndKind = null;
        legacyPolities = null;
    }
}

/// <summary>
/// 氏族档案（v15 / D151）：一个存档内一个 clanId 一条，氏族消亡后仍保留。
/// 只记源头钩子确认过的事实；旧档首次观测只写 firstSeenYear，不伪称立族年。
/// 「人」本身的谱系仍在 KinNode；这里只记氏族这一层的生卒与规模。
/// </summary>
internal sealed class ClanRecord
{
    public long clanId = -1L;

    /// <summary>有序族名沿革：立族名 + 改名（含分宗后的支名）累积，只增不猜。</summary>
    public List<string> nameHistory = new List<string>();

    public string surname = string.Empty;     // 族姓（立族时定，仅显式赐姓可改）
    public long founderId = -1L;              // 始祖 actor id；不可考 -1
    public string founderName = string.Empty;
    public long firstChiefId = -1L;
    public long founderCityId = -1L;          // 本支立族时的城号与原名，迁居、改名后仍沿用
    public string founderCityName = string.Empty;

    public ClanLocalHistory locality = new ClanLocalHistory(); // v83：迁徙结果、在地观察及一支一望。

    public int firstSeenYear = -1;            // 始见年（旧档=首次观测年，非立族年）
    public int foundedYear = -1;              // 立族年；-1 = 不可考
    public bool foundedKnown;
    public string foundingCause = string.Empty; // v42：成功立族时冻结的缘由；空串=旧档/无法考定

    public int endedYear = -1;                // 终年；存续中 -1
    public bool ended;
    public string endKind = string.Empty;     // Enforced / Extinct / Disbanded（见 ClanEndKind）

    public int peakSize;                      // 观测到的最大在册人数
    public int lastSize = -1;                 // 最近一次观测人数；-1 = 未观测

    // v51：实际入过本族的人物，按身份去重，不从血缘闭包反推族籍。
    public HashSet<long> memberIds = new HashSet<long>();
    public bool memberHistoryComplete;        // 仅从真实立族开始连续采集的新族为 true；旧档保持 false。

    public long parentClanId = -1L;           // 分家来源（仅别子/分宗立的族）

    // 累计称帝数（v21，宪法 5.8.10）：帝室门第的唯一输入；去帝号不递减。
    public int imperialReigns;

    // v32：家风与著书史实；旧档缺字段保留未观测哨兵（分则 T8）。
    public int booksAuthored;
    public string ethos = string.Empty;
    public int ethosYear = -1;
    public string prevEthos = string.Empty;
    public int ethosShiftedYear = -1;

    /// <summary>当前族名（沿革末项）。</summary>
    public string Name()
    {
        if (nameHistory == null || nameHistory.Count == 0) return string.Empty;
        return nameHistory[nameHistory.Count - 1];
    }

    /// <summary>首个族名（立族名）；无沿革时为空。</summary>
    public string FirstName()
    {
        if (nameHistory == null || nameHistory.Count == 0) return string.Empty;
        return nameHistory[0];
    }

    /// <summary>记一次族名；与末项相同则忽略，避免每次巡检都往沿革里塞重复项。</summary>
    public void NoteName(string pName)
    {
        if (string.IsNullOrEmpty(pName)) return;
        if (nameHistory == null) nameHistory = new List<string>();
        if (nameHistory.Count > 0 && nameHistory[nameHistory.Count - 1] == pName) return;
        nameHistory.Add(pName);
    }
}

/// <summary>氏族终结类别（落盘字符串，勿改语义：旧档是契约）。</summary>
internal static class ClanEndKind
{
    public const string Enforced = "Enforced";   // 被并族/被裁撤（非自然灭绝）
    public const string Extinct = "Extinct";     // 无在世成员
    public const string Disbanded = "Disbanded"; // 原版移除，原因不可考
}

/// <summary>氏族关系的类别（落盘字符串，勿改语义：旧档是契约）。</summary>
internal static class ClanTieKind
{
    public const string Marriage = "Marriage"; // 联姻（落表）
    public const string Branch = "Branch";     // 分家（由 ClanRecord.parentClanId 派生，不落表）
}

/// <summary>
/// 一族与另一族之间的一条关系（v15 / D151）。只按「事」记一条，不在两族各写一份；
/// 读方按 from/to 双向查询。婚姻由结伴事件写入，分家由氏族档案的 parentClanId 派生，不重复落盘。
/// </summary>
internal sealed class ClanTie
{
    public string kind = string.Empty;  // Marriage（分家不落此表）
    public long fromClanId = -1L;
    public long toClanId = -1L;
    public long personAId = -1L;        // 当事人（婚姻：女方/男方各一）
    public long personBId = -1L;
    public int year = -1;
}

/// <summary>
/// 一任城主（v16 / D177）。城主流水的事实层：原版 <c>City.addRuler</c> 每就任一次落一条，
/// 原版自己只留最近 30 任（City.cs:2568 的 Shift），这里永不裁剪——上限只决定正文层常驻多少，
/// 不决定记住多少。
///
/// 旧档迁移从 <c>city.data.past_rulers</c> 与 <c>leaderID</c> 补种一次：past_rulers 的
/// <c>timestamp_ago</c> 是就任时刻，按 <c>Date.getYear</c> 换算成年份；只有一个 id 的现任城主
/// 记 -1（不可考），不拿当年冒充即位年。
/// </summary>
internal sealed class LordshipRecord
{
    public long cityId = -1L;
    public string cityName = string.Empty;
    public long kingdomId = -1L;
    public long actorId = -1L;
    public string actorName = string.Empty;
    public int year = -1;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public long? appointmentRulerId;

    /// <summary>就任时所在氏族；缺证为 -1。旧制读取可查在册活人，不回写；2.9新事实独立留据。</summary>
    public long clanId = -1L;
}

/// <summary>
/// 一任国王的事实层（v16 / D177）：即位即落一条，永不裁剪。
/// 正文层（<see cref="KingdomLedger.records"/>）仍按 MAX_RECORDS 裁剪，那一层是史官正文，
/// 会越来越厚；事实层只留身份与年份，保证「出过国王」这类计数不随裁剪变小。
/// <c>reignId</c> 与正文同一任期的身份一致。
/// </summary>
internal sealed class ReignFact
{
    public long reignId = -1L;
    public long kingdomId = -1L;
    public long actorId = -1L;
    public int year = -1;
    /// <summary>即位时所在氏族；门第分档按氏族聚合用（分则 T5）。旧档缺此字段为 -1。</summary>
    public long clanId = -1L;
    // v51：本人本任确曾享有帝号；去帝号不清除，族属在首次确认帝号时冻结。
    public bool imperial;
    public long imperialClanId = -1L;
    public bool provisional; // 摄政有任期流水，但不是正式国君。
}

/// <summary>
/// 一朝（v12 / D111）。这是「朝」的唯一落盘事实：
///
///   国号 <see cref="realm"/>     —— 1–2 字，取族姓或都城名，一朝一号，同朝换人不换号。
///   国名 <see cref="firstName"/> —— 该朝起始时的国名，改朝时换。
///   国名 <see cref="lastName"/>  —— 该朝终局国名；同朝内改名只动这一项。
///
/// 朝界不再由继位流水派生：<c>DynastyEpochs</c> 只把这个表转成 UI 用的索引区间。
/// 旧档按 <see cref="inferred"/> 标记迁移推导出来的条目。
/// </summary>
internal sealed class DynastyRecord
{
    public int index;                       // 朝次，1 起，落盘（不靠列表序）
    public string realm = string.Empty;     // 国号：周 / 月 / 赵 / 玉门
    public string firstName = string.Empty; // 该朝起始国名
    public string lastName = string.Empty;  // 该朝终局国名（同朝改名时与起始名不同）
    public long founderId = -1L;            // 太祖 actor id；不可考 -1
    public string founderName = string.Empty;
    public int foundedYear = -1;            // 元年；-1 = 不可考
    public int endedYear = -1;              // 终年；-1 = 本朝（或未终）
    // "" 存续 / Removed 国除 / Usurped 被篡 / DynastyFall 被取代（宪法 10.8.10，v1.34）
    public string endKind = string.Empty;
    public string foundingCause = string.Empty;
    public string endedByName = string.Empty;
    public string endedNextRealm = string.Empty;
    public string houseSurname = string.Empty; // 王室姓氏（朝代名的姓）；旧档不回填，空则只显示国号
    public bool inferred;                   // 旧档迁移推导
    public DynastyPhaseRecord phaseState; // v37：阶段由领域层计算，账本只保存。
    public List<TempleDecree> templeDecrees = new List<TempleDecree>();
    public List<TempleMeritDecree> templeMeritDecrees = new List<TempleMeritDecree>();
    public List<LingyanDecree> lingyanDecrees = new List<LingyanDecree>();
    public List<LingyanHonorRecord> lingyanHonors = new List<LingyanHonorRecord>();
    public List<LegacyMeritSnapshot> legacyMeritSnapshots = new List<LegacyMeritSnapshot>();
}

/// <summary>
/// v11 及更早档里的 pastPolities 条目。只用于迁移读入，不参与运行时判断。
/// </summary>
internal sealed class LegacyPolity
{
    public string name = string.Empty;
    public string realm = string.Empty;
    public int foundedYear = -1;
    public int endedYear = -1;
    public string lastKingName = string.Empty;
}

/// <summary>
/// 一朝在本国账本里的只读视图（v12）。由 <see cref="CountryRecord.dynasties"/> 摊平而来，
/// UI 与报告只认这一种形状：不再各自拼「本朝字段还是前朝字段」。
/// <see cref="index"/> 自 1 起，最后一个恒为本朝（<see cref="current"/>）。
/// </summary>
internal sealed class PolityView
{
    public long kingdomId = -1L;
    public int index = 1;
    public bool current;
    public string name = string.Empty;          // 终局国名
    public string firstName = string.Empty;     // 起始国名（一朝多名时与 name 不同）
    public string realm = string.Empty;         // 国号
    public string houseSurname = string.Empty;  // 王室姓氏
    public string dynastyName = string.Empty;   // 朝代名：刘氏汉国（旧档无姓时等于国号）
    public long founderId = -1L;
    public string founderName = string.Empty;   // 太祖
    public RestorationAccession restoration;
    public int foundedYear = -1;
    public int firstSeenYear = -1;   // 起年不可考时的下限（国家层面的始见年）
    public int endedYear = -1;
    public bool endedKnown;
    public string endKind = string.Empty;
    public string foundingCause = string.Empty;
    public string prevPolityRealm = string.Empty;
    public string endedByName = string.Empty;
    public string endedNextRealm = string.Empty;
    public string endCause = string.Empty;
    public long endRelatedKingdomId = -1L;
    public string endRelatedKingdomName = string.Empty;
    public string lastKingName = string.Empty;
    public bool derived;
}

/// <summary>
/// 一条国家级事件。id 全局自增并落盘；重复投递按幂等键去重，不靠调用方自觉。
/// 只记结构事实，note 只放发生当时写死的短句。
/// </summary>
internal sealed class CountryEvent
{
    public int id;
    // v25：改朝事件所属的稳定朝次；旧档失载为 -1，不按同年顺序猜配。
    public int dynastyIndex = -1;
    public long imperialClaimantId = -1L, imperialClaimantReignId = -1L;
    public int year;
    public string kind = string.Empty;
    public long kingdomId = -1L;
    public long relatedKingdomId = -1L;           // 分裂/转属对方；无则 -1
    public string relatedKingdomName = string.Empty; // v13：现场对方国名，旧档留空
    public long cityId = -1L;                     // 城池事件；无则 -1
    public string cityName = string.Empty;        // 发生时城名快照
    public string oldName = string.Empty;         // 改名事件旧名
    public string newName = string.Empty;         // 改名新名 / 事件发生时国名
    public string note = string.Empty;
    public string removalEvidence = string.Empty;
    public long coupAttemptId = -1L;
    public int cityTransferId = -1;
    public long warId = -1L;
    public bool? cityWasCapital;
    public string cityTransferKind = string.Empty;
    public long capturingKingdomId = -1L;
    public string capturingKingdomName = string.Empty;
    public long recoveredByKingdomId = -1L;
    public bool? recoveredFormerCapital;
}

internal static class CityTransferKind
{
    internal const string Capture = "Capture";
    internal const string Rebellion = "Rebellion";
    internal const string Transfer = "Transfer";
    internal const string Destroyed = "Destroyed";
}

internal static class CountryEventKind
{
    public const string ImperialClaimed = "ImperialClaimed";
    public const string ImperialHonorGranted = "ImperialHonorGranted";
    public const string ImperialWarStarted = "ImperialWarStarted";
    public const string ImperialWarWon = "ImperialWarWon";
    public const string ImperialLostMandate = "ImperialLostMandate";
    public const string ImperialRestoredMandate = "ImperialRestoredMandate";
    public const string ImperialDethroned = "ImperialDethroned";
    public const string Founded = "Founded";
    public const string Renamed = "Renamed";
    public const string HeavenlyRealm = "HeavenlyRealm";
    public const string DynastyChanged = "DynastyChanged";
    public const string CoupWithinDynasty = AccessionKinds.CoupWithinDynasty;
    public const string PartitionDissolved = "PartitionDissolved";

    /// <summary>篡位：本国领主以臣夺君，换太祖换朝代、国号与国家不变（宪法 10.8.10，v1.34）。</summary>
    public const string Usurped = "Usurped";

    /// <summary>和平并入：无城主可摄政时，城市转归邻国、本国按无地注销（宪法 5.5.5，v1.35）。</summary>
    public const string Annexed = "Annexed";
    public const string SplitFrom = "SplitFrom";
    public const string SplitOff = "SplitOff";
    public const string CityLost = "CityLost";
    public const string CityTaken = "CityTaken";
    public const string Ended = "Ended";
    public const string RestorationClaimed = "RestorationClaimed";
    public const string RestorationConfirmed = "RestorationConfirmed";
    public const string RestorationFailed = "RestorationFailed";
    public const string RestorationWithdrawn = "RestorationWithdrawn";
    public const string RestorationPeace = "RestorationPeace";
    // Note 的幂等键不含正文：同国、同年、同名的两条摘要会被视为同一条。
    // 需要同年多条时，把区分信息放进 newName，或使用不同 kind。
    public const string Note = "Note";
    public const string CivilUprising = "CivilUprising";
    public const string CivilUprisingOutcome = "CivilUprisingOutcome";
}

internal static class CountryRemovalCause
{
    public const string Conquered = "Conquered";
    public const string Annexed = "Annexed";
    public const string RestorationUnion = "RestorationUnion";
    public const string Partitioned = "Partitioned";
    public const string Disaster = "Disaster";
    public const string Unknown = "Unknown";
}

internal static class CountryEndKind
{
    public const string Removed = "Removed";

    /// <summary>前朝之亡：改朝换代，国家（Kingdom）不亡，本朝另起元年（D109）。</summary>
    public const string DynastyFall = "DynastyFall";

    /// <summary>朝代被篡：同样只亡本朝，国号与国家都不变（宪法 10.8.10，v1.34）。</summary>
    public const string Usurped = "Usurped";
}

/// <summary>
/// 一任君位怎么结束（<see cref="ReignRecord.endKind"/>）的词汇表。
///
/// 这套词与国家档案那套（<see cref="CountryEndKind"/>）不是一回事：国家档案说「这个国怎么没了」，
/// 这里说「这一任怎么没了」。两者只因国亡同时收场而共用一次写入——
/// 国家记 <see cref="CountryEndKind.Removed"/>，同一时刻这一任记 <c>CountryEnded</c>。
/// 写入与判读都从这里取，别再散裸字符串（2026-11-21 审查 S9：6 文件、13 处各写各的）。
/// </summary>
internal static class ReignEndKind
{
    public const string Deposed = "Deposed";
    public const string Abdicated = "Abdicated";
    public const string Replaced = "Replaced";
    public const string Death = "Death";
    public const string CountryEnded = "CountryEnded";
    public const string Unknown = "Unknown";

    /// <summary>君位随国终：国除，或改朝（前朝最后一任）。判读一律走这里，不要再手写两条 ||。</summary>
    public static bool IsCountryEnd(string pKind)
    {
        return pKind == CountryEnded || pKind == CountryEndKind.DynastyFall;
    }
}

/// <summary>
/// 一场战争的结构化事实（v10，D107）：开战记战名、发动者、双方与参与者；
/// 收场补结束年、胜负、双方阵亡。事件流（<see cref="ReignEvent"/>）只负责叙述，
/// 逐战摘要以本表为唯一事实源；不随 <c>MAX_RECORDS</c> 裁剪。
/// </summary>
internal sealed class WarRecord
{
    public long id = -1L;                         // War.data.id
    public string name = string.Empty;            // War.data.name（WarNamePatch）
    public string warType = string.Empty;         // War.data.war_type
    public bool totalWar;
    public int startYear = -1;                    // -1 = 起年失载（开战前未挂上钩子）
    public int endYear = -1;                      // -1 = 未结
    public bool ended;
    public bool startUnknown;
    public long mergedIntoWarId = -1L;
    public string mergedIntoWarName = string.Empty;
    public List<WarCityFinalOwner> finalCityOwners;
    public long attackerKingdomId = -1L;          // main attacker
    public long defenderKingdomId = -1L;          // main defender
    public string attackerName = string.Empty;
    public string defenderName = string.Empty;
    public long starterActorId = -1L;             // 发动者（WarData.started_by_*）
    public string starterActorName = string.Empty;
    public long starterKingdomId = -1L;
    public string starterKingdomName = string.Empty;
    public int winner = -1;                       // WarWinner；-1 = 未知
    public int deadAttackers;
    public int deadDefenders;
    public List<long> attackerIds = new List<long>();
    public List<long> defenderIds = new List<long>();
    public List<WarParticipantRecord> participants = new List<WarParticipantRecord>();

    /// <summary>
    /// 按国取参战记录。列表本身与元素都可能为空（旧档、以及 Load 时的 NormalizeWar
    /// 只保证列表非 null），统一在这里挡一次；调用方不要再自己写 `Find` 谓词。
    /// </summary>
    public WarParticipantRecord ParticipantOf(long pKingdomId)
    {
        if (participants == null) return null;
        for (int i = 0; i < participants.Count; i++)
        {
            WarParticipantRecord item = participants[i];
            if (item != null && item.kingdomId == pKingdomId) return item;
        }
        return null;
    }

    // ── 两侧国势（v17，宪法 10.8.17）：开战与结案各采一次，按阵营合计。
    // 兵力记人、城记座、疆记格；-1 = 失载（旧档、或该侧有国已亡读不到），绝不写 0 冒充。
    // 结案只用来算增减（末值 − 初值），成文不重复实况值。
    public int attackerStartCities = -1;
    public int attackerStartLand = -1;
    public int attackerStartTroops = -1;
    public int defenderStartCities = -1;
    public int defenderStartLand = -1;
    public int defenderStartTroops = -1;
    public int attackerEndCities = -1;
    public int attackerEndLand = -1;
    public int attackerEndTroops = -1;
    public int defenderEndCities = -1;
    public int defenderEndLand = -1;
    public int defenderEndTroops = -1;

    // ── 陷都（v17，宪法 10.8.17）：本役中该方都城被对方攻取，记都名。
    // 事句里点名「都城X陷」，不带数字、不另起一条；空串 = 本役没有陷都。
    public string attackerCapitalLost = string.Empty;
    public string defenderCapitalLost = string.Empty;
}

internal sealed class WarCityFinalOwner
{
    public long cityId;
    public string cityName;
    public long kingdomId;
    public string kingdomName;
}

internal sealed class WarParticipantRecord
{
    public long kingdomId = -1L;
    public long reignId = -1L;
    public long actorId = -1L;
    public int stance = ReignTitling.STANCE_UNKNOWN;
    public int joinedYear = -1;
    public int endYear = -1;
    public int outcome = -1;
    public bool settled;
    public bool credited;
    public bool outcomeFromWarWinner;
    public bool leftBeforeWarEnd;
    public bool? capitalLost;
    public string source = string.Empty;
    public string kingdomName = string.Empty;
    public string endKingdomName = string.Empty;
    public long peaceOpponentId = -1L;
    public string peaceOpponentName = string.Empty;
    // 原版只有阵营合计，不冒充本国阵亡；新事实不累计到 ReignRecord.deadOurs/deadTheirs。
    public int deadOurs = -1;
    public int deadTheirs = -1;
}

/// <summary>谱系节点的落盘格式。刻意不和 KinNode 共用，避免 Newtonsoft 渗进纯逻辑层。</summary>
internal sealed class KinNodeDto
{
    public long id = 0L;
    public long father = -1L;
    public long mother = -1L;
    public long parent1 = -1L;
    public long parent2 = -1L;
    // v7 起补记发妻/发夫与最后一任伴侣；旧档缺字段时保持 -1，不猜。
    public long partner = -1L;
    public long lastPartner = -1L;
    public int birthEvidenceVersion = 0;
    public long fatherPrimaryPartnerAtBirth = -1L;
    public long motherPrimaryPartnerAtBirth = -1L;
    public int fatherBirthOrder = 0;
    public int motherBirthOrder = 0;
    public bool female = false;
    public int birth = 0;
    public int generation = 0;
    public string name = null;
    public bool alive = true;
    public int deathYear = KinNode.UNKNOWN_BIRTH;
}

/// <summary>出生时固化的法理上下文。死者也要保留，否则继承时无法证明其属于哪条合法线。</summary>
internal sealed class LineageContextDto
{
    public long actorId = 0L;
    public int gender = 0;
    public int descent = 0;
    public int clanLine = 0;
    public long lineParentId = -1L;
    public int evidenceVersion = 0;
}

internal sealed class LedgerFileDto
{
    // v12：CountryRecord 用 dynasties（朝表）取代 pastPolities 与七个顶层字段（D111）。
    //       v11 及更早旧档读入时由 legacy 承接字段接住，迁移一次折成朝表；
    //       pastPolities[i].name 存的是下一朝国名，迁移按 nameHistory 一一定名纠正。
    // v11：CountryRecord 增加已终政体表 pastPolities（D109）。v10 及更早旧档缺该表时按空表读入，
    //       读档后按 accessionKind 证据推导补一轮（只补结构，不改既有字段）。
    // v10：新增逐战事实 wars（D107）。v9 及更早旧档缺 wars 时按空表读入，
    //      国史战事回退旧事件平铺，不按旧文本反推战名/发动者。
    // v9：新增国家档案 countries 与国家级事件 countryEvents（D103）。
    // v8 及更早的旧档缺这两个集合时按空表读入，不对旧国补猜建国/终结事实。
    // v8：ReignRecord 增加死亡事实与定谥冻结（deathActorId/deathYear/deathAge/deathCity/
    // deathCause/deathNarrative/posthumousFinalized）。v7 旧档缺这些字段时按字段初始化值读入，
    // 也就是「没有死亡记录、没冻结过谥号」，不会把旧档误判成「已定谥」。
    // v17：ReignRecord 增国势五项（reignLand/reignTroops/reignCapital 与 end*），
    //      WarRecord 增两侧国势（attackerStart*/defenderStart*/…End*）。
    //      旧档缺这些字段时按字段初始化值读入（-1 / 空串 = 失载），不按 0 补。
    public int version = LineageLedger.FILE_VERSION;
    public int lastOrthodoxWarEndYear = -1;
    public long nextReignId = 1L;
    public long nextCoupAttemptId = 1L;
    public List<CoupAttempt> coupAttempts = new List<CoupAttempt>();
    public long nextMilitarySuccessionId = 1;
    public List<MilitarySuccessionCase> militarySuccessions = new List<MilitarySuccessionCase>();
    public List<LocalRevoltCrisisRecord> localRevoltCrises;
    public List<VeteranRecord> veterans = new List<VeteranRecord>();
    public List<ArmyRecord> armies;
    public List<DeathAffiliationRecord> deathAffiliations;
    public List<WarLoyaltyWar> warLoyaltyWars = new List<WarLoyaltyWar>();
    public List<WarLoyaltyRound> warLoyaltyRounds = new List<WarLoyaltyRound>();
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<long, KinNodeDto> nodes;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public GenealogyNodeBlocks nodeBlocks;
    public Dictionary<long, LineageContextDto> contexts = new Dictionary<long, LineageContextDto>();
    public List<KingdomLedger> kingdoms = new List<KingdomLedger>();
    public List<LedgerEvent> clanEvents = new List<LedgerEvent>();
    public List<CountryRecord> countries = new List<CountryRecord>();
    public List<RestorationMandate> restorationMandates = null;
    public List<RestorationMandateStage> restorationMandateStages = null;
    public List<RestorationUnionTransaction> restorationUnions;
    public List<CountryEvent> countryEvents = new List<CountryEvent>();
    public List<WarRecord> wars = new List<WarRecord>();
    public List<BiographyTraitObservation> biographyTraits = new List<BiographyTraitObservation>();
    // v15：氏族档案与族际关系（D151）。旧档缺这两个集合时按空表读入，
    // 首次观测只写始见年，不反推立族年/始祖。
    public List<ClanRecord> clans = new List<ClanRecord>();
    public List<ClanTie> clanTies = new List<ClanTie>();
    // v16：历史事实层（D177）。lordships = 每一任城主，reignFacts = 每一任国王；
    // 两者只增不裁，正文层（records / ledgerEvents / clanEvents）仍按窗口保留。
    // 旧档缺这两个集合时按空表读入，装载后从现存正文与城市流水各补种一次。
    public List<LordshipRecord> lordships = new List<LordshipRecord>();
    public List<ReignFact> reignFacts = new List<ReignFact>();
    public long nextGeneralshipId = 1L;
    public List<GeneralshipRecord> generalships = new List<GeneralshipRecord>();
    public List<ClanCareerFact> clanCareerFacts = new List<ClanCareerFact>();
    // v41：太守/都尉主动致仕事实。旧档缺字段按空表读入，不从死亡或免职推断。
    public List<OfficeRetirementRecord> officeRetirements = new List<OfficeRetirementRecord>();
    // v26：文武累计功绩模型与凌烟阁独立敕定（D218 / 宪法 10.12–10.13）。旧档缺字段按空表/哨兵读入。
    public int meritTrackingStartYear = -1;
    public long nextSiegeId = 1L;
    public List<CityMeritState> cityMeritStates = new List<CityMeritState>();
    public List<CivilMeritEntry> civilMeritEntries = new List<CivilMeritEntry>();
    public List<SiegeCreditRecord> siegeCredits = new List<SiegeCreditRecord>();
    public List<string> siegeDedupeKeys = new List<string>();
    public List<long> strictKillVictimIds = new List<long>();
    // v30：采集问题只存有界摘要；缺字段＝未保存新健康证据，不能反推完整。
    public List<MeritCollectionIssue> meritCollectionIssues = new List<MeritCollectionIssue>();
    // v85/86：书目流传、晋授与守功事实。旧档缺表按空档恢复。
    public BookArchive29 books29 = null;
    public HonorArchive29 honors29 = null;
    public PeerageArchive29 peerages29 = null;
    public List<HouseAdoptionRecord> adoptions = null;
}

/// <summary>
/// 世界共用的人员谱系档案与王朝传承账本。
///
/// 三个东西：
///   1. 谱系节点表（按 actor id 去重）—— 出生、建族、世界就绪及销毁前采集，
///      保存真实父母槽与生命状态；氏族图按始祖后代闭包读取，亲等判定仍限制追溯深度。
///   2. 每个王国的继位流水 —— 年份、前任、继任、关系、判定依据。
///   3. 国家档案与国家级事件流水（v9）—— 按 kingdomId 保留国名沿革、分裂关系与
///      终结事实，独立于继位/法统流水，不随 400 条上限裁剪。
///
/// 落盘：正式账本 = 存档同目录的 cn_lineage_ledger.json，只在存档成功后（after_save_world）写；
/// 运行期 Flush 只写 persistentDataPath 下的诊断快照，绝不写存档目录——否则读回更早的存档槽时，
/// 账本会停在更晚的年份（Fix1，T-20261112-001）。
/// 不写进王国 data，是因为谱系表是跨王国共用的，塞进某一个王国会重复几百份。
/// </summary>
internal static partial class LineageLedger
{
    public const string FILE_NAME = "cn_lineage_ledger.json";

    /// <summary>
    /// 上一代正式档的备份后缀。每次成功写盘前把旧正档复制成这份副本，
    /// 写盘中途失败时据它还原；同槽同时只保留一代。
    /// </summary>
    public const string BACKUP_SUFFIX = ".bak";

    /// <summary>诊断快照的落点：persistentDataPath 下独立目录，与任何存档目录彻底分开。</summary>
    private const string DIAGNOSTIC_ROOT_NAME = "ChineseName";
    private const string DIAGNOSTIC_FOLDER_NAME = "diag-ledger";

    /// <summary>诊断快照文件名。Load 不读它，只读存档目录的 <see cref="FILE_NAME"/>。</summary>
    internal const string DIAGNOSTIC_FILE_NAME = "cn_lineage_ledger.diag.json";

    /// <summary>心跳文件名：几十字节的计数快照，与完整诊断快照同目录。</summary>
    internal const string DIAGNOSTIC_STATUS_NAME = "cn_lineage_ledger.status.json";

    /// <summary>
    /// 落盘格式版本。v12 是结构替换（countries[].dynasties 取代 pastPolities 与七个顶层字段），
    /// 不向下兼容：旧版模组读 v12 会丢朝表。旧档由 v12 的 legacy 承接字段读入后迁移。
    /// v14：ReignEvent.tag + ReignRecord 个人层（kills/loot/level/traitMask）。旧档不迁移，载入重算。
    /// v14 同版内：LedgerEvent 新增 wars（旧档按 0 读）；roll 退役为旧档只读字段，新事件固定 -1f。
    /// 两者都向后兼容，不升版本号。
    /// v15：新增氏族档案 clans 与族际关系 clanTies（D151）。旧档缺这两个集合时按空表读入，
    ///      不对旧族补猜立族年/始祖，首次观测只写始见年。
    /// v16：新增历史事实层 lordships（每一任城主）与 reignFacts（每一任国王），只增不裁；
    ///      KingdomLedger.nextSeq 让任次序号写入即定值、裁剪不重排。旧档按空表读入后补种一次，
    ///      更早已被裁掉的任期补不回来（下限口径，见宪法 11.35）。
    /// v18：朝表新增 houseSurname（王室姓氏，朝代名的姓）与 Usurped 终局类别；即位性质新增
    ///      AccessionKinds.Usurped。旧档缺 houseSurname 按空串读入、不回填，朝代名退化成国号；
    ///      缺 Usurped 的旧档篡位仍是 DynastyFounded/DynastyFall，不重写历史（宪法 11.38）。
    /// v19：国家级新增 origin / originKingdomId（立国来源，CountryOrigins）与 CountryEventKind.Annexed。
    ///      只增不改语义：旧档 origin 按空串读入＝来源失载，不回填、不推断；入档字符串沿用英文字面量。
    /// v20：账本结构整理（与帝制无关的上一版）。
    /// v21：帝制（宪法 5.8）——CountryRecord 增 regime / imperialSinceYear / imperialLostYear /
    ///      imperialWarWith / imperialWarId / imperialCooldownUntil / lostMandate；
    ///      ClanRecord 增 imperialReigns。旧档 regime 缺省 0＝王，不追认历史帝号（5.8.9）。
    /// v22：兽害细分（D213）——ReignRecord 增 deathFoe / deathFoeId。档位仍是「兽害」，
    ///      两项只决定正文用词与死因短词。旧档读入为空串，旧句不改写；新死亡才有细分。
    /// </summary>
    // v37：主动谋位案件、国家排期与稳定朝次阶段；v36及更早无证不补造。
    // v67/68: 地方危机轮与城市倒戈事务。旧账仅给仍在途的普通地方案补封额轮。
    // v79/80：氏族档案保存本支立族城号与原名。
    // v81/82：真实新授和成书事件、都尉连续任职的原始任段号。
    // v85/86：书目流传与文武授荣。
    // v89/90：正式立嗣独立存证，出生图仍按原格式保存。
    // v91/92：分宗时先安家的妻儿和待团聚的目的城。
    public const int FILE_VERSION = 91;
    internal const int PACKED_FILE_VERSION = 92;
    internal static bool IsPackedVersion(int version) =>
        version == 50 || version == 52 || version == 54 || version == 56 || version == 58 || version == 60 ||
        version == 62 || version == 64 || version == 66 || version == 68 || version == 70 || version == 72 ||
        version == 74 || version == 76 || version == 78 || version == 80 || version == 82 || version == 84 ||
        version == 86 || version == 88 || version == 90 || version == PACKED_FILE_VERSION;

    internal static int LastOrthodoxWarEndYear { get; private set; } = -1;

    internal static void RecordOrthodoxWarEnd(int year)
    {
        if (!WorldReady || ReadOnly || year <= LastOrthodoxWarEndYear) return;
        LastOrthodoxWarEndYear = year;
        RequestChronicleFlush();
    }

    /// <summary>
    /// 每个王国最多保留多少条继位记录。2026-11-13 由 400 提到 800（D161）：玩家明确要求
    /// 「上限拉高，性能靠机制兜住」；800 任按每任 5 年算可覆盖 4000 年同国不换朝。
    /// </summary>
    private const int MAX_RECORDS = 800;

    /// <summary>
    /// 每个王国的法统事件（即位、改朝、绝嗣、裂国等）保留上限。
    /// 2026-11-11 由 400 提到 2000（D143）；2026-11-13 由 2000 提到 4000（D161，理由同上）。
    /// 单条约 180 字符，4000 条最坏约 720 KB/国。
    /// </summary>
    internal const int MAX_LEDGER_EVENTS = 4000;

    /// <summary>
    /// 宗族事件（不挂王国、世界共用）的保留上限。2026-11-13 由 800 提到 4000（D161）：
    /// 空位诊断（ChiefVacant）与 ChiefAccession 共用这条流水，800 条在千年级长局里会被
    /// 分家/即位挤满，早期宗子记录被裁掉。单条约 120 字符，4000 条约 480 KB。
    /// 流水本身没有 UI 读取，写盘代价由自适应节流控制（见 NextDiagnosticInterval）。
    /// </summary>
    private const int MAX_CLAN_EVENTS = 4000;

    // 族际关系（clanTies）自 v16 起不设上限（D177）：一桩跨族婚姻一条、约 90 字节，
    // 千人族约 300 条；上限只决定主文件常驻多少，不决定记住多少，所以这一层不再裁。
    // 检索走 _clanTieKeys 去重，读取面只有亲家档案与国史，没有逐帧扫描。

    /// <summary>加冕时向上拍几代祖先。5 代够判到「五服」（同高祖的族兄弟）。</summary>
    public const int CAPTURE_DEPTH = KinshipRules.DEFAULT_DEPTH;

    private static GenealogyBlockCache _genealogyBlocks = new GenealogyBlockCache();
    private static KinGraph _graph = CreateLedgerGraph();
    private static Dictionary<long, LineageContext> _contexts = new Dictionary<long, LineageContext>();
    private static Dictionary<long, KingdomLedger> _kingdoms = new Dictionary<long, KingdomLedger>();
    // 全图已定谥的末字计数：R7 跨朝去重按此取最稀用的字。定谥即失效，下次按需现扫（D172）。
    private static PosthumousGlobalUsage _titleUsage;
    private static List<LedgerEvent> _clanEvents = new List<LedgerEvent>();
    // 国家档案独立于继位流水：不随 MAX_RECORDS / MAX_LEDGER_EVENTS 裁剪（D103/h）。
    private static Dictionary<long, CountryRecord> _countries = new Dictionary<long, CountryRecord>();
    private static List<CountryEvent> _countryEvents = new List<CountryEvent>();
    // 按国的国家事件索引（S16）：世界全史逐国取事件，线性扫全表会变成 O(国数×事件数)。
    private static Dictionary<long, List<CountryEvent>> _countryEventsByKingdom =
        new Dictionary<long, List<CountryEvent>>();
    private static readonly IReadOnlyList<CountryEvent> NoCountryEvents = new List<CountryEvent>();
    private static HashSet<CountryEventKey> _countryEventKeys = new HashSet<CountryEventKey>();
    private static readonly Dictionary<long, CountryEvent> LatestCityTransfers = new Dictionary<long, CountryEvent>();
    private static readonly Dictionary<(long city, long owner), CountryEvent> RecentCityLosses =
        new Dictionary<(long city, long owner), CountryEvent>();
    private static readonly Dictionary<long, List<CountryEvent>> WarCityTransfers = new Dictionary<long, List<CountryEvent>>();
    // 逐战事实独立于继位流水：不随 MAX_RECORDS 裁剪（D107）。
    private static List<WarRecord> _wars = new List<WarRecord>();
    private static readonly Dictionary<long, WarRecord> _warById = new Dictionary<long, WarRecord>();
    // 氏族档案独立于宗族事件流水：不随 MAX_CLAN_EVENTS 裁剪（D151）。
    private static Dictionary<long, ClanRecord> _clans = new Dictionary<long, ClanRecord>();
    private static List<ClanTie> _clanTies = new List<ClanTie>();
    // 同一条婚姻/分家只落一条：按（种类, 两族, 两人, 年）去重。
    private static HashSet<string> _clanTieKeys = new HashSet<string>();

    // ── L0 事实层（v16 / D177）：即位与城主就任各一条，永不裁剪 ──
    private static List<ReignFact> _reignFacts = new List<ReignFact>();
    private static List<LordshipRecord> _lordships = new List<LordshipRecord>();
    private static readonly Dictionary<long, List<LordshipRecord>> LordshipsByCity = new();
    private static readonly Dictionary<long, List<LordshipRecord>> LordshipsByClan = new();
    // 去重键：reignId 全球唯一；城主按（城, 人, 年）——同一人复任是不同年的事实。
    private static readonly Dictionary<long, long> RulerByReign = new Dictionary<long, long>();
    private static readonly HashSet<string> LegacyReignKeys = new HashSet<string>();
    private static HashSet<string> _lordshipKeys = new HashSet<string>();
    private static readonly Dictionary<(long CityId, long ActorId, long KingdomId), LordshipRecord>
        LordshipAppointments = new Dictionary<(long, long, long), LordshipRecord>();
    // 城+人：用来挡「同一城同一人的无年份补种」重复。
    private static HashSet<string> _lordshipSites = new HashSet<string>();
    // 谱面统计按人直读，避免每次刷新重扫全表。
    private static Dictionary<long, int> _reignsByActor = new Dictionary<long, int>();
    private static Dictionary<long, List<string>> _lordCitiesByActor = new Dictionary<long, List<string>>();
    // 旧档的城主流水只能从现存城市补种一次；同一世界不重复补（否则每次载入都翻倍）。
    private static bool _lordshipsSeeded;
    // 事实层版本号：新就任一条就 +1，供 UI 判断聚合缓存是否需要重算。
    private static int _historyRevision;
    private static int _nextCountryEventId = 1;
    private static long _nextReignId = 1L;
    private static readonly Dictionary<long, List<HistoricalReign>> _actorReigns = new Dictionary<long, List<HistoricalReign>>();
    private sealed class HistoricalReign
    {
        public long kingdomId;
        public ReignRecord record;
    }
    // 政体断代迁移一次读档只跑一遍（D109）：旧档按证据补前朝，不重复补。
    private static bool _dynastiesMigrated;
    private static string _folder;
    private static bool _world_ready = true;

    /// <summary>
    /// 读到比本版更高的 <see cref="PACKED_FILE_VERSION"/> 时记下那个版本，进入只读态：
    /// 不装载任何内容、不允许 Save 覆盖，保全原文件等新版模组读回。
    /// 0 表示读到的是本版或更低版本（可正常读写）。
    /// </summary>
    private static int _foreign_version;

    /// <summary>
    /// 上一次 Load 是否把原文件当作坏档隔离。隔离后同样进入只读态，
    /// 避免下一次存档把可人工抢救的文件覆盖掉。
    /// </summary>
    private static bool _load_quarantined;

    /// <summary>读到更高版本时载入的版本号；供日志/导出只读展示。</summary>
    public static int ForeignVersion { get { return _foreign_version; } }

    /// <summary>当前是否处于只读态（读到更高版本，或上次读档隔离了坏档）。</summary>
    public static bool ReadOnly { get { return _foreign_version > 0 || _load_quarantined; } }

    private static string _pendingOrigin = string.Empty;
    private static long _pendingOriginKingdomId = -1L;

    /// <summary>
    /// 声明「下一次建国」的来源（v19，CountryOrigins）。调用方必须在进入原版建国之前设好，
    /// RecordCountryFounded 消费一次后即清空；传空等于不声明，由缺省规则决定。
    /// </summary>
    public static void SetPendingOrigin(string pOrigin, long pKingdomId = -1L)
    {
        _pendingOrigin = pOrigin ?? string.Empty;
        _pendingOriginKingdomId = pKingdomId;
    }

    /// <summary>只在尚无来源上下文时补一个（调用方已有更具体的来源时不覆盖）。</summary>
    public static void EnsurePendingOrigin(string pOrigin, long pKingdomId = -1L)
    {
        if (!string.IsNullOrEmpty(_pendingOrigin)) return;
        SetPendingOrigin(pOrigin, pKingdomId);
    }

    public static void ClearPendingOrigin()
    {
        _pendingOrigin = string.Empty;
        _pendingOriginKingdomId = -1L;
    }

    private static string TakePendingOrigin(out long pKingdomId)
    {
        string origin = _pendingOrigin;
        pKingdomId = _pendingOriginKingdomId;
        _pendingOrigin = string.Empty;
        _pendingOriginKingdomId = -1L;
        return origin;
    }

    /// <summary>
    /// 朝代姓氏的唯一实现：族姓优先；即位发生在立族之前时回退本人的姓。建国钩子与账本都走这里，
    /// SuccessionEffects.SurnameOf 只做转发（ledger-sim 不链接 SuccessionEffects，故实现在账本侧）。
    /// </summary>
    public static string ResolveHouseSurname(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return string.Empty;
        if (pActor.clan != null && pActor.clan.data != null)
        {
            pActor.clan.data.get(DataS.clan_surname, out string clan_surname, string.Empty);
            if (!string.IsNullOrEmpty(clan_surname)) return clan_surname;
        }
        pActor.data.get(DataS.family_name, out string own, string.Empty);
        return own ?? string.Empty;
    }

    /// <summary>
    /// 编年落盘的最小间隔。WorldLog 的 city_new 一类播报几秒就有一条，而账本长局能到十几 MB，
    /// 每条都整本重写会卡帧；这里合并成「最多每 1.5 秒写一次」起步。窗口内的事件不会丢——
    /// 仍在内存里，等到下一次 Flush（写诊断快照）或 Save（写正式档）一并落盘。
    /// 实际间隔按上次写盘耗时自适应放大（<see cref="NextDiagnosticInterval"/>），
    /// 账本越大写得越稀，写盘占比封顶在 5%（D161）。
    /// </summary>
    private const int CHRONICLE_FLUSH_INTERVAL_MS = DiagnosticPacing.MinIntervalMs;


    /// <summary>心跳文件的最小间隔：拖动/加速时每帧都可能触发播报，没必要每次都写。</summary>
    private const int STATUS_HEARTBEAT_INTERVAL_MS = 500;

    /// <summary>
    /// 自动诊断快照总开关：**默认关**。整份快照（长局 6.5MB）序列化 + 写盘实测 150–550ms，
    /// 是纯观测产物，也没有任何自动化消费方（反馈收集只收存档槽里的 cn_lineage_ledger.json），
    /// 开着等于白付约 5% 的帧时间与每年数百 MB 的磁盘写入。排障要看活账本时把它置 true 再重启游戏；
    /// 显式 Flush()（用例、手工导出）不受此开关影响。Reset 不复位：读档不该关掉排障开关。
    /// 用字段而不是 const：const false 会让 FlushPending 的后半段被编译器判成 CS0162（不可达）。
    /// </summary>
    internal static bool AutoDiagnosticSnapshot;

    private static int _lastChronicleFlush;
    private static bool _chroniclePending;
    private static bool _diagnostic_error_logged;
    private static bool _status_error_logged;
    private static int _diagnostic_cost_ms;
    private static int _diagnostic_interval_ms = CHRONICLE_FLUSH_INTERVAL_MS;
    private static int _lastStatusTick;

    public static KinGraph Graph { get { return _graph; } }

    internal static string PersonDisplayName(long pActorId, string pRecordedName)
    {
        return _graph.TryGet(pActorId, out KinNode node) && !string.IsNullOrEmpty(node.name)
            ? node.name : pRecordedName ?? string.Empty;
    }

    internal static KinNode ReadLiveKinNode(Actor pActor) => ToNode(pActor);
    internal static ClanTie ReadRecordedClanTie(int pIndex) => _clanTies[pIndex];

    public static IReadOnlyDictionary<long, LineageContext> Contexts { get { return _contexts; } }

    public static string Folder { get { return _folder; } }

    // ------------------------------------------------------------ 生命周期

    public static void Reset()
    {
        _genealogyBlocks.Clear();
        ClearAdoptions();
        _graph = CreateLedgerGraph();
        _contexts = new Dictionary<long, LineageContext>();
        _kingdoms = new Dictionary<long, KingdomLedger>();
        _titleUsage = null;
        _clanEvents = new List<LedgerEvent>();
        _countries = new Dictionary<long, CountryRecord>();
        _countryEvents = new List<CountryEvent>();
        _countryEventsByKingdom = new Dictionary<long, List<CountryEvent>>();
        _countryEventKeys = new HashSet<CountryEventKey>();
        LatestCityTransfers.Clear();
        RecentCityLosses.Clear();
        WarCityTransfers.Clear();
        BiographyTraits.Clear();
        _wars = new List<WarRecord>();
        _warById.Clear();
        _clans = new Dictionary<long, ClanRecord>();
        _clanTies = new List<ClanTie>();
        _clanTieKeys = new HashSet<string>();
        _reignFacts = new List<ReignFact>();
        _lordships = new List<LordshipRecord>();
        LordshipsByCity.Clear();
        LordshipsByClan.Clear();
        RulerByReign.Clear();
        LegacyReignKeys.Clear();
        _lordshipKeys = new HashSet<string>();
        LordshipAppointments.Clear();
        _lordshipSites = new HashSet<string>();
        _reignsByActor = new Dictionary<long, int>();
        _lordCitiesByActor = new Dictionary<long, List<string>>();
        _lordshipsSeeded = false;
        ResetTempleGeneralships();
        ResetOfficeRetirements();
        ResetMeritAccumulation();
        ResetRestorationMandates();
        ResetRestorationUnions();
        ResetCoupState();
        ResetMilitarySuccessions();
        ResetLocalRevoltCrises();
        ResetVeterans();
        ResetArmyHistory();
        ResetDeathAffiliations();
        ClearWarLoyalty();
        _ethosObservedBooks = new System.Runtime.CompilerServices.ConditionalWeakTable<BookData, object>();
        _clanCareerFacts.Clear();
        RestoreBooks29(null);
        RestoreHonors29(null);
        RestorePeerages29(null);
        _historyRevision++;
        _nextCountryEventId = 1;
        _nextReignId = 1L;
        _actorReigns.Clear();
        _dynastiesMigrated = false;
        AccessionContextBridge.ResetWorld();
        ClearPendingOrigin();
        _folder = null;
        _world_ready = true;
        _lastChronicleFlush = 0;
        _chroniclePending = false;
        _diagnostic_cost_ms = 0;
        _diagnostic_interval_ms = CHRONICLE_FLUSH_INTERVAL_MS;
        _lastStatusTick = 0;
        _foreign_version = 0;
        LastOrthodoxWarEndYear = -1;
        _load_quarantined = false;
        ClanChiefArchive.Reset();
    }

    public static void BeginWorldChange()
    {
        _world_ready = false;
        AccessionContextBridge.ResetWorld();
        _meritObservationEpoch++;
        _activeSieges.Clear();
        _committingSiegeCities.Clear();
        _cityMeritBoundaries.Clear();
    }

    public static void FinishWorldChange()
    {
        _world_ready = true;
        CaptureLivingActors();
        // 旧档（v16 前）没有城主事实层：世界就绪后从现存城市补种一次。
        SeedLordshipsFromWorld();
        SeedGeneralshipsFromWorld();
        if (World.world != null && World.world.kingdoms != null)
            foreach (Kingdom kingdom in World.world.kingdoms.list) RecordImperialRuler(kingdom);
        if (!ReadOnly && ShouldPackGenealogy) _genealogyBlocks.Prime(_graph);
    }

    public static void Load(string pFolder)
    {
        Reset();

        string folder = NormalizeFolder(pFolder);
        if (string.IsNullOrEmpty(folder)) return;

        _folder = folder;
        // 宗子表是独立文件（D162）：主账本缺失/坏档时它仍然可读，反之亦然。
        ClanChiefArchive.Load(folder);
        string path = Path.Combine(folder, FILE_NAME);
        if (!File.Exists(path))
        {
            // 崩溃窗口的收口（章程不变量 1）：正档缺失但上一代备份还在，说明上次写盘
            // 死在「删了正档、还没改名」之间。用备份还原正档再读，别把一代历史白留。
            RestoreFromBackup(path);
            if (!File.Exists(path))
            {
                // 备份在但还原失败（被占用/权限）：保持只读，别让空账本落进这个槽。
                if (File.Exists(path + BACKUP_SUFFIX))
                {
                    _load_quarantined = true;
                    ModClass.LogWarning("传承账本正档缺失且备份还原失败，已进入只读态。");
                }
                else if (File.Exists(path + ".tmp"))
                {
                    _load_quarantined = true;
                    ModClass.LogWarning("传承账本正档与备份缺失，仅余未提交的临时文件，本次保持只读并保留该文件。");
                }
                return;
            }
        }

        // 1) 读文件失败不是坏档：可能是杀软/网络盘短时占用。保持只读，
        //    不让下一次存档用空内存覆盖原文件；不隔离，原文件一个字节都不动。
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception e)
        {
            _load_quarantined = true;
            ModClass.LogWarning("传承账本读取失败，已进入只读态（原文件未改动）：" + e.Message);
            return;
        }

        // 2) 版本闸前移：未来版本的结构可能与本版 DTO 不兼容，必须在反序列化前拒绝，
        //    否则一个类型变化就会先抛解析异常、把新版档当坏档隔离。
        int version;
        if (!TryReadVersion(text, out version))
        {
            QuarantineAndReadOnly(path, "传承账本缺少可识别的 version，按坏档处理");
            return;
        }
        if (version > PACKED_FILE_VERSION)
        {
            _foreign_version = version;
            ModClass.LogWarning("传承账本版本高于当前模组（档 v" + version + " > 本版 v" +
                PACKED_FILE_VERSION + "），已拒绝装载并保持只读；请用更新版本的模组读回此档。");
            return;
        }

        // 3) 反序列化：只有 JSON 结构错误才隔离，IO/迁移失败走只读分支。
        LedgerFileDto data;
        try
        {
            data = JsonConvert.DeserializeObject<LedgerFileDto>(text);
            if (data != null) ReadNodeLayout(data, version);
        }
        catch (Exception e)
        {
            if (IsPackedVersion(version))
            {
                _load_quarantined = true;
                ModClass.LogWarning("传承账本压缩谱系读取失败，已进入只读态（原文件保留）：" + e.Message);
                return;
            }
            QuarantineAndReadOnly(path, "传承账本解析失败：" + e.Message);
            return;
        }
        if (data == null)
        {
            QuarantineAndReadOnly(path, "传承账本为空壳，按坏档处理");
            return;
        }

        // 4) 装载与迁移失败保留原文件（它可能只是旧档/代码问题），但本轮必须只读。
        try
        {
            if (data.nodes != null)
            {
                foreach (KeyValuePair<long, KinNodeDto> pair in data.nodes)
                {
                    KinNodeDto dto = pair.Value;
                    if (dto == null) continue;
                    _graph.Set(new KinNode
                    {
                        id = dto.id,
                        father = dto.father,
                        mother = dto.mother,
                        parent1 = dto.parent1,
                        parent2 = dto.parent2,
                        partner = dto.partner,
                        lastPartner = dto.lastPartner,
                        birthEvidenceVersion = dto.birthEvidenceVersion,
                        fatherPrimaryPartnerAtBirth = dto.fatherPrimaryPartnerAtBirth,
                        motherPrimaryPartnerAtBirth = dto.motherPrimaryPartnerAtBirth,
                        fatherBirthOrder = dto.fatherBirthOrder,
                        motherBirthOrder = dto.motherBirthOrder,
                        female = dto.female,
                        birth = dto.birth,
                        generation = dto.generation,
                        name = dto.name,
                        alive = dto.alive,
                        deathYear = dto.deathYear
                    });
                }
            }

            if (data.contexts != null)
            {
                foreach (KeyValuePair<long, LineageContextDto> pair in data.contexts)
                {
                    LineageContextDto dto = pair.Value;
                    if (dto == null) continue;
                    LineageContext context = new LineageContext(dto.actorId, (GenderLaw)dto.gender,
                        (DescentLaw)dto.descent, (ClanLineLaw)dto.clanLine,
                        dto.lineParentId, dto.evidenceVersion);
                    if (context.Valid) _contexts[context.ActorId] = context;
                }
            }

            if (data.kingdoms != null)
            {
                foreach (KingdomLedger ledger in data.kingdoms)
                {
                    if (ledger == null || ledger.records == null) continue;
                    if (ledger.ledgerEvents == null) ledger.ledgerEvents = new List<LedgerEvent>();
                    _kingdoms[ledger.kingdomId] = ledger;
                }
            }

            // v6 旧档没有 clanEvents，保持空表即可。
            if (data.clanEvents != null) _clanEvents = data.clanEvents;

            // v9 旧档没有国家档案：保持空表，不按现存王国补猜建国年（D103/f）。
            if (data.countries != null)
            {
                foreach (CountryRecord record in data.countries)
                {
                    if (record == null || record.kingdomId < 0L) continue;
                    if (record.nameHistory == null) record.nameHistory = new List<string>();
                    if (record.dynasties == null) record.dynasties = new List<DynastyRecord>();
                    foreach (DynastyRecord dynasty in record.dynasties)
                    {
                        if (dynasty == null) continue;
                        if (dynasty.templeDecrees == null) dynasty.templeDecrees = new List<TempleDecree>();
                        if (dynasty.templeMeritDecrees == null) dynasty.templeMeritDecrees = new List<TempleMeritDecree>();
                        if (dynasty.lingyanDecrees == null) dynasty.lingyanDecrees = new List<LingyanDecree>();
                        if (dynasty.lingyanHonors == null) dynasty.lingyanHonors = new List<LingyanHonorRecord>();
                        if (dynasty.legacyMeritSnapshots == null) dynasty.legacyMeritSnapshots = new List<LegacyMeritSnapshot>();
                    }
                    _countries[record.kingdomId] = record;
                }
            }

            if (data.countryEvents != null)
            {
                foreach (CountryEvent item in data.countryEvents)
                {
                    if (item == null || item.kingdomId < 0L) continue;
                    _countryEvents.Add(item);
                    IndexCountryEvent(item);
                    if (item.cityTransferId < 0)
                        _countryEventKeys.Add(new CountryEventKey(item.kingdomId, item.kind, item.year,
                            item.relatedKingdomId, item.cityId, item.oldName, item.newName, item.dynastyIndex, item.coupAttemptId));
                    if (item.id >= _nextCountryEventId) _nextCountryEventId = item.id + 1;
                }
            }

            if (data.biographyTraits != null)
                foreach (BiographyTraitObservation observation in data.biographyTraits)
                    IndexBiographyTrait(observation);

            // v10 旧档没有 wars：保持空表，国史战事回退旧事件平铺，不反推战名/发动者。
            if (data.wars != null)
            {
                foreach (WarRecord war in data.wars)
                {
                    if (war == null || war.id < 0L) continue;
                    NormalizeWar(war);
                    AddWarRecord(war);
                }
            }

            // v15 旧档没有氏族档案：保持空表，首次观测只记始见年（D151）。
            if (data.clans != null)
            {
                foreach (ClanRecord record in data.clans)
                {
                    if (record == null || record.clanId < 0L) continue;
                    if (record.nameHistory == null) record.nameHistory = new List<string>();
                    if (record.founderCityId < 0L) record.founderCityId = -1L;
                    if (string.IsNullOrWhiteSpace(record.founderCityName)) record.founderCityName = string.Empty;
                    if (record.memberIds == null) record.memberIds = new HashSet<long>();
                    record.memberIds.RemoveWhere(id => id < 0L);
                    NormalizeClanEthos(record);
                    NormalizeClanLocality(record);
                    _clans[record.clanId] = record;
                }
            }

            if (data.clanTies != null)
            {
                foreach (ClanTie tie in data.clanTies)
                {
                    if (!ValidTie(tie)) continue;
                    _clanTies.Add(tie);
                    _clanTieKeys.Add(TieKey(tie));
                }
            }

            // v16 旧档没有事实层：保持空表，由 MigrateHistoryFacts 从现存正文补种。
            if (data.reignFacts != null)
            {
                foreach (ReignFact fact in data.reignFacts)
                {
                    if (fact == null || fact.actorId < 0L) continue;
                    LoadReignFact(fact);
                }
            }

            if (data.lordships != null)
            {
                foreach (LordshipRecord item in data.lordships)
                {
                    if (item == null || item.cityId < 0L || item.actorId < 0L) continue;
                    LoadLordship(item);
                }
            }

            LoadGeneralships(data.generalships, data.nextGeneralshipId);
            LoadClanCareerFacts(data.clanCareerFacts);
            LoadOfficeRetirements(data.officeRetirements);
            LoadMeritAccumulation(data);
            // v11 → v12：旧档把 pastPolities 与顶层字段折成朝表；顺手修 v11 的前朝错名。
            MigrateDynasties();
            MigrateReigns(data.version, data.nextReignId);
            MigrateHistoryFacts(data.version);
            RestoreImperialFacts();
            MigratePeakCities(data.version);
            ClampPeakCities();
            MigrateLegacyMeritSnapshots(data.version);
            LoadRestorationMandates(data);
            LoadRestorationUnions(data.restorationUnions);
            LastOrthodoxWarEndYear = data.lastOrthodoxWarEndYear;
            LoadCoupState(data);
            LoadMilitarySuccessions(data);
            LoadLocalRevoltCrises(data);
            LoadVeterans(data.veterans);
            LoadArmyHistories(data.armies);
            LoadDeathAffiliations(data.deathAffiliations);
            RestoreWarLoyalty(data.warLoyaltyWars, data.warLoyaltyRounds);
            BackfillClanFoundingCauses();
            RestoreBooks29(data.books29);
            RestoreHonors29(data.honors29);
            if (version >= 87 && data.peerages29 == null)
                throw new JsonSerializationException("Missing peerage archive");
            RestoreAdoptions(data.adoptions, version);
            RestorePeerages29(data.peerages29);
        }
        catch (Exception e)
        {
            // 装载/迁移失败：原文件可能完好（旧档缺字段、迁移代码异常），不隔离；
            // 但内存里的账本已经不完整，本轮必须只读，写回去就是静默丢数据。
            ClearAdoptions();
            RestorePeerages29(null);
            _load_quarantined = true;
            ModClass.LogWarning("传承账本装载/迁移失败，已进入只读态（原文件保留）：" + e.Message);
        }
    }

    /// <summary>预读顶层 version，避免把未来版本先反序列化一遍。只读 token，不建 DOM。</summary>
    private static bool TryReadVersion(string pText, out int pVersion)
    {
        pVersion = 0;
        if (string.IsNullOrEmpty(pText)) return false;

        try
        {
            using (StringReader text = new StringReader(pText))
            using (JsonTextReader reader = new JsonTextReader(text))
            {
                while (reader.Read())
                {
                    if (reader.TokenType != JsonToken.PropertyName || reader.Depth != 1) continue;
                    if (!string.Equals((string)reader.Value, "version", StringComparison.Ordinal))
                        continue;
                    if (!reader.Read() || reader.TokenType != JsonToken.Integer) return false;

                    pVersion = Convert.ToInt32(reader.Value);
                    return true;
                }
            }
        }
        catch
        {
            // 交给反序列化阶段报具体错误：这里只回答「有没有可识别的 version」。
        }

        return false;
    }

    /// <summary>
    /// 解析失败才隔离原文件；隔离成功与否都必须只读。
    /// 隔离失败（文件被占用/权限）时如果只记日志，下一次存档会用空账本覆盖原文件。
    /// </summary>
    private static void QuarantineAndReadOnly(string pPath, string pMessage)
    {
        bool quarantined = Quarantine(pPath);
        _load_quarantined = true;

        ModClass.LogWarning(pMessage + (quarantined
            ? "；原文件已隔离为 .bad 副本，本次保持只读。"
            : "；隔离失败，本次仍保持只读，原文件未改动。"));
    }

    /// <summary>
    /// 正档缺失时用上一代备份还原。只在 Load 发现「正档不存在、备份存在」时调用，
    /// 对应上次写盘死在删档与改名之间的崩溃窗口。失败只记日志，不阻止后续流程。
    /// </summary>
    private static void RestoreFromBackup(string pPath)
    {
        string backup = pPath + BACKUP_SUFFIX;
        if (!File.Exists(backup)) return;

        try
        {
            File.Copy(backup, pPath, true);
            ModClass.LogWarning("传承账本正档缺失，已从上一代备份还原：" + FILE_NAME);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("传承账本备份还原失败：" + e.Message);
        }
    }

    /// <summary>
    /// 把坏档改名成 <c>cn_lineage_ledger.json.bad.&lt;yyyyMMdd-HHmmss&gt;</c>。
    /// 同名档已存在时加序号，绝不覆盖既有的 .bad 副本。成功返回 true。
    /// </summary>
    private static bool Quarantine(string pPath)
    {
        try
        {
            if (!File.Exists(pPath)) return false;

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string target = pPath + ".bad." + stamp;
            for (int suffix = 2; File.Exists(target); suffix++)
                target = pPath + ".bad." + stamp + "_" + suffix;

            File.Move(pPath, target);
            return true;
        }
        catch (Exception e)
        {
            ModClass.LogWarning("传承账本坏档隔离失败：" + e.Message);
            return false;
        }
    }

    /// <summary>
    /// 写正式账本。这是 cn_lineage_ledger.json 的**唯一**写入口（由 after_save_world 经
    /// GenealogyArchive.Save 调）。只有写成功才把 <c>_folder</c> 更新成这个存档槽：
    /// _folder 表示「当前存档槽在哪」，写盘本身不负责改它。
    /// 只读态（读到更高版本或上次读档隔离了坏档）下直接跳过，保全原文件。
    /// 返回 true 只表示「这一代账本确实写进了这个槽」；只读、无目标目录、写盘异常都是 false，
    /// 调用方据此报错——地图已经存下去了而账本没跟上，是玩家可见的数据缺失（审查 S3）。
    /// </summary>
    public static bool Save(string pFolder) => Save(pFolder, out _);

    internal static bool Save(string pFolder, out PerfProbe.SaveTiming pTiming, bool pForcePacked = false)
    {
        pTiming = default;
        if (ReadOnly)
        {
            ModClass.LogWarning(_foreign_version > 0
                ? "传承账本处于只读态（档 v" + _foreign_version + " 高于本版），本次不写盘。"
                : "传承账本处于只读态（上次读档已隔离坏档），本次不写盘。");
            return false;
        }

        string folder = NormalizeFolder(pFolder);
        if (string.IsNullOrEmpty(folder)) folder = _folder;
        if (string.IsNullOrEmpty(folder)) return false;

        if (!WriteTo(folder, out pTiming, pForcePacked)) return false;
        _folder = folder;
        // 宗子表失败只记日志：账本已经写进槽位，不能因为副档把整次存档判失败。
#if !CN_SHARE
        long chiefStart = Stopwatch.GetTimestamp();
#endif
        ClanChiefArchive.Save(folder);
#if !CN_SHARE
        pTiming.ChiefTicks = Stopwatch.GetTimestamp() - chiefStart;
#endif
        return true;
    }

    /// <summary>
    /// 落盘诊断快照。**只写诊断快照**（persistentDataPath 下独立目录），不碰存档目录：
    /// 存档槽里的 cn_lineage_ledger.json 只由存档动作写。被压住的编年也写进快照。
    /// 代价是整份 JSON 序列化 + 写盘（大档实测百毫秒级），所以**不在事件里直接调**：
    /// 事件只调 RequestChronicleFlush 标脏，真正的写由帧边界上的 FlushPending 做（D183）。
    /// </summary>
    public static void Flush()
    {
        _chroniclePending = false;
        _lastChronicleFlush = Environment.TickCount;
        WriteDiagnostic();
        WriteStatus();
    }

    /// <summary>
    /// 编年层挂上事件（分宗、即位、空悬、裂国）后请求落盘。这里**只标脏 + 写心跳**，
    /// 不写整份快照：写盘要几百毫秒，叠在分宗/即位这种玩家看得见的时刻上就是一次顿挫。
    /// 账本生命周期由本文件独占（守门脚本只放行本文件与 GenealogyArchive 调 Reset/Load/Save/Flush），
    /// 所以外部一律走这个入口或其门面 GenealogyArchive.RequestFlush。
    /// </summary>
    internal static void FlushChronicle()
    {
        RequestChronicleFlush();
    }

    /// <summary>标脏：下一次帧边界或存档时写诊断快照。心跳照写（几十字节，主循环还活着的证据）。</summary>
    internal static void RequestChronicleFlush()
    {
#if !CN_SHARE
        _chroniclePending = true;
        WriteStatus();
#endif
    }

    /// <summary>
    /// 帧边界上的延迟落盘：只有开关打开、已标脏、世界就绪、且过了自适应节流窗口才真写整份快照。
    /// 由 GenealogyArchive.FlushIfPending 从 MapBox.Update 前缀调用，没有该写的批时只做几次判断。
    /// </summary>
    internal static void FlushPending()
    {
        if (!_chroniclePending) return;
        // 自动快照默认关（见 AutoDiagnosticSnapshot）：关着就没有「待写的一批」，清标志直接走人。
        if (!AutoDiagnosticSnapshot) { _chroniclePending = false; return; }
        if (!WorldReady) return;
        int now = Environment.TickCount;
        // 窗口内不写：节流口径与旧版一致，只是把「谁来触发」从事件换成帧边界。
        if (unchecked(now - _lastChronicleFlush) < _diagnostic_interval_ms) return;
        Flush();
    }

    /// <summary>是否还有被合并、尚未落盘的编年（测试与诊断用）。</summary>
    internal static bool ChronicleFlushPending { get { return _chroniclePending; } }

    /// <summary>把落盘时钟归零，让下一次 FlushChronicle 必定写盘（用例用）。</summary>
    internal static void ResetChronicleFlushClock()
    {
        _lastChronicleFlush = 0;
        _chroniclePending = false;
    }

    /// <summary>当前内存账本的 JSON 文本：导出快照用。只序列化，不落盘、不改 _folder。</summary>
    internal static string SnapshotJson()
    {
        using (StringWriter text = new StringWriter(CultureInfo.InvariantCulture))
        using (JsonTextWriter writer = new JsonTextWriter(text) { Formatting = Formatting.None })
        {
            WriteLedgerBody(writer);
            writer.Flush();
            return text.ToString();
        }
    }

    /// <summary>心跳文件路径：与诊断快照同目录，独立文件，Load 从不读它。</summary>
    internal static string DiagnosticStatusPath
    {
        get
        {
            try
            {
                return Path.Combine(Application.persistentDataPath, DIAGNOSTIC_ROOT_NAME,
                    DIAGNOSTIC_FOLDER_NAME, DIAGNOSTIC_STATUS_NAME);
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>诊断快照文件路径：persistentDataPath 下的独立目录，与任何存档目录无关。</summary>
    internal static string DiagnosticSnapshotPath
    {
        get
        {
            try
            {
                return Path.Combine(Application.persistentDataPath, DIAGNOSTIC_ROOT_NAME,
                    DIAGNOSTIC_FOLDER_NAME, DIAGNOSTIC_FILE_NAME);
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// 只写诊断快照：中途 Flush 绝不碰存档目录。失败只记日志——诊断写不进去不能挡住游戏进程，
    /// 更不能因此回退去写存档目录。
    /// </summary>
    private static void WriteDiagnostic()
    {
        if (ReadOnly) return;
        string path = DiagnosticSnapshotPath;
        if (string.IsNullOrEmpty(path)) return;

        long started = Stopwatch.GetTimestamp();
        try
        {
            using (PerfProbe.Measure("Ledger.Diagnostic"))
            {
                string folder = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
                // 诊断快照不留 .bak：它是可再生的观测产物，多复制一份十几 MB 只是白付 IO。
                DurableJsonFile.WriteJson(path, WriteLedgerBody, false, false, BACKUP_SUFFIX);
                // 宗子表有自己的自适应节流（D162），没变过的世界不产生 IO。
                ClanChiefArchive.FlushDiagnostic();
            }

            _diagnostic_error_logged = false;
        }
        catch (Exception e)
        {
            // 诊断写失败多为路径/权限问题，每次写盘都报会刷屏；只报首次，写成功后重新武装。
            if (!_diagnostic_error_logged)
            {
                _diagnostic_error_logged = true;
                ModClass.LogWarning("传承账本诊断快照写入失败：" + e.Message);
            }
        }
        finally
        {
            // 失败也计时：坏盘上反复重试同样是主线程开销，间隔要照样放大。
            RecordDiagnosticCost(started);
        }
    }

    /// <summary>
    /// 诊断快照的写盘间隔：按上次写盘耗时自适应，写盘占用封顶 5%，窗口 1.5–30 秒。
    /// 公式在 <see cref="DiagnosticPacing"/>，与宗子表诊断快照共用；这里只保留入口给用例断言。
    /// </summary>
    internal static int NextDiagnosticInterval(int pCostMs)
    {
        return DiagnosticPacing.Next(pCostMs);
    }

    private static void RecordDiagnosticCost(long pStartedTimestamp)
    {
        long elapsed = Stopwatch.GetTimestamp() - pStartedTimestamp;
        _diagnostic_cost_ms = (int)(elapsed * 1000L / Stopwatch.Frequency);
        _diagnostic_interval_ms = NextDiagnosticInterval(_diagnostic_cost_ms);
        _diagnostic_ms_accum += elapsed * 1000.0 / Stopwatch.Frequency;
        _diagnostic_writes++;
    }

    /// <summary>
    /// 极轻的心跳：只写几十个字节的计数与节流状态，不碰完整快照。
    /// 诊断快照在长局里按自适应间隔变稀（最多 30 秒一次），监控若只看快照 mtime
    /// 会把「正常的稀写」误判成主线程停摆；心跳在每次播报时尝试写（自身限流 500ms）。
    /// </summary>
    private static void WriteStatus()
    {
        if (ReadOnly) return;
        int now = Environment.TickCount;
        if (_lastStatusTick != 0 && unchecked(now - _lastStatusTick) < STATUS_HEARTBEAT_INTERVAL_MS) return;
        _lastStatusTick = now;

        string path = DiagnosticStatusPath;
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            string folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
            StringBuilder sb = new StringBuilder(192);
            sb.Append("{\"year\":").Append(Date.getCurrentYear());
            sb.Append(",\"kingdoms\":").Append(_kingdoms.Count);
            sb.Append(",\"clans\":").Append(_clans.Count);
            sb.Append(",\"clanEvents\":").Append(_clanEvents.Count);
            sb.Append(",\"clanTies\":").Append(_clanTies.Count);
            sb.Append(",\"lordships\":").Append(_lordships.Count);
            sb.Append(",\"reignFacts\":").Append(_reignFacts.Count);
            sb.Append(",\"contexts\":").Append(_contexts.Count);
            sb.Append(",\"nodes\":").Append(_graph.Count);
            sb.Append(",\"diagCostMs\":").Append(_diagnostic_cost_ms);
            sb.Append(",\"diagIntervalMs\":").Append(_diagnostic_interval_ms);
            sb.Append('}');
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            _status_error_logged = false;
        }
        catch (Exception e)
        {
            if (_status_error_logged) return;
            _status_error_logged = true;
            ModClass.LogWarning("传承账本心跳写入失败：" + e.Message);
        }
    }

    /// <summary>
    /// 当前内存账本的统一 JSON 正文，正式存档、导出快照与诊断快照均逐条写入。
    /// 根字段、节点与上下文字段顺序由此处定义，DTO 保留读档契约。
    /// 独立字段覆盖与旧档用例校验写入完整性，原文比较校验文件和内存载体一致性。
    /// </summary>
    private static void WriteLedgerBody(JsonTextWriter pWriter)
    {
        PerfProbe.SaveTiming timing = default;
        WriteLedgerBody(pWriter, null, ref timing);
    }

    private static void WriteLedgerBody(JsonTextWriter pWriter, GenealogyNodeBlocks pBlocks, ref PerfProbe.SaveTiming pTiming)
    {
        // Fixed ASCII field names need no escape scan; dynamic keys and values keep normal escaping.
        JsonSerializer serializer = JsonSerializer.CreateDefault();

        pWriter.WriteStartObject();
        pWriter.WritePropertyName("version", false);
        pWriter.WriteValue(pBlocks == null ? FILE_VERSION : PACKED_FILE_VERSION);
        pWriter.WritePropertyName(nameof(LedgerFileDto.lastOrthodoxWarEndYear), false);
        pWriter.WriteValue(LastOrthodoxWarEndYear);
        pWriter.WritePropertyName("nextReignId", false);
        pWriter.WriteValue(_nextReignId);
        pWriter.WritePropertyName("nextCoupAttemptId", false);
        pWriter.WriteValue(_nextCoupAttemptId);
        WriteHistoryItems(pWriter, serializer, "coupAttempts", _coupAttempts.Values, ref pTiming);
        pWriter.WritePropertyName("nextMilitarySuccessionId", false);
        pWriter.WriteValue(_nextMilitarySuccessionId);
        WriteHistoryItems(pWriter, serializer, "militarySuccessions", _militarySuccessions, ref pTiming);
        WriteHistoryItems(pWriter, serializer, nameof(LedgerFileDto.localRevoltCrises), _localRevoltCrises, ref pTiming);
#if !CN_SHARE
        long start = Stopwatch.GetTimestamp();
#endif
        WriteVeterans(pWriter);
#if !CN_SHARE
        pTiming.VeteransTicks = Stopwatch.GetTimestamp() - start;
#endif
        WriteHistorySnapshot(pWriter, serializer, "armies", CopyArmyHistories, ref pTiming);
#if !CN_SHARE
        start = Stopwatch.GetTimestamp();
#endif
        WriteDeathAffiliations(pWriter);
#if !CN_SHARE
        pTiming.DeathAffiliationsTicks = Stopwatch.GetTimestamp() - start;
#endif
        WriteHistorySnapshot(pWriter, serializer, "warLoyaltyWars", SnapshotWarLoyaltyWars, ref pTiming);
        WriteHistorySnapshot(pWriter, serializer, "warLoyaltyRounds", SnapshotWarLoyaltyRounds, ref pTiming);

#if !CN_SHARE
        start = Stopwatch.GetTimestamp();
#endif
        if (pBlocks != null)
        {
            pWriter.WritePropertyName(nameof(LedgerFileDto.nodeBlocks), false);
            serializer.Serialize(pWriter, pBlocks);
        }
        else
        {
            pWriter.WritePropertyName("nodes", false);
            pWriter.WriteStartObject();
            foreach (KinNode node in _graph.All())
            {
                pWriter.WritePropertyName(node.id.ToString(CultureInfo.InvariantCulture));
                pWriter.WriteStartObject();
                WriteNodeFields(pWriter, in node);
                pWriter.WriteEndObject();
            }
            pWriter.WriteEndObject();
        }

#if !CN_SHARE
        pTiming.NodesTicks = Stopwatch.GetTimestamp() - start;
        start = Stopwatch.GetTimestamp();
#endif
        pWriter.WritePropertyName("contexts", false);
        pWriter.WriteStartObject();
        foreach (KeyValuePair<long, LineageContext> pair in _contexts)
        {
            LineageContext context = pair.Value;
            pWriter.WritePropertyName(context.ActorId.ToString(CultureInfo.InvariantCulture));
            pWriter.WriteStartObject();
            pWriter.WritePropertyName("actorId", false);
            pWriter.WriteValue(context.ActorId);
            pWriter.WritePropertyName("gender", false);
            pWriter.WriteValue((int)context.Gender);
            pWriter.WritePropertyName("descent", false);
            pWriter.WriteValue((int)context.Descent);
            pWriter.WritePropertyName("clanLine", false);
            pWriter.WriteValue((int)context.ClanLine);
            pWriter.WritePropertyName("lineParentId", false);
            pWriter.WriteValue(context.LineParentId);
            pWriter.WritePropertyName("evidenceVersion", false);
            pWriter.WriteValue(context.EvidenceVersion);
            pWriter.WriteEndObject();
        }
        pWriter.WriteEndObject();

#if !CN_SHARE
        pTiming.ContextsTicks = Stopwatch.GetTimestamp() - start;
#endif
        // 王任由同一个 JsonSerializer 写入并读回，各版本的字段默认值集中在 ReignRecord。
        WriteHistoryItems(pWriter, serializer, "kingdoms", _kingdoms.Values, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "clanEvents", _clanEvents, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "countries", _countries.Values, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "restorationMandates", _mandates.Values, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "restorationMandateStages", _mandateStages.Values, ref pTiming);
        WriteHistorySnapshot(pWriter, serializer, nameof(LedgerFileDto.restorationUnions), SnapshotRestorationUnions, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "countryEvents", _countryEvents, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "wars", _wars, ref pTiming);
        WriteHistoryItems(pWriter, serializer, nameof(LedgerFileDto.biographyTraits),
            AllBiographyTraits(), ref pTiming);
        WriteHistoryRecords(pWriter, nameof(LedgerFileDto.clans), _clans.Values, WriteClanFields, ref pTiming);
        WriteHistoryRecords(pWriter, nameof(LedgerFileDto.clanTies), _clanTies, WriteClanTieFields, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "lordships", _lordships, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "reignFacts", _reignFacts, ref pTiming);
        pWriter.WritePropertyName("nextGeneralshipId", false);
        pWriter.WriteValue(_nextGeneralshipId);
        WriteHistoryRecords(pWriter, nameof(LedgerFileDto.generalships), _generalships, WriteGeneralshipFields, ref pTiming);
        WriteHistoryItems(pWriter, serializer, nameof(LedgerFileDto.clanCareerFacts), _clanCareerFacts.Values, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "officeRetirements", _officeRetirements, ref pTiming);
        pWriter.WritePropertyName("meritTrackingStartYear", false);
        pWriter.WriteValue(_meritTrackingStartYear);
        pWriter.WritePropertyName("nextSiegeId", false);
        pWriter.WriteValue(_nextSiegeId);
        WriteHistoryItems(pWriter, serializer, "cityMeritStates", _cityMeritStates, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "civilMeritEntries", _civilMeritEntries, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "siegeCredits", _siegeCredits, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "siegeDedupeKeys", _siegeDedupeKeys, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "strictKillVictimIds", _strictKillVictimIds, ref pTiming);
        WriteHistoryItems(pWriter, serializer, "meritCollectionIssues", _meritCollectionIssues, ref pTiming);
        pWriter.WritePropertyName(nameof(LedgerFileDto.books29), false);
        serializer.Serialize(pWriter, CaptureBooks29());
        pWriter.WritePropertyName(nameof(LedgerFileDto.honors29), false);
        serializer.Serialize(pWriter, CaptureHonors29());
        pWriter.WritePropertyName(nameof(LedgerFileDto.peerages29), false);
        serializer.Serialize(pWriter, CapturePeerages29());
        pWriter.WritePropertyName(nameof(LedgerFileDto.adoptions), false);
        serializer.Serialize(pWriter, _adoptions);

        pWriter.WriteEndObject();
    }

    /// <summary>KinNodeDto 的字段序（与 DTO 声明顺序一致）。</summary>
    private static void WriteNodeFields(JsonTextWriter pWriter, in KinNode pNode)
    {
        pWriter.WritePropertyName("id", false);
        pWriter.WriteValue(pNode.id);
        pWriter.WritePropertyName("father", false);
        pWriter.WriteValue(pNode.father);
        pWriter.WritePropertyName("mother", false);
        pWriter.WriteValue(pNode.mother);
        pWriter.WritePropertyName("parent1", false);
        pWriter.WriteValue(pNode.parent1);
        pWriter.WritePropertyName("parent2", false);
        pWriter.WriteValue(pNode.parent2);
        pWriter.WritePropertyName("partner", false);
        pWriter.WriteValue(pNode.partner);
        pWriter.WritePropertyName("lastPartner", false);
        pWriter.WriteValue(pNode.lastPartner);
        pWriter.WritePropertyName("birthEvidenceVersion", false);
        pWriter.WriteValue(pNode.birthEvidenceVersion);
        pWriter.WritePropertyName("fatherPrimaryPartnerAtBirth", false);
        pWriter.WriteValue(pNode.fatherPrimaryPartnerAtBirth);
        pWriter.WritePropertyName("motherPrimaryPartnerAtBirth", false);
        pWriter.WriteValue(pNode.motherPrimaryPartnerAtBirth);
        pWriter.WritePropertyName("fatherBirthOrder", false);
        pWriter.WriteValue(pNode.fatherBirthOrder);
        pWriter.WritePropertyName("motherBirthOrder", false);
        pWriter.WriteValue(pNode.motherBirthOrder);
        pWriter.WritePropertyName("female", false);
        pWriter.WriteValue(pNode.female);
        pWriter.WritePropertyName("birth", false);
        pWriter.WriteValue(pNode.birth);
        pWriter.WritePropertyName("generation", false);
        pWriter.WriteValue(pNode.generation);
        pWriter.WritePropertyName("name", false);
        pWriter.WriteValue(pNode.name);
        pWriter.WritePropertyName("alive", false);
        pWriter.WriteValue(pNode.alive);
        pWriter.WritePropertyName("deathYear", false);
        pWriter.WriteValue(pNode.deathYear);
    }

#if !CN_SHARE
    private static void RecordHistoryTime(ref PerfProbe.SaveTiming pTiming, string pName, long pTicks)
    {
        if (pTiming.HistoryMs == null) pTiming.HistoryMs = new Dictionary<string, double>();
        pTiming.HistoryMs[pName] = PerfProbe.Milliseconds(pTicks);
    }
#endif

    private static void WriteHistorySnapshot<T>(JsonTextWriter pWriter, JsonSerializer pSerializer, string pName,
        Func<IEnumerable<T>> pCapture, ref PerfProbe.SaveTiming pTiming)
    {
#if !CN_SHARE
        long start = Stopwatch.GetTimestamp();
#endif
        IEnumerable<T> items = pCapture();
#if !CN_SHARE
        RecordHistoryTime(ref pTiming, pName + "-snapshot", Stopwatch.GetTimestamp() - start);
#endif
        WriteHistoryItems(pWriter, pSerializer, pName, items, ref pTiming);
    }

    private static void WriteHistoryItems<T>(JsonTextWriter pWriter, JsonSerializer pSerializer, string pName,
        IEnumerable<T> pItems, ref PerfProbe.SaveTiming pTiming)
    {
#if !CN_SHARE
        long start = Stopwatch.GetTimestamp();
#endif
        pWriter.WritePropertyName(pName, false);
        pSerializer.Serialize(pWriter, pItems);
#if !CN_SHARE
        RecordHistoryTime(ref pTiming, pName, Stopwatch.GetTimestamp() - start);
#endif
    }

    private static void WriteHistoryRecords<T>(JsonTextWriter writer, string name, IEnumerable<T> records,
        Action<JsonTextWriter, T> writeFields, ref PerfProbe.SaveTiming timing) where T : class
    {
#if !CN_SHARE
        long start = Stopwatch.GetTimestamp();
#endif
        writer.WritePropertyName(name, false);
        writer.WriteStartArray();
        foreach (T record in records)
        {
            if (record == null) { writer.WriteNull(); continue; }
            writer.WriteStartObject();
            writeFields(writer, record);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
#if !CN_SHARE
        RecordHistoryTime(ref timing, name, Stopwatch.GetTimestamp() - start);
#endif
    }

    private static void WriteClanTieFields(JsonTextWriter writer, ClanTie tie)
    {
        writer.WritePropertyName(nameof(tie.kind), false); writer.WriteValue(tie.kind);
        writer.WritePropertyName(nameof(tie.fromClanId), false); writer.WriteValue(tie.fromClanId);
        writer.WritePropertyName(nameof(tie.toClanId), false); writer.WriteValue(tie.toClanId);
        writer.WritePropertyName(nameof(tie.personAId), false); writer.WriteValue(tie.personAId);
        writer.WritePropertyName(nameof(tie.personBId), false); writer.WriteValue(tie.personBId);
        writer.WritePropertyName(nameof(tie.year), false); writer.WriteValue(tie.year);
    }

    private static void WriteClanFields(JsonTextWriter writer, ClanRecord clan)
    {
        writer.WritePropertyName(nameof(clan.clanId), false); writer.WriteValue(clan.clanId);
        writer.WritePropertyName(nameof(clan.nameHistory), false);
        if (clan.nameHistory == null) writer.WriteNull();
        else
        {
            writer.WriteStartArray();
            foreach (string name in clan.nameHistory) writer.WriteValue(name);
            writer.WriteEndArray();
        }
        writer.WritePropertyName(nameof(clan.surname), false); writer.WriteValue(clan.surname);
        writer.WritePropertyName(nameof(clan.founderId), false); writer.WriteValue(clan.founderId);
        writer.WritePropertyName(nameof(clan.firstChiefId), false); writer.WriteValue(clan.firstChiefId);
        writer.WritePropertyName(nameof(clan.founderName), false); writer.WriteValue(clan.founderName);
        writer.WritePropertyName(nameof(clan.founderCityId), false); writer.WriteValue(clan.founderCityId);
        writer.WritePropertyName(nameof(clan.founderCityName), false); writer.WriteValue(clan.founderCityName);
        writer.WritePropertyName(nameof(clan.locality), false);
        Newtonsoft.Json.JsonSerializer.CreateDefault().Serialize(writer, clan.locality);
        writer.WritePropertyName(nameof(clan.firstSeenYear), false); writer.WriteValue(clan.firstSeenYear);
        writer.WritePropertyName(nameof(clan.foundedYear), false); writer.WriteValue(clan.foundedYear);
        writer.WritePropertyName(nameof(clan.foundedKnown), false); writer.WriteValue(clan.foundedKnown);
        writer.WritePropertyName(nameof(clan.foundingCause), false); writer.WriteValue(clan.foundingCause);
        writer.WritePropertyName(nameof(clan.endedYear), false); writer.WriteValue(clan.endedYear);
        writer.WritePropertyName(nameof(clan.ended), false); writer.WriteValue(clan.ended);
        writer.WritePropertyName(nameof(clan.endKind), false); writer.WriteValue(clan.endKind);
        writer.WritePropertyName(nameof(clan.peakSize), false); writer.WriteValue(clan.peakSize);
        writer.WritePropertyName(nameof(clan.lastSize), false); writer.WriteValue(clan.lastSize);
        writer.WritePropertyName(nameof(clan.memberIds), false); WriteHistoryIds(writer, clan.memberIds);
        writer.WritePropertyName(nameof(clan.memberHistoryComplete), false); writer.WriteValue(clan.memberHistoryComplete);
        writer.WritePropertyName(nameof(clan.parentClanId), false); writer.WriteValue(clan.parentClanId);
        writer.WritePropertyName(nameof(clan.imperialReigns), false); writer.WriteValue(clan.imperialReigns);
        writer.WritePropertyName(nameof(clan.booksAuthored), false); writer.WriteValue(clan.booksAuthored);
        writer.WritePropertyName(nameof(clan.ethos), false); writer.WriteValue(clan.ethos);
        writer.WritePropertyName(nameof(clan.ethosYear), false); writer.WriteValue(clan.ethosYear);
        writer.WritePropertyName(nameof(clan.prevEthos), false); writer.WriteValue(clan.prevEthos);
        writer.WritePropertyName(nameof(clan.ethosShiftedYear), false); writer.WriteValue(clan.ethosShiftedYear);
    }

    private static void WriteHistoryIds(JsonTextWriter writer, IEnumerable<long> ids)
    {
        if (ids == null) { writer.WriteNull(); return; }
        writer.WriteStartArray();
        foreach (long id in ids) writer.WriteValue(id);
        writer.WriteEndArray();
    }

    private static void WriteGeneralshipFields(JsonTextWriter writer, GeneralshipRecord term)
    {
        writer.WritePropertyName(nameof(term.id), false); writer.WriteValue(term.id);
        writer.WritePropertyName(nameof(term.armyId), false); writer.WriteValue(term.armyId);
        writer.WritePropertyName(nameof(term.armyName), false); writer.WriteValue(term.armyName);
        writer.WritePropertyName(nameof(term.cityId), false); writer.WriteValue(term.cityId);
        writer.WritePropertyName(nameof(term.cityName), false); writer.WriteValue(term.cityName);
        writer.WritePropertyName(nameof(term.kingdomId), false); writer.WriteValue(term.kingdomId);
        writer.WritePropertyName(nameof(term.dynastyIndex), false); writer.WriteValue(term.dynastyIndex);
        writer.WritePropertyName(nameof(term.actorId), false); writer.WriteValue(term.actorId);
        writer.WritePropertyName(nameof(term.actorName), false); writer.WriteValue(term.actorName);
        writer.WritePropertyName(nameof(term.clanId), false); writer.WriteValue(term.clanId);
        writer.WritePropertyName(nameof(term.startYear), false); writer.WriteValue(term.startYear);
        writer.WritePropertyName(nameof(term.appointmentReignId), false); writer.WriteValue(term.appointmentReignId);
        writer.WritePropertyName(nameof(term.appointmentStartId), false); writer.WriteValue(term.appointmentStartId);
        writer.WritePropertyName(nameof(term.endYear), false); writer.WriteValue(term.endYear);
        writer.WritePropertyName(nameof(term.endKind), false); writer.WriteValue(term.endKind);
        writer.WritePropertyName(nameof(term.statsKnown), false); writer.WriteValue(term.statsKnown);
        writer.WritePropertyName(nameof(term.kills), false); writer.WriteValue(term.kills);
        writer.WritePropertyName(nameof(term.totalKills), false); writer.WriteValue(term.totalKills);
        writer.WritePropertyName(nameof(term.kingsSlain), false); writer.WriteValue(term.kingsSlain);
        writer.WritePropertyName(nameof(term.captainsSlain), false); writer.WriteValue(term.captainsSlain);
        writer.WritePropertyName(nameof(term.leadersSlain), false); writer.WriteValue(term.leadersSlain);
        writer.WritePropertyName(nameof(term.warIds), false); WriteHistoryIds(writer, term.warIds);
        writer.WritePropertyName(nameof(term.meritRuleVersion), false); writer.WriteValue(term.meritRuleVersion);
        writer.WritePropertyName(nameof(term.meritCollectionVersion), false); writer.WriteValue(term.meritCollectionVersion);
        writer.WritePropertyName(nameof(term.strictWarriorKills), false); writer.WriteValue(term.strictWarriorKills);
        writer.WritePropertyName(nameof(term.strictCaptainsSlain), false); writer.WriteValue(term.strictCaptainsSlain);
    }

    private static void WriteVeterans(JsonTextWriter pWriter)
    {
        pWriter.WritePropertyName("veterans");
        pWriter.WriteStartArray();
        foreach (VeteranSaveRecord record in CaptureVeteranSaveSnapshot())
        {
            pWriter.WriteStartObject();
            pWriter.WritePropertyName("actorId", false);
            pWriter.WriteValue(record.ActorId);
            pWriter.WritePropertyName("firstObservedYear", false);
            pWriter.WriteValue(record.FirstObservedYear);
            pWriter.WritePropertyName("pendingYear", false);
            pWriter.WriteValue(record.PendingYear);
            pWriter.WritePropertyName("lastSettledYear", false);
            pWriter.WriteValue(record.LastSettledYear);
            pWriter.WritePropertyName("completedYears", false);
            pWriter.WriteValue(record.CompletedYears);
            pWriter.WritePropertyName("legacyTier", false);
            pWriter.WriteValue(record.LegacyTier);
            pWriter.WritePropertyName("serviceTime", false);
            pWriter.WriteValue(record.ServiceTime);
            pWriter.WritePropertyName("serviceSince", false);
            pWriter.WriteValue(record.ServiceSince);
            pWriter.WriteEndObject();
        }
        pWriter.WriteEndArray();
    }

    /// <summary>写正式账本。成功返回 true；_folder 由 Save 在成功后设置，写盘本身不改它。</summary>
    private static bool WriteTo(string pFolder, out PerfProbe.SaveTiming pTiming, bool pForcePacked)
    {
        pTiming = default;
        try
        {
            using (PerfProbe.Measure("Ledger.Save"))
            {
                if (!Directory.Exists(pFolder)) Directory.CreateDirectory(pFolder);
                PerfProbe.SaveTiming timing = default;
                bool pack = pForcePacked || ShouldPackGenealogy;
#if !CN_SHARE
                long encodeStart = Stopwatch.GetTimestamp();
#endif
                GenealogyNodeBlocks blocks = pack ? _genealogyBlocks.ForSave(_graph, ref timing) : null;
#if !CN_SHARE
                timing.GenealogyEncodeTicks = pack ? Stopwatch.GetTimestamp() - encodeStart : 0L;
#endif
                timing.GenealogyFormat = blocks != null ? "packed" : pack ? "fallback" : "plain";
                PerfProbe.SaveTiming disk = DurableJsonFile.WriteJson(Path.Combine(pFolder, FILE_NAME),
                    writer => WriteLedgerBody(writer, blocks, ref timing), true, true, BACKUP_SUFFIX);
                timing.BodyTicks = disk.BodyTicks;
                timing.FlushTicks = disk.FlushTicks;
                timing.CommitTicks = disk.CommitTicks;
                _genealogyBlocks.FinishSave(ref timing);
                pTiming = timing;
            }

            return true;
        }
        catch (Exception e)
        {
            ModClass.LogWarning("传承账本写入失败：" + e.Message);
            return false;
        }
    }

    private static string NormalizeFolder(string pFolder)
    {
        if (string.IsNullOrEmpty(pFolder)) return null;
        try
        {
            return SaveManager.folderPath(pFolder);
        }
        catch
        {
            return null;
        }
    }

    // ------------------------------------------------------------ 谱系快照

    public static void CaptureAncestry(Actor pActor)
    {
        CaptureAncestry(pActor, CAPTURE_DEPTH);
    }

    /// <summary>
    /// 把本人与向上 pDepth 代祖先拍进节点表。只走活人：
    /// 已经销毁的人拿不到 Actor，但他们生前加冕时已经被拍过一次。
    /// </summary>
    public static void CaptureAncestry(Actor pActor, int pDepth)
    {
        if (ReadOnly || !_world_ready || !KinUtils.IsAvailable(pActor)) return;

        Queue<KeyValuePair<long, int>> queue = new Queue<KeyValuePair<long, int>>();
        HashSet<long> seen = new HashSet<long>();
        Touch(pActor);
        queue.Enqueue(new KeyValuePair<long, int>(pActor.data.id, 0));

        while (queue.Count > 0)
        {
            KeyValuePair<long, int> current = queue.Dequeue();
            if (!seen.Add(current.Key) || current.Value >= pDepth) continue;

            KinNode node;
            if (!_graph.TryGet(current.Key, out node)) continue;
            EnqueueParent(node.father, current.Value + 1, seen, queue);
            EnqueueParent(node.mother, current.Value + 1, seen, queue);
            EnqueueParent(node.parent1, current.Value + 1, seen, queue);
            EnqueueParent(node.parent2, current.Value + 1, seen, queue);
        }
    }

    private static void EnqueueParent(long pParentId, int pDepth, HashSet<long> pSeen,
                                      Queue<KeyValuePair<long, int>> pQueue)
    {
        if (pParentId < 0L || pSeen.Contains(pParentId)) return;
        Actor parent = World.world.units.get(pParentId);
        if (KinUtils.IsAvailable(parent)) Touch(parent);
        if (_graph.Contains(pParentId))
            pQueue.Enqueue(new KeyValuePair<long, int>(pParentId, pDepth));
    }

    public static void Touch(Actor pActor)
    {
        if (ReadOnly || !_world_ready || !KinUtils.IsAvailable(pActor)) return;
        RecordClanMembership(pActor);
        StoreSnapshot(ToNode(pActor));
    }

    private static void StoreSnapshot(KinNode pNode)
    {
        KinNode previous;
        if (_graph.TryGet(pNode.id, out previous))
        {
            // 销毁期间原生引用可能已经清空，不能拿缺值覆盖生前可确认的关系。
            // 出生取证只由真实出生入口写；Touch/ToNode 不得用当前婚姻补历史。
            pNode.birthEvidenceVersion = previous.birthEvidenceVersion;
            pNode.fatherPrimaryPartnerAtBirth = previous.fatherPrimaryPartnerAtBirth;
            pNode.motherPrimaryPartnerAtBirth = previous.motherPrimaryPartnerAtBirth;
            pNode.fatherBirthOrder = previous.fatherBirthOrder;
            pNode.motherBirthOrder = previous.motherBirthOrder;
            if (pNode.father < 0L) pNode.father = previous.father;
            if (pNode.mother < 0L) pNode.mother = previous.mother;
            if (pNode.parent1 < 0L) pNode.parent1 = previous.parent1;
            if (pNode.parent2 < 0L) pNode.parent2 = previous.parent2;
            // 发妻只记第一次：后来的伴侣不会覆盖，销毁后也保留这条证据。
            if (pNode.partner < 0L) pNode.partner = previous.partner;
            if (pNode.lastPartner < 0L) pNode.lastPartner = previous.lastPartner;
            if (string.IsNullOrEmpty(pNode.name)) pNode.name = previous.name;
            if (pNode.birth == KinNode.UNKNOWN_BIRTH) pNode.birth = previous.birth;
            if (!pNode.alive && pNode.deathYear == KinNode.UNKNOWN_BIRTH)
                pNode.deathYear = previous.deathYear;
        }
        _graph.Set(pNode);
    }

    /// <summary>
    /// 嫡妻/嫡夫首次确立时，把该亲长名下已取证的子女按新正室重判一次。
    /// 只发生在「首位伴侣无出、后来伴侣先生育」这一种分叉上：不重判，同一母所生会出现
    /// 前几胎庶、后几胎嫡的兄弟分裂。只改写已取证节点（version &gt; 0），不给无证节点补证据。
    /// </summary>
    public static void ReclassifyConsort(long pParentId, long pConsortId, bool pFatherSide)
    {
        if (ReadOnly || !_world_ready || pParentId < 0L || pConsortId <= 0L) return;
        List<long> kids;
        if (!_graph.TryGetChildIds(pParentId, out kids) || kids == null || kids.Count == 0) return;
        for (int i = 0; i < kids.Count; i++)
        {
            KinNode node;
            if (!_graph.TryGet(kids[i], out node)) continue;
            if (node.birthEvidenceVersion <= 0) continue;
            long current = pFatherSide ? node.fatherPrimaryPartnerAtBirth : node.motherPrimaryPartnerAtBirth;
            if (current == pConsortId) continue;
            if (pFatherSide) node.fatherPrimaryPartnerAtBirth = pConsortId;
            else node.motherPrimaryPartnerAtBirth = pConsortId;
            _graph.Set(node);
        }
    }

    public static void RecordBirthEvidence(long childId, long fatherPrimary, long motherPrimary,
        int fatherOrder, int motherOrder)
    {
        if (ReadOnly || !_world_ready || childId < 0L) return;
        KinNode node;
        if (!_graph.TryGet(childId, out node) || node.birthEvidenceVersion > 0) return;
        // v2（宪法 4.3.1，2026-11-18）：这里的 primary 是「嫡妻/嫡夫」——第一个为父母生育的伴侣，
        // 不是首位伴侣。v1 旧档存的是首位伴侣，保留原值不回改；两者只在「首位无出」时分叉。
        node.birthEvidenceVersion = 2;
        node.fatherPrimaryPartnerAtBirth = fatherPrimary;
        node.motherPrimaryPartnerAtBirth = motherPrimary;
        node.fatherBirthOrder = Math.Max(0, fatherOrder);
        node.motherBirthOrder = Math.Max(0, motherOrder);
        _graph.Set(node);
    }

    public static void CaptureLivingActors()
    {
        if (ReadOnly || !_world_ready || World.world == null || World.world.units == null) return;
        foreach (Actor actor in World.world.units)
        {
            if (!KinUtils.IsAvailable(actor)) continue;
            if (!actor.isSapient() && !_graph.Contains(actor.data.id)) continue;
            Touch(actor);
        }
    }

    /// <summary>
    /// 打开人物家谱时的局部采集：只刷新本人、父母/祖辈、同胞、子女与伴侣。
    /// 以前这里调 <see cref="CaptureLivingActors"/>，每换一次选中人物就扫全世界并给所有单位建快照，
    /// 大世界里点人会明显卡一下；族谱窗口只需要这些近亲，没必要全量刷新。
    /// 全量采集仍留给读档、开国与切世界。
    /// </summary>
    public static void CaptureKin(Actor pRoot)
    {
        if (ReadOnly || !_world_ready || World.world == null || World.world.units == null) return;
        if (!KinUtils.IsAvailable(pRoot)) return;

        long rootId = pRoot.data.id;
        HashSet<long> ids = new HashSet<long> { rootId };
        AddPartnerIds(ids, pRoot);

        // 活着的祖先：沿父/母往上走，最多 CAPTURE_DEPTH 代。死者本来就有账本快照。
        Queue<KeyValuePair<long, int>> queue = new Queue<KeyValuePair<long, int>>();
        HashSet<long> visited = new HashSet<long>();
        EnqueueKin(queue, KinUtils.GetFatherId(pRoot), 1);
        EnqueueKin(queue, KinUtils.GetMotherId(pRoot), 1);
        while (queue.Count > 0)
        {
            KeyValuePair<long, int> pair = queue.Dequeue();
            if (pair.Value > CAPTURE_DEPTH || !visited.Add(pair.Key)) continue;
            ids.Add(pair.Key);
            Actor parent = World.world.units.get(pair.Key);
            if (!KinUtils.IsAvailable(parent)) continue;
            EnqueueKin(queue, KinUtils.GetFatherId(parent), pair.Value + 1);
            EnqueueKin(queue, KinUtils.GetMotherId(parent), pair.Value + 1);
        }

        // 同胞与子女：按出生时记下的父/母 ID 扫一遍，只收与本人同父或同母的人。
        long father = KinUtils.GetFatherId(pRoot);
        long mother = KinUtils.GetMotherId(pRoot);
        foreach (Actor actor in World.world.units)
        {
            if (!KinUtils.IsAvailable(actor) || !actor.isSapient()) continue;
            long id = actor.data.id;
            if (id == rootId) continue;

            long actorFather = KinUtils.GetFatherId(actor);
            long actorMother = KinUtils.GetMotherId(actor);
            bool child = actorFather == rootId || actorMother == rootId ||
                         actor.data.parent_id_1 == rootId || actor.data.parent_id_2 == rootId;
            bool sibling = (father >= 0L && (actorFather == father || actorMother == father)) ||
                           (mother >= 0L && (actorFather == mother || actorMother == mother));
            if (child || sibling) ids.Add(id);
        }

        foreach (long id in ids)
        {
            Actor actor = World.world.units.get(id);
            if (KinUtils.IsAvailable(actor)) Touch(actor);
        }
    }

    /// <summary>
    /// 打开氏族世系图时的局部采集：只刷新本族在世成员及其伴侣。
    /// 跨族后代仍靠出生/死亡时写入的账本节点，不为了画一张图去扫全世界。
    /// </summary>
    public static void CaptureClanKin(Clan pClan)
    {
        if (ReadOnly || !_world_ready || World.world == null || World.world.units == null) return;
        if (pClan == null || pClan.data == null) return;

        HashSet<long> ids = new HashSet<long>();
        foreach (Actor actor in World.world.units)
        {
            if (!KinUtils.IsAvailable(actor)) continue;
            if (actor.clan != pClan) continue;
            ids.Add(actor.data.id);
            AddPartnerIds(ids, actor);
        }

        foreach (long id in ids)
        {
            Actor actor = World.world.units.get(id);
            if (KinUtils.IsAvailable(actor)) Touch(actor);
        }
    }

    private static void AddPartnerIds(HashSet<long> pIds, Actor pActor)
    {
        if (pActor == null || pActor.data == null) return;
        if (pActor.lover != null && pActor.lover.data != null) pIds.Add(pActor.lover.data.id);
        long primary = KinUtils.GetPrimaryPartnerId(pActor);
        if (primary >= 0L) pIds.Add(primary);
        long last = pActor.data.lover;
        if (last >= 0L) pIds.Add(last);
    }

    private static void EnqueueKin(Queue<KeyValuePair<long, int>> pQueue, long pId, int pDepth)
    {
        if (pId < 0L) return;
        pQueue.Enqueue(new KeyValuePair<long, int>(pId, pDepth));
    }

    /// <summary>死亡时一次快照个人层；只读 int 与特质 id，不每帧扫 Actor。</summary>
    private static void CapturePersonal(ReignRecord pRecord, Actor pActor)
    {
        if (pRecord == null || pActor == null || pActor.data == null) return;
        pRecord.personalKills = pActor.data.kills;
        pRecord.personalLoot = pActor.data.loot;
        pRecord.personalLevel = pActor.data.level;
        // 现场 traits 才是死亡时真正生效的特质；saved_traits 只在存档时刷新，
        // 最后一次存档之后获得的 evil/madness 不会在里面，不能优先用。
        IReadOnlyCollection<ActorTrait> traits = pActor.getTraits();
        if (traits != null)
        {
            int mask = 0;
            foreach (ActorTrait trait in traits)
                if (trait != null) mask |= TraitMask.FromId(trait.id);
            pRecord.traitMask = mask;
            return;
        }
        pRecord.traitMask = TraitMask.FromTraits(pActor.data.saved_traits);
    }

    /// <summary>在移除 Actor 前保留最终快照；切换世界的清理阶段不写入新账本。</summary>
    public static void CaptureBeforeDestroy(Actor pActor)
    {
        if (ReadOnly || !_world_ready || pActor == null || pActor.data == null || pActor.data.id < 0L) return;
        if (!pActor.isSapient() && !_graph.Contains(pActor.data.id)) return;
        RecordClanMembership(pActor);
        KinNode node = ToNode(pActor);
        node.alive = false;
        node.deathYear = pActor.data.died_time > 0.0
            ? Date.getYear(pActor.data.died_time)
            : Date.getCurrentYear();
        if (pActor.data.died_time > 0.0 && node.deathYear == Date.getCurrentYear() && BeginBiographyTraitChange(pActor).HasValue)
            RecordBiographyTraitBoundary(pActor, node.deathYear, "Death");
        StoreSnapshot(node);
    }

    public static void CaptureFounderLine(Actor pFounder)
    {
        if (ReadOnly || !_world_ready || !KinUtils.IsAvailable(pFounder)) return;
        // 原版 getChildren(false) 受当前亚种与存活子女计数限制，统一扫描后按父母 ID 构图。
        CaptureLivingActors();
        Touch(pFounder);
    }

    internal static int ActorBirthYear(ActorData pData) => Date.getYear(pData.created_time) - pData.age_overgrowth;

    private static KinNode ToNode(Actor pActor)
    {
        long parent1 = pActor.data.parent_id_1;
        long parent2 = pActor.data.parent_id_2;
        long father = KinUtils.GetFatherId(pActor);
        long mother = KinUtils.GetMotherId(pActor);
        bool alive = pActor.isAlive();
        return new KinNode
        {
            id = pActor.data.id,
            father = father,
            mother = mother,
            parent1 = parent1,
            parent2 = parent2,
            partner = KinUtils.GetPrimaryPartnerId(pActor),
            lastPartner = pActor.lover != null && pActor.lover.data != null
                ? pActor.lover.data.id : pActor.data.lover,
            female = pActor.data.sex == ActorSex.Female,
            birth = ActorBirthYear(pActor.data),
            generation = pActor.data.generation,
            name = pActor.data.name,
            alive = alive,
            deathYear = alive ? KinNode.UNKNOWN_BIRTH
                : pActor.data.died_time > 0.0 ? Date.getYear(pActor.data.died_time) : Date.getCurrentYear()
        };
    }

    // ------------------------------------------------------------ 继位记录

    // ------------------------------------------------------------ 法理上下文

    /// <summary>读出生时固化的法理上下文。旧档没有这条证据时返回 false，调用方禁止重新猜。</summary>
    public static bool TryGetContext(long pActorId, out LineageContext pContext)
    {
        pContext = LineageContext.Unknown(pActorId);
        if (pActorId < 0L) return false;

        LineageContext stored;
        if (!_contexts.TryGetValue(pActorId, out stored) || !stored.Valid) return false;

        pContext = stored;
        return true;
    }

    /// <summary>记录一份已固化的上下文（死者也保留）。</summary>
    public static void StoreContext(LineageContext pContext)
    {
        if (ReadOnly || !pContext.Valid) return;
        _contexts[pContext.ActorId] = pContext;
    }

    public static KingdomLedger Get(long pKingdomId, string pName)
    {
        if (ReadOnly) { KingdomLedger existing; return _kingdoms.TryGetValue(pKingdomId, out existing) ? existing : null; }
        KingdomLedger ledger;
        if (_kingdoms.TryGetValue(pKingdomId, out ledger))
        {
            if (!string.IsNullOrEmpty(pName)) ledger.name = pName;
            return ledger;
        }

        ledger = new KingdomLedger { kingdomId = pKingdomId, name = pName ?? string.Empty };
        _kingdoms[pKingdomId] = ledger;
        return ledger;
    }

    public static bool TryGet(long pKingdomId, out KingdomLedger pLedger)
    {
        return _kingdoms.TryGetValue(pKingdomId, out pLedger);
    }

    /// <summary>世界是否已经就绪。换世界/读档期间事件写入一律拒绝。</summary>
    public static bool WorldReady { get { return _world_ready; } }

    /// <summary>
    /// 当前在位者对应的那一任。
    ///
    /// 只认运行时 <c>kingdom.king</c>：原版 <c>setKing</c> 不写 <c>data.kingID</c>，
    /// 只有 <c>Kingdom.save()</c>（世界存档时）才把 king 写回 data；用 data.kingID
    /// 判断当前王，会把新王即位到下次存档之间的播报全部丢掉（D94）。
    /// 空位（king 为空或已死）返回 false；死亡/国体事件走 TryGetDeathRecord / TryGetLastRecord。
    /// </summary>
    public static bool TryGetReigningRecord(Kingdom pKingdom, out ReignRecord pRecord)
    {
        pRecord = null;
        if (pKingdom == null || pKingdom.data == null) return false;

        Actor king = pKingdom.king;
        if (king == null || king.data == null || !king.isAlive()) return false;

        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdom.getID(), out ledger) || ledger == null) return false;
        if (ledger.records == null || ledger.records.Count == 0) return false;

        ReignRecord record = ledger.records[ledger.records.Count - 1];
        if (record == null || record.toId != king.data.id || record.reignEndYear >= 0) return false;
        pRecord = record;
        return true;
    }

    internal static bool ImperialVacancyFollowsForeignWar(Kingdom kingdom)
    {
        if (!_kingdoms.TryGetValue(kingdom.getID(), out KingdomLedger ledger)) return false;
        for (int i = ledger.records.Count - 1; i >= 0; i--)
        {
            ReignRecord record = ledger.records[i];
            if (record == null || record.accessionKind == AccessionKinds.Provisional) continue;
            return record.deathForeignWarId >= 0L;
        }
        return false;
    }

    /// <summary>账本最后一任。国体/空位事件在无王时才用它。</summary>
    public static bool TryGetLastRecord(Kingdom pKingdom, out ReignRecord pRecord)
    {
        pRecord = null;
        if (pKingdom == null || pKingdom.data == null) return false;

        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdom.getID(), out ledger) || ledger == null) return false;
        if (ledger.records == null || ledger.records.Count == 0) return false;

        pRecord = ledger.records[ledger.records.Count - 1];
        return pRecord != null;
    }

    /// <summary>
    /// 死亡播报的挂载点。
    ///
    /// <c>removeKing()</c> 已把 king 置空，不能再走 TryGetReigningRecord。
    /// 优先按播报里的死者名（special2）从账本倒序找同名的最近一任：
    /// 这样「老王退位后才死」不会被挂到刚即位的新王头上。
    /// 名字缺失时，只有确实无王才退最后一任；有活王就不猜。
    /// </summary>
    public static bool TryGetDeathRecord(Kingdom pKingdom, string pKingName, out ReignRecord pRecord)
    {
        pRecord = null;
        if (pKingdom == null || pKingdom.data == null) return false;

        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdom.getID(), out ledger) || ledger == null) return false;
        if (ledger.records == null || ledger.records.Count == 0) return false;

        string name = (pKingName ?? string.Empty).Trim();
        if (name.Length > 0)
        {
            for (int i = ledger.records.Count - 1; i >= 0; i--)
            {
                ReignRecord record = ledger.records[i];
                if (record == null) continue;
                if (record.toName == name)
                {
                    pRecord = record;
                    return true;
                }
            }
            return false;
        }

        Actor king = pKingdom.king;
        if (king != null && king.data != null && king.isAlive()) return false;

        pRecord = ledger.records[ledger.records.Count - 1];
        return pRecord != null;
    }

    /// <summary>
    /// 按 actor id 找他的那一任（最近一条 toId 命中）。复辟的人会有两条同 toId 的记录，
    /// 取最后一条——那才是这次死亡真正结束的那一任。
    /// </summary>
    public static bool TryGetRecordForActor(long pKingdomId, long pActorId, out ReignRecord pRecord)
    {
        pRecord = null;
        if (pActorId < 0L) return false;

        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdomId, out ledger) || ledger == null) return false;
        if (ledger.records == null) return false;

        for (int i = ledger.records.Count - 1; i >= 0; i--)
        {
            ReignRecord record = ledger.records[i];
            if (record != null && record.toId == pActorId)
            {
                pRecord = record;
                return true;
            }
        }
        return false;
    }

    public static bool TryGetRecordForActor(Kingdom pKingdom, long pActorId, out ReignRecord pRecord)
    {
        pRecord = null;
        if (pKingdom == null || pKingdom.data == null) return false;
        return TryGetRecordForActor(pKingdom.getID(), pActorId, out pRecord);
    }

    /// <summary>
    /// 旧播报没有 unit_id 时按「王国 + 死亡年」找唯一一任。
    /// 零命中或多命中都返回 false：宁可保留原句，也不把死亡安到同名同年的别人头上。
    /// </summary>
    public static bool TryGetUniqueDeathRecord(long pKingdomId, int pYear, out ReignRecord pRecord)
    {
        pRecord = null;

        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdomId, out ledger) || ledger == null) return false;
        if (ledger.records == null) return false;

        for (int i = 0; i < ledger.records.Count; i++)
        {
            ReignRecord record = ledger.records[i];
            if (record == null) continue;
            if (!record.posthumousFinalized || record.deathYear != pYear) continue;
            if (pRecord != null) { pRecord = null; return false; }
            pRecord = record;
        }
        return pRecord != null;
    }

    /// <summary>
    /// 死亡源头冻结（Q47 / D108）：Actor 还活着、城市还没被清掉时把事实拍下来，顺手定谥。
    ///
    /// 死因由 DeathFacts 在死亡现场定档（战殁 / 兵害 / 被弑 / 兽害 / 疫 / 自然），
    /// 这里只落死亡年、享年、死亡城、死因与那句冻结文本。
    /// 幂等：同一任已经冻结过就直接返回，不重复定谥、不改写死亡年。
    /// </summary>
    public static ReignRecord FreezeDeath(Kingdom pKingdom, Actor pActor, DeathFact pFact)
    {
        if (ReadOnly || !_world_ready || pActor == null || pActor.data == null) return null;
        ReignRecord record;
        if (!TryGetRecordForActor(pKingdom, pActor.data.id, out record)) return null;
        FreezeDeathRecord(pKingdom == null ? -1L : pKingdom.getID(), pKingdom, record, pActor, pFact, false);
        return record;
    }

    /// <summary>源头确认死亡后提交；调用方必须在 Actor.die 的成功 postfix 调用。</summary>
    public static int FreezeHistoricalDeath(Actor pActor, DeathFact pFact)
    {
        if (ReadOnly || !_world_ready || pActor == null || pActor.data == null) return 0;
        if (ReferenceEquals(pActor, _coupExecutionVictim)) pFact = _coupExecutionDeath;
        List<HistoricalReign> entries;
        if (!_actorReigns.TryGetValue(pActor.data.id, out entries)) return 0;
        int count = 0;
        foreach (HistoricalReign entry in entries)
        {
            if (entry.record.deathActorId >= 0L) continue;
            Kingdom kingdom = World.world == null || World.world.kingdoms == null ? null : World.world.kingdoms.get(entry.kingdomId);
            FreezeDeathRecord(entry.kingdomId, kingdom, entry.record, pActor, pFact, true);
            count++;
        }
        return count;
    }

    /// <summary>全图自动名号占位：末字供择稀，完整双字供限次。敕令有独立的同朝校验。</summary>
    internal static PosthumousGlobalUsage TitleUsage()
    {
        if (_titleUsage != null) return _titleUsage;
        var usage = new PosthumousGlobalUsage();
        foreach (KingdomLedger ledger in _kingdoms.Values)
            foreach (ReignRecord item in ledger.records)
            {
                if (item == null) continue;
                usage.RecordTitle(item.posthumous);
                if (item.revisedPosthumous != item.posthumous) usage.RecordTitle(item.revisedPosthumous);
            }
        _titleUsage = usage;
        return usage;
    }

    private static int WorldSize(int count) => count > 0 ? count : -1;

    private static void CaptureEndWorldSize(ReignRecord record)
    {
        int land = WorldSize(WorldLand());
        int population = WorldSize(WorldSapientPopulation());
        if (land >= 0) record.endWorldLand = land;
        if (population >= 0) record.endWorldPop = population;
    }

    private static void CaptureOffspring(ReignRecord record, long actorId)
    {
        if (!_graph.Contains(actorId)) return;
        if (!KinIndex.For(_graph).TryGetAllChildren(actorId, out List<long> children))
        {
            record.offspringCount = 0;
            record.livingOffspringCount = 0;
            return;
        }

        record.offspringCount = children.Count;
        int living = 0;
        foreach (long id in children)
        {
            if (!_graph.TryGet(id, out KinNode child)) return;
            if (child.alive) living++;
        }
        record.livingOffspringCount = living;
    }

    private static bool ApplyPosthumousRevision(ReignRecord record, PosthumousRevision revision)
    {
        if (revision == null || revision.Year < record.revisedPosthumousYear) return false;
        if (record.revisedPosthumousKind == revision.Kind && record.revisedPosthumousYear == revision.Year
            && record.revisedPosthumousActor == revision.Issuer && record.revisedPosthumous == revision.Word) return false;
        record.revisedPosthumous = revision.Word;
        record.revisedPosthumousReason = revision.Reason;
        record.revisedPosthumousYear = revision.Year;
        record.revisedPosthumousActor = revision.Issuer;
        record.revisedPosthumousKind = revision.Kind;
        _titleUsage = null;
        return true;
    }

    internal static void ReviseUsurpedPredecessor(ReignTitling.TitleScope scope, ReignRecord predecessor, ReignRecord usurper)
    {
        if (predecessor == null || usurper == null || !AccessionKinds.EndsDynastyByUsurpation(usurper.accessionKind)
            || usurper.fromId != predecessor.toId || predecessor.dynastyIndex <= 0
            || usurper.dynastyIndex == predecessor.dynastyIndex || predecessor.deathYear <= 0
            || !predecessor.posthumousFinalized || string.IsNullOrEmpty(predecessor.posthumous)) return;

        int year = Math.Max(usurper.year, predecessor.deathYear);
        PosthumousRevisionInput input = ReignTitling.RevisionSubject(scope, predecessor, year, usurper.toName);
        input.usurped = input.formerLastRuler = true;
        if (ApplyPosthumousRevision(predecessor, PosthumousModelCore.EvaluateUsurperRevision(input)))
        {
            _historyRevision++;
            RequestChronicleFlush();
        }
    }

    private static void FreezeDeathRecord(long kingdomId, Kingdom kingdom, ReignRecord record, Actor actor, DeathFact fact, bool strict)
    {
        if (record.deathActorId >= 0L) return;
        CapturePersonal(record, actor);
        CaptureBeforeDestroy(actor);
        int year = fact.year > 0 ? fact.year : strict ? -1 : actor.data.died_time > 0.0 ? Date.getYear(actor.data.died_time) : Date.getCurrentYear();
        int age = fact.age > 0 ? fact.age : strict ? -1 : actor.getAge();
        string city = !string.IsNullOrEmpty(fact.city) ? fact.city : actor.city == null ? string.Empty : actor.city.name ?? string.Empty;
        record.deathActorId = actor.data.id;
        record.deathYear = year > 0 ? year : -1;
        record.deathAge = age > 0 ? age : -1;
        record.deathCity = city;
        record.deathCause = string.IsNullOrEmpty(fact.cause) ? ChronicleText.DeathCauseUnknown : fact.cause;
        // D213：只有兽害档记凶手细分；其余档即使带 foe（旧 attackedBy 残留）也不落盘，免得误读。
        if (record.deathCause == ChronicleText.DeathCauseBeast)
        {
            record.deathFoe = fact.foe ?? string.Empty;
            record.deathFoeId = fact.foeId ?? string.Empty;
        }
        if (record.reignEndYear < 0 && year > 0)
            EndReignRecord(kingdom, record, year, ReignEndKind.Death, ReignEndKind.Death);
        else if (!record.posthumousFinalized && year > 0 && year == Date.getCurrentYear())
            CaptureEndWorldSize(record);
        if (record.deathCause == ChronicleText.DeathCauseBattle && fact.foreignWarId >= 0L
            && fact.foreignWarVictimKingdomId == kingdomId && record.endKind == ReignEndKind.Death)
            record.deathForeignWarId = fact.foreignWarId;
        KingdomLedger ledger;
        _kingdoms.TryGetValue(kingdomId, out ledger);
        if (!record.posthumousFinalized)
        {
            CaptureOffspring(record, actor.data.id);
            if (AccessionKinds.IsUsurpation(record.accessionKind) && !record.IsRebelLeader
                && string.IsNullOrEmpty(record.posthumous))
            {
                record.frozenCoupPosthumous = ReignTitling.FreezePosthumousEvidence(
                    ReignTitling.Scope(ledger), record, record.EndYear(year));
                int adjudicationYear = Date.getCurrentYear();
                if (TryGetReigningRecord(kingdom, out ReignRecord court))
                    SettleCoupPosthumous(ledger, record, court, adjudicationYear);
                if (!record.posthumousFinalized)
                    SettleCoupPosthumousAfterRestoration(ledger, record, adjudicationYear);
                RequestChronicleFlush();
            }
            else
                FinalizeDeathTitles(ledger, record, year);
        }
        if (!string.IsNullOrEmpty(record.deathNarrative)) return;
        CountryRecord country;
        string name = _countries.TryGetValue(kingdomId, out country) ? country.Name() : ledger == null ? string.Empty : ledger.name;
        string formal = record.IsRebelLeader ? record.restorationRole : ChronicleText.WorldTitle(ReignTitling.RegnalFromInitial(record), name, record.realm);
        record.deathNarrative = ChronicleText.DeathSentence(formal, record.toName, fact, city, record.deathAge,
            ChronicleText.StableSeed(kingdomId, actor.data.id, year, record.deathCause));
    }

    private static void FinalizeDeathTitles(KingdomLedger ledger, ReignRecord record, int year)
    {
        var scope = ReignTitling.Scope(ledger);
        if (!record.IsRebelLeader && string.IsNullOrEmpty(record.posthumous))
        {
            PosthumousOutcome outcome = ReignTitling.Posthumous(scope, record, record.EndYear(year), TitleUsage());
            record.posthumous = outcome.Word;
            record.posthumousReason = outcome.ReasonText;
            record.posthumousNature = (int)outcome.Nature;
            record.posthumousSenseId = outcome.SenseId;
            record.posthumousLiterary = outcome.IsLiterary ? 1 : 0;
            _titleUsage = null;
        }
        record.posthumousFinalized = true;
        if (string.IsNullOrEmpty(record.temple))
            record.temple = ReignTitling.Temple(scope, record, ReignTitling.UsedTemples(scope, record));
        int index = ledger == null ? -1 : ledger.records.IndexOf(record);
        if (index >= 0 && index + 1 < ledger.records.Count)
            ReviseUsurpedPredecessor(scope, record, ledger.records[index + 1]);
    }

    private static bool IsDirectLine(Dictionary<long, AncestorStep> ancestors, long root) =>
        root > 0L && ancestors.ContainsKey(root);

    private static void SettleCoupPosthumous(KingdomLedger ledger, ReignRecord subject, ReignRecord court,
        int year, Dictionary<long, AncestorStep> ancestors = null)
    {
        if (ledger == null || subject == null || court == null || subject.deathActorId < 0L && subject.deathYear <= 0
            || subject.deathYear > year || court.IsRebelLeader || court.accessionKind == AccessionKinds.Provisional
            || court.toId == subject.toId || !AccessionKinds.IsUsurpation(subject.accessionKind)) return;

        ancestors ??= _graph.Ancestors(court.toId, -1);
        bool originalRuler = court.toId == subject.fromId;
        bool ownLine = IsDirectLine(ancestors, subject.toId);
        bool displacedLine = IsDirectLine(ancestors, subject.fromId);
        if (!originalRuler && ownLine && displacedLine) return;
        if (!originalRuler && ownLine)
        {
            if (subject.frozenCoupPosthumous == null || subject.posthumousFinalized) return;
            subject.posthumousFromOwnLine = true;
            FinalizeDeathTitles(ledger, subject, year);
        }
        else if (originalRuler || displacedLine)
        {
            if (!subject.posthumousFinalized)
                FinalizeDeathTitles(ledger, subject, year);
            else if (subject.revisedPosthumousKind != PosthumousModelCore.DisplacedLineRevision)
            {
                var input = ReignTitling.RevisionSubject(ReignTitling.Scope(ledger), subject, year, court.toName,
                    restoreUsurpationEvidence: true);
                if (ApplyPosthumousRevision(subject, PosthumousModelCore.EvaluateDisplacedLineRevision(input)))
                {
                    _historyRevision++;
                    RequestChronicleFlush();
                }
            }
        }
    }

    private static void SettleCoupPosthumousAtAccession(KingdomLedger ledger, ReignRecord court, int year,
        int restoredDynasty = -1)
    {
        Dictionary<long, AncestorStep> ancestors = null;
        for (int i = 0; i < ledger.records.Count; i++)
        {
            ReignRecord subject = ledger.records[i];
            if (subject == null || subject == court || (!subject.posthumousFinalized && subject.frozenCoupPosthumous == null)
                || !AccessionKinds.IsUsurpation(subject.accessionKind)) continue;
            if (restoredDynasty > 0)
            {
                ReignRecord displaced = i > 0 ? ledger.records[i - 1] : null;
                if (displaced?.toId != subject.fromId || displaced.dynastyIndex != restoredDynasty) continue;
            }
            ancestors ??= _graph.Ancestors(court.toId, -1);
            SettleCoupPosthumous(ledger, subject, court, year, ancestors);
        }
    }

    public static ReignRecord EndReign(Kingdom pKingdom, Actor pActor, string pEndKind)
    {
        if (ReadOnly || !_world_ready || pKingdom == null || pActor == null || pActor.data == null) return null;
        ReignRecord record;
        if (!TryGetRecordForActor(pKingdom, pActor.data.id, out record)) return null;
        EndReignRecord(pKingdom, record, Date.getCurrentYear(), pEndKind, "Lifecycle");
        return record;
    }

    private static void EndReignRecord(Kingdom kingdom, ReignRecord record, int year, string kind, string source)
    {
        if (record == null || record.reignEndYear >= 0 || record.endSnapshotFinalized) return;
        record.reignEndYear = year;
        record.prestigeBaseline = null;
        record.endKind = kind ?? ReignEndKind.Unknown;
        record.endSource = source;
        if (year == Date.getCurrentYear()) CaptureEndWorldSize(record);
        // 帝号随国（5.8.8）：卸任当年该国已称帝，王号收尾就写「帝」，此后不再改。
        CountryRecord country;
        record.imperial = kingdom != null
            && TryGetCountry(kingdom.getID(), out country)
            && country != null && country.regime == 1;
        if (kingdom != null)
        {
            int cities, land, population, troops;
            string capital;
            ReadRealmStats(kingdom, out cities, out land, out population, out troops, out capital);
            if (cities >= 0) record.endCities = cities;
            // 峰值不低于任何一次快照：年度观察可能赶不上卸任当年落的城（save4 有 4 例峰值 < 卸任城数）。
            if (record.endCities > record.peakCities) record.peakCities = record.endCities;
            if (population >= 0) record.endPopulation = population;
            if (land >= 0)
            {
                record.endLand = land;
                record.peakLand = Math.Max(record.peakLand, land);
            }
            if (troops >= 0) record.endTroops = troops;
            record.endCapital = capital ?? string.Empty;
            record.statsKnown &= cities >= 0 && population >= 0;
        }
        else record.statsKnown = false;
        record.endSnapshotFinalized = true;
    }

    // ------------------------------------------------------------ P5 事件流水

    /// <summary>
    /// 记一条法统事件。返回写入的事件（便于调用方补充字段）；世界未就绪时返回 null。
    /// </summary>
    public static LedgerEvent RecordLedgerEvent(Kingdom pKingdom, string pKind, long pFromId,
        long pToId, string pNote, AccessionContext pContext = null)
    {
        if (ReadOnly || !_world_ready || pKingdom == null || pKingdom.data == null) return null;

        KingdomLedger ledger = Get(pKingdom.getID(), pKingdom.name);
        LedgerEvent item = new LedgerEvent();
        return AppendLedgerEvent(ledger, item, pKind, pFromId, pToId, pNote, pContext);
    }

    private static LedgerEvent AppendLedgerEvent(KingdomLedger ledger, LedgerEvent item, string pKind,
        long pFromId, long pToId, string pNote, AccessionContext pContext = null)
    {
        item.seq = ledger.ledgerEvents.Count + 1;
        item.year = Date.getCurrentYear();
        item.kind = pKind ?? string.Empty;
        item.kingdomId = ledger.kingdomId;
        item.dynastyIndex = _countries.TryGetValue(ledger.kingdomId, out CountryRecord country)
            ? country.Current()?.index ?? -1 : -1;
        item.fromId = pFromId;
        item.toId = pToId;
        item.note = pNote ?? string.Empty;
        item.transactionId = (pContext ?? AccessionContextBridge.Current).TransactionId;

        ledger.ledgerEvents.Add(item);
        if (ledger.ledgerEvents.Count > MAX_LEDGER_EVENTS)
        {
            ledger.ledgerEvents.RemoveRange(0, ledger.ledgerEvents.Count - MAX_LEDGER_EVENTS);
        }

        return item;
    }

    /// <summary>
    /// 群雄逐鹿：记自立城清单、新国 id 清单与清君侧开战家数（宪法 11.18）。
    /// 不再接收 roll：现行规则没有全国骰值（FILE_VERSION 14 及以前写入的旧 roll 只在读档时保留）。
    ///
    /// note 是史官口径，直接进国史法统流水：只写发生了什么（国无嗣、强藩争立、强藩举兵），
    /// 不写「家」「a/b」这类内部计数——wars、cities、newKingdoms 另有字段，
    /// 由 LineageReport 自己渲染（见 LineageReport.cs 的「法统事件」小节）。
    /// </summary>
    public static LedgerEvent RecordSchism(Kingdom pKingdom, long pPreviousId,
        IList<long> pCityIds, IList<long> pNewKingdomIds, int pWarCount = 0, int pCause = -1,
        string pNote = null)
    {
        // -1保留旧调用口径；生产新事件显式传原因，不改旧文本。
        // 旗号只在真的开战（wars>0）时才写；全部开战失败时只记争立，不虚报「举兵」。
        string note = pCause == 0 ? "国无嗣，强藩争立" :
            pCause == 1 ? (pWarCount > 0 ? "幼主践祚，强藩举兵，声言清君侧" : "幼主践祚，强藩争立") :
            pCause == 2 ? (pWarCount > 0 ? "异姓承统，强藩举兵，声言清君侧" : "异姓承统，强藩争立") :
            "国无嗣，诸城自立";
        if (pCause < 0 && pWarCount > 0) note += "；强藩举兵，声言清君侧";
        // 断统分地不是清君侧：没有旗号、没有战事，史官口径由调用方给（宪法 5.7.10）。
        if (!string.IsNullOrEmpty(pNote)) note = pNote;
        LedgerEvent item = RecordLedgerEvent(pKingdom, "DynasticSchism", pPreviousId, -1L, note);
        if (item == null) return null;

        item.wars = pWarCount;
        item.cities = JoinIds(pCityIds);
        item.newKingdoms = JoinIds(pNewKingdomIds);
        return item;
    }

    public static LedgerEvent RecordPending(Kingdom pKingdom, long pPreviousId, string pReason)
    {
        // 原因码是内核的诊断码（SuccessionKernel），落进史书 note 前翻成中文。
        return RecordLedgerEvent(pKingdom, "SuccessionPending", pPreviousId, -1L,
            PendingNote(pReason));
    }

    /// <summary>空位原因码 → 史书 note。未知码原样保留，方便核对。</summary>
    private static string PendingNote(string pReason)
    {
        switch (pReason)
        {
            case "LORDS_NOT_ELIGIBLE": return "诸城主皆不合格";
            case "NO_QUALIFIED_MALE": return "无合格继承人";
            default: return pReason ?? string.Empty;
        }
    }

    /// <summary>宗族事件（继承、无宗子、分宗）。不挂某个王国，存顶层 clanEvents。</summary>
    public static LedgerEvent RecordClanEvent(Clan pClan, string pKind, long pFromId, long pToId,
        string pNote, AccessionContext pContext = null)
    {
        if (ReadOnly || !_world_ready || pClan == null || pClan.data == null) return null;

        LedgerEvent item = new LedgerEvent();
        item.seq = _clanEvents.Count + 1;
        item.year = Date.getCurrentYear();
        item.kind = pKind ?? string.Empty;
        item.clanId = pClan.getID();
        item.fromId = pFromId;
        item.toId = pToId;
        item.note = pNote ?? string.Empty;
        item.transactionId = (pContext ?? AccessionContextBridge.Current).TransactionId;

        _clanEvents.Add(item);
        if (_clanEvents.Count > MAX_CLAN_EVENTS)
        {
            _clanEvents.RemoveRange(0, _clanEvents.Count - MAX_CLAN_EVENTS);
        }

        return item;
    }

    // ------------------------------------------------------------ 氏族档案（v15 / D151）

    /// <summary>全部氏族档案的只读快照（含已消亡）。UI/导出用；写入走 EnsureClan/ObserveClans/CloseClan。</summary>
    public static IReadOnlyList<ClanRecord> Clans()
    {
        return new List<ClanRecord>(_clans.Values);
    }

    public static bool TryGetClan(long pClanId, out ClanRecord pRecord)
    {
        pRecord = null;
        if (pClanId < 0L) return false;
        return _clans.TryGetValue(pClanId, out pRecord);
    }

    /// <summary>按 id 取档案；不存在返回 null。UI 与报告用。</summary>
    public static ClanRecord FindClan(long pClanId)
    {
        ClanRecord record;
        return pClanId >= 0L && _clans.TryGetValue(pClanId, out record) ? record : null;
    }

    /// <summary>
    /// 建一条氏族档案（立族时调用）。已有档案时只补缺：不覆盖始祖、不把已终族的终年改回存续。
    /// 立族年只认真正的建族钩子；<paramref name="pFoundedKnown"/> 为 false 时只写始见年。
    /// </summary>
    public static ClanRecord EnsureClan(Clan pClan, long pFounderId, string pFounderName,
        bool pFoundedKnown)
    {
        if (pClan == null || pClan.getID() < 0L) return null;
        // 只读态（档版本高于本版 / 上次读档隔离了坏档）不写内存：Save 反正会整份跳过，
        // 改了只是白做，还会让界面显示一份永远不会落盘的档案（审查 N5）。
        if (ReadOnly) return null;
        int year = Date.getCurrentYear();
        ClanRecord record;
        if (!_clans.TryGetValue(pClan.getID(), out record))
        {
            record = new ClanRecord();
            record.clanId = pClan.getID();
            record.firstSeenYear = year;
            _clans[record.clanId] = record;
        }

        record.NoteName(pClan.name);
        if (record.firstSeenYear < 0) record.firstSeenYear = year;

        if (record.founderId < 0L && pFounderId >= 0L)
        {
            record.founderId = pFounderId;
            record.founderName = pFounderName ?? string.Empty;
        }

        if (!record.ended && !record.foundedKnown && pFoundedKnown)
        {
            record.foundedKnown = true;
            record.foundedYear = year;
            record.memberHistoryComplete = true;
        }

        // 地图仍存的宗支是可直接核对的事实。建支、旧档观察和移除前补档共用这里，
        // 趁 Clan 对象还在补齐父宗；对象移除后，根宗解析继续读取这条档案。
        if (pClan.data != null)
        {
            if (WorldReady && !record.ended && (record.founderCityId < 0L || record.founderCityName.Length == 0))
                CaptureFoundingCity(record, pClan.data);
            pClan.data.get(DataS.parent_clan_id, out long parentId, -1L);
            RecordClanParent(record.clanId, parentId);
        }
        return record;
    }

    /// <summary>分家的族际关系（子族一侧记父族；父族查询时反向匹配）。</summary>
    public static void RecordClanParent(long pClanId, long pParentClanId)
    {
        if (ReadOnly || pClanId < 0L || pParentClanId < 0L || pClanId == pParentClanId) return;
        ClanRecord record;
        if (!_clans.TryGetValue(pClanId, out record)) return;
        if (record.parentClanId < 0L) record.parentClanId = pParentClanId;
    }

    /// <summary>婚姻形成的一族对一族的亲家关系；同一对人同年只记一条。</summary>
    public static void RecordClanMarriage(long pFromClanId, long pToClanId,
        long pPersonAId, long pPersonBId)
    {
        if (pFromClanId < 0L || pToClanId < 0L || pFromClanId == pToClanId) return;
        if (ReadOnly) return;

        // 归一化方向：结伴事件在双方各触发一次（A→B 与 B→A），
        // 不归一就会记成两条反向的关系，目录里同一桩婚事出现两遍。
        long from_clan = pFromClanId;
        long to_clan = pToClanId;
        long person_a = pPersonAId;
        long person_b = pPersonBId;
        if (from_clan > to_clan)
        {
            long swap = from_clan;
            from_clan = to_clan;
            to_clan = swap;
            swap = person_a;
            person_a = person_b;
            person_b = swap;
        }

        ClanTie tie = new ClanTie();
        tie.kind = ClanTieKind.Marriage;
        tie.fromClanId = from_clan;
        tie.toClanId = to_clan;
        tie.personAId = person_a;
        tie.personBId = person_b;
        tie.year = Date.getCurrentYear();
        if (!_clanTieKeys.Add(TieKey(tie))) return;
        // v16 起关系表不裁（D177）：一桩婚一条、约 90 字节，长局里也只有几千条；
        // 亲家档案与国史都是按族查，不扫全表。
        _clanTies.Add(tie);
    }

    /// <summary>
    /// 某族参与的全部关系（婚姻双向 + 分家）。
    /// 分家不落表，由 <see cref="ClanRecord.parentClanId"/> 派生：档案本身永不裁剪，
    /// 而事件流水裁到 <see cref="MAX_CLAN_EVENTS"/> 之后早期分家会被一起丢掉（审查 S2）。
    /// </summary>
    public static IReadOnlyList<ClanTie> ClanTies(long pClanId)
    {
        List<ClanTie> result = new List<ClanTie>();
        if (pClanId < 0L) return result;
        for (int i = 0; i < _clanTies.Count; i++)
        {
            ClanTie tie = _clanTies[i];
            if (tie != null && (tie.fromClanId == pClanId || tie.toClanId == pClanId)) result.Add(tie);
        }

        foreach (KeyValuePair<long, ClanRecord> pair in _clans)
        {
            ClanRecord record = pair.Value;
            if (record == null || record.parentClanId < 0L) continue;
            if (record.parentClanId != pClanId && record.clanId != pClanId) continue;
            ClanTie tie = new ClanTie();
            tie.kind = ClanTieKind.Branch;
            tie.fromClanId = record.parentClanId;
            tie.toClanId = record.clanId;
            tie.year = record.foundedYear > 0 ? record.foundedYear : record.firstSeenYear;
            result.Add(tie);
        }

        return result;
    }

    /// <summary>
    /// 年度巡检：为现存的每一族补档案、记人数峰值，并记下族名沿革。
    /// 只读世界状态，不做任何族籍/规则决定。
    /// </summary>
    public static int ObserveClans()
    {
        if (World.world == null || World.world.clans == null) return 0;
        if (ReadOnly) return 0;
        var census = CollectClanCensus();
        int touched = 0;
        int year = Date.getCurrentYear();
        List<Clan> living = World.world.clans.list;
        if (living == null) return 0;
        for (int i = 0; i < living.Count; i++)
        {
            Clan clan = living[i];
            if (clan == null) continue;
            ClanRecord record = EnsureClan(clan, GetClanFounderId(clan), GetClanFounderName(clan), false);
            if (record == null || record.ended) continue;
            record.NoteName(clan.name);
            int size;
            if (!census.Counts.TryGetValue(clan.getID(), out size)) size = 0;
            record.lastSize = size;
            if (size > record.peakSize) record.peakSize = size;
            if (string.IsNullOrWhiteSpace(record.surname)) record.surname = KinUtils.GetClanSurname(clan);
            census.Places.TryGetValue(record.clanId, out var cities);
            ObserveClanLocality(record, year, ClanRenownCore.Tier(clan.data.renown), cities ?? EmptyResidences);
            touched++;
        }

        // 补录先就位、后立族的在任皇帝；年度巡检在任职事务之外采集。
        if (World.world.kingdoms != null)
            foreach (Kingdom kingdom in World.world.kingdoms.list) RecordImperialRuler(kingdom);
        return touched;
    }

    /// <summary>
    /// 氏族消失（唯一生产入口）：先补档案再冻结。建族与消亡之间可能没赶上年度巡检，
    /// 所以这里用移除前的 Clan 本体补一条记录；立族年仍按「未确认」写，不猜。
    /// </summary>
    public static void CloseClan(Clan pClan, string pEndKind)
    {
        if (pClan == null || !WorldReady) return;
        ClanRecord record = EnsureClan(pClan, GetClanFounderId(pClan), GetClanFounderName(pClan), false);
        if (record == null) return;
        record.NoteName(pClan.name);
        FreezeClan(record, pEndKind);
    }

    /// <summary>按 id 冻结；档案不存在时什么也不做（旧档里没有记录的族不强造）。</summary>
    public static void CloseClan(long pClanId, string pEndKind)
    {
        ClanRecord record;
        if (pClanId < 0L || !_clans.TryGetValue(pClanId, out record) || record == null) return;
        FreezeClan(record, pEndKind);
    }

    private static void FreezeClan(ClanRecord record, string pEndKind)
    {
        if (record == null || record.ended || ReadOnly) return;
        record.ended = true;
        record.endedYear = Date.getCurrentYear();
        record.endKind = string.IsNullOrEmpty(pEndKind) ? ClanEndKind.Disbanded : pEndKind;
        if (record.endedYear < record.firstSeenYear) record.endedYear = record.firstSeenYear;
    }

    private static long GetClanFounderId(Clan pClan)
    {
        return pClan == null || pClan.data == null ? -1L : pClan.data.founder_actor_id;
    }

    private static string GetClanFounderName(Clan pClan)
    {
        if (pClan == null || pClan.data == null) return string.Empty;
        return pClan.data.founder_actor_name ?? string.Empty;
    }

    private static bool ValidTie(ClanTie pTie)
    {
        return pTie != null && !string.IsNullOrEmpty(pTie.kind)
               && pTie.fromClanId >= 0L && pTie.toClanId >= 0L
               && pTie.fromClanId != pTie.toClanId;
    }

    private static string TieKey(ClanTie pTie)
    {
        return pTie.kind + "|" + pTie.fromClanId + "|" + pTie.toClanId + "|" +
               pTie.personAId + "|" + pTie.personBId + "|" + pTie.year;
    }

    // ------------------------------------------------------------ 国家档案（v9）

    /// <summary>全部国家档案的只读快照。UI/导出用；写入一律走 RecordCountry*。</summary>
    public static IReadOnlyList<CountryRecord> Countries()
    {
        return new List<CountryRecord>(_countries.Values);
    }

    public static bool TryGetCountry(long pKingdomId, out CountryRecord pRecord)
    {
        pRecord = null;
        if (pKingdomId < 0L) return false;
        return _countries.TryGetValue(pKingdomId, out pRecord);
    }

    /// <summary>某国的国家级事件（按写入顺序）。亡国后仍可按 id 查询；走按国索引，不扫全表。</summary>
    public static IReadOnlyList<CountryEvent> CountryEvents(long pKingdomId)
    {
        if (pKingdomId < 0L) return NoCountryEvents;
        List<CountryEvent> bucket;
        return _countryEventsByKingdom.TryGetValue(pKingdomId, out bucket) ? bucket : NoCountryEvents;
    }

    /// <summary>把一条国家事件挂进按国索引；两处写入点（读档回灌、RecordCountryEvent）共用。</summary>
    private static void IndexCountryEvent(CountryEvent pItem)
    {
        if (pItem == null || pItem.kingdomId < 0L) return;
        List<CountryEvent> bucket;
        if (!_countryEventsByKingdom.TryGetValue(pItem.kingdomId, out bucket))
        {
            bucket = new List<CountryEvent>();
            _countryEventsByKingdom[pItem.kingdomId] = bucket;
        }
        bucket.Add(pItem);
        IndexCityTransfer(pItem);
    }

    /// <summary>
    /// 首次观测到某国（或刷新最后记录到的国名）。只更新档案，不写事件：
    /// 被动观测不等于建国，也不等于改名（D103/f、D103/g）。世界未就绪或身份非法时返回 null。
    /// </summary>
    public static CountryRecord ObserveCountry(long pKingdomId, string pName)
    {
        if (ReadOnly || !_world_ready) return null;
        return EnsureCountry(pKingdomId, pName, Date.getCurrentYear());
    }

    /// <summary>
    /// 写一条国家级结构事件；该国尚无档案时先建档（firstSeen 取事件年）。
    /// 返回新事件；世界未就绪、身份非法或幂等键重复时返回 null。
    /// 改朝有稳定朝次时按 (kingdomId, kind, dynastyIndex) 去重；其余事件按
    /// (kingdomId, kind, year, relatedKingdomId, cityId, oldName, newName) 去重。
    /// note 不参与去重：同一事实换个说法重复投递仍只落一条。
    /// </summary>
    public static CountryEvent RecordCountryEvent(long pKingdomId, string pKind, int pYear,
        long pRelatedKingdomId, long pCityId, string pCityName, string pOldName, string pNewName,
        string pNote, string pRelatedKingdomName = null, int pDynastyIndex = -1,
        long pImperialClaimantId = -1L, long pImperialClaimantReignId = -1L, string pRemovalEvidence = null,
        long pCoupAttemptId = -1L, CountryEvent pTransfer = null)
    {
        if (ReadOnly || !_world_ready || pKingdomId < 0L || string.IsNullOrEmpty(pKind)) return null;

        CountryRecord record;
        _countries.TryGetValue(pKingdomId, out record);
        string eventName = pNewName ?? string.Empty;
        if (eventName.Length == 0 && record != null) eventName = record.Name();

        // 先判重、再建档/建对象：重复投递不改档案、也不分配将被丢弃的 CountryEvent。
        CountryEventKey key = new CountryEventKey(pKingdomId, pKind, pYear, pRelatedKingdomId,
            pCityId, pOldName, eventName, pDynastyIndex, pCoupAttemptId);
        if (pTransfer == null && !_countryEventKeys.Add(key)) return null;

        // 有稳定朝次的历史补记只挂回原朝，事件中的旧朝名称不能覆盖当前朝名称。
        bool historicalDynasty = pDynastyIndex > 0 && record?.Current() != null && record.Current().index != pDynastyIndex;
        EnsureCountry(pKingdomId, historicalDynasty ? null : pNewName, pYear);
        CountryEvent item = new CountryEvent
        {
            id = _nextCountryEventId++,
            dynastyIndex = pDynastyIndex,
            imperialClaimantId = pImperialClaimantId,
            imperialClaimantReignId = pImperialClaimantReignId,
            year = pYear,
            kind = pKind,
            kingdomId = pKingdomId,
            relatedKingdomId = pRelatedKingdomId,
            relatedKingdomName = pRelatedKingdomName ?? string.Empty,
            cityId = pCityId,
            cityName = pCityName ?? string.Empty,
            oldName = pOldName ?? string.Empty,
            newName = eventName,
            note = pNote ?? string.Empty,
            coupAttemptId = pCoupAttemptId,
            removalEvidence = pRemovalEvidence ?? string.Empty,
            cityTransferId = pTransfer?.cityTransferId ?? -1,
            warId = pTransfer?.warId ?? -1L,
            cityWasCapital = pTransfer?.cityWasCapital,
            cityTransferKind = pTransfer?.cityTransferKind ?? string.Empty,
            capturingKingdomId = pTransfer?.capturingKingdomId ?? -1L,
            capturingKingdomName = pTransfer?.capturingKingdomName ?? string.Empty,
            recoveredByKingdomId = pTransfer?.recoveredByKingdomId ?? -1L,
            recoveredFormerCapital = pTransfer?.recoveredFormerCapital
        };
        _countryEvents.Add(item);
        IndexCountryEvent(item);
        if (pKind == CountryEventKind.ImperialClaimed)
        {
            RecordMandateImperial(pKingdomId, pDynastyIndex > 0 ? pDynastyIndex : record?.Current()?.index ?? -1);
            HonorFormerKings(record, item);
        }
        return item;
    }

    private static void HonorFormerKings(CountryRecord country, CountryEvent claim)
    {
        DynastyRecord dynasty = country?.Current();
        if (dynasty == null || dynasty.index != claim.dynastyIndex || claim.dynastyIndex <= 0 || claim.year < 0
            || dynasty.phaseState?.firstImperialClaimYear != claim.year || country.regime != ImperialClaimCore.RegimeEmpire
            || claim.imperialClaimantId <= 0L || claim.imperialClaimantReignId < 0L
            || !TryGet(claim.kingdomId, out KingdomLedger ledger) || ledger.records.Count == 0) return;

        ReignRecord grantor = ledger.records[ledger.records.Count - 1];
        if (grantor == null || grantor.toId != claim.imperialClaimantId || grantor.reignId != claim.imperialClaimantReignId
            || grantor.dynastyIndex != dynasty.index || grantor.reignEndYear >= 0 || grantor.year > claim.year
            || grantor.accessionKind == AccessionKinds.Provisional || grantor.IsRebelLeader) return;
        foreach (CountryEvent previous in CountryEvents(claim.kingdomId))
            if (previous != claim && previous.dynastyIndex == dynasty.index && previous.kind == CountryEventKind.ImperialClaimed) return;

        var excluded = new HashSet<long> { grantor.toId };
        foreach (ReignFact fact in _reignFacts)
            if (fact != null && fact.imperial) excluded.Add(fact.actorId);
        foreach (ReignRecord term in ledger.records)
            if (term != null && term.ImperialTitle) excluded.Add(term.toId);

        var recipients = new List<ReignRecord>();
        for (int index = ledger.records.Count - 2; index >= 0; index--)
        {
            ReignRecord term = ledger.records[index];
            if (term == null || term.dynastyIndex != dynasty.index || term.toId <= 0L || term.reignId < 0L
                || term.IsRebelLeader || term.accessionKind == AccessionKinds.Provisional || string.IsNullOrEmpty(term.accessionKind)
                || term.year < 0 || term.year > claim.year || !excluded.Add(term.toId)) continue;
            int death = term.deathYear;
            if (death < 0 && _graph.TryGet(term.toId, out KinNode person) && !person.alive) death = person.deathYear;
            if (death < term.year || death >= claim.year || term.deathActorId >= 0L && term.deathActorId != term.toId) continue;
            recipients.Add(term);
        }
        if (recipients.Count == 0) return;

        var text = new StringBuilder(grantor.toName).Append("追尊");
        for (int index = recipients.Count - 1; index >= 0; index--)
        {
            ReignRecord term = recipients[index];
            string word = term.EffectivePosthumous;
            term.imperialHonor = new ImperialHonor { year = claim.year, grantorId = grantor.toId,
                grantorReignId = grantor.reignId, grantorName = grantor.toName, posthumous = word };
            if (index != recipients.Count - 1) text.Append('，');
            text.Append(KingTitles.Compose(string.Empty, word)).Append(term.toName).Append('为')
                .Append(ReignTitling.ImperialHonorTitle(word));
        }
        RecordCountryEvent(claim.kingdomId, CountryEventKind.ImperialHonorGranted, claim.year, -1L, -1L,
            null, null, claim.newName, text.Append('。').ToString(), null, dynasty.index, grantor.toId, grantor.reignId);
        _historyRevision++;
        RequestChronicleFlush();
    }

    /// <summary>
    /// 建国事实（源头钩子调用）。幂等：同一国第一次建国即为事实，重复回调不改写。
    /// 分裂子国也走这里，与 KingdomFoundingPatch 的回调同键（related=-1），双触发由去重吸收。
    /// </summary>
    public static CountryEvent RecordCountryFounded(long pKingdomId, string pName, int pYear,
        string pNote, string pHouseSurname = null, string pOrigin = null)
    {
        if (ReadOnly || !_world_ready) return null;

        CountryRecord existing;
        if (_countries.TryGetValue(pKingdomId, out existing) && existing.FoundedYear() > 0) return null;

        CountryRecord record = EnsureCountry(pKingdomId, pName, pYear);
        if (record == null) return null;

        // 来源由调用方在进入原版建国之前用 SetPendingOrigin 声明；无论这次用不用，都消费掉，避免串到下个国家。
        string pending_origin = TakePendingOrigin(out long origin_kingdom);
        string origin = !string.IsNullOrEmpty(pOrigin) ? pOrigin : pending_origin;
        if (string.IsNullOrEmpty(origin)) origin = CountryOrigins.Founded;
        if (string.IsNullOrEmpty(record.origin))
        {
            record.origin = origin;
            if (origin_kingdom > 0L) record.originKingdomId = origin_kingdom;
        }
        if (!string.IsNullOrEmpty(pHouseSurname))
        {
            DynastyRecord house = record.Root();
            if (house != null && string.IsNullOrEmpty(house.houseSurname)) house.houseSurname = pHouseSurname;
        }

        // 先落事件、再置事实：若进程在两者之间中断，重试仍能补上档案字段。
        CountryEvent item = RecordCountryEvent(pKingdomId, CountryEventKind.Founded, pYear, -1L, -1L,
            null, null, pName, pNote);

        DynastyRecord root = record.Root();
        if (root != null)
        {
            root.foundedYear = pYear;
            root.foundingCause = DynastyFoundingCause.Founded;
            if (origin == CountryOrigins.CivilUprisingFounded)
            {
                // 义军旧名留在首义史实，王朝以立国当日的国号起档。
                root.firstName = pName;
                root.lastName = pName;
                root.realm = RealmName.FromName(pName);
            }
            if (string.IsNullOrEmpty(root.firstName)) root.firstName = pName;
            if (string.IsNullOrEmpty(root.lastName)) root.lastName = pName;
            StartMandateStage(record, root, pYear);
        }
        if (record.nameHistory.Count == 0) AppendCountryName(record, pName);
        return item;
    }

    /// <summary>
    /// 改名事实（RealmNamer 的唯一入口调用）。旧名不可考时不写改名事件，
    /// 只把新名当作一次观测——第一次看见不等于改过名（D103/f）。
    /// </summary>
    public static CountryEvent RecordCountryRenamed(long pKingdomId, string pOldName,
        string pNewName, int pYear, string pNote, int pDynastyIndex = -1)
    {
        if (ReadOnly || !_world_ready || string.IsNullOrEmpty(pNewName)) return null;

        if (string.IsNullOrEmpty(pOldName))
        {
            // 旧名不可考：只当一次观测，不写改名事件。
            EnsureCountry(pKingdomId, pNewName, pYear);
            return null;
        }
        if (string.Equals(pOldName, pNewName, StringComparison.Ordinal)) return null;

        bool hadDynasty = _countries.TryGetValue(pKingdomId, out CountryRecord beforeRename)
            && beforeRename.Current() != null;
        if (!hadDynasty) EnsureCountry(pKingdomId, pOldName, pYear);
        // 先让幂等键判重/建档，再改沿革：重复投递不会碰档案。
        CountryEvent item = RecordCountryEvent(pKingdomId, CountryEventKind.Renamed, pYear, -1L, -1L,
            null, pOldName, pNewName, pNote, pDynastyIndex: pDynastyIndex);
        if (item == null) return null;

        // RecordCountryEvent 已保证档案存在，这里可以直接取。
        CountryRecord record = _countries[pKingdomId];
        AppendCountryName(record, pOldName);
        AppendCountryName(record, pNewName);

        DynastyRecord current = record.Current();
        if (current != null)
        {
            // 若这条改名就是该朝最早的证据，朝起始名应取旧名，而不是后来才见到的今名。
            if (string.IsNullOrEmpty(current.firstName))
            {
                current.firstName = pOldName;
                // 起始国名换了，国号必须跟着换（宪法 11.13.2）：国号是起始国名剥通名，不另存一份。
                current.realm = RealmName.FromName(pOldName);
            }
            current.lastName = pNewName;
        }
        return item;
    }

    /// <summary>
    /// 改朝：前一政体终结、本朝另起元年（D109）。国家（Kingdom）不终结，只断政体。
    /// 新朝国号只由新国名派生（宪法 11.13.2）：调用方不必、也不许传旧号。
    ///
    /// 顺序不能反：旧政体国名必须在写事件之前取——写事件会 EnsureCountry 用新名覆盖 lastName。
    /// 幂等：即位已准备的改朝按稳定朝次去重；事件先成而名称未成时，重试仍完成名称事务。
    /// </summary>
    public static CountryEvent RecordCountryDynastyChanged(long pKingdomId, string pOldRealm,
        string pOldName, string pNewName, int pYear, string pNote, string pEndKind = null,
        string pHouseSurname = null)
    {
        if (ReadOnly || !_world_ready || pKingdomId < 0L) return null;

        // 旧国号优先由调用方给（RenameKingdom 之前取），其次读本朝表。
        CountryRecord existing;
        _countries.TryGetValue(pKingdomId, out existing);
        string outgoingRealm = !string.IsNullOrEmpty(pOldRealm)
            ? pOldRealm
            : (existing == null ? string.Empty : existing.Realm());

        DynastyRecord current = existing == null ? null : existing.Current();
        KingdomLedger ledger;
        ReignRecord latest = _kingdoms.TryGetValue(pKingdomId, out ledger) && ledger.records.Count > 0
            ? ledger.records[ledger.records.Count - 1] : null;
        bool prepared = current != null && latest != null && latest.dynastyIndex == current.index
            && AccessionKinds.StartsDynasty(latest.accessionKind) && latest.year == pYear
            && current.founderId == latest.toId && current.foundedYear == pYear;

        bool usurped = pEndKind == CountryEndKind.Usurped;
        string kind = usurped ? CountryEventKind.Usurped : CountryEventKind.DynastyChanged;
        // 名称事务完成后可能已有合法嗣君；没有新的即位朝次时，迟到回调不能再开一朝。
        // 这里同样只认稳定身份，回调的年份或名称变化不能把原事务伪装成一次新改朝。
        if (!prepared && current != null
            && _countryEventKeys.Contains(new CountryEventKey(pKingdomId, kind, pYear, -1L,
                -1L, pOldName, pNewName, current.index))) return null;
        // v24 没有事件朝次：已完成的名称事务若命中旧键，维持原事件而不猜它的归属。
        // 新一任的 realm 尚为空，不会误把同年同名的下一次真实改朝挡掉。
        if (prepared && !string.IsNullOrEmpty(latest.realm)
            && _countryEventKeys.Contains(new CountryEventKey(pKingdomId, kind, pYear, -1L,
                -1L, pOldName, pNewName))) return null;
        CountryEvent item = RecordCountryEvent(pKingdomId,
            kind, pYear, -1L, -1L, null, pOldName, pNewName, pNote,
            pDynastyIndex: prepared ? current.index : -1);
        if (item == null && (!prepared || !string.IsNullOrEmpty(latest.realm))) return null;

        if (item == null)
        {
            // 事件已成、名称未成的重试只消费原事件事实，不能让新回调文案改写历史。
            IReadOnlyList<CountryEvent> events = CountryEvents(pKingdomId);
            for (int i = events.Count - 1; i >= 0; i--)
            {
                CountryEvent prior = events[i];
                if (prior.dynastyIndex != current.index || prior.kind != kind) continue;
                pOldName = prior.oldName;
                pNewName = prior.newName;
                break;
            }
        }

        // 新国号只由新国名剥出（宪法 11.13.2）：调用方手里的号是改名之前取的，必然是上一朝的号。
        // 沿用旧号就成了「改朝不换号」，与国名对不上——D112 之后不再接受外部传号。
        string realm = RealmName.Derive(pNewName);

        CountryRecord record = _countries[pKingdomId];
        current = record.Current();
        if (!prepared)
        {
            CloseCurrentDynasty(record, outgoingRealm, pOldName, pYear, pEndKind);
            OpenDynasty(record, realm, pNewName, pYear, pHouseSurname);
            current = record.Current();
        }
        else
        {
            // RealmNamer 可能已观测/写入临时新名；完成身份不再另开一朝。
            current.firstName = pNewName ?? string.Empty;
            current.lastName = pNewName ?? string.Empty;
            current.realm = realm;
            if (!string.IsNullOrEmpty(pHouseSurname) && (item != null || string.IsNullOrEmpty(current.houseSurname)))
                current.houseSurname = pHouseSurname;
            if (record.dynasties.Count > 1)
            {
                DynastyRecord outgoing = record.dynasties[record.dynasties.Count - 2];
                outgoing.lastName = pOldName ?? outgoing.lastName;
            }
        }
        if (ledger != null && !string.IsNullOrEmpty(pNewName)) ledger.name = pNewName;
        if (latest != null && latest.dynastyIndex == current.index)
        {
            latest.realm = realm;
            // 即位事件的朝号在名称事务完成后定稿；未完成的重试消费原事件名称。
            ReignTitling.CompleteAccessionName(latest);
        }
        return item;
    }

    /// <summary>
    /// 封本朝：把当前这条的终局国名、终年、终局类别钉死。
    ///
    /// 旧名必须由调用方在改名之前取好传进来。这里绝不回读 <c>Current().lastName</c>——
    /// RenameKingdom 已经把它写成新名，回读就会给前朝贴上下一朝的名字（D111 修的就是这个）。
    /// </summary>
    private static void CloseCurrentDynasty(CountryRecord pRecord, string pRealm, string pName, int pYear,
        string pEndKind = null)
    {
        if (pRecord == null) return;

        DynastyRecord current = pRecord.Current();
        if (current == null) return;

        // 只有已经记下实质内容才值得封朝；首见即改朝的国家没有「前朝」可言。
        bool substantial = current.foundedYear > 0
                           || !string.IsNullOrEmpty(current.firstName)
                           || !string.IsNullOrEmpty(current.lastName)
                           || pRecord.lastKingId >= 0L
                           || !string.IsNullOrEmpty(pRecord.lastKingName);
        if (!substantial || pYear <= 0) return;

        if (!string.IsNullOrEmpty(pName)) current.lastName = pName;
        if (string.IsNullOrEmpty(current.lastName)) current.lastName = current.firstName ?? string.Empty;
        if (string.IsNullOrEmpty(current.realm)) current.realm = pRealm ?? string.Empty;
        current.endedYear = pYear;
        // 被篡与被取代都只终本朝；Removed 只由国除写（10.8.10）。
        current.endKind = string.IsNullOrEmpty(pEndKind) ? CountryEndKind.DynastyFall : pEndKind;
        SuspendDynastyPeerages29(pRecord.kingdomId, current.index, pYear, current.endKind);
        EndMandateStage(pRecord, current);
    }

    /// <summary>
    /// 把本朝国号回填到最后一条继位记录。RecordAccession 记流水时还在改名之前，
    /// 只能算出旧国名的国号；改朝改名后必须覆盖成新朝国号，否则流水里留着上一朝的号。
    /// </summary>
    private static void SyncLastReignRealm(long pKingdomId, string pRealm)
    {
        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdomId, out ledger) || ledger == null || ledger.records == null)
            return;
        if (ledger.records.Count == 0) return;

        ReignRecord last = ledger.records[ledger.records.Count - 1];
        if (last != null) last.realm = pRealm ?? string.Empty;
    }

    /// <summary>开新朝：朝次递增，元年取改朝年，国号与国名由调用方给。</summary>
    private static void OpenDynasty(CountryRecord pRecord, string pRealm, string pName, int pYear,
        string pHouseSurname = null)
    {
        if (pRecord == null) return;
        if (pRecord.dynasties == null) pRecord.dynasties = new List<DynastyRecord>();

        if (pRecord.dynasties.Count > 0)
        {
            ObserveDynastyBoundary(pRecord.kingdomId, false);
            // 复国撤称可能由同一在任者跨入新朝，已终任期仍保留原证据。
            if (_kingdoms.TryGetValue(pRecord.kingdomId, out KingdomLedger ledger)
                && ledger.records.Count > 0 && ledger.records[ledger.records.Count - 1] is ReignRecord reign
                && reign.reignEndYear < 0 && reign.deathYear < 0 && !reign.posthumousFinalized)
            {
                reign.contemporaryLastYear = -1;
                reign.contemporaryLandYears = 0;
                reign.contemporaryPopYears = 0;
                reign.contemporaryScaleQualified = false;
            }
        }
        pRecord.dynasties.Add(new DynastyRecord
        {
            index = NextDynastyIndex(pRecord),
            realm = pRealm ?? string.Empty,
            firstName = pName ?? string.Empty,
            lastName = pName ?? string.Empty,
            houseSurname = pHouseSurname ?? string.Empty,
            foundedYear = pYear
        });
        StartMandateStage(pRecord, pRecord.Current(), pYear);

        // 本朝终局快照清空：改朝不是国除。
        pRecord.lastKingId = -1L;
        pRecord.lastKingName = string.Empty;
        pRecord.endCities = -1;
        pRecord.endPopulation = -1;
        pRecord.endStatsKnown = false;
        ObserveDynastyBoundary(pRecord.kingdomId, true);
        SplitGeneralshipsForDynasty(pRecord.kingdomId);
    }

    private static int NextDynastyIndex(CountryRecord country)
    {
        int next = 1;
        foreach (DynastyRecord dynasty in country.dynasties)
            if (dynasty != null && dynasty.index >= next) next = dynasty.index + 1;
        return next;
    }

    /// <summary>
    /// 一国全部政体，已终在前、本朝在末；找不到档案返回空表。
    /// UI/报告唯一的政体读路径，不再各自判断「读顶层还是读列表」。
    /// </summary>
    public static List<PolityView> PolitiesOf(long pKingdomId)
    {
        List<PolityView> result = new List<PolityView>();

        CountryRecord record;
        if (!_countries.TryGetValue(pKingdomId, out record) || record == null) return result;
        List<DynastyRecord> list = record.dynasties;
        int count = list == null ? 0 : list.Count;
        for (int i = 0; i < count; i++)
        {
            DynastyRecord item = list[i];
            if (item == null) continue;
            bool current = i == count - 1;
            result.Add(new PolityView
            {
                kingdomId = pKingdomId,
                index = item.index > 0 ? item.index : i + 1,
                current = current,
                name = string.IsNullOrEmpty(item.lastName) ? (item.firstName ?? string.Empty) : item.lastName,
                firstName = item.firstName ?? string.Empty,
                realm = item.realm ?? string.Empty,
                houseSurname = item.houseSurname ?? string.Empty,
                dynastyName = DynastyName.Build(item.houseSurname, item.realm),
                founderId = item.founderId,
                founderName = item.founderName ?? string.Empty,
                restoration = ReadRestorationAccession(record, item.index),
                foundedYear = item.foundedYear,
                firstSeenYear = record.firstSeenYear,
                endedYear = item.endedYear,
                endedKnown = !current || record.HasEnded(),
                endKind = item.endKind ?? string.Empty,
                foundingCause = item.foundingCause ?? string.Empty,
                prevPolityRealm = i > 0 ? list[i - 1]?.realm ?? string.Empty : string.Empty,
                endedByName = item.endedByName ?? string.Empty,
                endedNextRealm = item.endedNextRealm ?? string.Empty,
                endCause = current && item.endKind == CountryEndKind.Removed ? record.endCause ?? string.Empty : string.Empty,
                endRelatedKingdomId = current && item.endKind == CountryEndKind.Removed ? record.endRelatedKingdomId : -1L,
                endRelatedKingdomName = current && item.endKind == CountryEndKind.Removed ? record.endRelatedKingdomName ?? string.Empty : string.Empty,
                lastKingName = current && !string.IsNullOrEmpty(record.lastKingName)
                    ? record.lastKingName : LastKingOfDynasty(pKingdomId, item.index),
                derived = item.inferred
            });
        }

        return result;
    }

    /// <summary>
    /// 某一朝最后一任的名字：按与原版同一条朝界判据扫继位流水，取该段末任。
    /// 这里不能调 <see cref="DynastyEpochs.Build"/>：它要读朝表（<see cref="PolitiesOf"/>），
    /// 而本函数正被 PolitiesOf 调用，会形成无限递归。
    /// </summary>
    private static string LastKingOfDynasty(long pKingdomId, int pIndex)
    {
        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdomId, out ledger) || ledger == null || ledger.records == null)
            return string.Empty;

        for (int i = ledger.records.Count - 1; i >= 0; i--)
        {
            ReignRecord item = ledger.records[i];
            if (item != null && item.dynastyIndex == pIndex) return item.toName ?? string.Empty;
        }
        return string.Empty;
    }

    /// <summary>本朝国号（公开读法）。改朝必须在改名之前取，否则拿到的是新朝国号（D111）。</summary>
    public static string CurrentDynastyRealm(long pKingdomId)
    {
        return CurrentRealm(pKingdomId);
    }

    /// <summary>本朝国号：读朝表；朝表缺国号时退回最后一条继位记录的国号。</summary>
    private static string CurrentRealm(long pKingdomId)
    {
        CountryRecord country;
        if (_countries.TryGetValue(pKingdomId, out country) && country != null)
        {
            string realm = country.Realm();
            if (!string.IsNullOrEmpty(realm)) return realm;
        }

        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdomId, out ledger) || ledger == null || ledger.records == null)
            return string.Empty;

        for (int i = ledger.records.Count - 1; i >= 0; i--)
        {
            ReignRecord record = ledger.records[i];
            if (record != null && !string.IsNullOrEmpty(record.realm)) return record.realm;
        }
        return string.Empty;
    }

    /// <summary>
    /// 某人历任国王的任数（复辟各算一任）。v16 起读事实层 reignFacts（D177）：
    /// 正文记录按国裁到 MAX_RECORDS，事实层不裁，所以这个数不再随长局变小。
    /// 旧档只在补种覆盖到的范围里完整——更早已被裁掉的任期补不回来。
    /// </summary>
    internal static int ReignCount(long pActorId)
    {
        int count;
        return _reignsByActor.TryGetValue(pActorId, out count) ? count : 0;
    }

    /// <summary>史书消费快照：复制个人事实，不暴露事实表的可变容器或条目。</summary>
    internal static List<ReignFact> CopyReignFacts()
    {
        List<ReignFact> result = new List<ReignFact>(_reignFacts.Count);
        foreach (ReignFact fact in _reignFacts)
            if (fact != null) result.Add(new ReignFact { reignId = fact.reignId, kingdomId = fact.kingdomId,
                actorId = fact.actorId, year = fact.year, clanId = fact.clanId,
                imperial = fact.imperial, imperialClanId = fact.imperialClanId, provisional = fact.provisional });
        return result;
    }

    /// <summary>本人任内帝号的明证；不从氏族门第或现今国制反猜历史。</summary>
    internal static List<ReignFact> CopyImperialReigns()
    {
        List<ReignFact> result = new List<ReignFact>();
        foreach (ReignFact fact in _reignFacts)
            if (fact != null && fact.imperial && !fact.provisional)
                result.Add(new ReignFact { reignId = fact.reignId, kingdomId = fact.kingdomId,
                    actorId = fact.actorId, year = fact.year, clanId = fact.imperialClanId,
                    imperial = true, imperialClanId = fact.imperialClanId });
        return result;
    }

    /// <summary>按落表顺序复制各城任职；外国继任与缺年条目也须保留，供终点闭合。</summary>
    internal static List<LordshipRecord> CopyLordships(long cityId = -1L, long clanId = -1L)
    {
        var source = OfficeTerms(_lordships, LordshipsByCity, LordshipsByClan, cityId, clanId);
        List<LordshipRecord> result = new List<LordshipRecord>(source.Count);
        foreach (LordshipRecord fact in source)
            if (fact != null && (cityId < 0 || fact.cityId == cityId) && (clanId < 0 || fact.clanId == clanId))
                result.Add(new LordshipRecord { cityId = fact.cityId, cityName = fact.cityName,
                kingdomId = fact.kingdomId, actorId = fact.actorId, actorName = fact.actorName,
                year = fact.year, clanId = fact.clanId, appointmentRulerId = fact.appointmentRulerId });
        return result;
    }

    private static IReadOnlyList<T> OfficeTerms<T>(List<T> all, Dictionary<long, List<T>> byCity,
        Dictionary<long, List<T>> byClan, long cityId, long clanId)
    {
        if (cityId >= 0) return byCity.TryGetValue(cityId, out var cityTerms) ? cityTerms : Array.Empty<T>();
        if (clanId >= 0) return byClan.TryGetValue(clanId, out var clanTerms) ? clanTerms : Array.Empty<T>();
        return all;
    }

    private static void IndexOfficeTerm<T>(Dictionary<long, List<T>> index, long id, T term)
    {
        if (id < 0) return;
        if (!index.TryGetValue(id, out var terms)) index[id] = terms = new List<T>();
        terms.Add(term);
    }

    /// <summary>当前任职证据适配：同国、活人且城主对象与 leaderID 一致才接受。纯构建不碰游戏对象。</summary>
    internal static Dictionary<long, long> CurrentLordsOf(long pKingdomId)
    {
        Dictionary<long, long> result = new Dictionary<long, long>();
        if (World.world == null || World.world.cities == null) return result;
        foreach (City city in World.world.cities)
        {
            if (city == null || city.data == null || city.kingdom == null
                || city.kingdom.getID() != pKingdomId || city.leader == null || city.leader.data == null
                || !city.leader.isAlive() || city.leader.kingdom != city.kingdom
                || city.leader.data.id != city.data.leaderID || city.data.leaderID < 0L) continue;
            result[city.getID()] = city.data.leaderID;
        }
        return result;
    }

    /// <summary>性能采样用：事实层当前条数（只读，不参与任何规则判断）。</summary>
    internal static int ReignFactCount => _reignFacts.Count;

    /// <summary>性能采样用：太守任职记录当前条数（只读）。</summary>
    internal static int LordshipFactCount => _lordships.Count;

    /// <summary>性能采样用：族际关系当前条数（只读）。</summary>
    internal static int ClanTieCount => _clanTies.Count;

    /// <summary>
    /// 性能采样用：把「诊断快照写盘」的累计耗时与次数取走并清零（只读采集，不参与任何规则）。
    /// 放在这里而不是让账本直接调探针，是因为账本被 ledger-sim 直链，不能依赖 Unity 侧诊断类。
    /// </summary>
    internal static double TakeDiagnosticMillis(out int pWrites)
    {
        double total = _diagnostic_ms_accum;
        pWrites = _diagnostic_writes;
        _diagnostic_ms_accum = 0.0;
        _diagnostic_writes = 0;
        return total;
    }

    private static double _diagnostic_ms_accum;
    private static int _diagnostic_writes;

    /// <summary>
    /// 门第分档的只读聚合（分则 T5.5）：把历代人王与太守按**就任时所在氏族**计数。
    /// 只读、不落盘、不改任何档案——档位由调用方按计数现算，账本里不多存一份事实。
    /// 旧档缺 clanId（-1）时沿旧制查在册活人，只作读时推定；查不到就跳过。
    /// 不回写事实，也不作为2.9新任或新声望来源。
    /// </summary>
    internal static void CountClanFacts(Dictionary<long, int> pReigns, Dictionary<long, int> pLordships)
    {
        if (pReigns != null)
        {
            for (int i = 0; i < _reignFacts.Count; i++)
            {
                long clan_id = ResolveClanId(_reignFacts[i].clanId, _reignFacts[i].actorId);
                if (clan_id < 0L) continue;
                int count;
                pReigns.TryGetValue(clan_id, out count);
                pReigns[clan_id] = count + 1;
            }
        }

        if (pLordships != null)
        {
            for (int i = 0; i < _lordships.Count; i++)
            {
                long clan_id = ResolveClanId(_lordships[i].clanId, _lordships[i].actorId);
                if (clan_id < 0L) continue;
                int count;
                pLordships.TryGetValue(clan_id, out count);
                pLordships[clan_id] = count + 1;
            }
        }
    }

    internal static long ReignClanId(long reignId, long actorId)
    {
        ReignFact fact = reignId >= 0L
            ? _reignFacts.FindLast(item => item.reignId == reignId && item.actorId == actorId)
            : null;
        return ResolveClanId(fact?.clanId ?? -1L, actorId);
    }

    private static long ResolveClanId(long pRecorded, long pActorId)
    {
        // 现行旧制的兼容读取；新事实表只接受事件发生时直接采集的族号。
        if (pRecorded >= 0L) return pRecorded;
        return ClanIdOf(pActorId);
    }

    /// <summary>
    /// 门第历史峰值的只读回放（分则 T5 口径，用户 2026-11-20 加的统计行）：
    /// 把本族的任职事实按年累计，取历史最高档与首次达成年。
    /// 帝室（分则 T5.5，2026-11-22 用户报的漏项）在调用时现推：本族首次称帝年 =
    /// 某帝国 imperialSinceYear 当年在位国王属本族的最早年份；不改 DTO，旧档 regime 缺省 0 不触发。
    /// 只读、不落盘、不改任何档案——峰值由事实层现算，账本里不多存一份结论。
    /// year &lt; 0（不可考）的事实进不了时间线，宁缺毋猜；旧档事实缺 clanId 时
    /// 与 <see cref="CountClanFacts"/> 同样沿旧制查在册活人，不回写档案。
    /// 本族查不到任何带年份的任职事实返回 false（调用方显示「无门第」）。
    /// </summary>
    internal static bool PedigreePeak(long pClanId, out int pTier, out int pYear)
    {
        List<PedigreeEvent> events = new List<PedigreeEvent>();
        for (int i = 0; i < _reignFacts.Count; i++)
        {
            ReignFact fact = _reignFacts[i];
            if (fact.year < 0 || ResolveClanId(fact.clanId, fact.actorId) != pClanId) continue;
            events.Add(new PedigreeEvent(fact.year, true));
        }
        for (int i = 0; i < _lordships.Count; i++)
        {
            LordshipRecord fact = _lordships[i];
            if (fact.year < 0 || ResolveClanId(fact.clanId, fact.actorId) != pClanId) continue;
            events.Add(new PedigreeEvent(fact.year, false));
        }
        // 帝室回放输入：本族首次称帝年。在位者按该国最近一次就位事实的 clanId
        // （就任时氏族，姓终身不变）判定；regime==1 即帝国（ImperialClaimCore.RegimeEmpire，
        // 本文件不链该纯逻辑，沿用 :2460 的字面量惯例）。同国先后两帝分属两族时，
        // imperialSinceYear 只留最新一帝，早者不可考——宁缺毋猜。
        int imperial_year = -1;
        foreach (KeyValuePair<long, CountryRecord> pair in _countries)
        {
            CountryRecord cr = pair.Value;
            if (cr == null || cr.regime != 1 || cr.imperialSinceYear < 0) continue;
            if (imperial_year >= 0 && cr.imperialSinceYear >= imperial_year) continue;
            ReignFact king_fact = null;
            for (int i = 0; i < _reignFacts.Count; i++)
            {
                ReignFact f = _reignFacts[i];
                if (f.kingdomId != cr.kingdomId || f.year < 0 || f.year > cr.imperialSinceYear) continue;
                if (king_fact == null || f.year > king_fact.year) king_fact = f;
            }
            if (king_fact != null && ResolveClanId(king_fact.clanId, king_fact.actorId) == pClanId)
                imperial_year = cr.imperialSinceYear;
        }
        return PedigreeTierCore.Peak(events, imperial_year, out pTier, out pYear);
    }

    /// <summary>活人此刻的氏族 id；人已不在册或本无族返回 -1。只读，不写任何状态。</summary>
    private static long ClanIdOf(long pActorId)
    {
        if (pActorId < 0L) return -1L;
        if (World.world == null || World.world.units == null) return -1L;
        Actor actor = World.world.units.get(pActorId);
        if (actor == null || actor.clan == null) return -1L;
        return actor.clan.getID();
    }

    /// <summary>某国全部任期记录（只读视图）。无档案返回空表。供往昔之国峰值聚合等只读查询。</summary>
    internal static IReadOnlyList<ReignRecord> ReignRecordsOf(long pKingdomId)
    {
        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdomId, out ledger) || ledger == null ||
            ledger.records == null || ledger.records.Count == 0)
            return Array.Empty<ReignRecord>();
        return ledger.records;
    }

    /// <summary>
    /// v11 → v12 迁移：把旧字段与 pastPolities 折成朝表（D111 / 宪法 11.13）。
    ///
    /// 关键修正：v11 的 <c>pastPolities[i].name</c> 存的是**下一朝的国名**——
    /// 当年 SuccessionEffects 在 RenameKingdom 之后才取旧名，取到的是新名。
    /// 真实国名按 <c>nameHistory[i]</c> 取：每朝恰好一次改名，两表等长且一一对应。
    /// 只补结构、不改既有事实；一次读档只跑一遍。
    /// </summary>
    private static void MigrateDynasties()
    {
        if (_dynastiesMigrated) return;
        _dynastiesMigrated = true;

        foreach (CountryRecord record in _countries.Values)
        {
            EnsureDynasties(record);
            NormalizeDynastyRealms(record);
        }
    }

    /// <summary>
    /// 修正 v12 早期写入路径留下的国号错位：当年新朝国号在改名之前就取了，落盘后每朝国号
    /// 都等于前一朝国名剥出的号（「国号秦、国名哀牢国」）。国号只由该朝起始国名剥出
    /// （宪法 11.13.2），读档时按国名重算；只动 realm，不改国名、朝次与年份，幂等。
    /// 改过就同步把继位流水的国号对齐朝表——帝号由流水 realm 派生（ReignTitling）。
    /// </summary>
    private static void NormalizeDynastyRealms(CountryRecord pRecord)
    {
        if (pRecord == null || pRecord.dynasties == null) return;

        bool changed = false;
        List<DynastyRecord> list = pRecord.dynasties;
        for (int i = 0; i < list.Count; i++)
        {
            DynastyRecord item = list[i];
            if (item == null) continue;

            // 显式赐号是本朝名分，不从旧起始国名撤销。
            if (RealmWasDecreed(pRecord.kingdomId, item.index)) continue;
            // 显式复国已据故朝确认国号；本段国名可以保留起兵时的关联名称。
            if (RestorationRealmIsProven(pRecord, item) || RestorationClaimRealmIsProven(pRecord, item)) continue;
            string name = !string.IsNullOrEmpty(item.firstName) ? item.firstName : item.lastName;
            // 撤称改变法统号；已有异统可早于改名，保留原始军号但按有朝次的改名事实定号。
            if (pRecord.restoration?.status == RestorationStatus.Withdrawn)
                foreach (CountryEvent renamed in CountryEvents(pRecord.kingdomId))
                    if (renamed.kind == CountryEventKind.Renamed && renamed.dynastyIndex == item.index &&
                        renamed.year == pRecord.restoration.resolvedYear && !string.IsNullOrEmpty(renamed.newName))
                        name = renamed.newName;
            if (string.IsNullOrEmpty(name)) continue;

            string realm = RealmName.FromName(name);
            if (string.IsNullOrEmpty(realm)) continue;
            if (string.Equals(item.realm, realm, StringComparison.Ordinal)) continue;

            item.realm = realm;
            changed = true;
        }

        if (!changed) return;

        // 读档自愈只改内存；留在日志里，否则存档里的陈旧国号没人知道（审计会把这条警告带出来）。
        ModClass.LogWarning("国号与国名不一致，已按国名修正（下次存档落盘）：国家 " + pRecord.kingdomId);
        RebaseReignRealms(pRecord);
    }

    /// <summary>
    /// 单条档案的朝表兜底：已有朝就不动；旧档按证据重建。幂等，重复调用结果一致。
    /// </summary>
    private static void EnsureDynasties(CountryRecord pRecord)
    {
        if (pRecord == null) return;
        if (pRecord.dynasties == null) pRecord.dynasties = new List<DynastyRecord>();
        if (pRecord.dynasties.Count > 0)
        {
            pRecord.ClearLegacy();
            return;
        }

        List<string> names = pRecord.nameHistory ?? new List<string>();
        List<LegacyPolity> past = pRecord.legacyPolities;

        // 旧档没有 pastPolities：至少按沿革建一条本朝，不冒充「没有朝」。
        if (past == null || past.Count == 0)
        {
            string name = !string.IsNullOrEmpty(pRecord.legacyLastName)
                ? pRecord.legacyLastName
                : (names.Count > 0 ? names[names.Count - 1] : string.Empty);
            if (!string.IsNullOrEmpty(name))
            {
                pRecord.dynasties.Add(new DynastyRecord
                {
                    index = 1,
                    firstName = string.IsNullOrEmpty(pRecord.legacyFirstName) ? name : pRecord.legacyFirstName,
                    lastName = name,
                    // 国号从起始国名剥出：旧档存的号是「取族姓」时代的产物，与国名无关，一律重算。
                    realm = RealmName.FromName(string.IsNullOrEmpty(pRecord.legacyFirstName)
                        ? name
                        : pRecord.legacyFirstName),
                    foundedYear = pRecord.legacyFoundedYear,
                    endedYear = pRecord.legacyEndedYear,
                    endKind = pRecord.legacyEndKind ?? string.Empty,
                    inferred = true
                });
            }
            RebaseReignRealms(pRecord);
            pRecord.ClearLegacy();
            return;
        }

        int count = past.Count;
        // 沿革长度 = 朝数 + 1 时才能一一定名；不等长只信政体表里那个名字。
        bool namesAligned = names.Count == count + 1;

        for (int i = 0; i < count; i++)
        {
            LegacyPolity item = past[i];
            if (item == null) continue;

            string firstName = namesAligned ? (names[i] ?? string.Empty) : (item.name ?? string.Empty);
            string lastName = namesAligned ? (names[i + 1] ?? string.Empty) : (item.name ?? string.Empty);

            pRecord.dynasties.Add(new DynastyRecord
            {
                index = i + 1,
                // 国号取该朝的**起始**国名：一国一朝一号，改号即改朝，终局名属于下一朝。
                // 旧档的 realm 是族姓（周、月、董、敖、赵），与国名无关，一律作废重算。
                realm = RealmName.FromName(string.IsNullOrEmpty(firstName) ? lastName : firstName),
                firstName = firstName,
                lastName = lastName,
                foundedYear = item.foundedYear,
                endedYear = item.endedYear,
                endKind = CountryEndKind.DynastyFall,
                inferred = true
            });
        }

        string currentName = !string.IsNullOrEmpty(pRecord.legacyLastName)
            ? pRecord.legacyLastName
            : (names.Count > 0 ? names[names.Count - 1] : string.Empty);

        pRecord.dynasties.Add(new DynastyRecord
        {
            index = count + 1,
            realm = RealmName.FromName(currentName),
            firstName = namesAligned ? (names[count] ?? currentName) : currentName,
            lastName = currentName,
            foundedYear = pRecord.legacyFoundedYear,
            endedYear = pRecord.legacyEndedYear,
            endKind = pRecord.legacyEndKind ?? string.Empty,
            inferred = true
        });

        RebaseReignRealms(pRecord);
        pRecord.ClearLegacy();
    }

    /// <summary>
    /// 迁移后把继位流水的国号对齐朝表。
    ///
    /// 旧档每任的 <c>realm</c> 是「取族姓」时代的产物（周、月、董、敖、赵、玉门），
    /// 与国名无关；帝号（<see cref="ReignRecord.Regnal"/>）由它派生，不改就会出现
    /// 「国号东瓯、帝号玉门昭襄王」这种同一份国史里两套名字的局面。
    /// </summary>
    private static void RebaseReignRealms(CountryRecord pRecord)
    {
        if (pRecord == null) return;

        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pRecord.kingdomId, out ledger) || ledger == null) return;

        List<ReignRecord> records = ledger.records;
        List<DynastyRecord> dynasties = pRecord.dynasties;
        if (records == null || records.Count == 0 || dynasties == null || dynasties.Count == 0) return;

        foreach (ReignRecord record in records)
        {
            if (record == null || record.dynastyIndex < 1) continue;
            // 其他朝触发自愈时，也不得追改敕号朝已经冻结的王任国号。
            if (RealmWasDecreed(pRecord.kingdomId, record.dynastyIndex)) continue;
            DynastyRecord dynasty = dynasties.Find(d => d != null && d.index == record.dynastyIndex);
            if (dynasty != null) record.realm = dynasty.realm ?? string.Empty;
        }
    }

    /// <summary>
    /// 按当前规则重算全部谥号/庙号。**只给 dump / audit 工具用**（`Tools/ledger-sim/TextDump.cs`、
    /// `TitleAudit.cs`），生产加载路径不调用：旧档载入后保留当时定下的谥号，
    /// 与 D125「旧档不迁移、只作测试样本」一致。v14 起新档在死亡时直接按新规则定名。
    /// </summary>
    public static void RecomputeAllTitles()
    {
        if (ReadOnly) return;
        foreach (KingdomLedger ledger in _kingdoms.Values)
        {
            if (ledger == null || ledger.records == null) continue;
            // 整本重算：朝表与战事聚合建一次，逐条判号复用（审查 N18）。
            ReignTitling.TitleScope scope = ReignTitling.Scope(ledger);
            List<DynastyEpoch> epochs = scope.epochs;
            HashSet<ReignRecord> covered = new HashSet<ReignRecord>();
            for (int e = 0; e < epochs.Count; e++)
            {
                DynastyEpoch epoch = epochs[e];
                HashSet<string> usedWords = new HashSet<string>();
                HashSet<string> usedTemples = ReignTitling.UsedTemples(ledger, epoch.start, epoch.end);
                for (int i = epoch.start; i < epoch.end; i++)
                {
                    ReignRecord record = ledger.records[i];
                    if (record == null) continue;
                    covered.Add(record);
                    if (record.frozenCoupPosthumous != null) continue;
                    bool ended = ReignEndKind.IsCountryEnd(record.endKind);
                    bool dead = record.deathYear > 0 || record.deathActorId > 0;
                    if (!dead && !ended)
                    {
                        // 在世/去位未死：没有谥号，也没有庙号；不能按“当前年”伪造一个。
                        record.posthumous = string.Empty;
                        record.temple = string.Empty;
                        record.posthumousReason = string.Empty;
                        record.posthumousFinalized = false;
                        continue;
                    }
                    record.posthumous = string.Empty;
                    record.temple = string.Empty;
                    record.posthumousReason = string.Empty;
                    record.posthumousFinalized = false;
                    int endYear = record.reignEndYear > 0 ? record.reignEndYear
                        : record.deathYear > 0 ? record.deathYear : record.year;
                    string reason;
                    record.posthumous = ReignTitling.Posthumous(record, endYear, usedWords, null, out reason, ledger.kingdomId);
                    record.posthumousReason = reason;
                    if (!string.IsNullOrEmpty(record.posthumous)) usedWords.Add(record.posthumous);
                    record.temple = ReignTitling.Temple(scope, record, usedTemples);
                    if (!string.IsNullOrEmpty(record.temple)) usedTemples.Add(record.temple);
                    record.posthumousFinalized = true;
                }
            }

            // 无朝归属的孤立记录：仍按已终结记录重算谥号，但不发庙号（没有朝就没有祖号位子）。
            HashSet<string> orphanWords = new HashSet<string>();
            for (int i = 0; i < ledger.records.Count; i++)
            {
                ReignRecord record = ledger.records[i];
                if (record == null || covered.Contains(record) || record.frozenCoupPosthumous != null) continue;
                bool ended = ReignEndKind.IsCountryEnd(record.endKind);
                bool dead = record.deathYear > 0 || record.deathActorId > 0;
                record.posthumous = string.Empty;
                record.temple = string.Empty;
                record.posthumousReason = string.Empty;
                record.posthumousFinalized = false;
                if (!dead && !ended) continue;
                int endYear = record.reignEndYear > 0 ? record.reignEndYear
                    : record.deathYear > 0 ? record.deathYear : record.year;
                string reason;
                record.posthumous = ReignTitling.Posthumous(record, endYear, orphanWords, null, out reason, ledger.kingdomId);
                record.posthumousReason = reason;
                if (!string.IsNullOrEmpty(record.posthumous)) orphanWords.Add(record.posthumous);
                record.posthumousFinalized = true;
            }
        }
        _titleUsage = null;
    }

    private static void MigrateReigns(int version, long savedNextId)
    {
        _nextReignId = Math.Max(1L, savedNextId);
        foreach (KingdomLedger ledger in _kingdoms.Values)
            foreach (ReignRecord item in ledger.records)
                if (item != null && item.reignId >= _nextReignId) _nextReignId = item.reignId + 1L;
        foreach (KingdomLedger ledger in _kingdoms.Values)
        {
            // 任次续号：旧档没有 nextSeq（0），按现有最大 seq 续；v16 档照落盘值用。
            if (ledger.nextSeq < 1)
            {
                int max_seq = 0;
                for (int i = 0; i < ledger.records.Count; i++)
                    if (ledger.records[i] != null && ledger.records[i].seq > max_seq)
                        max_seq = ledger.records[i].seq;
                ledger.nextSeq = max_seq + 1;
            }

            CountryRecord country;
            _countries.TryGetValue(ledger.kingdomId, out country);
            for (int i = 0; i < ledger.records.Count; i++)
            {
                ReignRecord item = ledger.records[i];
                if (item == null) continue;
                if (item.reignId < 0L) item.reignId = _nextReignId++;
                if (version < 13 && item.dynastyIndex < 1 && country != null)
                {
                    // 唯一现场年份窗口才可迁移；同年改朝边界不靠列表位置猜。
                    DynastyRecord match = null;
                    int matches = 0;
                    foreach (DynastyRecord dynasty in country.dynasties)
                    {
                        if (dynasty == null || dynasty.foundedYear > item.year ||
                            (dynasty.endedYear > 0 && item.year > dynasty.endedYear)) continue;
                        if (dynasty.foundedYear < 0 && country.dynasties.Count != 1) continue;
                        match = dynasty; matches++;
                    }
                    if (matches > 1 && AccessionKinds.StartsDynasty(item.accessionKind))
                    {
                        matches = 0;
                        foreach (DynastyRecord dynasty in country.dynasties)
                            if (dynasty != null && dynasty.foundedYear == item.year && dynasty.founderId == item.toId)
                            { match = dynasty; matches++; }
                    }
                    if (matches == 1) { item.dynastyIndex = match.index; item.dynastySource = "LegacyUniqueYear"; }
                }
                if (version < 13 && item.reignEndYear < 0)
                {
                    int end = -1;
                    string source = string.Empty;
                    if (i + 1 < ledger.records.Count && ledger.records[i + 1] != null)
                    { end = ledger.records[i + 1].year; source = "LegacyNextAccession"; }
                    if (item.deathYear >= item.year && (end < 0 || item.deathYear < end))
                    { end = item.deathYear; source = "LegacyDeath"; }
                    if (country != null && country.HasEnded() && country.EndedYear() >= item.year &&
                        (end < 0 || country.EndedYear() < end))
                    { end = country.EndedYear(); source = "LegacyCountryEnd"; }
                    if (end >= item.year)
                    {
                        item.reignEndYear = end;
                        item.endKind = source == "LegacyDeath" ? ReignEndKind.Death
                            : source == "LegacyCountryEnd" ? ReignEndKind.CountryEnded : ReignEndKind.Unknown;
                        item.endSource = source;
                        item.endSnapshotFinalized = true;
                    }
                }
                IndexReign(ledger.kingdomId, item);
            }
            if (version < 13 && country != null) RebaseReignRealms(country);
        }
    }

    private static void IndexReign(long kingdomId, ReignRecord record)
    {
        if (record == null || record.toId < 0L) return;
        List<HistoricalReign> entries;
        if (!_actorReigns.TryGetValue(record.toId, out entries))
        { entries = new List<HistoricalReign>(); _actorReigns[record.toId] = entries; }
        if (!entries.Exists(e => ReferenceEquals(e.record, record)))
            entries.Add(new HistoricalReign { kingdomId = kingdomId, record = record });
    }

    /// <summary>
    /// v16 事实层补种（D177）：v16 之前的档没有 lordships / reignFacts，装载时从现存正文补一次。
    /// 只补「还在内存里的事实」——比正文窗口更早的任期早已被裁掉，补不回来，这是旧档的下限口径；
    /// 不按名字、不按年份反推。新档两份都随正文落盘，这里直接跳过。
    /// </summary>
    private static void MigrateHistoryFacts(int pVersion)
    {
        // 事实层是 v16 才有的：v17 之后的档已自带两份事实，不必再补种。
        if (pVersion >= 16) return;

        foreach (KingdomLedger ledger in _kingdoms.Values)
        {
            if (ledger == null || ledger.records == null) continue;
            for (int i = 0; i < ledger.records.Count; i++)
                AppendReignFact(ledger.kingdomId, ledger.records[i]);
        }
    }

    /// <summary>
    /// v20：旧档没有疆域峰值。按国事事件回放补一次并标 estimated，重跑幂等（回放结果不变）。
    /// 回放从即位城数起，按年累加 CityTaken / CityLost。分家迁城（SplitOff）不计：那是支族封地，
    /// 不是战败失地，账本里也没有逐城归属可还原。回放端值可能与 endCities 对不上（分家不走 CityLost），
    /// 所以峰值只取 max(回放, 即位, 卸任)，不拿回放末值改任何既有字段。
    /// </summary>
    private static void MigratePeakCities(int pVersion)
    {
        if (pVersion >= 20) return;
        foreach (KingdomLedger ledger in _kingdoms.Values)
        {
            if (ledger == null || ledger.records == null) continue;
            IReadOnlyList<CountryEvent> events = CountryEvents(ledger.kingdomId);
            for (int i = 0; i < ledger.records.Count; i++)
            {
                ReignRecord record = ledger.records[i];
                if (record == null || record.peakCities >= 0) continue;

                int best = record.reignCities > 0 ? record.reignCities : 0;
                int peak = best;
                int end = record.reignEndYear > 0 ? record.reignEndYear : record.year;
                if (events != null)
                {
                    for (int e = 0; e < events.Count; e++)
                    {
                        CountryEvent item = events[e];
                        if (item == null || item.year < record.year || item.year > end) continue;
                        if (item.kind == CountryEventKind.CityTaken) best++;
                        else if (item.kind == CountryEventKind.CityLost) best--;
                        if (best < 0) best = 0;
                        if (best > peak) peak = best;
                    }
                }
                if (record.endCities > peak) peak = record.endCities;
                record.peakCities = peak;
                record.peakCitiesEstimated = true;
            }
        }
    }

    /// <summary>
    /// 峰值不变量：不低于即位城数、不低于卸任城数。旧档里 v20 头几版没在卸任时补峰，
    /// save4 出现 4 例「峰值 4 / 卸任 5」；这里在读档后统一夹一次，幂等、不标 estimated
    /// （这两个数是快照事实，不是回放推测）。
    /// </summary>
    private static void ClampPeakCities()
    {
        foreach (KingdomLedger ledger in _kingdoms.Values)
        {
            if (ledger == null || ledger.records == null) continue;
            for (int i = 0; i < ledger.records.Count; i++)
            {
                ReignRecord record = ledger.records[i];
                if (record == null) continue;
                int floor = record.reignCities > record.endCities ? record.reignCities : record.endCities;
                if (floor > record.peakCities) record.peakCities = floor;
            }
        }
    }

    /// <summary>
    /// 每年采一次疆域峰值（v20）。只在王国与在任记录都对得上时写；读数不可考就不动，
    /// 不拿 0 冒充事实。挂接点是 ChronicleYearly 的年度观察。
    /// </summary>
    internal static void ObserveReignCities(Kingdom pKingdom, int worldLand, int worldPopulation)
    {
        if (ReadOnly || !_world_ready || pKingdom == null || pKingdom.data == null) return;
        Actor king = pKingdom.king;
        if (king == null || king.data == null) return;
        ReignRecord record;
        if (!TryGetRecordForActor(pKingdom, king.data.id, out record) || record == null) return;
        if (record.reignEndYear >= 0) return;

        bool known;
        int cities = SafeCityCount(pKingdom, out known);
        if (known) record.peakCities = Math.Max(record.peakCities, cities);
        int land = SafeLand(pKingdom, out known);
        if (known) record.peakLand = Math.Max(record.peakLand, land);
        if (worldLand > 0) record.endWorldLand = worldLand;
        if (worldPopulation > 0) record.endWorldPop = worldPopulation;
    }

    internal static void ObserveContemporaryScale(Kingdom pKingdom, int pYear, int pCities,
        PosthumousContemporaryMeasure pMeasure)
    {
        if (ReadOnly || !_world_ready || pYear <= 0
            || !TryGetReigningRecord(pKingdom, out ReignRecord record)
            || record.posthumousFinalized || record.deathYear >= 0 || pYear < record.year
            || pYear <= record.contemporaryLastYear || record.contemporaryScaleQualified) return;

        var state = new PosthumousContemporaryState
        {
            lastYear = record.contemporaryLastYear,
            landYears = record.contemporaryLandYears,
            popYears = record.contemporaryPopYears
        };
        PosthumousModelCore.AdvanceContemporaryWindow(ref state, pYear, pCities, pMeasure.comparableKingdoms,
            pMeasure.landDimensionValid, pMeasure.landShare, pMeasure.landRank, pMeasure.landRank1Sole,
            pMeasure.popDimensionValid, pMeasure.popShare, pMeasure.popRank, pMeasure.popRank1Sole);
        record.contemporaryLastYear = state.lastYear;
        record.contemporaryLandYears = state.landYears;
        record.contemporaryPopYears = state.popYears;
        record.contemporaryScaleQualified = state.qualified;
        RequestChronicleFlush();
    }

    /// <summary>正文一任落一条事实；reignId 与正文同源，同一条任期不会重复计数。</summary>
    private static void AppendReignFact(long pKingdomId, ReignRecord pRecord, long pClanId = -1L)
    {
        if (pRecord == null || pRecord.toId < 0L) return;
        LoadReignFact(new ReignFact
        {
            reignId = pRecord.reignId,
            kingdomId = pKingdomId,
            actorId = pRecord.toId,
            year = pRecord.year,
            clanId = pClanId,
            provisional = pRecord.accessionKind == AccessionKinds.Provisional
        });
    }

    private static void LoadReignFact(ReignFact pFact)
    {
        if (pFact == null || pFact.actorId < 0L) return;
        if (pFact.reignId >= 0L)
        {
            if (RulerByReign.ContainsKey(pFact.reignId)) return;
            RulerByReign.Add(pFact.reignId, pFact.actorId);
        }
        else if (!LegacyReignKeys.Add(pFact.kingdomId + "|" + pFact.actorId + "|" + pFact.year)) return;

        _reignFacts.Add(pFact);
        int count;
        _reignsByActor.TryGetValue(pFact.actorId, out count);
        _reignsByActor[pFact.actorId] = count + 1;
        _historyRevision++;
    }

    private static void LoadLordship(LordshipRecord pItem)
    {
        if (pItem == null || pItem.cityId < 0L || pItem.actorId < 0L) return;
        if (!_lordshipKeys.Add(LordshipKey(pItem.cityId, pItem.actorId, pItem.kingdomId, pItem.year))) return;

        _lordships.Add(pItem);
        IndexOfficeTerm(LordshipsByCity, pItem.cityId, pItem);
        IndexOfficeTerm(LordshipsByClan, pItem.clanId, pItem);
        IndexLordshipAppointment(pItem);
        string site = pItem.cityId + "|" + pItem.actorId;
        _lordshipSites.Add(site);

        List<string> cities;
        if (!_lordCitiesByActor.TryGetValue(pItem.actorId, out cities))
        {
            cities = new List<string>();
            _lordCitiesByActor[pItem.actorId] = cities;
        }
        if (!string.IsNullOrEmpty(pItem.cityName) && !cities.Contains(pItem.cityName))
            cities.Add(pItem.cityName);
        _historyRevision++;
    }

    private static string LordshipKey(long pCityId, long pActorId, long pKingdomId, int pYear)
    {
        return pCityId + "|" + pActorId + "|" + pKingdomId + "|" + pYear;
    }

    /// <summary>
    /// 记一任城主（v16 / D177）。原版 City.addRuler 每就任一次调用，原版自己只留最近 30 任，
    /// 这一层永不裁剪——「出过领主」不再随城主任期表滚动而少算。
    /// 只记事实，不改任何玩法状态；读档只读态下整条跳过。
    /// </summary>
    public static void RecordLordship(City pCity, Actor pActor)
    {
        if (ReadOnly || !_world_ready) return;
        if (pCity == null || pCity.data == null || pActor == null || pActor.data == null) return;

        long city_id = pCity.getID();
        long actor_id = pActor.data.id;
        if (city_id < 0L || actor_id < 0L) return;

        AddLordship(city_id, pCity.name,
            pCity.kingdom == null ? -1L : pCity.kingdom.getID(),
            actor_id, SafeActorName(pActor), Date.getCurrentYear(), pActor.clan?.getID() ?? -1L);
        if (pCity.data.total_leaders > 0)
            RecordClanCareerFact("Lordship", city_id, pCity.data.total_leaders, actor_id, pActor.clan?.getID() ?? -1L);
    }

    internal static void ConfirmLordshipAppointment(City city, Actor actor, Kingdom kingdom, long rulerId)
    {
        if (ReadOnly || !WorldReady || city?.data == null || actor?.data == null || kingdom?.data == null ||
            city.leader != actor || city.data.leaderID != actor.getID() || city.kingdom != kingdom ||
            actor.city != city || actor.kingdom != kingdom || !actor.isAlive()) return;
        long cityId = city.getID(), actorId = actor.getID(), kingdomId = kingdom.getID();
        int year = Date.getCurrentYear();
        LordshipRecord record = _lordships.FindLast(item => item.cityId == cityId && item.actorId == actorId &&
            item.kingdomId == kingdomId && item.year == year);
        if (record == null || record.appointmentRulerId == rulerId) return;
        record.appointmentRulerId = rulerId;
        IndexLordshipAppointment(record);
        RecordBiographyTraitBoundary(actor, year, "Office", "Lordship", cityId, kingdomId);
        _historyRevision++;
        RequestChronicleFlush();
    }

    private static void IndexLordshipAppointment(LordshipRecord record)
    {
        if (!record.appointmentRulerId.HasValue) return;
        var key = (record.cityId, record.actorId, record.kingdomId);
        if (!LordshipAppointments.TryGetValue(key, out LordshipRecord latest) || latest.year <= record.year)
            LordshipAppointments[key] = record;
    }

    internal static long? ReadLordshipAppointmentRuler(long cityId, long actorId, long kingdomId) =>
        LordshipAppointments.TryGetValue((cityId, actorId, kingdomId), out LordshipRecord term) &&
        term.appointmentRulerId > 0 ? term.appointmentRulerId : null;

    private static void AddLordship(long pCityId, string pCityName, long pKingdomId,
        long pActorId, string pActorName, int pYear, long pClanId = -1L)
    {
        if (pCityId < 0L || pActorId < 0L) return;

        // 年份不可考（-1）只用于旧档补种的现任城主：同城同人已有任何年份的记录时不再补。
        if (pYear < 0 && _lordshipSites.Contains(pCityId + "|" + pActorId)) return;

        LoadLordship(new LordshipRecord
        {
            cityId = pCityId,
            cityName = pCityName ?? string.Empty,
            kingdomId = pKingdomId,
            actorId = pActorId,
            actorName = pActorName ?? string.Empty,
            year = pYear,
            clanId = pClanId
        });
    }

    /// <summary>
    /// 旧档补种：从现存城市的 past_rulers 与 leaderID 补一次城主事实（D177）。
    /// past_rulers 最多 30 条——更早的城主原版没留，补不回来；只种一次，不重复翻倍。
    /// </summary>
    private static void SeedLordshipsFromWorld()
    {
        if (_lordshipsSeeded) return;
        _lordshipsSeeded = true;
        if (ReadOnly) return;
        if (World.world == null || World.world.cities == null) return;

        try
        {
            foreach (City city in World.world.cities)
            {
                if (city == null || city.data == null) continue;
                long city_id = city.getID();
                if (city_id < 0L) continue;
                long kingdom_id = city.kingdom == null ? -1L : city.kingdom.getID();

                List<LeaderEntry> past = city.data.past_rulers;
                if (past != null)
                {
                    for (int i = 0; i < past.Count; i++)
                    {
                        LeaderEntry entry = past[i];
                        if (entry == null || entry.id <= 0L) continue;
                        AddLordship(city_id, city.name, kingdom_id, entry.id, entry.name,
                            LeaderYear(entry));
                    }
                }

                long leader_id = city.data.leaderID;
                if (leader_id > 0L)
                {
                    Actor leader = city.leader;
                    AddLordship(city_id, city.name, kingdom_id, leader_id,
                        leader == null ? string.Empty : SafeActorName(leader), -1);
                }
            }
        }
        catch (Exception e)
        {
            ModClass.LogWarning("城主事实层补种失败：" + e.Message);
        }
    }

    /// <summary>LeaderEntry.timestamp_ago 是就任时刻的世界时间，按原版公式换算成年份。</summary>
    private static int LeaderYear(LeaderEntry pEntry)
    {
        try
        {
            int year = Date.getYear(pEntry.timestamp_ago);
            return year > 0 ? year : -1;
        }
        catch
        {
            return -1;
        }
    }

    /// <summary>只读名字：不走 getName()——命名是惰性的，记账时不能顺手触发命名生成。</summary>
    private static string SafeActorName(Actor pActor)
    {
        try
        {
            return pActor.data == null ? string.Empty : (pActor.data.name ?? string.Empty);
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>事实层版本号：即位/领主变更即 +1。UI 聚合缓存把它当失效键。</summary>
    internal static int HistoryRevision { get { return _historyRevision; } }

    /// <summary>把事实层的「人 → 城名」并进调用方的索引（谱面身份牌用）。</summary>
    internal static void MergeLordships(Dictionary<long, List<string>> pTarget)
    {
        if (pTarget == null) return;
        foreach (KeyValuePair<long, List<string>> pair in _lordCitiesByActor)
        {
            List<string> cities;
            if (!pTarget.TryGetValue(pair.Key, out cities))
            {
                cities = new List<string>();
                pTarget[pair.Key] = cities;
            }
            for (int i = 0; i < pair.Value.Count; i++)
                if (!cities.Contains(pair.Value[i])) cities.Add(pair.Value[i]);
        }
    }

    /// <summary>此人是否任过城主：只读事实层（v16 起），不再受原版 30 任窗口限制。</summary>
    internal static bool HasLordship(long pActorId)
    {
        return _lordCitiesByActor.ContainsKey(pActorId);
    }


    /// <summary>
    /// 裂国：母国记 SplitOff、子国记 SplitFrom，并向子国补一条 Founded。
    /// 子国 Founded 的 related 固定 -1，与 KingdomFoundingPatch 的回调同键；
    /// City.makeOwnKingdom 会转调 makeNewCivKingdom，双触发由幂等键吸收（V4）。
    /// </summary>
    public static bool RecordCountrySplit(long pParentKingdomId, string pParentName,
        long pChildKingdomId, string pChildName, int pYear, string pNote, string pOrigin = null)
    {
        if (ReadOnly || !_world_ready) return false;
        if (pParentKingdomId < 0L || pChildKingdomId < 0L ||
            pParentKingdomId == pChildKingdomId) return false;

        // 子国建档由 Founded 负责，母国建档由 SplitOff 事件负责；不在这里重复查表。
        RecordCountryFounded(pChildKingdomId, pChildName, pYear, pNote, null, pOrigin);
        RecordCountryEvent(pParentKingdomId, CountryEventKind.SplitOff, pYear, pChildKingdomId,
            -1L, null, null, pParentName, pNote, pChildName);
        RecordCountryEvent(pChildKingdomId, CountryEventKind.SplitFrom, pYear, pParentKingdomId,
            -1L, null, null, pChildName, pNote, pParentName);
        return true;
    }

    /// <summary>
    /// 城池转属：旧国 CityLost、新国 CityTaken，双侧各一条。
    /// from/to 任一为 -1 时只记存在的一侧（无主城建立 / 城随国灭）。
    /// </summary>
    public static bool RecordCountryCityTransfer(long pCityId, string pCityName,
        long pFromKingdomId, string pFromName, long pToKingdomId, string pToName, int pYear,
        string pNote, string pRemovalEvidence = null, string pTransferKind = null, bool? pWasCapital = null,
        long pWarId = -1L, long pCapturingKingdomId = -1L, string pCapturingKingdomName = null)
    {
        if (ReadOnly || !_world_ready || pCityId < 0L) return false;
        if (pFromKingdomId == pToKingdomId) return false;

        if (LatestCityTransfers.TryGetValue(pCityId, out CountryEvent previous))
        {
            bool lost = previous.kind == CountryEventKind.CityLost;
            long priorFrom = lost ? previous.kingdomId : previous.relatedKingdomId;
            long priorTo = lost ? previous.relatedKingdomId : previous.kingdomId;
            if (priorFrom == pFromKingdomId && priorTo == pToKingdomId && previous.year == pYear)
                return false;
        }

        var transfer = new CountryEvent
        {
            cityTransferId = _nextCountryEventId,
            warId = pTransferKind == CityTransferKind.Capture ? pWarId : -1L,
            cityWasCapital = pWasCapital,
            cityTransferKind = pTransferKind ?? string.Empty,
            capturingKingdomId = pCapturingKingdomId,
            capturingKingdomName = pCapturingKingdomName ?? string.Empty
        };
        if (pTransferKind == CityTransferKind.Capture && pToKingdomId >= 0 && pToKingdomId == pCapturingKingdomId &&
            RecentCityLosses.TryGetValue((pCityId, pToKingdomId), out CountryEvent priorLoss))
        {
            transfer.recoveredByKingdomId = pToKingdomId;
            transfer.recoveredFormerCapital = priorLoss.cityWasCapital;
        }
        bool wrote = false;
        if (pFromKingdomId >= 0L)
        {
            RemovePrestigeCity(pFromKingdomId, pCityId);
            wrote |= RecordCountryEvent(pFromKingdomId, CountryEventKind.CityLost, pYear,
                pToKingdomId, pCityId, pCityName, null, pFromName, pNote, pToName,
                pRemovalEvidence: pRemovalEvidence, pTransfer: transfer) != null;
        }
        if (pToKingdomId >= 0L)
        {
            wrote |= RecordCountryEvent(pToKingdomId, CountryEventKind.CityTaken, pYear,
                pFromKingdomId, pCityId, pCityName, null, pToName, pNote, pFromName, pTransfer: transfer) != null;
        }
        if (wrote) RequestChronicleFlush();
        return wrote;
    }

    private static void IndexCityTransfer(CountryEvent item)
    {
        if (item.cityId < 0 || (item.kind != CountryEventKind.CityLost && item.kind != CountryEventKind.CityTaken)) return;
        LatestCityTransfers[item.cityId] = item;
        if (item.kind == CountryEventKind.CityTaken) RecentCityLosses.Remove((item.cityId, item.kingdomId));
        else if (item.relatedKingdomId >= 0L) RecentCityLosses[(item.cityId, item.kingdomId)] = item;
        if (item.warId < 0 || item.kind != CountryEventKind.CityLost) return;
        if (!WarCityTransfers.TryGetValue(item.warId, out List<CountryEvent> events))
            WarCityTransfers[item.warId] = events = new List<CountryEvent>();
        events.Add(item);
    }

    internal static IReadOnlyList<CountryEvent> GetWarCityTransfers(long warId) =>
        WarCityTransfers.TryGetValue(warId, out List<CountryEvent> events) ? events : NoCountryEvents;

    internal static WarRecord ReadWar(long warId) => FindWar(warId);

    internal static long FindCityCaptureWar(Kingdom losing, Kingdom capturing, Kingdom recipient)
    {
        if (losing?.data == null || capturing?.data == null || recipient?.data == null) return -1L;
        long losingId = losing.getID(), capturingId = capturing.getID(), recipientId = recipient.getID();
        War candidate = null;
        foreach (War war in capturing.getWars(false))
        {
            if (war?.data == null || war.data.id < 0L || war.hasEnded()) continue;
            if (!war.isInWarWith(capturing, losing) || !IsActiveWarMember(war, losingId) ||
                !IsActiveWarMember(war, capturingId)) continue;
            if (candidate != null && candidate.data.id != war.data.id) return -1L;
            candidate = war;
        }
        return candidate != null && IsActiveWarMember(candidate, recipientId) && candidate.isInWarWith(recipient, losing)
            ? candidate.data.id : -1L;
    }

    private static bool IsActiveWarMember(War war, long kingdomId)
    {
        if (FindWar(war.data.id)?.ParticipantOf(kingdomId)?.settled == true) return false;
        return war.data.list_attackers?.Contains(kingdomId) == true || war.data.list_defenders?.Contains(kingdomId) == true;
    }

    /// <summary>
    /// 和平并入（宪法 5.5.5，v1.35）：本国无城主可摄政，城市逐座转归邻国，随后按 5.6 注销。
    /// 城池转属由 CityTaken/CityLost 记；这里只记「为什么并出去」这一条国史。
    /// </summary>
    public static CountryEvent RecordCountryAnnexed(long pKingdomId, string pName,
        long pToKingdomId, string pToName, int pYear)
    {
        if (ReadOnly || !_world_ready || pKingdomId < 0L || pToKingdomId < 0L || pKingdomId == pToKingdomId) return null;
        return RecordCountryEvent(pKingdomId, CountryEventKind.Annexed, pYear, pToKingdomId, -1L,
            null, null, pName, "无嗣无主，并入邻国", pToName, pRemovalEvidence: CountryRemovalCause.Annexed);
    }

    internal static void RecordCountryPartitionDissolved(long kingdomId, string name, int year)
    {
        RecordCountryEvent(kingdomId, CountryEventKind.PartitionDissolved, year, -1L, -1L,
            null, null, name, "国无嗣，诸城各自自立。", pRemovalEvidence: CountryRemovalCause.Partitioned);
    }

    private static CountryEvent FindCountryRemovalEvidence(long kingdomId, int year)
    {
        IReadOnlyList<CountryEvent> events = CountryEvents(kingdomId);
        for (int i = events.Count - 1; i >= 0; i--)
        {
            CountryEvent item = events[i];
            if (item.year > year) continue;
            if (item.kind == CountryEventKind.CityTaken) break;
            if (!string.IsNullOrEmpty(item.removalEvidence)) return item;
            if (item.kind == CountryEventKind.CityLost) break;
        }
        return null;
    }

    /// <summary>
    /// 国家终结（唯一事实来源：KingdomManager.removeObject）。第一次终结即冻结，重复回调不改写。
    /// 无王、无城、播报缺失都不得调用这里——它们只是暂时状态（D103/d）。
    /// </summary>
    public static CountryRecord RecordCountryEnded(long pKingdomId, string pName, int pYear,
        long pLastKingId, string pLastKingName, int pEndCities, int pEndPopulation,
        bool pStatsKnown, string pNote, long pUnionWinnerId = -1L, string pUnionWinnerName = null)
    {
        if (ReadOnly || !_world_ready || pKingdomId < 0L) return null;

        CountryRecord existing;
        if (_countries.TryGetValue(pKingdomId, out existing) && existing.HasEnded()) return existing;

        CountryRecord record = EnsureCountry(pKingdomId, pName, pYear);
        if (record == null) return null;

        if (pStatsKnown && pEndCities == 0 && pUnionWinnerId >= 0L && pUnionWinnerId != pKingdomId)
        {
            record.endCause = CountryRemovalCause.RestorationUnion;
            record.endRelatedKingdomId = pUnionWinnerId;
            record.endRelatedKingdomName = pUnionWinnerName ?? string.Empty;
        }
        else
        {
            CountryEvent evidence = pStatsKnown && pEndCities > 0 ? null : FindCountryRemovalEvidence(pKingdomId, pYear);
            record.endCause = evidence?.removalEvidence ?? CountryRemovalCause.Unknown;
            record.endRelatedKingdomId = evidence?.relatedKingdomId ?? -1L;
            record.endRelatedKingdomName = evidence?.relatedKingdomName ?? string.Empty;
        }
        RecordCountryEvent(pKingdomId, CountryEventKind.Ended, pYear, record.endRelatedKingdomId, -1L,
            null, null, pName, pNote, record.endRelatedKingdomName);

        DynastyRecord current = record.Current();
        if (current != null)
        {
            current.endedYear = pYear;
            current.endKind = CountryEndKind.Removed;
            SuspendDynastyPeerages29(record.kingdomId, current.index, pYear, current.endKind);
            EndMandateStage(record, current);
        }

        record.lastKingId = pLastKingId;
        record.lastKingName = pLastKingName ?? string.Empty;
        record.endCities = pEndCities;
        record.endPopulation = pEndPopulation;
        record.endStatsKnown = pStatsKnown;
        KingdomLedger ledger;
        if (_kingdoms.TryGetValue(pKingdomId, out ledger) && ledger.records.Count > 0)
        {
            ReignRecord last = ledger.records[ledger.records.Count - 1];
            if (last != null && last.reignEndYear < 0)
            {
                last.reignEndYear = pYear; last.endKind = ReignEndKind.CountryEnded; last.endSource = ReignEndKind.CountryEnded;
                last.prestigeBaseline = null;
                last.endSnapshotFinalized = true;
                CaptureEndWorldSize(last);
                if (pStatsKnown)
                {
                    last.endCities = pEndCities;
                    last.endPopulation = pEndPopulation;
                    if (pEndCities > last.peakCities) last.peakCities = pEndCities;
                }
                last.statsKnown &= pStatsKnown;
            }
        }
        return record;
    }

    /// <summary>取档案；不存在则建档。firstSeenYear 只记首次看到的那一年，不冒充建国年。
    ///
    /// 首次见到国名时同步开一条朝（元年留 -1，等建国事件补）：这样「已观测到国名、
    /// 但还不知道哪年立国」的旧档也有朝可挂，不必靠派生兜底。
    /// 已经有朝时只更新本朝的终局国名——写事件会带新名进来，那是本朝改名，不是开新朝。
    /// </summary>
    internal static CountryRecord EnsureCountry(long pKingdomId, string pName, int pYear)
    {
        if (pKingdomId < 0L) return null;

        CountryRecord record;
        if (!_countries.TryGetValue(pKingdomId, out record))
        {
            record = new CountryRecord { kingdomId = pKingdomId, firstSeenYear = pYear };
            _countries[pKingdomId] = record;
        }
        ObserveCountryFirstSeen(record, pYear);

        if (!string.IsNullOrEmpty(pName))
        {
            if (record.dynasties == null) record.dynasties = new List<DynastyRecord>();

            DynastyRecord current = record.Current();
            if (current == null)
            {
                record.dynasties.Add(new DynastyRecord
                {
                    index = 1,
                    firstName = pName,
                    lastName = pName,
                    // 国号从起始国名剥出（宪法 11.13.2）：建档即写死，不留空等读路径派生。
                    realm = RealmName.FromName(pName),
                    foundedYear = -1
                });
            }
            else
            {
                ObserveDynastyName(current, pName);
            }

            // 名字沿革只由建国/改名事件写。被动观测只更新本朝终局名，
            // 否则同一份沿革会被观测与事件各记一次，撑成两倍（D103/f、D111）。
        }
        return record;
    }

    private static void ObserveCountryFirstSeen(CountryRecord country, int year)
    {
        // 事件带回了更早的年份：始见年可以提前，但绝不当成建国年。
        if (year >= 0 && (country.firstSeenYear < 0 || year < country.firstSeenYear))
            country.firstSeenYear = year;
    }

    private static void ObserveDynastyName(DynastyRecord dynasty, string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        if (string.IsNullOrEmpty(dynasty.firstName)) dynasty.firstName = name;
        dynasty.lastName = name;
    }

    private static void AppendCountryName(CountryRecord pRecord, string pName)
    {
        if (string.IsNullOrEmpty(pName)) return;
        if (pRecord.nameHistory == null) pRecord.nameHistory = new List<string>();

        int last = pRecord.nameHistory.Count - 1;
        if (last >= 0 &&
            string.Equals(pRecord.nameHistory[last], pName, StringComparison.Ordinal)) return;
        pRecord.nameHistory.Add(pName);
    }

    /// <summary>
    /// 国家级事件的幂等键。note 不参与：同一事实换个说法重复投递仍只落一条。
    /// 字符串按 Ordinal 比较，避免文化/大小写影响身份。
    /// </summary>
    private struct CountryEventKey : IEquatable<CountryEventKey>
    {
        private readonly long _kingdomId;
        private readonly string _kind;
        private readonly int _year;
        private readonly long _relatedKingdomId;
        private readonly long _cityId;
        private readonly string _oldName;
        private readonly string _newName;
        private readonly int _dynastyIndex;
        private readonly long _coupAttemptId;

        public CountryEventKey(long pKingdomId, string pKind, int pYear, long pRelatedKingdomId,
            long pCityId, string pOldName, string pNewName, int pDynastyIndex = -1, long pCoupAttemptId = -1L)
        {
            _kingdomId = pKingdomId;
            _kind = pKind ?? string.Empty;
            _year = pYear;
            _relatedKingdomId = pRelatedKingdomId;
            _cityId = pCityId;
            _oldName = pOldName ?? string.Empty;
            _newName = pNewName ?? string.Empty;
            _coupAttemptId = pKind == CountryEventKind.CoupWithinDynasty ? pCoupAttemptId : -1L;
            _dynastyIndex = pDynastyIndex > 0 && (pKind == CountryEventKind.DynastyChanged
                || pKind == CountryEventKind.Usurped) ? pDynastyIndex : -1;
        }

        public bool Equals(CountryEventKey pOther)
        {
            if (_coupAttemptId >= 0L || pOther._coupAttemptId >= 0L)
                return _kingdomId == pOther._kingdomId && _coupAttemptId == pOther._coupAttemptId;
            if (_dynastyIndex > 0 || pOther._dynastyIndex > 0)
                return _kingdomId == pOther._kingdomId && _dynastyIndex == pOther._dynastyIndex
                    && string.Equals(_kind, pOther._kind, StringComparison.Ordinal);
            return _kingdomId == pOther._kingdomId
                   && _year == pOther._year
                   && _relatedKingdomId == pOther._relatedKingdomId
                   && _cityId == pOther._cityId
                   && string.Equals(_kind, pOther._kind, StringComparison.Ordinal)
                   && string.Equals(_oldName, pOther._oldName, StringComparison.Ordinal)
                   && string.Equals(_newName, pOther._newName, StringComparison.Ordinal);
        }

        public override bool Equals(object pObject)
        {
            return pObject is CountryEventKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = _kingdomId.GetHashCode();
                if (_coupAttemptId >= 0L) return (hash * 397) ^ _coupAttemptId.GetHashCode();
                if (_dynastyIndex > 0)
                    return ((hash * 397) ^ _dynastyIndex) * 397 ^ StringComparer.Ordinal.GetHashCode(_kind);
                hash = (hash * 397) ^ _year;
                hash = (hash * 397) ^ _relatedKingdomId.GetHashCode();
                hash = (hash * 397) ^ _cityId.GetHashCode();
                hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(_kind);
                hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(_oldName);
                hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(_newName);
                return hash;
            }
        }
    }

    /// <summary>该王国账本里出现过的即位者 id（不含读档恢复），供 reigned_ids 重建。</summary>
    public static List<long> AccessionIds(long pKingdomId)
    {
        List<long> result = new List<long>();
        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdomId, out ledger) || ledger == null) return result;

        HashSet<long> seen = new HashSet<long>();
        for (int i = 0; i < ledger.records.Count; i++)
        {
            ReignRecord record = ledger.records[i];
            if (record == null || record.toId <= 0L) continue;
            if (seen.Add(record.toId)) result.Add(record.toId);
        }

        return result;
    }

    /// <summary>只读事件表（UI/导出用）。</summary>
    public static IReadOnlyList<LedgerEvent> LedgerEvents(long pKingdomId)
    {
        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pKingdomId, out ledger) || ledger == null)
            return Array.Empty<LedgerEvent>();
        return ledger.ledgerEvents;
    }

    public static IReadOnlyList<LedgerEvent> ClanEvents { get { return _clanEvents; } }

    private static string JoinIds(IList<long> pIds)
    {
        if (pIds == null || pIds.Count == 0) return string.Empty;

        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < pIds.Count; i++)
        {
            if (i > 0) builder.Append(';');
            builder.Append(pIds[i]);
        }
        return builder.ToString();
    }

    internal static bool IsRepeatAccession(ReignRecord last, long actorId) =>
        last != null && last.toId == actorId && last.reignEndYear < 0;

    internal static void FreezeAccessionPredecessor(Kingdom kingdom, ReignRecord previous)
    {
        if (previous != null)
            EndReignRecord(kingdom, previous, Date.getCurrentYear(), ReignEndKind.Replaced, "Accession");
    }

    internal static KinshipResult DescribeAccessionKinship(long previousId, long successorId) =>
        KinshipRules.Describe(_graph, previousId, successorId);

    internal static ReignRecord CreateAccessionRecord(Kingdom pKingdom, KingdomLedger ledger, ReignRecord previous,
        long pPrevId, string pPrevName, Actor pNewKing, int accessionYear, AccessionContext context,
        KinshipResult kinship, bool usurped, string newDynastyName = null)
    {
        long new_id = pNewKing.data.id;
        int generation = 1;
        bool generation_known = true;

        if (previous != null && pPrevId >= 0L)
        {
            int previous_generation = previous.dynastyGeneration < 1 ? 1 : previous.dynastyGeneration;

            if (usurped)
            {
                generation = 1;
            }
            else if (!kinship.known)
            {
                // 谱系快照缺失：沿用前任的世代，不假装知道，也不当成改朝
                generation = previous_generation;
                generation_known = false;
            }
            else
            {
                // 继任者比前任高 (from-to) 世；父传子为 +1，兄终弟及为 0
                generation = previous_generation - (kinship.fromDistance - kinship.toDistance);
                if (generation < 1) generation = 1;
            }
        }

        // 国号从国名剥出（宪法 11.13.2）：同朝继位沿用本朝国号，改朝按新国名重算。
        // 不看都城、不看族姓——史书国号来自封地与地名，不是国王的姓，也不是都城的名字。
        string realm = newDynastyName != null ? RealmName.Derive(newDynastyName)
            : previous != null && !usurped && !string.IsNullOrEmpty(previous.realm)
            ? previous.realm
            : RealmName.Derive(pKingdom.name);

        // 即位时的国力快照：读不到就标失载，不把 0 当事实（界面写「无可考」）。
        int snapCities, snapLand, snapPopulation, snapTroops;
        string snapCapital;
        var baseline = accessionYear == Date.getCurrentYear() ? new PrestigeBaseline { lastYear = accessionYear } : null;
        ReadRealmStats(pKingdom, out snapCities, out snapLand, out snapPopulation, out snapTroops, out snapCapital, baseline?.zoneIds);
        if (baseline != null) CapturePrestigeCities(pKingdom, baseline, snapCities, snapLand);
        bool snapCitiesKnown = snapCities >= 0;
        bool snapPopulationKnown = snapPopulation >= 0;

        // 任次是绝对序号（v16）：写入时定值，裁剪不重排（旧档 seq 归一在 MigrateReigns）。
        int next_seq = ledger.nextSeq > 0 ? ledger.nextSeq : ledger.records.Count + 1;
        ledger.nextSeq = next_seq + 1;

        ReignRecord record = new ReignRecord
        {
            seq = next_seq,
            reignId = _nextReignId++,
            coupAttemptId = context.CoupAttemptId,
            militarySuccessionId = context.MilitarySuccessionId,
            year = accessionYear,
            prestigeBaseline = baseline,
            prestigeTerritoryPoints = baseline?.zoneIds?.Count > 0 ? 0 : (int?)null,
            fromId = pPrevId,
            fromName = string.IsNullOrEmpty(pPrevName) ? "（无记录）" : pPrevName,
            toId = new_id,
            toName = pNewKing.getName(),
            clanName = pNewKing.hasClan() && pNewKing.clan != null ? pNewKing.clan.name : string.Empty,
            relation = BuildRelation(pPrevId < 0L ? "首任" : kinship.term, pNewKing),
            tier = pPrevId < 0L ? "—" : kinship.tier,
            degree = (int)kinship.degree,
            fromDistance = kinship.fromDistance,
            toDistance = kinship.toDistance,
            lcaId = kinship.lcaId,
            lcaName = kinship.lcaName ?? string.Empty,
            fromPath = kinship.fromPath ?? string.Empty,
            toPath = kinship.toPath ?? string.Empty,
            pathVersion = 1,
            note = kinship.note ?? string.Empty,
            dynastyGeneration = generation,
            generationKnown = generation_known,
            realm = realm,
            restored = HasReigned(ledger, new_id),
            reignCities = snapCities < 0 ? 0 : snapCities,
            peakCities = snapCities,
            reignPopulation = snapPopulation < 0 ? 0 : snapPopulation,
            reignLand = snapLand,
            peakLand = snapLand,
            reignWorldLand = WorldSize(WorldLand()),
            reignWorldPop = WorldSize(WorldSapientPopulation()),
            reignTroops = snapTroops,
            reignCapital = snapCapital ?? string.Empty,
            // 终止快照先按即位值填：这一任还在位时，「城由 X 至 Y」不能把 Y 读成 int 默认 0，
            // 否则在位王会被写成丢了整个国家。交接与死亡时再覆盖成真正的末值。
            endCities = snapCities < 0 ? 0 : snapCities,
            endPopulation = snapPopulation < 0 ? 0 : snapPopulation,
            endLand = snapLand,
            endTroops = snapTroops,
            endCapital = snapCapital ?? string.Empty,
            statsKnown = snapCitiesKnown && snapPopulationKnown
        };

        if (accessionYear == Date.getCurrentYear())
            RecordBiographyTraitBoundary(pNewKing, accessionYear, "Office", "Reign", record.reignId, pKingdom.getID());

        if (previous != null)
        {
            // 族名可以重名、改名；前任即位时的族属也不证明交接时的族属。
            // 只接受此刻仍可考的前任对象；对象已失载时不由旧快照反推“同族”。
            Actor outgoing = World.world != null && World.world.units != null && pPrevId == previous.toId
                ? World.world.units.get(pPrevId) : null;
            record.sameClan = outgoing != null && outgoing.data != null && !outgoing.isRekt()
                && outgoing.clan != null && outgoing.clan.getID() >= 0L
                && pNewKing.clan != null && outgoing.clan.getID() == pNewKing.clan.getID();
        }

        // P5：幼主辅政只是记录，不改变法统（宪法 11.9.1(3)）。
        pKingdom.data.get(DataS.regent_id, out long regent_id, -1L);
        pKingdom.data.get(DataS.regent_kind, out string regent_kind, string.Empty);
        record.regentId = regent_id;
        record.regentKind = regent_kind ?? string.Empty;
        return record;
    }

    internal static DynastyRecord OpenAccessionDynasty(CountryRecord country, DynastyRecord previous,
        ReignRecord record, string newName, string houseSurname, string foundingCause)
    {
        if (previous != null)
            CloseCurrentDynasty(country, previous.realm, previous.lastName, record.year,
                AccessionKinds.EndsDynastyByUsurpation(record.accessionKind) ? CountryEndKind.Usurped : null);
        OpenDynasty(country, newName != null ? record.realm : string.Empty, newName, record.year, houseSurname);

        DynastyRecord dynasty = country.Current();
        dynasty.foundingCause = foundingCause;
        if (previous != null && !string.IsNullOrEmpty(foundingCause))
        {
            previous.endedByName = record.toName;
            previous.endedNextRealm = record.realm;
        }
        if (foundingCause != DynastyFoundingCause.PartitionSuccession && previous?.phaseState != null)
            dynasty.phaseState = previous.phaseState.Inherit(record.year);
        return dynasty;
    }

    internal static void AssignAccessionDynasty(ReignRecord record, DynastyRecord dynasty, string houseSurname,
        bool isReform, bool recordFounder = false)
    {
        record.dynastyIndex = dynasty.index;
        record.dynastySource = "Accession";
        if (string.IsNullOrEmpty(dynasty.houseSurname) && houseSurname.Length > 0)
            dynasty.houseSurname = houseSurname;
        if (!isReform && !string.IsNullOrEmpty(dynasty.realm)) record.realm = dynasty.realm;
        if (recordFounder && dynasty.founderId < 0L)
        {
            dynasty.founderId = record.toId;
            dynasty.founderName = record.toName;
        }
    }

    internal static void AppendAccessionRecord(KingdomLedger ledger, ReignRecord record)
    {
        ledger.records.Add(record);
        IndexReign(ledger.kingdomId, record);
        // 事实层同步落一条：正文会按 MAX_RECORDS 裁，这一条不裁（D177）。
        AppendReignFact(ledger.kingdomId, record, ClanIdOf(record.toId));
    }

    internal static void CompleteAccessionFacts(Kingdom pKingdom, KingdomLedger ledger, CountryRecord country,
        ReignRecord record, AccessionContext context, bool is_reform, string realm)
    {
        // 只能在帝位结算后采集，不能把改朝前尚未撤销的帝号算给新朝君主。
        if (record.accessionKind != AccessionKinds.Provisional) RecordImperialRuler(pKingdom);
        if (!record.IsRebelLeader && record.accessionKind != AccessionKinds.Provisional)
            SettleCoupPosthumousAtAccession(ledger, record, record.year);

        // P5：法统事件流。改朝记「旧朝结束 + 新朝建立」两条；正常继承只记一条。
        if (is_reform)
        {
            LedgerEvent ended = RecordLedgerEvent(pKingdom, "DynastyEnded", record.fromId, record.toId,
                "旧朝结束：" + record.fromName, context);
            if (ended != null) ended.dynastyIndex = country.dynasties.Count > 1
                ? country.dynasties[country.dynasties.Count - 2].index : -1;
            RecordLedgerEvent(pKingdom, AccessionKinds.DynastyFounded, record.fromId, record.toId,
                "新朝太祖：" + record.toName + "，国号 " + realm +
                (AccessionKinds.EndsDynastyByUsurpation(record.accessionKind) ? "（篡位）" : string.Empty), context);
        }
        else
        {
            RecordLedgerEvent(pKingdom, AccessionKinds.IsActiveCoup(record.accessionKind) ? record.accessionKind : AccessionKinds.LawfulAccession, record.fromId, record.toId,
                record.relation + "（" + record.tier + "）", context);
        }

        if (record.regentId > 0L)
        {
            RecordLedgerEvent(pKingdom, "RegencyRecorded", record.toId, record.regentId,
                "幼主在位，辅政记录：" + LineageReport.RegentText(record.regentKind), context);
        }

        Trim(ledger);
        // D183：即位/改朝这一帧里不写整份快照（大档百毫秒级），只标脏，由帧边界写。
        RequestChronicleFlush();
    }

    /// <summary>
    /// 关系词细化：光写「子」分不清嫡长和幼子，补出生排行，写成「长子」「次子」。
    /// 排行是出生时记下的；旧档没有这个键，退回单字「子」/「女」，不编数字。
    /// </summary>
    internal static string BuildRelation(string pTerm, Actor pNewKing)
    {
        if (string.IsNullOrEmpty(pTerm)) return pTerm;
        if (pTerm != "子" && pTerm != "女") return pTerm;

        int index = KinUtils.GetStoredBirthOrder(pNewKing);
        if (index < 1) return pTerm;

        return KinTermText.ForBirthOrder(index, pTerm == "女");
    }

    /// <summary>
    /// 宗子与前代宗子的关系词。宗祧只看上一位宗子，不像君统那样还要重排王朝世代；
    /// 首任没有前任，直接给「首任」，其余复用君统那套亲等口径与出生排行细化。
    /// 前任 Actor 可能已经销毁，所以只从谱系快照里算，不碰实时对象。
    /// </summary>
    internal static string DescribeChiefRelation(long pPreviousId, Actor pChief)
    {
        if (pChief == null || pChief.data == null) return string.Empty;
        if (pPreviousId < 0L) return "首任";

        KinshipResult kinship = KinshipRules.Describe(_graph, pPreviousId, pChief.data.id);
        return BuildRelation(kinship.term, pChief);
    }

    public const int WAR_WON = 0;
    public const int WAR_LOST = 1;
    public const int WAR_PEACE = 2;

    // 与游戏 WarWinner 枚举一一对应；战事记录只存 int，导出层不依赖游戏枚举。
    public const int WAR_WINNER_UNKNOWN = -1;
    public const int WAR_WINNER_NOBODY = 0;
    public const int WAR_WINNER_ATTACKERS = 1;
    public const int WAR_WINNER_DEFENDERS = 2;
    public const int WAR_WINNER_PEACE = 3;
    public const int WAR_WINNER_MERGED = 4;

    // ------------------------------------------------------------ 逐战事实（D107）

    /// <summary>
    /// 开战落一条逐战事实。WarManager.newWar 完成命名后采集，DiplomacyManager.startWar 再补同盟；即使原版
    /// <c>pLog=false</c> 的静默战争也记，国史才不会漏战。按 <c>War.data.id</c> 幂等。
    /// </summary>
    public static WarRecord RecordWarStart(Kingdom pAttacker, Kingdom pDefender, War pWar)
    {
        if (ReadOnly || !_world_ready || pWar == null || pWar.data == null) return null;
        long id = pWar.data.id;
        if (id < 0L) return null;

        WarRecord record = FindWar(id);
        if (record == null)
        {
            record = new WarRecord { id = id };
            AddWarRecord(record);
        }
        if (record.startYear < 0)
        {
            record.startYear = Date.getCurrentYear();
            record.startUnknown = false;
        }
        MergeWarIdentity(record, pAttacker, pDefender, pWar);
        foreach (long participantId in record.attackerIds) CaptureWarParticipant(record, participantId, true, "WarStart");
        foreach (long participantId in record.defenderIds) CaptureWarParticipant(record, participantId, false, "WarStart");
        CaptureWarSideStats(record, true, false);
        CaptureWarSideStats(record, false, false);
        foreach (long participantId in record.attackerIds) RecordGeneralshipParticipation(participantId, pWar);
        foreach (long participantId in record.defenderIds) RecordGeneralshipParticipation(participantId, pWar);
        return record;
    }

    /// <summary>
    /// 收场补胜负、结束年与双方阵亡。调用点在 RecordWarOutcome 顶部——
    /// 即使本国此刻没有在位王、个人事件被丢弃，逐战事实也不能丢。
    /// </summary>
    public static WarRecord RecordWarEnd(Kingdom pKingdom, War pWar, int pOutcome)
    {
        if (ReadOnly || !_world_ready || pWar == null || pWar.data == null) return null;
        long id = pWar.data.id;
        if (id < 0L) return null;

        WarRecord record = FindWar(id);
        if (record == null)
        {
            // 开战前没挂上钩子（旧档/热加载）：只记收场，起年与发动者标失载。
            record = new WarRecord { id = id, startYear = -1, startUnknown = true };
            AddWarRecord(record);
        }
        MergeWarIdentity(record, null, null, pWar);

        if (record.ended) return record;
        record.ended = true;
        record.endYear = Date.getCurrentYear();
        record.winner = (int)pWar.data.winner;
        WarFact("deadAttackers", () => { record.deadAttackers = pWar.getDeadAttackers(); });
        WarFact("deadDefenders", () => { record.deadDefenders = pWar.getDeadDefenders(); });
        WarFact("allAttackers", () => { MergeWarIds(record.attackerIds, pWar.getAllAttackers()); });
        WarFact("allDefenders", () => { MergeWarIds(record.defenderIds, pWar.getAllDefenders()); });
        CaptureWarSideStats(record, true, true);
        CaptureWarSideStats(record, false, true);
        if (WarCityTransfers.TryGetValue(record.id, out List<CountryEvent> changes))
        {
            record.finalCityOwners = new List<WarCityFinalOwner>();
            var seenCities = new HashSet<long>();
            foreach (CountryEvent change in changes)
            {
                if (!seenCities.Add(change.cityId)) continue;
                City city = World.world?.cities?.get(change.cityId);
                if (city?.kingdom?.data == null) continue;
                record.finalCityOwners.Add(new WarCityFinalOwner { cityId = change.cityId, cityName = city.name,
                    kingdomId = city.kingdom.getID(), kingdomName = city.kingdom.name });
            }
        }
        return record;
    }

    /// <summary>
    /// 都城易主：把都名挂到当事双方正在进行的那场战事上（阵地易主后由城陷钩子调用）。
    /// 找不到双方共在的未结战事就什么也不写——陷都不是独立事件，没战事就没有可挂的句子。
    /// 同一役只记第一次陷都，之后夺回再陷不覆盖。
    /// </summary>
    public static void NoteCapitalFall(long pLoserId, long pWinnerId, string pCityName)
    {
        if (ReadOnly || !_world_ready || pLoserId < 0L || pWinnerId < 0L) return;
        string city = (pCityName ?? string.Empty).Trim();
        if (city.Length == 0) return;

        for (int i = _wars.Count - 1; i >= 0; i--)
        {
            WarRecord war = _wars[i];
            if (war == null || war.ended) continue;
            bool loserAttacker = ContainsId(war.attackerIds, pLoserId);
            bool loserDefender = ContainsId(war.defenderIds, pLoserId);
            if (!loserAttacker && !loserDefender) continue;
            bool winnerOpposite = loserAttacker
                ? ContainsId(war.defenderIds, pWinnerId)
                : ContainsId(war.attackerIds, pWinnerId);
            if (!winnerOpposite) continue;

            WarParticipantRecord loser = war.ParticipantOf(pLoserId);
            if (loser != null && !loser.settled) loser.capitalLost = true;

            if (loserAttacker)
            {
                if (war.attackerCapitalLost.Length == 0) war.attackerCapitalLost = city;
            }
            else if (war.defenderCapitalLost.Length == 0)
            {
                war.defenderCapitalLost = city;
            }
            return;
        }
    }

    /// <summary>全部逐战事实（只读）。导出中心做战事表时用，不按国过滤。</summary>
    public static IReadOnlyList<WarRecord> Wars()
    {
        return _wars;
    }

    /// <summary>某国参与过的逐战事实，按开战年排序；起年失载的排最后。只读副本。</summary>
    public static List<WarRecord> GetWarsForKingdom(long pKingdomId)    {
        List<WarRecord> result = new List<WarRecord>();
        for (int i = 0; i < _wars.Count; i++)
        {
            WarRecord war = _wars[i];
            if (war == null) continue;
            if (war.attackerKingdomId == pKingdomId || war.defenderKingdomId == pKingdomId
                || ContainsId(war.attackerIds, pKingdomId) || ContainsId(war.defenderIds, pKingdomId))
            {
                result.Add(war);
            }
        }
        result.Sort(CompareWars);
        return result;
    }

    private static WarRecord FindWar(long pId)
    {
        return _warById.TryGetValue(pId, out WarRecord war) ? war : null;
    }

    private static void AddWarRecord(WarRecord war)
    {
        _wars.Add(war);
        _warById[war.id] = war;
    }

    private static void MergeWarIdentity(WarRecord pRecord, Kingdom pAttacker, Kingdom pDefender, War pWar)
    {
        WarData data = pWar.data;
        if (string.IsNullOrEmpty(pRecord.name)) pRecord.name = data.name ?? string.Empty;
        if (string.IsNullOrEmpty(pRecord.warType)) pRecord.warType = data.war_type ?? string.Empty;
        WarFact("totalWar", () => { pRecord.totalWar |= pWar.isTotalWar(); });

        Kingdom attacker = null;
        Kingdom defender = null;
        WarFact("mainAttacker", () => { attacker = pWar.getMainAttacker(); });
        if (attacker == null) attacker = pAttacker;
        WarFact("mainDefender", () => { defender = pWar.getMainDefender(); });
        if (defender == null) defender = pDefender;

        if (pRecord.attackerKingdomId < 0L)
            pRecord.attackerKingdomId = attacker != null ? attacker.getID() : data.main_attacker;
        if (pRecord.defenderKingdomId < 0L)
            pRecord.defenderKingdomId = defender != null ? defender.getID() : data.main_defender;
        if (string.IsNullOrEmpty(pRecord.attackerName))
            pRecord.attackerName = attacker != null ? (attacker.name ?? string.Empty)
                : (data.started_by_kingdom_name ?? string.Empty);
        if (string.IsNullOrEmpty(pRecord.defenderName))
            pRecord.defenderName = defender != null ? (defender.name ?? string.Empty) : string.Empty;
        if (pRecord.starterActorId < 0L) pRecord.starterActorId = data.started_by_actor_id;
        if (string.IsNullOrEmpty(pRecord.starterActorName))
            pRecord.starterActorName = data.started_by_actor_name ?? string.Empty;
        if (pRecord.starterKingdomId < 0L) pRecord.starterKingdomId = data.started_by_kingdom_id;
        if (string.IsNullOrEmpty(pRecord.starterKingdomName))
            pRecord.starterKingdomName = data.started_by_kingdom_name ?? string.Empty;

        WarFact("attackers", () => { MergeWarIds(pRecord.attackerIds, pWar.getAttackers()); });
        WarFact("defenders", () => { MergeWarIds(pRecord.defenderIds, pWar.getDefenders()); });
        if (pRecord.attackerIds.Count == 0 && pRecord.attackerKingdomId >= 0L)
            pRecord.attackerIds.Add(pRecord.attackerKingdomId);
        if (pRecord.defenderIds.Count == 0 && pRecord.defenderKingdomId >= 0L)
            pRecord.defenderIds.Add(pRecord.defenderKingdomId);
    }

    private static void MergeWarIds(List<long> pTarget, IEnumerable<Kingdom> pKingdoms)
    {
        if (pTarget == null || pKingdoms == null) return;
        foreach (Kingdom kingdom in pKingdoms)
        {
            if (kingdom == null || kingdom.data == null) continue;
            long id = kingdom.getID();
            if (id >= 0L && !pTarget.Contains(id)) pTarget.Add(id);
        }
    }

    // 逐战事实来自原版 War 的私有状态：个别版本/时序下会抛。读失败按缺失记（字段保持原值），
    // 不抛异常穿透；同一字段只告警一次，免得每场战争都刷同一条日志。
    private static readonly HashSet<string> _warFactWarned = new HashSet<string>();

    private static void WarFact(string pField, Action pAction)
    {
        try
        {
            pAction();
        }
        catch (Exception e)
        {
            if (_warFactWarned.Add(pField))
                ModClass.LogWarning("逐战事实读取失败，按缺失记：" + pField + " — " + e.Message);
        }
    }

    private static void NormalizeWar(WarRecord pWar)
    {
        if (pWar.name == null) pWar.name = string.Empty;
        if (pWar.warType == null) pWar.warType = string.Empty;
        if (pWar.attackerName == null) pWar.attackerName = string.Empty;
        if (pWar.defenderName == null) pWar.defenderName = string.Empty;
        if (pWar.starterActorName == null) pWar.starterActorName = string.Empty;
        if (pWar.starterKingdomName == null) pWar.starterKingdomName = string.Empty;
        if (pWar.attackerIds == null) pWar.attackerIds = new List<long>();
        if (pWar.defenderIds == null) pWar.defenderIds = new List<long>();
        if (pWar.participants == null) pWar.participants = new List<WarParticipantRecord>();
    }

    private static bool ContainsId(List<long> pIds, long pId)
    {
        if (pIds == null) return false;
        for (int i = 0; i < pIds.Count; i++) if (pIds[i] == pId) return true;
        return false;
    }

    private static int CompareWars(WarRecord pLeft, WarRecord pRight)
    {
        int left = pLeft.startYear > 0 ? pLeft.startYear : int.MaxValue;
        int right = pRight.startYear > 0 ? pRight.startYear : int.MaxValue;
        if (left != right) return left.CompareTo(right);
        return pLeft.id.CompareTo(pRight.id);
    }

    /// <summary>
    /// 记一次战事收场（胜 / 败 / 和）。入口有两个：一是 Kingdom.wonWar / lostWar / madePeace
    /// 的 postfix（War.endForSides 逐国回调）；二是 WarManager.endWar 的 postfix（<see cref="RecordWarClosed"/>）——
    /// 前者只覆盖还在 hashset 里的参战国，收场时已离战/被移除的一方拿不到回调；
    /// endForSides 传 Nobody 时更是一个回调都不发（save22 的建制之役即此情形）。
    ///
    /// 归因口径（D114）：整场战事记在**开战年**在位的君主名下。WarData 只累计双方总阵亡，
    /// 没有逐任、逐日的账；按开战年归因，才能和国史时间线的「开战」条目
    /// （ChronicleExport.ReignAtYear(startYear)）指向同一个人。开战年早于该国首任即位年时
    /// （起兵时尚未建国）归首任。同一国同一战只记一次（ReignRecord.warIds 去重）。
    /// </summary>
    public static void RecordWarOutcome(Kingdom pKingdom, War pWar, int pOutcome)
    {
        RecordWarDeparture(pKingdom, pWar, pOutcome);
    }

    public static WarRecord RecordWarDeparture(Kingdom pKingdom, War pWar, int pOutcome,
        Kingdom peaceOpponent = null, bool leftBeforeWarEnd = false)
    {
        if (ReadOnly || !_world_ready || pKingdom == null || pKingdom.data == null || pWar == null || pWar.data == null) return null;
        if (pWar.data.id < 0L)
        {
            ObserveDynastyPhaseWar(pKingdom.getID(), Date.getCurrentYear());
            ReignRecord current;
            if (TryGetReigningRecord(pKingdom, out current))
            {
                current.prestigeWars = null;
                if (pOutcome == WAR_WON) current.warWon++;
                else if (pOutcome == WAR_LOST) current.warLost++;
                else current.warPeace++;
                ReignTitling.AddWarEvent(current, Date.getCurrentYear(), pOutcome, OpponentName(pWar, pKingdom), 0, 0);
            }
            return null;
        }
        WarRecord war = FindWar(pWar.data.id);
        if (war == null)
        {
            war = new WarRecord { id = pWar.data.id, startUnknown = true };
            AddWarRecord(war);
        }
        MergeWarIdentity(war, null, null, pWar);
        WarParticipantRecord participant = war.ParticipantOf(pKingdom.getID());
        if (participant == null)
            participant = CaptureWarParticipant(war, pKingdom.getID(), ContainsId(war.attackerIds, pKingdom.getID()), "LateUnknown");
        SettleParticipant(war, participant, pWar, pOutcome, pKingdom, peaceOpponent,
            leftBeforeWarEnd: leftBeforeWarEnd);
        RequestChronicleFlush();
        return war;
    }

    public static void RecordWarParticipation(Kingdom pKingdom, War pWar)
    {
        if (ReadOnly || !_world_ready || pKingdom == null || pWar == null || pWar.data == null) return;
        RecordGeneralshipParticipation(pKingdom.getID(), pWar);
        WarRecord war = FindWar(pWar.data.id);
        if (war == null)
        {
            war = new WarRecord { id = pWar.data.id, startUnknown = true };
            if (war.id < 0L) return;
            AddWarRecord(war);
        }
        MergeWarIdentity(war, null, null, pWar);
        CaptureWarParticipant(war, pKingdom.getID(), ContainsId(war.attackerIds, pKingdom.getID()), "WarJoin");
    }

    private static WarParticipantRecord CaptureWarParticipant(WarRecord war, long kingdomId, bool attacker, string source)
    {
        ObserveDynastyPhaseWar(kingdomId, Date.getCurrentYear());
        WarParticipantRecord existing = war.ParticipantOf(kingdomId);
        if (existing != null) return existing;
        ReignRecord reigning = null;
        Kingdom live = World.world.kingdoms.get(kingdomId);
        if (source != "LateUnknown" && live != null)
            TryGetReigningRecord(live, out reigning);
        WarParticipantRecord participant = new WarParticipantRecord {
            kingdomId = kingdomId, reignId = reigning == null ? -1 : reigning.reignId,
            actorId = reigning == null ? -1 : reigning.toId,
            joinedYear = source == "LateUnknown" ? -1 : Date.getCurrentYear(),
            kingdomName = source == "LateUnknown" ? string.Empty : live?.name ?? string.Empty,
            capitalLost = source == "LateUnknown" ? (bool?)null : false,
            stance = attacker ? ReignTitling.STANCE_ATTACKER : ReignTitling.STANCE_DEFENDER, source = source
        };
        war.participants.Add(participant);
        return participant;
    }

    public static void RecordWarClosed(War pWar, War surviving = null)
    {
        if (ReadOnly || !_world_ready || pWar == null || pWar.data == null || !pWar.hasEnded()) return;
        WarRecord war = RecordWarEnd(null, pWar, WAR_PEACE);
        if (war == null) return;
        if (war.winner == WAR_WINNER_MERGED && surviving?.data != null && surviving.data.id != war.id)
        {
            war.mergedIntoWarId = surviving.data.id;
            war.mergedIntoWarName = surviving.data.name ?? string.Empty;
        }
        foreach (long id in war.attackerIds)
            if (war.ParticipantOf(id) == null) CaptureWarParticipant(war, id, true, "LateUnknown");
        foreach (long id in war.defenderIds)
            if (war.ParticipantOf(id) == null) CaptureWarParticipant(war, id, false, "LateUnknown");
        foreach (WarParticipantRecord participant in war.participants)
        {
            if (participant.settled) continue;
            bool attacker = participant.stance == ReignTitling.STANCE_ATTACKER;
            int outcome = war.winner == WAR_WINNER_ATTACKERS ? (attacker ? WAR_WON : WAR_LOST)
                : war.winner == WAR_WINNER_DEFENDERS ? (attacker ? WAR_LOST : WAR_WON)
                : war.winner == WAR_WINNER_MERGED || war.winner == WAR_WINNER_UNKNOWN ? -1 : WAR_PEACE;
            SettleParticipant(war, participant, pWar, outcome,
                World.world.kingdoms.get(participant.kingdomId), outcomeFromWarWinner: true);
        }
        RequestChronicleFlush();
    }

    private static void SettleParticipant(WarRecord war, WarParticipantRecord participant, War raw, int outcome,
        Kingdom kingdom, Kingdom peaceOpponent = null, bool outcomeFromWarWinner = false, bool leftBeforeWarEnd = false)
    {
        if (participant == null || participant.settled) return;
        participant.settled = true;
        participant.endYear = Date.getCurrentYear();
        ObserveDynastyPhaseWar(participant.kingdomId, participant.endYear);
        participant.outcome = outcome;
        participant.outcomeFromWarWinner = outcomeFromWarWinner;
        participant.leftBeforeWarEnd = leftBeforeWarEnd;
        participant.endKingdomName = kingdom?.name ?? string.Empty;
        if (outcome == WAR_PEACE && peaceOpponent != null)
        {
            participant.peaceOpponentId = peaceOpponent.getID();
            participant.peaceOpponentName = peaceOpponent.name ?? string.Empty;
        }
        bool attacker = participant.stance == ReignTitling.STANCE_ATTACKER;
        WarFact("participantCasualties", () => {
            participant.deadOurs = attacker ? raw.getDeadAttackers() : raw.getDeadDefenders();
            participant.deadTheirs = attacker ? raw.getDeadDefenders() : raw.getDeadAttackers();
        });
        WarFact("restorationSettlement", () => SettleRestorationAtWarEnd(war, participant));
        if (outcome == WAR_WON)
            WarFact("victoryLoyalty", () => WarLoyaltySystem.RecordVictory(
                World.world.kingdoms.get(participant.kingdomId), raw));
        KingdomLedger ledger;
        if (outcome < 0 || participant.reignId < 0 || !_kingdoms.TryGetValue(participant.kingdomId, out ledger)) return;
        ReignRecord record = ledger.records.Find(r => r != null && r.reignId == participant.reignId);
        if (record == null) return;
        if (record.warIds == null) record.warIds = new List<long>();
        record.prestigeWars = null;
        if (record.warIds.Contains(war.id)) { participant.credited = true; return; }
        record.warIds.Add(war.id);
        if (outcome == WAR_WON) record.warWon++;
        else if (outcome == WAR_LOST) record.warLost++;
        else record.warPeace++;
        participant.credited = true;
        string opponent = attacker ? war.defenderName : war.attackerName;
        ReignTitling.AddWarEvent(record, participant.endYear, outcome, opponent, 0, 0, participant.stance);
        // 原版只有阵营伤亡；不冒充本国战损，不刷新末城民及已冻结谥法。
    }

    /// <summary>
    /// 对手国名。War 只保证给出主攻与主守两方，我们可能站在任意一边（也可能是被拖进来的盟友），
    /// 所以按「不是自己那一方」取；取不到就留空，由 AddWarEvent 回退成「邻国」。
    /// </summary>
    private static string OpponentName(War pWar, Kingdom pKingdom)
    {
        try
        {
            Kingdom attacker = pWar.getMainAttacker();
            Kingdom defender = pWar.getMainDefender();
            bool self_is_attacker = attacker != null && attacker == pKingdom;
            Kingdom other = self_is_attacker ? defender : attacker;
            return other == null ? string.Empty : other.name;
        }
        catch (Exception e)
        {
            ModClass.LogWarning("读取对手国名失败：" + e.Message);
            return string.Empty;
        }
    }

    /// <summary>
    /// 正文裁剪：只丢最旧的继位记录，不重排名次（v16 / D177）。
    /// 旧实现裁完把 seq 重写成 1..N，第 801 任会显示成「第 1 任」；现在 seq 是写入即定的绝对序号，
    /// 被裁掉的名次由事实层记住，正文只负责「还能读到多细」。
    /// </summary>
    private static void Trim(KingdomLedger pLedger)
    {
        if (pLedger.records.Count <= MAX_RECORDS) return;
        int drop = pLedger.records.Count - MAX_RECORDS;
        // 编年额度表以 ReignRecord 为键：被裁掉的任期必须同时退表，否则长局进程内一直留住它们（S15）。
        for (int i = 0; i < drop; i++) ChronicleEvents.Forget(pLedger.records[i]);
        pLedger.records.RemoveRange(0, drop);
        _titleUsage = null;
    }

    /// <summary>这个人此前是否已经在位过。用于标「复辟」。</summary>
    private static bool HasReigned(KingdomLedger pLedger, long pActorId)
    {
        foreach (ReignRecord record in pLedger.records)
        {
            if (record.toId == pActorId) return true;
        }

        // 正文会裁剪，曾任事实不会。先按人排除从未即位者，再只为返回者核对同国事实。
        // 不能直接用全局任数：在别国首次即位不等于在本国复位。
        if (!_reignsByActor.ContainsKey(pActorId)) return false;
        foreach (ReignFact fact in _reignFacts)
            if (fact != null && fact.actorId == pActorId && fact.kingdomId == pLedger.kingdomId) return true;

        return false;
    }

    /// <summary>
    /// 按人取历任王号，按即位年排序并去重。谱面身份描边与悬停提示只读这里，
    /// 不把 private 的 HistoricalReign 暴露给 UI。活王还没有谥号时 Regnal 为空，
    /// 退回「国名 + 王」，至少让人认得出是哪一国的王。
    /// </summary>
    internal static void CollectReignTitles(long pActorId, List<string> pTitles, List<string> pHonorNotes = null)
    {
        if (pTitles == null) return;
        pTitles.Clear();
        pHonorNotes?.Clear();
        if (pActorId <= 0L) return;

        List<HistoricalReign> reigns;
        if (!_actorReigns.TryGetValue(pActorId, out reigns) || reigns == null) return;

        List<HistoricalReign> ordered = new List<HistoricalReign>(reigns);
        ordered.Sort(delegate(HistoricalReign pLeft, HistoricalReign pRight)
        {
            return pLeft.record.year.CompareTo(pRight.record.year);
        });

        for (int i = 0; i < ordered.Count; i++)
        {
            string title = ReignTitle(ordered[i]);
            if (pHonorNotes != null && ordered[i].record.imperialHonor != null)
                pHonorNotes.Add(ReignTitling.ImperialHonorText(ordered[i].record));
            if (string.IsNullOrEmpty(title)) continue;
            if (pTitles.Contains(title)) continue;
            pTitles.Add(title);
        }
    }

    /// <summary>
    /// 已故人物的有据享年：优先取死亡时冻结的年龄，其次按谱系出生、卒年相减。
    /// 在世、卒年失载或证据自相矛盾（卒早于生）一律返回 -1，由界面写「享年不详」；
    /// 不拿当前年减出生年冒充死者年龄，也不用别的任期的死亡记录顶替这一次死亡。
    /// </summary>
    internal static int RecordedLifespan(KinNode pNode)
    {
        if (pNode.id <= 0L || pNode.alive) return -1;

        // v8 死亡事实：死亡时从 Actor 冻结的年龄，是这一任最直接的证据。
        // 只有卒年对得上才算这一次死亡；同一个人复辟后又有任期时，旧任期的记录不能拿来充数。
        if (_actorReigns.TryGetValue(pNode.id, out List<HistoricalReign> reigns) && reigns != null)
        {
            for (int i = 0; i < reigns.Count; i++)
            {
                ReignRecord record = reigns[i] == null ? null : reigns[i].record;
                if (record == null || record.deathActorId != pNode.id || record.deathAge <= 0) continue;
                if (pNode.deathYear != KinNode.UNKNOWN_BIRTH && record.deathYear != pNode.deathYear) continue;
                return record.deathAge;
            }
        }

        if (pNode.deathYear == KinNode.UNKNOWN_BIRTH || pNode.birth == KinNode.UNKNOWN_BIRTH) return -1;
        int age = pNode.deathYear - pNode.birth;
        return age < 0 ? -1 : age;
    }

    private static string ReignTitle(HistoricalReign pReign)
    {
        if (pReign == null || pReign.record == null) return string.Empty;

        // imperial 在卸任时冻结；只有运行时确认的当前任期才读现行帝号，不能追改此人的旧任期。
        bool imperial = pReign.record.ImperialTitle;
        if (pReign.record.reignEndYear < 0 && World.world != null && World.world.kingdoms != null)
        {
            Kingdom kingdom = World.world.kingdoms.get(pReign.kingdomId);
            ReignRecord current;
            CountryRecord country;
            if (TryGetReigningRecord(kingdom, out current) && ReferenceEquals(current, pReign.record)
                && TryGetCountry(pReign.kingdomId, out country) && country != null)
                imperial = country.regime == ImperialClaimCore.RegimeEmpire;
        }

        string regnal = imperial == pReign.record.ImperialTitle ? pReign.record.Regnal
            : KingTitles.Compose(string.Empty, pReign.record.realm, pReign.record.TitledPosthumous, imperial);
        if (!string.IsNullOrEmpty(regnal)) return regnal;

        string realm = pReign.record.realm;
        if (string.IsNullOrEmpty(realm))
        {
            KingdomLedger ledger;
            if (_kingdoms.TryGetValue(pReign.kingdomId, out ledger) && ledger != null) realm = ledger.name;
        }

        if (string.IsNullOrEmpty(realm)) return string.Empty;
        return realm + (imperial ? "帝" : "王");
    }

    /// <summary>城市数。读不到时 pKnown=false、返回 0；调用方必须把 0 当「不可考」，不得当事实。</summary>
    private static int SafeCityCount(Kingdom pKingdom, out bool pKnown)
    {
        try
        {
            pKnown = true;
            return pKingdom.countCities();
        }
        catch
        {
            pKnown = false;
            return 0;
        }
    }

    /// <summary>人口。读不到时 pKnown=false、返回 0；调用方必须把 0 当「不可考」，不得当事实。</summary>
    private static int SafePopulation(Kingdom pKingdom, out bool pKnown)
    {
        try
        {
            pKnown = true;
            return pKingdom.getPopulationPeople();
        }
        catch
        {
            pKnown = false;
            return 0;
        }
    }

    /// <summary>疆域格数：辖区实地累加（按 zone 的 tiles_with_ground 计，水面不算）。
    /// 读不到时 pKnown=false、返回 0；调用方必须把 0 当「不可考」，不得当事实。</summary>
    internal static int SafeLand(Kingdom pKingdom, out bool pKnown, List<int> controlledZones = null)
    {
        try
        {
            pKnown = true;
            if (pKingdom == null || World.world == null || World.world.zone_calculator == null)
            {
                pKnown = false;
                return 0;
            }
            List<TileZone> zones = World.world.zone_calculator.zones;
            if (zones == null)
            {
                pKnown = false;
                return 0;
            }
            int total = 0;
            for (int i = 0; i < zones.Count; i++)
            {
                TileZone zone = zones[i];
                if (zone == null || zone.city == null || zone.city.kingdom != pKingdom) continue;
                total += zone.tiles_with_ground;
                if (zone.tiles_with_ground > 0) controlledZones?.Add(zone.id);
            }
            return total;
        }
        catch
        {
            pKnown = false;
            return 0;
        }
    }

    /// <summary>本国疆域格数（帝制判定用）。读不到返回 0，调用方当「不可考」。</summary>
    internal static int RealmLand(Kingdom pKingdom)
    {
        return SafeLand(pKingdom, out _);
    }

    /// <summary>全图陆地格数：所有 zone 的 tiles_with_ground 之和，水面不算（宪法 5.8.4）。
    /// 与 SafeLand 同一口径，故各国之和不会超过它。读不到返回 0。</summary>
    internal static int WorldLand()
    {
        try
        {
            if (World.world == null || World.world.zone_calculator == null) return 0;
            List<TileZone> zones = World.world.zone_calculator.zones;
            if (zones == null) return 0;
            int total = 0;
            for (int i = 0; i < zones.Count; i++)
            {
                TileZone zone = zones[i];
                if (zone == null) continue;
                total += zone.tiles_with_ground;
            }
            return total;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>全图智慧人口：活人里 isSapient 且不是船（宪法 5.8.4）。
    /// 不用 MapBox.getCivWorldPopulation——那个把船也算进分母。读不到返回 0。</summary>
    internal static int WorldSapientPopulation()
    {
        try
        {
            if (World.world == null || World.world.units == null) return 0;
            List<Actor> units = World.world.units.units_only_alive;
            if (units == null) return 0;
            int total = 0;
            for (int i = 0; i < units.Count; i++)
            {
                Actor actor = units[i];
                if (actor == null || actor.data == null) continue;
                if (actor.asset != null && actor.asset.is_boat) continue;
                if (!actor.isSapient()) continue;
                total++;
            }
            return total;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>本国人口（帝制判定用）。读不到返回 0，调用方当「不可考」。</summary>
    internal static int RealmPopulation(Kingdom pKingdom)
    {
        return SafePopulation(pKingdom, out _);
    }

    /// <summary>在编兵力：本国单位里已入编（actor.army != null）的人数，不折算成年男丁（宪法 10.8.18）。
    /// 读不到时 pKnown=false、返回 0。</summary>
    private static int SafeTroops(Kingdom pKingdom, out bool pKnown)
    {
        try
        {
            pKnown = true;
            if (pKingdom == null) return 0;
            int total = 0;
            foreach (Actor actor in pKingdom.getUnits())
            {
                if (actor == null || actor.army == null) continue;
                total++;
            }
            return total;
        }
        catch
        {
            pKnown = false;
            return 0;
        }
    }

    /// <summary>都城名。没有都城（或刚被攻破）时返回空串，不猜。</summary>
    private static string SafeCapital(Kingdom pKingdom)
    {
        try
        {
            City capital = pKingdom == null ? null : pKingdom.capital;
            if (capital == null) return string.Empty;
            return capital.name ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// 国势五项一次读齐（宪法 10.8.18：城、疆、民、兵、都）；读不到置 -1、首都置空串。
    /// 即位与卸任采样、本纪窗口刷新「现任末值」都走这一处，口径不许分叉。
    /// </summary>
    internal static void ReadRealmStats(Kingdom pKingdom, out int pCities, out int pLand,
        out int pPopulation, out int pTroops, out string pCapital, List<int> controlledZones = null)
    {
        pCities = -1;
        pLand = -1;
        pPopulation = -1;
        pTroops = -1;
        pCapital = string.Empty;
        if (pKingdom == null) return;

        bool known;
        int cities = SafeCityCount(pKingdom, out known);
        if (known) pCities = cities;
        int population = SafePopulation(pKingdom, out known);
        if (known) pPopulation = population;
        int land = SafeLand(pKingdom, out known, controlledZones);
        if (known) pLand = land;
        int troops = SafeTroops(pKingdom, out known);
        if (known) pTroops = troops;
        pCapital = SafeCapital(pKingdom);
    }

    /// <summary>一方合计（攻/守）：该阵营参与国的城、疆、兵相加。任一读不到就整项失载，
    /// 不拿部分和当全数（宪法 10.8.17）。</summary>
    private static void CaptureWarSideStats(WarRecord pWar, bool pAttacker, bool pAtEnd)
    {
        if (pWar == null) return;
        List<long> ids = pAttacker ? pWar.attackerIds : pWar.defenderIds;
        bool known = ids != null && ids.Count > 0;
        int cities = 0, land = 0, troops = 0;
        if (ids != null)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                Kingdom kingdom = World.world == null || World.world.kingdoms == null
                    ? null : World.world.kingdoms.get(ids[i]);
                if (kingdom == null)
                {
                    known = false;
                    continue;
                }
                bool itemKnown;
                cities += SafeCityCount(kingdom, out itemKnown); known &= itemKnown;
                land += SafeLand(kingdom, out itemKnown); known &= itemKnown;
                troops += SafeTroops(kingdom, out itemKnown); known &= itemKnown;
            }
        }
        if (!known) { cities = -1; land = -1; troops = -1; }
        if (pAttacker)
        {
            if (pAtEnd) { pWar.attackerEndCities = cities; pWar.attackerEndLand = land; pWar.attackerEndTroops = troops; }
            else { pWar.attackerStartCities = cities; pWar.attackerStartLand = land; pWar.attackerStartTroops = troops; }
        }
        else
        {
            if (pAtEnd) { pWar.defenderEndCities = cities; pWar.defenderEndLand = land; pWar.defenderEndTroops = troops; }
            else { pWar.defenderStartCities = cities; pWar.defenderStartLand = land; pWar.defenderStartTroops = troops; }
        }
    }
}
