using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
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
internal sealed class ClanLineageCanvas : MonoBehaviour, IInitializePotentialDragHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler, IPointerClickHandler, IPanTarget
{
    internal const float NodeWidth = 80f;
    // 76 → 88 → 104：多挤出生卒年与身份两行。卡片仿 FamilyTree 那种信息密度
    // （姓名／生卒／身份），但只加这两行——再加就变成小作文，一屏反而看不清谁是谁。
    internal const float NodeHeight = 104f;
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
    // 未裁剪的完整后代闭包。开关只切换 _graph 指向这张图还是它的父系视图，不重建。
    private ClanLineageGraph _fullGraph;
    // 入继者 → 布局层号（= 昭穆世次 - 1）。宪法 6.6 只改族籍、不改 father_id，
    // 所以入继者在本族谱上是一个没有父母边的孤点，层号只能靠入继时写下的世次给。
    private readonly Dictionary<long, int> _adoptedLayer = new Dictionary<long, int>();
    private ClanLineageLayout _layout;
    private bool _missingFounder;
    private long _selected = -1L;
    // 焦点链：悬停那个人往上的祖先与向下的全部后代（2026-11-21 裁定恢复全部后代——
    // 金线显示这一支在整体中的占比；2026-11-20 裁定移开全暗，选中只留卡片描边与详情）。
    // 链上的线另画一层加粗亮金。
    // 链外不压暗——用户 2026-11-15 裁定：这张图本来就是看旁支之间什么关系的，压暗旁人就只剩一条线可读。
    private HashSet<long> _chain = new HashSet<long>();
    private readonly List<LineSegment> _trace = new List<LineSegment>();
    private Dictionary<long, long> _parentOf = new Dictionary<long, long>();
    private long _hoverId = -1L;
    // 上一次建链用的锚点：选中换了人（或清空）时 Update 里补建一次，免得每个赋值点都记得调。
    private long _traceAnchor = -1L;
    private readonly List<int> _hoverHits = new List<int>();
    private Rect _hoverRect = new Rect(0f, 0f, 2f, 2f);
    // 「只看此支」「兄弟姐妹」两个开关。前者把视野收到某人的后代加回始祖的那条路径，
    // 后者把同父或同母的同胞并进视野并描藕荷边；两个都在 scope 建好之后立刻裁剪，
    // 于是折叠仍然作用在「已经筛过的这一群人」上，而不是先折叠再筛。
    private bool _branchOnly;
    private long _branchRoot = -1L;
    private bool _siblingsOn;
    // 焦点同胞的 ID 集合：只用于卡片描边与状态行人数，称谓统一由 KinAddress 给。
    private readonly HashSet<long> _siblingIds = new HashSet<long>();
    // 称谓索引：焦点一变重建一次，卡片逐张查表。已故的人同样有称谓。
    private KinAddressIndex _addresses;
    private Button _branchButton;
    private Button _siblingButton;
    private Button _overviewButton;
    private string _overviewText = string.Empty;
    // 配偶开关：打开后把每个人的历任配偶作为卫星卡片挂在本人右侧。
    // 卡片不进入 scope/collapse（他们不是宗亲），只参与索引与绘制。
    private bool _spousesOn;
    // 是否按父系裁剪视图。内部布尔语义不变：true=父系图、false=全血缘网。
    // 女儿本人留着（她仍是某人的女儿），她与婿所生的后代整支不画——那支在宗法上算婿家的世次。
    // 按钮对外叫「显示外系」，选中态取反（见 StyleToggles）：按钮亮 = 正在显示外系，
    // 默认父系图时按钮灭，点一下才展开全血缘网。
    // 与「只看此支」正交：那个按某个人的后代裁剪，这个按血脉方向裁剪，两者可叠加。
    // 起手态按族法算：父系族 true，双系族（精灵等平权）false，见 ShowGraph 里的 DefaultAgnaticView。
    private bool _agnaticOnly = true;
    // 本族法度：只用于定起手视图与状态行口径，裁剪方向仍是「沿父边」（开关的字面义）。
    private DescentLaw _clanLaw;
    private bool _hasClanLaw;
    private Button _spouseButton;
    private Button _agnaticButton;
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
    private Vector2 _pan;
    private Vector2 _lastPointer;
    private Vector2 _lastSize;
    private float _zoom = 1f;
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



    /// <summary>工具栏总高：搜索行 / 五个按钮 / 代际行 / 五个开关，四行各 20 + 4 间距。</summary>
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
        // 十个图例项：420 宽只够前八项，多出的两项会顶出条外，窄窗干脆不画（本来就要占位）。
        if (pWidth < 500f) return;

        GameObject strip = Box("cn_lineage_legend", pHost, pWidth, LegendHeight);
        Place(strip.transform as RectTransform, 0f, ChromeHeight + pHeight, pWidth, LegendHeight);
        Image background = strip.AddComponent<Image>();
        background.color = new Color(0.05f, 0.05f, 0.04f, 0.55f);
        background.raycastTarget = false;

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
            UiKit.Localize("cn_lineage_legend_acting", "摄理"), UiKit.Localize("cn_lineage_legend_lord", "太守"),
            UiKit.Localize("cn_lineage_legend_adopted", "入继")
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
        Text placeholder = Label(input.transform, UiKit.Localize("cn_lineage_search_hint", "已记录人物姓名 / ID"), 9,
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

        MakeButton(pHost, UiKit.Localize("cn_lineage_search", "搜索"), pWidth - 44f, 0f, 44f, delegate { Search(false); });

        float w = (pWidth - 16f) / 5f;
        MakeButton(pHost, UiKit.Localize("cn_lineage_back", "返回"), 0f, 24f, w, Back);
        MakeButton(pHost, UiKit.Localize("cn_lineage_founder", "回始祖"), w + 4f, 24f, w,
            delegate { if (_graph != null) Locate(_graph.founderId); });
        _overviewText = UiKit.Localize("cn_lineage_fit", "全图");
        _overviewButton = ClanPanelUi.Plate(pHost, "cn_lineage_overview", _overviewText,
            (w + 4f) * 2f, 24f, w, 20f, OverviewToggle, ClanPanelUi.TextColor);
        MakeButton(pHost, "−", (w + 4f) * 3f, 24f, w,
            delegate { ZoomAt(_viewport.rect.size * 0.5f, _zoom / 1.25f); });
        MakeButton(pHost, "+", (w + 4f) * 4f, 24f, w,
            delegate { ZoomAt(_viewport.rect.size * 0.5f, _zoom * 1.25f); });

        // 第三行：代际控制。上/下各两个键，后面是当前范围（上 N / 下 M）。
        int scope_columns = 6;
        float q = (pWidth - 4f * (scope_columns - 1)) / scope_columns;
        MakeButton(pHost, UiKit.Localize("cn_lineage_more_up_minus", "上代−"), 0f, 48f, q,
            delegate { Expand(-1, 0); });
        MakeButton(pHost, UiKit.Localize("cn_lineage_more_up", "上代+"), q + 4f, 48f, q,
            delegate { Expand(1, 0); });
        MakeButton(pHost, UiKit.Localize("cn_lineage_more_down_minus", "下代−"), (q + 4f) * 2f, 48f, q,
            delegate { Expand(0, -1); });
        MakeButton(pHost, UiKit.Localize("cn_lineage_more_down", "下代+"), (q + 4f) * 3f, 48f, q,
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
        // 「只看父系」紧挨「只看此支」：两个都是按血脉裁剪，一个按人、一个按方向。
        int relation_columns = pWindowButton ? 6 : 5;
        float r = (pWidth - 4f * (relation_columns - 1)) / relation_columns;
        _spouseText = UiKit.Localize("cn_kin_spouse", "配偶");
        _spouseButton = ClanPanelUi.Plate(pHost, "cn_lineage_spouses", _spouseText,
            0f, 72f, r, 20f, ToggleSpouses, ClanPanelUi.TextColor);
        MakeButton(pHost, UiKit.Localize("cn_lineage_locate_selected", "定位所选"), r + 4f, 72f, r,
            LocateSelected);
        // 四个开关都要能改配色与标记（开着实心点、关着空心点），所以走 ClanPanelUi.Plate 拿回 Button。
        _branchText = UiKit.Localize("cn_lineage_branch", "只看此支");
        _branchButton = ClanPanelUi.Plate(pHost, "cn_lineage_branch", _branchText,
            (r + 4f) * 2f, 72f, r, 20f, ToggleBranch, ClanPanelUi.TextColor);
        // 按钮说「显示外系」：亮=正在显示外系（全血缘网），灭=只看父系。
        // key 沿用 cn_lineage_agnatic，改值不改键，省得动两套 Locales 的键名。
        _agnaticText = UiKit.Localize("cn_lineage_agnatic", "显示外系");
        _agnaticButton = ClanPanelUi.Plate(pHost, "cn_lineage_agnatic", _agnaticText,
            (r + 4f) * 3f, 72f, r, 20f, ToggleAgnatic, ClanPanelUi.TextColor);
        _siblingText = UiKit.Localize("cn_lineage_siblings", "兄弟姐妹");
        _siblingButton = ClanPanelUi.Plate(pHost, "cn_lineage_siblings", _siblingText,
            (r + 4f) * 4f, 72f, r, 20f, ToggleSiblings, ClanPanelUi.TextColor);
        if (pWindowButton)
            MakeButton(pHost, UiKit.Localize("cn_lineage_large", "放大"), (r + 4f) * 5f, 72f, r,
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
        _details = Label(pHost, UiKit.Localize("cn_lineage_gestures", "拖动画布平移 · 滚轮/双指缩放 · 单击换焦点 · 双击查看"),
            8, 6f, statusY, Mathf.Max(80f, pWidth - 156f), StatusHeight - 2f);
        _details.verticalOverflow = VerticalWrapMode.Truncate;

        // 状态行右端的「第 N 世 · 共 N 人」：样稿用来告诉你现在站在哪一代。
        _countLabel = Label(pHost, string.Empty, 8, Mathf.Max(0f, pWidth - 148f), statusY, 142f, StatusHeight - 2f);
        _countLabel.alignment = TextAnchor.MiddleRight;
        _countLabel.color = ClanPanelUi.MutedColor;
        // Label() 统一关掉 raycastTarget；这一格要挂 UiRowTip 解释「外系/世代未记录」，
        // 命中关着就永远收不到 IPointerEnter，四态说明等于不存在。只开这一格。
        _countLabel.raycastTarget = true;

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
        // 完整闭包只建一次，父系视图从它派生；换族后 _graph 的指向在下面开关归位之后重算。
        _fullGraph = pFounderOverride.HasValue
            ? ClanLineageGraph.Build(_archive, pFounder, pFounderOverride.Value)
            : ClanLineageGraph.Build(_archive, pFounder);
        _graph = _fullGraph;
        AddAdoptedPlaceholders(pClan);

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
            // 换族时开关都归位：上一族的「单支」根在新族里根本不存在。
            _branchOnly = false;
            _branchRoot = -1L;
            _siblingsOn = false;
            _spousesOn = false;
            // 父系开关归位到本族法度的起手态：单系族开、双系族关，不继承上一族的临时态。
            _hasClanLaw = ClanChiefTable.TryResolveDescent(pClan, out _clanLaw);
            _agnaticOnly = LineageRuleCore.DefaultAgnaticView(_hasClanLaw, _clanLaw);
            _siblingIds.Clear();
        }
        // 开关归位之后再定视图；同一氏族重开时父系开关照旧生效。
        _graph = ViewOf(_fullGraph);
        // 父系视图里没有焦点这个人（他在女儿那一支上）：退回始祖，否则图会退成全图、焦点却还挂在看不见的人身上。
        if (_focusId >= 0L && !_graph.nodes.ContainsKey(_focusId)) _focusId = pFounder;
        if (_branchOnly && (_branchRoot < 0L || !_graph.nodes.ContainsKey(_branchRoot)))
        {
            _branchOnly = false;
            _branchRoot = -1L;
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
            _rootLabel.text += " · " + UiKit.Localize("cn_lineage_rejected_edges", "已忽略循环亲子边") + " " + _graph.rejectedEdgeCount;
        if (!pSame)
        {
            _selected = -1L;
            _search.text = string.Empty;
            _matches.Clear();
            _matchIndex = -1;
            _resultLabel.text = string.Empty;
            // 初始态文案跟默认开关一致：父系开着就说明裁掉了谁，别让玩家以为谱面丢了人。
            _details.text = _agnaticOnly
                ? UiKit.Localize("cn_lineage_agnatic_hint", "父系视图：女儿的后代不画，点「显示外系」展开")
                : UiKit.Localize("cn_lineage_gestures", "拖动画布平移 · 滚轮/双指缩放 · 单击换焦点 · 双击查看");
            _fitPending = true;
        }
        else if (!string.IsNullOrWhiteSpace(_search.text)) Search(false);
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
        if (!_agnaticOnly || pGraph == null) return pGraph;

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
        if (string.IsNullOrEmpty(name)) name = UiKit.Localize("cn_lineage_unknown_name", "姓名未记录") + " #" + pId;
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
        Actor actor = SelectedUnit.unit;
        if (actor != null && actor.data != null && !actor.isRekt())
        {
            Locate(actor.data.id);
            return;
        }
        if (_selected >= 0L) Locate(_selected);
        else _details.text = UiKit.Localize("cn_lineage_select_first", "先搜索人物或选择一名成员");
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
            _details.text = Name(pId) + " #" + pId + " · " + LocateMissText(pId);
            _dirty = true;
            return false;
        }
        // 目标不在当前焦点视野时先换焦点，否则永远定位不到。
        if (_overview || _focusId != pId) FocusOn(pId);
        ClanLineagePosition position;
        if (_layout == null || !_layout.positions.TryGetValue(pId, out position))
        {
            _details.text = Name(pId) + " #" + pId + " · " +
                UiKit.Localize("cn_lineage_locate_retry", "视野重建中 · 请再定位一次");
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

    /// <summary>
    /// 搜得到、画不出的原因必须分开写：别族的人不是「本族资料不全」，本族成员缺世系也不是。
    /// 搜索名单收的是全世界账本人物，旧版三处共用一句「未记录与始祖关系」，搜外族时是错的。
    /// </summary>
    private string LocateMissText(long pId)
    {
        // 谱里有这个人，只是被「只看父系」裁掉了：不说清楚会被当成史料缺失。
        if (_agnaticOnly && _fullGraph != null && _fullGraph.nodes.ContainsKey(pId))
            return UiKit.Localize("cn_lineage_agnatic_hidden", "谱中有他 · 父系视图不画");
        Actor live = Live(pId);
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
        _details.text = Name(pId) + " #" + pId + " · " + state;
        if (_missingFounder && pId == _graph.founderId)
            _details.text += " · " + UiKit.Localize("cn_lineage_placeholder_note", "仅保留已知 ID / 姓名，未推定父母");
        else if (Live(pId) == null)
            _details.text += " · " + UiKit.Localize("cn_lineage_no_portrait", "无头像快照");
    }

    private string NodeState(long pId, KinNode pNode)
    {
        if (_missingFounder && pId == _graph.founderId)
            return UiKit.Localize("cn_lineage_missing_founder", "始祖·资料缺失");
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
        if (_clan == null) return string.Empty;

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

    // 卡片只交单击：画布点击带 pFromCanvas 收尾，方法组带可选参数转不成 Action<long>，
    // 所以这里留一层单参数适配，节点绑定统一用它。
    private void NodeClick(long pId)
    {
        Click(pId);
    }

    private void Click(long pId, bool pFromCanvas = false)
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
            _details.text = UiKit.Localize("cn_lineage_back_empty", "没有上一个焦点");
            return;
        }
        long id = -1L;
        while (_history.Count > 0)
        {
            long candidate = _history[_history.Count - 1];
            _history.RemoveAt(_history.Count - 1);
            if (_graph != null && _graph.nodes.ContainsKey(candidate)) { id = candidate; break; }
        }
        if (id < 0L) { _details.text = UiKit.Localize("cn_lineage_back_empty", "没有上一个焦点"); return; }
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
        _scopeLabel.text = string.Format(UiKit.Localize("cn_lineage_scope", "上 {0} / 下 {1}"),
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
        // 称谓只随焦点变：一次建好索引，卡片逐张查表（死者也有称谓）。
        _addresses = KinAddress.Index(_archive, _focusId);
        RebuildAllChildren();

        // 入继占位没有父母子女边，以他为焦点只会剩他一个孤点：直接给全图（单击仍可看到他）。
        bool overview = _overview || _focusId < 0L || !_graph.nodes.ContainsKey(_focusId) ||
                        _adoptedLayer.ContainsKey(_focusId);
        if (overview)
        {
            _scope = null;
            _collapse = null;
            _edges = _graph.edges;
            _layout = BuildLayout(_graph.nodes.Keys, _graph.edges, SiblingBase);
            PrepareSpouses();
            // 配偶占的是兄弟之间的横向槽位：先按普通间距排出可见集合，再按最大配偶数加宽重排。
            if (_spousesOn && _spouseSlotCount > 0)
                _layout = BuildLayout(_graph.nodes.Keys, _graph.edges, SiblingGap());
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
            _layout = BuildLayout(_scope.nodes, _scope.edges, SiblingBase);
            _collapse = ClanLineageCollapse.Apply(_graph, _scope, _layout,
                ClanLineageCollapse.DefaultCap, _layerExtra);
            _edges = _collapse.edges;
            _layout = BuildLayout(_collapse.nodes, _edges, SiblingBase);
            PrepareSpouses();
            if (_spousesOn && _spouseSlotCount > 0)
                _layout = BuildLayout(_collapse.nodes, _edges, SiblingGap());
        }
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

    /// <summary>状态行右端：焦点所在世代 + 本视野总人数。</summary>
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
        // 不拿 1 或布局层号顶替——错一个数字比写未知更糟（D87 / chief-gen 世次口径）。
        int rank = 0;
        GenerationLookup state = _focusId >= 0L
            ? ClanChiefTable.LookupGeneration(_clan, _focusId, out rank)
            : GenerationLookup.NoEvidence;
        // 折叠标记（「…+N」）不是人：状态行的人数与提示都说「折叠不计」，这里就只数真人。
        int count = 0;
        foreach (long id in _layout.positions.Keys)
            if (_collapse == null || !_collapse.IsMarker(id)) count++;
        string people = count + UiKit.Localize("cn_lineage_people", " 人");
        _countLabel.text = state == GenerationLookup.Known
            ? string.Format(UiKit.Localize("cn_lineage_count", "第 {0} 世 · 共 {1} 人"), rank, count)
            : ClanChiefTable.GenerationFallbackText(state) + " · " + people;
        AttachCountTip(state);
    }

    /// <summary>
    /// 状态行右端的解释：光看「外系 · N 人」分不清是宗法上本来如此，还是本谱缺证据。
    /// 「外系」是族法事实（女系/外姓接入），「世代未记录」是旧档缺口，两者不能混。
    /// </summary>
    private void AttachCountTip(GenerationLookup pState)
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

    /// <summary>
    /// 焦点同胞的 ID 集合：卡片描边与状态行人数用它。
    /// 称谓本身（兄/弟/姊/妹、庶出加庶、带同性别序次）由 KinAddress 统一算，这里不再拼词。
    /// </summary>
    private void RebuildSiblingIds()
    {
        _siblingIds.Clear();
        if (!_siblingsOn || _graph == null || _focusId < 0L) return;
        foreach (SiblingEntry sibling in SiblingSet.Of(_graph, _focusId)) _siblingIds.Add(sibling.id);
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

    /// <summary>
    /// 显示外系开关：关着是父系图（只留从始祖沿父边下来的人，女儿本人的卡片还在，她那一支的后代不画）；
    /// 点开恢复完整血缘闭包，外嫁女的夫家各支都进来。与「只看此支」不同，它不依赖焦点，是图级裁剪。
    /// 按钮文字与选中态都在说自己「显示外系」，内部仍用 _agnaticOnly 记裁剪方向，取反即可。
    /// </summary>
    private void ToggleAgnatic()
    {
        if (_fullGraph == null) return;
        _agnaticOnly = !_agnaticOnly;
        _graph = ViewOf(_fullGraph);
        _scope = null;
        _collapse = null;
        // 焦点落在被裁掉的那一支上时，这张图里已经没有他：退回始祖，并清掉按旧视野记的历史。
        if (_focusId >= 0L && !_graph.nodes.ContainsKey(_focusId))
        {
            _focusId = _graph.founderId;
            // 选中跟着焦点走，否则详情写着「谱中有他」，画面上却既无选中环也无选中人。
            _selected = _focusId;
            _history.Clear();
            _layerExtra.Clear();
        }
        if (_branchOnly && (_branchRoot < 0L || !_graph.nodes.ContainsKey(_branchRoot)))
        {
            _branchOnly = false;
            _branchRoot = -1L;
        }
        // 状态行写清楚「少了谁」，免得玩家以为谱面丢了人。
        _details.text = _agnaticOnly
            ? UiKit.Localize("cn_lineage_agnatic_hint", "父系视图：女儿的后代不画，点「显示外系」展开")
            : UiKit.Localize("cn_lineage_gestures", "拖动画布平移 · 滚轮/双指缩放 · 单击换焦点 · 双击查看");
        ApplyFocus(true);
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
        // 按钮叫「显示外系」：_agnaticOnly=true（父系图）时按钮灭，false（全血缘网）时亮。
        StyleToggle(_agnaticButton, !_agnaticOnly, _agnaticText);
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

    /// <summary>
    /// 把某一层再放出一批人（一批 = DefaultCap）。放到超过人数上限为止。
    ///
    /// 展开会重排整张子图，但**不搬动视角**：以被点的「…」卡片为锚，重排后让它留在屏幕原处。
    /// 旧行为是 ApplyFocus 之后 CenterOn(焦点)，并且把 zoom 重置成 0.8——点一下「…」，
    /// 玩家正在看的那片区域就被甩回焦点，原来想找的人当场丢失。
    /// </summary>
    private void ExpandLayer(long pMarkerId, int pLayer)
    {
        int extra;
        if (!_layerExtra.TryGetValue(pLayer, out extra)) extra = 0;
        _layerExtra[pLayer] = extra + 1;

        // 记下标记在屏幕上的位置（世界坐标 → 视口坐标），展开后用同一个屏幕点反算 pan。
        ClanLineagePosition anchor = default(ClanLineagePosition);
        bool pinned = _layout != null && _layout.positions.TryGetValue(pMarkerId, out anchor);
        Vector2 anchorWorld = pinned ? new Vector2(anchor.x, anchor.y) : Vector2.zero;
        Vector2 anchorScreen = _pan + anchorWorld * _zoom;

        ApplyFocus(false);

        if (!pinned)
        {
            CenterOn(_focusId);
            return;
        }

        _fitPending = false;
        _pan = anchorScreen - anchorWorld * _zoom;
        _dirty = true;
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

    /// <summary>
    /// 状态行的总人数。裁过的图必须同时写「父系几人 / 全族几人」：
    /// 只给一个数，117 会被读成「这族只剩 117 人」；这也正是父系开关默认打开后
    /// 最容易误读的一处。
    /// </summary>
    private string ViewCountText()
    {
        if (!_agnaticOnly || _fullGraph == null)
            return string.Format(UiKit.Localize("cn_lineage_count_all", "全族 {0} 人"), _graph.nodes.Count);
        return string.Format(UiKit.Localize("cn_lineage_count_agnatic", "父系 {0} / 全族 {1} 人"),
            _graph.nodes.Count, _fullGraph.nodes.Count);
    }

    private void UpdateFocusLabel()
    {
        if (_rootLabel == null || _graph == null) return;
        if (_overview || _scope == null)
        {
            _rootLabel.text = UiKit.Localize("cn_lineage_overview", "全图") + " · " + ViewCountText() +
                " · " + UiKit.Localize("cn_lineage_overview_hint", "单击节点以该人为中心");
            return;
        }
        string text = string.Format(
            UiKit.Localize("cn_lineage_focus_line", "以 {0} 为中心 · 上 {1} 代 / 下 {2} 代 · 显示 {3} / {4} 人"),
            Name(_scope.focusId), _scope.up, _scope.down, _layout.positions.Count, _graph.nodes.Count);
        // 裁过的图必须点明口径：分母是视图人数，不是全族人数。
        if (_agnaticOnly && _fullGraph != null)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_view_agnatic", "父系视图（全族 {0} 人）"), _fullGraph.nodes.Count);
        int hiddenParent = _scope.HiddenParentCount(_scope.focusId);
        int hiddenChild = _scope.HiddenChildCount(_scope.focusId);
        if (hiddenParent > 0)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_hidden_parents", "另有 {0} 位祖先未显示"), hiddenParent);
        if (hiddenChild > 0)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_hidden_children", "另有 {0} 位后代未显示"), hiddenChild);
        if (_collapse != null && _collapse.hiddenCount > 0)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_collapsed", "已折叠 {0} 人"), _collapse.hiddenCount);
        if (_branchOnly && _branchRoot >= 0L)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_branch_line", "单支 {0} 人"), _layout.positions.Count);
        if (_siblingsOn && _siblingIds.Count > 0)
            text += " · " + string.Format(UiKit.Localize("cn_lineage_sibling_line", "同胞 {0} 人"), _siblingIds.Count);
        if (_spousesOn && _spousePositions.Count > 0)
            text += " · " + UiKit.Localize("cn_kin_spouse", "配偶") + " " + _spousePositions.Count + UiKit.Localize("cn_lineage_people", " 人");
        if (_missingFounder) text += " · " + UiKit.Localize("cn_lineage_missing_founder", "始祖·资料缺失");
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
        UpdateHover();
        // 选中换人（或清空）时补建一次链：赋值点有七八处，统一在这里兜，不在每个点击分支里各写一遍。
        if (_hoverId != _traceAnchor) RebuildTrace();
        if (_dirty) { _dirty = false; RenderVisible(); }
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

        _nodeIndex = new SpatialIndex(_nodes);
        _lineIndex = new SpatialIndex(_lines);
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
        long anchor = _hoverId;
        _traceAnchor = anchor;
        ClanLineagePosition start;
        if (anchor < 0L || _layout == null || !_layout.positions.TryGetValue(anchor, out start))
        {
            _chain.Clear();
            return;
        }
        _chain = ClanLineageChain.Build(_parentOf, anchor);

        // 链上每条父子边重画三段：父卡底 → 横线口、横线口 → 子卡 x、子卡顶。
        // 横线口直接问布局的轨道计划要（ClanLineageTracks）；独子没有轨道，就走原肘线的中点。
        ClanLineageTrackPlan tracks = _layout.tracks;
        foreach (KeyValuePair<long, long> pair in _parentOf)
        {
            if (!_chain.Contains(pair.Key) || !_chain.Contains(pair.Value)) continue;
            ClanLineagePosition parent;
            ClanLineagePosition child;
            if (!_layout.positions.TryGetValue(pair.Value, out parent)) continue;
            if (!_layout.positions.TryGetValue(pair.Key, out child)) continue;
            float parentBottom = parent.y + NodeHeight * 0.5f;
            float childTop = child.y - NodeHeight * 0.5f;
            if (childTop <= parentBottom) continue;
            ClanLineageTrack track;
            float bus;
            if (tracks != null && tracks.TryGet(pair.Value, out track))
                bus = Mathf.Clamp(track.y, parentBottom + 2f, childTop - 2f);
            else
                bus = Mathf.Clamp(parentBottom + (childTop - parentBottom) * 0.5f, parentBottom + 4f, childTop - 4f);
            AddTrace(new Vector2(parent.x, parentBottom), new Vector2(parent.x, bus));
            if (Mathf.Abs(parent.x - child.x) > 0.5f)
                AddTrace(new Vector2(parent.x, bus), new Vector2(child.x, bus));
            AddTrace(new Vector2(child.x, bus), new Vector2(child.x, childTop));
        }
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
        RebuildTrace();
        _dirty = true;
    }

    /// <summary>
    /// 悬停追溯不用 EventTrigger/TipButton 的回调：它们挂在卡片命中层上，先到先得，
    /// 再挂一个 IPointerEnterHandler 只会和 TipButton 抢同一个物体（Q42 那套坑）。
    /// 这里每帧按指针位置查一次空间索引，只在换人时重建链。
    /// </summary>
    private void UpdateHover()
    {
        if (!Input.mousePresent || _dragging || _pinching || _layout == null || _nodeIndex == null || _zoom <= 0f)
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
        Vector2 world = (local - _pan) / _zoom;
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
                            _adoptedLayer.ContainsKey(id));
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
            graphic.Line(_pan + line.a * _zoom, _pan + line.b * _zoom, line.color, line.weight);
        }
        // 焦点链最后画：压在普通血统线之上，链外的线一根不动。
        // 不把链外压暗——压暗了旁支之间还剩什么关系也看不出来（用户 2026-11-15）。
        foreach (LineSegment trace in _trace)
        {
            if (graphic.Count == ClanLineageGeometry.BatchSize)
            {
                graphic.Commit();
                graphic = GetGeometry(++batch);
                graphic.Begin();
            }
            graphic.Line(_pan + trace.a * _zoom, _pan + trace.b * _zoom, trace.color, trace.weight);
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
                    node.id == _selected ? SelectColor : ClanPanelUi.MutedColor);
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
    private struct LineSegment { public Vector2 a; public Vector2 b; public Color color; public float weight; }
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
    private static Font _sex_font;
    private static bool _sex_symbol;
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
    // 入继者的占位卡：世系里连不上，靠昭穆世次落层，描边用竹绿（宪法 6.6）。
    private bool _adopted;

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
    // 选中环与卡片之间的 1px 暗缝：没有它，身份发丝框会和白环粘成一道双描边。
    private GameObject _selectInner;

    // 曾任身份与提示文案：Bind 时清零、SetIdentity 时写入，Position 只读，不每帧算。
    private LineageIdentity _identity;
    private string _personName = string.Empty;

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

        // 选中环：卡片外 2.5px 亮白环，紧贴卡缘再压一道 1px 近黑暗缝。
        // 旧版是四根 1px 白线：0.8 倍缩放下只剩 0.8px，亮度 0.94 对国王金 0.80 只有 1.17 倍，
        // 选中一个国王族人等于没选中（用户 2026-11-15 第二次提这件事）。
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

            // 原版头像 prefab 是给大面板用的，按它自己的边长缩到 28px，不同体型的种族也不会溢出卡片。
            RectTransform prefabRect = pPrefab.transform as RectTransform;
            float side = prefabRect == null ? 50f : Mathf.Max(prefabRect.rect.width, prefabRect.rect.height);
            node._avatar.transform.localScale = Vector3.one * (32f / Mathf.Max(1f, side));
            foreach (Graphic graphic in node._avatar.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            foreach (Button button in node._avatar.GetComponentsInChildren<Button>(true)) button.enabled = false;
            foreach (TipButton tip in node._avatar.GetComponentsInChildren<TipButton>(true)) tip.enabled = false;
        }

        // 性别挪到卡右上角（头像右侧那块空位）：姓名要独占整行 76 宽，挤在同一行会白白提前截断。
        // 画符号 ♂／♀（D203）：比「男／女」两个字省一半宽度，一眼就能分；Q31 的两个反对理由
        // （图标只够「像谁」、关系词冒充不了性别）对字形符号都不成立。字体缺字形时仍退回汉字。
        // 12 号档（2026-11-22 用户裁定放大，原 8 号）：盒高 18 压在头像带内（0–36），不碰姓名行。
        node._sex = ClanLineageCanvas.Label(go.transform, string.Empty, 12, 58f, 11f, 21f, 18f);
        node._sex.alignment = TextAnchor.MiddleRight;
        node._sex.raycastTarget = false;

        // 四段高度：头像 0–36、姓名 37–63（两行）、生卒 63–75、身份 75–101。
        // 姓名最多两行 10pt（西方名带中缀一行只放得下 7 字），两行仍放不下才按估算宽度截断补省略号；
        // 全名在悬停提示里。不再开 bestFit：缩到 5pt 比 8pt 的生卒行还小；卡片也没有 Mask，
        // Overflow 会把字直接画到邻卡上（UiTextFit.Wrap 保证每行都 ≤ 宽度）。
        // 26 高装不下 10pt 的默认两行（1.437 × 10 × 2 = 28.7），必须先压行距，见 NameLineSpacing。
        node._name = ClanLineageCanvas.Label(go.transform, string.Empty, 10, 2f, 37f, 76f, 26f);
        node._name.alignment = TextAnchor.MiddleCenter;
        node._name.horizontalOverflow = HorizontalWrapMode.Wrap;
        node._name.verticalOverflow = VerticalWrapMode.Truncate;
        node._name.lineSpacing = ClanLineageCanvas.NameLineSpacing;

        node._years = ClanLineageCanvas.Label(go.transform, string.Empty, 8, 2f, 63f, 76f, 12f);
        node._years.alignment = TextAnchor.MiddleCenter;
        node._years.color = ClanPanelUi.MutedColor;

        // 跨族时这里要放两行（称谓 / 跨族 · 氏族名），高度给到 26（75 + 26 = 101，卡高 104）。
        // 非跨族仍是一行，MiddleCenter 不吃高度差。
        // 氏族名动辄七八字：逐行按估算宽度截断（FitLines），不缩字、也不靠 Overflow 顶出卡片去压邻卡。
        node._state = ClanLineageCanvas.Label(go.transform, string.Empty, 8, 2f, 75f, 76f, 26f);
        node._state.alignment = TextAnchor.MiddleCenter;
        node._state.color = ClanPanelUi.MutedColor;
        node._state.horizontalOverflow = HorizontalWrapMode.Wrap;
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
        // TipButton 的 EventTrigger 会把拖拽/滚轮吃在卡片上，这里补一个同物体的转发，
        // 从卡片正中起手也能平移与缩放（B2，与 KinWindow 的卡片同法）。
        KinPanRelay.Attach(hit, pPan);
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

    /// <summary>性别徽记：字体确有 ♂／♀ 才画符号（D203），缺字形退回汉字，任何机器都不会出现空框。
    /// 字体只随 UiFont 变，按字体对象缓存一次判定，重建卡片时不再逐张问 HasCharacter。</summary>
    private static string SexMark(Text pLabel, bool pFemale)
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
                       Action<long> pClick, bool pSibling = false, bool pSpouse = false, bool pAdopted = false)
    {
        _id = pId;
        _actor = pActor;
        _click = pClick;
        _sibling = pSibling;
        _spouse = pSpouse;
        _adopted = pAdopted;
        _identity = null;
        _personName = pName ?? string.Empty;
        _sex.gameObject.SetActive(true);
        _sex.text = SexMark(_sex, pFemale);
        _sex.color = pFemale ? UiPalette.Alpha(UiPalette.LineageFemale, 0.95f) : UiPalette.Alpha(UiPalette.LineageMale, 0.95f);
        // 折叠标记把字号撑到 14，复用回普通卡片时要还原。姓名与身份都在这里一次截断，
        // Position 每帧只挪位置、不再碰文字，截断只算一次。
        _name.fontSize = (int)ClanLineageCanvas.NameSize;
        _name.text = UiTextFit.Wrap(pName, ClanLineageCanvas.NodeWidth - 6f, ClanLineageCanvas.NameSize, 2);
        _years.text = pYears;
        _state.text = FitLines(pState, ClanLineageCanvas.NodeWidth - 6f, ClanLineageCanvas.StateSize);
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
        // 入继：确实是本族宗子，但谱上接不到任何人，颜色要说出这层区别（宪法 6.6）。
        else if (_adopted) accent = UiPalette.Adopted;
        else if (_spouse) accent = new Color(0.80f, 0.50f, 0.46f, 0.95f);
        else if (_sibling) accent = UiPalette.Alpha(UiPalette.LineageFemale, 0.95f);
        else if (_actor == null) accent = Color.gray;
        else if (_actor.isKing()) accent = ClanPanelUi.GoldColor;
        else if (_actor.isCityLeader()) accent = new Color(0.8f, 0.84f, 0.88f, 0.8f);
        else if (_actor.clan != null && _actor.clan.getChief() == _actor) accent = new Color(0.55f, 0.42f, 0.12f, 0.8f);
        else accent = ClanPanelUi.LineColor;

        _outline.effectColor = accent;
        _band.color = new Color(accent.r, accent.g, accent.b, Mathf.Max(0.18f, accent.a * 0.85f));
        // 选中时把身份发丝框压到几乎看不见：金框紧贴亮白环会读成「双描边」，身份仍由顶色条与头像框说明。
        Color hair = new Color(accent.r, accent.g, accent.b,
            Mathf.Max(0.12f, accent.a * 0.45f) * (pSelected ? 0.2f : 1f));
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
