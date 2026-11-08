using System;
using System.Collections.Generic;
using Chinese_Name.constants;

namespace Chinese_Name.debug;

/// <summary>
/// 原版世界播报的史官接管层：一条只管记账，一条只管显示。
///
///   1. Observe —— 挂在 WorldLogMessageExtensions.add 之后，把「有主之国」的播报登记进该王当前的本纪；
///   2. Render  —— 挂在 getFormatedText 之前，开关打开时把同一条播报的白话换成文言。
///
/// 为什么不读本地化文本：原版显示是 locale id 加替换器拼出来的白话，取它就得连带拖进
/// LocalizedTextManager 与整张资产表；这里只用 asset_id 与 special1..3 这些落盘字段，
/// 于是读档、换语言、模拟器推演读到的都是同一句文言。
///
/// 为什么战事胜负不在这里记：原版没有「某战获胜」的 asset，胜负早已由 KingdomWarPatch →
/// LineageLedger.RecordWarOutcome → ReignTitling.AddWarEvent 记成 kind=war 的文言。
/// 播报是事后公告，再记一遍就成了同一件事两行账，所以只做显示接管、不重记。
/// </summary>
internal static class ChronicleFeed
{
    /// <summary>灾异播报的 id 前缀：WorldLog.logDisaster 直接把 DisasterAsset.world_log 当 asset_id 用。</summary>
    private const string DisasterPrefix = "disaster_";

    /// <summary>
    /// asset_id → 编年 kind。表里没有的一律交还原版（返回 false）：
    /// 宁可漏记，也不把没读懂语义的播报硬塞进某一类。
    /// </summary>
    private static readonly Dictionary<string, string> KindMap = new Dictionary<string, string>
    {
        { "king_new", ReignEvent.ACCESSION },
        { "kingdom_royal_clan_new", ReignEvent.LAW },
        { "kingdom_royal_clan_changed", ReignEvent.LAW },
        { "kingdom_royal_clan_dead", ReignEvent.LAW },
        { "king_dead", ReignEvent.LAW },
        { "king_killed", ReignEvent.LAW },
        { "king_left", ReignEvent.LAW },
        { "king_fled_city", ReignEvent.LAW },
        { "king_fled_capital", ReignEvent.LAW },
        { "diplomacy_war_started", ReignEvent.WAR },
        { "diplomacy_war_ended", ReignEvent.DIPLOMACY },
        { "total_war_started", ReignEvent.DIPLOMACY },
        { "alliance_new", ReignEvent.DIPLOMACY },
        { "alliance_dissolved", ReignEvent.DIPLOMACY },
        { "log_city_revolted", ReignEvent.REVOLT },
        { "kingdom_fractured", ReignEvent.REVOLT },
        { "kingdom_shattered", ReignEvent.REVOLT },
        { "city_new", ReignEvent.BUILD },
        { "city_destroyed", ReignEvent.PEOPLE },
        { "kingdom_destroyed", ReignEvent.WAR },
        { "kingdom_new", ReignEvent.LAW }
    };

    /// <summary>
    /// 灾异 asset_id → 文言灾异名。原版这些条目多数没有 text_replacer，special1 是肇事者名字
    /// （远龙、妖巫之类）而非灾名，直接拼进句里会读成「某某为祸某某」，所以按 id 另给一句。
    /// </summary>
    private static readonly Dictionary<string, string> DisasterNames = new Dictionary<string, string>
    {
        { "disaster_tornado", "大风拔木" },
        { "disaster_meteorite", "陨石天降" },
        { "disaster_hellspawn", "群魔出" },
        { "disaster_earthquake", "地震" },
        { "disaster_greg_abominations", "异形出" },
        { "disaster_ice_ones", "冰族至" },
        { "disaster_sudden_snowman", "雪人骤现" },
        { "disaster_garden_surprise", "妖瓜出" },
        { "disaster_dragon_from_farlands", "远龙至" },
        { "disaster_bandits", "群盗起" },
        { "disaster_alien_invasion", "天外来客" },
        { "disaster_biomass", "妖物蔓生" },
        { "disaster_tumor", "肉瘤生" },
        { "disaster_heatwave", "大旱" },
        { "disaster_evil_mage", "妖巫出" },
        { "disaster_underground_necromancer", "地下尸巫出" },
        { "disaster_mad_thoughts", "狂疾行" }
    };

    /// <summary>灾异 asset_id → 文言灾名；未知的兜底「灾异」。</summary>
    internal static string DisasterName(string pAssetId)
    {
        if (string.IsNullOrEmpty(pAssetId)) return "灾异";
        string name;
        return DisasterNames.TryGetValue(pAssetId, out name) ? name : "灾异";
    }

    /// <summary>
    /// asset_id → kind。未识别的返回 false，调用方继续走原版。
    /// 灾异是前缀匹配：WorldLogLibrary 里它们是一族克隆资产，日后加了新灾，
    /// 只要还叫 disaster_* 就会自动归到 DISASTER，不必回来改表。
    /// </summary>
    internal static bool TryMapKind(string pAssetId, out string pKind)
    {
        pKind = string.Empty;
        if (string.IsNullOrEmpty(pAssetId)) return false;

        if (IsDisaster(pAssetId))
        {
            pKind = ReignEvent.DISASTER;
            return true;
        }

        string mapped;
        if (KindMap.TryGetValue(pAssetId, out mapped))
        {
            pKind = mapped;
            return true;
        }
        return false;
    }

    /// <summary>
    /// 采一条播报进账本；返回是否真的落了账。
    ///
    /// 取不到 king 的播报（外交、联盟、灾异）不入账：本纪是「某王在位时的事」，
    /// 没有在位者就没有挂载点。这类只由 Render 接管显示，不动数据。
    /// </summary>
    internal static bool Observe(WorldLogMessage pMessage)
    {
        if (pMessage == null) return false;

        Kingdom kingdom = pMessage.kingdom;
        if (kingdom == null) return false;

        string kind;
        if (!TryMapKind(pMessage.asset_id, out kind)) return false;

        int year = Date.getCurrentYear();
        string asset = pMessage.asset_id ?? string.Empty;

        // 只有即位要用账本判「复国 / 旁支入继」，其余播报不需要先取记录。
        ReignRecord record = null;
        if (kind == ReignEvent.ACCESSION) LineageLedger.TryGetReigningRecord(kingdom, out record);

        string text = Compose(pMessage, record);
        if (string.IsNullOrEmpty(text)) return false;

        // 即位另有正路：RecordAccession → ReignTitling.Grant 已写过 ACCESSION。
        // 这里只在账本缺这一笔时补，否则同一句「即位」会出现两行。
        if (kind == ReignEvent.ACCESSION && ChronicleEvents.HasEvent(kingdom, year, kind)) return false;

        // 死亡播报：removeKing() 已把 king 置空。优先挂到死亡作用域冻结的那一任
        // （身份确定，不看姓名）；没有作用域时退回消息身份键，最后才按死者名找最近一任。
        if (asset == "king_dead" || asset == "king_killed")
        {
            ReignRecord deceased = ChronicleDeath.Active ? ChronicleDeath.Record : null;
            if (deceased == null) TryDeceasedRecord(pMessage, out deceased);
            if (deceased != null)
                return ChronicleEvents.Register(deceased, year, kind, text);

            return ChronicleEvents.RegisterForDeceased(kingdom, pMessage.special2, year, kind, text);
        }

        // 国体事件：有活王挂当前王，无王也值得记，退账本最后一任。
        if (asset == "kingdom_royal_clan_dead" || asset == "kingdom_destroyed"
            || asset == "kingdom_fractured" || asset == "kingdom_shattered")
        {
            ReignRecord current;
            if (LineageLedger.TryGetReigningRecord(kingdom, out current))
                return ChronicleEvents.Register(current, year, kind, text);
            return ChronicleEvents.RegisterToLastRecord(kingdom, year, kind, text);
        }

        // 公族新建/更替发生在 setKing 内部，此时新王的记录还没建；先挂起，建好再落。
        if (asset == "kingdom_royal_clan_new" || asset == "kingdom_royal_clan_changed")
        {
            ReignRecord current;
            if (LineageLedger.TryGetReigningRecord(kingdom, out current))
                return ChronicleEvents.Register(current, year, kind, text);
            return ChronicleEvents.QueuePending(kingdom, year, kind, text);
        }

        return ChronicleEvents.Register(kingdom, year, kind, text);
    }

    /// <summary>
    /// 接管显示文本：仅当开关打开且该 asset 有文言模板时返回 true，pText 为整句。
    ///
    /// 这里刻意不查账本（也就不传 ReignRecord）：HistoryHud 会把读档前的旧播报重新排版，
    /// 若按「今天」的账本状态给旧行补「复国」「入继大统」，等于用后来事改写当年事。
    /// 年份也优先按消息自带的 timestamp 换算，理由同上。
    /// </summary>
    internal static bool Render(WorldLogMessage pMessage, out string pText)
    {
        pText = null;
        if (!LineageRules.CHRONICLE_TAKEOVER) return false;
        if (pMessage == null) return false;
        if (!TryMapKind(pMessage.asset_id, out _)) return false;

        int year = YearOf(pMessage);
        string sentence = Compose(pMessage, null);
        if (string.IsNullOrEmpty(sentence)) return false;

        pText = ChronicleEvents.YearText(year) + "，" + sentence;
        return true;
    }

    /// <summary>
    /// 播报年份：优先用消息自带的 timestamp 换算；timestamp 缺失（0）时才退回当前年。
    /// </summary>
    private static int YearOf(WorldLogMessage pMessage)
    {
        return pMessage.timestamp > 0 ? Date.getYear(pMessage.timestamp) : Date.getCurrentYear();
    }

    /// <summary>
    /// 按 asset_id 拼一句本纪体文言；返回空表示这一类暂不接管。
    ///
    /// 名字一律取自 special1..3 —— 它们是播报落盘时抄下的当时名字，
    /// 王国日后改名、君主日后换人，回放旧行也不会张冠李戴。
    /// pRecord 只有 Observe 会传（即位要写得位来路）；Render 传 null，见上面的理由。
    /// </summary>
    private static string Compose(WorldLogMessage pMessage, ReignRecord pRecord)
    {
        string asset = pMessage.asset_id ?? string.Empty;
        if (IsDisaster(asset)) return DisasterSentence(asset, pMessage);

        switch (asset)
        {
            case "king_new":
                return AccessionSentence(pMessage.special1, pMessage.special2, pRecord);

            case "kingdom_royal_clan_new":
                return ChronicleEvents.LawText(Nation(pMessage.special1) + "立" + Name(pMessage.special2, "新族") + "为公族");

            case "kingdom_royal_clan_changed":
                return ChronicleEvents.LawText(Nation(pMessage.special1)
                    + Name(pMessage.special3, "新族") + "代" + Name(pMessage.special2, "旧族") + "为公族");

            case "kingdom_royal_clan_dead":
                return ChronicleEvents.LawText(Nation(pMessage.special1) + Name(pMessage.special2, "宗室") + "绝嗣");

            case "king_dead":
            case "king_killed":
                return DeathSentence(pMessage);

            case "king_left":
                return ChronicleEvents.LawText(Throne(pMessage.special1, pMessage.special2) + "去位");

            case "king_fled_city":
                return ChronicleEvents.LawText(Throne(pMessage.special1, pMessage.special2)
                    + "出奔" + Name(pMessage.special3, "他邑"));

            case "king_fled_capital":
                return ChronicleEvents.LawText(Throne(pMessage.special1, pMessage.special2) + "出奔都城");

            case "diplomacy_war_started":
                return Nation(pMessage.special1) + "与" + Nation(pMessage.special2) + "构兵。";

            case "diplomacy_war_ended":
                // 这条播报只带战争名（s1），没有交战方，故用「某役罢」而不是「与某罢兵」。
                return Name(pMessage.special1, "战事") + "之役罢。";

            case "total_war_started":
                return Nation(pMessage.special1) + "尽起国中兵。";

            case "alliance_new":
                return Name(pMessage.special1, "诸侯") + "结盟。";

            case "alliance_dissolved":
                return Name(pMessage.special1, "诸侯") + "之盟散。";

            case "log_city_revolted":
                return ChronicleEvents.RevoltText(Name(pMessage.special1, "城") + "叛", string.Empty);

            case "kingdom_fractured":
                return ChronicleEvents.RevoltText(Nation(pMessage.special1) + "裂", "诸城自立");

            case "kingdom_shattered":
                return ChronicleEvents.RevoltText("王冠碎于" + Nation(pMessage.special1), "诸城分王");

            case "city_new":
                return ChronicleEvents.BuildText(pMessage.special1, 0);

            case "city_destroyed":
                // 战争胜负另有 war 通道；城毁记的是人事——城破则民散，故归 PEOPLE 而不归 WAR。
                return ChronicleEvents.PeopleText(Name(pMessage.special1, "城") + "陷，民散", 0);

            case "kingdom_destroyed":
                return Nation(pMessage.special1) + "亡。";

            case "kingdom_new":
                return ChronicleEvents.LawText(Nation(pMessage.special1) + "肇建社稷");
        }

        return string.Empty;
    }

    /// <summary>
    /// 死亡播报（Q47）：能唯一确定死者那一任时，直接用它冻结下来的终句
    /// （庙号 + 谥号王号 + 姓名、死亡城、享年都在里面）。
    ///
    /// 认定身份只走两条可靠途径，绝不按姓名硬补：
    ///   1. 消息上的 unit_id —— 死亡源头作用域补的死者 id；
    ///   2. 没有 unit_id（读档回放的老消息）时，按「王国 + 死亡年」找唯一一任。
    /// 零命中或多命中一律退回旧的朴素句。
    /// </summary>
    private static string DeathSentence(WorldLogMessage pMessage)
    {
        ReignRecord record;
        if (TryDeceasedRecord(pMessage, out record) && !string.IsNullOrEmpty(record.deathNarrative))
            return record.deathNarrative;

        bool killed = pMessage.asset_id == "king_killed";
#if !LEDGER_SIM
        UnityEngine.Debug.LogWarning("[CN_Chronicle] 死亡播报退回朴素句：asset=" + pMessage.asset_id
            + " kingdom=" + pMessage.kingdom_id + " unit=" + pMessage.unit_id
            + " year=" + YearOf(pMessage));
#endif
        return ChronicleEvents.LawText(Throne(pMessage.special1, pMessage.special2)
            + (killed ? "为" + Name(pMessage.special3, "乱兵") + "所弑" : "崩"));
    }

    /// <summary>按消息与账本定位死者的那一任；不能唯一确定时返回 false。</summary>
    internal static bool TryDeceasedRecord(WorldLogMessage pMessage, out ReignRecord pRecord)
    {
        pRecord = null;
        if (pMessage == null) return false;

        long kingdomId = pMessage.kingdom_id;
        if (kingdomId < 0L) return false;

        if (pMessage.unit_id >= 0L)
            return LineageLedger.TryGetRecordForActor(kingdomId, pMessage.unit_id, out pRecord);

        return LineageLedger.TryGetUniqueDeathRecord(kingdomId, YearOf(pMessage), out pRecord);
    }

    /// <summary>
    /// 即位：写得位来路，不只写「即位」。
    /// 复国（同一人二次在位）与旁支入继都不是正常父子相传，史书要交代清楚；
    /// 没有账本可查时退回最朴素的「即位」，不猜。
    /// </summary>
    private static string AccessionSentence(string pKingdom, string pKing, ReignRecord pRecord)
    {
        string act = "即位";
        if (pRecord != null)
        {
            if (pRecord.restored) act = "复国";
            else if (IsCollateral(pRecord.relation)) act = "入继大统";
        }
        return ChronicleEvents.LawText(Throne(pKingdom, pKing) + act);
    }

    /// <summary>
    /// 灾异：按 id 取文言灾名；带城名的接「于某城」。
    /// 不认识的 disaster_* 给「灾异」兜底——宁可含糊，也不把英文标识符漏到玩家眼前。
    /// </summary>
    private static string DisasterSentence(string pAssetId, WorldLogMessage pMessage)
    {
        string disaster;
        if (!DisasterNames.TryGetValue(pAssetId, out disaster)) disaster = "灾异";

        string city = Name(pMessage.special2, string.Empty);
        if (city.Length > 0) disaster += "于" + city;

        return ChronicleEvents.DisasterText(disaster, string.Empty);
    }

    /// <summary>
    /// 「某王某某」：国名后加王号。国名为空时只写王号，不硬凑一个国名。
    /// </summary>
    private static string Throne(string pKingdom, string pKing)
    {
        string kingdom = Name(pKingdom, string.Empty);
        string king = Name(pKing, "其君");
        return kingdom.Length == 0 ? "王" + king : kingdom + "王" + king;
    }

    /// <summary>
    /// 国名后接「国」；名字本身已带「国」就不重复（命名模组可能生成「大秦」「秦国」两路）。
    /// </summary>
    private static string Nation(string pName)
    {
        string name = Name(pName, "其国");
        return name.EndsWith("国", StringComparison.Ordinal) ? name : name + "国";
    }

    /// <summary>取播报里的名字：空则用兜底词，避免句子里留出空洞。</summary>
    private static string Name(string pValue, string pFallback)
    {
        if (string.IsNullOrEmpty(pValue)) return pFallback;
        string trimmed = pValue.Trim();
        return trimmed.Length == 0 ? pFallback : trimmed;
    }

    /// <summary>
    /// 旁支入继：侄、甥、族、从、堂、表这几路都不是父子直传，与 ReignTitling 取庙号的判据一致。
    /// </summary>
    private static bool IsCollateral(string pRelation)
    {
        if (string.IsNullOrEmpty(pRelation)) return false;
        return pRelation.IndexOf('侄') >= 0
            || pRelation.IndexOf('甥') >= 0
            || pRelation.IndexOf('族') >= 0
            || pRelation.IndexOf('从') >= 0
            || pRelation.IndexOf('堂') >= 0
            || pRelation.IndexOf('表') >= 0;
    }

    private static bool IsDisaster(string pAssetId)
    {
        return !string.IsNullOrEmpty(pAssetId)
            && pAssetId.StartsWith(DisasterPrefix, StringComparison.Ordinal);
    }
}
