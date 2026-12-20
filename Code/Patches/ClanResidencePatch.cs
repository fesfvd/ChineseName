using Chinese_Name.debug;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>跟随原版真实归城、归族和死亡更新居住事实，年度结算负责成望。</summary>
public sealed class ClanResidencePatch : IPatch
{
    private static bool _initialized;
    public void Initialize()
    {
        if (_initialized) return;
        var harmony = new Harmony(nameof(ClanResidencePatch));
        foreach (string name in new[] { "setCity", "setClan" })
            harmony.Patch(AccessTools.Method(typeof(Actor), name),
                prefix: new HarmonyMethod(GetType(), nameof(Before)), postfix: new HarmonyMethod(GetType(), nameof(After)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "die", new[] { typeof(bool), typeof(AttackType), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(Before)), postfix: new HarmonyMethod(GetType(), nameof(After)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "setKingdom", new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeActorCountry)), postfix: new HarmonyMethod(GetType(), nameof(AfterActorCountry)));
        harmony.Patch(AccessTools.Method(typeof(City), "setKingdom", new[] { typeof(Kingdom), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeCityCountry)), postfix: new HarmonyMethod(GetType(), nameof(AfterCityCountry)));
        _initialized = true;
        ModClass.LogInfo("[CN_Lineage] ClanResidencePatch loaded: Actor.setCity/setClan/die/setKingdom, City.setKingdom");
    }

    private static void Before(Actor __instance, out (Clan Clan, City City, bool Alive) __state) =>
        __state = (__instance.clan, __instance.city, __instance.isAlive());

    private static void After(Actor __instance, (Clan Clan, City City, bool Alive) __state)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        try
        {
            bool alive = __instance.isAlive();
            bool changed = __state.Clan != __instance.clan || __state.City != __instance.city;
            if (!changed && __state.Alive == alive) return;
            if (__state.Clan != __instance.clan || !alive)
                ClanBranchMigration.EndReunion(__instance, __state.Clan);
            if (__state.City != __instance.city || !alive)
                ClanBranchMigration.ReunionFamilyMoved(__instance, __state.City);
            if (__state.Alive) ClanResidenceService.Changed(__state.Clan, __state.City);
            if (alive) ClanResidenceService.Changed(__instance.clan, __instance.city);
        }
        catch (System.Exception e) { ModClass.LogWarning("[CN_Lineage] 迁居事实观察失败：" + e.Message); }
    }

    private static void BeforeActorCountry(Actor __instance, out Kingdom __state) => __state = __instance.kingdom;

    private static void AfterActorCountry(Actor __instance, Kingdom __state)
    {
        if (__state != __instance.kingdom) ClanBranchMigration.ReunionChiefCountryChanged(__instance);
    }

    private static void BeforeCityCountry(City __instance, out Kingdom __state) => __state = __instance.kingdom;

    private static void AfterCityCountry(City __instance, Kingdom __state, bool __1)
    {
        if (!__1 && __state != __instance.kingdom) ClanBranchMigration.ReunionCityCountryChanged(__instance);
    }
}
