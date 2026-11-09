using System;
using System.Collections.Generic;
using System.Text;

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
    /// <summary>去重只看文本前几个字：同一年同一类、开头一样，就当作同一条。</summary>
    private const int DEDUPE_HEAD = 8;

    private static readonly string[] DigitText = { "零", "一", "二", "三", "四", "五", "六", "七", "八", "九" };

    // ── 挂载与去重 ────────────────────────────────────────────────

    private sealed class PendingEvent
    {
        public int year;
        public string kind;
        public string text;
    }

    /// <summary>即位瞬间最多挂起多少条公族播报；防异常循环，不是业务上限。</summary>
    private const int MAX_PENDING = 16;

    private static readonly Dictionary<long, List<PendingEvent>> _pending =
        new Dictionary<long, List<PendingEvent>>();

    /// <summary>每任每年每 kind 的准入计数；内存数据，不落盘，换世界清空。</summary>
    private static readonly Dictionary<ReignRecord, Dictionary<string, int>> _yearCounts =
        new Dictionary<ReignRecord, Dictionary<string, int>>();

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
        ReignRecord record;
        if (!LineageLedger.TryGetReigningRecord(pKingdom, out record)) return false;
        return Register(record, pYear, pKind, pText);
    }

    /// <summary>把一条编年挂到指定的一任。所有写入最终都走这里。</summary>
    public static bool Register(ReignRecord pRecord, int pYear, string pKind, string pText)
    {
        if (!LineageLedger.WorldReady) return false;
        if (pRecord == null) return false;
        if (pYear <= 0) return false;
        if (string.IsNullOrEmpty(pKind) || string.IsNullOrEmpty(pText)) return false;
        if (IsDuplicate(pRecord, pYear, pKind, pText)) return false;
        if (!TakeYearSlot(pRecord, pYear, pKind)) return false;
        if (pRecord.events == null) pRecord.events = new List<ReignEvent>();
        pRecord.events.Add(new ReignEvent(pYear, pKind, pText));
        LineageLedger.FlushChronicle();
        return true;
    }

    /// <summary>
    /// 死亡播报专用：king 已被 removeKing() 置空，按死者名从账本倒序找最近一任。
    /// 这是「只记有王在位」的第一条例外，见 D94。
    /// </summary>
    public static bool RegisterForDeceased(Kingdom pKingdom, string pKingName, int pYear,
        string pKind, string pText)
    {
        ReignRecord record;
        if (!LineageLedger.TryGetDeathRecord(pKingdom, pKingName, out record)) return false;
        return Register(record, pYear, pKind, pText);
    }

    /// <summary>
    /// 国体/空位事件专用：无王可挂时挂到账本最后一任。
    /// 这是第二条例外，只给 kingdom_royal_clan_dead / kingdom_destroyed /
    /// kingdom_fractured / kingdom_shattered / SuccessionPending 用；个人事件不得调用。
    /// </summary>
    public static bool RegisterToLastRecord(Kingdom pKingdom, int pYear, string pKind, string pText)
    {
        ReignRecord record;
        if (!LineageLedger.TryGetLastRecord(pKingdom, out record)) return false;
        return Register(record, pYear, pKind, pText);
    }

    /// <summary>
    /// 宗室事件专用：只有该族是某国皇家氏族时才写进那个王国的本纪；
    /// 非皇室氏族仍只进顶层 clanEvents，不进任何王国本纪。
    /// </summary>
    public static bool RegisterForRoyalClan(Clan pClan, int pYear, string pKind, string pText)
    {
        if (pClan == null || World.world == null || World.world.kingdoms == null) return false;

        foreach (Kingdom kingdom in pClan.getKingdoms())
        {
            if (kingdom == null || kingdom.data == null) continue;
            if (Register(kingdom, pYear, pKind, pText)) return true;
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
        list.Add(new PendingEvent { year = pYear, kind = pKind, text = pText });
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
            Register(record, item.year, item.kind, item.text);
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

    /// <summary>阿拉伯年数 → 文言纪年，如 7 → 「七年」、23 → 「二十三年」。</summary>
    public static string YearText(int pYear)
    {
        return CountText(pYear) + "年";
    }

    /// <summary>整数 → 文言数字（三百 / 一千零五 / 二十）。史书用汉字，不用阿拉伯数字。</summary>
    public static string CountText(int pCount)
    {
        if (pCount == 0) return "零";
        if (pCount < 0) return "若干";
        StringBuilder text = new StringBuilder();
        if (pCount >= 100000000)
        {
            text.Append(CountText(pCount / 100000000)).Append("亿");
            pCount %= 100000000;
            if (pCount > 0 && pCount < 1000) text.Append("零");
        }
        if (pCount >= 10000)
        {
            text.Append(CountText(pCount / 10000)).Append("万");
            pCount %= 10000;
            if (pCount > 0 && pCount < 1000) text.Append("零");
        }
        if (pCount >= 1000)
        {
            text.Append(DigitText[pCount / 1000]).Append("千");
            pCount %= 1000;
            if (pCount > 0 && pCount < 100) text.Append("零");
        }
        if (pCount >= 100)
        {
            text.Append(DigitText[pCount / 100]).Append("百");
            pCount %= 100;
            if (pCount > 0 && pCount < 10) text.Append("零");
        }
        if (pCount >= 10)
        {
            int tens = pCount / 10;
            // 十至十九写「十八」不写「一十八」；百位以上按汉语习惯补「一」
            // （一百一十、一千零一十）。D107/P2。
            if (tens > 1 || text.Length > 0) text.Append(DigitText[tens]);
            text.Append("十");
            pCount %= 10;
        }
        if (pCount > 0) text.Append(DigitText[pCount]);
        return text.ToString();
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
    public static string BuildText(string pPlace, int pMovedPeople)
    {
        string place = Clean(pPlace, string.Empty);
        if (place.Length > 1 && place.EndsWith("城", StringComparison.Ordinal))
            place = place.Substring(0, place.Length - 1);
        string text = string.IsNullOrEmpty(place) ? "筑新城" : "筑新城" + place;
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

    /// <summary>宣战（攻方）：「王兴兵伐南越。」</summary>
    public static string AttackText(string pOther)
    {
        return "王兴兵伐" + Clean(pOther, "邻国") + "。";
    }

    /// <summary>受战（守方）：「南越来伐，王御之。」</summary>
    public static string DefendText(string pOther)
    {
        return Clean(pOther, "邻国") + "来伐，王御之。";
    }

    /// <summary>总体战：「王尽起国中兵。」</summary>
    public static string TotalWarText()
    {
        return "王尽起国中兵。";
    }

    /// <summary>同盟解散：「东吴之盟散。」</summary>
    public static string AllianceEndText(string pName)
    {
        return Clean(pName, "其盟") + "之盟散。";
    }

    /// <summary>城陷（攻方）：「王取长安城。」不重复叠「城」。</summary>
    public static string CityTakenText(string pCity)
    {
        return "王取" + CityName(pCity) + "。";
    }

    /// <summary>城陷（守方）：「长安城陷。」不把失城写成王的主动行为。</summary>
    public static string CityLostText(string pCity)
    {
        return CityName(pCity) + "陷。";
    }

    /// <summary>营建（有名建筑）：「于长安起章华观。」先地后物。</summary>
    public static string BuildStructureText(string pName, string pCity)
    {
        return "于" + Clean(pCity, "其城") + "起" + Clean(pName, "宫室") + "。";
    }

    /// <summary>宗子更替：「王立某某为宗子。」</summary>
    public static string ClanChiefText(string pChief)
    {
        return "王立" + Clean(pChief, "宗子") + "为宗子。";
    }

    /// <summary>分宗：「王命别子某某出为小宗，别族曰某。」</summary>
    public static string BranchSplitText(string pBranch, string pNewClan)
    {
        return "王命别子" + Clean(pBranch, "宗子") + "出为小宗，别族曰" + Clean(pNewClan, "别族") + "。";
    }

    /// <summary>王位空悬：「王位空悬，待续。」</summary>
    public static string InterregnumText()
    {
        return "王位空悬，待续。";
    }

    /// <summary>建筑类型 → 文言名词。0.51.2 没有城墙/道路/粮仓/奇观建筑类型。</summary>
    public static string BuildingName(string pType)
    {
        switch (pType)
        {
            case "type_temple": return "神庙";
            case "type_hall": return "大殿";
            case "type_library": return "藏书阁";
            case "type_market": return "市集";
            case "type_docks": return "码头";
            case "type_barracks": return "兵营";
            case "type_watch_tower": return "望楼";
            case "type_statue": return "石像";
            case "type_mine": return "矿场";
            case "type_well": return "水井";
            case "type_windmill": return "风车";
            case "type_stockpile": return "货栈";
            default: return "宫室";
        }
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
    public static string DisasterFamineText(string pRelief, int pDead)
    {
        string text = "大饥";
        if (pDead > 0) text += "，饿死者" + ApproxCountText(pDead);
        string relief = Clean(pRelief, string.Empty);
        if (!string.IsNullOrEmpty(relief)) text += "，" + relief;
        return text + "。";
    }

    /// <summary>瘟疫：「疫大作，病死者三千余。」</summary>
    public static string DisasterPlagueText(int pDead)
    {
        if (pDead <= 0) return "疫大作，死者相枕。";
        return "疫大作，病死者" + ApproxCountText(pDead) + "。";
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
    public static string AllianceText(string pOther)
    {
        return "与" + Clean(pOther, "其国") + "结盟，约为兄弟之国。";
    }

    /// <summary>和亲：「与南越和亲，边境以安。」</summary>
    public static string MarriageText(string pOther)
    {
        return "与" + Clean(pOther, "其国") + "和亲，边境以安。";
    }

    /// <summary>罢兵：「与南越罢兵，复通使。」</summary>
    public static string PeaceText(string pOther)
    {
        return "与" + Clean(pOther, "其国") + "罢兵，复通使。";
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
    public static string BoomText(int pCount)
    {
        if (pCount <= 0) return "户口滋息，民物阜康。";
        return "户口滋息，增" + ApproxCountText(pCount) + "。";
    }

    /// <summary>流亡：「民多流亡，散者万余。」</summary>
    public static string ExileText(int pCount)
    {
        if (pCount <= 0) return "民多流亡，城邑为空。";
        return "民多流亡，散者" + ApproxCountText(pCount) + "。";
    }

    private static string Clean(string pValue, string pFallback)
    {
        if (string.IsNullOrEmpty(pValue)) return pFallback;
        return pValue.Trim();
    }
}
