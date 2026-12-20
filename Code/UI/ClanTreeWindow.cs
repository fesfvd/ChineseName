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
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 「大宗小宗」整屏页（UI 3.4 净面石雕全屏窗壳）：以本宗为中心的思维导图。
///
/// 窗壳由 <see cref="UiWindow.OpenFullscreen"/> 统一承载（L0 净面石板框 + L+1 石楣 + L-2 居中嵌匾 + 统一窗栈与返回链）；
/// 布局交给纯逻辑的 <see cref="ClanTreeRadialLayout"/>：本宗在中心，祖辈沿正上方一条线，
/// 本宗的后代向下扇形发散，父辈的其它子女（兄弟支）挂在父辈两侧。
///
/// 数据只认 parent_clan_id，失宗（父宗已灭）与父子成环都由布局器兜底；
/// 这里不做法理判断，只展示「谁从属于谁」。
/// </summary>
internal sealed class ClanTreeWindow : MonoBehaviour, IInitializePotentialDragHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
{
    private const float FooterHeight = 24f;

    // 处于 UiWindow 880 设计空间下，卡片尺寸与字号按 3.4 石牌尺度定档，保证所有 Text 高 >= 字号 × 1.45。
    private const float FocusCardWidth = 246f;
    private const float FocusCardHeight = 110f;
    private const float CardWidth = 196f;
    private const float CardHeight = 92f;

    private const float FitPadding = 22f;
    private const float MinZoom = 0.14f;
    private const float MaxZoom = 2.2f;
    // 初次打开固定 1:1，只看见本宗周围；不要为了塞下整棵树先缩到看不清族名。
    private const float DefaultZoomMin = 1f;
    private const float DefaultZoomMax = 1f;

    private static readonly Color UpwardEdgeColor = new Color(0.90f, 0.77f, 0.49f, 0.78f);
    private static readonly Color DownwardEdgeColor = new Color(0.74f, 0.71f, 0.61f, 0.46f);

    private static ClanTreeWindow _instance;

    private Clan _clan;
    private UiWindow _window;
    private Canvas _canvasRoot;
    private Text _summary;
    private Text _footer;
    private Text _zoomLabel;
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
            if (_instance._clan == pClan && _instance._canvasRoot == canvas && _instance._window != null)
            {
                _instance.gameObject.SetActive(true);
                _instance.transform.SetAsLastSibling();
                _instance.Show();
                return;
            }

            Close();
        }

        UiWindow window = UiWindow.OpenFullscreen(pAnchor, PlaqueStyle.Lineage, Title(pClan), delegate { _instance = null; });
        if (window == null) return;

        ClanTreeWindow shell = window.gameObject.AddComponent<ClanTreeWindow>();
        _instance = shell;
        shell._window = window;
        shell._clan = pClan;
        shell._canvasRoot = canvas;
        shell._focusId = pClan.getID();
        shell.Build();
        shell.Show();
    }

    internal static void Close()
    {
        ClanTreeWindow shell = _instance;
        _instance = null;
        if (shell != null && shell._window != null) shell._window.Close();
    }

    /// <summary>取词统一走 UiKit.Localize。</summary>
    private static string L(string pKey, string pFallback)
    {
        return UiKit.Localize(pKey, pFallback);
    }

    private static string Title(Clan pClan)
    {
        string name = pClan == null || pClan.data == null || string.IsNullOrEmpty(pClan.data.name)
            ? L("cn_clan_tree_unknown", "未命名氏族")
            : pClan.data.name;
        return name + " · " + L("cn_clan_tree_title", "大宗小宗");
    }

    private void Show()
    {
        if (_clan == null || _clan.data == null) return;
        if (_focusId < 0L) _focusId = _clan.getID();
        if (_window != null) _window.SetTitle(Title(_clan));
        Render(true);
    }

    private void Build()
    {
        float contentWidth = _window.ContentWidth;
        float contentHeight = _window.ContentHeight;
        Transform root = _window.Content;

        BuildHeaderLegend();
        float toolbarHeight = BuildToolbar(root, contentWidth);

        float viewportTop = toolbarHeight + 6f;
        float viewportHeight = Mathf.Max(140f, contentHeight - viewportTop - FooterHeight - 4f);

        // L-1 凿深内凹石槽画布底
        GameObject viewportObject = new GameObject("cn_clan_tree_viewport", typeof(RectTransform), typeof(Image));
        viewportObject.transform.SetParent(root, false);
        _viewport = viewportObject.transform as RectTransform;
        UiKit.TopLeft(_viewport, 0f, viewportTop, contentWidth, viewportHeight);

        Image viewportBg = viewportObject.GetComponent<Image>();
        viewportBg.sprite = UiChrome.RecessWell(false);
        viewportBg.type = Image.Type.Sliced;
        viewportBg.color = Color.white;
        viewportBg.raycastTarget = true;
        viewportObject.AddComponent<RectMask2D>();

        GameObject geometryObject = new GameObject("cn_clan_tree_geometry", typeof(RectTransform));
        geometryObject.transform.SetParent(viewportObject.transform, false);
        RectTransform geometryRect = geometryObject.transform as RectTransform;
        UiKit.TopLeft(geometryRect, 0f, 0f, contentWidth, viewportHeight);
        _geometry = geometryObject.AddComponent<ClanTreeGeometry>();
        _geometry.raycastTarget = false;

        GameObject nodeObject = new GameObject("cn_clan_tree_nodes", typeof(RectTransform));
        nodeObject.transform.SetParent(viewportObject.transform, false);
        RectTransform nodeRect = nodeObject.transform as RectTransform;
        UiKit.TopLeft(nodeRect, 0f, 0f, contentWidth, viewportHeight);
        _nodeHost = nodeObject.transform;

        BuildFooter(root, contentWidth, viewportTop + viewportHeight + 4f);
        UiKit.ApplyFont(_window.Frame);
    }

    /// <summary>宽屏时在顶栏左侧槽位放 6 档宗法色标图例，一眼对应左侧身份条。</summary>
    private void BuildHeaderLegend()
    {
        if (_window.HeaderLeft == null) return;
        float slotW = _window.HeaderLeft.sizeDelta.x;
        float slotH = _window.HeaderLeft.sizeDelta.y;
        if (slotW < 240f) return;

        Color[] colors =
        {
            ClanTierColor.Home, ClanTierColor.Royal, ClanTierColor.Major,
            ClanTierColor.Minor, ClanTierColor.Lost, ClanTierColor.Ended
        };
        string[] labels =
        {
            L("cn_clan_tree_selected", "本宗"), L("cn_clan_tree_royal", "君统"),
            L("cn_clan_tree_root", "大宗"), L("cn_clan_tree_branch", "小宗"),
            L("cn_clan_tree_lost", "失宗"), L("cn_clan_tree_ended", "已灭")
        };

        const int fontSize = 11;
        const float textH = 18f;
        float x = 0f;
        float centerY = (slotH - textH) * 0.5f;
        for (int i = 0; i < colors.Length; i++)
        {
            float labelW = Mathf.Ceil(UiTextFit.Estimate(labels[i], fontSize)) + 4f;
            float itemW = 10f + labelW + 8f;
            if (x + itemW > slotW) break;

            GameObject dotGo = new GameObject("cn_ct_leg_dot", typeof(RectTransform), typeof(Image));
            dotGo.transform.SetParent(_window.HeaderLeft, false);
            UiKit.TopLeft(dotGo.transform as RectTransform, x, (slotH - 8f) * 0.5f, 8f, 8f);
            Image dotImg = dotGo.GetComponent<Image>();
            dotImg.color = colors[i];
            dotImg.raycastTarget = false;

            Text text = UiKit.TextAt(_window.HeaderLeft, labels[i], fontSize, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, x + 11f, centerY, labelW, textH, UiFontRole.Body);
            text.supportRichText = false;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;

            x += itemW;
        }
    }

    /// <summary>单行 L-1 凹槽工具带（窄屏温和折两行，永不裁切）。</summary>
    private float BuildToolbar(Transform pRoot, float pWidth)
    {
        RectTransform bar = UiToolbar.CreateBar(pRoot, 0f, 2f, pWidth, UiToolbar.BarHeight, "cn_clan_tree_toolbar");

        UiToolbar.StoneButton btnOut = UiToolbar.SquareButton(bar, "cn_ct_zoom_out", "−", 0f, 0f,
            delegate { ZoomAtViewportCenter(_zoom / 1.25f); });
        UiToolbar.StoneButton btnIn = UiToolbar.SquareButton(bar, "cn_ct_zoom_in", "+", 0f, 0f,
            delegate { ZoomAtViewportCenter(_zoom * 1.25f); });
        UiToolbar.StoneButton btnFit = UiToolbar.CompactButton(bar, "cn_ct_fit", L("cn_clan_tree_fit", "全图"),
            0f, 0f, FitAll, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12);
        UiToolbar.StoneButton btnHome = UiToolbar.CompactButton(bar, "cn_ct_home", L("cn_clan_tree_locate", "回到本宗"),
            0f, 0f, ReturnHome, UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 12);

        const float padX = 12f;
        float btnGroupW = btnOut.width + 4f + btnIn.width + 6f + btnFit.width + 6f + btnHome.width;
        bool singleRow = pWidth - padX * 2f - btnGroupW >= 240f;

        float barH;
        if (singleRow)
        {
            barH = UiToolbar.BarHeight;
            float btnY = (barH - UiToolbar.ButtonHeight) * 0.5f;
            float rightX = pWidth - padX - btnGroupW;
            float x = rightX;
            btnOut.SetPosition(x, btnY); x += btnOut.width + 4f;
            btnIn.SetPosition(x, btnY); x += btnIn.width + 6f;
            btnFit.SetPosition(x, btnY); x += btnFit.width + 6f;
            btnHome.SetPosition(x, btnY);

            float sumW = Mathf.Max(80f, rightX - padX - 12f);
            _summary = UiKit.TextAt(bar, string.Empty, 12, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, padX, (barH - 20f) * 0.5f, sumW, 20f, UiFontRole.Body);
        }
        else
        {
            barH = 66f;
            float btnY = 5f;
            float x = Mathf.Max(padX, (pWidth - btnGroupW) * 0.5f);
            btnOut.SetPosition(x, btnY); x += btnOut.width + 4f;
            btnIn.SetPosition(x, btnY); x += btnIn.width + 6f;
            btnFit.SetPosition(x, btnY); x += btnFit.width + 6f;
            btnHome.SetPosition(x, btnY);

            _summary = UiKit.TextAt(bar, string.Empty, 11, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, padX, 39f, Mathf.Max(80f, pWidth - padX * 2f), 19f, UiFontRole.Body);
        }

        bar.sizeDelta = new Vector2(pWidth, barH);
        _summary.supportRichText = false;
        _summary.raycastTarget = false;
        _summary.horizontalOverflow = HorizontalWrapMode.Wrap;
        _summary.verticalOverflow = VerticalWrapMode.Truncate;
        return barH;
    }

    private void BuildFooter(Transform pRoot, float pWidth, float pY)
    {
        GameObject bar = new GameObject("cn_clan_tree_footer", typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(pRoot, false);
        RectTransform rect = bar.transform as RectTransform;
        UiKit.TopLeft(rect, 0f, pY, pWidth, FooterHeight);

        Image bg = bar.GetComponent<Image>();
        bg.color = UiPalette.SlabBase;
        bg.raycastTarget = false;

        UiKit.Hairline(bar.transform, 0f, 0f, pWidth, UiPalette.LipTop);

        float zoomW = 74f;
        float hintW = Mathf.Max(80f, pWidth - zoomW - 22f);
        _footer = UiKit.TextAt(bar.transform, string.Empty, 11, TextAnchor.MiddleLeft,
            UiPalette.SlabInkMuted, 10f, 3f, hintW, 18f, UiFontRole.Body);
        _footer.supportRichText = false;
        _footer.raycastTarget = false;
        _footer.horizontalOverflow = HorizontalWrapMode.Wrap;
        _footer.verticalOverflow = VerticalWrapMode.Truncate;

        _zoomLabel = UiKit.TextAt(bar.transform, "100%", 11, TextAnchor.MiddleRight,
            UiPalette.SlabGold, pWidth - zoomW - 10f, 3f, zoomW, 18f, UiFontRole.Body);
        _zoomLabel.supportRichText = false;
        _zoomLabel.raycastTarget = false;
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

        UpdateSummary(component, by_id);
        if (_footer != null)
        {
            _footer.text = component.Count == 0
                ? L("cn_clan_tree_empty", "尚无氏族记录")
                : L("cn_clan_tree_hint", "拖动平移 · 滚轮/双指缩放 · 点节点以其为中心 · 图钉打开氏族页");
        }

        UiKit.ApplyFont(_nodeHost);

        if (pResetZoom) ResetView();
        else
        {
            CenterFocus();
            ApplyView();
        }
    }

    private int RingOf(long pId)
    {
        int ring;
        return _layout != null && _layout.rings.TryGetValue(pId, out ring) ? ring : 0;
    }

    private void UpdateSummary(List<ClanTreeEntry> pComponent, Dictionary<long, ClanTreeEntry> pById)
    {
        if (_summary == null) return;
        if (pComponent.Count == 0)
        {
            _summary.text = L("cn_clan_tree_empty", "尚无氏族记录");
            if (_window != null) _window.SetSubtitle(string.Empty);
            return;
        }

        string focus_name = string.Empty;
        ClanTreeEntry focus;
        if (pById.TryGetValue(_focusId, out focus)) focus_name = focus.Name;
        if (string.IsNullOrEmpty(focus_name)) focus_name = L("cn_clan_tree_unknown", "未命名氏族");

        // 不能按「有没有父宗在表里」数大宗；已灭的族不进大宗/小宗，防双计。
        int major = 0;
        int ended = 0;
        foreach (ClanTreeEntry entry in pComponent)
        {
            if (entry == null) continue;
            if (ClanTreeModel.IsMajor(entry)) major++;
            if (entry.Ended) ended++;
        }

        string focusPart = string.Format(L("cn_clan_tree_focus", "以 {0} 为中心"), focus_name);
        _summary.text = string.Format(L("cn_clan_tree_summary", "大宗 {0} · 小宗 {1} · 已灭 {2} · 共 {3} 族"),
            major, pComponent.Count - major - ended, ended, pComponent.Count)
            + " · " + focusPart;
        if (_window != null) _window.SetSubtitle(focusPart);
    }

    /// <summary>
    /// 取这一族的卡片：身份与数据都没变就复用上一张（只改位置），变了才重画这一张。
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
               + "|" + pEntry.Tier + "|" + pEntry.BranchLevel + "|" + pEntry.ParentName + "|" + pEntry.Standing;
    }

    /// <summary>UI 3.4 净面凸起宗族卡：L+1 RaisedPlinth + 左 4px 宗法身份条 + 零模糊硬边焦点金框 + L-2 右上图钉。</summary>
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
        background.sprite = UiChrome.RaisedPlinth();
        background.type = Image.Type.Sliced;

        // 颜色只表示宗法身份（D43 配色统一），融入 3.4 净面苍石/乌木体系。
        Color tier = ClanTierColor.Of(pHome, pRoyal, pMajor, pOrphan, pEntry.Ended);
        Color baseStone = pFocus ? UiPalette.TabletFounder : (pEntry.Ended ? UiPalette.SlabRecess : UiPalette.SlabRowOdd);
        background.color = Color.Lerp(baseStone, ClanTierColor.Card(tier, pFocus), 0.35f);
        background.raycastTarget = true;

        // 顶沿 1px 受光棱
        UiKit.Hairline(go.transform, 1f, 1f, width - 2f, pFocus ? UiPalette.BronzeHi : UiPalette.LipTop);

        // 左侧 4px 身份色条 + 1px 刻缝暗线
        GameObject band = new GameObject("cn_clan_tree_band", typeof(RectTransform), typeof(Image));
        band.transform.SetParent(go.transform, false);
        UiKit.TopLeft(band.transform as RectTransform, 1f, 1f, 4f, height - 6f);
        Image bandImage = band.GetComponent<Image>();
        bandImage.color = ClanTierColor.Band(tier);
        bandImage.raycastTarget = false;
        UiKit.VLine(go.transform, 5f, 1f, height - 6f, UiPalette.EdgeDark);

        // 焦点卡四边 1px 清晰古铜金框（绝不用模糊 Outline）
        if (pFocus)
        {
            UiKit.Hairline(go.transform, 0f, 0f, width, UiPalette.SlabGold);
            UiKit.Hairline(go.transform, 0f, height - 4f, width, UiPalette.Bronze);
            UiKit.VLine(go.transform, 0f, 0f, height - 3f, UiPalette.SlabGold);
            UiKit.VLine(go.transform, width - 1f, 0f, height - 3f, UiPalette.SlabGold);
        }

        Button button = go.AddComponent<Button>();
        button.targetGraphic = background;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = UiPalette.StoneTint();
        long card_id = pEntry.Id;
        button.onClick.AddListener(delegate { FocusClan(card_id); });

        float pinSize = pFocus ? 26f : 22f;
        float textLeft = 10f;
        float textWidth = Mathf.Max(40f, width - textLeft - pinSize - 10f);
        float detailWidth = Mathf.Max(40f, width - textLeft - 8f);

        string title = pEntry.Name;
        if (pHome) title += " · " + L("cn_clan_tree_selected", "本宗");
        if (pRoyal) title += " · " + L("cn_clan_tree_royal", "君统");
        if (pEntry.Acting) title += " · " + L("cn_clan_tree_acting", "摄理");
        if (pEntry.Ended) title += " · " + L("cn_clan_tree_ended", "已灭");

        int titleSize = pFocus ? 15 : 12;
        float titleH = pFocus ? 24f : 20f;
        Color titleColor = pFocus
            ? UiPalette.SlabGold
            : (pEntry.Ended ? UiPalette.SlabInkMuted : UiPalette.SlabInk);
        Text nameText = UiKit.TextAt(go.transform, UiTextFit.Truncate(title, textWidth, titleSize),
            titleSize, TextAnchor.MiddleLeft, titleColor,
            textLeft, pFocus ? 7f : 5f, textWidth, titleH,
            pFocus ? UiFontRole.Title : UiFontRole.Body);
        nameText.supportRichText = false;
        nameText.raycastTarget = false;
        nameText.horizontalOverflow = HorizontalWrapMode.Wrap;
        nameText.verticalOverflow = VerticalWrapMode.Truncate;

        int detailSize = pFocus ? 11 : 10;
        float detailH = pFocus ? 19f : 17f;
        float lineOneY = pFocus ? 36f : 28f;
        string lineOneRaw = LineOne(pEntry);
        Text lineOne = UiKit.TextAt(go.transform, UiTextFit.Truncate(lineOneRaw, detailWidth, detailSize),
            detailSize, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
            textLeft, lineOneY, detailWidth, detailH, UiFontRole.Body);
        lineOne.supportRichText = false;
        lineOne.raycastTarget = false;
        lineOne.horizontalOverflow = HorizontalWrapMode.Wrap;
        lineOne.verticalOverflow = VerticalWrapMode.Truncate;

        string lineTwoRaw = LineTwo(pEntry, pOrphan);
        Text lineTwo = UiKit.TextAt(go.transform, UiTextFit.Truncate(lineTwoRaw, detailWidth, detailSize),
            detailSize, TextAnchor.MiddleLeft,
            pOrphan ? UiPalette.BronzeHi : UiPalette.SlabInkMuted,
            textLeft, lineOneY + detailH + 2f, detailWidth, detailH, UiFontRole.Body);
        lineTwo.supportRichText = false;
        lineTwo.raycastTarget = false;
        lineTwo.horizontalOverflow = HorizontalWrapMode.Wrap;
        lineTwo.verticalOverflow = VerticalWrapMode.Truncate;

        string standing = L("cn_local_standing", "郡望") + " · " + (string.IsNullOrEmpty(pEntry.Standing)
            ? L("cn_local_unformed", "尚未成望") : pEntry.Standing);
        Text seat = UiKit.TextAt(go.transform, UiTextFit.Truncate(standing, detailWidth, detailSize),
            detailSize, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted, textLeft,
            lineOneY + 2f * (detailH + 2f), detailWidth, detailH, UiFontRole.Body);
        seat.supportRichText = false;
        seat.raycastTarget = false;
        UiRowTip.Attach(go, title, lineOneRaw + "\n" + lineTwoRaw + "\n" + standing);

        // 图钉按活族/已灭分流：活族进原版氏族页，已灭族进「往昔氏族」档案窗。
        MakePin(go.transform, pinSize, pEntry.Id, pEntry.Ended);

        ClanTreeCard card = new ClanTreeCard();
        card.Id = pEntry.Id;
        card.Rect = rect;
        return card;
    }

    private static string LineOne(ClanTreeEntry pEntry)
    {
        string founder = string.IsNullOrEmpty(pEntry.Founder)
            ? L("cn_clan_tree_missing", "—") : pEntry.Founder;
        string tier = ClanTreeModel.IsMajor(pEntry)
            ? L("cn_clan_tree_root", "大宗")
            : L("cn_clan_tree_branch", "小宗");
        string text = tier;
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
            text = L("cn_clan_tree_ended", "已灭") + " · " + ClanIndexData.EndKindText(pEntry.EndKind);
            if (pEntry.PeakSize > 0)
            {
                text += " · " + string.Format(L("cn_clan_tree_peak", "峰值 {0} 人"), pEntry.PeakSize);
            }
        }
        else
        {
            string chief = string.IsNullOrEmpty(pEntry.Chief)
                ? L("cn_clan_tree_missing", "—") : pEntry.Chief;
            // 摄理只代行宗主权，不是宗子（宪法 6.4）。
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
        GameObject buttonObject = new GameObject("cn_clan_tree_pin",
            typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(pParent, false);

        RectTransform rect = buttonObject.transform as RectTransform;
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-5f, -5f);
        rect.sizeDelta = new Vector2(pSize, pSize);

        Image background = buttonObject.GetComponent<Image>();
        background.sprite = UiChrome.RecessWell(true);
        background.type = Image.Type.Sliced;
        background.color = Color.white;
        background.raycastTarget = true;

        Button button = buttonObject.GetComponent<Button>();
        button.transition = Selectable.Transition.ColorTint;
        button.colors = UiPalette.StoneTint();
        long clanId = pClanId;
        button.onClick.AddListener(delegate { OpenClanPage(clanId); });

        GameObject iconObject = new GameObject("cn_clan_tree_pin_icon",
            typeof(RectTransform), typeof(Image));
        iconObject.transform.SetParent(buttonObject.transform, false);
        RectTransform iconRect = iconObject.transform as RectTransform;
        iconRect.anchorMin = Vector2.zero;
        iconRect.anchorMax = Vector2.one;
        iconRect.offsetMin = new Vector2(3f, 3f);
        iconRect.offsetMax = new Vector2(-3f, -3f);

        Image icon = iconObject.GetComponent<Image>();
        icon.sprite = pEnded
            ? SpriteTextureLoader.getSprite("ui/Icons/iconDeadKingdom")
            : SpriteTextureLoader.getSprite("ui/Icons/iconGPS");
        if (icon.sprite == null) icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconGPS");
        if (icon.sprite == null) icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconCitySelect");
        if (icon.sprite == null) icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconArrowDestination");
        icon.raycastTarget = false;
        icon.preserveAspect = true;
        button.targetGraphic = background;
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
        float zoom = Mathf.Min((view_width - 16f) / content_width, (view_height - 16f) / content_height);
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
        if (_zoomLabel != null) _zoomLabel.text = Mathf.RoundToInt(_zoom * 100f) + "%";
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

        if (pEdge.Upward)
        {
            _geometry.Line(a, b, UpwardEdgeColor, 1.8f);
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
            _geometry.Line(previous, point, DownwardEdgeColor, 1.4f);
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
    /// 图钉打开卡片所属氏族的原版氏族页；已灭的族落到「往昔氏族」档案窗。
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
        Transform anchor = _window != null ? (Transform)_window.Content : _viewport;
        ClanArchiveWindow.OpenFromSource(pClanId, anchor, ClanArchiveWindow.ReturnTarget.Tree);
    }

    private void Update()
    {
        if (_clan == null || _canvasRoot == null || _window == null)
        {
            Close();
            return;
        }

        if (SelectedMetas.selected_clan != _clan)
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

            if (string.IsNullOrEmpty(entry.ParentName) && entry.ParentId >= 0L)
            {
                Clan parent = World.world.clans.get(entry.ParentId);
                if (parent != null && parent.data != null && !string.IsNullOrEmpty(parent.name))
                {
                    entry.ParentName = parent.name;
                }
            }
            clan.data.get(DataS.clan_tier, out entry.Tier, 1);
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

            ClanRecord record = LineageLedger.FindClan(entry.Id);
            entry.Standing = ClanResidenceService.Standing(record);
            if (record != null && record.ended)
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
            entry.Standing = ClanResidenceService.Standing(record);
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
