using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// UI 3.4 紧凑净面铭牌（高 54–58px，供两庑功臣、殿外别录、短朝列表等复用）：
    /// - L+1 凸起净面石条（奇偶行轻微明暗差，绝非巨型黑砖）；
    /// - 左侧 24×24 镂空印（文青金 / 武朱砂 / 敕古铜 / 附淡灰，底衬 L-2 暗槽）；
    /// - 上行大号米白姓名 + 右对齐卒年或状态小标；下行一行精炼实绩。
    /// </summary>
    internal static class UiCompactRow
    {
        internal const float DefaultHeight = 56f;

        internal enum SealStyle
        {
            Civil = 0,
            Martial = 1,
            Gold = 2,
            Neutral = 3
        }

        internal static Button Create(Transform pParent, float pWidth, string pSealChar, SealStyle pSealStyle,
                                      string pName, string pMeta, string pDesc, bool pAltRow,
                                      UnityAction pOnClick, float pX = 0f, float pY = 0f,
                                      float pHeight = DefaultHeight,
                                      string pTooltipTitle = null, string pTooltipDesc = null)
        {
            float height = Mathf.Max(54f, pHeight);

            GameObject go = new GameObject("cn_compact_row", typeof(RectTransform), typeof(Image),
                typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, height);

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = height;
            layout.minHeight = height;

            Image bg = go.GetComponent<Image>();
            bg.sprite = UiChrome.RaisedPlinth();
            bg.type = Image.Type.Sliced;
            bg.color = pAltRow ? UiPalette.SlabRowEven : UiPalette.SlabRowOdd;

            Button button = go.GetComponent<Button>();
            button.targetGraphic = bg;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiPalette.StoneTint();
            if (pOnClick != null) button.onClick.AddListener(pOnClick);

            UiKit.Hairline(rect, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.LipTop);

            // 左侧 24×24 L-2 暗底镂空印
            const float padLeft = 11f;
            const float sealSize = 24f;
            float sealY = (height - 4f - sealSize) * 0.5f;
            CreateSeal(rect, pSealChar ?? string.Empty, pSealStyle, padLeft, sealY, sealSize);

            // 右侧两行文本区（独立多 Text 分级）
            float bodyX = padLeft + sealSize + 11f;
            float bodyW = Mathf.Max(40f, pWidth - bodyX - 11f);

            const int nameFont = 15;
            const int metaFont = 12;
            const int descFont = 12;
            float nameH = Mathf.Ceil(nameFont * 1.45f); // 22px >= 15*1.375
            float metaH = Mathf.Ceil(metaFont * 1.45f); // 18px >= 12*1.375
            float descH = Mathf.Ceil(descFont * 1.45f); // 18px >= 12*1.375

            string metaStr = pMeta ?? string.Empty;
            float metaW = metaStr.Length > 0
                ? Mathf.Min(bodyW * 0.44f, Mathf.Ceil(UiTextFit.Estimate(metaStr, metaFont)) + 6f)
                : 0f;
            float nameW = Mathf.Max(32f, bodyW - (metaW > 0f ? metaW + 8f : 0f));

            float topY = 6f;
            Text nameLabel = UiKit.TextAt(rect,
                UiTextFit.Truncate(pName ?? string.Empty, nameW, nameFont),
                nameFont, TextAnchor.MiddleLeft, UiPalette.SlabInk,
                bodyX, topY, nameW, nameH, UiFontRole.Body);
            nameLabel.supportRichText = false;
            nameLabel.raycastTarget = false;

            if (metaW > 0f)
            {
                Text metaLabel = UiKit.TextAt(rect,
                    UiTextFit.Truncate(metaStr, metaW, metaFont),
                    metaFont, TextAnchor.MiddleRight, UiPalette.SlabInkFaint,
                    bodyX + bodyW - metaW, topY + (nameH - metaH) * 0.5f, metaW, metaH, UiFontRole.Body);
                metaLabel.supportRichText = false;
                metaLabel.raycastTarget = false;
            }

            float descY = topY + nameH + 2f;
            Text descLabel = UiKit.TextAt(rect,
                UiTextFit.Truncate(pDesc ?? string.Empty, bodyW, descFont),
                descFont, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
                bodyX, descY, bodyW, descH, UiFontRole.Body);
            descLabel.supportRichText = false;
            descLabel.raycastTarget = false;

            if (!string.IsNullOrEmpty(pTooltipTitle) || !string.IsNullOrEmpty(pTooltipDesc))
            {
                UiRowTip.Attach(go,
                    EscapeTip(pTooltipTitle),
                    EscapeTip(pTooltipDesc));
            }

            return button;
        }

        /// <summary>两庑虚席暗槽（与 UiCompactRow 等高，L-2 内凹占位）。</summary>
        internal static RectTransform EmptyRow(Transform pParent, float pWidth, string pLabel,
                                               float pX = 0f, float pY = 0f, float pHeight = DefaultHeight)
        {
            float height = Mathf.Max(54f, pHeight);
            GameObject go = new GameObject("cn_compact_empty", typeof(RectTransform), typeof(Image),
                typeof(LayoutElement));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, height);

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = height;
            layout.minHeight = height;

            Image bg = go.GetComponent<Image>();
            bg.sprite = UiChrome.RecessWell(true);
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
            bg.raycastTarget = false;

            const int font = 13;
            float textH = Mathf.Ceil(font * 1.45f); // 19px >= 13*1.375
            Text label = UiKit.TextAt(rect, pLabel ?? string.Empty, font, TextAnchor.MiddleCenter,
                UiPalette.NicheText, 8f, (height - textH) * 0.5f, Mathf.Max(20f, pWidth - 16f), textH, UiFontRole.Body);
            label.supportRichText = false;
            label.raycastTarget = false;
            return rect;
        }

        private static void CreateSeal(Transform pParent, string pChar, SealStyle pStyle,
                                       float pX, float pY, float pSize)
        {
            Color borderColor;
            Color inkColor;
            switch (pStyle)
            {
                case SealStyle.Civil:
                    borderColor = UiPalette.CivilInk;
                    inkColor = UiPalette.CivilInk;
                    break;
                case SealStyle.Martial:
                    borderColor = UiPalette.MartialInk;
                    inkColor = UiPalette.MartialInk;
                    break;
                case SealStyle.Gold:
                    borderColor = UiPalette.Bronze;
                    inkColor = UiPalette.SlabGold;
                    break;
                default:
                    borderColor = UiPalette.SlabInkFaint;
                    inkColor = UiPalette.SlabInkMuted;
                    break;
            }

            GameObject wellGo = new GameObject("cn_row_seal_well", typeof(RectTransform), typeof(Image));
            wellGo.transform.SetParent(pParent, false);
            RectTransform wellRect = wellGo.transform as RectTransform;
            UiKit.TopLeft(wellRect, pX, pY, pSize, pSize);
            Image wellImg = wellGo.GetComponent<Image>();
            wellImg.sprite = UiChrome.RecessWell(true);
            wellImg.type = Image.Type.Sliced;
            wellImg.color = Color.white;
            wellImg.raycastTarget = false;

            GameObject frameGo = new GameObject("cn_row_seal_frame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(wellRect, false);
            UiKit.TopLeft(frameGo.transform as RectTransform, 0f, 0f, pSize, pSize);
            Image frameImg = frameGo.GetComponent<Image>();
            frameImg.sprite = UiChrome.HollowSealFrame();
            frameImg.type = Image.Type.Sliced;
            frameImg.color = borderColor;
            frameImg.raycastTarget = false;

            const int font = 13;
            float textH = Mathf.Max(pSize - 2f, Mathf.Ceil(font * 1.42f));
            Text text = UiKit.TextAt(wellRect, pChar, font, TextAnchor.MiddleCenter,
                inkColor, 0f, (pSize - textH) * 0.5f, pSize, textH, UiFontRole.Title);
            text.supportRichText = false;
            text.raycastTarget = false;
        }

        private static string EscapeTip(string pText)
        {
            return string.IsNullOrEmpty(pText) ? string.Empty : pText.Replace('<', '＜').Replace('>', '＞');
        }
    }
}
