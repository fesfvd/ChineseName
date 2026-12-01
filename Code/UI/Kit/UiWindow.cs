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
    /// 世系图、人物家谱、本纪三扇窗已共用这一套边框与标题，不再各写一份
    /// （D34 之前三扇窗各画各的遮罩和标题，改一次边距要改三处）。
    /// 大宗小宗（ClanTreeWindow）仍在手写遮罩/标题/关闭，尚未迁入本壳。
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

        /// <summary>3.4 全屏 / 阅读窗石楣顶栏高度。</summary>
        internal const float SlabHeaderHeight = 64f;

        /// <summary>3.4 紧凑弹层顶栏高度。</summary>
        internal const float ModalHeaderHeight = 46f;

        /// <summary>整窗距画布边缘：留 10 才是「全屏级」，但不至于顶到屏幕边。</summary>
        private const float Edge = 10f;

        private enum ShellStyle
        {
            Legacy = 0,
            Fullscreen = 1,
            Reader = 2,
            Modal = 3
        }

        /// <summary>当前浮层集合；原版返回边界按实际显示层级关闭最上层。</summary>
        private static readonly List<UiWindow> _open = new List<UiWindow>();

        /// <summary>开启序号：越大越靠上（后开的窗盖住先开的）。</summary>
        private static int _open_seq;

        private int _open_order;
        private bool _closing;
        private static int _backFrame = -1;

        private RectTransform _frame;
        private RectTransform _header;
        private RectTransform _plaque;
        private Text _title;
        private Text _subtitle;
        private UnityAction _onClose;
        private Canvas _canvas;
        private ScrollWindow _owner;

        /// <summary>纸纹贴图：旧版浮层共用一张，不随窗口销毁；3.4 净面窗壳不使用。</summary>
        private static Texture2D _paper;

        /// <summary>固定尺寸（&gt; 0 时生效）；0 表示铺满画布。</summary>
        private float _fixedWidth;
        private float _fixedHeight;

        /// <summary>固定尺寸按设计单位（1180×880）给，与整屏浮层同进设计空间。</summary>
        private bool _designUnits;

        private ShellStyle _style;

        /// <summary>框本体：调用方按需往里放内容，坐标以框左上角为原点。</summary>
        internal RectTransform Frame { get { return _frame; } }

        /// <summary>内容原点：已经让过标题条与内边距，宽高都算好了。</summary>
        internal RectTransform Content { get; private set; }

        /// <summary>3.4 顶栏左侧操作槽（紧挨左内沿，位于居中嵌匾左侧）。旧壳为 null。</summary>
        internal RectTransform HeaderLeft { get; private set; }

        /// <summary>3.4 顶栏右侧操作槽（位于居中嵌匾与关闭键之间）。旧壳为 null。</summary>
        internal RectTransform HeaderRight { get; private set; }

        /// <summary>3.4 顶栏左右槽可用宽度，供窗口按宽收口按钮。</summary>
        internal float HeaderSlotWidth { get; private set; }

        internal float ContentWidth { get; private set; }
        internal float ContentHeight { get; private set; }

        /// <summary>框根相对设计坐标的缩放系数；内容、字号和间距均不再乘它。</summary>
        internal float DesignScale { get; private set; }

        /// <summary>
        /// 在 pAnchor 所在画布上开一扇整屏窗。保留旧签名供未迁移窗口兼容。
        /// </summary>
        internal static UiWindow Open(Transform pAnchor, string pTitle, UnityAction pOnClose)
        {
            return OpenInternal(pAnchor, pTitle, pOnClose, 0f, 0f, false, ShellStyle.Legacy);
        }

        /// <summary>
        /// 设计单位定尺窗。保留旧签名供未迁移窗口兼容。
        /// </summary>
        internal static UiWindow OpenCardDesign(Transform pAnchor, string pTitle, float pWidthDesign,
                                                float pHeightDesign, UnityAction pOnClose)
        {
            return OpenInternal(pAnchor, pTitle, pOnClose, pWidthDesign, pHeightDesign, true, ShellStyle.Legacy);
        }

        /// <summary>
        /// UI 3.4 全屏画布窗（口径 A）：铺满画布（仅留 Edge=10px），
        /// 使用 SlabWindowFrame + L+1 石楣顶栏 + L-2 居中嵌匾，零噪点零塑料渐变。
        /// </summary>
        internal static UiWindow OpenFullscreen(Transform pAnchor, string pTitle, UnityAction pOnClose)
        {
            return OpenInternal(pAnchor, pTitle, pOnClose, 0f, 0f, false, ShellStyle.Fullscreen);
        }

        /// <summary>
        /// UI 3.4 定尺阅读 / 目录窗（口径 A）：默认 ReaderDesignWidth × ReaderDesignHeight，
        /// 窄屏自适应，使用 SlabWindowFrame + L+1 石楣顶栏 + L-2 居中嵌匾。
        /// </summary>
        internal static UiWindow OpenReader(Transform pAnchor, string pTitle, UnityAction pOnClose)
        {
            return OpenReader(pAnchor, pTitle, ReaderWidth(pAnchor, ReaderDesignWidth), ReaderDesignHeight, pOnClose);
        }

        /// <summary>UI 3.4 自定义定尺阅读 / 目录窗。</summary>
        internal static UiWindow OpenReader(Transform pAnchor, string pTitle, float pWidthDesign,
                                            float pHeightDesign, UnityAction pOnClose)
        {
            float width = pWidthDesign > 0f ? ReaderWidth(pAnchor, pWidthDesign) : ReaderWidth(pAnchor, ReaderDesignWidth);
            float height = pHeightDesign > 0f ? pHeightDesign : ReaderDesignHeight;
            return OpenInternal(pAnchor, pTitle, pOnClose, width, height, true, ShellStyle.Reader);
        }

        /// <summary>
        /// UI 3.4 居中紧凑弹层：用于详情、敕定、短朝选择等，不另开整屏大窗打断主视野。
        /// 默认宽 500、高 620（上限 760，自动适配窄屏）。
        /// </summary>
        internal static UiWindow OpenModal(Transform pAnchor, string pTitle, float pWidth, float pHeight,
                                           UnityAction pOnClose)
        {
            float targetWidth = pWidth > 0f ? pWidth : 500f;
            float width = ReaderWidth(pAnchor, targetWidth);
            float height = Mathf.Clamp(pHeight > 0f ? pHeight : 620f, 220f, 760f);
            return OpenInternal(pAnchor, pTitle, pOnClose, width, height, true, ShellStyle.Modal);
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

        private static UiWindow OpenInternal(Transform pAnchor, string pTitle, UnityAction pOnClose,
                                             float pWidth, float pHeight, bool pDesignUnits, ShellStyle pStyle)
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
            window._style = pStyle;
            window._open_order = ++_open_seq;
            _open.Add(window);
            if (pStyle == ShellStyle.Legacy) window.Build(pTitle);
            else window.BuildSlab(pTitle);
            return window;
        }

        /// <summary>换标题（换族、换人、换朝时用）。</summary>
        internal void SetTitle(string pTitle)
        {
            if (_title != null) _title.text = pTitle ?? string.Empty;
        }

        /// <summary>设置 3.4 嵌匾副标题（为空时自动隐藏，单标题居中对齐）。</summary>
        internal void SetSubtitle(string pSubtitle)
        {
            if (_subtitle == null || _title == null || _plaque == null) return;
            string text = pSubtitle ?? string.Empty;
            bool show = text.Length > 0 && _frame != null && _frame.sizeDelta.x >= 560f;
            _subtitle.gameObject.SetActive(show);
            _subtitle.text = text;

            float plaqueW = _plaque.sizeDelta.x;
            float plaqueH = _plaque.sizeDelta.y;
            if (show)
            {
                float titleH = Mathf.Ceil(_title.fontSize * 1.4f);
                float subH = Mathf.Ceil(_subtitle.fontSize * 1.42f);
                UiKit.TopLeft(_title.rectTransform, 10f, 3f, plaqueW - 20f, titleH);
                UiKit.TopLeft(_subtitle.rectTransform, 10f, Mathf.Max(3f + titleH - 2f, plaqueH - subH - 2f),
                    plaqueW - 20f, subH);
            }
            else
            {
                float titleH = Mathf.Min(plaqueH - 4f, Mathf.Ceil(_title.fontSize * 1.45f));
                UiKit.TopLeft(_title.rectTransform, 10f, (plaqueH - titleH) * 0.5f, plaqueW - 20f, titleH);
            }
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

        /// <summary>
        /// UI 3.4 净面石雕窗壳构建（Fullscreen / Reader / Modal 共用）：
        /// L0 SlabWindowFrame + L+1 石楣顶栏 + L-2 居中嵌匾（弹层为紧凑石楣左题）+ 凸起石关闭键；
        /// 零纸面噪点、零塑料渐变。
        /// </summary>
        private void BuildSlab(string pTitle)
        {
            RectTransform host = transform as RectTransform;
            float canvasWidth = host.rect.width > 1f ? host.rect.width : 1280f;
            float canvasHeight = host.rect.height > 1f ? host.rect.height : 720f;

            // 遮罩：点空白处关窗。
            GameObject backdrop = new GameObject("cn_window_backdrop", typeof(RectTransform));
            backdrop.transform.SetParent(transform, false);
            RectTransform backdropRect = backdrop.transform as RectTransform;
            backdropRect.anchorMin = Vector2.zero;
            backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = Vector2.zero;
            backdropRect.offsetMax = Vector2.zero;
            Image dim = backdrop.AddComponent<Image>();
            dim.color = new Color(0.03f, 0.04f, 0.03f, 0.74f);
            Button dismiss = backdrop.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(delegate { Close(); });

            float availableWidth = Mathf.Max(1f, canvasWidth - Edge * 2f);
            float availableHeight = Mathf.Max(1f, canvasHeight - Edge * 2f);
            float designScale = UiDesign.ScaleByHeight(availableHeight);
            float frameWidth = _designUnits ? _fixedWidth : Mathf.Max(320f, availableWidth / designScale);
            float frameHeight = _designUnits ? _fixedHeight : Mathf.Max(260f, availableHeight / designScale);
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
            frameImage.sprite = UiChrome.SlabWindowFrame();
            frameImage.type = Image.Type.Sliced;
            frameImage.color = Color.white;

            bool isModal = _style == ShellStyle.Modal;
            float headerHeight = isModal ? ModalHeaderHeight : SlabHeaderHeight;
            float borderSide = 4f;
            float headerTop = 4f;
            float headerWidth = Mathf.Max(120f, frameWidth - borderSide * 2f);

            // L+1 石楣顶栏
            GameObject headerGo = new GameObject("cn_window_header", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(frame.transform, false);
            _header = headerGo.transform as RectTransform;
            UiKit.TopLeft(_header, borderSide, headerTop, headerWidth, headerHeight);
            Image headerImg = headerGo.GetComponent<Image>();
            headerImg.color = UiPalette.SlabRaised;
            // 仅定尺窗与弹层支持拖顶栏移动，全屏窗本身铺满画布不拖出屏外。
            if (_style != ShellStyle.Fullscreen) UiDrag.Attach(headerImg, _frame);
            else headerImg.raycastTarget = false;

            // 石楣顶沿 1px 受光棱 + 底沿 1px 刻缝暗线 + 3px 向下阶梯硬投影
            UiKit.Hairline(_header, 0f, 0f, headerWidth, UiPalette.LipTop);
            UiKit.Hairline(_header, 0f, headerHeight - 1f, headerWidth, UiPalette.EdgeDark);
            GameObject shadowGo = new GameObject("cn_header_shadow", typeof(RectTransform), typeof(Image));
            shadowGo.transform.SetParent(frame.transform, false);
            UiKit.TopLeft(shadowGo.transform as RectTransform, borderSide, headerTop + headerHeight, headerWidth, 3f);
            Image shadowImg = shadowGo.GetComponent<Image>();
            shadowImg.color = UiPalette.ShadowStep;
            shadowImg.raycastTarget = false;

            float closeSize = isModal ? 28f : 30f;
            float closePad = isModal ? 12f : 18f;
            float closeX = headerWidth - closePad - closeSize;
            float closeY = (headerHeight - closeSize) * 0.5f;

            if (isModal)
            {
                // 紧凑弹层：左置暖金文楷大题 + 右侧紧凑 × 钮
                int titleFont = 19;
                float titleH = Mathf.Ceil(titleFont * 1.45f);
                float titleW = Mathf.Max(60f, closeX - 24f);
                _title = UiKit.TextAt(_header, UiTextFit.Truncate(pTitle ?? string.Empty, titleW, titleFont),
                    titleFont, TextAnchor.MiddleLeft,
                    UiPalette.SlabGold, 16f, (headerHeight - titleH) * 0.5f,
                    titleW, titleH, UiFontRole.Title);
                _title.supportRichText = false;
                _title.raycastTarget = false;
            }
            else
            {
                // 全屏/阅读窗：L-2 居中嵌匾 + 左右对称操作槽
                bool narrow = frameWidth < 680f;
                float plaqueMax = narrow ? Mathf.Max(160f, frameWidth * 0.50f) : Mathf.Min(460f, frameWidth * 0.36f);
                float plaqueW = Mathf.Clamp(plaqueMax, 160f, Mathf.Max(160f, headerWidth - 160f));
                float plaqueH = headerHeight - 10f;
                float plaqueX = (headerWidth - plaqueW) * 0.5f;

                GameObject plaqueGo = new GameObject("cn_window_plaque", typeof(RectTransform), typeof(Image));
                plaqueGo.transform.SetParent(_header, false);
                _plaque = plaqueGo.transform as RectTransform;
                UiKit.TopLeft(_plaque, plaqueX, 5f, plaqueW, plaqueH);
                Image plaqueImg = plaqueGo.GetComponent<Image>();
                plaqueImg.sprite = UiChrome.RecessWell(true);
                plaqueImg.type = Image.Type.Sliced;
                plaqueImg.color = Color.white;
                if (_style != ShellStyle.Fullscreen) UiDrag.Attach(plaqueImg, _frame);
                else plaqueImg.raycastTarget = false;

                int titleFont = narrow ? 17 : 21;
                float titleH = Mathf.Ceil(titleFont * 1.42f);
                _title = UiKit.TextAt(_plaque, pTitle ?? string.Empty, titleFont, TextAnchor.MiddleCenter,
                    UiPalette.SlabGold, 10f, (plaqueH - titleH) * 0.5f, plaqueW - 20f, titleH, UiFontRole.Title);
                _title.supportRichText = false;
                _title.raycastTarget = false;

                int subFont = 12;
                float subH = Mathf.Ceil(subFont * 1.42f);
                _subtitle = UiKit.TextAt(_plaque, string.Empty, subFont, TextAnchor.MiddleCenter,
                    UiPalette.SlabInkMuted, 10f, plaqueH - subH - 2f, plaqueW - 20f, subH, UiFontRole.Body);
                _subtitle.supportRichText = false;
                _subtitle.raycastTarget = false;
                _subtitle.gameObject.SetActive(false);

                // 顶栏左右操作槽（紧贴嵌匾两侧，不越过嵌匾也不压关闭键）
                float slotPad = narrow ? 10f : 18f;
                float leftSlotW = Mathf.Max(0f, plaqueX - slotPad - 8f);
                float rightSlotX = plaqueX + plaqueW + 8f;
                float rightSlotW = Mathf.Max(0f, closeX - 8f - rightSlotX);
                HeaderSlotWidth = Mathf.Min(leftSlotW, rightSlotW);

                GameObject leftGo = new GameObject("cn_header_left", typeof(RectTransform));
                leftGo.transform.SetParent(_header, false);
                HeaderLeft = leftGo.transform as RectTransform;
                UiKit.TopLeft(HeaderLeft, slotPad, 0f, leftSlotW, headerHeight);

                GameObject rightGo = new GameObject("cn_header_right", typeof(RectTransform));
                rightGo.transform.SetParent(_header, false);
                HeaderRight = rightGo.transform as RectTransform;
                UiKit.TopLeft(HeaderRight, rightSlotX, 0f, rightSlotW, headerHeight);
            }

            // 凸起石关闭键（×），放最后确保永远在最上层且热区独立
            Button closeButton = CreateSlabCloseButton(_header, closeX, closeY, closeSize);

            float contentPadX = isModal ? 14f : 10f;
            float contentTop = headerTop + headerHeight + 3f;
            float contentBottom = isModal ? 12f : 10f;
            float contentWidth = Mathf.Max(100f, frameWidth - contentPadX * 2f);
            float contentHeight = Mathf.Max(80f, frameHeight - contentTop - contentBottom);

            ContentWidth = contentWidth;
            ContentHeight = contentHeight;

            GameObject content = new GameObject("cn_window_content", typeof(RectTransform));
            content.transform.SetParent(frame.transform, false);
            Content = content.transform as RectTransform;
            UiKit.TopLeft(Content, contentPadX, contentTop, contentWidth, contentHeight);

            _header.SetAsLastSibling();
            if (closeButton != null) closeButton.transform.SetAsLastSibling();
        }

        private Button CreateSlabCloseButton(Transform pParent, float pX, float pY, float pSize)
        {
            GameObject go = new GameObject("cn_window_close", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(pParent, false);
            UiKit.TopLeft(go.transform as RectTransform, pX, pY, pSize, pSize);

            Image img = go.GetComponent<Image>();
            img.sprite = UiChrome.RaisedPlinth();
            img.type = Image.Type.Sliced;
            img.color = UiPalette.SlabRowOdd;

            Button button = go.GetComponent<Button>();
            button.targetGraphic = img;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiPalette.StoneTint();
            button.onClick.AddListener(delegate { Close(); });

            UiKit.Hairline(go.transform, 1f, 1f, pSize - 2f, UiPalette.LipTop);

            int fontSize = 16;
            float textH = Mathf.Max(pSize - 4f, Mathf.Ceil(fontSize * 1.375f));
            Text label = UiKit.TextAt(go.transform, "×", fontSize, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, 0f, (pSize - textH) * 0.5f - 1f, pSize, textH, UiFontRole.Body);
            label.supportRichText = false;
            label.raycastTarget = false;
            return button;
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
