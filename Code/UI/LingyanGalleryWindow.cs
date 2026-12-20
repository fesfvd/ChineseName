using System;
using System.Collections.Generic;
using System.Globalization;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 凌烟阁（F10）UI 3.4 全屏净面石雕绘像画廊：
/// - 顶栏：上一朝 / 下一朝 / 太庙 ↗ + 居中 L-2 嵌匾 + 刷新 / 敕定 / 关闭；
/// - 单行凹槽工具带：视图（正榜/当朝俊彦/待证与旧录）、筛选（全部/文治/武功、生前身后/仅看在世）、排序；
/// - 凌烟尊席前三甲：左第二席、中第一席（抬高卡片高 1/3 + 两级净面石座「凌烟首席」）、右第三席，严格中轴对称；
/// - 阁中绘像 4–24 席：每行严格居中对称，杜绝左偏留空列；
/// - 所有画卡中央预留 L-2 深凹画龛，在世直挂原版 UiUnitAvatarElement 活人立像与地图定位 ⌖，已故切古铜姓氏铭印；
/// - 深度 B/N/G/R、A/K/J/斩王/战殁拆解与独立敕定全部收进按需 UiWindow.OpenModal 紧凑弹层。
/// </summary>
internal sealed partial class LingyanGalleryWindow : MonoBehaviour
{
    private const float MaxHallWidth = 1120f;
    private const float WideBreakpoint = 620f;
    private const float DecreeBarHeight = 28f;
    private const float HonorCardWidth = 192f;
    private const float HonorCardHeight = 186f;
    private const float HonorLiftPx = 62f; // 186 / 3 = 62px，严格抬高 1/3
    private const float HonorGap = 18f;
    private const float GridCardWidth = 170f;
    private const float GridCardHeight = 158f;
    private const float GridGap = 12f;
    private const int RisingView = 1;

    private static readonly Color AliveGreen = new Color32(0xB1, 0xC5, 0x8C, 255);
    private static readonly Color DecreeTopShadow = new Color32(0x26, 0x10, 0x0D, 255);
    private static readonly Color DeadNicheBg = new Color32(0x15, 0x16, 0x12, 255);
    private static readonly Color ProgressTrackBg = new Color32(0x16, 0x18, 0x13, 255);
    private static readonly string[] CnRank =
    {
        "一", "二", "三", "四", "五", "六", "七", "八", "九", "十",
        "十一", "十二", "十三", "十四", "十五", "十六", "十七", "十八", "十九", "二十",
        "廿一", "廿二", "廿三", "廿四"
    };

    private static LingyanGalleryWindow _instance;
    private static UiUnitAvatarElement _avatarPrefab;

    private long _kingdomId = -1L;
    private int _polityIndex;
    private object _graph;
    private GameLanguageAsset _language;
    private Transform _anchor;
    private UiWindow _window;
    private UiWindow _detailWindow;
    private ClanScrollList _scroll;
    private RectTransform _decreeBar;
    private Text _decreeBarText;
    private RectTransform _toolbarBar;
    private UiToolbar.StoneButton _prev, _next, _templeBtn, _refresh, _edit;
    private UiToolbar.SegmentedGroup _viewSeg, _trackSeg, _lifeSeg, _sortSeg;
    private LingyanGalleryReport _report;
    private readonly Dictionary<long, CareerIdentityReport.Identity> _careerIdentities = new();

    private int _viewMode;   // 0=正榜 1=当朝俊彦 2=待证与旧录
    private int _trackMode;  // 0=全部 1=文治 2=武功
    private int _lifeMode;   // 0=生前身后 1=仅看在世
    private int _sortMode;   // 0=总分 1=文治 2=武功
    private bool _editing;

    internal static void Open(long pKingdomId, Transform pAnchor, int pPolityIndex = 0)
    {
        if (pKingdomId < 0L || pAnchor == null || !LineageLedger.WorldReady) return;
        Close();
        UiWindow window = UiWindow.OpenFullscreen(pAnchor, PlaqueStyle.Hall, L("cn_lingyan_title", "凌烟阁"),
            delegate { if (_instance != null) _instance.CloseDetails(); _instance = null; });
        if (window == null) return;
        var shell = window.gameObject.AddComponent<LingyanGalleryWindow>();
        shell._window = window;
        shell._anchor = pAnchor;
        shell._kingdomId = pKingdomId;
        shell._polityIndex = pPolityIndex;
        shell._graph = LineageLedger.Graph;
        shell._language = LocalizedTextManager.current_language;
        _instance = shell;
        shell.Build();
        shell.Render(true);
    }

    internal static void Close()
    {
        LingyanGalleryWindow shell = _instance;
        _instance = null;
        if (shell == null) return;
        shell.CloseDetails();
        if (shell._window != null) shell._window.Close();
    }

    internal static void RefreshForKingdom(long pKingdomId)
    {
        if (_instance != null && _instance._kingdomId == pKingdomId) _instance.Render(false);
    }

    private static UiUnitAvatarElement AvatarPrefab()
    {
        if (_avatarPrefab == null)
            _avatarPrefab = Resources.Load<UiUnitAvatarElement>("ui/UnitAvatarElement");
        return _avatarPrefab;
    }

    private void Build()
    {
        BuildHeaderControls();

        // 敕定细提示条（默认隐藏）
        var barGo = new GameObject("cn_lingyan_decree_bar", typeof(RectTransform), typeof(Image));
        barGo.transform.SetParent(_window.Content, false);
        _decreeBar = barGo.transform as RectTransform;
        UiKit.TopLeft(_decreeBar, 0f, 0f, _window.ContentWidth, DecreeBarHeight);
        Image barImg = barGo.GetComponent<Image>();
        barImg.color = UiPalette.DecreeBarBg;
        barImg.raycastTarget = false;
        UiKit.Hairline(_decreeBar, 0f, 0f, _window.ContentWidth, DecreeTopShadow);
        UiKit.Hairline(_decreeBar, 0f, 1f, _window.ContentWidth, DecreeTopShadow);
        UiKit.Hairline(_decreeBar, 0f, DecreeBarHeight - 1f, _window.ContentWidth, UiPalette.EdgeDark);
        _decreeBarText = MakeText(_decreeBar,
            L("cn_lingyan_decree_bar", "敕定模式已启 —— 点击任意功臣画象可赐入阁、定排位（1–24）或黜出（与太庙独立保存）"),
            11, TextAnchor.MiddleCenter, UiPalette.DecreeBarText,
            10f, 4f, Mathf.Max(40f, _window.ContentWidth - 20f), 18f, UiFontRole.Body);
        _decreeBar.gameObject.SetActive(false);

        // 单行凹槽工具带
        _toolbarBar = UiToolbar.CreateBar(_window.Content, 0f, 0f, _window.ContentWidth, UiToolbar.BarHeight,
            "cn_lingyan_toolbar");
        _viewSeg = UiToolbar.CreateSegmented(_toolbarBar, "cn_lingyan_view_seg",
            new[] { L("cn_lingyan_tab_main", "正榜"), L("cn_lingyan_tab_rising", "当朝俊彦"), L("cn_lingyan_tab_special", "待证与旧录") },
            0, delegate(int idx) { if (_viewMode == idx) return; _viewMode = idx; Render(true); }, 0f, 0f, 12, 14f);
        _trackSeg = UiToolbar.CreateSegmented(_toolbarBar, "cn_lingyan_track_seg",
            new[] { L("cn_lingyan_all", "全部"), L("cn_lingyan_civil", "文治"), L("cn_lingyan_martial", "武功") },
            0, delegate(int idx) { if (_trackMode == idx) return; _trackMode = idx; Render(true); }, 0f, 0f, 12, 12f);
        _lifeSeg = UiToolbar.CreateSegmented(_toolbarBar, "cn_lingyan_life_seg",
            new[] { L("cn_lingyan_life_all", "生前身后"), L("cn_lingyan_life_alive", "仅看在世") },
            0, delegate(int idx) { if (_lifeMode == idx) return; _lifeMode = idx; Render(true); }, 0f, 0f, 12, 12f);
        _sortSeg = UiToolbar.CreateSegmented(_toolbarBar, "cn_lingyan_sort_seg",
            new[] { L("cn_lingyan_sort_total", "总分"), L("cn_lingyan_civil", "文治"), L("cn_lingyan_martial", "武功") },
            0, delegate(int idx) { if (_sortMode == idx) return; _sortMode = idx; Render(true); }, 0f, 0f, 12, 12f);

        _scroll = ClanScrollList.Create(_window.Content, _window.Content,
            _window.ContentWidth, 0f, 10f, "cn_lingyan_scroll", 10f);
        _scroll.scroll.viewport.GetComponent<Image>().color = UiPalette.Transparent;
    }

    private void BuildHeaderControls()
    {
        bool compact = _window.HeaderSlotWidth < 210f;
        float slotH = UiWindow.SlabHeaderHeight;
        float btnY = (slotH - UiToolbar.ButtonHeight) * 0.5f;

        if (_window.HeaderLeft != null)
        {
            string prevLabel = compact ? "‹" : L("cn_temple_prev_full", "‹ 上一朝");
            string nextLabel = compact ? "›" : L("cn_temple_next_full", "下一朝 ›");
            _prev = UiToolbar.CompactButton(_window.HeaderLeft, "cn_lingyan_prev", prevLabel,
                0f, btnY, delegate { ChangePolity(-1); }, UiToolbar.ButtonTone.Stone,
                compact ? 29f : 0f, UiToolbar.ButtonHeight, 12);
            _next = UiToolbar.CompactButton(_window.HeaderLeft, "cn_lingyan_next", nextLabel,
                _prev.width + 6f, btnY, delegate { ChangePolity(1); }, UiToolbar.ButtonTone.Stone,
                compact ? 29f : 0f, UiToolbar.ButtonHeight, 12);
            _templeBtn = UiToolbar.CompactButton(_window.HeaderLeft, "cn_lingyan_to_temple",
                L("cn_lingyan_to_temple", "太庙 ↗"), _prev.width + _next.width + 12f, btnY,
                SwitchToTemple, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12);
        }

        if (_window.HeaderRight != null)
        {
            _refresh = UiToolbar.CompactButton(_window.HeaderRight, "cn_lingyan_refresh",
                L("cn_temple_refresh", "刷新"), 0f, btnY,
                delegate { CloseDetails(); Render(false); }, UiToolbar.ButtonTone.Stone,
                0f, UiToolbar.ButtonHeight, 12);
            _edit = UiToolbar.CompactButton(_window.HeaderRight, "cn_lingyan_edit",
                L("cn_temple_edit", "敕定"), 0f, btnY, delegate
                {
                    if (!CanWrite()) return;
                    _editing = !_editing;
                    CloseDetails();
                    Render(false);
                }, UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 12);
            LayoutRightHeaderButtons();
        }
    }

    private void LayoutRightHeaderButtons()
    {
        if (_window.HeaderRight == null || _edit == null || _refresh == null) return;
        float slotW = _window.HeaderRight.sizeDelta.x;
        float btnY = (_window.HeaderRight.sizeDelta.y - UiToolbar.ButtonHeight) * 0.5f;
        float editX = Mathf.Max(0f, slotW - _edit.width);
        _edit.SetPosition(editX, btnY);
        float refreshX = editX - 6f - _refresh.width;
        bool showRefresh = refreshX >= 0f;
        _refresh.rect.gameObject.SetActive(showRefresh);
        if (showRefresh) _refresh.SetPosition(refreshX, btnY);
    }

    private float LayoutToolbar(float pTopY)
    {
        float cw = _window.ContentWidth;
        const float padX = 14f;
        const float gapX = 8f;
        const float rowGap = 5f;
        UiToolbar.SegmentedGroup[] groups = { _viewSeg, _trackSeg, _lifeSeg, _sortSeg };
        float x = padX;
        float y = 6f;
        float rowHeight = 0f;
        for (int i = 0; i < groups.Length; i++)
        {
            UiToolbar.SegmentedGroup g = groups[i];
            if (x > padX && x + g.width > cw - padX)
            {
                x = padX;
                y += rowHeight + rowGap;
                rowHeight = 0f;
            }
            g.SetPosition(x, y);
            x += g.width + gapX;
            rowHeight = Mathf.Max(rowHeight, g.height);
        }
        float barH = y + rowHeight + 6f;
        UiKit.TopLeft(_toolbarBar, 0f, pTopY, cw, barH);
        return barH;
    }

    private void Render(bool pReset)
    {
        if (_window == null || _scroll == null) return;
        _report = LingyanGalleryReport.Build(_kingdomId, _polityIndex);
        _careerIdentities.Clear();
        _polityIndex = _report.polityIndex;
        if (!CanWrite()) _editing = false;

        string realmTitle = string.IsNullOrEmpty(_report.dynastyName) ? _report.kingdomName : _report.dynastyName;
        string plaqueTitle = string.IsNullOrEmpty(realmTitle)
            ? L("cn_lingyan_title", "凌烟阁")
            : realmTitle + " · " + L("cn_lingyan_title", "凌烟阁");
        _window.SetTitle(plaqueTitle);
        _window.SetSubtitle(_report.available
            ? _report.context == LingyanContext.Current
                ? string.Format(L("cn_lingyan_sub_current", "正榜 {0}/24 席 · 本国在世 {1} 人 · {2}"),
                _report.merits.ranking.Count, _report.aliveSubjectCount, _report.dynastySpan)
                : _report.context == LingyanContext.Unknown
                    ? string.Format(L("cn_lingyan_sub_unknown", "正榜 {0}/24 席 · 国朝状态待核"), _report.merits.ranking.Count)
                    : string.Format(L("cn_lingyan_sub_history", "正榜 {0}/24 席 · 历史评定 · {1}"),
                    _report.merits.ranking.Count, _report.dynastySpan)
            : L("cn_temple_unavailable", "本朝尚无可考档案。"));
        if (_viewSeg.items.Count > RisingView)
            _viewSeg.items[RisingView].label.text = RisingTitle(false);

        if (_edit != null)
        {
            _edit.SetText(_editing ? L("cn_temple_edit_done", "结束敕定") : L("cn_temple_edit", "敕定"));
            _edit.SetTone(_editing ? UiToolbar.ButtonTone.SealActive : UiToolbar.ButtonTone.Gold);
            _edit.SetInteractable(_report.available && CanWrite());
            LayoutRightHeaderButtons();
        }
        int pos = _report.polities.FindIndex(p => p.index == _polityIndex);
        if (_prev != null) _prev.SetInteractable(pos > 0);
        if (_next != null) _next.SetInteractable(pos >= 0 && pos + 1 < _report.polities.Count);
        if (_templeBtn != null) _templeBtn.SetInteractable(_report.available);

        bool showDecree = _editing && _report.available && CanWrite();
        _decreeBar.gameObject.SetActive(showDecree);
        float topY = showDecree ? DecreeBarHeight : 0f;
        float barH = LayoutToolbar(topY);
        float scrollTop = topY + barH + 4f;
        float scrollH = Mathf.Max(100f, _window.ContentHeight - scrollTop - 4f);
        UiKit.TopLeft(_scroll.transform as RectTransform, 0f, scrollTop, _window.ContentWidth, scrollH);
        _scroll.SetWidth(_window.ContentWidth);
        _scroll.SetSource(_window.Content, scrollTop + 4f);

        _viewSeg.SetSelected(_viewMode);
        _trackSeg.SetSelected(_trackMode);
        _lifeSeg.SetSelected(_lifeMode);
        _sortSeg.SetSelected(_sortMode);

        UiKit.Clear(_scroll.content);
        float listW = _scroll.ListWidth - 4f;
        float hallW = Mathf.Min(MaxHallWidth, Mathf.Max(280f, listW - 20f));
        float sideX = Mathf.Max(0f, (listW - hallW) * 0.5f);

        if (!_report.available)
        {
            BuildEmptyWell(listW, sideX, hallW, L("cn_lingyan_title", "凌烟阁"),
                L("cn_temple_unavailable", "本朝尚无可考档案。"));
        }
        else if (_viewMode == 0)
        {
            RenderMainGallery(listW, sideX, hallW);
        }
        else if (_viewMode == RisingView)
        {
            RenderRisingView(listW, sideX, hallW);
        }
        else
        {
            RenderSpecialView(listW, sideX, hallW);
        }

        if (_report.available && _editing)
            RenderDecreePoolBox(listW, sideX, hallW);

        UiKit.ApplyFont(_window.Frame);
        PlainText(_window.Frame);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
        if (pReset) _scroll.ResetToTop();
    }

    // ---------------------------------------------------------------- 视图一：正榜（尊席 + 居中画象阵）

    private void RenderMainGallery(float pListW, float pSideX, float pHallW)
    {
        List<MeritCandidate> items = FilterAndSort(_report.merits.ranking, true);
        if (items.Count == 0)
        {
            BuildEmptyWell(pListW, pSideX, pHallW, L("cn_lingyan_sec_gallery", "凌 烟 绘 像"),
                L("cn_lingyan_empty_main_qualified", "当前筛选下暂无符合资格的入阁人物"));
            return;
        }

        bool showHonor = _trackMode == 0 && _sortMode == 0;
        if (showHonor)
        {
            BuildHonorPodiumWell(pListW, pSideX, pHallW, items);
            int gridStart = items.FindIndex(c => c.galleryRank > 3);
            if (gridStart >= 0)
            {
                BuildDividerRow(pListW, pSideX, pHallW, L("cn_lingyan_ledge", "阁 中 绘 像 · 第 四 至 廿 四 席"));
                BuildCenteredPortraitGrid(pListW, pSideX, pHallW, items, gridStart);
            }
        }
        else
        {
            BuildFilteredGridWell(pListW, pSideX, pHallW, items);
        }
    }

    private void BuildHonorPodiumWell(float pListW, float pSideX, float pHallW, List<MeritCandidate> pItems)
    {
        RectTransform row = Row(_scroll.content, pListW);
        RectTransform well = MakeRecessWell(row, "cn_lingyan_honor_well", pSideX, 0f, pHallW, 100f, false);
        const float padX = 16f;
        float innerW = Mathf.Max(220f, pHallW - padX * 2f);

        UiSectionHeader.Centered(well, innerW, L("cn_lingyan_sec_honor", "凌 烟 尊 席"), string.Empty, padX, 8f);
        float stageY = 40f;
        float usedH;
        MeritCandidate first = pItems.Find(c => c.galleryRank == 1);
        MeritCandidate second = pItems.Find(c => c.galleryRank == 2);
        MeritCandidate third = pItems.Find(c => c.galleryRank == 3);

        if (innerW >= WideBreakpoint)
        {
            // 桌面对称尊座：左第二席（下沉 1/3）、中第一席（居顶 + 首席两级石座）、右第三席（下沉 1/3）
            float cardW = Mathf.Min(HonorCardWidth, Mathf.Floor((innerW - HonorGap * 2f) / 3f));
            float totalW = cardW * 3f + HonorGap * 2f;
            float baseX = padX + (innerW - totalW) * 0.5f;

            // 左：第二席
            float cardH = HonorCardHeight + Mathf.Max(PortraitNameplateHeight(first, cardW),
                Mathf.Max(PortraitNameplateHeight(second, cardW), PortraitNameplateHeight(third, cardW)));
            PlaceHonorSlot(well, second, 2, baseX, stageY + HonorLiftPx, cardW, cardH, false, 78f);
            // 中：第一席（抬高 1/3 + 两级石座）
            PlaceHonorSlot(well, first, 1, baseX + cardW + HonorGap, stageY, cardW, cardH, true, 78f);
            BuildFirstSeatDais(well, baseX + cardW + HonorGap, stageY + cardH + 5f, cardW);
            // 右：第三席
            PlaceHonorSlot(well, third, 3, baseX + (cardW + HonorGap) * 2f, stageY + HonorLiftPx, cardW, cardH, false, 78f);

            usedH = HonorLiftPx + cardH + 6f;
        }
        else
        {
            // 竖屏 720×1280：第一席居中置顶 + 第二/三席左右对称并列其下
            float firstW = Mathf.Min(HonorCardWidth, innerW);
            float firstX = padX + (innerW - firstW) * 0.5f;
            float firstH = 178f + PortraitNameplateHeight(first, firstW);
            PlaceHonorSlot(well, first, 1, firstX, stageY, firstW, firstH, true, 70f);
            BuildFirstSeatDais(well, firstX, stageY + firstH + 4f, firstW);

            float pairY = stageY + firstH + 30f;
            float sideW = Mathf.Floor((innerW - 10f) * 0.5f);
            float sideH = 172f + Mathf.Max(PortraitNameplateHeight(second, sideW), PortraitNameplateHeight(third, sideW));
            PlaceHonorSlot(well, second, 2, padX, pairY, sideW, sideH, false, 70f);
            PlaceHonorSlot(well, third, 3, padX + sideW + 10f, pairY, sideW, sideH, false, 70f);
            usedH = (pairY - stageY) + sideH + 6f;
        }

        float wellH = stageY + usedH + 8f;
        UiKit.TopLeft(well, pSideX, 0f, pHallW, wellH);
        SizeRow(row, pListW, wellH);
    }

    private void PlaceHonorSlot(Transform pParent, MeritCandidate pCand, int pRank,
        float pX, float pY, float pW, float pH, bool pIsFirst, float pNicheSize)
    {
        if (pCand != null)
        {
            BuildPortraitCard(pParent, pCand, pRank, pX, pY, pW, pH, true, pIsFirst, pNicheSize);
            return;
        }
        RectTransform niche = MakeRecessWell(pParent, "cn_lingyan_empty_honor_" + pRank, pX, pY, pW, pH, true);
        string label = string.Format(L("cn_lingyan_honor_vacant", "第 {0} 席 虚 待"), RankLabel(pRank));
        MakeText(niche, label, 12, TextAnchor.MiddleCenter, UiPalette.SlabInkFaint,
            8f, (pH - 20f) * 0.5f, pW - 16f, 20f, UiFontRole.Title);
    }

    private static void BuildFirstSeatDais(Transform pParent, float pX, float pY, float pCardW)
    {
        // 上级石台
        var topGo = new GameObject("cn_lingyan_dais_top", typeof(RectTransform), typeof(Image));
        topGo.transform.SetParent(pParent, false);
        RectTransform topR = topGo.transform as RectTransform;
        UiKit.TopLeft(topR, pX, pY, pCardW, 7f);
        Image topImg = topGo.GetComponent<Image>();
        topImg.color = UiPalette.SlabRaised;
        topImg.raycastTarget = false;
        UiKit.Hairline(topR, 0f, 0f, pCardW, UiPalette.LipTop);
        UiKit.Hairline(topR, 0f, 6f, pCardW, UiPalette.EdgeDark);

        // 下级宽石座（左右各外扩 8px，阴刻「凌烟首席」）
        float botW = pCardW + 16f;
        float botX = pX - 8f;
        var botGo = new GameObject("cn_lingyan_dais_bot", typeof(RectTransform), typeof(Image));
        botGo.transform.SetParent(pParent, false);
        RectTransform botR = botGo.transform as RectTransform;
        UiKit.TopLeft(botR, botX, pY + 7f, botW, 14f);
        Image botImg = botGo.GetComponent<Image>();
        botImg.color = UiPalette.SlabBase;
        botImg.raycastTarget = false;
        UiKit.Hairline(botR, 0f, 0f, botW, UiPalette.BronzeDim);
        UiKit.Hairline(botR, 0f, 13f, botW, UiPalette.EdgeDark);
        MakeText(botR, L("cn_lingyan_first_dais", "凌 烟 首 席"), 9, TextAnchor.MiddleCenter, UiPalette.Bronze,
            4f, 0f, botW - 8f, 14f, UiFontRole.Title);
    }

    private void BuildFilteredGridWell(float pListW, float pSideX, float pHallW, List<MeritCandidate> pItems)
    {
        RectTransform row = Row(_scroll.content, pListW);
        RectTransform well = MakeRecessWell(row, "cn_lingyan_filtered_well", pSideX, 0f, pHallW, 100f, false);
        const float padX = 16f;
        float innerW = Mathf.Max(220f, pHallW - padX * 2f);
        UiSectionHeader.Centered(well, innerW, L("cn_lingyan_sec_gallery", "凌 烟 绘 像"), string.Empty, padX, 8f);
        float y = LayoutCenteredGridInto(well, padX, 42f, innerW, pItems, 0);
        float wellH = y + 10f;
        UiKit.TopLeft(well, pSideX, 0f, pHallW, wellH);
        SizeRow(row, pListW, wellH);
    }

    private void BuildCenteredPortraitGrid(float pListW, float pSideX, float pHallW,
        List<MeritCandidate> pItems, int pStartIndex)
    {
        RectTransform row = Row(_scroll.content, pListW);
        float totalH = LayoutCenteredGridInto(row, pSideX, 0f, pHallW, pItems, pStartIndex);
        SizeRow(row, pListW, totalH + 6f);
    }

    /// <summary>中轴居中对称画象阵：不论该行 1–6 席，严格按本行实宽居中，杜绝右空左偏。</summary>
    private float LayoutCenteredGridInto(Transform pParent, float pLeftX, float pStartY, float pAvailW,
        List<MeritCandidate> pItems, int pStartIndex)
    {
        int count = pItems.Count - pStartIndex;
        if (count <= 0) return pStartY;

        bool narrow = pAvailW < WideBreakpoint;
        int cols = narrow ? 2 : Mathf.Clamp(Mathf.FloorToInt((pAvailW + GridGap) / (GridCardWidth + GridGap)), 2, 6);
        float gap = narrow ? 10f : GridGap;
        float cardW = narrow ? Mathf.Floor((pAvailW - gap) * 0.5f) : GridCardWidth;
        float y = pStartY;
        int offset = 0;
        while (offset < count)
        {
            int take = Math.Min(cols, count - offset);
            float rowW = take * cardW + (take - 1) * gap;
            float rowX = pLeftX + Mathf.Max(0f, (pAvailW - rowW) * 0.5f);
            float extra = 0f;
            for (int c = 0; c < take; c++)
                extra = Mathf.Max(extra, PortraitNameplateHeight(pItems[pStartIndex + offset + c], cardW));
            float cardH = GridCardHeight + extra;
            for (int c = 0; c < take; c++)
            {
                MeritCandidate cand = pItems[pStartIndex + offset + c];
                BuildPortraitCard(pParent, cand, cand.galleryRank, rowX + c * (cardW + gap), y, cardW, cardH, false, false);
            }
            offset += take;
            y += cardH + (offset < count ? gap : 0f);
        }
        return y;
    }

    private void BuildPortraitCard(Transform pParent, MeritCandidate pCand, int pRank,
        float pX, float pY, float pW, float pH, bool pHonor, bool pIsFirst, float pNicheSize = 60f)
    {
        var go = new GameObject("cn_lingyan_card_" + pCand.actorId, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(pParent, false);
        RectTransform rect = go.transform as RectTransform;
        UiKit.TopLeft(rect, pX, pY, pW, pH);

        Image bg = go.GetComponent<Image>();
        bg.sprite = UiChrome.TabletFrame(pHonor);
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;
        Button btn = go.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.colors = UiPalette.StoneTint();
        btn.onClick.AddListener(delegate { OpenPersonModal(pCand, pRank); });

        if (pIsFirst)
            UiKit.Hairline(rect, 2f, 1f, Mathf.Max(4f, pW - 4f), UiPalette.SlabGold);

        // 顶额：左序次 + 右镂空文武/敕印
        const float padX = 9f;
        float topY = pHonor ? 7f : 6f;
        MakeText(rect, string.Format(L("cn_lingyan_rank_fmt", "第 {0} 席"), RankLabel(pRank)),
            11, TextAnchor.MiddleLeft, UiPalette.SlabGold, padX, topY, pW - 60f, 18f, UiFontRole.Title);

        MeritWing track = MeritHallCore.BestDisplayWing(pCand);
        float sealRight = pW - padX;
        PlaceHollowSeal(rect, sealRight - 18f, topY, track == MeritWing.WestMilitary ? L("cn_temple_seal_martial", "武") : L("cn_temple_seal_civil", "文"),
            track == MeritWing.WestMilitary ? UiPalette.MartialInk : UiPalette.CivilInk);
        if (pCand.decreed)
            PlaceHollowSeal(rect, sealRight - 40f, topY, L("cn_temple_seal_decree", "敕"), UiPalette.SlabGold);

        // 中央主角：L-2 深凹画象龛（活人挂原版 UiUnitAvatarElement）
        float nicheSize = pNicheSize;
        float nicheX = (pW - nicheSize) * 0.5f;
        float nicheY = topY + 20f;
        Actor liveActor = !pCand.deceased ? ClanLineageCanvas.Live(pCand.actorId) : null;
        BuildAvatarNiche(rect, pCand, liveActor, nicheX, nicheY, nicheSize, true, true);

        // 三行精炼信息（姓名 / 官职或卒年 / 短评 + 主分）
        float nameY = nicheY + nicheSize + 4f;
        string displayName = DisplayName(pCand.actorName, pCand.actorId);
        int nameSize = pHonor ? 16 : 14;
        float nameH = Mathf.Ceil(nameSize * 1.4f);
        MakeText(rect, UiTextFit.Truncate(displayName, pW - padX * 2f, nameSize), nameSize, TextAnchor.MiddleCenter,
            UiPalette.SlabInk, padX, nameY, pW - padX * 2f, nameH, UiFontRole.Title);

        float roleY = nameY + nameH;
        bool alive = liveActor != null || !pCand.deceased;
        string roleTxt = LifeText(pCand);
        MakeText(rect, UiTextFit.Truncate(roleTxt, pW - padX * 2f, 10), 10, TextAnchor.MiddleCenter,
            alive ? AliveGreen : UiPalette.SlabInkFaint, padX, roleY, pW - padX * 2f, 15f, UiFontRole.Body);
        PlaceNameplate(rect, pCand, padX, roleY + 16f, pW - padX * 2f, TextAnchor.UpperCenter);

        // 底栏分隔线 + 极简勋评 + 暖金主分
        float footLineY = pH - 25f;
        UiKit.Hairline(rect, padX, footLineY, pW - padX * 2f, UiPalette.BronzeDim);
        string scoreBadge = PrimaryScoreBadge(pCand);
        float scoreW = Mathf.Clamp(UiTextFit.Estimate(scoreBadge, 13) + 8f, 46f, 76f);
        float epW = Mathf.Max(30f, pW - padX * 2f - scoreW - 4f);
        MakeText(rect, UiTextFit.Truncate(ShortEpigram(pCand), epW, 10), 10, TextAnchor.MiddleLeft,
            UiPalette.SlabInkMuted, padX, footLineY + 3f, epW, 18f, UiFontRole.Body);
        MakeText(rect, scoreBadge, pHonor ? 14 : 13, TextAnchor.MiddleRight, UiPalette.SlabGold,
            pW - padX - scoreW, footLineY + 2f, scoreW, 20f, UiFontRole.Title);

        UiRowTip.Attach(go, displayName, ShortEpigram(pCand) + " · " + scoreBadge);
    }

    // ---------------------------------------------------------------- 视图二：当朝俊彦（未满 60 分在世候补）

    private void RenderRisingView(float pListW, float pSideX, float pHallW)
    {
        List<MeritCandidate> items = FilterAndSort(_report.merits.risingCandidates, false);
        RectTransform row = Row(_scroll.content, pListW);
        RectTransform well = MakeRecessWell(row, "cn_lingyan_rising_well", pSideX, 0f, pHallW, 100f, false);
        const float padX = 16f;
        float innerW = Mathf.Max(220f, pHallW - padX * 2f);
        UiSectionHeader.Centered(well, innerW, RisingTitle(true), string.Empty, padX, 8f);

        float y = 42f;
        if (items.Count == 0)
        {
            UiCompactRow.EmptyRow(well, innerW, _report.context == LingyanContext.Current
                ? L("cn_lingyan_empty_rising", "当前筛选下尚无未满 60 分之在世候补官员")
                : L("cn_lingyan_empty_history", "当前筛选下暂无在世旧臣进度记录"),
                padX, y, UiCompactRow.DefaultHeight);
            y += UiCompactRow.DefaultHeight + 10f;
        }
        else
        {
            bool twoCol = innerW >= WideBreakpoint;
            float gap = 10f;
            float cardW = twoCol ? Mathf.Floor((Mathf.Min(innerW, 960f) - gap) * 0.5f) : innerW;
            int cols = twoCol ? 2 : 1;
            int idx = 0;
            while (idx < items.Count)
            {
                int take = Math.Min(cols, items.Count - idx);
                float rowW = take * cardW + (take - 1) * gap;
                float rx = padX + Mathf.Max(0f, (innerW - rowW) * 0.5f);
                float extra = 0f;
                for (int c = 0; c < take; c++)
                    extra = Mathf.Max(extra, NameplateHeight(items[idx + c], cardW - 100f));
                float cardH = 66f + extra;
                for (int c = 0; c < take; c++)
                    BuildRisingRowCard(well, items[idx + c], rx + c * (cardW + gap), y, cardW, cardH);
                idx += take;
                y += cardH + (idx < items.Count ? gap : 10f);
            }
        }

        UiKit.TopLeft(well, pSideX, 0f, pHallW, y);
        SizeRow(row, pListW, y);
    }

    private void BuildRisingRowCard(Transform pParent, MeritCandidate pCand, float pX, float pY, float pW, float pH)
    {
        var go = new GameObject("cn_lingyan_rising_" + pCand.actorId, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(pParent, false);
        RectTransform rect = go.transform as RectTransform;
        UiKit.TopLeft(rect, pX, pY, pW, pH);
        Image bg = go.GetComponent<Image>();
        bg.sprite = UiChrome.RaisedPlinth();
        bg.type = Image.Type.Sliced;
        bg.color = UiPalette.SlabRowOdd;
        Button btn = go.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.colors = UiPalette.StoneTint();
        btn.onClick.AddListener(delegate { OpenPersonModal(pCand, 0); });

        Actor liveActor = ClanLineageCanvas.Live(pCand.actorId);
        BuildAvatarNiche(rect, pCand, liveActor, 10f, (pH - 46f) * 0.5f, 46f, false, false);

        MeritWing track = MeritHallCore.BestDisplayWing(pCand);
        Color trackColor = track == MeritWing.WestMilitary ? UiPalette.MartialInk : UiPalette.CivilInk;
        float bodyX = 64f;
        float actionReserve = liveActor != null ? 36f : 10f;
        float bodyW = Mathf.Max(80f, pW - bodyX - actionReserve);

        PlaceHollowSeal(rect, bodyX, 8f,
            track == MeritWing.WestMilitary ? L("cn_temple_seal_martial", "武") : L("cn_temple_seal_civil", "文"), trackColor);
        double score = track == MeritWing.WestMilitary ? pCand.militaryScore : pCand.civilScore;
        string scoreTxt = FormatScore(score) + " / 60";
        float scoreW = 66f;
        MakeText(rect, UiTextFit.Truncate(DisplayName(pCand.actorName, pCand.actorId), bodyW - 24f - scoreW, 14),
            14, TextAnchor.MiddleLeft, UiPalette.SlabInk, bodyX + 24f, 6f, bodyW - 24f - scoreW, 20f, UiFontRole.Title);
        MakeText(rect, scoreTxt, 13, TextAnchor.MiddleRight, UiPalette.SlabGold,
            bodyX + bodyW - scoreW, 7f, scoreW, 19f, UiFontRole.Title);

        string roleLine = LifeText(pCand);
        string highlight = ShortEpigram(pCand);
        string subLine = !string.IsNullOrEmpty(highlight) ? roleLine + " · " + highlight : roleLine;
        MakeText(rect, UiTextFit.Truncate(subLine, bodyW, 11), 11, TextAnchor.MiddleLeft,
            AliveGreen, bodyX, 27f, bodyW, 16f, UiFontRole.Body);
        PlaceNameplate(rect, pCand, bodyX, 44f, bodyW, TextAnchor.UpperLeft);

        // 硬边像素进度槽（零渐变）
        float pct = Mathf.Clamp01((float)(score / MeritHallRules.QualifyThreshold));
        string gapTxt = pCand.popHasNegative && track == MeritWing.EastCivil
            ? L("cn_lingyan_has_neg_pop", "含战时人口折减")
            : string.Format(L("cn_lingyan_gap_fmt", "尚差 {0}"), FormatScore(Math.Max(0.0, MeritHallRules.QualifyThreshold - score)));
        float gapW = Mathf.Clamp(UiTextFit.Estimate(gapTxt, 10) + 6f, 54f, 96f);
        float barW = Mathf.Max(40f, bodyW - gapW - 8f);
        BuildProgressBar(rect, bodyX, pH - 17f, barW, 7f, pct, trackColor);
        MakeText(rect, gapTxt, 10, TextAnchor.MiddleRight,
            pCand.popHasNegative && track == MeritWing.EastCivil ? UiPalette.MartialInk : UiPalette.SlabInkFaint,
            bodyX + barW + 6f, pH - 22f, gapW, 16f, UiFontRole.Body);
        UiRowTip.Attach(go, DisplayName(pCand.actorName, pCand.actorId), subLine + " · " + scoreTxt);

        if (liveActor != null)
        {
            UiToolbar.StoneButton openPanel = UiToolbar.CompactButton(rect, "cn_lingyan_open_actor_" + pCand.actorId,
                "↗", pW - 34f, (pH - 26f) * 0.5f, () => OpenLivingActorPanel(pCand.actorId),
                pFixedWidth: 26f, pHeight: 26f, pFontSize: 13);
            UiRowTip.Attach(openPanel.rect.gameObject, L("cn_lingyan_btn_open_actor", "打开人物面板"), string.Empty);
        }
    }

    // ---------------------------------------------------------------- 视图三：待证与旧录

    private void RenderSpecialView(float pListW, float pSideX, float pHallW)
    {
        var grants = LineageLedger.DynastyHonors29(_kingdomId, _polityIndex);
        var honors = LineageLedger.LingyanHonors(_kingdomId, _polityIndex);
        var subjects = new Dictionary<long, MeritCandidate>();
        if (grants.Count > 0 || honors.Count > 0)
            foreach (MeritCandidate subject in _report.merits.candidates) subjects.TryAdd(subject.actorId, subject);
        if (grants.Count > 0)
        {
            BuildDividerRow(pListW, pSideX, pHallW, CareerHistoryText29.L("honor_history", "授荣履历"));
            var series = new CareerHistoryText29.AwardSeries();
            foreach (HonorEvent29 grant in grants)
            {
                string line = CareerHistoryText29.Dated(grant.year, CareerHistoryText29.Honor(grant, false, series: series));
                if (line.Length == 0) continue;
                string name = DisplayName(grant.actorName, grant.actorId);
                subjects.TryGetValue(grant.actorId, out var subject);
                BuildHistoricalRow(pListW, pSideX, pHallW, grant.actorId, name, line, grant.posthumous, subject);
            }
        }
        if (honors.Count > 0)
        {
            BuildDividerRow(pListW, pSideX, pHallW, L("cn_lingyan_honors", "历届入阁记录"));
            foreach (var honor in honors)
            {
                string name = DisplayName(honor.actorName, honor.actorId);
                string line = HonorLine(honor);
                subjects.TryGetValue(honor.actorId, out var subject);
                BuildHistoricalRow(pListW, pSideX, pHallW, honor.actorId, name, line, false, subject);
            }
        }
        if (_report.merits.affiliationPending.Count > 0)
            BuildSpecialListWell(pListW, pSideX, pHallW, L("cn_lingyan_sec_affiliation", "国 属 未 知 · 资 格 待 核"),
                FilterAndSort(_report.merits.affiliationPending, false), false, string.Empty);
        List<MeritCandidate> partial = FilterAndSort(_report.merits.partialCandidates, false);
        BuildSpecialListWell(pListW, pSideX, pHallW, L("cn_lingyan_sec_partial", "历 史 未 全 · 待 证"),
            partial, false, L("cn_lingyan_empty_partial", "本朝无历史未全待证记录"));

        BuildDividerRow(pListW, pSideX, pHallW, L("cn_lingyan_sec_legacy", "旧 规 自 动 结 果 · 待 重 评"));
        BuildSpecialListWell(pListW, pSideX, pHallW, string.Empty,
            _report.merits.legacySnapshots, true, L("cn_lingyan_empty_legacy", "无旧规迁移快照"));
    }

    private void BuildHistoricalRow(float listW, float sideX, float hallW, long actorId, string name, string line,
        bool deceased, MeritCandidate subject)
    {
        RectTransform row = Row(_scroll.content, listW);
        const float bodyX = 46f;
        float bodyW = hallW - bodyX - 11f;
        var titles = ReadIdentity(actorId, deceased || subject?.deceased == true).Titles;
        string title = titles.Count == 0 ? string.Empty
            : CareerHistoryText29.L("identity_dynasty_final", "本朝终衔") + "\n" + CareerDetailsModal.FormatTitles(titles, bodyW, 11f);
        string office = subject == null ? string.Empty : OfficeText(subject);
        float titleHeight = NameplateTextHeight(title, bodyW);
        float height = UiCompactRow.DefaultHeight + titleHeight + NameplateTextHeight(office, bodyW);
        Button card = UiCompactRow.Create(row, hallW, SurnameChar(name), UiCompactRow.SealStyle.Gold, name,
            string.Empty, line, false, actorId < 0 ? null : () => CareerDetailsModal.OpenScoped(_window.Content,
                actorId, _report.currentYear, name, _report.honorStages29), sideX, 0f, height, name, line);
        DrawNameplate(card.transform, title, bodyX, 51f, bodyW, TextAnchor.UpperLeft);
        DrawNameplate(card.transform, office, bodyX, 51f + titleHeight, bodyW, TextAnchor.UpperLeft, false);
        SizeRow(row, listW, height);
    }

    private static string HonorLine(LingyanHonorRecord honor)
    {
        string year = honor.firstYear < 0 ? L("cn_lingyan_year_unknown", "年份失载")
            : string.Format(L("cn_lingyan_honor_year", "{0}年"), honor.firstYear);
        return string.Format(L("cn_lingyan_honor_line", "首次入阁：{0} · 最高第 {1} 席"), year, honor.bestRank);
    }

    private void BuildSpecialListWell(float pListW, float pSideX, float pHallW, string pTitle,
        List<MeritCandidate> pItems, bool pLegacy, string pEmptyText)
    {
        RectTransform row = Row(_scroll.content, pListW);
        RectTransform well = MakeRecessWell(row, pLegacy ? "cn_lingyan_legacy_well" : "cn_lingyan_partial_well",
            pSideX, 0f, pHallW, 80f, false);
        const float padX = 16f;
        float innerW = Mathf.Max(220f, pHallW - padX * 2f);
        float y = 10f;
        if (!string.IsNullOrEmpty(pTitle))
        {
            UiSectionHeader.Centered(well, innerW, pTitle, string.Empty, padX, y);
            y += 32f;
        }
        if (pItems == null || pItems.Count == 0)
        {
            UiCompactRow.EmptyRow(well, innerW, pEmptyText, padX, y, UiCompactRow.DefaultHeight);
            y += UiCompactRow.DefaultHeight + 10f;
        }
        else
        {
            float listW = Mathf.Min(innerW, 920f);
            float startX = padX + (innerW - listW) * 0.5f;
            for (int i = 0; i < pItems.Count; i++)
            {
                MeritCandidate item = pItems[i];
                float cardH = 62f + NameplateHeight(item, listW - 104f);
                BuildSpecialRowCard(well, pItems[i], pLegacy, startX, y, listW, cardH);
                y += cardH + (i + 1 < pItems.Count ? 8f : 10f);
            }
        }
        UiKit.TopLeft(well, pSideX, 0f, pHallW, y);
        SizeRow(row, pListW, y);
    }

    private void BuildSpecialRowCard(Transform pParent, MeritCandidate pCand, bool pLegacy,
        float pX, float pY, float pW, float pH)
    {
        var go = new GameObject("cn_lingyan_sp_" + pCand.actorId, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(pParent, false);
        RectTransform rect = go.transform as RectTransform;
        UiKit.TopLeft(rect, pX, pY, pW, pH);
        Image bg = go.GetComponent<Image>();
        bg.sprite = UiChrome.RaisedPlinth();
        bg.type = Image.Type.Sliced;
        bg.color = UiPalette.SlabRowOdd;
        Button btn = go.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.colors = UiPalette.StoneTint();
        btn.onClick.AddListener(delegate { OpenPersonModal(pCand, 0); });

        Actor liveActor = !pCand.deceased ? ClanLineageCanvas.Live(pCand.actorId) : null;
        BuildAvatarNiche(rect, pCand, liveActor, 10f, (pH - 46f) * 0.5f, 46f, false, false);

        float bodyX = 64f;
        float bodyW = Mathf.Max(80f, pW - bodyX - (liveActor != null ? 40f : 12f));
        bool eligibilityUnknown = !pLegacy && pCand.lingyanEligibility == LingyanEligibility.Unknown;
        string badge = eligibilityUnknown ? L("cn_lingyan_affiliation_pending", "国属未知 · 资格待核")
            : pLegacy ? L("cn_lingyan_tag_legacy", "旧规快照 · 待重评")
            : pCand.militaryPartialPassed ? L("cn_lingyan_tag_passed", "已证功已达线 · 历史未全")
            : L("cn_lingyan_tag_partial", "有据部分 · 待证");
        Color badgeColor = pCand.militaryPartialPassed && !pLegacy ? UiPalette.SlabGold : UiPalette.SlabInkMuted;

        string rightVal = pLegacy ? L("cn_lingyan_old_label", "旧录")
            : pCand.militaryCoverage == MeritCoverage.Partial && pCand.militaryScore > 0.0
                ? L("cn_lingyan_lower_bound", "下界 ") + FormatScore(pCand.militaryScore)
                : L("cn_lingyan_pending", "待证");
        float rightW = 78f;

        string head = DisplayName(pCand.actorName, pCand.actorId) + " · " + badge;
        MakeText(rect, UiTextFit.Truncate(head, bodyW - rightW, 13), 13, TextAnchor.MiddleLeft,
            badgeColor, bodyX, 8f, bodyW - rightW, 20f, UiFontRole.Title);
        MakeText(rect, rightVal, 12, TextAnchor.MiddleRight, badgeColor,
            bodyX + bodyW - rightW, 8f, rightW, 20f, UiFontRole.Title);

        string desc = eligibilityUnknown ? LingyanError("lingyan_affiliation_unknown") : pLegacy
            ? (!string.IsNullOrEmpty(pCand.legacySummary) ? pCand.legacySummary : L("cn_lingyan_legacy_desc", "升级前旧规自动结果，不参与现行 60 分排名"))
            : LifeText(pCand) + " · " + CandidateCoverageSummary(pCand);
        MakeText(rect, UiTextFit.Truncate(desc, bodyW, 11), 11, TextAnchor.MiddleLeft,
            UiPalette.SlabInkFaint, bodyX, 34f, bodyW, 18f, UiFontRole.Body);
        PlaceNameplate(rect, pCand, bodyX, 54f, bodyW, TextAnchor.UpperLeft);

        if (liveActor != null)
        {
            BuildLocateButton(rect, pCand, pW - 34f, (pH - 26f) * 0.5f, 26f, 13);
        }
    }

    // ---------------------------------------------------------------- 敕定模式全臣属候补名录

    private void RenderDecreePoolBox(float pListW, float pSideX, float pHallW)
    {
        BuildDividerRow(pListW, pSideX, pHallW, L("cn_lingyan_decree_manage", "敕 令 管 理 · 本 朝 历 史 臣 属"));
        RectTransform row = Row(_scroll.content, pListW);
        RectTransform well = MakeRecessWell(row, "cn_lingyan_pool_well", pSideX, 0f, pHallW, 80f, false);
        const float padX = 16f;
        float innerW = Mathf.Max(220f, pHallW - padX * 2f);
        float y = 10f;
        if (_report.merits.candidates.Count == 0)
        {
            UiCompactRow.EmptyRow(well, innerW, L("cn_temple_empty", "尚无可考人物。"), padX, y, UiCompactRow.DefaultHeight);
            y += UiCompactRow.DefaultHeight + 10f;
        }
        else
        {
            for (int i = 0; i < _report.merits.candidates.Count; i++)
            {
                MeritCandidate c = _report.merits.candidates[i];
                MeritWing w = MeritHallCore.BestDisplayWing(c);
                string seal = c.decreed ? L("cn_temple_seal_decree", "敕")
                    : w == MeritWing.WestMilitary ? L("cn_temple_seal_martial", "武") : L("cn_temple_seal_civil", "文");
                UiCompactRow.SealStyle st = c.decreed ? UiCompactRow.SealStyle.Gold
                    : w == MeritWing.WestMilitary ? UiCompactRow.SealStyle.Martial : UiCompactRow.SealStyle.Civil;
                string name = DisplayName(c.actorName, c.actorId);
                string meta = c.decreedRank > 0 ? string.Format(L("cn_lingyan_rank_fmt", "第 {0} 席"), RankLabel(c.decreedRank))
                    : PrimaryScoreBadge(c);
                string eligibilityError = MeritHallCore.LingyanEligibilityError(c.lingyanEligibility);
                string desc = eligibilityError.Length > 0 ? LingyanError(eligibilityError)
                    : RoleOrDeathText(c) + " · " + ShortEpigram(c);
                UiCompactRow.Create(well, innerW, seal, st, name, meta, desc, i % 2 == 1,
                    delegate { OpenPersonModal(c, c.decreedRank); }, padX, y, UiCompactRow.DefaultHeight, name, desc);
                y += UiCompactRow.DefaultHeight + (i + 1 < _report.merits.candidates.Count ? 6f : 10f);
            }
        }
        UiKit.TopLeft(well, pSideX, 0f, pHallW, y);
        SizeRow(row, pListW, y);
    }

    // ---------------------------------------------------------------- 原版活人立像画龛与已故剪影

    private void BuildAvatarNiche(Transform pParent, MeritCandidate pCand, Actor pLiveActor,
        float pX, float pY, float pSize, bool pShowStateDot, bool pShowMiniPin)
    {
        RectTransform niche = MakeRecessWell(pParent, "cn_lingyan_niche_" + pCand.actorId, pX, pY, pSize, pSize, true);
        if (pLiveActor == null)
        {
            Image bg = niche.GetComponent<Image>();
            if (bg != null) bg.color = DeadNicheBg;
        }

        UiUnitAvatarElement prefab = pLiveActor != null ? AvatarPrefab() : null;
        if (pLiveActor != null && prefab != null)
        {
            UiUnitAvatarElement avatar = Instantiate(prefab, niche);
            avatar.show_banner_kingdom = false;
            avatar.show_banner_clan = false;
            RectTransform ar = avatar.transform as RectTransform;
            ar.anchorMin = new Vector2(0.5f, 0.5f);
            ar.anchorMax = new Vector2(0.5f, 0.5f);
            ar.pivot = new Vector2(0.5f, 0.5f);
            ar.anchoredPosition = Vector2.zero;
            RectTransform pr = prefab.transform as RectTransform;
            float side = pr == null ? 50f : Mathf.Max(pr.rect.width, pr.rect.height);
            avatar.transform.localScale = Vector3.one * (Mathf.Max(20f, pSize - 8f) / Mathf.Max(1f, side));
            foreach (Graphic g in avatar.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            foreach (Button b in avatar.GetComponentsInChildren<Button>(true)) b.enabled = false;
            foreach (TipButton t in avatar.GetComponentsInChildren<TipButton>(true)) t.enabled = false;
            avatar.show(pLiveActor);
        }
        else
        {
            // 已故或离场：沉静丹青古铜姓氏铭印，绝不空框报错
            string surname = SurnameChar(pCand.actorName);
            int fontSz = pSize >= 70f ? 26 : pSize >= 56f ? 22 : 17;
            MakeText(niche, surname, fontSz, TextAnchor.MiddleCenter, UiPalette.Bronze,
                2f, (pSize - Mathf.Ceil(fontSz * 1.4f)) * 0.5f, pSize - 4f, Mathf.Ceil(fontSz * 1.4f), UiFontRole.Title);
        }

        if (pShowStateDot)
        {
            bool alive = pLiveActor != null || !pCand.deceased;
            string dotTxt = alive ? L("cn_lingyan_alive", "在世") : L("cn_lingyan_dead_short", "故");
            float dotW = alive ? 28f : 18f;
            var dotGo = new GameObject("cn_lingyan_dot", typeof(RectTransform), typeof(Image));
            dotGo.transform.SetParent(niche, false);
            RectTransform dotR = dotGo.transform as RectTransform;
            UiKit.TopLeft(dotR, 3f, 3f, dotW, 14f);
            Image dotImg = dotGo.GetComponent<Image>();
            dotImg.color = new Color32(0x14, 0x16, 0x12, 220);
            dotImg.raycastTarget = false;
            MakeText(dotR, dotTxt, 9, TextAnchor.MiddleCenter, alive ? AliveGreen : UiPalette.SlabInkFaint,
                0f, 0f, dotW, 14f, UiFontRole.Body);
        }

        if (pShowMiniPin && pLiveActor != null)
        {
            BuildLocateButton(niche, pCand, pSize - 21f, pSize - 21f, 19f, 9);
        }
    }

    private void BuildLocateButton(Transform pParent, MeritCandidate pCandidate, float pX, float pY, float pSize, int pFontSize)
    {
        UiToolbar.CompactButton(pParent, "cn_lingyan_pin_" + pCandidate.actorId, L("cn_lingyan_pin_short", "寻"), pX, pY,
            () => LocateLivingActor(pCandidate.actorId, pCandidate.actorName),
            pFixedWidth: pSize, pHeight: pSize, pFontSize: pFontSize);
    }

    // ---------------------------------------------------------------- 筛选排序、导航与辅助

    private List<MeritCandidate> FilterAndSort(List<MeritCandidate> pSource, bool pRespectPins)
    {
        var list = new List<MeritCandidate>();
        if (pSource == null) return list;
        foreach (MeritCandidate c in pSource)
        {
            if (_lifeMode == 1 && c.deceased) continue;
            if (_trackMode == 1 && MeritHallCore.BestDisplayWing(c) != MeritWing.EastCivil && c.civilScore < MeritHallRules.QualifyThreshold) continue;
            if (_trackMode == 2 && MeritHallCore.BestDisplayWing(c) != MeritWing.WestMilitary && c.militaryScore < MeritHallRules.QualifyThreshold) continue;
            list.Add(c);
        }

        if (pRespectPins && _sortMode == 0 && _trackMode == 0)
            return list; // 已由 MeritHallCore 按敕定席次与总分确定性排好

        list.Sort(delegate(MeritCandidate a, MeritCandidate b)
        {
            double sa = _sortMode == 1 ? a.civilScore : _sortMode == 2 ? a.militaryScore : MeritHallCore.PrimaryTrackScore(a);
            double sb = _sortMode == 1 ? b.civilScore : _sortMode == 2 ? b.militaryScore : MeritHallCore.PrimaryTrackScore(b);
            int cmp = Math.Abs(sb - sa) > 1e-6 ? sb.CompareTo(sa) : b.totalScore.CompareTo(a.totalScore);
            return cmp != 0 ? cmp : a.actorId.CompareTo(b.actorId);
        });
        return list;
    }

    private void ChangePolity(int pDelta)
    {
        int i = _report.polities.FindIndex(p => p.index == _polityIndex) + pDelta;
        if (i < 0 || i >= _report.polities.Count) return;
        _polityIndex = _report.polities[i].index;
        CloseDetails();
        Render(true);
    }

    private void SwitchToTemple()
    {
        long kid = _kingdomId;
        int polity = _polityIndex;
        Transform anchor = _anchor != null ? _anchor : (_window != null ? _window.transform.parent : null);
        Close();
        if (anchor != null) TempleHallWindow.Open(kid, anchor, polity);
    }

    private Actor ResolveLivingActorForNavigation(long pActorId)
    {
        Actor live = ClanLineageCanvas.Live(pActorId);
        if (live != null) return live;

        WorldTip.showNowTop(L("cn_lingyan_actor_gone", "该功臣已离场或身故，已刷新榜单。"), false);
        CloseDetails();
        Render(false);
        return null;
    }

    private void OpenLivingActorPanel(long pActorId)
    {
        Actor live = ResolveLivingActorForNavigation(pActorId);
        if (live == null) return;

        Close();
        ActionLibrary.openUnitWindow(live);
    }

    private void LocateLivingActor(long pActorId, string pName)
    {
        Actor live = ResolveLivingActorForNavigation(pActorId);
        if (live == null) return;

        SelectedUnit.clear();
        SelectedUnit.select(live, true);
        if (World.world != null) World.world.locatePosition(live.current_position);
        Close();
        WorldTip.showNowTop(string.Format(L("cn_lingyan_located", "已定位至 {0}"), DisplayName(pName, pActorId)), false);
    }

    private void BuildDividerRow(float pListW, float pSideX, float pHallW, string pTitle)
    {
        RectTransform row = Row(_scroll.content, pListW);
        RectTransform divider = UiSectionHeader.HallDivider(row, pHallW, pTitle, pSideX, 0f);
        SizeRow(row, pListW, divider.rect.height);
    }

    private void BuildEmptyWell(float pListW, float pSideX, float pHallW, string pTitle, string pMessage)
    {
        RectTransform row = Row(_scroll.content, pListW);
        RectTransform well = MakeRecessWell(row, "cn_lingyan_empty_well", pSideX, 0f, pHallW, 110f, false);
        UiSectionHeader.Centered(well, Mathf.Max(200f, pHallW - 32f), pTitle, string.Empty, 16f, 10f);
        MakeText(well, pMessage, 13, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted,
            16f, 52f, Mathf.Max(200f, pHallW - 32f), 26f, UiFontRole.Body);
        SizeRow(row, pListW, 110f);
    }

    private static void PlaceHollowSeal(Transform pParent, float pX, float pY, string pChar, Color pColor)
    {
        var go = new GameObject("cn_lingyan_seal", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);
        RectTransform r = go.transform as RectTransform;
        UiKit.TopLeft(r, pX, pY, 18f, 18f);
        Image img = go.GetComponent<Image>();
        img.sprite = UiChrome.HollowSealFrame();
        img.type = Image.Type.Sliced;
        img.color = pColor;
        img.raycastTarget = false;
        MakeText(r, pChar, 10, TextAnchor.MiddleCenter, pColor, 0f, 0f, 18f, 18f, UiFontRole.Title);
    }

    private static void BuildProgressBar(Transform pParent, float pX, float pY, float pW, float pH, float pPct, Color pFill)
    {
        var trackGo = new GameObject("cn_lingyan_prog_track", typeof(RectTransform), typeof(Image));
        trackGo.transform.SetParent(pParent, false);
        RectTransform tr = trackGo.transform as RectTransform;
        UiKit.TopLeft(tr, pX, pY, pW, pH);
        Image tImg = trackGo.GetComponent<Image>();
        tImg.color = ProgressTrackBg;
        tImg.raycastTarget = false;
        UiKit.Hairline(tr, 0f, 0f, pW, UiPalette.EdgeDark);
        UiKit.Hairline(tr, 0f, pH - 1f, pW, UiPalette.LipRecessBottom);

        float fillW = Mathf.Clamp((pW - 2f) * pPct, 0f, Mathf.Max(0f, pW - 2f));
        if (fillW > 0.5f)
        {
            var fillGo = new GameObject("cn_lingyan_prog_fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(tr, false);
            UiKit.TopLeft(fillGo.transform as RectTransform, 1f, 1f, fillW, Mathf.Max(1f, pH - 2f));
            Image fImg = fillGo.GetComponent<Image>();
            fImg.color = pFill;
            fImg.raycastTarget = false;
        }
    }

    private static string RankLabel(int pRank)
    {
        return pRank >= 1 && pRank <= CnRank.Length ? CnRank[pRank - 1] : pRank.ToString();
    }

    private static string PrimaryScoreBadge(MeritCandidate pCand)
    {
        MeritWing w = MeritHallCore.BestDisplayWing(pCand);
        if (w == MeritWing.WestMilitary)
            return L("cn_temple_seal_martial", "武") + " " + FormatScore(pCand.militaryScore);
        return L("cn_temple_seal_civil", "文") + " " + FormatScore(pCand.civilScore);
    }

    private static string RoleOrDeathText(MeritCandidate pCand)
    {
        string office = OfficeText(pCand);
        return office.Length == 0 ? LifeText(pCand) : LifeText(pCand) + " · " + office;
    }

    private static string LifeText(MeritCandidate pCand)
    {
        if (!pCand.deceased) return L("cn_lingyan_alive", "在世");
        return pCand.deathYear > 0
            ? string.Format(L("cn_temple_death_year", "卒于 {0} 年"), pCand.deathYear)
            : L("cn_lingyan_deceased", "已故");
    }

    private static string OfficeText(MeritCandidate candidate)
    {
        if (!candidate.deceased && !string.IsNullOrWhiteSpace(candidate.currentRole)) return candidate.currentRole;
        MeritServiceSpan civil = null;
        foreach (MeritServiceSpan term in candidate.civilServices)
            if (civil == null || term.startYear > civil.startYear) civil = term;
        MeritGeneralFact military = null;
        foreach (MeritGeneralFact term in candidate.generalships)
            if (military == null || (term.startYear, term.id).CompareTo((military.startYear, military.id)) > 0) military = term;
        if (military != null && (civil == null || military.startYear > civil.startYear))
            return string.IsNullOrWhiteSpace(military.armyName)
                ? CareerHistoryText29.L("identity_former_commander_unknown", "曾任都尉")
                : CareerHistoryText29.Format("identity_former_commander", "曾任{0}都尉", military.armyName);
        if (civil == null) return string.Empty;
        return string.IsNullOrWhiteSpace(civil.cityName)
            ? CareerHistoryText29.L("identity_former_governor_unknown", "曾任太守")
            : CareerHistoryText29.Format("identity_former_governor", "曾任{0}太守", civil.cityName);
    }

    private CareerIdentityReport.Identity ReadIdentity(long actorId, bool knownDeceased)
    {
        if (!_careerIdentities.TryGetValue(actorId, out var identity))
        {
            identity = CareerIdentityReport.Summary(actorId, _report.currentYear, _report.honorStages29, knownDeceased);
            _careerIdentities.Add(actorId, identity);
        }
        return identity;
    }

    private string NameplateText(long actorId, bool knownDeceased, float width)
        => CareerDetailsModal.FormatTitles(ReadIdentity(actorId, knownDeceased).Titles, width, 11f);

    private float PortraitNameplateHeight(MeritCandidate candidate, float width)
        => candidate == null ? 0f : NameplateHeight(candidate, width - 18f);

    private float NameplateHeight(MeritCandidate candidate, float width)
        => NameplateTextHeight(NameplateText(candidate.actorId, candidate.deceased, width), width)
            + NameplateTextHeight(OfficeText(candidate), width);

    private static float NameplateTextHeight(string text, float width)
    {
        if (text.Length == 0) return 0f;
        float lines = 0f;
        foreach (string line in text.Split('\n'))
            lines += Mathf.Max(1f, Mathf.Ceil(UiTextFit.Estimate(line, 11f) / Mathf.Max(1f, width)));
        return 17f * lines + 3f;
    }

    private void PlaceNameplate(Transform parent, MeritCandidate candidate, float x, float y,
        float width, TextAnchor anchor)
    {
        string titles = NameplateText(candidate.actorId, candidate.deceased, width);
        DrawNameplate(parent, titles, x, y, width, anchor);
        DrawNameplate(parent, OfficeText(candidate), x, y + NameplateTextHeight(titles, width), width, anchor, false);
    }

    private static void DrawNameplate(Transform parent, string value, float x, float y, float width, TextAnchor anchor,
        bool honor = true)
    {
        if (value.Length == 0) return;
        Text label = MakeText(parent, value, 11, anchor, honor ? UiPalette.SlabGold : UiPalette.SlabInkMuted, x, y, width,
            NameplateTextHeight(value, width), honor ? UiFontRole.Title : UiFontRole.Body);
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
    }

    private static string ShortEpigram(MeritCandidate pCand)
    {
        return MeritNarrativeCore.BuildShortHighlight(pCand, L);
    }

    private static string SurnameChar(string pName)
    {
        if (string.IsNullOrEmpty(pName)) return "贤";
        string t = pName.Trim();
        return t.Length > 0 ? t.Substring(0, 1) : "贤";
    }

    private static string FormatScore(double pVal) { return pVal.ToString("0.0#", CultureInfo.InvariantCulture); }
    private string RisingTitle(bool spaced)
    {
        if (_report.context == LingyanContext.Current)
            return spaced ? L("cn_lingyan_sec_rising", "当 朝 俊 彦") : L("cn_lingyan_tab_rising", "当朝俊彦");
        if (_report.context == LingyanContext.Historical)
            return spaced ? L("cn_lingyan_sec_historical", "历 朝 旧 臣") : L("cn_lingyan_tab_historical", "历朝旧臣");
        return L("cn_lingyan_tab_unknown", "资格待核");
    }
    private static string DisplayName(string pName, long pId)
    { return string.IsNullOrEmpty(pName) ? L("cn_temple_person_unknown", "姓名失载") + " #" + pId : pName; }
    private static bool CanWrite() { return LineageLedger.WorldReady && !LineageLedger.ReadOnly; }
    private static string L(string pKey, string pFallback) { return UiKit.Localize(pKey, pFallback); }

    private static RectTransform MakeRecessWell(Transform pParent, string pName, float pX, float pY, float pW, float pH, bool pDeep)
    {
        var go = new GameObject(pName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);
        RectTransform rect = go.transform as RectTransform;
        UiKit.TopLeft(rect, pX, pY, pW, pH);
        Image img = go.GetComponent<Image>();
        img.sprite = UiChrome.RecessWell(pDeep);
        img.type = Image.Type.Sliced;
        img.color = Color.white;
        img.raycastTarget = false;
        return rect;
    }

    private static RectTransform Row(Transform pParent, float pWidth)
    {
        var go = new GameObject("cn_lingyan_row", typeof(RectTransform), typeof(LayoutElement));
        go.transform.SetParent(pParent, false);
        RectTransform row = go.transform as RectTransform;
        SizeRow(row, pWidth, 1f);
        return row;
    }

    private static void SizeRow(RectTransform pRow, float pWidth, float pHeight)
    {
        UiKit.TopLeft(pRow, 0f, 0f, pWidth, pHeight);
        LayoutElement le = pRow.GetComponent<LayoutElement>();
        le.preferredWidth = pWidth;
        le.preferredHeight = le.minHeight = pHeight;
    }

    private static Text MakeText(Transform pParent, string pValue, int pSize, TextAnchor pAnchor,
        Color pColor, float pX, float pY, float pW, float pH, UiFontRole pRole)
    {
        float safeH = Mathf.Max(pH, Mathf.Ceil(pSize * 1.42f));
        Text t = UiKit.TextAt(pParent, pValue ?? string.Empty, pSize, pAnchor, pColor, pX, pY, pW, safeH, pRole);
        t.supportRichText = false;
        t.raycastTarget = false;
        return t;
    }

    private static void PlainText(Transform pRoot)
    {
        if (pRoot == null) return;
        foreach (Text t in pRoot.GetComponentsInChildren<Text>(true)) t.supportRichText = false;
    }

    private void Update()
    {
        if (_window == null || !LineageLedger.WorldReady || !ReferenceEquals(_graph, LineageLedger.Graph))
        {
            Close();
            return;
        }
        if (_language != LocalizedTextManager.current_language)
        {
            _language = LocalizedTextManager.current_language;
            CloseDetails();
            Render(false);
        }
    }
}
