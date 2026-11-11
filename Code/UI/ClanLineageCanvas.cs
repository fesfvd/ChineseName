using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using NeoModLoader.General.UI.Prefabs;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>完整始祖后代图的独立视口。数据不截断，只实例化可见且可读的头像。
/// 缩略视图以批量几何显示全部可见节点，点击可恢复到可读尺寸。</summary>
internal sealed class ClanLineageCanvas : MonoBehaviour, IInitializePotentialDragHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler, IPointerClickHandler
{
    internal const float NodeWidth = 80f;
    // 76 → 88：多挤出一行「生卒年」。卡片仿 FamilyTree 那种信息密度（姓名／生卒／身份），
    // 但只加这一行——再加就变成小作文，一屏反而看不清谁是谁。
    internal const float NodeHeight = 104f;
    // 层间距 = 相邻两代卡片中心的距离。88 高的卡片配 158 的步长，代与代之间留出 70 的空档，
    // 才够画「父 → 横线 → 子」的三段肘线；早先 108 只剩 20，所有横线挤在同一条缝里。
    private const float LayerGap = 172f;
    private const float DetailZoom = 0.65f;

    /// <summary>
    /// 视口左侧留给层栏标签的宽度（屏幕像素）。层标签画在整层卡片的外侧左缘之外（Q19/Q30），
    /// 不留这条沟，铺满宽度时标签会被视口边缘裁掉一半、或者反过来压在卡片上。
    /// </summary>
    private const float LayerGutter = 26f;
    private RectTransform _host;
    private RectTransform _viewport;
    private Transform _nodeHost;
    private Transform _geometryHost;
    private Text _rootLabel;
    private Text _resultLabel;
    private Text _countLabel;
    private Text _details;
    private Text _scopeLabel;
    private InputField _search;
    private Action<long> _openActor;
    internal Action _openWindow;
    private long _focusId = -1L;
    private int _focusUp = 2;
    private int _focusDown = 2;
    private readonly List<long> _history = new List<long>();
    private bool _overview;
    private ClanLineageScope _scope;
    private ClanLineageCollapse _collapse;
    private List<ClanLineageEdge> _edges;
    // 层号 → 已点开几批「…」。换族/回始祖时清空，同族重开保留。
    private readonly Dictionary<int, int> _layerExtra = new Dictionary<int, int>();
    private long _lastClickId = -1L;
    private float _lastClickTime;

    // 单击换焦点会重排布局，节点在指针下移走：延后一拍执行，双击才打得中同一个人
    // （AGENTS 十二节的 0.28 秒约定；改单击/双击/换焦点要一起动）。
    private const float ClickDelay = 0.28f;

    // 双击判定窗口不得超过延迟：0.28 秒之后才来的第二击，单击已经执行、节点已经移走，
    // 落在原位的第二击拾取不到同一个人。旧版这里写 0.4f，等于留了一段永远用不上的窗口。
    private const float DoubleClickWindow = ClickDelay;

    private long _pendingClickId = -1L;
    private float _pendingClickTime;
    // 延迟动作是从画布空间拾取（缩略态）来的：收尾要「定位到可读档位」，而不是只换焦点。
    private bool _pendingFromCanvas;
    private Clan _clan;
    // 身份描边与悬停提示的数据源：打开/刷新谱面时建一次，不在每帧扫城市与账本。
    private LineageIdentityIndex _identities;
    private KinGraph _archive;
    private ClanLineageGraph _graph;
    private ClanLineageLayout _layout;
    private bool _missingFounder;
    private long _selected = -1L;
    // 「只看此支」「兄弟姐妹」两个开关。前者把视野收到某人的后代加回始祖的那条路径，
    // 后者把同父或同母的同胞并进视野并描藕荷边；两个都在 scope 建好之后立刻裁剪，
    // 于是折叠仍然作用在「已经筛过的这一群人」上，而不是先折叠再筛。
    private bool _branchOnly;
    private long _branchRoot = -1L;
    private bool _siblingsOn;
    private readonly Dictionary<long, string> _siblingTerms = new Dictionary<long, string>();
    private Button _branchButton;
    private Button _siblingButton;
    private Button _overviewButton;
    private string _overviewText = string.Empty;
    // 配偶开关：打开后把每个人的历任配偶作为卫星卡片挂在本人右侧。
    // 卡片不进入 scope/collapse（他们不是宗亲），只参与索引与绘制。
    private bool _spousesOn;
    private Button _spouseButton;
    private string _branchText = string.Empty;
    private string _siblingText = string.Empty;
    private string _spouseText = string.Empty;
    // 主图节点的完整子女表（含折叠/视野外的后代）。称谓与排行必须按真实关系算，
    // 不能按当前可见的那一小块算，否则同一人在不同焦点下会一会儿「长子」一会儿「旁支」。
    private readonly Dictionary<long, List<long>> _allChildrenOf = new Dictionary<long, List<long>>();
    // 完整图上的单亲索引（父系优先），用于相对称谓；和绘制连线用的 _parentOf 分开。
    private readonly Dictionary<long, long> _allParentOf = new Dictionary<long, long>();
    private readonly Dictionary<int, List<long>> _descendantRows = new Dictionary<int, List<long>>();
    private readonly Dictionary<long, List<long>> _spouseIds = new Dictionary<long, List<long>>();
    private readonly Dictionary<long, ClanLineagePosition> _spousePositions = new Dictionary<long, ClanLineagePosition>();
    private readonly List<SpouseLink> _spouseLinks = new List<SpouseLink>();
    private int _spouseSlotCount;
    // 每条谱系层左侧的「上 N 代 / 焦点 / 下 N 代」标签（见 RenderLayerLabels）。
    private readonly Dictionary<int, Vector3> _layerBands = new Dictionary<int, Vector3>();
    private readonly List<Text> _layerLabels = new List<Text>();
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
        new Color(0.55f, 0.73f, 0.86f, 0.92f), // 天青
        new Color(0.62f, 0.81f, 0.64f, 0.92f), // 竹绿
        new Color(0.87f, 0.62f, 0.70f, 0.92f), // 藕荷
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
    private Vector2 _pan;
    private Vector2 _lastPointer;
    private Vector2 _lastSize;
    private float _zoom = 1f;
    private bool _dirty;
    private bool _fitPending;
    private bool _dragging;
    private float _suppressClickUntil;
    private readonly HashSet<int> _touches = new HashSet<int>();
    private bool _pinching;
    private float _pinchDistance;
    private Vector2 _pinchCenter;
    private static UiUnitAvatarElement _avatarPrefab;
    private static bool _avatarLoaded;

    /// <summary>
    /// 兼容入口：世系图内几十处调用都走它。真正的取词与兜底在 UiKit.Localize，
    /// 这里保留一层只是不想为一个改名动几十行调用点（2026-11-08 审查：六份 L() 收到一处）。
    /// </summary>
    internal static string L(string pKey, string pFallback)
    {
        return UiKit.Localize(pKey, pFallback);
    }


    /// <summary>工具栏总高：搜索行 / 五个按钮 / 三个按钮 / 焦点行，四行各 20 + 4 间距。</summary>
    // 四行工具栏：搜索 / 导航 / 代际 / 亲属与开关。原 92 是三行的高度。
    internal const float ChromeHeight = 116f;

    /// <summary>
    /// 视口下方第一行：五色图例（Q32 之前它压在视口下沿，与手势提示同一 y，两条字互相压）。
    /// 现在单独占一行，图例与提示各归各行。
    /// </summary>
    internal const float LegendHeight = 16f;

    /// <summary>视口下方第二行状态文字（手势提示、搜索结果、关系缺失说明）。</summary>
    internal const float StatusHeight = 18f;

    internal static float TotalHeight(float pViewportHeight)
    {
        return pViewportHeight + ChromeHeight + LegendHeight + StatusHeight;
    }

    /// <summary>工具区+视口+状态行的整体根。调用方要挪动这块画布（例如放进大窗的标题条下面），
    /// 必须挪这个根，而不是 <c>_viewport</c>——视口只是根里偏 ChromeHeight 的一层。</summary>
    internal RectTransform Host { get { return _host; } }

    internal static ClanLineageCanvas Create(Transform pParent, float pWidth, float pViewportHeight,
                                              Action<long> pOpenActor, bool pWindowButton = false)
    {
        float totalHeight = TotalHeight(pViewportHeight);
        GameObject host = Box("cn_lineage_canvas", pParent, pWidth, totalHeight);
        host.AddComponent<ClanLineageInputBlocker>();
        LayoutElement element = host.AddComponent<LayoutElement>();
        element.preferredHeight = totalHeight;
        element.minHeight = totalHeight;
        GameObject viewport = Box("cn_lineage_viewport", host.transform, pWidth, pViewportHeight);
        Place(viewport.transform as RectTransform, 0f, ChromeHeight, pWidth, pViewportHeight);
        Image background = viewport.AddComponent<Image>();
        background.color = ClanPanelUi.RowColor;
        viewport.AddComponent<RectMask2D>();
        // 组件挂在画布根上，不挂视口：大窗里要挪动的是这一层（Host），
        // 挂在视口上会让整个工具区留在 frame 原点、被标题条压住——D29 的「搜索/关闭重叠」就是这么来的。
        ClanLineageCanvas view = host.AddComponent<ClanLineageCanvas>();
        view._host = host.transform as RectTransform;
        view._viewport = viewport.transform as RectTransform;
        view._openActor = pOpenActor;
        view._geometryHost = Box("cn_lineage_geometry", viewport.transform, pWidth, pViewportHeight).transform;
        view._nodeHost = Box("cn_lineage_nodes", viewport.transform, pWidth, pViewportHeight).transform;
        view.BuildChrome(host.transform, pWidth, pViewportHeight, pWindowButton);
        return view;
    }

    /// <summary>
    /// 视口下方独占一行的图例：宗法四档 + 折叠标记（Q32）。
    ///
    /// 上一版把它画在视口内部的下沿（<c>pHeight - 16</c>），而手势提示画在视口外面同一条 y 上，
    /// 视口一缩放两行就压在一起；现在图例是根上独立的一行，高度算进 <see cref="TotalHeight"/>，
    /// 与状态行各占一行、永不相交。窗窄（手机竖屏）时仍不画，但要占位，免得状态行跟着跳。
    /// </summary>
    private void BuildLegend(Transform pHost, float pWidth, float pHeight)
    {
        if (pWidth < 420f) return;

        GameObject strip = Box("cn_lineage_legend", pHost, pWidth, LegendHeight);
        Place(strip.transform as RectTransform, 0f, ChromeHeight + pHeight, pWidth, LegendHeight);
        Image background = strip.AddComponent<Image>();
        background.color = new Color(0.05f, 0.05f, 0.04f, 0.55f);
        background.raycastTarget = false;

        Color[] colors =
        {
            ClanTierColor.Home, ClanTierColor.Royal, ClanTierColor.Major, ClanTierColor.Minor,
            new Color(0.55f, 0.45f, 0.2f, 0.9f),
            UiPalette.Gold, UiPalette.IdentityChief, UiPalette.IdentityLord
        };
        string[] labels =
        {
            L("cn_lineage_legend_home", "本宗"), L("cn_lineage_legend_royal", "君统"),
            L("cn_lineage_legend_major", "大宗"), L("cn_lineage_legend_minor", "小宗"),
            L("cn_lineage_legend_fold", "折叠"),
            L("cn_lineage_legend_king", "国王"), L("cn_lineage_legend_chief", "宗子"),
            L("cn_lineage_legend_lord", "领主")
        };

        float x = 6f;
        for (int i = 0; i < colors.Length; i++)
        {
            GameObject swatch = Box("cn_lineage_legend_dot", strip.transform, 6f, 6f);
            Place(swatch.transform as RectTransform, x, 5f, 6f, 6f);
            Image dot = swatch.AddComponent<Image>();
            dot.color = colors[i];
            dot.raycastTarget = false;

            Text label = Label(strip.transform, labels[i], 8, x + 9f, 1f, 40f, 14f);
            label.color = ClanPanelUi.MutedColor;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            x += 9f + labels[i].Length * 9f + 12f;
        }
    }

    /// <summary>
    /// 自绘工具栏。四行压在一起（原来五行加两行换行说明，光工具区就占掉小窗的一半高度）：
    /// 搜索 / 视图与缩放 / 展开与定位 / 焦点说明，视口从 92px 处开始。
    /// </summary>
    private void BuildChrome(Transform pHost, float pWidth, float pHeight, bool pWindowButton)
    {
        GameObject input = Box("cn_lineage_search", pHost, pWidth - 48f, 20f);
        Image bg = input.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.28f);
        _search = input.AddComponent<InputField>();
        Text text = Label(input.transform, string.Empty, 9, 4f, 1f, pWidth - 56f, 18f);
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        input.AddComponent<RectMask2D>();
        _search.textComponent = text;
        Text placeholder = Label(input.transform, L("cn_lineage_search_hint", "已记录人物姓名 / ID"), 9,
            4f, 1f, pWidth - 56f, 18f);
        placeholder.color = ClanPanelUi.MutedColor;
        _search.placeholder = placeholder;
        _search.targetGraphic = bg;
        _search.onEndEdit.AddListener(delegate { Search(false); });

        // 输入框四边收一道极淡的金线：样稿里它是「框」，不是一块黑底。
        float inputWidth = pWidth - 48f;
        Hairline(input.transform, 0f, 0f, inputWidth, ClanPanelUi.RuleDimColor);
        Hairline(input.transform, 0f, 19f, inputWidth, ClanPanelUi.RuleDimColor);
        VLine(input.transform, 0f, 1f, 18f, ClanPanelUi.RuleDimColor);
        VLine(input.transform, inputWidth - 1f, 1f, 18f, ClanPanelUi.RuleDimColor);

        MakeButton(pHost, L("cn_lineage_search", "搜索"), pWidth - 44f, 0f, 44f, delegate { Search(false); });

        float w = (pWidth - 16f) / 5f;
        MakeButton(pHost, L("cn_lineage_back", "返回"), 0f, 24f, w, Back);
        MakeButton(pHost, L("cn_lineage_founder", "回始祖"), w + 4f, 24f, w,
            delegate { if (_graph != null) Locate(_graph.founderId); });
        _overviewText = L("cn_lineage_fit", "全图");
        _overviewButton = ClanPanelUi.Plate(pHost, "cn_lineage_overview", _overviewText,
            (w + 4f) * 2f, 24f, w, 20f, OverviewToggle, ClanPanelUi.TextColor);
        MakeButton(pHost, "−", (w + 4f) * 3f, 24f, w,
            delegate { ZoomAt(_viewport.rect.size * 0.5f, _zoom / 1.25f); });
        MakeButton(pHost, "+", (w + 4f) * 4f, 24f, w,
            delegate { ZoomAt(_viewport.rect.size * 0.5f, _zoom * 1.25f); });

        // 第三行：代际控制。上/下各两个键，后面是当前范围（上 N / 下 M）。
        int scope_columns = 6;
        float q = (pWidth - 4f * (scope_columns - 1)) / scope_columns;
        MakeButton(pHost, L("cn_lineage_more_up_minus", "上代−"), 0f, 48f, q,
            delegate { Expand(-1, 0); });
        MakeButton(pHost, L("cn_lineage_more_up", "上代+"), q + 4f, 48f, q,
            delegate { Expand(1, 0); });
        MakeButton(pHost, L("cn_lineage_more_down_minus", "下代−"), (q + 4f) * 2f, 48f, q,
            delegate { Expand(0, -1); });
        MakeButton(pHost, L("cn_lineage_more_down", "下代+"), (q + 4f) * 3f, 48f, q,
            delegate { Expand(0, 1); });
        _scopeLabel = Label(pHost, string.Empty, 8, (q + 4f) * 4f, 48f,
            Mathf.Max(60f, pWidth - (q + 4f) * 4f), 20f);
        _scopeLabel.alignment = TextAnchor.MiddleLeft;
        _scopeLabel.color = ClanPanelUi.MutedColor;
        _scopeLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        UpdateScopeLabel();

        // 第四行：视图开关。父母跳转已去掉——世系图本来就把上下代排出来了，
        // 再放两个只服务当前选中者的按钮，等于把「图」又变回「一次看一个人」。
        // 配偶改为开关：打开后整张图里每个人的历任配偶都挂出来，而不是只查当前一人的现任。
        int relation_columns = pWindowButton ? 5 : 4;
        float r = (pWidth - 4f * (relation_columns - 1)) / relation_columns;
        _spouseText = L("cn_kin_spouse", "配偶");
        _spouseButton = ClanPanelUi.Plate(pHost, "cn_lineage_spouses", _spouseText,
            0f, 72f, r, 20f, ToggleSpouses, ClanPanelUi.TextColor);
        MakeButton(pHost, L("cn_lineage_locate_selected", "定位所选"), r + 4f, 72f, r,
            LocateSelected);
        // 三个开关都要能改配色与标记（开着实心点、关着空心点），所以走 ClanPanelUi.Plate 拿回 Button。
        _branchText = L("cn_lineage_branch", "只看此支");
        _branchButton = ClanPanelUi.Plate(pHost, "cn_lineage_branch", _branchText,
            (r + 4f) * 2f, 72f, r, 20f, ToggleBranch, ClanPanelUi.TextColor);
        _siblingText = L("cn_lineage_siblings", "兄弟姐妹");
        _siblingButton = ClanPanelUi.Plate(pHost, "cn_lineage_siblings", _siblingText,
            (r + 4f) * 3f, 72f, r, 20f, ToggleSiblings, ClanPanelUi.TextColor);
        if (pWindowButton)
            MakeButton(pHost, L("cn_lineage_large", "放大"), (r + 4f) * 4f, 72f, r,
                delegate { if (_openWindow != null) _openWindow(); });

        // 焦点说明只留一行，长的部分截断；它本来就只是「我现在看的是谁」的提示。
        _rootLabel = Label(pHost, string.Empty, 8, 0f, 96f, Mathf.Max(60f, pWidth - 74f), 18f);
        _rootLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        _rootLabel.verticalOverflow = VerticalWrapMode.Truncate;
        _resultLabel = Label(pHost, string.Empty, 8, Mathf.Max(60f, pWidth - 74f), 96f, 74f, 18f);
        _resultLabel.alignment = TextAnchor.MiddleRight;
        _resultLabel.horizontalOverflow = HorizontalWrapMode.Wrap;

        // 状态行放在图例行下面、大窗的底部：手势提示与「关系资料不完整」这类短消息都走这里。
        // 左内边距 6：窗框四角的刻线从离角 13 起画，文字从 6 起排会压到刻线（Q32）。
        float statusY = ChromeHeight + pHeight + LegendHeight;
        _details = Label(pHost, L("cn_lineage_gestures", "拖动画布平移 · 滚轮/双指缩放 · 单击换焦点 · 双击查看"),
            8, 6f, statusY, Mathf.Max(80f, pWidth - 156f), StatusHeight - 2f);
        _details.verticalOverflow = VerticalWrapMode.Truncate;

        // 状态行右端的「第 N 世 · 共 N 人」：样稿用来告诉你现在站在哪一代。
        _countLabel = Label(pHost, string.Empty, 8, Mathf.Max(0f, pWidth - 148f), statusY, 142f, StatusHeight - 2f);
        _countLabel.alignment = TextAnchor.MiddleRight;
        _countLabel.color = ClanPanelUi.MutedColor;

        BuildLegend(pHost, pWidth, pHeight);

        if (!pWindowButton) return;
    }

    internal void Show(Clan pClan)
    {
        bool same = _clan == pClan && _archive == LineageLedger.Graph;
        LineageLedger.CaptureClanKin(pClan);
        long founder = pClan == null || pClan.data == null ? -1L : pClan.data.founder_actor_id;

        // 原版氏族记录里的始祖可能早于账本：用氏族自带的姓名与「已故」占位，
        // 让谱仍从确定的始祖往下展开，同时把「始祖身份缺失」标出来。
        KinNode? founderOverride = null;
        bool missing = false;
        if (founder >= 0L && !LineageLedger.Graph.TryGet(founder, out _))
        {
            founderOverride = new KinNode
            {
                id = founder, name = pClan.data.founder_actor_name ?? string.Empty, alive = false,
                father = -1L, mother = -1L, parent1 = -1L, parent2 = -1L,
                birth = KinNode.UNKNOWN_BIRTH, deathYear = KinNode.UNKNOWN_BIRTH
            };
            missing = true;
        }

        ShowGraph(pClan, LineageLedger.Graph, founder, founderOverride, missing, -1L, same);
    }

    /// <summary>
    /// 按账本快照展开某位始祖的宗谱（本纪 / 家谱的死者入口）。
    ///
    /// 不要求活着的 Clan，也不从氏族名反猜 clanId：始祖由调用方按账本确定；
    /// 图里若已没有这位始祖，就由 pFounderOverride 提供一个只读占位根，
    /// 或者由调用方传 -1 让界面显示「始祖身份缺失」。
    /// </summary>
    internal void ShowSnapshot(KinGraph pArchive, long pFounder, KinNode? pFounderOverride, long pFocusId)
    {
        ShowGraph(null, pArchive, pFounder, pFounderOverride, false, pFocusId, false);
    }

    private void ShowGraph(Clan pClan, KinGraph pArchive, long pFounder, KinNode? pFounderOverride,
                           bool pMissingFounder, long pWantedFocus, bool pSame)
    {
        _clan = pClan;
        _identities = new LineageIdentityIndex(pClan);
        // 已实例化的卡不会因为重开窗口而重新 Bind，这里把身份按新索引刷一遍，免得留着旧描边。
        foreach (KeyValuePair<long, ClanLineageNode> pair in _active)
            pair.Value.SetIdentity(_identities.Resolve(pair.Key, Live(pair.Key)));
        _archive = pArchive ?? LineageLedger.Graph;
        _missingFounder = pMissingFounder;
        _graph = pFounderOverride.HasValue
            ? ClanLineageGraph.Build(_archive, pFounder, pFounderOverride.Value)
            : ClanLineageGraph.Build(_archive, pFounder);

        // 焦点：同一氏族重开保留当前焦点；换族/换入口时用指定焦点，没有就用始祖。
        bool focusValid = _focusId >= 0L && _graph.nodes.ContainsKey(_focusId);
        if (!pSame || !focusValid)
        {
            long wanted = pWantedFocus >= 0L && _graph.nodes.ContainsKey(pWantedFocus) ? pWantedFocus : pFounder;
            _focusId = wanted >= 0L ? wanted : pWantedFocus;
            _focusUp = 2;
            _focusDown = 2;
            _history.Clear();
            _layerExtra.Clear();
            UpdateScopeLabel();
        }
        _overview = false;
        _scope = null;
        if (!pSame)
        {
            // 换族时两个开关都归位：上一族的「单支」根在新族里根本不存在。
            _branchOnly = false;
            _branchRoot = -1L;
            _siblingsOn = false;
            _spousesOn = false;
            _siblingTerms.Clear();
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
        ApplyFocus(true);
        if (_graph.rejectedEdgeCount > 0 && _rootLabel != null)
            _rootLabel.text += " · " + L("cn_lineage_rejected_edges", "已忽略循环亲子边") + " " + _graph.rejectedEdgeCount;
        if (!pSame)
        {
            _selected = -1L;
            _search.text = string.Empty;
            _matches.Clear();
            _matchIndex = -1;
            _resultLabel.text = string.Empty;
            _details.text = L("cn_lineage_gestures", "拖动画布平移 · 滚轮/双指缩放 · 单击换焦点 · 双击查看");
            _fitPending = true;
        }
        else if (!string.IsNullOrWhiteSpace(_search.text)) Search(false);
        _dirty = true;
    }

    /// <summary>图里有没有确定的始祖；本纪与家谱的快照入口据此提示「始祖身份缺失」。</summary>
    internal bool MissingFounder { get { return _missingFounder; } }

    /// <summary>当前图里的焦点（快照入口用来确认定位成功）。</summary>
    internal long FocusId { get { return _focusId; } }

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
        if (string.IsNullOrEmpty(name)) name = L("cn_lineage_unknown_name", "姓名未记录") + " #" + pId;
        _names[pId] = name;
        return name;
    }

    private void Search(bool pNext)
    {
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
            _resultLabel.text = L("cn_lineage_no_results", "没有匹配的已记录人物");
            return;
        }
        _matchIndex = (_matchIndex + 1) % _matches.Count;
        long target = _matches[_matchIndex];
        _resultLabel.text = (_matchIndex + 1) + "/" + _matches.Count + " · " + Name(target) + " #" + target;
        Locate(target);
    }

    private void LocateSelected()
    {
        Actor actor = SelectedUnit.unit;
        if (actor != null && actor.data != null && !actor.isRekt())
        {
            Locate(actor.data.id);
            return;
        }
        if (_selected >= 0L) Locate(_selected);
        else _details.text = L("cn_lineage_select_first", "先搜索人物或选择一名成员");
    }

    internal bool Locate(long pId)
    {
        _selected = pId;
        if (_graph == null || !_graph.nodes.ContainsKey(pId))
        {
            // 配偶卫星卡不在主图里，但确实画在当前视野中：搜索/定位到它时居中即可。
            ClanLineagePosition spousePosition;
            if (_spousePositions.TryGetValue(pId, out spousePosition) && _viewport != null)
            {
                _fitPending = false;
                _zoom = 0.8f;
                _pan = _viewport.rect.size * 0.5f - new Vector2(spousePosition.x, spousePosition.y) * _zoom;
                DescribeSpouse(pId);
                _dirty = true;
                return true;
            }
            _details.text = Name(pId) + " #" + pId + " · " +
                L("cn_lineage_relation_missing", "血缘资料不完整：未记录与始祖关系");
            _dirty = true;
            return false;
        }
        // 目标不在当前焦点视野时先换焦点，否则永远定位不到。
        if (_overview || _focusId != pId) FocusOn(pId);
        ClanLineagePosition position;
        if (_layout == null || !_layout.positions.TryGetValue(pId, out position))
        {
            _details.text = Name(pId) + " #" + pId + " · " +
                L("cn_lineage_relation_missing", "血缘资料不完整：未记录与始祖关系");
            _dirty = true;
            return false;
        }
        _fitPending = false;
        // 2026-11-07：卡片整体再收一档（用户反馈框太大）。
        _zoom = 0.8f;
        _pan = _viewport.rect.size * 0.5f - new Vector2(position.x, position.y) * _zoom;
        Describe(pId);
        _dirty = true;
        return true;
    }

    private void Describe(long pId)
    {
        KinNode node;
        if (!_graph.nodes.TryGetValue(pId, out node)) return;
        string state = NodeState(pId, node);
        _details.text = Name(pId) + " #" + pId + " · " + state;
        if (_missingFounder && pId == _graph.founderId)
            _details.text += " · " + L("cn_lineage_placeholder_note", "仅保留已知 ID / 姓名，未推定父母");
        else if (Live(pId) == null)
            _details.text += " · " + L("cn_lineage_no_portrait", "无头像快照");
    }

    private string NodeState(long pId, KinNode pNode)
    {
        if (_missingFounder && pId == _graph.founderId)
            return L("cn_lineage_missing_founder", "始祖·资料缺失");
        Actor actor = Live(pId);
        if (actor == null)
        {
            if (!pNode.alive || pNode.deathYear != KinNode.UNKNOWN_BIRTH)
                return pNode.deathYear != KinNode.UNKNOWN_BIRTH
                    ? L("cn_lineage_death_year", "卒年") + " " + pNode.deathYear
                    : L("cn_lineage_death_unknown", "已故 · 卒年未记录");
            return L("cn_lineage_actor_unavailable", "人物暂不可用");
        }
        // 快照入口没有 live Clan：此时一律按「本谱」处理，不把全族都标成跨族。
        if (_clan != null && actor.clan != null && actor.clan != _clan)
            return L("cn_lineage_cross_clan", "跨族") + " · " + actor.clan.name;
        // 第三行原本写「谱系层 2」——那是布局层号，不是族人认得的说法。
        // 现在写「称谓 · 第 N 世」：称谓按相对焦点算（父/母、子/女、旁支），
        // 世代仍按族内第几世（generation 减始祖那一代）；世代缺失时只留称谓。
        int generation = GenerationOf(pId, pNode);
        string term = RelationTerm(pId, pNode);
        if (generation <= 0)
        {
            ClanLineagePosition pos;
            if (!_layout.positions.TryGetValue(pId, out pos)) return term;
            generation = pos.layer + 1;
        }
        return term + " · " + string.Format(L("cn_clan_history_generation", "第 {0} 世"), generation);
    }

    /// <summary>
    /// 这个人相对焦点是谁：本世、父/母/祖父/祖母……或子/女/孙/孙女……，都不是就写旁支。
    /// 往上顺 _allParentOf 走到焦点（父系优先的那条边），往下用 _allChildrenOf 逐层下探。
    /// 只认这条单亲树：同一个人既有父边又有母边，两条都算会把「叔父」说成「父」。
    /// </summary>
    private string RelationTerm(long pId, KinNode pNode)
    {
        if (_focusId < 0L || _graph == null) return string.Empty;
        if (pId == _focusId) return LineageTerms.Self;

        // 往上：从焦点本人沿父系边走，走到的才是长辈（Q31）。
        // 早先从 pId 往上走、看会不会撞到焦点——那找的是「焦点是 pId 的祖先」，
        // 即 pId 是子代，方向整个反了：儿子被写成「父」、真父亲被写成「旁支」。
        long cursor = _focusId;
        for (int distance = 1; distance <= 32; distance++)
        {
            long parent;
            if (!_allParentOf.TryGetValue(cursor, out parent)) break;
            if (parent == pId) return KinshipRules.AncestorName(distance, pNode.female);
            cursor = parent;
        }

        List<long> frontier = new List<long> { _focusId };
        HashSet<long> seen = new HashSet<long> { _focusId };
        for (int distance = 1; distance <= 32 && frontier.Count > 0; distance++)
        {
            List<long> next = new List<long>();
            foreach (long id in frontier)
            {
                List<long> children;
                if (!_allChildrenOf.TryGetValue(id, out children)) continue;
                foreach (long child in children)
                {
                    if (child == pId) return DescendantTerm(distance, pId, pNode.female);
                    if (seen.Add(child)) next.Add(child);
                }
            }
            frontier = next;
        }
        return LineageTerms.Collateral;
    }

    /// <summary>
    /// 「长子 / 次孙女 / 三曾孙」：先按真实关系定位第几代，再在同一代、
    /// 同一性别的全部后代里按出生年排行。排行按全图算，不随当前视野/折叠变化。
    /// 六代以上不再加排行——「长来孙」已经不像汉语，退回「子/孙/曾孙…」。
    /// </summary>
    private string DescendantTerm(int pDistance, long pId, bool pFemale)
    {
        string baseTerm = KinshipRules.DescendantName(pDistance, pFemale);
        if (pDistance > 5) return baseTerm;

        int order = DescendantOrder(pDistance, pId, pFemale);
        if (order <= 0) return baseTerm;
        string ordinal = KinTermText.Ordinal(order);
        return string.IsNullOrEmpty(ordinal) ? baseTerm : ordinal + baseTerm;
    }

    /// <summary>某人在焦点的第 N 代同性别后代里排第几（1 起）；找不到或超出 99 返回 0。</summary>
    private int DescendantOrder(int pDistance, long pId, bool pFemale)
    {
        List<long> row;
        if (!_descendantRows.TryGetValue(pDistance, out row))
        {
            row = CollectDescendantRow(pDistance);
            _descendantRows[pDistance] = row;
        }
        int order = 0;
        foreach (long id in row)
        {
            KinNode node;
            bool sameSex = _graph != null && _graph.nodes.TryGetValue(id, out node)
                ? node.female == pFemale
                : (Live(id) != null && Live(id).data.sex == (pFemale ? ActorSex.Female : ActorSex.Male));
            if (!sameSex) continue;
            order++;
            if (id == pId) return order;
        }
        return 0;
    }

    /// <summary>从焦点往下第 N 代的全部后代，按出生年（未知则 ID）排序。</summary>
    private List<long> CollectDescendantRow(int pDistance)
    {
        List<long> result = new List<long>();
        if (_graph == null || _focusId < 0L || pDistance < 1) return result;
        List<long> frontier = new List<long> { _focusId };
        HashSet<long> seen = new HashSet<long> { _focusId };
        for (int distance = 1; distance <= pDistance && frontier.Count > 0; distance++)
        {
            List<long> next = new List<long>();
            foreach (long id in frontier)
            {
                List<long> children;
                if (!_allChildrenOf.TryGetValue(id, out children)) continue;
                foreach (long child in children)
                    if (seen.Add(child)) next.Add(child);
            }
            if (distance == pDistance) result = next;
            frontier = next;
        }
        result.Sort(ComparePeople);
        return result;
    }

    /// <summary>活着的人以 Actor 为准（可能已被改名/换姓），只剩快照的人用账本里记的性别。</summary>
    private bool Female(long pId, KinNode pNode)
    {
        Actor actor = Live(pId);
        return actor != null ? actor.data.sex == ActorSex.Female : pNode.female;
    }

    /// <summary>人物在自家族谱里的第几世（始祖为 1）；世代资料缺失时返回 0。</summary>
    private int GenerationOf(long pId, KinNode pNode)
    {
        KinNode founder;
        if (!_graph.nodes.TryGetValue(_graph.founderId, out founder)) return 0;
        if (founder.generation <= 0 || pNode.generation <= 0) return 0;
        int generation = pNode.generation - founder.generation + 1;
        return generation > 0 ? generation : 0;
    }

    /// <summary>
    /// 卡片第二行：生–卒。在世的人卒年写「今」，两头任一未知就写问号——
    /// 账本里未知年是 int.MinValue，直接打出来会变成 -2147483648。
    /// </summary>
    private string Years(long pId, KinNode pNode)
    {
        string start = pNode.birth == KinNode.UNKNOWN_BIRTH ? "?" : pNode.birth.ToString();
        string end = pNode.alive
            ? L("cn_lineage_now", "今")
            : pNode.deathYear == KinNode.UNKNOWN_BIRTH ? "?" : pNode.deathYear.ToString();
        return start + "–" + end;
    }

    // 卡片只交单击：画布点击带 pFromCanvas 收尾，方法组带可选参数转不成 Action<long>，
    // 所以这里留一层单参数适配，节点绑定统一用它。
    private void NodeClick(long pId)
    {
        Click(pId);
    }

    private void Click(long pId, bool pFromCanvas = false)
    {
        // 「…」不是人：点它把这一层再放出一批，而不是换焦点。
        if (_collapse != null && _collapse.IsMarker(pId))
        {
            ExpandLayer(_collapse.MarkerLayer(pId));
            return;
        }
    
        if (_dragging || _pinching || Time.unscaledTime < _suppressClickUntil) return;
        bool doubleClick = _lastClickId == pId && Time.unscaledTime - _lastClickTime <= DoubleClickWindow;
        _lastClickId = pId;
        _lastClickTime = Time.unscaledTime;
        // 配偶是卫星卡，不在主图里：单击只选中看资料，双击才打开人物面板。
        // 不能走普通节点的「单击换焦点」——配偶不是本族谱系节点，换不过去。
        if (IsSpouseId(pId))
        {
            _pendingClickId = -1L;
            _selected = pId;
            DescribeSpouse(pId);
            _dirty = true;
            if (doubleClick && _openActor != null && Live(pId) != null) _openActor(pId);
            return;
        }
        if (doubleClick)
        {
            _pendingClickId = -1L;
            _selected = pId;
            Describe(pId);
            _dirty = true;
            if (Live(pId) != null && _openActor != null) _openActor(pId);
            return;
        }
        // 单击换焦点会重排布局，节点在手指下会移走；延后一拍执行，双击才打得中同一个人。
        _pendingClickId = pId;
        _pendingClickTime = Time.unscaledTime + ClickDelay;
        _pendingFromCanvas = pFromCanvas;
        _selected = pId;
        Describe(pId);
        _dirty = true;
    }

    /// <summary>以某人为中心重建视野；焦点变化才重排，重复点同一人只刷新详情。</summary>
    internal void FocusOn(long pId)
    {
        if (_graph == null || !_graph.nodes.ContainsKey(pId)) return;
        if (_focusId == pId && !_overview)
        {
            _selected = pId;
            Describe(pId);
            _dirty = true;
            return;
        }
        if (_focusId >= 0L && _focusId != pId)
        {
            _history.Add(_focusId);
            if (_history.Count > 32) _history.RemoveAt(0);
        }
        _focusId = pId;
        _selected = pId;
        _overview = false;
        // 单支模式跟着焦点走：点了别人，这一支就以他为根重算，
        // 否则新焦点可能落在旧支的视野外，点完只剩一张空图。
        if (_branchOnly) _branchRoot = pId;
        ApplyFocus(false);
        CenterOn(pId);
        Describe(pId);
    }

    private void Back()
    {
        if (_details == null) return;
        if (_history.Count == 0)
        {
            _details.text = L("cn_lineage_back_empty", "没有上一个焦点");
            return;
        }
        long id = -1L;
        while (_history.Count > 0)
        {
            long candidate = _history[_history.Count - 1];
            _history.RemoveAt(_history.Count - 1);
            if (_graph != null && _graph.nodes.ContainsKey(candidate)) { id = candidate; break; }
        }
        if (id < 0L) { _details.text = L("cn_lineage_back_empty", "没有上一个焦点"); return; }
        _focusId = id;
        _selected = id;
        _overview = false;
        if (_branchOnly) _branchRoot = id;
        ApplyFocus(false);
        CenterOn(id);
        Describe(id);
    }

    private void Expand(int pUp, int pDown)
    {
        if (_graph == null || _focusId < 0L) return;
        if (pUp != 0) _focusUp = ClanLineageScope.Clamp(_focusUp + pUp);
        if (pDown != 0) _focusDown = ClanLineageScope.Clamp(_focusDown + pDown);
        _overview = false;
        UpdateScopeLabel();
        ApplyFocus(false);
        CenterOn(_focusId);
    }

    private void UpdateScopeLabel()
    {
        if (_scopeLabel == null) return;
        _scopeLabel.text = string.Format(L("cn_lineage_scope", "上 {0} / 下 {1}"),
            _focusUp, _focusDown);
    }

    private void OverviewToggle()
    {
        if (_graph == null) return;
        _overview = !_overview;
        ApplyFocus(_overview);
        if (!_overview) CenterOn(_focusId);
    }

    /// <summary>按当前焦点重建子图与布局。pFit 为真时缩放到整张子图（预览），否则由调用方居中。</summary>
    private void ApplyFocus(bool pFit)
    {
        if (_graph == null) return;
        RebuildAllChildren();

        bool overview = _overview || _focusId < 0L || !_graph.nodes.ContainsKey(_focusId);
        if (overview)
        {
            _scope = null;
            _collapse = null;
            _edges = _graph.edges;
            _layout = ClanLineageLayout.Build(_graph, NodeWidth, LayerGap, 18f);
            PrepareSpouses();
            // 配偶占的是兄弟之间的横向槽位：先按普通间距排出可见集合，再按最大配偶数加宽重排。
            if (_spousesOn && _spouseSlotCount > 0)
                _layout = ClanLineageLayout.Build(_graph, NodeWidth, LayerGap, SiblingGap());
        }
        else
        {
            _scope = ClanLineageScope.Build(_graph, _focusId, _focusUp, _focusDown);
            // 先并同胞、再收单支：两个开关同时开着时，「只看此支」是最终边界，
            // 兄弟姐妹只在同一支内才留得下来——否则旁系同胞会把单支重新撑成一大片。
            IncludeSiblings(_scope);
            if (_branchOnly && _branchRoot >= 0L)
                _scope = BranchFilter.Filter(_scope, BranchFilter.Branch(_graph, _branchRoot, _graph.founderId));
            // 先排一次拿到「谁在第几层、x 在哪」，再按层裁掉距离焦点最远的人，
            // 最后用裁剪后的集合重排——「…」标记因此落在被折叠那群人的位置上。
            _layout = ClanLineageLayout.Build(_scope.nodes, _scope.edges, NodeWidth, LayerGap, 18f);
            _collapse = ClanLineageCollapse.Apply(_graph, _scope, _layout,
                ClanLineageCollapse.DefaultCap, _layerExtra);
            _edges = _collapse.edges;
            _layout = ClanLineageLayout.Build(_collapse.nodes, _edges, NodeWidth, LayerGap, 18f);
            PrepareSpouses();
            if (_spousesOn && _spouseSlotCount > 0)
                _layout = ClanLineageLayout.Build(_collapse.nodes, _edges, NodeWidth, LayerGap, SiblingGap());
        }
        // 布局用节点宽度计算包围盒；头像卡片更高，补足上下边距以免焦点与末代被遮罩裁掉。
        float extraHeight = NodeHeight - NodeWidth;
        foreach (long id in new List<long>(_layout.positions.Keys))
        {
            ClanLineagePosition position = _layout.positions[id];
            position.y += extraHeight * 0.5f;
            _layout.positions[id] = position;
        }
        if (_layout.positions.Count > 0) _layout.height += extraHeight;
        BuildSpousePositions();
        RebuildSiblingTerms();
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

    private float SiblingGap()
    {
        // 每多一位配偶就多占一个「卡片宽 + 8」的横槽，再留原来的 18 间隔。
        return 18f + _spouseSlotCount * (NodeWidth + 8f);
    }

    /// <summary>状态行右端：焦点所在世代 + 本视野总人数。</summary>
    private void UpdateCountLabel()
    {
        if (_countLabel == null) return;
        if (_layout == null || _layout.positions.Count == 0) { _countLabel.text = string.Empty; return; }

        int generation = 0;
        KinNode node;
        if (_focusId >= 0L && _graph != null && _graph.nodes.TryGetValue(_focusId, out node))
            generation = GenerationOf(_focusId, node);
        if (generation <= 0) generation = 1;

        _countLabel.text = string.Format(L("cn_lineage_count", "第 {0} 世 · 共 {1} 人"), generation,
            _layout.positions.Count);
    }

    // ------------------------------------------------------------ 配偶卫星卡

    /// <summary>每位主节点最多挂几张配偶卡。极端多配偶时不把一行拉成几屏宽。</summary>
    private const int MaxSpouseSlots = 8;

    /// <summary>
    /// 主图节点的完整子女表。称谓、排行、配偶都要按全图算：
    /// 焦点视野只显示上下两代，但「这个人是长孙还是旁支」不该随视野变化。
    /// </summary>
    private void RebuildAllChildren()
    {
        _allChildrenOf.Clear();
        _allParentOf.Clear();
        _descendantRows.Clear();
        if (_graph == null) return;

        // 这里保留父母两条边：称谓要回答「相对焦点」，父亲或母亲都可能是焦点。
        // 布局分组另有一套「每个孩子只认一个父级」的规则，不混用。
        Dictionary<long, int> best = new Dictionary<long, int>();
        foreach (ClanLineageEdge edge in _graph.edges)
        {
            List<long> children;
            if (!_allChildrenOf.TryGetValue(edge.parentId, out children))
            {
                children = new List<long>();
                _allChildrenOf.Add(edge.parentId, children);
            }
            if (!children.Contains(edge.childId)) children.Add(edge.childId);

            int rank = KindRank(edge.kind);
            int existing;
            if (!best.TryGetValue(edge.childId, out existing) || rank < existing)
            {
                best[edge.childId] = rank;
                _allParentOf[edge.childId] = edge.parentId;
            }
        }
        foreach (List<long> children in _allChildrenOf.Values) children.Sort(ComparePeople);
    }

    /// <summary>按出生年排人；出生年缺失的排在同组最后，再用 ID 破平局。</summary>
    private int ComparePeople(long pLeft, long pRight)
    {
        if (pLeft == pRight) return 0;
        KinNode left = new KinNode();
        KinNode right = new KinNode();
        bool hasLeft = _graph != null && _graph.nodes.TryGetValue(pLeft, out left) &&
                       left.birth != KinNode.UNKNOWN_BIRTH;
        bool hasRight = _graph != null && _graph.nodes.TryGetValue(pRight, out right) &&
                        right.birth != KinNode.UNKNOWN_BIRTH;
        if (hasLeft && hasRight)
        {
            int order = left.birth.CompareTo(right.birth);
            if (order != 0) return order;
        }
        else if (hasLeft) return -1;
        else if (hasRight) return 1;
        return pLeft.CompareTo(pRight);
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
        if (!_spousesOn || _graph == null || _layout == null) return;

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
            List<long> ordered = new List<long>(children);
            ordered.Sort(ComparePeople);
            foreach (long childId in ordered)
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
        if (!_spousesOn || _layout == null) return;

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
        int birth = Date.getCurrentYear() - pActor.getAge();
        string end = pActor.isAlive() ? L("cn_lineage_now", "今") : "?";
        return birth + "–" + end;
    }

    private void DescribeSpouse(long pId)
    {
        KinNode node = new KinNode();
        bool known = _archive != null && _archive.TryGet(pId, out node);
        string state = L("cn_kin_spouse", "配偶");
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
        string state = L("cn_kin_spouse", "配偶");
        string years = known ? Years(pId, snapshot) : YearsOfActor(actor);
        pNode.Bind(pId, actor, Name(pId), years, state, female, NodeClick, false, true);
        if (_identities != null) pNode.SetIdentity(_identities.Resolve(pId, actor));
    }

    /// <summary>
    /// 把同父或同母的同胞并进视野。哥哥姐姐本来就在焦点同一层，
    /// 但 scope 的「上 N 代 / 下 N 代」只沿父系与子代走，同胞的子女也在外面；
    /// 这里只补同胞本人与他们到父母的边，不加他们的后代——那是「只看此支」的活。
    /// </summary>
    private void IncludeSiblings(ClanLineageScope pScope)
    {
        if (!_siblingsOn || _graph == null || pScope == null || _focusId < 0L) return;
        List<SiblingEntry> siblings = SiblingSet.Of(_graph, _focusId);
        if (siblings.Count == 0) return;
        bool added = false;
        foreach (SiblingEntry sibling in siblings)
            if (pScope.nodes.Add(sibling.id)) added = true;
        if (!added) return;
        foreach (ClanLineageEdge edge in _graph.edges)
            if (pScope.nodes.Contains(edge.parentId) && pScope.nodes.Contains(edge.childId) && !pScope.edges.Contains(edge))
                pScope.edges.Add(edge);
    }

    /// <summary>记下每个同胞该写「兄/弟/姊/妹」（庶出加庶），卡片身份行要用。</summary>
    private void RebuildSiblingTerms()
    {
        _siblingTerms.Clear();
        if (!_siblingsOn || _graph == null || _focusId < 0L) return;
        List<SiblingEntry> siblings = SiblingSet.Of(_graph, _focusId);
        if (siblings.Count == 0) return;

        // 序次把焦点本人也算进去：本人是长子，弟弟就该写「二弟」而不是「长弟」。
        KinNode self;
        List<SiblingEntry> ranking = new List<SiblingEntry>(siblings);
        if (_graph.nodes.TryGetValue(_focusId, out self))
            ranking.Add(new SiblingEntry { id = _focusId, birth = self.birth, female = self.female });
        ranking.Sort(delegate (SiblingEntry a, SiblingEntry b) { return ComparePeople(a.id, b.id); });

        foreach (SiblingEntry sibling in siblings)
        {
            int order = 0;
            foreach (SiblingEntry other in ranking)
            {
                if (other.female != sibling.female) continue;
                order++;
                if (other.id == sibling.id) break;
            }
            _siblingTerms[sibling.id] = SiblingSet.Term(sibling, order);
        }
    }

    /// <summary>只看此人这一支：他的全部后代 + 他到始祖的父系路径。再点一次回到常规视野。</summary>
    private void ToggleBranch()
    {
        if (_graph == null) return;
        _branchOnly = !_branchOnly;
        _branchRoot = _focusId;
        if (_branchOnly)
        {
            ApplyFocus(false);
            CenterOn(_focusId);
        }
        else ApplyFocus(true);
    }

    /// <summary>兄弟姐妹开关。关掉就回原视野，窗口不重建。</summary>
    private void ToggleSiblings()
    {
        if (_graph == null) return;
        _siblingsOn = !_siblingsOn;
        ApplyFocus(false);
        if (_siblingsOn) Fit();
        else CenterOn(_focusId);
    }

    /// <summary>配偶开关：打开后整张图的每位已记录人物都挂出历任配偶，关掉恢复原布局。</summary>
    private void ToggleSpouses()
    {
        if (_graph == null) return;
        _spousesOn = !_spousesOn;
        ApplyFocus(false);
        if (_spousesOn) Fit();
        else CenterOn(_focusId);
    }

    /// <summary>
    /// 开关必须有明确的选中态：开 = 实心点 + 金底金字，关 = 空心点 + 素面。
    /// 只换底色在暗漆面板上看不出来（用户 2026-11-07：「大部分按钮选中了，不会有选中提示」）。
    /// </summary>
    private void StyleToggles()
    {
        StyleToggle(_overviewButton, _overview, _overviewText);
        StyleToggle(_branchButton, _branchOnly, _branchText);
        StyleToggle(_siblingButton, _siblingsOn, _siblingText);
        StyleToggle(_spouseButton, _spousesOn, _spouseText);
    }

    private static void StyleToggle(Button pButton, bool pOn, string pBaseText)
    {
        if (pButton == null) return;
        Image plate = pButton.targetGraphic as Image;
        if (plate != null)
            plate.color = pOn ? new Color(0.36f, 0.28f, 0.13f, 0.98f) : ClanPanelUi.LacquerColor;

        Text label = pButton.GetComponentInChildren<Text>(true);
        if (label == null) return;
        // 实心/空心圆点是最省版面的选中标记；CJK 字体都有，不依赖图标资源。
        label.text = (pOn ? "● " : "○ ") + (pBaseText ?? string.Empty);
        label.color = pOn ? ClanPanelUi.GoldColor : ClanPanelUi.TextColor;
    }

    /// <summary>把某一层再放出一批人（一批 = DefaultCap）。放到超过人数上限为止。</summary>
    private void ExpandLayer(int pLayer)
    {
        int extra;
        if (!_layerExtra.TryGetValue(pLayer, out extra)) extra = 0;
        _layerExtra[pLayer] = extra + 1;
        ApplyFocus(false);
        CenterOn(_focusId);
    }

    private void CenterOn(long pId)
    {
        ClanLineagePosition position;
        if (_viewport == null || _layout == null || !_layout.positions.TryGetValue(pId, out position)) return;
        _fitPending = false;
        _zoom = 0.8f;
        _pan = _viewport.rect.size * 0.5f - new Vector2(position.x, position.y) * _zoom;
        _dirty = true;
    }

    private void UpdateFocusLabel()
    {
        if (_rootLabel == null || _graph == null) return;
        if (_overview || _scope == null)
        {
            _rootLabel.text = L("cn_lineage_overview", "全图") + " · " + _graph.nodes.Count +
                L("cn_lineage_people", " 人") + " · " + L("cn_lineage_overview_hint", "单击节点以该人为中心");
            return;
        }
        string text = string.Format(
            L("cn_lineage_focus_line", "以 {0} 为中心 · 上 {1} 代 / 下 {2} 代 · 显示 {3} / {4} 人"),
            Name(_scope.focusId), _scope.up, _scope.down, _layout.positions.Count, _graph.nodes.Count);
        int hiddenParent = _scope.HiddenParentCount(_scope.focusId);
        int hiddenChild = _scope.HiddenChildCount(_scope.focusId);
        if (hiddenParent > 0)
            text += " · " + string.Format(L("cn_lineage_hidden_parents", "另有 {0} 位祖先未显示"), hiddenParent);
        if (hiddenChild > 0)
            text += " · " + string.Format(L("cn_lineage_hidden_children", "另有 {0} 位后代未显示"), hiddenChild);
        if (_collapse != null && _collapse.hiddenCount > 0)
            text += " · " + string.Format(L("cn_lineage_collapsed", "已折叠 {0} 人"), _collapse.hiddenCount);
        if (_branchOnly && _branchRoot >= 0L)
            text += " · " + string.Format(L("cn_lineage_branch_line", "单支 {0} 人"), _layout.positions.Count);
        if (_siblingsOn && _siblingTerms.Count > 0)
            text += " · " + string.Format(L("cn_lineage_sibling_line", "同胞 {0} 人"), _siblingTerms.Count);
        if (_spousesOn && _spousePositions.Count > 0)
            text += " · " + L("cn_kin_spouse", "配偶") + " " + _spousePositions.Count + L("cn_lineage_people", " 人");
        if (_missingFounder) text += " · " + L("cn_lineage_missing_founder", "始祖·资料缺失");
        _rootLabel.text = text;
    }

    private void Fit()
    {
        if (_layout == null || _layout.positions.Count == 0) return;
        Vector2 size = _viewport.rect.size;
        float contentWidth = LayoutRight();
        _zoom = Mathf.Min(0.85f, Mathf.Min((size.x - LayerGutter - 8f) / Mathf.Max(NodeWidth, contentWidth),
            (size.y - 16f) / Mathf.Max(NodeHeight, _layout.height)));
        _zoom = Mathf.Max(0.000001f, _zoom);
        // 水平居中在「沟右侧的可用区」里，层栏标签才有地方站。
        _pan = new Vector2(LayerGutter + (size.x - LayerGutter - contentWidth * _zoom) * 0.5f,
            (size.y - _layout.height * _zoom) * 0.5f);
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
        _pan = pPoint - (pPoint - _pan) * (next / _zoom);
        _zoom = next;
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
        Canvas canvas = GetComponentInParent<Canvas>();
        return canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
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
            _pan += local - _lastPointer;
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
            ZoomAt(local, _zoom * Mathf.Pow(1.16f, pEvent.scrollDelta.y));
        pEvent.Use();
    }
    public void OnPointerClick(PointerEventData pEvent)
    {
        if (pEvent.button != PointerEventData.InputButton.Left) return;
        if (_zoom >= DetailZoom || _nodeIndex == null || _dragging || _pinching ||
            Time.unscaledTime < _suppressClickUntil) return;
        Vector2 local;
        if (!LocalPoint(pEvent.position, pEvent.pressEventCamera, out local)) return;
        Vector2 point = (local - _pan) / _zoom;
        List<int> hit = new List<int>();
        float radius = 5f / _zoom;
        _nodeIndex.Query(new Rect(point.x - radius, point.y - radius, radius * 2f, radius * 2f), hit);
        float best = float.MaxValue;
        long id = -1L;
        foreach (int index in hit)
        {
            IndexedRect node = _nodes[index];
            float distance = (node.bounds.center - point).sqrMagnitude;
            if (distance < best) { best = distance; id = node.id; }
        }
        if (id >= 0L)
        {
            // 缩略态也走 Click：旧版这里直接 Locate，双击永远开不了人物面板。
            // 单击仍由 Click 的延迟分支收尾——pFromCanvas 让它改成「定位并拉到可读档位」，
            // 否则换完焦点还停在 0.4 倍，玩家看不到人。
            Click(id, true);
        }
        pEvent.Use();
    }

    private void Update()
    {
        UpdatePinch();
        if (_viewport == null || _layout == null) return;
        if (_lastSize != _viewport.rect.size)
        {
            _lastSize = _viewport.rect.size;
            _dirty = true;
        }
        if (_pendingClickId >= 0L && Time.unscaledTime >= _pendingClickTime)
        {
            long pending = _pendingClickId;
            _pendingClickId = -1L;
            if (_pendingFromCanvas) Locate(pending);
            else FocusOn(pending);
        }
        if (_fitPending && _viewport.rect.width > 1f && _viewport.rect.height > 1f) Fit();
        if (_dirty) { _dirty = false; RenderVisible(); }
    }

    private void UpdatePinch()
    {
        if (_viewport == null) return;
        Camera camera = EventCamera();
        Touch first = default(Touch);
        Touch second = default(Touch);
        int count = 0;
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            bool inside = RectTransformUtility.RectangleContainsScreenPoint(_viewport, touch.position, camera);
            if (touch.phase == TouchPhase.Began && inside) _touches.Add(touch.fingerId);
            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
            {
                _touches.Remove(touch.fingerId);
                continue;
            }
            if (!_touches.Contains(touch.fingerId) || !inside) continue;
            if (count == 0) first = touch;
            else if (count == 1) second = touch;
            count++;
        }
        if (count != 2)
        {
            if (_pinching)
            {
                _suppressClickUntil = Time.unscaledTime + 0.2f;
                if (count == 1) LocalPoint(first.position, camera, out _lastPointer);
            }
            _pinching = false;
            if (Input.touchCount == 0) _touches.Clear();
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
            _pan += center - _pinchCenter;
            ZoomAt(center, _zoom * distance / _pinchDistance);
        }
        _pinching = true;
        _pinchDistance = distance;
        _pinchCenter = center;
        _suppressClickUntil = Time.unscaledTime + 0.2f;
    }

    private void OnDisable()
    {
        _touches.Clear();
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
        Dictionary<long, long> parentOf = new Dictionary<long, long>();
        Dictionary<long, int> bestRank = new Dictionary<long, int>();
        foreach (ClanLineageEdge edge in _edges ?? _graph.edges)
        {
            if (!_layout.positions.ContainsKey(edge.parentId) || !_layout.positions.ContainsKey(edge.childId)) continue;
            int rank = KindRank(edge.kind);
            int existing;
            if (!bestRank.TryGetValue(edge.childId, out existing) || rank < existing)
            {
                bestRank[edge.childId] = rank;
                parentOf[edge.childId] = edge.parentId;
            }
        }

        // 按父级归组：同父母的兄弟共用一个横线口，堂亲各有各的横线口。
        // 以前是逐边在「父母底边到孩子顶边」的正中间拉一条横线，整层所有边都在同一个 y 上，
        // 于是堂亲看起来也接在一根总线上。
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

        // 父级按 x 排序。横线不再用「i % 3」的三级台阶——第 4 组起必然并线。
        // 先给每个多子父组算一个 desideratum（跨多宽、想离孩子多近），
        // 交 LaneAllocator 统一分轨道：x 区间不重叠的可以共用一条，重叠的必须错开，
        // 间距恒 6，于是堂亲的横线再也不会压在伯父家的横线上。
        _branchSlots.Clear();
        List<long> parents = new List<long>(groups.Keys);
        parents.Sort((a, b) => _layout.positions[a].x.CompareTo(_layout.positions[b].x));

        List<LaneSpan> spans = new List<LaneSpan>();
        Dictionary<long, int> spanOf = new Dictionary<long, int>();
        float laneTop = float.MinValue;
        float laneBottom = float.MaxValue;
        foreach (long parentId in parents)
        {
            List<long> children = groups[parentId];
            if (children.Count < 2) continue;
            ClanLineagePosition parent = _layout.positions[parentId];
            float top = float.MaxValue;
            float minX = parent.x;
            float maxX = parent.x;
            foreach (long id in children)
            {
                ClanLineagePosition child = _layout.positions[id];
                top = Mathf.Min(top, child.y - NodeHeight * 0.5f);
                minX = Mathf.Min(minX, child.x);
                maxX = Mathf.Max(maxX, child.x);
            }
            float low = Mathf.Max(parent.y + NodeHeight * 0.5f + 6f, 0f);
            float high = Mathf.Max(low, top - 4f);
            laneTop = Mathf.Max(laneTop, low);
            laneBottom = Mathf.Min(laneBottom, high);
            spanOf[parentId] = spans.Count;
            spans.Add(new LaneSpan { minX = minX, maxX = maxX, preferredY = top - 14f });
        }
        if (laneBottom < laneTop) laneBottom = laneTop;
        float[] lanes = LaneAllocator.Allocate(spans, laneTop, laneBottom, LaneAllocator.DefaultGap);
        for (int i = 0; i < parents.Count; i++)
        {
            int span;
            float bus;
            if (!spanOf.TryGetValue(parents[i], out span)) { bus = 0f; }
            else
            {
                // 轨道是全局排的，落到单个父组时还要夹回「自家父母底边与孩子顶边之间」，
                // 否则一家的线可能跑到别家的代沟里去。
                List<long> children = groups[parents[i]];
                ClanLineagePosition parent = _layout.positions[parents[i]];
                float top = float.MaxValue;
                foreach (long id in children) top = Mathf.Min(top, _layout.positions[id].y - NodeHeight * 0.5f);
                bus = Mathf.Clamp(lanes[span], parent.y + NodeHeight * 0.5f + 6f, top - 4f);
            }
            DrawSiblingGroup(groups[parents[i]], parents[i], bus);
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

        _nodeIndex = new SpatialIndex(_nodes);
        _lineIndex = new SpatialIndex(_lines);
    }

    private static int KindRank(LineageParentKind pKind)
    {
        return pKind == LineageParentKind.Father ? 0 : pKind == LineageParentKind.Mother ? 1 : 2;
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

        // 横线高度由 LaneAllocator 统一给定（pBus），这里只兜一次底：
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

    private void AddSegment(Vector2 pA, Vector2 pB, Color pColor)
    {
        if ((pB - pA).sqrMagnitude < 0.001f) return;
        _lines.Add(new IndexedRect
        {
            id = _segments.Count,
            bounds = Rect.MinMaxRect(Mathf.Min(pA.x, pB.x) - 1f, Mathf.Min(pA.y, pB.y) - 1f,
                Mathf.Max(pA.x, pB.x) + 1f, Mathf.Max(pA.y, pB.y) + 1f)
        });
        _segments.Add(new LineSegment { a = pA, b = pB, color = pColor });
    }

    private void RenderVisible()
    {
        Rect visible = new Rect(-_pan.x / _zoom, -_pan.y / _zoom,
            _viewport.rect.width / _zoom, _viewport.rect.height / _zoom);
        _visibleNodes.Clear();
        _visibleLines.Clear();
        _nodeIndex.Query(visible, _visibleNodes);
        _lineIndex.Query(visible, _visibleLines);
        _visibleIds.Clear();
        if (_zoom >= DetailZoom)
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
                node = _pool.Count > 0 ? _pool.Pop() : ClanLineageNode.Create(_nodeHost, AvatarPrefab());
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
                        string sibling;
                        string state = NodeState(id, snapshot);
                        if (_siblingTerms.TryGetValue(id, out sibling)) state = sibling + " · " + state;
                        node.Bind(id, actor, Name(id), Years(id, snapshot), state,
                            Female(id, snapshot), NodeClick, _siblingTerms.ContainsKey(id));
                    }
                    else
                        node.Bind(id, actor, Name(id), string.Empty, string.Empty, Female(id, new KinNode()), NodeClick,
                            _siblingTerms.ContainsKey(id));
                    if (_identities != null) node.SetIdentity(_identities.Resolve(id, actor));
                }
                _active.Add(id, node);
            }
            ClanLineagePosition pos;
            if (!_layout.positions.TryGetValue(id, out pos) && !_spousePositions.TryGetValue(id, out pos)) continue;
            node.Position(_pan + new Vector2(pos.x, pos.y) * _zoom, _zoom, id == _selected);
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
            graphic.Line(_pan + line.a * _zoom, _pan + line.b * _zoom, line.color);
        }
        if (_zoom < DetailZoom)
            foreach (int index in _visibleNodes)
            {
                if (graphic.Count == ClanLineageGeometry.BatchSize)
                {
                    graphic.Commit();
                    graphic = GetGeometry(++batch);
                    graphic.Begin();
                }
                IndexedRect node = _nodes[index];
                Vector2 center = _pan + node.bounds.center * _zoom;
                graphic.Node(center, Mathf.Max(2f, NodeWidth * _zoom), Mathf.Max(2f, NodeHeight * _zoom),
                    node.id == _selected ? ClanPanelUi.GoldColor : ClanPanelUi.MutedColor);
            }
        graphic.Commit();
        for (int i = batch + 1; i < _geometry.Count; i++) _geometry[i].gameObject.SetActive(false);
        RenderLayerLabels();
    }

    /// <summary>
    /// 每个谱系层左侧标一行「上 2 代 / 焦点 / 下 1 代」。
    /// 借的是 FamilyTree 给整代圈框、框上写标签的做法：一张几千像素宽的图，
    /// 节点本身不告诉你谁在第几代；标了层号，再宽的层也有参照。
    /// 标签按固定字号画（不随缩放变小），否则缩到 0.2 倍时连它自己都读不出来。
    /// </summary>
    private void RenderLayerLabels()
    {
        if (_layout == null || _layout.positions.Count == 0)
        {
            for (int i = 0; i < _layerLabels.Count; i++) _layerLabels[i].gameObject.SetActive(false);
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
        ClanLineagePosition focusPosition;
        if (_layout.positions.TryGetValue(_focusId, out focusPosition)) focusLayer = focusPosition.layer;

        int used = 0;
        foreach (KeyValuePair<int, Vector3> pair in _layerBands)
        {
            Text label = used < _layerLabels.Count ? _layerLabels[used] : MakeLayerLabel();
            used++;
            int delta = pair.Key - focusLayer;
            // 《尔雅·释亲》九族称谓：父/祖父/曾祖……子/孙/曾孙……
            // 超出九族才退回「上 N 代」。简繁同形，写死不进 Locales。
            // 竖排：样稿左栏是一列竖字，横排会横穿最左一列卡片。
            label.text = Stack(LineageTerms.LayerSpan(delta));
            label.color = delta == 0 ? ClanPanelUi.GoldColor : ClanPanelUi.MutedColor;
            // 贴在该层最左卡片的**左外缘**之外（卡片半宽 + 4 像素缝），而不是压在卡上（Q19/Q30）。
            float labelX = _pan.x + (pair.Value.x - NodeWidth * 0.5f) * _zoom - 4f;
            label.rectTransform.anchoredPosition = new Vector2(
                Mathf.Max(2f, labelX),
                -(_pan.y + (pair.Value.y + pair.Value.z) * 0.5f * _zoom));
            // 字号跟着缩放走一档，否则缩到 0.25 倍时这几个字比整张卡还大。
            label.fontSize = Mathf.Clamp(Mathf.RoundToInt(9f * Mathf.Clamp(_zoom, 0.75f, 1.5f)), 8, 13);
            // 层标签最后画：早先它被节点盖住过，「下 3 代」只剩半截。
            label.transform.SetAsLastSibling();
            label.gameObject.SetActive(true);
        }
        for (int i = used; i < _layerLabels.Count; i++) _layerLabels[i].gameObject.SetActive(false);
    }

    /// <summary>把「上 2 代」拆成一列竖字。中文竖排不能靠旋转——转 90 度字是躺着的。</summary>
    private static string Stack(string pText)
    {
        if (string.IsNullOrEmpty(pText)) return pText;
        System.Text.StringBuilder builder = new System.Text.StringBuilder(pText.Length * 2);
        for (int i = 0; i < pText.Length; i++)
        {
            char c = pText[i];
            if (c == ' ') continue;
            if (builder.Length > 0) builder.Append('\n');
            builder.Append(c);
        }
        return builder.ToString();
    }

    private Text MakeLayerLabel()
    {
        Text label = Label(_nodeHost, string.Empty, 9, 0f, 0f, 16f, 78f);
        label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.lineSpacing = 1.0f;
        label.rectTransform.pivot = new Vector2(1f, 0.5f);
        // 层标签是浮在卡片上的，纯文字压到卡片上就糊了；给一层描边当衬底，不铺底块，免得挡住节点。
        Outline halo = label.gameObject.AddComponent<Outline>();
        halo.effectColor = new Color(0.05f, 0.04f, 0.03f, 0.95f);
        halo.effectDistance = new Vector2(1f, -1f);
        _layerLabels.Add(label);
        return label;
    }

    private ClanLineageGeometry GetGeometry(int pIndex)
    {
        while (_geometry.Count <= pIndex)
        {
            GameObject go = Box("cn_lineage_batch", _geometryHost, _viewport.rect.width, _viewport.rect.height);
            ClanLineageGeometry item = go.AddComponent<ClanLineageGeometry>();
            item.raycastTarget = false;
            _geometry.Add(item);
        }
        _geometry[pIndex].gameObject.SetActive(true);
        return _geometry[pIndex];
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

    /// <summary>1 单位高的横线（输入框边框、图例分隔）。</summary>
    private static Image Hairline(Transform pParent, float pX, float pY, float pWidth, Color pColor)
    {
        GameObject go = Box("cn_lineage_rule", pParent, pWidth, 1f);
        Place(go.transform as RectTransform, pX, pY, pWidth, 1f);
        Image image = go.AddComponent<Image>();
        image.color = pColor;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>1 单位宽的竖线。</summary>
    private static Image VLine(Transform pParent, float pX, float pY, float pHeight, Color pColor)
    {
        GameObject go = Box("cn_lineage_rule_v", pParent, 1f, pHeight);
        Place(go.transform as RectTransform, pX, pY, 1f, pHeight);
        Image image = go.AddComponent<Image>();
        image.color = pColor;
        image.raycastTarget = false;
        return image;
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
    private struct LineSegment { public Vector2 a; public Vector2 b; public Color color; }
    private struct SpouseLink { public long mainId; public long spouseId; }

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

    internal void Line(Vector2 a, Vector2 b, Color color)
    {
        Vector2 normal = new Vector2(-(b.y - a.y), b.x - a.x).normalized * 0.6f;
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

/// <summary>可复用头像节点，死亡快照只显示原版灰色图标，绝不对死 Actor 调 show。</summary>
internal sealed class ClanLineageNode : MonoBehaviour
{
    private RectTransform _rect;
    private Image _background;
    private Outline _outline;
    private UiUnitAvatarElement _avatar;
    private Image _placeholder;
    private Text _name;
    private Text _years;
    private Text _sex;
    private Text _state;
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

    // 卷面语言（D49）：卡片不是一块半透明黑底，而是「漆底 + 顶色条 + 一圈 1px 金线」。
    // 顶色条说明身份（君统金 / 同胞藕荷 / 常人淡线），细线把卡片从背景里拓出来。
    private Image _band;
    private Image _frameTop;
    private Image _frameBottom;
    private Image _frameLeft;
    private Image _frameRight;
    private Image _portraitFrame;

    // 选中态不再抢身份色（国王金与选中金会分不清），改成卡片外侧一圈亮白描边。
    private Image _selectTop;
    private Image _selectBottom;
    private Image _selectLeft;
    private Image _selectRight;

    // 曾任身份与提示文案：Bind 时清零、SetIdentity 时写入，Position 只读，不每帧算。
    private LineageIdentity _identity;
    private string _personName = string.Empty;

    /// <summary>整张卡片的命中层：外部手势转发（例如家谱的中键平移）挂在这上面。</summary>
    internal GameObject Hit { get { return _hit; } }

    internal static ClanLineageNode Create(Transform pParent, UiUnitAvatarElement pPrefab)
    {
        GameObject go = ClanLineageCanvas.Box("cn_lineage_node", pParent, ClanLineageCanvas.NodeWidth,
            ClanLineageCanvas.NodeHeight);
        ClanLineageNode node = go.AddComponent<ClanLineageNode>();
        node._rect = go.transform as RectTransform;
        node._rect.pivot = new Vector2(0.5f, 0.5f);
        node._background = go.AddComponent<Image>();
        node._background.color = new Color(0f, 0f, 0f, 0.35f);
        node._outline = go.AddComponent<Outline>();
        node._outline.effectDistance = new Vector2(1f, -1f);

        // 顶色条：3 单位高，通栏。色由 Position 按身份给，默认是极淡的一道线。
        GameObject band = ClanLineageCanvas.Box("cn_lineage_band", go.transform, ClanLineageCanvas.NodeWidth, 3f);
        ClanLineageCanvas.Place(band.transform as RectTransform, 0f, 0f, ClanLineageCanvas.NodeWidth, 3f);
        node._band = band.AddComponent<Image>();
        node._band.raycastTarget = false;

        // 1px 边框：四道发丝线。别用 Outline 当边框——它带模糊，缩到 0.6 倍就成了灰边。
        node._frameTop = Line(go.transform, "cn_lineage_frame_t", 0f, 3f, ClanLineageCanvas.NodeWidth, 1f);
        node._frameBottom = Line(go.transform, "cn_lineage_frame_b", 0f, ClanLineageCanvas.NodeHeight - 1f,
            ClanLineageCanvas.NodeWidth, 1f);
        node._frameLeft = Line(go.transform, "cn_lineage_frame_l", 0f, 3f, 1f, ClanLineageCanvas.NodeHeight - 3f);
        node._frameRight = Line(go.transform, "cn_lineage_frame_r", ClanLineageCanvas.NodeWidth - 1f, 3f, 1f,
            ClanLineageCanvas.NodeHeight - 3f);

        // 头像衬底：原版立绘是 28x28 的方形像素画，直接贴在半透明底上会发灰。
        // 先垫一块近黑的方牌，再压一层 1px 方框，头像才立得住（演示稿里那个圆是画稿的问题，游戏里一律方形）。
        GameObject portraitBg = ClanLineageCanvas.Box("cn_lineage_portrait_bg", go.transform, 34f, 34f);
        ClanLineageCanvas.Place(portraitBg.transform as RectTransform, 23f, 3f, 34f, 34f);
        Image portraitBgImage = portraitBg.AddComponent<Image>();
        portraitBgImage.color = new Color(0.07f, 0.065f, 0.05f, 0.95f);
        portraitBgImage.raycastTarget = false;

        node._portraitFrame = Line(go.transform, "cn_lineage_portrait_frame", 24f, 4f, 32f, 1f);
        Line(go.transform, "cn_lineage_portrait_frame_b", 24f, 35f, 32f, 1f);
        Line(go.transform, "cn_lineage_portrait_frame_l", 24f, 4f, 1f, 32f);
        Line(go.transform, "cn_lineage_portrait_frame_r", 55f, 4f, 1f, 32f);

        // 选中环：在卡片外侧再画一圈，和身份色（王金/宗子紫/领主银）叠着看也不打架。
        Color select = new Color(0.96f, 0.94f, 0.86f, 0.95f);
        node._selectTop = Line(go.transform, "cn_lineage_select_t", -2f, -2f, ClanLineageCanvas.NodeWidth + 4f, 1f);
        node._selectBottom = Line(go.transform, "cn_lineage_select_b", -2f, ClanLineageCanvas.NodeHeight + 1f,
            ClanLineageCanvas.NodeWidth + 4f, 1f);
        node._selectLeft = Line(go.transform, "cn_lineage_select_l", -2f, -2f, 1f, ClanLineageCanvas.NodeHeight + 4f);
        node._selectRight = Line(go.transform, "cn_lineage_select_r", ClanLineageCanvas.NodeWidth + 1f, -2f, 1f,
            ClanLineageCanvas.NodeHeight + 4f);
        node._selectTop.color = select;
        node._selectBottom.color = select;
        node._selectLeft.color = select;
        node._selectRight.color = select;
        node._selectTop.gameObject.SetActive(false);
        node._selectBottom.gameObject.SetActive(false);
        node._selectLeft.gameObject.SetActive(false);
        node._selectRight.gameObject.SetActive(false);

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

            // 原版头像 prefab 是给大面板用的，按它自己的边长缩到 28px，不同体型的种族也不会溢出卡片。
            RectTransform prefabRect = pPrefab.transform as RectTransform;
            float side = prefabRect == null ? 50f : Mathf.Max(prefabRect.rect.width, prefabRect.rect.height);
            node._avatar.transform.localScale = Vector3.one * (32f / Mathf.Max(1f, side));
            foreach (Graphic graphic in node._avatar.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            foreach (Button button in node._avatar.GetComponentsInChildren<Button>(true)) button.enabled = false;
            foreach (TipButton tip in node._avatar.GetComponentsInChildren<TipButton>(true)) tip.enabled = false;
        }

        // 右上角性别：直接写「男／女」（Q31）。原先用男女小图标，读者只能看出「像谁」，
        // 关系词（父／母／子／女）又冒充不了性别，所以这里落成汉字。
        node._sex = ClanLineageCanvas.Label(go.transform, string.Empty, 8, 63f, 40f, 16f, 13f);
        node._sex.alignment = TextAnchor.MiddleRight;
        node._sex.raycastTarget = false;

        // 三行行距 27 / 44 / 57，各留 1 单位缝：早先 29 / 45 / 57，姓名的第二行会压进生卒行。
        // 姓名开 bestfit：族名动辄五六个字，64 宽的卡片放不下就缩到 5pt，不换行、不折成两截。
        node._name = ClanLineageCanvas.Label(go.transform, string.Empty, 11, 2f, 40f, 76f, 17f);
        node._name.alignment = TextAnchor.MiddleCenter;
        node._name.horizontalOverflow = HorizontalWrapMode.Overflow;
        node._name.verticalOverflow = VerticalWrapMode.Truncate;
        node._name.resizeTextForBestFit = true;
        node._name.resizeTextMinSize = 5;
        node._name.resizeTextMaxSize = 11;

        node._years = ClanLineageCanvas.Label(go.transform, string.Empty, 8, 2f, 58f, 76f, 13f);
        node._years.alignment = TextAnchor.MiddleCenter;
        node._years.color = ClanPanelUi.MutedColor;

        node._state = ClanLineageCanvas.Label(go.transform, string.Empty, 8, 2f, 73f, 76f, 16f);
        node._state.alignment = TextAnchor.MiddleCenter;
        node._state.color = ClanPanelUi.MutedColor;
        node._state.horizontalOverflow = HorizontalWrapMode.Overflow;
        node._state.verticalOverflow = VerticalWrapMode.Truncate;

        // 命中区盖住整张卡片：头像自己是要露出来的，所以按钮放在最上层、近乎透明的图上。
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
            // 有身份的人（含死者）一律显示身份提示：第几代宗子 / 什么王 / 哪几城的领主。
            if (node._identity != null && node._identity.Has)
            {
                TooltipData data = new TooltipData();
                data.tip_name = string.IsNullOrEmpty(node._personName) ? node._name.text : node._personName;
                data.tip_description = string.Join("\n", node._identity.lines.ToArray());
                Tooltip.show(hit, "tip", data);
                return;
            }
            if (node._actor == null || node._actor.isRekt() || !node._actor.isAlive()) return;
            node._actor.showTooltip(hit.transform);
        };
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

    internal void Bind(long pId, Actor pActor, string pName, string pYears, string pState, bool pFemale,
                       Action<long> pClick, bool pSibling = false, bool pSpouse = false)
    {
        _id = pId;
        _actor = pActor;
        _click = pClick;
        _sibling = pSibling;
        _spouse = pSpouse;
        _identity = null;
        _personName = pName ?? string.Empty;
        _sex.gameObject.SetActive(true);
        _sex.text = pFemale ? ClanLineageCanvas.L("cn_sex_female", "女") : ClanLineageCanvas.L("cn_sex_male", "男");
        _sex.color = pFemale ? new Color(0.87f, 0.62f, 0.70f, 0.95f) : new Color(0.55f, 0.73f, 0.86f, 0.95f);
        // 折叠标记把字号撑到 16，复用回普通卡片时要还原，否则姓名会溢出版心。
        _name.fontSize = 10;
        _name.text = pName;
        _years.text = pYears;
        _state.text = pState;
        _state.color = ClanPanelUi.MutedColor;
        _name.color = pActor == null ? ClanPanelUi.MutedColor : ClanPanelUi.TextColor;
        _placeholder.gameObject.SetActive(pActor == null || _avatar == null);
        if (_avatar != null)
        {
            _avatar.gameObject.SetActive(pActor != null);
            if (pActor != null) _avatar.show(pActor);
        }
        // 漆底近黑而不透明：底下是连线与纸纹，半透明底会把线透出来，卡片读不清。
        _background.color = pActor == null ? new Color(0.18f, 0.17f, 0.15f, 0.92f) : new Color(0.13f, 0.12f, 0.10f, 0.94f);
    }

    /// <summary>写入曾任身份（王/宗子/领主）；每张卡只 Bind 时算一次，复用池里的旧值必须先清。</summary>
    internal void SetIdentity(LineageIdentity pIdentity)
    {
        _identity = pIdentity != null && pIdentity.Has ? pIdentity : null;
    }

    /// <summary>同代过载折叠成的「…」卡片：只留一个展开提示，不画头像也不显示生卒。</summary>
    internal void BindMarker(long pId, int pCount, Action<long> pClick)
    {
        _id = pId;
        _actor = null;
        _click = pClick;
        _sibling = false;
        _spouse = false;
        _identity = null;
        _personName = string.Empty;
        _name.fontSize = 14;
        _name.text = "…";
        _name.color = ClanPanelUi.GoldColor;
        _sex.gameObject.SetActive(false);
        _years.text = string.Empty;
        _state.text = "+" + pCount;
        _state.color = ClanPanelUi.GoldColor;
        _placeholder.gameObject.SetActive(false);
        if (_avatar != null) _avatar.gameObject.SetActive(false);
        _background.color = new Color(0.10f, 0.09f, 0.06f, 0.92f);
    }

    internal void Position(Vector2 pPoint, float pZoom, bool pSelected)
    {
        _rect.anchoredPosition = new Vector2(pPoint.x, -pPoint.y);
        _rect.localScale = Vector3.one * pZoom;
        Color accent;
        if (_id <= -1000000L) accent = new Color(0.55f, 0.45f, 0.2f, 0.9f);
        // 曾任身份优先于关系色与选中色：国王金 > 宗子紫 > 领主银（用户裁定的优先级）。
        else if (_identity != null) accent = _identity.Accent;
        else if (_spouse) accent = new Color(0.80f, 0.50f, 0.46f, 0.95f);
        else if (_sibling) accent = new Color(0.87f, 0.62f, 0.70f, 0.95f);
        else if (_actor == null) accent = Color.gray;
        else if (_actor.isKing()) accent = ClanPanelUi.GoldColor;
        else if (_actor.isCityLeader()) accent = new Color(0.8f, 0.84f, 0.88f, 0.8f);
        else if (_actor.clan != null && _actor.clan.getChief() == _actor) accent = new Color(0.55f, 0.42f, 0.12f, 0.8f);
        else accent = ClanPanelUi.LineColor;

        _outline.effectColor = accent;
        _band.color = new Color(accent.r, accent.g, accent.b, Mathf.Max(0.18f, accent.a * 0.85f));
        Color hair = new Color(accent.r, accent.g, accent.b, Mathf.Max(0.12f, accent.a * 0.45f));
        _frameTop.color = hair;
        _frameBottom.color = hair;
        _frameLeft.color = hair;
        _frameRight.color = hair;
        _portraitFrame.color = new Color(accent.r, accent.g, accent.b, Mathf.Max(0.25f, accent.a * 0.7f));

        // 选中只加外侧亮白环，不覆盖身份色。
        _selectTop.gameObject.SetActive(pSelected);
        _selectBottom.gameObject.SetActive(pSelected);
        _selectLeft.gameObject.SetActive(pSelected);
        _selectRight.gameObject.SetActive(pSelected);
    }
}
