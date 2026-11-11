#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>工作包 B：原版播报接管（映射 / 去重 / 无国不抛 / 开关）。</summary>
    private static IEnumerable<(string Name, Action<string> Run)> ChronicleFeedCases()
    {
        yield return ("工作包B：播报 asset 映射到编年七类", FeedMapping);
        yield return ("工作包B：有主播报登记进当前本纪", FeedLedger);
        yield return ("工作包B：无主播报不入账、不抛异常", FeedWithoutKingdom);
        yield return ("工作包B：同一条播报重复投递只记一条", FeedDuplicate);
        yield return ("工作包B：开关关闭不接管、打开后出文言整句", FeedRenderSwitch);
        yield return ("工作包B：即位文本按账本写复国与入继大统", FeedAccessionFlags);
        yield return ("D94：活着的王优先于陈旧 data.kingID", FeedLiveKingWins);
        yield return ("D94：王崩挂到死者那一任，不挂新王", FeedDeathRecord);
        yield return ("D107：死亡作用域优先于消息里的凶手 unit_id", FeedDeathScopeWins);
        yield return ("D94：空位不记个人事件，国体事件退最后一任", FeedInterregnum);
        yield return ("D94：即位瞬间的公族播报先挂起后落账", FeedPendingClan);
        yield return ("D94：换世界期间拒绝写入", FeedWorldChangeGate);
    }

    /// <summary>映射表逐条核对：表里有的进对应类，表里没有的交还原版。</summary>
    private static void FeedMapping(string folder)
    {
        var expected = new (string Asset, string Kind)[]
        {
            ("king_new", ReignEvent.ACCESSION),
            ("kingdom_royal_clan_new", ReignEvent.LAW),
            ("kingdom_royal_clan_changed", ReignEvent.LAW),
            ("kingdom_royal_clan_dead", ReignEvent.LAW),
            ("king_dead", ReignEvent.LAW),
            ("king_killed", ReignEvent.LAW),
            ("king_left", ReignEvent.LAW),
            ("king_fled_city", ReignEvent.LAW),
            ("king_fled_capital", ReignEvent.LAW),
            ("diplomacy_war_started", ReignEvent.WAR),
            ("diplomacy_war_ended", ReignEvent.DIPLOMACY),
            ("total_war_started", ReignEvent.DIPLOMACY),
            ("alliance_new", ReignEvent.DIPLOMACY),
            ("alliance_dissolved", ReignEvent.DIPLOMACY),
            ("log_city_revolted", ReignEvent.REVOLT),
            ("kingdom_fractured", ReignEvent.REVOLT),
            ("kingdom_shattered", ReignEvent.REVOLT),
            ("city_new", ReignEvent.BUILD),
            ("city_destroyed", ReignEvent.PEOPLE),
            ("kingdom_destroyed", ReignEvent.WAR),
            ("kingdom_new", ReignEvent.LAW),
            ("disaster_earthquake", ReignEvent.DISASTER),
            ("disaster_dragon_from_farlands", ReignEvent.DISASTER)
        };

        foreach ((string asset, string kind) in expected)
        {
            string actual;
            Check(ChronicleFeed.TryMapKind(asset, out actual), "应识别播报：" + asset);
            Equal(kind, actual, "播报 " + asset + " 的 kind");
        }

        // 未映射的继续走原版：宠臣、自测标记、空 id。
        foreach (string asset in new[] { "favorite_dead", "favorite_killed", "auto_tester", string.Empty })
        {
            string ignored;
            Check(!ChronicleFeed.TryMapKind(asset, out ignored), "不应接管播报：" + asset);
        }
    }

    /// <summary>有主之国：播报按 kind 与文言挂进该王当前本纪，年份取当时。</summary>
    private static void FeedLedger(string folder)
    {
        Kingdom kingdom = FeedKingdom(301, 3011, "西羌", "姜小白");
        List<ReignEvent> events = FeedEvents(301);
        Equal(1, events.Count, "即位已由 RecordAccession 记成一条");

        Check(ChronicleFeed.Observe(FeedMessage("city_new", kingdom, "长安")), "筑城播报应入账");
        Check(ChronicleFeed.Observe(FeedMessage("kingdom_royal_clan_new", kingdom, "西羌", "赵氏")), "王族新建应入账");
        Check(ChronicleFeed.Observe(FeedMessage("log_city_revolted", kingdom, "长安", "西羌")), "城叛应入账");
        Check(ChronicleFeed.Observe(FeedMessage("city_destroyed", kingdom, "长安")), "城毁应入账");
        Check(ChronicleFeed.Observe(FeedMessage("kingdom_fractured", kingdom, "西羌")), "割据应入账");

        // 王崩时 removeKing() 已把 king 置空；按死者名挂到最后一任。
        kingdom.king = null;
        Check(ChronicleFeed.Observe(FeedMessage("king_dead", kingdom, "西羌", "姜小白")), "王崩应入账");

        Equal(7, events.Count, "即位一条 + 播报六条");
        Equal(250, events[1].year, "年份取事件发生当年");
        Equal(ReignEvent.BUILD, events[1].kind, "筑城的 kind");
        OneOf(events[1].text, "筑新城的文言带国家",
            "西羌筑新城长安。", "西羌筑长安城。", "西羌作新城长安。");
        Equal("筑新城桂阳。", ChronicleEvents.BuildText("桂阳城", 0), "新城名已带城时不重复");
        Equal(ReignEvent.LAW, events[2].kind, "王族新建的 kind");
        OneOf(events[2].text, "王族新建的文言",
            "西羌立赵氏为公族。", "西羌定赵氏为公族。", "西羌以赵氏为公族。");
        Equal(ReignEvent.REVOLT, events[3].kind, "城叛的 kind");
        OneOf(events[3].text, "城叛的文言带国家",
            "西羌长安叛。", "西羌长安叛，据城自守。", "西羌长安不奉朝命。");
        Equal(ReignEvent.PEOPLE, events[4].kind, "城毁归人事");
        Equal("西羌长安陷，民散。", events[4].text, "城毁的文言带国家");
        Equal(ReignEvent.REVOLT, events[5].kind, "割据的 kind");
        OneOf(events[5].text, "割据的文言",
            "西羌裂，强藩自立。", "西羌内叛，强藩自立。", "西羌诸城叛，强藩各自立。");
        Equal(ReignEvent.LAW, events[6].kind, "王崩的 kind");
        Equal("西羌王姜小白崩。", events[6].text, "王崩的文言");
    }

    /// <summary>取不到 kingdom 的播报（外交、灾异）不入账；空播报与已灭之国也不抛异常。</summary>
    private static void FeedWithoutKingdom(string folder)
    {
        Kingdom kingdom = FeedKingdom(303, 3031, "北狄");
        List<ReignEvent> events = FeedEvents(303);
        int before = events.Count;

        Check(!ChronicleFeed.Observe(FeedMessage("diplomacy_war_started", null, "北狄", "南蛮")), "宣战播报没有 kingdom，不入账");
        Check(!ChronicleFeed.Observe(FeedMessage("disaster_earthquake", null, null, "长安")), "灾异播报没有 kingdom，不入账");

        WorldLogMessage orphan = FeedMessage("king_new", null, "西羌", "姜小白");
        orphan.kingdom_id = 987654L;
        Check(!ChronicleFeed.Observe(orphan), "王国已不在世上，不入账");
        Check(!ChronicleFeed.Observe(null), "空播报返回 false");

        Equal(before, events.Count, "账本不应多出事件");
        Equal(0, ModClass.Warnings.Count, "不应写警告");
    }

    /// <summary>同一条播报（含同文不同实例）只记一笔：去重键是 年份 + kind + 前八字。</summary>
    private static void FeedDuplicate(string folder)
    {
        Kingdom kingdom = FeedKingdom(302, 3021, "南蛮");
        WorldLogMessage message = FeedMessage("city_new", kingdom, "番禺");

        Check(ChronicleFeed.Observe(message), "首次投递应入账");
        Check(!ChronicleFeed.Observe(message), "同一实例重复投递应去重");
        Check(!ChronicleFeed.Observe(FeedMessage("city_new", kingdom, "番禺")), "同文不同实例也应去重");

        Equal(2, FeedEvents(302).Count, "即位一条 + 筑城一条");
    }

    /// <summary>开关只在编年层读：关着不接管，打开后出「年号，事。」的整句，未映射仍走原版。</summary>
    private static void FeedRenderSwitch(string folder)
    {
        Kingdom kingdom = FeedKingdom(304, 3041, "西羌");
        WorldLogMessage message = FeedMessage("city_new", kingdom, "长安");
        message.timestamp = 240 * 60; // Date.getYear：六十刻一年 → 241 年

        string text;
        Check(!ChronicleFeed.Render(message, out text), "开关关闭时不应接管");
        Check(text == null, "未接管时 pText 为 null");

        bool previous = LineageRules.CHRONICLE_TAKEOVER;
        try
        {
            LineageRules.CHRONICLE_TAKEOVER = true;

            Check(ChronicleFeed.Render(message, out text), "开关打开后应接管");
            OneOf(text, "文言整句",
                ChronicleEvents.YearText(241) + "，西羌筑新城长安。",
                ChronicleEvents.YearText(241) + "，西羌筑长安城。",
                ChronicleEvents.YearText(241) + "，西羌作新城长安。");
            Check(text.StartsWith(ChronicleEvents.YearText(241) + "，", StringComparison.Ordinal)
                && text.EndsWith("。", StringComparison.Ordinal), "应以年号起句、以句号收尾：" + text);

            Check(ChronicleFeed.Render(FeedMessage("diplomacy_war_started", null, "西羌", "南蛮"), out text), "无主文言也应接管显示");
            OneOf(text, "宣战的文言",
                ChronicleEvents.YearText(250) + "，西羌与南蛮构兵。",
                ChronicleEvents.YearText(250) + "，西羌与南蛮交兵，边境绎骚。",
                ChronicleEvents.YearText(250) + "，西羌与南蛮构怨，遂动干戈。");

            Check(!ChronicleFeed.Render(FeedMessage("favorite_dead", kingdom, "某人"), out text), "未映射播报即使开着开关也不接管");
        }
        finally
        {
            LineageRules.CHRONICLE_TAKEOVER = previous;
        }
    }

    /// <summary>即位不写死「即位」：账本记着复国或旁支入继时，文本要写出得位来路。</summary>
    private static void FeedAccessionFlags(string folder)
    {
        Kingdom restored = FeedKingdom(305, 3051, "西羌");
        KingdomLedger restoredLedger = FeedLedgerOf(305);
        restoredLedger.records.Add(new ReignRecord { year = 250, toId = 3052L, toName = "姜小白", restored = true });
        restored.data.kingID = 3052L;
        Actor restoredKing = Make(3052L, "姜小白", age: 30);
        World.world.units.Add(restoredKing);
        restored.king = restoredKing;

        Check(ChronicleFeed.Observe(FeedMessage("king_new", restored, "西羌", "姜小白")), "复国即位应入账");
        ReignRecord restoredRecord = restoredLedger.records[restoredLedger.records.Count - 1];
        Equal(1, restoredRecord.events.Count, "本纪只应有即位一条");
        Equal(ReignEvent.ACCESSION, restoredRecord.events[0].kind, "复国即位的 kind");
        Equal("姜小白复国，即西羌王位。", restoredRecord.events[0].text, "复国文本");

        Kingdom collateral = FeedKingdom(306, 3061, "北狄");
        KingdomLedger collateralLedger = FeedLedgerOf(306);
        collateralLedger.records.Add(new ReignRecord { year = 250, toId = 3062L, toName = "赫连勃勃", relation = "侄孙" });
        collateral.data.kingID = 3062L;
        Actor collateralKing = Make(3062L, "赫连勃勃", age: 30);
        World.world.units.Add(collateralKing);
        collateral.king = collateralKing;

        Check(ChronicleFeed.Observe(FeedMessage("king_new", collateral, "北狄", "赫连勃勃")), "旁支即位应入账");
        ReignRecord collateralRecord = collateralLedger.records[collateralLedger.records.Count - 1];
        Equal(1, collateralRecord.events.Count, "本纪只应有即位一条");
        Equal("赫连勃勃入继大统，即北狄王位。", collateralRecord.events[0].text, "旁支入继文本");
    }

    /// <summary>活着的王优先于 data.kingID；新王即位后 data.kingID 仍指旧王也不得误挂。</summary>
    private static void FeedLiveKingWins(string folder)
    {
        Kingdom kingdom = FeedKingdom(310, 3101, "西羌", "旧王");
        KingdomLedger ledger = FeedLedgerOf(310);
        int old_count = ledger.records[0].events.Count;

        Actor newKing = Make(3102L, "新王", age: 30);
        World.world.units.Add(newKing);
        LineageLedger.RecordAccession(kingdom, 3101L, "旧王", newKing, false);
        kingdom.king = newKing;          // data.kingID 仍是 3101，故意不动

        Check(ChronicleFeed.Observe(FeedMessage("city_new", kingdom, "长安")),
            "living king still receives the broadcast");
        ReignRecord current = ledger.records[ledger.records.Count - 1];
        Equal(2, current.events.Count, "new king gets accession plus city");
        Equal(old_count, ledger.records[0].events.Count, "old king's record is untouched");
    }

    /// <summary>老王退位后死：死亡播报按 special2 倒序找同名记录，不挂到新王头上。</summary>
    private static void FeedDeathRecord(string folder)
    {
        Kingdom kingdom = FeedKingdom(311, 3111, "西羌", "甲王");
        KingdomLedger ledger = FeedLedgerOf(311);

        Actor newKing = Make(3112L, "乙王", age: 30);
        World.world.units.Add(newKing);
        LineageLedger.RecordAccession(kingdom, 3111L, "甲王", newKing, false);
        kingdom.king = newKing;

        Check(ChronicleFeed.Observe(FeedMessage("king_killed", kingdom, "西羌", "甲王", "刺客")),
            "death of the former king still registers");
        Equal(2, ledger.records[0].events.Count, "old king's record gets the death");
        Equal(1, ledger.records[ledger.records.Count - 1].events.Count, "new king's record stays untouched");
    }

    /// <summary>
    /// D107：原版 add() 内先 getFormatedText、后补死者 unit_id；此刻作用域里的冻结记录
    /// 才是唯一事实源，不能拿消息上的凶手 id 去找死者。
    /// </summary>
    private static void FeedDeathScopeWins(string folder)
    {
        bool previous = LineageRules.CHRONICLE_TAKEOVER;
        try
        {
            LineageRules.CHRONICLE_TAKEOVER = true;
            Kingdom kingdom = FeedKingdom(320, 3201, "西羌", "甲王");
            KingdomLedger ledger = FeedLedgerOf(320);
            ReignRecord record = ledger.records[0];
            Actor king = World.world.units.get(3201);
            Actor killer = Make(3202, "刺客", age: 30);
            World.world.units.Add(killer);

            king.Alive = false; // logKingDead runs only after death confirmation
            ChronicleDeath.Begin(kingdom, king,
                new DeathFact { cause = ChronicleText.DeathCauseSlain, force = "西羌", killer = "刺客" });
            try
            {
                Check(!string.IsNullOrEmpty(record.deathNarrative), "死亡事实在 add 之前已冻结");
                WorldLogMessage message = FeedMessage("king_killed", kingdom, "西羌", "甲王", "刺客");
                message.unit_id = killer.data.id; // add() 后置补死者 id 之前的状态

                string text;
                Check(ChronicleFeed.Render(message, out text), "死亡播报由文言接管");
                Check(text.EndsWith(record.deathNarrative, StringComparison.Ordinal),
                    "作用域冻结句优先于凶手 unit_id：" + text);
            }
            finally
            {
                ChronicleDeath.End();
            }
        }
        finally
        {
            LineageRules.CHRONICLE_TAKEOVER = previous;
        }
    }

    /// <summary>空位期间个人事件不记；国体事件退最后一任，不因空位丢失。</summary>
    private static void FeedInterregnum(string folder)
    {
        Kingdom kingdom = FeedKingdom(312, 3121, "西羌", "甲王");
        KingdomLedger ledger = FeedLedgerOf(312);
        ReignRecord record = ledger.records[ledger.records.Count - 1];
        kingdom.king = null;

        Check(!ChronicleFeed.Observe(FeedMessage("city_new", kingdom, "长安")),
            "personal event is refused during interregnum");
        Equal(1, record.events.Count, "refused personal event does not touch the ledger");

        Check(ChronicleFeed.Observe(FeedMessage("kingdom_destroyed", kingdom, "西羌")),
            "kingdom-level event falls back to the last record");
        Equal(2, record.events.Count, "kingdom-level event is recorded");
        Equal("西羌亡。", record.events[1].text, "kingdom destruction text");
    }

    /// <summary>setKing 内部先写公族播报、后建记录：先挂起，RecordAccession 之后落到新王。</summary>
    private static void FeedPendingClan(string folder)
    {
        Kingdom kingdom = MakeKingdom(313);
        kingdom.name = "西羌";
        Actor newKing = Make(3131L, "新王", age: 30);
        World.world.units.Add(newKing);
        kingdom.king = newKing;
        World.world.kingdoms.Add(kingdom);

        Check(ChronicleFeed.Observe(FeedMessage("kingdom_royal_clan_new", kingdom, "西羌", "赵氏")),
            "clan broadcast is queued while the record does not exist yet");

        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, newKing, false);
        ChronicleEvents.FlushPending(kingdom);

        KingdomLedger ledger = FeedLedgerOf(313);
        ReignRecord record = ledger.records[ledger.records.Count - 1];
        Equal(2, record.events.Count, "accession plus queued clan event");
        OneOf(record.events[1].text, "queued clan text lands on the new reign",
            "西羌立赵氏为公族。", "西羌定赵氏为公族。", "西羌以赵氏为公族。");
    }

    /// <summary>换世界期间所有写入都被拒绝，FinishWorldChange 后恢复。</summary>
    private static void FeedWorldChangeGate(string folder)
    {
        Kingdom kingdom = FeedKingdom(314, 3141, "西羌", "甲王");
        KingdomLedger ledger = FeedLedgerOf(314);
        ReignRecord record = ledger.records[ledger.records.Count - 1];
        int before = record.events.Count;

        LineageLedger.BeginWorldChange();
        Check(!ChronicleFeed.Observe(FeedMessage("city_new", kingdom, "长安")),
            "write is refused while world change is active");
        Equal(before, record.events.Count, "ledger is untouched during world change");

        LineageLedger.FinishWorldChange();
        Check(ChronicleFeed.Observe(FeedMessage("city_new", kingdom, "长安")),
            "write is restored after world change");
        Equal(before + 1, record.events.Count, "post-change event is recorded");
    }

    /// <summary>造一个有主之国的账本：先记首任即位，再把 kingID 指向他（RecordAccession 不写 kingID）。</summary>
    private static Kingdom FeedKingdom(long pKingdomId, long pKingId, string pName,
                                       string pKingName = "在位者")
    {
        Kingdom kingdom = MakeKingdom(pKingdomId);
        kingdom.name = pName;
        Actor king = Make(pKingId, pKingName, age: 40);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
        kingdom.data.kingID = pKingId;
        kingdom.king = king;
        World.world.kingdoms.Add(kingdom);
        return kingdom;
    }

    private static List<ReignEvent> FeedEvents(long pKingdomId)
    {
        KingdomLedger ledger = FeedLedgerOf(pKingdomId);
        return ledger.records[ledger.records.Count - 1].events;
    }

    private static KingdomLedger FeedLedgerOf(long pKingdomId)
    {
        KingdomLedger ledger;
        if (!LineageLedger.TryGet(pKingdomId, out ledger))
        {
            throw new InvalidOperationException("账本缺失：" + pKingdomId);
        }
        return ledger;
    }

    /// <summary>伪造一条播报；kingdom 传 null 即模拟「不设 kingdom 字段」的全局播报。</summary>
    private static WorldLogMessage FeedMessage(string pAssetId, Kingdom pKingdom,
        string pSpecial1 = null, string pSpecial2 = null, string pSpecial3 = null)
    {
        WorldLogMessage message = new WorldLogMessage(pAssetId, pSpecial1, pSpecial2, pSpecial3);
        if (pKingdom != null) message.kingdom = pKingdom;
        return message;
    }
}
#endif
