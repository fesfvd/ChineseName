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
        private static Sprite _slabWindowFrame;
        private static Sprite _recessWell;
        private static Sprite _recessDeep;
        private static Sprite _raisedPlinth;
        private static Sprite _tabletNormal;
        private static Sprite _tabletFounder;
        private static Sprite _hollowSeal;

        /// <summary>整屏浮层的外框（纸色内芯 + 双层金线 + 圆角）。保留供未迁旧窗兼容。</summary>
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

        // ---------------------------------------------------------------- UI 3.4 净面石雕凹凸 9-Slice（零渐变、零噪点）

        /// <summary>
        /// L0 全屏/定尺/弹层通用净面石板框（64×64，border 24）：
        /// 2px 深墨外边 + 顶沿 2px 受光石棱 + 内缘 7px 阴刻石槽 + 四角古铜回纹角标 + 底部 4px 赤褐厚石沿。
        /// </summary>
        internal static Sprite SlabWindowFrame()
        {
            if (_slabWindowFrame != null) return _slabWindowFrame;

            const int s = 64;
            const int border = 24;
            Color32 baseStone = UiPalette.SlabBase;
            Color32 edgeDark = UiPalette.EdgeDark;
            Color32 lipTop = UiPalette.LipTop;
            Color32 lipRecess = UiPalette.LipRecessBottom;
            Color32 earthLip = UiPalette.EarthLip;
            Color32 bronze = UiPalette.Bronze;
            Color32 bronzeDim = UiPalette.BronzeDim;
            Color32 leftLit = new Color32(0x3E, 0x41, 0x37, 255);
            Color32 rightShade = new Color32(0x28, 0x2A, 0x23, 255);

            Color32[] pixels = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    Color32 c = baseStone;

                    // 外石框：四周 2px 深墨外边 + 底部 4px 赤褐厚石沿 + 内侧 2px 底暗线
                    if (x <= 1 || x >= s - 2 || y >= s - 2 || y <= 1)
                    {
                        c = edgeDark;
                    }
                    else if (y >= 2 && y <= 5)
                    {
                        c = earthLip;
                    }
                    else if (y == 6 || y == 7)
                    {
                        c = edgeDark;
                    }
                    else if (y == s - 3 || y == s - 4)
                    {
                        // 顶沿 2px 受光石棱
                        c = lipTop;
                    }
                    else if (x == 2 || x == 3)
                    {
                        c = leftLit;
                    }
                    else if (x == s - 3 || x == s - 4)
                    {
                        c = rightShade;
                    }
                    else
                    {
                        // 内框阴刻槽（距顶/左/右 7px，距底 10px 以避开厚石沿）
                        const int leftIn = 7;
                        const int rightIn = s - 8;
                        const int topIn = s - 8;
                        const int botIn = 10;

                        if (y == topIn && x >= leftIn && x <= rightIn) c = edgeDark;
                        else if (x == leftIn && y >= botIn && y <= topIn) c = edgeDark;
                        else if (y == botIn && x >= leftIn && x <= rightIn) c = lipRecess;
                        else if (x == rightIn && y >= botIn && y <= topIn) c = lipRecess;

                        // 四角极简凿刻古铜角标（严格落在 24px corner 内，拉伸不畸变）
                        if (CornerCarve(x, y, s, out bool isDim))
                            c = isDim ? bronzeDim : bronze;
                    }

                    pixels[y * s + x] = c;
                }
            }

            _slabWindowFrame = BuildPointSprite(s, s, pixels, new Vector4(border, border, border, border));
            return _slabWindowFrame;
        }

        /// <summary>L-1 内凹石槽九宫格（正殿神龛、两庑槽、工具带、年表槽）。</summary>
        internal static Sprite RecessWell()
        {
            return RecessWell(false);
        }

        /// <summary>
        /// L-1（pDeep=false）或 L-2（pDeep=true）内凹石槽九宫格：
        /// 1px 深墨外边 + 顶部 3px 第一级硬内影 + 次级阶梯内影 + 左侧 2px 内影 + 底部 1px 受光石唇。
        /// 配合 Image.color = Color.white 使用，保证受光底唇不被乘算压黑。
        /// </summary>
        internal static Sprite RecessWell(bool pDeep)
        {
            if (pDeep && _recessDeep != null) return _recessDeep;
            if (!pDeep && _recessWell != null) return _recessWell;

            const int s = 24;
            const int border = 8;
            Color32 fill = pDeep ? UiPalette.SlabDeep : UiPalette.SlabRecess;
            Color32 edge = UiPalette.EdgeDark;
            Color32 shadow1 = UiPalette.ShadowHard;
            Color32 shadow2 = pDeep
                ? new Color32(0x14, 0x16, 0x11, 255)
                : new Color32(0x1C, 0x1E, 0x18, 255);
            Color32 leftShade = pDeep
                ? new Color32(0x11, 0x13, 0x0E, 255)
                : new Color32(0x1A, 0x1C, 0x16, 255);
            Color32 bottomLip = UiPalette.LipRecessBottom;

            Color32[] pixels = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    Color32 c = fill;
                    if (y == 0) c = bottomLip;                               // 底部 1px 受光石唇（凹入视觉核心）
                    else if (y == 1 || y == s - 1 || x == 0 || x == s - 1) c = edge;
                    else if (y >= s - 4) c = shadow1;                        // 顶沿 3px 硬内影
                    else if (!pDeep && y >= s - 6) c = shadow2;              // L-1 第二级阶梯硬内影
                    else if (x <= 2) c = leftShade;                          // 左侧 2px 硬内影
                    pixels[y * s + x] = c;
                }
            }

            Sprite sprite = BuildPointSprite(s, s, pixels, new Vector4(border, border, border, border));
            if (pDeep) _recessDeep = sprite;
            else _recessWell = sprite;
            return sprite;
        }

        /// <summary>
        /// L+1 凸起石木块九宫格（可按 Image.color 染色）：
        /// 1px 深边 + 顶沿 1px 受光棱 + 底部 2px 暗厚面 + 底外 2px 硬落影。
        /// 供立钮、铭牌、殿阶石槛、石供台与年表朝代条带统一复用。
        /// </summary>
        internal static Sprite RaisedPlinth()
        {
            if (_raisedPlinth != null) return _raisedPlinth;

            const int s = 24;
            Color32 fill = new Color32(230, 230, 230, 255);
            Color32 topLit = new Color32(255, 255, 255, 255);
            Color32 leftLit = new Color32(242, 242, 242, 255);
            Color32 rightShade = new Color32(192, 192, 192, 255);
            Color32 under = new Color32(146, 146, 142, 255);
            Color32 outline = new Color32(72, 74, 68, 255);
            Color32 dropShadow = new Color32(14, 16, 12, 140);

            Color32[] pixels = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    Color32 c = fill;
                    if (y <= 1) c = dropShadow;                              // 底部 2px 向下硬落影
                    else if (y == 2 || y == s - 1 || x == 0 || x == s - 1) c = outline;
                    else if (y == s - 2) c = topLit;                         // 顶沿 1px 受光棱
                    else if (y == 3 || y == 4) c = under;                    // 底部 2px 暗厚底面
                    else if (x == 1) c = leftLit;
                    else if (x == s - 2) c = rightShade;
                    pixels[y * s + x] = c;
                }
            }

            _raisedPlinth = BuildPointSprite(s, s, pixels, new Vector4(4, 6, 4, 4));
            return _raisedPlinth;
        }

        /// <summary>
        /// 神主牌位九宫格（乌木牌身 + 古铜边棱 + 底部木厚暗面 + 双级硬落影）。
        /// 配合 Image.color = Color.white 使用；碑额由 UiTabletCard 居中叠放以保比例。
        /// </summary>
        internal static Sprite TabletFrame(bool pFounder)
        {
            if (pFounder && _tabletFounder != null) return _tabletFounder;
            if (!pFounder && _tabletNormal != null) return _tabletNormal;

            const int s = 32;
            Color32 wood = pFounder ? UiPalette.TabletFounder : UiPalette.TabletWood;
            Color32 under = UiPalette.TabletUnder;
            Color32 border = pFounder ? UiPalette.Bronze : UiPalette.BronzeDim;
            Color32 topBevel = pFounder ? UiPalette.BronzeHi : UiPalette.Bronze;
            Color32 leftLit = pFounder
                ? new Color32(0x45, 0x3D, 0x2B, 255)
                : new Color32(0x39, 0x34, 0x27, 255);
            Color32 rightShade = new Color32(0x18, 0x16, 0x11, 255);
            Color32 shadow1 = UiPalette.ShadowHard;
            Color32 shadow2 = UiPalette.ShadowStep;

            int underRows = pFounder ? 4 : 3;
            int topRows = pFounder ? 2 : 1;

            Color32[] pixels = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    Color32 c = wood;
                    if (y <= 2) c = shadow2;                                 // 第二级阶梯硬落影
                    else if (y <= 5) c = shadow1;                            // 第一级硬落影
                    else if (y == 6 || y == s - 1 || x == 0 || x == s - 1) c = border;
                    else if (y >= s - 1 - topRows) c = topBevel;             // 顶沿受光金铜棱
                    else if (y <= 6 + underRows) c = under;                  // 底部木厚暗面
                    else if (x == 1) c = leftLit;
                    else if (x == s - 2) c = rightShade;
                    pixels[y * s + x] = c;
                }
            }

            Sprite sprite = BuildPointSprite(s, s, pixels, new Vector4(4, 12, 4, 5));
            if (pFounder) _tabletFounder = sprite;
            else _tabletNormal = sprite;
            return sprite;
        }

        /// <summary>镂空刻印方框九宫格（白底可按 Image.color 染朱砂/青金/古铜，替代实心色块）。</summary>
        internal static Sprite HollowSealFrame()
        {
            if (_hollowSeal != null) return _hollowSeal;

            const int s = 20;
            Color32 frame = new Color32(255, 255, 255, 235);
            Color32 tint = new Color32(255, 255, 255, 24);

            Color32[] pixels = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    bool onBorder = x == 0 || x == s - 1 || y == 0 || y == s - 1;
                    pixels[y * s + x] = onBorder ? frame : tint;
                }
            }

            _hollowSeal = BuildPointSprite(s, s, pixels, new Vector4(3, 3, 3, 3));
            return _hollowSeal;
        }

        private static bool CornerCarve(int pX, int pY, int pSize, out bool pDim)
        {
            pDim = false;
            const int inL = 10;
            const int arm = 10;
            int inR = pSize - 1 - inL;
            int inT = pSize - 1 - inL;
            const int inB = 13;

            // 左上（古铜）
            if ((pY == inT || pY == inT - 1) && pX >= inL && pX <= inL + arm) return true;
            if ((pX == inL || pX == inL + 1) && pY >= inT - arm && pY <= inT) return true;

            // 右上（古铜）
            if ((pY == inT || pY == inT - 1) && pX >= inR - arm && pX <= inR) return true;
            if ((pX == inR || pX == inR - 1) && pY >= inT - arm && pY <= inT) return true;

            // 左下（底臂暗古铜，左臂古铜）
            if ((pY == inB || pY == inB + 1) && pX >= inL && pX <= inL + arm) { pDim = true; return true; }
            if ((pX == inL || pX == inL + 1) && pY >= inB && pY <= inB + arm) return true;

            // 右下（暗古铜）
            if ((pY == inB || pY == inB + 1) && pX >= inR - arm && pX <= inR) { pDim = true; return true; }
            if ((pX == inR || pX == inR - 1) && pY >= inB && pY <= inB + arm) { pDim = true; return true; }

            return false;
        }

        internal static Texture2D BuildTexture(int pWidth, int pHeight, Color32[] pPixels, FilterMode pFilter)
        {
            Texture2D texture = new Texture2D(pWidth, pHeight, TextureFormat.RGBA32, pFilter != FilterMode.Point);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = pFilter;
            texture.SetPixels32(pPixels);
            texture.Apply();
            return texture;
        }

        internal static Sprite BuildPointSprite(int pWidth, int pHeight, Color32[] pPixels, Vector4 pBorder)
        {
            Texture2D texture = BuildTexture(pWidth, pHeight, pPixels, FilterMode.Point);
            return Sprite.Create(texture, new Rect(0f, 0f, pWidth, pHeight), new Vector2(0.5f, 0.5f), 1f, 0,
                SpriteMeshType.FullRect, pBorder);
        }
    }
}
