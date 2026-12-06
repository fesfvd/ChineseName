using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.ui;

internal sealed partial class ClanLineageCanvas
{
    private sealed class RelationshipView
    {
        internal long focus, selected, branch, room, pinned;
        internal int up, down;
        internal bool overview, agnatic, single, notable, spouses, siblings;
        internal Vector2 pan;
        internal float zoom, localZoom;
        internal Dictionary<int, int> layers;
        internal List<long> history;
    }

    private readonly Dictionary<long, HashSet<long>> _founderRooms = new Dictionary<long, HashSet<long>>();
    private readonly Dictionary<long, List<long>> _roomParents = new Dictionary<long, List<long>>();
    private readonly Dictionary<ClanLineageGraph, ClanLineageLayout> _overviewLayouts =
        new Dictionary<ClanLineageGraph, ClanLineageLayout>();
    private ClanLineageGraph _agnaticGraph;
    private ClanLineageGraph _roomGraph;
    private Dictionary<long, int> _roomNumbers;
    private KinIndex _relationshipIndex;
    private RelationshipView _relationshipReturn;
    private long _roomId = -1L;
    private long _pinnedAncestorId = -1L;
    private List<long> _pinnedPath;
    private UiToolbar.StoneButton _relationshipReturnButton;

    private void BuildRelationshipActions(Transform pBar, float pX, float pY, float pWidth)
    {
        float width = Mathf.Max(44f, Mathf.Min(90f, (pWidth - 12f) / 4f));
        UiToolbar.CompactButton(pBar, "cn_lineage_ancestry", R("cn_lineage_ancestry", "追溯先祖"),
            pX, pY, OpenAncestorList, UiToolbar.ButtonTone.Stone, width, 24f, 11);
        UiToolbar.CompactButton(pBar, "cn_lineage_room", R("cn_lineage_room", "看这一房"),
            pX + width + 4f, pY, OpenRoomList, UiToolbar.ButtonTone.Stone, width, 24f, 11);
        UiToolbar.CompactButton(pBar, "cn_patriarchal_relationship", R("cn_patriarchal_relationship", "查关系"),
            pX + 2f * (width + 4f), pY,
            () => WorldRelationshipSelection.Pick(transform, _selected >= 0L ? _selected : _focusId, LocateRelationship),
            UiToolbar.ButtonTone.Stone, width, 24f, 11);
        _relationshipReturnButton = UiToolbar.CompactButton(pBar, "cn_lineage_relationship_back",
            R("cn_lineage_relationship_back", "返回原图"), pX + 3f * (width + 4f), pY, RestoreRelationshipView,
            UiToolbar.ButtonTone.Stone, width, 24f, 11);
        _relationshipReturnButton.SetInteractable(_relationshipReturn != null);
    }

    private void ResetRelationshipView()
    {
        _relationshipReturn = null;
        _relationshipReturnButton?.SetInteractable(false);
        _roomId = -1L;
        _pinnedAncestorId = -1L;
        _pinnedPath = null;
        _founderRooms.Clear();
        _roomParents.Clear();
        _overviewLayouts.Clear();
        _agnaticGraph = null;
        _roomGraph = null;
        _roomNumbers = null;
        _relationshipIndex = null;
    }

    private void BuildFounderRooms()
    {
        if (_fullGraph == null || _missingFounder) return;
        long founder = _fullGraph.founderId;
        if (!_fullGraph.nodes.ContainsKey(founder)) return;
        _founderRooms.Add(founder, new HashSet<long> { founder });
        if (!_hasClanLaw) return;
        _roomGraph = _fullGraph.BuildFounderRoomGraph(_clanLaw, out _roomNumbers);
        var children = new Dictionary<long, List<long>>();
        foreach (ClanLineageEdge edge in _roomGraph.edges)
        {
            if (!children.TryGetValue(edge.parentId, out List<long> list))
                children.Add(edge.parentId, list = new List<long>());
            list.Add(edge.childId);
            if (!_roomParents.TryGetValue(edge.childId, out List<long> parents))
                _roomParents.Add(edge.childId, parents = new List<long>());
            parents.Add(edge.parentId);
        }
        if (!children.TryGetValue(founder, out List<long> roots)) return;
        var pending = new Queue<long>();
        foreach (long root in roots)
        {
            pending.Enqueue(root);
            while (pending.Count > 0)
            {
                long id = pending.Dequeue();
                if (!_founderRooms.TryGetValue(id, out HashSet<long> rooms))
                    _founderRooms.Add(id, rooms = new HashSet<long>());
                // Two distinct roots prove multiple rooms. Resolve all choices only on demand.
                if (rooms.Count >= 2 || !rooms.Add(root)) continue;
                if (children.TryGetValue(id, out List<long> descendants))
                    foreach (long child in descendants) pending.Enqueue(child);
            }
        }
    }

    internal string RelationshipSummary(long pId)
    {
        if (pId < 0L || _archive == null) return string.Empty;
        int count = _relationshipIndex != null &&
                    _relationshipIndex.TryGetAllChildren(pId, out List<long> children) ? children.Count : 0;
        string text = count > 0 ? string.Format(R("cn_lineage_children_recorded", "已录子女 {0} 人"), count)
            : R("cn_lineage_children_unrecorded", "暂无子女记录");
        if (!_founderRooms.TryGetValue(pId, out HashSet<long> rooms)) return text;
        if (rooms.Count > 1)
            return text + "\n" + R("cn_lineage_rooms", "可追溯至多支");
        foreach (long room in rooms) return text + "\n" + RoomName(room);
        return text;
    }

    private string RoomName(long pRoom)
    {
        if (pRoom == _fullGraph.founderId) return R("cn_lineage_room_founder", "始祖");
        string name = string.Format(R("cn_lineage_room_name", "{0}一支"), Name(pRoom));
        if (_roomNumbers != null && _roomNumbers.TryGetValue(pRoom, out int order))
            name = string.Format(R("cn_lineage_room_order", "始祖第 {0} 房"), order) + " · " + name;
        return name;
    }

    private void OpenRoomList()
    {
        ClearClickState();
        long id = _selected >= 0L ? _selected : _focusId;
        if (!_founderRooms.TryGetValue(id, out HashSet<long> rooms))
        {
            _details.text = _roomGraph != null && _fullGraph.nodes.ContainsKey(id) && !_adoptedLayer.ContainsKey(id)
                ? R("cn_lineage_no_house", "此人无本宗房支")
                : R("cn_lineage_room_unknown", "房支资料不足");
            return;
        }
        if (rooms.Count == 1)
        {
            foreach (long room in rooms) ShowRoom(room, id);
            return;
        }
        var items = new List<RelationshipList.Row>();
        var ordered = new List<long>();
        var seen = new HashSet<long>();
        var pending = new Stack<long>();
        pending.Push(id);
        while (pending.Count > 0)
        {
            long person = pending.Pop();
            if (!seen.Add(person) || !_roomParents.TryGetValue(person, out List<long> parents)) continue;
            if (parents.Contains(_fullGraph.founderId)) ordered.Add(person);
            foreach (long parent in parents)
                if (parent != _fullGraph.founderId) pending.Push(parent);
        }
        ordered.Sort();
        UiWindow window = UiWindow.OpenReader(transform, R("cn_lineage_room", "看这一房"), null);
        if (window == null) return;
        foreach (long room in ordered)
            items.Add(new RelationshipList.Row(RoomName(room), () =>
            {
                window.Close();
                ShowRoom(room, id);
            }));
        RelationshipList.Open(window, 8f, items);
    }

    private void ShowRoom(long pRoot, long pOriginal)
    {
        SaveRelationshipView();
        _roomId = pRoot;
        _focusId = pRoot;
        _selected = pOriginal;
        _notablesOn = false;
        _branchOnly = false;
        if (!_graph.nodes.ContainsKey(pRoot) || !_graph.nodes.ContainsKey(pOriginal) ||
            (_agnaticOnly && !OnFatherLine(pOriginal, pRoot)))
        {
            _agnaticOnly = false;
            _graph = _fullGraph;
        }
        ApplyFocus(true, pOriginal);
    }

    private bool OnFatherLine(long pId, long pRoot)
    {
        for (int remaining = _graph.nodes.Count; remaining > 0; remaining--)
        {
            if (pId == pRoot) return true;
            if (!_graph.nodes.TryGetValue(pId, out KinNode node) || node.father < 0L) break;
            pId = node.father;
        }
        return false;
    }

    private void OpenAncestorList()
    {
        ClearClickState();
        long id = _selected >= 0L ? _selected : _focusId;
        if (_archive == null || !_archive.Contains(id)) return;
        SaveRelationshipView();
        var ancestors = _archive.Ancestors(id, KinshipRules.FULL_DEPTH);
        var ids = new List<long>(ancestors.Keys);
        ids.Sort((a, b) =>
        {
            int result = ancestors[a].distance.CompareTo(ancestors[b].distance);
            return result == 0 ? a.CompareTo(b) : result;
        });
        UiWindow window = UiWindow.OpenReader(transform, R("cn_lineage_ancestry", "追溯先祖") + " · " + Name(id), null);
        if (window == null) return;
        var items = new List<RelationshipList.Row>();
        foreach (long person in ids)
        {
            int distance = ancestors[person].distance;
            string text = distance + " · " + Name(person);
            if (distance > 0 && _archive.TryGet(ancestors[person].via, out KinNode child))
                text += " · " + (child.father == person ? R("cn_kin_father", "父")
                    : child.mother == person ? R("cn_kin_mother", "母")
                    : R("cn_lineage_ancestry_parent_slot", "亲缘槽记录"));
            if (!_archive.Contains(person))
            {
                items.Add(new RelationshipList.Row(text + " · " + R("cn_kin_missing", "谱系资料缺失")));
                continue;
            }
            items.Add(new RelationshipList.Row(text, () =>
            {
                _pinnedAncestorId = id;
                _pinnedPath = WorldRelationshipWindow.Path(ancestors, person);
                if (!LocateRelationship(person)) return;
                window.Close();
                RebuildTrace();
                _dirty = true;
            }));
        }
        RelationshipList.Open(window, 8f, items);
    }

    private bool LocateRelationship(long pId)
    {
        if (this == null || _fullGraph == null || !_fullGraph.nodes.ContainsKey(pId)) return false;
        SaveRelationshipView();
        if (!_graph.nodes.ContainsKey(pId) || (_roomId >= 0L &&
            (_layout == null || !_layout.positions.ContainsKey(pId))))
        {
            _roomId = -1L;
            _agnaticOnly = false;
            _graph = _fullGraph;
            FocusOn(pId);
        }
        return Locate(pId);
    }

    private void SaveRelationshipView()
    {
        if (_relationshipReturn == null)
            _relationshipReturn = new RelationshipView
            {
                focus = _focusId, selected = _selected, branch = _branchRoot, room = _roomId,
                pinned = _pinnedAncestorId, up = _focusUp, down = _focusDown, overview = _overview,
                agnatic = _agnaticOnly, single = _branchOnly, notable = _notablesOn, spouses = _spousesOn,
                siblings = _siblingsOn, pan = _pan, zoom = _zoom, localZoom = _localZoom,
                layers = new Dictionary<int, int>(_layerExtra), history = new List<long>(_history)
            };
        _relationshipReturnButton?.SetInteractable(true);
    }

    private void RestoreRelationshipView()
    {
        RelationshipView view = _relationshipReturn;
        if (view == null) return;
        ClearClickState();
        _relationshipReturn = null;
        _relationshipReturnButton?.SetInteractable(false);
        _focusId = view.focus;
        _selected = view.selected;
        _branchRoot = view.branch;
        _roomId = view.room;
        _pinnedAncestorId = view.pinned;
        _pinnedPath = null;
        _focusUp = view.up;
        _focusDown = view.down;
        _overview = view.overview;
        _agnaticOnly = view.agnatic;
        _branchOnly = view.single;
        _notablesOn = view.notable;
        _spousesOn = view.spouses;
        _siblingsOn = view.siblings;
        _graph = ViewOf(_fullGraph);
        _layerExtra.Clear();
        foreach (KeyValuePair<int, int> layer in view.layers) _layerExtra.Add(layer.Key, layer.Value);
        _history.Clear();
        _history.AddRange(view.history);
        _fitPending = false;
        ApplyFocus(false, _selected);
        _pan = view.pan;
        _zoom = view.zoom;
        _localZoom = view.localZoom;
        _dirty = true;
        if (_selected >= 0L) Describe(_selected);
    }

    private static string R(string pKey, string pFallback) => UiKit.Localize(pKey, pFallback);
}
