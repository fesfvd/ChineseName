using System;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.map;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name.patches;

public sealed class BattlefieldMapPatch : IPatch
{
    private static bool _installed;
    private static Func<PlayerControl, bool> _canInspect;
    private static Func<bool> _inputHappening;
    private static AccessTools.FieldRef<PlayerControl, double> _lastUiTouch;

    public void Initialize()
    {
        if (_installed || !LineageRules.ARMY_CAMPAIGN_ENABLED) return;
        _lastUiTouch = AccessTools.FieldRefAccess<PlayerControl, double>("_last_time_touched_ui");
        _canInspect = AccessTools.MethodDelegate<Func<PlayerControl, bool>>(
            AccessTools.Method(typeof(PlayerControl), "canInspectUnitWithCurrentPower"));
        _inputHappening = AccessTools.MethodDelegate<Func<bool>>(
            AccessTools.Method(typeof(CursorTooltipHelper), "isInputHappening"));
        var harmony = new Harmony(nameof(BattlefieldMapPatch));
        try
        {
            harmony.Patch(AccessTools.Method(typeof(MapBox), "Update"),
                postfix: new HarmonyMethod(GetType(), nameof(Update)));
            harmony.Patch(AccessTools.Method(typeof(PlayerControl), "tryToMoveSelectedUnits"),
                prefix: new HarmonyMethod(GetType(), nameof(Inspect)));
            harmony.Patch(AccessTools.Method(typeof(CursorTooltipHelper), nameof(CursorTooltipHelper.update)),
                prefix: new HarmonyMethod(GetType(), nameof(Hover)));
            ImperialCeremonyEvents.OnWorldReset += BattlefieldOverlay.Reset;
            _installed = true;
        }
        catch
        {
            harmony.UnpatchSelf();
            throw;
        }
    }

    private static void Update(MapBox __instance) => BattlefieldOverlay.Update(__instance);

    private static bool Inspect(PlayerControl __instance, bool ___already_used_zoom, bool ___already_used_camera_drag,
        ref float ___inspect_timer_click, ref bool __result)
    {
        if (!BattlefieldOverlay.Enabled || !InputHelpers.mouseSupported || !InputHelpers.GetMouseButtonUp(1))
            return true;

        MapBox world = World.world;
        if (world.isBusyWithUI() || MoveCamera.camera_drag_activated ||
            MoveCamera.inSpectatorMode() || ___already_used_zoom || ___already_used_camera_drag ||
            ___inspect_timer_click > .15f || __instance.isActionHappening() ||
            world.getCurSessionTime() - _lastUiTouch(__instance) < .2 ||
            __instance.getDistanceBetweenOriginAndCurrentTouch() >= 20f ||
            !_canInspect(__instance) || !DebugConfig.isOn(DebugOption.InspectObjectsOnClick))
        {
            BattlefieldOverlay.CancelRightClick();
            return true;
        }
        if (!BattlefieldOverlay.HandleRightClick(__instance.getMouseTilePosCachedFrame())) return true;
        ___inspect_timer_click = 0f;
        __result = true;
        return false;
    }

    private static bool Hover()
    {
        if (BattlefieldOverlay.Enabled && InputHelpers.mouseSupported && !World.world.isBusyWithUI() &&
            !_inputHappening() && PlayerConfig.optionBoolEnabled("tooltip_zones"))
            return !BattlefieldOverlay.Hover(World.world.getMouseTilePosCachedFrame());
        BattlefieldOverlay.HideHover();
        return true;
    }
}
