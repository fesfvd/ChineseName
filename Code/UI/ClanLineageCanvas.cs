using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using NeoModLoader.General.UI.Prefabs;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>完整始祖后代图的独立视口。数据不截断，只实例化可见且可读的头像。
/// 缩略视图以批量几何显示全部可见节点，点击可恢复到可读尺寸。</summary>
internal sealed partial class ClanLineageCanvas : MonoBehaviour, IInitializePotentialDragHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler, IPointerClickHandler, IPanTarget
{
    internal const float NodeWidth = 80f;
    // 76 → 88 → 104：多挤出生卒年与身份两行。卡片仿 FamilyTree 那种信息密度
    // （姓名／生卒／身份），但只加这两行——再加就变成小作文，一屏反而看不清谁是谁。
    internal const float NodeHeight = 118f;
    // 最小代沟：相邻两代卡片中心的距离下限。104 高的卡片配 172 的步长，代与代之间留 68 空档。
    // 这是下限不是定值——同代父组多到一条轨道排不下时，布局按轨道数把代沟撑开（见 ClanLineageTracks）。
    private const float LayerGap = 172f;
    // 同代留白：18 太挤，「父 → 横线 → 子」的竖线几乎贴着邻家卡片；24 才让两组线各走各的。
    private const float SiblingBase = 24f;
    private const float DetailZoom = 0.65f;
    // 卡片文字两级：姓名 10、生卒与身份 8。姓名以前开 bestFit 缩到 5pt 硬塞长名（西名动辄十几个字母），
    // 5pt 比 8pt 的生卒行还小，读者先看见生卒、后看见人。现在 10pt 折两行，两行仍放不下才截断补省略号。
    internal const float NameSize = 10f;
    internal const float StateSize = 8f;
    // 姓名行距倍率。Unity 的动态字体按字体 hhea 量行高：思源宋体 1151/-286 = 1.437em，
    // 即 10pt 一行 14.4、两行 28.7，而姓名框只有 26 高（37–63）。超出的那行会被 VerticalWrapMode.Truncate
    // 整行吃掉、连省略号都没有——症状是长名只显示前七个字、后半截凭空消失（2026-11-16 实机截图）。
    // 压到 0.86 后两行 24.7，落进 26；行距比 0.86 × 1.437 = 1.24，正是中文正文的常见行距，不是硬挤。
    // 若换用行高更大的字体（游戏自带黑体 1.448em），两行 24.9，仍在框内。
    internal const float NameLineSpacing = 0.86f;
    // 焦点链的金线与普通血统线（1.2px）拉开：半宽 1.3 = 2.6px，压在 1.2px 的线上是「叠一层内芯」。
    private const float TraceHalfWidth = 1.3f;
    private static readonly Color TraceColor = new Color(1f, 0.88f, 0.55f, 0.95f);
    internal static readonly Color SelectColor = new Color(0.98f, 0.97f, 0.93f, 0.95f);

    /// <summary>
    /// 视口左侧固定世代标尺宽度（宽屏 58px、窄屏 46px）。标尺钉在视口左缘、纵向与各层卡片实时 1:1 浮动对齐，
    /// Fit / CenterOn / Locate 按此宽度向右居中，避免初始视角被标尺遮住最左一列卡片。
    /// </summary>
    private const float GutterWide = 58f;
    private const float GutterNarrow = 46f;
    private float _gutterWidth = GutterWide;
    private RectTransform _host;
    private RectTransform _viewport;
    private RectTransform _gutter;
    private Transform _nodeHost;
    private Transform _geometryHost;
    private Text _rootLabel;
    private Text _resultLabel;
    private Text _countLabel;
    private Text _details;
    private Text _scopeLabel;
    private InputField _search;
    private sealed class ViewState
    {
        internal long focus = -1L, selected = -1L, branch = -1L, room = -1L, pinned = -1L;
        internal int up = 2, down = 2;
        internal bool overview, single, notable, spouses, siblings;
        internal bool agnatic = true;
        internal Vector2 pan;
        internal float zoom = 1f, localZoom = 1f;
        // 层号 → 已点开几批「…」。换族/回始祖时清空，同族重开保留。
        internal Dictionary<int, int> layers = new Dictionary<int, int>();
        internal List<long> history = new List<long>();

        internal ViewState Clone()
        {
            var copy = (ViewState)MemberwiseClone();
            copy.layers = new Dictionary<int, int>(layers);
            copy.history = new List<long>(history);
            return copy;
        }

        internal void ResetFocus(long wanted)
        {
            focus = wanted;
            up = down = 2;
            history.Clear();
            layers.Clear();
        }

        internal void ResetEntry(bool personal)
        {
            overview = false;
            localZoom = 1f;
            selected = branch = -1L;
            single = notable = false;
            siblings = spouses = personal;
        }
    }

    private ViewState _view = new ViewState();

    private Action<long> _openActor;
    internal Action _openWindow;
    private ClanLineageScope _scope;
    private ClanLineageCollapse _collapse;
    private List<ClanLineageEdge> _edges;
    private long _lastClickId = -1L;
    private float _lastClickTime;

    // 单击换焦点会重排布局，节点在指针下移走：延后一拍执行，双击才打得中同一个人
    // （AGENTS 十二节的 0.28 秒约定；改单击/双击/换焦点要一起动）。
    private const float ClickDelay = 0.28f;

    // 双击判定窗口不得超过延迟：0.28 秒之后才来的第二击，单击已经执行、节点已经移走，
    // 落在原位的第二击拾取不到同一个人。旧版这里写 0.4f，等于留了一段永远用不上的窗口。
    private const float DoubleClickWindow = ClickDelay;
    private UiToolbar.StoneButton _touchProfile;
    private UiToolbar.StoneButton _touchFocus;

    private long _pendingClickId = -1L;
    private float _pendingClickTime;
    private Clan _clan;
    private long _displayClanId = -1;
    // 当前是否人物家谱预设（全血缘、同胞与配偶默认开）。同一族重开时据此决定要不要复位视图。
    private bool _personalView;
    // 身份描边与悬停提示的数据源：打开/刷新谱面时建一次，不在每帧扫城市与账本。
    private LineageIdentityIndex _identities;
    private int _identityRevision = -1;
    private KinGraph _archive;
    private ClanLineageGraph _graph;
    // 未裁剪的完整后代闭包。开关只切换 _graph 指向这张图还是它的父系视图，不重建。
    private ClanLineageGraph _fullGraph;
    // 入继者 → 布局层号（= 昭穆世次 - 1）。宪法 6.6 只改族籍、不改 father_id，
    // 所以入继者在本族谱上是一个没有父母边的孤点，层号只能靠入继时写下的世次给。
    private readonly Dictionary<long, int> _adoptedLayer = new Dictionary<long, int>();
    private ClanLineageLayout _layout;
    private bool _missingFounder;
    // 焦点链：悬停那个人往上的祖先与向下的全部后代（2026-11-21 裁定恢复全部后代——
    // 金线显示这一支在整体中的占比；2026-11-20 裁定移开全暗，选中只留卡片描边与详情）。
    // 链上的线另画一层加粗亮金。
    // 链外不压暗——用户 2026-11-15 裁定：这张图本来就是看旁支之间什么关系的，压暗旁人就只剩一条线可读。
    private readonly HashSet<long> _chain = new HashSet<long>();
    private readonly List<LineSegment> _trace = new List<LineSegment>();
    private readonly List<ClanLineageGeometry> _traceBatches = new List<ClanLineageGeometry>();
    private Transform _traceHost;
    private bool _traceDirty;
    private Dictionary<long, long> _parentOf = new Dictionary<long, long>();
    private Dictionary<long, List<long>> _childrenOf = new Dictionary<long, List<long>>();
    private long _hoverId = -1L;
    // 上一次建链用的锚点：选中换了人（或清空）时 Update 里补建一次，免得每个赋值点都记得调。
    private long _traceAnchor = -1L;
    private readonly List<int> _hoverHits = new List<int>();
    private Rect _hoverRect = new Rect(0f, 0f, 2f, 2f);
    // 「只看此支」「兄弟姐妹」两个开关。前者把视野收到某人的后代加回始祖的那条路径，
    // 后者把同父或同母的同胞并进视野并描藕荷边；两个都在 scope 建好之后立刻裁剪，
    // 于是折叠仍然作用在「已经筛过的这一群人」上，而不是先折叠再筛。
    // 焦点同胞的 ID 集合：只用于卡片描边与状态行人数，称谓统一由 KinAddress 给。
    private readonly HashSet<long> _siblingIds = new HashSet<long>();
    // 称谓索引：焦点一变重建一次，卡片逐张查表。已故的人同样有称谓。
    private KinAddressIndex _addresses;
    private SegToggle _branchButton;
    private SegToggle _siblingButton;
    private UiToolbar.StoneButton _overviewButton;
    private string _overviewText = string.Empty;
    private SegToggle _notablesButton;
    private string _notablesText = string.Empty;
    private GameObject _notablesPill;
    private Text _notablesStatus;
    // 统计当前候选视野筛选后、折叠前的真人；连接祖先与焦点不冒充身份命中。
    private ClanLineageNotables _notables;
    // 配偶开关：打开后把每个人的历任配偶作为卫星卡片挂在本人右侧。
    // 卡片不进入 scope/collapse（他们不是宗亲），只参与索引与绘制。
    // 是否按父系裁剪视图。内部布尔语义不变：true=父系图、false=全血缘网。
    // 女儿本人留着（她仍是某人的女儿），她与婿所生的后代整支不画——那支在宗法上算婿家的世次。
    // 按钮对外叫「显示外系」，选中态取反（见 StyleToggles）：按钮亮 = 正在显示外系，
    // 默认父系图时按钮灭，点一下才展开全血缘网。
    // 与「只看此支」正交：那个按某个人的后代裁剪，这个按血脉方向裁剪，两者可叠加。
    // 起手态按族法算：父系族 true，双系族（精灵等平权）false，见 ShowGraph 里的 DefaultAgnaticView。
    // 本族法度：只用于定起手视图与状态行口径，裁剪方向仍是「沿父边」（开关的字面义）。
    private DescentLaw _clanLaw;
    private bool _hasClanLaw;
    private SegToggle _spouseButton;
    private SegToggle _agnaticButton;
    private float _hostWidth;
    private float _chromeHeight = ChromeHeight;
    private float _legendHeight = LegendHeight;
    private bool _windowButton;
    private string _branchText = string.Empty;
    private string _siblingText = string.Empty;
    private string _spouseText = string.Empty;
    private string _agnaticText = string.Empty;
    // 主图节点的完整子女表（含折叠/视野外的后代）。称谓与排行必须按真实关系算，
    // 不能按当前可见的那一小块算，否则同一人在不同焦点下会一会儿「长子」一会儿「旁支」。
    private readonly Dictionary<long, List<long>> _allChildrenOf = new Dictionary<long, List<long>>();
    private readonly Dictionary<long, List<long>> _spouseIds = new Dictionary<long, List<long>>();
    private readonly Dictionary<long, ClanLineagePosition> _spousePositions = new Dictionary<long, ClanLineagePosition>();
    private readonly List<SpouseLink> _spouseLinks = new List<SpouseLink>();
    private int _spouseSlotCount;
    // 左侧固定世代标尺：按每层坐标实时纵向对应浮动（见 RenderLayerLabels），法理世次在 BuildIndexes 一次性缓存。
    private readonly Dictionary<int, Vector3> _layerBands = new Dictionary<int, Vector3>();
    private readonly Dictionary<int, string> _layerGenText = new Dictionary<int, string>();
    private readonly List<int> _layerOrder = new List<int>();
    private readonly List<LayerTick> _layerTicks = new List<LayerTick>();
    private readonly List<long> _searchIds = new List<long>();
    private readonly List<long> _matches = new List<long>();
    private int _matchIndex = -1;
    private readonly Dictionary<long, string> _names = new Dictionary<long, string>();
    private readonly List<IndexedRect> _nodes = new List<IndexedRect>();
    private readonly List<LineSegment> _segments = new List<LineSegment>();
    private readonly List<IndexedRect> _lines = new List<IndexedRect>();
    private SpatialIndex _nodeIndex;
    private SpatialIndex _lineIndex;
    // 血脉分色：同一支颜色一致，不同支按色相分开。见 BranchColor。
    private readonly Dictionary<long, int> _branchSlots = new Dictionary<long, int>();
    // 婚姻线：暖红，和八色血统线明确区分。不是朱砂印色，避免与分宗标记混淆。
    private static readonly Color SpouseLineColor = new Color(0.80f, 0.50f, 0.46f, 0.90f);
    private static readonly Color[] BranchPalette =
    {
        new Color(0.86f, 0.70f, 0.42f, 0.92f), // 琥珀
        UiPalette.Alpha(UiPalette.LineageMale, 0.92f), // 天青
        new Color(0.62f, 0.81f, 0.64f, 0.92f), // 竹绿
        UiPalette.Alpha(UiPalette.LineageFemale, 0.92f), // 藕荷
        new Color(0.72f, 0.67f, 0.89f, 0.92f), // 紫藤
        new Color(0.84f, 0.79f, 0.50f, 0.92f), // 秋香
        new Color(0.55f, 0.82f, 0.80f, 0.92f), // 松石
        new Color(0.90f, 0.76f, 0.56f, 0.92f), // 缃色
    };
    private readonly List<int> _visibleNodes = new List<int>();
    private readonly List<int> _visibleLines = new List<int>();
    private readonly Dictionary<long, ClanLineageNode> _active = new Dictionary<long, ClanLineageNode>();
    private readonly Stack<ClanLineageNode> _pool = new Stack<ClanLineageNode>();
    private readonly List<long> _release = new List<long>();
    private readonly HashSet<long> _visibleIds = new HashSet<long>();
    private readonly List<ClanLineageGeometry> _geometry = new List<ClanLineageGeometry>();
    private Vector2 _lastPointer;
    private Vector2 _lastSize;
    private bool _dirty;
    private bool _fitPending;
    private bool _dragging;
    private float _suppressClickUntil;
    private readonly PinchTouches _pinchTouches = new PinchTouches();
    private bool _pinching;
    private float _pinchDistance;
    private Vector2 _pinchCenter;
    private static UiUnitAvatarElement _avatarPrefab;
    private static bool _avatarLoaded;

    /// <summary>事件相机用到的画布，只解析一次（N6）。</summary>
    private Canvas _eventCanvas;
    private bool _eventCanvasResolved;



    /// <summary>工具栏默认高（宽屏 2 行紧凑 L-1 凹槽工具带）。窄屏时自动折行增高。</summary>
    internal const float ChromeHeight = 76f;

    /// <summary>视口下方独立图例条高度（宽屏 10 项色标，窄屏自动省去留给画布）。</summary>
    internal const float LegendHeight = 22f;

    /// <summary>视口下方状态行高度（手势提示、选中摘要与三套人口口径）。</summary>
    internal const float StatusHeight = 26f;

    internal static float TotalHeight(float pViewportHeight)
    {
        return pViewportHeight + ChromeHeight + LegendHeight + StatusHeight + 8f;
    }

    /// <summary>工具区+视口+图例+状态行的整体根。调用方要挪动这块画布，必须挪这个根。</summary>
    internal RectTransform Host { get { return _host; } }

    /// <summary>全屏 3.4 窗入口：按总可用高度先布 2 行凹槽工具带，余下高度全部给 L-1 石槽视口。</summary>
    internal static ClanLineageCanvas CreateForWindow(Transform pParent, float pWidth, float pTotalHeight,
                                                       Action<long> pOpenActor)
    {
        return CreateInternal(pParent, pWidth, pTotalHeight, pOpenActor, false, true);
    }

    internal static ClanLineageCanvas Create(Transform pParent, float pWidth, float pViewportHeight,
                                              Action<long> pOpenActor, bool pWindowButton = false)
    {
        return CreateInternal(pParent, pWidth, TotalHeight(pViewportHeight), pOpenActor, pWindowButton, false);
    }

    private static ClanLineageCanvas CreateInternal(Transform pParent, float pWidth, float pTotalHeight,
                                                    Action<long> pOpenActor, bool pWindowButton, bool pFitTotal)
    {
        GameObject host = Box("cn_lineage_canvas", pParent, pWidth, pTotalHeight);
        host.AddComponent<ClanLineageInputBlocker>();
        LayoutElement element = host.AddComponent<LayoutElement>();
        element.preferredHeight = pTotalHeight;
        element.minHeight = pTotalHeight;

        ClanLineageCanvas view = host.AddComponent<ClanLineageCanvas>();
        view._host = host.transform as RectTransform;
        view._hostWidth = pWidth;
        view._gutterWidth = pWidth >= 520f ? GutterWide : GutterNarrow;
        view._openActor = pOpenActor;
        view._windowButton = pWindowButton;

        // 先布工具区拿到真实高度（宽屏 2 行 ~76px，720×1280 竖屏自动折行不裁切），再按剩余空间定视口。
        view._chromeHeight = view.BuildChrome(host.transform, pWidth, pWindowButton);
        view._legendHeight = pWidth >= 520f ? LegendHeight : 0f;
        float topGap = 4f;
        float bottomGap = view._legendHeight > 0f ? 4f : 2f;
        float viewportHeight = Mathf.Max(140f,
            pTotalHeight - view._chromeHeight - topGap - view._legendHeight - StatusHeight - bottomGap);
        if (UiMobile.Touch) viewportHeight = Mathf.Max(120f, viewportHeight - 48f);
        if (!pFitTotal)
        {
            float needed = view._chromeHeight + topGap + viewportHeight + bottomGap + view._legendHeight + StatusHeight;
            Place(view._host, 0f, 0f, pWidth, needed);
            element.preferredHeight = needed;
            element.minHeight = needed;
        }

        // L-1 凿深内凹石槽画布底
        float viewportY = view._chromeHeight + topGap;
        GameObject viewport = Box("cn_lineage_viewport", host.transform, pWidth, viewportHeight);
        Place(viewport.transform as RectTransform, 0f, viewportY, pWidth, viewportHeight);
        Image background = viewport.AddComponent<Image>();
        background.sprite = UiChrome.RecessWell(false);
        background.type = Image.Type.Sliced;
        background.color = Color.white;
        background.raycastTarget = true;
        viewport.AddComponent<RectMask2D>();

        view._viewport = viewport.transform as RectTransform;
        view._geometryHost = Box("cn_lineage_geometry", viewport.transform, pWidth, viewportHeight).transform;
        view._traceHost = Box("cn_lineage_trace", viewport.transform, pWidth, viewportHeight).transform;
        view._nodeHost = Box("cn_lineage_nodes", viewport.transform, pWidth, viewportHeight).transform;
        // 左侧固定世代标尺：置在 _nodeHost 之后始终浮在卡片与连线上层，raycastTarget=false 不拦拖动/缩放手势。
        view._gutter = BuildGutter(viewport.transform, view._gutterWidth, viewportHeight);

        float footerY = viewportY + viewportHeight + 2f;
        if (view._legendHeight > 0f)
        {
            view.BuildLegend(host.transform, pWidth, footerY);
            footerY += view._legendHeight + 2f;
        }
        view.BuildStatusBar(host.transform, pWidth, footerY);
        if (UiMobile.Touch)
        {
            float actionY = footerY + StatusHeight + 3f;
            float actionWidth = Mathf.Max(104f, Mathf.Min(132f, (pWidth - 38f) * 0.5f));
            view._touchProfile = UiToolbar.CompactButton(host.transform, "cn_touch_person",
                UiKit.Localize("cn_mobile_view_person", "查看人物"), 12f, actionY,
                view.OpenSelectedPerson, UiToolbar.ButtonTone.Gold, actionWidth, UiPalette.TouchActionHeight);
            view._touchFocus = UiToolbar.CompactButton(host.transform, "cn_touch_focus",
                UiKit.Localize("cn_mobile_focus_person", "以此人为中心"), 20f + actionWidth, actionY,
                () => { if (view._view.selected >= 0L) view.FocusOn(view._view.selected); },
                UiToolbar.ButtonTone.Stone, actionWidth, UiPalette.TouchActionHeight);
            float totalHeight = actionY + UiPalette.TouchActionHeight + 5f;
            Place(view._host, 0f, 0f, pWidth, totalHeight);
            element.preferredHeight = totalHeight;
            element.minHeight = totalHeight;
        }
        UiMobile.PrepareControls(host.transform);
        return view;
    }

    /// <summary>只重排工具与视口。图、折叠、焦点、筛选、搜索结果和缩放保持原状态。</summary>
    internal void Reflow(float width, float height)
    {
        if (_viewport == null || (Mathf.Abs(_hostWidth - width) < 0.5f &&
            Mathf.Abs(_host.rect.height - height) < 0.5f)) return;
        Vector2 oldCenter = VisualCenter();
        string search = _search == null ? string.Empty : _search.text;
        string result = _resultLabel == null ? string.Empty : _resultLabel.text;
        string details = _details == null ? string.Empty : _details.text;
        // 只替换宽度相关的控件，节点与关系图仍由当前实例持有。
        foreach (string name in new[] { "cn_lineage_toolbar", "cn_lineage_legend", "cn_lineage_status" })
        {
            Transform old = _host.Find(name);
            if (old == null) continue;
            old.gameObject.SetActive(false);
            old.SetParent(null, false);
            Destroy(old.gameObject);
        }
        _resultLabel = null;
        _hostWidth = width;
        _gutterWidth = width >= 520f ? GutterWide : GutterNarrow;
        _chromeHeight = BuildChrome(_host, width, _windowButton);
        _search.SetTextWithoutNotify(search);
        _resultLabel.text = result;
        _legendHeight = width >= 520f ? LegendHeight : 0f;
        float bottomGap = _legendHeight > 0f ? 4f : 2f;
        float touchHeight = _touchProfile == null ? 0f : UiPalette.TouchActionHeight + 8f;
        float viewportHeight = Mathf.Max(120f, height - _chromeHeight - 4f - _legendHeight -
            StatusHeight - bottomGap - touchHeight);
        float viewportY = _chromeHeight + 4f;
        Place(_host, 0f, 0f, width, height);
        LayoutElement element = _host.GetComponent<LayoutElement>();
        element.preferredHeight = height;
        element.minHeight = height;
        Place(_viewport, 0f, viewportY, width, viewportHeight);
        Place(_geometryHost as RectTransform, 0f, 0f, width, viewportHeight);
        Place(_traceHost as RectTransform, 0f, 0f, width, viewportHeight);
        Place(_nodeHost as RectTransform, 0f, 0f, width, viewportHeight);
        Transform oldGutter = _viewport.Find("cn_lineage_gutter");
        if (oldGutter != null)
        {
            oldGutter.gameObject.SetActive(false);
            oldGutter.SetParent(null, false);
            Destroy(oldGutter.gameObject);
        }
        _gutter = BuildGutter(_viewport, _gutterWidth, viewportHeight);
        _layerTicks.Clear();
        float footerY = viewportY + viewportHeight + 2f;
        if (_legendHeight > 0f)
        {
            BuildLegend(_host, width, footerY);
            footerY += _legendHeight + 2f;
        }
        BuildStatusBar(_host, width, footerY);
        _details.text = details;
        if (_touchProfile != null)
        {
            float actionWidth = Mathf.Min(132f, (width - 38f) * 0.5f);
            _touchProfile.Resize(actionWidth, UiPalette.TouchActionHeight);
            _touchFocus.Resize(actionWidth, UiPalette.TouchActionHeight);
            _touchProfile.SetPosition(12f, footerY + StatusHeight + 3f);
            _touchFocus.SetPosition(20f + actionWidth, footerY + StatusHeight + 3f);
        }
        _view.pan += VisualCenter() - oldCenter;
        UpdateScopeLabel();
        UpdateFocusLabel();
        UpdateCountLabel();
        StyleToggles();
        UiMobile.PrepareControls(_host);
        _dirty = true;
    }

    /// <summary>视口左缘固定世代标尺栏（暗透石底 + 右侧 2px 阴刻石缝，锚满整列高度且不拦截手势）。</summary>
    private static RectTransform BuildGutter(Transform pViewport, float pWidth, float pHeight)
    {
        GameObject gutterGo = Box("cn_lineage_gutter", pViewport, pWidth, pHeight);
        RectTransform rect = gutterGo.transform as RectTransform;
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = new Vector2(pWidth, 0f);

        Image bg = gutterGo.AddComponent<Image>();
        bg.color = new Color32(0x12, 0x14, 0x0F, 214);
        bg.raycastTarget = false;

        AddStretchVLine(rect, "cn_gutter_seam_dark", -2f, -1f, UiPalette.EdgeDark);
        AddStretchVLine(rect, "cn_gutter_seam_lit", -1f, 0f, UiPalette.LipRecessBottom);
        return rect;
    }

    private static void AddStretchVLine(Transform pParent, string pName, float pLeftOffset, float pRightOffset, Color pColor)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);
        RectTransform rect = go.transform as RectTransform;
        rect.anchorMin = new Vector2(1f, 0f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 0.5f);
        rect.offsetMin = new Vector2(pLeftOffset, 0f);
        rect.offsetMax = new Vector2(pRightOffset, 0f);
        Image img = go.GetComponent<Image>();
        img.color = pColor;
        img.raycastTarget = false;
    }

    /// <summary>视口下方独立图例条（UI 3.4 深凹石槽 + 10 项语义色标）。</summary>
    private void BuildLegend(Transform pHost, float pWidth, float pY)
    {
        GameObject strip = Box("cn_lineage_legend", pHost, pWidth, LegendHeight);
        Place(strip.transform as RectTransform, 0f, pY, pWidth, LegendHeight);
        Image background = strip.AddComponent<Image>();
        background.color = UiPalette.SlabDeep;
        background.raycastTarget = false;
        UiKit.Hairline(strip.transform, 0f, 0f, pWidth, UiPalette.EdgeDark);

        Color[] colors =
        {
            ClanTierColor.Home, ClanTierColor.Royal, ClanTierColor.Major, ClanTierColor.Minor,
            new Color(0.55f, 0.45f, 0.2f, 0.9f),
            UiPalette.Gold, UiPalette.IdentityChief, UiPalette.IdentityActing, UiPalette.IdentityLord,
            UiPalette.Adopted
        };
        string[] labels =
        {
            UiKit.Localize("cn_lineage_legend_home", "本宗"), UiKit.Localize("cn_lineage_legend_royal", "君统"),
            UiKit.Localize("cn_lineage_legend_major", "大宗"), UiKit.Localize("cn_lineage_legend_minor", "小宗"),
            UiKit.Localize("cn_lineage_legend_fold", "折叠"),
            UiKit.Localize("cn_lineage_legend_king", "国君"), UiKit.Localize("cn_lineage_legend_chief", "宗子"),
            UiKit.Localize("cn_lineage_legend_acting", "摄理"), UiKit.Localize("cn_lineage_legend_lord", "太守／都尉"),
            UiKit.Localize("cn_lineage_legend_adopted", "入继")
        };

        const int fontSize = 10;
        const float textH = 16f;
        float x = 10f;
        for (int i = 0; i < colors.Length; i++)
        {
            if (i == 5)
            {
                UiKit.VLine(strip.transform, x, 5f, 12f, UiPalette.LipRecessBottom);
                x += 10f;
            }
            float labelW = Mathf.Ceil(UiTextFit.Estimate(labels[i], fontSize)) + 4f;
            if (x + 11f + labelW > pWidth - 8f) break;

            GameObject swatch = Box("cn_lineage_legend_dot", strip.transform, 7f, 7f);
            Place(swatch.transform as RectTransform, x, (LegendHeight - 7f) * 0.5f, 7f, 7f);
            Image dot = swatch.AddComponent<Image>();
            dot.color = colors[i];
            dot.raycastTarget = false;

            Text label = UiKit.TextAt(strip.transform, labels[i], fontSize, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, x + 10f, (LegendHeight - textH) * 0.5f, labelW, textH, UiFontRole.Body);
            label.supportRichText = false;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            x += 10f + labelW + 10f;
        }
    }

    /// <summary>底部状态栏：左示手势/选中摘要，右示三套人口口径（悬停读完整口径解释）。</summary>
    private static string GestureHint()
    {
        return UiMobile.Touch
            ? UiKit.Localize("cn_mobile_lineage_gestures", "拖动平移 · 双指缩放 · 点选人物后使用下方按钮")
            : UiKit.Localize("cn_lineage_gestures", "拖动画布平移 · 滚轮/双指缩放 · 单击换焦点 · 双击查看");
    }

    private void BuildStatusBar(Transform pHost, float pWidth, float pY)
    {
        GameObject bar = Box("cn_lineage_status", pHost, pWidth, StatusHeight);
        Place(bar.transform as RectTransform, 0f, pY, pWidth, StatusHeight);
        Image bg = bar.AddComponent<Image>();
        bg.color = UiPalette.SlabBase;
        bg.raycastTarget = false;
        UiKit.Hairline(bar.transform, 0f, 0f, pWidth, UiPalette.LipTop);

        float countW = pWidth >= 820f ? 350f : (pWidth >= 560f ? 220f : 165f);
        float detailW = Mathf.Max(80f, pWidth - countW - 24f);

        _details = UiKit.TextAt(bar.transform,
            GestureHint(),
            11, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted, 10f, 4f, detailW, 18f, UiFontRole.Body);
        _details.supportRichText = false;
        _details.raycastTarget = false;
        _details.horizontalOverflow = HorizontalWrapMode.Wrap;
        _details.verticalOverflow = VerticalWrapMode.Truncate;

        _countLabel = UiKit.TextAt(bar.transform, string.Empty, 11, TextAnchor.MiddleRight,
            UiPalette.SlabGold, pWidth - countW - 10f, 4f, countW, 18f, UiFontRole.Body);
        _countLabel.supportRichText = false;
        _countLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        _countLabel.verticalOverflow = VerticalWrapMode.Truncate;
        // 只开这一格 raycastTarget，悬停/点按可读三套人口口径与世次说明。
        _countLabel.raycastTarget = true;
    }

    /// <summary>
    /// UI 3.4 紧凑 L-1 凹槽工具带（与样稿 1:1 对齐）：
    /// 行 1 左组：L-2 搜索框 + 搜索 ｜ 返回 · 回始祖 · 现任宗子 · 定位所选（命中读数落中间弹力空档，空态不撑开间距）；
    /// 行 1 右组（贴右对齐）：单个 L-2 .scope-pill 胶囊（上代 − + 上 N / 下 M 下代 − +）｜ − · + · ○ 全图；
    /// 行 2 左组：单个 L-2 深凹分段槽 .s-seg（显示外系 · 只看此支 · 显贵 · 配偶 · 兄弟姐妹）+ 按需显隐的显贵读数；
    /// 行 2 右端：单行右对齐焦点摘要；窄屏自动温和折行不裁切。
    /// </summary>
    private float BuildChrome(Transform pHost, float pWidth, bool pWindowButton)
    {
        const float padX = 12f;
        const float topPad = 6f;
        const float bottomPad = 8f;
        const float rowH = 28f;
        const float btnH = 26f;
        const float btnOffY = (rowH - btnH) * 0.5f;
        const float rowGap = 6f;
        const int btnFont = 11;

        RectTransform bar = UiToolbar.CreateBar(pHost, 0f, 0f, pWidth, ChromeHeight, "cn_lineage_toolbar");
        float maxRight = pWidth - padX;
        float cursorX = padX;
        float cursorY = topPad;

        // 1. 行 1 左组：搜索框 + 搜索 ｜ 返回 / 回始祖 / 现任宗子 / 定位所选
        float inputW = pWidth >= 900f ? 156f : (pWidth >= 560f ? 132f : 112f);
        GameObject input = Box("cn_lineage_search", bar, inputW, btnH);
        Place(input.transform as RectTransform, cursorX, cursorY + btnOffY, inputW, btnH);
        Image inputBg = input.AddComponent<Image>();
        inputBg.sprite = UiChrome.RecessWell(true);
        inputBg.type = Image.Type.Sliced;
        inputBg.color = Color.white;
        _search = input.AddComponent<InputField>();
        input.AddComponent<RectMask2D>();

        Text inputText = UiKit.TextAt(input.transform, string.Empty, 11, TextAnchor.MiddleLeft,
            UiPalette.SlabInk, 7f, 4f, inputW - 14f, 18f, UiFontRole.Body);
        inputText.supportRichText = false;
        inputText.horizontalOverflow = HorizontalWrapMode.Overflow;
        _search.textComponent = inputText;

        Text placeholder = UiKit.TextAt(input.transform, UiKit.Localize("cn_lineage_search_hint", "已记录人物姓名 / ID"),
            11, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, 7f, 4f, inputW - 14f, 18f, UiFontRole.Body);
        placeholder.supportRichText = false;
        _search.placeholder = placeholder;
        _search.targetGraphic = inputBg;
        _search.onEndEdit.AddListener(delegate { Search(false); });

        cursorX += inputW + 5f;
        UiToolbar.StoneButton searchBtn = UiToolbar.CompactButton(bar, "cn_lin_search_btn",
            UiKit.Localize("cn_lineage_search", "搜索"), cursorX, cursorY + btnOffY,
            delegate { Search(false); }, UiToolbar.ButtonTone.Stone, 0f, btnH, btnFont);
        cursorX += searchBtn.width + 6f;

        UiToolbar.StoneButton backBtn = UiToolbar.CompactButton(bar, "cn_lin_back",
            UiKit.Localize("cn_lineage_back", "返回"), 0f, 0f, Back, UiToolbar.ButtonTone.Stone, 0f, btnH, btnFont);
        UiToolbar.StoneButton founderBtn = UiToolbar.CompactButton(bar, "cn_lin_founder",
            UiKit.Localize("cn_lineage_founder", "回始祖"), 0f, 0f,
            delegate { if (_graph != null) Locate(_graph.founderId); }, UiToolbar.ButtonTone.Stone, 0f, btnH, btnFont);
        UiToolbar.StoneButton chiefBtn = UiToolbar.CompactButton(bar, "cn_lin_chief",
            UiKit.Localize("cn_lineage_locate_chief", "现任宗子"), 0f, 0f, LocateChief, UiToolbar.ButtonTone.Stone, 0f, btnH, btnFont);
        UiToolbar.StoneButton locateBtn = UiToolbar.CompactButton(bar, "cn_lin_locate",
            UiKit.Localize("cn_lineage_locate_selected", "定位所选"), 0f, 0f, LocateSelected, UiToolbar.ButtonTone.Stone, 0f, btnH, btnFont);

        float navW = backBtn.width + 4f + founderBtn.width + 4f + chiefBtn.width + 4f + locateBtn.width;
        if (cursorX + 8f + navW > maxRight)
        {
            cursorX = padX;
            cursorY += rowH + rowGap;
        }
        else
        {
            UiToolbar.Separator(bar, cursorX, cursorY + 5f, 18f);
            cursorX += 8f;
        }
        backBtn.SetPosition(cursorX, cursorY + btnOffY); cursorX += backBtn.width + 4f;
        founderBtn.SetPosition(cursorX, cursorY + btnOffY); cursorX += founderBtn.width + 4f;
        chiefBtn.SetPosition(cursorX, cursorY + btnOffY); cursorX += chiefBtn.width + 4f;
        locateBtn.SetPosition(cursorX, cursorY + btnOffY); cursorX += locateBtn.width;
        float leftEndX = cursorX;
        float leftRowY = cursorY;

        // 2. 行 1 右组：单个 L-2 深凹 .scope-pill 胶囊（上代 [−][+] 上 N / 下 M 下代 [−][+]）｜ [−] [+] [○ 全图]
        RectTransform scopePill = BuildScopePill(bar, rowH);
        float scopePillW = scopePill.sizeDelta.x;

        _overviewText = UiKit.Localize("cn_lineage_fit", "全图");
        float ovW = UiToolbar.MeasureButtonWidth("● " + _overviewText, btnFont);
        UiToolbar.StoneButton zoomOutBtn = UiToolbar.CompactButton(bar, "cn_lin_zoom_out", "−", 0f, 0f,
            delegate { ZoomAt(VisualCenter(), _view.zoom / 1.25f); }, UiToolbar.ButtonTone.Stone, btnH, btnH, 13);
        UiToolbar.StoneButton zoomInBtn = UiToolbar.CompactButton(bar, "cn_lin_zoom_in", "+", 0f, 0f,
            delegate { ZoomAt(VisualCenter(), _view.zoom * 1.25f); }, UiToolbar.ButtonTone.Stone, btnH, btnH, 13);
        _overviewButton = UiToolbar.CompactButton(bar, "cn_lineage_overview", "○ " + _overviewText, 0f, 0f,
            OverviewToggle, UiToolbar.ButtonTone.Stone, ovW, btnH, btnFont);

        float zoomW = zoomOutBtn.width + 3f + zoomInBtn.width + 4f + _overviewButton.width;
        float rightGroupW = scopePillW + 14f + zoomW;

        if (leftEndX + 12f + rightGroupW <= maxRight)
        {
            // 宽屏：右组贴右对齐，搜索命中读数置在左右两组中间的弹力空档，空态无废空。
            float rightX = maxRight - rightGroupW;
            float resX = leftEndX + 8f;
            float resW = Mathf.Max(0f, rightX - resX - 8f);
            _resultLabel = UiKit.TextAt(bar, string.Empty, 10, TextAnchor.MiddleLeft,
                UiPalette.SlabGold, resX, leftRowY + 5f, Mathf.Max(20f, resW), 18f, UiFontRole.Body);
            if (resW < 40f) _resultLabel.gameObject.SetActive(false);

            Place(scopePill, rightX, cursorY, scopePillW, rowH);
            float zx = rightX + scopePillW + 6f;
            UiToolbar.Separator(bar, zx, cursorY + 5f, 18f);
            zx += 8f;
            zoomOutBtn.SetPosition(zx, cursorY + btnOffY); zx += zoomOutBtn.width + 3f;
            zoomInBtn.SetPosition(zx, cursorY + btnOffY); zx += zoomInBtn.width + 4f;
            _overviewButton.SetPosition(zx, cursorY + btnOffY);
        }
        else
        {
            // 窄屏：左组尾部余宽够就放命中读数，否则并到折行，再排胶囊与缩放组。
            float tailResW = maxRight - leftEndX - 8f;
            if (tailResW >= 80f)
            {
                _resultLabel = UiKit.TextAt(bar, string.Empty, 10, TextAnchor.MiddleLeft,
                    UiPalette.SlabGold, leftEndX + 8f, leftRowY + 5f, tailResW, 18f, UiFontRole.Body);
            }
            cursorX = padX;
            cursorY += rowH + rowGap;
            Place(scopePill, cursorX, cursorY, scopePillW, rowH);
            cursorX += scopePillW;

            if (cursorX + 14f + zoomW <= maxRight)
            {
                UiToolbar.Separator(bar, cursorX + 6f, cursorY + 5f, 18f);
                cursorX += 14f;
            }
            else
            {
                cursorX = padX;
                cursorY += rowH + rowGap;
            }
            zoomOutBtn.SetPosition(cursorX, cursorY + btnOffY); cursorX += zoomOutBtn.width + 3f;
            zoomInBtn.SetPosition(cursorX, cursorY + btnOffY); cursorX += zoomInBtn.width + 4f;
            _overviewButton.SetPosition(cursorX, cursorY + btnOffY); cursorX += _overviewButton.width;

            if (_resultLabel == null)
            {
                float rem = maxRight - cursorX - 8f;
                if (rem >= 72f)
                {
                    _resultLabel = UiKit.TextAt(bar, string.Empty, 10, TextAnchor.MiddleLeft,
                        UiPalette.SlabGold, cursorX + 8f, cursorY + 5f, rem, 18f, UiFontRole.Body);
                }
                else
                {
                    cursorY += rowH + 4f;
                    _resultLabel = UiKit.TextAt(bar, string.Empty, 10, TextAnchor.MiddleLeft,
                        UiPalette.SlabGold, padX, cursorY, Mathf.Max(80f, pWidth - padX * 2f), 18f, UiFontRole.Body);
                }
            }
        }
        _resultLabel.supportRichText = false;
        _resultLabel.raycastTarget = false;
        _resultLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        _resultLabel.verticalOverflow = VerticalWrapMode.Truncate;

        // -------------------------------- 换行进入第 2 行：单个 L-2 凹槽五开关 + 显贵读数 + 单行焦点摘要
        cursorX = padX;
        cursorY += rowH + rowGap;

        _agnaticText = UiKit.Localize("cn_lineage_agnatic", "显示外系");
        _branchText = UiKit.Localize("cn_lineage_branch", "只看此支");
        _notablesText = UiKit.Localize("cn_lineage_notables", "显贵");
        _spouseText = UiKit.Localize("cn_kin_spouse", "配偶");
        _siblingText = UiKit.Localize("cn_lineage_siblings", "兄弟姐妹");

        string[] segTexts = { _agnaticText, _branchText, _notablesText, _spouseText, _siblingText };
        string[] segNames = { "cn_lineage_agnatic", "cn_lineage_branch", "cn_lineage_notables", "cn_lineage_spouses", "cn_lineage_siblings" };
        UnityEngine.Events.UnityAction[] segActions = { ToggleAgnatic, ToggleBranch, ToggleNotables, ToggleSpouses, ToggleSiblings };

        const float trackPad = 2f;
        const float segGap = 2f;
        const float segItemH = 24f;
        float[] segWidths = new float[segTexts.Length];
        float allSegW = trackPad * 2f;
        for (int i = 0; i < segTexts.Length; i++)
        {
            segWidths[i] = Mathf.Ceil(UiTextFit.Estimate("● " + segTexts[i], btnFont)) + 16f;
            allSegW += segWidths[i] + (i > 0 ? segGap : 0f);
        }

        SegToggle[] builtToggles = new SegToggle[segTexts.Length];
        float availRow2W = maxRight - padX;
        if (allSegW <= availRow2W)
        {
            RectTransform track = CreateToggleTrack(bar, "cn_lin_toggle_track", cursorX, cursorY, allSegW, rowH);
            float tx = trackPad;
            for (int i = 0; i < segTexts.Length; i++)
            {
                builtToggles[i] = MakeSegToggle(track, segNames[i], segTexts[i], tx, trackPad, segWidths[i], segItemH, btnFont, segActions[i]);
                tx += segWidths[i] + segGap;
            }
            cursorX += allSegW + 8f;
        }
        else
        {
            // 极窄屏分两条凹槽轨道，不挤破右缘。
            int split = 3;
            float w1 = trackPad * 2f + segWidths[0] + segGap + segWidths[1] + segGap + segWidths[2];
            RectTransform t1 = CreateToggleTrack(bar, "cn_lin_toggle_track_1", padX, cursorY, w1, rowH);
            float tx = trackPad;
            for (int i = 0; i < split; i++)
            {
                builtToggles[i] = MakeSegToggle(t1, segNames[i], segTexts[i], tx, trackPad, segWidths[i], segItemH, btnFont, segActions[i]);
                tx += segWidths[i] + segGap;
            }
            cursorY += rowH + rowGap;
            float w2 = trackPad * 2f + segWidths[3] + segGap + segWidths[4];
            RectTransform t2 = CreateToggleTrack(bar, "cn_lin_toggle_track_2", padX, cursorY, w2, rowH);
            tx = trackPad;
            for (int i = split; i < segTexts.Length; i++)
            {
                builtToggles[i] = MakeSegToggle(t2, segNames[i], segTexts[i], tx, trackPad, segWidths[i], segItemH, btnFont, segActions[i]);
                tx += segWidths[i] + segGap;
            }
            cursorX = padX + w2 + 8f;
        }

        _agnaticButton = builtToggles[0];
        _branchButton = builtToggles[1];
        _notablesButton = builtToggles[2];
        _spouseButton = builtToggles[3];
        _siblingButton = builtToggles[4];

        UiRowTip.Attach(_notablesButton.button.gameObject, _notablesText,
            UiKit.Localize("cn_lineage_notables_hint", "仅筛当前视野已记录的国君、宗子、摄理、太守、都尉（含亡者）；保留连接祖先与焦点，不代表完整任职史。"));

        if (pWindowButton)
        {
            UiToolbar.StoneButton largeBtn = UiToolbar.CompactButton(bar, "cn_lineage_large",
                UiKit.Localize("cn_lineage_large", "放大"), 0f, 0f,
                delegate { if (_openWindow != null) _openWindow(); }, UiToolbar.ButtonTone.Gold, 0f, btnH, btnFont);
            if (cursorX + largeBtn.width > maxRight)
            {
                cursorX = padX;
                cursorY += rowH + rowGap;
            }
            largeBtn.SetPosition(cursorX, cursorY + btnOffY);
            cursorX += largeBtn.width + 6f;
        }

        // 显贵读数徽标（L-2 深凹暖金徽标，未开显贵时隐藏不占视觉）
        const float notableW = 128f;
        float notableX = cursorX;
        float notableY = cursorY;
        if (notableX + notableW > maxRight)
        {
            notableX = padX;
            notableY = cursorY + rowH + rowGap;
            cursorY = notableY;
            cursorX = padX;
        }
        GameObject pillGo = Box("cn_lin_notables_pill", bar, notableW, 22f);
        Place(pillGo.transform as RectTransform, notableX, notableY + 3f, notableW, 22f);
        Image pillBg = pillGo.AddComponent<Image>();
        pillBg.color = UiPalette.SlabDeep;
        pillBg.raycastTarget = false;
        UiKit.Hairline(pillGo.transform, 0f, 0f, notableW, UiPalette.BronzeDim);
        UiKit.Hairline(pillGo.transform, 0f, 21f, notableW, UiPalette.BronzeDim);
        UiKit.VLine(pillGo.transform, 0f, 0f, 22f, UiPalette.BronzeDim);
        UiKit.VLine(pillGo.transform, notableW - 1f, 0f, 22f, UiPalette.BronzeDim);
        _notablesStatus = UiKit.TextAt(pillGo.transform, string.Empty, 10, TextAnchor.MiddleCenter,
            UiPalette.SlabGold, 4f, 2f, notableW - 8f, 18f, UiFontRole.Body);
        _notablesStatus.supportRichText = false;
        _notablesStatus.raycastTarget = false;
        _notablesStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
        _notablesStatus.verticalOverflow = VerticalWrapMode.Truncate;
        _notablesPill = pillGo;
        _notablesPill.SetActive(false);

        // 焦点摘要占第 2 行右侧余量（右对齐单行，窄屏独成一行，确保不与显贵徽标重叠）
        float rootStartX = cursorX + notableW + 8f;
        float remainW = maxRight - rootStartX;
        if (remainW < 180f)
        {
            cursorY += rowH + 4f;
            float fullW = Mathf.Max(120f, pWidth - padX * 2f);
            _rootLabel = UiKit.TextAt(bar, string.Empty, 11, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, padX, cursorY, fullW, 18f, UiFontRole.Body);
            cursorY += 20f;
        }
        else
        {
            _rootLabel = UiKit.TextAt(bar, string.Empty, 11, TextAnchor.MiddleRight,
                UiPalette.SlabInkMuted, rootStartX, cursorY + 5f, remainW, 18f, UiFontRole.Body);
            cursorY += rowH;
        }
        _rootLabel.supportRichText = false;
        _rootLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        _rootLabel.verticalOverflow = VerticalWrapMode.Truncate;
        _rootLabel.raycastTarget = true;
        BuildRelationshipActions(bar, padX, cursorY + rowGap, maxRight - padX);
        cursorY += rowH + rowGap;

        float finalBarH = cursorY + bottomPad;
        bar.sizeDelta = new Vector2(pWidth, finalBarH);
        return finalBarH;
    }

    /// <summary>行 1 右组的单个 L-2 深凹代际步进胶囊（上代 [−][+] 上 2 / 下 2 下代 [−][+]），1:1 对齐样稿 .scope-pill。</summary>
    private RectTransform BuildScopePill(Transform pBar, float pHeight)
    {
        const float padX = 6f;
        const float gap = 3f;
        const float sqSize = 24f;
        const float sqY = 2f;
        const int sqFont = 12;
        const float labelW = 26f;
        const float readoutW = 60f;

        GameObject pill = Box("cn_lin_scope_pill", pBar, 240f, pHeight);
        Image bg = pill.AddComponent<Image>();
        bg.sprite = UiChrome.RecessWell(true);
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;
        bg.raycastTarget = false;

        float x = padX;
        Text upLbl = UiKit.TextAt(pill.transform, UiKit.Localize("cn_lineage_scope_up", "上代"),
            11, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted, x, 5f, labelW, 18f, UiFontRole.Body);
        upLbl.supportRichText = false;
        upLbl.raycastTarget = false;
        x += labelW + gap;

        UiToolbar.CompactButton(pill.transform, "cn_lin_up_m", "−", x, sqY,
            delegate { Expand(-1, 0); }, UiToolbar.ButtonTone.Stone, sqSize, sqSize, sqFont);
        x += sqSize + gap;
        UiToolbar.CompactButton(pill.transform, "cn_lin_up_p", "+", x, sqY,
            delegate { Expand(1, 0); }, UiToolbar.ButtonTone.Stone, sqSize, sqSize, sqFont);
        x += sqSize + 4f;

        _scopeLabel = UiKit.TextAt(pill.transform, string.Empty, 11, TextAnchor.MiddleCenter,
            UiPalette.SlabGold, x, 5f, readoutW, 18f, UiFontRole.Body);
        _scopeLabel.supportRichText = false;
        _scopeLabel.raycastTarget = false;
        UpdateScopeLabel();
        x += readoutW + 4f;

        Text dnLbl = UiKit.TextAt(pill.transform, UiKit.Localize("cn_lineage_scope_down", "下代"),
            11, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted, x, 5f, labelW, 18f, UiFontRole.Body);
        dnLbl.supportRichText = false;
        dnLbl.raycastTarget = false;
        x += labelW + gap;

        UiToolbar.CompactButton(pill.transform, "cn_lin_dn_m", "−", x, sqY,
            delegate { Expand(0, -1); }, UiToolbar.ButtonTone.Stone, sqSize, sqSize, sqFont);
        x += sqSize + gap;
        UiToolbar.CompactButton(pill.transform, "cn_lin_dn_p", "+", x, sqY,
            delegate { Expand(0, 1); }, UiToolbar.ButtonTone.Stone, sqSize, sqSize, sqFont);
        x += sqSize + padX;

        RectTransform rect = pill.transform as RectTransform;
        rect.sizeDelta = new Vector2(x, pHeight);
        return rect;
    }

    private static RectTransform CreateToggleTrack(Transform pParent, string pName, float pX, float pY, float pW, float pH)
    {
        GameObject go = Box(pName, pParent, pW, pH);
        Place(go.transform as RectTransform, pX, pY, pW, pH);
        Image img = go.AddComponent<Image>();
        img.sprite = UiChrome.RecessWell(true);
        img.type = Image.Type.Sliced;
        img.color = Color.white;
        img.raycastTarget = false;
        return go.transform as RectTransform;
    }

    private static SegToggle MakeSegToggle(Transform pParent, string pName, string pBaseText,
                                           float pX, float pY, float pWidth, float pHeight,
                                           int pFontSize, UnityEngine.Events.UnityAction pOnClick)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(pParent, false);
        RectTransform rect = go.transform as RectTransform;
        Place(rect, pX, pY, pWidth, pHeight);

        Image bg = go.GetComponent<Image>();
        bg.color = UiPalette.Transparent;

        Button btn = go.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.ColorTint;
        btn.colors = UiPalette.StoneTint();
        if (pOnClick != null) btn.onClick.AddListener(pOnClick);

        Image lip = UiKit.Hairline(go.transform, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.BronzeHi);
        lip.enabled = false;

        float textH = Mathf.Max(pHeight - 4f, Mathf.Ceil(pFontSize * 1.42f));
        Text lbl = UiKit.TextAt(go.transform, "○ " + (pBaseText ?? string.Empty), pFontSize, TextAnchor.MiddleCenter,
            UiPalette.SlabInkFaint, 4f, (pHeight - textH) * 0.5f, Mathf.Max(4f, pWidth - 8f), textH, UiFontRole.Body);
        lbl.supportRichText = false;
        lbl.raycastTarget = false;
        lbl.horizontalOverflow = HorizontalWrapMode.Overflow;

        return new SegToggle
        {
            rect = rect,
            button = btn,
            bg = bg,
            topLip = lip,
            label = lbl,
            width = pWidth
        };
    }

    /// <summary>
    /// 开族谱。pPersonal 为真时是人物面板「家谱」的预设视图：本人居焦点，
    /// 默认并进同胞与配偶；氏族页、历史入口仍传默认值，起手仍是始祖全谱。
    /// </summary>
    internal void Show(Clan pClan, long pFocusId = -1L, bool pPersonal = false)
    {
        // 视图模式相同才算「同一张谱」；从家谱切回氏族谱要复位，不能沿用全血缘与个人焦点。
        // 家谱换人重开时焦点必须跟着换，不能只挪镜头。
        LineageLedger.CaptureClanKin(pClan);
        KinGraph archive = pPersonal ? LineageLedger.Graph : LineageLedger.HouseGraph;
        bool same = pPersonal == _personalView && _clan == pClan && _archive == archive &&
                    (!pPersonal || pFocusId < 0L || pFocusId == _view.focus);
        long founder = pClan == null || pClan.data == null ? -1L : pClan.data.founder_actor_id;

        // 原版氏族记录里的始祖可能早于账本：用氏族自带的姓名与「已故」占位，
        // 让谱仍从确定的始祖往下展开，同时把「始祖身份缺失」标出来。
        KinNode? founderOverride = null;
        bool missing = false;
        if (founder >= 0L && !archive.TryGet(founder, out _))
        {
            founderOverride = new KinNode
            {
                id = founder, name = pClan.data.founder_actor_name ?? string.Empty, alive = false,
                father = -1L, mother = -1L, parent1 = -1L, parent2 = -1L,
                birth = KinNode.UNKNOWN_BIRTH, deathYear = KinNode.UNKNOWN_BIRTH
            };
            missing = true;
        }

        ShowGraph(pClan, archive, founder, founderOverride, missing, pFocusId, same, pPersonal);
    }

    /// <summary>
    /// 按账本快照展开某位始祖的宗谱（本纪 / 家谱的死者入口）。
    ///
    /// 不要求活着的 Clan，也不从氏族名反猜 clanId：始祖由调用方按账本确定；
    /// 图里若已没有这位始祖，就由 pFounderOverride 提供一个只读占位根，
    /// 或者由调用方传 -1 让界面显示「始祖身份缺失」。
    /// </summary>
    internal void ShowSnapshot(KinGraph pArchive, long pFounder, KinNode? pFounderOverride, long pFocusId,
                               bool pPersonal = false, long pRoomClanId = -1L)
    {
        ShowGraph(null, pArchive, pFounder, pFounderOverride, false, pFocusId, false, pPersonal, pRoomClanId);
    }

    private void ShowGraph(Clan pClan, KinGraph pArchive, long pFounder, KinNode? pFounderOverride,
                           bool pMissingFounder, long pWantedFocus, bool pSame, bool pPersonal, long pRoomClanId = -1L)
    {
        ClearClickState();
        _clan = pClan;
        _displayClanId = pClan?.getID() ?? pRoomClanId;
        _personalView = pPersonal;
        _identities = new LineageIdentityIndex(pClan);
        _identityRevision = LineageLedger.HistoryRevision;
        // 已实例化的卡不会因为重开窗口而重新 Bind，这里把身份按新索引刷一遍，免得留着旧描边。
        foreach (KeyValuePair<long, ClanLineageNode> pair in _active)
            pair.Value.SetIdentity(_identities.Resolve(pair.Key, Live(pair.Key)));
        _archive = pArchive ?? LineageLedger.Graph;
        _missingFounder = pMissingFounder;
        // 完整闭包只建一次，父系视图从它派生；换族后 _graph 的指向在下面开关归位之后重算。
        _fullGraph = pFounderOverride.HasValue
            ? ClanLineageGraph.Build(_archive, pFounder, pFounderOverride.Value)
            : ClanLineageGraph.Build(_archive, pFounder);
        _graph = _fullGraph;
        AddAdoptedPlaceholders(pClan);
        ResetRelationshipView();
        _relationshipIndex = KinIndex.For(_archive);

        // 焦点：同一氏族重开保留当前焦点；换族/换入口时用指定焦点，没有就用始祖。
        bool focusValid = _view.focus >= 0L && _graph.nodes.ContainsKey(_view.focus);
        if (!pSame || !focusValid)
        {
            long wanted = pWantedFocus >= 0L && _graph.nodes.ContainsKey(pWantedFocus) ? pWantedFocus : pFounder;
            _view.ResetFocus(wanted >= 0L ? wanted : pWantedFocus);
            UpdateScopeLabel();
        }
        _scope = null;
        if (!pSame)
        {
            // 换族/换入口时归位；人物家谱默认展开同胞与配偶。
            _view.ResetEntry(pPersonal);
            // 父系开关归位到本族法度的起手态：单系族开、双系族关，不继承上一族的临时态。
            // 家谱预设要看本人两侧的血亲与全部子女（女儿的孩子也算），所以固定取全血缘；
            // 氏族谱仍按族法起手，不因家谱入口改变氏族视图的默认口径。
            ResolveRoomLineage(pClan, pRoomClanId, pWantedFocus);
            _view.agnatic = !pPersonal && LineageRuleCore.DefaultAgnaticView(_hasClanLaw, _clanLaw);
            _siblingIds.Clear();
        }
        BuildFounderRooms();
        // 开关归位之后再定视图；同一氏族重开时父系开关照旧生效。
        _graph = ViewOf(_fullGraph);
        if (pRoomClanId >= 0L && !_graph.nodes.ContainsKey(pWantedFocus) && _fullGraph.nodes.ContainsKey(pWantedFocus))
        {
            _view.agnatic = false;
            _graph = _fullGraph;
        }
        // 父系视图里没有焦点这个人（他在女儿那一支上）：退回始祖，否则图会退成全图、焦点却还挂在看不见的人身上。
        if (_view.focus >= 0L && !_graph.nodes.ContainsKey(_view.focus)) _view.focus = pFounder;
        if (_view.single && (_view.branch < 0L || !_graph.nodes.ContainsKey(_view.branch)))
        {
            _view.single = false;
            _view.branch = -1L;
        }
        _searchIds.Clear();
        _names.Clear();
        HashSet<long> ids = new HashSet<long>();
        foreach (KinNode node in _archive.All()) ids.Add(node.id);
        if (pClan != null && pClan.units != null)
            foreach (Actor actor in pClan.units)
                if (actor != null && actor.data != null) ids.Add(actor.data.id);
        if (pClan != null && pClan.data.past_chiefs != null)
            foreach (LeaderEntry chief in pClan.data.past_chiefs)
                if (chief != null) ids.Add(chief.id);
        if (pFounder >= 0L) ids.Add(pFounder);
        _searchIds.AddRange(ids);
        _searchIds.Sort();
        foreach (long id in _graph.nodes.Keys) Name(id);
        ApplyFocus(!pSame, _view.selected);
        if (_graph.rejectedEdgeCount > 0 && _rootLabel != null)
            _rootLabel.text += " · " + UiKit.Localize("cn_lineage_rejected_edges", "已忽略循环亲子边") + " " + _graph.rejectedEdgeCount;
        if (!pSame)
        {
            _search.text = string.Empty;
            _matches.Clear();
            _matchIndex = -1;
            _resultLabel.text = string.Empty;
            // 初始态文案跟默认开关一致：父系开着就说明裁掉了谁，别让玩家以为谱面丢了人。
            _details.text = _view.agnatic
                ? UiKit.Localize("cn_lineage_agnatic_hint", "父系视图：女儿的后代不画，点「显示外系」展开")
                : GestureHint();
        }
        _dirty = true;
    }

    /// <summary>
    /// 当前视图：开关关着就是原图；开着只留从始祖沿父边可达的人与两端都在的人之间边。
    ///
    /// 为什么是「父边可达」而不是「族内有父亲的人」：父边可达是一个连通闭包，能保证留下来的图
    /// 仍然从始祖连下来、不会出现浮空的孤点。女儿本身经父边可达，所以留；她与婿所生的子女
    /// 只经母边可达，所以整支不画——正是「不看始祖女儿们的后代」。
    ///
    /// 节点对象不复制，只筛 id：KinNode 仍指向账本里的同一份，改了不会有两份状态。
    /// </summary>
    private ClanLineageGraph ViewOf(ClanLineageGraph pGraph)
    {
        if (!_view.agnatic || pGraph == null) return pGraph;
        if (ReferenceEquals(pGraph, _fullGraph) && _agnaticGraph != null) return _agnaticGraph;

        Dictionary<long, int> ranks = pGraph.BuildGenerationRanks(DescentLaw.Patrilineal);
        ClanLineageGraph view = new ClanLineageGraph
        {
            founderId = pGraph.founderId,
            rejectedEdgeCount = pGraph.rejectedEdgeCount
        };
        foreach (KeyValuePair<long, KinNode> pair in pGraph.nodes)
            if (ranks.ContainsKey(pair.Key)) view.nodes.Add(pair.Key, pair.Value);
        // 入继占位没有父母边，父系可达闭包里必然被剪掉；他们在册、有确定的昭穆世次，
        // 属于「本族的人」，不能因为谱上连不上就消失（否则父系视图一开就查无此人）。
        foreach (KeyValuePair<long, int> pair in _adoptedLayer)
        {
            KinNode node;
            if (!view.nodes.ContainsKey(pair.Key) && pGraph.nodes.TryGetValue(pair.Key, out node))
                view.nodes.Add(pair.Key, node);
        }
        for (int i = 0; i < pGraph.edges.Count; i++)
        {
            ClanLineageEdge edge = pGraph.edges[i];
            if (ranks.ContainsKey(edge.parentId) && ranks.ContainsKey(edge.childId)) view.edges.Add(edge);
        }
        if (ReferenceEquals(pGraph, _fullGraph)) _agnaticGraph = view;
        return view;
    }

    /// <summary>
    /// 入继者的占位（宪法 6.6 / 8.5.14）：只改族籍、不改 father_id，所以他在本族谱上永远是
    /// 个孤点——既不是始祖的后代闭包成员，也没有第二个人能连到他。这里按入继时写下的
    /// 昭穆世次（DataS.adopted_generation，1 基）把人补进图，层号交给布局的 pLayerHints。
    ///
    /// 只补「图上确实没有」的人：已经落在始祖世系里的人照旧按真实父母边画，
    /// 不给他伪造父母，也不把他从原位挪走。世次缺失（旧档、王位入继前的老记录）就不补。
    /// </summary>
    private void AddAdoptedPlaceholders(Clan pClan)
    {
        _adoptedLayer.Clear();
        if (pClan == null || pClan.units == null || _fullGraph == null) return;

        foreach (Actor actor in pClan.units)
        {
            if (actor == null || actor.data == null) continue;
            long id = actor.data.id;
            int generation;
            actor.data.get(DataS.adopted_generation, out generation, 0);
            if (generation <= 0) continue;
            if (_fullGraph.nodes.ContainsKey(id)) continue;

            KinNode node;
            if (_archive == null || !_archive.TryGet(id, out node))
            {
                // 账本里也没有他：只画卡片需要的几项，父母四槽留 -1（不伪造承嗣关系）。
                node = new KinNode
                {
                    id = id,
                    name = actor.getName(),
                    female = actor.data.sex == ActorSex.Female,
                    alive = actor.isAlive(),
                    birth = KinNode.UNKNOWN_BIRTH,
                    deathYear = KinNode.UNKNOWN_BIRTH
                };
            }
            _fullGraph.nodes[id] = node;
            _adoptedLayer[id] = generation - 1;
        }
    }

    /// <summary>图里有没有确定的始祖；本纪与家谱的快照入口据此提示「始祖身份缺失」。</summary>
    internal bool MissingFounder { get { return _missingFounder; } }

    /// <summary>当前图里的焦点（快照入口用来确认定位成功）。</summary>
    internal long FocusId { get { return _view.focus; } }

    /// <summary>焦点是否真的落在当前视图里。始祖缺失时 _view.focus 可能记着人却画不出来。</summary>
    internal bool HasFocusInGraph
    {
        get { return _view.focus >= 0L && _graph != null && _graph.nodes.ContainsKey(_view.focus); }
    }

    private string Name(long pId)
    {
        string name;
        if (_names.TryGetValue(pId, out name)) return name;
        Actor live = Live(pId);
        if (live != null)
        {
            name = live.getName();
            LineageLedger.Touch(live);
        }
        else
        {
            KinNode node;
            name = _graph != null && _graph.nodes.TryGetValue(pId, out node) ? node.name
                : _archive != null && _archive.TryGet(pId, out node) ? node.name : string.Empty;
            if (string.IsNullOrEmpty(name) && _clan != null && _clan.data.past_chiefs != null)
                foreach (LeaderEntry entry in _clan.data.past_chiefs)
                    if (entry != null && entry.id == pId) { name = entry.name; break; }
        }
        if (string.IsNullOrEmpty(name)) name = UiKit.Localize("cn_lineage_unknown_name", "姓名未记录") + " #" + pId;
        _names[pId] = name;
        return name;
    }

    // 导航或切筛选立即取消延时单击，也不能把下一次点击误作旧节点的双击。
    private void ClearClickState()
    {
        _pendingClickId = -1L;
        _pendingClickTime = 0f;
        _lastClickId = -1L;
        _lastClickTime = 0f;
    }

    private void Search(bool pNext)
    {
        ClearClickState();
        string query = (_search.text ?? string.Empty).Trim();
        if (!pNext || _matches.Count == 0)
        {
            _matches.Clear();
            _matchIndex = -1;
            if (query.Length == 0) { _resultLabel.text = string.Empty; return; }
            // 搜索是用户动作；刷新当前名字，不在 Update 中扫描世界或账本。
            foreach (long id in _searchIds)
            {
                _names.Remove(id);
                string name = Name(id);
                if (name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 || id.ToString() == query)
                    _matches.Add(id);
            }
        }
        if (_matches.Count == 0)
        {
            _resultLabel.text = UiKit.Localize("cn_lineage_no_results", "没有匹配的已记录人物");
            return;
        }
        _matchIndex = (_matchIndex + 1) % _matches.Count;
        long target = _matches[_matchIndex];
        _resultLabel.text = (_matchIndex + 1) + "/" + _matches.Count + " · " + Name(target) + " #" + target;
        Locate(target);
    }

    private void LocateSelected()
    {
        ClearClickState();
        if (_view.selected >= 0L)
        {
            Locate(_view.selected);
            return;
        }
        Actor actor = SelectedUnit.unit;
        if (actor != null && actor.data != null && !actor.isRekt())
        {
            Locate(actor.data.id);
            return;
        }
        _details.text = UiKit.Localize("cn_lineage_select_first", "先搜索人物或选择一名成员");
    }

    private void LocateChief()
    {
        ClearClickState();
        if (_clan == null || _clan.data == null)
        {
            _details.text = UiKit.Localize("cn_lineage_chief_snapshot", "快照无本族现任信息");
            return;
        }
        Actor chief = _clan.getChief();
        if (PatriarchalSystem.IsActingChief(_clan, chief))
        {
            _details.text = UiKit.Localize("cn_lineage_chief_acting", "当前为摄理或待定 · 无可定位的合法宗子");
            return;
        }
        long lawful;
        _clan.data.get(DataS.last_chief_id, out lawful, -1L);
        if (chief == null || chief.isRekt() || chief.data == null || !chief.isAlive() ||
            chief.clan != _clan || lawful <= 0L || lawful != chief.data.id)
        {
            _details.text = UiKit.Localize("cn_lineage_chief_unproven", "当前合法宗子未获证实");
            return;
        }
        Locate(chief.data.id);
    }

    internal bool Locate(long pId)
    {
        ClearClickState();
        if (_graph == null || !_graph.nodes.ContainsKey(pId))
        {
            // 配偶卫星卡不在主图里，但确实画在当前视野中：搜索/定位到它时居中即可。
            if (_spousePositions.TryGetValue(pId, out ClanLineagePosition spousePosition))
            {
                _view.selected = pId;
                CenterOn(spousePosition);
                DescribeSpouse(pId);
                return true;
            }
            _details.text = Name(pId) + " #" + pId + " · " + LocateMissText(pId);
            return false;
        }

        bool folded = false;
        if (_layout == null || !_layout.positions.ContainsKey(pId))
        {
            folded = _scope != null && _scope.Contains(pId);
            // 主动定位到显贵筛掉的人时恢复完整视野；已有的卡片直接定位。
            if (_view.notable && (_scope == null || !_scope.Contains(pId)))
            {
                _view.notable = false;
                ApplyFocus(false);
                folded = _scope != null && _scope.Contains(pId) && !_layout.positions.ContainsKey(pId);
            }
            if (folded) ApplyFocus(false, pId);
            else if (_scope != null && !_scope.Contains(pId)) FocusOn(pId);
        }
        if (_layout == null || !_layout.positions.TryGetValue(pId, out ClanLineagePosition position))
        {
            _details.text = Name(pId) + " #" + pId + " · " +
                UiKit.Localize("cn_lineage_locate_retry", "视野重建中 · 请再定位一次");
            _dirty = true;
            return false;
        }
        _view.selected = pId;
        CenterOn(position);
        Describe(pId);
        if (folded)
            _details.text += " · 已展示此人所在代";
        return true;
    }

    /// <summary>
    /// 搜得到、画不出的原因必须分开写：别族的人不是「本族资料不全」，本族成员缺世系也不是。
    /// 搜索名单收的是全世界账本人物，旧版三处共用一句「未记录与始祖关系」，搜外族时是错的。
    /// </summary>
    private string LocateMissText(long pId)
    {
        // 谱里有这个人，只是被「只看父系」裁掉了：不说清楚会被当成史料缺失。
        if (_view.agnatic && _fullGraph != null && _fullGraph.nodes.ContainsKey(pId))
            return UiKit.Localize("cn_lineage_agnatic_hidden", "谱中有他 · 父系视图不画");
        Actor live = Live(pId);
        HouseAdoptionRecord adoption = LineageLedger.AdoptionOf(pId);
        if (adoption != null && adoption.fromClanId == _displayClanId)
            return CareerHistoryText29.Dated(adoption.year,
                CareerHistoryText29.Adoption(adoption, id => LineageLedger.PersonDisplayName(id, null)));
        if (live != null && live.clan != null && _clan != null && live.clan != _clan)
            return string.Format(UiKit.Localize("cn_lineage_other_clan", "属「{0}」· 不在本谱"), live.clan.name);
        if (live != null && _clan != null && live.clan == _clan)
            return UiKit.Localize("cn_lineage_same_clan_no_line", "本族成员 · 账本无其世系");
        return UiKit.Localize("cn_lineage_relation_missing", "本谱未收此人世系（别族或史料缺失）");
    }

    private void Describe(long pId)
    {
        KinNode node;
        if (!_graph.nodes.TryGetValue(pId, out node)) return;
        string state = NodeState(pId, node);
        _details.text = Name(pId) + " #" + pId + " · " + state + " · " +
            RelationshipSummary(pId).Replace("\n", " · ");
        if (_missingFounder && pId == _graph.founderId)
            _details.text += " · " + UiKit.Localize("cn_lineage_placeholder_note", "仅保留已知 ID / 姓名，未推定父母");
        else if (Live(pId) == null)
            _details.text += " · " + UiKit.Localize("cn_lineage_no_portrait", "无头像快照");
    }

    private string NodeState(long pId, KinNode pNode)
    {
        if (_missingFounder && pId == _graph.founderId)
            return UiKit.Localize("cn_lineage_missing_founder", "始祖·资料缺失");

        string role = HouseRole(pId);
        if (role.Length > 0)
        {
            string generation = _personalView ? string.Empty : GenerationText(pId);
            return generation.Length > 0 ? role + " · " + generation : role;
        }
        // 入继者（宪法 6.6）：谱上没有父母边，世次只能取入继时写下的昭穆位次，
        // 不拿布局层号或生物代深猜——那两样恰是这张图刻意不用的口径。
        if (_adoptedLayer.TryGetValue(pId, out int adopted_layer))
            return UiKit.Localize("cn_lineage_adopted", "入继") + " · " +
                   string.Format(UiKit.Localize("cn_clan_history_generation", "第 {0} 世"), adopted_layer + 1);

        // 称谓在前、身份在后：本人 / 父 / 母 / 嫡长子 / 庶次女 / 二兄 / 旁支。
        // 已故的人一样有称谓——旧版在这里对 Live()==null 提前返回，死者卡片永远只剩「卒年」。
        string term = AddressTerm(pId);
        Actor actor = Live(pId);
        // 摄理只代行宗主权、不是宗子（宪法 6.4.4）：卡片上把称谓直接写成「摄理」，
        // 别让它继续顶着「旁支」「宗子」这类承嗣称谓。
        if (actor != null && actor.clan != null && PatriarchalSystem.IsActingChief(actor.clan, actor))
            term = UiKit.Localize("cn_lineage_acting", "摄理");
        string suffix;
        // 跨族信息另起一行：80 宽的卡片放不下「嫡十二孙 · 跨族 · 寿春苗菱理氏」，
        // 挤成一行会横向溢出、压到左右邻卡（用户 m00337）。上行只留相对称谓。
        bool stacked = false;
        // 死者第三行照样写世数，生卒在第二行（Years）已经有一份，不再重复「卒年」。
        if (actor == null && pNode.alive && pNode.deathYear == KinNode.UNKNOWN_BIRTH)
        {
            suffix = UiKit.Localize("cn_lineage_actor_unavailable", "人物暂不可用");
        }
        // 快照入口没有 live Clan：此时一律按「本谱」处理，不把全族都标成跨族。
        else if (actor != null && _clan != null && actor.clan != null && actor.clan != _clan)
        {
            suffix = UiKit.Localize("cn_lineage_cross_clan", "跨族") + " · " + actor.clan.name;
            stacked = true;
        }
        else
        {
            suffix = GenerationText(pId);
        }

        if (string.IsNullOrEmpty(term)) return suffix;
        if (string.IsNullOrEmpty(suffix)) return term;
        return stacked ? term + "\n" + suffix : term + " · " + suffix;
    }

    private string HouseRole(long id)
    {
        ClanRecord record = LineageLedger.FindClan(_displayClanId);
        if (!_personalView && record != null && record.firstChiefId > 0)
        {
            if (record.founderId == id) return R("cn_lineage_branch_ancestor", "房祖");
            if (record.firstChiefId == id) return R("cn_lineage_branch_first_chief", "首任宗子");
        }
        HouseAdoptionRecord item = LineageLedger.AdoptionOf(id);
        if (item == null) return string.Empty;
        return ReferenceEquals(_archive, LineageLedger.Graph)
            ? R("cn_lineage_out_adoption", "出继") : R("cn_lineage_in_adoption", "入嗣");
    }

    /// <summary>相对焦点的称谓，唯一来源是 KinAddress（与家谱窗、索引同源）。</summary>
    private string AddressTerm(long pId)
    {
        return _addresses != null ? _addresses.Term(pId) : string.Empty;
    }

    /// <summary>
    /// 第三行的世数「第 N 世」。唯一来源是 ClanChiefTable 的法理世次（ClanLineageGraph
    /// 按族法父母边从始祖往下数），不读原版 Actor.generation（那是 max(父,母)+1 的生物
    /// 深度，混入外嫁/入赘世系，会把同一代人排到不同世）。
    ///
    /// 查不到时：族谱入口（有 Clan）逐卡写「外系」或「世代未记录」——图内无法理世次是
    /// 宗法事实（女系/外姓接入），本谱缺族法证据才是「没记」，两者不混写；快照入口
    /// （_clan 为空，本纪/家谱打开的谱）根本没有族法证据，一律不写世数，由状态行统一标，
    /// 免得整屏每张卡重复同一句。两条路都不拿布局层号或 node.generation 猜一个数字。
    /// </summary>
    private string GenerationText(long pId)
    {
        if (_clan == null || _personalView && LineageLedger.IsAdopted(pId)) return string.Empty;

        int rank;
        GenerationLookup state = ClanChiefTable.LookupGeneration(_clan, pId, out rank);
        return state == GenerationLookup.Known
            ? string.Format(UiKit.Localize("cn_clan_history_generation", "第 {0} 世"), rank)
            : ClanChiefTable.GenerationFallbackText(state);
    }


    /// <summary>活着的人以 Actor 为准（可能已被改名/换姓），只剩快照的人用账本里记的性别。</summary>
    private bool Female(long pId, KinNode pNode)
    {
        Actor actor = Live(pId);
        return actor != null ? actor.data.sex == ActorSex.Female : pNode.female;
    }

    /// <summary>
    /// 卡片第二行：生–卒。在世的人卒年写「今」，两头任一未知就写问号——
    /// 账本里未知年是 int.MinValue，直接打出来会变成 -2147483648。
    /// </summary>
    private string Years(long pId, KinNode pNode)
    {
        string start = pNode.birth == KinNode.UNKNOWN_BIRTH ? "?" : pNode.birth.ToString();
        string end = pNode.alive
            ? UiKit.Localize("cn_lineage_now", "今")
            : pNode.deathYear == KinNode.UNKNOWN_BIRTH ? "?" : pNode.deathYear.ToString();
        return start + "–" + end;
    }

    /// <summary>
    /// 悬停享年：只在已故时给一行，在世返回 null 沿用原提示。
    /// 有据（冻结死亡年龄或谱系生卒齐全）写「享年 N」，缺证写「享年不详」——
    /// 不拿当前年减出生年推算，也不把「没记」写成「没过完」。
    /// </summary>
    private string Lifespan(long pId, KinNode pNode)
    {
        if (Live(pId) != null || pNode.alive) return null;
        int age = LineageLedger.RecordedLifespan(pNode);
        return age >= 0
            ? string.Format(UiKit.Localize("cn_lineage_lifespan", "享年 {0}"), age)
            : UiKit.Localize("cn_lineage_lifespan_unknown", "享年不详");
    }

    private void NodeClick(long pId)
    {
        // 拖拽/双指缩放/刚放开的那一下一律不算点击，先过这道门再分流：
        // 双指缩放结束时手指常正落在「…+N」上，放行会让刚摆好的视角当场重排。
        if (_dragging || _pinching || Time.unscaledTime < _suppressClickUntil) return;

        // 「…」不是人：点它把这一层再放出一批，而不是换焦点。
        // 必须先撤掉上一次单击留下的延时焦点，否则 0.28 秒后那一下会把视角拽回焦点，
        // 玩家刚展开、正在看的那片区域当场丢掉。
        if (_collapse != null && _collapse.IsMarker(pId))
        {
            _pendingClickId = -1L;
            ExpandLayer(pId, _collapse.MarkerLayer(pId));
            return;
        }
        bool doubleClick = _lastClickId == pId && Time.unscaledTime - _lastClickTime <= DoubleClickWindow;
        if (UiMobile.Touch)
        {
            _pendingClickId = -1L;
            _view.selected = pId;
            if (IsSpouseId(pId)) DescribeSpouse(pId); else Describe(pId);
            _dirty = true;
            return;
        }
        _lastClickId = pId;
        _lastClickTime = Time.unscaledTime;
        // 配偶是卫星卡，不在主图里：单击只选中看资料，双击才打开人物面板。
        // 不能走普通节点的「单击换焦点」——配偶不是本族谱系节点，换不过去。
        if (IsSpouseId(pId))
        {
            _pendingClickId = -1L;
            _view.selected = pId;
            DescribeSpouse(pId);
            _dirty = true;
            if (doubleClick && _openActor != null && Live(pId) != null) _openActor(pId);
            return;
        }
        if (doubleClick)
        {
            _pendingClickId = -1L;
            _view.selected = pId;
            Describe(pId);
            _dirty = true;
            if (Live(pId) != null && _openActor != null) _openActor(pId);
            return;
        }
        // 单击换焦点会重排布局，节点在手指下会移走；延后一拍执行，双击才打得中同一个人。
        _pendingClickId = pId;
        _pendingClickTime = Time.unscaledTime + ClickDelay;
        _view.selected = pId;
        Describe(pId);
        _dirty = true;
    }

    /// <summary>以某人为中心重建视野；焦点变化才重排，重复点同一人只刷新详情。</summary>
    private void OpenSelectedPerson()
    {
        if (_view.selected < 0L) return;
        if (Live(_view.selected) != null && _openActor != null) _openActor(_view.selected);
        else WorldTip.showNowTop(UiKit.Localize("cn_mobile_person_unavailable", "此人已故或当前不可用，可在谱图中查看记录。"), false);
    }

    internal void FocusOn(long pId)
    {
        ClearClickState();
        if (_graph == null || !_graph.nodes.ContainsKey(pId)) return;
        if (_view.focus == pId && !_view.overview)
        {
            _view.selected = pId;
            Describe(pId);
            _dirty = true;
            return;
        }
        if (_view.focus >= 0L && _view.focus != pId)
        {
            _view.history.Add(_view.focus);
            if (_view.history.Count > 32) _view.history.RemoveAt(0);
        }
        _view.focus = pId;
        _view.selected = pId;
        LeaveOverview();
        // 单支模式跟着焦点走：点了别人，这一支就以他为根重算，
        // 否则新焦点可能落在旧支的视野外，点完只剩一张空图。
        if (_view.single) _view.branch = pId;
        ApplyFocus(false);
        CenterOn(pId);
        Describe(pId);
    }

    private void Back()
    {
        ClearClickState();
        if (_details == null) return;
        if (_view.history.Count == 0)
        {
            _details.text = UiKit.Localize("cn_lineage_back_empty", "没有上一个焦点");
            return;
        }
        long id = -1L;
        while (_view.history.Count > 0)
        {
            long candidate = _view.history[_view.history.Count - 1];
            _view.history.RemoveAt(_view.history.Count - 1);
            if (_graph != null && _graph.nodes.ContainsKey(candidate)) { id = candidate; break; }
        }
        if (id < 0L) { _details.text = UiKit.Localize("cn_lineage_back_empty", "没有上一个焦点"); return; }
        _view.focus = id;
        _view.selected = id;
        LeaveOverview();
        if (_view.single) _view.branch = id;
        ApplyFocus(false);
        CenterOn(id);
        Describe(id);
    }

    private void Expand(int pUp, int pDown)
    {
        ClearClickState();
        if (_graph == null || _view.focus < 0L) return;
        ClanLineageScope localScope = _scope ?? ClanLineageScope.Build(_graph, _view.focus, _view.up, _view.down);
        if (pUp != 0) _view.up = Math.Max(0, localScope.up + pUp);
        if (pDown != 0) _view.down = Math.Max(0, localScope.down + pDown);
        LeaveOverview();
        ApplyFocus(false);
        CenterOn(_view.focus);
    }

    private void UpdateScopeLabel()
    {
        if (_scopeLabel == null) return;
        _scopeLabel.text = _scope == null
            ? UiKit.Localize("cn_lineage_overview", "全图")
            : string.Format(UiKit.Localize("cn_lineage_scope", "上 {0} / 下 {1}"), _scope.up, _scope.down);
    }

    private void OverviewToggle()
    {
        ClearClickState();
        if (_graph == null) return;
        if (_view.overview && _view.room < 0L) LeaveOverview();
        else
        {
            _view.room = -1L;
            if (!_view.overview) _view.localZoom = _view.zoom;
            _view.overview = true;
        }
        ApplyFocus(_view.overview, _view.selected);
        if (!_view.overview && !CenterOn(_view.selected)) CenterOn(_view.focus);
    }

    private void LeaveOverview()
    {
        if (!_view.overview) return;
        _view.overview = false;
        _view.zoom = _view.localZoom;
    }

    /// <summary>按当前焦点重建子图与布局。pFit 为真时缩放到整张子图（预览），否则由调用方居中。</summary>
    private void ApplyFocus(bool pFit, long pRevealId = -1L)
    {
        if (_graph == null) return;
        using var timing = PerfProbe.Measure("LineageCanvas.Layout");
        // 称谓只随焦点变：一次建好索引，卡片逐张查表（死者也有称谓）。
        _addresses = KinAddress.Index(_archive, _view.focus);
        RebuildAllChildren();

        // 入继占位没有父母子女边，以他为焦点只会剩他一个孤点：直接给全图（单击仍可看到他）。
        bool overview = _view.room >= 0L || _view.overview || _view.focus < 0L || !_graph.nodes.ContainsKey(_view.focus) ||
                        _adoptedLayer.ContainsKey(_view.focus);
        ClanLineageScope candidate;
        if (overview)
        {
            candidate = new ClanLineageScope { focusId = _view.focus, up = _view.up, down = _view.down };
            candidate.nodes.UnionWith(_graph.nodes.Keys);
            if (_view.room >= 0L && _view.room != _fullGraph.founderId)
            {
                ClanLineageGraph source = _view.room == _roomFounder ? _graph : _roomGraph;
                candidate.edges.AddRange(source.edges);
                HashSet<long> room = BranchFilter.Descendants(source, _view.room);
                room.Add(_view.room);
                candidate = BranchFilter.Filter(candidate, room);
            }
            else candidate.edges.AddRange(_graph.edges);
        }
        else
        {
            candidate = ClanLineageScope.Build(_graph, _view.focus, _view.up, _view.down);
            // 先并同胞、再收单支；显贵只能在这份已确定的候选视野内筛。
            IncludeSiblings(candidate);
            if (_view.single && _view.branch >= 0L)
                candidate = BranchFilter.Filter(candidate, BranchFilter.Branch(_graph, _view.branch, _graph.founderId));
        }
        _notables = null;
        if (_view.notable)
        {
            HashSet<long> hits = new HashSet<long>();
            foreach (long id in candidate.nodes)
                if (_identities != null && _identities.Resolve(id, Live(id)).Has) hits.Add(id);
            _notables = ClanLineageNotables.Apply(candidate, hits);
            candidate = _notables.scope;
        }
        // 常规与全图/入继共用筛选入口；保留原来全图不折叠、常规视野可展开折叠的行为。
        _scope = overview ? null : candidate;
        UpdateScopeLabel();
        bool cacheOverview = overview && _view.room < 0L && !_view.notable;
        if (!cacheOverview || !_overviewLayouts.TryGetValue(_graph, out _layout))
        {
            _layout = BuildLayout(candidate.nodes, candidate.edges, SiblingBase);
            if (cacheOverview) _overviewLayouts[_graph] = _layout;
        }
        _collapse = overview ? null : ClanLineageCollapse.Apply(_graph, candidate, _layout,
            ClanLineageCollapse.DefaultCap, _view.layers);
        if (_collapse != null && pRevealId >= 0L && !_collapse.nodes.Contains(pRevealId) &&
            _layout.positions.TryGetValue(pRevealId, out ClanLineagePosition hidden))
        {
            int count = 0;
            foreach (ClanLineagePosition position in _layout.positions.Values)
                if (position.layer == hidden.layer) count++;
            _view.layers[hidden.layer] = (count - 1) / ClanLineageCollapse.DefaultCap;
            _collapse = ClanLineageCollapse.Apply(_graph, candidate, _layout,
                ClanLineageCollapse.DefaultCap, _view.layers);
        }
        _edges = _collapse == null ? candidate.edges : _collapse.edges;
        ICollection<long> visible = _collapse == null ? (ICollection<long>)candidate.nodes : _collapse.nodes;
        if (_collapse != null) _layout = BuildLayout(visible, _edges, SiblingBase);
        PrepareSpouses();
        if (_view.spouses && _spouseSlotCount > 0)
            _layout = BuildLayout(visible, _edges, SiblingGap());
        UpdateNotablesStatus();
        BuildSpousePositions();
        RebuildSiblingIds();
        BuildIndexes();
        ReleaseAll();
        UpdateFocusLabel();
        UpdateCountLabel();
        StyleToggles();
        _dirty = true;
        if (!pFit) return;
        if (_viewport != null && _viewport.rect.width > 1f && _viewport.rect.height > 1f) Fit();
        else _fitPending = true;
    }

    /// <summary>
    /// 布局统一入口：按真实卡片高度排、按轨道数自适应代沟，画布不再事后补差。
    /// 入继占位按昭穆世次落层（pLayerHints），其余人仍由拓扑最长路分层。
    /// </summary>
    private ClanLineageLayout BuildLayout(ICollection<long> pNodes, IList<ClanLineageEdge> pEdges,
                                          float pSiblingGap)
    {
        return ClanLineageLayout.Build(pNodes, pEdges, NodeWidth, LayerGap, pSiblingGap, NodeHeight, true,
                                       _adoptedLayer);
    }

    private float SiblingGap()
    {
        // 每多一位配偶就多占一个「卡片宽 + 8」的横槽，再留基础同代留白。
        return SiblingBase + _spouseSlotCount * (NodeWidth + 8f);
    }

    /// <summary>状态行右端：焦点法理世次 + 三套人口口径分列不混写（视野 / 父系 / 全血缘 / 在册活人）。</summary>
    private void UpdateCountLabel()
    {
        if (_countLabel == null) return;
        if (_layout == null || _layout.positions.Count == 0)
        {
            _countLabel.text = string.Empty;
            UiRowTip.Attach(_countLabel.gameObject, null, null);
            return;
        }

        // 世数只认 ClanChiefTable 的法理世次；查不到时写明是「外系」还是「世代未记录」，
        // 不拿 1 或布局层号顶替（D87 / chief-gen 世次口径）。
        int rank = 0;
        GenerationLookup state = _view.focus >= 0L
            ? ClanChiefTable.LookupGeneration(_clan, _view.focus, out rank)
            : GenerationLookup.NoEvidence;
        // 折叠标记（「…+N」）不是人：只数真人。
        int visibleCount = 0;
        foreach (long id in _layout.positions.Keys)
            if (_collapse == null || !_collapse.IsMarker(id)) visibleCount++;

        int viewTotal = _graph != null ? _graph.nodes.Count : visibleCount;
        int fullTotal = _fullGraph != null ? _fullGraph.nodes.Count : viewTotal;
        int living = _clan != null ? ClanIndexData.LivingMembers(_clan.id) : 0;

        string genPart = state == GenerationLookup.Known
            ? string.Format(UiKit.Localize("cn_clan_history_generation", "第 {0} 世"), rank)
            : (_clan == null
                ? UiKit.Localize("cn_lineage_snapshot_tag", "快照")
                : ClanChiefTable.GenerationFallbackText(state));

        if (_hostWidth >= 820f)
        {
            if (_clan == null)
            {
                _countLabel.text = string.Format(
                    UiKit.Localize("cn_lineage_caliber_snapshot", "{0} · 视野 {1} / 已录 {2} 人"),
                    genPart, visibleCount, fullTotal);
            }
            else if (_view.agnatic && _fullGraph != null)
            {
                _countLabel.text = string.Format(
                    UiKit.Localize("cn_lineage_caliber_agnatic", "{0} · 视野 {1} · 父系 {2} / 全血缘 {3} · 在册 {4}"),
                    genPart, visibleCount, viewTotal, fullTotal, living);
            }
            else
            {
                _countLabel.text = string.Format(
                    UiKit.Localize("cn_lineage_caliber_full", "{0} · 视野 {1} · 全血缘 {2} · 在册 {3}"),
                    genPart, visibleCount, fullTotal, living);
            }
        }
        else
        {
            string people = visibleCount + UiKit.Localize("cn_lineage_people", " 人");
            _countLabel.text = state == GenerationLookup.Known
                ? string.Format(UiKit.Localize("cn_lineage_count", "第 {0} 世 · 共 {1} 人"), rank, visibleCount)
                : genPart + " · " + people;
        }
        AttachCountTip(state, visibleCount, viewTotal, fullTotal, living);
    }

    /// <summary>
    /// 状态行右端的解释：区分「外系」「世代未记录」与三套人口口径（父系单线 / 全血缘闭包 / 在册活人）。
    /// </summary>
    private void AttachCountTip(GenerationLookup pState, int pVisible, int pViewTotal, int pFullTotal, int pLiving)
    {
        if (_countLabel == null) return;

        string title;
        string description;
        if (_clan == null)
        {
            title = ClanChiefTable.GenerationFallbackText(pState);
            description = UiKit.Localize("cn_lineage_count_snapshot_tip",
                "本谱从本纪/家谱入口打开，只读账本快照，没有族法证据，因此不标世次。");
        }
        else if (pState == GenerationLookup.OutsideLine)
        {
            title = ClanChiefTable.GenerationFallbackText(pState);
            description = UiKit.Localize("cn_lineage_count_outer_tip",
                "此人不在本族的法理世系内（经女系、入赘或外姓接入），所以不记世次；" +
                "这是宗法事实，不会随旧档补齐而改变。图中仍按真实血缘排布。");
        }
        else if (pState == GenerationLookup.Known)
        {
            title = _countLabel.text;
            description = UiKit.Localize("cn_lineage_count_tip",
                "世次按族法从始祖往下数；人数是本图当前视野的节点数，折叠的「…+N」不计。");
        }
        else
        {
            title = ClanChiefTable.GenerationFallbackText(pState);
            description = UiKit.Localize("cn_lineage_count_unknown_tip",
                "本谱还缺这位始祖的族法证据，世次暂不可算；补上证据后会自动出现。" +
                "它与「外系」不是一回事：外系不会变，没记只是还没记。");
        }

        if (_clan != null)
        {
            description += "\n" + string.Format(
                UiKit.Localize("cn_lineage_caliber_tip", "口径分列：当前视野 {0} 人｜{1} {2} 人｜全血缘闭包 {3} 人｜氏族在册活人 {4} 人"),
                pVisible,
                _view.agnatic ? UiKit.Localize("cn_lineage_caliber_agnatic_name", "父系单线") : UiKit.Localize("cn_lineage_caliber_full_name", "当前视图"),
                pViewTotal, pFullTotal, pLiving);
        }

        UiRowTip.Attach(_countLabel.gameObject, title, description);
    }

    // ------------------------------------------------------------ 配偶卫星卡

    /// <summary>每位主节点最多挂几张配偶卡。极端多配偶时不把一行拉成几屏宽。</summary>
    private const int MaxSpouseSlots = 8;

    /// <summary>
    /// 主图节点的完整子女表。排行、称谓、配偶都要按全图算：
    /// 焦点视野只显示上下两代，但「这个人是长孙还是旁支」不该随视野变化。
    /// </summary>
    private void RebuildAllChildren()
    {
        _allChildrenOf.Clear();
        if (_graph == null) return;

        // 父母两条边都收：称谓要回答「相对焦点」，父亲或母亲都可能是焦点。
        // 布局分组另有一套「每个孩子只认一个父级」的规则，不混用。
        foreach (ClanLineageEdge edge in _graph.edges)
        {
            List<long> children;
            if (!_allChildrenOf.TryGetValue(edge.parentId, out children))
            {
                children = new List<long>();
                _allChildrenOf.Add(edge.parentId, children);
            }
            if (!children.Contains(edge.childId)) children.Add(edge.childId);
        }
        foreach (List<long> children in _allChildrenOf.Values) children.Sort(ComparePeople);
    }

    /// <summary>按出生年排人（未知年的垫底、同分用 ID 破平）；与称谓索引共用一条规则。</summary>
    private int ComparePeople(long pLeft, long pRight)
    {
        return KinAddress.CompareBirth(_archive, pLeft, pRight);
    }

    /// <summary>
    /// 收集当前可见主节点的配偶。三层证据：
    ///   1. 账本里的发妻/发夫与最后一任伴侣（都只记 ID，死后仍保留）；
    ///   2. 在世人物的现任伴侣；
    ///   3. 每个子女的另一位亲长——换过伴侣但账本没记发妻的旧档，靠这条补出来。
    /// 已经画在主图里的人不再做卫星卡；没有姓名来源的幽灵 ID 也不画。
    /// </summary>
    private void PrepareSpouses()
    {
        _spouseIds.Clear();
        _spouseSlotCount = 0;
        if (!_view.spouses || _graph == null || _layout == null) return;

        List<long> mains = new List<long>(_layout.positions.Keys);
        mains.Sort();
        foreach (long id in mains)
        {
            if (_collapse != null && _collapse.IsMarker(id)) continue;
            List<long> partners = PartnersOf(id);
            for (int i = partners.Count - 1; i >= 0; i--)
            {
                long partner = partners[i];
                // 同族通婚或跨族后代本身就在主图里：再挂一张卫星卡就是同一个人两张脸。
                if (partner == id || _layout.positions.ContainsKey(partner)) partners.RemoveAt(i);
            }
            if (partners.Count == 0) continue;
            _spouseIds[id] = partners;
            if (partners.Count > _spouseSlotCount) _spouseSlotCount = partners.Count;
        }
        if (_spouseSlotCount > MaxSpouseSlots) _spouseSlotCount = MaxSpouseSlots;
    }

    private List<long> PartnersOf(long pId)
    {
        List<long> result = new List<long>();
        KinNode node;
        if (_graph != null && _graph.nodes.TryGetValue(pId, out node))
        {
            AddPartner(result, pId, node.partner);
            AddPartner(result, pId, node.lastPartner);
        }

        Actor live = Live(pId);
        if (live != null)
        {
            if (live.lover != null && live.lover.data != null)
                AddPartner(result, pId, live.lover.data.id);
            AddPartner(result, pId, KinUtils.GetPrimaryPartnerId(live));
        }

        List<long> children;
        if (_allChildrenOf.TryGetValue(pId, out children))
        {
            // 子女表在 RebuildAllChildren 末尾已按 ComparePeople 排序，这里直接用，不再复制重排。
            foreach (long childId in children)
            {
                KinNode child;
                if (_graph == null || !_graph.nodes.TryGetValue(childId, out child)) continue;
                AddPartner(result, pId, OtherParent(child, pId));
            }
        }
        return result;
    }

    private static long OtherParent(KinNode pChild, long pParentId)
    {
        if (pChild.father == pParentId) return pChild.mother;
        if (pChild.mother == pParentId) return pChild.father;
        if (pChild.parent1 == pParentId) return pChild.parent2;
        if (pChild.parent2 == pParentId) return pChild.parent1;
        return -1L;
    }

    private void AddPartner(List<long> pResult, long pSelf, long pPartner)
    {
        if (pPartner < 0L || pPartner == pSelf || pResult.Contains(pPartner)) return;
        // 只画能叫出名字的人：账本里有，或还在世。否则一排「姓名未记录 #123」没有信息量。
        if (Live(pPartner) == null && (_archive == null || !_archive.Contains(pPartner))) return;
        pResult.Add(pPartner);
    }

    /// <summary>把配偶卡片摆到本人右侧的空槽里。槽位只影响卫星卡，不动主图坐标。</summary>
    private void BuildSpousePositions()
    {
        _spousePositions.Clear();
        _spouseLinks.Clear();
        if (!_view.spouses || _layout == null) return;

        foreach (KeyValuePair<long, List<long>> pair in _spouseIds)
        {
            ClanLineagePosition main;
            if (!_layout.positions.TryGetValue(pair.Key, out main)) continue;
            int slot = 0;
            foreach (long partnerId in pair.Value)
            {
                if (slot >= MaxSpouseSlots) break;
                if (_spousePositions.ContainsKey(partnerId)) continue;
                _spousePositions[partnerId] = new ClanLineagePosition
                {
                    id = partnerId,
                    x = main.x + (NodeWidth + 8f) * (slot + 1),
                    y = main.y,
                    layer = main.layer
                };
                _spouseLinks.Add(new SpouseLink { mainId = pair.Key, spouseId = partnerId });
                slot++;
            }
        }
    }

    private bool IsSpouseId(long pId)
    {
        return _spousePositions.ContainsKey(pId);
    }

    /// <summary>配偶不在本族谱系里，卡片生卒只能从世 Actor 反推。</summary>
    private string YearsOfActor(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return string.Empty;
        int birth = LineageLedger.ActorBirthYear(pActor.data);
        string end = pActor.isAlive() ? UiKit.Localize("cn_lineage_now", "今") : "?";
        return birth + "–" + end;
    }

    private void DescribeSpouse(long pId)
    {
        KinNode node = new KinNode();
        bool known = _archive != null && _archive.TryGet(pId, out node);
        string state = UiKit.Localize("cn_kin_spouse", "配偶");
        Actor actor = Live(pId);
        if (_clan != null && actor != null && actor.clan != null && actor.clan != _clan)
            state += " · " + actor.clan.name;
        string years = known ? Years(pId, node) : YearsOfActor(actor);
        if (!string.IsNullOrEmpty(years)) state += " · " + years;
        if (_details != null) _details.text = Name(pId) + " #" + pId + " · " + state;
    }

    private void BindSpouse(ClanLineageNode pNode, long pId)
    {
        KinNode snapshot = new KinNode();
        bool known = _archive != null && _archive.TryGet(pId, out snapshot);
        Actor actor = Live(pId);
        bool female = known ? snapshot.female : actor != null && actor.data != null && actor.data.sex == ActorSex.Female;
        // 卡片身份行只写「配偶」：外族族名可能很长，写进来会溢出卡片；
        // 族名放在状态行（DescribeSpouse）里看。
        string state = UiKit.Localize("cn_kin_spouse", "配偶");
        string years = known ? Years(pId, snapshot) : YearsOfActor(actor);
        string lifespan = known ? Lifespan(pId, snapshot) : null;
        pNode.Bind(pId, actor, Name(pId), years, state, female, NodeClick, false, true, false, lifespan);
        if (_identities != null) pNode.SetIdentity(_identities.Resolve(pId, actor));
    }

    /// <summary>
    /// 把同父或同母的同胞并进视野。哥哥姐姐本来就在焦点同一层，
    /// 但 scope 的「上 N 代 / 下 N 代」只沿父系与子代走，同胞的子女也在外面；
    /// 这里只补同胞本人与他们到父母的边，不加他们的后代——那是「只看此支」的活。
    /// </summary>
    private void IncludeSiblings(ClanLineageScope pScope)
    {
        if (!_view.siblings || _graph == null || pScope == null || _view.focus < 0L) return;
        List<SiblingEntry> siblings = SiblingSet.Of(_graph, _view.focus);
        if (siblings.Count == 0) return;
        bool added = false;
        foreach (SiblingEntry sibling in siblings)
            if (pScope.nodes.Add(sibling.id)) added = true;
        if (!added) return;
        foreach (ClanLineageEdge edge in _graph.edges)
            if (pScope.nodes.Contains(edge.parentId) && pScope.nodes.Contains(edge.childId) && !pScope.edges.Contains(edge))
                pScope.edges.Add(edge);
    }

    /// <summary>
    /// 焦点同胞的 ID 集合：卡片描边与状态行人数用它。
    /// 称谓本身（兄/弟/姊/妹、庶出加庶、带同性别序次）由 KinAddress 统一算，这里不再拼词。
    /// </summary>
    private void RebuildSiblingIds()
    {
        _siblingIds.Clear();
        if (!_view.siblings || _graph == null || _view.focus < 0L) return;
        foreach (SiblingEntry sibling in SiblingSet.Of(_graph, _view.focus)) _siblingIds.Add(sibling.id);
    }

    private void ToggleNotables()
    {
        ClearClickState();
        if (_graph == null) return;
        _view.notable = !_view.notable;
        ApplyFocus(true);
        _details.text = _view.notable
            ? UiKit.Localize("cn_lineage_notables_hint", "仅筛当前视野已记录的国君、宗子、摄理、太守、都尉（含亡者）；保留连接祖先与焦点，不代表完整任职史。")
            : GestureHint();
    }

    private void UpdateNotablesStatus()
    {
        if (_notablesStatus == null) return;
        if (!_view.notable || _notables == null)
        {
            _notablesStatus.text = string.Empty;
            _notablesStatus.raycastTarget = false;
            if (_notablesPill != null) _notablesPill.SetActive(false);
            UiRowTip tip = UiRowTip.Attach(_notablesStatus.gameObject, null, null);
            if (tip != null) tip.enabled = false;
            return;
        }
        if (_notablesPill != null) _notablesPill.SetActive(true);
        string title = _notables.hitCount == 0
            ? UiKit.Localize("cn_lineage_notables_empty", "当前视野无已记录显贵 · 仅保留焦点")
            : string.Format(UiKit.Localize("cn_lineage_notables_count", "显贵 {0} · 连接 {1}"),
                _notables.hitCount, _notables.connectorCount);
        _notablesStatus.text = UiTextFit.Truncate(title, Mathf.Max(40f, _notablesStatus.rectTransform.rect.width), 10f);
        _notablesStatus.raycastTarget = true;
        UiRowTip statusTip = UiRowTip.Attach(_notablesStatus.gameObject, title,
            UiKit.Localize("cn_lineage_notables_count_tip", "人数按筛选后、折叠前的主图统计；显贵为身份命中者，连接为其余祖先及焦点，配偶卫星卡不计。"));
        if (statusTip != null) statusTip.enabled = true;
    }

    /// <summary>只看此人这一支：他的全部后代 + 他到始祖的父系路径。再点一次回到常规视野。</summary>
    private void ToggleBranch()
    {
        ClearClickState();
        if (_graph == null) return;
        _view.single = !_view.single;
        _view.branch = _view.focus;
        if (_view.single)
        {
            ApplyFocus(false);
            CenterOn(_view.focus);
        }
        else ApplyFocus(true);
    }

    /// <summary>
    /// 显示外系开关：关着是父系图（只留从始祖沿父边下来的人，女儿本人的卡片还在，她那一支的后代不画）；
    /// 点开恢复完整血缘闭包，外嫁女的夫家各支都进来。与「只看此支」不同，它不依赖焦点，是图级裁剪。
    /// 按钮文字与选中态都在说自己「显示外系」，内部仍用 _view.agnatic 记裁剪方向，取反即可。
    /// </summary>
    private void ToggleAgnatic()
    {
        ClearClickState();
        if (_fullGraph == null) return;
        _view.agnatic = !_view.agnatic;
        _graph = ViewOf(_fullGraph);
        if (_view.room >= 0L && !_graph.nodes.ContainsKey(_view.room))
        {
            _view.agnatic = false;
            _graph = _fullGraph;
            _details.text = R("cn_lineage_room_needs_blood", "此房需在全血缘视图查看");
            return;
        }
        _scope = null;
        _collapse = null;
        // 焦点落在被裁掉的那一支上时，这张图里已经没有他：退回始祖，并清掉按旧视野记的历史。
        if (_view.focus >= 0L && !_graph.nodes.ContainsKey(_view.focus))
        {
            _view.focus = _graph.founderId;
            _view.history.Clear();
            _view.layers.Clear();
        }
        if (_view.single && (_view.branch < 0L || !_graph.nodes.ContainsKey(_view.branch)))
        {
            _view.single = false;
            _view.branch = -1L;
        }
        // 状态行写清楚「少了谁」，免得玩家以为谱面丢了人。
        _details.text = _view.agnatic
            ? UiKit.Localize("cn_lineage_agnatic_hint", "父系视图：女儿的后代不画，点「显示外系」展开")
            : GestureHint();
        ApplyFocus(true);
    }

    /// <summary>兄弟姐妹开关。关掉就回原视野，窗口不重建。</summary>
    private void ToggleSiblings()
    {
        ClearClickState();
        if (_graph == null) return;
        _view.siblings = !_view.siblings;
        ApplyFocus(false);
        if (_view.siblings) Fit();
        else CenterOn(_view.focus);
    }

    /// <summary>配偶开关：打开后整张图的每位已记录人物都挂出历任配偶，关掉恢复原布局。</summary>
    private void ToggleSpouses()
    {
        ClearClickState();
        if (_graph == null) return;
        _view.spouses = !_view.spouses;
        ApplyFocus(false);
        if (_view.spouses) Fit();
        else CenterOn(_view.focus);
    }

    /// <summary>
    /// 开关选中态：全图钮走 L+1 石钮金/素切换；第 2 行五开关在统一 L-2 凹槽内按开=L+1 暖金浮起、关=透明暗字切换。
    /// </summary>
    private void StyleToggles()
    {
        StyleToggle(_overviewButton, _view.overview, _overviewText);
        StyleSegToggle(_branchButton, _view.single, _branchText);
        // 按钮叫「显示外系」：_view.agnatic=true（父系图）时按钮灭，false（全血缘网）时亮。
        StyleSegToggle(_agnaticButton, !_view.agnatic, _agnaticText);
        StyleSegToggle(_siblingButton, _view.siblings, _siblingText);
        StyleSegToggle(_spouseButton, _view.spouses, _spouseText);
        StyleSegToggle(_notablesButton, _view.notable, _notablesText);
    }

    private static void StyleToggle(UiToolbar.StoneButton pButton, bool pOn, string pBaseText)
    {
        if (pButton == null) return;
        pButton.SetTone(pOn ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
        // 实心/空心圆点是最省版面的选中标记；CJK 字体都有，不依赖图标资源。
        pButton.SetText((pOn ? "● " : "○ ") + (pBaseText ?? string.Empty));
    }

    private static void StyleSegToggle(SegToggle pToggle, bool pOn, string pBaseText)
    {
        if (pToggle == null) return;
        if (pToggle.bg != null)
        {
            pToggle.bg.sprite = pOn ? UiChrome.RaisedPlinth() : null;
            pToggle.bg.type = pOn ? Image.Type.Sliced : Image.Type.Simple;
            pToggle.bg.color = pOn ? UiPalette.SlabButtonGold : UiPalette.Transparent;
        }
        if (pToggle.topLip != null) pToggle.topLip.enabled = pOn;
        if (pToggle.label != null)
        {
            pToggle.label.color = pOn ? UiPalette.SlabGold : UiPalette.SlabInkFaint;
            pToggle.label.text = (pOn ? "● " : "○ ") + (pBaseText ?? string.Empty);
        }
    }

    /// <summary>
    /// 把某一层再放出一批人（一批 = DefaultCap）。放到超过人数上限为止。
    ///
    /// 展开会重排整张子图，但**不搬动视角**：以被点的「…」卡片为锚，重排后让它留在屏幕原处。
    /// 旧行为是 ApplyFocus 之后 CenterOn(焦点)，并且把 zoom 重置成 0.8——点一下「…」，
    /// 玩家正在看的那片区域就被甩回焦点，原来想找的人当场丢失。
    /// </summary>
    private void ExpandLayer(long pMarkerId, int pLayer)
    {
        ClearClickState();
        int extra;
        if (!_view.layers.TryGetValue(pLayer, out extra)) extra = 0;
        _view.layers[pLayer] = extra + 1;

        // 记下标记在屏幕上的位置（世界坐标 → 视口坐标），展开后用同一个屏幕点反算 pan。
        ClanLineagePosition anchor = default(ClanLineagePosition);
        bool pinned = _layout != null && _layout.positions.TryGetValue(pMarkerId, out anchor);
        Vector2 anchorWorld = pinned ? new Vector2(anchor.x, anchor.y) : Vector2.zero;
        Vector2 anchorScreen = _view.pan + anchorWorld * _view.zoom;

        ApplyFocus(false);

        if (!pinned)
        {
            CenterOn(_view.focus);
            return;
        }

        _fitPending = false;
        _view.pan = anchorScreen - anchorWorld * _view.zoom;
        _dirty = true;
    }

    /// <summary>左侧标尺之外可用视口的视觉中心，居中/定位/按钮缩放统一围绕该点。</summary>
    private Vector2 VisualCenter()
    {
        if (_viewport == null) return Vector2.zero;
        Vector2 size = _viewport.rect.size;
        return new Vector2(_gutterWidth + (size.x - _gutterWidth) * 0.5f, size.y * 0.5f);
    }

    private bool CenterOn(long pId)
    {
        if (_layout == null ||
            (!_layout.positions.TryGetValue(pId, out ClanLineagePosition position) &&
             !_spousePositions.TryGetValue(pId, out position))) return false;
        CenterOn(position);
        return true;
    }

    private void CenterOn(ClanLineagePosition pPosition)
    {
        _fitPending = false;
        _view.pan = VisualCenter() - new Vector2(pPosition.x, pPosition.y) * _view.zoom;
        _dirty = true;
    }

    /// <summary>
    /// 状态行的总人数。裁过的图必须同时写「父系几人 / 全族几人」：
    /// 只给一个数，117 会被读成「这族只剩 117 人」；这也正是父系开关默认打开后
    /// 最容易误读的一处。
    /// </summary>
    private string ViewCountText()
    {
        if (!_view.agnatic || _fullGraph == null)
            return string.Format(UiKit.Localize("cn_lineage_count_all", "全族 {0} 人"), _graph.nodes.Count);
        return string.Format(UiKit.Localize("cn_lineage_count_agnatic", "父系 {0} / 全族 {1} 人"),
            _graph.nodes.Count, _fullGraph.nodes.Count);
    }

    private void UpdateFocusLabel()
    {
        if (_rootLabel == null || _graph == null) return;
        if (_view.room >= 0L)
        {
            string scope = _view.room == _roomFounder
                ? (_view.agnatic ? R("cn_lineage_room_patrilineal", "父系") : R("cn_lineage_room_blood", "全血缘"))
                : _clanLaw == DescentLaw.Patrilineal ? R("cn_lineage_room_patrilineal", "父系")
                : _clanLaw == DescentLaw.Matrilineal ? R("cn_lineage_room_matrilineal", "母系")
                : R("cn_lineage_room_bilateral", "双系");
            _rootLabel.text = RoomName(_view.room) + " · " + scope;
            return;
        }
        if (_view.overview || _scope == null)
        {
            _rootLabel.text = UiKit.Localize("cn_lineage_overview", "全图") + " · " + ViewCountText() + " · " +
                (_clan == null && !_personalView && _graph.nodes.ContainsKey(_graph.founderId)
                    ? R("cn_lineage_room_founder", "始祖") + "：" + Name(_graph.founderId)
                    : UiKit.Localize("cn_lineage_overview_hint", "单击节点以该人为中心"));
            return;
        }
        string text = string.Format(
            UiKit.Localize("cn_lineage_focus_line", "以 {0} 为中心 · 上 {1} 代 / 下 {2} 代 · 显示 {3} / {4} 人"),
            Name(_scope.focusId), _scope.up, _scope.down, _layout.positions.Count, _graph.nodes.Count);
        // 裁过的图必须点明口径：分母是视图人数，不是全族人数。
        if (_view.agnatic && _fullGraph != null)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_view_agnatic", "父系视图（全族 {0} 人）"), _fullGraph.nodes.Count);
        int hiddenParent = _scope.HiddenParentCount(_scope.focusId);
        int hiddenChild = _scope.HiddenChildCount(_scope.focusId);
        if (hiddenParent > 0)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_hidden_parents", "另有 {0} 位祖先未显示"), hiddenParent);
        if (hiddenChild > 0)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_hidden_children", "另有 {0} 位后代未显示"), hiddenChild);
        if (_collapse != null && _collapse.hiddenCount > 0)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_collapsed", "已折叠 {0} 人"), _collapse.hiddenCount);
        if (_view.single && _view.branch >= 0L)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_branch_line", "单支 {0} 人"), _layout.positions.Count);
        if (_view.siblings && _siblingIds.Count > 0)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_sibling_line", "同胞 {0} 人"), _siblingIds.Count);
        if (_view.spouses && _spousePositions.Count > 0)
            text += " · " + UiKit.Localize("cn_kin_spouse", "配偶") + " " + _spousePositions.Count + UiKit.Localize("cn_lineage_people", " 人");
        if (_missingFounder) text += " · " + UiKit.Localize("cn_lineage_missing_founder", "始祖·资料缺失");
        _rootLabel.text = text;
        UiRowTip.Attach(_rootLabel.gameObject, UiKit.Localize("cn_lineage_window_title", "世系图"), text);
    }

    private void Fit()
    {
        if (_layout == null || _layout.positions.Count == 0) return;
        Vector2 size = _viewport.rect.size;
        float contentWidth = LayoutRight();
        _view.zoom = Mathf.Min(0.85f, Mathf.Min((size.x - _gutterWidth - 16f) / Mathf.Max(NodeWidth, contentWidth),
            (size.y - 16f) / Mathf.Max(NodeHeight, _layout.height)));
        _view.zoom = Mathf.Max(0.000001f, _view.zoom);
        // 水平居中在「标尺右侧的可用区」里，首屏卡片不会被左侧世代标尺遮挡。
        _view.pan = new Vector2(_gutterWidth + (size.x - _gutterWidth - contentWidth * _view.zoom) * 0.5f,
            (size.y - _layout.height * _view.zoom) * 0.5f);
        _fitPending = false;
        _dirty = true;
    }

    /// <summary>内容右缘要算上挂到最右的配偶卡，否则全图预览会把最后几列配偶裁掉。</summary>
    private float LayoutRight()
    {
        float right = _layout == null ? 0f : _layout.width;
        foreach (ClanLineagePosition position in _spousePositions.Values)
            right = Mathf.Max(right, position.x + NodeWidth * 0.5f + 8f);
        return right;
    }

    private void ZoomAt(Vector2 pPoint, float pZoom)
    {
        if (_layout == null) return;
        float fit = Mathf.Min(_viewport.rect.width / Mathf.Max(1f, LayoutRight()),
            _viewport.rect.height / Mathf.Max(1f, _layout.height));
        float next = Mathf.Clamp(pZoom, Mathf.Max(0.000001f, Mathf.Min(0.25f, fit * 0.5f)), 2.2f);
        _view.pan = pPoint - (pPoint - _view.pan) * (next / _view.zoom);
        _view.zoom = next;
        _dirty = true;
    }

    private bool LocalPoint(Vector2 pScreen, Camera pCamera, out Vector2 pPoint)
    {
        Vector2 local;
        bool valid = RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, pScreen, pCamera, out local);
        pPoint = new Vector2(local.x - _viewport.rect.xMin, _viewport.rect.yMax - local.y);
        return valid;
    }

    private Camera EventCamera()
    {
        if (!_eventCanvasResolved)
        {
            _eventCanvas = GetComponentInParent<Canvas>();
            _eventCanvasResolved = true;
        }
        return UiKit.EventCamera(_eventCanvas);
    }

    public void OnInitializePotentialDrag(PointerEventData pEvent) { pEvent.useDragThreshold = true; }
    /// <summary>桌面端中键拖动、触屏单指拖动；左键留给单击换焦点，否则一按就漂。</summary>
    private static bool IsPanButton(PointerEventData pEvent)
    {
        // 2026-11-07：左键拖动画布也平移。OnBeginDrag 只在超过拖拽阈值后才来，
        // 单击换焦点仍走 OnPointerClick（那里会检查 _dragging）。
        return pEvent.button == PointerEventData.InputButton.Middle ||
               pEvent.button == PointerEventData.InputButton.Left;
    }

    public void OnBeginDrag(PointerEventData pEvent)
    {
        if (!IsPanButton(pEvent)) return;
        _dragging = true;
        pEvent.eligibleForClick = false;
        LocalPoint(pEvent.position, pEvent.pressEventCamera, out _lastPointer);
        pEvent.Use();
    }
    public void OnDrag(PointerEventData pEvent)
    {
        if (!_dragging || _pinching || Input.touchCount > 1) return;
        Vector2 local;
        if (LocalPoint(pEvent.position, pEvent.pressEventCamera, out local))
        {
            _view.pan += local - _lastPointer;
            _lastPointer = local;
            _dirty = true;
        }
        pEvent.Use();
    }
    public void OnEndDrag(PointerEventData pEvent)
    {
        _dragging = false;
        _suppressClickUntil = Time.unscaledTime + 0.15f;
        pEvent.eligibleForClick = false;
        pEvent.Use();
    }
    public void OnScroll(PointerEventData pEvent)
    {
        Vector2 local;
        if (LocalPoint(pEvent.position, pEvent.enterEventCamera, out local))
            ZoomAt(local, _view.zoom * Mathf.Pow(1.16f, pEvent.scrollDelta.y));
        pEvent.Use();
    }

    // 卡片上的手势转发（B2/Q48 同构）：卡片命中层挂着原版 TipButton，ButtonExtensions.OnHover
    // 会无条件给它加 EventTrigger，而 EventTrigger 实现了拖拽/滚轮接口——事件命中卡片就不再
    // 冒泡到画布，表现为「从卡片正中拖不动、滚轮不缩，空白处正常」。KinPanRelay 把同一事件
    // 转回这四个入口，走的就是上面同一套状态机，不平移两份。
    public void PanBegin(PointerEventData pEvent) { OnBeginDrag(pEvent); }
    public void PanMove(PointerEventData pEvent) { OnDrag(pEvent); }
    public void PanEnd(PointerEventData pEvent) { OnEndDrag(pEvent); }
    public void PanScroll(PointerEventData pEvent) { OnScroll(pEvent); }
    public void OnPointerClick(PointerEventData pEvent)
    {
        if (pEvent.button != PointerEventData.InputButton.Left) return;
        if (_view.zoom >= DetailZoom || _nodeIndex == null || _dragging || _pinching ||
            Time.unscaledTime < _suppressClickUntil) return;
        Vector2 local;
        if (!LocalPoint(pEvent.position, pEvent.pressEventCamera, out local)) return;
        Vector2 point = (local - _view.pan) / _view.zoom;
        List<int> hit = new List<int>();
        float radius = 5f / _view.zoom;
        _nodeIndex.Query(new Rect(point.x - radius, point.y - radius, radius * 2f, radius * 2f), hit);
        float best = float.MaxValue;
        long id = -1L;
        foreach (int index in hit)
        {
            IndexedRect node = _nodes[index];
            float distance = (node.bounds.center - point).sqrMagnitude;
            if (distance < best) { best = distance; id = node.id; }
        }
        if (id >= 0L || (_collapse != null && _collapse.IsMarker(id))) NodeClick(id);
        pEvent.Use();
    }

    private void Update()
    {
        UpdatePinch();
        if (_viewport == null || _layout == null) return;
        int historyRevision = LineageLedger.HistoryRevision;
        if (historyRevision != _identityRevision)
        {
            _identityRevision = historyRevision;
            _identities = new LineageIdentityIndex(_clan);
            foreach (KeyValuePair<long, ClanLineageNode> pair in _active)
                pair.Value.SetIdentity(_identities.Resolve(pair.Key, Live(pair.Key)));
        }
        if (_lastSize != _viewport.rect.size)
        {
            _lastSize = _viewport.rect.size;
            _dirty = true;
        }
        if (_pendingClickId >= 0L && Time.unscaledTime >= _pendingClickTime)
        {
            long pending = _pendingClickId;
            _pendingClickId = -1L;
            FocusOn(pending);
        }
        if (_fitPending && _viewport.rect.width > 1f && _viewport.rect.height > 1f) Fit();
        UpdateHover();
        // 选中换人（或清空）时补建一次链：赋值点有七八处，统一在这里兜，不在每个点击分支里各写一遍。
        if (_hoverId != _traceAnchor) RebuildTrace();
        if (_dirty) { _dirty = false; RenderVisible(); _traceDirty = true; }
        if (_traceDirty) { _traceDirty = false; RenderTrace(); }
    }

    private void UpdatePinch()
    {
        if (_viewport == null) return;
        Camera camera = EventCamera();
        Touch first;
        Touch second;
        int held;
        if (!_pinchTouches.Sample(_viewport, camera, out first, out second, out held))
        {
            if (_pinching)
            {
                _suppressClickUntil = Time.unscaledTime + 0.2f;
                if (held == 1) LocalPoint(first.position, camera, out _lastPointer);
            }
            _pinching = false;
            return;
        }
        Vector2 a;
        Vector2 b;
        LocalPoint(first.position, camera, out a);
        LocalPoint(second.position, camera, out b);
        Vector2 center = (a + b) * 0.5f;
        float distance = Vector2.Distance(a, b);
        if (_pinching && _pinchDistance > 1f)
        {
            _view.pan += center - _pinchCenter;
            ZoomAt(center, _view.zoom * distance / _pinchDistance);
        }
        _pinching = true;
        _pinchDistance = distance;
        _pinchCenter = center;
        _suppressClickUntil = Time.unscaledTime + 0.2f;
    }

    private void OnDisable()
    {
        ClearClickState();
        _pinchTouches.Reset();
        _pinching = false;
        _dragging = false;
    }
    private void OnEnable() { _dirty = true; }

    private void BuildIndexes()
    {
        _nodes.Clear();
        _segments.Clear();
        _lines.Clear();
        foreach (ClanLineagePosition pos in _layout.positions.Values)
            _nodes.Add(new IndexedRect
            {
                id = pos.id, bounds = new Rect(pos.x - NodeWidth * 0.5f, pos.y - NodeHeight * 0.5f, NodeWidth, NodeHeight)
            });
        foreach (ClanLineagePosition pos in _spousePositions.Values)
            _nodes.Add(new IndexedRect
            {
                id = pos.id, bounds = new Rect(pos.x - NodeWidth * 0.5f, pos.y - NodeHeight * 0.5f, NodeWidth, NodeHeight)
            });

        // 一个孩子只画一条血统线：父系优先，父不明才退母系。
        // 父母两条边都画，等于给同一个孩子画两套肘线，叠起来就是一团乱麻。
        Dictionary<long, long> parentOf = ClanLineageTracks.ParentOf(_edges ?? _graph.edges, _layout.positions);
        _parentOf = parentOf;
        _childrenOf = ClanLineageChain.ChildrenOf(parentOf);

        // 按父级归组：同父母的兄弟共用一个横线口，堂亲各有各的横线口。
        Dictionary<long, List<long>> groups = new Dictionary<long, List<long>>();
        foreach (KeyValuePair<long, long> pair in parentOf)
        {
            List<long> list;
            if (!groups.TryGetValue(pair.Value, out list))
            {
                list = new List<long>();
                groups.Add(pair.Value, list);
            }
            list.Add(pair.Key);
        }

        // 横线高度不再由画布自己排：布局期已按每层的轨道数把代沟撑开，并把每条横线落到具体 y。
        // 画布只查表——同一份「x 区间不重叠即可共用轨道」的判定只存在 ClanLineageTracks 一处。
        _branchSlots.Clear();
        List<long> parents = new List<long>(groups.Keys);
        parents.Sort((a, b) =>
        {
            int order = _layout.positions[a].x.CompareTo(_layout.positions[b].x);
            return order != 0 ? order : a.CompareTo(b);
        });

        ClanLineageTrackPlan tracks = _layout.tracks;
        foreach (long parentId in parents)
        {
            List<long> children = groups[parentId];
            float bus = 0f;
            ClanLineageTrack track;
            if (children.Count > 1 && tracks != null && tracks.TryGet(parentId, out track)) bus = track.y;
            DrawSiblingGroup(children, parentId, bus);
        }

        // 婚姻线最后画：从本人右缘到配偶左缘的一条短横线，用暖红与血统线分开。
        foreach (SpouseLink link in _spouseLinks)
        {
            ClanLineagePosition main;
            ClanLineagePosition spouse;
            if (!_layout.positions.TryGetValue(link.mainId, out main)) continue;
            if (!_spousePositions.TryGetValue(link.spouseId, out spouse)) continue;
            AddSegment(new Vector2(main.x + NodeWidth * 0.5f, main.y),
                new Vector2(spouse.x - NodeWidth * 0.5f, spouse.y), SpouseLineColor);
        }

        // 焦点链随重排一起重建：卡片位置变了，链上那几段也得跟着挪，不能留上一版的坐标。
        RebuildTrace();
        BuildLayerGenerations();

        _nodeIndex = new SpatialIndex(_nodes);
        _lineIndex = new SpatialIndex(_lines);
    }

    /// <summary>
    /// 按布局层号汇总该层的法理世次（「第N世」），仅在布局重建时算一次，平移/缩放帧只 O(1) 查表。
    /// 严守 D87：快照模式（_clan == null）或本层无可证实族法世次时不硬编数字。
    /// </summary>
    private void BuildLayerGenerations()
    {
        _layerGenText.Clear();
        if (_clan == null || _layout == null || _layout.positions.Count == 0) return;

        Dictionary<int, int> minRank = new Dictionary<int, int>();
        Dictionary<int, int> maxRank = new Dictionary<int, int>();
        foreach (KeyValuePair<long, ClanLineagePosition> pair in _layout.positions)
        {
            long id = pair.Key;
            if (_collapse != null && _collapse.IsMarker(id)) continue;

            int rank;
            bool known;
            if (_adoptedLayer.TryGetValue(id, out int adoptedLayer))
            {
                rank = adoptedLayer + 1;
                known = rank > 0;
            }
            else
            {
                known = ClanChiefTable.LookupGeneration(_clan, id, out rank) == GenerationLookup.Known && rank > 0;
            }
            if (!known) continue;

            int layer = pair.Value.layer;
            int prevMin;
            if (minRank.TryGetValue(layer, out prevMin))
            {
                if (rank < prevMin) minRank[layer] = rank;
                if (rank > maxRank[layer]) maxRank[layer] = rank;
            }
            else
            {
                minRank[layer] = rank;
                maxRank[layer] = rank;
            }
        }

        foreach (KeyValuePair<int, int> pair in minRank)
        {
            int lo = pair.Value;
            int hi = maxRank[pair.Key];
            _layerGenText[pair.Key] = lo == hi
                ? string.Format(UiKit.Localize("cn_lineage_gutter_gen", "第{0}世"), lo)
                : string.Format(UiKit.Localize("cn_lineage_gutter_gen_span", "第{0}–{1}世"), lo, hi);
        }
    }

    /// <summary>
    /// 同一父母的孩子共用一个颜色，堂亲各自一色：色位按「父级」分配，不按远祖分支。
    /// 早先是沿 parentOf 一路溯到根再分色，可全族共一个始祖，整张图就只剩一种颜色，
    /// 堂亲看着也像同一房的血脉。
    /// </summary>
    private Color GroupColor(long pParentId)
    {
        int slot;
        if (!_branchSlots.TryGetValue(pParentId, out slot))
        {
            slot = _branchSlots.Count % BranchPalette.Length;
            _branchSlots.Add(pParentId, slot);
        }
        return BranchPalette[slot];
    }

    /// <summary>
    /// 一个父级下的全部孩子：父 → 竖线下到横线，横线只跨自己这几个孩子，再逐个下到卡片顶边。
    /// 独子不画横线，直接一条折线连过去，省掉一格横线。
    /// </summary>
    private void DrawSiblingGroup(List<long> pChildren, long pParentId, float pBus)
    {
        ClanLineagePosition parent = _layout.positions[pParentId];
        float parentBottom = parent.y + NodeHeight * 0.5f;
        Color color = GroupColor(pParentId);

        pChildren.Sort((a, b) => _layout.positions[a].x.CompareTo(_layout.positions[b].x));
        if (pChildren.Count == 1)
        {
            ClanLineagePosition only = _layout.positions[pChildren[0]];
            Vector2 from = new Vector2(parent.x, parentBottom);
            Vector2 to = new Vector2(only.x, only.y - NodeHeight * 0.5f);
            if (Mathf.Abs(from.x - to.x) < 0.5f)
            {
                AddSegment(from, to, color);
                return;
            }

            float elbow = Mathf.Clamp(from.y + (to.y - from.y) * 0.5f, from.y + 4f, to.y - 4f);
            AddSegment(from, new Vector2(from.x, elbow), color);
            AddSegment(new Vector2(from.x, elbow), new Vector2(to.x, elbow), color);
            AddSegment(new Vector2(to.x, elbow), to, color);
            return;
        }

        float top = float.MaxValue;
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        foreach (long id in pChildren)
        {
            ClanLineagePosition child = _layout.positions[id];
            top = Mathf.Min(top, child.y - NodeHeight * 0.5f);
            minX = Mathf.Min(minX, child.x);
            maxX = Mathf.Max(maxX, child.x);
        }

        // 横线高度由布局的轨道计划给定（pBus），这里只兜一次底：
        // 保证既不穿卡片，也不贴到父母卡上。独子分支不走到这里，pBus 传 0 无影响。
        float bus = Mathf.Clamp(pBus, parentBottom + 6f, top - 4f);
        AddSegment(new Vector2(parent.x, parentBottom), new Vector2(parent.x, bus), color);
        AddSegment(new Vector2(Mathf.Min(minX, parent.x), bus), new Vector2(Mathf.Max(maxX, parent.x), bus), color);
        foreach (long id in pChildren)
        {
            ClanLineagePosition child = _layout.positions[id];
            AddSegment(new Vector2(child.x, bus), new Vector2(child.x, child.y - NodeHeight * 0.5f), color);
        }
    }

    /// <summary>
    /// 焦点链：只认悬停的人（2026-11-20 裁定：移开全暗，选中不再画金线），
    /// 向上沿主父边收到始祖、向下收全部后代（2026-11-21 裁定恢复——直观显示这一支的占比），
    /// 把链上的线再画一遍加粗亮金。
    /// 链外的线与卡片一律不动：这张图的价值在于旁支之间也看得见，压暗旁支反而没得读。
    /// </summary>
    private void RebuildTrace()
    {
        _trace.Clear();
        _traceDirty = true;
        long anchor = _view.pinned >= 0L ? _view.pinned : _hoverId;
        _traceAnchor = _hoverId;
        if (anchor < 0L || _layout == null ||
            (_pinnedPath == null && !_layout.positions.ContainsKey(anchor)))
        {
            _chain.Clear();
            return;
        }
        if (_view.pinned >= 0L && _pinnedPath != null)
        {
            _chain.Clear();
            _chain.Add(anchor);
            for (int i = 1; i < _pinnedPath.Count; i++)
            {
                long child = _pinnedPath[i - 1], parent = _pinnedPath[i];
                _chain.Add(parent);
                if (_graph.nodes.TryGetValue(child, out KinNode node) &&
                    (node.father == parent || node.mother == parent || node.parent1 == parent || node.parent2 == parent))
                    DrawTraceEdge(child, parent, _parentOf.TryGetValue(child, out long trackParent) && trackParent == parent);
            }
            return;
        }
        ClanLineageChain.Populate(_parentOf, _childrenOf, anchor, _chain);

        // 链上每条父子边重画三段：父卡底 → 横线口、横线口 → 子卡 x、子卡顶。
        // 横线口直接问布局的轨道计划要（ClanLineageTracks）；独子没有轨道，就走原肘线的中点。
        foreach (long id in _chain)
        {
            if (!_parentOf.TryGetValue(id, out long parentId) || !_chain.Contains(parentId)) continue;
            DrawTraceEdge(id, parentId, true);
        }
    }

    private void DrawTraceEdge(long pChild, long pParent, bool pUseTrack)
    {
        if (!_layout.positions.TryGetValue(pParent, out ClanLineagePosition parent) ||
            !_layout.positions.TryGetValue(pChild, out ClanLineagePosition child)) return;
        float bottom = parent.y + NodeHeight * 0.5f;
        float top = child.y - NodeHeight * 0.5f;
        if (top <= bottom) return;
        ClanLineageTrackPlan tracks = _layout.tracks;
        float bus = pUseTrack && tracks != null && tracks.TryGet(pParent, out ClanLineageTrack track)
            ? Mathf.Clamp(track.y, bottom + 2f, top - 2f) : (bottom + top) * 0.5f;
        AddTrace(new Vector2(parent.x, bottom), new Vector2(parent.x, bus));
        AddTrace(new Vector2(parent.x, bus), new Vector2(child.x, bus));
        AddTrace(new Vector2(child.x, bus), new Vector2(child.x, top));
    }

    private void AddTrace(Vector2 pA, Vector2 pB)
    {
        if ((pB - pA).sqrMagnitude < 0.001f) return;
        _trace.Add(new LineSegment { a = pA, b = pB, color = TraceColor, weight = TraceHalfWidth });
    }

    /// <summary>换悬停的人：只重建链，不重建整张图（索引与卡片位置都没变）。</summary>
    private void SetHover(long pId)
    {
        _hoverId = pId;
        if (_view.pinned >= 0L) { _traceAnchor = pId; return; }
        RebuildTrace();
    }

    /// <summary>
    /// 悬停追溯不用 EventTrigger/TipButton 的回调：它们挂在卡片命中层上，先到先得，
    /// 再挂一个 IPointerEnterHandler 只会和 TipButton 抢同一个物体（Q42 那套坑）。
    /// 这里每帧按指针位置查一次空间索引，只在换人时重建链。
    /// </summary>
    private void UpdateHover()
    {
        if (!Input.mousePresent || _dragging || _pinching || _layout == null || _nodeIndex == null || _view.zoom <= 0f)
        {
            if (_hoverId >= 0L) SetHover(-1L);
            return;
        }
        Camera camera = EventCamera();
        if (!RectTransformUtility.RectangleContainsScreenPoint(_viewport, Input.mousePosition, camera))
        {
            if (_hoverId >= 0L) SetHover(-1L);
            return;
        }
        Vector2 local;
        if (!LocalPoint(Input.mousePosition, camera, out local)) return;
        Vector2 world = (local - _view.pan) / _view.zoom;
        _hoverRect = new Rect(world.x - 1f, world.y - 1f, 2f, 2f);
        _hoverHits.Clear();
        _nodeIndex.Query(_hoverRect, _hoverHits);
        long hit = -1L;
        for (int i = 0; i < _hoverHits.Count; i++)
        {
            long id = _nodes[_hoverHits[i]].id;
            if (id <= -1000000L) continue;  // 「…」折叠片只是入口，不做焦点
            hit = id;
            break;
        }
        if (hit != _hoverId) SetHover(hit);
    }

    private void AddSegment(Vector2 pA, Vector2 pB, Color pColor, float pWeight = 0f)
    {
        if ((pB - pA).sqrMagnitude < 0.001f) return;
        _lines.Add(new IndexedRect
        {
            id = _segments.Count,
            bounds = Rect.MinMaxRect(Mathf.Min(pA.x, pB.x) - 1f, Mathf.Min(pA.y, pB.y) - 1f,
                Mathf.Max(pA.x, pB.x) + 1f, Mathf.Max(pA.y, pB.y) + 1f)
        });
        _segments.Add(new LineSegment { a = pA, b = pB, color = pColor, weight = pWeight });
    }

    private void RenderVisible()
    {
        Rect visible = new Rect(-_view.pan.x / _view.zoom, -_view.pan.y / _view.zoom,
            _viewport.rect.width / _view.zoom, _viewport.rect.height / _view.zoom);
        _visibleNodes.Clear();
        _visibleLines.Clear();
        _nodeIndex.Query(visible, _visibleNodes);
        _lineIndex.Query(visible, _visibleLines);
        _visibleIds.Clear();
        if (_view.zoom >= DetailZoom)
            foreach (int index in _visibleNodes) _visibleIds.Add(_nodes[index].id);
        _release.Clear();
        foreach (long id in _active.Keys) if (!_visibleIds.Contains(id)) _release.Add(id);
        foreach (long id in _release)
        {
            ClanLineageNode node = _active[id];
            node.gameObject.SetActive(false);
            _pool.Push(node);
            _active.Remove(id);
        }
        foreach (long id in _visibleIds)
        {
            ClanLineageNode node;
            if (!_active.TryGetValue(id, out node))
            {
                node = _pool.Count > 0 ? _pool.Pop() : ClanLineageNode.Create(_nodeHost, AvatarPrefab(), this);
                node.gameObject.SetActive(true);
                if (IsSpouseId(id))
                {
                    BindSpouse(node, id);
                }
                else if (_collapse != null && _collapse.IsMarker(id))
                {
                    node.BindMarker(id, _collapse.MarkerCount(id), NodeClick);
                }
                else
                {
                    Actor actor = Live(id);
                    KinNode snapshot;
                    if (_graph.nodes.TryGetValue(id, out snapshot))
                    {
                        // 称谓已含同胞说法（兄/弟/姊/妹、庶二兄），不再另拼前缀。
                        string state = NodeState(id, snapshot);
                        node.Bind(id, actor, Name(id), Years(id, snapshot), state,
                            Female(id, snapshot), NodeClick, _siblingIds.Contains(id), false,
                            _adoptedLayer.ContainsKey(id) || LineageLedger.IsAdopted(id), Lifespan(id, snapshot));
                    }
                    else
                        node.Bind(id, actor, Name(id), string.Empty, string.Empty, Female(id, new KinNode()), NodeClick,
                            _siblingIds.Contains(id));
                    if (_identities != null) node.SetIdentity(_identities.Resolve(id, actor));
                }
                _active.Add(id, node);
            }
            ClanLineagePosition pos;
            if (!_layout.positions.TryGetValue(id, out pos) && !_spousePositions.TryGetValue(id, out pos)) continue;
            node.Position(_view.pan + new Vector2(pos.x, pos.y) * _view.zoom, _view.zoom, id == _view.selected);
        }
        // 一个 Graphic 最多 2048 个四边形，避免 Unity UI 的 16-bit 索引上限。
        int batch = 0;
        ClanLineageGeometry graphic = GetGeometry(batch);
        graphic.Begin();
        foreach (int index in _visibleLines)
        {
            if (graphic.Count == ClanLineageGeometry.BatchSize)
            {
                graphic.Commit();
                graphic = GetGeometry(++batch);
                graphic.Begin();
            }
            LineSegment line = _segments[index];
            graphic.Line(_view.pan + line.a * _view.zoom, _view.pan + line.b * _view.zoom, line.color, line.weight);
        }
        if (_view.zoom < DetailZoom)
        {
            IndexedRect? selected = null;
            foreach (int index in _visibleNodes)
            {
                IndexedRect node = _nodes[index];
                if (node.id == _view.selected)
                {
                    selected = node;
                    continue;
                }
                if (graphic.Count == ClanLineageGeometry.BatchSize)
                {
                    graphic.Commit();
                    graphic = GetGeometry(++batch);
                    graphic.Begin();
                }
                Vector2 center = _view.pan + node.bounds.center * _view.zoom;
                graphic.Node(center, Mathf.Max(2f, NodeWidth * _view.zoom), Mathf.Max(2f, NodeHeight * _view.zoom),
                    ClanPanelUi.MutedColor);
            }
            if (selected.HasValue)
            {
                if (graphic.Count == ClanLineageGeometry.BatchSize)
                {
                    graphic.Commit();
                    graphic = GetGeometry(++batch);
                    graphic.Begin();
                }
                Vector2 center = _view.pan + selected.Value.bounds.center * _view.zoom;
                graphic.Node(center, Mathf.Max(4f, NodeWidth * _view.zoom), Mathf.Max(4f, NodeHeight * _view.zoom), SelectColor);
            }
        }
        graphic.Commit();
        for (int i = batch + 1; i < _geometry.Count; i++) _geometry[i].gameObject.SetActive(false);
        RenderLayerLabels();
    }

    private void RenderTrace()
    {
        int batchCount = (_trace.Count + ClanLineageGeometry.BatchSize - 1) / ClanLineageGeometry.BatchSize;
        for (int batch = 0; batch < batchCount; batch++)
        {
            ClanLineageGeometry graphic = GetGeometry(_traceBatches, _traceHost, batch);
            graphic.Begin();
            int start = batch * ClanLineageGeometry.BatchSize;
            int end = Mathf.Min(_trace.Count, start + ClanLineageGeometry.BatchSize);
            for (int i = start; i < end; i++)
            {
                LineSegment trace = _trace[i];
                graphic.Line(_view.pan + trace.a * _view.zoom, _view.pan + trace.b * _view.zoom, trace.color, trace.weight);
            }
            graphic.Commit();
        }
        for (int i = batchCount; i < _traceBatches.Count; i++) _traceBatches[i].gameObject.SetActive(false);
    }

    /// <summary>
    /// 左侧固定世代标尺（1:1 复刻样稿 .layer-gutter + .layer-tick）：
    /// 横向始终钉在视口左缘不随平移漂出，纵向与每层卡片中线 1:1 实时同步浮动与缩放；
    /// 上行标相对焦点的「焦点 / 上N代 / 下N代」，下行在有族法证据时标「第N世」（D87）。
    /// </summary>
    private void RenderLayerLabels()
    {
        if (_gutter == null || _viewport == null || _layout == null || _layout.positions.Count == 0)
        {
            for (int i = 0; i < _layerTicks.Count; i++) _layerTicks[i].rect.gameObject.SetActive(false);
            return;
        }

        _layerBands.Clear();
        foreach (ClanLineagePosition position in _layout.positions.Values)
        {
            Vector3 band;
            if (_layerBands.TryGetValue(position.layer, out band))
            {
                band.x = Mathf.Min(band.x, position.x);
                band.y = Mathf.Min(band.y, position.y);
                band.z = Mathf.Max(band.z, position.y);
                _layerBands[position.layer] = band;
            }
            else
            {
                _layerBands[position.layer] = new Vector3(position.x, position.y, position.y);
            }
        }

        int focusLayer = 0;
        bool hasFocusLayer = false;
        ClanLineagePosition focusPosition;
        if (_layout.positions.TryGetValue(_view.focus, out focusPosition))
        {
            focusLayer = focusPosition.layer;
            hasFocusLayer = true;
        }

        _layerOrder.Clear();
        foreach (int layer in _layerBands.Keys) _layerOrder.Add(layer);
        _layerOrder.Sort();

        float viewH = _viewport.rect.height;
        float tickW = Mathf.Max(32f, _gutterWidth - 6f);
        float focusScreenY = float.NaN;
        if (hasFocusLayer && _layerBands.TryGetValue(focusLayer, out Vector3 focusBand))
        {
            float fy = _view.pan.y + (focusBand.y + focusBand.z) * 0.5f * _view.zoom;
            if (fy >= -24f && fy <= viewH + 24f) focusScreenY = fy;
        }

        const float minTickGap = 36f;
        float lastShownY = float.NegativeInfinity;
        int used = 0;
        for (int i = 0; i < _layerOrder.Count; i++)
        {
            int layer = _layerOrder[i];
            Vector3 band = _layerBands[layer];
            float screenY = _view.pan.y + (band.y + band.z) * 0.5f * _view.zoom;
            if (screenY < -24f || screenY > viewH + 24f) continue;

            bool isFocus = hasFocusLayer && layer == focusLayer;
            // 极小缩放全图时防刻度卡叠成一团；焦点层始终优先保留。
            if (!isFocus)
            {
                if (!float.IsNaN(focusScreenY) && Mathf.Abs(screenY - focusScreenY) < minTickGap) continue;
                if (screenY - lastShownY < minTickGap) continue;
            }
            lastShownY = screenY;

            LayerTick tick = used < _layerTicks.Count ? _layerTicks[used] : MakeLayerTick(tickW);
            used++;

            int delta = layer - focusLayer;
            string rel = isFocus
                ? UiKit.Localize("cn_lineage_layer_focus", "焦点")
                : (delta < 0
                    ? string.Format(UiKit.Localize("cn_lineage_layer_up", "上{0}代"), -delta)
                    : string.Format(UiKit.Localize("cn_lineage_layer_down", "下{0}代"), delta));

            string gen;
            bool hasGen = _layerGenText.TryGetValue(layer, out gen) && !string.IsNullOrEmpty(gen);
            float tickH = hasGen ? 34f : 22f;

            tick.rect.sizeDelta = new Vector2(tickW, tickH);
            tick.rect.anchoredPosition = new Vector2(3f, -screenY);
            tick.relLabel.text = rel;

            if (tick.hasGen != hasGen)
            {
                tick.hasGen = hasGen;
                tick.genLabel.gameObject.SetActive(hasGen);
                Place(tick.relLabel.rectTransform, 3f, hasGen ? 2f : 3f, Mathf.Max(20f, tickW - 5f), hasGen ? 15f : 16f);
            }
            if (hasGen) tick.genLabel.text = gen;

            if (!tick.styled || tick.isFocus != isFocus)
            {
                tick.styled = true;
                tick.isFocus = isFocus;
                tick.leftBar.color = isFocus ? UiPalette.SlabGold : UiPalette.BronzeDim;
                tick.relLabel.color = isFocus ? UiPalette.SlabGold : UiPalette.SlabInkMuted;
                UiFont.Bind(tick.relLabel, isFocus ? UiFontRole.Title : UiFontRole.Body);
            }

            tick.rect.gameObject.SetActive(true);
        }
        for (int i = used; i < _layerTicks.Count; i++) _layerTicks[i].rect.gameObject.SetActive(false);
    }

    private LayerTick MakeLayerTick(float pWidth)
    {
        const float initH = 34f;
        GameObject go = new GameObject("cn_lineage_tick", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(_gutter, false);
        RectTransform rect = go.transform as RectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.sizeDelta = new Vector2(pWidth, initH);

        Image bg = go.GetComponent<Image>();
        bg.color = UiPalette.SlabDeep;
        bg.raycastTarget = false;

        // 顶部 / 右侧 / 底部 1px 深墨框（使用边缘锚定，高度在 22/34 间切换时自动贴齐）
        AddEdgeBorder(rect, "cn_tick_t", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -1f), Vector2.zero, UiPalette.EdgeDark);
        AddEdgeBorder(rect, "cn_tick_b", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f), UiPalette.EdgeDark);
        AddEdgeBorder(rect, "cn_tick_r", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 0f), Vector2.zero, UiPalette.EdgeDark);
        Image leftBar = AddEdgeBorder(rect, "cn_tick_l", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(2f, 0f), UiPalette.BronzeDim);

        float textW = Mathf.Max(20f, pWidth - 5f);
        Text relLabel = UiKit.TextAt(rect, string.Empty, 10, TextAnchor.MiddleCenter,
            UiPalette.SlabInkMuted, 3f, 2f, textW, 15f, UiFontRole.Body);
        relLabel.supportRichText = false;
        relLabel.raycastTarget = false;
        relLabel.horizontalOverflow = HorizontalWrapMode.Overflow;

        Text genLabel = UiKit.TextAt(rect, string.Empty, 9, TextAnchor.MiddleCenter,
            UiPalette.SlabInkFaint, 3f, 17f, textW, 14f, UiFontRole.Body);
        genLabel.supportRichText = false;
        genLabel.raycastTarget = false;
        genLabel.horizontalOverflow = HorizontalWrapMode.Overflow;

        LayerTick tick = new LayerTick
        {
            rect = rect,
            bg = bg,
            leftBar = leftBar,
            relLabel = relLabel,
            genLabel = genLabel,
            hasGen = true
        };
        _layerTicks.Add(tick);
        return tick;
    }

    private static Image AddEdgeBorder(Transform pParent, string pName, Vector2 pAnchorMin, Vector2 pAnchorMax,
                                       Vector2 pOffsetMin, Vector2 pOffsetMax, Color pColor)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);
        RectTransform r = go.transform as RectTransform;
        r.anchorMin = pAnchorMin;
        r.anchorMax = pAnchorMax;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.offsetMin = pOffsetMin;
        r.offsetMax = pOffsetMax;
        Image img = go.GetComponent<Image>();
        img.color = pColor;
        img.raycastTarget = false;
        return img;
    }

    private ClanLineageGeometry GetGeometry(int pIndex)
        => GetGeometry(_geometry, _geometryHost, pIndex);

    private ClanLineageGeometry GetGeometry(List<ClanLineageGeometry> pBatches, Transform pHost, int pIndex)
    {
        while (pBatches.Count <= pIndex)
        {
            GameObject go = Box("cn_lineage_batch", pHost, _viewport.rect.width, _viewport.rect.height);
            ClanLineageGeometry item = go.AddComponent<ClanLineageGeometry>();
            item.raycastTarget = false;
            pBatches.Add(item);
        }
        pBatches[pIndex].gameObject.SetActive(true);
        return pBatches[pIndex];
    }

    private void ReleaseAll()
    {
        foreach (ClanLineageNode node in _active.Values)
        {
            node.gameObject.SetActive(false);
            _pool.Push(node);
        }
        _active.Clear();
    }

    internal static Actor Live(long pId)
    {
        if (World.world == null || World.world.units == null) return null;
        Actor actor = World.world.units.get(pId);
        return actor != null && !actor.isRekt() && actor.data != null && actor.isAlive() ? actor : null;
    }

    private static UiUnitAvatarElement AvatarPrefab()
    {
        if (!_avatarLoaded)
        {
            _avatarLoaded = true;
            _avatarPrefab = Resources.Load<UiUnitAvatarElement>("ui/UnitAvatarElement");
        }
        return _avatarPrefab;
    }

    internal static GameObject Box(string pName, Transform pParent, float pWidth, float pHeight)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform));
        go.transform.SetParent(pParent, false);
        Place(go.transform as RectTransform, 0f, 0f, pWidth, pHeight);
        return go;
    }
    internal static void Place(RectTransform pRect, float pX, float pY, float pWidth, float pHeight)
    {
        pRect.anchorMin = pRect.anchorMax = new Vector2(0f, 1f);
        pRect.pivot = new Vector2(0f, 1f);
        pRect.anchoredPosition = new Vector2(pX, -pY);
        pRect.sizeDelta = new Vector2(pWidth, pHeight);
    }
    internal static Text Label(Transform pParent, string pText, int pSize, float pX, float pY, float pWidth, float pHeight)
    {
        Text text = ClanPanelUi.Label(pParent, pText, pSize, TextAnchor.MiddleLeft, ClanPanelUi.TextColor, pWidth, pHeight);
        text.raycastTarget = false;
        text.supportRichText = false;
        Place(text.rectTransform, pX, pY, pWidth, pHeight);
        return text;
    }
    internal static void MakeButton(Transform pParent, string pText, float pX, float pY, float pWidth, UnityEngine.Events.UnityAction pAction)
    {
        // 原版那颗朱砂红底白字的 SimpleButton 在谱牒这种页面里像十个并排的警报灯，
        // 全窗统一换成漆底 + 金发丝线，字用米色；悬停只提亮底子，不换色相。
        ClanPanelUi.Plate(pParent, "cn_lineage_button", pText, pX, pY, pWidth, 20f, pAction, ClanPanelUi.TextColor);
    }

    private struct IndexedRect { public long id; public Rect bounds; }
    private struct LineSegment { public Vector2 a; public Vector2 b; public Color color; public float weight; }
    private struct SpouseLink { public long mainId; public long spouseId; }

    private sealed class SegToggle
    {
        internal RectTransform rect;
        internal Button button;
        internal Image bg;
        internal Image topLip;
        internal Text label;
        internal float width;
    }

    private sealed class LayerTick
    {
        internal RectTransform rect;
        internal Image bg;
        internal Image leftBar;
        internal Text relLabel;
        internal Text genLabel;
        internal bool hasGen;
        internal bool styled;
        internal bool isFocus;
    }

    /// <summary>按包围盒分割的静态空间索引；长横线不会漏出视口查询，数据无固定上限。</summary>
    private sealed class SpatialIndex
    {
        private struct Branch
        {
            public Rect bounds;
            public int start;
            public int count;
            public int left;
            public int right;
        }

        private sealed class AxisComparer : IComparer<int>
        {
            private readonly List<IndexedRect> _items;
            private readonly bool _horizontal;

            internal AxisComparer(List<IndexedRect> pItems, bool pHorizontal)
            {
                _items = pItems;
                _horizontal = pHorizontal;
            }

            public int Compare(int a, int b)
            {
                Vector2 centerA = _items[a].bounds.center;
                Vector2 centerB = _items[b].bounds.center;
                int order = _horizontal ? centerA.x.CompareTo(centerB.x) : centerA.y.CompareTo(centerB.y);
                return order != 0 ? order : a.CompareTo(b);
            }
        }

        private readonly List<IndexedRect> _items;
        private readonly int[] _order;
        private readonly List<Branch> _branches = new List<Branch>();
        private readonly AxisComparer _x;
        private readonly AxisComparer _y;

        internal SpatialIndex(List<IndexedRect> pItems)
        {
            _items = pItems;
            _order = new int[pItems.Count];
            for (int i = 0; i < _order.Length; i++) _order[i] = i;
            _x = new AxisComparer(pItems, true);
            _y = new AxisComparer(pItems, false);
            if (_order.Length > 0) Build(0, _order.Length);
        }

        private int Build(int pStart, int pCount)
        {
            Rect bounds = _items[_order[pStart]].bounds;
            for (int i = pStart + 1; i < pStart + pCount; i++)
            {
                Rect other = _items[_order[i]].bounds;
                bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, other.xMin), Mathf.Min(bounds.yMin, other.yMin),
                    Mathf.Max(bounds.xMax, other.xMax), Mathf.Max(bounds.yMax, other.yMax));
            }

            int index = _branches.Count;
            Branch branch = new Branch
            {
                bounds = bounds, start = pStart, count = pCount, left = -1, right = -1
            };
            _branches.Add(branch);
            // 16 个以上才继续二分；小于这个数直接线性扫比递归便宜。
            if (pCount > 16)
            {
                Array.Sort(_order, pStart, pCount, bounds.width >= bounds.height ? _x : _y);
                int half = pCount / 2;
                branch.left = Build(pStart, half);
                branch.right = Build(pStart + half, pCount - half);
                _branches[index] = branch;
            }
            return index;
        }

        internal void Query(Rect pBounds, List<int> pResult)
        {
            if (_branches.Count > 0) QueryBranch(0, pBounds, pResult);
        }

        private void QueryBranch(int pIndex, Rect pBounds, List<int> pResult)
        {
            Branch branch = _branches[pIndex];
            if (!branch.bounds.Overlaps(pBounds)) return;
            if (branch.left >= 0)
            {
                QueryBranch(branch.left, pBounds, pResult);
                QueryBranch(branch.right, pBounds, pResult);
                return;
            }
            for (int i = branch.start; i < branch.start + branch.count; i++)
            {
                if (_items[_order[i]].bounds.Overlaps(pBounds)) pResult.Add(_order[i]);
            }
        }
    }
}

/// <summary>挡住视口上的拖动与滚轮，免得整屏谱系图把原版窗口一起拖走。</summary>
/// <summary>
/// 只拦滚轮：别让画布上的滚动去滚外层的 ScrollWindow。
/// 以前它同时实现 IBeginDrag/IDrag/IEndDrag 并 Use()，而它和 ClanLineageCanvas 挂在
/// 同一个 host 上，Unity 取到的第一个 IDragHandler 就是它——拖拽全被吃掉，
/// 画布从来收不到 OnDrag（用户 2026-11-07：「拖的是窗口不是内容」）。
/// </summary>
internal sealed class ClanLineageInputBlocker : MonoBehaviour, IScrollHandler
{
    public void OnScroll(PointerEventData pEvent) { pEvent.Use(); }
}

/// <summary>仅持有可视几何；每批限制的是网格大小，不限制图的数据量。</summary>
internal sealed class ClanLineageGeometry : MaskableGraphic
{
    internal const int BatchSize = 2048;
    private readonly List<Quad> _quads = new List<Quad>();
    internal int Count { get { return _quads.Count; } }
    internal void Begin() { _quads.Clear(); }
    internal void Commit() { SetVerticesDirty(); }

    /// <summary>血统线：默认半宽 0.6（1.2px）；焦点链另传 1.3 加粗一层。</summary>
    internal void Line(Vector2 a, Vector2 b, Color color, float pHalfWidth = 0f)
    {
        Vector2 normal = new Vector2(-(b.y - a.y), b.x - a.x).normalized * (pHalfWidth > 0f ? pHalfWidth : 0.6f);
        _quads.Add(new Quad { a = a - normal, b = a + normal, c = b + normal, d = b - normal, color = color });
    }

    internal void Node(Vector2 center, float width, float height, Color color)
    {
        Vector2 half = new Vector2(width, height) * 0.5f;
        _quads.Add(new Quad
        {
            a = center - half, b = center + new Vector2(half.x, -half.y), c = center + half,
            d = center + new Vector2(-half.x, half.y), color = color
        });
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        foreach (Quad quad in _quads)
        {
            int start = vh.currentVertCount;
            vh.AddVert(new Vector3(quad.a.x, -quad.a.y), quad.color, Vector2.zero);
            vh.AddVert(new Vector3(quad.b.x, -quad.b.y), quad.color, Vector2.zero);
            vh.AddVert(new Vector3(quad.c.x, -quad.c.y), quad.color, Vector2.zero);
            vh.AddVert(new Vector3(quad.d.x, -quad.d.y), quad.color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }

    private struct Quad { public Vector2 a; public Vector2 b; public Vector2 c; public Vector2 d; public Color color; }
}

/// <summary>可复用头像节点（UI 3.4 凸起石牌，保持 80×104 兼容家谱窗），死亡快照只显示原版灰色图标，绝不对死 Actor 调 show。</summary>
internal sealed class ClanLineageNode : MonoBehaviour
{
    private RectTransform _rect;
    private Image _background;
    private UiUnitAvatarElement _avatar;
    private Image _placeholder;
    private Text _name;
    private Text _years;
    private Text _sex;
    private static Font _sex_font;
    private static bool _sex_symbol;
    private Text _state;
    private Text _awards;
    private Button _button;
    private TipButton _tip;
    private GameObject _hit;
    private long _id;
    private Actor _actor;
    private Action<long> _click;
    // 同胞用藕荷描边与旁人分开：宗法里兄弟同辈，但在「我要看这一房」的语境里必须先认出来。
    private bool _sibling;
    // 配偶卫星卡用暖红描边，和血亲（金/藕荷/灰）一眼分开。
    private bool _spouse;
    // 入继者的占位卡：世系里连不上，靠昭穆世次落层，描边用竹绿（宪法 6.6）。
    private bool _adopted;

    // UI 3.4 石牌语言：L+1 RaisedPlinth 净面底 + 顶 3px 身份色条 + 1px 硬边发丝框 + 四边统一染色的头像石龛（已由颜色区分身份，不再加文字印）。
    private Image _band;
    private Image _frameTop;
    private Image _frameBottom;
    private Image _frameLeft;
    private Image _frameRight;
    private Image _portraitTop;
    private Image _portraitBottom;
    private Image _portraitLeft;
    private Image _portraitRight;

    // 选中态不再抢身份色（国王金与选中金会分不清），改成卡片外侧一圈亮白描边。
    private Image _selectTop;
    private Image _selectBottom;
    private Image _selectLeft;
    private Image _selectRight;
    // 选中环与卡片之间的 1px 暗缝：没有它，身份发丝框会和白环粘成一道双描边。
    private GameObject _selectInner;

    // 曾任身份与提示文案：Bind 时清零、SetIdentity 时写入，Position 只读，不每帧算。
    private LineageIdentity _identity;
    private string _personName = string.Empty;
    // 悬停享年：null = 在世（沿用原提示），非空 = 已故，内容为「享年 N」或「享年不详」。
    private string _lifespan;

    /// <summary>整张卡片的命中层：外部手势转发（例如家谱的中键平移）挂在这上面。</summary>
    internal GameObject Hit { get { return _hit; } }

    internal static ClanLineageNode Create(Transform pParent, UiUnitAvatarElement pPrefab, IPanTarget pPan)
    {
        GameObject go = ClanLineageCanvas.Box("cn_lineage_node", pParent, ClanLineageCanvas.NodeWidth,
            ClanLineageCanvas.NodeHeight);
        ClanLineageNode node = go.AddComponent<ClanLineageNode>();
        node._rect = go.transform as RectTransform;
        node._rect.pivot = new Vector2(0.5f, 0.5f);
        node._background = go.AddComponent<Image>();
        node._background.sprite = UiChrome.RaisedPlinth();
        node._background.type = Image.Type.Sliced;
        node._background.color = UiPalette.TabletWood;

        // 顶色条：3 单位高，通栏。色由 Position 按身份给，默认是极淡的一道线。
        GameObject band = ClanLineageCanvas.Box("cn_lineage_band", go.transform, ClanLineageCanvas.NodeWidth, 3f);
        ClanLineageCanvas.Place(band.transform as RectTransform, 0f, 0f, ClanLineageCanvas.NodeWidth, 3f);
        node._band = band.AddComponent<Image>();
        node._band.raycastTarget = false;

        // 1px 边框：四道硬边发丝线（零模糊 Outline）。
        node._frameTop = Line(go.transform, "cn_lineage_frame_t", 0f, 3f, ClanLineageCanvas.NodeWidth, 1f);
        node._frameBottom = Line(go.transform, "cn_lineage_frame_b", 0f, ClanLineageCanvas.NodeHeight - 3f,
            ClanLineageCanvas.NodeWidth, 1f);
        node._frameLeft = Line(go.transform, "cn_lineage_frame_l", 0f, 3f, 1f, ClanLineageCanvas.NodeHeight - 5f);
        node._frameRight = Line(go.transform, "cn_lineage_frame_r", ClanLineageCanvas.NodeWidth - 1f, 3f, 1f,
            ClanLineageCanvas.NodeHeight - 5f);

        // 头像衬底：L-2 深凹石龛（34×34），原版方形像素立绘稳稳嵌进石牌。
        GameObject portraitBg = ClanLineageCanvas.Box("cn_lineage_portrait_bg", go.transform, 34f, 34f);
        ClanLineageCanvas.Place(portraitBg.transform as RectTransform, 23f, 3f, 34f, 34f);
        Image portraitBgImage = portraitBg.AddComponent<Image>();
        portraitBgImage.sprite = UiChrome.RecessWell(true);
        portraitBgImage.type = Image.Type.Sliced;
        portraitBgImage.color = Color.white;
        portraitBgImage.raycastTarget = false;

        node._portraitTop = Line(go.transform, "cn_lineage_portrait_frame", 24f, 4f, 32f, 1f);
        node._portraitBottom = Line(go.transform, "cn_lineage_portrait_frame_b", 24f, 35f, 32f, 1f);
        node._portraitLeft = Line(go.transform, "cn_lineage_portrait_frame_l", 24f, 4f, 1f, 32f);
        node._portraitRight = Line(go.transform, "cn_lineage_portrait_frame_r", 55f, 4f, 1f, 32f);

        // 选中环：卡片外 2.5px 亮白环，紧贴卡缘再压一道 1px 近黑暗缝。
        node._selectTop = Line(go.transform, "cn_lineage_select_t", -6f, -6f, ClanLineageCanvas.NodeWidth + 12f, 2.5f);
        node._selectBottom = Line(go.transform, "cn_lineage_select_b", -6f, ClanLineageCanvas.NodeHeight + 3.5f,
            ClanLineageCanvas.NodeWidth + 12f, 2.5f);
        node._selectLeft = Line(go.transform, "cn_lineage_select_l", -6f, -6f, 2.5f, ClanLineageCanvas.NodeHeight + 12f);
        node._selectRight = Line(go.transform, "cn_lineage_select_r", ClanLineageCanvas.NodeWidth + 3.5f, -6f, 2.5f,
            ClanLineageCanvas.NodeHeight + 12f);
        node._selectTop.color = ClanLineageCanvas.SelectColor;
        node._selectBottom.color = ClanLineageCanvas.SelectColor;
        node._selectLeft.color = ClanLineageCanvas.SelectColor;
        node._selectRight.color = ClanLineageCanvas.SelectColor;

        // 暗缝做成一个容器：开关只动容器，不必记住四条线的引用。
        GameObject seam = ClanLineageCanvas.Box("cn_lineage_select_inner", go.transform,
            ClanLineageCanvas.NodeWidth + 2f, ClanLineageCanvas.NodeHeight + 2f);
        ClanLineageCanvas.Place(seam.transform as RectTransform, -1f, -1f, ClanLineageCanvas.NodeWidth + 2f,
            ClanLineageCanvas.NodeHeight + 2f);
        Color seamColor = new Color(0.05f, 0.05f, 0.04f, 0.9f);
        Line(seam.transform, "cn_lineage_seam_t", 0f, 0f, ClanLineageCanvas.NodeWidth + 2f, 1f).color = seamColor;
        Line(seam.transform, "cn_lineage_seam_b", 0f, ClanLineageCanvas.NodeHeight + 1f,
            ClanLineageCanvas.NodeWidth + 2f, 1f).color = seamColor;
        Line(seam.transform, "cn_lineage_seam_l", 0f, 0f, 1f, ClanLineageCanvas.NodeHeight + 2f).color = seamColor;
        Line(seam.transform, "cn_lineage_seam_r", ClanLineageCanvas.NodeWidth + 1f, 0f, 1f,
            ClanLineageCanvas.NodeHeight + 2f).color = seamColor;
        node._selectInner = seam;
        node._selectTop.gameObject.SetActive(false);
        node._selectBottom.gameObject.SetActive(false);
        node._selectLeft.gameObject.SetActive(false);
        node._selectRight.gameObject.SetActive(false);
        seam.SetActive(false);

        GameObject placeholder = ClanLineageCanvas.Box("cn_lineage_no_portrait", go.transform, 30f, 30f);
        ClanLineageCanvas.Place(placeholder.transform as RectTransform, 25f, 5f, 30f, 30f);
        node._placeholder = placeholder.AddComponent<Image>();
        node._placeholder.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconClanList");
        node._placeholder.color = new Color(0.5f, 0.5f, 0.5f, 0.85f);
        node._placeholder.raycastTarget = false;

        if (pPrefab != null)
        {
            node._avatar = Instantiate(pPrefab, go.transform);
            node._avatar.show_banner_kingdom = false;
            node._avatar.show_banner_clan = false;
            RectTransform avatarRect = node._avatar.transform as RectTransform;
            avatarRect.anchorMin = new Vector2(0.5f, 1f);
            avatarRect.anchorMax = new Vector2(0.5f, 1f);
            avatarRect.pivot = new Vector2(0.5f, 0.5f);
            avatarRect.anchoredPosition = new Vector2(0f, -20f);

            RectTransform prefabRect = pPrefab.transform as RectTransform;
            float side = prefabRect == null ? 50f : Mathf.Max(prefabRect.rect.width, prefabRect.rect.height);
            node._avatar.transform.localScale = Vector3.one * (32f / Mathf.Max(1f, side));
            foreach (Graphic graphic in node._avatar.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            foreach (Button button in node._avatar.GetComponentsInChildren<Button>(true)) button.enabled = false;
            foreach (TipButton tip in node._avatar.GetComponentsInChildren<TipButton>(true)) tip.enabled = false;
        }

        // 性别徽记（♂／♀）位于头像右侧空位，12 号高 18 不碰姓名行。
        node._sex = ClanLineageCanvas.Label(go.transform, string.Empty, 12, 58f, 11f, 21f, 18f);
        node._sex.alignment = TextAnchor.MiddleRight;
        node._sex.raycastTarget = false;

        // 头像下单列勋爵，姓名和跨族关系各保留两行。
        node._awards = ClanLineageCanvas.Label(go.transform, string.Empty, 8, 2f, 37f, 76f, 14f);
        node._awards.alignment = TextAnchor.MiddleCenter;
        node._awards.color = UiPalette.SlabGold;
        node._awards.horizontalOverflow = HorizontalWrapMode.Overflow;
        node._awards.verticalOverflow = VerticalWrapMode.Truncate;
        node._awards.raycastTarget = false;
        node._name = ClanLineageCanvas.Label(go.transform, string.Empty, 10, 2f, 51f, 76f, 26f);
        node._name.alignment = TextAnchor.MiddleCenter;
        node._name.horizontalOverflow = HorizontalWrapMode.Wrap;
        node._name.verticalOverflow = VerticalWrapMode.Truncate;
        node._name.lineSpacing = ClanLineageCanvas.NameLineSpacing;

        node._years = ClanLineageCanvas.Label(go.transform, string.Empty, 8, 2f, 77f, 76f, 12f);
        node._years.alignment = TextAnchor.MiddleCenter;
        node._years.color = UiPalette.SlabInkMuted;

        node._state = ClanLineageCanvas.Label(go.transform, string.Empty, 8, 2f, 89f, 76f, 26f);
        node._state.alignment = TextAnchor.MiddleCenter;
        node._state.color = UiPalette.SlabInkMuted;
        node._state.horizontalOverflow = HorizontalWrapMode.Wrap;
        node._state.verticalOverflow = VerticalWrapMode.Truncate;

        // 命中区盖住整张卡片
        GameObject hit = ClanLineageCanvas.Box("cn_lineage_hit", go.transform, ClanLineageCanvas.NodeWidth,
            ClanLineageCanvas.NodeHeight);
        node._hit = hit;
        Image hitImage = hit.AddComponent<Image>();
        hitImage.color = new Color(0f, 0f, 0f, 0.01f);
        node._button = hit.AddComponent<Button>();
        node._button.targetGraphic = hitImage;
        node._button.onClick.AddListener(delegate
        {
            if (node._click != null) node._click(node._id);
        });

        node._tip = hit.AddComponent<TipButton>();
        node._tip.hoverAction = delegate
        {
            string ancestry = (pPan as ClanLineageCanvas)?.RelationshipSummary(node._id);
            string offices = node._identity == null ? string.Empty : string.Join("\n", node._identity.lines.ToArray());
            // 已故者即使没有身份与亲属摘要，也要让玩家看到这一行「享年」；
            // 在世者保持原样：有身份/关系才用账本提示，否则走原版人物提示。
            if (node._lifespan != null || !string.IsNullOrEmpty(ancestry) || offices.Length > 0)
            {
                List<string> parts = new List<string>();
                if (offices.Length > 0) parts.Add(offices);
                if (!string.IsNullOrEmpty(ancestry)) parts.Add(ancestry);
                if (!string.IsNullOrEmpty(node._lifespan)) parts.Add(node._lifespan);
                TooltipData data = new TooltipData();
                data.tip_name = string.IsNullOrEmpty(node._personName) ? node._name.text : node._personName;
                data.tip_description = string.Join("\n", parts.ToArray());
                Tooltip.show(hit, "tip", data);
                return;
            }
            if (node._actor == null || node._actor.isRekt() || !node._actor.isAlive()) return;
            node._actor.showTooltip(hit.transform);
        };
        KinPanRelay.Attach(hit, pPan);
        UiKit.ApplyFont(go.transform);
        return node;
    }

    /// <summary>发丝线：颜色由 Position 统一给，这里只摆位置。</summary>
    private static Image Line(Transform pParent, string pName, float pX, float pY, float pWidth, float pHeight)
    {
        GameObject go = ClanLineageCanvas.Box(pName, pParent, pWidth, pHeight);
        ClanLineageCanvas.Place(go.transform as RectTransform, pX, pY, pWidth, pHeight);
        Image image = go.AddComponent<Image>();
        image.raycastTarget = false;
        return image;
    }

    /// <summary>性别徽记：字体确有 ♂／♀ 才画符号（D203），缺字形退回汉字。</summary>
    internal static string SexMark(Text pLabel, bool pFemale)
    {
        Font font = pLabel == null ? null : pLabel.font;
        if (font != _sex_font)
        {
            _sex_font = font;
            _sex_symbol = font != null && font.HasCharacter('♂') && font.HasCharacter('♀');
        }

        if (_sex_symbol) return pFemale ? "♀" : "♂";
        return pFemale ? UiKit.Localize("cn_sex_female", "女") : UiKit.Localize("cn_sex_male", "男");
    }

    internal void Bind(long pId, Actor pActor, string pName, string pYears, string pState, bool pFemale,
                       Action<long> pClick, bool pSibling = false, bool pSpouse = false, bool pAdopted = false,
                       string pLifespan = null)
    {
        _id = pId;
        _actor = pActor;
        _click = pClick;
        _sibling = pSibling;
        _spouse = pSpouse;
        _adopted = pAdopted;
        SetIdentity(null);
        _personName = pName ?? string.Empty;
        _lifespan = pLifespan;
        _sex.gameObject.SetActive(true);
        _sex.text = SexMark(_sex, pFemale);
        _sex.color = pFemale ? UiPalette.Alpha(UiPalette.LineageFemale, 0.95f) : UiPalette.Alpha(UiPalette.LineageMale, 0.95f);
        _name.fontSize = (int)ClanLineageCanvas.NameSize;
        _name.text = UiTextFit.Wrap(pName, ClanLineageCanvas.NodeWidth - 6f, ClanLineageCanvas.NameSize, 2);
        _years.text = pYears;
        _state.text = FitLines(pState, ClanLineageCanvas.NodeWidth - 6f, ClanLineageCanvas.StateSize);
        _state.color = UiPalette.SlabInkMuted;
        _name.color = pActor == null ? UiPalette.SlabInkMuted : UiPalette.SlabInk;
        _placeholder.gameObject.SetActive(pActor == null || _avatar == null);
        if (_avatar != null)
        {
            _avatar.gameObject.SetActive(pActor != null);
            if (pActor != null) _avatar.show(pActor);
        }
        // 3.4 净面乌木 / 暗石不透明底（与 RaisedPlinth 9-Slice 叠加），防底线透出。
        _background.color = pActor == null ? UiPalette.SlabRowOdd : UiPalette.TabletWood;
    }

    /// <summary>写入曾任身份（王/宗子/摄理/领主）；每张卡只 Bind 时算一次，复用池里的旧值必须先清。</summary>
    internal void SetIdentity(LineageIdentity pIdentity)
    {
        _identity = pIdentity != null && pIdentity.Has ? pIdentity : null;
        _awards.text = _identity?.awards ?? string.Empty;
        if (_awards.text.Length == 0) return;
        _awards.fontSize = (int)ClanLineageCanvas.StateSize;
        float available = ClanLineageCanvas.NodeWidth - 6f;
        float width = _awards.preferredWidth;
        if (width > available)
            _awards.fontSize = Mathf.Max(1, Mathf.FloorToInt(ClanLineageCanvas.StateSize * available / width));
    }

    /// <summary>同代过载折叠成的「…」卡片：只留一个展开提示，不画头像也不显示生卒。</summary>
    internal void BindMarker(long pId, int pCount, Action<long> pClick)
    {
        _id = pId;
        _actor = null;
        _click = pClick;
        _sibling = false;
        _spouse = false;
        _adopted = false;
        SetIdentity(null);
        _personName = string.Empty;
        _lifespan = null;
        _name.fontSize = 14;
        _name.text = "…";
        _name.color = UiPalette.SlabGold;
        _sex.gameObject.SetActive(false);
        _years.text = string.Empty;
        _state.text = "+" + pCount;
        _state.color = UiPalette.SlabGold;
        _placeholder.gameObject.SetActive(false);
        if (_avatar != null) _avatar.gameObject.SetActive(false);
        _background.color = UiPalette.SlabButtonGold;
    }

    internal void Position(Vector2 pPoint, float pZoom, bool pSelected)
    {
        _rect.anchoredPosition = new Vector2(pPoint.x, -pPoint.y);
        _rect.localScale = Vector3.one * pZoom;
        Color accent;
        if (_id <= -1000000L) accent = new Color(0.55f, 0.45f, 0.2f, 0.9f);
        // 曾任身份优先于关系色与选中色：国王金 > 宗子紫 > 摄理青灰 > 领主银。
        else if (_identity != null && _identity.tier != LineageIdentityTier.None) accent = _identity.Accent;
        // 入继：确实是本族宗子，但谱上接不到任何人，颜色要说出这层区别（宪法 6.6）。
        else if (_adopted) accent = UiPalette.Adopted;
        else if (_spouse) accent = new Color(0.80f, 0.50f, 0.46f, 0.95f);
        else if (_sibling) accent = UiPalette.Alpha(UiPalette.LineageFemale, 0.95f);
        else if (_actor == null) accent = UiPalette.SlabInkFaint;
        else if (_actor.isKing()) accent = UiPalette.Gold;
        else if (_actor.isCityLeader()) accent = UiPalette.IdentityLord;
        else if (_actor.clan != null && _actor.clan.getChief() == _actor) accent = UiPalette.Bronze;
        else accent = UiPalette.BronzeDim;

        _band.color = new Color(accent.r, accent.g, accent.b, Mathf.Max(0.24f, accent.a * 0.90f));
        Color hair = new Color(accent.r, accent.g, accent.b,
            Mathf.Max(0.16f, accent.a * 0.50f) * (pSelected ? 0.25f : 1f));
        _frameTop.color = hair;
        _frameBottom.color = hair;
        _frameLeft.color = hair;
        _frameRight.color = hair;
        Color portraitEdge = new Color(accent.r, accent.g, accent.b, Mathf.Max(0.26f, accent.a * 0.62f));
        _portraitTop.color = portraitEdge;
        _portraitBottom.color = portraitEdge;
        _portraitLeft.color = portraitEdge;
        _portraitRight.color = portraitEdge;

        // 选中只加外侧亮白环，不覆盖身份色。
        _selectTop.gameObject.SetActive(pSelected);
        _selectBottom.gameObject.SetActive(pSelected);
        _selectLeft.gameObject.SetActive(pSelected);
        _selectRight.gameObject.SetActive(pSelected);
        if (_selectInner != null) _selectInner.SetActive(pSelected);
    }

    /// <summary>身份行可能是两行（称谓 / 跨族 · 氏族名）：逐行截断，各留各的省略号，不合成一截。</summary>
    private static string FitLines(string pText, float pWidth, float pFontSize)
    {
        if (string.IsNullOrEmpty(pText)) return string.Empty;
        string[] lines = pText.Split('\n');
        for (int i = 0; i < lines.Length; i++) lines[i] = UiTextFit.Truncate(lines[i], pWidth, pFontSize);
        return string.Join("\n", lines);
    }
}
