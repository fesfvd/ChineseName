using Chinese_Name.constants;
using Chinese_Name.lineage;

namespace Chinese_Name.traits;

/// <summary>禁军身份随实际首都直属军军籍，授摘只标脏属性，不写当前生命。</summary>
internal static class CapitalGuardIdentity
{
    internal static void Sync(Actor actor)
    {
        if (!TraitCatalog.IsReady || actor?.data == null) return;
        ActorTrait trait = TraitCatalog.GetActor(TraitIds.CAPITAL_GUARD);
        if (trait == null) return;
        bool wants = CapitalGuardService.IsMember(actor);
        if (wants == actor.hasTrait(TraitIds.CAPITAL_GUARD)) return;
        if (wants) actor.addTrait(trait, false);
        else actor.removeTrait(trait);
    }

    internal static void SyncMembers(Army army)
    {
        if (army?.units == null) return;
        foreach (Actor actor in army.units) Sync(actor);
        Actor captain = army.getCaptain();
        if (captain?.army == army) Sync(captain);
    }
}
