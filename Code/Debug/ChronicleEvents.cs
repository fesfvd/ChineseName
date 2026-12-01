using System;
using System.Collections.Generic;
using System.Text;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>
/// 编年事件的数据层（宗正史局）。分工：
///   本类管「一条编年怎么写成文言、挂给谁、怎么去重」——纯数据与文本，不碰 UI、不碰 Harmony；
///   ChronicleFeed 管「把原版播报 WorldLogMessage 翻译成本类的调用」；
///   本纪页只排版，不再参与任何判定。
///
/// 文本在事件发生的那一刻按当时的名字与数字拼好存下（见 ReignEvent.cs 的说明），
/// 所以这里的每个 Text 方法只接收已经解析好的字符串与数字，不回查世界。
/// </summary>
internal static class ChronicleEvents
{
    internal const string RestorationPeaceText = "和议结案，故统未续";
    /// <summary>去重只看文本前几个字：同一年同一类、开头一样，就当作同一条。</summary>
    private const int DEDUPE_HEAD = 8;


    // ── 挂载与去重 ────────────────────────────────────────────────

    private sealed class PendingEvent
    {
        public int year;
        public string kind;
        public string text;
        public int tag;
    }

    /// <summary>即位瞬间最多挂起多少条公族播报；防异常循环，不是业务上限。</summary>
    private const int MAX_PENDING = 16;

    private static readonly Dictionary<long, List<PendingEvent>> _pending =
        new Dictionary<long, List<PendingEvent>>();

    /// <summary>每任每年每 kind 的准入计数；内存数据，不落盘，换世界清空。</summary>
    private static readonly Dictionary<ReignRecord, Dictionary<string, int>> _yearCounts =
        new Dictionary<ReignRecord, Dictionary<string, int>>();

    /// <summary>正文裁剪丢掉一条任期时同步退表（S15）：额度表以记录为键，不退就会一直留住被裁对象。</summary>
    internal static void Forget(ReignRecord pRecord)
    {
        if (pRecord != null) _yearCounts.Remove(pRecord);
    }

    private static int CapFor(string pKind)
    {
        switch (pKind)
        {
            case ReignEvent.DISASTER: return 4;
            case ReignEvent.BUILD: return 3;
            case ReignEvent.DIPLOMACY: return 4;
            case ReignEvent.REVOLT: return 4;
            case ReignEvent.LAW: return 6;
            case ReignEvent.PEOPLE: return 2;
            case ReignEvent.TERRITORY: return 6;
            case ReignEvent.DIVISION: return 4;
            case ReignEvent.BOOK: return 3;
            case ReignEvent.PLOT: return 2;
            default: return 0; // accession / war 不设上限
        }
    }

    /// <summary>在写账之前扣一次当年的额度；超限返回 false。</summary>
    private static bool TakeYearSlot(ReignRecord pRecord, int pYear, string pKind)
    {
        int cap = CapFor(pKind);
        if (cap <= 0) return true;

        Dictionary<string, int> counts;
        if (!_yearCounts.TryGetValue(pRecord, out counts))
        {
            counts = new Dictionary<string, int>();
            _yearCounts[pRecord] = counts;
        }

        string key = pYear + "|" + pKind;
        int count;
        counts.TryGetValue(key, out count);
        if (count >= cap) return false;

        counts[key] = count + 1;
        return true;
    }

    /// <summary>
    /// 把一条编年挂到该王国「当前在位者」名下；成功挂上返回 true。
    ///
    /// 当前王只认运行时 kingdom.king（见 LineageLedger.TryGetReigningRecord）：
    /// data.kingID 只在世界存档时同步，用它判断会把新王即位后的播报全部丢掉（D94）。
    /// </summary>
    public static bool Register(Kingdom pKingdom, int pYear, string pKind, string pText)
    {
        return Register(pKingdom, pYear, pKind, pText, ReignTag.None);
    }

    public static bool Register(Kingdom pKingdom, int pYear, string pKind, string pText, int pTag)
    {
        ReignRecord record;
        if (!LineageLedger.TryGetReigningRecord(pKingdom, out record)) return false;
        return Register(record, pYear, pKind, pText, pTag);
    }

    /// <summary>把一条编年挂到指定的一任。所有写入最终都走这里。</summary>
    public static bool Register(ReignRecord pRecord, int pYear, string pKind, string pText)
    {
        return Register(pRecord, pYear, pKind, pText, ReignTag.None);
    }

    public static bool Register(ReignRecord pRecord, int pYear, string pKind, string pText, int pTag)
    {
        if (!LineageLedger.WorldReady) return false;
        if (pRecord == null) return false;
        if (pYear <= 0) return false;
        if (string.IsNullOrEmpty(pKind) || string.IsNullOrEmpty(pText)) return false;
        if (IsDuplicate(pRecord, pYear, pKind, pText)) return false;
        // 迁都是国体大事，不受当年营建条数上限影响；普通营建仍按 cap 截流。
        if (!ReignTag.Has(pTag, ReignTag.MoveCapital)
            && !TakeYearSlot(pRecord, pYear, pKind)) return false;
        if (pRecord.events == null) pRecord.events = new List<ReignEvent>();
        pRecord.events.Add(new ReignEvent(pYear, pKind, pText, pTag));
        LineageLedger.FlushChronicle();
        return true;
    }

    /// <summary>个人事件：作者可能已退位/死亡，按 actor id 找到他那一任，不挂到现任头上。</summary>
    public static bool RegisterForActor(Kingdom pKingdom, Actor pActor, int pYear, string pKind,
        string pText, int pTag)
    {
        if (pActor == null || pActor.data == null) return false;
        ReignRecord record;
        if (LineageLedger.TryGetRecordForActor(pKingdom, pActor.data.id, out record))
            return Register(record, pYear, pKind, pText, pTag);
        // 即位同年的个人事件可能先于 RecordAccession 完成：只认当前王本人，不挂到别人头上。
        if (LineageLedger.TryGetReigningRecord(pKingdom, out record)
            && record.toId == pActor.data.id)
            return Register(record, pYear, pKind, pText, pTag);
        return false;
    }

    /// <summary>
    /// 死亡播报专用：king 已被 removeKing() 置空，按死者名从账本倒序找最近一任。
    /// 这是「只记有王在位」的第一条例外，见 D94。
    /// </summary>
    public static bool RegisterForDeceased(Kingdom pKingdom, string pKingName, int pYear,
        string pKind, string pText)
    {
        return RegisterForDeceased(pKingdom, pKingName, pYear, pKind, pText, ReignTag.None);
    }

    public static bool RegisterForDeceased(Kingdom pKingdom, string pKingName, int pYear,
        string pKind, string pText, int pTag)
    {
        ReignRecord record;
        if (!LineageLedger.TryGetDeathRecord(pKingdom, pKingName, out record)) return false;
        return Register(record, pYear, pKind, pText, pTag);
    }

    /// <summary>
    /// 国体/空位事件专用：无王可挂时挂到账本最后一任。
    /// 这是第二条例外，只给 kingdom_royal_clan_dead / kingdom_destroyed /
    /// kingdom_fractured / kingdom_shattered / SuccessionPending 用；个人事件不得调用。
    /// </summary>
    public static bool RegisterToLastRecord(Kingdom pKingdom, int pYear, string pKind, string pText)
    {
        return RegisterToLastRecord(pKingdom, pYear, pKind, pText, ReignTag.None);
    }

    public static bool RegisterToLastRecord(Kingdom pKingdom, int pYear, string pKind, string pText, int pTag)
    {
        ReignRecord record;
        if (!LineageLedger.TryGetLastRecord(pKingdom, out record)) return false;
        return Register(record, pYear, pKind, pText, pTag);
    }

    /// <summary>
    /// 宗室事件专用：只有该族是某国皇家氏族时才写进那个王国的本纪；
    /// 非皇室氏族仍只进顶层 clanEvents，不进任何王国本纪。
    /// </summary>
    public static bool RegisterForRoyalClan(Clan pClan, int pYear, string pKind, string pText)
    {
        return RegisterForRoyalClan(pClan, pYear, pKind, pText, ReignTag.None);
    }

    public static bool RegisterForRoyalClan(Clan pClan, int pYear, string pKind, string pText, int pTag)
    {
        if (pClan == null || World.world == null || World.world.kingdoms == null) return false;

        foreach (Kingdom kingdom in pClan.getKingdoms())
        {
            if (kingdom == null || kingdom.data == null) continue;
            if (Register(kingdom, pYear, pKind, pText, pTag)) return true;
        }
        return false;
    }

    /// <summary>
    /// 即位瞬间的公族播报挂起：setKing 内部先 trySetRoyalClan（触发播报），
    /// LineageLedgerPatch.after_set_king 之后才 RecordAccession 建新记录。
    /// 此刻先按王国 id 存起来，建好记录后由 FlushPending 挂到新王名下。
    /// </summary>
    public static bool QueuePending(Kingdom pKingdom, int pYear, string pKind, string pText)
    {
        return QueuePending(pKingdom, pYear, pKind, pText, ReignTag.None);
    }

    public static bool QueuePending(Kingdom pKingdom, int pYear, string pKind, string pText, int pTag)
    {
        if (!LineageLedger.WorldReady) return false;
        if (pKingdom == null || pKingdom.data == null) return false;
        if (pYear <= 0 || string.IsNullOrEmpty(pKind) || string.IsNullOrEmpty(pText)) return false;

        Actor king = pKingdom.king;
        if (king == null || king.data == null || !king.isAlive()) return false;

        long id = pKingdom.getID();
        List<PendingEvent> list;
        if (!_pending.TryGetValue(id, out list))
        {
            list = new List<PendingEvent>();
            _pending[id] = list;
        }

        // 同一件事重复投递只留一条。
        for (int i = 0; i < list.Count; i++)
        {
            PendingEvent item = list[i];
            if (item.year == pYear && item.kind == pKind && Head(item.text) == Head(pText)) return false;
        }

        if (list.Count >= MAX_PENDING) return false;
        list.Add(new PendingEvent { year = pYear, kind = pKind, text = pText, tag = pTag });
        return true;
    }

    /// <summary>新王记录建好后，把即位瞬间挂起的公族播报落到他名下。</summary>
    public static void FlushPending(Kingdom pKingdom)
    {
        if (pKingdom == null || pKingdom.data == null) return;

        long id = pKingdom.getID();
        List<PendingEvent> list;
        if (!_pending.TryGetValue(id, out list)) return;
        _pending.Remove(id);

        ReignRecord record;
        if (!LineageLedger.TryGetReigningRecord(pKingdom, out record))
        {
            // 没有活着的王或记录没建成：宁可丢掉这几条，也不挂到别人头上。
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            PendingEvent item = list[i];
            if (item == null) continue;
            Register(record, item.year, item.kind, item.text, item.tag);
        }
    }

    /// <summary>换世界/读档时清空即位瞬间的挂起队列。</summary>
    public static void ResetWorldState()
    {
        _pending.Clear();
        _yearCounts.Clear();
    }

    /// <summary>该王国当前在位者在 pYear 这一年纪是否已有 pKind 类编年。</summary>
    public static bool HasEvent(Kingdom pKingdom, int pYear, string pKind)
    {
        ReignRecord record;
        if (!LineageLedger.TryGetReigningRecord(pKingdom, out record)) return false;
        return HasEvent(record, pYear, pKind);
    }

    /// <summary>指定的一任在 pYear 这一年纪是否已有 pKind 类编年。</summary>
    public static bool HasEvent(ReignRecord pRecord, int pYear, string pKind)
    {
        if (pRecord == null || pRecord.events == null) return false;
        for (int i = 0; i < pRecord.events.Count; i++)
        {
            ReignEvent entry = pRecord.events[i];
            if (entry != null && entry.year == pYear && entry.kind == pKind) return true;
        }
        return false;
    }

    /// <summary>去重键：(王国, 年, kind, 文本前 8 字)。</summary>
    public static bool IsDuplicate(long pKingdomId, int pYear, string pKind, string pText)
    {
        KingdomLedger ledger;
        if (!LineageLedger.TryGet(pKingdomId, out ledger) || ledger == null) return false;
        if (ledger.records == null || ledger.records.Count == 0) return false;
        return IsDuplicate(ledger.records[ledger.records.Count - 1], pYear, pKind, pText);
    }

    private static bool IsDuplicate(ReignRecord pRecord, int pYear, string pKind, string pText)
    {
        if (pRecord == null || pRecord.events == null) return false;
        string head = Head(pText);
        for (int i = 0; i < pRecord.events.Count; i++)
        {
            ReignEvent entry = pRecord.events[i];
            if (entry == null) continue;
            if (entry.year != pYear || entry.kind != pKind) continue;
            if (Head(entry.text) == head) return true;
        }
        return false;
    }

    private static string Head(string pText)
    {
        if (string.IsNullOrEmpty(pText)) return string.Empty;
        int length = Math.Min(DEDUPE_HEAD, pText.Length);
        return pText.Substring(0, length);
    }

    // ── 数字与纪年 ────────────────────────────────────────────────

    /// <summary>阿拉伯年数 → 文言纪年，如 7 → 「七年」、23 → 「二十三年」。实现只在 ChronicleText 一处。</summary>
    public static string YearText(int pYear)
    {
        return ChronicleText.Year(pYear);
    }

    /// <summary>整数 → 文言数字（三百 / 一千零五 / 二十）。史书用汉字，不用阿拉伯数字。</summary>
    public static string CountText(int pCount)
    {
        return ChronicleText.Count(pCount);
    }

    /// <summary>
    /// 编年句的变体种子：国 + 年 + 事件键。事件键必须带名物（城名、对方国、役名），
    /// 否则同国同年两件事会挑中同一副笔墨；键不含序号，重算仍是同一句。
    /// </summary>
    public static int Seed(Kingdom pKingdom, int pYear, string pKey)
    {
        if (pKingdom == null || pKingdom.data == null) return 0;
        return ChronicleText.StableSeed(pKingdom.getID(), 0L, pYear, pKey ?? string.Empty);
    }

    /// <summary>没有王国可挂的事件（宗族、分宗）用当事人 id 做种子，口径同 <see cref="Seed"/>。</summary>
    public static int ActorSeed(long pActorId, int pYear, string pKey)
    {
        return ChronicleText.StableSeed(0L, pActorId, pYear, pKey ?? string.Empty);
    }

    /// <summary>史书常用的约数：万余 / 千余 / 数百。数字太小则给准确数。</summary>
    public static string ApproxCountText(int pCount)
    {
        if (pCount >= 10000) return CountText(pCount / 10000) + "万余";
        if (pCount >= 1000) return CountText(pCount / 1000) + "千余";
        if (pCount >= 100) return CountText(pCount / 100) + "百余";
        return CountText(pCount);
    }

    // ── 六类文言模板 ──────────────────────────────────────────────
    // 只做句式；名物由调用方（ChronicleFeed 的映射表）按 asset 给出。

    /// <summary>灾异：「大饥，开仓赈之。」</summary>
    public static string DisasterText(string pDisaster, string pRelief)
    {
        string disaster = Clean(pDisaster, "灾");
        if (string.IsNullOrEmpty(pRelief)) return disaster + "。";
        return disaster + "，" + pRelief + "。";
    }

    /// <summary>营建：「筑新城东鄙，徙民三百。」新城建在荒地上，城名是宾语；城名已带「城」时不重复。</summary>
    public static string BuildText(string pPlace, int pMovedPeople, int pSeed = 0)
    {
        string place = Clean(pPlace, string.Empty);
        if (place.Length > 1 && place.EndsWith("城", StringComparison.Ordinal))
            place = place.Substring(0, place.Length - 1);

        string text = place.Length == 0
            ? ChronicleText.Pick(pSeed, "筑新城", "筑城", "作新城")
            : ChronicleText.Pick(pSeed, "筑新城" + place, "筑" + place + "城", "作新城" + place);

        if (pMovedPeople > 0) text += "，徙民" + CountText(pMovedPeople);
        return text + "。";
    }

    /// <summary>外交：「与南越和亲，罢兵。」</summary>
    public static string DiplomacyText(string pAct, string pOther)
    {
        string act = Clean(pAct, "通好");
        string other = Clean(pOther, string.Empty);
        return string.IsNullOrEmpty(other) ? act + "。" : "与" + other + act + "。";
    }

    /// <summary>内乱：「宗室作乱，讨平之。」</summary>
    public static string RevoltText(string pAct, string pResult)
    {
        string act = Clean(pAct, "内乱");
        if (string.IsNullOrEmpty(pResult)) return act + "。";
        return act + "，" + pResult + "。";
    }

    /// <summary>法理：「立嫡孙承业为嗣。」</summary>
    public static string LawText(string pAct)
    {
        return Clean(pAct, "更定嗣位") + "。";
    }

    /// <summary>人口：「民徙者万余，城为空。」</summary>
    public static string PeopleText(string pAct, int pCount)
    {
        string act = Clean(pAct, "民徙");
        if (pCount > 0) act += ApproxCountText(pCount);
        return act + "。";
    }

    // ── 原版播报没有 kingdom 的源头钩子 ──────────────────────────

    /// <summary>宣战（攻方）：「王兴兵伐南越。」三说同一件事，下同：候选[0] 是旧句。</summary>
    public static string AttackText(string pOther, int pSeed = 0)
    {
        string other = Clean(pOther, "邻国");
        return ChronicleText.Pick(pSeed,
            "王兴兵伐" + other + "。",
            "王帅师伐" + other + "。",
            "王加兵于" + other + "。");
    }

    /// <summary>受战（守方）：「南越来伐，王御之。」</summary>
    public static string DefendText(string pOther, int pSeed = 0)
    {
        string other = Clean(pOther, "邻国");
        return ChronicleText.Pick(pSeed,
            other + "来伐，王御之。",
            other + "举兵来犯，王御之于境。",
            other + "入寇，王发兵拒之。");
    }

    /// <summary>总体战：「王尽起国中兵。」</summary>
    public static string TotalWarText(int pSeed = 0)
    {
        return ChronicleText.Pick(pSeed,
            "王尽起国中兵。",
            "王悉发国中丁壮。",
            "王举国之兵皆出。");
    }

    /// <summary>宣战播报（两国对称）：「南越与东吴构兵。」播报没有攻守字段，只写两国交兵。</summary>
    public static string WarBeginText(string pNation, string pOther, int pSeed = 0)
    {
        string nation = Clean(pNation, "其国");
        string other = Clean(pOther, "邻国");
        return ChronicleText.Pick(pSeed,
            nation + "与" + other + "构兵。",
            nation + "与" + other + "交兵，边境绎骚。",
            nation + "与" + other + "构怨，遂动干戈。");
    }

    /// <summary>战事收场（播报只有役名，没有交战方）：「「建制之役」罢。」只引战名本身，不再补「之役」；
    /// 开战与收场用同一个战名锚点（CHRONICLE_STYLE §3.2）。</summary>
    public static string WarEndText(string pWarName, int pSeed = 0)
    {
        string raw = (pWarName ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            return ChronicleText.Pick(pSeed,
                "战事罢。",
                "战事解。",
                "战事息，两军各还。");
        }
        string name = ChronicleText.Quoted(raw);
        return ChronicleText.Pick(pSeed,
            name + "罢。",
            name + "解。",
            name + "息，两军各还。");
    }

    /// <summary>总体战播报（只点一国）：「西羌国尽起国中兵。」</summary>
    public static string TotalWarNationText(string pNation, int pSeed = 0)
    {
        string nation = Clean(pNation, "其国");
        return ChronicleText.Pick(pSeed,
            nation + "尽起国中兵。",
            nation + "悉发国中丁壮。",
            nation + "举国之兵皆出。");
    }

    /// <summary>同盟解散：「「东吴之盟」散。」盟名自带盟/会/约/军/邦后缀时不再叠「之盟」。</summary>
    public static string AllianceEndText(string pName, int pSeed = 0)
    {
        string raw = (pName ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            return ChronicleText.Pick(pSeed,
                "其盟散。",
                "其盟解。",
                "其盟罢。");
        }
        string name = ChronicleText.AllianceTitle(raw);
        return ChronicleText.Pick(pSeed,
            name + "散。",
            name + "解。",
            name + "罢。");
    }

    /// <summary>结盟播报（只有盟名/当事方）：「「东吴之盟」立。」</summary>
    public static string AllianceNewText(string pName, int pSeed = 0)
    {
        string raw = (pName ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            return ChronicleText.Pick(pSeed,
                "诸侯结盟。",
                "诸侯盟成。",
                "诸侯会盟。");
        }
        string name = ChronicleText.AllianceTitle(raw);
        return ChronicleText.Pick(pSeed,
            name + "立。",
            name + "成。",
            name + "定。");
    }

    /// <summary>
    /// 城陷（攻方）：「魏军破长安城。」夺方作主语并带「军」，
    /// 读者才知道是谁的兵；「取」「拔」太轻（§四 B4 / D4）。
    /// </summary>
    public static string CityTakenText(string pCity, string pTaker, int pSeed = 0)
    {
        string city = CityName(pCity);
        string taker = Clean(pTaker, "敌");
        if (taker.Length > 0 && !taker.EndsWith("军", StringComparison.Ordinal)) taker += "军";
        return ChronicleText.Pick(pSeed,
            taker + "破" + city + "。",
            taker + "克" + city + "。",
            city + "破，" + taker + "入之。");
    }

    /// <summary>城陷（守方）：「长安城陷。」「长安城失。」不把失城写成王的主动行为。</summary>
    public static string CityLostText(string pCity, int pSeed = 0)
    {
        string city = CityName(pCity);
        return ChronicleText.Pick(pSeed,
            city + "陷。",
            city + "失。",
            city + "没。");
    }

    /// <summary>城叛（守方）：「长安城叛。」不写「讨平」，胜负未定不预判。</summary>
    public static string CityRevoltText(string pCity, int pSeed = 0)
    {
        string city = Clean(pCity, "其城");
        return ChronicleText.Pick(pSeed,
            city + "叛。",
            city + "叛，据城自守。",
            city + "不奉朝命。");
    }

    /// <summary>裂国：「南越国裂，强藩自立。」（宪法 11.18：只有负忠诚的非首都城裂出，不是诸城尽叛）</summary>
    public static string FractureText(string pNation, int pSeed = 0)
    {
        string nation = Clean(pNation, "其国");
        return ChronicleText.Pick(pSeed,
            nation + "裂，强藩自立。",
            nation + "内叛，强藩自立。",
            nation + "诸城叛，强藩各自立。");
    }

    /// <summary>碎国：「王冠碎于南越国，诸城分王。」</summary>
    public static string ShatterText(string pNation, int pSeed = 0)
    {
        string nation = Clean(pNation, "其国");
        return ChronicleText.Pick(pSeed,
            "王冠碎于" + nation + "，诸城分王。",
            nation + "社稷崩，诸城分王。",
            nation + "王纲解纽，诸城裂土为王。");
    }

    /// <summary>亡国：「魏亡。」唯一句式——亡国是国体大事，不轮换说法（§四 B4）。</summary>
    public static string KingdomFallText(string pNation, int pSeed = 0)
    {
        string nation = Clean(pNation, "其国");
        return nation + "亡。";
    }

    /// <summary>开国：「魏开国。」「肇建社稷」「定社稷」是三个同义词堆在一起，删到只留一个。</summary>
    public static string KingdomFoundText(string pNation, int pSeed = 0)
    {
        string nation = Clean(pNation, "其国");
        return ChronicleText.Pick(pSeed,
            nation + "开国。",
            nation + "建国。");
    }

    /// <summary>新立公族：「南越国立某氏为公族。」</summary>
    public static string RoyalClanNewText(string pNation, string pClan, int pSeed = 0)
    {
        string nation = Clean(pNation, "其国");
        string clan = Clean(pClan, "新族");
        return ChronicleText.Pick(pSeed,
            nation + "立" + clan + "为公族。",
            nation + "定" + clan + "为公族。",
            nation + "以" + clan + "为公族。");
    }

    /// <summary>公族更替：「南越国以某氏代某氏为公族。」只换说法，不写旧族「绝」——更替不等于绝嗣。</summary>
    public static string RoyalClanChangedText(string pNation, string pOldClan, string pNewClan, int pSeed = 0)
    {
        string nation = Clean(pNation, "其国");
        string old_clan = Clean(pOldClan, "旧族");
        string new_clan = Clean(pNewClan, "新族");
        return ChronicleText.Pick(pSeed,
            nation + new_clan + "代" + old_clan + "为公族。",
            nation + "易" + old_clan + "以" + new_clan + "，为公族。");
    }

    /// <summary>公族绝嗣：「南越国某氏绝嗣。」</summary>
    public static string RoyalClanDeadText(string pNation, string pClan, int pSeed = 0)
    {
        string nation = Clean(pNation, "其国");
        string clan = Clean(pClan, "宗室");
        return ChronicleText.Pick(pSeed,
            nation + clan + "绝嗣。",
            nation + clan + "无后。",
            nation + clan + "之祀绝。");
    }

    /// <summary>
    /// 清君侧纪年（宪法 11.18）：群雄逐鹿中开战的强藩，在旧国本纪里留下举兵的名义。
    /// 只写「声言」——是否真是清君侧，史官不替当事人担保。
    /// </summary>
    public static string ContestedSuccessionText(string pCity, int pSeed = 0)
    {
        string city = Clean(pCity, "其城");
        return ChronicleText.Pick(pSeed, city + "守臣举兵争立。",
            city + "守臣起兵，争立新国。", city + "守臣举兵，自立为国。");
    }

    public static string QingJunCeText(string pCity, int pSeed = 0)
    {
        string city = Clean(pCity, "其城");
        return ChronicleText.Pick(pSeed,
            city + "守臣举兵，声言清君侧。",
            city + "守臣称兵，以清君侧为名。",
            city + "守臣兴师，声言清君侧。");
    }

    /// <summary>营建（有名建筑）：「于长安起章华观。」先地后物。</summary>
    public static string BuildStructureText(string pName, string pCity, int pSeed = 0)
    {
        string name = Clean(pName, "宫室");
        string city = Clean(pCity, "其城");
        return ChronicleText.Pick(pSeed,
            "于" + city + "起" + name + "。",
            city + "起" + name + "。",
            "作" + name + "于" + city + "。");
    }

    /// <summary>迁都：「自旧都迁都新都。」旧都失载时只说新都，不编一个旧都。</summary>
    public static string MoveCapitalText(string pFrom, string pTo, int pSeed = 0)
    {
        string to = Clean(pTo, "新都");
        string from = Clean(pFrom, string.Empty);
        if (from.Length == 0)
            return ChronicleText.Pick(pSeed, "徙都" + to + "。", "迁都" + to + "。");
        return ChronicleText.Pick(pSeed,
            "自" + from + "迁都" + to + "。",
            "自" + from + "徙都" + to + "。");
    }

    /// <summary>
    /// 宗子更替。pIsKing 为真（受立者就是本国国君）时写「王为宗子」——
    /// 君统与宗统由同一人兼任是制度结果，不是「王立自己」的事件，不能把王写成宾语（CHRONICLE_STYLE §3.3）。
    /// </summary>
    public static string ClanChiefText(string pChief, bool pIsKing, int pSeed = 0)
    {
        return ChronicleText.ChiefSentence(pChief, pIsKing, pSeed);
    }

    /// <summary>分宗：「王命别子某某出为小宗，别族曰某。」</summary>
    public static string BranchSplitText(string pBranch, string pNewClan, int pSeed = 0)
    {
        string branch = Clean(pBranch, "宗子");
        string clan = Clean(pNewClan, "别族");
        return ChronicleText.Pick(pSeed,
            "王命别子" + branch + "出为小宗，别族曰" + clan + "。",
            "别子" + branch + "出为小宗，别族曰" + clan + "。");
    }

    /// <summary>王位空悬：「王位空悬，待续。」</summary>
    public static string InterregnumText(int pSeed = 0)
    {
        return ChronicleText.Pick(pSeed,
            "王位空悬，待续。",
            "国无主，位虚待继。");
    }

    /// <summary>
    /// 建筑类型 → 营建细类。表是唯一来源：写账时把细类存进 <see cref="ReignTag"/>，
    /// 本纪十年聚合时按细类计数，不再从成文里抠建筑名。
    /// 0.51.2 没有城墙/道路/粮仓/奇观建筑类型。
    /// </summary>
    public static int BuildType(string pType)
    {
        switch (pType)
        {
            case "type_temple": return ReignTag.BuildTypeTemple;
            case "type_hall": return ReignTag.BuildTypeHall;
            case "type_library": return ReignTag.BuildTypeLibrary;
            case "type_market": return ReignTag.BuildTypeMarket;
            case "type_docks": return ReignTag.BuildTypeDocks;
            case "type_barracks": return ReignTag.BuildTypeBarracks;
            case "type_watch_tower": return ReignTag.BuildTypeWatchTower;
            case "type_statue": return ReignTag.BuildTypeStatue;
            case "type_mine": return ReignTag.BuildTypeMine;
            case "type_well": return ReignTag.BuildTypeWell;
            case "type_windmill": return ReignTag.BuildTypeWindmill;
            case "type_stockpile": return ReignTag.BuildTypeStockpile;
            default: return ReignTag.BuildTypeNone;
        }
    }

    /// <summary>营建细类 → 文言名词；未分类也写「宫室」，与旧句口径一致。</summary>
    public static string BuildingName(int pType)
    {
        switch (pType)
        {
            case ReignTag.BuildTypeTemple: return "神庙";
            case ReignTag.BuildTypeHall: return "大殿";
            case ReignTag.BuildTypeLibrary: return "藏书阁";
            case ReignTag.BuildTypeMarket: return "市集";
            case ReignTag.BuildTypeDocks: return "码头";
            case ReignTag.BuildTypeBarracks: return "兵营";
            case ReignTag.BuildTypeWatchTower: return "望楼";
            case ReignTag.BuildTypeStatue: return "石像";
            case ReignTag.BuildTypeMine: return "矿场";
            case ReignTag.BuildTypeWell: return "水井";
            case ReignTag.BuildTypeWindmill: return "风车";
            case ReignTag.BuildTypeStockpile: return "货栈";
            default: return "宫室";
        }
    }

    /// <summary>建筑资产类型 → 文言名词；保留给只拿到 asset.type 的旧调用方。</summary>
    public static string BuildingName(string pType)
    {
        return BuildingName(BuildType(pType));
    }

    /// <summary>营建量词：码头论「座」，其余论「所」（货栈三所、码头二座）。</summary>
    public static string BuildingUnit(int pType)
    {
        return pType == ReignTag.BuildTypeDocks ? "座" : "所";
    }

    /// <summary>城名补「城」：名字本身已带「城」就不重复。</summary>
    private static string CityName(string pCity)
    {
        string name = Clean(pCity, "其城");
        return name.EndsWith("城", StringComparison.Ordinal) ? name : name + "城";
    }

    // ── 六类句式扩充：一类事，几副笔墨 ────────────────────────────
    // 原版播报只说「出了什么事」，编年还得说「史官怎么落笔」；同一桩灾异、同一场盟会，
    // 说法不止一种（旱与疫不同辞，结盟与朝贡不同辞）。这里按场景各备一句，
    // 供投喂方按 asset 与上下文挑选。
    // 名物一律由调用方传入，句式不回查世界：事发之后城名、族名都会变，回查必然失真。

    // ── 灾异 ──────────────────────────────────────────────────────

    /// <summary>饥荒：「大饥，饿死者万余，开仓赈之。」</summary>
    public static string DisasterFamineText(string pRelief, int pDead, int pSeed = 0)
    {
        string dead = pDead > 0 ? "，饿死者" + ApproxCountText(pDead) : string.Empty;
        string relief = Clean(pRelief, string.Empty);
        string tail = string.IsNullOrEmpty(relief) ? string.Empty : "，" + relief;
        return ChronicleText.Pick(pSeed,
            "大饥" + dead + tail + "。",
            "岁大饥" + dead + tail + "。",
            "大饥，仓廪空" + dead + tail + "。");
    }

    /// <summary>瘟疫：「疫大作，病死者三千余。」</summary>
    public static string DisasterPlagueText(int pDead, int pSeed = 0)
    {
        if (pDead <= 0)
        {
            return ChronicleText.Pick(pSeed,
                "疫大作，死者相枕。",
                "大疫，民多夭札。",
                "疫疠大作，死者相枕。");
        }

        string dead = ApproxCountText(pDead);
        return ChronicleText.Pick(pSeed,
            "疫大作，病死者" + dead + "。",
            "大疫，死者" + dead + "。",
            "疫疠行，病死者" + dead + "。");
    }

    /// <summary>火山：「地火发于其地，焚其城郭。」</summary>
    public static string DisasterVolcanoText(string pPlace)
    {
        return "地火发于" + Clean(pPlace, "其地") + "，焚其城郭。";
    }

    /// <summary>雷击：「雷震于其地，焚其宫室。」</summary>
    public static string DisasterThunderText(string pPlace)
    {
        return "雷震于" + Clean(pPlace, "其地") + "，焚其宫室。";
    }

    /// <summary>旱：「大旱，河渠尽涸，禾稼不生。」</summary>
    public static string DisasterDroughtText()
    {
        return "大旱，河渠尽涸，禾稼不生。";
    }

    /// <summary>水：「大水，河溢，漂没城郭。」</summary>
    public static string DisasterFloodText(string pRiver)
    {
        return "大水，" + Clean(pRiver, "河") + "溢，漂没城郭。";
    }

    // ── 营建 ──────────────────────────────────────────────────────

    /// <summary>修路：「自国中开道至边关，以通商旅。」</summary>
    public static string BuildRoadText(string pFrom, string pTo)
    {
        return "自" + Clean(pFrom, "国中") + "开道至" + Clean(pTo, "边关") + "，以通商旅。";
    }

    /// <summary>起观：「起章华观，极土木之丽。」</summary>
    public static string BuildPalaceText(string pName)
    {
        return "起" + Clean(pName, "离宫") + "，极土木之丽。";
    }

    /// <summary>凿渠：「于其地凿渠，引水溉田。」</summary>
    public static string BuildCanalText(string pPlace)
    {
        return "于" + Clean(pPlace, "其地") + "凿渠，引水溉田。";
    }

    /// <summary>置仓：「于其地置仓，以蓄粮饷。」</summary>
    public static string BuildGranaryText(string pPlace)
    {
        return "于" + Clean(pPlace, "其地") + "置仓，以蓄粮饷。";
    }

    /// <summary>筑城：「城其地，浚隍，以为守备。」</summary>
    public static string BuildWallText(string pPlace)
    {
        return "城" + Clean(pPlace, "其地") + "，浚隍，以为守备。";
    }

    // ── 外交 ──────────────────────────────────────────────────────

    /// <summary>结盟：「与南越结盟，约为兄弟之国。」</summary>
    public static string AllianceText(string pOther, int pSeed = 0)
    {
        string other = Clean(pOther, "其国");
        return ChronicleText.Pick(pSeed,
            "与" + other + "结盟，约为兄弟之国。",
            "与" + other + "盟，约不相攻。",
            "与" + other + "合盟，共守疆场。");
    }

    /// <summary>和亲：「与南越和亲，边境以安。」</summary>
    public static string MarriageText(string pOther)
    {
        return "与" + Clean(pOther, "其国") + "和亲，边境以安。";
    }

    /// <summary>罢兵/讲和：「与南越罢兵，复通使。」</summary>
    public static string PeaceText(string pOther, int pSeed = 0)
    {
        string other = Clean(pOther, "其国");
        return ChronicleText.Pick(pSeed,
            "与" + other + "罢兵，复通使。",
            "与" + other + "讲和，罢兵。",
            "与" + other + "休兵，通使如故。");
    }

    /// <summary>朝贡：「南越遣使来朝，贡方物。」</summary>
    public static string TributeText(string pOther)
    {
        return Clean(pOther, "其国") + "遣使来朝，贡方物。";
    }

    // ── 内乱 ──────────────────────────────────────────────────────

    /// <summary>叛乱：「宗室举兵反，讨平之。」</summary>
    public static string RebellionText(string pWho)
    {
        return Clean(pWho, "宗室") + "举兵反，讨平之。";
    }

    /// <summary>内战：「宗室相攻，与其党战于国中。」</summary>
    public static string CivilWarText(string pOther)
    {
        return "宗室相攻，与" + Clean(pOther, "其党") + "战于国中。";
    }

    /// <summary>篡位：「权臣弑君自立。」</summary>
    public static string UsurpText(string pWho)
    {
        return Clean(pWho, "权臣") + "弑君自立。";
    }

    /// <summary>割据：「其地据险自守，不奉朝命。」</summary>
    public static string SeparatismText(string pPlace)
    {
        return Clean(pPlace, "其地") + "据险自守，不奉朝命。";
    }

    // ── 法理 ──────────────────────────────────────────────────────

    /// <summary>入继：「王命宗子入继大统。」</summary>
    public static string EntryText(string pHeir)
    {
        return "王命" + Clean(pHeir, "宗子") + "入继大统。";
    }

    /// <summary>过继：「以宗子为嗣，入承先君之祀。」</summary>
    public static string AdoptionText(string pChild, string pLine)
    {
        return "以" + Clean(pChild, "宗子") + "为嗣，入承" + Clean(pLine, "先君") + "之祀。";
    }

    /// <summary>复国：「复旧国社稷，祀其先君。」</summary>
    public static string RestorationText(string pRealm)
    {
        return "复" + Clean(pRealm, "旧国") + "社稷，祀其先君。";
    }

    /// <summary>立储：「立刘据为太子。」</summary>
    public static string HeirText(string pHeir)
    {
        return "立" + Clean(pHeir, "宗子") + "为太子。";
    }

    // ── 人口 ──────────────────────────────────────────────────────

    /// <summary>迁徙：「徙民于东鄙，凡万余口。」</summary>
    public static string MigrationText(string pPlace, int pCount)
    {
        string text = "徙民于" + Clean(pPlace, "其地");
        if (pCount > 0) text += "，凡" + ApproxCountText(pCount) + "口";
        return text + "。";
    }

    /// <summary>暴增：「户口滋息，增万余。」</summary>
    public static string BoomText(int pCount, int pSeed = 0)
    {
        if (pCount <= 0)
        {
            return ChronicleText.Pick(pSeed,
                "户口滋息，民物阜康。",
                "生齿日繁，民物阜康。");
        }

        string count = ApproxCountText(pCount);
        return ChronicleText.Pick(pSeed,
            "户口滋息，增" + count + "。",
            "民物阜康，户口增" + count + "。",
            "生齿日繁，增" + count + "。");
    }

    /// <summary>流亡：「民多流亡，散者万余。」</summary>
    public static string ExileText(int pCount, int pSeed = 0)
    {
        if (pCount <= 0)
        {
            return ChronicleText.Pick(pSeed,
                "民多流亡，城邑为空。",
                "流民载道，城邑为空。",
                "民多流徙，城邑为空。");
        }

        string count = ApproxCountText(pCount);
        return ChronicleText.Pick(pSeed,
            "民多流亡，散者" + count + "。",
            "流民载道，散者" + count + "。",
            "民多流徙，散者" + count + "。");
    }

    private static string Clean(string pValue, string pFallback)
    {
        if (string.IsNullOrEmpty(pValue)) return pFallback;
        return pValue.Trim();
    }
}
