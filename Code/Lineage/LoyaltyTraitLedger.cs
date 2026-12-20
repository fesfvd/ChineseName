using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>从实际人物读取特质账本；纯规则表在 LoyaltyTraitCore。</summary>
internal static class LoyaltyTraitLedger
{
    internal static int Subject(Actor actor) =>
        actor?.data == null ? 0 : LoyaltyTraitCore.Subject(actor.hasTrait);

    internal static int Ruler(Actor ruler) =>
        ruler?.data == null ? 0 : LoyaltyTraitCore.Ruler(ruler.hasTrait);

    internal static int? AbilityGap(Actor subject, Actor ruler)
    {
        if (subject?.stats == null || ruler?.stats == null) return null;
        return LoyaltyTraitCore.AbilityGap(Total(subject), Total(ruler));
    }

    // 同 5.10.4 的 S：外交、战争、管理、智力四项最终属性之和。
    private static int Total(Actor actor) =>
        (int)actor.stats["diplomacy"] + (int)actor.stats["warfare"] +
        (int)actor.stats["stewardship"] + (int)actor.stats["intelligence"];
}
