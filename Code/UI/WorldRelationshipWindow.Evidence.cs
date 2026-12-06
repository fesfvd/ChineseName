using System.Collections.Generic;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class WorldRelationshipWindow
{
    private enum EvidenceLink { End, Father, Mother, Parent, ThroughFather, ThroughMother, Child, Partner, Gap }

    private readonly struct EvidenceNode
    {
        internal readonly long Person;
        internal readonly EvidenceLink Next;
        internal readonly bool CommonAncestor;

        internal EvidenceNode(long pPerson, EvidenceLink pNext, bool pCommonAncestor = false)
        {
            Person = pPerson;
            Next = pNext;
            CommonAncestor = pCommonAncestor;
        }
    }

    private IReadOnlyList<EvidenceNode> BuildEvidence(bool pAffinity, List<long> pLeft, List<long> pRight, KinGraph pSnapshots)
    {
        var route = new List<EvidenceNode>(pLeft.Count + pRight.Count);
        for (int i = pLeft.Count - 1; i >= 0; i--)
        {
            EvidenceLink next = EvidenceLink.End;
            if (i > 0) next = Link(pLeft[i], pLeft[i - 1]);
            else if (pAffinity) next = EvidenceLink.Partner;
            else if (pRight.Count > 1) next = Link(pLeft[i], pRight[1]);
            route.Add(new EvidenceNode(pLeft[i], next, i == 0 && !pAffinity));
        }
        for (int i = pAffinity ? 0 : 1; i < pRight.Count; i++)
        {
            EvidenceLink next = i + 1 < pRight.Count ? Link(pRight[i], pRight[i + 1]) : EvidenceLink.End;
            route.Add(new EvidenceNode(pRight[i], next));
        }
        return route;

        KinNode? Node(long pId) => pSnapshots.TryGet(pId, out KinNode saved) ? saved : Read(pId);

        EvidenceLink Link(long pFrom, long pTo)
        {
            KinNode? from = Node(pFrom);
            KinNode? to = Node(pTo);
            if (from?.father == pTo) return EvidenceLink.Father;
            if (from?.mother == pTo) return EvidenceLink.Mother;
            if (to?.father == pFrom) return EvidenceLink.ThroughFather;
            if (to?.mother == pFrom) return EvidenceLink.ThroughMother;
            if (from?.parent1 == pTo || from?.parent2 == pTo) return EvidenceLink.Parent;
            if (to?.parent1 == pFrom || to?.parent2 == pFrom) return EvidenceLink.Child;
            return EvidenceLink.Gap;
        }
    }

    private const float EvidenceRowHeight = 76f;
    private const float EvidenceNodeY = 16f;

    private void OpenEvidence(bool pAffinity, IReadOnlyList<EvidenceNode> pRoute)
    {
        if (!SameWorld() || pRoute.Count == 0) return;
        if (_evidence != null) _evidence.Close();
        string title = pAffinity ? L("cn_relationship_affinity_path", "姻亲路径") : L("cn_relationship_blood_path", "血亲路径");
        UiWindow window = UiWindow.OpenModal(_window.Content, title, 560f, 540f, null);
        if (window == null) return;
        _evidence = window;
        float width = window.ContentWidth - 24f;
        Text endpoints = Caption(window.Content, string.Empty, UiPalette.ReaderBodySize, UiPalette.SlabGold,
            12f, 5f, width, 52f, TextAnchor.MiddleCenter, UiFontRole.Title);
        Put(endpoints, string.Format(L("cn_relationship_route_endpoints", "{0} 至 {1}"),
            Name(pRoute[0].Person), Name(pRoute[pRoute.Count - 1].Person)), 2);
        UiKit.Hairline(window.Content, 12f, 60f, width, UiPalette.Rule);
        ClanScrollList scroll = OpenReaderScroll(window, 66f, 10f, out float height);
        scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, pRoute.Count * EvidenceRowHeight);
        float rowWidth = scroll.ListWidth;
        int first = -1;
        var rows = new EvidenceRow[Mathf.Min(pRoute.Count, Mathf.CeilToInt(height / EvidenceRowHeight) + 2)];
        for (int i = 0; i < rows.Length; i++)
        {
            int slot = i;
            var row = new EvidenceRow
            {
                Root = Place(scroll.content, "cn_relationship_route_person", 0f, 0f, rowWidth, EvidenceRowHeight)
            };
            row.Above = UiKit.VLine(row.Root, 10f, 0f, EvidenceNodeY, UiPalette.Rule);
            row.Below = UiKit.VLine(row.Root, 10f, EvidenceNodeY, EvidenceRowHeight - EvidenceNodeY, UiPalette.Rule);
            row.Point = Place(row.Root, "cn_relationship_route_point", 7f, EvidenceNodeY - 3f, 7f, 7f)
                .gameObject.AddComponent<Image>();
            row.Point.raycastTarget = false;
            row.Name = Caption(row.Root, string.Empty, UiPalette.ReaderBodySize, UiPalette.SlabInk,
                24f, 0f, rowWidth - 92f, 31f, TextAnchor.MiddleLeft, UiFontRole.Title);
            row.State = Caption(row.Root, string.Empty, UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted,
                24f, 29f, rowWidth - 26f, 21f, TextAnchor.MiddleLeft);
            row.Links = Place(row.Root, "cn_relationship_route_links", 24f, 50f, rowWidth - 24f, 24f);
            row.Up = Caption(row.Links, string.Empty, UiPalette.ReaderNoteSize, UiPalette.SlabInk,
                16f, 0f, 82f, 24f, TextAnchor.MiddleLeft);
            row.Down = Caption(row.Links, string.Empty, UiPalette.ReaderNoteSize, UiPalette.SlabInk,
                128f, 0f, 94f, 24f, TextAnchor.MiddleLeft);
            DrawVerticalArrow(row.Links, 5f, false);
            DrawVerticalArrow(row.Links, 116f, true);
            row.Gap = Caption(row.Root, L("cn_relationship_route_gap", "谱系记录中断"), UiPalette.ReaderNoteSize,
                UiPalette.SlabInkMuted, 24f, 50f, rowWidth - 26f, 24f, TextAnchor.MiddleLeft);
            row.Details = Button(row.Root, rowWidth - 61f, 1f, 60f, L("cn_relationship_details", "资料"),
                () => ShowPerson(pRoute[first + slot].Person, window));
            rows[i] = row;
        }
        scroll.scroll.onValueChanged.AddListener(_ => Draw());
        UiKit.ApplyFont(window.Content);
        Draw();

        void Draw()
        {
            int start = Mathf.Max(0, Mathf.FloorToInt(scroll.content.anchoredPosition.y / EvidenceRowHeight));
            if (first == start) return;
            first = start;
            for (int slot = 0; slot < rows.Length; slot++)
            {
                int index = start + slot;
                EvidenceRow row = rows[slot];
                row.Root.gameObject.SetActive(index < pRoute.Count);
                if (index >= pRoute.Count) continue;
                EvidenceNode node = pRoute[index];
                EvidenceLink incoming = index == 0 ? EvidenceLink.End : pRoute[index - 1].Next;
                bool endpoint = index == 0 || index == pRoute.Count - 1;
                Actor actor = ClanLineageCanvas.Live(node.Person);
                KinNode? snapshot = Read(node.Person);
                UiKit.TopLeft(row.Root, 0f, index * EvidenceRowHeight, rowWidth, EvidenceRowHeight);
                PaintLine(row.Above, incoming);
                PaintLine(row.Below, node.Next);
                row.Point.color = node.CommonAncestor || endpoint ? UiPalette.SlabGold : UiPalette.SlabInkMuted;
                Put(row.Name, Name(node.Person));
                string sex = Sex(row.State, actor, snapshot);
                string state = (sex.Length > 0 ? sex + " · " : string.Empty) + LifeState(actor, snapshot);
                Put(row.State, node.CommonAncestor ? L("cn_relationship_shared_ancestor", "共祖") + " · " + state : state);
                bool hasEdge = node.Next != EvidenceLink.End && node.Next != EvidenceLink.Gap;
                row.Links.gameObject.SetActive(hasEdge);
                row.Gap.gameObject.SetActive(node.Next == EvidenceLink.Gap);
                if (hasEdge)
                {
                    KinNode? next = Read(pRoute[index + 1].Person);
                    var labels = EdgeTerms(node.Next, snapshot, next);
                    Put(row.Up, labels.Up);
                    Put(row.Down, labels.Down);
                }
                row.Details.SetInteractable(snapshot.HasValue);
            }
        }
    }

    private sealed class EvidenceRow
    {
        internal RectTransform Root, Links;
        internal Image Above, Below, Point;
        internal Text Name, State, Up, Down, Gap;
        internal UiToolbar.StoneButton Details;
    }

    private static void PaintLine(Image pLine, EvidenceLink pLink)
    {
        pLine.enabled = pLink != EvidenceLink.End && pLink != EvidenceLink.Gap;
        pLine.color = pLink == EvidenceLink.Partner ? UiPalette.SlabGold : UiPalette.Rule;
    }

    private static void DrawVerticalArrow(Transform pHost, float pX, bool pDown)
    {
        UiKit.VLine(pHost, pX, 3f, 17f, UiPalette.SlabGold);
        DrawArrowhead(pHost, pX, pDown ? 20f : 3f, pDown ? -90f : 90f);
    }

    private static (string Up, string Down) EdgeTerms(EvidenceLink pLink, KinNode? pAbove, KinNode? pBelow)
    {
        if (pLink == EvidenceLink.Partner)
        {
            string partner = L("cn_relationship_partner_link", "伴侣");
            return (partner, partner);
        }
        string parent = L("cn_relationship_parent", "父母之一");
        string children = L("cn_relationship_child", "子女");
        string aboveChild = pAbove.HasValue ? KinAddress.ChildName(pAbove.Value.female) : children;
        string belowChild = pBelow.HasValue ? KinAddress.ChildName(pBelow.Value.female) : children;
        return pLink switch
        {
            EvidenceLink.Father => (aboveChild, KinAddress.ParentName(false)),
            EvidenceLink.Mother => (aboveChild, KinAddress.ParentName(true)),
            EvidenceLink.ThroughFather => (KinAddress.ParentName(false), belowChild),
            EvidenceLink.ThroughMother => (KinAddress.ParentName(true), belowChild),
            EvidenceLink.Parent => (aboveChild, parent),
            _ => (parent, belowChild)
        };
    }

    private void BuildProfile(UiWindow pWindow, long pId, KinNode pNode, LineageIdentity pIdentity)
    {
        ClanScrollList scroll = OpenReaderScroll(pWindow, 6f, 45f, out _);
        float width = scroll.ListWidth - 8f;
        Actor actor = ClanLineageCanvas.Live(pId);
        float y = 4f;
        Add(Name(pId), UiPalette.ReaderTitleSize, UiPalette.SlabGold, UiFontRole.Title);
        Add(LifeState(actor, pNode), UiPalette.ReaderDetailSize, UiPalette.SlabInkMuted);
        if (actor?.clan != null) Add(actor.clan.name, UiPalette.ReaderDetailSize, UiPalette.SlabInk);
        if (actor?.kingdom != null) Add(actor.kingdom.name, UiPalette.ReaderDetailSize, UiPalette.SlabInk);
        if (pNode.birth != KinNode.UNKNOWN_BIRTH)
            Add(string.Format(L("cn_relationship_born", "出生 {0} 年"), pNode.birth), UiPalette.ReaderDetailSize, UiPalette.SlabInk);
        if (pNode.deathYear != KinNode.UNKNOWN_BIRTH)
            Add(string.Format(L("cn_relationship_died", "去世 {0} 年"), pNode.deathYear), UiPalette.ReaderDetailSize, UiPalette.SlabInk);
        if (pIdentity.Has)
        {
            y += 10f;
            UiKit.Hairline(scroll.content, 4f, y, width, UiPalette.Rule);
            y += 8f;
            foreach (string role in pIdentity.lines) Add(role, UiPalette.ReaderDetailSize, UiPalette.SlabInk);
        }
        scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, y + 8f);
        UiKit.ApplyFont(pWindow.Content);

        void Add(string pValue, int pSize, Color pColor, UiFontRole pRole = UiFontRole.Body)
        {
            string wrapped = UiTextFit.Wrap(pValue, width - pSize - 4f, pSize, int.MaxValue);
            int lines = 1;
            foreach (char letter in wrapped)
                if (letter == '\n') lines++;
            float height = Mathf.Ceil(lines * pSize * 1.4f);
            Caption(scroll.content, wrapped, pSize, pColor, 4f, y, width, height, TextAnchor.MiddleLeft, pRole);
            y += height + 2f;
        }
    }

    private static ClanScrollList OpenReaderScroll(UiWindow pWindow, float pTop, float pBottom, out float pHeight)
    {
        float width = pWindow.ContentWidth - 24f;
        pHeight = pWindow.ContentHeight - pTop - pBottom;
        ClanScrollList scroll = ClanScrollList.Create(pWindow.Content, pWindow.Content, width, pTop + pBottom, 0f,
            "cn_relationship_reader");
        UiKit.TopLeft((RectTransform)scroll.transform, 12f, pTop, width, pHeight);
        scroll.content.GetComponent<VerticalLayoutGroup>().enabled = false;
        scroll.content.GetComponent<ContentSizeFitter>().enabled = false;
        return scroll;
    }
}
