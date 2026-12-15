using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>君主威望和治理的只读人物适配，宫变与城市忠诚共用。</summary>
internal static class RulerPrestigeService
{
    internal static ReignPrestige? Details(Kingdom kingdom)
    {
        Actor ruler = kingdom?.king;
        if (ruler?.data == null || ruler.kingdom != kingdom || !ruler.isAlive() ||
            !LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord reign)) return null;
        return Details(ruler, reign, Date.getCurrentYear());
    }

    internal static ReignPrestige? Details(Actor actor, ReignRecord reign, int year)
    {
        if (actor?.data == null || actor.stats == null) return null;
        int years = reign == null ? -1 : RulerPrestigeCore.ReignYears(reign.year, year);
        if (reign != null && (reign.toId != actor.getID() || years < 0)) return null;
        var facts = LineageLedger.ReadPrestigeEvidence(reign);
        return new ReignPrestige(years, actor.isAdult(), actor.getAge(), actor.stats["lifespan"],
            actor.hasTrait("immortal"), actor.stats["diplomacy"], actor.stats["stewardship"], actor.stats["warfare"],
            facts.wins, facts.losses, facts.capitalLosses, facts.populationPoints, facts.territoryPoints);
    }

    internal static int Read(Kingdom kingdom) => Details(kingdom)?.Score ?? 0;

    internal static int? Personal(Actor actor) => actor?.kingdom?.king == actor && actor != null
        ? Details(actor.kingdom)?.Score : Details(actor, null, 0)?.Score;

    internal static int Governance(Actor actor) => actor?.data != null && actor.isAlive()
        ? RulerPrestigeCore.Governance(actor.stats["diplomacy"], actor.stats["stewardship"]) : 0;
}
