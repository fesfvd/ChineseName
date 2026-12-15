using System;
using ai.behaviours;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.traits;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>都尉择优只替换候选来源，任期与归属仍走原版流程（宪法 2.11）。</summary>
public sealed class MilitaryOfficerPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(MilitaryOfficerPatch));
        harmony.Patch(AccessTools.Method(typeof(CityBehCheckArmy), nameof(CityBehCheckArmy.execute)),
            prefix: new HarmonyMethod(GetType(), nameof(before_check_army)));
        harmony.Patch(AccessTools.Method(typeof(Army), "getRandomActorForCaptain"),
            prefix: new HarmonyMethod(GetType(), nameof(before_choose_captain)));
        harmony.Patch(AccessTools.Method(typeof(Army), "getNearbyUnitForCaptain"),
            prefix: new HarmonyMethod(GetType(), nameof(before_choose_captain)));
        harmony.Patch(AccessTools.Method(typeof(Army), nameof(Army.setCaptain)),
            prefix: new HarmonyMethod(GetType(), nameof(before_set_captain)),
            postfix: new HarmonyMethod(GetType(), nameof(after_set_captain)));
        harmony.Patch(AccessTools.Method(typeof(ArmyManager), nameof(ArmyManager.newArmy)),
            postfix: new HarmonyMethod(GetType(), nameof(after_new_army)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.setArmy)),
            postfix: new HarmonyMethod(GetType(), nameof(after_actor_change)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "setKingdom", new[] { typeof(Kingdom) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_actor_change)));
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.setArmy)),
            prefix: new HarmonyMethod(GetType(), nameof(before_city_army)),
            postfix: new HarmonyMethod(GetType(), nameof(after_city_army)));
        MilitaryAiCompat.Refresh(true);
        _initialized = true;
    }

    private static bool before_check_army(City __0, ref BehResult __result)
    {
        if (!MilitaryAiCompat.CanChooseOfficers) return true;
        __result = BehResult.Continue;
        try
        {
            __0.checkArmyExistence();
            if (__0.hasArmy() || !__0.hasAnyWarriors()) return false;
            Actor selected = MilitaryOfficerService.ChooseForCity(__0) ?? MilitaryOfficerService.FindFirstSoldier(__0);
            if (selected != null) World.world.armies.newArmy(selected, __0);
        }
        catch (Exception e) { ModClass.LogWarning("都尉建军选任失败：" + e.Message); }
        return false;
    }

    private static bool before_choose_captain(Army __instance, ref Actor __result)
    {
        if (!MilitaryAiCompat.CanChooseOfficers) return true;
        __result = null;
        try
        {
            __result = MilitaryOfficerService.ChooseVacancy(__instance);
            if (__result != null && CapitalGuardService.IsArmy(__instance) &&
                !CapitalGuardService.PrepareAppointment(__instance, __result)) __result = null;
        }
        catch (Exception e) { ModClass.LogWarning("都尉补缺选任失败：" + e.Message); }
        return false;
    }

    private static bool before_set_captain(Army __instance, Actor __0, bool __1, out Actor __state)
    {
        __state = __instance.getCaptain();
        if (!__1 && __0 == null) MilitaryOfficerService.ObserveCaptainRemoval(__instance, __state);
        // Restore the saved office long enough for the vacancy pass to close its historical term.
        if (__1 || __0 == null) return true;
        if (!PoliticalEligibility.CanHoldOffice(__0) || LineageLedger.HasOfficeRetirement(__0.getID(), true)) return false;
        return !LocalOfficeTerm.Avoids(__0, ArmyAffiliationService.ReadRegistryCity(__instance) ?? __instance.getCity());
    }

    private static void after_set_captain(Army __instance, Actor __state, bool __1, bool __runOriginal)
    {
        if (!__runOriginal) return;
        MilitaryOfficerService.OnCaptainSet(__instance, __1);
        Sync(__state);
        Sync(__instance.getCaptain());
        if (!__1) SettleClan(__instance.getCaptain());
    }

    private static void after_new_army(Army __result)
    {
        // createArmy 内 setCaptain 早于 Actor.setArmy / City.setArmy；此处关系才完整。
        if (__result != null)
        {
            MilitaryOfficerService.EnsureSchedule(__result);
            CapitalGuardService.ReviewInitial(__result);
            Sync(__result.getCaptain());
            SettleClan(__result.getCaptain());
        }
    }

    private static void after_actor_change(Actor __instance)
    {
        Sync(__instance);
        CapitalGuardIdentity.Sync(__instance);
    }

    private static void before_city_army(City __instance, ref Actor __state)
    {
        __state = MilitaryOfficerService.Current(__instance);
    }

    private static void after_city_army(City __instance, Actor __state)
    {
        Sync(__state);
        Sync(MilitaryOfficerService.Current(__instance));
    }

    private static void Sync(Actor actor)
    {
        try { MilitaryOfficerIdentity.Sync(actor); }
        catch (Exception e) { ModClass.LogWarning("都尉身份同步失败：" + e.Message); }
    }

    private static void SettleClan(Actor actor)
    {
        try { ClanFoundingPatch.SettleMilitaryOfficerClan(actor); }
        catch (Exception e) { ModClass.LogWarning("都尉立族结算失败：" + e.Message); }
    }
}
