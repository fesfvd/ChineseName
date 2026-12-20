using System;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>军志事件采集与 ArmyWindow 读面挂接；原版成员变化真实入口为 Actor.setArmy。</summary>
public sealed class ArmyHistoryPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(ArmyHistoryPatch));
        Patch(harmony, typeof(ArmyManager), nameof(ArmyManager.newArmy), null,
            postfix: nameof(after_new_army));
        Patch(harmony, typeof(Actor), nameof(Actor.setArmy), new[] { typeof(Army) },
            prefix: nameof(before_set_army), postfix: nameof(after_set_army));
        Patch(harmony, typeof(Army), nameof(Army.Dispose), null,
            prefix: nameof(before_army_dispose));
        Patch(harmony, typeof(City), "setKingdom", new[] { typeof(Kingdom), typeof(bool) },
            postfix: nameof(after_city_kingdom));
        Patch(harmony, typeof(Army), nameof(Army.clearCity), null,
            postfix: nameof(after_army_city_cleared));
        Patch(harmony, typeof(ArmyWindow), "showStatsRows", null,
            postfix: nameof(after_army_stats));
        Patch(harmony, typeof(ArmyListElement), "show", new[] { typeof(Army) },
            postfix: nameof(after_army_list));
        Patch(harmony, typeof(CityWindow), "showStatsRows", null,
            postfix: nameof(after_city_stats));
        Patch(harmony, typeof(StatsWindow), "OnEnable", null, postfix: nameof(after_stats_enable));
        Patch(harmony, typeof(KingdomWindow), "showStatsRows", null, postfix: nameof(after_kingdom_stats));
        Patch(harmony, typeof(ScrollWindow), nameof(ScrollWindow.checkWindowExist), new[] { typeof(string) },
            prefix: nameof(before_resolve_window), finalizer: nameof(finalize_resolve_window));
        Patch(harmony, typeof(ScrollWindow), nameof(ScrollWindow.checkWindowID), new[] { typeof(string) },
            postfix: nameof(after_resolve_window_prefab));
        Patch(harmony, typeof(TooltipLibrary), "showArmy",
            new[] { typeof(Tooltip), typeof(string), typeof(TooltipData) },
            postfix: nameof(after_army_tooltip));
        _initialized = true;
        Debug.Log("[CN_Lineage] 军志采集已挂接：成军、军籍、国属、撤军及军志/名册页签");
    }

    private static void Patch(Harmony harmony, Type type, string name, Type[] args,
        string prefix = null, string postfix = null, string finalizer = null)
    {
        MethodInfo target = args == null ? AccessTools.Method(type, name) : AccessTools.Method(type, name, args);
        if (target == null) throw new MissingMethodException(type.FullName + "." + name);
        Patches existing = Harmony.GetPatchInfo(target);
        if (existing != null && existing.Owners.Contains(harmony.Id)) return;
        harmony.Patch(target,
            prefix: prefix == null ? null : new HarmonyMethod(typeof(ArmyHistoryPatch), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(ArmyHistoryPatch), postfix),
            finalizer: finalizer == null ? null : new HarmonyMethod(typeof(ArmyHistoryPatch), finalizer));
    }

    private static void after_new_army(Army __result)
    {
        try { ArmyHistoryService.ObserveCreated(__result); }
        catch (Exception e) { ModClass.LogWarning("军志成军采集失败：" + e.Message); }
    }

    private static void before_set_army(Actor __instance, out long __state)
    {
        __state = __instance == null || __instance.army == null || __instance.army.data == null
            ? -1L : __instance.army.getID();
    }

    private static void after_set_army(Actor __instance, long __state)
    {
        if (__state >= 0 && __instance?.army == null) ClanBranchMigration.QueueReunion(__instance);
        try { ArmyHistoryService.ObserveActorArmyChanged(__instance, __state, __instance?.army); }
        catch (Exception e) { ModClass.LogWarning("军志兵员转属采集失败：" + e.Message); }
    }

    private static void after_city_kingdom(City __instance, bool __1)
    {
        if (__1) return; // 读档统一对齐，而不是把构造中的中间值写成历史。
        try { ArmyHistoryService.ObserveAffiliation(__instance.getArmy()); }
        catch (Exception e) { ModClass.LogWarning("军志军团国属采集失败：" + e.Message); }
    }

    private static void after_army_city_cleared(Army __instance)
    {
        try { ArmyHistoryService.ObserveAffiliation(__instance); }
        catch (Exception e) { ModClass.LogWarning("军志驻地采集失败：" + e.Message); }
    }

    private static void before_army_dispose(Army __instance)
    {
        if (__instance == null || __instance.data == null) return;
        try { ArmyHistoryService.ObserveEnded(__instance.getID(), Date.getCurrentYear(), ArmyDepartureKind.Disbanded); }
        catch (Exception e) { ModClass.LogWarning("军志撤军采集失败：" + e.Message); }
    }

    private static void after_army_stats(ArmyWindow __instance)
    {
        try { ArmyHistoryWindowView.AddArmyStats(__instance); }
        catch (Exception e) { ModClass.LogWarning("军窗统计填充失败：" + e); }
    }

    private static void after_army_list(ArmyListElement __instance, CountUpOnClick ____renown,
        UiUnitAvatarElement ____captain)
    {
        try { ArmyListOfficerLoyalty.Bind(__instance, ____renown, ____captain); }
        catch (Exception e) { ModClass.LogWarning("军队列表忠心填充失败：" + e); }
    }

    private static void after_city_stats(CityWindow __instance)
    {
        try { ArmyHistoryWindowView.AddCityEntry(__instance); }
        catch (Exception e) { ModClass.LogWarning("城市军团入口失败：" + e.Message); }
    }

    private static void after_stats_enable(StatsWindow __instance)
    {
        if (__instance is KingdomWindow kingdom)
        {
            try { KingdomArmyList.Ensure(kingdom); }
            catch (Exception e) { ModClass.LogWarning("本国军队页签注入失败：" + e); }
            return;
        }

        if (__instance is ArmyWindow armyWindow)
        {
            try { ArmyHistoryWindowView.EnsureArmyTabs(armyWindow); }
            catch (Exception e) { ModClass.LogWarning("军志页签注入失败：" + e); }
        }
    }

    private static void after_kingdom_stats(KingdomWindow __instance)
    {
        try { ArmyHistoryWindowView.AddKingdomEntry(__instance); }
        catch (Exception e) { ModClass.LogWarning("本国军队统计入口填充失败：" + e); }
    }

    private static bool _resolvingKingdomArmies;

    private static void before_resolve_window(string __0, out bool __state)
    {
        __state = _resolvingKingdomArmies;
        _resolvingKingdomArmies = __0 == KingdomArmyList.WindowId;
    }

    private static void finalize_resolve_window(bool __state) => _resolvingKingdomArmies = __state;

    private static void after_resolve_window_prefab(string __0, ref string __result)
    {
        if (_resolvingKingdomArmies && __0 == KingdomArmyList.WindowId)
            __result = KingdomArmyList.NativeWindowId;
    }

    private static void after_army_tooltip(Tooltip __0, TooltipData __2)
    {
        try { ArmyHistoryWindowView.AppendArmyTooltip(__0, __2?.army); }
        catch (Exception e) { ModClass.LogWarning("军团悬停提示补充失败：" + e.Message); }
    }
}
