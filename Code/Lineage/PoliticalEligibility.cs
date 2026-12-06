namespace Chinese_Name.lineage;

internal static class PoliticalEligibility
{
    internal static bool CanHoldOffice(Actor actor) =>
        actor?.asset?.civ == true && actor.isSapient();
}
