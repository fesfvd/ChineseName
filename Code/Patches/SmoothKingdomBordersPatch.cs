using System;
using System.Reflection;
using Chinese_Name.lineage;
using Chinese_Name.diagnostics;
using Chinese_Name.map;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name.patches;

public sealed class SmoothKingdomBordersPatch : IPatch
{
    private static AccessTools.FieldRef<ZoneCalculator, TileZone[,]> _map;
    private static AccessTools.FieldRef<MapLayer, Color32[]> _pixels;
    private static AccessTools.FieldRef<ZoneCalculator, MetaTypeAsset> _mode;
    private static AccessTools.FieldRef<ZoneCalculator, HashSetTileZone> _cleanup;
    private static Action<MapLayer> _upload;
    private static SmoothKingdomBorders.FadeColors _fade;
    private static SmoothKingdomBorders _renderer;
    private static MetaTypeAsset _allianceTooltipAsset;
    private static bool _installed, _failed;
    private static MethodInfo _redraw;
    private static readonly AccessTools.FieldRef<MapBox, ZoneCalculator> WorldCalculator =
        AccessTools.FieldRefAccess<MapBox, ZoneCalculator>("zone_calculator");

    internal static ZoneCalculator CurrentCalculator => World.world == null ? null : WorldCalculator(World.world);

    public void Initialize()
    {
        if (_installed) return;
        _redraw = AccessTools.Method(typeof(ZoneCalculator), "redrawZones");
        _map = AccessTools.FieldRefAccess<ZoneCalculator, TileZone[,]>("map");
        _pixels = AccessTools.FieldRefAccess<MapLayer, Color32[]>("pixels");
        _mode = AccessTools.FieldRefAccess<ZoneCalculator, MetaTypeAsset>("_mode_asset");
        _cleanup = AccessTools.FieldRefAccess<ZoneCalculator, HashSetTileZone>("_to_clean_up");
        _upload = AccessTools.MethodDelegate<Action<MapLayer>>(AccessTools.Method(typeof(MapLayer), "updatePixels"));
        _fade = AccessTools.MethodDelegate<SmoothKingdomBorders.FadeColors>(
            AccessTools.Method(typeof(ZoneCalculator), "checkFadeAndSelectionColors"));

        var harmony = new Harmony("yimi.chinesename.smooth_kingdom_borders");
        harmony.Patch(_redraw, prefix: new HarmonyMethod(typeof(SmoothKingdomBordersPatch), nameof(BeforeRedraw))
        {
            priority = Priority.First + 2,
            before = new[] { DiplomacyOverhaulBorderCompat.Owner }
        });
        Patch(harmony, AccessTools.Method(typeof(MetaTypeLibrary), "checkCursorTooltipDefault"), nameof(BeforeTooltip));
        Patch(harmony, AccessTools.Method(typeof(ActionLibrary), nameof(ActionLibrary.inspectKingdom)), nameof(BeforeInspectKingdom));
        Patch(harmony, AccessTools.Method(typeof(ActionLibrary), nameof(ActionLibrary.inspectCity)), nameof(BeforeInspectCity));
        Patch(harmony, AccessTools.Method(typeof(ActionLibrary), nameof(ActionLibrary.inspectAlliance)), nameof(BeforeInspectAlliance));
        Patch(harmony, AccessTools.Method(typeof(QuantumSpriteLibrary), "drawCursorZones"), nameof(BeforeHover));
        Patch(harmony, AccessTools.Method(typeof(QuantumSpriteLibrary), "drawSelectedKingdomZones"), nameof(BeforeSelected));
        Patch(harmony, AccessTools.Method(typeof(QuantumSpriteLibrary), "drawCapturingZones"), nameof(BeforeCapturing));
        harmony.Patch(AccessTools.Method(typeof(ZoneCalculator), "checkCursorNanoObject"),
            postfix: new HarmonyMethod(typeof(SmoothKingdomBordersPatch), nameof(AfterCursor)));
        ImperialCeremonyEvents.OnWorldReset += ResetForWorld;
        _installed = true;
    }

    private static void Patch(Harmony harmony, MethodInfo target, string prefix) =>
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(SmoothKingdomBordersPatch), prefix));

    /// <summary>换图或读档后重试平滑渲染；同一张图内的异常仍只停用本图。</summary>
    private static void ResetForWorld()
    {
        _failed = false;
        DropRenderer();
    }

    private static void DropRenderer()
    {
        _renderer?.Dispose();
        _renderer = null;
    }

    internal static bool InvalidatePalette()
    {
        if (_renderer == null) return false;
        _renderer.InvalidatePalette();
        return true;
    }

    private static bool Handles(MetaTypeAsset asset) =>
        asset != null && (asset == MetaTypeLibrary.kingdom || asset == MetaTypeLibrary.city || asset == MetaTypeLibrary.alliance) &&
        asset.getZoneOptionState() == 0;

    private static bool HasFrame(MetaTypeAsset asset)
    {
        ZoneCalculator calculator = CurrentCalculator;
        return _renderer != null && calculator != null && !SmoothLoader.isLoading() &&
            Handles(asset) && asset == _mode(calculator) && _renderer.HasFrame(asset) &&
            _renderer.Matches(calculator, _map(calculator), _pixels(calculator));
    }

    private static bool BeforeRedraw(ZoneCalculator __instance)
    {
        if (SmoothLoader.isLoading()) return _renderer == null;
        try
        {
            bool foreign;
            using (SmoothKingdomBorders.MeasurePhase("Borders.Compatibility"))
                foreign = DiplomacyOverhaulBorderCompat.YieldRendering(_redraw);
            TileZone[,] map = _map(__instance);
            Color32[] pixels = _pixels(__instance);
            if (_renderer != null && !_renderer.Matches(__instance, map, pixels)) DropRenderer();
            if (foreign || _failed || !NameModeSettings.SmoothKingdomBordersEnabled ||
                !Handles(_mode(__instance)) || map == null || pixels == null || __instance.zones.Count == 0 ||
                (long)MapBox.width * MapBox.height != pixels.Length ||
                map.GetLength(0) * BorderGeometry.ZoneSize != MapBox.width ||
                map.GetLength(1) * BorderGeometry.ZoneSize != MapBox.height)
            {
                Release(__instance);
                return true;
            }

            if (_renderer == null)
            {
                using var timing = SmoothKingdomBorders.MeasurePhase("Borders.Initialize");
                _renderer = new SmoothKingdomBorders(__instance, map, pixels);
                __instance.dirtyAndClear();
                _cleanup(__instance).Clear();
                Array.Clear(pixels, 0, pixels.Length);
            }
            MetaTypeAsset layer = _mode(__instance);
            if (layer == MetaTypeLibrary.alliance) BindAllianceTooltip(layer);
            using (PerfProbe.Measure("Borders.DrawAndUpload"))
                if (_renderer.Draw(Time.unscaledTime, MapBox.isRenderGameplay(), _fade, layer))
                    using (SmoothKingdomBorders.MeasurePhase("Borders.Upload")) _upload(__instance);
            return false;
        }
        catch (Exception error)
        {
            _failed = true;
            ModClass.LogWarning("平滑国境本次运行已停用：" + error);
            try { Release(__instance); }
            catch (Exception releaseError) { ModClass.LogWarning("平滑国境归还原版失败：" + releaseError); }
            return true;
        }
    }

    private static void Release(ZoneCalculator calculator)
    {
        if (_renderer == null) return;
        using var timing = SmoothKingdomBorders.MeasurePhase("Borders.Release");
        DropRenderer();
        Color32[] pixels = _pixels(calculator);
        Array.Clear(pixels, 0, pixels.Length);
        using (SmoothKingdomBorders.MeasurePhase("Borders.ClearUpload")) _upload(calculator);
        foreach (TileZone zone in calculator.zones) zone.resetRenderHelpers();
        calculator.dirtyAndClear();
        _cleanup(calculator).Clear();
    }

    private static bool BeforeTooltip(ref TileZone pTile, MetaTypeAsset pAsset, ref bool __result)
    {
        if (!HasFrame(pAsset) || !_renderer.TryDisplayedZone(World.world.getMouseTilePosCachedFrame(), out TileZone zone))
            return true;
        if (zone == null)
        {
            __result = false;
            return false;
        }
        pTile = zone;
        return true;
    }

    private static void BindAllianceTooltip(MetaTypeAsset layer)
    {
        if (_allianceTooltipAsset == layer) return;
        // The alliance asset has its own tooltip delegate, bypassing the default helper.
        var original = layer.check_cursor_tooltip;
        layer.check_cursor_tooltip = (zone, asset, option) =>
        {
            bool result = false;
            return BeforeTooltip(ref zone, asset, ref result) ? original(zone, asset, option) : result;
        };
        _allianceTooltipAsset = layer;
    }

    private static void BeforeInspectKingdom(ref WorldTile pTile) => RemapInspection(ref pTile, MetaTypeLibrary.kingdom);

    private static void BeforeInspectCity(ref WorldTile pTile) => RemapInspection(ref pTile, MetaTypeLibrary.city);

    private static void BeforeInspectAlliance(ref WorldTile pTile) => RemapInspection(ref pTile, MetaTypeLibrary.alliance);

    private static void RemapInspection(ref WorldTile tile, MetaTypeAsset target)
    {
        if (HasFrame(World.world?.getCachedMapMetaAsset()) && _renderer.TryDisplayedZone(tile, out TileZone zone, target))
            tile = zone?.centerTile;
    }

    private static bool BeforeCapturing() => !HasFrame(World.world?.getCachedMapMetaAsset());

    private static bool BeforeHover(QuantumSpriteAsset pAsset)
    {
        if (!HasFrame(World.world?.getCachedMapMetaAsset())) return true;
        WorldTile tile = !World.world.isBusyWithUI() && InputHelpers.mouseSupported && Zones.showMapBorders()
            ? World.world.getMouseTilePosCachedFrame() : null;
        _renderer.Hover(tile, pAsset);
        return false;
    }

    private static bool BeforeSelected(QuantumSpriteAsset pAsset)
    {
        if (!HasFrame(World.world?.getCachedMapMetaAsset())) return true;
        Kingdom kingdom = World.world.isSelectedPower("relations") ? SelectedMetas.selected_kingdom : null;
        _renderer.Select(kingdom, pAsset);
        return false;
    }

    private static void AfterCursor(ref NanoObject ____cursor_nano_object, ref bool ____selection_changed_dirty)
    {
        if (!MapBox.isRenderMiniMap() || World.world == null || World.world.isOverUI() ||
            !HasFrame(World.world.getCachedMapMetaAsset()) ||
            !_renderer.TryDisplayedZone(World.world.getMouseTilePosCachedFrame(), out TileZone zone)) return;
        MetaTypeAsset layer = World.world.getCachedMapMetaAsset();
        NanoObject next = zone == null ? null : layer.tile_get_metaobject?.Invoke(zone, 0) as NanoObject;
        if (next == ____cursor_nano_object) return;
        ____cursor_nano_object = next;
        ____selection_changed_dirty = true;
    }
}
