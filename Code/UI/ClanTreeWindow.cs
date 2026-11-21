using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 「大宗小宗」整屏页：以本宗为中心的思维导图，而不是一张全图总览。
///
/// 布局交给纯逻辑的 <see cref="ClanTreeRadialLayout"/>：本宗在中心，祖辈沿正上方一条线，
/// 本宗的后代向下扇形发散，父辈的其它子女（兄弟支）挂在父辈两侧。
/// 窗口只负责画卡片、画贝塞尔连线、处理拖动/缩放/点击换中心。
///
/// 数据只认 parent_clan_id，失宗（父宗已灭）与父子成环都由布局器兜底；
/// 这里不做法理判断，只展示「谁从属于谁」。
/// </summary>
internal sealed class ClanTreeWindow : MonoBehaviour, IInitializePotentialDragHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
{
    private const float TitleHeight = 32f;
    private const float Margin = 8f;
    private const float SummaryHeight = 20f;
    private const float FooterHeight = 16f;

    private const float FocusCardWidth = 210f;
    private const float FocusCardHeight = 96f;
    private const float CardWidth = 158f;
    private const float CardHeight = 72f;

    private const float FitPadding = 18f;
    private const float MinZoom = 0.12f;
    private const float MaxZoom = 2.2f;
    // 初次打开固定 1:1，只看见本宗周围；不要为了塞下整棵树先缩到 0.85 以下。
    // 卡片是整体缩放的，缩到 0.5 时 10 号字只剩 5px，族名根本读不出来。
    private const float DefaultZoomMin = 1f;
    private const float DefaultZoomMax = 1f;

    private static ClanTreeWindow _instance;
    private static Sprite _card_skin;
    private static bool _card_skin_loaded;

    private Clan _clan;
    private ScrollWindow _owner;
    private Canvas _canvasRoot;
    private Text _title;
    private Text _summary;
    private Text _footer;
    private RectTransform _viewport;
    private Transform _nodeHost;
    private ClanTreeGeometry _geometry;

    private readonly List<ClanTreeCard> _cards = new List<ClanTreeCard>();
    // 族号 → 卡片：换焦点时复用没变身份的卡（审查 S18）。
    private readonly Dictionary<long, ClanTreeCard> _cardCache = new Dictionary<long, ClanTreeCard>();
    private readonly List<long> _removeCards = new List<long>();
    private ClanTreeRadialLayout _layout;
    private long _focusId = -1L;

    private float _zoom = 1f;
    private Vector2 _pan;
    private Vector2 _lastPointer;
    private bool _dragging;

    private Vector2 _pinchCenter;
    private float _pinchDistance;
    private bool _pinching;
    private readonly PinchTouches _pinchTouches = new PinchTouches();

    internal static bool IsOpen { get { return _instance != null; } }

    internal static void Open(Clan pClan, Transform pAnchor)
    {
        if (pClan == null || pClan.data == null || pAnchor == null) return;

        Canvas canvas = pAnchor.GetComponentInParent<Canvas>();
        if (canvas == null) return;

        if (_instance != null)
        {
            if (_instance._clan == pClan && _instance._canvasRoot == canvas)
            {
                _instance.gameObject.SetActive(true);
                _instance.transform.SetAsLastSibling();
                _instance.Show();
                return;
            }

            Close();
        }

        GameObject host = new GameObject("cn_clan_tree_window", typeof(RectTransform));
        host.transform.SetParent(canvas.transform, false);
        host.transform.SetAsLastSibling();

        RectTransform host_rect = host.transform as RectTransform;
        host_rect.anchorMin = Vector2.zero;
        host_rect.anchorMax = Vector2.one;
        host_rect.offsetMin = Vector2.zero;
        host_rect.offsetMax = Vector2.zero;

        ClanTreeWindow window = host.AddComponent<ClanTreeWindow>();
        _instance = window;
        window._clan = pClan;
        window._canvasRoot = canvas;
        window._owner = pAnchor.GetComponentInParent<ScrollWindow>();
        window._focusId = pClan.getID();
        window.Build(pAnchor);
        window.Show();
    }

    internal static void Close()
    {
        if (_instance == null) return;
        GameObject host = _instance.gameObject;
        _instance = null;
        Destroy(host);
    }

    /// <summary>取词统一走 UiKit.Localize（原先是转调画布，绕了一层）。</summary>
    private static string L(string pKey, string pFallback)
    {
        return UiKit.Localize(pKey, pFallback);
    }

    private void Show()
    {
        if (_clan == null || _clan.data == null) return;
        if (_focusId < 0L) _focusId = _clan.getID();
        UpdateTitle();
        Render(true);
    }

    private void UpdateTitle()
    {
        if (_title == null) return;
        string name = string.IsNullOrEmpty(_clan.data.name)
            ? L("cn_clan_tree_unknown", "未命名氏族")
            : _clan.data.name;
        _title.text = name + " · " + L("cn_clan_tree_title", "大宗小宗");
    }

    private void Build(Transform pAnchor)
    {
        RectTransform host = transform as RectTransform;
        float canvas_width = host.rect.width > 1f ? host.rect.width : 1280f;
        float canvas_height = host.rect.height > 1f ? host.rect.height : 720f;

        GameObject backdrop = new GameObject("cn_clan_tree_backdrop", typeof(RectTransform));
        backdrop.transform.SetParent(transform, false);
        RectTransform backdrop_rect = backdrop.transform as RectTransform;
        backdrop_rect.anchorMin = Vector2.zero;
        backdrop_rect.anchorMax = Vector2.one;
        backdrop_rect.offsetMin = Vector2.zero;
        backdrop_rect.offsetMax = Vector2.zero;
        Image dim = backdrop.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.72f);
        Button dismiss = backdrop.AddComponent<Button>();
        dismiss.transition = Selectable.Transition.None;
        dismiss.onClick.AddListener(Close);

        float frame_width = Mathf.Max(320f, canvas_width - 20f);
        float frame_height = Mathf.Max(280f, canvas_height - 20f);

        GameObject frame = new GameObject("cn_clan_tree_frame", typeof(RectTransform));
        frame.transform.SetParent(transform, false);
        RectTransform frame_rect = frame.transform as RectTransform;
        frame_rect.anchorMin = frame_rect.anchorMax = new Vector2(0.5f, 0.5f);
        frame_rect.pivot = new Vector2(0.5f, 0.5f);
        frame_rect.anchoredPosition = Vector2.zero;
        frame_rect.sizeDelta = new Vector2(frame_width, frame_height);

        Image frame_image = frame.AddComponent<Image>();
        Sprite skin = FrameSprite(pAnchor);
        if (skin != null)
        {
            frame_image.sprite = skin;
            frame_image.type = Image.Type.Sliced;
            frame_image.color = Color.white;
            frame_image.raycastTarget = true;
        }
        else
        {
            frame_image.color = new Color(0.16f, 0.17f, 0.14f, 0.98f);
        }

        float content_width = frame_width - Margin * 2f;
        float title_width = Mathf.Max(80f, frame_width - 258f);
        _title = ClanPanelUi.AnchoredText(frame.transform, string.Empty, 15, TextAnchor.MiddleLeft,
            ClanPanelUi.GoldColor, Margin + 2f, 3f, title_width, TitleHeight - 6f);
        _title.horizontalOverflow = HorizontalWrapMode.Wrap;
        _title.verticalOverflow = VerticalWrapMode.Truncate;

        // 按钮自右向左：关闭 / 回到本宗 / 全图 / 放大 / 缩小。
        MakeButton(frame.transform, L("cn_clan_tree_close", "关闭"), frame_width - 62f, 5f, 54f, Close);
        MakeButton(frame.transform, L("cn_clan_tree_locate", "回到本宗"), frame_width - 134f, 5f, 68f, ReturnHome);
        MakeButton(frame.transform, L("cn_clan_tree_fit", "全图"), frame_width - 182f, 5f, 44f, FitAll);
        MakeButton(frame.transform, "+", frame_width - 212f, 5f, 26f,
            delegate { ZoomAtViewportCenter(_zoom * 1.25f); });
        MakeButton(frame.transform, "-", frame_width - 242f, 5f, 26f,
            delegate { ZoomAtViewportCenter(_zoom / 1.25f); });

        _summary = ClanPanelUi.AnchoredText(frame.transform, string.Empty, 9, TextAnchor.MiddleLeft,
            ClanPanelUi.MutedColor, Margin + 2f, -TitleHeight, content_width - 4f, SummaryHeight);

        float viewport_top = TitleHeight + SummaryHeight;
        float viewport_height = Mathf.Max(120f, frame_height - viewport_top - FooterHeight - 8f);

        GameObject viewport_object = new GameObject("cn_clan_tree_viewport", typeof(RectTransform));
        viewport_object.transform.SetParent(frame.transform, false);
        _viewport = viewport_object.transform as RectTransform;
        _viewport.anchorMin = new Vector2(0f, 1f);
        _viewport.anchorMax = new Vector2(0f, 1f);
        _viewport.pivot = new Vector2(0f, 1f);
        _viewport.anchoredPosition = new Vector2(Margin, -viewport_top);
        _viewport.sizeDelta = new Vector2(content_width, viewport_height);
        Image viewport_background = viewport_object.AddComponent<Image>();
        viewport_background.color = new Color(0.05f, 0.045f, 0.036f, 0.28f);
        viewport_background.raycastTarget = true;
        viewport_object.AddComponent<RectMask2D>();

        GameObject geometry_object = new GameObject("cn_clan_tree_geometry", typeof(RectTransform));
        geometry_object.transform.SetParent(viewport_object.transform, false);
        RectTransform geometry_rect = geometry_object.transform as RectTransform;
        geometry_rect.anchorMin = new Vector2(0f, 1f);
        geometry_rect.anchorMax = new Vector2(0f, 1f);
        geometry_rect.pivot = new Vector2(0f, 1f);
        geometry_rect.anchoredPosition = Vector2.zero;
        geometry_rect.sizeDelta = new Vector2(content_width, viewport_height);
        _geometry = geometry_object.AddComponent<ClanTreeGeometry>();
        _geometry.raycastTarget = false;

        GameObject node_object = new GameObject("cn_clan_tree_nodes", typeof(RectTransform));
        node_object.transform.SetParent(viewport_object.transform, false);
        RectTransform node_rect = node_object.transform as RectTransform;
        node_rect.anchorMin = new Vector2(0f, 1f);
        node_rect.anchorMax = new Vector2(0f, 1f);
        node_rect.pivot = new Vector2(0f, 1f);
        node_rect.anchoredPosition = Vector2.zero;
        node_rect.sizeDelta = new Vector2(content_width, viewport_height);
        _nodeHost = node_object.transform;

        GameObject footer_object = new GameObject("cn_clan_tree_footer", typeof(RectTransform));
        footer_object.transform.SetParent(frame.transform, false);
        RectTransform footer_rect = footer_object.transform as RectTransform;
        footer_rect.anchorMin = new Vector2(0f, 0f);
        footer_rect.anchorMax = new Vector2(1f, 0f);
        footer_rect.pivot = new Vector2(0f, 0f);
        footer_rect.offsetMin = new Vector2(Margin + 2f, 3f);
        footer_rect.offsetMax = new Vector2(-(Margin + 2f), 3f + FooterHeight);

        _footer = ClanPanelUi.Label(footer_object.transform, string.Empty, 8, TextAnchor.MiddleLeft,
            ClanPanelUi.MutedColor, content_width - 4f, FooterHeight);
        RectTransform footer_label_rect = _footer.rectTransform;
        footer_label_rect.anchorMin = Vector2.zero;
        footer_label_rect.anchorMax = Vector2.one;
        footer_label_rect.offsetMin = Vector2.zero;
        footer_label_rect.offsetMax = Vector2.zero;
        _footer.raycastTarget = false;
    }

    private static void MakeButton(Transform pParent, string pText, float pX, float pY, float pWidth,
                                   UnityAction pAction)
    {
        ClanPanelUi.Plate(pParent, "cn_clan_tree_button", pText, pX, pY, pWidth, 20f, pAction,
            ClanPanelUi.TextColor, 9);
    }

    /// <summary>重新采集数据、生成布局与卡片。pResetZoom 为 true 时把镜头复位到「本宗居中」。</summary>
    private void Render(bool pResetZoom)
    {
        long render_stamp = YearlyPerfDump.Stamp();
        try
        {
            RenderCore(pResetZoom);
        }
        finally
        {
            YearlyPerfDump.NoteUiClanTree(render_stamp);
        }
    }

    private void RenderCore(bool pResetZoom)
    {
        if (_nodeHost == null || _viewport == null) return;

        // 卡片按族号复用：换焦点只重画身份变了的（原焦点降级、新焦点升级），其余只换位置。
        // 旧版每次点击都把整棵树几十张卡片（每张十来个子物体）全销毁重建（审查 S18）。
        for (int i = _nodeHost.childCount - 1; i >= 0; i--) _nodeHost.GetChild(i).gameObject.SetActive(false);
        _cards.Clear();
        List<long> live = new List<long>();

        List<ClanTreeEntry> entries = CollectEntries();
        // 分出层级是纯派生：活族与账本侧的已灭族一起定级，卡片与排序共用。
        ClanTreeModel.AssignBranchLevels(entries);
        long home = _clan == null ? -1L : _clan.getID();
        if (_focusId < 0L) _focusId = home;

        // 只铺本宗所属的那棵连通树：全图永远只是导航，不在这里铺开。
        List<ClanTreeEntry> component = ClanTreeModel.CollectComponent(entries, _focusId);
        if (component.Count == 0)
        {
            component = entries;
            _focusId = -1L;
        }

        _layout = ClanTreeRadialLayout.Build(component, _focusId,
            CardWidth, CardHeight, FocusCardWidth, FocusCardHeight);
        if (_layout.centerId >= 0L) _focusId = _layout.centerId;

        Dictionary<long, ClanTreeEntry> by_id = new Dictionary<long, ClanTreeEntry>();
        for (int i = 0; i < component.Count; i++)
        {
            ClanTreeEntry entry = component[i];
            if (entry == null || entry.Id < 0L || by_id.ContainsKey(entry.Id)) continue;
            by_id.Add(entry.Id, entry);
        }

        int roots = 0;
        for (int i = 0; i < component.Count; i++)
        {
            if (IsRoot(component[i], by_id)) roots++;
        }

        // 外圈先建、本宗最后建：中心卡片压在连线与远端卡片之上。
        List<long> ids = new List<long>(_layout.positions.Keys);
        ids.Sort(delegate(long pA, long pB)
        {
            int ring_a = RingOf(pA);
            int ring_b = RingOf(pB);
            if (ring_a != ring_b) return ring_b.CompareTo(ring_a);
            return pA.CompareTo(pB);
        });

        for (int i = 0; i < ids.Count; i++)
        {
            long id = ids[i];
            ClanTreeEntry entry;
            if (!by_id.TryGetValue(id, out entry)) continue;

            bool is_focus = id == _focusId;
            bool is_home = id == home;
            bool major = ClanTreeModel.IsMajor(entry);
            bool orphan = entry.ParentId >= 0L && entry.ParentId != entry.Id && !by_id.ContainsKey(entry.ParentId);
            bool royal = !string.IsNullOrEmpty(entry.Kingdom);
            ClanTreeCard card = CardFor(entry, is_focus, is_home, major, orphan, royal, live);
            // 复用的卡片留在原来的兄弟序位上，按本轮的绘制顺序重排，焦点才仍压在最上面。
            card.Rect.SetAsLastSibling();
            _cards.Add(card);
        }
        ReleaseCards(live);

        UpdateSummary(component, roots, by_id);
        if (_footer != null)
        {
            _footer.text = component.Count == 0
                ? L("cn_clan_tree_empty", "尚无氏族记录")
                : L("cn_clan_tree_hint", "拖动平移 · 滚轮/双指缩放 · 点节点以其为中心 · 图钉打开氏族页");
        }

        if (pResetZoom) ResetView();
        else
        {
            CenterFocus();
            ApplyView();
        }
    }

    private static bool IsRoot(ClanTreeEntry pEntry, Dictionary<long, ClanTreeEntry> pById)
    {
        if (pEntry == null) return false;
        long parent = pEntry.ParentId;
        return parent < 0L || parent == pEntry.Id || !pById.ContainsKey(parent);
    }

    private int RingOf(long pId)
    {
        int ring;
        return _layout != null && _layout.rings.TryGetValue(pId, out ring) ? ring : 0;
    }

    private void UpdateSummary(List<ClanTreeEntry> pComponent, int pRoots,
                               Dictionary<long, ClanTreeEntry> pById)
    {
        if (_summary == null) return;
        if (pComponent.Count == 0)
        {
            _summary.text = L("cn_clan_tree_empty", "尚无氏族记录");
            return;
        }

        string focus_name = string.Empty;
        ClanTreeEntry focus;
        if (pById.TryGetValue(_focusId, out focus)) focus_name = focus.Name;
        if (string.IsNullOrEmpty(focus_name)) focus_name = L("cn_clan_tree_unknown", "未命名氏族");

        // 2026-11-07：不能按「有没有父宗在表里」数大宗。父宗灭绝的小宗在树上
        // 会变成一个根，但它仍然是 clan_tier=2 的小宗，不能冒充大宗。
        int major = 0;
        int ended = 0;
        foreach (ClanTreeEntry entry in pComponent)
        {
            if (entry == null) continue;
            // 已灭的族不进大类：它会同时被算进「已灭」，再按 tier 数一次就成了「大宗 + 已灭」双计。
            if (ClanTreeModel.IsMajor(entry)) major++;
            if (entry.Ended) ended++;
        }

        _summary.text = string.Format(L("cn_clan_tree_summary", "大宗 {0} · 小宗 {1} · 已灭 {2} · 共 {3} 族"),
            major, pComponent.Count - major - ended, ended, pComponent.Count)
            + " · " + string.Format(L("cn_clan_tree_focus", "以 {0} 为中心"), focus_name);
    }

    /// <summary>借原版统计行的行底 sprite 当卡片底：整页才和统计页同一套材质，不靠自绘色块。</summary>
    private static Sprite CardSkin()
    {
        if (_card_skin_loaded) return _card_skin;
        _card_skin_loaded = true;

        KeyValueField prefab = Resources.Load<KeyValueField>("ui/KeyValueFieldStats");
        if (prefab == null) return null;

        Image image = prefab.GetComponent<Image>();
        if (image != null) _card_skin = image.sprite;
        return _card_skin;
    }

    /// <summary>
    /// 取这一族的卡片：身份与数据都没变就复用上一张（只改位置），变了才重画这一张。
    /// 换焦点时只有两张会动，其余几十张不再重建。
    /// </summary>
    private ClanTreeCard CardFor(ClanTreeEntry pEntry, bool pFocus, bool pHome, bool pMajor,
                                 bool pOrphan, bool pRoyal, List<long> pLive)
    {
        pLive.Add(pEntry.Id);
        string signature = Signature(pEntry, pFocus, pHome, pMajor, pOrphan, pRoyal);
        ClanTreeCard card;
        if (_cardCache.TryGetValue(pEntry.Id, out card) && card != null && card.Rect != null
            && card.signature == signature)
        {
            card.Rect.gameObject.SetActive(true);
            return card;
        }

        if (card != null && card.Rect != null)
        {
            // Destroy 要到帧末才生效：先隐掉旧的，避免这一帧新旧两张重叠。
            card.Rect.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(card.Rect.gameObject);
        }

        card = BuildCard(pEntry, pFocus, pHome, pMajor, pOrphan, pRoyal);
        card.signature = signature;
        _cardCache[pEntry.Id] = card;
        return card;
    }

    /// <summary>本轮没用到的缓存卡片（换连通树、氏族消失）在这里销毁，缓存只留屏幕上有的。</summary>
    private void ReleaseCards(List<long> pLive)
    {
        if (_cardCache.Count == 0) return;
        HashSet<long> keep = new HashSet<long>(pLive);
        _removeCards.Clear();
        foreach (long id in _cardCache.Keys) if (!keep.Contains(id)) _removeCards.Add(id);
        for (int i = 0; i < _removeCards.Count; i++)
        {
            ClanTreeCard card = _cardCache[_removeCards[i]];
            _cardCache.Remove(_removeCards[i]);
            if (card == null || card.Rect == null) continue;
            card.Rect.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(card.Rect.gameObject);
        }
    }

    /// <summary>卡片内容指纹：身份旗标与卡片上真正写出来的数据，任一变化才值得重画。</summary>
    private static string Signature(ClanTreeEntry pEntry, bool pFocus, bool pHome, bool pMajor,
                                    bool pOrphan, bool pRoyal)
    {
        return (pFocus ? "F" : "-") + (pHome ? "H" : "-") + (pMajor ? "M" : "-")
               + (pOrphan ? "O" : "-") + (pRoyal ? "R" : "-") + (pEntry.Acting ? "a" : "-")
               + (pEntry.Ended ? "e" : "-")
               + "|" + pEntry.Name + "|" + pEntry.Founder + "|" + pEntry.Chief
               + "|" + pEntry.Members + "|" + pEntry.EndKind + "|" + pEntry.PeakSize
               + "|" + pEntry.Tier + "|" + pEntry.BranchLevel + "|" + pEntry.ParentName;
    }

    private ClanTreeCard BuildCard(ClanTreeEntry pEntry, bool pFocus, bool pHome, bool pMajor,
                                   bool pOrphan, bool pRoyal)
    {
        float width = pFocus ? FocusCardWidth : CardWidth;
        float height = pFocus ? FocusCardHeight : CardHeight;

        GameObject go = new GameObject("cn_clan_tree_card", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(_nodeHost, false);
        RectTransform rect = go.transform as RectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, height);

        Image background = go.GetComponent<Image>();
        Sprite card_skin = CardSkin();
        if (card_skin != null)
        {
            background.sprite = card_skin;
            background.type = Image.Type.Sliced;
        }

        // 颜色只表示宗法身份，不再取每个氏族自己的随机色（D43 之后的配色统一）。
        // 已灭压过一切身份：灰白底 + 身份条同灰，扫一眼就知道这族已经不在了。
        Color tier = ClanTierColor.Of(pHome, pRoyal, pMajor, pOrphan, pEntry.Ended);
        background.color = ClanTierColor.Card(tier, pFocus);
        background.raycastTarget = true;
        Color ink = ClanPanelUi.TextColor;
        Color detail_ink = new Color(ink.r, ink.g, ink.b, 0.78f);

        // 左侧 3 单位身份条：颜色与图例一致，扫一眼就知道这是大宗还是小宗。
        GameObject band = new GameObject("cn_clan_tree_band", typeof(RectTransform), typeof(Image));
        band.transform.SetParent(go.transform, false);
        RectTransform bandRect = band.transform as RectTransform;
        ClanLineageCanvas.Place(bandRect, 0f, 0f, 3f, height);
        Image bandImage = band.GetComponent<Image>();
        bandImage.color = ClanTierColor.Band(tier);
        bandImage.raycastTarget = false;

        Outline outline = go.AddComponent<Outline>();
        outline.effectDistance = pFocus ? new Vector2(2f, -2f) : new Vector2(1f, -1f);
        outline.effectColor = pFocus ? ClanPanelUi.GoldColor : new Color(0f, 0f, 0f, 0.45f);

        Button button = go.AddComponent<Button>();
        button.targetGraphic = background;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.16f, 1.14f, 1.08f, 1f);
        colors.pressedColor = new Color(0.82f, 0.80f, 0.74f, 1f);
        colors.selectedColor = Color.white;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        long card_id = pEntry.Id;
        button.onClick.AddListener(delegate { FocusClan(card_id); });

        float pin_space = pFocus ? 28f : 24f;
        float text_width = Mathf.Max(24f, width - pin_space - 10f);

        string title = pEntry.Name;
        if (pHome) title += " · " + L("cn_clan_tree_selected", "本宗");
        if (pRoyal) title += " · " + L("cn_clan_tree_royal", "君统");
        if (pEntry.Acting) title += " · " + L("cn_clan_tree_acting", "摄理");
        if (pEntry.Ended) title += " · " + L("cn_clan_tree_ended", "已灭");

        Text name_text = ClanPanelUi.AnchoredText(go.transform, title, pFocus ? 12 : 10,
            TextAnchor.MiddleLeft, ink, 6f, pFocus ? -8f : -4f, text_width, pFocus ? 26f : 20f);
        name_text.horizontalOverflow = HorizontalWrapMode.Wrap;
        name_text.verticalOverflow = VerticalWrapMode.Truncate;

        float line_one_y = pFocus ? -38f : -25f;
        Text line_one = ClanPanelUi.AnchoredText(go.transform, LineOne(pEntry),
            pFocus ? 9 : 8, TextAnchor.MiddleLeft, detail_ink, 6f, line_one_y, text_width, 17f);
        line_one.horizontalOverflow = HorizontalWrapMode.Wrap;
        line_one.verticalOverflow = VerticalWrapMode.Truncate;

        Text line_two = ClanPanelUi.AnchoredText(go.transform, LineTwo(pEntry, pOrphan),
            pFocus ? 9 : 8, TextAnchor.MiddleLeft, detail_ink,
            6f, line_one_y - 17f, text_width, 17f);
        line_two.horizontalOverflow = HorizontalWrapMode.Wrap;
        line_two.verticalOverflow = VerticalWrapMode.Truncate;

        // 已灭氏族没有原版氏族页可开，图钉不画，省一次注定落空的点击。
        // 已灭的族也要有去处：原版氏族页已经不在了，图钉落到「往昔氏族」的档案窗。
        MakePin(go.transform, pFocus ? 24f : 20f, pEntry.Id, pEntry.Ended);

        ClanTreeCard card = new ClanTreeCard();
        card.Id = pEntry.Id;
        card.Rect = rect;
        return card;
    }

    private static string LineOne(ClanTreeEntry pEntry)
    {
        string founder = string.IsNullOrEmpty(pEntry.Founder)
            ? L("cn_clan_tree_missing", "—") : pEntry.Founder;
        // 档位只认 clan_tier（ClanTreeModel.IsMajor）：父宗灭绝的小宗仍在树上当根，
        // 但绝不改称大宗；也不能靠「树根」判——那会在同一个页面上出现第三种说法。
        string tier = ClanTreeModel.IsMajor(pEntry)
            ? L("cn_clan_tree_root", "大宗")
            : L("cn_clan_tree_branch", "小宗");
        string text = tier;
        // 分出层级：1 = 大宗直分；2 起是小宗再分出去的第几代支。根宗与断链不标。
        if (pEntry.Tier >= 2 && pEntry.BranchLevel >= 1)
        {
            text += " · " + (pEntry.BranchLevel == 1
                ? L("cn_clan_tree_split_direct", "大宗直分")
                : string.Format(L("cn_clan_tree_split_gen", "{0}代分出"), pEntry.BranchLevel));
        }
        return text + " · " + string.Format(L("cn_clan_tree_card_founder", "始祖 {0}"), founder);
    }

    private static string LineTwo(ClanTreeEntry pEntry, bool pOrphan)
    {
        string text;
        if (pEntry.Ended)
        {
            // 亡因词条与往昔氏族目录同源（cn_clan_index_end_*），不另造一套说法。
            text = L("cn_clan_tree_ended", "已灭") + " · " + ClanIndexData.EndKindText(pEntry.EndKind);
            if (pEntry.PeakSize > 0)
            {
                text += " · " + string.Format(L("cn_clan_tree_peak", "峰值 {0} 人"), pEntry.PeakSize);
            }
        }
        else
        {
            // 不要直接在「宗子 {0}」里塞「宗子空缺」，否则读成「宗子 宗子空缺」。
            string chief = string.IsNullOrEmpty(pEntry.Chief)
                ? L("cn_clan_tree_missing", "—") : pEntry.Chief;
            // 摄理只代行宗主权，不是宗子（宪法 6.4）：写「宗子 X」会让玩家以为承祀有人。
            text = pEntry.Acting
                ? string.Format(L("cn_clan_tree_card_acting", "摄理 {0} · {1} 人"), chief, pEntry.Members)
                : string.Format(L("cn_clan_tree_card_chief", "宗子 {0} · {1} 人"), chief, pEntry.Members);
        }
        if (pOrphan)
        {
            text += " · " + L("cn_clan_tree_orphan", "上宗已灭");
            if (!string.IsNullOrEmpty(pEntry.ParentName))
            {
                text += "（" + pEntry.ParentName + "）";
            }
        }
        return text;
    }

    private void MakePin(Transform pParent, float pSize, long pClanId, bool pEnded)
    {
        GameObject button_object = new GameObject("cn_clan_tree_pin",
            typeof(RectTransform), typeof(Image), typeof(Button));
        button_object.transform.SetParent(pParent, false);

        RectTransform rect = button_object.transform as RectTransform;
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-3f, -3f);
        rect.sizeDelta = new Vector2(pSize, pSize);

        Image background = button_object.GetComponent<Image>();
        background.color = new Color(1f, 1f, 1f, 0f);
        background.raycastTarget = true;

        Button button = button_object.GetComponent<Button>();
        button.transition = Selectable.Transition.ColorTint;
        button.colors = UiPalette.IconTint();
        long clan_id = pClanId;
        button.onClick.AddListener(delegate { OpenClanPage(clan_id); });

        GameObject icon_object = new GameObject("cn_clan_tree_pin_icon",
            typeof(RectTransform), typeof(Image));
        icon_object.transform.SetParent(button_object.transform, false);
        RectTransform icon_rect = icon_object.transform as RectTransform;
        icon_rect.anchorMin = Vector2.zero;
        icon_rect.anchorMax = Vector2.one;
        icon_rect.offsetMin = Vector2.zero;
        icon_rect.offsetMax = Vector2.zero;

        Image icon = icon_object.GetComponent<Image>();
        // 已灭的族用「往昔之国」那颗图标：同一个「这族已经不在了」的语义，玩家在往昔目录里见过。
        icon.sprite = pEnded
            ? SpriteTextureLoader.getSprite("ui/Icons/iconDeadKingdom")
            : SpriteTextureLoader.getSprite("ui/Icons/iconGPS");
        if (icon.sprite == null) icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconGPS");
        if (icon.sprite == null) icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconCitySelect");
        if (icon.sprite == null) icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconArrowDestination");
        icon.raycastTarget = false;
        icon.preserveAspect = true;
        button.targetGraphic = icon;
    }

    private void FocusClan(long pId)
    {
        if (pId < 0L) return;
        if (pId == _focusId)
        {
            CenterFocus();
            return;
        }
        _focusId = pId;
        // 从「全图」点进来时把镜头拉回可读的尺度，否则新中心也是一团小字。
        if (_zoom < DefaultZoomMin) _zoom = DefaultZoomMin;
        Render(false);
    }

    private void ReturnHome()
    {
        long home = _clan == null ? -1L : _clan.getID();
        if (home >= 0L && _focusId != home)
        {
            _focusId = home;
            Render(true);
            return;
        }
        ResetView();
    }

    private void ResetView()
    {
        if (_viewport == null || _layout == null) return;
        _zoom = Mathf.Clamp(FitZoom(), DefaultZoomMin, DefaultZoomMax);
        CenterFocus();
    }

    private void CenterFocus()
    {
        if (_viewport == null) return;
        Rect rect = _viewport.rect;
        _pan = new Vector2(rect.width * 0.5f, rect.height * 0.5f);
        ApplyView();
    }

    private float FitZoom()
    {
        if (_layout == null || _layout.nodeCount == 0 || _viewport == null) return 1f;
        Rect rect = _viewport.rect;
        float view_width = rect.width > 1f ? rect.width : 1280f;
        float view_height = rect.height > 1f ? rect.height : 720f;
        float content_width = Mathf.Max(1f, _layout.width) + FocusCardWidth + FitPadding * 2f;
        float content_height = Mathf.Max(1f, _layout.height) + FocusCardHeight + FitPadding * 2f;
        float zoom = Mathf.Min((view_width - 12f) / content_width, (view_height - 12f) / content_height);
        return Mathf.Clamp(zoom, MinZoom, MaxZoom);
    }

    private void FitAll()
    {
        if (_layout == null || _layout.nodeCount == 0 || _viewport == null) return;
        _zoom = FitZoom();
        Rect rect = _viewport.rect;
        float center_x = (_layout.minX + _layout.maxX) * 0.5f;
        float center_y = (_layout.minY + _layout.maxY) * 0.5f;
        _pan = new Vector2(rect.width * 0.5f, rect.height * 0.5f)
             - new Vector2(center_x, center_y) * _zoom;
        ApplyView();
    }

    private void ZoomAtViewportCenter(float pZoom)
    {
        if (_viewport == null) return;
        Rect rect = _viewport.rect;
        ZoomAt(new Vector2(rect.width * 0.5f, rect.height * 0.5f), pZoom);
    }

    private void ZoomAt(Vector2 pPoint, float pZoom)
    {
        float next = Mathf.Clamp(pZoom, MinZoom, MaxZoom);
        if (Mathf.Abs(next - _zoom) < 0.0001f) return;
        _pan = pPoint - (pPoint - _pan) * (next / _zoom);
        _zoom = next;
        ApplyView();
    }

    /// <summary>按当前缩放把每张卡片摆到屏幕坐标，再重画所有连线。</summary>
    private void ApplyView()
    {
        if (_viewport == null || _layout == null) return;

        for (int i = 0; i < _cards.Count; i++)
        {
            ClanTreeCard card = _cards[i];
            ClanTreePoint point;
            if (!_layout.positions.TryGetValue(card.Id, out point)) continue;
            card.Rect.anchoredPosition = new Vector2(
                _pan.x + point.X * _zoom, -(_pan.y + point.Y * _zoom));
            card.Rect.localScale = new Vector3(_zoom, _zoom, 1f);
        }
        RebuildLines();
    }

    private void RebuildLines()
    {
        if (_geometry == null || _layout == null) return;
        _geometry.Begin();
        for (int i = 0; i < _layout.edges.Count; i++) DrawEdge(_layout.edges[i]);
        _geometry.Commit();
    }

    private void DrawEdge(ClanTreeRadialEdge pEdge)
    {
        ClanTreePoint parent;
        ClanTreePoint child;
        if (!_layout.positions.TryGetValue(pEdge.ParentId, out parent)) return;
        if (!_layout.positions.TryGetValue(pEdge.ChildId, out child)) return;

        Vector2 parent_point = new Vector2(parent.X, parent.Y);
        Vector2 child_point = new Vector2(child.X, child.Y);
        Vector2 start = EdgePoint(parent_point, HalfWidth(pEdge.ParentId), HalfHeight(pEdge.ParentId), child_point);
        Vector2 end = EdgePoint(child_point, HalfWidth(pEdge.ChildId), HalfHeight(pEdge.ChildId), parent_point);
        Vector2 a = new Vector2(_pan.x + start.x * _zoom, _pan.y + start.y * _zoom);
        Vector2 b = new Vector2(_pan.x + end.x * _zoom, _pan.y + end.y * _zoom);

        Color color = pEdge.Upward
            ? new Color(0.95f, 0.82f, 0.55f, 0.55f)
            : new Color(0.86f, 0.86f, 0.86f, 0.34f);

        if (pEdge.Upward)
        {
            _geometry.Line(a, b, color, 1.4f);
            return;
        }

        Vector2 delta = b - a;
        float length = delta.magnitude;
        if (length < 1f) return;
        Vector2 normal = new Vector2(-delta.y, delta.x) / length;
        Vector2 control = (a + b) * 0.5f + normal * (length * 0.10f);
        int steps = Mathf.Clamp(Mathf.RoundToInt(length / 24f), 6, 16);
        Vector2 previous = a;
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            float u = 1f - t;
            Vector2 point = u * u * a + 2f * u * t * control + t * t * b;
            _geometry.Line(previous, point, color, 1.2f);
            previous = point;
        }
    }

    private float HalfWidth(long pId)
    {
        return (pId == _focusId ? FocusCardWidth : CardWidth) * 0.5f;
    }

    private float HalfHeight(long pId)
    {
        return (pId == _focusId ? FocusCardHeight : CardHeight) * 0.5f;
    }

    /// <summary>从卡片中心朝 pToward 方向射出，取与卡片矩形边界的交点：连线不穿进卡片里。</summary>
    private static Vector2 EdgePoint(Vector2 pCenter, float pHalfWidth, float pHalfHeight, Vector2 pToward)
    {
        Vector2 delta = pToward - pCenter;
        if (Mathf.Abs(delta.x) < 0.001f && Mathf.Abs(delta.y) < 0.001f) return pCenter;
        float tx = Mathf.Abs(delta.x) < 0.001f ? float.MaxValue : pHalfWidth / Mathf.Abs(delta.x);
        float ty = Mathf.Abs(delta.y) < 0.001f ? float.MaxValue : pHalfHeight / Mathf.Abs(delta.y);
        return pCenter + delta * Mathf.Min(tx, ty);
    }

    /// <summary>
    /// 图钉打开卡片所属氏族的原版氏族页，而不是宗子的人物页。
    ///
    /// 已灭的族没有原版氏族页（World.clans 里已经没有它），旧版在这里直接 return，
    /// 于是上宗/下宗一灭，那颗图钉就成了死键。现在改落「往昔氏族」的档案窗：
    /// 账本里还有它的立族、终年、峰值与族际关系，档案窗的「返回」再进往昔目录。
    /// </summary>
    private void OpenClanPage(long pClanId)
    {
        if (World.world == null || World.world.clans == null) return;
        Clan target = World.world.clans.get(pClanId);
        if (target != null && target.data != null)
        {
            Close();
            SelectedMetas.selected_clan = target;
            ScrollWindow.showWindow("clan");
            return;
        }

        if (LineageLedger.FindClan(pClanId) == null) return;
        // 先开后关：档案窗拿本窗的视口当锚点定尺寸，把它销毁之前必须先建出来。
        ClanArchiveWindow.Open(pClanId, _viewport);
        Close();
    }

    private void Update()
    {
        if (_clan == null || _canvasRoot == null)
        {
            Close();
            return;
        }

        if (_owner != null && !_owner.gameObject.activeInHierarchy)
        {
            Close();
            return;
        }

        if (SelectedMetas.selected_clan != _clan)
        {
            Close();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
        {
            Close();
            return;
        }

        UpdatePinch();
    }

    private void UpdatePinch()
    {
        if (_viewport == null) return;
        Camera camera = UiKit.EventCamera(_canvasRoot);
        Touch first;
        Touch second;
        int held;
        // 两指都必须在视口内起手才算捏合（2026-11-21 审查 S8）：旧版取任意两指，
        // 两指落在工具条或窗外也会缩放平移，与谱面页/世系画布的口径不一致。
        if (!_pinchTouches.Sample(_viewport, camera, out first, out second, out held))
        {
            _pinching = false;
            _pinchDistance = 0f;
            return;
        }

        Vector2 first_point;
        Vector2 second_point;
        if (!LocalPoint(first.position, camera, out first_point)) return;
        if (!LocalPoint(second.position, camera, out second_point)) return;

        Vector2 center = (first_point + second_point) * 0.5f;
        float distance = Vector2.Distance(first_point, second_point);
        if (_pinching && _pinchDistance > 1f)
        {
            _pan += center - _pinchCenter;
            float next = Mathf.Clamp(_zoom * distance / _pinchDistance, MinZoom, MaxZoom);
            // ZoomAt 自己在倍率没变时提前返回，纯平移就漏一次重摆，所以分开判。
            if (Mathf.Abs(next - _zoom) < 0.0001f) ApplyView();
            else ZoomAt(center, next);
        }
        _pinching = true;
        _pinchCenter = center;
        _pinchDistance = distance;
    }

    private bool InsideViewport(Vector2 pScreenPoint, Camera pCamera)
    {
        return _viewport != null &&
               RectTransformUtility.RectangleContainsScreenPoint(_viewport, pScreenPoint, pCamera);
    }

    /// <summary>屏幕点换算成「viewport 左上角为原点、y 向下」的画布坐标，与布局器坐标同向。</summary>
    private bool LocalPoint(Vector2 pScreenPoint, Camera pCamera, out Vector2 pPoint)
    {
        Vector2 local;
        bool valid = RectTransformUtility.ScreenPointToLocalPointInRectangle(
            _viewport, pScreenPoint, pCamera, out local);
        pPoint = new Vector2(local.x - _viewport.rect.xMin, _viewport.rect.yMax - local.y);
        return valid;
    }

    public void OnInitializePotentialDrag(PointerEventData pEvent)
    {
        pEvent.useDragThreshold = true;
    }

    public void OnBeginDrag(PointerEventData pEvent)
    {
        if (_viewport == null) return;
        if (pEvent.button == PointerEventData.InputButton.Right) return;
        if (!InsideViewport(pEvent.position, pEvent.pressEventCamera)) return;

        _dragging = true;
        pEvent.eligibleForClick = false;
        LocalPoint(pEvent.position, pEvent.pressEventCamera, out _lastPointer);
        pEvent.Use();
    }

    public void OnDrag(PointerEventData pEvent)
    {
        if (!_dragging || _pinching) return;
        if (Input.touchCount > 1) return;

        Vector2 local;
        if (LocalPoint(pEvent.position, pEvent.pressEventCamera, out local))
        {
            _pan += local - _lastPointer;
            _lastPointer = local;
            ApplyView();
        }
        pEvent.Use();
    }

    public void OnEndDrag(PointerEventData pEvent)
    {
        _dragging = false;
        pEvent.eligibleForClick = false;
        pEvent.Use();
    }

    public void OnScroll(PointerEventData pEvent)
    {
        if (_viewport == null) return;
        if (!InsideViewport(pEvent.position, pEvent.enterEventCamera)) return;

        Vector2 local;
        if (LocalPoint(pEvent.position, pEvent.enterEventCamera, out local))
            ZoomAt(local, _zoom * Mathf.Pow(1.16f, pEvent.scrollDelta.y));
        pEvent.Use();
    }

    /// <summary>
    /// 把当前世界的活氏族拍成扁平数据，再并上账本里已记终年的氏族。
    /// 父宗已灭时保留 parent_clan_id 原值（失宗），不在这里改写，否则「上宗已灭」就看不出来了。
    /// 覆灭宗从账本档案进图（D151 起档案永不裁剪），与往昔氏族同一数据源。
    /// </summary>
    private static List<ClanTreeEntry> CollectEntries()
    {
        List<ClanTreeEntry> result = new List<ClanTreeEntry>();
        if (World.world == null || World.world.clans == null || World.world.clans.list == null) return result;

        HashSet<long> seen = new HashSet<long>();
        foreach (Clan clan in World.world.clans.list)
        {
            if (clan == null || clan.data == null || clan.isRekt()) continue;

            ClanTreeEntry entry = new ClanTreeEntry();
            entry.Id = clan.getID();
            clan.data.get(DataS.parent_clan_id, out entry.ParentId, -1L);
            clan.data.get(DataS.parent_clan_name, out entry.ParentName, string.Empty);

            // 旧档没有 parent_clan_name：父宗对象若还在（哪怕已灭绝），先把名字补出来。
            if (string.IsNullOrEmpty(entry.ParentName) && entry.ParentId >= 0L)
            {
                Clan parent = World.world.clans.get(entry.ParentId);
                if (parent != null && parent.data != null && !string.IsNullOrEmpty(parent.name))
                {
                    entry.ParentName = parent.name;
                }
            }
            clan.data.get(DataS.clan_tier, out entry.Tier, 1);
            // 旧档没有 clan_tier 键：有父宗必然是分出去的小宗（派生态与账本侧 AppendEndedEntries 同口径），
            // 缺键默认 1 会把已分出百年的支当大宗。
            if (entry.ParentId >= 0L && entry.ParentId != entry.Id && entry.Tier < 2) entry.Tier = 2;
            clan.data.get(DataS.founder_generation, out entry.Generation, 0);

            entry.Name = string.IsNullOrEmpty(clan.name)
                ? L("cn_clan_tree_unknown", "未命名氏族")
                : clan.name;

            long founder_id = clan.data.founder_actor_id;
            entry.FounderId = founder_id;
            string founder_name = clan.data.founder_actor_name;
            if (string.IsNullOrEmpty(founder_name))
            {
                Actor founder = ClanLineageCanvas.Live(founder_id);
                if (founder != null) founder_name = founder.getName();
            }
            entry.Founder = founder_name ?? string.Empty;

            Actor chief = clan.getChief();
            if (chief != null && chief.data != null)
            {
                entry.ChiefId = chief.data.id;
                entry.Chief = chief.getName();
                // 宗子位是摄理时如实标出来：NoChief 标记 + acting_chief_id 是唯一口径。
                entry.Acting = PatriarchalSystem.IsActingChief(clan, chief);
            }
            else
            {
                entry.ChiefId = -1L;
                entry.Chief = string.Empty;
            }

            entry.Members = clan.units == null ? 0 : clan.units.Count;

            Kingdom kingdom = KinUtils.FindRoyalKingdom(clan);
            if (kingdom != null && kingdom.data != null) entry.Kingdom = kingdom.data.name;

            // CloseClan 落笔到对象移除之间可能有几帧窗口期：账本说已终年就照灰白画。
            ClanRecord record;
            if (LineageLedger.TryGetClan(entry.Id, out record) && record != null && record.ended)
            {
                entry.Ended = true;
                entry.EndKind = record.endKind ?? string.Empty;
                entry.PeakSize = record.peakSize;
            }

            seen.Add(entry.Id);
            result.Add(entry);
        }

        AppendEndedEntries(result, seen);
        ResolveParentNames(result);
        return result;
    }

    /// <summary>
    /// 账本里已记终年、活表又没有的氏族补进图：彻底移除的族与 isRekt 的漏项都从这里进来。
    /// Tier 按 parentClanId 派生（≥0 即小宗）；旧档没记父宗的按大宗显示，不猜（旧档未知不补）。
    /// 宗子、在册人数无从考，留空由 LineTwo 走已灭口径。
    /// </summary>
    private static void AppendEndedEntries(List<ClanTreeEntry> pResult, HashSet<long> pSeen)
    {
        IReadOnlyList<ClanRecord> records = LineageLedger.Clans();
        if (records == null) return;

        for (int i = 0; i < records.Count; i++)
        {
            ClanRecord record = records[i];
            if (record == null || !record.ended || record.clanId < 0L || pSeen.Contains(record.clanId)) continue;

            ClanTreeEntry entry = new ClanTreeEntry();
            entry.Id = record.clanId;
            entry.ParentId = record.parentClanId;
            entry.Tier = record.parentClanId >= 0L ? 2 : 1;

            string name = record.Name();
            entry.Name = string.IsNullOrEmpty(name)
                ? L("cn_clan_index_name_unknown", "族名未载") : name;
            entry.Founder = record.founderName ?? string.Empty;
            entry.FounderId = record.founderId;
            entry.Ended = true;
            entry.EndKind = record.endKind ?? string.Empty;
            entry.PeakSize = record.peakSize;

            pSeen.Add(entry.Id);
            pResult.Add(entry);
        }
    }

    /// <summary>
    /// 补父宗名：账本侧条目只记 parentClanId，名字从图内其它条目（含已灭父宗自己）回填，
    /// 失宗卡片才能写「上宗已灭（某某）」。图里没有的父宗不查账本，保持空。
    /// </summary>
    private static void ResolveParentNames(List<ClanTreeEntry> pEntries)
    {
        Dictionary<long, string> names = new Dictionary<long, string>();
        for (int i = 0; i < pEntries.Count; i++)
        {
            ClanTreeEntry entry = pEntries[i];
            if (entry == null || entry.Id < 0L || names.ContainsKey(entry.Id)) continue;
            names.Add(entry.Id, entry.Name);
        }
        for (int i = 0; i < pEntries.Count; i++)
        {
            ClanTreeEntry entry = pEntries[i];
            if (entry == null || entry.ParentId < 0L || !string.IsNullOrEmpty(entry.ParentName)) continue;
            string parent_name;
            if (names.TryGetValue(entry.ParentId, out parent_name)) entry.ParentName = parent_name;
        }
    }

    private static Sprite FrameSprite(Transform pAnchor)
    {
        ScrollWindow window = pAnchor == null ? null : pAnchor.GetComponentInParent<ScrollWindow>();
        if (window == null || window._bg_rect == null) return null;
        Image image = window._bg_rect.GetComponent<Image>();
        return image == null ? null : image.sprite;
    }
}

/// <summary>窗口持有的一张卡片：只记族 ID 与 RectTransform，缩放时批量摆位。</summary>
internal sealed class ClanTreeCard
{
    internal long Id = -1L;
    internal RectTransform Rect;
    /// <summary>卡片内容指纹：复用时指纹一致才只改位置，不重画（审查 S18）。</summary>
    internal string signature;
}

/// <summary>
/// 思维导图的连线层：把世界坐标（y 向下）的折线批量塞进一张 MaskableGraphic，
/// 避免给每条边建一个 Image。OnPopulateMesh 写 (x, -y)，与调用方坐标同向。
/// </summary>
internal sealed class ClanTreeGeometry : MaskableGraphic
{
    private readonly List<Quad> _quads = new List<Quad>();

    internal void Begin()
    {
        _quads.Clear();
    }

    internal void Commit()
    {
        SetVerticesDirty();
    }

    internal void Line(Vector2 pA, Vector2 pB, Color pColor, float pWidth)
    {
        Vector2 delta = pB - pA;
        float length = Mathf.Sqrt(delta.x * delta.x + delta.y * delta.y);
        if (length < 0.01f) return;

        Vector2 normal = new Vector2(-delta.y, delta.x) / length * (pWidth * 0.5f);
        Quad quad;
        quad.A = pA + normal;
        quad.B = pB + normal;
        quad.C = pB - normal;
        quad.D = pA - normal;
        quad.Tint = pColor;
        _quads.Add(quad);
    }

    protected override void OnPopulateMesh(VertexHelper pVertexHelper)
    {
        pVertexHelper.Clear();
        for (int i = 0; i < _quads.Count; i++)
        {
            Quad quad = _quads[i];
            int start = pVertexHelper.currentVertCount;
            pVertexHelper.AddVert(new Vector3(quad.A.x, -quad.A.y, 0f), quad.Tint, Vector2.zero);
            pVertexHelper.AddVert(new Vector3(quad.B.x, -quad.B.y, 0f), quad.Tint, Vector2.zero);
            pVertexHelper.AddVert(new Vector3(quad.C.x, -quad.C.y, 0f), quad.Tint, Vector2.zero);
            pVertexHelper.AddVert(new Vector3(quad.D.x, -quad.D.y, 0f), quad.Tint, Vector2.zero);
            pVertexHelper.AddTriangle(start, start + 1, start + 2);
            pVertexHelper.AddTriangle(start + 2, start + 3, start);
        }
    }

    private struct Quad
    {
        internal Vector2 A;
        internal Vector2 B;
        internal Vector2 C;
        internal Vector2 D;
        internal Color Tint;
    }
}
