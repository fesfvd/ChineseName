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
    private readonly Dictionary<long, HashSet<long>> _founderRooms = new Dictionary<long, HashSet<long>>();
    private readonly Dictionary<long, List<long>> _roomParents = new Dictionary<long, List<long>>();
    private readonly Dictionary<ClanLineageGraph, ClanLineageLayout> _overviewLayouts =
        new Dictionary<ClanLineageGraph, ClanLineageLayout>();
    private ClanLineageGraph _agnaticGraph;
    private ClanLineageGraph _roomGraph;
    private long _roomFounder;
    private Dictionary<long, int> _roomNumbers;
    private KinIndex _relationshipIndex;
    private ViewState _relationshipReturn;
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
            () => WorldRelationshipSelection.Pick(transform, _view.selected >= 0L ? _view.selected : _view.focus, LocateRelationship),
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
        _view.room = -1L;
        _view.pinned = -1L;
        _pinnedPath = null;
        _founderRooms.Clear();
        _roomParents.Clear();
        _overviewLayouts.Clear();
        _agnaticGraph = null;
        _roomGraph = null;
        _roomNumbers = null;
        _relationshipIndex = null;
    }

    private void ResolveRoomLineage(Clan clan, long roomClanId, long focusId)
    {
        _roomFounder = _fullGraph.founderId;
        if (roomClanId >= 0L)
        {
            Clan live = ClanIndexData.FindLiveClan(roomClanId);
            long founder = live?.data.founder_actor_id ?? LineageLedger.FindClan(roomClanId)?.founderId ?? -1L;
            if (_fullGraph.nodes.ContainsKey(founder) &&
                _relationshipIndex.Upward(focusId, DescentLaw.Bilateral).Steps.ContainsKey(founder))
            {
                _roomFounder = founder;
                clan = live;
            }
        }
        _hasClanLaw = ClanChiefTable.TryResolveDescent(clan, out _clanLaw);
        if (!_hasClanLaw && clan == null && GenealogyArchive.TryGetContext(_roomFounder, out LineageContext context) && context.Valid)
        {
            _hasClanLaw = true;
            _clanLaw = context.Descent;
        }
    }

    private void BuildFounderRooms()
    {
        if (_fullGraph == null || _missingFounder) return;
        long founder = _roomFounder;
        if (!_fullGraph.nodes.ContainsKey(founder)) return;
        _founderRooms.Add(founder, new HashSet<long> { founder });
        if (!_hasClanLaw) return;
        _roomGraph = _fullGraph.BuildFounderRoomGraph(founder, _clanLaw, out _roomNumbers);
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
        HouseAdoptionRecord item = LineageLedger.AdoptionOf(pId);
        if (item != null)
            text += "\n" + CareerHistoryText29.Dated(item.year,
                CareerHistoryText29.Adoption(item, id => LineageLedger.PersonDisplayName(id, null)));
        if (pId == _fullGraph.founderId && pId != _roomFounder)
            return text + "\n" + R("cn_lineage_room_founder", "始祖");
        if (!_founderRooms.TryGetValue(pId, out HashSet<long> rooms)) return text;
        if (rooms.Count > 1)
            return text + "\n" + R("cn_lineage_rooms", "可追溯至多支");
        foreach (long room in rooms) return text + "\n" + RoomName(room);
        return text;
    }

    private string RoomName(long pRoom)
    {
        if (pRoom == _roomFounder) return _roomFounder == _fullGraph.founderId
            ? R("cn_lineage_room_founder", "始祖") : R("cn_lineage_clan_founder", "本宗始祖");
        string name = string.Format(R("cn_lineage_room_name", "{0}一支"), Name(pRoom));
        if (_roomNumbers != null && _roomNumbers.TryGetValue(pRoom, out int order))
            name = string.Format(_roomFounder == _fullGraph.founderId
                ? R("cn_lineage_room_order", "始祖第 {0} 房") : R("cn_lineage_clan_room_order", "本宗第 {0} 房"), order) + " · " + name;
        return name;
    }

    private void OpenRoomList()
    {
        ClearClickState();
        long id = _view.selected >= 0L ? _view.selected : _view.focus;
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
            if (parents.Contains(_roomFounder)) ordered.Add(person);
            foreach (long parent in parents)
                if (parent != _roomFounder) pending.Push(parent);
        }
        ordered.Sort();
        UiWindow window = UiWindow.OpenReader(transform, PlaqueStyle.Clan, R("cn_lineage_room", "看这一房"), null);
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
        _view.room = pRoot;
        _view.focus = pRoot;
        _view.selected = pOriginal;
        _view.notable = false;
        _view.single = false;
        if (!_graph.nodes.ContainsKey(pRoot) || !_graph.nodes.ContainsKey(pOriginal) ||
            (_view.agnatic && !OnFatherLine(pOriginal, pRoot)))
        {
            _view.agnatic = false;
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
        long id = _view.selected >= 0L ? _view.selected : _view.focus;
        if (_archive == null || !_archive.Contains(id)) return;
        SaveRelationshipView();
        AncestorTraceWindow.Open(transform, _archive, id, Name,
            person => _fullGraph != null && _fullGraph.nodes.ContainsKey(person),
            (person, path) =>
            {
                if (!LocateRelationship(person)) return false;
                _view.pinned = id;
                // 证据路径按先祖到本人排列，画布的高亮遍历从本人往上走。
                _pinnedPath = new List<long>(path);
                _pinnedPath.Reverse();
                RebuildTrace();
                _dirty = true;
                return true;
            });
    }

    private bool LocateRelationship(long pId)
    {
        if (this == null || _fullGraph == null || !_fullGraph.nodes.ContainsKey(pId)) return false;
        SaveRelationshipView();
        if (!_graph.nodes.ContainsKey(pId) || (_view.room >= 0L &&
            (_layout == null || !_layout.positions.ContainsKey(pId))))
        {
            _view.room = -1L;
            _view.agnatic = false;
            _graph = _fullGraph;
            FocusOn(pId);
        }
        return Locate(pId);
    }

    private void SaveRelationshipView()
    {
        if (_relationshipReturn == null)
            _relationshipReturn = _view.Clone();
        _relationshipReturnButton?.SetInteractable(true);
    }

    private void RestoreRelationshipView()
    {
        ViewState view = _relationshipReturn;
        if (view == null) return;
        Vector2 pan = view.pan;
        float zoom = view.zoom;
        float localZoom = view.localZoom;
        ClearClickState();
        _relationshipReturn = null;
        _relationshipReturnButton?.SetInteractable(false);
        _view = view;
        _pinnedPath = null;
        _graph = ViewOf(_fullGraph);
        _fitPending = false;
        ApplyFocus(false, _view.selected);
        _view.pan = pan;
        _view.zoom = zoom;
        _view.localZoom = localZoom;
        _dirty = true;
        if (_view.selected >= 0L) Describe(_view.selected);
    }

    private static string R(string pKey, string pFallback) => UiKit.Localize(pKey, pFallback);
}
