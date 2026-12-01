using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// UI 3.4 竖长中式神主牌位、石供台与 L-2 虚位暗龛。
    ///
    /// 结构（与 ui-v3-mockup.html 1:1 对应）：
    /// - 极简锋利碑额（居中 46% 宽、4–5px 高）；
    /// - L+1 凸起哑光乌木牌身（UiChrome.TabletFrame）；
    /// - 独立多 Text 分级：顶额小标 + 镂空朱/金印 + L-2 深凹碑心（竖排大金字庙号 / 米白姓名 / 暗金年份）+ 固定配飨槽；
    /// - 固定配飨槽保证无配飨牌位与有配飨牌位同排齐平，不出现参差跳行。
    /// </summary>
    internal static class UiTabletCard
    {
        internal const float FounderWidth = 178f;
        internal const float FounderHeight = 220f;
        internal const float NormalWidth = 148f;
        internal const float NormalHeight = 192f;
        internal const float DaisWidth = 232f;
        internal const float DaisHeight = 10f;

        internal struct TabletSpec
        {
            internal bool isFounder;
            internal string posLabel;
            internal string templeTitle;
            internal string rulerName;
            internal string yearsText;
            internal string consortText;
            internal string emptyConsortText;
            internal string leftSeal;
            internal bool decreed;
            internal string decreeSeal;
            internal string tooltipTitle;
            internal string tooltipBody;
        }

        internal static Button Create(Transform pParent, float pX, float pY, float pWidth, float pHeight,
                                      TabletSpec pSpec, UnityAction pOnClick)
        {
            bool founder = pSpec.isFounder;
            float crestH = founder ? 5f : 4f;

            GameObject root = new GameObject(founder ? "cn_tablet_founder" : "cn_tablet",
                typeof(RectTransform), typeof(Image), typeof(Button));
            root.transform.SetParent(pParent, false);
            RectTransform rootRect = root.transform as RectTransform;
            UiKit.TopLeft(rootRect, pX, pY, pWidth, pHeight);

            Image bodyImg = root.GetComponent<Image>();
            bodyImg.sprite = UiChrome.TabletFrame(founder);
            bodyImg.type = Image.Type.Sliced;
            bodyImg.color = Color.white;

            Button button = root.GetComponent<Button>();
            button.targetGraphic = bodyImg;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiPalette.StoneTint();
            if (pOnClick != null) button.onClick.AddListener(pOnClick);

            // 极简锋利碑额（突出顶沿 4–5px，不肥不卡通）
            float crestW = Mathf.Round(pWidth * (founder ? 0.52f : 0.46f));
            GameObject crestGo = new GameObject("cn_tablet_crest", typeof(RectTransform), typeof(Image));
            crestGo.transform.SetParent(root.transform, false);
            UiKit.TopLeft(crestGo.transform as RectTransform, (pWidth - crestW) * 0.5f, -crestH, crestW, crestH + 1f);
            Image crestImg = crestGo.GetComponent<Image>();
            crestImg.color = founder ? UiPalette.TabletFounder : UiPalette.TabletWood;
            crestImg.raycastTarget = false;
            Color crestBorder = founder ? UiPalette.Bronze : UiPalette.BronzeDim;
            Color crestLit = founder ? UiPalette.BronzeHi : UiPalette.Bronze;
            UiKit.Hairline(crestGo.transform, 0f, 0f, crestW, crestBorder);
            UiKit.Hairline(crestGo.transform, 1f, 1f, Mathf.Max(0f, crestW - 2f), crestLit);
            UiKit.VLine(crestGo.transform, 0f, 0f, crestH, crestBorder);
            UiKit.VLine(crestGo.transform, crestW - 1f, 0f, crestH, crestBorder);

            // 顶额小标（有实义信息用 SlabInkMuted 保证暗乌木上清晰可读）
            int posFont = founder ? 12 : 11;
            float posH = Mathf.Ceil(posFont * 1.42f); // 16–18px >= 1.375
            float posInset = (!string.IsNullOrEmpty(pSpec.leftSeal) || pSpec.decreed) ? 28f : 10f;
            Text posText = UiKit.TextAt(root.transform,
                UiTextFit.Truncate(pSpec.posLabel ?? string.Empty, Mathf.Max(20f, pWidth - posInset * 2f), posFont),
                posFont, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted,
                posInset, 6f, Mathf.Max(20f, pWidth - posInset * 2f), posH, UiFontRole.Body);
            posText.supportRichText = false;
            posText.raycastTarget = false;

            // 左上镂空朱文印（如「祖」）
            if (!string.IsNullOrEmpty(pSpec.leftSeal))
            {
                AddHollowSeal(root.transform, "cn_seal_left", pSpec.leftSeal, 7f, 6f, 19f,
                    UiPalette.SealInk, UiPalette.MartialInk);
            }

            // 右上镂空古铜敕印（「敕」）
            if (pSpec.decreed)
            {
                string decreeMark = string.IsNullOrEmpty(pSpec.decreeSeal) ? "敕" : pSpec.decreeSeal;
                AddHollowSeal(root.transform, "cn_seal_decree", decreeMark, pWidth - 26f, 6f, 19f,
                    UiPalette.Bronze, UiPalette.SlabGold);
            }

            // L-2 深凿内凹碑心（顶额之下，固定配飨槽之上，底留 11px 让给木厚与硬落影）
            float padX = founder ? 11f : 9f;
            float coreY = 6f + posH + 3f;
            const float consortH = 20f;
            const float bottomMargin = 11f;
            float coreH = Mathf.Max(80f, pHeight - coreY - consortH - bottomMargin - 3f);
            float coreW = Mathf.Max(60f, pWidth - padX * 2f);

            GameObject coreGo = new GameObject("cn_tablet_core", typeof(RectTransform), typeof(Image));
            coreGo.transform.SetParent(root.transform, false);
            RectTransform coreRect = coreGo.transform as RectTransform;
            UiKit.TopLeft(coreRect, padX, coreY, coreW, coreH);
            Image coreImg = coreGo.GetComponent<Image>();
            coreImg.sprite = UiChrome.RecessWell(true);
            coreImg.type = Image.Type.Sliced;
            coreImg.color = Color.white;
            coreImg.raycastTarget = false;

            // 碑心内分级排版（底向上预留年份与姓名，顶部紧实居中排竖排庙号）
            int yearFont = founder ? 12 : 11;
            float yearH = Mathf.Ceil(yearFont * 1.45f); // 16–18px
            int nameFont = founder ? 16 : 15;
            float nameH = Mathf.Ceil(nameFont * 1.45f); // 22–24px

            float yearY = coreH - yearH - 4f;
            float nameY = yearY - nameH - 1f;
            float templeTop = 4f;
            float templeAvailH = Mathf.Max(32f, nameY - templeTop - 2f);

            // 核心视觉锚点：竖排大号霞鹜文楷暖金庙号
            string rawTemple = pSpec.templeTitle ?? string.Empty;
            string verticalTemple = Verticalize(rawTemple);
            int charCount = Mathf.Max(1, CountVerticalLines(verticalTemple));
            int maxTempleFont = founder ? 28 : 24;
            int templeFont = Mathf.Clamp(Mathf.FloorToInt(templeAvailH / (charCount * 1.38f)), 13, maxTempleFont);
            float templeH = Mathf.Min(templeAvailH, Mathf.Max(Mathf.Ceil(templeFont * 1.4f), templeAvailH));

            Text templeText = UiKit.TextAt(coreRect, verticalTemple, templeFont, TextAnchor.MiddleCenter,
                UiPalette.SlabGold, 4f, templeTop + (templeAvailH - templeH) * 0.5f,
                coreW - 8f, templeH, UiFontRole.Title);
            templeText.lineSpacing = charCount >= 4 ? 0.90f : 0.96f;
            templeText.supportRichText = false;
            templeText.raycastTarget = false;

            // 米白姓名
            Text nameText = UiKit.TextAt(coreRect,
                UiTextFit.Truncate(pSpec.rulerName ?? string.Empty, coreW - 10f, nameFont),
                nameFont, TextAnchor.MiddleCenter, UiPalette.SlabInk,
                5f, nameY, coreW - 10f, nameH, UiFontRole.Body);
            nameText.supportRichText = false;
            nameText.raycastTarget = false;

            // 暗金在位年份
            Text yearsText = UiKit.TextAt(coreRect,
                UiTextFit.Truncate(pSpec.yearsText ?? string.Empty, coreW - 8f, yearFont),
                yearFont, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted,
                4f, yearY, coreW - 8f, yearH, UiFontRole.Body);
            yearsText.supportRichText = false;
            yearsText.raycastTarget = false;

            // 固定配飨槽（无配飨也占位，保证同排牌心完全齐平；有配飨提亮至 SlabInkMuted，独祀留暗）
            float consortY = coreY + coreH + 2f;
            UiKit.Hairline(root.transform, padX, consortY, coreW, UiPalette.Alpha(UiPalette.Bronze, 0.28f));

            bool hasConsort = !string.IsNullOrEmpty(pSpec.consortText);
            string consortDisplay = hasConsort
                ? pSpec.consortText
                : (string.IsNullOrEmpty(pSpec.emptyConsortText) ? "— 独 祀 —" : pSpec.emptyConsortText);
            const int consortFont = 11;
            float consortTextH = Mathf.Ceil(consortFont * 1.45f); // 16px >= 11*1.375
            Text consortLabel = UiKit.TextAt(root.transform,
                UiTextFit.Truncate(consortDisplay, coreW, consortFont),
                consortFont, TextAnchor.MiddleCenter,
                hasConsort ? UiPalette.SlabInkMuted : UiPalette.Alpha(UiPalette.SlabInkFaint, 0.45f),
                padX, consortY + 2f, coreW, consortTextH, UiFontRole.Body);
            consortLabel.supportRichText = false;
            consortLabel.raycastTarget = false;

            if (!string.IsNullOrEmpty(pSpec.tooltipTitle) || !string.IsNullOrEmpty(pSpec.tooltipBody))
            {
                UiRowTip.Attach(root,
                    EscapeTip(pSpec.tooltipTitle),
                    EscapeTip(pSpec.tooltipBody));
            }

            return button;
        }

        /// <summary>太祖牌位下方的净面石供台（L+1 抬起石台 + 4px 硬落影）。</summary>
        internal static RectTransform StoneDais(Transform pParent, float pX, float pY,
                                                float pWidth = DaisWidth, float pHeight = DaisHeight)
        {
            GameObject go = new GameObject("cn_stone_dais", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

            Image img = go.GetComponent<Image>();
            img.sprite = UiChrome.RaisedPlinth();
            img.type = Image.Type.Sliced;
            img.color = UiPalette.SlabBase;
            img.raycastTarget = false;

            UiKit.Hairline(rect, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.LipTop);
            return rect;
        }

        /// <summary>L-2 深凿虚位暗龛（空缺位占位，保中轴对称建筑感）。</summary>
        internal static RectTransform EmptyNiche(Transform pParent, float pX, float pY,
                                                 float pWidth, float pHeight, string pLabel)
        {
            GameObject go = new GameObject("cn_tablet_niche", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

            Image img = go.GetComponent<Image>();
            img.sprite = UiChrome.RecessWell(true);
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            img.raycastTarget = false;

            const int font = 13;
            float textH = Mathf.Ceil(font * 1.45f); // 19px >= 13*1.375
            Text text = UiKit.TextAt(rect, pLabel ?? string.Empty, font, TextAnchor.MiddleCenter,
                UiPalette.NicheText, 8f, (pHeight - textH) * 0.5f, Mathf.Max(20f, pWidth - 16f), textH, UiFontRole.Body);
            text.supportRichText = false;
            text.raycastTarget = false;
            return rect;
        }

        private static void AddHollowSeal(Transform pParent, string pName, string pChar,
                                          float pX, float pY, float pSize, Color pFrameColor, Color pTextColor)
        {
            GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            UiKit.TopLeft(go.transform as RectTransform, pX, pY, pSize, pSize);

            Image frame = go.GetComponent<Image>();
            frame.sprite = UiChrome.HollowSealFrame();
            frame.type = Image.Type.Sliced;
            frame.color = pFrameColor;
            frame.raycastTarget = false;

            const int font = 11;
            float textH = Mathf.Max(pSize, Mathf.Ceil(font * 1.42f));
            Text label = UiKit.TextAt(go.transform, pChar, font, TextAnchor.MiddleCenter,
                pTextColor, 0f, (pSize - textH) * 0.5f, pSize, textH, UiFontRole.Title);
            label.supportRichText = false;
            label.raycastTarget = false;
        }

        /// <summary>将短庙号（2–4 字）转为真正的竖排逐字换行字符串。</summary>
        private static string Verticalize(string pText)
        {
            if (string.IsNullOrEmpty(pText)) return string.Empty;
            if (pText.Length <= 1 || pText.IndexOf('\n') >= 0) return pText;
            var sb = new StringBuilder(pText.Length * 2);
            for (int i = 0; i < pText.Length; i++)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(pText[i]);
                if (char.IsSurrogatePair(pText, i)) sb.Append(pText[++i]);
            }
            return sb.ToString();
        }

        private static int CountVerticalLines(string pText)
        {
            if (string.IsNullOrEmpty(pText)) return 1;
            int lines = 1;
            for (int i = 0; i < pText.Length; i++)
                if (pText[i] == '\n') lines++;
            return lines;
        }

        private static string EscapeTip(string pText)
        {
            return string.IsNullOrEmpty(pText) ? string.Empty : pText.Replace('<', '＜').Replace('>', '＞');
        }
    }
}
