using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// UI 3.4 单行紧凑工具带、L-2 凹槽分段开关组与自适应字宽 L+1 凸起石钮。
    ///
    /// 设计约束：
    /// 1. 严禁把筛选/缩放/操作钮平分拉成整屏大黑砖；宽度始终按文字实宽 + 内边距收口；
    /// 2. 选中态从凹槽中以 L+1 浮起并加顶沿 1px BronzeHi 受光棱 + 暖金字；
    /// 3. 所有 Text 矩形高 >= 字号 * 1.375，且关闭富文本防玩家自定义名称注入标签。
    /// </summary>
    internal static class UiToolbar
    {
        internal const float BarHeight = 42f;
        internal const float ButtonHeight = 29f;
        internal const float SegmentTrackHeight = 29f;
        internal const float SegmentItemHeight = 25f;
        internal const float Gap = 8f;
        internal const int DefaultFontSize = 13;

        private static readonly Color SealTopLip = new Color32(0xB8, 0x5B, 0x4F, 255);

        internal enum ButtonTone
        {
            Stone = 0,
            Gold = 1,
            SealActive = 2
        }

        internal sealed class StoneButton
        {
            internal RectTransform rect;
            internal Button button;
            internal Image face;
            internal Image topLip;
            internal Text label;
            internal float width;
            internal float height;
            internal int fontSize;
            internal bool fixedWidth;
            internal ButtonTone tone;

            internal void SetTone(ButtonTone pTone)
            {
                tone = pTone;
                ApplyVisual();
            }

            internal void SetText(string pText)
            {
                string value = pText ?? string.Empty;
                if (label != null) label.text = value;
                if (!fixedWidth && rect != null)
                {
                    width = MeasureButtonWidth(value, fontSize);
                    Resize(width, height);
                }
            }

            internal void SetPosition(float pX, float pY)
            {
                if (rect != null) UiKit.TopLeft(rect, pX, pY, width, height);
            }

            internal void SetInteractable(bool pInteractable)
            {
                if (button != null) button.interactable = pInteractable;
                ApplyVisual();
            }

            internal void Resize(float pWidth, float pHeight)
            {
                width = pWidth;
                height = pHeight;
                if (rect != null) rect.sizeDelta = new Vector2(width, height);
                if (topLip != null) UiKit.TopLeft(topLip.rectTransform, 1f, 1f, Mathf.Max(0f, width - 2f), 1f);
                if (label != null)
                {
                    float textH = Mathf.Max(height - 6f, Mathf.Ceil(fontSize * 1.42f));
                    UiKit.TopLeft(label.rectTransform, 4f, (height - textH) * 0.5f - 1f, Mathf.Max(4f, width - 8f), textH);
                }
            }

            internal void ApplyVisual()
            {
                bool enabled = button == null || button.interactable;
                Color faceColor;
                Color lipColor;
                Color textColor;
                switch (tone)
                {
                    case ButtonTone.Gold:
                        faceColor = UiPalette.SlabButtonGold;
                        lipColor = UiPalette.BronzeHi;
                        textColor = UiPalette.SlabGold;
                        break;
                    case ButtonTone.SealActive:
                        faceColor = UiPalette.SealButtonActive;
                        lipColor = SealTopLip;
                        textColor = UiPalette.SealButtonText;
                        break;
                    default:
                        faceColor = UiPalette.SlabRowOdd;
                        lipColor = UiPalette.LipTop;
                        textColor = UiPalette.SlabInk;
                        break;
                }

                if (face != null) face.color = faceColor;
                if (topLip != null) topLip.color = enabled ? lipColor : UiPalette.Alpha(lipColor, 0.35f);
                if (label != null) label.color = enabled ? textColor : UiPalette.Alpha(textColor, 0.45f);
            }
        }

        internal sealed class SegmentedGroup
        {
            internal sealed class Item
            {
                internal Button button;
                internal Image bg;
                internal Image topLip;
                internal Text label;
            }

            internal RectTransform root;
            internal float width;
            internal float height;
            internal int selectedIndex;
            internal readonly List<Item> items = new List<Item>();

            internal void SetSelected(int pIndex)
            {
                selectedIndex = pIndex;
                for (int i = 0; i < items.Count; i++)
                {
                    bool active = i == pIndex;
                    Item item = items[i];
                    if (item.bg != null)
                    {
                        item.bg.sprite = active ? UiChrome.RaisedPlinth() : null;
                        item.bg.type = active ? Image.Type.Sliced : Image.Type.Simple;
                        item.bg.color = active ? UiPalette.SlabButtonGold : UiPalette.Transparent;
                    }
                    if (item.topLip != null) item.topLip.enabled = active;
                    if (item.label != null) item.label.color = active ? UiPalette.SlabGold : UiPalette.SlabInkFaint;
                }
            }

            internal void SetPosition(float pX, float pY)
            {
                if (root != null) UiKit.TopLeft(root, pX, pY, width, height);
            }
        }

        /// <summary>L-1 浅凹工具带底槽。</summary>
        internal static RectTransform CreateBar(Transform pParent, float pX, float pY, float pWidth,
                                                float pHeight = BarHeight, string pName = "cn_toolbar")
        {
            GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

            Image img = go.GetComponent<Image>();
            img.sprite = UiChrome.RecessWell(false);
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            img.raycastTarget = false;
            return rect;
        }

        /// <summary>2px 阴刻石缝分隔符（左暗右微亮）。</summary>
        internal static RectTransform Separator(Transform pParent, float pX, float pY, float pHeight = 18f)
        {
            GameObject go = new GameObject("cn_toolbar_sep", typeof(RectTransform));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, 2f, pHeight);

            UiKit.VLine(rect, 0f, 0f, pHeight, UiPalette.EdgeDark);
            UiKit.VLine(rect, 1f, 0f, pHeight, UiPalette.LipRecessBottom);
            return rect;
        }

        /// <summary>自适应字宽 L+1 凸起石钮。</summary>
        internal static StoneButton CompactButton(Transform pParent, string pName, string pText,
                                                  float pX, float pY, UnityAction pOnClick,
                                                  ButtonTone pTone = ButtonTone.Stone,
                                                  float pFixedWidth = 0f, float pHeight = ButtonHeight,
                                                  int pFontSize = DefaultFontSize)
        {
            string value = pText ?? string.Empty;
            bool isFixed = pFixedWidth > 0f;
            float width = isFixed ? pFixedWidth : MeasureButtonWidth(value, pFontSize);
            float height = Mathf.Max(pHeight, Mathf.Ceil(pFontSize * 1.42f) + 6f);

            GameObject go = new GameObject(pName ?? "cn_stone_btn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, width, height);

            Image face = go.GetComponent<Image>();
            face.sprite = UiChrome.RaisedPlinth();
            face.type = Image.Type.Sliced;

            Button button = go.GetComponent<Button>();
            button.targetGraphic = face;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiPalette.StoneTint();
            if (UiMobile.Touch) go.AddComponent<UiTouchTarget>();
            if (pOnClick != null) button.onClick.AddListener(pOnClick);

            Image lip = UiKit.Hairline(go.transform, 1f, 1f, Mathf.Max(0f, width - 2f), UiPalette.LipTop);

            float textH = Mathf.Max(height - 6f, Mathf.Ceil(pFontSize * 1.42f));
            Text label = UiKit.TextAt(go.transform, value, pFontSize, TextAnchor.MiddleCenter,
                UiPalette.SlabInk, 4f, (height - textH) * 0.5f - 1f, Mathf.Max(4f, width - 8f), textH, UiFontRole.Body);
            label.supportRichText = false;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;

            var handle = new StoneButton
            {
                rect = rect,
                button = button,
                face = face,
                topLip = lip,
                label = label,
                width = width,
                height = height,
                fontSize = pFontSize,
                fixedWidth = isFixed,
                tone = pTone
            };
            handle.ApplyVisual();
            return handle;
        }

        /// <summary>方形紧凑石钮（供 − / + 缩放键复用，默认 29×29）。</summary>
        internal static StoneButton SquareButton(Transform pParent, string pName, string pSymbol,
                                                 float pX, float pY, UnityAction pOnClick,
                                                 float pSize = ButtonHeight)
        {
            return CompactButton(pParent, pName, pSymbol, pX, pY, pOnClick, ButtonTone.Stone, pSize, pSize, 15);
        }

        /// <summary>L-2 深凹分段开关组：每项按字宽 + 内边距紧凑收口，选中项 L+1 浮起。</summary>
        internal static SegmentedGroup CreateSegmented(Transform pParent, string pName, string[] pLabels,
                                                       int pSelected, Action<int> pOnSelect,
                                                       float pX = 0f, float pY = 0f,
                                                       int pFontSize = DefaultFontSize, float pPadX = 20f)
        {
            const float trackPad = 2f;
            const float itemGap = 2f;
            float itemH = Mathf.Max(SegmentItemHeight, Mathf.Ceil(pFontSize * 1.42f) + 4f);
            float trackH = itemH + trackPad * 2f;

            GameObject go = new GameObject(pName ?? "cn_seg_group", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform root = go.transform as RectTransform;

            Image track = go.GetComponent<Image>();
            track.sprite = UiChrome.RecessWell(true);
            track.type = Image.Type.Sliced;
            track.color = Color.white;
            track.raycastTarget = false;

            var group = new SegmentedGroup
            {
                root = root,
                height = trackH,
                selectedIndex = pSelected
            };

            float cursorX = trackPad;
            int count = pLabels == null ? 0 : pLabels.Length;
            for (int i = 0; i < count; i++)
            {
                int index = i;
                string text = pLabels[i] ?? string.Empty;
                float itemW = Mathf.Max(34f, Mathf.Ceil(UiTextFit.Estimate(text, pFontSize)) + pPadX);

                GameObject itemGo = new GameObject("cn_seg_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                itemGo.transform.SetParent(root, false);
                RectTransform itemRect = itemGo.transform as RectTransform;
                UiKit.TopLeft(itemRect, cursorX, trackPad, itemW, itemH);

                Image itemBg = itemGo.GetComponent<Image>();
                itemBg.color = UiPalette.Transparent;

                Button itemBtn = itemGo.GetComponent<Button>();
                itemBtn.targetGraphic = itemBg;
                itemBtn.transition = Selectable.Transition.ColorTint;
                itemBtn.colors = UiPalette.StoneTint();
                if (pOnSelect != null)
                {
                    itemBtn.onClick.AddListener(delegate
                    {
                        group.SetSelected(index);
                        pOnSelect(index);
                    });
                }

                Image lip = UiKit.Hairline(itemGo.transform, 1f, 1f, Mathf.Max(0f, itemW - 2f), UiPalette.BronzeHi);
                lip.enabled = false;

                float textH = Mathf.Max(itemH - 4f, Mathf.Ceil(pFontSize * 1.42f));
                Text label = UiKit.TextAt(itemGo.transform, text, pFontSize, TextAnchor.MiddleCenter,
                    UiPalette.SlabInkFaint, 2f, (itemH - textH) * 0.5f - 1f, Mathf.Max(4f, itemW - 4f), textH,
                    UiFontRole.Body);
                label.supportRichText = false;
                label.raycastTarget = false;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;

                group.items.Add(new SegmentedGroup.Item
                {
                    button = itemBtn,
                    bg = itemBg,
                    topLip = lip,
                    label = label
                });

                cursorX += itemW + (i + 1 < count ? itemGap : 0f);
            }

            group.width = cursorX + trackPad;
            UiKit.TopLeft(root, pX, pY, group.width, trackH);
            group.SetSelected(pSelected);
            UiMobile.PrepareControls(go.transform);
            return group;
        }

        internal static float MeasureButtonWidth(string pText, int pFontSize)
        {
            return Mathf.Max(29f, Mathf.Ceil(UiTextFit.Estimate(pText ?? string.Empty, pFontSize)) + 24f);
        }
    }
}
