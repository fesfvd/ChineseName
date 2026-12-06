using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.ui;

internal static class WorldRelationshipSelection
{
    private static WeakReference<MapBox> _world;
    private static WeakReference<KinGraph> _archive;
    private static long _first = -1L;

    internal static bool Ready => World.world != null && World.world.units != null && LineageLedger.WorldReady;

    internal static long First
    {
        get
        {
            if (_first < 0L) return _first;
            if (!Ready || !_world.TryGetTarget(out MapBox world) || !ReferenceEquals(world, World.world)
                || !_archive.TryGetTarget(out KinGraph archive) || !ReferenceEquals(archive, LineageLedger.Graph))
                Clear();
            return _first;
        }
    }

    internal static string ActionText(long pId)
    {
        long first = First;
        if (first < 0L) return L("cn_relationship_pick_first", "选为第一人");
        return first == pId ? L("cn_relationship_clear_pick", "取消选择")
            : L("cn_relationship_pick_second", "选为第二人");
    }

    internal static void Pick(Transform pAnchor, long pId, Func<long, bool> pLocate = null)
    {
        if (!Ready || pId < 0L) return;
        long first = First;
        if (first == pId)
        {
            Clear();
            WorldTip.showNowTop(L("cn_relationship_pick_cleared", "已取消选人"), false);
            return;
        }
        if (first < 0L)
        {
            _world = new WeakReference<MapBox>(World.world);
            _archive = new WeakReference<KinGraph>(LineageLedger.Graph);
            _first = pId;
            WorldTip.showNowTop(string.Format(L("cn_relationship_first_picked", "已选 {0}，请选第二人"), Name(pId)), false);
            return;
        }
        WorldRelationshipWindow.Open(pAnchor, first, pLocate, pId);
    }

    internal static void OpenClanPicker(Transform pAnchor, Clan pClan)
    {
        if (!Ready || pClan == null || pClan.isRekt()) return;
        long first = First;
        string title = first < 0L ? L("cn_relationship_pick_first", "选为第一人")
            : L("cn_relationship_pick_second", "选为第二人");
        UiWindow window = UiWindow.OpenModal(pAnchor, title, 480f, 440f, null);
        if (window == null) return;

        var members = new List<(long Id, string Name)>();
        foreach (Actor actor in pClan.units)
        {
            if (actor?.data == null || !actor.isAlive() || actor.clan != pClan || actor.data.id == first) continue;
            long id = actor.data.id;
            string name = actor.data.name;
            members.Add((id, string.IsNullOrEmpty(name) ? "#" + id : name));
        }
        members.Sort((left, right) =>
        {
            int order = StringComparer.CurrentCulture.Compare(left.Name, right.Name);
            return order != 0 ? order : left.Id.CompareTo(right.Id);
        });

        var rows = new List<RelationshipList.Row>();
        if (first >= 0L)
            rows.Add(new RelationshipList.Row(
                string.Format(L("cn_relationship_cancel_first", "取消选择：{0}"), Name(first)),
                () => Select(first)));
        foreach (var member in members)
        {
            string idLabel = "#" + member.Id;
            string label = member.Name == idLabel ? idLabel : member.Name + " " + idLabel;
            rows.Add(new RelationshipList.Row(label, () => Select(member.Id)));
        }
        if (members.Count == 0)
            rows.Add(new RelationshipList.Row(L("cn_relationship_no_members", "没有其他可选的在册族人")));
        RelationshipList.Open(window, 8f, rows);

        void Select(long pId)
        {
            window.Close();
            Pick(pAnchor, pId);
        }
    }

    internal static void ClearIfUsed(long pA, long pB)
    {
        long first = First;
        if (first == pA || first == pB) Clear();
    }

    private static void Clear()
    {
        _world = null;
        _archive = null;
        _first = -1L;
    }

    private static string Name(long pId)
    {
        string name = ClanLineageCanvas.Live(pId)?.data.name;
        if (string.IsNullOrEmpty(name) && LineageLedger.Graph.TryGet(pId, out KinNode node)) name = node.name;
        return string.IsNullOrEmpty(name) ? "#" + pId : name;
    }

    private static string L(string pKey, string pFallback) => UiKit.Localize(pKey, pFallback);
}
