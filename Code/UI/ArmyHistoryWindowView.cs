using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>军志入口、军窗统计、现役兵员名册与军团悬停提示的原版窗口集成。</summary>
internal static class ArmyHistoryWindowView
{
    private const string HistoryTab = "cn_army_history_tab";
    private const string RosterTab = "cn_army_roster_tab";
    internal const string OfficerLoyaltyLabel = "cn_army_history_officer_loyalty";
    internal const float OfficerLoyaltyRefreshSeconds = 1f;

    private const float HeaderTopGap = 4f;
    private const float HeaderBottomGap = 4f;
    private const float RosterSubBarHeight = 18f;
    private const float RosterBadgeHeight = 13f;
    private const float FallbackHeaderHeight = 22f;

    internal enum RosterSortMode { Default = 0, Veteran = 1, Kills = 2 }

    private static MethodInfo _showStatRow;
    private static MethodInfo _refillTabs;
    private static MethodInfo _unitShow;
    private static FieldInfo _peopleTemplate;

    private static readonly HashSet<string> WarnedOnce = new HashSet<string>();

    internal static void EnsureArmyTabs(ArmyWindow window)
    {
        ScrollWindow owner = window.GetComponentInParent<ScrollWindow>();
        if (owner?.tabs == null || owner.transform_viewport == null) return;

        if (LineageTabKit.FindTab(owner.tabs, RosterTab) == null)
        {
            WindowMetaTab roster = CreateSidebarButton(owner.tabs, RosterTab, "ui/Icons/iconCaptain");
            if (roster != null)
            {
                RectTransform viewport = owner.transform_viewport;
                var root = new GameObject(RosterTab + "_page", typeof(RectTransform), typeof(LayoutElement));
                root.transform.SetParent(viewport, false);
                UiKit.TopLeft((RectTransform)root.transform, 0f, 0f, 0f, 0f);
                root.GetComponent<LayoutElement>().ignoreLayout = true;
                ArmyRosterPageHook hook = root.AddComponent<ArmyRosterPageHook>();
                hook.Bind(window, owner, viewport);
                root.SetActive(false);
                roster.tab_elements.Add(root.transform);
                roster.tab_action.AddListener(current =>
                {
                    owner.tabs.showTab(current);
                    hook.Refresh(true);
                });
                RefillTabs(owner.tabs);
            }
        }

        if (LineageTabKit.FindTab(owner.tabs, HistoryTab) == null)
        {
            WindowMetaTab history = CreateSidebarButton(owner.tabs, HistoryTab, "ui/Icons/iconBooks");
            if (history != null)
                history.tab_action.AddListener(_ => ArmyHistoryWindow.Open(window.getMetaObject(), owner.transform));
        }
    }

    internal static WindowMetaTab CreateSidebarButton(WindowMetaTabButtonsContainer tabs, string id, string icon,
        string titleKey = null, string descriptionKey = null)
    {
        WindowMetaTab tab = EnsureSidebarButton(tabs, id);
        if (tab == null) return null;
        tab.tab_action = new WindowMetaTabEvent();
        LineageTabKit.ApplyIcon(tab.gameObject, icon, "ui/Icons/iconArmy");
        LineageTabKit.ConfigureTooltip(tab, titleKey ?? id + "_name", descriptionKey ?? id + "_desc");
        RevealTab(tab);
        return tab;
    }

    /// <summary>
    /// 原版军窗和王国窗的 space 是没有 WindowMetaTab 的网格占位。用有效页签接替该位置，
    /// 保持兄弟节点次序和网格排版，且不改动原版页签的内容和监听器。
    /// </summary>
    private static WindowMetaTab EnsureSidebarButton(WindowMetaTabButtonsContainer tabs, string id)
    {
        WindowMetaTab existing = LineageTabKit.FindTab(tabs, id);
        if (existing != null) return existing;

        Transform sidebar = tabs.transform;
        Transform slot = null;
        foreach (Transform child in sidebar)
        {
            if (child.gameObject.activeSelf && child.name.StartsWith("space", StringComparison.OrdinalIgnoreCase) &&
                child.GetComponent<WindowMetaTab>() == null)
            {
                slot = child;
                break;
            }
        }

        WindowMetaTab template = LineageTabKit.FindTab(tabs, "Info");
        if (slot == null || template == null)
        {
            WarnOnce(id, "左栏页签找不到原版占位或模板：" + id);
            return null;
        }

        tabs.init();
        WindowMetaTab tab = LineageTabKit.CloneTab(template, tabs, id, "左栏页签建立失败：");
        if (tab == null) return null;
        tab.tab_elements.Clear();
        tab.transform.SetSiblingIndex(slot.GetSiblingIndex());
        slot.gameObject.SetActive(false);
        LayoutRebuilder.MarkLayoutForRebuild((RectTransform)sidebar);
        return tab;
    }

    // ------------------------------------------------------------ 兵员名册内页

    internal static bool DrawRoster(Transform root, RectTransform viewport, ScrollWindow owner,
        Army army, RosterSortMode sortMode, Action<RosterSortMode> onSortChanged)
    {
        float width = viewport.rect.width;
        if (width <= 1f) return false;
        UiKit.Clear(root);

        Actor captain = army?.data == null ? null : army.getCaptain();
        List<Actor> rawMembers = army?.data == null
            ? new List<Actor>()
            : ArmyHistoryService.ActiveMembers(army).ToList();

        var veterans = new Dictionary<long, VeteranProgress>(rawMembers.Count);
        int[] tierCounts = new int[4];
        foreach (Actor actor in rawMembers)
        {
            VeteranProgress prog = LineageLedger.ReadVeteran(actor.data.id);
            veterans[actor.data.id] = prog;
            if (prog.ServiceYears >= 0 || prog.Tier > 0)
                tierCounts[Mathf.Clamp(prog.Tier, 0, 3)]++;
        }

        Actor[] members = SortRosterMembers(rawMembers, captain, veterans, sortMode);

        RectTransform header = UiNativeListHeader.Build(root, width, RosterTab + "_name", L(RosterTab + "_name"),
            "ui/Icons/iconCaptain", UiPalette.DetailSize, out Text counter, out float headerHeight);
        if (header != null) UiKit.TopLeft(header, 0f, HeaderTopGap, width, headerHeight);
        else headerHeight = FallbackHeaderHeight;
        if (counter != null) counter.text = Format("cn_army_roster_total", members.Length);

        float subBarY = HeaderTopGap + headerHeight + 3f;
        BuildRosterSubBar(root, width, subBarY, tierCounts, sortMode, onSortChanged);

        float reserve = subBarY + RosterSubBarHeight + HeaderBottomGap;
        float listHeight = Mathf.Max(80f, viewport.rect.height - reserve);
        ClanScrollList list = ClanScrollList.Create(root, viewport, width, reserve, 2f, RosterTab + "_list");
        UiKit.TopLeft((RectTransform)list.transform, 0f, reserve, width, listHeight);
        if (members.Length == 0)
        {
            UiCompactRow.EmptyRow(list.content, list.ListWidth - 4f, L("cn_army_roster_empty"));
            UiKit.ApplyFont(root);
            return true;
        }

        var people = owner.GetComponentInChildren<InterestingPeopleElement>(true);
        _peopleTemplate ??= AccessTools.Field(typeof(InterestingPeopleElement), "_element");
        _unitShow ??= AccessTools.Method(typeof(PrefabUnitElement), "show", new[] { typeof(Actor) });
        var template = people == null ? null : _peopleTemplate?.GetValue(people) as PrefabUnitElement;
        if (template == null || _unitShow == null)
        {
            WarnOnce("army-roster-template", "兵员名册无法读取原版人员列表的模板");
            UiCompactRow.EmptyRow(list.content, list.ListWidth - 4f, L("cn_army_roster_unavailable"));
            UiKit.ApplyFont(root);
            return true;
        }

        float rowWidth = list.ListWidth - 4f;
        foreach (Actor actor in members)
        {
            bool isCaptain = actor == captain && MilitaryOfficerService.IsCurrent(actor);
            veterans.TryGetValue(actor.data.id, out VeteranProgress prog);
            bool hasVeteran = prog.ServiceYears >= 0 || prog.Tier > 0;
            float extraH = (isCaptain || hasVeteran) ? RosterBadgeHeight : 0f;

            PrefabUnitElement row = CreateNativeRow(template, list.content, rowWidth, extraH, out RectTransform slot, out float nativeH);
            _unitShow.Invoke(row, new object[] { actor });
            if (extraH > 0f)
                AttachRosterBadgeStrip(slot, rowWidth, nativeH, extraH, isCaptain, actor, prog);
        }

        UiKit.ApplyFont(root);
        list.ResetToTop();
        return true;
    }

    private static Actor[] SortRosterMembers(List<Actor> members, Actor captain,
        Dictionary<long, VeteranProgress> veterans, RosterSortMode sortMode)
    {
        switch (sortMode)
        {
            case RosterSortMode.Veteran:
                return members
                    .OrderByDescending(a => veterans.TryGetValue(a.data.id, out var p) ? p.Tier : -1)
                    .ThenByDescending(a => veterans.TryGetValue(a.data.id, out var p) ? p.ServiceYears : -1)
                    .ThenByDescending(a => a == captain)
                    .ThenBy(a => a.getID())
                    .ToArray();
            case RosterSortMode.Kills:
                return members
                    .OrderByDescending(a => a.data.kills)
                    .ThenByDescending(a => a == captain)
                    .ThenBy(a => a.getID())
                    .ToArray();
            default:
                return members
                    .OrderByDescending(a => a == captain)
                    .ThenByDescending(a => veterans.TryGetValue(a.data.id, out var p) ? p.Tier : -1)
                    .ThenBy(a => a.getID())
                    .ToArray();
        }
    }

    private static void BuildRosterSubBar(Transform root, float width, float y, int[] tierCounts,
        RosterSortMode currentSort, Action<RosterSortMode> onSortChanged)
    {
        var barGo = new GameObject("cn_army_roster_subbar", typeof(RectTransform), typeof(Image));
        barGo.transform.SetParent(root, false);
        var bar = (RectTransform)barGo.transform;
        UiKit.TopLeft(bar, 0f, y, width, RosterSubBarHeight);
        Image bg = barGo.GetComponent<Image>();
        bg.color = UiPalette.Lacquer;
        bg.raycastTarget = false;
        UiKit.Hairline(bar, 0f, RosterSubBarHeight - 1f, width, UiPalette.RuleDim);

        // 右侧三枚紧凑排序钮（默认 / 历练 / 击杀）
        var specs = new[]
        {
            (Mode: RosterSortMode.Default, Label: L("cn_army_roster_sort_default")),
            (Mode: RosterSortMode.Veteran, Label: L("cn_army_roster_sort_veteran")),
            (Mode: RosterSortMode.Kills, Label: L("cn_army_roster_sort_kills"))
        };

        const float btnGap = 2f;
        const float btnH = 14f;
        float rightCursor = width - 3f;
        for (int i = specs.Length - 1; i >= 0; i--)
        {
            RosterSortMode captured = specs[i].Mode;
            string label = specs[i].Label;
            bool active = captured == currentSort;
            float btnW = Mathf.Clamp(UiTextFit.Estimate(label, UiPalette.NoteSize) + 10f, 24f, 44f);
            rightCursor -= btnW;

            var btnGo = new GameObject("cn_roster_sort_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(bar, false);
            UiKit.TopLeft((RectTransform)btnGo.transform, rightCursor, 2f, btnW, btnH);
            Image btnImg = btnGo.GetComponent<Image>();
            btnImg.color = active ? UiPalette.LacquerRaised : UiPalette.TabIdle;
            Button btn = btnGo.GetComponent<Button>();
            btn.targetGraphic = btnImg;
            btn.transition = Selectable.Transition.ColorTint;
            btn.colors = UiPalette.TabTint();
            btn.onClick.AddListener(() => onSortChanged?.Invoke(captured));
            if (active) UiKit.Hairline(btnGo.transform, 0f, btnH - 1f, btnW, UiPalette.Gold);

            Text txt = UiKit.TextAt(btnGo.transform, label, UiPalette.NoteSize, TextAnchor.MiddleCenter,
                active ? UiPalette.Gold : UiPalette.Muted, 1f, 1f, btnW - 2f, 11f, UiFontRole.Body);
            txt.supportRichText = false;
            txt.raycastTarget = false;
            rightCursor -= btnGap;
        }

        // 左侧现役梯队计数
        float leftW = Mathf.Max(40f, rightCursor - 6f);
        string summary = Format("cn_army_roster_summary_line",
            tierCounts[3], tierCounts[2], tierCounts[1], tierCounts[0]);
        Text summaryText = UiKit.TextAt(bar, UiTextFit.Truncate(summary, leftW, UiPalette.NoteSize),
            UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Muted,
            4f, 2f, leftW, 13f, UiFontRole.Body);
        summaryText.supportRichText = false;
        summaryText.raycastTarget = false;
    }

    private static void AttachRosterBadgeStrip(RectTransform slot, float width, float y, float height,
        bool isCaptain, Actor actor, VeteranProgress prog)
    {
        var stripGo = new GameObject("cn_roster_badge_strip", typeof(RectTransform), typeof(Image));
        stripGo.transform.SetParent(slot, false);
        var strip = (RectTransform)stripGo.transform;
        UiKit.TopLeft(strip, 0f, y, width, height);
        Image bg = stripGo.GetComponent<Image>();
        bg.color = isCaptain ? UiPalette.SlabButtonGold : UiPalette.Lacquer;
        bg.raycastTarget = false;
        UiKit.Hairline(strip, 0f, 0f, width, isCaptain ? UiPalette.Bronze : UiPalette.RuleDim);

        float cursorX = 5f;
        if (isCaptain)
        {
            string capLabel = "【" + UiKit.Localize(MilitaryOfficerTitle.LocaleKey(actor),
                MilitaryOfficerTitle.Fallback(actor)) + "】";
            float capW = Mathf.Clamp(UiTextFit.Estimate(capLabel, UiPalette.NoteSize) + 6f, 28f, width * 0.45f);
            Text capText = UiKit.TextAt(strip, capLabel, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                UiPalette.SlabGold, cursorX, 1f, capW, 11f, UiFontRole.Title);
            capText.supportRichText = false;
            capText.raycastTarget = false;
            cursorX += capW + 3f;
        }

        if (prog.ServiceYears >= 0 || prog.Tier > 0)
        {
            string tierName = VeteranTierName(prog.Tier);
            string vetLabel = prog.ServiceYears > 0
                ? Format("cn_army_roster_experience", tierName, prog.ServiceYears)
                : tierName;
            float vetW = Mathf.Max(32f, width - cursorX - 4f);
            Text vetText = UiKit.TextAt(strip, UiTextFit.Truncate(vetLabel, vetW, UiPalette.NoteSize),
                UiPalette.NoteSize, TextAnchor.MiddleLeft, VeteranTierColor(prog.Tier),
                cursorX, 1f, vetW, 11f, UiFontRole.Body);
            vetText.supportRichText = false;
            vetText.raycastTarget = false;
        }
    }

    private static string VeteranTierName(int tier)
    {
        switch (Mathf.Clamp(tier, 0, 3))
        {
            case 3: return L("cn_army_roster_tier_3");
            case 2: return L("cn_army_roster_tier_2");
            case 1: return L("cn_army_roster_tier_1");
            default: return L("cn_army_roster_tier_0");
        }
    }

    private static Color VeteranTierColor(int tier)
    {
        switch (Mathf.Clamp(tier, 0, 3))
        {
            case 3: return UiPalette.SlabGold;
            case 2: return UiPalette.CivilInk;
            case 1: return UiPalette.SlabInk;
            default: return UiPalette.SlabInkMuted;
        }
    }

    internal static T CreateNativeRow<T>(T template, Transform content, float width,
        float extraBottomHeight, out RectTransform slot, out float nativeScaledHeight) where T : Component
    {
        slot = new GameObject("cn_army_list_row", typeof(RectTransform)).GetComponent<RectTransform>();
        slot.SetParent(content, false);
        T row = UnityEngine.Object.Instantiate(template, slot, false);
        var rect = (RectTransform)row.transform;
        var native = (RectTransform)template.transform;
        float naturalWidth = native.rect.width > 1f ? native.rect.width : LayoutUtility.GetPreferredWidth(rect);
        float naturalHeight = Mathf.Max(native.rect.height, LayoutUtility.GetPreferredHeight(rect));
        float scale = width / Mathf.Max(1f, naturalWidth);
        nativeScaledHeight = Mathf.Max(1f, naturalHeight) * scale;
        UiKit.TopLeft(slot, 0f, 0f, width, nativeScaledHeight + extraBottomHeight);
        UiKit.TopLeft(rect, 0f, 0f, Mathf.Max(1f, naturalWidth), Mathf.Max(1f, naturalHeight));
        rect.localScale = new Vector3(scale, scale, 1f);
        ContentSizeFitter fitter = row.GetComponent<ContentSizeFitter>();
        if (fitter != null) fitter.enabled = false;
        // The nested list handles gestures, while native buttons still handle clicks.
        foreach (ScrollableButton scrollButton in row.GetComponentsInChildren<ScrollableButton>(true))
            scrollButton.enabled = false;
        row.gameObject.SetActive(true);
        return row;
    }

    // ------------------------------------------------------------ 原版窗口统计行与 Tooltip 集成

    internal static void AddKingdomEntry(KingdomWindow window)
    {
        Kingdom kingdom = window.getMetaObject();
        if (kingdom?.data == null || kingdom.isRekt()) return;
        int count = KingdomArmyList.CountKingdomArmies(kingdom);
        string valueText = count > 0
            ? Format("cn_kingdom_armies_open_count", count)
            : L("cn_kingdom_armies_zero");
        KeyValueField row = AddStat(window, KingdomArmyList.TabId + "_name", valueText, "iconArmyList");
        if (row == null) return;
        row.setMetaForTooltip(MetaType.None, -1L, "tip", () => new TooltipData
        {
            tip_name = L(KingdomArmyList.TabId + "_name"),
            tip_description = L(KingdomArmyList.TabId + "_desc")
        });
        row.on_click_value = () => KingdomArmyList.Open(window);
    }

    internal static void AddArmyStats(ArmyWindow window)
    {
        Army army = window.getMetaObject();
        if (army?.data == null || !army.isAlive()) return;

        AddStat(window, "cn_army_stats_strength", ArmyHistoryService.ActiveMembers(army).Count(), "iconArmy");
        AddStat(window, "cn_army_stats_melee", army.countMelee(), "iconDamage");
        AddStat(window, "cn_army_stats_ranged", army.countRange(), "iconAttackRate");

        string commandText = FormatCommandTier(army, out string commandTooltip);
        KeyValueField commandRow = AddStat(window, "cn_army_history_command", commandText, "iconArmyList");
        if (commandRow != null && !string.IsNullOrEmpty(commandTooltip))
        {
            commandRow.setMetaForTooltip(MetaType.None, -1L, "tip", () => new TooltipData
            {
                tip_name = L("cn_army_history_command") + " · " + commandText,
                tip_description = commandTooltip
            });
        }
        int sovereignTier = MilitaryCommandService.GetArmySovereignTier(army);
        if (sovereignTier > 0)
        {
            string tierText = Format("cn_army_command_tier", sovereignTier);
            KeyValueField sovereignRow = AddStat(window, "cn_sovereign_command", tierText, "iconArmyList");
            sovereignRow?.setMetaForTooltip(MetaType.None, -1L, "tip", () => new TooltipData
            {
                tip_name = L("cn_sovereign_command") + " · " + tierText,
                tip_description = MilitaryCommandStatusView.SovereignDescription(sovereignTier)
            });
        }

        AddOfficerLoyaltyStat(window, army);

        ArmyHistoryView history = ArmyHistoryService.Read(army, includeSieges: false);
        string historyVal = history.wars.Count > 0
            ? Format("cn_army_stats_history_summary", history.wars.Count)
            : L("cn_army_history_open");
        KeyValueField historyRow = AddStat(window, HistoryTab + "_name", historyVal, "iconBooks");
        if (historyRow != null)
        {
            historyRow.setMetaForTooltip(MetaType.None, -1L, "tip", () => new TooltipData
            {
                tip_name = L(HistoryTab + "_name"),
                tip_description = L(HistoryTab + "_desc")
            });
            historyRow.on_click_value = () => ArmyHistoryWindow.Open(army, window.transform);
        }
    }

    /// <summary>原版军团悬停提示中追加军令、都尉忠心及军功摘要。</summary>
    internal static void AppendArmyTooltip(Tooltip tooltip, Army army)
    {
        if (tooltip == null || army?.data == null || !army.isAlive()) return;
        tooltip.addLineBreak();

        string cmdLabel = FormatCommandTier(army, out _, out int cmdTier);
        tooltip.addLineText("cn_army_tip_command", cmdLabel,
            cmdTier > 0 ? UiPalette.GoldHex : null, false, true, 21);
        int sovereignTier = MilitaryCommandService.GetArmySovereignTier(army);
        if (sovereignTier > 0)
            tooltip.addLineText("cn_sovereign_command", Format("cn_army_command_tier", sovereignTier),
                UiPalette.GoldHex, false, true, 21);
        LocalOfficeLoyaltyBreakdown? loyalty = LocalOfficeLoyaltyService.Read(army);
        if (loyalty.HasValue)
            tooltip.addLineText(MilitaryOfficerTitle.LoyaltyKey(army), FormatOfficerLoyalty(loyalty), null, false, true, 21);

        ArmyHistoryView view = ArmyHistoryService.Read(army, includeSieges: true);
        string meritLabel = FormatArmyMerit(view);
        tooltip.addLineText("cn_army_tip_merit", meritLabel,
            view.anyMeritScoreKnown ? UiPalette.GoldHex : null, false, true, 21);

        if (view.wars.Count > 0)
        {
            string warSummary = view.totalSieges > 0
                ? Format("cn_army_tip_wars_siege_fmt", view.wars.Count, view.warWins, view.warLosses, view.totalSieges)
                : Format("cn_army_tip_wars_fmt", view.wars.Count, view.warWins, view.warLosses);
            tooltip.addLineText("cn_army_tip_wars", warSummary, null, false, true, 21);
        }
    }

    internal static string FormatOfficerLoyalty(LocalOfficeLoyaltyBreakdown? loyalty)
    {
        if (!loyalty.HasValue) return L("cn_military_officer_vacant");
        LocalOfficeLoyaltyBreakdown score = loyalty.Value;
        if (!score.Total.HasValue) return Format("cn_army_loyalty_partial", score.KnownSubtotal);
        string stance = score.Stance switch
        {
            LocalOfficeStance.Court => L("cn_army_loyalty_court"),
            LocalOfficeStance.Opposition => L("cn_army_loyalty_opposition"),
            LocalOfficeStance.Compare => L("cn_army_loyalty_compare"),
            _ => L("cn_army_loyalty_unknown")
        };
        return Format("cn_army_loyalty_summary", score.Total.Value, stance);
    }

    internal static string FormatOfficerLoyaltyDetails(LocalOfficeLoyaltyBreakdown? loyalty)
    {
        if (!loyalty.HasValue) return L("cn_military_officer_vacant");
        LocalOfficeLoyaltyBreakdown score = loyalty.Value;
        string details = string.Join("\n", LoyaltyFactors(score).Select(part => FormatLoyaltyPart(part.Label, part.Points))) +
            "\n" + L("cn_office_loyalty_actions") + "\n" + ActionFactors(score);
        return score.Known ? details :
            Format("cn_army_loyalty_partial_desc", score.KnownSubtotal) + "\n\n" + details;
    }

    internal static IEnumerable<(string Label, int? Points)> LoyaltyFactors(LocalOfficeLoyaltyBreakdown score)
    {
        yield return (L("cn_army_loyalty_base"), LocalOfficeLoyaltyBreakdown.Baseline);
        yield return (L("cn_army_loyalty_kinship"), score.Kinship);
        yield return (L("cn_army_loyalty_appointment"), score.Appointment);
        yield return (L("cn_office_loyalty_favor"), score.Favor);
        yield return (Format("cn_army_loyalty_prestige", score.ReachPercent is int reach ? reach + "%" : L("cn_army_loyalty_unknown")), score.RulerPrestige);
        yield return (L("cn_army_loyalty_ethos"), score.TraitsAndEthos);
        yield return (L("cn_office_loyalty_mood"), score.Mood);
        yield return (L("cn_office_loyalty_relations"), score.PersonalRelations);
        yield return (L("cn_office_loyalty_minor_ruler"), score.MinorRuler);
        yield return (L("cn_army_loyalty_command"), score.ConcentratedCommand);
    }

    internal static string ActionFactors(LocalOfficeLoyaltyBreakdown score) =>
        Format("cn_office_loyalty_resistance", score.Control?.ToString() ?? L("cn_army_loyalty_unknown"),
            score.Risk?.ToString("+0;-0;0") ?? L("cn_army_loyalty_unknown"));

    private static string FormatLoyaltyPart(string label, int? points)
    {
        string line = label + "  " + (points.HasValue ?
            points.Value.ToString("+0;-0;0", CultureInfo.InvariantCulture) : L("cn_army_loyalty_unknown"));
        string color = points > 0 ? UiPalette.PositiveHex : points < 0 ? UiPalette.NegativeHex : null;
        return Toolbox.coloredString(line, color);
    }

    internal static string FormatArmyMerit(ArmyHistoryView view)
    {
        if (view == null || !view.anyMeritScoreKnown) return L("cn_army_history_unknown");
        string score = view.totalMeritScore.ToString("0.#", CultureInfo.InvariantCulture);
        return view.allMeritScoresKnown ? score : Format("cn_kingdom_armies_merit_partial", score);
    }

    internal static string FormatCommandTier(Army army, out string tooltip)
    {
        return FormatCommandTier(army, out tooltip, out _);
    }

    internal static string FormatCommandTier(Army army, out string tooltip, out int tier)
    {
        tier = 0;
        tooltip = string.Empty;
        Actor captain = army?.getCaptain();
        if (captain == null)
        {
            tooltip = L("cn_army_stats_command_vacant_desc");
            return L("cn_military_officer_vacant");
        }
        // 军令档位读军团军令快照（= 都尉统军档），不读都尉身上「已结算」的增益档。
        if (captain.army != army || !MilitaryCommandService.TryGetArmyCommandTier(captain, out tier))
        {
            tooltip = L("cn_army_history_unknown");
            return L("cn_army_history_unknown");
        }
        if (tier <= 0)
        {
            tooltip = L("cn_army_stats_command_none_desc");
            return L("cn_army_command_none");
        }

        MilitaryCommandBonus bonus = MilitaryCommandCore.GetBonus(tier);
        int dmgPct = Mathf.RoundToInt(100f * bonus.Damage);
        int hpPct = Mathf.RoundToInt(100f * bonus.Health);
        int spdPct = Mathf.RoundToInt(100f * bonus.Speed);
        tooltip = spdPct > 0
            ? Format("cn_army_stats_command_desc_speed", dmgPct, hpPct, spdPct)
            : Format("cn_army_stats_command_desc", dmgPct, hpPct);
        return Format("cn_army_command_tier", tier);
    }

    /// <summary>
    /// 原版条件页签是用 toggleActive(false) 藏起来的：只把对象打开，CanvasGroup 的 alpha 仍是 0、
    /// 不可点。复用时必须连状态位一起打开。_canvas_group 是私有序列化字段，没接线的模板直接跳过。
    /// </summary>
    private static void RevealTab(WindowMetaTab tab)
    {
        if (tab == null) return;
        FieldInfo group = AccessTools.Field(typeof(WindowMetaTab), "_canvas_group");
        if (group == null || group.GetValue(tab) == null) return;
        tab.toggleActive(true);
    }

    internal static void RefillTabs(WindowMetaTabButtonsContainer tabs)
    {
        try
        {
            _refillTabs ??= typeof(WindowMetaTabButtonsContainer).GetMethod("refillTabsWithContent",
                BindingFlags.Instance | BindingFlags.NonPublic);
            _refillTabs?.Invoke(tabs, null);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("重算页签内容失败：" + e.Message);
        }
    }

    private static void WarnOnce(string key, string message)
    {
        if (WarnedOnce.Add(key)) ModClass.LogWarning(message);
    }

    // ------------------------------------------------------------ 城窗统计行

    /// <summary>
    /// 城窗补军团入口。原版 CityWindow.showMetaRows 已有 "army" 行，但被 !kingdom.isNeutral() 包住，
    /// 独立（中立）城没有入口；这里只补这一种，有主城不再加一条重复行。
    /// </summary>
    internal static void AddCityEntry(CityWindow window)
    {
        City city = window?.getMetaObject();
        if (city == null) return;
        Kingdom kingdom = city.kingdom;
        if (kingdom != null && !kingdom.isNeutral()) return;
        Army army = city.getArmy();
        if (army?.data == null || !army.isAlive()) return;
        AddStat(window, "army", army.data.name, "iconArmy", MetaType.Army, army.getID());
    }

    internal static void AddOfficerLoyaltyStat(StatsWindow window, Army army, City city = null)
    {
        AddOfficeLoyaltyStat(window, army, city, false);
    }

    internal static void AddGovernorLoyaltyStat(StatsWindow window, City city)
    {
        AddOfficeLoyaltyStat(window, null, city, true);
    }

    private static void AddOfficeLoyaltyStat(StatsWindow window, Army army, City city, bool isGovernor)
    {
        string label = isGovernor ? PersonIdentityService.GovernorLoyaltyKey(city) : MilitaryOfficerTitle.LoyaltyKey(army);
        KeyValueField row = AddStat(window, label, L("cn_army_loyalty_unknown"),
            isGovernor ? "iconLeaders" : "iconCaptain");
        if (row == null) return;
        OfficerLoyaltyStat loyalty = row.GetComponent<OfficerLoyaltyStat>();
        if (loyalty == null) loyalty = row.gameObject.AddComponent<OfficerLoyaltyStat>();
        loyalty.Bind(row, army, city, isGovernor);
    }

    private static KeyValueField AddStat(StatsWindow window, string key, object value, string icon,
        MetaType type = MetaType.None, long id = -1L)
    {
        _showStatRow ??= AccessTools.Method(typeof(StatsWindow), "showStatRow",
            new[] { typeof(string), typeof(object), typeof(MetaType), typeof(long),
                typeof(string), typeof(string), typeof(TooltipDataGetter) });
        return _showStatRow?.Invoke(window, new object[] { key, value, type, id, icon, null, null }) as KeyValueField;
    }

    private static string L(string key) => UiKit.Localize(key, key);
    private static string Format(string key, params object[] values) => string.Format(L(key), values);

    private sealed class OfficerLoyaltyStat : MonoBehaviour
    {
        private KeyValueField _row;
        private Army _army;
        private City _city;
        private LocalOfficeLoyaltyBreakdown? _loyalty;
        private bool _isGovernor;
        private float _nextRefresh;

        internal void Bind(KeyValueField row, Army army, City city, bool isGovernor)
        {
            _row = row;
            _army = army;
            _city = city;
            _isGovernor = isGovernor;
            Refresh();
            _row.setMetaForTooltip(MetaType.None, -1L, "tip", ReadTip);
            _row.on_click_value = _row.on_hover_value;
        }

        private void LateUpdate()
        {
            if ((_army != null || _city != null) && Time.unscaledTime >= _nextRefresh) Refresh();
        }

        private void Refresh()
        {
            _nextRefresh = Time.unscaledTime + OfficerLoyaltyRefreshSeconds;
            if (!_isGovernor && _city != null) _army = _city.army;
            _row.name_text.text = _isGovernor ? L(PersonIdentityService.GovernorLoyaltyKey(_city)) :
                UiKit.Localize(MilitaryOfficerTitle.LoyaltyKey(_army), MilitaryOfficerTitle.LoyaltyFallback(_army));
            _loyalty = _isGovernor ? LocalOfficeLoyaltyService.Read(_city) : LocalOfficeLoyaltyService.Read(_army);
            string summary = !_isGovernor && _city != null && _army == null
                ? L("cn_military_officer_no_army") : FormatOfficerLoyalty(_loyalty);
            if (_row.value.text != summary) _row.value.text = summary;
        }

        private TooltipData ReadTip()
        {
            Refresh();
            return new TooltipData
            {
                tip_name = _row.name_text.text + " · " + _row.value.text,
                tip_description = !_isGovernor && _city != null && _army == null
                    ? L("cn_military_officer_no_army") : FormatOfficerLoyaltyDetails(_loyalty)
            };
        }

        private void OnDisable()
        {
            _army = null;
            _city = null;
            _loyalty = null;
        }
    }

    /// <summary>保持兵员名册在首帧布局完成或同窗切换军团时即时刷新。</summary>
    private sealed class ArmyRosterPageHook : MonoBehaviour
    {
        private ArmyWindow _window;
        private ScrollWindow _owner;
        private RectTransform _viewport;
        private Army _lastArmy;
        private RosterSortMode _sortMode = RosterSortMode.Default;
        private bool _pendingDraw;

        internal void Bind(ArmyWindow window, ScrollWindow owner, RectTransform viewport)
        {
            _window = window;
            _owner = owner;
            _viewport = viewport;
        }

        internal void Refresh(bool force)
        {
            if (_window == null || _owner == null || _viewport == null) return;
            Army current = _window.getMetaObject();
            if (!force && current == _lastArmy && !_pendingDraw) return;
            _lastArmy = current;
            _pendingDraw = !DrawRoster(transform, _viewport, _owner, current, _sortMode, OnSortSelected);
        }

        private void OnSortSelected(RosterSortMode mode)
        {
            if (_sortMode == mode) return;
            _sortMode = mode;
            Refresh(true);
        }

        private void OnEnable()
        {
            Refresh(true);
        }

        private void Update()
        {
            if (_window == null || !gameObject.activeInHierarchy) return;
            Army current = _window.getMetaObject();
            if (_pendingDraw || current != _lastArmy)
                Refresh(true);
        }
    }
}
