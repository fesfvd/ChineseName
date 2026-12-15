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
        internal readonly string Detail;
        internal readonly Action Open;

        internal Row(string pText, Action pOpen = null, string pDetail = null)
        {
            Text = pText;
            Detail = pDetail;
            Open = pOpen;
        }
    }

    private readonly int _rowHeight;
    private readonly ClanScrollList _scroll;
    private readonly UiToolbar.StoneButton[] _buttons;
    private readonly Text[] _details;
    private readonly Image[] _links;
    private IReadOnlyList<Row> _rows = Array.Empty<Row>();
    private int _first = -1;
    private int _selected = -1;

    internal static void Open(UiWindow pWindow, float pTop, IReadOnlyList<Row> pRows)
    {
        new RelationshipList(pWindow, pTop).Set(pRows);
    }

    internal RelationshipList(UiWindow pWindow, float pTop, float pWidth = -1f, float pLeft = 8f,
        int pRowHeight = 29, float pBottom = 8f, bool pConnected = false)
    {
        _rowHeight = pRowHeight;
        float width = pWidth > 0f ? pWidth : pWindow.ContentWidth - 16f;
        float height = Mathf.Max(80f, pWindow.ContentHeight - pTop - pBottom);
        _scroll = ClanScrollList.Create(pWindow.Content, pWindow.Content, width, pTop + pBottom, 0f, "cn_relationship_rows");
        UiKit.TopLeft((RectTransform)_scroll.transform, pLeft, pTop, width, height);
        VerticalLayoutGroup layout = _scroll.content.GetComponent<VerticalLayoutGroup>();
        if (layout != null) layout.enabled = false;
        ContentSizeFitter fitter = _scroll.content.GetComponent<ContentSizeFitter>();
        if (fitter != null) fitter.enabled = false;
        _buttons = new UiToolbar.StoneButton[Mathf.CeilToInt(height / _rowHeight) + 2];
        _details = pRowHeight > 29 ? new Text[_buttons.Length] : null;
        _links = pConnected ? new Image[_buttons.Length] : null;
        for (int i = 0; i < _buttons.Length; i++)
        {
            int slot = i;
            _buttons[i] = UiToolbar.CompactButton(_scroll.content, "cn_relationship_row", string.Empty, 0f, 0f,
                () =>
                {
                    int index = _first + slot;
                    if (index >= 0 && index < _rows.Count) _rows[index].Open?.Invoke();
                }, UiToolbar.ButtonTone.Stone, _scroll.ListWidth - 2f, _rowHeight - 2,
                pRowHeight > 29 ? UiPalette.ReaderDetailSize : 12);
            _buttons[i].label.supportRichText = false;
            _buttons[i].label.alignment = TextAnchor.MiddleLeft;
            if (_details != null)
            {
                _buttons[i].label.horizontalOverflow = HorizontalWrapMode.Wrap;
                _buttons[i].label.verticalOverflow = VerticalWrapMode.Truncate;
                _details[i] = UiKit.TextAt(_buttons[i].rect, string.Empty, UiPalette.ReaderNoteSize,
                    TextAnchor.UpperLeft, UiPalette.SlabInkMuted, 6f, 28f, _scroll.ListWidth - 14f,
                    _rowHeight - 32f);
                _details[i].supportRichText = false;
                _details[i].horizontalOverflow = HorizontalWrapMode.Wrap;
                _details[i].verticalOverflow = VerticalWrapMode.Truncate;
                _details[i].raycastTarget = false;
            }
            if (_links != null)
            {
                _buttons[i].topLip.enabled = false;
                _links[i] = UiKit.VLine(_buttons[i].rect, 8f, 17f, _rowHeight, UiPalette.Rule);
                UiKit.Hairline(_buttons[i].rect, 5f, 16f, 7f, UiPalette.SlabGold);
            }
        }
        _scroll.scroll.onValueChanged.AddListener(_ => Draw());
    }

    internal void Set(IReadOnlyList<Row> pRows)
    {
        _rows = pRows;
        _scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, pRows.Count * _rowHeight);
        _scroll.scroll.StopMovement();
        _scroll.content.anchoredPosition = Vector2.zero;
        _first = -1;
        Draw();
    }

    internal void SetVisible(bool pVisible) => _scroll.gameObject.SetActive(pVisible);

    internal void Select(int pIndex)
    {
        _selected = pIndex;
        _first = -1;
        Draw();
    }

    private void Draw()
    {
        int first = Mathf.Max(0, Mathf.FloorToInt(_scroll.content.anchoredPosition.y / _rowHeight));
        if (first == _first) return;
        _first = first;
        for (int i = 0; i < _buttons.Length; i++)
        {
            int index = first + i;
            UiToolbar.StoneButton button = _buttons[i];
            button.rect.gameObject.SetActive(index < _rows.Count);
            if (index >= _rows.Count) continue;
            button.SetText(_rows[index].Text);
            button.SetPosition(0f, index * _rowHeight);
            button.SetInteractable(_rows[index].Open != null);
            button.SetTone(index == _selected ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
            if (_details != null)
            {
                float inset = _links != null ? 22f : 6f;
                UiKit.TopLeft(button.label.rectTransform, inset, 1f, _scroll.ListWidth - inset - 8f, 26f);
                UiKit.TopLeft(_details[i].rectTransform, inset, 28f, _scroll.ListWidth - inset - 8f,
                    _rowHeight - 32f);
                _details[i].text = _rows[index].Detail ?? string.Empty;
                UiRowTip.Attach(button.rect.gameObject, _rows[index].Text, _rows[index].Detail);
            }
            if (_links != null)
            {
                _links[i].enabled = index < _rows.Count - 1;
                button.face.color = UiPalette.Transparent;
                button.label.color = UiPalette.SlabInk;
            }
        }
    }
}
