#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Diagnostics;
using System.IO;
using Chinese_Name.debug;
using Newtonsoft.Json.Linq;

namespace LedgerSim;

/// <summary>
/// 记录保留上限与写盘节流（D161）。玩家拍板的原话是「上限拉高没什么负担，前提是性能机制做好」，
/// 所以这里锁的不是「会不会裁」，而是三件事：
///   1. 上限确实抬到了新值，最旧的先丢、新的全留；
///   2. 诊断快照的间隔按写盘耗时自适应，写盘占比封顶 5%，账本再大也不会年年锯齿；
///   3. 心跳文件独立成档、可解析——快照写稀了，主循环是否还在跑仍然看得出来。
/// </summary>
internal static partial class Program
{
    private static (string Name, Action<string> Run)[] RetentionCases()
    {
        return new (string Name, Action<string> Run)[]
        {
            ("Diagnostic interval adapts to write cost", DiagnosticIntervalAdapts),
            ("Clan event stream keeps the newest 4000", ClanEventsKeepNewest),
            ("Status heartbeat parses next to the snapshot", StatusHeartbeatParses),
            ("Large ledger still serializes inside the budget", LargeLedgerSerializes)
        };
    }

    private static void DiagnosticIntervalAdapts(string folder)
    {
        // 没有任何消耗记录时退回最小窗口；写盘越快越贴 1.5 秒，越慢越稀，封顶 30 秒。
        Equal(1500, LineageLedger.NextDiagnosticInterval(0), "no cost keeps the minimum window");
        Equal(1500, LineageLedger.NextDiagnosticInterval(-7), "negative cost keeps the minimum window");
        Equal(1500, LineageLedger.NextDiagnosticInterval(50), "cheap write stays at 1.5s");
        Equal(2000, LineageLedger.NextDiagnosticInterval(100), "100ms write stretches to 2s");
        Equal(6000, LineageLedger.NextDiagnosticInterval(300), "300ms write stretches to 6s");
        Equal(20000, LineageLedger.NextDiagnosticInterval(1000), "1s write stretches to 20s");
        Equal(30000, LineageLedger.NextDiagnosticInterval(5000), "slow write is capped at 30s");
        Equal(30000, LineageLedger.NextDiagnosticInterval(int.MaxValue), "absurd cost is capped at 30s");
    }

    private static void ClanEventsKeepNewest(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();

        Clan clan = MakeClan(4100L, "长局族", 4101L, "始祖甲");
        for (int i = 0; i < 4005; i++)
        {
            LineageLedger.RecordClanEvent(clan, "ChiefAccession", i, i + 1, "第" + i + "任");
        }

        Equal(4000, LineageLedger.ClanEvents.Count, "the stream is trimmed to the new ceiling");
        // seq 是「加入时的位置号」，饱和后不再增长（4001 起持平）；判裁剪只能看内容。
        Equal("第5任", LineageLedger.ClanEvents[0].note, "the oldest five are the ones dropped");
        Equal("第4004任", LineageLedger.ClanEvents[3999].note, "the retained tail is the newest content");

        LineageLedger.Save(folder);
        JObject json = ReadJson(folder);
        Equal(4000, ((JArray)json["clanEvents"]).Count, "the raised ceiling survives a save");
    }

    private static void StatusHeartbeatParses(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();

        Clan clan = MakeClan(4200L, "心跳族", 4201L, "始祖乙");
        LineageLedger.RecordClanEvent(clan, "ChiefAccession", 4201L, 4202L, "首任");
        LineageLedger.Flush();

        string status = LineageLedger.DiagnosticStatusPath;
        Check(!string.IsNullOrEmpty(status), "the heartbeat path resolves");
        string owned = OwnedSandbox.Current.RequireOwned(status);
        Check(File.Exists(owned), "Flush writes the heartbeat file");
        Check(!string.Equals(Path.GetFileName(owned), LineageLedger.DIAGNOSTIC_FILE_NAME, StringComparison.Ordinal),
            "the heartbeat is its own file, not the snapshot");

        JObject json = JObject.Parse(File.ReadAllText(owned));
        Check(json["year"] != null, "the heartbeat carries the year");
        Equal(1, json.Value<int>("clanEvents"), "the heartbeat carries the event count");
        Check(json.Value<int>("diagIntervalMs") >= 1500, "the heartbeat reports the live interval");
    }

    private static void LargeLedgerSerializes(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();

        Clan clan = MakeClan(4300L, "大账本族", 4301L, "始祖丙");
        for (int i = 0; i < 4000; i++)
        {
            LineageLedger.RecordClanEvent(clan, "ChiefAccession", i, i + 1, "第" + i + "任宗子即位");
        }

        // 第一遍把 DTO 结构 JIT 起来，第二遍才是稳态代价——玩家在长局里付的正是第二遍。
        LineageLedger.SnapshotJson();
        Stopwatch clock = Stopwatch.StartNew();
        string json = LineageLedger.SnapshotJson();
        clock.Stop();

        Console.WriteLine("  snapshot: " + (json.Length / 1024) + " KB, " + clock.ElapsedMilliseconds + " ms");
        Check(clock.ElapsedMilliseconds < 4000,
            "a 4000-event ledger still serializes well inside a single frame budget of 4s");
        Check(json.Length > 100 * 1024, "the measured payload is actually large");
    }
}
#endif
