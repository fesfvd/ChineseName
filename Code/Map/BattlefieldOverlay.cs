using System;
using System.Collections.Generic;
using System.Linq;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.patches;
using Chinese_Name.ui;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.Rendering;
using Battle = Chinese_Name.lineage.ArmyCampaignService.Battle;
using BattleArmy = Chinese_Name.lineage.ArmyCampaignService.BattleArmy;
using Object = UnityEngine.Object;

namespace Chinese_Name.map;

internal static class BattlefieldOverlay
{
    private static MapBox _world;
    private static GameObject _root;
    private static GameObject _flags;
    private static Mesh _areas, _focus;
    private static Material _material;
    private static Battle[] _snapshot, _frame;
    private static Battle _selected, _hover;
    private const float DoubleClickWindow = .3f;
    private static WorldTile _firstClickTile;
    private static Vector2 _firstClickPosition;
    private static float _firstClickTime;
    private static bool[] _orders;
    private static TooltipData _tip;
    private static readonly Dictionary<WorldTile, Battle> Hits = new();

    internal static bool Enabled => _root != null && _world == World.world &&
        !SmoothLoader.isLoading() && LineageLedger.WorldReady;

    internal static void Toggle()
    {
        if (_root != null)
        {
            Reset();
            WorldTip.showNowTop(BattlefieldWindow.Local("off", "战场图层已关闭。"), false);
            return;
        }
        MapBox world = World.world;
        SpriteRenderer terrain = world?.GetComponent<SpriteRenderer>();
        if (terrain == null || terrain.sprite == null || SmoothLoader.isLoading() || !LineageLedger.WorldReady) return;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) return;
        _world = world;
        _material = new Material(shader) { mainTexture = Texture2D.whiteTexture };
        _root = Child(terrain.transform, "cn_battlefield");
        _root.transform.localScale = Vector3.one / terrain.sprite.pixelsPerUnit;
        var sorting = _root.AddComponent<SortingGroup>();
        ZoneCalculator calculator = SmoothKingdomBordersPatch.CurrentCalculator;
        SpriteRenderer zones = calculator?.GetComponent<SpriteRenderer>();
        sorting.sortingLayerID = terrain.sortingLayerID;
        sorting.sortingOrder = Math.Max(terrain.sortingOrder, zones == null ? 0 : zones.sortingOrder) + 3;
        _areas = NewMesh("cn_battlefield_areas", 0);
        _focus = NewMesh("cn_battlefield_focus", 1);
        Update(world);
        if (_frame != null)
            WorldTip.showNowTop(_frame.Length == 0 ? BattlefieldWindow.Local("empty", "战场图层已开启，当前没有战场。") :
                BattlefieldWindow.Local("on", "战场图层已开启。右键双击战场查看详情。"), false);
    }

    internal static void Reset()
    {
        CancelRightClick();
        HideHover(false);
        BattlefieldWindow.Close();
        if (_root != null) { _root.SetActive(false); Object.Destroy(_root); }
        if (_areas != null) Object.Destroy(_areas);
        if (_focus != null) Object.Destroy(_focus);
        if (_material != null) Object.Destroy(_material);
        _root = _flags = null;
        _areas = _focus = null;
        _material = null;
        _world = null;
        _snapshot = _frame = null;
        _selected = _hover = null;
        _orders = null;
        Hits.Clear();
    }

    internal static void Update(MapBox world)
    {
        if (_root == null) return;
        if (!Enabled || world != _world) { Reset(); return; }
        if (_firstClickTile != null && (Time.unscaledTime - _firstClickTime > DoubleClickWindow ||
            InputHelpers.GetMouseButtonDown(0) || InputHelpers.GetMouseButtonDown(2) ||
            MoveCamera.camera_drag_activated || Input.mouseScrollDelta.y != 0f || world.isBusyWithUI()))
            CancelRightClick();
        Battle[] battles = ArmyCampaignService.Fields;
        if (_snapshot != battles || _frame.Any(battle => !battle.Active))
        {
            _snapshot = battles;
            _frame = battles.Where(battle => battle.Active).ToArray();
            DrawFields();
        }
        if (_selected != null)
        {
            bool[] effective = _orders ?? Array.Empty<bool>();
            bool changed = effective.Length != _selected.Armies.Length;
            for (int i = 0; !changed && i < effective.Length; i++) changed = effective[i] != _selected.Armies[i].Effective;
            if (changed)
            {
                DrawFocus();
                BattlefieldWindow.Refresh(_selected);
            }
            BattlefieldWindow.UpdateArrivalClock(world.getCurWorldTime());
        }
    }

    private static Battle Hit(WorldTile tile) => Enabled && tile != null && Hits.TryGetValue(tile, out Battle battle) &&
        battle.Active ? battle : null;

    internal static void CancelRightClick() => _firstClickTile = null;

    internal static bool HandleRightClick(WorldTile tile)
    {
        Battle hit = Hit(tile);
        WorldTile previous = _firstClickTile;
        CancelRightClick();
        if (hit == null) return false;
        Vector2 position = Input.mousePosition;
        if (previous == null || Time.unscaledTime - _firstClickTime > DoubleClickWindow ||
            (position - _firstClickPosition).sqrMagnitude >= 20f * 20f || Hit(previous) != hit)
        {
            _firstClickTile = tile;
            _firstClickPosition = position;
            _firstClickTime = Time.unscaledTime;
            return true;
        }
        HideHover(false);
        _selected = hit;
        DrawFocus();
        BattlefieldWindow.Open(hit);
        return true;
    }

    internal static void Deselect()
    {
        _selected = null;
        if (_focus != null) DrawFocus();
    }

    internal static bool Hover(WorldTile tile)
    {
        Battle hit = Hit(tile);
        if (hit == null) { HideHover(); return false; }
        if (hit != _hover)
        {
            HideHover(false);
            _hover = hit;
            DrawFocus();
        }
        Tooltip native = Tooltip.getTooltip("tip");
        if (native == null || native.data != _tip || !native.gameObject.activeSelf)
        {
            _tip = new TooltipData { tip_name = BattlefieldWindow.Title(hit),
                tip_description = BattlefieldWindow.Summary(hit), is_sim_tooltip = true };
            Tooltip.show(hit, "tip", _tip);
        }
        return true;
    }

    internal static void HideHover(bool redraw = true)
    {
        if (_hover == null) return;
        Tooltip native = Tooltip.getTooltip("tip");
        if (_tip != null && native != null && native.data == _tip) native.hide();
        _tip = null;
        _hover = null;
        if (redraw && _focus != null) DrawFocus();
    }

    private static void DrawFields()
    {
        HideHover(false);
        Battle previous = _selected;
        // A split follows the original centre when possible, then the branch sharing most of the original armies.
        if (previous != null)
        {
            var old = new HashSet<ArmyData>(previous.Armies.Select(army => army.Identity));
            _selected = _frame.Where(battle => battle.Identity == previous.Identity)
                .Select(battle => (Battle: battle, Same: battle.Armies.Count(army => old.Contains(army.Identity))))
                .Where(candidate => candidate.Same > 0)
                .OrderByDescending(candidate => candidate.Battle.Center == previous.Center)
                .ThenByDescending(candidate => candidate.Same).Select(candidate => candidate.Battle).FirstOrDefault();
        }

        Battle firstHit = Hit(_firstClickTile);
        Hits.Clear();
        if (_flags != null) { _flags.SetActive(false); Object.Destroy(_flags); }
        _flags = Child(_root.transform, "cn_battlefield_flags");
        var geometry = new Geometry();
        foreach (Battle battle in _frame)
            foreach (WorldTile tile in battle.Tiles)
                if (!Hits.TryGetValue(tile, out Battle old) || Distance(tile, battle.Center) < Distance(tile, old.Center))
                    Hits[tile] = battle;
        if (_firstClickTile != null && (firstHit == null || Hit(_firstClickTile)?.Identity != firstHit.Identity))
            CancelRightClick();
        foreach (Battle battle in _frame)
        {
            Color color = Color.Lerp(battle.Armies[0].Owner.getColor().getColorMain(), UiPalette.Gold, .35f);
            color.a = .27f;
            foreach (WorldTile tile in battle.Tiles)
                if (Hits[tile] == battle) geometry.Rect(tile.x, tile.y, 1, 1, color);
            foreach (BattleArmy army in battle.Armies.Where(army => army.Effective && !army.Order.Waiting))
            {
                WorldTile from = army.Army.getCaptain()?.current_tile;
                WorldTile to = army.Order.Landing;
                if (from != null && to != null && from != to)
                    geometry.Arrow(TileCenter(from), TileCenter(to),
                        Color.Lerp(army.Owner.getColor().getColorMain(), Color.white, .4f));
            }
            foreach (BattleArmy army in battle.Armies.GroupBy(army => army.Owner).Select(side =>
                side.Where(army => Hits[army.Position] == battle).OrderByDescending(army => army.Present)
                    .ThenBy(army => Distance(army.Position, battle.Center)).FirstOrDefault()))
                if (army != null) AddFlag(army);
            foreach (WorldTile tile in battle.Armies.Where(army => army.Effective && (army.Order.Staging ||
                army.Order.Destination.Ally != null)).Select(army => army.Order.Landing).Distinct())
                if (Hits[tile] == battle) geometry.Diamond(TileCenter(tile), .5f, UiPalette.Gold);
        }
        geometry.CopyTo(_areas);
        DrawFocus();
        if (_selected == null) BattlefieldWindow.Close();
        else BattlefieldWindow.Refresh(_selected);
    }

    private static void DrawFocus()
    {
        var geometry = new Geometry();
        if (_hover != null && _hover != _selected) Shade(_hover, .18f);
        if (_selected != null)
        {
            Shade(_selected, .22f);
            _orders = new bool[_selected.Armies.Length];
            for (int i = 0; i < _orders.Length; i++)
            {
                BattleArmy army = _selected.Armies[i];
                _orders[i] = army.Effective;
                if (_orders[i] && army.Order.Landing != army.Army.getCaptain().current_tile)
                    geometry.Arrow(TileCenter(army.Army.getCaptain().current_tile), TileCenter(army.Order.Landing),
                    Color.Lerp(army.Owner.getColor().getColorMain(), Color.white, .4f));
            }
        }
        else _orders = null;
        geometry.CopyTo(_focus);
        return;

        void Shade(Battle battle, float alpha)
        {
            Color color = new Color(1, .91f, .67f, alpha);
            foreach (WorldTile tile in battle.Tiles)
                if (Hits[tile] == battle) geometry.Rect(tile.x, tile.y, 1, 1, color);
        }
    }

    private static int Distance(WorldTile a, WorldTile b) => Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y);
    private static Vector2 TileCenter(WorldTile tile) => new Vector2(tile.x + .5f, tile.y + .5f);

    private static GameObject Child(Transform parent, string name)
    {
        var child = new GameObject(name) { layer = parent.gameObject.layer };
        child.transform.SetParent(parent, false);
        return child;
    }

    private static Mesh NewMesh(string name, int order)
    {
        GameObject child = Child(_root.transform, name);
        var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        mesh.MarkDynamic();
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = child.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _material;
        renderer.sortingOrder = order;
        return mesh;
    }

    private static void AddFlag(BattleArmy army)
    {
        // The flag fits inside the shaded cells around its army.
        Vector2 at = TileCenter(army.Position);
        var color = army.Owner.getColor();
        AddPart(army.Owner.getElementBackground(), color.getColorMainSecond(), 2);
        AddPart(army.Owner.getElementIcon(), color.getColorBanner(), 3);
        return;

        void AddPart(Sprite sprite, Color tint, int order)
        {
            if (sprite == null) return;
            GameObject node = Child(_flags.transform, "cn_battlefield_banner");
            float scale = 3 / Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);
            node.transform.localScale = Vector3.one * scale;
            node.transform.localPosition = (Vector3)at - sprite.bounds.center * scale;
            var renderer = node.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = tint;
            renderer.sortingOrder = order;
        }
    }

    private sealed class Geometry
    {
        private readonly List<Vector3> _vertices = new();
        private readonly List<Color32> _colors = new();
        private readonly List<int> _indices = new();

        internal void Rect(float x, float y, float width, float height, Color color) => Quad(
            new Vector2(x, y), new Vector2(x, y + height),
            new Vector2(x + width, y + height), new Vector2(x + width, y), color);

        internal void Diamond(Vector2 p, float size, Color color) => Quad(
            p - Vector2.right * size, p + Vector2.up * size,
            p + Vector2.right * size, p - Vector2.up * size, color);

        private void Quad(Vector2 first, Vector2 second, Vector2 third, Vector2 fourth, Color32 color)
        {
            int i = _vertices.Count;
            _vertices.Add(first); _vertices.Add(second); _vertices.Add(third); _vertices.Add(fourth);
            for (int n = 0; n < 4; n++) _colors.Add(color);
            _indices.Add(i); _indices.Add(i + 1); _indices.Add(i + 2);
            _indices.Add(i); _indices.Add(i + 2); _indices.Add(i + 3);
        }

        internal void Arrow(Vector2 from, Vector2 to, Color color)
        {
            Vector2 direction = (to - from).normalized;
            Vector2 normal = new Vector2(-direction.y, direction.x);
            float head = Mathf.Min(2, Vector2.Distance(from, to) * .5f);
            Vector2 neck = to - direction * head;
            Quad(from + normal * .24f, neck + normal * .24f,
                neck - normal * .24f, from - normal * .24f, color);
            Quad(neck + normal * head * .6f, to, neck - normal * head * .6f, neck, color);
        }

        internal void CopyTo(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(_vertices);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_indices, 0);
        }
    }
}
