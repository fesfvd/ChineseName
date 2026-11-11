using System;
using System.Collections.Generic;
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

        /// <summary>
        /// 阅读窗的版式基准：国史、氏谱、传承核查、往昔之国、家谱五扇窗共用。
        /// 以前每扇各写一份，改一次版式要改五处，漏一处就出现「家谱比国史小」。
        /// </summary>
        internal const float ReaderDesignWidth = 1000f;
        internal const float ReaderDesignHeight = 880f;
        internal const float ReaderInset = 28f;
        internal const float ReaderToolHeight = 32f;

        /// <summary>整窗距画布边缘：留 10 才是「全屏级」，但不至于顶到屏幕边。</summary>
        private const float Edge = 10f;

        /// <summary>当前浮层集合；原版返回边界按实际显示层级关闭最上层。</summary>
        private static readonly List<UiWindow> _open = new List<UiWindow>();

        /// <summary>开启序号：越大越靠上（后开的窗盖住先开的）。</summary>
        private static int _open_seq;

        private int _open_order;
        private bool _closing;
        private static int _backFrame = -1;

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

        /// <summary>框根相对设计坐标的缩放系数；内容、字号和间距均不再乘它。</summary>
        internal float DesignScale { get; private set; }

        /// <summary>
        /// 在 pAnchor 所在画布上开一扇整屏窗。pAnchor 用来找画布与原版窗口（借它的九宫格底图），
        /// 找不到画布返回 null，调用方按「开不了」处理即可。
        /// </summary>
        internal static UiWindow Open(Transform pAnchor, string pTitle, UnityAction pOnClose)
        {
            return Open(pAnchor, pTitle, pOnClose, 0f, 0f, false);
        }

        /// <summary>
        /// 设计单位定尺窗（人物家谱）：尺寸仍按 1180×880 那份样稿给，窗连同字号一起等比缩放。
        /// 屏小就整块收小，不裁行、不压字——与世系图同一套设计空间（D52）。
        /// </summary>
        internal static UiWindow OpenCardDesign(Transform pAnchor, string pTitle, float pWidthDesign,
                                                float pHeightDesign, UnityAction pOnClose)
        {
            return Open(pAnchor, pTitle, pOnClose, pWidthDesign, pHeightDesign, true);
        }

        /// <summary>
        /// 定尺阅读窗的设计宽度：先按画布实际高度换算可用设计宽，再夹到 pMaxDesignWidth。
        /// 国史与家谱共用这一条，窄屏才不会被固定宽度整块压小。
        /// </summary>
        internal static float ReaderWidth(Transform pAnchor, float pMaxDesignWidth)
        {
            if (pAnchor == null) return pMaxDesignWidth;
            Canvas canvas = pAnchor.GetComponentInParent<Canvas>();
            RectTransform rect = canvas == null ? null : canvas.transform as RectTransform;
            if (rect == null || rect.rect.height <= 1f) return pMaxDesignWidth;
            float height = Mathf.Max(1f, rect.rect.height - Edge * 2f);
            return Mathf.Min(pMaxDesignWidth, Mathf.Max(320f,
                (rect.rect.width - Edge * 2f) / UiDesign.ScaleByHeight(height)));
        }

        private static UiWindow Open(Transform pAnchor, string pTitle, UnityAction pOnClose,
                                     float pWidth, float pHeight, bool pDesignUnits)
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
            window._designUnits = pDesignUnits;
            window._open_order = ++_open_seq;
            _open.Add(window);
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
            if (_closing) return;
            _closing = true;
            UnityAction callback = _onClose;
            _onClose = null;
            gameObject.SetActive(false);
            Destroy(gameObject);
            if (callback != null) callback();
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

            // 框、标题和内容使用同一设计坐标；只在框根缩放一次。
            float availableWidth = Mathf.Max(1f, canvasWidth - Edge * 2f);
            float availableHeight = Mathf.Max(1f, canvasHeight - Edge * 2f);
            float designScale = UiDesign.ScaleByHeight(availableHeight);
            float frameWidth = _designUnits ? _fixedWidth : Mathf.Max(240f, availableWidth / designScale);
            float frameHeight = _designUnits ? _fixedHeight : Mathf.Max(220f, availableHeight / designScale);
            designScale = Mathf.Min(designScale, Mathf.Min(availableWidth / frameWidth,
                availableHeight / frameHeight));
            DesignScale = designScale;

            GameObject frame = new GameObject("cn_window_frame", typeof(RectTransform));
            frame.transform.SetParent(transform, false);
            _frame = frame.transform as RectTransform;
            _frame.anchorMin = _frame.anchorMax = new Vector2(0.5f, 0.5f);
            _frame.pivot = new Vector2(0.5f, 0.5f);
            _frame.anchoredPosition = Vector2.zero;
            _frame.sizeDelta = new Vector2(frameWidth, frameHeight);
            _frame.localScale = new Vector3(designScale, designScale, 1f);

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

            float contentWidth = frameWidth - Margin * 2f;
            float contentHeight = frameHeight - TitleHeight - Margin;

            ContentWidth = contentWidth;
            ContentHeight = contentHeight;

            // 标题牌：黑漆小匾 + 金发丝线，压在框顶正中。不用朱印（用户明确不要印）。
            float plateWidth = Mathf.Max(22f, Mathf.Min(380f, frameWidth - 150f));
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
                UiPalette.TitleSize + 2, TextAnchor.MiddleCenter,
                UiPalette.Gold, 4f, 0f, plateWidth - 8f, 22f, UiFontRole.Title);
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
            // 调用方直接使用 ContentWidth/Height，不再乘缩放系数。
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
            // Esc/返回由原版导航边界统一分派，不能再独立轮询同一次按键。
        }

        // 屏幕/UI 缩放变化时保留逻辑布局、滚动与焦点，仅重算根缩放；重开整屏窗再取新宽高比。
        private void OnRectTransformDimensionsChange()
        {
            if (_frame == null) return;
            RectTransform host = transform as RectTransform;
            float width = Mathf.Max(1f, host.rect.width - Edge * 2f);
            float height = Mathf.Max(1f, host.rect.height - Edge * 2f);
            DesignScale = Mathf.Min(UiDesign.ScaleByHeight(height),
                Mathf.Min(width / _frame.rect.width, height / _frame.rect.height));
            _frame.localScale = new Vector3(DesignScale, DesignScale, 1f);
            UiDrag drag = _frame.GetComponentInChildren<UiDrag>();
            if (drag != null) drag.ClampToArea();
        }

        internal static bool TryCloseTopmost()
        {
            if (_backFrame == Time.frameCount) return true;
            UiWindow top = Topmost();
            if (top == null) return false;
            _backFrame = Time.frameCount;
            top.Close();
            return true;
        }

        private bool IsTopmost() { return Topmost() == this; }

        private static UiWindow Topmost()
        {
            UiWindow top = null;
            foreach (UiWindow other in _open)
            {
                if (other == null || other._closing || !other.isActiveAndEnabled) continue;
                if (top == null || (other._canvas == top._canvas
                    ? other.transform.GetSiblingIndex() > top.transform.GetSiblingIndex()
                    : other._canvas.sortingOrder > top._canvas.sortingOrder ||
                      (other._canvas.sortingOrder == top._canvas.sortingOrder && other._open_order > top._open_order)))
                    top = other;
            }
            return top;
        }

        private void OnDestroy()
        {
            _open.Remove(this);
        }
    }
}
