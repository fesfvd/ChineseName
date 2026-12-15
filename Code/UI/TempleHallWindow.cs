using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 同国同朝的太庙大殿（UI 3.4 全屏石雕版）。
/// - UiWindow.OpenFullscreen 全屏石板壳 + L-2 居中嵌匾 + 单行顶栏（上一朝/下一朝/刷新/敕定/关闭）；
/// - L-1 内凹正殿神龛：居中太祖竖牌位 + 石供台、世室、左昭右穆对称双栏与中轴阴刻石缝、虚位暗龛；
/// - UiSectionHeader.HallDivider 净面石阶隔开君臣；
/// - 东西两庑分装左右 L-1 凹盘，UiCompactRow 铭牌按庑只书本职功勋（东庑无战绩噪音，西庑不提太守 0 年）；
/// - 殿外别录置于最下默认折叠；详情与敕定走 UiWindow.OpenModal 紧凑弹层。
/// 事实与资格只消费 TempleHallReport，敕定走账本入口。
/// </summary>
internal sealed partial class TempleHallWindow : MonoBehaviour
{
    private const float MaxHallWidth = 1120f;
    private const float WideBreakpoint = 620f;
    private const float DecreeBarHeight = 30f;
    private const float TabletGap = 16f;
    private const float TabletRowGap = 12f;
    private const float RowGap = 7f;

    private static readonly Color DecreeTopShadow = new Color32(0x26, 0x10, 0x0D, 255);

    private static TempleHallWindow _instance;
    private long _kingdomId;
    private int _polityIndex;
    private object _graph;
    private GameLanguageAsset _language;
    private Transform _anchor;
    private UiWindow _window, _detailWindow;
    private ClanScrollList _scroll;
    private RectTransform _decreeBar;
    private Text _decreeBarText;
    private UiToolbar.StoneButton _prev, _next, _lingyanBtn, _refresh, _edit;
    private TempleHallReport _report;
    private bool _editing;
    private bool _appendixOpen;

    internal static void Open(long pKingdomId, Transform pAnchor, int pPolityIndex = 0)
    {
        if (pKingdomId < 0 || pAnchor == null || !LineageLedger.WorldReady) return;
        Close();
        UiWindow window = UiWindow.OpenFullscreen(pAnchor, PlaqueStyle.Hall, L("cn_temple_title", "太庙"),
            delegate { if (_instance != null) _instance.CloseDetails(); _instance = null; });
        if (window == null) return;
        var shell = window.gameObject.AddComponent<TempleHallWindow>();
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
        TempleHallWindow shell = _instance;
        _instance = null;
        if (shell == null) return;
        shell.CloseDetails();
        if (shell._window != null) shell._window.Close();
    }

    private void Build()
    {
        BuildHeaderControls();

        // 敕定提示细条（默认隐藏，开启敕定模式时于顶栏下方浮现）
        GameObject barGo = new GameObject("cn_temple_decree_bar", typeof(RectTransform), typeof(Image));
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
            L("cn_temple_decree_bar", "敕定模式已启 —— 点击先君神主可追上或改定庙号，点击两庑或候选可敕准入祀或黜出（原自动史评仍留档可复原）"),
            12, TextAnchor.MiddleCenter, UiPalette.DecreeBarText,
            12f, 5f, Mathf.Max(40f, _window.ContentWidth - 24f), 20f, UiFontRole.Body);
        _decreeBar.gameObject.SetActive(false);

        _scroll = ClanScrollList.Create(_window.Content, _window.Content,
            _window.ContentWidth, 0f, 14f, "cn_temple_scroll", 14f);
        _scroll.scroll.viewport.GetComponent<Image>().color = UiPalette.Transparent;
    }

    private void BuildHeaderControls()
    {
        bool compact = _window.HeaderSlotWidth < 190f;
        float slotH = UiWindow.SlabHeaderHeight;
        float btnY = (slotH - UiToolbar.ButtonHeight) * 0.5f;

        if (_window.HeaderLeft != null)
        {
            string prevLabel = compact ? "‹" : L("cn_temple_prev_full", "‹ 上一朝");
            string nextLabel = compact ? "›" : L("cn_temple_next_full", "下一朝 ›");
            _prev = UiToolbar.CompactButton(_window.HeaderLeft, "cn_temple_prev", prevLabel,
                0f, btnY, delegate { ChangePolity(-1); }, UiToolbar.ButtonTone.Stone,
                compact ? 29f : 0f, UiToolbar.ButtonHeight, 12);
            _next = UiToolbar.CompactButton(_window.HeaderLeft, "cn_temple_next", nextLabel,
                _prev.width + 6f, btnY, delegate { ChangePolity(1); }, UiToolbar.ButtonTone.Stone,
                compact ? 29f : 0f, UiToolbar.ButtonHeight, 12);
            _lingyanBtn = UiToolbar.CompactButton(_window.HeaderLeft, "cn_temple_to_lingyan",
                L("cn_temple_to_lingyan", "凌烟阁 ↗"), _prev.width + _next.width + 12f, btnY,
                SwitchToLingyan, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12);
        }

        if (_window.HeaderRight != null)
        {
            _refresh = UiToolbar.CompactButton(_window.HeaderRight, "cn_temple_refresh",
                L("cn_temple_refresh", "刷新"), 0f, btnY,
                delegate { CloseDetails(); Render(false); }, UiToolbar.ButtonTone.Stone,
                0f, UiToolbar.ButtonHeight, 12);
            _edit = UiToolbar.CompactButton(_window.HeaderRight, "cn_temple_edit",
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

    private void Render(bool pReset)
    {
        if (_window == null || _scroll == null) return;
        _report = TempleHallReport.Build(_kingdomId, _polityIndex);
        _polityIndex = _report.polityIndex;
        if (!CanWrite()) _editing = false;

        // 居中嵌匾标题与极简概况副标（彻底删除常驻白话说明书）
        string realmTitle = string.IsNullOrEmpty(_report.dynastyName) ? _report.kingdomName : _report.dynastyName;
        string plaqueTitle = string.IsNullOrEmpty(realmTitle)
            ? L("cn_temple_title", "太庙")
            : realmTitle + " · " + L("cn_temple_title", "太庙");
        _window.SetTitle(plaqueTitle);
        _window.SetSubtitle(BuildHeaderSubtitle());

        if (_edit != null)
        {
            _edit.SetText(_editing ? L("cn_temple_edit_done", "结束敕定") : L("cn_temple_edit", "敕定"));
            _edit.SetTone(_editing ? UiToolbar.ButtonTone.SealActive : UiToolbar.ButtonTone.Gold);
            _edit.SetInteractable(_report.available && CanWrite());
            UiRowTip.Attach(_edit.rect.gameObject,
                L("cn_temple_edit", "敕定"),
                _report.readOnly ? L("cn_temple_readonly", "账本只读，可阅览，不能敕定。")
                    : L("cn_temple_edit_hint", "敕定中：点击牌位或有据候选，确认后生效。"));
            LayoutRightHeaderButtons();
        }

        int position = _report.polities.FindIndex(p => p.index == _polityIndex);
        if (_prev != null) _prev.SetInteractable(position > 0);
        if (_next != null) _next.SetInteractable(position >= 0 && position + 1 < _report.polities.Count);
        if (_lingyanBtn != null) _lingyanBtn.SetInteractable(_report.available);

        bool showDecree = _editing && _report.available && CanWrite();
        _decreeBar.gameObject.SetActive(showDecree);
        if (_decreeBarText != null)
        {
            _decreeBarText.text = L("cn_temple_decree_bar",
                "敕定模式已启 —— 点击先君神主可追上或改定庙号，点击两庑或候选可敕准入祀或黜出（原自动史评仍留档可复原）");
        }
        if (_refresh != null) _refresh.SetText(L("cn_temple_refresh", "刷新"));
        LayoutRightHeaderButtons();
        float scrollTop = showDecree ? DecreeBarHeight + 6f : 6f;
        float scrollH = Mathf.Max(100f, _window.ContentHeight - scrollTop - 4f);
        UiKit.TopLeft(_scroll.transform as RectTransform, 0f, scrollTop, _window.ContentWidth, scrollH);
        _scroll.SetWidth(_window.ContentWidth);
        _scroll.SetSource(_window.Content, scrollTop + 4f);

        UiKit.Clear(_scroll.content);
        float listW = _scroll.ListWidth - 4f;
        float hallW = Mathf.Min(MaxHallWidth, Mathf.Max(280f, listW - 24f));
        float sideX = Mathf.Max(0f, (listW - hallW) * 0.5f);

        if (!_report.available)
        {
            BuildUnavailableNotice(listW, sideX, hallW);
        }
        else
        {
            BuildSanctuaryWell(listW, sideX, hallW);
            BuildHallDividerRow(listW, sideX, hallW);
            BuildWingsRow(listW, sideX, hallW);
            if (_report.hall.unenshrined.Count > 0) BuildAppendixBox(listW, sideX, hallW);
            if (_editing) BuildCandidatesBox(listW, sideX, hallW);
        }

        UiKit.ApplyFont(_window.Frame);
        PlainText(_window.Frame);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
        if (pReset) _scroll.ResetToTop();
    }

    private string BuildHeaderSubtitle()
    {
        if (!_report.available) return L("cn_temple_unavailable", "本朝尚无可考档案。");

        int mainCount = (_report.hall.centerFounder != null ? 1 : 0)
            + _report.hall.ancestors.Count + _report.hall.leftZhao.Count + _report.hall.rightMu.Count;
        int meritCount = _report.merits.eastCivil.Count + _report.merits.westMilitary.Count;

        PolityView polity = _report.polities.Find(p => p.index == _polityIndex);
        bool alive = polity != null && polity.current && !polity.endedKnown;
        string spanText;
        if (polity != null && polity.foundedYear > 0)
        {
            spanText = alive
                ? string.Format(L("cn_temple_founded_fmt", "{0}年立朝"), polity.foundedYear)
                : polity.foundedYear + "—" + (polity.endedKnown && polity.endedYear > 0
                    ? polity.endedYear + "年" : L("cn_temple_year_unknown", "年失载"));
        }
        else
        {
            spanText = L("cn_temple_founded_unknown", "立朝年失载");
        }

        string line = alive
            ? string.Format(L("cn_temple_sub_alive", "{0} · 正殿 {1} 位 · 两庑 {2} 人 · 存续"), spanText, mainCount, meritCount)
            : string.Format(L("cn_temple_sub_past", "故庙 · {0} · 正殿 {1} 位 · 两庑 {2} 人"), spanText, mainCount, meritCount);
        if (_report.readOnly) line += " · " + L("cn_temple_sub_readonly", "只读");
        return line;
    }

    private void BuildUnavailableNotice(float pListW, float pSideX, float pHallW)
    {
        RectTransform row = Row(_scroll.content, pListW);
        RectTransform well = MakeRecessWell(row, "cn_temple_unavail_well", pSideX, 12f, pHallW, 96f, false);
        MakeText(well, L("cn_temple_unavailable", "本朝尚无可考档案。"), 15, TextAnchor.MiddleCenter,
            UiPalette.SlabInkMuted, 16f, 32f, pHallW - 32f, 28f, UiFontRole.Body);
        SizeRow(row, pListW, 120f);
    }

    // ---------------------------------------------------------------- 正殿（L-1 内凹神龛）

    private void BuildSanctuaryWell(float pListW, float pSideX, float pHallW)
    {
        bool wide = pHallW >= WideBreakpoint;
        float padX = wide ? 24f : 12f;
        float innerW = Mathf.Max(220f, pHallW - padX * 2f);

        RectTransform row = Row(_scroll.content, pListW);
        RectTransform well = MakeRecessWell(row, "cn_temple_sanctuary", pSideX, 0f, pHallW, 100f, false);

        float y = 12f;
        RectTransform header = UiSectionHeader.Centered(well, innerW, L("cn_temple_main_spaced", "正 殿"), null, padX, y);
        y += header.sizeDelta.y + 10f;

        // 1. 中位太祖 + 净面石供台
        float founderW = wide ? UiTabletCard.FounderWidth : Mathf.Min(164f, innerW - 12f);
        float founderH = wide ? UiTabletCard.FounderHeight : 204f;
        float founderX = padX + (innerW - founderW) * 0.5f;
        if (_report.hall.centerFounder != null)
        {
            TempleTablet founder = _report.hall.centerFounder;
            UiTabletCard.Create(well, founderX, y, founderW, founderH,
                MakeTabletSpec(founder, true, L("cn_temple_center", "中位 · 南向"), L("cn_temple_seal_ancestor", "祖")),
                delegate { OpenTablet(founder); });
        }
        else
        {
            UiTabletCard.EmptyNiche(well, founderX, y, founderW, founderH,
                L("cn_temple_center_empty", "中 位 虚 悬"));
        }
        y += founderH - 2f;
        float daisW = Mathf.Min(innerW - 8f, wide ? UiTabletCard.DaisWidth : 196f);
        UiTabletCard.StoneDais(well, padX + (innerW - daisW) * 0.5f, y, daisW, UiTabletCard.DaisHeight);
        y += UiTabletCard.DaisHeight + 12f;

        // 2. 世室（多祖时居中横向排开）
        float cardW = wide ? UiTabletCard.NormalWidth : Mathf.Min(140f, Mathf.Floor((innerW - TabletGap) * 0.5f));
        float cardH = wide ? UiTabletCard.NormalHeight : 180f;
        if (cardW < 118f) cardW = Mathf.Min(148f, innerW - 12f);

        if (_report.hall.ancestors.Count > 0)
        {
            MakeText(well, L("cn_temple_ancestors_spaced", "世 室"), 12, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, padX, y, innerW, 20f, UiFontRole.Body);
            y += 22f;
            y += PlaceTabletGrid(well, padX, y, innerW, cardW, cardH, _report.hall.ancestors,
                GridAlign.Center, delegate(TempleTablet t)
                {
                    return MakeTabletSpec(t, false, L("cn_temple_ancestors", "世室"), L("cn_temple_seal_ancestor", "祖"));
                }) + 12f;
        }

        // 3. 左昭 / 右穆对称双栏 + 中轴阴刻石缝（尊中对称：近中轴为尊，标题对准本翼牌位实际占宽居中）
        if (wide)
        {
            const float axisW = 28f;
            float wingW = Mathf.Floor((innerW - axisW) * 0.5f);
            float leftX = padX;
            float rightX = padX + wingW + axisW;

            ComputeWingCaptionBounds(leftX, wingW, cardW, _report.hall.leftZhao.Count, GridAlign.Right,
                out float zhaoCapX, out float zhaoCapW);
            ComputeWingCaptionBounds(rightX, wingW, cardW, _report.hall.rightMu.Count, GridAlign.Left,
                out float muCapX, out float muCapW);

            MakeText(well, L("cn_temple_zhao_caption", "左 昭（双世）"), 12, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, zhaoCapX, y, zhaoCapW, 20f, UiFontRole.Body);
            MakeText(well, L("cn_temple_mu_caption", "右 穆（单世）"), 12, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, muCapX, y, muCapW, 20f, UiFontRole.Body);
            float cardsY = y + 22f;

            float leftH = PlaceWingTablets(well, leftX, cardsY, wingW, cardW, cardH, _report.hall.leftZhao,
                true, GridAlign.Right, L("cn_temple_zhao_empty", "左 昭 虚 位"));
            float rightH = PlaceWingTablets(well, rightX, cardsY, wingW, cardW, cardH, _report.hall.rightMu,
                false, GridAlign.Left, L("cn_temple_mu_empty", "右 穆 虚 位"));
            float maxWingH = Mathf.Max(leftH, rightH);

            // 中轴阴刻石缝（1px 深槽 + 1px 右唇微亮）
            float grooveX = padX + wingW + axisW * 0.5f - 1f;
            float grooveH = Mathf.Max(140f, maxWingH - 10f);
            UiKit.VLine(well, grooveX, cardsY + 4f, grooveH, UiPalette.EdgeDark);
            UiKit.VLine(well, grooveX + 1f, cardsY + 4f, grooveH, UiPalette.LipRecessBottom);

            y = cardsY + maxWingH + 14f;
        }
        else
        {
            // 竖屏窄窗：左昭在上、右穆在下，各居中排布
            MakeText(well, L("cn_temple_zhao_caption", "左 昭（双世）"), 12, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, padX, y, innerW, 20f, UiFontRole.Body);
            y += 22f;
            y += PlaceWingTablets(well, padX, y, innerW, cardW, cardH, _report.hall.leftZhao,
                true, GridAlign.Center, L("cn_temple_zhao_empty", "左 昭 虚 位")) + 12f;

            MakeText(well, L("cn_temple_mu_caption", "右 穆（单世）"), 12, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, padX, y, innerW, 20f, UiFontRole.Body);
            y += 22f;
            y += PlaceWingTablets(well, padX, y, innerW, cardW, cardH, _report.hall.rightMu,
                false, GridAlign.Center, L("cn_temple_mu_empty", "右 穆 虚 位")) + 14f;
        }

        UiKit.TopLeft(well, pSideX, 0f, pHallW, y);
        SizeRow(row, pListW, y);
    }

    private enum GridAlign { Left, Center, Right }

    /// <summary>按本翼实际首排牌位占宽定标题居中区间，使翼标题正对牌位中轴（而非含外侧留白的整翼宽）。</summary>
    private static void ComputeWingCaptionBounds(float pAreaX, float pAreaW, float pCardW, int pCount,
                                                 GridAlign pAlign, out float pOutX, out float pOutW)
    {
        int maxCols = Mathf.Max(1, Mathf.FloorToInt((pAreaW + TabletGap) / (pCardW + TabletGap)));
        int spanCols = pCount <= 0 ? 1 : Mathf.Min(maxCols, pCount);
        float spanW = spanCols * pCardW + Mathf.Max(0, spanCols - 1) * TabletGap;
        float spanX = pAlign == GridAlign.Right ? pAreaX + pAreaW - spanW
            : pAlign == GridAlign.Center ? pAreaX + (pAreaW - spanW) * 0.5f : pAreaX;

        pOutW = Mathf.Min(pAreaW, Mathf.Max(spanW, 112f));
        float center = spanX + spanW * 0.5f;
        pOutX = Mathf.Clamp(center - pOutW * 0.5f, pAreaX, pAreaX + pAreaW - pOutW);
    }

    private float PlaceWingTablets(Transform pParent, float pX, float pY, float pAreaW,
                                   float pCardW, float pCardH, List<TempleTablet> pTablets,
                                   bool pIsZhao, GridAlign pAlign, string pEmptyLabel)
    {
        if (pTablets.Count == 0)
        {
            float nx = pAlign == GridAlign.Right ? pX + pAreaW - pCardW
                : pAlign == GridAlign.Center ? pX + (pAreaW - pCardW) * 0.5f : pX;
            UiTabletCard.EmptyNiche(pParent, nx, pY, pCardW, pCardH, pEmptyLabel);
            return pCardH;
        }
        return PlaceTabletGrid(pParent, pX, pY, pAreaW, pCardW, pCardH, pTablets, pAlign, delegate(TempleTablet t)
        {
            string pos = t.generationKnown
                ? string.Format(pIsZhao ? L("cn_temple_pos_zhao", "{0}世 · 左昭") : L("cn_temple_pos_mu", "{0}世 · 右穆"),
                    t.dynastyGeneration)
                : (pIsZhao ? L("cn_temple_zhao", "左昭") : L("cn_temple_mu", "右穆"));
            return MakeTabletSpec(t, false, pos, string.Empty);
        });
    }

    private float PlaceTabletGrid(Transform pParent, float pX, float pY, float pAreaW,
                                  float pCardW, float pCardH, List<TempleTablet> pTablets,
                                  GridAlign pAlign, Func<TempleTablet, UiTabletCard.TabletSpec> pSpecBuilder)
    {
        int cols = Mathf.Max(1, Mathf.FloorToInt((pAreaW + TabletGap) / (pCardW + TabletGap)));
        float rowStep = pCardH + TabletRowGap;
        int total = pTablets.Count;
        int rows = (total + cols - 1) / cols;

        for (int r = 0; r < rows; r++)
        {
            int start = r * cols;
            int count = Mathf.Min(cols, total - start);
            float rowW = count * pCardW + (count - 1) * TabletGap;
            float rowStartX = pAlign == GridAlign.Right ? pX + pAreaW - rowW
                : pAlign == GridAlign.Center ? pX + (pAreaW - rowW) * 0.5f : pX;
            float cardY = pY + r * rowStep;

            for (int c = 0; c < count; c++)
            {
                TempleTablet tablet = pTablets[start + c];
                // 尊中对称：左昭（GridAlign.Right）自近中轴起向左逐列排开，右穆自近中轴起向右逐列排开。
                float cardX = pAlign == GridAlign.Right
                    ? pX + pAreaW - (c + 1) * pCardW - c * TabletGap
                    : rowStartX + c * (pCardW + TabletGap);
                UiTabletCard.Create(pParent, cardX, cardY, pCardW, pCardH, pSpecBuilder(tablet),
                    delegate { OpenTablet(tablet); });
            }
        }
        return rows * pCardH + Mathf.Max(0, rows - 1) * TabletRowGap;
    }

    private UiTabletCard.TabletSpec MakeTabletSpec(TempleTablet pTablet, bool pIsFounder, string pPos, string pLeftSeal)
    {
        string name = DisplayName(pTablet.actorName, pTablet.actorId);
        string years = TabletYears(pTablet);
        string consort = ConsortLine(pTablet);
        string tipHead = (pTablet.temple.Length > 0 ? pTablet.temple + " · " : string.Empty) + name;
        string tipBody = years + "\n"
            + (pTablet.generationKnown
                ? string.Format(L("cn_temple_generation", "本朝第 {0} 世"), pTablet.dynastyGeneration)
                : L("cn_temple_generation_unknown", "父系世次失载 · 按入庙序暂列"))
            + (pTablet.decreed ? " · " + L("cn_temple_decreed", "敕定") : string.Empty);

        return new UiTabletCard.TabletSpec
        {
            isFounder = pIsFounder,
            posLabel = pPos,
            templeTitle = string.IsNullOrEmpty(pTablet.temple) ? L("cn_temple_no_title", "未立庙号") : pTablet.temple,
            rulerName = name,
            yearsText = years,
            consortText = consort,
            emptyConsortText = L("cn_temple_consort_empty", "— 独 祀 —"),
            leftSeal = pLeftSeal,
            decreed = pTablet.decreed,
            decreeSeal = L("cn_temple_seal_decree", "敕"),
            tooltipTitle = tipHead,
            tooltipBody = tipBody
        };
    }

    private static string ConsortLine(TempleTablet pTablet)
    {
        if (pTablet == null || pTablet.consorts == null || pTablet.consorts.Count == 0) return string.Empty;
        string first = DisplayName(pTablet.consorts[0].actorName, pTablet.consorts[0].actorId);
        if (pTablet.consorts.Count > 1) first += " 等";
        return string.Format(L("cn_temple_consort_prefix", "配飨：{0}"), first);
    }

    // ---------------------------------------------------------------- 殿阶与东西两庑

    private void BuildHallDividerRow(float pListW, float pSideX, float pHallW)
    {
        RectTransform row = Row(_scroll.content, pListW);
        RectTransform div = UiSectionHeader.HallDivider(row, pHallW,
            L("cn_temple_hall_divider", "殿 阶 · 功 臣 配 享"), pSideX, 0f);
        SizeRow(row, pListW, div.sizeDelta.y);
    }

    private void BuildWingsRow(float pListW, float pSideX, float pHallW)
    {
        bool twoCol = pHallW >= WideBreakpoint;
        const float colGap = 18f;
        float wingW = twoCol ? Mathf.Floor((pHallW - colGap) * 0.5f) : pHallW;

        RectTransform row = Row(_scroll.content, pListW);
        float eastH = BuildWingWell(row, pSideX, 0f, wingW,
            L("cn_temple_east_spaced", "东 庑 · 文 臣"),
            L("cn_temple_east_empty", "东 庑 虚 席"),
            _report.merits.eastCivil, true);
        float westH = BuildWingWell(row, twoCol ? pSideX + wingW + colGap : pSideX,
            twoCol ? 0f : eastH + 14f, wingW,
            L("cn_temple_west_spaced", "西 庑 · 武 将"),
            L("cn_temple_west_empty", "西 庑 虚 席"),
            _report.merits.westMilitary, false);

        SizeRow(row, pListW, twoCol ? Mathf.Max(eastH, westH) : eastH + 14f + westH);
    }

    private float BuildWingWell(Transform pParent, float pX, float pY, float pWidth,
                                string pTitle, string pEmptyLabel, List<MeritCandidate> pPeople, bool pEast)
    {
        const float pad = 12f;
        float innerW = Mathf.Max(120f, pWidth - pad * 2f);
        RectTransform well = MakeRecessWell(pParent, pEast ? "cn_temple_east_well" : "cn_temple_west_well",
            pX, pY, pWidth, 100f, false);

        // 庑首标题 + 人数 + 阴刻分隔线
        MakeText(well, pTitle, 16, TextAnchor.MiddleLeft, UiPalette.SlabGold,
            pad, 10f, innerW - 60f, 24f, UiFontRole.Title);
        MakeText(well, string.Format(L("cn_temple_wing_count", "{0} 位"), pPeople.Count), 12, TextAnchor.MiddleRight,
            UiPalette.SlabInkFaint, pWidth - pad - 56f, 12f, 56f, 20f, UiFontRole.Body);
        UiKit.Hairline(well, pad, 38f, innerW, UiPalette.EdgeDark);
        UiKit.Hairline(well, pad, 39f, innerW, UiPalette.LipRecessBottom);

        float y = 48f;
        if (pPeople.Count == 0)
        {
            UiCompactRow.EmptyRow(well, innerW, pEmptyLabel, pad, y, UiCompactRow.DefaultHeight);
            y += UiCompactRow.DefaultHeight + pad;
        }
        else
        {
            for (int i = 0; i < pPeople.Count; i++)
            {
                MeritCandidate person = pPeople[i];
                string seal = person.decreed
                    ? L("cn_temple_seal_decree", "敕")
                    : (pEast ? L("cn_temple_seal_civil", "文") : L("cn_temple_seal_martial", "武"));
                UiCompactRow.SealStyle style = pEast ? UiCompactRow.SealStyle.Civil : UiCompactRow.SealStyle.Martial;
                string name = DisplayName(person.actorName, person.actorId);
                string meta = MeritMetaText(person);
                // 东庑只书文治（彻底删战绩失载），西庑只书武功（绝不提太守 0 年）
                string desc = pEast ? CivilDeedsLine(person) : MilitaryDeedsLine(person);

                UiCompactRow.Create(well, innerW, seal, style, name, meta, desc, i % 2 == 1,
                    delegate { OpenPerson(person); }, pad, y, UiCompactRow.DefaultHeight, name, desc);
                y += UiCompactRow.DefaultHeight + (i + 1 < pPeople.Count ? RowGap : pad);
            }
        }

        UiKit.TopLeft(well, pX, pY, pWidth, y);
        return y;
    }

    // ---------------------------------------------------------------- 殿外别录（默认折叠）

    private void BuildAppendixBox(float pListW, float pSideX, float pHallW)
    {
        const float pad = 12f;
        const float headH = 38f;
        float innerW = Mathf.Max(120f, pHallW - pad * 2f);

        RectTransform row = Row(_scroll.content, pListW);
        RectTransform box = MakeRecessWell(row, "cn_temple_appendix", pSideX, 0f, pHallW, headH, false);

        GameObject headGo = new GameObject("cn_appendix_head", typeof(RectTransform), typeof(Image), typeof(Button));
        headGo.transform.SetParent(box, false);
        UiKit.TopLeft(headGo.transform as RectTransform, 1f, 1f, pHallW - 2f, headH - 2f);
        Image headBg = headGo.GetComponent<Image>();
        headBg.color = UiPalette.Transparent;
        Button headBtn = headGo.GetComponent<Button>();
        headBtn.targetGraphic = headBg;
        headBtn.colors = UiPalette.StoneTint();
        headBtn.onClick.AddListener(delegate
        {
            _appendixOpen = !_appendixOpen;
            Render(false);
        });

        string title = (_appendixOpen ? "▾ " : "▸ ")
            + string.Format(L("cn_temple_appendix_head", "殿外别录 · 未立庙号先君（{0} 位）"), _report.hall.unenshrined.Count);
        MakeText(headGo.transform, title, 13, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
            pad, 8f, innerW - 72f, 20f, UiFontRole.Body);
        MakeText(headGo.transform, _appendixOpen ? L("cn_temple_collapse", "收起 ▴") : L("cn_temple_expand", "展开 ▾"),
            12, TextAnchor.MiddleRight, UiPalette.SlabInkFaint, pHallW - pad - 70f, 8f, 66f, 20f, UiFontRole.Body);

        float totalH = headH;
        if (_appendixOpen)
        {
            UiKit.Hairline(box, pad, headH, innerW, UiPalette.EdgeDark);
            UiKit.Hairline(box, pad, headH + 1f, innerW, UiPalette.LipRecessBottom);
            float y = headH + 10f;
            for (int i = 0; i < _report.hall.unenshrined.Count; i++)
            {
                TempleTablet tablet = _report.hall.unenshrined[i];
                string name = DisplayName(tablet.actorName, tablet.actorId);
                string meta = TabletYears(tablet);
                string desc = Absence(tablet.absenceReason);
                UiCompactRow.Create(box, innerW, L("cn_temple_seal_appendix", "附"), UiCompactRow.SealStyle.Neutral,
                    name, meta, desc, i % 2 == 1, delegate { OpenTablet(tablet); },
                    pad, y, UiCompactRow.DefaultHeight, name, meta + "\n" + desc);
                y += UiCompactRow.DefaultHeight + (i + 1 < _report.hall.unenshrined.Count ? RowGap : pad);
            }
            totalH = y;
        }

        UiKit.TopLeft(box, pSideX, 0f, pHallW, totalH);
        SizeRow(row, pListW, totalH);
    }

    // ---------------------------------------------------------------- 敕定候选区（仅敕定开启时显现）

    private void BuildCandidatesBox(float pListW, float pSideX, float pHallW)
    {
        const float pad = 12f;
        float innerW = Mathf.Max(120f, pHallW - pad * 2f);
        RectTransform row = Row(_scroll.content, pListW);
        RectTransform well = MakeRecessWell(row, "cn_temple_candidates_well", pSideX, 0f, pHallW, 100f, false);

        MakeText(well, L("cn_temple_candidates", "本朝有据候选 · 含未达自动门槛者"), 14, TextAnchor.MiddleLeft,
            UiPalette.SlabGold, pad, 10f, innerW - 60f, 22f, UiFontRole.Title);
        MakeText(well, string.Format(L("cn_temple_wing_count", "{0} 位"), _report.merits.candidates.Count),
            12, TextAnchor.MiddleRight, UiPalette.SlabInkFaint, pHallW - pad - 56f, 11f, 56f, 20f, UiFontRole.Body);
        UiKit.Hairline(well, pad, 36f, innerW, UiPalette.EdgeDark);
        UiKit.Hairline(well, pad, 37f, innerW, UiPalette.LipRecessBottom);

        float y = 46f;
        if (_report.merits.candidates.Count == 0)
        {
            UiCompactRow.EmptyRow(well, innerW, L("cn_temple_empty", "尚无可考人物。"), pad, y, UiCompactRow.DefaultHeight);
            y += UiCompactRow.DefaultHeight + pad;
        }
        else
        {
            for (int i = 0; i < _report.merits.candidates.Count; i++)
            {
                MeritCandidate person = _report.merits.candidates[i];
                string seal = person.decreed ? L("cn_temple_seal_decree", "敕")
                    : person.wing == MeritWing.EastCivil ? L("cn_temple_seal_civil", "文")
                    : person.wing == MeritWing.WestMilitary ? L("cn_temple_seal_martial", "武")
                    : L("cn_temple_seal_candidate", "候");
                UiCompactRow.SealStyle style = person.decreed ? UiCompactRow.SealStyle.Gold
                    : person.wing == MeritWing.EastCivil ? UiCompactRow.SealStyle.Civil
                    : person.wing == MeritWing.WestMilitary ? UiCompactRow.SealStyle.Martial
                    : UiCompactRow.SealStyle.Neutral;
                string name = DisplayName(person.actorName, person.actorId);
                string meta = MeritMetaText(person);
                string desc = CandidateDeedsLine(person);
                UiCompactRow.Create(well, innerW, seal, style, name, meta, desc, i % 2 == 1,
                    delegate { OpenPerson(person); }, pad, y, UiCompactRow.DefaultHeight, name, desc);
                y += UiCompactRow.DefaultHeight + (i + 1 < _report.merits.candidates.Count ? RowGap : pad);
            }
        }

        UiKit.TopLeft(well, pSideX, 0f, pHallW, y);
        SizeRow(row, pListW, y);
    }

    private void ChangePolity(int pDelta)
    {
        int i = _report.polities.FindIndex(p => p.index == _polityIndex) + pDelta;
        if (i < 0 || i >= _report.polities.Count) return;
        _polityIndex = _report.polities[i].index;
        _appendixOpen = false;
        CloseDetails();
        Render(true);
    }

    private void SwitchToLingyan()
    {
        long kid = _kingdomId;
        int polity = _polityIndex;
        Transform anchor = _anchor != null ? _anchor : (_window != null ? _window.transform.parent : null);
        Close();
        if (anchor != null) LingyanGalleryWindow.Open(kid, anchor, polity);
    }

    // ---------------------------------------------------------------- 文案与只读事实格式化

    private static string MeritMetaText(MeritCandidate pPerson)
    {
        KinNode node;
        if (LineageLedger.Graph != null && LineageLedger.Graph.TryGet(pPerson.actorId, out node)
            && node.deathYear > 0 && node.deathYear != KinNode.UNKNOWN_BIRTH)
        {
            string yearStr = string.Format(L("cn_temple_death_year", "卒于 {0} 年"), node.deathYear);
            return pPerson.decreed ? yearStr + " · " + L("cn_temple_decreed", "敕定") : yearStr;
        }
        return pPerson.decreed ? L("cn_temple_decreed", "敕定") : string.Empty;
    }

    /// <summary>东庑文臣铭牌只书文治累计实绩（v1.58 B/N/G/R），绝不出现战绩失载噪音。</summary>
    private static string CivilDeedsLine(MeritCandidate pPerson)
    {
        var parts = new List<string>();
        if (pPerson.civilYears > 0)
        {
            parts.Add(pPerson.cityCount > 1
                ? string.Format(L("cn_temple_civil_multi", "历治 {0} 城 · 太守实职 {1} 年"), pPerson.cityCount, pPerson.civilYears)
                : string.Format(L("cn_temple_civil_single", "太守实职 {0} 年"), pPerson.civilYears));
        }
        if (Math.Abs(pPerson.civilPopN) > 0.05)
            parts.Add(string.Format(L("cn_temple_civil_pop", "治民 {0}"), (pPerson.civilPopN >= 0 ? "+" : string.Empty) + Score(pPerson.civilPopN)));
        if (pPerson.civilMaterialG > 0.05)
            parts.Add(string.Format(L("cn_temple_civil_mat", "木石 +{0}"), Score(pPerson.civilMaterialG)));
        if (pPerson.regentCount > 0)
            parts.Add(string.Format(L("cn_temple_civil_regent", "辅政 {0} 任"), pPerson.regentCount));
        if (pPerson.decreed) parts.Add(L("cn_temple_civil_decreed", "敕准配享东庑"));
        return parts.Count > 0 ? string.Join(" · ", parts) : L("cn_temple_civil_brief", "文治入祀");
    }

    /// <summary>西庑武将铭牌只书武功累计实绩（v1.58 A/K/J/战殁），绝不提「太守 0 年」。</summary>
    private static string MilitaryDeedsLine(MeritCandidate pPerson)
    {
        var parts = new List<string>();
        if (pPerson.militarySiegeA > 0.005)
            parts.Add(string.Format(L("cn_temple_mil_siege", "攻城 {0} 功"), Score(pPerson.militarySiegeA)));
        if (pPerson.strictKillsK > 0)
            parts.Add(string.Format(L("cn_temple_mil_strict_kills", "斩敌军 {0}"), pPerson.strictKillsK));
        if (pPerson.strictCaptainsJ > 0)
            parts.Add(string.Format(L("cn_temple_mil_strict_cap", "斩敌都尉 {0}"), pPerson.strictCaptainsJ));
        if (pPerson.fallenInBattle)
            parts.Add(L("cn_temple_mil_fallen", "战殁沙场"));
        if (pPerson.kingsSlain > 0 && parts.Count < 3)
            parts.Add(string.Format(L("cn_temple_mil_kings", "斩敌王 {0}"), pPerson.kingsSlain));
        if (pPerson.decreed && parts.Count == 0)
            parts.Add(L("cn_temple_mil_decreed", "敕准配享西庑"));
        return parts.Count > 0 ? string.Join(" · ", parts) : L("cn_temple_mil_seeded", "统军征战");
    }

    /// <summary>敕定候选单行摘要：只列确有事实的一侧，不拼零年太守或失载噪音。</summary>
    private static string CandidateDeedsLine(MeritCandidate pPerson)
    {
        var parts = new List<string>();
        if (pPerson.civilCoverage != MeritCoverage.None)
            parts.Add(CivilDeedsLine(pPerson));
        if (pPerson.militaryCoverage != MeritCoverage.None)
            parts.Add(MilitaryDeedsLine(pPerson));
        if (parts.Count == 0)
            parts.Add(pPerson.decreed ? L("cn_temple_decreed", "敕定") : L("cn_temple_below_threshold", "现有事实未达自动入庑门槛。"));
        return string.Join(" · ", parts);
    }

    private static string TabletYears(TempleTablet tablet)
    {
        var years = new List<string>();
        foreach (TempleReignFact r in tablet.reigns) years.Add(Year(r.startYear) + "—" + Year(r.endYear));
        return string.Join(" / ", years);
    }
    private static string Year(int year) { return year > 0 ? year.ToString() : L("cn_temple_year_unknown", "年失载"); }
    private static string DisplayName(string name, long id)
    { return string.IsNullOrEmpty(name) ? L("cn_temple_person_unknown", "姓名失载") + " #" + id : name; }
    private static bool CanWrite() { return LineageLedger.WorldReady && !LineageLedger.ReadOnly; }
    private static string L(string key, string fallback) { return UiKit.Localize(key, fallback); }

    // ---------------------------------------------------------------- 布局与原语助手

    private static RectTransform Container(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.transform as RectTransform;
    }

    private static RectTransform MakeRecessWell(Transform parent, string name, float x, float y, float w, float h, bool deep)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rect = go.transform as RectTransform;
        UiKit.TopLeft(rect, x, y, w, h);
        Image img = go.GetComponent<Image>();
        img.sprite = UiChrome.RecessWell(deep);
        img.type = Image.Type.Sliced;
        img.color = Color.white;
        img.raycastTarget = false;
        return rect;
    }

    private static RectTransform Row(Transform parent, float width)
    {
        RectTransform row = Container(parent, "cn_temple_row");
        row.gameObject.AddComponent<LayoutElement>();
        SizeRow(row, width, 1f);
        return row;
    }

    private static void SizeRow(RectTransform row, float width, float height)
    {
        UiKit.TopLeft(row, 0f, 0f, width, height);
        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.preferredWidth = width;
        layout.preferredHeight = layout.minHeight = height;
    }

    private static UnityEngine.UI.Text MakeText(Transform parent, string value, int size, TextAnchor anchor,
                                                Color color, float x, float y, float w, float h, UiFontRole role)
    {
        float safeH = Mathf.Max(h, Mathf.Ceil(size * 1.42f));
        UnityEngine.UI.Text text = UiKit.TextAt(parent, value ?? string.Empty, size, anchor, color,
            x, y, w, safeH, role);
        text.supportRichText = false;
        text.raycastTarget = false;
        return text;
    }

    private static void PlainText(Transform parent)
    {
        if (parent == null) return;
        foreach (UnityEngine.UI.Text text in parent.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            text.supportRichText = false;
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
