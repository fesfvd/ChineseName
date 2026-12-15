using HarmonyLib;

namespace Chinese_Name;

public sealed class BattleShieldPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(BattleShieldPatch));
        harmony.Patch(AccessTools.Method(typeof(StatusLibrary), nameof(StatusLibrary.init)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterStatusLibraryInit)));
        harmony.Patch(AccessTools.Method(typeof(PlotsLibrary), nameof(PlotsLibrary.init)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterPlotsLibraryInit)));
        harmony.Patch(AccessTools.Method(typeof(ActionLibrary), nameof(ActionLibrary.addShieldEffectOnTarget)),
            prefix: new HarmonyMethod(GetType(), nameof(UseShortSpellShield)));
    }

    private static void AfterStatusLibraryInit()
    {
        StatusAsset shield = AssetManager.status?.get("shield");
        if (shield == null) return;

        shield.duration = 20f;
        shield.base_stats["armor"] = 40f;
    }

    private static void AfterPlotsLibraryInit()
    {
        PlotAsset rite = AssetManager.plots_library?.get("big_cast_bubble_shield");
        if (rite == null) return;

        rite.action = ApplyShieldToCastersCityWarriors;
    }

    private static bool ApplyShieldToCastersCityWarriors(Actor caster)
    {
        if (caster == null || !caster.hasCity()) return false;

        foreach (Actor resident in caster.city.getUnits())
        {
            if (resident.isProfession(UnitProfession.Warrior))
            {
                resident.addStatusEffect("shield", 0f, true);
            }
        }

        return true;
    }

    private static bool UseShortSpellShield(BaseSimObject pSelf, BaseSimObject pTarget,
        WorldTile pTile, ref bool __result)
    {
        if (pTarget.hasStatus("shield"))
        {
            __result = false;
            return false;
        }

        pTarget.a.addStatusEffect("shield", 10f, true);
        __result = true;
        return false;
    }
}
