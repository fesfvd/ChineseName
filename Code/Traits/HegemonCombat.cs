using System;
using Chinese_Name.constants;

namespace Chinese_Name.traits;

internal static class HegemonCombat
{
    internal static void ApplyMeleeReach(ref int targets, ref float radius)
    {
        targets = LineageRules.HEGEMON_MELEE_TARGETS;
        radius = Math.Max(radius, LineageRules.HEGEMON_MELEE_RADIUS);
    }
}
