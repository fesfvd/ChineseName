using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using Newtonsoft.Json;
using UnityEngine;

namespace Chinese_Name.debug;

/// <summary>
/// 一次王位交接。记的是「已经发生的事」，不参与继承决策。
/// 关系（relation）在交接那一刻算好并保存，因为前任的 Actor 之后会被销毁，
/// 事后补算不出来。
/// </summary>
internal sealed class ReignRecord
{
    public int seq;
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

    // ── 国号：一朝一号，改朝换号（见 RealmName）。同朝继位沿用，不随人换
    public string realm = string.Empty;

    // ── 名号三件套：即位定年号与庙号，卸任定谥号（见 ReignTitling）
    public string era = string.Empty;
    public string temple = string.Empty;
    public string posthumous = string.Empty;
    public string posthumousReason = string.Empty;

    // ── 编年：哪一年发生了什么。文本在发生当时拼好，事后不再重算
    public List<ReignEvent> events = new List<ReignEvent>();

    // 即位时的国力快照，供日后定谥时算得失
    public int reignCities;
    public int reignPopulation;

    // ── 死亡事实（v8）：在 Actor 销毁前冻结。只记「确有其据」的字段，
    // 缺失一律给哨兵（-1 / 空串），绝不用首都当死亡城、不用当年减即位年当享年。
    public long deathActorId = -1L;
    public int deathYear = -1;
    public int deathAge = -1;
    public string deathCity = string.Empty;
    public string deathCause = string.Empty;          // 自然死亡 / 被弑 / 未知
    public string deathNarrative = string.Empty;      // 冻结时写定的最终句，此后不再改写
    // 死亡时已经定谥并冻结：下一任 Grant 不得覆盖（死亡与交接先后任意，只出一个结果）
    public bool posthumousFinalized;

    // ── 在位纪略：卸任时的国力快照 + 在位期间战事与战损
    // 旧档没有这些字段，statsKnown = false：界面写「无可考」，不要显示成一排 0
    public bool statsKnown;
    public int endCities;
    public int endPopulation;
    public int warWon;
    public int warLost;
    public int warPeace;
    public int deadOurs;
    public int deadTheirs;

    /// <summary>名号：年号 · 国号+谥号+王。拼法见 KingTitles；年号与王号都空时返回空串。</summary>
    public string Title
    {
        get { return KingTitles.Compose(era, realm, posthumous); }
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
    public int year;
    public string kind = string.Empty;
    public long kingdomId = -1L;
    public long clanId = -1L;
    public long fromId = -1L;
    public long toId = -1L;
    public string note = string.Empty;
    public long transactionId = -1L;
    public float roll = -1f;
    public string cities = string.Empty;
    public string newKingdoms = string.Empty;
}

/// <summary>谱系节点的落盘格式。刻意不和 KinNode 共用，避免 Newtonsoft 渗进纯逻辑层。</summary>
internal sealed class KinNodeDto
{
    public long id;
    public long father = -1L;
    public long mother = -1L;
    public long parent1 = -1L;
    public long parent2 = -1L;
    // v7 起补记发妻/发夫与最后一任伴侣；旧档缺字段时保持 -1，不猜。
    public long partner = -1L;
    public long lastPartner = -1L;
    public bool female;
    public int birth;
    public int generation;
    public string name;
    public bool alive = true;
    public int deathYear = KinNode.UNKNOWN_BIRTH;
}

/// <summary>出生时固化的法理上下文。死者也要保留，否则继承时无法证明其属于哪条合法线。</summary>
internal sealed class LineageContextDto
{
    public long actorId;
    public int gender;
    public int descent;
    public int clanLine;
    public long lineParentId = -1L;
    public int evidenceVersion;
}

internal sealed class LedgerFileDto
{
    // v8：ReignRecord 增加死亡事实与定谥冻结（deathActorId/deathYear/deathAge/deathCity/
    // deathCause/deathNarrative/posthumousFinalized）。v7 旧档缺这些字段时按字段初始化值读入，
    // 也就是「没有死亡记录、没冻结过谥号」，不会把旧档误判成「已定谥」。
    public int version = 8;
    public Dictionary<long, KinNodeDto> nodes = new Dictionary<long, KinNodeDto>();
    public Dictionary<long, LineageContextDto> contexts = new Dictionary<long, LineageContextDto>();
    public List<KingdomLedger> kingdoms = new List<KingdomLedger>();
    public List<LedgerEvent> clanEvents = new List<LedgerEvent>();
}

/// <summary>
/// 世界共用的人员谱系档案与王朝传承账本。
///
/// 两个东西：
///   1. 谱系节点表（按 actor id 去重）—— 出生、建族、世界就绪及销毁前采集，
///      保存真实父母槽与生命状态；氏族图按始祖后代闭包读取，亲等判定仍限制追溯深度。
///   2. 每个王国的继位流水 —— 年份、前任、继任、关系、判定依据。
///
/// 落盘：跟存档同目录的 cn_lineage_ledger.json，随 loadWorld / saveWorldToDirectory 走。
/// 不写进王国 data，是因为谱系表是跨王国共用的，塞进某一个王国会重复几百份。
/// </summary>
internal static class LineageLedger
{
    public const string FILE_NAME = "cn_lineage_ledger.json";

    /// <summary>每个王国最多保留多少条继位记录，防止长局把存档目录撑爆。</summary>
    private const int MAX_RECORDS = 400;

    /// <summary>法统事件与宗族事件的保留上限。</summary>
    private const int MAX_LEDGER_EVENTS = 400;
    private const int MAX_CLAN_EVENTS = 800;

    /// <summary>加冕时向上拍几代祖先。5 代够判到「五服」（同高祖的族兄弟）。</summary>
    public const int CAPTURE_DEPTH = KinshipRules.DEFAULT_DEPTH;

    private static KinGraph _graph = new KinGraph();
    private static Dictionary<long, LineageContext> _contexts = new Dictionary<long, LineageContext>();
    private static Dictionary<long, KingdomLedger> _kingdoms = new Dictionary<long, KingdomLedger>();
    private static List<LedgerEvent> _clanEvents = new List<LedgerEvent>();
    private static string _folder;
    private static bool _world_ready = true;

    /// <summary>
    /// 本 tick 正在提交的继承事务 id（P5）。SuccessionEffects 在 Commit 前后写入/清空；
    /// 其它路径（原版直接 setKing）保持 -1，表示没有事务来源。
    /// </summary>
    public static long CurrentTransactionId = -1L;

    /// <summary>
    /// 本 tick 的即位性质（P5）：内核事务写 LawfulAccession / DynastyFounded，
    /// 账本据此记账。为空时（原版直接 setKing）回退到亲等判定。
    /// </summary>
    public static string CurrentAccessionKind = string.Empty;

    /// <summary>
    /// 编年落盘的最小间隔。WorldLog 的 city_new 一类播报几秒就有一条，而账本长局能到 7MB，
    /// 每条都整本重写会卡帧；这里合并成「最多每 1.5 秒写一次」。窗口内的事件不会丢——
    /// 仍在内存里，等到下一次 Flush/Save（交接、存档、世界保存）一并落盘。
    /// </summary>
    private const int CHRONICLE_FLUSH_INTERVAL_MS = 1500;
    private static int _lastChronicleFlush;
    private static bool _chroniclePending;

    public static KinGraph Graph { get { return _graph; } }

    public static IReadOnlyDictionary<long, LineageContext> Contexts { get { return _contexts; } }

    public static string Folder { get { return _folder; } }

    // ------------------------------------------------------------ 生命周期

    public static void Reset()
    {
        _graph = new KinGraph();
        _contexts = new Dictionary<long, LineageContext>();
        _kingdoms = new Dictionary<long, KingdomLedger>();
        _clanEvents = new List<LedgerEvent>();
        CurrentTransactionId = -1L;
        CurrentAccessionKind = string.Empty;
        _folder = null;
        _world_ready = true;
        _lastChronicleFlush = 0;
        _chroniclePending = false;
    }

    public static void BeginWorldChange()
    {
        _world_ready = false;
    }

    public static void FinishWorldChange()
    {
        _world_ready = true;
        CaptureLivingActors();
    }

    public static void Load(string pFolder)
    {
        Reset();

        string folder = NormalizeFolder(pFolder);
        if (string.IsNullOrEmpty(folder)) return;

        _folder = folder;
        string path = Path.Combine(folder, FILE_NAME);
        if (!File.Exists(path)) return;

        try
        {
            LedgerFileDto data = JsonConvert.DeserializeObject<LedgerFileDto>(File.ReadAllText(path));
            if (data == null) return;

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
        }
        catch (Exception e)
        {
            ModClass.LogWarning("传承账本读取失败：" + e.Message);
        }
    }

    public static void Save(string pFolder)
    {
        string folder = NormalizeFolder(pFolder);
        if (string.IsNullOrEmpty(folder)) folder = _folder;
        if (string.IsNullOrEmpty(folder)) return;

        WriteTo(folder);
    }

    /// <summary>每次交接后立刻落盘，避免崩档丢掉这一局的调试数据。被压住的编年也在这里写出。</summary>
    public static void Flush()
    {
        _chroniclePending = false;
        _lastChronicleFlush = Environment.TickCount;
        if (string.IsNullOrEmpty(_folder)) return;
        WriteTo(_folder);
    }

    /// <summary>
    /// 编年层挂上事件后请求立即落盘。账本生命周期由本文件独占（守门脚本只放行本文件与
    /// GenealogyArchive 调 Reset/Load/Save/Flush），所以外部一律走这个入口，不直接调 Flush。
    /// </summary>
    internal static void FlushChronicle()
    {
        int now = Environment.TickCount;
        if (unchecked(now - _lastChronicleFlush) >= CHRONICLE_FLUSH_INTERVAL_MS)
        {
            Flush();
            return;
        }
        // 窗口内：只标脏。等到下一次 Flush/Save 或窗口过期后的下一条事件再写。
        _chroniclePending = true;
    }

    /// <summary>是否还有被合并、尚未落盘的编年（测试与诊断用）。</summary>
    internal static bool ChronicleFlushPending { get { return _chroniclePending; } }

    /// <summary>把落盘时钟归零，让下一次 FlushChronicle 必定写盘（用例用）。</summary>
    internal static void ResetChronicleFlushClock()
    {
        _lastChronicleFlush = 0;
        _chroniclePending = false;
    }

    private static void WriteTo(string pFolder)
    {
        try
        {
            if (!Directory.Exists(pFolder)) Directory.CreateDirectory(pFolder);

            LedgerFileDto data = new LedgerFileDto();

            foreach (KinNode node in _graph.All())
            {
                data.nodes[node.id] = new KinNodeDto
                {
                    id = node.id,
                    father = node.father,
                    mother = node.mother,
                    parent1 = node.parent1,
                    parent2 = node.parent2,
                    partner = node.partner,
                    lastPartner = node.lastPartner,
                    female = node.female,
                    birth = node.birth,
                    generation = node.generation,
                    name = node.name,
                    alive = node.alive,
                    deathYear = node.deathYear
                };
            }

            foreach (KeyValuePair<long, LineageContext> pair in _contexts)
            {
                LineageContext context = pair.Value;
                data.contexts[context.ActorId] = new LineageContextDto
                {
                    actorId = context.ActorId,
                    gender = (int)context.Gender,
                    descent = (int)context.Descent,
                    clanLine = (int)context.ClanLine,
                    lineParentId = context.LineParentId,
                    evidenceVersion = context.EvidenceVersion
                };
            }

            data.kingdoms.AddRange(_kingdoms.Values);
            data.clanEvents.AddRange(_clanEvents);

            string path = Path.Combine(pFolder, FILE_NAME);
            string temp = path + ".tmp";
            // 账本长局可到数 MB，缩进只是给人看的；机器读档不需要，改成紧凑格式能省一大截。
            File.WriteAllText(temp, JsonConvert.SerializeObject(data, Formatting.None));

            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);

            _folder = pFolder;
        }
        catch (Exception e)
        {
            ModClass.LogWarning("传承账本写入失败：" + e.Message);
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
        if (!_world_ready || !KinUtils.IsAvailable(pActor)) return;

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
        if (!_world_ready || !KinUtils.IsAvailable(pActor)) return;
        StoreSnapshot(ToNode(pActor));
    }

    private static void StoreSnapshot(KinNode pNode)
    {
        KinNode previous;
        if (_graph.TryGet(pNode.id, out previous))
        {
            // 销毁期间原生引用可能已经清空，不能拿缺值覆盖生前可确认的关系。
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

    public static void CaptureLivingActors()
    {
        if (!_world_ready || World.world == null || World.world.units == null) return;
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
        if (!_world_ready || World.world == null || World.world.units == null) return;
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
        if (!_world_ready || World.world == null || World.world.units == null) return;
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

    /// <summary>在移除 Actor 前保留最终快照；切换世界的清理阶段不写入新账本。</summary>
    public static void CaptureBeforeDestroy(Actor pActor)
    {
        if (!_world_ready || pActor == null || pActor.data == null || pActor.data.id < 0L) return;
        if (!pActor.isSapient() && !_graph.Contains(pActor.data.id)) return;
        KinNode node = ToNode(pActor);
        node.alive = false;
        node.deathYear = pActor.data.died_time > 0.0
            ? Date.getYear(pActor.data.died_time)
            : Date.getCurrentYear();
        StoreSnapshot(node);
    }

    public static void CaptureFounderLine(Actor pFounder)
    {
        if (!_world_ready || !KinUtils.IsAvailable(pFounder)) return;
        // 原版 getChildren(false) 受当前亚种与存活子女计数限制，统一扫描后按父母 ID 构图。
        CaptureLivingActors();
        Touch(pFounder);
    }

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
            birth = Date.getCurrentYear() - pActor.getAge(),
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
        if (!pContext.Valid) return;
        _contexts[pContext.ActorId] = pContext;
    }

    public static KingdomLedger Get(long pKingdomId, string pName)
    {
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
        if (record == null || record.toId != king.data.id) return false;
        pRecord = record;
        return true;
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
    /// 死亡源头冻结（Q47）：Actor 还活着、城市还没被清掉时把事实拍下来，顺手定谥。
    ///
    /// 只做三件事，全部按证据来：
    ///   1. 记 actor id、死亡年、享年、死亡城、死因；
    ///   2. 把「死亡即任期结束」的国力快照拍在任期上（此后不再被后来的战事改写）；
    ///   3. 若还没定谥，就用冻结下来的统计定谥并标记 posthumousFinalized。
    /// 幂等：同一任已经冻结过就直接返回，不重复定谥、不改写死亡年。
    /// </summary>
    public static ReignRecord FreezeDeath(Kingdom pKingdom, Actor pActor, string pCause)
    {
        // 不能要求 isAlive：logKingDead 被调用时 Actor 已经 setAlive(false)，
        // IsAvailable 走 isRekt() 会直接判死，死亡事实永远冻不下来。
        if (pActor == null || pActor.data == null) return null;

        ReignRecord record;
        if (!TryGetRecordForActor(pKingdom, pActor.data.id, out record)) return null;
        if (record.deathActorId >= 0L) return record;

        // 谱系节点顺手补一拍：原版稍后才销毁 Actor，这里先留下死亡年与父母。
        CaptureBeforeDestroy(pActor);

        int year = pActor.data.died_time > 0.0 ? Date.getYear(pActor.data.died_time) : Date.getCurrentYear();
        int age = pActor.getAge();
        // 死亡城只认当时的实际所在城；没有城就留空，绝不拿首都顶替。
        string city = pActor.city != null ? (pActor.city.name ?? string.Empty) : string.Empty;

        record.deathActorId = pActor.data.id;
        record.deathYear = year;
        record.deathAge = age >= 0 ? age : -1;
        record.deathCity = city;
        record.deathCause = pCause ?? string.Empty;

        if (record.statsKnown)
        {
            record.endCities = SafeCityCount(pKingdom);
            record.endPopulation = SafePopulation(pKingdom);
        }

        if (!record.posthumousFinalized)
        {
            KingdomLedger ledger = Get(pKingdom.getID(), pKingdom.name);
            if (string.IsNullOrEmpty(record.posthumous))
            {
                string reason;
                record.posthumous = ReignTitling.Posthumous(record, year,
                    ReignTitling.UsedPosthumous(ledger), out reason);
                record.posthumousReason = reason;
            }
            if (string.IsNullOrEmpty(record.temple))
            {
                record.temple = ReignTitling.Temple(record, ReignTitling.UsedTemples(ledger));
            }
            record.posthumousFinalized = true;
        }

        // 正式称谓：庙号 + 王号（国号+谥号+王）+ 姓名；缺谥号时 Regnal 为空，回落到已存姓名。
        string formal = string.IsNullOrEmpty(record.Regnal)
            ? string.Empty
            : (string.IsNullOrEmpty(record.temple) ? record.Regnal : record.temple + record.Regnal);

        record.deathNarrative = ChronicleText.DeathSentence(formal, record.toName,
            record.deathCause, record.deathCity, record.deathAge,
            ChronicleText.StableSeed(pKingdom.getID(), record.deathActorId, year, record.deathCause));
        return record;
    }

    // ------------------------------------------------------------ P5 事件流水

    /// <summary>
    /// 记一条法统事件。返回写入的事件（便于调用方补充字段）；世界未就绪时返回 null。
    /// </summary>
    public static LedgerEvent RecordLedgerEvent(Kingdom pKingdom, string pKind, long pFromId,
        long pToId, string pNote)
    {
        if (!_world_ready || pKingdom == null || pKingdom.data == null) return null;

        KingdomLedger ledger = Get(pKingdom.getID(), pKingdom.name);
        LedgerEvent item = new LedgerEvent();
        item.seq = ledger.ledgerEvents.Count + 1;
        item.year = Date.getCurrentYear();
        item.kind = pKind ?? string.Empty;
        item.kingdomId = pKingdom.getID();
        item.fromId = pFromId;
        item.toId = pToId;
        item.note = pNote ?? string.Empty;
        item.transactionId = CurrentTransactionId;

        ledger.ledgerEvents.Add(item);
        if (ledger.ledgerEvents.Count > MAX_LEDGER_EVENTS)
        {
            ledger.ledgerEvents.RemoveRange(0, ledger.ledgerEvents.Count - MAX_LEDGER_EVENTS);
        }

        return item;
    }

    /// <summary>群雄逐鹿：记 roll、自立城清单与新国 id 清单（宪法 11.11.6）。</summary>
    public static LedgerEvent RecordSchism(Kingdom pKingdom, long pPreviousId, float pRoll,
        IList<long> pCityIds, IList<long> pNewKingdomIds)
    {
        LedgerEvent item = RecordLedgerEvent(pKingdom, "DynasticSchism", pPreviousId, -1L,
            "群雄逐鹿：非首都诸城自立，旧国保留首都");
        if (item == null) return null;

        item.roll = pRoll;
        item.cities = JoinIds(pCityIds);
        item.newKingdoms = JoinIds(pNewKingdomIds);
        return item;
    }

    public static LedgerEvent RecordPending(Kingdom pKingdom, long pPreviousId, string pReason)
    {
        return RecordLedgerEvent(pKingdom, "SuccessionPending", pPreviousId, -1L, pReason);
    }

    /// <summary>宗族事件（继承、无宗子、分宗）。不挂某个王国，存顶层 clanEvents。</summary>
    public static LedgerEvent RecordClanEvent(Clan pClan, string pKind, long pFromId, long pToId,
        string pNote)
    {
        if (!_world_ready || pClan == null || pClan.data == null) return null;

        LedgerEvent item = new LedgerEvent();
        item.seq = _clanEvents.Count + 1;
        item.year = Date.getCurrentYear();
        item.kind = pKind ?? string.Empty;
        item.clanId = pClan.getID();
        item.fromId = pFromId;
        item.toId = pToId;
        item.note = pNote ?? string.Empty;
        item.transactionId = CurrentTransactionId;

        _clanEvents.Add(item);
        if (_clanEvents.Count > MAX_CLAN_EVENTS)
        {
            _clanEvents.RemoveRange(0, _clanEvents.Count - MAX_CLAN_EVENTS);
        }

        return item;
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

    /// <summary>
    /// 记一次王位交接。pPrevId 为 -1 表示这是本账本看到的第一次加冕（首任或旧档首个王）。
    /// </summary>
    public static void RecordAccession(Kingdom pKingdom, long pPrevId, string pPrevName,
                                       Actor pNewKing, bool pFromLoad)
    {
        if (!_world_ready || pKingdom == null || pKingdom.data == null) return;
        if (!KinUtils.IsAvailable(pNewKing)) return;

        CaptureAncestry(pNewKing);

        // 读档时只补谱系快照，不记流水：这个人是上一次存档时就位的，不是这次交接
        if (pFromLoad) return;

        long new_id = pNewKing.data.id;
        if (pPrevId == new_id) return;

        KingdomLedger ledger = Get(pKingdom.getID(), pKingdom.name);
        ReignRecord previous = ledger.records.Count > 0 ? ledger.records[ledger.records.Count - 1] : null;

        // 卸任快照只能在交接这一刻拍：前一任的 Actor 马上会被销毁，
        // 事后既拿不到他的王国数据，也补不回他在位末年的城池与人口。
        if (previous != null)
        {
            previous.endCities = SafeCityCount(pKingdom);
            previous.endPopulation = SafePopulation(pKingdom);
        }

        KinshipResult kinship = KinshipRules.Describe(_graph, pPrevId, new_id);

        // 改朝：有前任、谱系可证、且与前任没有共同祖先。兄终弟及与旁支入继都还在宗法之内，不算改朝
        bool usurped = previous != null && pPrevId >= 0L && kinship.known && !kinship.related;

        // 内核已经判定为改朝（领主/择贤）时，以内核为准：即便旧档谱系里恰好能
        // 追出一点远亲关系，法统也已经换朝，世代与国号必须从新朝重算。
        if (CurrentAccessionKind == "DynastyFounded") usurped = true;

        int generation = 1;
        bool generation_known = true;

        if (previous != null && pPrevId >= 0L)
        {
            int previous_generation = previous.dynastyGeneration < 1 ? 1 : previous.dynastyGeneration;

            if (!kinship.known)
            {
                // 谱系快照缺失：沿用前任的世代，不假装知道，也不当成改朝
                generation = previous_generation;
                generation_known = false;
            }
            else if (usurped)
            {
                // 真·无共同祖先：改朝换代，重新从一世算
                generation = 1;
            }
            else
            {
                // 继任者比前任高 (from-to) 世；父传子为 +1，兄终弟及为 0
                generation = previous_generation - (kinship.fromDistance - kinship.toDistance);
                if (generation < 1) generation = 1;
            }
        }

        // 国号：改朝取新君族姓（陈、齐之例），同朝继位沿用前任的国号——国号是朝代的名，不是国王的名。
        // 首任没有前任，按开国处理：取都城名。都城也没名字时 RealmName 会一路退到国名、族姓、「新」
        string realm = previous != null && !usurped && !string.IsNullOrEmpty(previous.realm)
            ? previous.realm
            : RealmName.Derive(usurped, CapitalName(pKingdom), pKingdom.name, ClanSurname(pNewKing));

        ReignRecord record = new ReignRecord
        {
            seq = ledger.records.Count + 1,
            year = Date.getCurrentYear(),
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
            reignCities = SafeCityCount(pKingdom),
            reignPopulation = SafePopulation(pKingdom),
            statsKnown = true
        };

        if (previous != null)
        {
            record.sameClan = !string.IsNullOrEmpty(record.clanName)
                              && record.clanName == previous.clanName;
        }

        // P5：幼主辅政只是记录，不改变法统（宪法 11.9.1(3)）。
        pKingdom.data.get(DataS.regent_id, out long regent_id, -1L);
        pKingdom.data.get(DataS.regent_kind, out string regent_kind, string.Empty);
        record.regentId = regent_id;
        record.regentKind = regent_kind ?? string.Empty;
        record.accessionKind = !string.IsNullOrEmpty(CurrentAccessionKind)
            ? CurrentAccessionKind
            : (usurped ? "DynastyFounded" : "LawfulAccession");
        bool is_reform = record.accessionKind == "DynastyFounded";

        ledger.records.Add(record);

        // 名号在交接这一刻补齐：年号与庙号给新君，谥号给上一任（此时它的卸任快照刚拍完）
        ReignTitling.Grant(ledger, record, previous, record.year);

        // P5：法统事件流。改朝记「旧朝结束 + 新朝建立」两条；正常继承只记一条。
        if (is_reform)
        {
            RecordLedgerEvent(pKingdom, "DynastyEnded", pPrevId, new_id,
                "旧朝结束：" + (string.IsNullOrEmpty(pPrevName) ? "（无记录）" : pPrevName));
            RecordLedgerEvent(pKingdom, "DynastyFounded", pPrevId, new_id,
                "新朝太祖：" + record.toName + "，国号 " + realm);
        }
        else
        {
            RecordLedgerEvent(pKingdom, "LawfulAccession", pPrevId, new_id,
                record.relation + "（" + record.tier + "）");
        }

        if (regent_id > 0L)
        {
            RecordLedgerEvent(pKingdom, "RegencyRecorded", new_id, regent_id,
                "幼主在位，辅政记录：" + (regent_kind ?? string.Empty));
        }

        Trim(ledger);
        Flush();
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

    /// <summary>
    /// 记一次战事收场（胜 / 败 / 和）。调用点是 Kingdom.wonWar / lostWar / madePeace 的 postfix：
    /// War.endForSides 先 checkEndWar() 再逐国调这三个函数，此刻 war.data 里的双方阵亡数仍然有效。
    ///
    /// 口径：整场战事记在「战事结束时在位的君主」名下。WarData 只累计双方总阵亡，
    /// 没有逐任、逐日的账；跨任的战争分不出哪位王死了多少人，与其编一个分配比例，不如把话说清楚。
    /// </summary>
    public static void RecordWarOutcome(Kingdom pKingdom, War pWar, int pOutcome)
    {
        if (pKingdom == null || pKingdom.data == null || pWar == null || pWar.data == null) return;

        // 只认运行时在位的王：data.kingID 只在存档时同步，用它会把新王即位后的战果丢掉（D94）。
        ReignRecord record;
        if (!TryGetReigningRecord(pKingdom, out record)) return;

        switch (pOutcome)
        {
            case WAR_WON: record.warWon++; break;
            case WAR_LOST: record.warLost++; break;
            default: record.warPeace++; break;
        }

        // 己方阵亡看我们站在哪一边：攻方读 dead_attackers，守方读 dead_defenders。
        // 既非攻方也非守方（作为盟友被拖进来）时两组数字都不属于我们，只记胜负、不记伤亡。
        bool attacker = false;
        bool defender = false;
        try
        {
            attacker = pWar.isAttacker(pKingdom);
            defender = pWar.isDefender(pKingdom);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("判定战事立场失败：" + e.Message);
        }

        int ours = 0;
        int theirs = 0;

        if (attacker || defender)
        {
            try
            {
                ours = attacker ? pWar.getDeadAttackers() : pWar.getDeadDefenders();
                theirs = attacker ? pWar.getDeadDefenders() : pWar.getDeadAttackers();
                if (ours > 0) record.deadOurs += ours;
                if (theirs > 0) record.deadTheirs += theirs;
            }
            catch (Exception e)
            {
                ModClass.LogWarning("读取战损失败：" + e.Message);
            }
        }

        // 顺手刷新在位末快照：不等交接，玩家现在打开面板就能看到当下的城池与人口
        record.statsKnown = true;
        record.endCities = SafeCityCount(pKingdom);
        record.endPopulation = SafePopulation(pKingdom);

        ReignTitling.AddWarEvent(record, Date.getCurrentYear(), pOutcome, OpponentName(pWar, pKingdom), ours, theirs);

        Flush();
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

    private static void Trim(KingdomLedger pLedger)
    {
        if (pLedger.records.Count <= MAX_RECORDS) return;

        int drop = pLedger.records.Count - MAX_RECORDS;
        pLedger.records.RemoveRange(0, drop);

        for (int i = 0; i < pLedger.records.Count; i++)
        {
            pLedger.records[i].seq = i + 1;
        }
    }

    /// <summary>这个人此前是否已经在位过。用于标「复辟」。</summary>
    private static bool HasReigned(KingdomLedger pLedger, long pActorId)
    {
        foreach (ReignRecord record in pLedger.records)
        {
            if (record.toId == pActorId) return true;
        }

        return false;
    }

    /// <summary>都城名，开场定国号用。都城可能还没立（或刚被攻破），一律当没有，不抛异常。</summary>
    private static string CapitalName(Kingdom pKingdom)
    {
        try
        {
            if (pKingdom == null || pKingdom.capital == null) return null;

            return pKingdom.capital.name;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>族姓，改朝定国号用。没有氏族的人返回 null。</summary>
    private static string ClanSurname(Actor pActor)
    {
        try
        {
            if (pActor == null || !pActor.hasClan() || pActor.clan == null) return null;

            return KinUtils.GetClanSurname(pActor.clan);
        }
        catch
        {
            return null;
        }
    }

    private static int SafeCityCount(Kingdom pKingdom)
    {
        try
        {
            return pKingdom.countCities();
        }
        catch
        {
            return 0;
        }
    }

    private static int SafePopulation(Kingdom pKingdom)
    {
        try
        {
            return pKingdom.getPopulationPeople();
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>当前存档目录；没存过档时退到游戏根目录，至少玩家能找到。</summary>
    public static string ExportFolder()
    {
        if (!string.IsNullOrEmpty(_folder) && Directory.Exists(_folder)) return _folder;

        try
        {
            DirectoryInfo parent = Directory.GetParent(Application.dataPath);
            if (parent != null) return parent.FullName;
        }
        catch
        {
            // 忽略，走下面的兜底
        }

        return Application.persistentDataPath;
    }
}
