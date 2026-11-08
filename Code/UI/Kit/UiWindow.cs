using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 整屏浮层窗口的壳：遮罩 + 九宫格框 + 标题牌 + 关闭键 + 内容原点。
    ///
    /// 世系图、大宗小宗、人物家谱、本纪四扇窗共用这一套边框与标题，不再各写一份
    /// （D34 之前三扇窗各画各的遮罩和标题，改一次边距要改三处）。
    /// 不克隆原版 TabbedWindow：那会把页签状态和 ScrollWindow._all_windows 一起带进来。
    /// </summary>
    internal sealed class UiWindow : MonoBehaviour
    {
        /// <summary>标题条高度：标题牌 22 高，上下各留 5。</summary>
        internal const float TitleHeight = 32f;

        /// <summary>框内内容距框左/右/底的内边距。</summary>
        internal const float Margin = 8f;

        /// <summary>整窗距画布边缘：留 10 才是「全屏级」，但不至于顶到屏幕边。</summary>
        private const float Edge = 10f;

        private RectTransform _frame;
        private Text _title;
        private UnityAction _onClose;
        private Canvas _canvas;
        private ScrollWindow _owner;

        /// <summary>纸纹贴图：四扇浮层共用一张，不随窗口销毁。</summary>
        private static Texture2D _paper;

        /// <summary>固定尺寸（&gt; 0 时生效）；0 表示铺满画布。</summary>
        private float _fixedWidth;
        private float _fixedHeight;

        /// <summary>固定尺寸按设计单位（1180×880）给，与整屏浮层同进设计空间。</summary>
        private bool _designUnits;

        /// <summary>框本体：调用方按需往里放内容，坐标以框左上角为原点。</summary>
        internal RectTransform Frame { get { return _frame; } }

        /// <summary>内容原点：已经让过标题条与内边距，宽高都算好了。</summary>
        internal RectTransform Content { get; private set; }

        internal float ContentWidth { get; private set; }
        internal float ContentHeight { get; private set; }

        /// <summary>当前窗口相对 1180×880 设计稿的缩放系数；内饰按设计像素排版时乘它。</summary>
        internal float DesignScale { get; private set; }

        /// <summary>
        /// 在 pAnchor 所在画布上开一扇整屏窗。pAnchor 用来找画布与原版窗口（借它的九宫格底图），
        /// 找不到画布返回 null，调用方按「开不了」处理即可。
        /// </summary>
        internal static UiWindow Open(Transform pAnchor, string pTitle, UnityAction pOnClose)
        {
            return Open(pAnchor, pTitle, pOnClose, 0f, 0f);
        }

        /// <summary>
        /// 定尺窗：人物家谱这种「一张小谱」不该铺满屏幕，但壳、遮罩、标题牌仍要与其他浮层一致，
        /// 所以复用同一个壳，只把框的尺寸收到 pWidth × pHeight（不超出画布）。
        /// </summary>
        internal static UiWindow OpenCard(Transform pAnchor, string pTitle, float pWidth, float pHeight,
                                          UnityAction pOnClose)
        {
            return Open(pAnchor, pTitle, pOnClose, pWidth, pHeight);
        }

        /// <summary>
        /// 设计单位定尺窗（人物家谱）：尺寸仍按 1180×880 那份样稿给，窗连同字号一起等比缩放。
        /// 屏小就整块收小，不裁行、不压字——与世系图同一套设计空间（D52）。
        /// </summary>
        internal static UiWindow OpenCardDesign(Transform pAnchor, string pTitle, float pWidthDesign,
                                                float pHeightDesign, UnityAction pOnClose)
        {
            UiWindow window = Open(pAnchor, pTitle, pOnClose, pWidthDesign, pHeightDesign);
            if (window != null) window._designUnits = true;
            return window;
        }

        private static UiWindow Open(Transform pAnchor, string pTitle, UnityAction pOnClose,
                                     float pWidth, float pHeight)
        {
            if (pAnchor == null) return null;
            Canvas canvas = pAnchor.GetComponentInParent<Canvas>();
            if (canvas == null) return null;

            GameObject host = new GameObject("cn_window", typeof(RectTransform));
            host.transform.SetParent(canvas.transform, false);
            host.transform.SetAsLastSibling();
            RectTransform hostRect = host.transform as RectTransform;
            hostRect.anchorMin = Vector2.zero;
            hostRect.anchorMax = Vector2.one;
            hostRect.offsetMin = Vector2.zero;
            hostRect.offsetMax = Vector2.zero;

            UiWindow window = host.AddComponent<UiWindow>();
            window._canvas = canvas;
            window._owner = pAnchor.GetComponentInParent<ScrollWindow>();
            window._onClose = pOnClose;
            window._fixedWidth = pWidth;
            window._fixedHeight = pHeight;
            window.Build(pTitle);
            return window;
        }

        /// <summary>换标题（换族、换人时用）。</summary>
        internal void SetTitle(string pTitle)
        {
            if (_title != null) _title.text = pTitle ?? string.Empty;
        }

        internal void Close()
        {
            UnityAction callback = _onClose;
            _onClose = null;
            if (callback != null) callback();
            if (this != null) Destroy(gameObject);
        }

        private void Build(string pTitle)
        {
            RectTransform host = transform as RectTransform;
            float canvasWidth = host.rect.width > 1f ? host.rect.width : 1280f;
            float canvasHeight = host.rect.height > 1f ? host.rect.height : 720f;

            // 遮罩：点空白处关窗。0.72 与旧世系图一致——再淡就分不清哪层是浮层。
            GameObject backdrop = new GameObject("cn_window_backdrop", typeof(RectTransform));
            backdrop.transform.SetParent(transform, false);
            RectTransform backdropRect = backdrop.transform as RectTransform;
            backdropRect.anchorMin = Vector2.zero;
            backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = Vector2.zero;
            backdropRect.offsetMax = Vector2.zero;
            Image dim = backdrop.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.72f);
            Button dismiss = backdrop.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(delegate { Close(); });

            // 等比系数按高度算：行高、字号都是纵向节奏，横着多出来的宽度留给列，不拉字。
            float designScale = UiDesign.ScaleByHeight(Mathf.Max(220f, canvasHeight - Edge * 2f));

            float frameWidth;
            float frameHeight;
            float availableWidth = Mathf.Max(240f, canvasWidth - Edge * 2f);
            float availableHeight = Mathf.Max(220f, canvasHeight - Edge * 2f);
            if (_designUnits)
            {
                // 设计单位定尺窗（人物家谱）：尺寸照 1180×880 的样稿给，整块窗等比缩放。
                float fit = Mathf.Min(1f, Mathf.Min(availableWidth / Mathf.Max(1f, _fixedWidth),
                                                   availableHeight / Mathf.Max(1f, _fixedHeight)));
                designScale = Mathf.Clamp(designScale * fit, 0.35f, 2f);

                // Q39：不管 fit 怎么算，框面最终都必须落在画布内。之前只夹了系数，
                // 极端宽高比下 frame 仍可能比画布宽，最右一列（在位年数）被画到屏幕外。
                frameWidth = Mathf.Min(availableWidth, Mathf.Max(240f, _fixedWidth * designScale));
                frameHeight = Mathf.Min(availableHeight, Mathf.Max(220f, _fixedHeight * designScale));

                // 框被画布夹小后，内容系数跟着收，保证 960 设计宽仍完整落在框内。
                float widthScale = frameWidth / Mathf.Max(1f, _fixedWidth);
                float heightScale = frameHeight / Mathf.Max(1f, _fixedHeight);
                designScale = Mathf.Clamp(Mathf.Min(designScale, Mathf.Min(widthScale, heightScale)),
                    0.35f, 2f);
                frameWidth = Mathf.Max(240f, _fixedWidth * designScale);
                frameHeight = Mathf.Max(220f, _fixedHeight * designScale);
            }
            else if (_fixedWidth > 0f || _fixedHeight > 0f)
            {
                // 定尺窗（屏幕单位）：尺寸由内容算，只夹在画布内。
                frameWidth = availableWidth;
                frameHeight = availableHeight;
                if (_fixedWidth > 0f) frameWidth = Mathf.Min(frameWidth, Mathf.Max(240f, _fixedWidth));
                if (_fixedHeight > 0f) frameHeight = Mathf.Min(frameHeight, Mathf.Max(220f, _fixedHeight));
                designScale = UiDesign.ScaleByHeight(frameHeight);
            }
            else
            {
                // 整屏浮层：铺满画布（用户 2026-11-06 要求）。
                // 上一版收成 1180:880 留黑边，世系图那种大谱被压成一小块，还不如铺满。
                frameWidth = availableWidth;
                frameHeight = availableHeight;
            }

            DesignScale = designScale;

            GameObject frame = new GameObject("cn_window_frame", typeof(RectTransform));
            frame.transform.SetParent(transform, false);
            _frame = frame.transform as RectTransform;
            _frame.anchorMin = _frame.anchorMax = new Vector2(0.5f, 0.5f);
            _frame.pivot = new Vector2(0.5f, 0.5f);
            _frame.anchoredPosition = Vector2.zero;
            _frame.sizeDelta = new Vector2(frameWidth, frameHeight);

            Image frameImage = frame.AddComponent<Image>();
            bool chrome = false;
            Sprite custom = UiChrome.Frame();
            if (custom != null)
            {
                // 自绘框面：纸芯、双层金线、圆角、四角刻线都画在贴图里，9 宫格拉伸四边。
                // 原版九宫格是给原版小窗做的，铺到整屏后四角云纹被拉直、中段成一片平色。
                frameImage.sprite = custom;
                frameImage.type = Image.Type.Sliced;
                frameImage.color = Color.white;
                chrome = true;
            }
            else
            {
                Sprite skin = FrameSprite();
                if (skin != null)
                {
                    frameImage.sprite = skin;
                    frameImage.type = Image.Type.Sliced;
                    frameImage.color = Color.white;
                }
                else
                {
                    frameImage.color = new Color(0.16f, 0.17f, 0.14f, 0.98f);
                }
            }

            // 纸面噪点：压在最上面，自绘框面也有，只是没有金线可叠。
            AddPaper(_frame, frameWidth, frameHeight);
            if (!chrome) AddFrameRules(_frame, frameWidth, frameHeight);

            // 整屏浮层把内容区换成「设计空间」：尺寸除以系数、子树整体乘系数。
            // 这样窗里的 9 号字、17 高的行、80 宽的卡片都按 1180×880 那份样稿的比例出现，
            // 屏幕再大也只是等比放大，不会出现「框很大、字很小、卡片挤成一排」。
            // 定尺窗（人物家谱）仍按屏幕单位排版：它的尺寸本来是内容算出来的，不该被放大。
            bool designSpace = (_designUnits || (_fixedWidth <= 0f && _fixedHeight <= 0f)) && designScale > 0.01f;
            float contentWidth = frameWidth - Margin * 2f;
            float contentHeight = frameHeight - TitleHeight - Margin;
            if (designSpace)
            {
                if (_designUnits)
                {
                    // 定尺窗的内容区仍是设计单位：边距与标题条是屏幕像素，换成设计单位要除以系数。
                    contentWidth = _fixedWidth - Margin * 2f / designScale;
                    contentHeight = _fixedHeight - (TitleHeight + Margin) / designScale;
                }
                else
                {
                    contentWidth /= designScale;
                    contentHeight /= designScale;
                }
            }

            ContentWidth = contentWidth;
            ContentHeight = contentHeight;

            // 标题牌：黑漆小匾 + 金发丝线，压在框顶正中。不用朱印（用户明确不要印）。
            float plateWidth = Mathf.Min(UiDesign.Px(designScale, 380f), frameWidth - 150f);
            float plateX = (frameWidth - plateWidth) * 0.5f;
            GameObject plate = new GameObject("cn_window_plate", typeof(RectTransform), typeof(Image));
            plate.transform.SetParent(frame.transform, false);
            RectTransform plateRect = plate.transform as RectTransform;
            UiKit.TopLeft(plateRect, plateX, 5f, plateWidth, 22f);
            Image plateImage = plate.GetComponent<Image>();
            plateImage.color = new Color(0.10f, 0.09f, 0.07f, 0.96f);
            // 标题牌兼作拖动把手（Q13）：Attach 会把 raycastTarget 打开，否则收不到拖拽事件。
            // 不要再给整个框面挂拖动：用户要拖的是里面的内容（世系图平移），
            // 框面吃走拖拽后，拖哪里都是窗口在动（2026-11-07 反馈）。
            UiDrag.Attach(plateImage, _frame);
            UiKit.Hairline(plate.transform, 0f, 0f, plateWidth, UiPalette.Rule);
            UiKit.Hairline(plate.transform, 0f, 21f, plateWidth, UiPalette.Rule);

            _title = UiKit.AnchoredText(plate.transform, pTitle,
                UiDesign.FontSize(designScale, UiPalette.TitleSize + 2), TextAnchor.MiddleCenter,
                UiPalette.Gold, 4f, 0f, plateWidth - 8f, 22f);
            _title.raycastTarget = false;

            // 关闭键放在标题牌右侧，压住框沿：与内容区不重叠，也不再和工具区的「搜索」抢位置（D29 教训）。
            string closeText = LocalizedTextManager.getText("cn_window_close");
            if (string.IsNullOrEmpty(closeText) || closeText == "cn_window_close") closeText = "关闭";
            // 关闭键：热区比字大一圈（62×26），并且放到最后一个兄弟——以前它在内容之前，
            // 下半截被后建的内容层吃掉，用户得点上半截才关得掉（2026-11-06 反馈）。
            Button closeButton = UiKit.Plate(frame.transform, "cn_window_close", closeText,
                frameWidth - 70f, 4f, 62f, 26f, delegate { Close(); }, UiPalette.Text, UiPalette.DetailSize);

            GameObject content = new GameObject("cn_window_content", typeof(RectTransform));
            content.transform.SetParent(frame.transform, false);
            Content = content.transform as RectTransform;
            UiKit.TopLeft(Content, Margin, TitleHeight, contentWidth, contentHeight);
            if (designSpace) Content.localScale = new Vector3(designScale, designScale, 1f);
            if (closeButton != null) closeButton.transform.SetAsLastSibling();
        }

        private static void AddPaper(RectTransform pFrame, float pWidth, float pHeight)
        {
            GameObject go = new GameObject("cn_window_paper", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(pFrame, false);

            RectTransform rect = go.transform as RectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(3f, 3f);
            rect.offsetMax = new Vector2(-3f, -3f);

            RawImage paper = go.GetComponent<RawImage>();
            paper.texture = PaperTexture();
            paper.uvRect = new Rect(0f, 0f, Mathf.Max(1f, pWidth / 64f), Mathf.Max(1f, pHeight / 64f));
            paper.color = new Color(1f, 1f, 1f, 0.5f);
            paper.raycastTarget = false;
        }

        /// <summary>64×64 的静态噪点，只生成一次；循环平铺后看不出接缝。</summary>
        private static Texture2D PaperTexture()
        {
            if (_paper != null) return _paper;

            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            System.Random random = new System.Random(20261105);
            Color32[] pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                byte value = (byte)random.Next(110, 175);
                pixels[i] = new Color32(value, value, value, (byte)random.Next(6, 20));
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            _paper = texture;
            return _paper;
        }

        /// <summary>框内四边的双线：外线 5、内线 8，四角自然叠成回纹的意思。</summary>
        private static void AddFrameRules(RectTransform pFrame, float pWidth, float pHeight)
        {
            UiKit.Hairline(pFrame, 5f, 5f, pWidth - 10f, UiPalette.Rule);
            UiKit.Hairline(pFrame, 5f, pHeight - 6f, pWidth - 10f, UiPalette.Rule);
            UiKit.VLine(pFrame, 5f, 5f, pHeight - 10f, UiPalette.Rule);
            UiKit.VLine(pFrame, pWidth - 6f, 5f, pHeight - 10f, UiPalette.Rule);

            UiKit.Hairline(pFrame, 9f, 9f, pWidth - 18f, UiPalette.RuleDim);
            UiKit.Hairline(pFrame, 9f, pHeight - 10f, pWidth - 18f, UiPalette.RuleDim);
            UiKit.VLine(pFrame, 9f, 9f, pHeight - 18f, UiPalette.RuleDim);
            UiKit.VLine(pFrame, pWidth - 10f, 9f, pHeight - 18f, UiPalette.RuleDim);
        }

        private Sprite FrameSprite()
        {
            if (_owner == null || _owner._bg_rect == null) return null;
            Image image = _owner._bg_rect.GetComponent<Image>();
            return image == null ? null : image.sprite;
        }

        private void Update()
        {
            if (_canvas == null)
            {
                Close();
                return;
            }

            // 原版窗口被切走时一并收起，避免浮层悬空。
            if (_owner != null && !_owner.gameObject.activeInHierarchy) Close();
            else if (Input.GetKeyDown(KeyCode.Escape)) Close();
        }
    }
}
