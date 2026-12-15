using System;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class OrthodoxPeace
{
    [ThreadStatic] private static War _agreedWar;

    internal static bool HasAgreement(War war) => war != null && ReferenceEquals(war, _agreedWar);

    internal static void Annual()
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || World.world?.wars == null ||
            WorldLawLibrary.world_law_diplomacy?.isEnabled() != true) return;
        int year = Date.getCurrentYear();
        War war = null;
        foreach (War current in World.world.wars)
        {
            if (!ImperialSystem.CanNegotiateContest(current, year)) continue;
            war = current;
            break;
        }
        if (war == null || RestorationUnionSystem.IsFullPurpose(war)) return;
        war.data.get(DataS.orthodox_peace_year, out int lastYear, -1);
        if (lastYear >= year) return;
        war.data.get(DataS.orthodox_war_winner_id, out long winner, -1L);
        war.data.get(DataS.orthodox_war_settled_year, out int settled, -1);
        int years = settled < 0 ? 0 : Math.Max(0, year - settled);
        int attackers = war.countAttackersWarriors(), defenders = war.countDefendersWarriors();
        WarLoyaltyWar facts = LineageLedger.ReadWarLoyaltyFacts(war.getID());
        var result = OrthodoxPeaceCore.Negotiate(war.getID(), year,
            Read(war.main_attacker, war.main_defender, attackers, defenders),
            Read(war.main_defender, war.main_attacker, defenders, attackers));
        war.data.set(DataS.orthodox_peace_proposer_id, result.proposer);
        war.data.set(DataS.orthodox_peace_year, year);
        if (!result.agreed) return;

        War previous = _agreedWar;
        _agreedWar = war;
        try { World.world.wars.endWar(war, WarWinner.Peace); }
        finally { _agreedWar = previous; }

        (long country, long ruler, int offer, int accept) Read(Kingdom country, Kingdom opponent, int own, int enemy)
        {
            long id = country.getID();
            Actor ruler = country.king;
            WarLoyaltySide side = facts?.sides.Find(item => item.kingdomId == id);
            int? losses = side?.year >= 0 && !side.casualtyAttributionUnknown ? side.losses.Count : (int?)null;
            int fronts = 0;
            foreach (War other in country.getWars(false))
                if (other != war && !other.hasEnded()) fronts++;
            bool? won = winner == id ? true : winner == opponent.getID() ? false : (bool?)null;
            var chances = OrthodoxPeaceCore.Willingness(won, own, enemy, years, losses, side?.population, fronts,
                side?.openingCities > country.countCities(), ruler.hasTrait(TraitIds.HEGEMON) || ruler.hasTrait(TraitIds.RISK_TAKING),
                ruler.hasTrait(TraitIds.DELIBERATE), ruler.hasTrait("pacifist") || ruler.hasCulture() && ruler.culture.hasTrait("serenity_now"));
            return (id, ruler.getID(), chances.offer, chances.accept);
        }
    }
}
