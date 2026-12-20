using System;
using System.Collections.Generic;
using Chinese_Name.diagnostics;
using Chinese_Name.ui.kit;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name.map;

// Adapted from Diplomacy Overhaul v0.15.0 by Lapis0x0. See LICENSE.DiplomacyOverhaul.
internal sealed partial class SmoothKingdomBorders : IDisposable
{
    internal delegate bool FadeColors(ZoneCalculator calculator, TileZone zone, ref Color32 fill, ref Color32 outline,
        float time, IMetaObject meta, MetaTypeAsset layer, bool favorite);

    private const int Water = -1;
    private const float ScanInterval = 0.1f;
    private const float PaintInterval = 0.05f;
    private const int WaterAuditParts = 50;
    private static readonly AccessTools.FieldRef<City, Kingdom> CityKingdom =
        AccessTools.FieldRefAccess<City, Kingdom>(nameof(City.kingdom));
    private static readonly AccessTools.FieldRef<City, List<TileZone>> CityZones =
        AccessTools.FieldRefAccess<City, List<TileZone>>(nameof(City.zones));
    private readonly ZoneCalculator _calculator;
    private readonly TileZone[,] _map;
    private readonly Color32[] _pixels;
    private readonly int _width, _height, _columns, _rows;
    private readonly int[] _regions, _tiles, _nextPixel;
    private readonly List<PixelGroup>[] _pixelGroups;
    private readonly bool[] _uniformGroups;
    private int _reusedPixels;

    private struct PixelGroup
    {
        internal int Key, Head, Count;
    }
    private readonly int[][] _affectedCities;
    private readonly Dictionary<City, int> _citySlots = new Dictionary<City, int>();
    private readonly List<CitySlot> _cities = new List<CitySlot> { new CitySlot(null) };
    private readonly Dictionary<IMetaObject, Palette> _palettes = new Dictionary<IMetaObject, Palette>();
    private readonly HashSet<int> _reshape = new HashSet<int>();
    private readonly HashSet<int> _repaint = new HashSet<int>();
    private readonly HashSet<int> _retint = new HashSet<int>();
    private enum TintSource : byte { Siege, Base, Fade, Style, Highlight, Mixed }
    private static readonly string[] TintNames = { "Borders.Tint.Siege", "Borders.Tint.Base", "Borders.Tint.Fade",
        "Borders.Tint.Style", "Borders.Tint.Highlight", "Borders.Tint.Mixed" };
    private readonly int[] _tintCounts = new int[TintNames.Length];
    private TintSource[] _tintSources;
    private readonly Dictionary<IMetaObject, (Color32 fill, Color32 edge, Color32 fadedFill, Color32 fadedEdge)> _inputs = new();
    private readonly List<int> _owners = new List<int>(9);
    private int _waterCursor;
    private bool _painted;
    private float _scanAt, _paintAt;
    private Color32 _cursorColor, _enemyColor, _selectedColor;
    private IMetaObject _cursor;
    private Kingdom _cursorKingdom, _selected;
    private MetaTypeAsset _layer;
    private bool _highlightEnemies;

    private sealed class CitySlot
    {
        internal readonly City City;
        internal readonly HashSet<int> PixelsIn = new HashSet<int>();
        internal Kingdom Kingdom;
        internal IMetaObject Meta;
        internal Palette Colors;
        internal Palette BeforeHighlight;
        internal (Color32 fill, Color32 edge, Color32 fadedFill, Color32 fadedEdge) Inputs;

        internal CitySlot(City city) => City = city;
    }

    private readonly struct Palette
    {
        internal readonly Color32 Fill, Outline, Inner, Rim;

        internal Palette(Color32 fill, Color32 outline, Color32 inner, Color32 rim)
        {
            Fill = fill;
            Outline = outline;
            Inner = inner;
            Rim = rim;
        }

        internal bool Matches(Palette other) =>
            Same(Fill, other.Fill) && Same(Outline, other.Outline) && Same(Inner, other.Inner) && Same(Rim, other.Rim);
    }

    internal SmoothKingdomBorders(ZoneCalculator calculator, TileZone[,] map, Color32[] pixels)
    {
        _calculator = calculator;
        _map = map;
        _pixels = pixels;
        _width = MapBox.width;
        _height = MapBox.height;
        _columns = map.GetLength(0);
        _rows = map.GetLength(1);
        _regions = new int[_columns * _rows];
        _affectedCities = new int[_regions.Length][];
        _tiles = new int[pixels.Length];
        _nextPixel = new int[pixels.Length];
        _pixelGroups = new List<PixelGroup>[_regions.Length];
        _uniformGroups = new bool[_regions.Length];
        _cap = new int[pixels.Length];
        _overlay = new BorderFlipOverlay(calculator);
        for (int zone = 0; zone < _regions.Length; zone++) _reshape.Add(zone);
    }

    internal bool Matches(ZoneCalculator calculator, TileZone[,] map, Color32[] pixels) =>
        ReferenceEquals(_calculator, calculator) && ReferenceEquals(_map, map) && ReferenceEquals(_pixels, pixels);

    internal void InvalidatePalette() => _paintAt = 0f;

    internal static PerfProbe.Scope? MeasurePhase(string name) =>
        RuntimePerformance.Enabled ? PerfProbe.Measure(name) : (PerfProbe.Scope?)null;

    internal bool Draw(float now, bool clearFill, FadeColors fade, MetaTypeAsset layer = null)
    {
        layer ??= MetaTypeLibrary.kingdom;
        bool sampling = RuntimePerformance.Enabled;
        if (sampling)
        {
            RuntimePerformance.Count(layer == MetaTypeLibrary.kingdom ? "Borders.KingdomDraws" :
                layer == MetaTypeLibrary.city ? "Borders.CityDraws" : "Borders.AllianceDraws");
            if (_layer != null && _layer != layer) RuntimePerformance.Count("Borders.LayerSwitches");
        }
        if (_layer != layer)
        {
            ClearFlips();
            ClearSieges();
            _layer = layer;
            _painted = false;
            _cursor = null;
            _cursorKingdom = _selected = null;
            _paintAt = 0f;
            // The layers share geometry and resolve their own owners and colors.
            for (int id = 0; id < _regions.Length; id++) _repaint.Add(id);
        }
        if (now >= _scanAt)
        {
            _scanAt = now + ScanInterval;
            using (MeasurePhase("Borders.Scan")) Scan();
        }
        if (_reshape.Count == 0 && now < _paintAt) return Animate(now);
        _paintAt = now + PaintInterval;
        if (_reshape.Count > 0)
        {
            if (sampling) RuntimePerformance.Count("Borders.ReshapedZones", _reshape.Count);
            using (MeasurePhase("Borders.Shape"))
                foreach (int zone in _reshape) Shape(zone);
            _reshape.Clear();
        }
        if (sampling) _tintSources ??= new TintSource[_regions.Length];
        else _tintSources = null;
        using (MeasurePhase("Borders.Palette")) Recolor(clearFill, fade);
        UpdateWars(now);
        using (MeasurePhase("Borders.Sieges")) UpdateSieges(now, clearFill, fade);
        if (_flipCities.Count > 0)
            using (MeasurePhase("Borders.CaptureFaces")) CaptureOldFaces();
        // Ownership, terrain and war changes invalidate geometry. Hover pulses and other
        // palette changes reuse the tile's owner and edge kind instead of finding its borders again.
        int geometry = _repaint.Count;
        if (sampling && _retint.Count > 0) CountTintSources();
        HashSet<int> painted = _retint;
        if (geometry > 0)
        {
            using (MeasurePhase("Borders.Classify"))
                foreach (int zone in _repaint) ClassifyPixels(zone);
            _repaint.UnionWith(_retint);
            _retint.Clear();
            painted = _repaint;
        }
        if (sampling)
        {
            if (_cursor != null) RuntimePerformance.Count("Borders.HoverPasses");
            if (_selected != null) RuntimePerformance.Count("Borders.SelectedPasses");
            if (_wars.Count > 0) RuntimePerformance.Count("Borders.WarPasses");
            if (_siegeOf.Count > 0) RuntimePerformance.Count("Borders.SiegePasses");
            RuntimePerformance.Count("Borders.ClassifiedZones", geometry);
            RuntimePerformance.Count("Borders.TintOnlyZones", painted.Count - geometry);
        }
        bool changed = !_painted;
        _reusedPixels = 0;
        if (painted.Count > 0)
            using (MeasurePhase("Borders.Paint"))
                foreach (int zone in painted) changed |= Paint(zone);
        if (sampling && _reusedPixels > 0) RuntimePerformance.Count("Borders.ReusedPixels", _reusedPixels);
        if (_flipCities.Count > 0 || _flips.Count > 0 && painted.Count > 0)
            using (MeasurePhase("Borders.PlanFlips")) PlanFlips(now, painted);
        painted.Clear();
        changed |= Animate(now);
        _painted = true;
        return changed;
    }

    internal bool HasFrame(MetaTypeAsset layer) => _painted && _layer == layer;

    public void Dispose()
    {
        ClearFlips();
        _overlay.Dispose();
    }

    internal void Hover(WorldTile tile, QuantumSpriteAsset asset)
    {
        _cursor = tile == null ? null : MetaAt(tile.data.tile_id);
        Kingdom cursorKingdom = KingdomAt(tile);
        _cursorKingdom = Alive(cursorKingdom) ? cursorKingdom : null;
        _cursorColor = asset.color;
        _enemyColor = asset.color_2;
        _highlightEnemies = PlayerConfig.optionBoolEnabled("highlight_kingdom_enemies");
    }

    internal void Select(Kingdom kingdom, QuantumSpriteAsset asset)
    {
        _selected = Alive(kingdom) ? kingdom : null;
        _selectedColor = asset.color;
        _enemyColor = asset.color_2;
    }

    internal bool TryDisplayedZone(WorldTile tile, out TileZone zone, MetaTypeAsset layer = null)
    {
        zone = null;
        if (!_painted || tile?.zone == null || (uint)tile.data.tile_id >= (uint)_tiles.Length) return false;
        layer ??= _layer;
        int index = tile.data.tile_id;
        IMetaObject target = layer == _layer ? MetaAt(index) : ResolveMeta(layer, CityAt(index), KingdomAt(index));
        if (target == null || !target.isAlive()) return true;
        TileZone current = tile.zone;
        if (ZoneMatches(current, layer, target))
        {
            zone = current;
            return true;
        }
        int best = int.MaxValue;
        for (int dy = -BorderGeometry.Reach; dy <= BorderGeometry.Reach; dy++)
        for (int dx = -BorderGeometry.Reach; dx <= BorderGeometry.Reach; dx++)
        {
            TileZone candidate = _calculator.getZone(current.x + dx, current.y + dy);
            int distance = dx * dx + dy * dy;
            if (distance >= best || !ZoneMatches(candidate, layer, target)) continue;
            best = distance;
            zone = candidate;
        }
        // A displayed attacking kingdom can be far away from the occupied city's real zones.
        if (zone == null)
        {
            City anchor = target as City ?? CityAt(index);
            if (anchor != null && !anchor.isRekt())
                foreach (TileZone candidate in CityZones(anchor))
                    if (ZoneMatches(candidate, layer, target)) { zone = candidate; break; }
        }
        return true;
    }

    private static bool ZoneMatches(TileZone zone, MetaTypeAsset layer, IMetaObject target) =>
        zone?.city != null && ReferenceEquals(ResolveMeta(layer, zone.city, CityKingdom(zone.city)), target);

    private static IMetaObject ResolveMeta(MetaTypeAsset layer, City city, Kingdom kingdom)
    {
        if (layer == MetaTypeLibrary.city) return city;
        if (layer == MetaTypeLibrary.alliance)
        {
            Alliance alliance = Alive(kingdom) ? kingdom.getAlliance() : null;
            return alliance == null || alliance.isRekt() ? (IMetaObject)city : alliance;
        }
        return Alive(kingdom) && !kingdom.isNeutral() ? kingdom : null;
    }

    private void Scan()
    {
        List<TileZone> zones = _calculator.zones;
        foreach (TileZone zone in zones)
        {
            City city = zone.city;
            int slot = city.isRekt() ? 0 : GetSlot(city);
            if (_regions[zone.id] == slot) continue;
            _regions[zone.id] = slot;
            MarkAround(zone.id, BorderGeometry.Reach, _reshape);
        }
        int count = Math.Max(1, zones.Count / WaterAuditParts);
        for (int i = 0; i < count; i++)
        {
            if (_waterCursor >= zones.Count) _waterCursor = 0;
            TileZone zone = zones[_waterCursor++];
            foreach (WorldTile tile in zone.tiles)
            {
                if (IsWater(tile) == (_tiles[tile.data.tile_id] == Water)) continue;
                _reshape.Add(zone.id);
                break;
            }
        }
    }

    private static bool IsWater(WorldTile tile)
    {
        TileTypeBase type = tile.Type;
        return type != null && (type.ocean || type.liquid && !type.lava);
    }

    private int GetSlot(City city)
    {
        if (_citySlots.TryGetValue(city, out int slot)) return slot;
        slot = _cities.Count;
        _citySlots.Add(city, slot);
        _cities.Add(new CitySlot(city));
        return slot;
    }

    private void Shape(int id)
    {
        TileZone zone = _map[id % _columns, id / _columns];
        int[] previous = _affectedCities[id];
        if (previous != null)
            foreach (int slot in previous) _cities[slot].PixelsIn.Remove(id);

        int uniform = UniformOwner(zone);
        _owners.Clear();
        foreach (WorldTile tile in zone.tiles)
        {
            int slot = IsWater(tile) ? Water : uniform >= 0 ? uniform :
                BorderGeometry.Owner(tile.x, tile.y, _regions, _columns, _rows);
            _tiles[tile.data.tile_id] = slot;
            if (slot > 0 && !_owners.Contains(slot)) _owners.Add(slot);
        }
        _affectedCities[id] = _owners.ToArray();
        foreach (int slot in _owners) _cities[slot].PixelsIn.Add(id);
        ReshapedSieges(id, previous, _affectedCities[id]);
        MarkAround(id, 1, _repaint);
    }

    private int UniformOwner(TileZone zone)
    {
        int owner = _regions[zone.id];
        for (int dy = -BorderGeometry.Reach; dy <= BorderGeometry.Reach; dy++)
        for (int dx = -BorderGeometry.Reach; dx <= BorderGeometry.Reach; dx++)
        {
            int x = Math.Clamp(zone.x + dx, 0, _columns - 1);
            int y = Math.Clamp(zone.y + dy, 0, _rows - 1);
            if (_regions[x + y * _columns] != owner) return -1;
        }
        return owner;
    }

    private void MarkAround(int id, int radius, HashSet<int> dirty)
    {
        int x0 = id % _columns;
        int y0 = id / _columns;
        for (int y = Math.Max(0, y0 - radius); y <= Math.Min(_rows - 1, y0 + radius); y++)
        for (int x = Math.Max(0, x0 - radius); x <= Math.Min(_columns - 1, x0 + radius); x++)
        {
            int zone = x + y * _columns;
            if (!dirty.Add(zone) && dirty == _retint && _tintSources != null && _tintSources[zone] != TintSource.Siege)
                _tintSources[zone] = TintSource.Mixed;
        }
    }

    private void CountTintSources()
    {
        foreach (int zone in _retint)
        {
            // 围城单独追加的区域保留默认来源。需要重判几何的区域只记入 ClassifiedZones。
            if (!_repaint.Contains(zone)) _tintCounts[(int)_tintSources[zone]]++;
            _tintSources[zone] = TintSource.Siege;
        }
        for (int i = 0; i < _tintCounts.Length; i++)
        {
            if (_tintCounts[i] == 0) continue;
            RuntimePerformance.Count(TintNames[i], _tintCounts[i]);
            _tintCounts[i] = 0;
        }
    }

    private void Recolor(bool clearFill, FadeColors fade)
    {
        _palettes.Clear();
        _inputs.Clear();
        for (int i = 1; i < _cities.Count; i++)
        {
            CitySlot slot = _cities[i];
            if (slot.PixelsIn.Count == 0) continue;
            City city = slot.City;
            List<TileZone> zones = city.isRekt() ? null : CityZones(city);
            Kingdom kingdom = zones == null || zones.Count == 0 ? null : CityKingdom(city);
            if (!Alive(kingdom)) kingdom = null;
            IMetaObject meta = zones?.Count > 0 ? ResolveMeta(_layer, city, kingdom) : null;
            Palette palette = default;
            if (meta != null && !_palettes.TryGetValue(meta, out palette))
            {
                palette = CreatePalette(meta, kingdom, zones[0], clearFill, fade);
                _palettes.Add(meta, palette);
            }
            Palette beforeHighlight = palette;
            if (meta != null) palette = HighlightPalette(palette, meta, kingdom, clearFill);
            bool changedKingdom = !ReferenceEquals(slot.Kingdom, kingdom);
            bool changedOwner = changedKingdom || !ReferenceEquals(slot.Meta, meta);
            TintSource source = TintSource.Highlight;
            if (RuntimePerformance.Enabled && meta != null && _inputs.TryGetValue(meta, out var inputs))
            {
                // 记录调色链中最先发生变化的阶段，包括变化被后续高亮掩盖的帧。
                if (!Same(inputs.fill, slot.Inputs.fill) || !Same(inputs.edge, slot.Inputs.edge))
                    source = TintSource.Base;
                else if (!Same(inputs.fadedFill, slot.Inputs.fadedFill) || !Same(inputs.fadedEdge, slot.Inputs.fadedEdge))
                    source = TintSource.Fade;
                else if (!slot.BeforeHighlight.Matches(beforeHighlight)) source = TintSource.Style;
                slot.Inputs = inputs;
                slot.BeforeHighlight = beforeHighlight;
            }
            if (!changedOwner && slot.Colors.Matches(palette)) continue;
            if (changedKingdom && slot.Kingdom != null && kingdom != null && _layer == MetaTypeLibrary.kingdom)
                NoteFlip(city, kingdom);
            slot.Kingdom = kingdom;
            slot.Meta = meta;
            slot.Colors = palette;
            foreach (int id in slot.PixelsIn)
            {
                if (changedOwner) MarkAround(id, 1, _repaint);
                else if (_retint.Add(id))
                {
                    if (_tintSources != null) _tintSources[id] = source;
                }
                else if (_tintSources != null && _tintSources[id] != source) _tintSources[id] = TintSource.Mixed;
            }
        }
    }

    private Palette CreatePalette(IMetaObject meta, Kingdom kingdom, TileZone anchor, bool clearFill, FadeColors fade)
    {
        ColorAsset colors = meta.getColor();
        Color32 fill = colors.getColorBorderInsideAlpha32();
        Color32 edge = colors.getColorMainSecond32();
        MetaTypeAsset colorLayer = meta is City ? MetaTypeLibrary.city : _layer;
        Color32 baseFill = fill, baseEdge = edge;
        fade(_calculator, anchor, ref fill, ref edge, 0f, meta, colorLayer, meta.isFavorite());
        if (RuntimePerformance.Enabled) _inputs[meta] = (baseFill, baseEdge, fill, edge);
        Color32 ink = clearFill ? Color32.Lerp(edge, UiPalette.MapInkDark, 0.3f) :
            fill.r * 0.2126f + fill.g * 0.7152f + fill.b * 0.0722f >= 40f ?
                Color32.Lerp(UiPalette.MapInkDark, edge, 0.1f) : Color32.Lerp(fill, UiPalette.MapInkLight, 0.45f);
        ink.a = edge.a;
        Color32 rim = Color32.Lerp(fill, edge, 0.5f);
        rim.a = (byte)(clearFill ? edge.a * 0.6f : Math.Min(edge.a, fill.a + 60));
        Color32 inner = Color32.Lerp(fill, UiPalette.MapInkDark, 0.5f);
        inner.a = (byte)(edge.a * 0.6f);
        if (clearFill) fill = default;
        return new Palette(fill, meta is Alliance ? ink : ImperialMapStyles.Outline(ImperialMapStyles.Read(kingdom), ink), inner, rim);
    }

    private Palette HighlightPalette(Palette palette, IMetaObject meta, Kingdom kingdom, bool clearFill)
    {
        Color32 fill = palette.Fill;
        Kingdom enemiesOf = Alive(_selected) ? _selected : _highlightEnemies && Alive(_cursorKingdom) ? _cursorKingdom : null;
        bool selected = Alive(kingdom) && kingdom == _selected;
        if (selected || ReferenceEquals(meta, _cursor))
            fill = Lift(fill, selected ? _selectedColor : _cursorColor, clearFill);
        else if (kingdom != null && Alive(enemiesOf) && kingdom.isEnemy(enemiesOf))
            fill = Lift(fill, _enemyColor, clearFill);
        return new Palette(fill, palette.Outline, palette.Inner, palette.Rim);
    }

    private static Color32 Lift(Color32 fill, Color32 tint, bool clearFill)
    {
        if (clearFill)
        {
            tint.a = 60;
            return tint;
        }
        Color32 result = Color32.Lerp(fill, tint, 0.3f);
        result.a = (byte)Math.Min(255, fill.a + 40);
        return result;
    }

    private void ClassifyPixels(int id)
    {
        var groups = _pixelGroups[id] ??= new List<PixelGroup>(4);
        groups.Clear();
        _uniformGroups[id] = false;
        foreach (WorldTile tile in _map[id % _columns, id / _columns].tiles)
        {
            int index = tile.data.tile_id;
            int slot = DisplayedSlot(index);
            IMetaObject meta = MetaAt(index);
            int key = 0;
            if (slot > 0 && meta != null)
            {
                byte edge = EdgeAt(meta, tile.x, tile.y, index);
                if (edge == EdgeNone && NextToOuter(meta, tile.x, tile.y, index)) edge = EdgeRim;
                // Three low bits store the edge kind; zero owner means a transparent tile.
                key = slot << 3 | edge;
            }
            // 同一块内按城和边缘类型串起像素，沿用原来每像素一个整数的空间。
            int position = 0;
            while (position < groups.Count && groups[position].Key != key) position++;
            if (position == groups.Count) groups.Add(new PixelGroup { Key = key, Head = -1 });
            PixelGroup group = groups[position];
            _nextPixel[index] = group.Head;
            group.Head = index;
            group.Count++;
            groups[position] = group;
        }
    }

    private bool Paint(int id)
    {
        bool changed = false;
        bool uniform = _uniformGroups[id];
        foreach (PixelGroup group in _pixelGroups[id])
        {
            int key = group.Key;
            Color32 color = default;
            if (key != 0)
            {
                Palette palette = _cities[key >> 3].Colors;
                int edge = key & 7;
                color = edge == EdgeOuter ? palette.Outline :
                    edge == EdgeInner ? palette.Inner :
                    edge == EdgeRim ? palette.Rim :
                    edge == EdgeFront ? UiPalette.MapFrontRed : palette.Fill;
                if (edge == EdgeFront) color.a = palette.Outline.a;
            }
            // 整组上次已涂成同色，重判边或易帜写入后才需要逐格核对。
            if (uniform && Same(color, _pixels[group.Head]))
            {
                _reusedPixels += group.Count;
                continue;
            }
            for (int index = group.Head; index >= 0; index = _nextPixel[index])
            {
                if (!uniform && Same(color, _pixels[index])) continue;
                _pixels[index] = color;
                changed = true;
            }
        }
        _uniformGroups[id] = true;
        return changed;
    }

    private const byte EdgeNone = 0, EdgeInner = 1, EdgeOuter = 2, EdgeFront = 3, EdgeRim = 4;

    private byte EdgeAt(IMetaObject meta, int x, int y, int index)
    {
        byte edge = EdgeNone;
        if (x > 0) edge = Math.Max(edge, Classify(meta, index, index - 1));
        if (x + 1 < _width) edge = Math.Max(edge, Classify(meta, index, index + 1));
        if (y > 0) edge = Math.Max(edge, Classify(meta, index, index - _width));
        if (y + 1 < _height) edge = Math.Max(edge, Classify(meta, index, index + _width));
        return edge;
    }

    private byte Classify(IMetaObject meta, int index, int neighbor)
    {
        if (_tiles[neighbor] == Water || ReferenceEquals(meta, MetaAt(neighbor))) return EdgeNone;
        Kingdom a = KingdomAt(index), b = KingdomAt(neighbor);
        if (a != null && b != null && a != b && AtWar(a, b)) return EdgeFront;
        if (meta is City && a != null && ReferenceEquals(a, b))
            return DisplayedSlot(index) < DisplayedSlot(neighbor) ? EdgeInner : EdgeNone;
        return EdgeOuter;
    }

    private bool NextToOuter(IMetaObject meta, int x, int y, int index) =>
        x > 0 && SameMetaOuter(meta, x - 1, y, index - 1) ||
        x + 1 < _width && SameMetaOuter(meta, x + 1, y, index + 1) ||
        y > 0 && SameMetaOuter(meta, x, y - 1, index - _width) ||
        y + 1 < _height && SameMetaOuter(meta, x, y + 1, index + _width);

    private bool SameMetaOuter(IMetaObject meta, int x, int y, int index) =>
        ReferenceEquals(meta, MetaAt(index)) && EdgeAt(meta, x, y, index) >= EdgeOuter;

    private Kingdom KingdomAt(WorldTile tile) =>
        tile != null && (uint)tile.data.tile_id < (uint)_tiles.Length ? KingdomAt(tile.data.tile_id) : null;

    private int DisplayedSlot(int index) => _tiles[index] <= 0 ? 0 :
        _cap[index] != 0 ? _sieges[_cap[index] - 1].Meta : _tiles[index];

    private City CityAt(int index)
    {
        int slot = DisplayedSlot(index);
        return slot > 0 ? _cities[slot].City : null;
    }

    private Kingdom KingdomAt(int index)
    {
        int slot = DisplayedSlot(index);
        return slot > 0 ? _cities[slot].Kingdom : null;
    }

    private IMetaObject MetaAt(int index)
    {
        return _cities[DisplayedSlot(index)].Meta;
    }

    private static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
}
