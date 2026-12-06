using System;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>凌烟阁与军志共用的纪事卡，布局随正文高度伸展。</summary>
internal static class ChronicleDeedCard
{
    internal static void Add(Transform pContent, float pW, MeritDeedRow pItem, bool pAlt, Color pStripe,
        Action open = null, bool wrapTitle = false)
    {
        var rowObject = new GameObject("cn_deed_row", typeof(RectTransform), typeof(LayoutElement));
        rowObject.transform.SetParent(pContent, false);
        var row = (RectTransform)rowObject.transform;
        float boxW = pW - 8f;
        var go = new GameObject("cn_deed_card", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(row, false);
        RectTransform box = go.transform as RectTransform;
        Image bg = go.GetComponent<Image>();
        bg.color = pAlt ? UiPalette.SlabRowEven : UiPalette.SlabRowOdd;
        bg.raycastTarget = open != null;
        if (open != null)
        {
            Button button = go.AddComponent<Button>();
            button.targetGraphic = bg;
            button.onClick.AddListener(() => open());
        }

        bool hasDetail = !string.IsNullOrEmpty(pItem.detail);
        float padX = 11f;
        float metaW = string.IsNullOrEmpty(pItem.rightMeta) ? 0f
            : Mathf.Clamp(UiTextFit.Estimate(pItem.rightMeta, 11) + 8f, 54f, boxW * 0.48f);
        float titleW = Mathf.Max(60f, boxW - padX - 8f - (metaW > 0f ? metaW + 6f : 0f));

        Text title = MakeText(box, wrapTitle ? pItem.title : UiTextFit.Truncate(pItem.title, titleW, 12),
            12, wrapTitle ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft,
            pItem.emphasis == MeritEmphasis.Gold ? UiPalette.SlabGold : UiPalette.SlabInk,
            padX, 5f, titleW, 18f, UiFontRole.Title);
        if (metaW > 0f)
        {
            MakeText(box, pItem.rightMeta, 11, TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                boxW - 8f - metaW, 5f, metaW, 18f, UiFontRole.Body);
        }

        float titleH = wrapTitle ? Mathf.Max(18f, ReaderParagraph.Place(title, padX, 5f, titleW)) : 18f;
        float detailY = 7f + titleH;
        float cardH = detailY + 3f;
        if (hasDetail)
        {
            Text det = MakeText(box, pItem.detail, 11, TextAnchor.UpperLeft,
                pItem.emphasis == MeritEmphasis.Warn ? UiPalette.MartialInk : UiPalette.SlabInkMuted,
                padX, detailY, boxW - padX - 8f, 16f, UiFontRole.Body);
            det.horizontalOverflow = HorizontalWrapMode.Wrap;
            float detH = Mathf.Max(16f, ReaderParagraph.Place(det, padX, detailY, boxW - padX - 8f));
            cardH = detailY + detH + 6f;
        }

        UiKit.TopLeft(box, 4f, 1f, boxW, cardH);
        UiKit.Hairline(box, 0f, cardH - 1f, boxW, UiPalette.EdgeDark);

        var stripe = new GameObject("cn_deed_stripe", typeof(RectTransform), typeof(Image));
        stripe.transform.SetParent(box, false);
        UiKit.TopLeft(stripe.transform as RectTransform, 0f, 0f, 3f, cardH);
        Image stImg = stripe.GetComponent<Image>();
        stImg.color = pItem.emphasis == MeritEmphasis.Gold ? UiPalette.SlabGold : pStripe;
        stImg.raycastTarget = false;

        UiKit.TopLeft(row, 0f, 0f, pW, cardH + 2f);
        LayoutElement layout = rowObject.GetComponent<LayoutElement>();
        layout.preferredWidth = pW;
        layout.minHeight = layout.preferredHeight = cardH + 2f;
    }

    private static Text MakeText(Transform parent, string value, int size, TextAnchor anchor,
        Color color, float x, float y, float width, float height, UiFontRole role)
    {
        Text text = UiKit.TextAt(parent, value ?? string.Empty, size, anchor, color,
            x, y, width, Mathf.Max(height, Mathf.Ceil(size * 1.42f)), role);
        text.supportRichText = false;
        text.raycastTarget = false;
        return text;
    }
}
