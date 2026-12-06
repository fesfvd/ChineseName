using System;
using System.Collections.Generic;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed class RelationshipList
{
    internal readonly struct Row
    {
        internal readonly string Text;
        internal readonly Action Open;

        internal Row(string pText, Action pOpen = null)
        {
            Text = pText;
            Open = pOpen;
        }
    }

    private const int RowHeight = 29;
    private readonly ClanScrollList _scroll;
    private readonly UiToolbar.StoneButton[] _buttons;
    private IReadOnlyList<Row> _rows = Array.Empty<Row>();
    private int _first = -1;

    internal static void Open(UiWindow pWindow, float pTop, IReadOnlyList<Row> pRows)
    {
        new RelationshipList(pWindow, pTop).Set(pRows);
    }

    internal RelationshipList(UiWindow pWindow, float pTop)
    {
        float width = pWindow.ContentWidth - 16f;
        float height = Mathf.Max(80f, pWindow.ContentHeight - pTop - 8f);
        _scroll = ClanScrollList.Create(pWindow.Content, pWindow.Content, width, pTop + 8f, 0f, "cn_relationship_rows");
        UiKit.TopLeft((RectTransform)_scroll.transform, 8f, pTop, width, height);
        VerticalLayoutGroup layout = _scroll.content.GetComponent<VerticalLayoutGroup>();
        if (layout != null) layout.enabled = false;
        ContentSizeFitter fitter = _scroll.content.GetComponent<ContentSizeFitter>();
        if (fitter != null) fitter.enabled = false;
        _buttons = new UiToolbar.StoneButton[Mathf.CeilToInt(height / RowHeight) + 2];
        for (int i = 0; i < _buttons.Length; i++)
        {
            int slot = i;
            _buttons[i] = UiToolbar.CompactButton(_scroll.content, "cn_relationship_row", string.Empty, 0f, 0f,
                () =>
                {
                    int index = _first + slot;
                    if (index >= 0 && index < _rows.Count) _rows[index].Open?.Invoke();
                }, UiToolbar.ButtonTone.Stone, _scroll.ListWidth - 2f, RowHeight - 2, 12);
            _buttons[i].label.supportRichText = false;
            _buttons[i].label.alignment = TextAnchor.MiddleLeft;
        }
        _scroll.scroll.onValueChanged.AddListener(_ => Draw());
    }

    internal void Set(IReadOnlyList<Row> pRows)
    {
        _rows = pRows;
        _scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, pRows.Count * RowHeight);
        _scroll.scroll.StopMovement();
        _scroll.content.anchoredPosition = Vector2.zero;
        _first = -1;
        Draw();
    }

    internal void SetVisible(bool pVisible) => _scroll.gameObject.SetActive(pVisible);

    private void Draw()
    {
        int first = Mathf.Max(0, Mathf.FloorToInt(_scroll.content.anchoredPosition.y / RowHeight));
        if (first == _first) return;
        _first = first;
        for (int i = 0; i < _buttons.Length; i++)
        {
            int index = first + i;
            UiToolbar.StoneButton button = _buttons[i];
            button.rect.gameObject.SetActive(index < _rows.Count);
            if (index >= _rows.Count) continue;
            button.SetText(_rows[index].Text);
            button.SetPosition(0f, index * RowHeight);
            button.SetInteractable(_rows[index].Open != null);
        }
    }
}
