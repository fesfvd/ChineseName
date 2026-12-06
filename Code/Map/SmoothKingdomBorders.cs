using System;
using System.Collections.Generic;
using Chinese_Name.ui.kit;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name.map;

// Adapted from Diplomacy Overhaul v0.15.0 by Lapis0x0. See LICENSE.DiplomacyOverhaul.
internal sealed class SmoothKingdomBorders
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
    private readonly int[] _regions, _tiles;
    private readonly int[][] _affectedCities;
    private readonly Dictionary<City, int> _citySlots = new Dictionary<City, int>();
    private readonly List<CitySlot> _cities = new List<CitySlot> { new CitySlot(null) };
    private readonly Dictionary<Kingdom, Palette> _palettes = new Dictionary<Kingdom, Palette>();
    private readonly HashSet<int> _reshape = new HashSet<int>();
    private readonly HashSet<int> _repaint = new HashSet<int>();
    private readonly List<int> _owners = new List<int>(9);
    private int _waterCursor;
    private bool _painted;
    private float _scanAt, _paintAt;
    private Color32 _cursorColor, _enemyColor, _selectedColor;
    private Kingdom _cursor, _selected;
    private bool _highlightEnemies;

    private sealed class CitySlot
    {
        internal readonly City City;
        internal readonly HashSet<int> PixelsIn = new HashSet<int>();
        internal Kingdom Kingdom;
        internal Palette Colors;

        internal CitySlot(City city) => City = city;
    }

    private readonly struct Palette
    {
        internal readonly Color32 Fill, Outline, Rim;

        internal Palette(Color32 fill, Color32 outline, Color32 rim)
        {
            Fill = fill;
            Outline = outline;
            Rim = rim;
        }

        internal bool Matches(Palette other) =>
            Same(Fill, other.Fill) && Same(Outline, other.Outline) && Same(Rim, other.Rim);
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
        for (int zone = 0; zone < _regions.Length; zone++) _reshape.Add(zone);
    }

    internal bool Matches(ZoneCalculator calculator, TileZone[,] map, Color32[] pixels) =>
        ReferenceEquals(_calculator, calculator) && ReferenceEquals(_map, map) && ReferenceEquals(_pixels, pixels);

    internal void InvalidatePalette() => _paintAt = 0f;

    internal bool Draw(float now, bool clearFill, FadeColors fade)
    {
        if (now >= _scanAt)
        {
            _scanAt = now + ScanInterval;
            Scan();
        }
        if (_reshape.Count == 0 && now < _paintAt) return false;
        _paintAt = now + PaintInterval;
        foreach (int zone in _reshape) Shape(zone);
        _reshape.Clear();
        Recolor(clearFill, fade);
        bool changed = !_painted;
        foreach (int zone in _repaint) changed |= Paint(zone);
        _repaint.Clear();
        _painted = true;
        return changed;
    }

    internal void Hover(WorldTile tile, QuantumSpriteAsset asset)
    {
        _cursor = KingdomAt(tile);
        _cursorColor = asset.color;
        _enemyColor = asset.color_2;
        _highlightEnemies = PlayerConfig.optionBoolEnabled("highlight_kingdom_enemies");
    }

    internal void Select(Kingdom kingdom, QuantumSpriteAsset asset)
    {
        _selected = kingdom;
        _selectedColor = asset.color;
        _enemyColor = asset.color_2;
    }

    internal bool TryDisplayedZone(WorldTile tile, out TileZone zone)
    {
        zone = null;
        if (!_painted || tile?.zone == null || (uint)tile.data.tile_id >= (uint)_tiles.Length) return false;
        Kingdom kingdom = KingdomAt(tile);
        if (kingdom == null || kingdom.isNeutral()) return true;
        TileZone current = tile.zone;
        if (current.city != null && ReferenceEquals(CityKingdom(current.city), kingdom))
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
            if (distance >= best || candidate?.city == null || !ReferenceEquals(CityKingdom(candidate.city), kingdom)) continue;
            best = distance;
            zone = candidate;
        }
        return true;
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
            dirty.Add(x + y * _columns);
    }

    private void Recolor(bool clearFill, FadeColors fade)
    {
        _palettes.Clear();
        for (int i = 1; i < _cities.Count; i++)
        {
            CitySlot slot = _cities[i];
            if (slot.PixelsIn.Count == 0) continue;
            City city = slot.City;
            List<TileZone> zones = city.isRekt() ? null : CityZones(city);
            Kingdom kingdom = zones == null || zones.Count == 0 ? null : CityKingdom(city);
            if (kingdom != null && !kingdom.isAlive()) kingdom = null;
            Palette palette = default;
            if (kingdom != null && !_palettes.TryGetValue(kingdom, out palette))
            {
                palette = CreatePalette(kingdom, zones[0], clearFill, fade);
                _palettes.Add(kingdom, palette);
            }
            bool changedKingdom = !ReferenceEquals(slot.Kingdom, kingdom);
            if (!changedKingdom && slot.Colors.Matches(palette)) continue;
            slot.Kingdom = kingdom;
            slot.Colors = palette;
            foreach (int id in slot.PixelsIn)
            {
                if (changedKingdom) MarkAround(id, 1, _repaint);
                else _repaint.Add(id);
            }
        }
    }

    private Palette CreatePalette(Kingdom kingdom, TileZone anchor, bool clearFill, FadeColors fade)
    {
        ColorAsset colors = kingdom.getColor();
        Color32 fill = colors.getColorBorderInsideAlpha32();
        Color32 edge = colors.getColorMainSecond32();
        fade(_calculator, anchor, ref fill, ref edge, 0f, kingdom, MetaTypeLibrary.kingdom, kingdom.isFavorite());
        Color32 ink = clearFill ? Color32.Lerp(edge, UiPalette.MapInkDark, 0.3f) :
            fill.r * 0.2126f + fill.g * 0.7152f + fill.b * 0.0722f >= 40f ?
                Color32.Lerp(UiPalette.MapInkDark, edge, 0.1f) : Color32.Lerp(fill, UiPalette.MapInkLight, 0.45f);
        ink.a = edge.a;
        Color32 rim = Color32.Lerp(fill, edge, 0.5f);
        rim.a = (byte)(clearFill ? edge.a * 0.6f : Math.Min(edge.a, fill.a + 60));
        if (clearFill) fill = default;
        Kingdom enemiesOf = _selected ?? (_highlightEnemies ? _cursor : null);
        if (kingdom == _selected || kingdom == _cursor)
            fill = Lift(fill, kingdom == _selected ? _selectedColor : _cursorColor, clearFill);
        else if (enemiesOf != null && kingdom.isEnemy(enemiesOf))
            fill = Lift(fill, _enemyColor, clearFill);
        return new Palette(fill, ImperialMapStyles.Outline(ImperialMapStyles.Read(kingdom), ink), rim);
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

    private bool Paint(int id)
    {
        bool changed = false;
        foreach (WorldTile tile in _map[id % _columns, id / _columns].tiles)
        {
            int index = tile.data.tile_id;
            int slot = _tiles[index];
            Color32 color = default;
            if (slot > 0 && _cities[slot].Kingdom is Kingdom kingdom)
            {
                Palette palette = _cities[slot].Colors;
                color = IsOuter(kingdom, tile.x, tile.y, index) ? palette.Outline :
                    NextToOuter(kingdom, tile.x, tile.y, index) ? palette.Rim : palette.Fill;
            }
            if (Same(color, _pixels[index])) continue;
            _pixels[index] = color;
            changed = true;
        }
        return changed;
    }

    private bool IsOuter(Kingdom kingdom, int x, int y, int index) =>
        x > 0 && OtherLand(kingdom, index - 1) || x + 1 < _width && OtherLand(kingdom, index + 1) ||
        y > 0 && OtherLand(kingdom, index - _width) || y + 1 < _height && OtherLand(kingdom, index + _width);

    private bool NextToOuter(Kingdom kingdom, int x, int y, int index) =>
        x > 0 && SameKingdomOuter(kingdom, x - 1, y, index - 1) ||
        x + 1 < _width && SameKingdomOuter(kingdom, x + 1, y, index + 1) ||
        y > 0 && SameKingdomOuter(kingdom, x, y - 1, index - _width) ||
        y + 1 < _height && SameKingdomOuter(kingdom, x, y + 1, index + _width);

    private bool SameKingdomOuter(Kingdom kingdom, int x, int y, int index) =>
        ReferenceEquals(kingdom, KingdomAt(index)) && IsOuter(kingdom, x, y, index);

    private bool OtherLand(Kingdom kingdom, int index) =>
        _tiles[index] != Water && !ReferenceEquals(kingdom, KingdomAt(index));

    private Kingdom KingdomAt(WorldTile tile) =>
        tile != null && (uint)tile.data.tile_id < (uint)_tiles.Length ? KingdomAt(tile.data.tile_id) : null;

    private Kingdom KingdomAt(int index) => _tiles[index] > 0 ? _cities[_tiles[index]].Kingdom : null;

    private static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
}
