using Chinese_Name.ui.kit;

namespace Chinese_Name.ui;

internal static class KingdomCourtTab
{
    internal const string TabName = "cn_kingdom_court_tab";

    internal static void Ensure(KingdomWindow window)
    {
        ScrollWindow owner = window.GetComponentInParent<ScrollWindow>();
        if (owner?.tabs == null || LineageTabKit.FindTab(owner.tabs, TabName) != null) return;

        KingdomArmyList.Ensure(window);
        WindowMetaTab tab = ArmyHistoryWindowView.CreateSidebarButton(owner.tabs, TabName,
            "ui/Icons/iconLeaders", "cn_court_title", "cn_court_hint");
        if (tab == null) return;
        tab.tab_action.AddListener(_ =>
        {
            Kingdom selected = window.getMetaObject();
            if (selected?.data != null && selected.isAlive()) CourtOverviewWindow.Open(selected, window.transform);
        });
    }
}
