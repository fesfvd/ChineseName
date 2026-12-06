using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// F2 史官简报：靠侧轻量吃瓜浮窗。
///
/// 职责与约束：
/// - 默认关闭零占屏，由底栏「宗法制」页签按钮开关；
/// - 挂于 <see cref="CanvasMain.canvas_ui"/>（低于 <c>canvas_windows</c>，不遮挡详情大窗）、不暂停游戏；
/// - 顶栏支持拖拽移动（钳制屏内）、折叠/展开成极简小条、手动刷新与关闭；
/// - 四周与四角支持 8 向边框拖拽缩放（折叠时仅左右调宽），底栏提供实时透明度滑条并记住本局几何与透明度；
/// - 节流刷新（展开且未折叠、距上次刷新 ≥ 1.8s 或年份变化/切页签/手刷时才调用 <see cref="WorldBriefingReport.BuildSnapshot"/>）；
/// - 全部数据来自 <see cref="WorldBriefingReport.BuildSnapshot"/>，严禁前端另算门槛或写账本；
/// - 4 枚带实时计数徽标页签（天命｜危局｜奇人｜大事），交互为「查档优先 + 行尾「寻」键飞镜头」。
/// </summary>
internal sealed class WorldBriefingWindow : MonoBehaviour
{
    private const float ReferencePanelWidth = 224f;
    private const float MinUiScale = 0.78f;
    private const float MaxUiScale = 1.10f;

    private const float MinPanelWidth = 148f;
    private const float MaxPanelWidth = 560f;
    private const float MinScrollHeight = 84f;
    private const float WellInset = 4f;
    private const float WellReserved = 8f;
    private const float ContenderTwoColMinWidth = 126f;
    private const float TwoColGridMinListWidth = 316f;

    private const float DefaultWidthRatio = 0.22f;
    private const float DefaultMinWidth = 196f;
    private const float DefaultMaxWidth = 224f;
    private const float DefaultHeightRatio = 0.50f;
    private const float DefaultMinHeight = 210f;
    private const float DefaultMaxHeight = 320f;

    private const float FramePadX = 4f;
    private const float FramePadTop = 4f;
    private const float FramePadBottom = 5f;
    private const float BaseHeaderHeight = 28f;
    private const float BaseHeaderBtnSize = 20f;
    private const float BaseTabsHeight = 24f;
    private const float BaseFooterHeight = 20f;
    private const float EdgeMargin = 10f;
    private const float TopOffset = 52f;
    private const float ScreenPad = 6f;

    private const float MinOpacity = 0.25f;
    private const float MaxOpacity = 1.00f;
    private const float DefaultOpacity = 0.72f;

    private const float RefreshIntervalSeconds = 1.8f;
    private const float YearChangeMinGapSeconds = 0.4f;
    private const float ResizeReflowMinInterval = 0.033f;
    private const float ResizeReflowMinDeltaW = 2f;

    private enum TabKind
    {
        Mandate = 0,
        Alerts = 1,
        Prodigies = 2,
        Events = 3
    }

    [Flags]
    private enum ResizeEdge
    {
        None = 0,
        Left = 1,
        Right = 2,
        Top = 4,
        Bottom = 8
    }

    private static bool _worldResetSubscribed;
    private static WorldBriefingWindow _instance;

    // 记住本局用户调好的位置、宽、高与透明度（关闭再重开直接还原，屏幕变小时安全钳制回屏内）
    private static bool _hasSavedLayout;
    private static float _savedLeft;
    private static float _savedTop;
    private static float _savedWidth;
    private static float _savedHeight;
    private static float _savedOpacity = DefaultOpacity;

    private RectTransform _host;
    private RectTransform _frame;
    private Image _frameImg;
    private readonly Image[] _outerBorders = new Image[4];

    private RectTransform _header;
    private Image _headerImg;
    private Image _headerTopLip;
    private Image _headerBottomRule;
    private Text _headerTitle;
    private UiToolbar.StoneButton _refreshBtn;
    private UiToolbar.StoneButton _collapseBtn;
    private UiToolbar.StoneButton _closeBtn;

    private RectTransform _body;
    private RectTransform _tabStrip;
    private Image _tabStripImg;
    private RectTransform _wellRect;
    private Image _wellImg;
    private ClanScrollList _scroll;
    private RectTransform _scrollRect;
    private Transform _column;

    private RectTransform _footer;
    private Image _footerImg;
    private Image _footerTopRule;
    private Text _opacityLabel;
    private Text _opacityValueText;
    private RectTransform _sliderTrackRect;
    private Image _sliderTrackBg;
    private Image _sliderFillImg;
    private RectTransform _sliderFillRect;
    private Image _sliderKnobImg;
    private RectTransform _sliderKnobRect;

    private readonly TabButtonRef[] _tabButtons = new TabButtonRef[4];
    private readonly List<ResizeHandleRef> _resizeHandles = new List<ResizeHandleRef>(8);
    private readonly List<Image> _cornerGripMarks = new List<Image>(6);

    private readonly List<SurfaceTintRef> _dynamicSurfaces = new List<SurfaceTintRef>();
    private readonly List<TextTintRef> _dynamicTexts = new List<TextTintRef>();
    private readonly List<UiToolbar.StoneButton> _dynamicButtons = new List<UiToolbar.StoneButton>();

    private TabKind _activeTab = TabKind.Mandate;
    private bool _collapsed;
    private float _panelWidth = DefaultMaxWidth;
    private float _expandedHeight = DefaultMaxHeight;
    private float _opacity = DefaultOpacity;
    private Vector2 _lastKnownAnchoredPos;

    private WorldBriefingSnapshot _snapshot;
    private float _lastRefreshTime = -100f;
    private int _lastYear = int.MinValue;
    private bool _dirty = true;

    private float _lastRenderedListWidth = -1f;
    private float _lastRenderedScale = -1f;
    private bool _lastRenderedTwoColGrid;
    private float _lastResizeReflowTime = -100f;

    internal static void Toggle(Transform pUiCanvasTransform)
    {
        if (pUiCanvasTransform == null) return;
        EnsureWorldResetHook();

        if (_instance != null)
        {
            Close();
            return;
        }

        Open(pUiCanvasTransform);
    }

    internal static void Close()
    {
        WorldBriefingWindow current = _instance;
        _instance = null;
        if (current != null)
        {
            current.SaveState();
            if (current._host != null)
            {
                current._host.gameObject.SetActive(false);
                Destroy(current._host.gameObject);
            }
        }
    }

    private static void EnsureWorldResetHook()
    {
        if (_worldResetSubscribed) return;
        _worldResetSubscribed = true;
        ImperialCeremonyEvents.OnWorldReset += HandleWorldReset;
    }

    private static void HandleWorldReset()
    {
        if (_instance == null) return;
        _instance._snapshot = null;
        _instance._lastYear = int.MinValue;
        _instance._dirty = true;
        _instance._lastRefreshTime = -100f;
        _instance.RefreshNow(true);
    }

    private static void Open(Transform pUiCanvasTransform)
    {
        GameObject hostGo = new GameObject("cn_world_briefing_host", typeof(RectTransform));
        hostGo.transform.SetParent(pUiCanvasTransform, false);
        hostGo.transform.SetAsLastSibling();
        RectTransform hostRect = hostGo.transform as RectTransform;
        hostRect.anchorMin = Vector2.zero;
        hostRect.anchorMax = Vector2.one;
        hostRect.offsetMin = Vector2.zero;
        hostRect.offsetMax = Vector2.zero;

        WorldBriefingWindow shell = hostGo.AddComponent<WorldBriefingWindow>();
        shell._host = hostRect;
        _instance = shell;

        shell.Build();
        shell.RefreshNow(true);
    }

    private void GetCanvasSize(out float pCanvasW, out float pCanvasH)
    {
        pCanvasW = _host != null && _host.rect.width > 100f ? _host.rect.width : 1280f;
        pCanvasH = _host != null && _host.rect.height > 100f ? _host.rect.height : 720f;
    }

    private static float ComputeUiScale(float pPanelWidth)
    {
        return Mathf.Clamp(pPanelWidth / ReferencePanelWidth, MinUiScale, MaxUiScale);
    }

    private static float SafeTextHeight(int pFontSize)
    {
        return Mathf.Ceil(pFontSize * 1.48f);
    }

    private static UiMetrics ComputeMetrics(float pPanelWidth)
    {
        float scale = ComputeUiScale(pPanelWidth);
        int headerTitleFont = Mathf.Clamp(Mathf.RoundToInt(11f * scale), 9, 12);
        int tabFont = Mathf.Clamp(Mathf.RoundToInt(10f * scale), 8, 11);
        int cardTitleFont = Mathf.Clamp(Mathf.RoundToInt(10.5f * scale), 9, 12);
        int cardBodyFont = Mathf.Clamp(Mathf.RoundToInt(9f * scale), 8, 11);
        int footerFont = Mathf.Clamp(Mathf.RoundToInt(9f * scale), 8, 10);
        int buttonFont = Mathf.Clamp(Mathf.RoundToInt(10f * scale), 9, 11);

        float headerTitleLineH = SafeTextHeight(headerTitleFont);
        float tabLineH = SafeTextHeight(tabFont);
        float cardTitleLineH = SafeTextHeight(cardTitleFont);
        float cardBodyLineH = SafeTextHeight(cardBodyFont);
        float footerLineH = SafeTextHeight(footerFont);
        float buttonLineH = SafeTextHeight(buttonFont);

        float headerBtnSize = Mathf.Max(buttonLineH + 2f, Mathf.Round(BaseHeaderBtnSize * scale));
        float headerHeight = Mathf.Max(Mathf.Max(headerBtnSize + 4f, headerTitleLineH + 5f),
            Mathf.Round(BaseHeaderHeight * scale));
        float tabsHeight = Mathf.Max(tabLineH + 5f, Mathf.Round(BaseTabsHeight * scale));
        float footerHeight = Mathf.Max(footerLineH + 4f, Mathf.Round(BaseFooterHeight * scale));

        float locateBtnSize = Mathf.Max(buttonLineH + 2f, Mathf.Round(18f * scale));
        float locateBtnRightPad = Mathf.Max(3f, Mathf.Round(3.5f * scale));
        float locateBtnGap = Mathf.Max(3f, Mathf.Round(4f * scale));

        return new UiMetrics
        {
            scale = scale,
            headerTitleFont = headerTitleFont,
            tabFont = tabFont,
            cardTitleFont = cardTitleFont,
            cardBodyFont = cardBodyFont,
            footerFont = footerFont,
            buttonFont = buttonFont,
            headerTitleLineH = headerTitleLineH,
            tabLineH = tabLineH,
            cardTitleLineH = cardTitleLineH,
            cardBodyLineH = cardBodyLineH,
            footerLineH = footerLineH,
            headerHeight = headerHeight,
            headerBtnSize = headerBtnSize,
            headerBtnGap = Mathf.Max(2f, Mathf.Round(2.5f * scale)),
            headerPadX = Mathf.Max(4f, Mathf.Round(6f * scale)),
            tabsHeight = tabsHeight,
            tabsWellGap = Mathf.Max(2f, Mathf.Round(2.5f * scale)),
            footerHeight = footerHeight,
            footerGap = Mathf.Max(2f, Mathf.Round(2.5f * scale)),
            sliderTrackH = Mathf.Max(3f, Mathf.Round(4f * scale)),
            sliderKnobW = Mathf.Max(6f, Mathf.Round(7f * scale)),
            sliderKnobH = Mathf.Min(footerHeight - 4f, Mathf.Max(9f, Mathf.Round(11f * scale))),
            cardPadX = Mathf.Max(5f, Mathf.Round(6f * scale)),
            cardPadY = Mathf.Max(2f, Mathf.Round(3f * scale)),
            cardLineGap = Mathf.Max(1f, Mathf.Round(1f * scale)),
            cardSpacing = Mathf.Max(2f, Mathf.Round(2f * scale)),
            gridColGap = Mathf.Max(3f, Mathf.Round(4f * scale)),
            stripeWidth = Mathf.Clamp(Mathf.Round(3f * scale), 2f, 4f),
            locateBtnSize = locateBtnSize,
            locateBtnRightPad = locateBtnRightPad,
            locateReserve = locateBtnSize + locateBtnRightPad + locateBtnGap,
            prodigyIconSize = Mathf.Round(18f * scale),
            prodigyIconGap = Mathf.Max(3f, Mathf.Round(4f * scale)),
            mandateBarHeight = Mathf.Max(5f, Mathf.Round(6f * scale)),
            contenderBarHeight = Mathf.Max(3f, Mathf.Round(4f * scale)),
            sectionHeight = Mathf.Max(cardBodyLineH + 3f, Mathf.Round(16f * scale))
        };
    }

    private static float ComputeCollapsedHeight(UiMetrics pMetrics)
    {
        return FramePadTop + pMetrics.headerHeight + FramePadBottom;
    }

    private static float ComputeMinExpandedHeight(UiMetrics pMetrics)
    {
        float chromeH = FramePadTop + pMetrics.headerHeight + 2f
            + pMetrics.tabsHeight + pMetrics.tabsWellGap
            + pMetrics.footerGap + pMetrics.footerHeight + FramePadBottom;
        return Mathf.Ceil(chromeH + MinScrollHeight + WellReserved);
    }

    private static void ResizeStoneButton(UiToolbar.StoneButton pBtn, float pSize, int pFontSize)
    {
        if (pBtn == null) return;
        pBtn.fontSize = pFontSize;
        if (pBtn.label != null) pBtn.label.fontSize = pFontSize;
        pBtn.Resize(pSize, pSize);
        if (pBtn.label != null)
        {
            float safeH = Mathf.Max(pSize - 4f, SafeTextHeight(pFontSize));
            UiKit.TopLeft(pBtn.label.rectTransform, 2f, (pSize - safeH) * 0.5f, Mathf.Max(4f, pSize - 4f), safeH);
        }
    }

    private void Build()
    {
        float canvasW;
        float canvasH;
        GetCanvasSize(out canvasW, out canvasH);

        float maxW = Mathf.Max(MinPanelWidth, Mathf.Min(MaxPanelWidth, canvasW - 24f));

        _opacity = Mathf.Clamp(_savedOpacity, MinOpacity, MaxOpacity);

        float initialLeft;
        float initialTop;
        if (_hasSavedLayout)
        {
            _panelWidth = Mathf.Clamp(_savedWidth, MinPanelWidth, maxW);
            UiMetrics savedMetrics = ComputeMetrics(_panelWidth);
            float minH = ComputeMinExpandedHeight(savedMetrics);
            float maxH = Mathf.Max(minH, canvasH - 36f);
            _expandedHeight = Mathf.Clamp(_savedHeight, minH, maxH);
            initialLeft = Mathf.Clamp(_savedLeft, ScreenPad, Mathf.Max(ScreenPad, canvasW - _panelWidth - ScreenPad));
            initialTop = Mathf.Clamp(_savedTop, ScreenPad, Mathf.Max(ScreenPad, canvasH - _expandedHeight - ScreenPad));
        }
        else
        {
            float defaultW = Mathf.Clamp(canvasW * DefaultWidthRatio, DefaultMinWidth, DefaultMaxWidth);
            _panelWidth = Mathf.Clamp(defaultW, MinPanelWidth, maxW);
            UiMetrics defaultMetrics = ComputeMetrics(_panelWidth);
            float minH = ComputeMinExpandedHeight(defaultMetrics);
            float maxH = Mathf.Max(minH, canvasH - 36f);
            float defaultH = Mathf.Clamp(canvasH * DefaultHeightRatio, DefaultMinHeight, DefaultMaxHeight);
            _expandedHeight = Mathf.Clamp(defaultH, minH, maxH);
            initialLeft = Mathf.Max(ScreenPad, canvasW - _panelWidth - EdgeMargin);
            initialTop = Mathf.Clamp(TopOffset, ScreenPad, Mathf.Max(ScreenPad, canvasH - _expandedHeight - ScreenPad));
        }

        UiMetrics m = ComputeMetrics(_panelWidth);

        // 浮窗本体：左上角锚定（anchor=(0,1), pivot=(0,1)），便于 8 向边框拖拽固定对侧边缘且完全兼容 UiDrag
        GameObject frameGo = new GameObject("cn_world_briefing_frame", typeof(RectTransform), typeof(Image));
        frameGo.transform.SetParent(_host, false);
        _frame = frameGo.transform as RectTransform;
        UiKit.TopLeft(_frame, initialLeft, initialTop, _panelWidth, _expandedHeight);
        _lastKnownAnchoredPos = _frame.anchoredPosition;

        _frameImg = frameGo.GetComponent<Image>();
        _frameImg.sprite = UiChrome.SlabWindowFrame();
        _frameImg.type = Image.Type.Sliced;
        _frameImg.color = Color.white;
        _frameImg.raycastTarget = true;

        BuildOuterBorders();

        // 1. 可拖动顶栏
        float innerW = _panelWidth - FramePadX * 2f;
        GameObject headerGo = new GameObject("cn_briefing_header", typeof(RectTransform), typeof(Image));
        headerGo.transform.SetParent(_frame, false);
        _header = headerGo.transform as RectTransform;
        UiKit.TopLeft(_header, FramePadX, FramePadTop, innerW, m.headerHeight);
        _headerImg = headerGo.GetComponent<Image>();
        _headerImg.color = UiPalette.SlabRaised;
        UiDrag.Attach(_headerImg, _frame);

        _headerTopLip = UiKit.Hairline(_header, 0f, 0f, innerW, UiPalette.LipTop);
        _headerBottomRule = UiKit.Hairline(_header, 0f, m.headerHeight - 1f, innerW, UiPalette.EdgeDark);

        _headerTitle = UiKit.TextAt(_header, L("cn_briefing_title", "史官简报"), m.headerTitleFont, TextAnchor.MiddleLeft,
            UiPalette.SlabGold, m.headerPadX, (m.headerHeight - m.headerTitleLineH) * 0.5f, 80f, m.headerTitleLineH, UiFontRole.Title);
        _headerTitle.supportRichText = false;
        _headerTitle.raycastTarget = false;

        _refreshBtn = UiToolbar.CompactButton(_header, "cn_briefing_refresh", "↻",
            0f, 0f, delegate { RefreshNow(false); }, UiToolbar.ButtonTone.Stone, m.headerBtnSize, m.headerBtnSize, m.buttonFont);
        ResizeStoneButton(_refreshBtn, m.headerBtnSize, m.buttonFont);
        UiRowTip.Attach(_refreshBtn.rect.gameObject, L("cn_briefing_refresh_tip", "立即刷新"), string.Empty);

        _collapseBtn = UiToolbar.CompactButton(_header, "cn_briefing_collapse", "−",
            0f, 0f, ToggleCollapse, UiToolbar.ButtonTone.Stone, m.headerBtnSize, m.headerBtnSize, m.buttonFont);
        ResizeStoneButton(_collapseBtn, m.headerBtnSize, m.buttonFont);
        UiRowTip.Attach(_collapseBtn.rect.gameObject, L("cn_briefing_collapse_tip", "折叠 / 展开"), string.Empty);

        _closeBtn = UiToolbar.CompactButton(_header, "cn_briefing_close", "×",
            0f, 0f, Close, UiToolbar.ButtonTone.Stone, m.headerBtnSize, m.headerBtnSize, m.buttonFont);
        ResizeStoneButton(_closeBtn, m.headerBtnSize, m.buttonFont);

        // 2. 展开内容区（4 枚计数页签 + 滚动石槽 + 底部透明度细脚）
        GameObject bodyGo = new GameObject("cn_briefing_body", typeof(RectTransform));
        bodyGo.transform.SetParent(_frame, false);
        _body = bodyGo.transform as RectTransform;

        float contentW = _panelWidth - FramePadX * 2f - 4f;
        BuildTabStrip(contentW, m);

        // 石槽加 RectMask2D：保证极限小高度下滚动区也绝不越界覆盖底部滑条
        GameObject wellGo = new GameObject("cn_briefing_well", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        wellGo.transform.SetParent(_body, false);
        _wellRect = wellGo.transform as RectTransform;
        _wellImg = wellGo.GetComponent<Image>();
        _wellImg.sprite = UiChrome.RecessWell(false);
        _wellImg.type = Image.Type.Sliced;
        _wellImg.color = Color.white;
        _wellImg.raycastTarget = false;

        _scroll = ClanScrollList.Create(_wellRect, _wellRect, Mathf.Max(100f, contentW - WellReserved), WellReserved,
            m.cardSpacing, "cn_briefing_scroll", WellReserved);
        _scrollRect = _scroll.transform as RectTransform;
        _column = _scroll.content;

        BuildFooter(contentW, m);
        BuildResizeHandles();

        ApplyLayoutGeometry(initialLeft, initialTop, _panelWidth, _expandedHeight);
        UpdateResizeHandlesForCollapse();
        ApplyOpacity();
        SaveState();
        UiKit.ApplyFont(_frame);
    }

    private void BuildOuterBorders()
    {
        for (int i = 0; i < 4; i++)
        {
            GameObject go = new GameObject("cn_briefing_border_" + i, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_frame, false);
            Image img = go.GetComponent<Image>();
            img.color = UiPalette.Bronze;
            img.raycastTarget = false;
            _outerBorders[i] = img;
        }
    }

    private void BuildTabStrip(float pWidth, UiMetrics pMetrics)
    {
        GameObject stripGo = new GameObject("cn_briefing_tabs", typeof(RectTransform), typeof(Image));
        stripGo.transform.SetParent(_body, false);
        _tabStrip = stripGo.transform as RectTransform;
        UiKit.TopLeft(_tabStrip, 0f, 0f, pWidth, pMetrics.tabsHeight);
        _tabStripImg = stripGo.GetComponent<Image>();
        _tabStripImg.sprite = UiChrome.RecessWell(true);
        _tabStripImg.type = Image.Type.Sliced;
        _tabStripImg.color = Color.white;
        _tabStripImg.raycastTarget = false;

        string[] names =
        {
            L("cn_briefing_tab_mandate", "天命"),
            L("cn_briefing_tab_alerts", "危局"),
            L("cn_briefing_tab_prodigies", "奇人"),
            L("cn_briefing_tab_events", "大事")
        };

        for (int i = 0; i < 4; i++)
        {
            TabKind kind = (TabKind)i;
            GameObject itemGo = new GameObject("cn_briefing_tab_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
            itemGo.transform.SetParent(_tabStrip, false);
            RectTransform itemRect = itemGo.transform as RectTransform;

            Image bg = itemGo.GetComponent<Image>();
            bg.color = UiPalette.Transparent;

            Button btn = itemGo.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.ColorTint;
            btn.colors = UiPalette.StoneTint();
            btn.onClick.AddListener(delegate
            {
                if (_activeTab == kind) return;
                _activeTab = kind;
                RefreshNow(true);
            });

            Image topLip = UiKit.Hairline(itemGo.transform, 1f, 1f, 20f, UiPalette.BronzeHi);
            topLip.enabled = false;

            Text label = UiKit.TextAt(itemGo.transform, names[i], pMetrics.tabFont, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, 1f, 0f, 30f, pMetrics.tabLineH, UiFontRole.Body);
            label.supportRichText = false;
            label.raycastTarget = false;

            _tabButtons[i] = new TabButtonRef
            {
                baseName = names[i],
                rect = itemRect,
                bg = bg,
                topLip = topLip,
                label = label
            };
        }
    }

    private void BuildFooter(float pWidth, UiMetrics pMetrics)
    {
        GameObject footerGo = new GameObject("cn_briefing_footer", typeof(RectTransform), typeof(Image));
        footerGo.transform.SetParent(_body, false);
        _footer = footerGo.transform as RectTransform;
        UiKit.TopLeft(_footer, 0f, 0f, pWidth, pMetrics.footerHeight);
        _footerImg = footerGo.GetComponent<Image>();
        _footerImg.color = UiPalette.SlabDeep;
        _footerImg.raycastTarget = true;

        _footerTopRule = UiKit.Hairline(_footer, 0f, 0f, pWidth, UiPalette.EdgeDark);

        _opacityLabel = UiKit.TextAt(_footer, L("cn_briefing_opacity_label", "透明"), pMetrics.footerFont, TextAnchor.MiddleLeft,
            UiPalette.SlabInkMuted, 5f, (pMetrics.footerHeight - pMetrics.footerLineH) * 0.5f, 28f, pMetrics.footerLineH, UiFontRole.Body);
        _opacityLabel.supportRichText = false;
        _opacityLabel.raycastTarget = false;

        _opacityValueText = UiKit.TextAt(_footer, "72%", pMetrics.footerFont, TextAnchor.MiddleRight,
            UiPalette.SlabGold, pWidth - 34f, (pMetrics.footerHeight - pMetrics.footerLineH) * 0.5f, 30f, pMetrics.footerLineH, UiFontRole.Body);
        _opacityValueText.supportRichText = false;
        _opacityValueText.raycastTarget = false;

        // 透明度滑条命中容器（高度占满底栏，点击与拖动顺手）
        GameObject sliderGo = new GameObject("cn_briefing_opacity_slider", typeof(RectTransform), typeof(Image));
        sliderGo.transform.SetParent(_footer, false);
        _sliderTrackRect = sliderGo.transform as RectTransform;
        Image sliderHit = sliderGo.GetComponent<Image>();
        sliderHit.color = new Color(0f, 0f, 0f, 0.002f);
        sliderHit.raycastTarget = true;

        OpacitySliderControl ctrl = sliderGo.AddComponent<OpacitySliderControl>();
        ctrl.Bind(this, _sliderTrackRect);
        UiRowTip.Attach(sliderGo,
            L("cn_briefing_opacity_tip", "调节浮窗不透明度"),
            L("cn_briefing_opacity_desc", "点击或拖动滑条调节背景通透度，低透明度下文字仍保底清晰"));

        // 滑条底轨
        GameObject trackBgGo = new GameObject("cn_opacity_track_bg", typeof(RectTransform), typeof(Image));
        trackBgGo.transform.SetParent(_sliderTrackRect, false);
        _sliderTrackBg = trackBgGo.GetComponent<Image>();
        _sliderTrackBg.color = UiPalette.SlabRecess;
        _sliderTrackBg.raycastTarget = false;

        // 已填暖金条
        GameObject fillGo = new GameObject("cn_opacity_track_fill", typeof(RectTransform), typeof(Image));
        fillGo.transform.SetParent(_sliderTrackRect, false);
        _sliderFillRect = fillGo.transform as RectTransform;
        _sliderFillImg = fillGo.GetComponent<Image>();
        _sliderFillImg.color = UiPalette.Bronze;
        _sliderFillImg.raycastTarget = false;

        // 暖金竖块滑柄
        GameObject knobGo = new GameObject("cn_opacity_knob", typeof(RectTransform), typeof(Image));
        knobGo.transform.SetParent(_sliderTrackRect, false);
        _sliderKnobRect = knobGo.transform as RectTransform;
        _sliderKnobImg = knobGo.GetComponent<Image>();
        _sliderKnobImg.color = UiPalette.SlabGold;
        _sliderKnobImg.raycastTarget = false;
    }

    private void BuildResizeHandles()
    {
        // 四条边（8px 厚）与四角（14×14px），置顶在 _frame 子层级末尾
        AddEdgeHandle("cn_resize_l", ResizeEdge.Left, new Vector2(0f, 0f), new Vector2(0f, 1f),
            new Vector2(-2f, 14f), new Vector2(6f, -14f));
        AddEdgeHandle("cn_resize_r", ResizeEdge.Right, new Vector2(1f, 0f), new Vector2(1f, 1f),
            new Vector2(-6f, 14f), new Vector2(2f, -14f));
        AddEdgeHandle("cn_resize_t", ResizeEdge.Top, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(14f, -4f), new Vector2(-14f, 4f));
        AddEdgeHandle("cn_resize_b", ResizeEdge.Bottom, new Vector2(0f, 0f), new Vector2(1f, 0f),
            new Vector2(14f, -3f), new Vector2(-14f, 5f));

        // 上方两角向外偏 6px、向内仅占 8px，绝不吞掉顶栏关闭按钮
        AddCornerHandle("cn_resize_tl", ResizeEdge.Top | ResizeEdge.Left,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(-6f, 6f), 14f, null);
        AddCornerHandle("cn_resize_tr", ResizeEdge.Top | ResizeEdge.Right,
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(6f, 6f), 14f, null);

        List<Image> blMarks = new List<Image>(3);
        List<Image> brMarks = new List<Image>(3);
        RectTransform blRect = AddCornerHandle("cn_resize_bl", ResizeEdge.Bottom | ResizeEdge.Left,
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(-3f, -3f), 14f, blMarks);
        RectTransform brRect = AddCornerHandle("cn_resize_br", ResizeEdge.Bottom | ResizeEdge.Right,
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(3f, -3f), 14f, brMarks);

        // 左下 / 右下极细微弱缩放角标提示可拖
        BuildCornerGripMarks(blRect, true, blMarks);
        BuildCornerGripMarks(brRect, false, brMarks);
    }

    private void AddEdgeHandle(string pName, ResizeEdge pEdge, Vector2 pAnchorMin, Vector2 pAnchorMax,
                               Vector2 pOffsetMin, Vector2 pOffsetMax)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(_frame, false);
        RectTransform rect = go.transform as RectTransform;
        rect.anchorMin = pAnchorMin;
        rect.anchorMax = pAnchorMax;
        rect.offsetMin = pOffsetMin;
        rect.offsetMax = pOffsetMax;

        Image hit = go.GetComponent<Image>();
        hit.color = new Color(0f, 0f, 0f, 0.001f);
        hit.raycastTarget = true;

        ResizeHandle handle = go.AddComponent<ResizeHandle>();
        handle.Bind(this, pEdge, null);

        _resizeHandles.Add(new ResizeHandleRef
        {
            edge = pEdge,
            rect = rect,
            go = go,
            expandedOffsetMin = pOffsetMin,
            expandedOffsetMax = pOffsetMax
        });
    }

    private RectTransform AddCornerHandle(string pName, ResizeEdge pEdge, Vector2 pAnchor, Vector2 pPivot,
                                          Vector2 pPos, float pSize, List<Image> pGripMarks)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(_frame, false);
        RectTransform rect = go.transform as RectTransform;
        rect.anchorMin = pAnchor;
        rect.anchorMax = pAnchor;
        rect.pivot = pPivot;
        rect.anchoredPosition = pPos;
        rect.sizeDelta = new Vector2(pSize, pSize);

        Image hit = go.GetComponent<Image>();
        hit.color = new Color(0f, 0f, 0f, 0.001f);
        hit.raycastTarget = true;

        ResizeHandle handle = go.AddComponent<ResizeHandle>();
        handle.Bind(this, pEdge, pGripMarks);

        _resizeHandles.Add(new ResizeHandleRef
        {
            edge = pEdge,
            rect = rect,
            go = go
        });
        return rect;
    }

    private void BuildCornerGripMarks(RectTransform pCornerRect, bool pIsLeft, List<Image> pOutMarks)
    {
        // 在左下 / 右下角用 3 个 1px 短横段组成极细斜向阶梯角标（零纹理依赖）
        float[] lengths = { 6f, 4f, 2f };
        for (int i = 0; i < lengths.Length; i++)
        {
            GameObject tickGo = new GameObject("cn_grip_tick_" + i, typeof(RectTransform), typeof(Image));
            tickGo.transform.SetParent(pCornerRect, false);
            RectTransform rt = tickGo.transform as RectTransform;
            rt.anchorMin = new Vector2(pIsLeft ? 0f : 1f, 0f);
            rt.anchorMax = new Vector2(pIsLeft ? 0f : 1f, 0f);
            rt.pivot = new Vector2(pIsLeft ? 0f : 1f, 0f);
            float y = 4f + i * 2f;
            float x = pIsLeft ? 4f : -4f;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(lengths[i], 1f);

            Image img = tickGo.GetComponent<Image>();
            img.color = UiPalette.Alpha(UiPalette.Bronze, 0.50f);
            img.raycastTarget = false;
            _cornerGripMarks.Add(img);
            if (pOutMarks != null) pOutMarks.Add(img);
        }
    }

    private void UpdateResizeHandlesForCollapse()
    {
        for (int i = 0; i < _resizeHandles.Count; i++)
        {
            ResizeHandleRef h = _resizeHandles[i];
            if (h.go == null) continue;
            bool isHorizontalOnly = h.edge == ResizeEdge.Left || h.edge == ResizeEdge.Right;
            bool active = !_collapsed || isHorizontalOnly;
            h.go.SetActive(active);

            if (isHorizontalOnly && h.rect != null)
            {
                if (_collapsed)
                {
                    h.rect.offsetMin = new Vector2(h.expandedOffsetMin.x, 3f);
                    h.rect.offsetMax = new Vector2(h.expandedOffsetMax.x, -3f);
                }
                else
                {
                    h.rect.offsetMin = h.expandedOffsetMin;
                    h.rect.offsetMax = h.expandedOffsetMax;
                }
            }
        }
    }

    private void ApplyLayoutGeometry(float pLeft, float pTop, float pWidth, float pExpandedHeight)
    {
        UiMetrics m = ComputeMetrics(pWidth);
        float minExpandedH = ComputeMinExpandedHeight(m);

        _panelWidth = pWidth;
        _expandedHeight = Mathf.Max(minExpandedH, pExpandedHeight);

        float currentH = _collapsed ? ComputeCollapsedHeight(m) : _expandedHeight;
        UiKit.TopLeft(_frame, pLeft, pTop, _panelWidth, currentH);
        _lastKnownAnchoredPos = _frame.anchoredPosition;

        // 四周 1px 淡雅轮廓线
        if (_outerBorders[0] != null) UiKit.TopLeft(_outerBorders[0].rectTransform, 0f, 0f, _panelWidth, 1f);
        if (_outerBorders[1] != null) UiKit.TopLeft(_outerBorders[1].rectTransform, 0f, currentH - 1f, _panelWidth, 1f);
        if (_outerBorders[2] != null) UiKit.TopLeft(_outerBorders[2].rectTransform, 0f, 0f, 1f, currentH);
        if (_outerBorders[3] != null) UiKit.TopLeft(_outerBorders[3].rectTransform, _panelWidth - 1f, 0f, 1f, currentH);

        // 顶栏（高度、按钮与标题按当前 scale 联动）
        float innerW = Mathf.Max(60f, _panelWidth - FramePadX * 2f);
        UiKit.TopLeft(_header, FramePadX, FramePadTop, innerW, m.headerHeight);
        if (_headerTopLip != null) UiKit.TopLeft(_headerTopLip.rectTransform, 0f, 0f, innerW, UiPalette.LineHeight);
        if (_headerBottomRule != null) UiKit.TopLeft(_headerBottomRule.rectTransform, 0f, m.headerHeight - 1f, innerW, UiPalette.LineHeight);

        ResizeStoneButton(_refreshBtn, m.headerBtnSize, m.buttonFont);
        ResizeStoneButton(_collapseBtn, m.headerBtnSize, m.buttonFont);
        ResizeStoneButton(_closeBtn, m.headerBtnSize, m.buttonFont);

        float btnY = (m.headerHeight - m.headerBtnSize) * 0.5f;
        float btnEdgePad = Mathf.Max(3f, Mathf.Round(4f * m.scale));
        float closeX = innerW - m.headerBtnSize - btnEdgePad;
        float collapseX = closeX - m.headerBtnSize - m.headerBtnGap;
        float refreshX = collapseX - m.headerBtnSize - m.headerBtnGap;
        if (_refreshBtn != null) _refreshBtn.SetPosition(refreshX, btnY);
        if (_collapseBtn != null) _collapseBtn.SetPosition(collapseX, btnY);
        if (_closeBtn != null) _closeBtn.SetPosition(closeX, btnY);

        float titleW = Mathf.Max(32f, refreshX - m.headerPadX - 4f);
        if (_headerTitle != null)
        {
            _headerTitle.fontSize = m.headerTitleFont;
            UiKit.TopLeft(_headerTitle.rectTransform, m.headerPadX, (m.headerHeight - m.headerTitleLineH) * 0.5f,
                titleW, m.headerTitleLineH);
        }
        UpdateHeaderTitle(m);

        // 展开内容区
        float bodyY = FramePadTop + m.headerHeight + 2f;
        float bodyW = Mathf.Max(80f, _panelWidth - FramePadX * 2f - 4f);
        float bodyH = Mathf.Max(m.tabsHeight + m.tabsWellGap + MinScrollHeight + WellReserved + m.footerGap + m.footerHeight,
            _expandedHeight - bodyY - FramePadBottom);
        UiKit.TopLeft(_body, FramePadX + 2f, bodyY, bodyW, bodyH);

        // 页签条
        UiKit.TopLeft(_tabStrip, 0f, 0f, bodyW, m.tabsHeight);
        float pad = 2f;
        float gap = 2f;
        float itemW = Mathf.Max(20f, (bodyW - pad * 2f - gap * 3f) * 0.25f);
        float itemH = m.tabsHeight - pad * 2f;
        for (int i = 0; i < 4; i++)
        {
            TabButtonRef tab = _tabButtons[i];
            if (tab == null) continue;
            UiKit.TopLeft(tab.rect, pad + i * (itemW + gap), pad, itemW, itemH);
            if (tab.topLip != null) UiKit.TopLeft(tab.topLip.rectTransform, 1f, 1f, Mathf.Max(0f, itemW - 2f), 1f);
            if (tab.label != null)
            {
                tab.label.fontSize = m.tabFont;
                UiKit.TopLeft(tab.label.rectTransform, 1f, (itemH - m.tabLineH) * 0.5f,
                    Mathf.Max(8f, itemW - 2f), m.tabLineH);
            }
        }
        UpdateTabHeaders(m);

        // 滚动石槽与底部细脚（安全最小窗高保证 scrollH >= 84f，永不撞 ClanScrollList 80f 硬下限）
        float wellY = m.tabsHeight + m.tabsWellGap;
        float footerY = Mathf.Max(wellY + MinScrollHeight + WellReserved + m.footerGap, bodyH - m.footerHeight);
        float wellH = Mathf.Max(MinScrollHeight + WellReserved, footerY - m.footerGap - wellY);
        UiKit.TopLeft(_wellRect, 0f, wellY, bodyW, wellH);

        float scrollW = Mathf.Max(80f, bodyW - WellReserved);
        float scrollH = Mathf.Max(MinScrollHeight, wellH - WellReserved);
        float expectedContentW = Mathf.Max(40f, scrollW - WellReserved);
        if (_scrollRect != null)
        {
            UiKit.TopLeft(_scrollRect, WellInset, WellInset, scrollW, scrollH);
            LayoutElement scrollLayout = _scrollRect.GetComponent<LayoutElement>();
            if (scrollLayout != null)
            {
                scrollLayout.preferredWidth = scrollW;
                scrollLayout.preferredHeight = scrollH;
            }
        }
        if (_column != null)
        {
            VerticalLayoutGroup vlg = _column.GetComponent<VerticalLayoutGroup>();
            if (vlg != null) vlg.spacing = m.cardSpacing;
        }

        // 底部透明度细脚
        UiKit.TopLeft(_footer, 0f, footerY, bodyW, m.footerHeight);
        if (_footerTopRule != null) UiKit.TopLeft(_footerTopRule.rectTransform, 0f, 0f, bodyW, UiPalette.LineHeight);
        LayoutFooterControls(bodyW, m);

        // 同步滚动视口、content 实宽与顶层卡片/网格行宽，杜绝固定宽残留
        if (_scroll != null)
        {
            _scroll.SetWidth(scrollW);
            if (_scroll.content != null && Mathf.Abs(_scroll.content.sizeDelta.x - expectedContentW) > 0.01f)
            {
                _scroll.content.sizeDelta = new Vector2(expectedContentW, _scroll.content.sizeDelta.y);
            }
            _scroll.SetSource(_wellRect, WellReserved);
        }
        SyncColumnChildrenWidth(Mathf.Max(60f, expectedContentW - 4f));

        // 立即冲刷画布并重建列表布局，保证仅拖高度时也 0 延迟贴紧底栏
        Canvas.ForceUpdateCanvases();
        if (_scroll != null && _scroll.content != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
        }
    }

    private void SyncColumnChildrenWidth(float pListWidth)
    {
        if (_column == null) return;
        for (int i = 0; i < _column.childCount; i++)
        {
            Transform child = _column.GetChild(i);
            if (child == null) continue;
            RectTransform rt = child as RectTransform;
            if (rt != null && Mathf.Abs(rt.sizeDelta.x - pListWidth) > 0.01f)
            {
                rt.sizeDelta = new Vector2(pListWidth, rt.sizeDelta.y);
            }
            LayoutElement le = child.GetComponent<LayoutElement>();
            if (le != null)
            {
                le.preferredWidth = pListWidth;
            }
        }
    }

    private void LayoutFooterControls(float pWidth, UiMetrics pMetrics)
    {
        float padX = Mathf.Max(4f, Mathf.Round(5f * pMetrics.scale));
        float gap = Mathf.Max(3f, Mathf.Round(4f * pMetrics.scale));
        float textY = (pMetrics.footerHeight - pMetrics.footerLineH) * 0.5f;

        string labelTxt = L("cn_briefing_opacity_label", "透明");
        float labelW = Mathf.Max(Mathf.Ceil(UiTextFit.Estimate(labelTxt, pMetrics.footerFont)) + 4f,
            Mathf.Round(24f * pMetrics.scale));
        float valueW = Mathf.Max(Mathf.Ceil(UiTextFit.Estimate("100%", pMetrics.footerFont)) + 4f,
            Mathf.Round(28f * pMetrics.scale));

        if (_opacityLabel != null)
        {
            _opacityLabel.fontSize = pMetrics.footerFont;
            UiKit.TopLeft(_opacityLabel.rectTransform, padX, textY, labelW, pMetrics.footerLineH);
        }
        if (_opacityValueText != null)
        {
            _opacityValueText.fontSize = pMetrics.footerFont;
            UiKit.TopLeft(_opacityValueText.rectTransform, Mathf.Max(padX + labelW + gap, pWidth - padX - valueW),
                textY, valueW, pMetrics.footerLineH);
        }

        float trackX = padX + labelW + gap;
        float trackW = Mathf.Max(28f, pWidth - trackX - valueW - padX - gap);
        if (_sliderTrackRect != null)
        {
            UiKit.TopLeft(_sliderTrackRect, trackX, 0f, trackW, pMetrics.footerHeight);
        }
        if (_sliderTrackBg != null)
        {
            UiKit.TopLeft(_sliderTrackBg.rectTransform, 0f, (pMetrics.footerHeight - pMetrics.sliderTrackH) * 0.5f,
                trackW, pMetrics.sliderTrackH);
        }
        UpdateSliderVisuals(pMetrics);
    }

    private void UpdateSliderVisuals()
    {
        UpdateSliderVisuals(ComputeMetrics(_panelWidth));
    }

    private void UpdateSliderVisuals(UiMetrics pMetrics)
    {
        float norm = Mathf.InverseLerp(MinOpacity, MaxOpacity, _opacity);
        float trackW = _sliderTrackRect != null ? _sliderTrackRect.sizeDelta.x : 80f;
        float fillW = Mathf.Clamp(trackW * norm, 0f, trackW);
        if (_sliderFillRect != null)
        {
            UiKit.TopLeft(_sliderFillRect, 0f, (pMetrics.footerHeight - pMetrics.sliderTrackH) * 0.5f,
                fillW, pMetrics.sliderTrackH);
        }
        if (_sliderKnobRect != null)
        {
            float knobW = pMetrics.sliderKnobW;
            float knobH = pMetrics.sliderKnobH;
            float knobX = Mathf.Clamp(fillW - knobW * 0.5f, 0f, Mathf.Max(0f, trackW - knobW));
            UiKit.TopLeft(_sliderKnobRect, knobX, (pMetrics.footerHeight - knobH) * 0.5f, knobW, knobH);
        }
        if (_opacityValueText != null)
        {
            _opacityValueText.text = Mathf.RoundToInt(_opacity * 100f) + "%";
        }
    }

    private void SetOpacity(float pOpacity)
    {
        float clamped = Mathf.Clamp(pOpacity, MinOpacity, MaxOpacity);
        if (Mathf.Abs(clamped - _opacity) < 0.002f) return;
        _opacity = clamped;
        _savedOpacity = clamped;
        UpdateSliderVisuals();
        ApplyOpacity();
    }

    private void ApplyOpacity()
    {
        float op = Mathf.Clamp(_opacity, MinOpacity, MaxOpacity);
        float frameAlpha = op * 0.86f;
        float headerAlpha = op * 0.88f;
        float tabStripAlpha = op * 0.80f;
        float wellAlpha = op * 0.76f;
        float footerAlpha = op * 0.80f;
        float borderAlpha = Mathf.Lerp(0.32f, 0.72f, op);
        float textAlpha = Mathf.Lerp(0.72f, 1.00f, op);
        float btnFaceAlpha = Mathf.Clamp(op * 0.90f, 0.36f, 0.92f);

        if (_frameImg != null) _frameImg.color = new Color(1f, 1f, 1f, frameAlpha);
        for (int i = 0; i < _outerBorders.Length; i++)
        {
            if (_outerBorders[i] != null) _outerBorders[i].color = UiPalette.Alpha(UiPalette.Bronze, borderAlpha);
        }

        if (_headerImg != null) _headerImg.color = UiPalette.Alpha(UiPalette.SlabRaised, headerAlpha);
        if (_headerTopLip != null) _headerTopLip.color = UiPalette.Alpha(UiPalette.LipTop, Mathf.Lerp(0.45f, 0.92f, op));
        if (_headerBottomRule != null) _headerBottomRule.color = UiPalette.Alpha(UiPalette.EdgeDark, Mathf.Lerp(0.45f, 0.92f, op));
        if (_headerTitle != null) _headerTitle.color = UiPalette.Alpha(UiPalette.SlabGold, textAlpha);

        TintButton(_refreshBtn, btnFaceAlpha, textAlpha);
        TintButton(_collapseBtn, btnFaceAlpha, textAlpha);
        TintButton(_closeBtn, btnFaceAlpha, textAlpha);

        if (_tabStripImg != null) _tabStripImg.color = new Color(1f, 1f, 1f, tabStripAlpha);
        if (_wellImg != null) _wellImg.color = new Color(1f, 1f, 1f, wellAlpha);
        if (_footerImg != null) _footerImg.color = UiPalette.Alpha(UiPalette.SlabDeep, footerAlpha);
        if (_footerTopRule != null) _footerTopRule.color = UiPalette.Alpha(UiPalette.EdgeDark, Mathf.Lerp(0.45f, 0.92f, op));
        if (_opacityLabel != null) _opacityLabel.color = UiPalette.Alpha(UiPalette.SlabInkMuted, textAlpha);
        if (_opacityValueText != null) _opacityValueText.color = UiPalette.Alpha(UiPalette.SlabGold, textAlpha);
        if (_sliderTrackBg != null) _sliderTrackBg.color = UiPalette.Alpha(UiPalette.SlabRecess, Mathf.Clamp(op * 0.85f, 0.42f, 0.90f));
        if (_sliderFillImg != null) _sliderFillImg.color = UiPalette.Alpha(UiPalette.Bronze, Mathf.Lerp(0.75f, 1.0f, op));
        if (_sliderKnobImg != null) _sliderKnobImg.color = UiPalette.Alpha(UiPalette.SlabGold, textAlpha);

        ApplyTabOpacities(op, textAlpha);

        for (int i = 0; i < _dynamicSurfaces.Count; i++)
        {
            SurfaceTintRef s = _dynamicSurfaces[i];
            if (s.image == null) continue;
            float a = Mathf.Clamp(op * s.alphaScale, s.minAlpha, 0.94f);
            s.image.color = UiPalette.Alpha(s.baseColor, a);
        }

        for (int i = 0; i < _dynamicTexts.Count; i++)
        {
            TextTintRef t = _dynamicTexts[i];
            if (t.text == null) continue;
            t.text.color = UiPalette.Alpha(t.baseColor, textAlpha);
        }

        for (int i = 0; i < _dynamicButtons.Count; i++)
        {
            TintButton(_dynamicButtons[i], btnFaceAlpha, textAlpha);
        }
    }

    private void ApplyTabOpacities(float pOp, float pTextAlpha)
    {
        float selectedBgAlpha = Mathf.Clamp(pOp * 0.92f, 0.38f, 0.94f);
        for (int i = 0; i < 4; i++)
        {
            TabButtonRef tab = _tabButtons[i];
            if (tab == null) continue;
            bool selected = (int)_activeTab == i;
            if (tab.bg != null)
            {
                tab.bg.color = selected ? UiPalette.Alpha(UiPalette.SlabButtonGold, selectedBgAlpha) : UiPalette.Transparent;
            }
            if (tab.label != null)
            {
                tab.label.color = UiPalette.Alpha(tab.baseLabelColor, pTextAlpha);
            }
        }
    }

    private static void TintButton(UiToolbar.StoneButton pBtn, float pFaceAlpha, float pTextAlpha)
    {
        if (pBtn == null) return;
        if (pBtn.face != null)
        {
            Color c = pBtn.face.color;
            c.a = pFaceAlpha;
            pBtn.face.color = c;
        }
        if (pBtn.topLip != null)
        {
            Color c = pBtn.topLip.color;
            c.a = Mathf.Max(0.50f, pFaceAlpha);
            pBtn.topLip.color = c;
        }
        if (pBtn.label != null)
        {
            Color c = pBtn.label.color;
            c.a = pTextAlpha;
            pBtn.label.color = c;
        }
    }

    private void SaveState()
    {
        if (_frame == null) return;
        _hasSavedLayout = true;
        _savedLeft = _frame.anchoredPosition.x;
        _savedTop = -_frame.anchoredPosition.y;
        _savedWidth = _panelWidth;
        _savedHeight = _expandedHeight;
        _savedOpacity = _opacity;
    }

    private void HandleResizeDrag(ResizeEdge pEdge, Vector2 pDelta, float pStartLeft, float pStartTop,
                                  float pStartWidth, float pStartHeight, bool pIsFinal)
    {
        if (_frame == null || _host == null) return;

        float canvasW;
        float canvasH;
        GetCanvasSize(out canvasW, out canvasH);

        float maxW = Mathf.Max(MinPanelWidth, Mathf.Min(MaxPanelWidth, canvasW - 24f));

        float newLeft = pStartLeft;
        float newTop = pStartTop;
        float newWidth = pStartWidth;
        float newHeight = pStartHeight;

        if ((pEdge & ResizeEdge.Left) != 0)
        {
            float right = pStartLeft + pStartWidth;
            float minLeft = Mathf.Max(ScreenPad, right - maxW);
            float maxLeft = right - MinPanelWidth;
            newLeft = Mathf.Clamp(pStartLeft + pDelta.x, minLeft, maxLeft);
            newWidth = right - newLeft;
        }
        else if ((pEdge & ResizeEdge.Right) != 0)
        {
            float availMaxW = Mathf.Min(maxW, Mathf.Max(MinPanelWidth, canvasW - ScreenPad - pStartLeft));
            newWidth = Mathf.Clamp(pStartWidth + pDelta.x, MinPanelWidth, availMaxW);
        }

        UiMetrics targetMetrics = ComputeMetrics(newWidth);
        float minH = ComputeMinExpandedHeight(targetMetrics);
        float maxH = Mathf.Max(minH, canvasH - 36f);

        if (!_collapsed)
        {
            if ((pEdge & ResizeEdge.Top) != 0)
            {
                float bottom = pStartTop + pStartHeight;
                float minTop = Mathf.Max(ScreenPad, bottom - maxH);
                float maxTop = bottom - minH;
                newTop = Mathf.Clamp(pStartTop - pDelta.y, minTop, Mathf.Max(minTop, maxTop));
                newHeight = Mathf.Clamp(bottom - newTop, minH, maxH);
            }
            else if ((pEdge & ResizeEdge.Bottom) != 0)
            {
                float availMaxH = Mathf.Min(maxH, Mathf.Max(minH, canvasH - ScreenPad - pStartTop));
                newHeight = Mathf.Clamp(pStartHeight - pDelta.y, minH, availMaxH);
            }
            else
            {
                newHeight = Mathf.Clamp(newHeight, minH, maxH);
            }

            if (newTop + newHeight > canvasH - ScreenPad)
            {
                newTop = Mathf.Max(ScreenPad, canvasH - ScreenPad - newHeight);
            }
        }
        else
        {
            newHeight = Mathf.Clamp(newHeight, minH, maxH);
        }

        ApplyLayoutGeometry(newLeft, newTop, newWidth, newHeight);

        if (!_collapsed && _snapshot != null)
        {
            float currentListW = _scroll != null ? _scroll.ListWidth : newWidth;
            float widthDelta = Mathf.Abs(currentListW - _lastRenderedListWidth);
            float scaleDelta = Mathf.Abs(targetMetrics.scale - _lastRenderedScale);
            bool currentTwoColGrid = Mathf.Max(60f, currentListW - 4f) >= TwoColGridMinListWidth;
            bool gridModeChanged = currentTwoColGrid != _lastRenderedTwoColGrid;
            float now = Time.unscaledTime;

            if (pIsFinal || ((gridModeChanged || widthDelta >= ResizeReflowMinDeltaW || scaleDelta >= 0.005f)
                && now - _lastResizeReflowTime >= ResizeReflowMinInterval))
            {
                _lastResizeReflowTime = now;
                RenderActiveTab(false);
            }
            else
            {
                if (_scroll != null && _scroll.content != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
                }
                ApplyOpacity();
            }
        }
        else
        {
            ApplyOpacity();
            if (pIsFinal) UiKit.ApplyFont(_frame);
        }

        if (pIsFinal)
        {
            SaveState();
        }
    }

    private void ToggleCollapse()
    {
        _collapsed = !_collapsed;
        if (_body != null) _body.gameObject.SetActive(!_collapsed);
        if (_collapseBtn != null) _collapseBtn.SetText(_collapsed ? "+" : "−");

        float left = _frame != null ? _frame.anchoredPosition.x : EdgeMargin;
        float top = _frame != null ? -_frame.anchoredPosition.y : TopOffset;
        ApplyLayoutGeometry(left, top, _panelWidth, _expandedHeight);
        UpdateResizeHandlesForCollapse();

        if (!_collapsed)
        {
            if (_snapshot != null)
            {
                RenderActiveTab(false);
            }
            RefreshNow(false);
        }

        UiDrag drag = _header != null ? _header.GetComponent<UiDrag>() : null;
        if (drag != null) drag.ClampToArea();
        ApplyOpacity();
        SaveState();
    }

    private void Update()
    {
        if (_collapsed || _frame == null) return;

        float now = Time.unscaledTime;
        int currentYear = LineageLedger.WorldReady ? Date.getCurrentYear() : -1;
        bool yearChanged = currentYear != _lastYear;

        if (_dirty || _snapshot == null
            || (yearChanged && now - _lastRefreshTime >= YearChangeMinGapSeconds)
            || (now - _lastRefreshTime >= RefreshIntervalSeconds))
        {
            RefreshNow(false);
        }
    }

    private void LateUpdate()
    {
        if (_frame == null) return;
        Vector2 pos = _frame.anchoredPosition;
        if ((pos - _lastKnownAnchoredPos).sqrMagnitude > 0.25f)
        {
            _lastKnownAnchoredPos = pos;
            SaveState();
        }
    }

    private void RefreshNow(bool pResetScroll)
    {
        _dirty = false;
        _lastRefreshTime = Time.unscaledTime;
        _snapshot = WorldBriefingReport.BuildSnapshot(5, 24, 10);
        _lastYear = _snapshot != null && _snapshot.worldReady ? _snapshot.currentYear : -1;

        UpdateHeaderTitle();
        UpdateTabHeaders();
        if (!_collapsed)
        {
            RenderActiveTab(pResetScroll);
        }
        else
        {
            ApplyOpacity();
        }
    }

    private void UpdateHeaderTitle()
    {
        UpdateHeaderTitle(ComputeMetrics(_panelWidth));
    }

    private void UpdateHeaderTitle(UiMetrics pMetrics)
    {
        if (_headerTitle == null) return;
        string title = L("cn_briefing_title", "史官简报");
        int year = _snapshot != null && _snapshot.worldReady ? _snapshot.currentYear : 0;
        int alertCount = _snapshot != null ? _snapshot.alerts.Count : 0;

        string text = _collapsed
            ? string.Format(L("cn_briefing_collapsed", "史官简报 · {0}年 · 危局 {1}"), year, alertCount)
            : (_snapshot != null && _snapshot.worldReady
                ? title + " · " + string.Format(L("cn_briefing_year_badge", "世元 {0} 年"), year)
                : title);

        float maxW = _headerTitle.rectTransform.sizeDelta.x;
        _headerTitle.fontSize = pMetrics.headerTitleFont;
        _headerTitle.text = UiTextFit.Truncate(text, maxW, pMetrics.headerTitleFont);
    }

    private void UpdateTabHeaders()
    {
        UpdateTabHeaders(ComputeMetrics(_panelWidth));
    }

    private void UpdateTabHeaders(UiMetrics pMetrics)
    {
        int mandateCount = 0;
        int alertCount = 0;
        int prodigyCount = 0;
        int eventCount = 0;

        if (_snapshot != null && _snapshot.worldReady)
        {
            mandateCount = _snapshot.contenders.Count + (_snapshot.currentEmpire != null ? 1 : 0);
            alertCount = _snapshot.alerts.Count;
            prodigyCount = _snapshot.prodigies.Count;
            eventCount = _snapshot.recentEvents.Count;
        }

        int[] counts = { mandateCount, alertCount, prodigyCount, eventCount };
        for (int i = 0; i < 4; i++)
        {
            TabButtonRef tab = _tabButtons[i];
            if (tab == null) continue;
            bool selected = (int)_activeTab == i;

            tab.bg.sprite = selected ? UiChrome.RaisedPlinth() : null;
            tab.bg.type = selected ? Image.Type.Sliced : Image.Type.Simple;
            tab.topLip.enabled = selected;

            int c = counts[i];
            string rawLabel = c > 0 ? (tab.baseName + " " + c) : tab.baseName;
            float maxW = tab.label != null ? tab.label.rectTransform.sizeDelta.x : 36f;
            tab.label.fontSize = pMetrics.tabFont;
            tab.label.text = UiTextFit.Truncate(rawLabel, maxW, pMetrics.tabFont);

            if (selected)
                tab.baseLabelColor = (i == (int)TabKind.Alerts && c > 0) ? UiPalette.DecreeBarText : UiPalette.SlabGold;
            else if (i == (int)TabKind.Alerts && c > 0)
                tab.baseLabelColor = UiPalette.MartialInk;
            else
                tab.baseLabelColor = c > 0 ? UiPalette.SlabInkMuted : UiPalette.SlabInkFaint;
        }
        ApplyTabOpacities(_opacity, Mathf.Lerp(0.72f, 1.00f, _opacity));
    }

    private void RenderActiveTab(bool pResetScroll)
    {
        if (_column == null || _scroll == null) return;
        UiKit.Clear(_column);
        _dynamicSurfaces.Clear();
        _dynamicTexts.Clear();
        _dynamicButtons.Clear();

        UiMetrics m = ComputeMetrics(_panelWidth);
        float listW = Mathf.Max(60f, _scroll.ListWidth - 4f);
        _lastRenderedListWidth = _scroll.ListWidth;
        _lastRenderedScale = m.scale;
        _lastRenderedTwoColGrid = listW >= TwoColGridMinListWidth;

        if (_snapshot == null || !_snapshot.worldReady)
        {
            AddEmptyCard(listW, L("cn_briefing_world_unready", "世界尚未就绪"), m);
        }
        else
        {
            switch (_activeTab)
            {
                case TabKind.Mandate:
                    RenderMandateTab(listW, m);
                    break;
                case TabKind.Alerts:
                    RenderAlertsTab(listW, m);
                    break;
                case TabKind.Prodigies:
                    RenderProdigiesTab(listW, m);
                    break;
                case TabKind.Events:
                    RenderEventsTab(listW, m);
                    break;
            }
        }

        ApplyOpacity();
        UiKit.ApplyFont(_frame);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
        if (pResetScroll) _scroll.ResetToTop();
    }

    // ---------------------------------------------------------------- 页签 1：天命

    private void RenderMandateTab(float pWidth, UiMetrics pMetrics)
    {
        ImperialKingdomStatus empire = _snapshot.currentEmpire;
        if (empire != null && empire.eval != null)
        {
            AddCurrentEmpireCard(pWidth, empire, pMetrics);
        }
        else
        {
            AddNoEmpireCard(pWidth, pMetrics);
        }

        AddSectionHeading(pWidth, L("cn_briefing_contenders_head", "竞逐前五"), pMetrics);
        List<int> validIndices = new List<int>(_snapshot.contenders.Count);
        for (int i = 0; i < _snapshot.contenders.Count; i++)
        {
            ImperialKingdomStatus st = _snapshot.contenders[i];
            if (st != null && st.eval != null) validIndices.Add(i);
        }

        if (validIndices.Count == 0)
        {
            AddEmptyCard(pWidth, L("cn_briefing_contenders_empty", "暂无竞逐诸国"), pMetrics);
            return;
        }

        bool twoCol = pWidth >= TwoColGridMinListWidth;
        if (!twoCol)
        {
            for (int i = 0; i < validIndices.Count; i++)
            {
                int idx = validIndices[i];
                ContenderCardLayout layout = MeasureContenderCard(pWidth, idx + 1, _snapshot.contenders[idx], pMetrics);
                BuildContenderCard(_column, 0f, 0f, pWidth, layout.naturalHeight, i, layout, pMetrics, true);
            }
            return;
        }

        float gap = pMetrics.gridColGap;
        float cardW = Mathf.Max(60f, (pWidth - gap) * 0.5f);
        for (int i = 0; i < validIndices.Count; i += 2)
        {
            int rowIdx = i / 2;
            int leftIdx = validIndices[i];
            ContenderCardLayout left = MeasureContenderCard(cardW, leftIdx + 1, _snapshot.contenders[leftIdx], pMetrics);
            if (i + 1 < validIndices.Count)
            {
                int rightIdx = validIndices[i + 1];
                ContenderCardLayout right = MeasureContenderCard(cardW, rightIdx + 1, _snapshot.contenders[rightIdx], pMetrics);
                float rowH = Mathf.Max(left.naturalHeight, right.naturalHeight);
                RectTransform row = CreateGridRow(pWidth, rowH);
                BuildContenderCard(row, 0f, 0f, cardW, rowH, rowIdx, left, pMetrics, false);
                BuildContenderCard(row, cardW + gap, 0f, cardW, rowH, rowIdx, right, pMetrics, false);
            }
            else
            {
                RectTransform row = CreateGridRow(pWidth, left.naturalHeight);
                BuildContenderCard(row, 0f, 0f, cardW, left.naturalHeight, rowIdx, left, pMetrics, false);
            }
        }
    }

    private void AddCurrentEmpireCard(float pWidth, ImperialKingdomStatus pEmpire, UiMetrics pMetrics)
    {
        ImperialProgressEval eval = pEmpire.eval;
        bool hasWar = eval.inOrthodoxWar && !string.IsNullOrEmpty(pEmpire.orthodoxWarWithName);

        float textLeft = pMetrics.cardPadX;
        float fullTextW = Mathf.Max(40f, pWidth - textLeft - pMetrics.cardPadX);
        float topTextW = Mathf.Max(40f, pWidth - textLeft - pMetrics.locateReserve);
        float locateBottom = pMetrics.cardPadY + pMetrics.locateBtnSize + 2f;

        string stateBadge = eval.inOrthodoxWar
            ? L("cn_imperial_strip_emperor_war", "在位天子 · 正统之战中")
            : (eval.lostMandate
                ? L("cn_imperial_strip_emperor_lost", "在位天子 · 失鼎")
                : L("cn_imperial_strip_emperor_safe", "在位天子 · 鼎安"));

        string titleLine = SafeKingdomName(pEmpire.kingdomName) + " · " + stateBadge;
        string titleWrapped = UiTextFit.Wrap(titleLine, Mathf.Max(24f, topTextW - 2f), pMetrics.cardTitleFont, 2);
        int titleLines = CountLines(titleWrapped);
        float titleH = titleLines * pMetrics.cardTitleLineH;

        float kingY = pMetrics.cardPadY + titleH + pMetrics.cardLineGap;
        float kingW = kingY < locateBottom ? topTextW : fullTextW;
        string kingLine = !string.IsNullOrEmpty(pEmpire.kingName)
            ? string.Format(L("cn_briefing_emperor_king", "在位皇帝：{0}"), pEmpire.kingName)
            : L("cn_briefing_emperor_king_vacant", "在位皇帝：虚悬");
        string kingWrapped = UiTextFit.Wrap(kingLine, Mathf.Max(24f, kingW - 2f), pMetrics.cardBodyFont, 2);
        int kingLines = CountLines(kingWrapped);
        float kingH = kingLines * pMetrics.cardBodyLineH;

        float phaseY = kingY + kingH + pMetrics.cardLineGap;
        float phaseW = phaseY < locateBottom ? topTextW : fullTextW;
        string phaseLine = FormatDynastyPhase(pEmpire);
        string phaseWrapped = UiTextFit.Wrap(phaseLine, Mathf.Max(24f, phaseW - 2f), pMetrics.cardBodyFont, 2);
        int phaseLines = CountLines(phaseWrapped);

        float nextY = phaseY + phaseLines * pMetrics.cardBodyLineH + pMetrics.cardLineGap;
        string warWrapped = string.Empty;
        int warLines = 0;
        float warY = nextY;
        float warW = fullTextW;
        if (hasWar)
        {
            warW = warY < locateBottom ? topTextW : fullTextW;
            string warLine = string.Format(L("cn_imperial_strip_war_opponent", "对手：{0}"), pEmpire.orthodoxWarWithName);
            warWrapped = UiTextFit.Wrap(warLine, Mathf.Max(24f, warW - 2f), pMetrics.cardBodyFont, 2);
            warLines = CountLines(warWrapped);
            nextY += warLines * pMetrics.cardBodyLineH + pMetrics.cardLineGap;
        }

        float statsY = nextY;
        float statsW = statsY < locateBottom ? topTextW : fullTextW;
        string statsLine = FormatRealStats(pEmpire);
        string statsWrapped = UiTextFit.Wrap(statsLine, Mathf.Max(24f, statsW - 2f), pMetrics.cardBodyFont, 2);
        int statsLines = CountLines(statsWrapped);
        float statsH = statsLines * pMetrics.cardBodyLineH;

        float pctY = statsY + statsH + pMetrics.cardLineGap;
        float pctW = pctY < locateBottom ? topTextW : fullTextW;
        string pctLine = string.Format(
            L("cn_imperial_strip_mandate_scale", "全图陆地 {0:0.0}%（失鼎 < {1:0}% · 复鼎 ≥ {2:0}%）"),
            eval.landRatio * 100f, eval.lostLandRatio * 100f, eval.restoreLandRatio * 100f);
        string pctWrapped = UiTextFit.Wrap(pctLine, Mathf.Max(24f, pctW - 2f), pMetrics.cardBodyFont, 2);
        int pctLines = CountLines(pctWrapped);
        float pctH = pctLines * pMetrics.cardBodyLineH;

        float barY = pctY + pctH + Mathf.Max(2f, Mathf.Round(2f * pMetrics.scale));
        float cardH = Mathf.Max(pMetrics.locateBtnSize + pMetrics.cardPadY * 2f,
            barY + pMetrics.mandateBarHeight + pMetrics.cardPadY + 2f);

        Color bg = eval.lostMandate ? UiPalette.DecreeBarBg : UiPalette.TabletFounder;
        Color accent = eval.lostMandate
            ? UiPalette.SealInk
            : (eval.inOrthodoxWar ? UiPalette.MartialInk : UiPalette.SlabGold);

        RectTransform card = CreateCard(pWidth, cardH, bg, accent,
            delegate { OpenKingdomOrHistory(pEmpire.kingdomId); }, 0.88f, pMetrics.stripeWidth);

        AddWrappedCardText(card, titleWrapped, pMetrics.cardTitleFont, pMetrics.cardTitleLineH, titleLines,
            UiPalette.SlabGold, textLeft, pMetrics.cardPadY, topTextW, UiFontRole.Title);
        AddWrappedCardText(card, kingWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH, kingLines,
            UiPalette.SlabInk, textLeft, kingY, kingW, UiFontRole.Body);
        AddWrappedCardText(card, phaseWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH, phaseLines,
            UiPalette.SlabGold, textLeft, phaseY, phaseW, UiFontRole.Body);
        if (hasWar)
        {
            AddWrappedCardText(card, warWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH, warLines,
                UiPalette.MartialInk, textLeft, warY, warW, UiFontRole.Body);
        }
        AddWrappedCardText(card, statsWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH, statsLines,
            UiPalette.SlabInk, textLeft, statsY, statsW, UiFontRole.Body);
        AddWrappedCardText(card, pctWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH, pctLines,
            UiPalette.SlabInkMuted, textLeft, pctY, pctW, UiFontRole.Body);

        Color fillColor = eval.lostMandate
            ? UiPalette.SealInk
            : (eval.landRatio < eval.lostLandRatio + 0.03f ? UiPalette.MartialInk : UiPalette.SlabGold);
        KingdomLineageWindow.DrawMandateScaleBar(card, textLeft, barY, Mathf.Max(30f, fullTextW), pMetrics.mandateBarHeight,
            eval.landRatio, eval.lostLandRatio, eval.restoreLandRatio, fillColor);

        UiRowTip.Attach(card.gameObject, titleLine, phaseLine + "\n" + statsLine + "\n" + pctLine);

        AddLocateButton(card, pWidth - pMetrics.locateBtnSize - pMetrics.locateBtnRightPad, pMetrics.cardPadY, pMetrics,
            delegate
            {
                LocateCityOrKingdom(pEmpire.capitalCityId, pEmpire.kingdomId, pEmpire.kingdomName);
            });
    }

    private void AddNoEmpireCard(float pWidth, UiMetrics pMetrics)
    {
        int minYear = LineageRules.IMPERIAL_MIN_YEAR;
        bool tooEarly = _snapshot.currentYear < minYear;
        float textW = Mathf.Max(40f, pWidth - pMetrics.cardPadX * 2f);

        string title = string.Format(L("cn_briefing_no_emperor", "天下无帝 · 世元 {0}/{1} 年"),
            _snapshot.currentYear, minYear);
        string sub = tooEarly
            ? L("cn_briefing_no_emperor_early", "未满百年，尚不可称帝")
            : L("cn_briefing_no_emperor_ready", "天下虚位，群雄问鼎待发");

        string titleWrapped = UiTextFit.Wrap(title, Mathf.Max(24f, textW - 2f), pMetrics.cardTitleFont, 2);
        int titleLines = CountLines(titleWrapped);
        float titleH = titleLines * pMetrics.cardTitleLineH;

        string subWrapped = UiTextFit.Wrap(sub, Mathf.Max(24f, textW - 2f), pMetrics.cardBodyFont, 2);
        int subLines = CountLines(subWrapped);
        float subH = subLines * pMetrics.cardBodyLineH;

        float subY = pMetrics.cardPadY + titleH + pMetrics.cardLineGap;
        float cardH = subY + subH + pMetrics.cardPadY;

        RectTransform card = CreateCard(pWidth, cardH, UiPalette.SlabRecess, UiPalette.BronzeDim, null, 0.78f,
            pMetrics.stripeWidth);
        AddWrappedCardText(card, titleWrapped, pMetrics.cardTitleFont, pMetrics.cardTitleLineH, titleLines,
            UiPalette.SlabGold, pMetrics.cardPadX, pMetrics.cardPadY, textW, UiFontRole.Title);
        AddWrappedCardText(card, subWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH, subLines,
            UiPalette.SlabInkMuted, pMetrics.cardPadX, subY, textW, UiFontRole.Body);
    }

    private static ContenderCardLayout MeasureContenderCard(float pCardW, int pRank, ImperialKingdomStatus pStatus,
                                                            UiMetrics pMetrics)
    {
        ImperialProgressEval eval = pStatus.eval;
        float textLeft = pMetrics.cardPadX;
        float fullW = Mathf.Max(40f, pCardW - textLeft - pMetrics.cardPadX);
        float topW = Mathf.Max(40f, pCardW - textLeft - pMetrics.locateReserve);

        string nameLine = "#" + pRank + " " + SafeKingdomName(pStatus.kingdomName);
        string nameWrapped = UiTextFit.Wrap(nameLine, Mathf.Max(24f, topW - 2f), pMetrics.cardTitleFont, 2);
        int nameLines = CountLines(nameWrapped);
        float nameH = nameLines * pMetrics.cardTitleLineH;

        float landPct = eval.landTargetRatio > 0f ? Mathf.Clamp01(eval.landRatio / eval.landTargetRatio) : 0f;
        float popPct = eval.popTargetRatio > 0f ? Mathf.Clamp01(eval.popRatio / eval.popTargetRatio) : 0f;
        bool landMet = (eval.blockFlags & ImperialBlockFlags.LandShort) == 0;
        bool popMet = (eval.blockFlags & ImperialBlockFlags.PopShort) == 0;

        string landTxt = string.Format(L("cn_briefing_land_short", "陆 {0:0.0}%"), eval.landRatio * 100f);
        string popTxt = string.Format(L("cn_briefing_pop_short", "民 {0:0.0}%"), eval.popRatio * 100f);

        bool singleCol = pCardW < ContenderTwoColMinWidth;
        float barsStartY = Mathf.Max(pMetrics.cardPadY + nameH + pMetrics.cardLineGap,
            pMetrics.cardPadY + pMetrics.locateBtnSize + 1f);
        float labelToBarGap = 1f;
        float barBlockGap = pMetrics.cardLineGap + 1f;

        float landLabelY = barsStartY;
        float landBarY = landLabelY + pMetrics.cardBodyLineH + labelToBarGap;
        float popLabelY;
        float popBarY;
        float statsY;

        if (singleCol)
        {
            popLabelY = landBarY + pMetrics.contenderBarHeight + barBlockGap;
            popBarY = popLabelY + pMetrics.cardBodyLineH + labelToBarGap;
            statsY = popBarY + pMetrics.contenderBarHeight + barBlockGap;
        }
        else
        {
            popLabelY = landLabelY;
            popBarY = landBarY;
            statsY = landBarY + pMetrics.contenderBarHeight + barBlockGap;
        }

        string statsLine = FormatRealStats(pStatus) + "\n" + FormatDynastyPhase(pStatus);
        string statsWrapped = UiTextFit.Wrap(statsLine, Mathf.Max(24f, fullW - 2f), pMetrics.cardBodyFont, 3);
        int statsLines = CountLines(statsWrapped);
        float statsH = statsLines * pMetrics.cardBodyLineH;

        float reasonY = statsY + statsH + pMetrics.cardLineGap;
        string reasons = eval.qualifies
            ? L("cn_imperial_strip_qualified", "已具称帝之资")
            : KingdomLineageWindow.FormatBlockReasons(eval);
        string reasonsWrapped = UiTextFit.Wrap(reasons, Mathf.Max(24f, fullW - 2f), pMetrics.cardBodyFont, 3);
        int reasonLines = CountLines(reasonsWrapped);
        float reasonH = reasonLines * pMetrics.cardBodyLineH;

        float naturalH = Mathf.Max(pMetrics.locateBtnSize + pMetrics.cardPadY * 2f,
            reasonY + reasonH + pMetrics.cardPadY);

        return new ContenderCardLayout
        {
            status = pStatus,
            nameLine = nameLine,
            nameWrapped = nameWrapped,
            nameLines = nameLines,
            landPct = landPct,
            popPct = popPct,
            landMet = landMet,
            popMet = popMet,
            landTxt = landTxt,
            popTxt = popTxt,
            singleCol = singleCol,
            landLabelY = landLabelY,
            landBarY = landBarY,
            popLabelY = popLabelY,
            popBarY = popBarY,
            statsLine = statsLine,
            statsWrapped = statsWrapped,
            statsLines = statsLines,
            statsY = statsY,
            reasons = reasons,
            reasonsWrapped = reasonsWrapped,
            reasonLines = reasonLines,
            reasonY = reasonY,
            naturalHeight = naturalH
        };
    }

    private void BuildContenderCard(Transform pParent, float pX, float pY, float pCardW, float pCardH, int pRowIndex,
                                    ContenderCardLayout pLayout, UiMetrics pMetrics, bool pAddLayoutElement)
    {
        ImperialKingdomStatus status = pLayout.status;
        ImperialProgressEval eval = status.eval;
        float textLeft = pMetrics.cardPadX;
        float fullW = Mathf.Max(40f, pCardW - textLeft - pMetrics.cardPadX);
        float topW = Mathf.Max(40f, pCardW - textLeft - pMetrics.locateReserve);

        RectTransform card = CreateCard(pParent, pX, pY, pCardW, pCardH,
            pRowIndex % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven,
            eval.qualifies ? UiPalette.SlabAlive : UiPalette.Bronze,
            delegate { OpenKingdomOrHistory(status.kingdomId); }, 0.82f, pMetrics.stripeWidth, pAddLayoutElement);

        AddWrappedCardText(card, pLayout.nameWrapped, pMetrics.cardTitleFont, pMetrics.cardTitleLineH, pLayout.nameLines,
            eval.qualifies ? UiPalette.SlabAlive : UiPalette.SlabInk, textLeft, pMetrics.cardPadY, topW, UiFontRole.Title);

        if (pLayout.singleCol)
        {
            // 极端窄卡（cardW < 126）：纵向单列两行铺满全宽，避免并排挤压截断
            AddCardText(card, pLayout.landTxt, pMetrics.cardBodyFont, pLayout.landMet ? UiPalette.SlabAlive : UiPalette.SlabInkMuted,
                textLeft, pLayout.landLabelY, fullW, UiFontRole.Body);
            KingdomLineageWindow.DrawSimpleBar(card, textLeft, pLayout.landBarY, fullW, pMetrics.contenderBarHeight, pLayout.landPct,
                pLayout.landMet ? UiPalette.SlabAlive : UiPalette.Bronze);

            AddCardText(card, pLayout.popTxt, pMetrics.cardBodyFont, pLayout.popMet ? UiPalette.SlabAlive : UiPalette.SlabInkMuted,
                textLeft, pLayout.popLabelY, fullW, UiFontRole.Body);
            KingdomLineageWindow.DrawSimpleBar(card, textLeft, pLayout.popBarY, fullW, pMetrics.contenderBarHeight, pLayout.popPct,
                pLayout.popMet ? UiPalette.SlabAlive : UiPalette.CivilInk);
        }
        else
        {
            // 常规、紧凑窄窗与 2 列网格卡（cardW >= 126）：并排双列短进度条
            float barGapX = Mathf.Max(4f, Mathf.Round(5f * pMetrics.scale));
            float halfW = Mathf.Max(24f, (fullW - barGapX) * 0.5f);
            float rightX = textLeft + halfW + barGapX;

            AddCardText(card, pLayout.landTxt, pMetrics.cardBodyFont, pLayout.landMet ? UiPalette.SlabAlive : UiPalette.SlabInkMuted,
                textLeft, pLayout.landLabelY, halfW, UiFontRole.Body);
            KingdomLineageWindow.DrawSimpleBar(card, textLeft, pLayout.landBarY, halfW, pMetrics.contenderBarHeight, pLayout.landPct,
                pLayout.landMet ? UiPalette.SlabAlive : UiPalette.Bronze);

            AddCardText(card, pLayout.popTxt, pMetrics.cardBodyFont, pLayout.popMet ? UiPalette.SlabAlive : UiPalette.SlabInkMuted,
                rightX, pLayout.popLabelY, halfW, UiFontRole.Body);
            KingdomLineageWindow.DrawSimpleBar(card, rightX, pLayout.popBarY, halfW, pMetrics.contenderBarHeight, pLayout.popPct,
                pLayout.popMet ? UiPalette.SlabAlive : UiPalette.CivilInk);
        }

        AddWrappedCardText(card, pLayout.statsWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH,
            pLayout.statsLines, UiPalette.SlabInkMuted, textLeft, pLayout.statsY, fullW, UiFontRole.Body);

        Text reasonTxt = AddWrappedCardText(card, pLayout.reasonsWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH,
            pLayout.reasonLines, eval.qualifies ? UiPalette.SlabAlive : UiPalette.SlabInkFaint,
            textLeft, pLayout.reasonY, fullW, UiFontRole.Body);
        UiRowTip.Attach(card.gameObject, pLayout.nameLine, pLayout.statsLine + "\n" + pLayout.reasons);
        if (reasonTxt != null) reasonTxt.raycastTarget = false;

        AddLocateButton(card, pCardW - pMetrics.locateBtnSize - pMetrics.locateBtnRightPad, pMetrics.cardPadY, pMetrics,
            delegate
            {
                LocateCityOrKingdom(status.capitalCityId, status.kingdomId, status.kingdomName);
            });
    }

    // ---------------------------------------------------------------- 页签 2：危局

    private void RenderAlertsTab(float pWidth, UiMetrics pMetrics)
    {
        if (_snapshot.alerts.Count == 0)
        {
            AddEmptyCard(pWidth, L("cn_briefing_alerts_empty", "四海承平，暂无重大危局"), pMetrics);
            return;
        }

        bool twoCol = pWidth >= TwoColGridMinListWidth;
        if (!twoCol)
        {
            for (int i = 0; i < _snapshot.alerts.Count; i++)
            {
                AlertCardLayout layout = MeasureAlertCard(pWidth, _snapshot.alerts[i], pMetrics);
                BuildAlertCard(_column, 0f, 0f, pWidth, layout.naturalHeight, i, layout, pMetrics, true);
            }
            return;
        }

        float gap = pMetrics.gridColGap;
        float cardW = Mathf.Max(60f, (pWidth - gap) * 0.5f);
        for (int i = 0; i < _snapshot.alerts.Count; i += 2)
        {
            int rowIdx = i / 2;
            AlertCardLayout left = MeasureAlertCard(cardW, _snapshot.alerts[i], pMetrics);
            if (i + 1 < _snapshot.alerts.Count)
            {
                AlertCardLayout right = MeasureAlertCard(cardW, _snapshot.alerts[i + 1], pMetrics);
                float rowH = Mathf.Max(left.naturalHeight, right.naturalHeight);
                RectTransform row = CreateGridRow(pWidth, rowH);
                BuildAlertCard(row, 0f, 0f, cardW, rowH, rowIdx, left, pMetrics, false);
                BuildAlertCard(row, cardW + gap, 0f, cardW, rowH, rowIdx, right, pMetrics, false);
            }
            else
            {
                RectTransform row = CreateGridRow(pWidth, left.naturalHeight);
                BuildAlertCard(row, 0f, 0f, cardW, left.naturalHeight, rowIdx, left, pMetrics, false);
            }
        }
    }

    private AlertCardLayout MeasureAlertCard(float pCardW, BriefingAlertItem pAlert, UiMetrics pMetrics)
    {
        float textLeft = pMetrics.cardPadX;
        float fullW = Mathf.Max(40f, pCardW - textLeft - pMetrics.cardPadX);
        float topW = Mathf.Max(40f, pCardW - textLeft - pMetrics.locateReserve);

        Color accent = SeverityColor(pAlert.severity);
        string kingdomTitle = SafeKingdomName(pAlert.kingdomName);
        string detail = FormatAlertDetail(pAlert);
        bool hasTargetCityLine = pAlert.kind == BriefingAlertKind.DisloyalVassals
            && !string.IsNullOrEmpty(pAlert.targetCityName);

        string titleWrapped = UiTextFit.Wrap(kingdomTitle, Mathf.Max(24f, topW - 2f), pMetrics.cardTitleFont, 2);
        int titleLines = CountLines(titleWrapped);
        float titleH = titleLines * pMetrics.cardTitleLineH;

        float detailY = Mathf.Max(pMetrics.cardPadY + titleH + pMetrics.cardLineGap,
            pMetrics.cardPadY + pMetrics.locateBtnSize + 1f);
        string detailWrapped = UiTextFit.Wrap(detail, Mathf.Max(24f, fullW - 2f), pMetrics.cardBodyFont, 3);
        int detailLines = CountLines(detailWrapped);
        float detailH = detailLines * pMetrics.cardBodyLineH;

        float nextY = detailY + detailH;
        string cityWrapped = string.Empty;
        int cityLines = 0;
        float cityY = nextY + pMetrics.cardLineGap;
        if (hasTargetCityLine)
        {
            string cityLine = string.Format(L("cn_briefing_alert_disloyal_city", "最危城：{0}"), pAlert.targetCityName);
            cityWrapped = UiTextFit.Wrap(cityLine, Mathf.Max(24f, fullW - 2f), pMetrics.cardBodyFont, 2);
            cityLines = CountLines(cityWrapped);
            nextY = cityY + cityLines * pMetrics.cardBodyLineH;
        }

        float naturalH = Mathf.Max(pMetrics.locateBtnSize + pMetrics.cardPadY * 2f, nextY + pMetrics.cardPadY);

        return new AlertCardLayout
        {
            alert = pAlert,
            accent = accent,
            kingdomTitle = kingdomTitle,
            detail = detail,
            hasTargetCityLine = hasTargetCityLine,
            titleWrapped = titleWrapped,
            titleLines = titleLines,
            detailY = detailY,
            detailWrapped = detailWrapped,
            detailLines = detailLines,
            cityWrapped = cityWrapped,
            cityLines = cityLines,
            cityY = cityY,
            naturalHeight = naturalH
        };
    }

    private void BuildAlertCard(Transform pParent, float pX, float pY, float pCardW, float pCardH, int pRowIndex,
                                AlertCardLayout pLayout, UiMetrics pMetrics, bool pAddLayoutElement)
    {
        BriefingAlertItem alert = pLayout.alert;
        float textLeft = pMetrics.cardPadX;
        float fullW = Mathf.Max(40f, pCardW - textLeft - pMetrics.cardPadX);
        float topW = Mathf.Max(40f, pCardW - textLeft - pMetrics.locateReserve);

        RectTransform card = CreateCard(pParent, pX, pY, pCardW, pCardH,
            pRowIndex % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven,
            pLayout.accent,
            delegate { OpenKingdomOrHistory(alert.kingdomId); }, 0.82f, pMetrics.stripeWidth, pAddLayoutElement);

        AddWrappedCardText(card, pLayout.titleWrapped, pMetrics.cardTitleFont, pMetrics.cardTitleLineH, pLayout.titleLines,
            pLayout.accent, textLeft, pMetrics.cardPadY, topW, UiFontRole.Title);
        AddWrappedCardText(card, pLayout.detailWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH, pLayout.detailLines,
            UiPalette.SlabInk, textLeft, pLayout.detailY, fullW, UiFontRole.Body);
        if (pLayout.hasTargetCityLine)
        {
            AddWrappedCardText(card, pLayout.cityWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH, pLayout.cityLines,
                UiPalette.SlabInkMuted, textLeft, pLayout.cityY, fullW, UiFontRole.Body);
        }

        UiRowTip.Attach(card.gameObject, pLayout.kingdomTitle, pLayout.detail);

        long cityId = alert.targetCityId;
        long kingdomId = alert.kingdomId;
        string label = !string.IsNullOrEmpty(alert.targetCityName) ? alert.targetCityName : alert.kingdomName;
        AddLocateButton(card, pCardW - pMetrics.locateBtnSize - pMetrics.locateBtnRightPad, pMetrics.cardPadY, pMetrics,
            delegate
            {
                LocateCityOrKingdom(cityId, kingdomId, label);
            });
    }

    private string FormatAlertDetail(BriefingAlertItem pAlert)
    {
        switch (pAlert.kind)
        {
            case BriefingAlertKind.KingVacancy:
                return string.Format(L("cn_briefing_alert_vacancy", "王位空悬 · 已悬 {0}/{1} 年"),
                    pAlert.valuePrimary, pAlert.valueSecondary > 0 ? pAlert.valueSecondary : LineageRules.KING_VACANCY_MAX_YEARS);

            case BriefingAlertKind.ImperialCrisis:
                float landPct = _snapshot != null && _snapshot.currentEmpire != null && _snapshot.currentEmpire.eval != null
                    ? _snapshot.currentEmpire.eval.landRatio * 100f
                    : 0f;
                if (pAlert.flagCode == "orthodox_war")
                    return L("cn_briefing_alert_orthodox_war", "正统之战激战中");
                if (pAlert.flagCode == "lost_mandate")
                    return string.Format(L("cn_briefing_alert_lost_mandate", "天子失鼎 · 陆地 {0:0.0}%（< 35%）"), landPct);
                return string.Format(L("cn_briefing_alert_land_near", "帝土逼近失鼎线 · 陆地 {0:0.0}%"), landPct);

            case BriefingAlertKind.SuccessionPeril:
            {
                bool isEmpire = _snapshot != null && _snapshot.currentEmpire != null
                    && _snapshot.currentEmpire.kingdomId == pAlert.kingdomId;
                if (isEmpire)
                {
                    return pAlert.flagCode == "no_heir"
                        ? L("cn_briefing_alert_no_heir", "皇嗣绝悬 · 合法直系 0 人")
                        : L("cn_briefing_alert_sole_heir", "皇嗣独苗 · 合法直系 1 人");
                }
                return pAlert.flagCode == "no_heir"
                    ? L("cn_briefing_alert_king_no_heir", "王嗣绝悬 · 合法直系 0 人")
                    : L("cn_briefing_alert_king_sole_heir", "王嗣独苗 · 合法直系 1 人");
            }

            case BriefingAlertKind.DisloyalVassals:
                return string.Format(L("cn_briefing_alert_disloyal", "强藩离心 · {0} 城离心（{1} 城达线 · 最低忠诚 {2}）"),
                    pAlert.valuePrimary, pAlert.valueSecondary, Mathf.RoundToInt(pAlert.lowestLoyalty));

            default:
                return pAlert.flagCode ?? string.Empty;
        }
    }

    private static Color SeverityColor(BriefingSeverity pSeverity)
    {
        switch (pSeverity)
        {
            case BriefingSeverity.Critical:
                return UiPalette.SealInk;
            case BriefingSeverity.Warning:
                return UiPalette.MartialInk;
            default:
                return UiPalette.SlabGold;
        }
    }

    // ---------------------------------------------------------------- 页签 3：奇人

    private void RenderProdigiesTab(float pWidth, UiMetrics pMetrics)
    {
        if (_snapshot.prodigies.Count == 0)
        {
            AddEmptyCard(pWidth, L("cn_briefing_prodigies_empty", "当世暂未见绝世奇才"), pMetrics);
            return;
        }

        bool twoCol = pWidth >= TwoColGridMinListWidth;
        if (!twoCol)
        {
            for (int i = 0; i < _snapshot.prodigies.Count; i++)
            {
                ProdigyCardLayout layout = MeasureProdigyCard(pWidth, _snapshot.prodigies[i], pMetrics);
                BuildProdigyCard(_column, 0f, 0f, pWidth, layout.naturalHeight, i, layout, pMetrics, true);
            }
            return;
        }

        float gap = pMetrics.gridColGap;
        float cardW = Mathf.Max(60f, (pWidth - gap) * 0.5f);
        for (int i = 0; i < _snapshot.prodigies.Count; i += 2)
        {
            int rowIdx = i / 2;
            ProdigyCardLayout left = MeasureProdigyCard(cardW, _snapshot.prodigies[i], pMetrics);
            if (i + 1 < _snapshot.prodigies.Count)
            {
                ProdigyCardLayout right = MeasureProdigyCard(cardW, _snapshot.prodigies[i + 1], pMetrics);
                float rowH = Mathf.Max(left.naturalHeight, right.naturalHeight);
                RectTransform row = CreateGridRow(pWidth, rowH);
                BuildProdigyCard(row, 0f, 0f, cardW, rowH, rowIdx, left, pMetrics, false);
                BuildProdigyCard(row, cardW + gap, 0f, cardW, rowH, rowIdx, right, pMetrics, false);
            }
            else
            {
                RectTransform row = CreateGridRow(pWidth, left.naturalHeight);
                BuildProdigyCard(row, 0f, 0f, cardW, left.naturalHeight, rowIdx, left, pMetrics, false);
            }
        }
    }

    private static ProdigyCardLayout MeasureProdigyCard(float pCardW, BriefingProdigyItem pItem, UiMetrics pMetrics)
    {
        float iconSize = pMetrics.prodigyIconSize;
        string actorName = pItem.name ?? string.Empty;
        Sprite traitSprite = SpriteTextureLoader.getSprite(ProdigyIconPath(pItem.primaryTraitId));
        float textX = traitSprite != null
            ? (pMetrics.cardPadX + iconSize + pMetrics.prodigyIconGap)
            : pMetrics.cardPadX;
        float textW = Mathf.Max(36f, pCardW - textX - pMetrics.locateReserve);

        string traitName = ProdigyTraitName(pItem.primaryTraitId);
        if (pItem.traitIds != null && pItem.traitIds.Count > 1)
        {
            traitName += " +" + (pItem.traitIds.Count - 1);
        }
        string topLine = actorName + " · " + traitName;
        string topWrapped = UiTextFit.Wrap(topLine, Mathf.Max(24f, textW - 2f), pMetrics.cardTitleFont, 2);
        int topLines = CountLines(topWrapped);
        float topH = topLines * pMetrics.cardTitleLineH;

        string countryPart = !string.IsNullOrEmpty(pItem.kingdomName)
            ? pItem.kingdomName
            : L("cn_briefing_prodigy_wild", "在野");
        string rolePart = RoleLabel(pItem.roleKind);
        string agePart = string.Format(L("cn_briefing_prodigy_age", "{0}岁"), pItem.age);
        string subLine = countryPart + " · " + rolePart + " · " + agePart;
        if (!string.IsNullOrEmpty(pItem.clanName)) subLine += " · " + pItem.clanName;

        string subWrapped = UiTextFit.Wrap(subLine, Mathf.Max(24f, textW - 2f), pMetrics.cardBodyFont, 2);
        int subLines = CountLines(subWrapped);
        float subH = subLines * pMetrics.cardBodyLineH;

        float contentH = topH + pMetrics.cardLineGap + subH;
        float minH = Mathf.Max(iconSize, pMetrics.locateBtnSize) + pMetrics.cardPadY * 2f;
        float naturalH = Mathf.Max(minH, contentH + pMetrics.cardPadY * 2f);

        return new ProdigyCardLayout
        {
            item = pItem,
            traitSprite = traitSprite,
            textX = textX,
            textW = textW,
            topLine = topLine,
            topWrapped = topWrapped,
            topLines = topLines,
            topH = topH,
            subLine = subLine,
            subWrapped = subWrapped,
            subLines = subLines,
            contentH = contentH,
            naturalHeight = naturalH
        };
    }

    private void BuildProdigyCard(Transform pParent, float pX, float pY, float pCardW, float pCardH, int pRowIndex,
                                  ProdigyCardLayout pLayout, UiMetrics pMetrics, bool pAddLayoutElement)
    {
        BriefingProdigyItem item = pLayout.item;
        long actorId = item.actorId;
        string actorName = item.name ?? string.Empty;
        float iconSize = pMetrics.prodigyIconSize;

        RectTransform card = CreateCard(pParent, pX, pY, pCardW, pCardH,
            pRowIndex % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven,
            ProdigyColor(item.primaryTraitId),
            delegate { OpenLivingActor(actorId); }, 0.82f, pMetrics.stripeWidth, pAddLayoutElement);

        if (pLayout.traitSprite != null)
        {
            GameObject iconGo = new GameObject("cn_briefing_trait_icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(card, false);
            UiKit.TopLeft(iconGo.transform as RectTransform, pMetrics.cardPadX, (pCardH - iconSize) * 0.5f,
                iconSize, iconSize);
            Image iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = pLayout.traitSprite;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
        }

        float textStartY = (pCardH - pLayout.contentH) * 0.5f;
        AddWrappedCardText(card, pLayout.topWrapped, pMetrics.cardTitleFont, pMetrics.cardTitleLineH, pLayout.topLines,
            UiPalette.SlabGold, pLayout.textX, textStartY, pLayout.textW, UiFontRole.Title);
        AddWrappedCardText(card, pLayout.subWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH, pLayout.subLines,
            UiPalette.SlabInkMuted, pLayout.textX, textStartY + pLayout.topH + pMetrics.cardLineGap, pLayout.textW, UiFontRole.Body);

        UiRowTip.Attach(card.gameObject, pLayout.topLine, BuildProdigyTooltip(item, pLayout.subLine));

        AddLocateButton(card, pCardW - pMetrics.locateBtnSize - pMetrics.locateBtnRightPad,
            (pCardH - pMetrics.locateBtnSize) * 0.5f, pMetrics,
            delegate { LocateLivingActor(actorId, actorName); });
    }

    private static string BuildProdigyTooltip(BriefingProdigyItem pItem, string pSubLine)
    {
        if (pItem.traitIds == null || pItem.traitIds.Count <= 1) return pSubLine;
        List<string> names = new List<string>(pItem.traitIds.Count);
        for (int i = 0; i < pItem.traitIds.Count; i++)
            names.Add(ProdigyTraitName(pItem.traitIds[i]));
        return pSubLine + "\n" + string.Join(" · ", names.ToArray());
    }

    private static string ProdigyIconPath(string pTraitId)
    {
        if (pTraitId == TraitIds.HEGEMON) return TraitIds.ICON_HEGEMON;
        if (pTraitId == TraitIds.MANDATE) return TraitIds.ICON_MANDATE;
        if (pTraitId == TraitIds.SUN_FACE) return TraitIds.ICON_SUN_FACE;
        if (pTraitId == TraitIds.PRODIGY) return TraitIds.ICON_PRODIGY;
        return TraitIds.ICON_PHOENIX;
    }

    private static string ProdigyTraitName(string pTraitId)
    {
        if (pTraitId == TraitIds.HEGEMON) return L("trait_cn_hegemon", "霸王");
        if (pTraitId == TraitIds.MANDATE) return L("trait_cn_mandate", "天子气");
        if (pTraitId == TraitIds.SUN_FACE) return L("trait_cn_sun_face", "天日之表");
        if (pTraitId == TraitIds.PRODIGY) return L("trait_cn_prodigy", "天纵之才");
        if (pTraitId == TraitIds.PHOENIX) return L("trait_cn_phoenix", "龙凤之姿");
        return pTraitId ?? string.Empty;
    }

    private static Color ProdigyColor(string pTraitId)
    {
        if (pTraitId == TraitIds.HEGEMON) return UiPalette.SealInk;
        if (pTraitId == TraitIds.MANDATE) return UiPalette.SlabGold;
        if (pTraitId == TraitIds.SUN_FACE) return UiPalette.BronzeHi;
        if (pTraitId == TraitIds.PRODIGY) return UiPalette.CivilInk;
        return UiPalette.IdentityChief;
    }

    private static string RoleLabel(string pRoleKind)
    {
        if (pRoleKind == "king") return L("cn_briefing_role_king", "君主");
        if (pRoleKind == "governor") return L("cn_briefing_role_governor", "太守");
        if (pRoleKind == "officer") return L("cn_city_military_officer", "都尉");
        return L("cn_briefing_role_person", "庶人");
    }

    // ---------------------------------------------------------------- 页签 4：大事

    private void RenderEventsTab(float pWidth, UiMetrics pMetrics)
    {
        if (_snapshot.recentEvents.Count == 0)
        {
            AddEmptyCard(pWidth, L("cn_briefing_events_empty", "近十年未录天下大事"), pMetrics);
            return;
        }

        bool twoCol = pWidth >= TwoColGridMinListWidth;
        if (!twoCol)
        {
            for (int i = 0; i < _snapshot.recentEvents.Count; i++)
            {
                EventCardLayout layout = MeasureEventCard(pWidth, _snapshot.recentEvents[i], pMetrics);
                BuildEventCard(_column, 0f, 0f, pWidth, layout.naturalHeight, i, layout, pMetrics, true);
            }
            return;
        }

        float gap = pMetrics.gridColGap;
        float cardW = Mathf.Max(60f, (pWidth - gap) * 0.5f);
        for (int i = 0; i < _snapshot.recentEvents.Count; i += 2)
        {
            int rowIdx = i / 2;
            EventCardLayout left = MeasureEventCard(cardW, _snapshot.recentEvents[i], pMetrics);
            if (i + 1 < _snapshot.recentEvents.Count)
            {
                EventCardLayout right = MeasureEventCard(cardW, _snapshot.recentEvents[i + 1], pMetrics);
                float rowH = Mathf.Max(left.naturalHeight, right.naturalHeight);
                RectTransform row = CreateGridRow(pWidth, rowH);
                BuildEventCard(row, 0f, 0f, cardW, rowH, rowIdx, left, pMetrics, false);
                BuildEventCard(row, cardW + gap, 0f, cardW, rowH, rowIdx, right, pMetrics, false);
            }
            else
            {
                RectTransform row = CreateGridRow(pWidth, left.naturalHeight);
                BuildEventCard(row, 0f, 0f, cardW, left.naturalHeight, rowIdx, left, pMetrics, false);
            }
        }
    }

    private static EventCardLayout MeasureEventCard(float pCardW, BriefingEventItem pEv, UiMetrics pMetrics)
    {
        float textLeft = pMetrics.cardPadX;
        float fullW = Mathf.Max(40f, pCardW - textLeft - pMetrics.cardPadX);

        long targetKingdomId = pEv.kingdomId >= 0L ? pEv.kingdomId : pEv.relatedKingdomId;
        bool canLocate = CanLocateKingdom(targetKingdomId);

        float headW = Mathf.Max(40f, canLocate ? (pCardW - textLeft - pMetrics.locateReserve) : fullW);
        float bodyY = canLocate
            ? Mathf.Max(pMetrics.cardPadY + pMetrics.cardBodyLineH + pMetrics.cardLineGap,
                pMetrics.cardPadY + pMetrics.locateBtnSize + 1f)
            : (pMetrics.cardPadY + pMetrics.cardBodyLineH + pMetrics.cardLineGap);

        string bodyWrapped = UiTextFit.Wrap(pEv.text ?? string.Empty, Mathf.Max(24f, fullW - 2f),
            pMetrics.cardBodyFont, 4);
        int lines = CountLines(bodyWrapped);
        float bodyH = lines * pMetrics.cardBodyLineH;
        float naturalH = Mathf.Max(pMetrics.locateBtnSize + pMetrics.cardPadY * 2f, bodyY + bodyH + pMetrics.cardPadY);

        return new EventCardLayout
        {
            ev = pEv,
            targetKingdomId = targetKingdomId,
            canLocate = canLocate,
            headW = headW,
            bodyY = bodyY,
            bodyWrapped = bodyWrapped,
            lines = lines,
            naturalHeight = naturalH
        };
    }

    private void BuildEventCard(Transform pParent, float pX, float pY, float pCardW, float pCardH, int pRowIndex,
                                EventCardLayout pLayout, UiMetrics pMetrics, bool pAddLayoutElement)
    {
        BriefingEventItem ev = pLayout.ev;
        long targetKingdomId = pLayout.targetKingdomId;
        float textLeft = pMetrics.cardPadX;
        float fullW = Mathf.Max(40f, pCardW - textLeft - pMetrics.cardPadX);

        Color bg = ev.isImperial
            ? UiPalette.TabletFounder
            : (pRowIndex % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven);
        Color accent = ev.isImperial ? UiPalette.SlabGold : UiPalette.BronzeDim;

        RectTransform card = CreateCard(pParent, pX, pY, pCardW, pCardH, bg, accent,
            targetKingdomId >= 0L ? (UnityEngine.Events.UnityAction)delegate { OpenCountryHistory(targetKingdomId); } : null,
            ev.isImperial ? 0.88f : 0.82f, pMetrics.stripeWidth, pAddLayoutElement);

        string yearHead = ev.yearLabel ?? string.Empty;
        AddCardText(card, yearHead, pMetrics.cardBodyFont, ev.isImperial ? UiPalette.SlabGold : UiPalette.SlabInkMuted,
            textLeft, pMetrics.cardPadY, pLayout.headW, UiFontRole.Title);

        AddWrappedCardText(card, pLayout.bodyWrapped, pMetrics.cardBodyFont, pMetrics.cardBodyLineH, pLayout.lines,
            UiPalette.SlabInk, textLeft, pLayout.bodyY, fullW, UiFontRole.Body);

        UiRowTip.Attach(card.gameObject, yearHead, ev.text ?? string.Empty);

        if (pLayout.canLocate)
        {
            long kid = targetKingdomId;
            AddLocateButton(card, pCardW - pMetrics.locateBtnSize - pMetrics.locateBtnRightPad, pMetrics.cardPadY,
                pMetrics, delegate
                {
                    LocateCityOrKingdom(-1L, kid, string.Empty);
                });
        }
    }

    // ---------------------------------------------------------------- 交互：查档优先 + 按需飞镜头

    private void OpenKingdomOrHistory(long pKingdomId)
    {
        if (pKingdomId < 0L) return;
        Kingdom live = FindLiveKingdom(pKingdomId);
        if (live != null)
        {
            SelectedMetas.selected_kingdom = live;
            ScrollWindow.showWindow("kingdom");
            return;
        }
        OpenCountryHistory(pKingdomId);
    }

    private void OpenCountryHistory(long pKingdomId)
    {
        if (pKingdomId < 0L) return;
        CanvasMain main = CanvasMain.instance;
        Transform anchor = main != null && main.canvas_windows != null ? main.canvas_windows.transform : null;
        if (anchor == null) return;

        CountryRecord record;
        if (LineageLedger.TryGetCountry(pKingdomId, out record) && record != null)
        {
            CountryHistoryWindow.Open(pKingdomId, anchor);
            return;
        }
        WorldTip.showNowTop(L("cn_briefing_kingdom_gone", "该国无存续档案可查。"), false);
    }

    private void OpenLivingActor(long pActorId)
    {
        Actor live = FindLiveActor(pActorId);
        if (live == null)
        {
            WorldTip.showNowTop(L("cn_briefing_actor_gone", "该人物已离场或身故，已刷新简报。"), false);
            RefreshNow(false);
            return;
        }
        ActionLibrary.openUnitWindow(live);
    }

    private void LocateLivingActor(long pActorId, string pName)
    {
        Actor live = FindLiveActor(pActorId);
        if (live == null)
        {
            WorldTip.showNowTop(L("cn_briefing_actor_gone", "该人物已离场或身故，已刷新简报。"), false);
            RefreshNow(false);
            return;
        }
        SelectedUnit.clear();
        SelectedUnit.select(live, true);
        if (World.world != null) World.world.locatePosition(live.current_position);
        WorldTip.showNowTop(string.Format(L("cn_briefing_located", "已定位至 {0}"),
            string.IsNullOrEmpty(pName) ? (live.data != null ? live.data.name : string.Empty) : pName), false);
    }

    private void LocateCityOrKingdom(long pCityId, long pKingdomId, string pFallbackLabel)
    {
        if (World.world == null) return;

        if (pCityId >= 0L && World.world.cities != null)
        {
            City city = World.world.cities.get(pCityId);
            WorldTile tile = city != null && !city.isRekt() && city.isAlive() ? city.getTile(false) : null;
            if (tile != null)
            {
                World.world.locatePosition(tile.posV3);
                string label = !string.IsNullOrEmpty(city.name) ? city.name : pFallbackLabel;
                WorldTip.showNowTop(string.Format(L("cn_briefing_located", "已定位至 {0}"), label), false);
                return;
            }
        }

        Kingdom kingdom = FindLiveKingdom(pKingdomId);
        if (kingdom != null && kingdom.capital != null)
        {
            WorldTile tile = kingdom.capital.getTile(false);
            if (tile != null)
            {
                World.world.locatePosition(tile.posV3);
                string label = !string.IsNullOrEmpty(pFallbackLabel) ? pFallbackLabel : kingdom.name;
                WorldTip.showNowTop(string.Format(L("cn_briefing_located", "已定位至 {0}"), label), false);
                return;
            }
        }

        WorldTip.showNowTop(L("cn_briefing_locate_missing", "目标当前不在地图上，无法定位。"), false);
    }

    private static bool CanLocateKingdom(long pKingdomId)
    {
        Kingdom k = FindLiveKingdom(pKingdomId);
        return k != null && k.capital != null && k.capital.getTile(false) != null;
    }

    private static Kingdom FindLiveKingdom(long pKingdomId)
    {
        if (pKingdomId < 0L || World.world == null || World.world.kingdoms == null) return null;
        Kingdom k = World.world.kingdoms.get(pKingdomId);
        return k != null && k.data != null && !k.isRekt() && k.isAlive() ? k : null;
    }

    private static Actor FindLiveActor(long pActorId)
    {
        if (pActorId < 0L || World.world == null || World.world.units == null) return null;
        Actor a = World.world.units.get(pActorId);
        return a != null && a.data != null && !a.isRekt() && a.isAlive() ? a : null;
    }

    // ---------------------------------------------------------------- UI 原语

    private RectTransform CreateGridRow(float pWidth, float pHeight)
    {
        GameObject rowGo = new GameObject("cn_briefing_grid_row", typeof(RectTransform), typeof(LayoutElement));
        rowGo.transform.SetParent(_column, false);
        RectTransform rect = rowGo.transform as RectTransform;
        UiKit.TopLeft(rect, 0f, 0f, pWidth, pHeight);

        LayoutElement le = rowGo.GetComponent<LayoutElement>();
        le.preferredWidth = pWidth;
        le.preferredHeight = pHeight;
        le.minHeight = pHeight;
        return rect;
    }

    private RectTransform CreateCard(float pWidth, float pHeight, Color pBgColor, Color pAccentColor,
                                     UnityEngine.Events.UnityAction pOnClick, float pAlphaScale = 0.82f,
                                     float pStripeWidth = 3f)
    {
        return CreateCard(_column, 0f, 0f, pWidth, pHeight, pBgColor, pAccentColor, pOnClick, pAlphaScale,
            pStripeWidth, true);
    }

    private RectTransform CreateCard(Transform pParent, float pX, float pY, float pWidth, float pHeight,
                                     Color pBgColor, Color pAccentColor,
                                     UnityEngine.Events.UnityAction pOnClick, float pAlphaScale,
                                     float pStripeWidth, bool pAddLayoutElement)
    {
        GameObject go = pAddLayoutElement
            ? new GameObject("cn_briefing_card", typeof(RectTransform), typeof(Image), typeof(LayoutElement))
            : new GameObject("cn_briefing_card", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);
        RectTransform rect = go.transform as RectTransform;
        UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

        if (pAddLayoutElement)
        {
            LayoutElement le = go.GetComponent<LayoutElement>();
            le.preferredWidth = pWidth;
            le.preferredHeight = pHeight;
            le.minHeight = pHeight;
        }

        Image bg = go.GetComponent<Image>();
        bg.sprite = UiChrome.RaisedPlinth();
        bg.type = Image.Type.Sliced;
        bg.color = pBgColor;
        bg.raycastTarget = pOnClick != null;
        _dynamicSurfaces.Add(new SurfaceTintRef
        {
            image = bg,
            baseColor = pBgColor,
            alphaScale = pAlphaScale,
            minAlpha = 0.16f
        });

        if (pOnClick != null)
        {
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.ColorTint;
            btn.colors = UiPalette.StoneTint();
            btn.onClick.AddListener(pOnClick);
        }

        // 左侧语义竖条（随 scale 温和缩放，且在双列网格下与拉齐后的行高一致）
        GameObject stripeGo = new GameObject("cn_briefing_stripe", typeof(RectTransform), typeof(Image));
        stripeGo.transform.SetParent(rect, false);
        UiKit.TopLeft(stripeGo.transform as RectTransform, 1f, 2f, pStripeWidth, Mathf.Max(4f, pHeight - 4f));
        Image stripe = stripeGo.GetComponent<Image>();
        stripe.color = pAccentColor;
        stripe.raycastTarget = false;

        return rect;
    }

    private static string FormatDynastyPhase(ImperialKingdomStatus status) =>
        string.Format(L("cn_briefing_dynasty_phase", "王朝阶段：{0}"), status.dynastyPhaseObserving
            ? L("cn_briefing_phase_unknown", "观察中") : DynastyPhaseLabel(status.dynastyPhase));

    private static string DynastyPhaseLabel(int phase) => phase switch
    {
        DynastyPhaseCore.Pacification => L("cn_briefing_phase_pacification", "平定天下"),
        DynastyPhaseCore.Prosperity => L("cn_briefing_phase_prosperity", "鼎盛"),
        DynastyPhaseCore.Flourishing => L("cn_briefing_phase_flourishing", "兴盛"),
        DynastyPhaseCore.Peace => L("cn_briefing_phase_peace", "承平"),
        DynastyPhaseCore.Reduced => L("cn_briefing_phase_reduced", "偏安"),
        DynastyPhaseCore.Consolidation => L("cn_briefing_phase_consolidation", "守成"),
        DynastyPhaseCore.Decline => L("cn_briefing_phase_decline", "衰落"),
        DynastyPhaseCore.Revival => L("cn_briefing_phase_revival", "中兴"),
        DynastyPhaseCore.Crisis => L("cn_briefing_phase_crisis", "危亡"),
        DynastyPhaseCore.Inherited => L("cn_briefing_phase_inherited", "承袭"),
        _ => L("cn_briefing_phase_unknown", "观察中")
    };

    private static string FormatRealStats(ImperialKingdomStatus pStatus)
    {
        int pop = pStatus != null && pStatus.eval != null ? pStatus.eval.pop : 0;
        int warriors = pStatus != null ? pStatus.warriors : 0;
        int cities = pStatus != null ? pStatus.cityCount : 0;
        return string.Format(L("cn_briefing_real_stats", "人 {0} · 兵 {1} · 城 {2}"), pop, warriors, cities);
    }

    private void AddSectionHeading(float pWidth, string pTitle, UiMetrics pMetrics)
    {
        float h = pMetrics.sectionHeight;
        GameObject go = new GameObject("cn_briefing_section", typeof(RectTransform), typeof(LayoutElement));
        go.transform.SetParent(_column, false);
        RectTransform rect = go.transform as RectTransform;
        UiKit.TopLeft(rect, 0f, 0f, pWidth, h);
        LayoutElement le = go.GetComponent<LayoutElement>();
        le.preferredWidth = pWidth;
        le.preferredHeight = h;
        le.minHeight = h;

        float textH = pMetrics.cardBodyLineH;
        float textX = Mathf.Max(3f, Mathf.Round(4f * pMetrics.scale));
        float textW = Mathf.Max(24f, pWidth - textX * 2f);
        Text txt = UiKit.TextAt(rect, UiTextFit.Truncate(pTitle ?? string.Empty, textW, pMetrics.cardBodyFont),
            pMetrics.cardBodyFont, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
            textX, (h - textH) * 0.5f, textW, textH, UiFontRole.Title);
        txt.supportRichText = false;
        txt.raycastTarget = false;
        RegisterDynamicText(txt, UiPalette.SlabInkMuted);

        Image rule = UiKit.Hairline(rect, 2f, h - 1f, Mathf.Max(8f, pWidth - 4f), UiPalette.EdgeDark);
        _dynamicSurfaces.Add(new SurfaceTintRef
        {
            image = rule,
            baseColor = UiPalette.EdgeDark,
            alphaScale = 0.85f,
            minAlpha = 0.30f
        });
    }

    private void AddEmptyCard(float pWidth, string pText, UiMetrics pMetrics)
    {
        float textW = Mathf.Max(40f, pWidth - pMetrics.cardPadX * 2f);
        string wrapped = UiTextFit.Wrap(pText ?? string.Empty, Mathf.Max(24f, textW - 2f), pMetrics.cardTitleFont, 2);
        int lines = CountLines(wrapped);
        float textH = lines * pMetrics.cardTitleLineH;
        float cardH = Mathf.Max(Mathf.Round(34f * pMetrics.scale), textH + pMetrics.cardPadY * 2f + 4f);

        RectTransform card = CreateCard(pWidth, cardH, UiPalette.SlabRecess, UiPalette.BronzeDim, null, 0.76f,
            pMetrics.stripeWidth);
        Text txt = UiKit.TextAt(card, wrapped, pMetrics.cardTitleFont, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted,
            pMetrics.cardPadX, (cardH - textH) * 0.5f, textW, textH, UiFontRole.Body);
        txt.supportRichText = false;
        txt.raycastTarget = false;
        RegisterDynamicText(txt, UiPalette.SlabInkMuted);
    }

    private Text AddCardText(Transform pParent, string pText, int pFontSize, Color pColor,
                             float pX, float pY, float pWidth, UiFontRole pRole)
    {
        float h = SafeTextHeight(pFontSize);
        Text txt = UiKit.TextAt(pParent, UiTextFit.Truncate(pText ?? string.Empty, pWidth, pFontSize),
            pFontSize, TextAnchor.MiddleLeft, pColor, pX, pY, pWidth, h, pRole);
        txt.supportRichText = false;
        txt.raycastTarget = false;
        RegisterDynamicText(txt, pColor);
        return txt;
    }

    private Text AddWrappedCardText(Transform pParent, string pWrappedText, int pFontSize, float pLineHeight,
                                    int pLineCount, Color pColor, float pX, float pY, float pWidth, UiFontRole pRole)
    {
        float h = Mathf.Max(pLineHeight, pLineCount * pLineHeight);
        Text txt = UiKit.TextAt(pParent, pWrappedText ?? string.Empty, pFontSize, TextAnchor.UpperLeft,
            pColor, pX, pY, pWidth, h, pRole);
        txt.supportRichText = false;
        txt.raycastTarget = false;
        RegisterDynamicText(txt, pColor);
        return txt;
    }

    private void RegisterDynamicText(Text pText, Color pBaseColor)
    {
        if (pText == null) return;
        _dynamicTexts.Add(new TextTintRef
        {
            text = pText,
            baseColor = pBaseColor
        });
    }

    private void AddLocateButton(Transform pParent, float pX, float pY, UiMetrics pMetrics,
                                 UnityEngine.Events.UnityAction pOnClick)
    {
        string glyph = L("cn_briefing_locate_btn", "寻");
        UiToolbar.StoneButton btn = UiToolbar.CompactButton(pParent, "cn_briefing_locate", glyph,
            pX, pY, pOnClick, UiToolbar.ButtonTone.Stone, pMetrics.locateBtnSize, pMetrics.locateBtnSize, pMetrics.buttonFont);
        ResizeStoneButton(btn, pMetrics.locateBtnSize, pMetrics.buttonFont);
        btn.SetPosition(pX, pY);
        UiRowTip.Attach(btn.rect.gameObject, L("cn_briefing_locate_tip", "镜头定位"), string.Empty);
        _dynamicButtons.Add(btn);
    }

    private static int CountLines(string pText)
    {
        if (string.IsNullOrEmpty(pText)) return 1;
        int lines = 1;
        for (int i = 0; i < pText.Length; i++)
        {
            if (pText[i] == '\n') lines++;
        }
        return lines;
    }

    private static string SafeKingdomName(string pName)
    {
        return string.IsNullOrEmpty(pName) ? L("cn_briefing_unknown_kingdom", "无名之国") : pName;
    }

    private static string L(string pKey, string pFallback)
    {
        return UiKit.Localize(pKey, pFallback);
    }

    private void OnDestroy()
    {
        SaveState();
        if (_instance == this) _instance = null;
    }

    // ---------------------------------------------------------------- 交互组件：边框拖拽与透明度滑条

    private sealed class ResizeHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerEnterHandler, IPointerExitHandler
    {
        private WorldBriefingWindow _owner;
        private ResizeEdge _edge;
        private List<Image> _gripMarks;
        private bool _dragging;
        private Vector2 _startPointerLocal;
        private float _startLeft;
        private float _startTop;
        private float _startWidth;
        private float _startHeight;

        internal void Bind(WorldBriefingWindow pOwner, ResizeEdge pEdge, List<Image> pGripMarks)
        {
            _owner = pOwner;
            _edge = pEdge;
            _gripMarks = pGripMarks;
        }

        public void OnBeginDrag(PointerEventData pEvent)
        {
            if (pEvent.button != PointerEventData.InputButton.Left || _owner == null || _owner._host == null || _owner._frame == null)
                return;

            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_owner._host, pEvent.position,
                    pEvent.pressEventCamera, out local))
                return;

            _dragging = true;
            _startPointerLocal = local;
            _startLeft = _owner._frame.anchoredPosition.x;
            _startTop = -_owner._frame.anchoredPosition.y;
            _startWidth = _owner._panelWidth;
            _startHeight = _owner._expandedHeight;
            _owner._host.SetAsLastSibling();
            HighlightGrip(true);
            pEvent.Use();
        }

        public void OnDrag(PointerEventData pEvent)
        {
            if (!_dragging || _owner == null || _owner._host == null) return;
            Vector2 current;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_owner._host, pEvent.position,
                    pEvent.pressEventCamera, out current))
                return;

            _owner.HandleResizeDrag(_edge, current - _startPointerLocal,
                _startLeft, _startTop, _startWidth, _startHeight, false);
            pEvent.Use();
        }

        public void OnEndDrag(PointerEventData pEvent)
        {
            if (!_dragging || _owner == null || _owner._host == null) return;
            _dragging = false;

            Vector2 current;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_owner._host, pEvent.position,
                    pEvent.pressEventCamera, out current))
            {
                _owner.HandleResizeDrag(_edge, current - _startPointerLocal,
                    _startLeft, _startTop, _startWidth, _startHeight, true);
            }
            else
            {
                _owner.HandleResizeDrag(_edge, Vector2.zero,
                    _owner._frame.anchoredPosition.x, -_owner._frame.anchoredPosition.y,
                    _owner._panelWidth, _owner._expandedHeight, true);
            }
            HighlightGrip(false);
            pEvent.Use();
        }

        public void OnPointerEnter(PointerEventData pEvent)
        {
            HighlightGrip(true);
        }

        public void OnPointerExit(PointerEventData pEvent)
        {
            if (!_dragging) HighlightGrip(false);
        }

        private void HighlightGrip(bool pBright)
        {
            if (_gripMarks == null) return;
            Color c = pBright ? UiPalette.BronzeHi : UiPalette.Alpha(UiPalette.Bronze, 0.50f);
            for (int i = 0; i < _gripMarks.Count; i++)
            {
                if (_gripMarks[i] != null) _gripMarks[i].color = c;
            }
        }
    }

    private sealed class OpacitySliderControl : MonoBehaviour, IPointerDownHandler, IBeginDragHandler,
        IDragHandler, IEndDragHandler
    {
        private WorldBriefingWindow _owner;
        private RectTransform _track;
        private bool _dragging;

        internal void Bind(WorldBriefingWindow pOwner, RectTransform pTrack)
        {
            _owner = pOwner;
            _track = pTrack;
        }

        public void OnPointerDown(PointerEventData pEvent)
        {
            if (pEvent.button != PointerEventData.InputButton.Left) return;
            UpdateFromPointer(pEvent);
            pEvent.Use();
        }

        public void OnBeginDrag(PointerEventData pEvent)
        {
            if (pEvent.button != PointerEventData.InputButton.Left) return;
            _dragging = true;
            UpdateFromPointer(pEvent);
            pEvent.Use();
        }

        public void OnDrag(PointerEventData pEvent)
        {
            if (!_dragging) return;
            UpdateFromPointer(pEvent);
            pEvent.Use();
        }

        public void OnEndDrag(PointerEventData pEvent)
        {
            if (!_dragging) return;
            _dragging = false;
            UpdateFromPointer(pEvent);
            if (_owner != null) _owner.SaveState();
            pEvent.Use();
        }

        private void UpdateFromPointer(PointerEventData pEvent)
        {
            if (_owner == null || _track == null) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_track, pEvent.position,
                    pEvent.pressEventCamera, out local))
                return;

            float width = _track.rect.width;
            if (width <= 1f) return;
            float norm = Mathf.Clamp01((local.x - _track.rect.xMin) / width);
            _owner.SetOpacity(Mathf.Lerp(MinOpacity, MaxOpacity, norm));
        }
    }

    private sealed class TabButtonRef
    {
        internal string baseName;
        internal RectTransform rect;
        internal Image bg;
        internal Image topLip;
        internal Text label;
        internal Color baseLabelColor = UiPalette.SlabInkMuted;
    }

    private sealed class ResizeHandleRef
    {
        internal ResizeEdge edge;
        internal RectTransform rect;
        internal GameObject go;
        internal Vector2 expandedOffsetMin;
        internal Vector2 expandedOffsetMax;
    }

    private struct SurfaceTintRef
    {
        internal Image image;
        internal Color baseColor;
        internal float alphaScale;
        internal float minAlpha;
    }

    private struct TextTintRef
    {
        internal Text text;
        internal Color baseColor;
    }

    private struct UiMetrics
    {
        internal float scale;
        internal int headerTitleFont;
        internal int tabFont;
        internal int cardTitleFont;
        internal int cardBodyFont;
        internal int footerFont;
        internal int buttonFont;
        internal float headerTitleLineH;
        internal float tabLineH;
        internal float cardTitleLineH;
        internal float cardBodyLineH;
        internal float footerLineH;
        internal float headerHeight;
        internal float headerBtnSize;
        internal float headerBtnGap;
        internal float headerPadX;
        internal float tabsHeight;
        internal float tabsWellGap;
        internal float footerHeight;
        internal float footerGap;
        internal float sliderTrackH;
        internal float sliderKnobW;
        internal float sliderKnobH;
        internal float cardPadX;
        internal float cardPadY;
        internal float cardLineGap;
        internal float cardSpacing;
        internal float gridColGap;
        internal float stripeWidth;
        internal float locateBtnSize;
        internal float locateBtnRightPad;
        internal float locateReserve;
        internal float prodigyIconSize;
        internal float prodigyIconGap;
        internal float mandateBarHeight;
        internal float contenderBarHeight;
        internal float sectionHeight;
    }

    private struct ContenderCardLayout
    {
        internal ImperialKingdomStatus status;
        internal string nameLine;
        internal string nameWrapped;
        internal int nameLines;
        internal float landPct;
        internal float popPct;
        internal bool landMet;
        internal bool popMet;
        internal string landTxt;
        internal string popTxt;
        internal bool singleCol;
        internal float landLabelY;
        internal float landBarY;
        internal float popLabelY;
        internal float popBarY;
        internal string statsLine;
        internal string statsWrapped;
        internal int statsLines;
        internal float statsY;
        internal string reasons;
        internal string reasonsWrapped;
        internal int reasonLines;
        internal float reasonY;
        internal float naturalHeight;
    }

    private struct AlertCardLayout
    {
        internal BriefingAlertItem alert;
        internal Color accent;
        internal string kingdomTitle;
        internal string detail;
        internal bool hasTargetCityLine;
        internal string titleWrapped;
        internal int titleLines;
        internal float detailY;
        internal string detailWrapped;
        internal int detailLines;
        internal string cityWrapped;
        internal int cityLines;
        internal float cityY;
        internal float naturalHeight;
    }

    private struct ProdigyCardLayout
    {
        internal BriefingProdigyItem item;
        internal Sprite traitSprite;
        internal float textX;
        internal float textW;
        internal string topLine;
        internal string topWrapped;
        internal int topLines;
        internal float topH;
        internal string subLine;
        internal string subWrapped;
        internal int subLines;
        internal float contentH;
        internal float naturalHeight;
    }

    private struct EventCardLayout
    {
        internal BriefingEventItem ev;
        internal long targetKingdomId;
        internal bool canLocate;
        internal float headW;
        internal float bodyY;
        internal string bodyWrapped;
        internal int lines;
        internal float naturalHeight;
    }
}
