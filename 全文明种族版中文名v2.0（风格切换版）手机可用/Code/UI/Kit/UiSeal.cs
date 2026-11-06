using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 朱印「宗正之印」。
    ///
    /// 样稿右上是双线方框里四枚朱字，字序是印面规矩：右列自上而下、左列自上而下
    /// （宗 / 正 / 之 / 印），不是横排。所以四格按下标算：row = i % 2、col = 1 - i / 2。
    /// 只画线不画底，压在纸纹上才像钤印而不是贴纸。
    /// </summary>
    internal static class UiSeal
    {
        internal static void Draw(Transform pParent, float pX, float pY, float pSize, string pText)
        {
            if (pParent == null || string.IsNullOrEmpty(pText) || pSize < 12f) return;

            Color ink = UiPalette.Seal;

            // 外框与内框（相距 3 单位，样稿就是双线）
            Box(pParent, pX, pY, pSize, ink);
            Box(pParent, pX + 3f, pY + 3f, pSize - 6f, ink);

            string text = pText;
            float cell = (pSize - 10f) * 0.5f;
            for (int i = 0; i < text.Length && i < 4; i++)
            {
                int row = i % 2;
                int col = 1 - i / 2;
                float x = pX + 4f + col * cell;
                float y = pY + 4f + row * cell;

                Text label = UiKit.TextAt(pParent, text.Substring(i, 1),
                    Mathf.Max(8, Mathf.RoundToInt(pSize * 0.32f)), TextAnchor.MiddleCenter, ink,
                    x, y, cell, cell);
                label.raycastTarget = false;
            }
        }

        private static void Box(Transform pParent, float pX, float pY, float pSize, Color pInk)
        {
            UiKit.Hairline(pParent, pX, pY, pSize, pInk);
            UiKit.Hairline(pParent, pX, pY + pSize - 1f, pSize, pInk);
            UiKit.VLine(pParent, pX, pY, pSize, pInk);
            UiKit.VLine(pParent, pX + pSize - 1f, pY, pSize, pInk);
        }
    }
}
