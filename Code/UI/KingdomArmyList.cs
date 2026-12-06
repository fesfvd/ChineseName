using System;
using System.Collections.Generic;
using System.Linq;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal static class KingdomArmyList
{
    internal const string TabId = "cn_kingdom_armies_tab";
    internal const string WindowId = "cn_kingdom_armies";
    internal const string NativeWindowId = "list_armies";

    internal static void Ensure(KingdomWindow window)
    {
        ScrollWindow owner = window.GetComponentInParent<ScrollWindow>();
        if (owner?.tabs == null || LineageTabKit.FindTab(owner.tabs, TabId) != null) return;
        WindowMetaTab tab = ArmyHistoryWindowView.CreateSidebarButton(owner.tabs, TabId, "ui/Icons/iconArmy");
        if (tab != null) tab.tab_action.AddListener(_ => Open(window));
    }

    internal static int CountKingdomArmies(Kingdom kingdom)
    {
        if (kingdom?.data == null || kingdom.isRekt() || World.world?.armies == null) return 0;
        int count = 0;
        foreach (Army army in World.world.armies)
        {
            if (army?.data != null && army.isAlive() &&
                (army.getCity()?.kingdom ?? army.getKingdom()) == kingdom)
                count++;
        }
        return count;
    }

    internal static void Open(KingdomWindow window)
    {
        Kingdom kingdom = window.getMetaObject();
        if (kingdom?.data == null || kingdom.isRekt() || ScrollWindow.isAnimationActive()) return;
        RegisterWindow();
        SelectedMetas.selected_kingdom = kingdom;
        if (!ScrollWindow.windowLoaded(WindowId))
        {
            ScrollWindow prefab = Resources.Load<ScrollWindow>("windows/" + NativeWindowId);
            if (prefab == null) return;
            string nativeId = prefab.screen_id;
            try
            {
                // Awake reads screen_id before checkWindowExist assigns the registered ID.
                prefab.screen_id = WindowId;
                ScrollWindow.get(WindowId);
            }
            finally
            {
                prefab.screen_id = nativeId;
            }
        }
        ScrollWindow.showWindow(WindowId);
    }

    private static void RegisterWindow()
    {
        if (AssetManager.window_library.has(WindowId)) return;
        WindowAsset asset = AssetManager.window_library.clone(WindowId, NativeWindowId);
        asset.preload = false;
        asset.is_testable = false;
        asset.related_parent_window = NativeWindowId;
        // Native window history can then restore the kingdom when returning from an army.
        asset.meta_type_asset = AssetManager.meta_type_library.getAsset(MetaType.Kingdom);

        ListWindowAsset list = AssetManager.list_window_library.getByMetaType(MetaType.Army);
        ListComponentSetter createNative = list.set_list_component;
        list.set_list_component = parent =>
        {
            ScrollWindow owner = parent.GetComponentInParent<ScrollWindow>(true);
            if (owner?.screen_id == WindowId)
            {
                Text titleText = null;
                foreach (LocalizedText label in owner.GetComponentsInChildren<LocalizedText>(true))
                {
                    if (label.key == "tab_all_armies")
                    {
                        label.setKeyAndUpdate("cn_kingdom_armies_tab_name");
                        titleText = label.GetComponent<Text>();
                        label.enabled = false;
                    }
                }
                KingdomArmyListComponent comp = parent.gameObject.AddComponent<KingdomArmyListComponent>();
                comp.BindTitle(titleText);
                return comp;
            }
            return createNative(parent);
        };
    }
}

internal sealed class KingdomArmyListComponent : ArmyListComponent
{
    private const string MeritSort = "cn_kingdom_armies_merit";
    private readonly Dictionary<Army, double?> _meritScores = new Dictionary<Army, double?>();
    private Text _titleText;

    public override bool change_asset_sort_order => false;

    internal void BindTitle(Text titleText) => _titleText = titleText;

    public override IEnumerable<Army> getObjectsList()
    {
        Kingdom kingdom = SelectedMetas.selected_kingdom;
        if (kingdom?.data == null || kingdom.isRekt()) return Enumerable.Empty<Army>();
        return base.getObjectsList().Where(army => army?.data != null && army.isAlive() &&
            (army.getCity()?.kingdom ?? army.getKingdom()) == kingdom);
    }

    public override void setupSortingTabs()
    {
        base.setupSortingTabs();
        sorting_tab.switchButton("sort_by_kingdom", false);
        sorting_tab.tryAddButton("ui/Icons/iconWarfare", MeritSort, show, () => current_sort = CompareMerit);
    }

    public override void show()
    {
        _meritScores.Clear();
        UpdateHeaderTitle();
        base.show();
    }

    private void UpdateHeaderTitle()
    {
        if (_titleText == null) return;
        Kingdom kingdom = SelectedMetas.selected_kingdom;
        string baseTitle = UiKit.Localize("cn_kingdom_armies_tab_name", "本国军队");
        if (kingdom?.data != null && !kingdom.isRekt() && !string.IsNullOrEmpty(kingdom.name))
            _titleText.text = string.Format(UiKit.Localize("cn_kingdom_armies_title_fmt", "{0} · 本国军队"), kingdom.name);
        else
            _titleText.text = baseTitle;
    }

    private int CompareMerit(Army left, Army right)
    {
        double? first = Merit(left), second = Merit(right);
        if (first.HasValue != second.HasValue)
        {
            int knownFirst = second.HasValue.CompareTo(first.HasValue);
            // The native list reverses the final result when the arrow points down.
            return sorting_tab.getCurrentButton()?.getState() == SortButtonState.Down ? -knownFirst : knownFirst;
        }
        int byPoints = Nullable.Compare(second, first);
        return byPoints != 0 ? byPoints : left.getID().CompareTo(right.getID());
    }

    private double? Merit(Army army)
    {
        if (_meritScores.TryGetValue(army, out double? score)) return score;
        ArmyHistoryView history = ArmyHistoryService.Read(army, includeSieges: false);
        score = history.anyMeritScoreKnown ? history.totalMeritScore : (double?)null;
        _meritScores.Add(army, score);
        return score;
    }
}
