using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 天下年表（UI 3.4 全屏净面石雕版）：
    /// - UiWindow.OpenFullscreen 全屏石板壳 + L-2 居中嵌匾 + 顶栏「收起/展开史要栏」；
    /// - 单行 L-1 凹槽工具带（筛选分段 + 排序分段 + 统计与紧凑缩放钮，窄屏自动温和折行）；
    /// - 左侧固定国名栏接入原版王国盾徽（缺盾徽回退国色小方标）+ 米白国名 + 存/亡标；
    /// - 朝代条带采用 MuteForSurface 哑光漆彩 + 4px AccentStripe 镶条 + ReadableTextOn 高对比文字 + 称帝金边 + 菱形大事标；
    /// - 单击条带/国名打开或刷新右侧 280px 凸起石板「史要栏」（附「详阅国史」「展读本纪」）；
    /// - 极短朝重叠选择改用 UiWindow.OpenModal 紧凑弹层；不改 WorldTimelineCore 正确性边界。
    /// </summary>
    internal sealed class WorldTimelineWindow : MonoBehaviour, IPanTarget,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        private const float RowHeight = 42f;
        private const float BandTop = 4f;
        private const float BandHeight = 28f;
        private const float RulerHeight = 30f;
        private const float ScrollTrackWidth = 8f;
        private const float HScrollHeight = 22f;
        private const float RightPad = 14f;
        private const float DefaultDrawerWidth = 280f;
        private const float WideThreshold = 780f;

        private static readonly Color NameColumnShade = new Color(0.07f, 0.08f, 0.06f, 0.28f);
        private static readonly Color GridLineColor = new Color(1f, 1f, 1f, 0.045f);
        private static readonly Color StripeDividerColor = new Color(0f, 0f, 0f, 0.42f);
        private static readonly Color RowDividerColor = new Color(1f, 1f, 1f, 0.06f);
        private static readonly Color ScrollThumbColor = new Color32(0x5A, 0x52, 0x3E, 255);
        private static readonly Color DeadSwatchColor = new Color32(0x45, 0x47, 0x40, 255);

        private static WorldTimelineWindow _instance;
        internal static WorldTimelineWindow Current => _instance;
        internal bool CanReadHistory => _drawerOpen && _selectedLane != null && SelectedPolityIndex() > 0;
        internal RectTransform GuideTarget
        {
            get
            {
                if (CanReadHistory) return _drHistoryBtn.rect;
                foreach (RowView row in _rows)
                    if (row.nameRoot.gameObject.activeInHierarchy && row.nameRoot.anchoredPosition.y <= 0f &&
                        row.index >= 0 && row.index < _layout.lanes.Count && _layout.lanes[row.index].currentPolityIndex > 0)
                        return row.nameRoot;
                return null;
            }
        }
        private UiWindow _window;
        private WorldTimelineReport _report;
        private readonly Dictionary<long, Color> _colors = new Dictionary<long, Color>();
        private readonly Dictionary<long, Kingdom> _kingdoms = new Dictionary<long, Kingdom>();
        private WorldTimelineLayout _layout;
        private TimelineFilter _filter;
        private TimelineSort _sort;

        // 顶栏与工具带
        private UiToolbar.StoneButton _drawerToggleBtn;
        private RectTransform _toolbar;
        private UiToolbar.SegmentedGroup _filterGroup;
        private UiToolbar.SegmentedGroup _sortGroup;
        private UiToolbar.StoneButton _zoomOut, _zoomIn, _fitButton, _nowButton;
        private Text _summary;

        // 主时间轴区
        private RectTransform _mainArea;
        private RectTransform _rulerBar;
        private RectTransform _nameHead;
        private RectTransform _ruler;
        private RectTransform _rulerRightEdge;
        private RectTransform _names;
        private RectTransform _viewport;
        private RectTransform _grid;
        private RectTransform _nowLine;
        private RectTransform _focusLine;
        private Text _nowLabel, _focusLabel;
        private RectTransform _scrollTrack;
        private RectTransform _scrollThumb;
        private RectTransform _hScrollTrack;
        private RectTransform _hScrollThumb;
        private RectTransform _hScrollNow;
        private Text _empty;

        // 右侧 280px 凸起石板史要栏
        private RectTransform _drawer;
        private Text _drTitle;
        private Text _drSub;
        private ClanScrollList _drScroll;
        private UiToolbar.StoneButton _drHistoryBtn;
        private UiToolbar.StoneButton _drChronicleBtn;

        private readonly List<RowView> _rows = new List<RowView>();
        private readonly List<TickView> _ticks = new List<TickView>();
        private readonly PinchTouches _touches = new PinchTouches();

        private Canvas _canvas;
        private GameLanguageAsset _language;
        private float _workspaceTop;
        private float _workspaceHeight;
        private float _nameWidth;
        private float _drawerWidth;
        private bool _narrowMode;
        private bool _drawerOpen;
        private bool _fitted = true;
        private bool _needVScroll;
        private float _lastMainW = -1f;
        private float _lastViewW = -1f;
        private float _lastBodyH = -1f;
        private bool _lastNeedV;
        private bool _lastHasTime;
        private float _scale = 1f;
        private float _offsetX;
        private float _offsetY;
        private float _overviewGrab;
        private int? _focusYear;
        private float _suppressUntil;
        private int _dragPointerId = int.MinValue;
        private bool _touchContinuation;
        private bool _dragging;
        private bool _dragNamesOnly;
        private Vector2 _dragStart;
        private Vector2 _dragOrigin;
        private bool _pinching;
        private float _pinchDistance;
        private Vector2 _pinchCenter;

        private TimelineLane _selectedLane;
        private TimelineSegment _selectedSegment;
        private UiWindow _picker;

        private sealed class TickView
        {
            internal RectTransform line;
            internal RectTransform tickMark;
            internal Text label;
        }

        private sealed class BandView
        {
            internal RectTransform rect;
            internal Button button;
            internal Image face;
            internal Image stripe;
            internal Image stripeDiv;
            internal Text label;
            internal Text contLeft;
            internal Text contRight;
            internal RectTransform goldTop;
            internal RectTransform goldBottom;
            internal RectTransform boundary;
            internal RectTransform selTop;
            internal RectTransform selBottom;
            internal RectTransform selLeft;
            internal RectTransform selRight;
        }

        private sealed class RowView
        {
            internal RectTransform nameRoot;
            internal Image nameBg;
            internal RectTransform bandRoot;
            internal Image bandBg;
            internal Button nameButton;
            internal RectTransform bannerSlot;
            internal Text name;
            internal Text status;
            internal int index = -1;
            internal long boundKingdomId = long.MinValue;
            internal bool boundAlive;
            internal readonly List<BandView> bands = new List<BandView>();
            internal readonly List<TimelineHitGroup> hitGroups = new List<TimelineHitGroup>();
            internal readonly List<Button> caps = new List<Button>();
            internal readonly List<Button> markers = new List<Button>();
        }

        internal static void Open(Transform pAnchor)
        {
            if (pAnchor == null) return;
            if (_instance != null) _instance._window.Close();

            CountryIndexData.CacheBanner(pAnchor);
            UiWindow window = UiWindow.OpenFullscreen(pAnchor, PlaqueStyle.Timeline, L("title", "天下年表"),
                delegate { _instance = null; });
            if (window == null) return;

            window.SetSubtitle(L("subtitle", "诸国并世兴衰 · 历朝更迭一览"));
            var shell = window.gameObject.AddComponent<WorldTimelineWindow>();
            shell._window = window;
            shell.CaptureReport();
            shell._canvas = window.GetComponentInParent<Canvas>();
            shell._language = LocalizedTextManager.current_language;
            _instance = shell;

            shell.Build();
            shell.Rebuild(true);
        }

        internal static void RefreshPen()
        {
            if (_instance == null) return;
            _instance.CaptureReport();
            _instance.Rebuild(false);
        }

        private void CaptureReport()
        {
            _report = WorldTimelineReport.Build(CountryReadAdapter.Capture(),
                UiKit.Localize("cn_country_unnamed", "无名之国"));
            _kingdoms.Clear();
            _colors.Clear();
            foreach (TimelineCountryInput country in _report.countries)
            {
                Kingdom visual = CountryIndexData.ResolveKingdomVisual(country.kingdomId);
                _kingdoms[country.kingdomId] = visual;
                _colors[country.kingdomId] = CountryIndexData.ResolveCountryColor(country.kingdomId, visual);
            }
        }

        private void Build()
        {
            float width = _window.ContentWidth;
            float height = _window.ContentHeight;
            Transform root = _window.Content;

            _narrowMode = width < WideThreshold;
            _drawerWidth = Mathf.Min(DefaultDrawerWidth, Mathf.Max(220f, width - 20f));
            _nameWidth = _narrowMode ? 150f : 176f;

            BuildHeaderToggle();
            float toolbarHeight = BuildToolbar(root, width);
            _workspaceTop = toolbarHeight + 6f;
            _workspaceHeight = Mathf.Max(140f, height - _workspaceTop);

            BuildMainWorkspace(root);
            BuildDrawer(root, width);
            ApplyWorkspaceGeometry();

            UiKit.ApplyFont(_window.Frame);
            ForcePlainText(_window.Frame);
        }

        private void BuildHeaderToggle()
        {
            if (_window.HeaderRight == null || _window.HeaderRight.sizeDelta.x < 72f) return;
            string label = _drawerOpen ? L("drawer_hide", "收起史要栏") : L("drawer_show", "展开史要栏");
            _drawerToggleBtn = UiToolbar.CompactButton(_window.HeaderRight, "cn_tl_drawer_toggle", label,
                0f, 0f, ToggleDrawer, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12);
            PositionHeaderToggle();
        }

        private void PositionHeaderToggle()
        {
            if (_drawerToggleBtn == null || _window.HeaderRight == null) return;
            float slotW = _window.HeaderRight.sizeDelta.x;
            float slotH = _window.HeaderRight.sizeDelta.y;
            float x = Mathf.Max(0f, slotW - _drawerToggleBtn.width);
            float y = (slotH - _drawerToggleBtn.height) * 0.5f;
            _drawerToggleBtn.SetPosition(x, y);
        }

        private float BuildToolbar(Transform pRoot, float pWidth)
        {
            _toolbar = UiToolbar.CreateBar(pRoot, 0f, 2f, pWidth, UiToolbar.BarHeight, "cn_timeline_toolbar");

            string[] filterNames = { L("all", "全部"), L("major", "大国"), L("alive", "存续"), L("ended", "已亡") };
            string[] sortNames = { L("founded", "开国"), L("longest", "存续久"), L("peak", "峰值"), L("recent", "近亡") };

            _filterGroup = UiToolbar.CreateSegmented(_toolbar, "cn_tl_filter_seg", filterNames, (int)_filter,
                delegate(int idx) { _filter = (TimelineFilter)idx; Rebuild(false); }, 0f, 0f, 12, 18f);
            RectTransform sepLeft = UiToolbar.Separator(_toolbar, 0f, 0f, 18f);
            _sortGroup = UiToolbar.CreateSegmented(_toolbar, "cn_tl_sort_seg", sortNames, (int)_sort,
                delegate(int idx) { _sort = (TimelineSort)idx; Rebuild(false, true); }, 0f, 0f, 12, 18f);

            var btnOut = _zoomOut = UiToolbar.SquareButton(_toolbar, "cn_tl_zoom_out", "−", 0f, 0f,
                delegate { Zoom(ZoomAnchor(), _scale * 0.75f); });
            var btnIn = _zoomIn = UiToolbar.SquareButton(_toolbar, "cn_tl_zoom_in", "+", 0f, 0f,
                delegate { Zoom(ZoomAnchor(), _scale * 1.333333f); });
            var btnFit = _fitButton = UiToolbar.CompactButton(_toolbar, "cn_tl_zoom_fit", L("fit", "全览"),
                0f, 0f, FitOverview, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12);
            var btnNow = _nowButton = UiToolbar.CompactButton(_toolbar, "cn_tl_zoom_now", L("now", "今岁"),
                0f, 0f, FocusNow, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12);
            var annals = UiToolbar.CompactButton(_toolbar, "cn_tl_imperial_annals",
                UiKit.Localize("cn_imperial_annals_title", "帝系年表"), 0f, 0f,
                delegate { ImperialAnnalsWindow.Open(_window.Content, _selectedLane?.kingdomId ?? -1,
                    _selectedLane == null ? -1 : SelectedPolityIndex()); },
                UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12);
            RectTransform sepRight = UiToolbar.Separator(_toolbar, 0f, 0f, 18f);

            const float padX = 12f;
            const float gap = 6f;
            float leftTotal = _filterGroup.width + gap + 2f + gap + _sortGroup.width;
            float zoomTotal = btnOut.width + 4f + btnIn.width + 6f + btnFit.width + 6f + btnNow.width;
            float statsMin = 120f;
            bool singleRow = leftTotal + gap + annals.width + 16f + statsMin + gap + 2f + gap + zoomTotal <= pWidth - padX * 2f;

            float barH;
            if (singleRow)
            {
                barH = UiToolbar.BarHeight;
                float rowY = (barH - UiToolbar.ButtonHeight) * 0.5f;
                float x = padX;
                _filterGroup.SetPosition(x, rowY);
                x += _filterGroup.width + gap;
                UiKit.TopLeft(sepLeft, x, (barH - 18f) * 0.5f, 2f, 18f);
                x += 2f + gap;
                _sortGroup.SetPosition(x, rowY);
                x += _sortGroup.width + gap;
                annals.SetPosition(x, rowY);

                float rx = pWidth - padX - btnNow.width;
                btnNow.SetPosition(rx, rowY);
                rx -= 6f + btnFit.width;
                btnFit.SetPosition(rx, rowY);
                rx -= 6f + btnIn.width;
                btnIn.SetPosition(rx, rowY);
                rx -= 4f + btnOut.width;
                btnOut.SetPosition(rx, rowY);
                rx -= gap + 2f;
                UiKit.TopLeft(sepRight, rx, (barH - 18f) * 0.5f, 2f, 18f);

                float statsLeft = x + annals.width + 10f;
                float statsW = Mathf.Max(60f, rx - gap - statsLeft);
                _summary = MakeText(_toolbar, string.Empty, 12, TextAnchor.MiddleRight,
                    UiPalette.SlabInkMuted, statsLeft, (barH - 20f) * 0.5f, statsW, 20f, UiFontRole.Body);
            }
            else
            {
                // 竖屏/窄窗温和折成两行或三行，互不遮挡
                float r1Y = 6f;
                bool pairOnRow1 = leftTotal <= pWidth - padX * 2f;
                float r2Y;
                if (pairOnRow1)
                {
                    _filterGroup.SetPosition(padX, r1Y);
                    UiKit.TopLeft(sepLeft, padX + _filterGroup.width + gap, r1Y + 5f, 2f, 18f);
                    _sortGroup.SetPosition(padX + _filterGroup.width + gap + 2f + gap, r1Y);
                    r2Y = r1Y + UiToolbar.ButtonHeight + 6f;
                }
                else
                {
                    _filterGroup.SetPosition(padX, r1Y);
                    sepLeft.gameObject.SetActive(false);
                    _sortGroup.SetPosition(padX, r1Y + UiToolbar.ButtonHeight + 5f);
                    r2Y = r1Y + (UiToolbar.ButtonHeight + 5f) * 2f + 1f;
                }

                float rx = pWidth - padX - btnNow.width;
                btnNow.SetPosition(rx, r2Y);
                rx -= 5f + btnFit.width;
                btnFit.SetPosition(rx, r2Y);
                rx -= 5f + btnIn.width;
                btnIn.SetPosition(rx, r2Y);
                rx -= 4f + btnOut.width;
                btnOut.SetPosition(rx, r2Y);
                sepRight.gameObject.SetActive(false);

                bool fitAnnals = rx >= padX + annals.width + gap + statsMin;
                float annalsY = fitAnnals ? r2Y : r2Y + UiToolbar.ButtonHeight + 5f;
                annals.SetPosition(padX, annalsY);
                float statsX = padX + (fitAnnals ? annals.width + gap : 0f);
                float statsW = Mathf.Max(40f, rx - statsX - 8f);
                _summary = MakeText(_toolbar, string.Empty, 12, TextAnchor.MiddleLeft,
                    UiPalette.SlabInkMuted, statsX, r2Y + 4f, statsW, 20f, UiFontRole.Body);
                barH = annalsY + UiToolbar.ButtonHeight + 7f;
            }

            if (_summary != null) _summary.raycastTarget = true;
            UiKit.TopLeft(_toolbar, 0f, 2f, pWidth, barH);
            return barH + 2f;
        }

        private void BuildMainWorkspace(Transform pRoot)
        {
            _mainArea = MakeRect(pRoot, "cn_timeline_main", 0f, _workspaceTop, _window.ContentWidth, _workspaceHeight);
            Image mainBg = _mainArea.gameObject.AddComponent<Image>();
            mainBg.sprite = UiChrome.RecessWell(false);
            mainBg.type = Image.Type.Sliced;
            mainBg.color = Color.white;
            mainBg.raycastTarget = false;

            // 年份尺顶带（L0 石板底 + 顶受光棱 + 底刻缝与落影）
            _rulerBar = MakeBox(_mainArea, "cn_timeline_ruler_bar", 1f, 1f, _window.ContentWidth - 2f, RulerHeight, UiPalette.SlabBase);
            StretchHairline(_rulerBar, 0f, true, UiPalette.LipTop);
            StretchHairline(_rulerBar, 0f, false, UiPalette.EdgeDark);

            _nameHead = MakeRect(_rulerBar, "cn_timeline_name_head", 0f, 0f, _nameWidth, RulerHeight);
            Text headText = MakeText(_nameHead, L("country_head", "国家 / 存续年数"), 12, TextAnchor.MiddleLeft,
                UiPalette.SlabGold, 12f, 5f, _nameWidth - 18f, 20f, UiFontRole.Body);
            headText.horizontalOverflow = HorizontalWrapMode.Wrap;
            UiKit.VLine(_nameHead, _nameWidth - 1f, 0f, RulerHeight, UiPalette.EdgeDark);

            _ruler = MakeClip(_rulerBar, "cn_timeline_ruler", _nameWidth, 0f, 100f, RulerHeight, UiPalette.Transparent);
            _nowLabel = MakeText(_ruler, string.Empty, 11, TextAnchor.MiddleLeft, UiPalette.SlabGold,
                0f, 4f, 80f, 20f, UiFontRole.Body);
            _focusLabel = MakeText(_ruler, string.Empty, 11, TextAnchor.MiddleLeft, UiPalette.SlabInk,
                0f, 4f, 64f, 20f, UiFontRole.Body);
            _ruler.gameObject.AddComponent<AxisBarDrag>().onClick = point => FocusAt(point.x);
            _rulerRightEdge = MakeBox(_rulerBar, "cn_timeline_ruler_edge", 0f, 0f, 1f, RulerHeight, UiPalette.EdgeDark);
            _rulerRightEdge.gameObject.SetActive(false);

            _names = MakeClip(_mainArea, "cn_timeline_names", 1f, 1f + RulerHeight, _nameWidth, _workspaceHeight - RulerHeight - 2f,
                UiPalette.Transparent);
            _viewport = MakeClip(_mainArea, "cn_timeline_viewport", 1f + _nameWidth, 1f + RulerHeight, 100f,
                _workspaceHeight - RulerHeight - 2f, UiPalette.Transparent);

            _grid = MakeRect(_viewport, "cn_timeline_grid", 0f, 0f, 100f, _workspaceHeight - RulerHeight - 2f);
            _nowLine = MakeBox(_viewport, "cn_timeline_now", 0f, 0f, 1f, _workspaceHeight - RulerHeight - 2f, UiPalette.SlabGold);
            _focusLine = MakeBox(_viewport, "cn_timeline_focus", 0f, 0f, 1f, _workspaceHeight - RulerHeight - 2f, UiPalette.SlabInk);

            _empty = MakeText(_viewport, L("empty", "尚无可定位年份的国家档案"), 14, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, 16f, 24f, 320f, 36f, UiFontRole.Body);
            _empty.horizontalOverflow = HorizontalWrapMode.Wrap;

            // 纵向滚动条（仅在国家行数超出一屏高时显现，支持点击轨道与拖动滑块）
            _scrollTrack = MakeBox(_mainArea, "cn_timeline_track", 0f, 1f + RulerHeight, ScrollTrackWidth,
                _workspaceHeight - RulerHeight - 2f, UiPalette.SlabDeep);
            _scrollTrack.GetComponent<Image>().raycastTarget = true;
            StretchVHairline(_scrollTrack, true, UiPalette.EdgeDark);
            _scrollThumb = MakeBox(_scrollTrack, "cn_timeline_thumb", 1f, 0f, ScrollTrackWidth - 2f, 40f, ScrollThumbColor);
            AxisBarDrag vDrag = _scrollTrack.gameObject.AddComponent<AxisBarDrag>();
            vDrag.onDrag = DragVerticalScroll;
            _scrollTrack.gameObject.SetActive(false);

            // 全史定位条显示当前视口与今岁。
            _hScrollTrack = MakeBox(_mainArea, "cn_timeline_htrack", 1f + _nameWidth, 0f, 100f, HScrollHeight, UiPalette.SlabDeep);
            _hScrollTrack.GetComponent<Image>().raycastTarget = true;
            StretchHairline(_hScrollTrack, 0f, true, UiPalette.EdgeDark);
            _hScrollThumb = MakeBox(_hScrollTrack, "cn_timeline_hthumb", 0f, 6f, 40f, HScrollHeight - 12f, UiPalette.Bronze);
            StretchHairline(_hScrollThumb, 0f, true, UiPalette.BronzeHi);
            _hScrollNow = MakeBox(_hScrollTrack, "cn_timeline_hnow", 0f, 3f, 2f, HScrollHeight - 6f, UiPalette.SlabGold);
            AxisBarDrag hDrag = _hScrollTrack.gameObject.AddComponent<AxisBarDrag>();
            hDrag.onPress = BeginHorizontalScroll;
            hDrag.onDrag = DragHorizontalScroll;
            _hScrollTrack.gameObject.SetActive(false);

            KinPanRelay.Attach(_viewport.gameObject, this);
            KinPanRelay.Attach(_names.gameObject, this);
        }

        private void BuildDrawer(Transform pRoot, float pTotalWidth)
        {
            _drawer = MakeRect(pRoot, "cn_timeline_drawer", pTotalWidth - _drawerWidth, _workspaceTop,
                _drawerWidth, _workspaceHeight);

            // 左侧投向年表区的 4px 硬落影
            RectTransform leftShadow = MakeBox(_drawer, "cn_drawer_shadow", -4f, 0f, 4f, _workspaceHeight, UiPalette.ShadowStep);
            leftShadow.SetAsFirstSibling();

            Image bg = _drawer.gameObject.AddComponent<Image>();
            bg.color = UiPalette.SlabBase;
            bg.raycastTarget = true;

            UiKit.VLine(_drawer, 0f, 0f, _workspaceHeight, UiPalette.EdgeDark);
            UiKit.VLine(_drawer, 1f, 0f, _workspaceHeight, UiPalette.LipTop);
            UiKit.Hairline(_drawer, 0f, 0f, _drawerWidth, UiPalette.LipTop);
            UiKit.Hairline(_drawer, 0f, _workspaceHeight - 1f, _drawerWidth, UiPalette.EdgeDark);

            const float pad = 14f;
            float innerW = _drawerWidth - pad * 2f;

            // 顶头：国名 + 存亡起讫 + 收起钮
            _drTitle = MakeText(_drawer, string.Empty, 19, TextAnchor.MiddleLeft,
                UiPalette.SlabGold, pad, 12f, innerW - 30f, 28f, UiFontRole.Title);
            _drSub = MakeText(_drawer, string.Empty, 12, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, pad, 42f, innerW, 20f, UiFontRole.Body);

            UiToolbar.SquareButton(_drawer, "cn_drawer_close", "×", _drawerWidth - pad - 24f, 12f,
                delegate { SetDrawerOpen(false); }, 24f);

            const float headBottom = 68f;
            UiKit.Hairline(_drawer, pad, headBottom, innerW, UiPalette.EdgeDark);
            UiKit.Hairline(_drawer, pad, headBottom + 1f, innerW, UiPalette.LipRecessBottom);

            // 底部双操作按钮：详阅国史 / 展读本纪
            const float footH = 48f;
            float footY = _workspaceHeight - footH;
            UiKit.Hairline(_drawer, pad, footY, innerW, UiPalette.EdgeDark);
            UiKit.Hairline(_drawer, pad, footY + 1f, innerW, UiPalette.LipRecessBottom);

            float btnW = Mathf.Floor((innerW - 8f) * 0.5f);
            _drHistoryBtn = UiToolbar.CompactButton(_drawer, "cn_drawer_history", L("open_history", "详阅国史"),
                pad, footY + 10f, OpenSelectedHistory, UiToolbar.ButtonTone.Gold, btnW, 30f, 13);
            _drChronicleBtn = UiToolbar.CompactButton(_drawer, "cn_drawer_chronicle", L("open_chronicle", "展读本纪"),
                pad + btnW + 8f, footY + 10f, OpenSelectedChronicle, UiToolbar.ButtonTone.Stone, btnW, 30f, 13);

            // 中部史要与大事滚动区
            float bodyY = headBottom + 8f;
            float bodyH = Mathf.Max(60f, footY - bodyY - 6f);
            _drScroll = ClanScrollList.Create(_drawer, _drawer, innerW,
                _workspaceHeight - bodyH, 2f, "cn_drawer_scroll", 10f);
            UiKit.TopLeft(_drScroll.transform as RectTransform, pad, bodyY, innerW, bodyH);
            _drScroll.scroll.viewport.GetComponent<Image>().color = UiPalette.Transparent;
        }

        private float CurrentMainWidth()
        {
            float totalW = _window.ContentWidth;
            return (!_narrowMode && _drawerOpen) ? Mathf.Max(220f, totalW - _drawerWidth - 4f) : totalW;
        }

        private float ContentWidthPx()
        {
            return _layout != null && _layout.HasTime ? TimeX(_layout.maxYear) + RightPad : 0f;
        }

        private float TimeX(int year) { return (year - _layout.minYear) * _scale; }

        private float FitScale(float pViewW)
        {
            if (_layout == null || !_layout.HasTime) return 1f;
            float usable = Mathf.Max(40f, pViewW - RightPad);
            return WorldTimelineCore.FitScale(_layout, usable);
        }

        private float ZoomAnchor()
        {
            float width = _viewport.rect.width;
            if (!_focusYear.HasValue) return width * 0.5f;
            float point = TimeX(_focusYear.Value) - _offsetX;
            return point >= 0f && point <= width ? point : width * 0.5f;
        }

        private void FocusNow()
        {
            if (!_layout.HasTime || _report.now <= 0) return;
            _focusYear = _report.now;
            float width = _viewport.rect.width;
            float x = TimeX(_report.now);
            if (x < _offsetX || x > _offsetX + width - 2f)
                _offsetX = x - width + RightPad;
            Paint();
        }

        private void FitOverview()
        {
            if (_layout.HasTime) FitScaleToCurrentViewport();
            Paint();
        }

        private void FocusAt(float pX)
        {
            if (!_layout.HasTime) return;
            double year = _layout.minYear + (_offsetX + pX) / (double)_scale;
            _focusYear = (int)Math.Round(Math.Max(_layout.minYear, Math.Min(_layout.lastYear, year)));
            Paint();
        }

        private void ApplyWorkspaceGeometry(bool pForce = true)
        {
            float totalW = _window.ContentWidth;
            bool hasTime = _layout != null && _layout.HasTime;
            float mainW = CurrentMainWidth();
            float bodyH = Mathf.Max(60f, _workspaceHeight - RulerHeight - 2f - (hasTime ? HScrollHeight : 0f));
            bool needV = _layout != null && _layout.lanes.Count * RowHeight > bodyH + 0.5f;
            float viewW = Mathf.Max(80f, mainW - 2f - _nameWidth - (needV ? ScrollTrackWidth : 0f));
            _needVScroll = needV;

            bool geomChanged = pForce
                || Mathf.Abs(mainW - _lastMainW) > 0.5f
                || Mathf.Abs(viewW - _lastViewW) > 0.5f
                || Mathf.Abs(bodyH - _lastBodyH) > 0.5f
                || needV != _lastNeedV
                || hasTime != _lastHasTime;

            if (geomChanged)
            {
                _lastMainW = mainW;
                _lastViewW = viewW;
                _lastBodyH = bodyH;
                _lastNeedV = needV;
                _lastHasTime = hasTime;

                UiKit.TopLeft(_mainArea, 0f, _workspaceTop, mainW, _workspaceHeight);
                UiKit.TopLeft(_rulerBar, 1f, 1f, mainW - 2f, RulerHeight);
                UiKit.TopLeft(_ruler, _nameWidth, 0f, viewW, RulerHeight);
                _rulerRightEdge.gameObject.SetActive(needV);
                if (needV) UiKit.TopLeft(_rulerRightEdge, _nameWidth + viewW, 0f, 1f, RulerHeight);

                UiKit.TopLeft(_names, 1f, 1f + RulerHeight, _nameWidth, bodyH);
                UiKit.TopLeft(_viewport, 1f + _nameWidth, 1f + RulerHeight, viewW, bodyH);
                UiKit.TopLeft(_grid, 0f, 0f, viewW, bodyH);
                UiKit.TopLeft(_empty.rectTransform, 16f, 24f, Mathf.Max(80f, viewW - 32f), 40f);

                _scrollTrack.gameObject.SetActive(needV);
                if (needV) UiKit.TopLeft(_scrollTrack, mainW - 1f - ScrollTrackWidth, 1f + RulerHeight, ScrollTrackWidth, bodyH);

                _hScrollTrack.gameObject.SetActive(hasTime);
                if (hasTime) UiKit.TopLeft(_hScrollTrack, 1f + _nameWidth, 1f + RulerHeight + bodyH, viewW, HScrollHeight);
            }

            _drawer.gameObject.SetActive(_drawerOpen);
            if (_drawerOpen)
            {
                UiKit.TopLeft(_drawer, totalW - _drawerWidth, _workspaceTop, _drawerWidth, _workspaceHeight);
                _drawer.SetAsLastSibling();
            }

            if (_drawerToggleBtn != null)
            {
                _drawerToggleBtn.SetText(_drawerOpen ? L("drawer_hide", "收起史要栏") : L("drawer_show", "展开史要栏"));
                PositionHeaderToggle();
            }
        }

        private void ToggleDrawer()
        {
            SetDrawerOpen(!_drawerOpen);
        }

        private void SetDrawerOpen(bool pOpen)
        {
            if (_drawerOpen == pOpen) return;
            float anchorX = ZoomAnchor();
            float anchorRatio = anchorX / Mathf.Max(1f, _viewport.rect.width);
            float anchorOffset = _offsetX + anchorX;
            _drawerOpen = pOpen;
            ApplyWorkspaceGeometry();
            if (_layout != null && _layout.HasTime)
            {
                if (_fitted) FitScaleToCurrentViewport();
                else _offsetX = anchorOffset - anchorRatio * _viewport.rect.width;
            }
            Paint();
        }

        /// <summary>按当前视口真实宽度重算刚好铺满全史的缩放比例，确保收起/展开史要栏及全览不留右侧空档。</summary>
        private void FitScaleToCurrentViewport()
        {
            _fitted = true;
            _offsetX = 0f;
            float fit = FitScale(_viewport.rect.width);
            if (_scale == fit) return;
            _scale = fit;
            BuildLayout();
        }

        private void BuildLayout()
        {
            _layout = WorldTimelineCore.Build(_report.countries, _report.now, _scale, _filter, _sort);
            SyncSelectionAfterRebuild();
            foreach (RowView row in _rows) row.index = -1;
        }

        private void Rebuild(bool fit, bool resetRows = false)
        {
            TimelineLane firstLane = _layout == null || _layout.lanes.Count == 0 ? null
                : _layout.lanes[Mathf.Min(_layout.lanes.Count - 1, Mathf.FloorToInt(_offsetY / RowHeight))];
            BuildLayout();
            ApplyWorkspaceGeometry();
            if (_layout.HasTime && (fit || _fitted)) FitScaleToCurrentViewport();

            int firstIndex = firstLane == null || resetRows ? -1
                : _layout.lanes.FindIndex(lane => lane.kingdomId == firstLane.kingdomId);
            _offsetY = firstIndex < 0 ? 0f : firstIndex * RowHeight + _offsetY % RowHeight;

            _filterGroup.SetSelected((int)_filter);
            _sortGroup.SetSelected((int)_sort);

            _summary.text = _layout.HasTime ? string.Format(L("stats_compact", "{0} 国 · {1}—{2} 年"),
                _layout.lanes.Count, _layout.minYear, _layout.lastYear)
                : string.Format(L("country_count", "{0} 国"), 0);
            string tip = string.Format(L("summary", "{0}/{1} 国 · {2}—{3} 年 · 无年份省略 {4} 国"),
                _layout.lanes.Count, _layout.totalCount, _layout.minYear, _layout.lastYear, _layout.omittedCount);
            UiRowTip.Attach(_summary.gameObject, L("title", "天下年表"), tip);
            _fitButton.SetInteractable(_layout.HasTime);
            _nowButton.SetInteractable(_layout.HasTime && _report.now > 0);
            _empty.text = _layout.HasTime ? L("empty_filter", "当前筛选下没有国家")
                : L("empty", "尚无可定位年份的国家档案");

            RenderDrawer();
            Paint();
        }

        private void SyncSelectionAfterRebuild()
        {
            if (_selectedLane != null)
            {
                TimelineLane found = _layout.lanes.Find(x => x.kingdomId == _selectedLane.kingdomId);
                if (found != null)
                {
                    _selectedLane = found;
                    if (_selectedSegment != null)
                        _selectedSegment = found.segments.Find(s => s.polityIndex == _selectedSegment.polityIndex);
                    return;
                }
            }
            _selectedLane = null;
            _selectedSegment = null;
        }

        private void Paint()
        {
            if (_layout == null) return;
            ApplyWorkspaceGeometry(false);
            float viewW = Mathf.Max(1f, _viewport.rect.width);
            float viewH = Mathf.Max(1f, _viewport.rect.height);

            float contentW = ContentWidthPx();
            float maxOffsetX = Mathf.Max(0f, contentW - viewW);
            float maxOffsetY = Mathf.Max(0f, _layout.lanes.Count * RowHeight - viewH);
            _offsetX = Mathf.Clamp(_offsetX, 0f, maxOffsetX);
            _offsetY = Mathf.Clamp(_offsetY, 0f, maxOffsetY);
            _empty.gameObject.SetActive(_layout.lanes.Count == 0);

            int first = Mathf.FloorToInt(_offsetY / RowHeight);
            int count = Mathf.Min(_layout.lanes.Count - first, Mathf.CeilToInt(viewH / RowHeight) + 1);
            for (int i = 0; i < count; i++)
            {
                if (i == _rows.Count) _rows.Add(NewRow());
                RowView row = _rows[i];
                row.nameRoot.gameObject.SetActive(true);
                row.bandRoot.gameObject.SetActive(true);
                int laneIdx = first + i;
                TimelineLane lane = _layout.lanes[laneIdx];
                float y = laneIdx * RowHeight - _offsetY;
                UiKit.TopLeft(row.nameRoot, 0f, y, _nameWidth, RowHeight);
                UiKit.TopLeft(row.bandRoot, 0f, y, viewW, RowHeight);
                if (row.index != laneIdx) Bind(row, lane, laneIdx);
                ApplyRowSelectionLook(row, lane, laneIdx);
                Position(row, lane, viewW);
            }
            for (int i = count; i < _rows.Count; i++)
            {
                _rows[i].nameRoot.gameObject.SetActive(false);
                _rows[i].bandRoot.gameObject.SetActive(false);
            }

            PaintTimeAxis(viewW, viewH);

            if (_needVScroll)
            {
                float totalHeight = Mathf.Max(viewH, _layout.lanes.Count * RowHeight);
                float thumbHeight = Mathf.Max(22f, viewH * viewH / totalHeight);
                float travel = Mathf.Max(0f, viewH - thumbHeight);
                UiKit.TopLeft(_scrollThumb, 1f, maxOffsetY <= 0f ? 0f : travel * _offsetY / maxOffsetY,
                    ScrollTrackWidth - 2f, thumbHeight);
            }

            if (_layout.HasTime)
            {
                float totalW = Mathf.Max(viewW, contentW);
                float thumbW = Mathf.Max(2f, viewW * viewW / totalW);
                UiKit.TopLeft(_hScrollThumb, Mathf.Min(viewW - thumbW, viewW * _offsetX / totalW),
                    6f, thumbW, HScrollHeight - 12f);
                _hScrollNow.gameObject.SetActive(_report.now > 0);
                UiKit.TopLeft(_hScrollNow, Mathf.Clamp(TimeX(_report.now) / totalW * viewW, 0f, viewW - 2f),
                    3f, 2f, HScrollHeight - 6f);
            }
            bool zoomOutEnabled = _layout.HasTime && !_fitted && _scale > FitScale(viewW);
            bool zoomInEnabled = _layout.HasTime && _scale < WorldTimelineCore.MaxPixelsPerYear;
            if (_zoomOut.button.interactable != zoomOutEnabled) _zoomOut.SetInteractable(zoomOutEnabled);
            if (_zoomIn.button.interactable != zoomInEnabled) _zoomIn.SetInteractable(zoomInEnabled);
        }

        private void DragVerticalScroll(Vector2 pLocal)
        {
            if (_layout == null || !_needVScroll) return;
            float viewH = Mathf.Max(1f, _viewport.rect.height);
            float totalH = Mathf.Max(viewH, _layout.lanes.Count * RowHeight);
            float maxOffsetY = Mathf.Max(0f, totalH - viewH);
            if (maxOffsetY <= 0f) return;
            float thumbH = Mathf.Max(22f, viewH * viewH / totalH);
            float travel = Mathf.Max(1f, viewH - thumbH);
            float posFromTop = -pLocal.y;
            float t = Mathf.Clamp01((posFromTop - thumbH * 0.5f) / travel);
            _offsetY = t * maxOffsetY;
            Paint();
        }

        private void BeginHorizontalScroll(Vector2 pLocal)
        {
            float start = _hScrollThumb.anchoredPosition.x;
            float width = _hScrollThumb.rect.width;
            _overviewGrab = pLocal.x >= start && pLocal.x <= start + width ? pLocal.x - start : width * 0.5f;
            DragHorizontalScroll(pLocal);
        }

        private void DragHorizontalScroll(Vector2 pLocal)
        {
            if (!_layout.HasTime) return;
            float viewW = Mathf.Max(1f, _viewport.rect.width);
            float contentW = ContentWidthPx();
            if (contentW <= viewW + 0.01f)
            {
                FocusAt(pLocal.x);
                return;
            }
            _offsetX = (pLocal.x - _overviewGrab) / viewW * contentW;
            Paint();
        }

        private RowView NewRow()
        {
            var row = new RowView();
            row.nameRoot = MakeRect(_names, "cn_timeline_name", 0f, 0f, _nameWidth, RowHeight);
            row.nameBg = row.nameRoot.gameObject.AddComponent<Image>();
            row.nameBg.color = UiPalette.SlabRowOdd;
            row.nameButton = row.nameRoot.gameObject.AddComponent<Button>();
            row.nameButton.targetGraphic = row.nameBg;
            row.nameButton.colors = UiPalette.StoneTint();

            // 左侧深色微罩 + 右边界与底线
            MakeBox(row.nameRoot, "cn_name_shade", 0f, 0f, _nameWidth - 1f, RowHeight - 1f, NameColumnShade);
            UiKit.VLine(row.nameRoot, _nameWidth - 1f, 0f, RowHeight, UiPalette.EdgeDark);
            UiKit.Hairline(row.nameRoot, 0f, RowHeight - 1f, _nameWidth, UiPalette.EdgeDark);

            row.bannerSlot = MakeRect(row.nameRoot, "cn_timeline_banner", 8f, 2f, 18f, 18f);

            row.name = MakeText(row.nameRoot, string.Empty, UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft,
                UiPalette.SlabInk, 31f, 0f, _nameWidth - 39f, 20f, UiFontRole.Body);
            row.status = MakeText(row.nameRoot, string.Empty, UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, 8f, 21f, _nameWidth - 16f, 20f, UiFontRole.Body);

            row.bandRoot = MakeRect(_viewport, "cn_timeline_lane", 0f, 0f, _viewport.rect.width, RowHeight);
            row.bandBg = row.bandRoot.gameObject.AddComponent<Image>();
            row.bandBg.color = UiPalette.SlabRowOdd;
            row.bandBg.raycastTarget = false;
            StretchHairline(row.bandRoot, 0f, false, UiPalette.EdgeDark);

            KinPanRelay.Attach(row.nameRoot.gameObject, this);
            return row;
        }

        private void Bind(RowView row, TimelineLane lane, int index)
        {
            row.index = index;
            row.hitGroups.Clear();
            row.hitGroups.AddRange(WorldTimelineCore.ShortHitGroups(lane));

            string dynastyCount = lane.dynastyCount > 1 ? string.Format(L("dynasty_count", " · {0}朝"), lane.dynastyCount) : string.Empty;
            row.name.text = UiTextFit.Truncate(lane.displayName, row.name.rectTransform.rect.width
                - UiTextFit.Estimate(dynastyCount, row.name.fontSize), row.name.fontSize) + dynastyCount;
            row.status.text = CountryYearsText(lane) + " · " + CountryStatus(lane);
            row.status.color = lane.alive ? UiPalette.SlabAlive : UiPalette.SlabInkMuted;

            Color rawColor = _colors.ContainsKey(lane.kingdomId) ? _colors[lane.kingdomId] : UiPalette.SlabBase;
            Color mutedColor = UiPalette.MuteForSurface(rawColor);
            Color stripeColor = UiPalette.AccentStripe(rawColor);

            if (row.boundKingdomId != lane.kingdomId || row.boundAlive != lane.alive)
            {
                row.boundKingdomId = lane.kingdomId;
                row.boundAlive = lane.alive;
                BindBanner(row.bannerSlot, lane.kingdomId, lane.alive, stripeColor);
            }

            row.nameButton.onClick.RemoveAllListeners();
            row.nameButton.onClick.AddListener(delegate
            {
                if (SuppressClick) return;
                Select(lane, null, true);
            });
            UiRowTip.Attach(row.nameRoot.gameObject, EscapeTip(lane.displayName), EscapeTip(LaneDetail(lane)));

            for (int i = 0; i < lane.segments.Count; i++)
            {
                if (i == row.bands.Count) row.bands.Add(CreateBandView(row.bandRoot));
                BandView bv = row.bands[i];
                TimelineSegment segment = lane.segments[i];

                Color faceColor = i % 2 == 0 ? mutedColor : Color.Lerp(mutedColor, UiPalette.SlabDeep, 0.22f);
                Color inkColor = UiPalette.ReadableTextOn(faceColor);
                bv.face.color = faceColor;
                bv.stripe.color = stripeColor;
                bv.label.color = inkColor;
                bv.contLeft.color = inkColor;
                bv.contRight.color = inkColor;

                bv.button.onClick.RemoveAllListeners();
                bv.button.onClick.AddListener(delegate
                {
                    if (SuppressClick) return;
                    Select(lane, segment, true);
                });
                UiRowTip.Attach(bv.button.gameObject, EscapeTip(segment.label), EscapeTip(SegmentDetail(lane, segment)));
            }
            for (int i = lane.segments.Count; i < row.bands.Count; i++)
                row.bands[i].rect.gameObject.SetActive(false);

            for (int i = 0; i < row.hitGroups.Count; i++)
            {
                if (i == row.caps.Count)
                {
                    RectTransform cap = MakeRect(row.bandRoot, "cn_timeline_short_cap", 0f, BandTop, 22f, BandHeight);
                    Image capImg = cap.gameObject.AddComponent<Image>();
                    capImg.color = UiPalette.Transparent;
                    Button capBtn = cap.gameObject.AddComponent<Button>();
                    capBtn.targetGraphic = capImg;
                    capBtn.colors = UiPalette.StoneTint();
                    Text plus = MakeText(cap, "+", 12, TextAnchor.MiddleCenter, UiPalette.SlabGold, 0f, 4f, 22f, 20f, UiFontRole.Body);
                    plus.horizontalOverflow = HorizontalWrapMode.Overflow;
                    row.caps.Add(capBtn);
                    KinPanRelay.Attach(cap.gameObject, this);
                }
                TimelineHitGroup group = row.hitGroups[i];
                Button capButton = row.caps[i];
                capButton.onClick.RemoveAllListeners();
                capButton.onClick.AddListener(delegate
                {
                    if (SuppressClick) return;
                    if (group.segments.Count == 1)
                    {
                        TimelineSegment seg = lane.segments[group.segments[0]];
                        Select(lane, seg, true);
                    }
                    else
                    {
                        OpenPicker(lane, group.segments);
                    }
                });
                UiRowTip.Attach(capButton.gameObject, L("pick_dynasty", "选择朝代"),
                    L("pick_note", "短朝重叠时，选择一朝查看史要。"));
            }
            for (int i = row.hitGroups.Count; i < row.caps.Count; i++)
                row.caps[i].gameObject.SetActive(false);
        }

        private void BindBanner(RectTransform pSlot, long pKingdomId, bool pAlive, Color pStripeColor)
        {
            UiKit.Clear(pSlot);
            Kingdom visual;
            _kingdoms.TryGetValue(pKingdomId, out visual);
            if (visual != null)
            {
                CountryIndexData.AddBanner(pSlot, visual, 0f, 0f, pSlot.rect.width);
                if (pSlot.Find("cn_country_banner") != null) return;
                // 若原版 prefab 缺失（走入了 fallback），改用简洁国色小方标
                UiKit.Clear(pSlot);
            }

            // 回退国色小方标（12×12，1px 深边 + 内嵌古铜微框）
            RectTransform frame = MakeBox(pSlot, "cn_timeline_swatch", 3f, 3f, 12f, 12f, UiPalette.EdgeDark);
            MakeBox(frame, "cn_timeline_swatch_in", 1f, 1f, 10f, 10f, pAlive ? pStripeColor : DeadSwatchColor);
        }

        private BandView CreateBandView(RectTransform pParent)
        {
            var bv = new BandView();
            bv.rect = MakeRect(pParent, "cn_timeline_dynasty", 0f, BandTop, 10f, BandHeight);
            bv.face = bv.rect.gameObject.AddComponent<Image>();
            bv.face.sprite = UiChrome.RaisedPlinth();
            bv.face.type = Image.Type.Sliced;

            bv.button = bv.rect.gameObject.AddComponent<Button>();
            bv.button.targetGraphic = bv.face;
            bv.button.colors = UiPalette.StoneTint();

            // 左侧 4px 国色镶条 + 1px 暗分隔线
            bv.stripe = MakeBox(bv.rect, "cn_tl_stripe", 1f, 1f, 4f, BandHeight - 5f, Color.white).GetComponent<Image>();
            bv.stripeDiv = MakeBox(bv.rect, "cn_tl_stripe_div", 5f, 1f, 1f, BandHeight - 5f, StripeDividerColor).GetComponent<Image>();

            // 朝代文字（高对比度，12pt 对应 20px 矩形高 >= 1.375）
            bv.label = MakeText(bv.rect, string.Empty, 12, TextAnchor.MiddleLeft, UiPalette.SlabInk,
                10f, 3f, 20f, 20f, UiFontRole.Body);
            bv.contLeft = MakeText(bv.rect, "<", 11, TextAnchor.MiddleLeft, UiPalette.SlabInk,
                0f, 3f, 14f, 20f, UiFontRole.Body);
            bv.contRight = MakeText(bv.rect, ">", 11, TextAnchor.MiddleRight, UiPalette.SlabInk,
                0f, 3f, 14f, 20f, UiFontRole.Body);
            bv.contRight.gameObject.SetActive(false);

            // 称帝金边（上 2px 亮暖金 + 下 1px 暗古铜）
            bv.goldTop = MakeBox(bv.rect, "cn_tl_gold_top", 0f, 0f, 1f, 2f, UiPalette.SlabGold);
            bv.goldBottom = MakeBox(bv.rect, "cn_tl_gold_bot", 0f, BandHeight - 5f, 1f, 1f, UiPalette.BronzeDim);

            // 改朝分界竖线
            bv.boundary = MakeBox(bv.rect, "cn_tl_boundary", 0f, 0f, 1f, BandHeight - 3f, UiPalette.Bronze);

            // 选中态四边亮金细框
            bv.selTop = MakeBox(bv.rect, "cn_tl_sel_t", 0f, 0f, 1f, 1f, UiPalette.SlabGold);
            bv.selBottom = MakeBox(bv.rect, "cn_tl_sel_b", 0f, BandHeight - 4f, 1f, 1f, UiPalette.SlabGold);
            bv.selLeft = MakeBox(bv.rect, "cn_tl_sel_l", 0f, 0f, 1f, BandHeight - 3f, UiPalette.SlabGold);
            bv.selRight = MakeBox(bv.rect, "cn_tl_sel_r", 0f, 0f, 1f, BandHeight - 3f, UiPalette.SlabGold);

            KinPanRelay.Attach(bv.rect.gameObject, this);
            return bv;
        }

        private void ApplyRowSelectionLook(RowView row, TimelineLane lane, int index)
        {
            bool rowSelected = _selectedLane != null && _selectedLane.kingdomId == lane.kingdomId;
            Color baseRow = rowSelected ? UiPalette.SlabRowSelected
                : (index % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven);
            row.nameBg.color = baseRow;
            row.bandBg.color = baseRow;

            for (int i = 0; i < lane.segments.Count && i < row.bands.Count; i++)
            {
                bool segSelected = rowSelected && _selectedSegment != null
                    && _selectedSegment.polityIndex == lane.segments[i].polityIndex;
                BandView bv = row.bands[i];
                bv.selTop.gameObject.SetActive(segSelected);
                bv.selBottom.gameObject.SetActive(segSelected);
                bv.selLeft.gameObject.SetActive(segSelected);
                bv.selRight.gameObject.SetActive(segSelected);
            }
        }

        private void Position(RowView row, TimelineLane lane, float viewW)
        {
            for (int i = 0; i < lane.segments.Count; i++)
            {
                TimelineSegment segment = lane.segments[i];
                float x0 = segment.x0 - _offsetX;
                float x1 = segment.x1 - _offsetX;
                bool visible = x1 >= 0f && x0 <= viewW;
                BandView bv = row.bands[i];
                bv.rect.gameObject.SetActive(visible);
                if (!visible) continue;

                float visLeft = Mathf.Max(0f, x0);
                float visRight = Mathf.Min(viewW, x1);
                float visW = Mathf.Max(1f, visRight - visLeft);
                bool clipLeft = x0 < -0.5f;
                bool clipRight = x1 > viewW + 0.5f;

                // 跨屏延续的条带将越界一侧顺延 3px 出 RectMask2D 自然敞口，不画假封口边框、不撞死右壁。
                float drawLeft = clipLeft ? -3f : visLeft;
                float drawRight = clipRight ? viewW + 3f : visRight;
                float drawW = Mathf.Max(1f, drawRight - drawLeft);
                UiKit.TopLeft(bv.rect, drawLeft, BandTop, drawW, BandHeight);

                // 仅当朝代真实起年在视口内时才画左侧 4px 起朝色条，避免跨左屏伪造建国点。
                bool showStripe = !clipLeft && visW >= 8f;
                bv.stripe.gameObject.SetActive(showStripe);
                bv.stripeDiv.gameObject.SetActive(showStripe);
                if (showStripe)
                {
                    float stripeW = Mathf.Min(4f, Mathf.Max(2f, visW - 3f));
                    UiKit.TopLeft(bv.stripe.rectTransform, 1f, 1f, stripeW, BandHeight - 5f);
                    UiKit.TopLeft(bv.stripeDiv.rectTransform, 1f + stripeW, 1f, 1f, BandHeight - 5f);
                }

                bv.boundary.gameObject.SetActive(i > 0 && !clipLeft && x0 <= viewW);
                UiKit.TopLeft(bv.boundary, 0f, 0f, 1f, BandHeight - 3f);

                bool showContRight = clipRight && visW >= 24f;
                bool showContLeft = clipLeft && visW >= 24f;
                bv.contLeft.gameObject.SetActive(showContLeft);
                if (showContLeft)
                    UiKit.TopLeft(bv.contLeft.rectTransform, visLeft - drawLeft + 2f, 3f, 14f, 20f);
                bv.contRight.gameObject.SetActive(showContRight);
                if (showContRight)
                    UiKit.TopLeft(bv.contRight.rectTransform, visRight - drawLeft - 16f, 3f, 14f, 20f);

                float labelLeft = clipLeft ? visLeft - drawLeft + (showContLeft ? 16f : 3f) : (showStripe ? 10f : 3f);
                float rightReserve = showContRight ? 18f : 5f;
                float labelW = Mathf.Max(0f, (visRight - drawLeft) - labelLeft - rightReserve);
                bool showLabel = labelW >= 14f;
                bv.label.gameObject.SetActive(showLabel);
                if (showLabel)
                {
                    string prefix = !clipLeft && !segment.startKnown ? "+" : string.Empty;
                    bv.label.text = UiTextFit.Truncate(prefix + segment.label, labelW, 12);
                    UiKit.TopLeft(bv.label.rectTransform, labelLeft, 3f, labelW, 20f);
                }

                bv.goldTop.gameObject.SetActive(segment.hasImperial);
                bv.goldBottom.gameObject.SetActive(segment.hasImperial);
                if (segment.hasImperial)
                {
                    float rawImpL = segment.imperialX0 - _offsetX;
                    float rawImpR = segment.imperialX1 - _offsetX;
                    float impL = rawImpL < 0f && clipLeft ? drawLeft : Mathf.Clamp(rawImpL, visLeft, visRight);
                    float impR = rawImpR > viewW && clipRight ? drawRight : Mathf.Clamp(rawImpR, visLeft, visRight);
                    float impW = Mathf.Max(1f, impR - impL);
                    UiKit.TopLeft(bv.goldTop, impL - drawLeft, 0f, impW, 2f);
                    UiKit.TopLeft(bv.goldBottom, impL - drawLeft, BandHeight - 5f, impW, 1f);
                }

                if (bv.selTop.gameObject.activeSelf)
                {
                    UiKit.TopLeft(bv.selTop, 0f, 0f, drawW, 1f);
                    UiKit.TopLeft(bv.selBottom, 0f, BandHeight - 4f, drawW, 1f);
                    bv.selLeft.gameObject.SetActive(!clipLeft);
                    bv.selRight.gameObject.SetActive(!clipRight);
                    UiKit.TopLeft(bv.selLeft, 0f, 0f, 1f, BandHeight - 3f);
                    UiKit.TopLeft(bv.selRight, Mathf.Max(0f, drawW - 1f), 0f, 1f, BandHeight - 3f);
                }
            }

            for (int i = 0; i < row.hitGroups.Count; i++)
            {
                TimelineHitGroup group = row.hitGroups[i];
                float left = group.left - _offsetX;
                float right = group.right - _offsetX;
                bool visible = right >= 0f && left <= viewW;
                row.caps[i].gameObject.SetActive(visible);
                if (!visible) continue;
                UiKit.TopLeft(row.caps[i].transform as RectTransform, left, BandTop, right - left, BandHeight);
                row.caps[i].transform.SetAsLastSibling();
            }

            // 菱形/小印大事标（8×8 旋 45° 菱形，按事件类型克制着色）
            int markerIndex = 0;
            for (int i = 0; i < lane.markers.Count;)
            {
                TimelineMarker marker = lane.markers[i];
                int year = marker.year;
                TimelineMarkerKind primaryKind = marker.kind;
                string detail = string.Empty;
                int end = i;
                while (end < lane.markers.Count && lane.markers[end].year == year)
                {
                    TimelineMarker item = lane.markers[end++];
                    if (item.kind == TimelineMarkerKind.Ended || item.kind == TimelineMarkerKind.Usurped
                        || item.kind == TimelineMarkerKind.PalaceCoup)
                        primaryKind = item.kind;
                    detail += (detail.Length == 0 ? string.Empty : "\n") + MarkerName(item.kind)
                        + (string.IsNullOrEmpty(MarkerDetail(item)) ? string.Empty : " · " + MarkerDetail(item));
                }
                float x = marker.x - _offsetX;
                i = end;
                if (x < 0f || x > viewW) continue;

                if (markerIndex == row.markers.Count)
                {
                    row.markers.Add(CreateDiamondMarker(row.bandRoot));
                }

                Button button = row.markers[markerIndex++];
                button.gameObject.SetActive(true);
                RectTransform mr = button.transform as RectTransform;
                UiKit.TopLeft(mr, Mathf.Clamp(x - 4f, 0f, viewW - 8f), BandTop + BandHeight - 9f, 8f, 8f);
                Transform inner = mr.Find("cn_tl_diamond_fill");
                if (inner != null) inner.GetComponent<Image>().color = MarkerColor(primaryKind);

                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(delegate
                {
                    if (SuppressClick) return;
                    TimelineSegment seg = SegmentAtYear(lane, year);
                    Select(lane, seg, true);
                });
                UiRowTip.Attach(button.gameObject, year.ToString(), EscapeTip(detail));
                button.transform.SetAsLastSibling();
            }
            for (int i = markerIndex; i < row.markers.Count; i++)
                row.markers[i].gameObject.SetActive(false);
        }

        private Button CreateDiamondMarker(RectTransform pParent)
        {
            GameObject go = new GameObject("cn_timeline_marker", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, 8f, 8f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.localEulerAngles = new Vector3(0f, 0f, 45f);

            Image edge = go.GetComponent<Image>();
            edge.color = UiPalette.EdgeDark;

            GameObject fill = new GameObject("cn_tl_diamond_fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(rect, false);
            RectTransform fillRect = fill.transform as RectTransform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(1f, 1f);
            fillRect.offsetMax = new Vector2(-1f, -1f);
            Image fillImg = fill.GetComponent<Image>();
            fillImg.color = UiPalette.SealInk;
            fillImg.raycastTarget = false;

            Button button = go.GetComponent<Button>();
            button.targetGraphic = fillImg;
            button.colors = UiPalette.StoneTint();
            KinPanRelay.Attach(go, this);
            return button;
        }

        private static string MarkerName(TimelineMarkerKind pKind)
        {
            string[] names = { "立国", "改朝", "篡立", "称帝", "失鼎／去帝号", "正统之战", "亡国", "起兵", RestorationAccession.Label, "宗室夺位" };
            return L("mark_" + (int)pKind, names[(int)pKind]);
        }

        private static string MarkerDetail(TimelineMarker pMarker)
        {
            return pMarker.kind == TimelineMarkerKind.LostMandate
                ? L("lost_note", "最近一次失鼎或去帝号记录；恢复年份未载。") : pMarker.detail;
        }

        private static Color MarkerColor(TimelineMarkerKind pKind)
        {
            switch (pKind)
            {
                case TimelineMarkerKind.Imperial: return UiPalette.SlabGold;
                case TimelineMarkerKind.Founded:
                case TimelineMarkerKind.DynastyChanged: return UiPalette.Bronze;
                case TimelineMarkerKind.PalaceCoup: return UiPalette.MartialInk;
                default: return UiPalette.SealInk;
            }
        }

        private static TimelineSegment SegmentAtYear(TimelineLane pLane, int pYear)
        {
            TimelineSegment match = null;
            for (int i = 0; i < pLane.segments.Count; i++)
            {
                TimelineSegment s = pLane.segments[i];
                if (pYear < s.startYear || pYear > s.endYear) continue;
                if (match != null) return null;
                match = s;
            }
            return match;
        }

        private void PaintTimeAxis(float viewW, float viewH)
        {
            List<int> ticks = _layout.HasTime
                ? WorldTimelineCore.VisibleTicks(_layout.minYear, _layout.lastYear, _scale, _offsetX, viewW)
                : null;
            bool nowFocused = _focusYear.HasValue && _focusYear.Value == _report.now;
            UiToolbar.ButtonTone nowTone = nowFocused ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone;
            if (_nowButton.tone != nowTone) _nowButton.SetTone(nowTone);
            bool nowVisible = PaintYearCursor(_report.now, _nowLine, _nowLabel, viewW, viewH,
                nowFocused ? 2f : 1f, true);
            bool focusVisible = PaintYearCursor(nowFocused ? 0 : _focusYear.GetValueOrDefault(), _focusLine,
                _focusLabel, viewW, viewH, 2f, false);
            if (nowVisible && focusVisible && LabelOverlap(_nowLabel, _focusLabel.rectTransform.anchoredPosition.x,
                _focusLabel.rectTransform.rect.width))
            {
                _nowLabel.gameObject.SetActive(false);
            }

            int count = ticks == null ? 0 : ticks.Count;
            for (int i = 0; i < count; i++)
            {
                if (i == _ticks.Count)
                {
                    var tv = new TickView();
                    tv.line = MakeBox(_grid, "cn_timeline_gridline", 0f, 0f, 1f, viewH, GridLineColor);
                    tv.tickMark = MakeBox(_ruler, "cn_timeline_tick_bar", 0f, 0f, 1f, RulerHeight, UiPalette.Alpha(UiPalette.Bronze, 0.28f));
                    tv.label = MakeText(_ruler, string.Empty, 11, TextAnchor.MiddleLeft,
                        UiPalette.SlabInkMuted, 0f, 5f, 64f, 20f, UiFontRole.Body);
                    _ticks.Add(tv);
                }

                float x = TimeX(ticks[i]) - _offsetX;
                TickView view = _ticks[i];
                view.line.gameObject.SetActive(true);
                view.tickMark.gameObject.SetActive(true);

                UiKit.TopLeft(view.line, x, 0f, 1f, viewH);
                UiKit.TopLeft(view.tickMark, x, 0f, 1f, RulerHeight);

                string text = string.Format(L("year_suffix", "{0}年"), ticks[i]);
                float lblW = Mathf.Ceil(UiTextFit.Estimate(text, 11)) + 4f;
                float labelX = x + 5f;
                bool showLbl = labelX + lblW <= viewW - 2f && !LabelOverlap(_nowLabel, labelX, lblW)
                    && !LabelOverlap(_focusLabel, labelX, lblW);
                view.label.gameObject.SetActive(showLbl);
                if (showLbl)
                {
                    view.label.text = text;
                    UiKit.TopLeft(view.label.rectTransform, labelX, 5f, lblW, 20f);
                }
            }
            for (int i = count; i < _ticks.Count; i++)
            {
                _ticks[i].line.gameObject.SetActive(false);
                _ticks[i].tickMark.gameObject.SetActive(false);
                _ticks[i].label.gameObject.SetActive(false);
            }
        }

        private bool PaintYearCursor(int year, RectTransform line, Text label, float viewW, float viewH,
            float lineWidth, bool isNow)
        {
            float x = year > 0 && _layout.HasTime ? TimeX(year) - _offsetX : -1f;
            bool visible = x >= 0f && x < viewW;
            line.gameObject.SetActive(visible);
            label.gameObject.SetActive(visible);
            if (!visible) return false;

            line.SetAsLastSibling();
            UiKit.TopLeft(line, Mathf.Min(x, viewW - lineWidth), 0f, lineWidth, viewH);
            string yearText = YearText(year);
            label.text = isNow ? L("now", "今岁") + " " + yearText : yearText;
            float width = Mathf.Ceil(UiTextFit.Estimate(label.text, label.fontSize)) + 4f;
            float labelX = x + width + 5f <= viewW ? x + 5f : Mathf.Max(0f, x - width - 4f);
            UiKit.TopLeft(label.rectTransform, labelX, 5f, width, 20f);
            return true;
        }

        private static bool LabelOverlap(Text label, float x, float width)
        {
            if (!label.gameObject.activeSelf) return false;
            float start = label.rectTransform.anchoredPosition.x;
            return x < start + label.rectTransform.rect.width + 3f && x + width + 3f > start;
        }

        private void Select(TimelineLane pLane, TimelineSegment pSegment, bool pEnsureDrawerOpen)
        {
            _selectedLane = pLane;
            _selectedSegment = pSegment;
            if (pEnsureDrawerOpen && !_drawerOpen)
            {
                SetDrawerOpen(true);
            }
            RenderDrawer();
            Paint();
        }

        private void RenderDrawer()
        {
            if (_drScroll == null) return;
            UiKit.Clear(_drScroll.content);
            float w = _drScroll.ListWidth - 2f;

            if (_selectedLane == null)
            {
                _drTitle.text = L("title", "天下年表");
                _drSub.text = string.Empty;
                _drHistoryBtn.SetInteractable(false);
                _drChronicleBtn.SetInteractable(false);
                AddDrawerParagraph(w, L("drawer_empty", "尚未选择国家或朝代。"), UiPalette.SlabInkMuted);
                FinishDrawerScroll();
                return;
            }

            TimelineLane lane = _selectedLane;
            TimelineSegment seg = _selectedSegment;
            string title = seg == null ? lane.displayName : seg.label;
            _drTitle.text = UiTextFit.Truncate(title, _drTitle.rectTransform.rect.width, _drTitle.fontSize);
            _drSub.text = seg == null ? CountryYearsText(lane) + " · " + CountryStatus(lane)
                : string.Format(L("polity_no", "第{0}朝"), seg.polityIndex);

            bool canOpen = SelectedPolityIndex() > 0;
            _drHistoryBtn.SetInteractable(canOpen);
            _drChronicleBtn.SetInteractable(canOpen);

            if (seg != null)
            {
                AddDrawerParagraph(w, seg.label, UiPalette.SlabInk);
                AddDrawerKv(w, L("k_span", "朝代起讫"), SpanRangeText(lane, seg));
            }
            else AddDrawerParagraph(w, lane.displayName, UiPalette.SlabInk);
            AddDrawerKv(w, L("country_span", "国家起讫"), CountryRangeText(lane));
            if (!lane.alive && !lane.endKnown)
                AddDrawerKv(w, L("last_seen", "末见年份"), YearText(lane.spanEnd));
            AddDrawerKv(w, L("k_peak", "全国峰值"), string.Format(L("peak_fmt", "{0} 城 / {1} 人"),
                lane.peakCities < 0 ? "—" : lane.peakCities.ToString(),
                lane.peakPopulation < 0 ? "—" : lane.peakPopulation.ToString()));

            if (seg == null)
            {
                if (canOpen)
                    AddDrawerKv(w, L("book_target", "史书朝次"), string.Format(L("polity_no", "第{0}朝"), SelectedPolityIndex()));
                if (lane.segments.Count > 1)
                {
                    RectTransform row = MakeDrawerRow(w, 30f);
                    UiToolbar.CompactButton(row, "cn_timeline_choose_polity", L("pick_dynasty", "选择朝代"),
                        0f, 1f, delegate { OpenPicker(lane, null); });
                }
                FinishDrawerScroll();
                return;
            }

            if (seg.restored)
            {
                AddDrawerKv(w, L("k_nature", "朝段性质"), MarkerName(TimelineMarkerKind.Restoration));
                AddDrawerKv(w, L("k_source", "接续故朝"), KnownOrUnknown(seg.restorationSource));
                AddDrawerKv(w, L("k_successor", "接统之君"), KnownOrUnknown(seg.restorationSuccessor));
                AddDrawerKv(w, L("k_restored_year", "接统年"), seg.restorationYear > 0
                    ? string.Format(L("year_suffix", "{0}年"), seg.restorationYear) : L("unknown", "失载"));
            }
            AddDrawerKv(w, seg.restored ? L("k_original_founder", "故朝太祖") : L("k_founder", "开国之君"),
                KnownOrUnknown(seg.founderName));
            AddDrawerKv(w, L("k_reigns", "历任君主"), string.Format(L("reigns_fmt", "{0} 任"), seg.reignCount));
            AddDrawerKv(w, L("k_imperial", "称帝规制"), seg.hasImperial ? L("imperial_yes", "已称帝（顶金边）")
                : L("imperial_unconfirmed", "无可证称帝区间"));
            AddDrawerKv(w, L("k_end", "终局状态"), EndText(lane, seg));

            // 朝代大事列表
            AddDrawerSection(w, L("events_head", "朝 代 大 事"));
            int shown = 0;
            for (int i = 0; i < lane.markers.Count; i++)
            {
                TimelineMarker m = lane.markers[i];
                if (SegmentAtYear(lane, m.year) != seg) continue;
                string line = YearText(m.year) + " · " + MarkerName(m.kind) + (string.IsNullOrEmpty(MarkerDetail(m)) ? string.Empty : "（" + MarkerDetail(m) + "）");
                AddDrawerParagraph(w, line, UiPalette.SlabInkMuted);
                shown++;
            }
            if (shown == 0) AddDrawerParagraph(w, L("events_none", "本段无大事记录。"), UiPalette.SlabInkFaint);

            FinishDrawerScroll();
        }

        private void AddDrawerKv(float pWidth, string pKey, string pValue)
        {
            const float rowH = 26f;
            const int fontSize = 12;
            string value = pValue ?? string.Empty;
            float keyW = Mathf.Min(82f, pWidth * 0.36f);
            float valW = Mathf.Max(40f, pWidth - keyW - 6f);
            if (UiTextFit.Estimate(value, fontSize) > valW)
            {
                AddDrawerParagraph(pWidth, pKey + "　" + value, UiPalette.SlabInk);
                return;
            }
            RectTransform row = MakeDrawerRow(pWidth, rowH);
            MakeText(row, pKey, fontSize, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, 0f, 3f, keyW, 20f, UiFontRole.Body);
            MakeText(row, value, fontSize, TextAnchor.MiddleRight,
                UiPalette.SlabInk, keyW + 6f, 3f, valW, 20f, UiFontRole.Body);
            UiKit.Hairline(row, 0f, rowH - 1f, pWidth, RowDividerColor);
        }

        private void AddDrawerSection(float pWidth, string pTitle)
        {
            const float h = 28f;
            RectTransform row = MakeDrawerRow(pWidth, h);
            MakeText(row, pTitle, 12, TextAnchor.MiddleLeft, UiPalette.SlabGold, 0f, 6f, pWidth, 20f, UiFontRole.Title);
        }

        private void AddDrawerParagraph(float pWidth, string pText, Color pColor)
        {
            RectTransform row = MakeDrawerRow(pWidth, 22f);
            Text t = MakeText(row, pText ?? string.Empty, 12, TextAnchor.UpperLeft, pColor, 0f, 2f, pWidth, 20f, UiFontRole.Body);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            float h = Mathf.Max(20f, ReaderParagraph.Place(t, 0f, 2f, pWidth)) + 4f;
            UiKit.TopLeft(row, 0f, 0f, pWidth, h);
            LayoutElement le = row.GetComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = h;
        }

        private RectTransform MakeDrawerRow(float pWidth, float pHeight)
        {
            GameObject go = new GameObject("cn_drawer_row", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(_drScroll.content, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, pHeight);
            LayoutElement le = go.GetComponent<LayoutElement>();
            le.preferredWidth = pWidth;
            le.preferredHeight = le.minHeight = pHeight;
            return rect;
        }

        private void FinishDrawerScroll()
        {
            UiKit.ApplyFont(_drawer);
            ForcePlainText(_drawer);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_drScroll.content);
            _drScroll.ResetToTop();
        }

        private int SelectedPolityIndex()
        {
            return _selectedSegment?.polityIndex ?? _selectedLane.currentPolityIndex;
        }

        private void OpenSelectedHistory()
        {
            if (_selectedLane == null || SuppressClick) return;
            int polityIndex = SelectedPolityIndex();
            if (polityIndex > 0) CountryHistoryWindow.OpenPolity(_selectedLane.kingdomId, polityIndex, _window.Content);
        }

        private void OpenSelectedChronicle()
        {
            if (_selectedLane == null || SuppressClick) return;
            int polityIndex = SelectedPolityIndex();
            if (polityIndex > 0) ChronicleWindow.OpenHistory(_selectedLane.kingdomId, _window.Content, DynastyScope.Current, polityIndex);
        }

        /// <summary>极短朝重叠选择：改用 UI 3.4 紧凑居中弹层 UiWindow.OpenModal + UiCompactRow。</summary>
        private void OpenPicker(TimelineLane lane, List<int> indices)
        {
            if (_picker != null) _picker.Close();
            _picker = UiWindow.OpenModal(_window.Content, L("pick_dynasty", "选择朝代"), 480f, 520f,
                delegate { _picker = null; });
            if (_picker == null) return;

            UiWindow picker = _picker;
            float width = picker.ContentWidth;
            Text note = MakeText(picker.Content, lane.displayName,
                13, TextAnchor.UpperLeft, UiPalette.SlabInkMuted, 0f, 4f, width, 40f, UiFontRole.Body);
            note.horizontalOverflow = HorizontalWrapMode.Wrap;
            float noteH = Mathf.Max(22f, ReaderParagraph.Place(note, 0f, 4f, width)) + 10f;

            ClanScrollList list = ClanScrollList.Create(picker.Content, picker.Content, width, noteH + 8f, 6f,
                "cn_timeline_dynasty_choices", 14f);
            UiKit.TopLeft(list.transform as RectTransform, 0f, noteH, width, picker.ContentHeight - noteH - 6f);
            list.scroll.viewport.GetComponent<Image>().color = UiPalette.SlabRecess;

            float rowW = list.ListWidth - 4f;
            int rowIdx = 0;
            for (int i = 0; i < lane.segments.Count; i++)
            {
                if (indices != null && !indices.Contains(i)) continue;
                TimelineSegment segment = lane.segments[i];
                string meta = SpanRangeText(lane, segment);
                string desc = segment.restored
                    ? string.Format(L("restoration_short", "复国接统：{0}"), KnownOrUnknown(segment.restorationSuccessor))
                    : string.Format(L("segment_detail_short", "太祖：{0} · 历任 {1} · {2}"),
                        KnownOrUnknown(segment.founderName), segment.reignCount, EndText(lane, segment));

                UiCompactRow.Create(list.content, rowW, segment.polityIndex.ToString(),
                    segment.hasImperial ? UiCompactRow.SealStyle.Gold : UiCompactRow.SealStyle.Neutral,
                    segment.label, meta, desc, rowIdx++ % 2 == 1, delegate
                    {
                        picker.Close();
                        Select(lane, segment, true);
                    }, 0f, 0f, UiCompactRow.DefaultHeight, segment.label, SegmentDetail(lane, segment));
            }

            UiKit.ApplyFont(picker.Frame);
            ForcePlainText(picker.Frame);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
            list.ResetToTop();
        }

        private static string SpanRangeText(TimelineLane pLane, TimelineSegment pSeg)
        {
            return RangeText(pSeg.startYear, pSeg.startKnown, pSeg.endYear, pSeg.endKnown || (pSeg.current && pLane.alive));
        }

        private static string YearText(int year) { return string.Format(L("year_suffix", "{0}年"), year); }

        private static string RangeText(int first, bool startKnown, int last, bool endKnown)
        {
            string start = startKnown ? YearText(first) : string.Format(L("first_seen", "始见{0}年"), first);
            string end = endKnown ? YearText(last) : L("end_unknown", "终年失载");
            return start + "—" + end;
        }

        private static string CountryRangeText(TimelineLane lane)
        {
            return RangeText(lane.spanStart, !lane.startApproximate, lane.spanEnd, lane.alive || lane.endKnown);
        }

        private static string CountryStatus(TimelineLane lane)
        {
            return lane.alive ? L("alive", "存续") : L("ended", "已亡");
        }

        private static string CountryYearsText(TimelineLane lane)
        {
            return lane.startApproximate || (!lane.alive && !lane.endKnown)
                ? string.Format(L("at_least", "至少{0}年"), lane.spanYears) : YearText(lane.spanYears);
        }

        private static string LaneDetail(TimelineLane lane)
        {
            return CountryRangeText(lane) + "\n" + CountryYearsText(lane) + " · " + CountryStatus(lane);
        }

        private static string SegmentDetail(TimelineLane lane, TimelineSegment segment)
        {
            string restoration = segment.restored
                ? string.Format(L("restoration_detail", "复国接统 · {0}\n接续故朝：{1} · 接统之君：{2}\n"),
                    segment.restorationYear > 0 ? string.Format(L("year_suffix", "{0}年"), segment.restorationYear) : L("unknown", "失载"),
                    KnownOrUnknown(segment.restorationSource), KnownOrUnknown(segment.restorationSuccessor))
                : string.Empty;
            return restoration + string.Format(L("segment_detail", "朝次 {0} · {1}{2}—{3}\n太祖：{4} · 历任 {5}\n{6}\n{7}"),
                segment.polityIndex, segment.startKnown ? string.Empty : "+", segment.startYear,
                segment.current && lane.alive ? L("now", "今岁") : segment.endKnown ? segment.endYear.ToString() : L("end_unknown", "终年失载"),
                KnownOrUnknown(segment.founderName),
                segment.reignCount, LaneDetail(lane),
                (segment.hasImperial ? L("imperial_note", "含最近可证称帝区间；旧帝制时段未必完整。") : L("imperial_unknown", "本段无可证称帝区间。"))
                    + "\n" + EndText(lane, segment));
        }

        private static string KnownOrUnknown(string value) => string.IsNullOrEmpty(value) ? L("unknown", "失载") : value;

        private static string EndText(TimelineLane lane, TimelineSegment segment)
        {
            if (segment.current && lane.alive) return L("alive", "存续");
            if (segment.endKind == CountryEndKind.Removed) return L("end_removed", "国除");
            if (segment.endKind == CountryEndKind.DynastyFall) return L("end_dynastyfall", "改朝");
            if (segment.endKind == CountryEndKind.Usurped) return L("end_usurped", "被篡");
            return L("end_unrecorded", "终局失载");
        }

        private bool SuppressClick { get { return _dragging || _pinching || Time.unscaledTime < _suppressUntil; } }
        private Camera Camera { get { return UiKit.EventCamera(_canvas); } }
        public void OnBeginDrag(PointerEventData e) { PanBegin(e); }
        public void OnDrag(PointerEventData e) { PanMove(e); }
        public void OnEndDrag(PointerEventData e) { PanEnd(e); }
        public void OnScroll(PointerEventData e) { PanScroll(e); }

        public void PanBegin(PointerEventData e)
        {
            if (!KinPanInput.IsPanButton(e)) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, e.pressPosition,
                e.pressEventCamera, out _dragStart)) return;
            _dragging = true;
            _dragPointerId = e.pointerId;
            _dragNamesOnly = RectTransformUtility.RectangleContainsScreenPoint(_names, e.pressPosition, e.pressEventCamera);
            _dragOrigin = new Vector2(_offsetX, _offsetY);
            e.eligibleForClick = false;
        }

        public void PanMove(PointerEventData e)
        {
            if (!_dragging || _touchContinuation || e.pointerId != _dragPointerId || _pinching || Input.touchCount > 1) return;
            Vector2 point;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, e.position, e.pressEventCamera, out point)) return;
            if (!_dragNamesOnly) _offsetX = _dragOrigin.x - (point.x - _dragStart.x);
            _offsetY = _dragOrigin.y + point.y - _dragStart.y;
            e.eligibleForClick = false;
            Paint();
        }

        public void PanEnd(PointerEventData e)
        {
            if (e == null || e.pointerId == _dragPointerId)
            {
                _dragging = false;
                _dragPointerId = int.MinValue;
            }
            _suppressUntil = Time.unscaledTime + 0.2f;
            if (e != null) e.eligibleForClick = false;
        }

        public void PanScroll(PointerEventData e)
        {
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            {
                float anchorX = ZoomAnchor();
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, e.position, e.enterEventCamera,
                    out Vector2 point) && point.x >= 0f && point.x <= _viewport.rect.width)
                    anchorX = point.x;
                Zoom(anchorX, _scale * Mathf.Pow(PanZoomMath.ScrollStep, e.scrollDelta.y));
            }
            else
            {
                _offsetY -= e.scrollDelta.y * RowHeight * 2f;
                Paint();
            }
            e.Use();
        }

        private void Zoom(float pointX, float scale)
        {
            if (_layout == null || !_layout.HasTime) return;
            float viewW = Mathf.Max(1f, _viewport.rect.width);
            float minScale = FitScale(viewW);
            float next = WorldTimelineCore.Scale(Mathf.Max(minScale, scale));
            if (next == minScale)
            {
                FitScaleToCurrentViewport();
                Paint();
                return;
            }
            _fitted = false;
            float yearOffset = (_offsetX + pointX) / _scale;
            _offsetX = yearOffset * next - pointX;
            if (_scale != next)
            {
                _scale = next;
                BuildLayout();
            }
            Paint();
        }

        private void Update()
        {
            if (!LineageLedger.WorldReady && _report.countries.Count > 0) { _window.Close(); return; }
            if (_language != LocalizedTextManager.current_language) { Open(_canvas.transform); return; }
            Touch first, second;
            int held;
            if (!_touches.Sample(_viewport, Camera, out first, out second, out held))
            {
                if (_pinching)
                {
                    _suppressUntil = Time.unscaledTime + 0.2f;
                    if (held == 1)
                    {
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, first.position, Camera, out _dragStart);
                        _dragOrigin = new Vector2(_offsetX, _offsetY);
                        _dragPointerId = first.fingerId;
                        _touchContinuation = true;
                        _dragging = true;
                    }
                    else
                    {
                        _dragging = false;
                        _dragPointerId = int.MinValue;
                    }
                }
                _pinching = false;
                if (_touchContinuation)
                {
                    if (held == 1 && first.fingerId == _dragPointerId)
                    {
                        Vector2 point;
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, first.position, Camera, out point);
                        _offsetX = _dragOrigin.x - (point.x - _dragStart.x);
                        _offsetY = _dragOrigin.y + point.y - _dragStart.y;
                        Paint();
                    }
                    else
                    {
                        _touchContinuation = false;
                        _dragging = false;
                        _dragPointerId = int.MinValue;
                        _suppressUntil = Time.unscaledTime + 0.2f;
                    }
                }
                return;
            }
            Vector2 a, b;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, first.position, Camera, out a);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, second.position, Camera, out b);
            Vector2 center = (a + b) * 0.5f;
            float distance = Vector2.Distance(a, b);
            if (_pinching && _pinchDistance > 1f)
            {
                _offsetX -= center.x - _pinchCenter.x;
                _offsetY += center.y - _pinchCenter.y;
                Zoom(center.x, _scale * distance / _pinchDistance);
            }
            _pinching = true;
            _pinchDistance = distance;
            _pinchCenter = center;
            _suppressUntil = Time.unscaledTime + 0.2f;
        }

        private void OnDisable()
        {
            _touches.Reset();
            _dragging = _pinching = _touchContinuation = false;
            _dragPointerId = int.MinValue;
            if (_picker != null) _picker.Close();
        }

        private static string L(string key, string fallback) { return UiKit.Localize("cn_world_timeline_" + key, fallback); }
        private static string EscapeTip(string text) { return string.IsNullOrEmpty(text) ? string.Empty : text.Replace('<', '＜').Replace('>', '＞'); }

        private static void ForcePlainText(Transform pRoot)
        {
            if (pRoot == null) return;
            foreach (Text t in pRoot.GetComponentsInChildren<Text>(true)) t.supportRichText = false;
        }

        private static RectTransform MakeRect(Transform pParent, string pName, float pX, float pY, float pW, float pH)
        {
            var go = new GameObject(pName, typeof(RectTransform));
            go.transform.SetParent(pParent, false);
            var rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pW, pH);
            return rect;
        }

        private static RectTransform MakeBox(Transform pParent, string pName, float pX, float pY, float pW, float pH, Color pColor)
        {
            RectTransform rect = MakeRect(pParent, pName, pX, pY, pW, pH);
            Image img = rect.gameObject.AddComponent<Image>();
            img.color = pColor;
            img.raycastTarget = false;
            return rect;
        }

        private static void StretchHairline(RectTransform pParent, float pInset, bool pTop, Color pColor)
        {
            GameObject go = new GameObject("cn_stretch_rule", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            float yAnchor = pTop ? 1f : 0f;
            rect.anchorMin = new Vector2(0f, yAnchor);
            rect.anchorMax = new Vector2(1f, yAnchor);
            rect.pivot = new Vector2(0.5f, yAnchor);
            rect.offsetMin = new Vector2(pInset, 0f);
            rect.offsetMax = new Vector2(-pInset, 0f);
            rect.sizeDelta = new Vector2(-pInset * 2f, 1f);
            Image img = go.GetComponent<Image>();
            img.color = pColor;
            img.raycastTarget = false;
        }

        private static RectTransform MakeClip(Transform pParent, string pName, float pX, float pY, float pW, float pH, Color pBg)
        {
            RectTransform rect = MakeBox(pParent, pName, pX, pY, pW, pH, pBg);
            rect.GetComponent<Image>().raycastTarget = true;
            rect.gameObject.AddComponent<RectMask2D>();
            return rect;
        }

        private static Text MakeText(Transform pParent, string pText, int pSize, TextAnchor pAnchor, Color pColor,
                                     float pX, float pY, float pW, float pH, UiFontRole pRole)
        {
            float safeH = Mathf.Max(pH, Mathf.Ceil(pSize * 1.42f));
            Text t = UiKit.TextAt(pParent, pText ?? string.Empty, pSize, pAnchor, pColor, pX, pY, pW, safeH, pRole);
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }
        private static void StretchVHairline(RectTransform pParent, bool pLeft, Color pColor)
        {
            GameObject go = new GameObject("cn_stretch_vrule", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            float xAnchor = pLeft ? 0f : 1f;
            rect.anchorMin = new Vector2(xAnchor, 0f);
            rect.anchorMax = new Vector2(xAnchor, 1f);
            rect.pivot = new Vector2(xAnchor, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.sizeDelta = new Vector2(1f, 0f);
            Image img = go.GetComponent<Image>();
            img.color = pColor;
            img.raycastTarget = false;
        }

        private sealed class AxisBarDrag : MonoBehaviour, IPointerDownHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler
        {
            internal Action<Vector2> onPress;
            internal Action<Vector2> onClick;
            internal Action<Vector2> onDrag;

            public void OnPointerDown(PointerEventData pEvent)
            {
                Dispatch(pEvent, onPress ?? onDrag);
            }

            public void OnPointerClick(PointerEventData pEvent)
            {
                Dispatch(pEvent, onClick);
            }

            public void OnBeginDrag(PointerEventData pEvent)
            {
                pEvent.eligibleForClick = false;
            }

            public void OnDrag(PointerEventData pEvent)
            {
                Dispatch(pEvent, onDrag);
            }

            private void Dispatch(PointerEventData pEvent, Action<Vector2> action)
            {
                if (action == null || pEvent == null || pEvent.button != PointerEventData.InputButton.Left) return;
                RectTransform rect = transform as RectTransform;
                if (rect == null) return;
                Vector2 local;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, pEvent.position, pEvent.pressEventCamera, out local))
                {
                    action(local);
                    pEvent.Use();
                }
            }
        }
    }
}
