using UnityEngine;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 程序化生成的框面：石色边 + 金线 + 圆角 + 四角刻线，做成 9 宫格 sprite。
    ///
    /// 为什么不用原版 ScrollWindow 的九宫格：那是给原版小窗设计的，放大到整屏后
    /// 中段只剩一片平色，四角的云纹被拉成一条——样稿里的「卷面」感就是这么丢的。
    /// 这里用代码画一张 72x72（边框 24）的小图，靠 Sliced 拉伸四边，四角保持原样。
    /// </summary>
    internal static class UiChrome
    {
        private const int Size = 72;
        private const int Corner = 24;

        private static Sprite _frame;

        /// <summary>整屏浮层的外框（纸色内芯 + 双层金线 + 圆角）。</summary>
        internal static Sprite Frame()
        {
            if (_frame != null) return _frame;

            Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Point;

            Color32 paper = new Color32(60, 62, 52, 255);
            Color32 edge = new Color32(84, 74, 52, 255);
            Color32 gold = new Color32(150, 128, 86, 255);
            Color32 dim = new Color32(92, 86, 68, 255);
            Color32 clear = new Color32(0, 0, 0, 0);

            Color32[] pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    Color32 color;
                    if (!Rounded(x, y, 0, 7)) color = clear;
                    else if (!Rounded(x, y, 2, 5)) color = edge;
                    else if (Rounded(x, y, 4, 3) && !Rounded(x, y, 5, 2)) color = gold;
                    else if (Rounded(x, y, 9, 2) && !Rounded(x, y, 10, 2)) color = dim;
                    else color = paper;

                    // 角上的短刻线：样稿四角那两道，靠它把「框」和「板」分开。
                    if (color.a > 0 && Tick(x, y)) color = gold;
                    pixels[y * Size + x] = color;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            _frame = Sprite.Create(texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), 1f, 0,
                SpriteMeshType.FullRect, new Vector4(Corner, Corner, Corner, Corner));
            return _frame;
        }

        /// <summary>点是否落在「内缩 pInset、圆角 pRadius」的圆角矩形里。</summary>
        private static bool Rounded(int pX, int pY, int pInset, int pRadius)
        {
            int low = pInset;
            int high = Size - 1 - pInset;
            if (pX < low || pY < low || pX > high || pY > high) return false;

            int cx = pX < low + pRadius ? low + pRadius : (pX > high - pRadius ? high - pRadius : pX);
            int cy = pY < low + pRadius ? low + pRadius : (pY > high - pRadius ? high - pRadius : pY);
            int dx = pX - cx;
            int dy = pY - cy;
            return dx * dx + dy * dy <= pRadius * pRadius;
        }

        /// <summary>四角刻线：距角 13..20 的一段横与一段竖。</summary>
        private static bool Tick(int pX, int pY)
        {
            const int a = 13;
            const int b = 20;
            int high = Size - 1;

            bool nearLeft = pX >= a && pX <= b;
            bool nearRight = pX >= high - b && pX <= high - a;
            bool nearBottom = pY >= a && pY <= b;
            bool nearTop = pY >= high - b && pY <= high - a;

            if ((nearLeft || nearRight) && (pY == a || pY == high - a)) return true;
            if ((nearBottom || nearTop) && (pX == a || pX == high - a)) return true;
            return false;
        }
    }
}