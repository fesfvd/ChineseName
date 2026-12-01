using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// UI 3.4 中轴分节与殿阶组件：
    /// 1. Centered：居中霞鹜文楷暖金标题 + 左右对称阴刻石槽线（1px 暗槽 + 1px 下唇微亮）；
    /// 2. HallDivider：居中标题 + 左右对称 L+1 凸起石槛殿阶，在太庙/凌烟阁明确区分君臣高程。
    /// </summary>
    internal static class UiSectionHeader
    {
        /// <summary>居中阴刻石线分节头（─── 正 殿 ───）。</summary>
        internal static RectTransform Centered(Transform pParent, float pWidth, string pTitle,
                                               string pSubtitle = null, float pX = 0f, float pY = 0f)
        {
            string title = pTitle ?? string.Empty;
            bool hasSub = !string.IsNullOrEmpty(pSubtitle);

            const int titleFont = 18;
            float titleH = Mathf.Ceil(titleFont * 1.45f); // 27px >= 18*1.375
            const int subFont = 12;
            float subH = hasSub ? Mathf.Ceil(subFont * 1.45f) : 0f;
            float totalH = titleH + (hasSub ? subH + 4f : 0f) + 6f;

            GameObject go = new GameObject("cn_section_centered", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, totalH);

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = totalH;
            layout.minHeight = totalH;

            float titleEst = Mathf.Ceil(UiTextFit.Estimate(title, titleFont)) + 20f;
            float titleW = Mathf.Min(pWidth - 16f, Mathf.Max(60f, titleEst));
            float titleX = (pWidth - titleW) * 0.5f;

            Text titleText = UiKit.TextAt(rect, title, titleFont, TextAnchor.MiddleCenter,
                UiPalette.SlabGold, titleX, 2f, titleW, titleH, UiFontRole.Title);
            titleText.supportRichText = false;
            titleText.raycastTarget = false;

            const float gap = 14f;
            float sideSpace = titleX - gap;
            float lineW = Mathf.Min(240f, sideSpace);
            if (lineW >= 16f)
            {
                float grooveY = 2f + titleH * 0.5f;
                float leftX = titleX - gap - lineW;
                float rightX = titleX + titleW + gap;
                DrawCarvedGroove(rect, leftX, grooveY, lineW);
                DrawCarvedGroove(rect, rightX, grooveY, lineW);
            }

            if (hasSub)
            {
                Text subText = UiKit.TextAt(rect, pSubtitle, subFont, TextAnchor.MiddleCenter,
                    UiPalette.SlabInkMuted, 8f, titleH + 4f, Mathf.Max(20f, pWidth - 16f), subH, UiFontRole.Body);
                subText.supportRichText = false;
                subText.raycastTarget = false;
            }

            return rect;
        }

        /// <summary>L+1 凸起净面石槛殿阶（═══ 殿 阶 · 功 臣 配 享 ═══）。</summary>
        internal static RectTransform HallDivider(Transform pParent, float pWidth, string pTitle,
                                                  float pX = 0f, float pY = 0f)
        {
            string title = pTitle ?? string.Empty;
            const int titleFont = 15;
            float titleH = Mathf.Ceil(titleFont * 1.50f); // 23px >= 15*1.375
            float totalH = titleH + 14f;

            GameObject go = new GameObject("cn_hall_divider", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, totalH);

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = totalH;
            layout.minHeight = totalH;

            float titleEst = Mathf.Ceil(UiTextFit.Estimate(title, titleFont)) + 24f;
            float titleW = Mathf.Min(pWidth - 16f, Mathf.Max(80f, titleEst));
            float titleX = (pWidth - titleW) * 0.5f;
            float titleY = (totalH - titleH) * 0.5f;

            Text titleText = UiKit.TextAt(rect, title, titleFont, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, titleX, titleY, titleW, titleH, UiFontRole.Title);
            titleText.supportRichText = false;
            titleText.raycastTarget = false;

            const float gap = 14f;
            float barW = titleX - gap;
            if (barW >= 18f)
            {
                float barH = 8f;
                float barY = (totalH - barH) * 0.5f;
                DrawStoneStepBar(rect, 0f, barY, barW, barH);
                DrawStoneStepBar(rect, titleX + titleW + gap, barY, barW, barH);
            }

            return rect;
        }

        private static void DrawCarvedGroove(Transform pParent, float pX, float pY, float pWidth)
        {
            UiKit.Hairline(pParent, pX, pY, pWidth, UiPalette.EdgeDark);
            UiKit.Hairline(pParent, pX, pY + 1f, pWidth, UiPalette.EdgeDark);
            UiKit.Hairline(pParent, pX, pY + 2f, pWidth, UiPalette.LipRecessBottom);
        }

        private static void DrawStoneStepBar(Transform pParent, float pX, float pY, float pWidth, float pHeight)
        {
            GameObject go = new GameObject("cn_step_bar", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            UiKit.TopLeft(go.transform as RectTransform, pX, pY, pWidth, pHeight);

            Image img = go.GetComponent<Image>();
            img.sprite = UiChrome.RaisedPlinth();
            img.type = Image.Type.Sliced;
            img.color = UiPalette.SlabRaised;
            img.raycastTarget = false;

            UiKit.Hairline(go.transform, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.BronzeDim);
        }
    }
}
