#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Newtonsoft.Json.Linq;

namespace LedgerSim;

/// <summary>
/// P5 账本事件流：DTO v7 落盘、事务 id、裂国清单、即位者重建。
/// 只测真实 LineageLedger 的序列化与查询边界，不复制游戏逻辑。
/// </summary>
internal static partial class Program
{
    private static (string Name, Action<string> Run)[] LedgerEventCases()
    {
        return new (string Name, Action<string> Run)[]
        {
            ("Ledger events persist with transaction id and schism payload", LedgerEventPersistence),
            ("Accession ids rebuild is distinct and survives reload", AccessionIdsRebuild)
        };
    }

    private static void LedgerEventPersistence(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();

        Kingdom kingdom = MakeKingdom(2101L);
        LineageLedger.CurrentTransactionId = 42L;

        LineageLedger.RecordLedgerEvent(kingdom, AccessionKinds.LawfulAccession, 1L, 2L, "test accession");
        LineageLedger.RecordSchism(kingdom, 2L,
            new List<long> { 10L, 11L }, new List<long> { 20L }, 2);

        Clan clan = new Clan { data = new ClanData { id = 300L, name = "测试族" } };
        LineageLedger.RecordClanEvent(clan, "BranchSplit", 300L, 301L, "split");

        LineageLedger.CurrentTransactionId = -1L;
        LineageLedger.Save(folder);

        JObject json = ReadJson(folder);
        Equal(LineageLedger.FILE_VERSION, json.Value<int>("version"), "event ledger writes the current version");
        Check(json["clanEvents"] != null && ((JArray)json["clanEvents"]).Count == 1,
            "clan events are written");

        Reload(folder);

        IReadOnlyList<LedgerEvent> events = LineageLedger.LedgerEvents(2101L);
        Equal(2, events.Count, "two kingdom events after reload");
        // 期望值刻意写字面量：这条钉的是「旧档里 accessionKind 的线上取值不变」的契约，
        // 跟着常量写就变成自证，常量被改也测不出来（D13 旧档是契约）。
        Equal("LawfulAccession", events[0].kind, "first event kind");
        Equal(42L, events[0].transactionId, "transaction id survives reload");
        Equal("DynasticSchism", events[1].kind, "schism event kind");
        Equal(2, events[1].wars, "schism war count survives reload");
        Equal("10;11", events[1].cities, "schism city list");
        Equal("20", events[1].newKingdoms, "schism new kingdom list");

        Equal(1, LineageLedger.ClanEvents.Count, "clan events reload");
        Equal("BranchSplit", LineageLedger.ClanEvents[0].kind, "clan event kind");
    }

    private static void AccessionIdsRebuild(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();

        Kingdom kingdom = MakeKingdom(2102L);
        Actor first = Make(2201L, "首任");
        Actor second = Make(2202L, "次任");

        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, first, false);
        LineageLedger.RecordAccession(kingdom, 2201L, "首任", second, false);

        List<long> ids = LineageLedger.AccessionIds(2102L);
        Equal(2, ids.Count, "two distinct accession ids");
        Check(ids.Contains(2201L) && ids.Contains(2202L), "both rulers are included");

        LineageLedger.Save(folder);
        Reload(folder);

        Equal(2, LineageLedger.AccessionIds(2102L).Count, "accession ids survive reload");
    }
}
#endif
