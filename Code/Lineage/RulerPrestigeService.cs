using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>君主威望和治理的只读人物适配，宫变与城市忠诚共用。</summary>
internal static class RulerPrestigeService
{
    internal static int Read(Actor actor, int reignYears)
    {
        return RulerPrestigeCore.Score(reignYears, actor?.isAdult(), actor?.getAge() ?? 0,
            actor?.stats?["lifespan"] ?? 0, actor?.hasTrait("immortal") == true,
            actor?.stats?["stewardship"] ?? 0, actor?.stats?["warfare"] ?? 0,
            actor?.stats?["intelligence"] ?? 0);
    }

    internal static int Read(Kingdom kingdom)
    {
        if (kingdom?.king?.data == null || !kingdom.king.isAlive()) return 0;
        int years = LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord reign) &&
            reign.toId == kingdom.king.data.id
            ? RulerPrestigeCore.ReignYears(reign.year, Date.getCurrentYear()) : -1;
        return Read(kingdom.king, years);
    }

    internal static int Governance(Actor actor) => actor?.data != null && actor.isAlive()
        ? RulerPrestigeCore.Governance(actor.stats["diplomacy"], actor.stats["stewardship"]) : 0;
}
