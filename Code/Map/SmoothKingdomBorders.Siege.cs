using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name.map;

// Adapted from Diplomacy Overhaul by Lapis0x0, through e58b347/e501cef. See LICENSE.DiplomacyOverhaul.
internal sealed partial class SmoothKingdomBorders
{
    private const int FrontMemoryYears = 5;
    private const float MemoMinTrust = 0.35f, ReaxisTrust = 0.5f, ReaxisDot = -0.2f;
    private const float RetreatRate = 0.6f, FrontWobble = 0.12f;
    private static readonly AccessTools.FieldRef<City, Kingdom> CapturedBy =
        AccessTools.FieldRefAccess<City, Kingdom>("being_captured_by");
    private static readonly Func<MapBox, bool> IsPaused =
        AccessTools.MethodDelegate<Func<MapBox, bool>>(AccessTools.Method(typeof(MapBox), "isPaused"));
    private readonly int[] _cap;
    private readonly List<Siege> _sieges = new List<Siege>();
    private readonly Stack<int> _freeSieges = new Stack<int>();
    private readonly Dictionary<City, int> _siegeOf = new Dictionary<City, int>();
    private readonly List<City> _endedSieges = new List<City>();
    private readonly HashSet<int> _touched = new HashSet<int>();
    private HashSet<(long, long)> _wars = new HashSet<(long, long)>(), _nextWars = new HashSet<(long, long)>();
    private readonly HashSet<long> _warChanged = new HashSet<long>();
    private readonly Dictionary<City, FrontMemo> _fronts = new Dictionary<City, FrontMemo>();
    private readonly List<City> _staleFronts = new List<City>();
    private readonly HashSet<TileZone> _contact = new HashSet<TileZone>();
    private float _warAt, _siegeAt;

    private sealed class Siege
    {
        internal City City;
        internal Kingdom By, Defender;
        internal int Slot, Meta, Shown;
        internal IMetaObject DisplayOwner;
        internal int[] Tiles = Array.Empty<int>();
        internal float[] Keys = Array.Empty<float>();
        internal Vector2 Center, Direction;
        internal float Trust, Radius, Min, Span, Progress;
        internal bool Aimed, Fresh = true;
        internal bool Rebuild = true;
        internal Palette Colors;
    }

    private sealed class FrontMemo
    {
        internal Vector2 Direction;
        internal float Trust;
        internal Kingdom Attacker, Defender;
        internal NanoObject AttackCamp, DefendCamp;
        internal double At;
    }

    private static bool Alive(Kingdom kingdom) =>
        kingdom != null && kingdom.data != null && !kingdom.isRekt();

    private bool AtWar(Kingdom a, Kingdom b) =>
        Alive(a) && Alive(b) && _wars.Contains(a.id < b.id ? (a.id, b.id) : (b.id, a.id));

    private void ClearSieges()
    {
        Array.Clear(_cap, 0, _cap.Length);
        _sieges.Clear();
        _freeSieges.Clear();
        _siegeOf.Clear();
        // Keep direction memory across layer switches. A new world gets a new renderer.
    }

    private void MarkSlot(int slot)
    {
        foreach (int id in _cities[slot].PixelsIn) MarkAround(id, 1, _repaint);
    }

    private void UpdateWars(float now)
    {
        if (now < _warAt) return;
        using var timing = MeasurePhase("Borders.Wars");
        _warAt = now + 1f;
        PruneFronts();
        _nextWars.Clear();
        foreach (War war in World.world.wars)
        {
            if (war == null || war.hasEnded()) continue;
            foreach (Kingdom a in war.getAttackers())
            {
                if (!Alive(a)) continue;
                foreach (Kingdom b in war.getDefenders())
                    if (Alive(b) && a != b)
                        _nextWars.Add(a.id < b.id ? (a.id, b.id) : (b.id, a.id));
            }
        }
        if (_wars.SetEquals(_nextWars)) return;
        _warChanged.Clear();
        foreach ((long a, long b) in _wars)
            if (!_nextWars.Contains((a, b))) { _warChanged.Add(a); _warChanged.Add(b); }
        foreach ((long a, long b) in _nextWars)
            if (!_wars.Contains((a, b))) { _warChanged.Add(a); _warChanged.Add(b); }
        (_wars, _nextWars) = (_nextWars, _wars);
        for (int slot = 1; slot < _cities.Count; slot++)
            if (_cities[slot].Kingdom is Kingdom kingdom && Alive(kingdom) && _warChanged.Contains(kingdom.id))
                MarkFrontier(slot);
        foreach (Siege siege in _sieges)
            if (siege != null && Alive(siege.By) && _warChanged.Contains(siege.By.id)) MarkSlot(siege.Slot);
    }

    private void MarkFrontier(int slot)
    {
        Kingdom kingdom = _cities[slot].Kingdom;
        if (!Alive(kingdom)) return;
        foreach (int id in _cities[slot].PixelsIn)
            if (TouchesChanged(id, kingdom)) MarkAround(id, 1, _repaint);
    }

    private bool TouchesChanged(int id, Kingdom kingdom)
    {
        int zx = id % _columns, zy = id / _columns;
        for (int y = Math.Max(0, zy - 1); y <= Math.Min(_rows - 1, zy + 1); y++)
        for (int x = Math.Max(0, zx - 1); x <= Math.Min(_columns - 1, zx + 1); x++)
        {
            int[] owners = _affectedCities[x + y * _columns];
            if (owners == null) continue;
            foreach (int owner in owners)
                if (_cities[owner].Kingdom is Kingdom other && Alive(other) && other != kingdom &&
                    _warChanged.Contains(other.id))
                    return true;
        }
        return false;
    }

    private static bool Capturing(City city, out Kingdom by)
    {
        by = city.isRekt() ? null : CapturedBy(city);
        Kingdom owner = city.isRekt() ? null : CityKingdom(city);
        return Alive(by) && Alive(owner) && !by.isNeutral() && by != owner &&
            by.isEnemy(owner) && city.last_visual_capture_ticks > 0 && CityZones(city).Count > 0;
    }

    private bool AdvanceSiege(Siege siege, float dt)
    {
        City city = siege.City;
        if (city.isRekt() || !city.hasZones() || !Alive(siege.By)) return false;
        Kingdom owner = CityKingdom(city);
        if (owner != siege.Defender || !Alive(owner)) return false;
        Kingdom by = CapturedBy(city);
        if (by != null && by != siege.By) return false;
        float visual = Mathf.Clamp01(city.last_visual_capture_ticks / 100f);
        bool enemy = siege.By.isEnemy(owner);
        if (by != null && enemy)
        {
            // The visual counter can still contain the previous attack's retreat.
            if (siege.Fresh)
            {
                float ticks = Mathf.Clamp01(city.getCaptureTicks() / 100f);
                if (visual > ticks + 0.01f) visual = ticks;
                else siege.Fresh = false;
            }
            siege.Progress = visual;
        }
        else
        {
            float target = by == null && enemy ? Math.Min(visual, siege.Progress) : 0f;
            siege.Progress = Mathf.MoveTowards(siege.Progress, target, RetreatRate * dt);
        }
        return siege.Progress > 0f;
    }

    private void UpdateSieges(float now, bool clearFill, FadeColors fade)
    {
        float dt = IsPaused(World.world) ? 0f : Math.Min(now - _siegeAt, 0.5f);
        _siegeAt = now;
        _endedSieges.Clear();
        foreach (KeyValuePair<City, int> pair in _siegeOf)
            if (!AdvanceSiege(_sieges[pair.Value - 1], dt)) _endedSieges.Add(pair.Key);
        foreach (City city in _endedSieges) EndSiege(city);

        for (int slot = 1; slot < _cities.Count; slot++)
        {
            City city = _cities[slot].City;
            if (_cities[slot].PixelsIn.Count == 0) continue;
            if (!_siegeOf.TryGetValue(city, out int id))
            {
                if (!Capturing(city, out Kingdom by)) continue;
                id = _freeSieges.Count > 0 ? _freeSieges.Pop() : _sieges.Count + 1;
                var created = new Siege { City = city, By = by, Defender = CityKingdom(city), Slot = slot };
                if (id > _sieges.Count) _sieges.Add(created);
                else _sieges[id - 1] = created;
                _siegeOf.Add(city, id);
                BuildSiege(created);
                if (!AdvanceSiege(created, 0f))
                {
                    EndSiege(city);
                    continue;
                }
                // Do not remember a zero-tick attempt: its residual visual counter must
                // still be treated as fresh on the next frame.
                _fronts[city] = new FrontMemo
                {
                    Direction = created.Direction, Trust = created.Trust,
                    Attacker = created.By, Defender = created.Defender,
                    AttackCamp = FrontCamp(created.By), DefendCamp = FrontCamp(created.Defender),
                    At = World.world.getCurWorldTime()
                };
            }
            Siege siege = _sieges[id - 1];
            City anchorCity = AttackingCity(siege.By);
            int meta = anchorCity == null ? 0 : GetSlot(anchorCity);
            IMetaObject attacker = ResolveMeta(_layer, anchorCity, siege.By);
            if (meta > 0)
            {
                if (!_palettes.TryGetValue(attacker, out Palette palette))
                {
                    palette = CreatePalette(attacker, siege.By, CityZones(anchorCity)[0], clearFill, fade);
                    _palettes.Add(attacker, palette);
                }
                _cities[meta].Kingdom = siege.By;
                _cities[meta].Meta = attacker;
                _cities[meta].Colors = HighlightPalette(palette, attacker, siege.By, clearFill);
            }
            if (siege.Meta != meta)
            {
                Retreat(siege, id, 0);
                siege.Meta = meta;
            }
            if (siege.Rebuild)
            {
                Retreat(siege, id, 0);
                BuildSiege(siege);
            }
            int shown = meta == 0 ? 0 : CountSiege(siege.Keys, siege.Progress);
            if (shown != siege.Shown) Retreat(siege, id, shown);
            if (!ReferenceEquals(siege.DisplayOwner, attacker))
            {
                siege.DisplayOwner = attacker;
                MarkSlot(slot);
            }
            if (meta > 0 && !siege.Colors.Matches(_cities[meta].Colors))
            {
                siege.Colors = _cities[meta].Colors;
                foreach (int zone in _cities[slot].PixelsIn) MarkAround(zone, 1, _retint);
            }
        }
    }

    private static City AttackingCity(Kingdom by)
    {
        City capital = by.capital;
        if (capital != null && !capital.isRekt() && capital.hasZones() && CityKingdom(capital) == by) return capital;
        foreach (City city in by.getCities())
            if (city != null && !city.isRekt() && city.hasZones() && CityKingdom(city) == by) return city;
        return null;
    }

    private void EndSiege(City city)
    {
        int id = _siegeOf[city];
        Retreat(_sieges[id - 1], id, 0);
        _sieges[id - 1] = null;
        _freeSieges.Push(id);
        _siegeOf.Remove(city);
        if (_fronts.TryGetValue(city, out FrontMemo memo)) memo.At = World.world.getCurWorldTime();
    }

    private void Retreat(Siege siege, int id, int shown)
    {
        _touched.Clear();
        for (int i = Math.Min(shown, siege.Shown); i < Math.Max(shown, siege.Shown); i++)
        {
            int tile = siege.Tiles[i];
            if (_tiles[tile] == siege.Slot) _cap[tile] = i < shown ? id : 0;
            else if (_cap[tile] == id) _cap[tile] = 0;
            _touched.Add(tile % _width / BorderGeometry.ZoneSize +
                tile / _width / BorderGeometry.ZoneSize * _columns);
        }
        foreach (int zone in _touched) MarkAround(zone, 1, _repaint);
        siege.Shown = shown;
    }

    private void BuildSiege(Siege siege)
    {
        siege.Rebuild = false;
        var tiles = new List<int>();
        foreach (int id in _cities[siege.Slot].PixelsIn)
            foreach (WorldTile tile in _map[id % _columns, id / _columns].tiles)
                if (_tiles[tile.data.tile_id] == siege.Slot) tiles.Add(tile.data.tile_id);
        if (tiles.Count == 0)
        {
            siege.Tiles = Array.Empty<int>();
            siege.Keys = Array.Empty<float>();
            return;
        }

        bool aim = !siege.Aimed;
        if (aim) AimSiege(siege, tiles);

        float min = float.MaxValue, max = float.MinValue;
        var keys = new float[tiles.Count];
        for (int i = 0; i < tiles.Count; i++)
        {
            int t = tiles[i];
            Vector2 u = (new Vector2(t % _width, t / _width) - siege.Center) / siege.Radius;
            float a = 1f - siege.Trust;
            keys[i] = (2f * siege.Trust * Vector2.Dot(u, siege.Direction) - a * u.sqrMagnitude) /
                (siege.Trust + (a * u - siege.Trust * siege.Direction).magnitude + 1e-5f);
            min = Math.Min(min, keys[i]);
            max = Math.Max(max, keys[i]);
        }
        if (aim)
        {
            siege.Min = min;
            siege.Span = Math.Max(1e-4f, max - min);
        }
        for (int i = 0; i < tiles.Count; i++)
        {
            int t = tiles[i];
            keys[i] = (keys[i] - siege.Min) / siege.Span + FrontWobble *
                (BorderGeometry.Noise(t % _width, t / _width, unchecked((int)siege.City.id)) - 0.5f);
        }
        int[] order = tiles.ToArray();
        Array.Sort(keys, order);
        siege.Tiles = order;
        siege.Keys = keys;
    }

    // Only the visual field is remembered. Native kingdoms and alliances supply camp identity;
    // Diplomacy Overhaul's vassal model is not part of this mod.
    private static NanoObject FrontCamp(Kingdom kingdom) => (NanoObject)kingdom.getAlliance() ?? kingdom;

    private void AimSiege(Siege siege, List<int> tiles)
    {
        Vector2 center = Vector2.zero;
        foreach (int tile in tiles) center += new Vector2(tile % _width, tile / _width);
        center /= tiles.Count;
        float radius2 = 1f;
        foreach (int tile in tiles)
            radius2 = Math.Max(radius2, (new Vector2(tile % _width, tile / _width) - center).sqrMagnitude);
        EstimateFront(siege, center, out Vector2 direction, out float trust);
        NanoObject attackCamp = FrontCamp(siege.By);
        if (_fronts.TryGetValue(siege.City, out FrontMemo memo) &&
            Date.getYearsSince(memo.At) <= FrontMemoryYears && memo.Trust >= MemoMinTrust)
        {
            int sign = memo.Attacker == siege.By || memo.AttackCamp == attackCamp ? 1 :
                memo.Defender == siege.By || memo.DefendCamp == attackCamp ? -1 : 0;
            Vector2 kept = memo.Direction * sign;
            if (sign != 0 && !(trust >= ReaxisTrust && Vector2.Dot(kept, direction) < ReaxisDot))
            {
                direction = kept;
                trust = memo.Trust;
                if (sign > 0) siege.Fresh = false;
            }
        }
        siege.Aimed = true;
        siege.Center = center;
        siege.Radius = Mathf.Sqrt(radius2);
        siege.Direction = direction;
        siege.Trust = trust;
    }

    private void EstimateFront(Siege siege, Vector2 center, out Vector2 direction, out float trust)
    {
        NanoObject camp = FrontCamp(siege.By);
        _contact.Clear();
        Vector2 sum = Vector2.zero;
        foreach (TileZone zone in CityZones(siege.City))
            foreach (TileZone neighbor in zone.neighbours)
            {
                City city = neighbor?.city;
                if (city.isRekt() || city == siege.City || !Alive(CityKingdom(city)) ||
                    FrontCamp(CityKingdom(city)) != camp || !_contact.Add(neighbor)) continue;
                Vector2 v = new Vector2(neighbor.centerTile.x, neighbor.centerTile.y) - center;
                if (v.sqrMagnitude > 0.01f) sum += v.normalized;
            }
        if (_contact.Count > 0)
        {
            Vector2 mean = sum / _contact.Count;
            trust = Mathf.Clamp01(mean.magnitude);
            direction = trust > 1e-4f ? mean / -trust : Vector2.right;
            return;
        }
        trust = 1f;
        float best = float.MaxValue;
        Vector2 origin = center - Vector2.right;
        for (int slot = 1; slot < _cities.Count; slot++)
        {
            City city = _cities[slot].City;
            if (city.isRekt() || city == siege.City || !Alive(CityKingdom(city)) ||
                FrontCamp(CityKingdom(city)) != camp || !(city.getTile() is WorldTile tile)) continue;
            Vector2 position = new Vector2(tile.x, tile.y);
            float distance = (position - center).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            origin = position;
        }
        Vector2 delta = center - origin;
        direction = delta.sqrMagnitude < 0.01f ? Vector2.right : delta.normalized;
    }

    private void PruneFronts()
    {
        _staleFronts.Clear();
        foreach (KeyValuePair<City, FrontMemo> pair in _fronts)
            if (pair.Key.isRekt() || !_siegeOf.ContainsKey(pair.Key) && Date.getYearsSince(pair.Value.At) > FrontMemoryYears)
                _staleFronts.Add(pair.Key);
        foreach (City city in _staleFronts) _fronts.Remove(city);
    }

    private static int CountSiege(float[] keys, float progress)
    {
        if (progress >= 1f) return keys.Length;
        int low = 0, high = keys.Length;
        while (low < high)
        {
            int mid = (low + high) >> 1;
            if (keys[mid] <= progress) low = mid + 1;
            else high = mid;
        }
        return low;
    }

    private void ReshapedSieges(int id, int[] previous, int[] current)
    {
        if (_siegeOf.Count == 0) return;
        foreach (WorldTile tile in _map[id % _columns, id / _columns].tiles) _cap[tile.data.tile_id] = 0;
        foreach (Siege siege in _sieges)
            if (siege != null && !siege.Rebuild &&
                (previous != null && Array.IndexOf(previous, siege.Slot) >= 0 || Array.IndexOf(current, siege.Slot) >= 0))
                siege.Rebuild = true;
    }
}
