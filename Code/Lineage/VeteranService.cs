using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class VeteranService
{
    internal static VeteranProgress Read(Actor actor) => actor?.data == null || !LineageLedger.WorldReady
        ? VeteranProgress.Unknown : LineageLedger.ReadVeteran(actor.data.id);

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
        if (LineageRules.VETERAN_ENABLED) RefreshBonusRecipients();
    }

    internal static void RefreshBonusRecipients()
    {
        if (!LineageLedger.WorldReady || World.world?.units == null) return;
        foreach (long actorId in LineageLedger.VeteransWithBonus())
        {
            Actor actor = World.world.units.get(actorId);
            if (actor != null && actor.isAlive() && !actor.isRekt()) actor.setStatsDirty();
        }
    }

    internal static void Annual()
    {
        if (World.world?.units == null) return;
        var units = World.world.units;
        foreach (long actorId in LineageLedger.SettleVeterans(Date.getCurrentYear() - 1, id =>
        {
            Actor actor = units.get(id);
            return actor?.data != null && actor.isAlive() && !actor.isRekt() && actor.hasHealth();
        }))
            units.get(actorId)?.setStatsDirty();
    }
}
