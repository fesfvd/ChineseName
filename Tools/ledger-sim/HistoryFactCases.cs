#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.IO;
using Chinese_Name.debug;
using Newtonsoft.Json.Linq;

namespace LedgerSim;

/// <summary>
/// 历史事实层（v16 / D177 / 宪法 11.34）。这里锁四件事：
///   1. 任次是绝对值：正文裁到 800 任之后，第 801 任不会又被写成第 1 任；
///   2. 事实层不裁：正文丢掉的任期仍然在 reignFacts 里，「出过国王」不再随长局变小；
///   3. 城主事实一城一人一条、可跨存档存活，旧档从原版 past_rulers 补种一次；
///   4. 族际关系表不再有 2000 条上限（当年 D161 只抬了别的表）。
/// </summary>
internal static partial class Program
{
    private static (string Name, Action<string> Run)[] HistoryFactCases()
    {
        return new (string Name, Action<string> Run)[]
        {
            ("Reign numbers stay absolute past the record window", AbsoluteReignNumberSurvivesWindow),
            ("Reign facts outlive the chronicle window", ReignFactsOutliveWindow),
            ("Lordship facts dedupe and survive reload", LordshipFactsDedupeAndSurvive),
            ("Lordships seed from the vanilla ruler window", LordshipsSeedFromVanillaWindow),
            ("Clan ties have no ceiling", ClanTiesHaveNoCeiling),
            ("A v15 snapshot seeds its facts on load", LegacySnapshotSeedsFacts)
        };
    }

    private static void AbsoluteReignNumberSurvivesWindow(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();

        Kingdom kingdom = MakeKingdom(9001);
        Actor first = Make(90011L, "甲王");
        Actor second = Make(90012L, "乙王");

        const int rounds = 810;
        for (int i = 0; i < rounds; i++)
        {
            Actor king = i % 2 == 0 ? first : second;
            LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
        }

        KingdomLedger ledger;
        Check(LineageLedger.TryGet(9001L, out ledger), "the kingdom ledger exists");
        Equal(800, ledger.records.Count, "the chronicle window still keeps 800 reigns");
        Equal(810, ledger.records[799].seq, "the newest reign keeps its absolute number");
        Equal(11, ledger.records[0].seq, "the oldest kept reign is #11, not renumbered to #1");
    }

    private static void ReignFactsOutliveWindow(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();

        Kingdom kingdom = MakeKingdom(9002);
        Actor first = Make(90021L, "甲王");
        Actor second = Make(90022L, "乙王");

        const int rounds = 810;
        for (int i = 0; i < rounds; i++)
        {
            Actor king = i % 2 == 0 ? first : second;
            LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
        }

        Equal(405, LineageLedger.ReignCount(90021L), "the dropped reigns still count for the first king");
        Equal(405, LineageLedger.ReignCount(90022L), "the dropped reigns still count for the second king");

        LineageLedger.Save(folder);
        Reload(folder);
        Equal(405, LineageLedger.ReignCount(90021L), "reign facts survive a save and reload");
        Equal(405, LineageLedger.ReignCount(90022L), "both kings survive a save and reload");
    }

    private static void LordshipFactsDedupeAndSurvive(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();

        Kingdom kingdom = MakeKingdom(9100);
        Actor lord = Make(91011L, "甲君");
        City city = new City { name = "洛邑", kingdom = kingdom, data = new CityData { id = 9101L } };

        LineageLedger.RecordLordship(city, lord);
        LineageLedger.RecordLordship(city, lord);

        Check(LineageLedger.HasLordship(91011L), "the sitting lord is recorded");
        LineageLedger.Save(folder);
        JObject json = ReadJson(folder);
        Equal(1, ((JArray)json["lordships"]).Count, "one lordship per city and person, not per call");

        Reload(folder);
        Check(LineageLedger.HasLordship(91011L), "lordship facts survive a save and reload");
    }

    private static void LordshipsSeedFromVanillaWindow(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();

        Kingdom kingdom = MakeKingdom(9200);
        City city = new City { name = "安邑", kingdom = kingdom, data = new CityData { id = 9201L } };
        city.data.past_rulers.Add(new LeaderEntry { id = 92011L, name = "旧君", timestamp_ago = 600.0 });
        city.data.leaderID = 92012L;
        city.leader = Make(92012L, "今君");
        World.world.cities.Add(city);

        LineageLedger.FinishWorldChange();

        Check(LineageLedger.HasLordship(92011L), "a past ruler inside the vanilla window becomes a fact");
        Check(LineageLedger.HasLordship(92012L), "the sitting leader is seeded too");
    }

    private static void ClanTiesHaveNoCeiling(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();

        MakeClan(9301L, "甲氏", 93011L, "甲祖");
        MakeClan(9302L, "乙氏", 93021L, "乙祖");

        const int rounds = 2105;
        for (int i = 0; i < rounds; i++)
            LineageLedger.RecordClanMarriage(9301L, 9302L, 93011L + i, 94000L + i);

        Equal(rounds, LineageLedger.ClanTies(9301L).Count, "ties go past the old 2000 ceiling");

        LineageLedger.Save(folder);
        JObject json = ReadJson(folder);
        Equal(rounds, ((JArray)json["clanTies"]).Count, "the uncapped ties survive a save");
    }

    private static void LegacySnapshotSeedsFacts(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();

        Kingdom kingdom = MakeKingdom(9500);
        Actor first = Make(95011L, "甲王");
        Actor second = Make(95012L, "乙王");
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, first, false);
        LineageLedger.RecordAccession(kingdom, 95011L, "甲王", second, false);
        LineageLedger.Save(folder);

        // 把档退回 v15：没有事实层两表，只有正文。
        string path = LedgerPath(folder);
        JObject json = JObject.Parse(File.ReadAllText(path));
        json["version"] = 15;
        json.Remove("reignFacts");
        json.Remove("lordships");
        File.WriteAllText(path, json.ToString());

        Reload(folder);
        Equal(1, LineageLedger.ReignCount(95011L), "the deposed first king is re-seeded from the chronicle");
        Equal(1, LineageLedger.ReignCount(95012L), "the sitting king counts once, not twice");
    }
}
#endif
