using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class OfficeRetirement
{
    internal static bool IsWilling(Actor actor)
    {
        if (!WorldLawLibrary.world_law_old_age.isEnabled() || actor.hasTrait("immortal"))
            return false;
        float lifespan = actor.stats["lifespan"];
        return LifespanRuleCore.IsValidLifespan(lifespan) &&
               actor.getAge() >= LifespanRuleCore.RetirementAge(lifespan,
                   LifespanRuleCore.RetirementWillingness(actor.data.id));
    }
}
