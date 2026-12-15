using System;
using System.Collections.Generic;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>先看称谓，再读从本人向上的真实父母链，最后按需返回谱图定位。</summary>
internal sealed class AncestorTraceWindow
{
    private readonly UiWindow _window;
    private readonly KinGraph _graph;
    private readonly Dictionary<long, AncestorStep> _ancestors;
    private readonly Func<long, string> _name;
    private readonly long _focus;
    private readonly Func<long, bool> _canLocate;
    private readonly Func<long, List<long>, bool> _locate;
    private readonly RelationshipList _people;
    private readonly RelationshipList _route;
    private readonly Text _relation;
    private readonly Text _status;
    private readonly UiToolbar.StoneButton _locateButton;
    private long _selected;
    private List<long> _path;

    internal static void Open(Transform pAnchor, KinGraph pGraph, long pFocus,
        Func<long, string> pName, Func<long, bool> pCanLocate, Func<long, List<long>, bool> pLocate)
    {
        var ancestors = pGraph.Ancestors(pFocus, KinshipRules.FULL_DEPTH);
        UiWindow window = UiWindow.OpenReader(pAnchor, PlaqueStyle.Clan, L("cn_lineage_ancestry", "追溯先祖") + " · " + pName(pFocus), null);
        if (window != null) new AncestorTraceWindow(window, pGraph, ancestors, pFocus, pName, pCanLocate, pLocate);
    }

    private AncestorTraceWindow(UiWindow pWindow, KinGraph pGraph, Dictionary<long, AncestorStep> pAncestors,
        long pFocus, Func<long, string> pName, Func<long, bool> pCanLocate, Func<long, List<long>, bool> pLocate)
    {
        _window = pWindow;
        _graph = pGraph;
        _ancestors = pAncestors;
        _name = pName;
        _focus = pFocus;
        _canLocate = pCanLocate;
        _locate = pLocate;
        var ids = new List<long>(_ancestors.Keys);
        ids.Remove(pFocus);
        ids.Sort((a, b) =>
        {
            int order = _ancestors[a].distance.CompareTo(_ancestors[b].distance);
            return order == 0 ? a.CompareTo(b) : order;
        });
        int depth = 0;
        foreach (long id in ids) depth = Math.Max(depth, _ancestors[id].distance);
        _window.SetSubtitle(string.Format(L("cn_ancestry_summary", "已录先祖 {0} 人 · 最远上溯 {1} 代"),
            ids.Count, depth));
        float width = _window.ContentWidth;
        float left = (width - 40f) * .40f;
        float rightX = left + 28f;
        float right = width - rightX - 12f;
        Text hint = Caption(L("cn_ancestry_hint", "先选一位先祖，查看右侧逐代亲缘；确认后可回到世系图定位。"),
            12f, 4f, width - 24f, 42f, UiPalette.ReaderNoteSize);
        hint.color = UiPalette.SlabInkMuted;
        Caption(L("cn_ancestry_people", "先祖与称谓"), 12f, 52f, left, 30f, UiPalette.ReaderDetailSize);
        _relation = Caption(string.Empty, rightX, 52f, right, 52f, UiPalette.ReaderDetailSize);
        _relation.color = UiPalette.SlabGold;
        UiKit.VLine(_window.Content, left + 20f, 52f, _window.ContentHeight - 60f, UiPalette.Rule);
        _people = new RelationshipList(_window, 110f, left, 8f, 70);
        _route = new RelationshipList(_window, 110f, right, rightX, 82, 106f, true);
        _status = Caption(string.Empty, rightX, _window.ContentHeight - 98f, right, 48f, UiPalette.ReaderNoteSize);
        _status.color = UiPalette.SlabInkMuted;
        _locateButton = UiToolbar.CompactButton(_window.Content, "cn_ancestry_locate",
            L("cn_ancestry_locate", "在世系图定位"), rightX, _window.ContentHeight - 42f, Locate,
            UiToolbar.ButtonTone.Gold, right, 32f, UiPalette.ReaderNoteSize);
        var rows = new List<RelationshipList.Row>();
        for (int i = 0; i < ids.Count; i++)
        {
            int index = i;
            long id = ids[i];
            List<long> path = WorldRelationshipWindow.Path(_ancestors, id);
            string relation = Relation(path);
            rows.Add(new RelationshipList.Row(relation, () => Select(id, index),
                _name(id) + " · " + string.Format(L("cn_ancestry_distance", "往上 {0} 代"), _ancestors[id].distance)));
        }
        _people.Set(rows);
        if (ids.Count > 0) Select(ids[0], 0);
        else
        {
            _relation.text = L("cn_ancestry_empty", "尚无先祖记录");
            _status.text = L("cn_ancestry_empty_detail", "目前只记录到本人，无法继续向上追溯。");
            _locateButton.SetInteractable(false);
        }
        UiKit.ApplyFont(_window.Content);
    }

    private void Select(long pId, int pIndex)
    {
        _selected = pId;
        _path = WorldRelationshipWindow.Path(_ancestors, pId);
        _people.Select(pIndex);
        _relation.text = _ancestors[pId].distance > 3
            ? string.Format(L("cn_ancestry_selected_distant", "{0}是{1}往上第 {2} 代的先祖。"),
                _name(pId), _name(_focus), _ancestors[pId].distance)
            : string.Format(L("cn_ancestry_selected", "{0}是{1}的{2}。"),
                _name(pId), _name(_focus), Relation(_path));
        _relation.raycastTarget = true;
        UiRowTip.Attach(_relation.gameObject, _name(pId), _relation.text);
        var rows = new List<RelationshipList.Row>(_path.Count);
        var partial = new List<long>(_path.Count);
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            long id = _path[i];
            partial.Insert(0, id);
            string relation = i == _path.Count - 1 ? L("cn_ancestry_self", "本人") : Relation(partial);
            string edge = i == _path.Count - 1 ? L("cn_ancestry_start", "从此人开始，向上逐代追溯")
                : string.Format(L("cn_ancestry_parent_step", "{0}的{1}"), _name(_path[i + 1]), Parent(_path[i + 1], id));
            if (!_graph.Contains(id)) edge += " · " + L("cn_ancestry_missing", "人物资料缺失");
            rows.Add(new RelationshipList.Row(relation, null, _name(id) + "\n" + edge));
        }
        _route.Set(rows);
        bool canLocate = _canLocate(pId);
        _locateButton.SetInteractable(canLocate);
        _status.text = canLocate ? L("cn_ancestry_locate_hint", "定位后高亮图中已展开的这段亲缘，可用“返回原图”恢复视角。")
            : L("cn_ancestry_outside", "此人在当前世系图之外；仍可在此查看已录亲缘路径。");
    }

    private string Relation(IReadOnlyList<long> pPath)
    {
        var terms = KinAddress.Along(_graph, pPath, new[] { pPath[0] });
        if (!string.IsNullOrEmpty(terms.Term)) return terms.Term;
        return !string.IsNullOrEmpty(terms.Plain) ? terms.Plain
            : string.Format(L("cn_ancestry_distance", "往上 {0} 代"), pPath.Count - 1);
    }

    private string Parent(long pChild, long pParent)
    {
        if (_graph.TryGet(pChild, out KinNode child))
        {
            if (child.father == pParent) return L("cn_ancestry_father", "父亲");
            if (child.mother == pParent) return L("cn_ancestry_mother", "母亲");
        }
        return L("cn_relationship_parent", "父母之一");
    }

    private void Locate()
    {
        if (_path != null && _locate(_selected, _path)) _window.Close();
    }

    private Text Caption(string pText, float pX, float pY, float pWidth, float pHeight, int pSize)
    {
        Text text = UiKit.TextAt(_window.Content, pText, pSize, TextAnchor.UpperLeft,
            UiPalette.SlabInk, pX, pY, pWidth, pHeight);
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
        return text;
    }

    private static string L(string pKey, string pFallback) => UiKit.Localize(pKey, pFallback);
}
