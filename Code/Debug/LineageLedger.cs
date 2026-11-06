using System;
using System.Collections.Generic;
using System.IO;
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
}

/// <summary>谱系节点的落盘格式。刻意不和 KinNode 共用，避免 Newtonsoft 渗进纯逻辑层。</summary>
internal sealed class KinNodeDto
{
    public long id;
    public long father = -1L;
    public long mother = -1L;
    public long parent1 = -1L;
    public long parent2 = -1L;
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
    public int version = 6;
    public Dictionary<long, KinNodeDto> nodes = new Dictionary<long, KinNodeDto>();
    public Dictionary<long, LineageContextDto> contexts = new Dictionary<long, LineageContextDto>();
    public List<KingdomLedger> kingdoms = new List<KingdomLedger>();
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

    /// <summary>加冕时向上拍几代祖先。5 代够判到「五服」（同高祖的族兄弟）。</summary>
    public const int CAPTURE_DEPTH = KinshipRules.DEFAULT_DEPTH;

    private static KinGraph _graph = new KinGraph();
    private static Dictionary<long, LineageContext> _contexts = new Dictionary<long, LineageContext>();
    private static Dictionary<long, KingdomLedger> _kingdoms = new Dictionary<long, KingdomLedger>();
    private static string _folder;
    private static bool _world_ready = true;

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
                    _kingdoms[ledger.kingdomId] = ledger;
                }
            }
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

            string path = Path.Combine(pFolder, FILE_NAME);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(data, Formatting.Indented));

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

        ledger.records.Add(record);

        // 名号在交接这一刻补齐：年号与庙号给新君，谥号给上一任（此时它的卸任快照刚拍完）
        ReignTitling.Grant(ledger, record, previous, record.year);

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

        long king_id = pKingdom.data.kingID;
        if (king_id < 0L) return;

        KingdomLedger ledger;
        if (!TryGet(pKingdom.getID(), out ledger) || ledger.records == null || ledger.records.Count == 0) return;

        ReignRecord record = ledger.records[ledger.records.Count - 1];
        if (record == null || record.toId != king_id) return;   // 账本还没记到这位王，不硬塞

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
