#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// Q47：死亡事实在源头冻结、正式称谓与稳定句式、账本身份键、v8 迁移。
    /// 这些用例链接的是生产账本源码，不需要开游戏。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> DeathCases()
    {
        yield return ("Q47：死亡时冻结年/享年/城/死因并定谥", DeathFreezeFacts);
        yield return ("Q47：重复冻结同一任不改写事实", DeathFreezeIsIdempotent);
        yield return ("Q47：死亡已定谥后 Grant 不覆盖", DeathGrantKeepsFinalized);
        yield return ("Q47：退位未死的旧君仍由 Grant 定谥", DeathAbdicatedStillTitled);
        yield return ("Q47：死亡播报按 actor id 挂到确定的死者", DeathMessageIdentity);
        yield return ("Q47：同名不同 actor 不串账", DeathSameNameDifferentActor);
        yield return ("Q47：没有 actor id 时零/多命中都不模糊绑定", DeathNoFuzzyBinding);
        yield return ("Q47：国号后来变化不改写冻结文本", DeathTextIgnoresLaterState);
        yield return ("Q47：缺城缺年龄不编事实", DeathMissingFacts);
        yield return ("Q47：稳定句式跨序列化重开不变", DeathSentenceStableAcrossReload);
        yield return ("Q47：v7 旧档缺死亡字段按哨兵读入", DeathLegacyDefaults);
    }

    /// <summary>造一个有主之国：首任即位 + 在位快照。</summary>
    private static (Kingdom Kingdom, Actor King, ReignRecord Record) DeathKingdom(long pKingdomId, long pKingId,
        string pKingdomName, string pKingName, int pAge)
    {
        Kingdom kingdom = MakeKingdom(pKingdomId);
        kingdom.name = pKingdomName;
        Actor king = Make(pKingId, pKingName, age: pAge);
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
        kingdom.data.kingID = pKingId;
        kingdom.king = king;
        World.world.kingdoms.Add(kingdom);

        KingdomLedger ledger;
        Check(LineageLedger.TryGet(pKingdomId, out ledger), "ledger must exist");
        return (kingdom, king, ledger.records[ledger.records.Count - 1]);
    }

    private static void DeathFreezeFacts(string folder)
    {
        (Kingdom kingdom, Actor king, ReignRecord record) = DeathKingdom(401, 4011, "西羌", "姜小白", 59);
        king.city = new City { name = "洛邑" };

        Equal(-1L, record.deathActorId, "death is not recorded before the freeze");
        Equal(-1, record.deathYear, "death year starts at the sentinel");
        Check(!record.posthumousFinalized, "posthumous is not finalized before death");

        ReignRecord frozen = LineageLedger.FreezeDeath(kingdom, king, ChronicleText.DeathCauseNatural);
        Check(ReferenceEquals(record, frozen), "freeze returns the reigning record");

        Equal(4011L, record.deathActorId, "death actor id frozen");
        Equal(250, record.deathYear, "death year frozen at the current year");
        Equal(59, record.deathAge, "age of death frozen");
        Equal("洛邑", record.deathCity, "death city frozen");
        Equal(ChronicleText.DeathCauseNatural, record.deathCause, "cause frozen");
        Check(record.posthumousFinalized, "posthumous finalized at death");
        Check(!string.IsNullOrEmpty(record.posthumous), "posthumous name granted at death");
        Check(!string.IsNullOrEmpty(record.posthumousReason), "posthumous reason kept with the name");
        Check(!string.IsNullOrEmpty(record.temple), "temple name granted at death");

        string text = record.deathNarrative;
        Check(!string.IsNullOrEmpty(text), "death sentence written at freeze time");
        Check(text.EndsWith("。", StringComparison.Ordinal), "death sentence ends with a full stop: " + text);
        Check(text.Contains("洛邑"), "death sentence carries the death city: " + text);
        Check(text.Contains("五十九"), "death sentence carries the age: " + text);
        Check(text.Contains("姜小白"), "death sentence carries the recorded name: " + text);
        Check(!string.IsNullOrEmpty(record.temple) && text.Contains(record.temple),
            "death sentence starts from the temple name: " + text);
        Check(!string.IsNullOrEmpty(record.Regnal) && text.Contains(record.Regnal),
            "death sentence carries the posthumous royal title: " + text);
        Check(text.Contains("崩"), "natural death reads as 崩: " + text);
        Check(!text.Contains("遇弑"), "natural death is not written as regicide: " + text);

        // 谱系节点也应在销毁前留下死亡年。
        KinNode node = Node(4011);
        Check(!node.alive, "frozen node is marked dead");
        Equal(250, node.deathYear, "frozen node keeps the death year");
    }

    private static void DeathFreezeIsIdempotent(string folder)
    {
        (Kingdom kingdom, Actor king, ReignRecord record) = DeathKingdom(402, 4021, "西羌", "甲王", 40);
        king.city = new City { name = "长安" };
        LineageLedger.FreezeDeath(kingdom, king, ChronicleText.DeathCauseNatural);

        string posthumous = record.posthumous;
        string narrative = record.deathNarrative;
        int year = record.deathYear;
        int age = record.deathAge;

        // 第二次进入（重复回调、读档回放）不得改写任何事实。
        king.Age = 77;
        king.city = new City { name = "别的城" };
        LineageLedger.FreezeDeath(kingdom, king, ChronicleText.DeathCauseKilled);

        Equal(year, record.deathYear, "second freeze keeps the death year");
        Equal(age, record.deathAge, "second freeze keeps the age");
        Equal("长安", record.deathCity, "second freeze keeps the city");
        Equal(posthumous, record.posthumous, "second freeze keeps the posthumous name");
        Equal(narrative, record.deathNarrative, "second freeze keeps the sentence");
        Equal(ChronicleText.DeathCauseNatural, record.deathCause, "second freeze keeps the cause");
    }

    private static void DeathGrantKeepsFinalized(string folder)
    {
        (Kingdom kingdom, Actor king, ReignRecord record) = DeathKingdom(403, 4031, "西羌", "甲王", 52);
        king.city = new City { name = "洛邑" };
        LineageLedger.FreezeDeath(kingdom, king, ChronicleText.DeathCauseKilled);

        string posthumous = record.posthumous;
        string reason = record.posthumousReason;
        string temple = record.temple;
        string narrative = record.deathNarrative;
        int events = record.events.Count;

        Actor heir = Make(4032, "乙王", father: 4031, age: 20);
        World.world.units.Add(heir);
        LineageLedger.RecordAccession(kingdom, 4031L, "甲王", heir, false);
        kingdom.king = heir;

        Equal(posthumous, record.posthumous, "Grant must not overwrite the finalized posthumous name");
        Equal(reason, record.posthumousReason, "Grant must not overwrite the finalized reason");
        Equal(temple, record.temple, "Grant must not reassign the temple name");
        Equal(narrative, record.deathNarrative, "Grant must not rewrite the death sentence");
        Check(record.posthumousFinalized, "finalized flag survives the handover");
        Equal(events, record.events.Count, "Grant adds no extra events to a finalized death");
        Check(!string.IsNullOrEmpty(heir.getName() ?? string.Empty), "heir record created");
    }

    private static void DeathAbdicatedStillTitled(string folder)
    {
        (Kingdom kingdom, Actor oldKing, ReignRecord oldRecord) = DeathKingdom(404, 4041, "西羌", "甲王", 61);
        Actor heir = Make(4042, "乙王", father: 4041, age: 25);
        World.world.units.Add(heir);

        LineageLedger.RecordAccession(kingdom, 4041L, "甲王", heir, false);
        kingdom.king = heir;

        Check(!oldRecord.posthumousFinalized, "abdication is not a finalized death");
        Check(!string.IsNullOrEmpty(oldRecord.posthumous), "abdication still gets a posthumous name");
        Equal(-1L, oldRecord.deathActorId, "abdication leaves no death actor");
        Equal(-1, oldRecord.deathYear, "abdication leaves no death year");
    }

    private static void DeathMessageIdentity(string folder)
    {
        (Kingdom kingdom, Actor king, ReignRecord record) = DeathKingdom(405, 4051, "西羌", "甲王", 47);
        king.city = new City { name = "洛邑" };
        LineageLedger.FreezeDeath(kingdom, king, ChronicleText.DeathCauseKilled);
        kingdom.king = null;      // removeKing() 已发生

        string narrative = record.deathNarrative;
        int before = record.events.Count;

        WorldLogMessage message = new WorldLogMessage("king_killed", "西羌", "甲王", "刺客");
        message.kingdom = kingdom;
        message.unit_id = 4051L;
        Check(ChronicleFeed.Observe(message), "death broadcast lands in the ledger");

        Equal(before + 1, record.events.Count, "one chronicle entry for the death");
        Equal(narrative, record.events[record.events.Count - 1].text, "ledger text is the frozen sentence");

        bool previous = LineageRules.CHRONICLE_TAKEOVER;
        try
        {
            LineageRules.CHRONICLE_TAKEOVER = true;
            string rendered;
            Check(ChronicleFeed.Render(message, out rendered), "death broadcast is taken over");
            Check(rendered.EndsWith(narrative, StringComparison.Ordinal),
                "HUD text uses the same sentence: " + rendered);
        }
        finally
        {
            LineageRules.CHRONICLE_TAKEOVER = previous;
        }

        // 本纪导出与播报必须是同一句：导出读的是账本事件文本，不允许另算一遍。
        KingdomLedger ledger;
        Check(LineageLedger.TryGet(405, out ledger), "ledger exists for export");
        string exported = ChronicleExport.BuildPlainText(ledger);
        Check(exported.Contains(narrative), "exported chronicle carries the same death sentence");
        Check(!exported.Contains("为刺客所弑"), "export must not fall back to the plain murder sentence");
    }

    private static void DeathSameNameDifferentActor(string folder)
    {
        (Kingdom kingdom, Actor first, ReignRecord firstRecord) = DeathKingdom(406, 4061, "西羌", "同名王", 40);
        first.city = new City { name = "长安" };
        LineageLedger.FreezeDeath(kingdom, first, ChronicleText.DeathCauseNatural);

        Actor second = Make(4062, "同名王", age: 45);
        World.world.units.Add(second);
        LineageLedger.RecordAccession(kingdom, 4061L, "同名王", second, false);
        kingdom.king = second;
        second.city = new City { name = "洛阳" };
        LineageLedger.FreezeDeath(kingdom, second, ChronicleText.DeathCauseKilled);

        KingdomLedger ledger;
        LineageLedger.TryGet(406, out ledger);
        ReignRecord secondRecord = ledger.records[ledger.records.Count - 1];
        string secondText = secondRecord.deathNarrative;
        int firstEvents = firstRecord.events.Count;

        // 消息只带死者 id：必须落到第二任，且用第二任的句子。
        WorldLogMessage message = new WorldLogMessage("king_killed", "西羌", "同名王", "刺客");
        message.kingdom = kingdom;
        message.unit_id = 4062L;
        kingdom.king = null;
        Check(ChronicleFeed.Observe(message), "broadcast with the victim id is recorded");
        Equal(firstEvents, firstRecord.events.Count, "the earlier same-name king is untouched");
        Equal(secondText, secondRecord.events[secondRecord.events.Count - 1].text,
            "the later same-name king gets his own sentence");
    }

    private static void DeathNoFuzzyBinding(string folder)
    {
        (Kingdom kingdom, Actor first, ReignRecord firstRecord) = DeathKingdom(407, 4071, "西羌", "同名王", 40);
        LineageLedger.FreezeDeath(kingdom, first, ChronicleText.DeathCauseNatural);

        Actor second = Make(4072, "同名王", age: 45);
        World.world.units.Add(second);
        LineageLedger.RecordAccession(kingdom, 4071L, "同名王", second, false);
        kingdom.king = second;
        LineageLedger.FreezeDeath(kingdom, second, ChronicleText.DeathCauseNatural);

        KingdomLedger ledger;
        LineageLedger.TryGet(407, out ledger);
        ReignRecord secondRecord = ledger.records[ledger.records.Count - 1];

        kingdom.king = null;
        WorldLogMessage message = new WorldLogMessage("king_dead", "西羌", "同名王");
        message.kingdom = kingdom;      // 故意不填 unit_id

        ReignRecord ambiguous;
        Check(!ChronicleFeed.TryDeceasedRecord(message, out ambiguous), "two deaths in one year must stay ambiguous");

        // 不能唯一确定时不写任何一任的冻结句；落账文本退回朴素句。
        Check(ChronicleFeed.Observe(message), "broadcast still recorded through the name fallback");
        Equal("西羌王同名王崩。", secondRecord.events[secondRecord.events.Count - 1].text,
            "ambiguous broadcast falls back to the plain sentence");
        Equal(1, firstRecord.events.Count, "the first same-name record keeps only its accession");
        Check(firstRecord.events[0].text != firstRecord.deathNarrative,
            "frozen sentence is never reused for an ambiguous broadcast");
    }

    private static void DeathTextIgnoresLaterState(string folder)
    {
        (Kingdom kingdom, Actor king, ReignRecord record) = DeathKingdom(408, 4081, "西羌", "甲王", 33);
        king.city = new City { name = "洛邑" };
        LineageLedger.FreezeDeath(kingdom, king, ChronicleText.DeathCauseNatural);
        string frozen = record.deathNarrative;
        kingdom.king = null;

        // 事后改名、改国号、换现任：都不得影响已冻结的那句。
        kingdom.name = "后来之国";
        record.realm = "后改";
        record.era = "改元";

        WorldLogMessage message = new WorldLogMessage("king_dead", "西羌", "甲王");
        message.kingdom = kingdom;
        message.unit_id = 4081L;
        message.timestamp = 0;

        bool previous = LineageRules.CHRONICLE_TAKEOVER;
        try
        {
            LineageRules.CHRONICLE_TAKEOVER = true;
            string rendered;
            Check(ChronicleFeed.Render(message, out rendered), "frozen death broadcast is rendered");
            Check(rendered.EndsWith(frozen, StringComparison.Ordinal),
                "rendering reads the frozen sentence, not today's state: " + rendered);
            Check(!rendered.Contains("后来之国"), "render must not borrow the current kingdom name");
        }
        finally
        {
            LineageRules.CHRONICLE_TAKEOVER = previous;
        }
    }

    private static void DeathMissingFacts(string folder)
    {
        (Kingdom kingdom, Actor king, ReignRecord record) = DeathKingdom(409, 4091, "西羌", "无名氏", -1);
        king.city = null;   // 死亡时不在城里

        LineageLedger.FreezeDeath(kingdom, king, ChronicleText.DeathCauseUnknown);
        string text = record.deathNarrative;

        Equal(-1, record.deathAge, "unknown age stays a sentinel");
        Equal(string.Empty, record.deathCity, "no city is invented");
        Check(!text.Contains("于"), "no place phrase without a recorded city: " + text);
        Check(!text.Contains("享年") && !text.Contains("春秋"), "no age phrase without a recorded age: " + text);
        Check(text.Contains("无名氏"), "the recorded name is still used: " + text);
        Check(text.Contains("薨") || text.Contains("卒"), "unknown cause reads as 卒/薨: " + text);
    }

    private static void DeathSentenceStableAcrossReload(string folder)
    {
        (Kingdom kingdom, Actor king, ReignRecord record) = DeathKingdom(410, 4101, "西羌", "甲王", 44);
        king.city = new City { name = "长安" };
        LineageLedger.FreezeDeath(kingdom, king, ChronicleText.DeathCauseNatural);

        int seed = ChronicleText.StableSeed(410L, 4101L, 250, ChronicleText.DeathCauseNatural);
        Equal(seed, ChronicleText.StableSeed(410L, 4101L, 250, ChronicleText.DeathCauseNatural),
            "the stable seed is deterministic");
        Check(seed != ChronicleText.StableSeed(410L, 4102L, 250, ChronicleText.DeathCauseNatural),
            "a different actor gets a different seed");

        string narrative = record.deathNarrative;
        string recomputed = ChronicleText.DeathSentence(FormalTitle(record), record.toName, record.deathCause,
            record.deathCity, record.deathAge, seed);
        Equal(narrative, recomputed, "recomputing from frozen facts gives the same sentence");

        LineageLedger.Save(folder);
        Reload(folder);

        KingdomLedger reloaded;
        Check(LineageLedger.TryGet(410, out reloaded), "kingdom ledger survives reload");
        ReignRecord again = reloaded.records[reloaded.records.Count - 1];
        Equal(narrative, again.deathNarrative, "the frozen sentence round-trips");
        Equal(250, again.deathYear, "death year round-trips");
        Equal(44, again.deathAge, "death age round-trips");
        Equal("长安", again.deathCity, "death city round-trips");
        Equal(ChronicleText.DeathCauseNatural, again.deathCause, "death cause round-trips");
        Equal(true, again.posthumousFinalized, "finalized flag round-trips");
        Equal(narrative, ChronicleText.DeathSentence(FormalTitle(again), again.toName, again.deathCause,
            again.deathCity, again.deathAge,
            ChronicleText.StableSeed(410L, again.deathActorId, again.deathYear, again.deathCause)),
            "recomputing after reload still matches");
    }

    /// <summary>与 LineageLedger.FreezeDeath 同一口径的正式称谓：庙号 + 王号（无谥号则为空）。</summary>
    private static string FormalTitle(ReignRecord pRecord)
    {
        if (string.IsNullOrEmpty(pRecord.Regnal)) return string.Empty;
        return string.IsNullOrEmpty(pRecord.temple) ? pRecord.Regnal : pRecord.temple + pRecord.Regnal;
    }

    private static void DeathLegacyDefaults(string folder)
    {
        // 手写 v7 结构：没有死亡字段、没有 finalized。生成它会把新字段一起写进去，掩盖迁移问题。
        File.WriteAllText(LedgerPath(folder),
            "{\"version\":7,\"nodes\":{},\"kingdoms\":[{\"kingdomId\":411,\"name\":\"旧国\"," +
            "\"records\":[{\"seq\":1,\"year\":240,\"fromId\":-1,\"fromName\":\"\"," +
            "\"toId\":4111,\"toName\":\"旧王\",\"relation\":\"首任\",\"degree\":0," +
            "\"dynastyGeneration\":1,\"generationKnown\":true,\"era\":\"承光\",\"temple\":\"太祖\"," +
            "\"posthumous\":\"武\",\"posthumousReason\":\"克定祸乱曰武\",\"statsKnown\":true," +
            "\"reignCities\":4,\"reignPopulation\":123,\"events\":[]}]}]}");
        Reload(folder);

        KingdomLedger ledger;
        Check(LineageLedger.TryGet(411, out ledger), "v7 kingdom loads");
        ReignRecord record = ledger.records[0];
        Equal(-1L, record.deathActorId, "v7 missing deathActorId is the sentinel");
        Equal(-1, record.deathYear, "v7 missing deathYear is the sentinel");
        Equal(-1, record.deathAge, "v7 missing deathAge is the sentinel");
        Equal(string.Empty, record.deathCity, "v7 missing deathCity is empty");
        Equal(string.Empty, record.deathCause, "v7 missing deathCause is empty");
        Equal(string.Empty, record.deathNarrative, "v7 missing deathNarrative is empty");
        Check(!record.posthumousFinalized, "v7 record is not finalized");
        Equal("武", record.posthumous, "v7 posthumous name is preserved as-is");

        LineageLedger.Save(folder);
        Equal(8, ReadJson(folder).Value<int>("version"), "v7 upgrades to version 8 on save");
    }
}
#endif
