using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 军队军志独立阅读窗（UI 3.4 净面石雕）：
/// 顶部军团概览匣（身份、快捷操作、梯队、核心四宫格）+ UiToolbar 分段导航
/// （从征纪事 / 历任都尉 / 驻地沿革）+ L-1 内凹阅读槽。
/// 严格只读：不写账本，不修改规则，所有文案与印章字走双语本地化键。
/// </summary>
internal sealed class ArmyHistoryWindow : MonoBehaviour
{
    private const float DesignWidth = 880f;
    private const float DesignHeight = 840f;
    private const float PageInset = 14f;
    private const float SectionGap = 8f;
    private const float WellPad = 6f;

    private enum TabMode { Wars = 0, Commanders = 1, Affiliations = 2 }
    private enum WarFilter { All = 0, Won = 1, Lost = 2, Deeds = 3 }

    private static ArmyHistoryWindow _instance;

    private UiWindow _window;
    private ArmyWindow _ownerWindow;
    private Army _army;
    private ArmyHistoryView _view;
    private ArmyPersonnelView _personnel;
    private TabMode _tab;
    private WarFilter _warFilter;

    private ClanScrollList _scroll;
    private UiToolbar.SegmentedGroup _tabSeg;
    private UiToolbar.SegmentedGroup _warFilterSeg;
    private RectTransform _toolbarBar;
    private RectTransform _well;
    private float _overviewBottomY;
    private Text _officerLoyaltyText;
    private float _nextOfficerLoyaltyRefresh;
    private UiToolbar.StoneButton _locateButton;

    internal static void Open(Army pArmy, Transform pSource)
    {
        if (pArmy?.data == null || !pArmy.isAlive() || pSource == null) return;
        CloseCurrent();

        UiWindow window = UiWindow.OpenReader(pSource, PlaqueStyle.Army, L("cn_army_history_tab_name"),
            DesignWidth, DesignHeight, OnWindowClosed);
        if (window == null) return;

        window.SetSubtitle(pArmy.name);
        ArmyHistoryWindow controller = window.gameObject.AddComponent<ArmyHistoryWindow>();
        controller._window = window;
        controller._ownerWindow = pSource.GetComponentInParent<ArmyWindow>();
        controller._army = pArmy;
        controller._tab = TabMode.Wars;
        controller._warFilter = WarFilter.All;
        _instance = controller;

        controller.BuildLayout();
    }

    internal static void CloseCurrent()
    {
        ArmyHistoryWindow existing = _instance;
        _instance = null;
        if (existing != null && existing._window != null)
            existing._window.Close();
    }

    private static void OnWindowClosed()
    {
        _instance = null;
    }

    private void Update()
    {
        if (_window == null) return;
        if (_army == null || _army.data == null || !_army.isAlive())
        {
            _window.Close();
            return;
        }
        if (_ownerWindow != null && _ownerWindow.isActiveAndEnabled)
        {
            Army current = _ownerWindow.getMetaObject();
            if (current != null && current != _army)
            {
                _window.Close();
                return;
            }
        }
        if (_officerLoyaltyText != null && Time.unscaledTime >= _nextOfficerLoyaltyRefresh)
            RefreshOfficerLoyalty();
        RefreshLocateButton();
    }

    private void BuildLayout()
    {
        _view = ArmyHistoryService.Read(_army);
        _personnel = ArmyHistoryService.ReadPersonnel(_army);

        float cw = _window.ContentWidth;
        float ch = _window.ContentHeight;
        float innerW = Mathf.Max(260f, cw - PageInset * 2f);

        float cursorY = 10f;
        cursorY += BuildOverviewCard(_window.Content, PageInset, cursorY, innerW) + SectionGap;
        _overviewBottomY = cursorY;

        RebuildToolbarAndList(innerW, ch);
        UiKit.ApplyFont(_window.Frame);
    }

    private void RebuildToolbarAndList(float pInnerW, float pContentHeight)
    {
        if (_toolbarBar != null) Destroy(_toolbarBar.gameObject);
        if (_well != null) Destroy(_well.gameObject);

        float cursorY = _overviewBottomY;
        float barH = BuildToolbar(_window.Content, PageInset, cursorY, pInnerW);
        cursorY += barH + SectionGap;

        float wellH = Mathf.Max(180f, pContentHeight - cursorY - 12f);
        var wellGo = new GameObject("cn_army_history_well", typeof(RectTransform), typeof(Image));
        wellGo.transform.SetParent(_window.Content, false);
        _well = (RectTransform)wellGo.transform;
        UiKit.TopLeft(_well, PageInset, cursorY, pInnerW, wellH);
        Image stone = wellGo.GetComponent<Image>();
        stone.sprite = UiChrome.RecessWell(false);
        stone.type = Image.Type.Sliced;
        stone.color = Color.white;
        stone.raycastTarget = false;

        float scrollW = Mathf.Max(120f, pInnerW - WellPad * 2f);
        float scrollH = Mathf.Max(120f, wellH - WellPad * 2f);
        _scroll = ClanScrollList.Create(_well, _well, scrollW, WellPad * 2f, 6f,
            "cn_army_history_scroll", 12f);
        UiKit.TopLeft((RectTransform)_scroll.transform, WellPad, WellPad, scrollW, scrollH);
        _scroll.scroll.viewport.GetComponent<Image>().color = UiPalette.Transparent;

        RenderCurrentTab();
        UiKit.ApplyFont(_window.Content);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
        _scroll.ResetToTop();
    }

    // ---------------------------------------------------------------- 顶部军团概览匣

    private float BuildOverviewCard(Transform pParent, float pX, float pY, float pW)
    {
        var boxGo = new GameObject("cn_army_overview_card", typeof(RectTransform), typeof(Image));
        boxGo.transform.SetParent(pParent, false);
        var box = (RectTransform)boxGo.transform;

        Image bg = boxGo.GetComponent<Image>();
        bg.sprite = UiChrome.RecessWell(true);
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;
        bg.raycastTarget = false;

        bool wide = pW >= 540f;
        const float padX = 14f;
        float contentW = Mathf.Max(180f, pW - padX * 2f);
        float y = 10f;

        // 1. 首行：军团名 + 快捷按钮（查看都尉 / 定位军团）
        Actor captain = _army.getCaptain();
        bool captainLive = captain != null && captain.isAlive();
        UiToolbar.StoneButton btnCaptain = null;
        float rightButtonsW = 0f;
        if (wide)
        {
            string locateText = L("cn_army_overview_btn_locate");
            string capText = L("cn_army_overview_btn_captain");
            float locateW = UiToolbar.MeasureButtonWidth(locateText, 12);
            float capW = UiToolbar.MeasureButtonWidth(capText, 12);
            rightButtonsW = locateW + capW + 6f;

            _locateButton = UiToolbar.CompactButton(box, "cn_army_btn_locate", locateText,
                pW - padX - locateW, y, LocateArmy,
                UiToolbar.ButtonTone.Stone, locateW, 27f, 12);

            btnCaptain = UiToolbar.CompactButton(box, "cn_army_btn_captain", capText,
                pW - padX - rightButtonsW, y, () => OpenLivingCaptain(captain),
                captainLive ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone, capW, 27f, 12);
            btnCaptain.SetInteractable(captainLive);
        }

        float titleW = Mathf.Max(120f, contentW - (wide ? rightButtonsW + 10f : 0f));
        MakeText(box, UiTextFit.Truncate(_army.name ?? string.Empty, titleW, 18), 18,
            TextAnchor.MiddleLeft, UiPalette.SlabGold, padX, y, titleW, 26f, UiFontRole.Title);
        y += 28f;

        // 2. 次行：驻防国属 + 成军口径 + 现任都尉 + 军令（带悬停加成说明）
        string station = FormatStation(_army);
        string origin = FormatOrigin(_view);
        string metaLine = string.IsNullOrEmpty(origin)
            ? Format("cn_army_overview_station", station)
            : Format("cn_army_overview_station", station) + "  ·  " + origin;
        MakeText(box, UiTextFit.Truncate(metaLine, contentW, 13), 13,
            TextAnchor.MiddleLeft, UiPalette.SlabInkMuted, padX, y, contentW, 20f, UiFontRole.Body);
        y += 21f;

        string captainName = captainLive ? captain.getName() : L("cn_military_officer_vacant");
        string commandStr = ArmyHistoryWindowView.FormatCommandTier(_army, out string commandTip);
        string leaderLine = Format(MilitaryOfficerTitle.IsGuard(captain)
            ? "cn_capital_guard_overview_captain" : "cn_army_overview_captain", captainName)
            + "  ·  " + Format("cn_army_overview_command", commandStr);
        Text leaderText = MakeText(box, UiTextFit.Truncate(leaderLine, contentW, 13), 13,
            TextAnchor.MiddleLeft, UiPalette.SlabInk, padX, y, contentW, 20f, UiFontRole.Body);
        if (!string.IsNullOrEmpty(commandTip))
        {
            leaderText.raycastTarget = true;
            UiRowTip.Attach(leaderText.gameObject, L("cn_army_history_command") + " · " + commandStr, commandTip);
        }
        y += 21f;

        int sovereignTier = MilitaryCommandService.GetArmySovereignTier(_army);
        if (sovereignTier > 0)
        {
            string sovereignLabel = L("cn_sovereign_command") + " · " + Format("cn_army_command_tier", sovereignTier);
            Text sovereignText = MakeText(box, sovereignLabel, 13, TextAnchor.MiddleLeft,
                UiPalette.SlabInk, padX, y, contentW, 20f, UiFontRole.Body);
            sovereignText.raycastTarget = true;
            UiRowTip.Attach(sovereignText.gameObject, sovereignLabel,
                MilitaryCommandStatusView.SovereignDescription(sovereignTier));
            y += 21f;
        }

        _officerLoyaltyText = MakeText(box, string.Empty, 13, TextAnchor.MiddleLeft,
            UiPalette.SlabInk, padX, y, contentW, 20f, UiFontRole.Body);
        _officerLoyaltyText.raycastTarget = true;
        RefreshOfficerLoyalty();
        y += 21f;

        // 3. 现役老兵梯队
        string veteranLine = BuildVeteranLine(_personnel);
        MakeText(box, UiTextFit.Truncate(veteranLine, contentW, 12), 12,
            TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, padX, y, contentW, 19f, UiFontRole.Body);
        y += 22f;

        if (!wide)
        {
            float halfW = Mathf.Floor((contentW - 6f) * 0.5f);
            btnCaptain = UiToolbar.CompactButton(box, "cn_army_btn_captain", L("cn_army_overview_btn_captain"),
                padX, y, () => OpenLivingCaptain(captain),
                captainLive ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone, halfW, 27f, 12);
            btnCaptain.SetInteractable(captainLive);
            _locateButton = UiToolbar.CompactButton(box, "cn_army_btn_locate", L("cn_army_overview_btn_locate"),
                padX + halfW + 6f, y, LocateArmy,
                UiToolbar.ButtonTone.Stone, halfW, 27f, 12);
            y += 33f;
        }
        RefreshLocateButton();

        // 4. 核心四宫格（宽屏 4 列，窄屏 2×2）
        y += 2f;
        int activeCount = ArmyHistoryService.ActiveMembers(_army).Count();
        int melee = _army.countMelee();
        int ranged = _army.countRange();

        string warsSub = _view.warOngoing > 0
            ? Format("cn_army_overview_wars_ongoing", _view.warWins, _view.warLosses, _view.warOngoing)
            : Format("cn_army_overview_wars_sub", _view.warWins, _view.warLosses, _view.warPeaces);

        string personnelVal = _view.firstObservedYear >= 0
            ? Format("cn_army_overview_personnel_val", _view.serviceEntries)
            : L("cn_army_history_no_records");
        string personnelSub = _view.firstObservedYear >= 0
            ? Format("cn_army_overview_personnel_sub", _view.rotations, _view.deaths)
            : L("cn_army_history_partial");

        var tiles = new[]
        {
            new StatTile(L("cn_army_overview_active"), activeCount.ToString(CultureInfo.InvariantCulture),
                Format("cn_army_overview_melee_ranged", melee, ranged), UiPalette.CivilInk),
            new StatTile(L("cn_army_overview_wars"), _view.wars.Count.ToString(CultureInfo.InvariantCulture),
                warsSub, UiPalette.SlabGold),
            new StatTile(L("cn_army_overview_deeds"), Format("cn_army_overview_deeds_val", _view.totalSieges),
                Format("cn_army_overview_deeds_sub", _view.totalKingsSlain, _view.totalCaptainsSlain), UiPalette.MartialInk),
            new StatTile(L("cn_army_overview_personnel"), personnelVal,
                personnelSub, UiPalette.Bronze)
        };

        int cols = wide ? 4 : 2;
        int rows = wide ? 1 : 2;
        const float tileGap = 8f;
        float tileH = wide ? 62f : 58f;
        float tileW = Mathf.Floor((contentW - tileGap * (cols - 1)) / cols);
        for (int i = 0; i < tiles.Length; i++)
        {
            int col = i % cols;
            int row = i / cols;
            BuildStatTile(box, padX + col * (tileW + tileGap), y + row * (tileH + tileGap),
                tileW, tileH, tiles[i]);
        }
        y += rows * tileH + (rows - 1) * tileGap + 10f;

        UiKit.TopLeft(box, pX, pY, pW, y);

        // 左端 4px 国色/古铜竖标（遵循 UI 3.4 国色隔离法则）
        Color accent = UiPalette.Bronze;
        ColorAsset armyColor = _army.getColor();
        if (armyColor != null) accent = UiPalette.AccentStripe(armyColor.getColorMain());
        var stripe = new GameObject("cn_army_overview_stripe", typeof(RectTransform), typeof(Image));
        stripe.transform.SetParent(box, false);
        UiKit.TopLeft((RectTransform)stripe.transform, 2f, 4f, 3f, Mathf.Max(12f, y - 8f));
        Image stripeImg = stripe.GetComponent<Image>();
        stripeImg.color = accent;
        stripeImg.raycastTarget = false;

        return y;
    }

    private readonly struct StatTile
    {
        internal readonly string Label;
        internal readonly string Value;
        internal readonly string Sub;
        internal readonly Color Accent;

        internal StatTile(string pLabel, string pValue, string pSub, Color pAccent)
        {
            Label = pLabel;
            Value = pValue;
            Sub = pSub;
            Accent = pAccent;
        }
    }

    private static void BuildStatTile(Transform pParent, float pX, float pY, float pW, float pH, StatTile pTile)
    {
        var go = new GameObject("cn_army_stat_tile", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);
        var rect = (RectTransform)go.transform;
        UiKit.TopLeft(rect, pX, pY, pW, pH);
        Image bg = go.GetComponent<Image>();
        bg.sprite = UiChrome.RaisedPlinth();
        bg.type = Image.Type.Sliced;
        bg.color = UiPalette.SlabRowOdd;
        bg.raycastTarget = false;

        UiKit.Hairline(rect, 1f, 1f, Mathf.Max(0f, pW - 2f), pTile.Accent);
        float innerW = Mathf.Max(40f, pW - 14f);
        MakeText(rect, UiTextFit.Truncate(pTile.Label, innerW, 11), 11, TextAnchor.MiddleLeft,
            UiPalette.SlabInkFaint, 7f, 4f, innerW, 16f, UiFontRole.Body);
        MakeText(rect, UiTextFit.Truncate(pTile.Value, innerW, 16), 16, TextAnchor.MiddleLeft,
            UiPalette.SlabGold, 7f, 20f, innerW, 23f, UiFontRole.Title);
        MakeText(rect, UiTextFit.Truncate(pTile.Sub, innerW, 11), 11, TextAnchor.MiddleLeft,
            UiPalette.SlabInkMuted, 7f, pH - 18f, innerW, 16f, UiFontRole.Body);
    }

    // ---------------------------------------------------------------- 工具带（分段 + 战事筛选）

    private float BuildToolbar(Transform pParent, float pX, float pY, float pW)
    {
        string[] tabLabels =
        {
            Format("cn_army_tab_wars", _view.wars.Count),
            Format("cn_army_tab_commanders", _view.commanders.Count),
            Format("cn_army_tab_affiliations", _view.affiliations.Count)
        };

        _toolbarBar = UiToolbar.CreateBar(pParent, pX, pY, pW, UiToolbar.BarHeight, "cn_army_history_toolbar");

        _tabSeg = UiToolbar.CreateSegmented(_toolbarBar, "cn_army_tabs", tabLabels, (int)_tab,
            index =>
            {
                TabMode next = (TabMode)index;
                if (_tab == next) return;
                _tab = next;
                RebuildToolbarAndList(pW, _window.ContentHeight);
            }, 8f, 6f, 13, 18f);

        float barHeight = Mathf.Max(UiToolbar.BarHeight, _tabSeg.height + 12f);

        _warFilterSeg = null;
        if (_tab == TabMode.Wars)
        {
            string[] filterLabels =
            {
                L("cn_army_filter_all"),
                L("cn_army_filter_won"),
                L("cn_army_filter_lost"),
                L("cn_army_filter_deeds")
            };
            _warFilterSeg = UiToolbar.CreateSegmented(_toolbarBar, "cn_army_war_filter", filterLabels,
                (int)_warFilter, index =>
                {
                    WarFilter next = (WarFilter)index;
                    if (_warFilter == next) return;
                    _warFilter = next;
                    RenderCurrentTab();
                    UiKit.ApplyFont(_scroll.content);
                    Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
                    _scroll.ResetToTop();
                }, 0f, 6f, 12, 14f);

            bool sameRow = _tabSeg.width + _warFilterSeg.width + 24f <= pW;
            if (sameRow)
            {
                _warFilterSeg.SetPosition(pW - _warFilterSeg.width - 8f,
                    (barHeight - _warFilterSeg.height) * 0.5f);
            }
            else
            {
                float secondY = _tabSeg.height + 12f;
                _warFilterSeg.SetPosition(8f, secondY);
                barHeight = secondY + _warFilterSeg.height + 6f;
                UiKit.TopLeft(_toolbarBar, pX, pY, pW, barHeight);
            }
        }

        _tabSeg.SetPosition(8f, (UiToolbar.BarHeight - _tabSeg.height) * 0.5f);
        return barHeight;
    }

    // ---------------------------------------------------------------- 三大分栏渲染

    private void RenderCurrentTab()
    {
        UiKit.Clear(_scroll.content);
        float width = _scroll.ListWidth - 4f;
        switch (_tab)
        {
            case TabMode.Commanders:
                RenderCommanders(width);
                break;
            case TabMode.Affiliations:
                RenderAffiliations(width);
                break;
            default:
                RenderWars(width);
                break;
        }
    }

    private void RenderWars(float pWidth)
    {
        if (_view.wars.Count == 0)
        {
            UiCompactRow.EmptyRow(_scroll.content, pWidth, L("cn_army_history_no_wars"));
            return;
        }

        List<ArmyWarView> filtered = new List<ArmyWarView>(_view.wars.Count);
        foreach (ArmyWarView war in _view.wars)
        {
            if (MatchesFilter(war, _warFilter)) filtered.Add(war);
        }

        if (filtered.Count == 0)
        {
            UiCompactRow.EmptyRow(_scroll.content, pWidth, L("cn_army_filter_empty"));
            return;
        }

        for (int i = 0; i < filtered.Count; i++)
            AddWarCard(_scroll.content, pWidth, filtered[i], i % 2 == 1);
    }

    private static bool MatchesFilter(ArmyWarView pWar, WarFilter pFilter)
    {
        switch (pFilter)
        {
            case WarFilter.Won: return pWar.ended && pWar.outcome == LineageLedger.WAR_WON;
            case WarFilter.Lost: return pWar.ended && pWar.outcome == LineageLedger.WAR_LOST;
            case WarFilter.Deeds: return pWar.sieges.Count > 0 || pWar.notableKills.Count > 0;
            default: return true;
        }
    }

    /// <summary>宽窗专用战事纪事卡：按胜/败/和/战区分左条与镂空印，放大宽窗字号并去除无破城噪音。</summary>
    private void AddWarCard(Transform pParent, float pWidth, ArmyWarView pWar, bool pAlt)
    {
        ResolveWarBadge(pWar, out string sealText, out Color accentColor, out Color sealInk);

        var rowGo = new GameObject("cn_army_war_row", typeof(RectTransform), typeof(LayoutElement));
        rowGo.transform.SetParent(pParent, false);
        var row = (RectTransform)rowGo.transform;

        float boxW = pWidth - 4f;
        var cardGo = new GameObject("cn_army_war_card", typeof(RectTransform), typeof(Image));
        cardGo.transform.SetParent(row, false);
        var card = (RectTransform)cardGo.transform;
        Image bg = cardGo.GetComponent<Image>();
        bg.sprite = UiChrome.RaisedPlinth();
        bg.type = Image.Type.Sliced;
        bg.color = pAlt ? UiPalette.SlabRowEven : UiPalette.SlabRowOdd;
        bg.raycastTarget = false;

        // 左侧 28×28 L-2 镂空战果印
        const float sealSize = 28f;
        const float sealX = 12f;
        BuildHollowSeal(card, sealText, accentColor, sealInk, sealX, 11f, sealSize);

        float bodyX = sealX + sealSize + 12f;
        float rightPad = 12f;
        float bodyW = Mathf.Max(140f, boxW - bodyX - rightPad);

        // 右上角元信息：年代区间 + 对手国
        string rightMeta = FormatWarRightMeta(pWar);
        float metaW = string.IsNullOrEmpty(rightMeta)
            ? 0f
            : Mathf.Clamp(UiTextFit.Estimate(rightMeta, 13) + 10f, 64f, bodyW * 0.44f);
        float titleW = Mathf.Max(90f, bodyW - (metaW > 0f ? metaW + 10f : 0f));

        string warTitle = string.IsNullOrWhiteSpace(pWar.warName)
            ? L("cn_army_history_unnamed_war")
            : pWar.warName;
        Text titleText = MakeText(card, warTitle, 16, TextAnchor.UpperLeft,
            UiPalette.SlabGold, bodyX, 9f, titleW, 24f, UiFontRole.Title);
        titleText.horizontalOverflow = HorizontalWrapMode.Wrap;
        float titleH = Mathf.Max(24f, ReaderParagraph.Place(titleText, bodyX, 9f, titleW));

        if (metaW > 0f)
        {
            MakeText(card, UiTextFit.Truncate(rightMeta, metaW, 13), 13, TextAnchor.MiddleRight,
                UiPalette.SlabInkMuted, bodyX + bodyW - metaW, 11f, metaW, 20f, UiFontRole.Body);
        }

        float y = 9f + titleH + 4f;

        // 交锋经过（14px 思源宋体，可读换行）
        string lead = BuildWarLead(pWar);
        if (!string.IsNullOrEmpty(lead))
        {
            Text leadText = MakeText(card, lead, 14, TextAnchor.UpperLeft,
                UiPalette.SlabInk, bodyX, y, bodyW, 21f, UiFontRole.Body);
            leadText.horizontalOverflow = HorizontalWrapMode.Wrap;
            float leadH = Mathf.Max(21f, ReaderParagraph.Place(leadText, bodyX, y, bodyW));
            y += leadH + 4f;
        }

        WarRecord recordedWar = LineageLedger.ReadWar(pWar.warId);
        if (recordedWar != null)
        {
            List<string> lines = ExportTables.WarParticipantLines(recordedWar);
            List<string> cities = ExportTables.WarCityLines(recordedWar.id, out int cityCount);
            if (cities.Count > 0)
            {
                lines.Add(Format("cn_army_war_city_turns", cities.Count, cityCount));
                lines.AddRange(cities);
            }
            List<string> finalOwners = ExportTables.WarFinalCityLines(recordedWar);
            if (finalOwners.Count > 0) lines.Add(Format("cn_army_war_final_owners", string.Join("、", finalOwners)));
            if (lines.Count > 0)
            {
                Text record = MakeText(card, string.Join("\n", lines), 13, TextAnchor.UpperLeft,
                    UiPalette.SlabInkMuted, bodyX, y, bodyW, 20f, UiFontRole.Body);
                y += Mathf.Max(20f, ReaderParagraph.Place(record, bodyX, y, bodyW)) + 4f;
            }
        }

        // 亮眼战功条（仅在确有破城 / 斩王 / 斩将时展示；不再对无破城战事刷噪音）
        if (pWar.sieges.Count > 0)
        {
            string cities = string.Join("、", pWar.sieges
                .OrderBy(item => item.year).ThenBy(item => item.id)
                .Select(s => Format("cn_army_history_year", s.year) + RecordedName(s.cityName)));
            Text siegeText = MakeText(card, Format("cn_army_war_highlight_siege", cities), 13,
                TextAnchor.UpperLeft, UiPalette.SlabGold, bodyX, y, bodyW, 20f, UiFontRole.Body);
            siegeText.horizontalOverflow = HorizontalWrapMode.Wrap;
            float siegeH = Mathf.Max(20f, ReaderParagraph.Place(siegeText, bodyX, y, bodyW));
            y += siegeH + 3f;
        }

        if (pWar.notableKills.Count > 0)
        {
            var lines = new List<string>(pWar.notableKills.Count);
            foreach (ArmyNotableKill kill in pWar.notableKills.OrderBy(item => item.year).ThenBy(item => item.victimId))
            {
                lines.Add(Format(kill.wasKing ? "cn_army_war_highlight_king" : "cn_army_war_highlight_captain",
                    RecordedName(kill.victimName), RecordedName(kill.killerName), kill.year));
            }
            Text killText = MakeText(card, string.Join("\n", lines), 13,
                TextAnchor.UpperLeft, UiPalette.MartialInk, bodyX, y, bodyW, 20f, UiFontRole.Body);
            killText.horizontalOverflow = HorizontalWrapMode.Wrap;
            float killH = Mathf.Max(20f, ReaderParagraph.Place(killText, bodyX, y, bodyW));
            y += killH + 3f;
        }

        if (pWar.firstEngagementYear < 0 && pWar.sieges.Count == 0 && pWar.notableKills.Count == 0)
        {
            Text noteText = MakeText(card, L("cn_army_war_no_combat_note"), 12,
                TextAnchor.UpperLeft, UiPalette.SlabInkFaint, bodyX, y, bodyW, 18f, UiFontRole.Body);
            noteText.horizontalOverflow = HorizontalWrapMode.Wrap;
            float noteH = Mathf.Max(18f, ReaderParagraph.Place(noteText, bodyX, y, bodyW));
            y += noteH + 3f;
        }

        // 底行：战果结案 + 随征都尉
        string footer = BuildWarFooter(pWar);
        Text footerText = MakeText(card, footer, 13, TextAnchor.UpperLeft,
            UiPalette.SlabInkMuted, bodyX, y, bodyW, 20f, UiFontRole.Body);
        footerText.horizontalOverflow = HorizontalWrapMode.Wrap;
        float footerH = Mathf.Max(20f, ReaderParagraph.Place(footerText, bodyX, y, bodyW));
        y += footerH + 10f;

        float cardH = Mathf.Max(56f, y);
        UiKit.TopLeft(card, 2f, 1f, boxW, cardH);
        UiKit.Hairline(card, 1f, 1f, Mathf.Max(0f, boxW - 2f), UiPalette.LipTop);

        // 左端 4px 语义色条
        var stripe = new GameObject("cn_army_war_stripe", typeof(RectTransform), typeof(Image));
        stripe.transform.SetParent(card, false);
        UiKit.TopLeft((RectTransform)stripe.transform, 0f, 0f, 4f, cardH);
        Image stripeImg = stripe.GetComponent<Image>();
        stripeImg.color = accentColor;
        stripeImg.raycastTarget = false;

        UiKit.TopLeft(row, 0f, 0f, pWidth, cardH + 2f);
        LayoutElement layout = rowGo.GetComponent<LayoutElement>();
        layout.preferredWidth = pWidth;
        layout.minHeight = layout.preferredHeight = cardH + 2f;
    }

    private void RenderCommanders(float pWidth)
    {
        if (_view.commanders.Count == 0)
        {
            UiCompactRow.EmptyRow(_scroll.content, pWidth, L("cn_army_commander_no_records"));
            return;
        }

        long currentCaptainId = _army.getCaptain()?.data?.id ?? -1L;
        string seal = L("cn_army_seal_commander");
        int alternate = 0;
        foreach (ArmyCommanderView commander in _view.commanders)
        {
            ArmyCommanderView captured = commander;
            Actor live = World.world?.units?.get(commander.actorId);
            bool alive = live != null && live.isAlive();
            bool isCurrent = alive && commander.actorId == currentCaptainId;

            string statusTag = isCurrent ? L("cn_army_commander_current")
                : alive ? L("cn_army_commander_alive")
                : commander.fallenInBattle ? L("cn_army_commander_fallen")
                : L("cn_army_commander_deceased");

            string meritTag = commander.scoreKnown
                ? Format("cn_army_commander_merit", FormatScore(commander.militaryScore))
                : commander.militaryScore > 0.05
                    ? Format("cn_army_commander_merit_partial", FormatScore(commander.militaryScore))
                    : L("cn_army_commander_merit_unknown");

            string meta = statusTag + " · " + meritTag;
            string desc = BuildCommanderDesc(commander, isCurrent);

            UiCompactRow.SealStyle sealStyle = isCurrent || (commander.scoreKnown && commander.militaryScore >= 60.0)
                ? UiCompactRow.SealStyle.Gold
                : commander.fallenInBattle ? UiCompactRow.SealStyle.Martial
                : UiCompactRow.SealStyle.Neutral;

            string tipDesc = alive ? L("cn_army_commander_tip_live") : L("cn_army_commander_tip_dead");
            UiCompactRow.Create(_scroll.content, pWidth, seal, sealStyle,
                RecordedName(commander.actorName), meta, desc, alternate++ % 2 == 1,
                () => OpenCommander(captured), pHeight: 60f,
                pTooltipTitle: RecordedName(commander.actorName) + "（" + statusTag + "）",
                pTooltipDesc: desc + "\n" + tipDesc);
        }
    }

    private void RenderAffiliations(float pWidth)
    {
        if (_view.affiliations.Count == 0)
        {
            UiCompactRow.EmptyRow(_scroll.content, pWidth, L("cn_army_affiliation_no_records"));
            return;
        }

        string seal = L("cn_army_seal_affiliation");
        int shown = 0;
        for (int i = 0; i < _view.affiliations.Count; i++)
        {
            ArmyAffiliationRecord item = _view.affiliations[i];
            string place = string.Join(" · ", new[] { item.kingdomName, item.cityName }
                .Where(value => !string.IsNullOrEmpty(value)));
            if (place.Length == 0) continue;

            string meta = item.year >= 0 ? Format("cn_army_history_year", item.year) : string.Empty;
            string desc = shown == 0 ? L("cn_army_affiliation_first") : L("cn_army_affiliation_move");
            UiCompactRow.SealStyle style = shown == 0 ? UiCompactRow.SealStyle.Gold : UiCompactRow.SealStyle.Neutral;

            UiCompactRow.Create(_scroll.content, pWidth, seal, style,
                place, meta, desc, shown % 2 == 1, null, pHeight: 56f, pTooltipTitle: place);
            shown++;
        }

        if (shown == 0)
            UiCompactRow.EmptyRow(_scroll.content, pWidth, L("cn_army_affiliation_no_records"));
    }

    // ---------------------------------------------------------------- 交互动作

    private void OpenLivingCaptain(Actor pCaptain)
    {
        if (pCaptain == null || pCaptain.data == null || !pCaptain.isAlive()) return;
        ClanHistoryTab.OpenActor(pCaptain.getID());
    }

    private void RefreshLocateButton()
    {
        if (_locateButton?.button == null) return;
        bool canLocate = ArmyPositionService.Resolve(_army) != null;
        if (_locateButton.button.interactable != canLocate)
            _locateButton.SetInteractable(canLocate);
    }

    private void LocateArmy()
    {
        Actor anchor = ArmyPositionService.Resolve(_army);
        if (anchor == null || World.world == null) return;
        string name = _army?.name ?? string.Empty;
        World.world.locatePosition(anchor.current_position);
        _window?.Close();
        ScrollWindow.hideAllEvent();
        if (!string.IsNullOrEmpty(name))
            WorldTip.showNowTop(string.Format(UiKit.Localize("cn_lingyan_located", "已定位至 {0}"), name), false);
    }

    private void OpenCommander(ArmyCommanderView pCommander)
    {
        Actor actor = World.world?.units?.get(pCommander.actorId);
        if (actor != null && actor.isAlive())
        {
            ClanHistoryTab.OpenActor(pCommander.actorId);
            return;
        }
        if (pCommander.kingdomId >= 0 && _window != null)
            ChronicleWindow.OpenBiography(pCommander.kingdomId, pCommander.actorId, _window.Content);
    }

    // ---------------------------------------------------------------- 文案与辅助

    private static string FormatStation(Army pArmy)
    {
        City city = ArmyAffiliationService.ReadRegistryCity(pArmy);
        Kingdom kingdom = ArmyAffiliationService.ReadKingdom(pArmy);
        string kName = kingdom?.data?.name;
        string cName = city?.data?.name;
        string joined = string.Join(" · ", new[] { kName, cName }.Where(v => !string.IsNullOrEmpty(v)));
        return joined.Length > 0 ? joined : L("cn_army_history_unknown");
    }

    private static string FormatOrigin(ArmyHistoryView pView)
    {
        if (pView.personnelHistoryComplete && pView.foundedYear >= 0)
            return Format("cn_army_history_since_founding", pView.foundedYear);
        if (pView.firstObservedYear >= 0)
            return Format("cn_army_history_observed_since", pView.firstObservedYear);
        return string.Empty;
    }

    private static string BuildVeteranLine(ArmyPersonnelView pPersonnel)
    {
        int known = pPersonnel.veteranTiers[0] + pPersonnel.veteranTiers[1]
            + pPersonnel.veteranTiers[2] + pPersonnel.veteranTiers[3];
        if (known == 0 && pPersonnel.veteranUnknown == 0)
            return L("cn_army_overview_no_veteran");

        string ranks = Format("cn_army_roster_summary_line",
            pPersonnel.veteranTiers[3], pPersonnel.veteranTiers[2],
            pPersonnel.veteranTiers[1], pPersonnel.veteranTiers[0]);
        if (pPersonnel.veteranUnknown > 0)
            ranks += " · " + Format("cn_army_history_rank_missing", pPersonnel.veteranUnknown);
        return Format("cn_army_overview_veteran_line", ranks);
    }

    private static void ResolveWarBadge(ArmyWarView pWar, out string pSeal, out Color pAccent, out Color pInk)
    {
        if (!pWar.ended)
        {
            pSeal = L("cn_army_seal_ongoing");
            pAccent = UiPalette.SlabAlive;
            pInk = UiPalette.SlabAlive;
            return;
        }
        switch (pWar.outcome)
        {
            case LineageLedger.WAR_WON:
                pSeal = L("cn_army_seal_win");
                pAccent = UiPalette.SlabGold;
                pInk = UiPalette.SlabGold;
                return;
            case LineageLedger.WAR_LOST:
                pSeal = L("cn_army_seal_loss");
                pAccent = UiPalette.MartialInk;
                pInk = UiPalette.MartialInk;
                return;
            case LineageLedger.WAR_PEACE:
                pSeal = L("cn_army_seal_peace");
                pAccent = UiPalette.CivilInk;
                pInk = UiPalette.CivilInk;
                return;
            default:
                pSeal = L("cn_army_seal_unknown");
                pAccent = UiPalette.SlabInkFaint;
                pInk = UiPalette.SlabInkMuted;
                return;
        }
    }

    private static string FormatWarRightMeta(ArmyWarView pWar)
    {
        var parts = new List<string>(2);
        if (pWar.startYear >= 0)
        {
            if (!pWar.ended)
                parts.Add(Format("cn_army_war_years_ongoing", pWar.startYear));
            else if (pWar.endYear > pWar.startYear)
                parts.Add(Format("cn_army_war_years_range", pWar.startYear, pWar.endYear));
            else
                parts.Add(Format("cn_army_history_year", pWar.startYear));
        }
        if (!string.IsNullOrEmpty(pWar.opponentName))
            parts.Add(Format("cn_army_war_opponent_tag", pWar.opponentName));
        return string.Join(" · ", parts);
    }

    private static string BuildWarLead(ArmyWarView pWar)
    {
        string opponent = string.IsNullOrEmpty(pWar.opponentName) ? null : pWar.opponentName;
        string lead;
        if (pWar.firstEngagementYear >= 0)
        {
            lead = opponent == null
                ? Format("cn_army_history_fought", pWar.firstEngagementYear)
                : Format("cn_army_history_fought_enemy", pWar.firstEngagementYear, opponent);
            if (pWar.lastEngagementYear > pWar.firstEngagementYear)
                lead += " " + Format("cn_army_history_last_fight", pWar.lastEngagementYear);
        }
        else
        {
            lead = string.IsNullOrEmpty(pWar.commanderName)
                ? L("cn_army_history_joined")
                : Format("cn_army_history_followed", pWar.commanderName);
            if (opponent != null) lead += Format("cn_army_history_enemy", opponent);
        }
        return lead;
    }

    private static string BuildWarFooter(ArmyWarView pWar)
    {
        string settled = pWar.ended
            ? (pWar.endYear >= 0
                ? Format("cn_army_history_settled", pWar.endYear, WarResult(pWar))
                : WarResult(pWar) + "。")
            : L("cn_army_history_unsettled_line");
        if (!string.IsNullOrEmpty(pWar.commanderName))
            return settled + "  ·  " + Format("cn_army_history_led_by", pWar.commanderName);
        return settled;
    }

    private static string BuildCommanderDesc(ArmyCommanderView pCommander, bool pIsCurrent)
    {
        var parts = new List<string>(2);
        if (pCommander.startYear >= 0)
        {
            if (pIsCurrent || pCommander.activeTerm)
                parts.Add(Format("cn_army_commander_term_active", pCommander.startYear));
            else if (pCommander.endYear >= pCommander.startYear)
                parts.Add(Format("cn_army_commander_term_range", pCommander.startYear, pCommander.endYear));
            else
                parts.Add(Format("cn_army_history_commanded", pCommander.startYear));
        }
        if (pCommander.warCount > 0 || pCommander.siegeCount > 0)
            parts.Add(Format("cn_army_commander_deeds", pCommander.warCount, pCommander.siegeCount));
        return parts.Count > 0 ? string.Join(" · ", parts) : L("cn_army_history_no_records");
    }

    private static string WarResult(ArmyWarView pWar)
    {
        if (!pWar.ended) return L("cn_army_history_unsettled");
        switch (pWar.outcome)
        {
            case LineageLedger.WAR_WON: return L("cn_army_history_victory");
            case LineageLedger.WAR_LOST: return L("cn_army_history_defeat");
            case LineageLedger.WAR_PEACE: return L("cn_army_history_peace");
            default: return L("cn_army_history_outcome_unknown");
        }
    }

    private static void BuildHollowSeal(Transform pParent, string pChar, Color pBorder, Color pInk,
        float pX, float pY, float pSize)
    {
        var wellGo = new GameObject("cn_war_seal_well", typeof(RectTransform), typeof(Image));
        wellGo.transform.SetParent(pParent, false);
        var wellRect = (RectTransform)wellGo.transform;
        UiKit.TopLeft(wellRect, pX, pY, pSize, pSize);
        Image wellImg = wellGo.GetComponent<Image>();
        wellImg.sprite = UiChrome.RecessWell(true);
        wellImg.type = Image.Type.Sliced;
        wellImg.color = Color.white;
        wellImg.raycastTarget = false;

        var frameGo = new GameObject("cn_war_seal_frame", typeof(RectTransform), typeof(Image));
        frameGo.transform.SetParent(wellRect, false);
        UiKit.TopLeft((RectTransform)frameGo.transform, 0f, 0f, pSize, pSize);
        Image frameImg = frameGo.GetComponent<Image>();
        frameImg.sprite = UiChrome.HollowSealFrame();
        frameImg.type = Image.Type.Sliced;
        frameImg.color = pBorder;
        frameImg.raycastTarget = false;

        const int font = 14;
        float textH = Mathf.Max(pSize - 2f, Mathf.Ceil(font * 1.45f));
        Text text = UiKit.TextAt(wellRect, pChar ?? string.Empty, font, TextAnchor.MiddleCenter,
            pInk, 0f, (pSize - textH) * 0.5f, pSize, textH, UiFontRole.Title);
        text.supportRichText = false;
        text.raycastTarget = false;
    }

    private void RefreshOfficerLoyalty()
    {
        _nextOfficerLoyaltyRefresh = Time.unscaledTime + ArmyHistoryWindowView.OfficerLoyaltyRefreshSeconds;
        LocalOfficeLoyaltyBreakdown? loyalty = LocalOfficeLoyaltyService.Read(_army);
        string title = L(MilitaryOfficerTitle.LoyaltyKey(_army)) + " · " +
            ArmyHistoryWindowView.FormatOfficerLoyalty(loyalty);
        if (_officerLoyaltyText.text != title) _officerLoyaltyText.text = title;
        UiRowTip.Attach(_officerLoyaltyText.gameObject, title,
            ArmyHistoryWindowView.FormatOfficerLoyaltyDetails(loyalty));
    }

    private static Text MakeText(Transform pParent, string pValue, int pSize, TextAnchor pAnchor,
        Color pColor, float pX, float pY, float pW, float pH, UiFontRole pRole)
    {
        Text text = UiKit.TextAt(pParent, pValue ?? string.Empty, pSize, pAnchor, pColor,
            pX, pY, pW, Mathf.Max(pH, Mathf.Ceil(pSize * 1.45f)), pRole);
        text.supportRichText = false;
        text.raycastTarget = false;
        return text;
    }

    private static string FormatScore(double pScore) =>
        pScore.ToString("0.#", CultureInfo.InvariantCulture);

    private static string L(string pKey) => UiKit.Localize(pKey, pKey);
    private static string Format(string pKey, params object[] pValues) => string.Format(L(pKey), pValues);
    private static string RecordedName(string pName) =>
        string.IsNullOrWhiteSpace(pName) ? L("cn_army_history_unknown") : pName;
}
