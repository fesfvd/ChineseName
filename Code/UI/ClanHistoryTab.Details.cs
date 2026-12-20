using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal static partial class ClanHistoryTab
{
    internal static void OpenOfficers(ClanWindow window) => OpenPage(window, Page.Officers);
    internal static void OpenPeerages(ClanWindow window) => OpenPage(window, Page.Peerages);

    private static void BuildDetailTabs(Transform parent)
    {
        _detailTabs = UiTabs.CreateRow(parent, "cn_clan_details_switch", _panel_width);
        ApplySwitchTrack(_detailTabs.gameObject);
        float width = Mathf.Floor((_panel_width - 8f) / 3f);
        float height = UiPalette.TabRowHeight - 4f;
        BuildSubTab(_detailTabs, "cn_clan_back", UiKit.Localize("cn_lineage_back", "返回"),
            0, ReturnToOverview, 2f, 2f, width, height);
        _officersButton = BuildSubTab(_detailTabs, "cn_clan_officers", UiKit.Localize("cn_clan_current_officeholders", "在任族人"),
            1, () => SetView(Page.Officers), 2f, 2f, width, height);
        _peeragesButton = BuildSubTab(_detailTabs, "cn_clan_peerages", UiKit.Localize("cn_clan_peerages", "家族爵位"),
            2, () => SetView(Page.Peerages), 2f, 2f, width, height);
        _peeragesButton.gameObject.SetActive(CareerHistoryText29.ShowPeerages);
        _detailTabs.gameObject.SetActive(false);
    }

    private static void ReturnToOverview()
    {
        var tabs = _window.GetComponentInParent<ScrollWindow>()?.tabs;
        if (tabs?.tab_default != null) tabs.showTab(tabs.tab_default);
    }

    private static void RenderDetails(Clan clan, Page page)
    {
        ClanPanelUi.Clear(_list_column);
        float width = ListWidth() - 4f;
        int count = 0;
        if (page == Page.Officers)
        {
            foreach (var entry in Officers(clan).Values)
            {
                long id = entry.actor.getID();
                Add(entry.actor.getName(), string.Join("\n", entry.offices), () => OpenActor(id));
            }
            if (count == 0) Add(UiKit.Localize("cn_clan_no_officers", "本支暂无在任族人。"), string.Empty);
        }
        else
        {
            foreach (var line in ClanPeerageDetails.Lines(clan.getID())) Add(line.title, line.text);
            if (count == 0) Add(UiKit.Localize("cn_clan_no_peerages", "本支尚无封爵记载。"), string.Empty);
        }
        _list_scroll.ResetToTop();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_list_scroll.content);
        Canvas.ForceUpdateCanvases();

        void Add(string title, string body, UnityAction action = null)
        {
            Color band = count++ % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
            GameObject row = NewListRow(_list_column, width, 20f, band, action);
            float bottom = Place(title, UiPalette.SlabGold, 3f);
            if (body.Length > 0) bottom = Place(body, UiPalette.SlabInk, bottom + 1f);
            var layout = row.GetComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = bottom + 3f;
            ((RectTransform)row.transform).sizeDelta = new Vector2(width, layout.preferredHeight);

            float Place(string value, Color color, float top)
            {
                Text text = UiKit.TextAt(row.transform, value, UiPalette.DetailSize, TextAnchor.UpperLeft,
                    color, 6f, top, width - 12f, 18f, UiFontRole.Body);
                text.raycastTarget = false;
                text.supportRichText = false;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                float height = Mathf.Max(Mathf.Ceil(UiPalette.DetailSize * 1.5f), Mathf.Ceil(text.preferredHeight));
                text.rectTransform.sizeDelta = new Vector2(width - 12f, height);
                return top + height;
            }
        }
    }

    private static Dictionary<long, (Actor actor, List<string> offices)> Officers(Clan clan)
    {
        var people = new Dictionary<long, (Actor actor, List<string> offices)>();
        if (World.world?.cities?.list == null) return people;
        foreach (City city in World.world.cities.list)
        {
            if (city?.data == null || city.isRekt() || city.kingdom?.data == null || city.kingdom.isRekt()) continue;
            Actor governor = city.leader;
            if (IsMember(governor) && governor.kingdom == city.kingdom && governor.getID() == city.data.leaderID)
                Add(governor, PersonIdentityService.ReadGovernorTitle(city), city);
            Actor commander = MilitaryOfficerService.Current(city);
            if (IsMember(commander)) Add(commander,
                UiKit.Localize(MilitaryOfficerTitle.LocaleKey(commander), MilitaryOfficerTitle.Fallback(commander)), city);
        }
        return people;

        bool IsMember(Actor actor) => actor?.data != null && actor.clan == clan && actor.isAlive() && !actor.isRekt();

        void Add(Actor actor, string role, City city)
        {
            long id = actor.getID();
            if (!people.TryGetValue(id, out var entry))
                people[id] = entry = (actor, new List<string>());
            string office = role + " · " + city.name;
            if (!entry.offices.Contains(office)) entry.offices.Add(office);
        }
    }
}
