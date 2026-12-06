using System;
using System.Reflection;
using Chinese_Name.lineage;
using Chinese_Name.ui;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>在人物原版状态栏中显示已经结算的军令。</summary>
public sealed class MilitaryCommandStatusPatch : IPatch
{
    private static bool _initialized;
    private static FieldInfo _actor;
    private static FieldInfo _grid;
    private static FieldInfo _prefab;

    public void Initialize()
    {
        if (_initialized) return;
        _actor = AccessTools.Field(typeof(UnitElement), "actor");
        _grid = AccessTools.Field(typeof(UnitStatusContainer), "_grid");
        _prefab = AccessTools.Field(typeof(UnitStatusContainer), "_prefab_status");
        MethodInfo show = AccessTools.Method(typeof(UnitStatusContainer), "showContent");
        MethodInfo clear = AccessTools.Method(typeof(UnitStatusContainer), "clear");
        MethodInfo die = AccessTools.Method(typeof(Actor), "die",
            new[] { typeof(bool), typeof(AttackType), typeof(bool), typeof(bool) });
        if (_actor == null || _grid == null || _prefab == null || show == null || clear == null || die == null)
            throw new MissingMemberException(nameof(MilitaryCommandStatusPatch));

        MilitaryCommandStatusView.RegisterTooltip();
        Harmony harmony = new Harmony(nameof(MilitaryCommandStatusPatch));
        harmony.Patch(show, prefix: new HarmonyMethod(GetType(), nameof(BindStatus)));
        harmony.Patch(clear, postfix: new HarmonyMethod(GetType(), nameof(ClearStatus)));
        harmony.Patch(die, postfix: new HarmonyMethod(GetType(), nameof(NotifyDeath)));
        _initialized = true;
    }

    private static void BindStatus(UnitStatusContainer __instance)
    {
        Actor actor = (Actor)_actor.GetValue(__instance);
        Transform grid = (Transform)_grid.GetValue(__instance);
        StatusEffectButton prefab = (StatusEffectButton)_prefab.GetValue(__instance);
        if (actor == null || grid == null || prefab == null) return;

        MilitaryCommandStatusView view = __instance.GetComponent<MilitaryCommandStatusView>();
        if (view == null) view = __instance.gameObject.AddComponent<MilitaryCommandStatusView>();
        view.Bind(actor, grid, prefab);
    }

    private static void ClearStatus(UnitStatusContainer __instance)
    {
        MilitaryCommandStatusView view = __instance.GetComponent<MilitaryCommandStatusView>();
        if (view != null) view.Unbind();
    }

    private static void NotifyDeath(Actor __instance)
    {
        if (!__instance.isAlive()) MilitaryCommandService.NotifyAppliedTierChanged(__instance);
    }
}
