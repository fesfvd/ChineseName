using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed class CareerDetailsModal : MonoBehaviour
{
    private UiWindow _window;
    private object _world;
    private GameLanguageAsset _language;
    private ClanScrollList _scroll;
    private long _actorId;
    private int _year;
    private string _name;
    private ISet<(long kingdom, int dynasty)> _stages;

    internal static void Open(Transform parent, long actorId, int currentYear, string actorName = null,
        Action onClosed = null)
        => OpenScoped(parent, actorId, currentYear, actorName, null, onClosed);

    internal static void OpenScoped(Transform parent, long actorId, int currentYear, string actorName,
        ISet<(long kingdom, int dynasty)> stages, Action onClosed = null)
    {
        if (parent == null || actorId < 0 || !LineageLedger.WorldReady) return;
        var window = UiWindow.OpenModal(parent, L("identity_title", "人物详录"), 500f, 640f, () => onClosed?.Invoke());
        if (window == null) return;
        var modal = window.gameObject.AddComponent<CareerDetailsModal>();
        modal._window = window;
        modal._world = LineageLedger.Graph;
        modal._language = LocalizedTextManager.current_language;
        modal._actorId = actorId;
        modal._year = currentYear;
        modal._name = actorName;
        modal._stages = stages;
        modal.Draw();
    }

    private void Draw()
    {
        CareerIdentityReport.Identity identity = CareerIdentityReport.Detail(_actorId, _year, _stages);
        float w = _window.ContentWidth;
        float h = _window.ContentHeight;
        float scrollPosition = 1f;
        if (_scroll != null)
        {
            scrollPosition = _scroll.scroll.verticalNormalizedPosition;
            UiKit.Clear(_scroll.content);
        }
        else
        {
            _scroll = ClanScrollList.Create(_window.Content, _window.Content, w, 10f, 6f, "cn_career_identity_scroll", 10f);
            UiKit.TopLeft(_scroll.transform as RectTransform, 0f, 0f, w, h);
            _scroll.scroll.viewport.GetComponent<Image>().color = UiPalette.Transparent;
        }
        Transform content = _scroll.content;
        float width = _scroll.ListWidth - 4f;
        var sourceLabels = new Dictionary<(long, int), string>();

        string name = string.IsNullOrWhiteSpace(identity.Name) ? _name : identity.Name;
        Line(content, width, string.IsNullOrWhiteSpace(name) ? L("peerage_unknown_actor", "姓名失载") : name,
            18, UiPalette.SlabGold, UiFontRole.Title);
        if (identity.Titles.Count > 0)
            Line(content, width, FormatTitles(identity.Titles, width - 12f, 14), 14, UiPalette.SlabInk, UiFontRole.Title);
        else if (!identity.KnownUnlanded && identity.LastOffices.Count == 0)
            Line(content, width, L("identity_final_unknown", "末衔失载"), 13, UiPalette.SlabInkMuted, UiFontRole.Body);
        foreach (var office in identity.LastOffices)
            Line(content, width, CareerHistoryText29.Format("identity_last_office", "最后见载任职 · {0}", Describe(office)),
                12, UiPalette.SlabInkMuted, UiFontRole.Body);
        if (identity.KnownUnlanded)
            Line(content, width, identity.Deceased ? L("identity_unlanded_at_death", "卒时无爵") : L("identity_unlanded", "末任无爵"),
                12, UiPalette.SlabInkMuted, UiFontRole.Body);

        if (identity.Peaks.Count > 0)
        {
            Line(content, width, L("identity_living_peaks", "生前各类最高名衔"), 13, UiPalette.SlabGold, UiFontRole.Title);
            foreach (var entry in identity.Peaks)
                Line(content, width, Describe(entry), 12, UiPalette.SlabInk, UiFontRole.Body);
        }
        if (identity.History.Count > 0)
        {
            Line(content, width, L("identity_history", "履历"), 13, UiPalette.SlabGold, UiFontRole.Title);
            foreach (var entry in identity.History)
            {
                Line(content, width, Describe(entry), 12, UiPalette.SlabInk, UiFontRole.Body);
                if (entry.RelatedActorId < 0 || string.IsNullOrWhiteSpace(entry.RelatedActorName)) continue;
                float buttonW = Mathf.Min(width - 12f, 220f);
                UiToolbar.CompactButton(Row(content, width, 29f), "cn_career_related", entry.RelatedActorName,
                    6f, 0f, () => OpenScoped(_window.Content, entry.RelatedActorId, _year, entry.RelatedActorName, _stages),
                    pFixedWidth: buttonW, pHeight: 28f, pFontSize: 12);
            }
        }
        else
            Line(content, width, L("identity_history_unknown", "现存史料未见履历记载。"), 12, UiPalette.SlabInkMuted, UiFontRole.Body);

        UiKit.ApplyFont(_window.Frame);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
        _scroll.scroll.verticalNormalizedPosition = scrollPosition;

        string Describe(CareerIdentityReport.Entry entry)
        {
            string source = string.Empty;
            if (entry.KingdomId >= 0 && entry.DynastyIndex > 0)
            {
                var key = (entry.KingdomId, entry.DynastyIndex);
                if (!sourceLabels.TryGetValue(key, out source))
                {
                    var stage = LineageLedger.PolitiesOf(key.KingdomId).Find(p => p.index == key.DynastyIndex);
                    source = stage?.dynastyName ?? string.Empty;
                    sourceLabels.Add(key, source);
                }
            }
            return CareerHistoryText29.Dated(entry.Year, source.Length > 0 ? source + " · " + entry.Text : entry.Text);
        }
    }

    /// <summary>按整个名号换行，保留复合将军号和完整封号。</summary>
    internal static string FormatTitles(IReadOnlyList<string> titles, float width, float fontSize)
    {
        const string separator = " · ";
        var lines = new List<string>();
        string line = string.Empty;
        foreach (string title in titles)
        {
            string joined = line.Length == 0 ? title : line + separator + title;
            if (line.Length > 0 && UiTextFit.Estimate(joined, fontSize) > width)
            {
                lines.Add(line);
                line = title;
            }
            else line = joined;
        }
        if (line.Length > 0) lines.Add(line);
        return string.Join("\n", lines);
    }

    private static void Line(Transform parent, float width, string value, int size, Color color, UiFontRole role)
    {
        RectTransform row = Row(parent, width, 1f);
        Text text = UiKit.TextAt(row, value, size, TextAnchor.UpperLeft, color, 6f, 2f, width - 12f, 20f, role);
        text.supportRichText = false;
        text.raycastTarget = false;
        float height = Mathf.Max(Mathf.Ceil(size * 1.45f), ReaderParagraph.Place(text, 6f, 2f, width - 12f)) + 4f;
        UiKit.TopLeft(row, 0f, 0f, width, height);
        row.GetComponent<LayoutElement>().preferredHeight = height;
    }

    private static RectTransform Row(Transform parent, float width, float height)
    {
        var row = new GameObject("cn_career_identity_row", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        var rect = (RectTransform)row.transform;
        UiKit.TopLeft(rect, 0f, 0f, width, height);
        row.GetComponent<LayoutElement>().preferredHeight = height;
        return rect;
    }

    private static string L(string key, string fallback) => CareerHistoryText29.L(key, fallback);

    private void Update()
    {
        if (_window == null) return;
        if (!LineageLedger.WorldReady || !ReferenceEquals(_world, LineageLedger.Graph))
        {
            _window.Close();
            return;
        }
        if (_language == LocalizedTextManager.current_language) return;
        _language = LocalizedTextManager.current_language;
        _window.SetTitle(L("identity_title", "人物详录"));
        Draw();
    }
}
