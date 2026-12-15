using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class VeteranService
{
    internal static double? Strength(Actor actor)
    {
        if (!LineageRules.VETERAN_ENABLED) return 0;
        if (actor?.data == null || !LineageLedger.WorldReady || LineageLedger.ReadOnly) return null;
        return LineageLedger.ReadVeteran(actor.data.id).Tier / 3.0;
    }

    internal static void ProfessionChanged(Actor actor, bool warrior)
    {
        if (actor?.data == null || !LineageRules.VETERAN_ENABLED || !LineageLedger.WorldReady || World.world == null) return;
        LineageLedger.SetVeteranService(actor.data.id, warrior, World.world.getCurWorldTime());
    }

    internal static void AdvanceService()
    {
        if (!LineageRules.VETERAN_ENABLED || !LineageLedger.WorldReady || World.world?.units == null) return;
        LineageLedger.AdvanceVeteranService(World.world.getCurWorldTime(), RefreshActor);
    }

    private static void RefreshActor(long actorId)
    {
        Actor actor = World.world.units.get(actorId);
        if (actor != null && actor.isAlive() && !actor.isRekt()) actor.setStatsDirty();
    }

    internal static void ObserveDamage(Actor attacker, Actor victim)
    {
        if (!LineageRules.VETERAN_ENABLED || !LineageLedger.WorldReady || LineageLedger.ReadOnly ||
            attacker?.data == null || victim.data == null || attacker == victim ||
            !attacker.isAlive() || attacker.isRekt() || !victim.isAlive() || victim.isRekt()) return;

        Kingdom attackerKingdom = attacker.kingdom;
        Kingdom victimKingdom = victim.kingdom;
        if (attackerKingdom == null || victimKingdom == null || attackerKingdom == victimKingdom ||
            !attackerKingdom.isCiv() || !victimKingdom.isCiv()) return;

        int year = Date.getCurrentYear();
        bool creditAttacker = IsEnlisted(attacker) && LineageLedger.NeedsVeteranCombat(attacker.data.id, year);
        bool creditVictim = IsEnlisted(victim) && LineageLedger.NeedsVeteranCombat(victim.data.id, year);
        if (!creditAttacker && !creditVictim) return;
        foreach (War war in attackerKingdom.getWars())
        {
            if (!war.isInWarWith(attackerKingdom, victimKingdom)) continue;
            if (creditAttacker) LineageLedger.RecordVeteranCombat(attacker.data.id, year);
            if (creditVictim) LineageLedger.RecordVeteranCombat(victim.data.id, year);
            return;
        }
    }

    private static bool IsEnlisted(Actor actor) =>
        actor.isWarrior() && actor.army != null && !actor.army.isRekt() &&
        ArmyAffiliationService.ReadKingdom(actor.army) == actor.kingdom;

    internal static void RefreshAfterLoad()
    {
        RefreshBonusRecipients();
    }

    internal static void RefreshBonusRecipients()
    {
        if (!LineageLedger.WorldReady || World.world?.units == null) return;
        double now = World.world.getCurWorldTime();
        foreach (long id in LineageLedger.ServingVeterans())
        {
            Actor actor = World.world.units.get(id);
            if (!LineageRules.VETERAN_ENABLED || actor?.data == null || !actor.isAlive() || !actor.isWarrior())
                LineageLedger.SetVeteranService(id, false, now);
        }
        if (LineageRules.VETERAN_ENABLED)
        {
            foreach (Actor actor in World.world.units.units_only_alive)
                if (actor?.data != null && actor.isWarrior()) LineageLedger.SetVeteranService(actor.data.id, true, now);
            AdvanceService();
        }
        foreach (long actorId in LineageLedger.VeteransWithBonus()) RefreshActor(actorId);
    }

    internal static void Annual()
    {
        if (World.world?.units == null) return;
        var units = World.world.units;
        LineageLedger.SettleVeterans(Date.getCurrentYear() - 1, id =>
        {
            Actor actor = units.get(id);
            return actor?.data != null && actor.isAlive() && !actor.isRekt() && actor.hasHealth();
        });
    }
}
