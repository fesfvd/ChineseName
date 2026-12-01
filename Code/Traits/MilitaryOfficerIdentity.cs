using Chinese_Name.constants;
using Chinese_Name.lineage;

namespace Chinese_Name.traits;

/// <summary>都尉身份只随真实任职，不靠年度重选或读取窗口造任期（分则 T2.14）。</summary>
internal static class MilitaryOfficerIdentity
{
    internal static void Sync(Actor actor)
    {
        if (actor == null || actor.data == null) return;
        ActorTrait trait = TraitCatalog.GetActor(TraitIds.MILITARY_OFFICER);
        if (trait == null) return;
        bool want = MilitaryOfficerService.IsCurrent(actor);
        bool has = actor.hasTrait(TraitIds.MILITARY_OFFICER);
        if (want == has) return;
        if (want) actor.addTrait(trait, false);
        else actor.removeTrait(trait);
    }
}
