using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>州郡氏族宽窗名录。</summary>
internal sealed class ClanLocalityPanel : MonoBehaviour
{
    private const string CityTabName = "cn_city_clan_tab";
    private City _city;
    private ClanScrollList _list;
    private Text _summary;
    private UiToolbar.SegmentedGroup _sortGroup, _filterGroup;
    private int _sort;
    private bool _gentryOnly;
    private List<ClanLocalityData.Row> _snapshot;
    private object _snapshotWorld;
    private bool _hasRendered;

    internal static string L(string key, string fallback) => UiKit.Localize(key, fallback);
    internal static string Tier(int tier) => L("cn_local_tier_" + tier,
        tier >= 0 && tier <= 5 ? new[] { "未载", "寒门", "望族", "世族", "高门", "甲族" }[tier] : "未载");

    internal static void EnsureCityTab(CityWindow window)
    {
        if (window == null || window.getMetaObject()?.data == null) return;
        ScrollWindow scroll = window.GetComponentInParent<ScrollWindow>();
        if (scroll == null || scroll.tabs == null) return;
        WindowMetaTab tab = LineageTabKit.FindTab(scroll.tabs, CityTabName);
        if (tab != null)
        {
            LineageTabKit.RevealTab(tab);
            return;
        }
        tab = LineageTabKit.CreateContentTab(scroll, CityTabName, "ui/Icons/iconClanList");
        if (tab == null) return;
        tab.tab_action.AddListener(_ => OpenCity(window.getMetaObject(), window.transform));
    }

    private static ClanLocalityPanel Create(Transform parent, float width, float height, City city)
    {
        var go = new GameObject("cn_clan_locality", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        UiKit.TopLeft((RectTransform)go.transform, 0f, 0f, width, height);
        var panel = go.AddComponent<ClanLocalityPanel>();
        panel._city = city;
        bool stacked = width < 470f;
        panel._sortGroup = UiToolbar.CreateSegmented(go.transform, "cn_local_sort", new[] {
            L("cn_local_sort_tier", "按门第"), L("cn_local_sort_people", "按人数"), L("cn_local_sort_office", "按任官") },
            0, index => { panel._sort = index; panel.Render(); }, 8f, 4f, UiPalette.ReaderNoteSize, 16f);
        panel._filterGroup = UiToolbar.CreateSegmented(go.transform, "cn_local_filter",
            new[] { L("cn_local_city_all", "全部氏族"), L("cn_local_city_gentry", "本地名门") },
            0, index => { panel._gentryOnly = index == 1; panel.Render(); }, stacked ? 8f : 212f, stacked ? 38f : 4f,
            UiPalette.ReaderNoteSize, 16f);
        float summaryTop = stacked ? 72f : 38f;
        float summaryHeight = width < 630f ? 52f : 30f;
        panel._summary = UiKit.TextAt(go.transform, "", UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
            12f, summaryTop, width - 24f, summaryHeight, UiFontRole.Body);
        panel._summary.horizontalOverflow = HorizontalWrapMode.Wrap;
        float listTop = summaryTop + summaryHeight + 4f;
        panel._list = ClanScrollList.Create(go.transform, (RectTransform)go.transform, width, listTop, 2f, "cn_local_list");
        ((RectTransform)panel._list.transform).anchoredPosition = new Vector2(0f, -listTop);
        return panel;
    }

    internal static void OpenCity(City city, Transform anchor)
    {
        if (city?.data == null || anchor == null) return;
        UiWindow window = UiWindow.OpenReader(anchor, PlaqueStyle.Clan, city.name + " · " + L("cn_local_city", "州郡氏族"),
            UiWindow.ReaderDesignWidth, UiWindow.ReaderDesignHeight, null);
        if (window == null) return;
        var panel = Create(window.Content, window.ContentWidth - 24f, window.ContentHeight - 10f, city);
        ((RectTransform)panel.transform).anchoredPosition = new Vector2(12f, -4f);
        panel.Render();
        UiKit.ApplyFont(window.Frame);
    }

    private void Render()
    {
        if (_list == null || _city?.data == null) return;
        if (_snapshot == null || !ReferenceEquals(_snapshotWorld, World.world?.map_stats))
        {
            _snapshot = ClanLocalityData.Capture(_city);
            _snapshotWorld = World.world?.map_stats;
        }
        List<ClanLocalityData.Row> allRows = _snapshot;
        List<ClanLocalityData.Row> localRows = allRows.FindAll(row => row.LocalPopulation > 0);
        int[] tiers = new int[6];
        int gentryCount = 0;
        foreach (var row in localRows)
        {
            tiers[Mathf.Clamp(row.Tier, 0, 5)]++;
            if (row.LocalStanding(_city.getID())) gentryCount++;
        }
        List<ClanLocalityData.Row> rows = new List<ClanLocalityData.Row>(localRows);
        if (_gentryOnly) rows.RemoveAll(row => !row.LocalStanding(_city.getID()));
        rows.Sort((a, b) =>
        {
            int order = _sort == 1 ? b.LocalPopulation.CompareTo(a.LocalPopulation)
                : _sort == 2 ? ((b.Governors.Count + b.Commanders.Count + (b.GovernorActor != null ? 1 : 0) + (b.CommanderActor != null ? 1 : 0))
                    .CompareTo(a.Governors.Count + a.Commanders.Count + (a.GovernorActor != null ? 1 : 0) + (a.CommanderActor != null ? 1 : 0)))
                    : b.Tier.CompareTo(a.Tier);
            return order == 0 ? string.CompareOrdinal(ClanIndexData.ClanName(a.Record), ClanIndexData.ClanName(b.Record)) : order;
        });
        var totals = new List<string>();
        for (int i = 1; i <= 5; i++) totals.Add(Tier(i) + " " + tiers[i]);
        _summary.text = string.Format(L("cn_local_city_summary", "{0}家氏族 · 本地成望 {1}家 · {2}"), localRows.Count, gentryCount, string.Join(" · ", totals));
        _sortGroup.SetSelected(_sort);
        _filterGroup.SetSelected(_gentryOnly ? 1 : 0);
        float scrollPosition = _hasRendered && _list.scroll != null ? _list.scroll.verticalNormalizedPosition : 1f;
        UiKit.Clear(_list.content);
        float width = _list.ListWidth - 4f;
        AddOffices();

        void AddOffices()
        {
            var offices = new GameObject("cn_local_offices", typeof(RectTransform), typeof(LayoutElement));
            offices.transform.SetParent(_list.content, false);
            bool narrow = width < 610f;
            float officeHeight = narrow ? 140f : 72f;
            offices.GetComponent<LayoutElement>().preferredHeight = officeHeight;
            UiKit.TopLeft((RectTransform)offices.transform, 0f, 0f, width, officeHeight);
            Transform officeHost = offices.transform;
            Actor governor = _city.leader;
            Actor commander = MilitaryOfficerService.Current(_city);
            float half = narrow ? width : (width - 12f) * 0.5f;
            string governorText = PersonIdentityService.ReadGovernorTitle(_city);
            string commanderTitle = commander == null ? L("cn_local_commander", "都尉")
                : UiKit.Localize(MilitaryOfficerTitle.LocaleKey(commander), MilitaryOfficerTitle.Fallback(commander));
            Office(governor, governorText, true, 0f, 0f);
            Office(commander, commanderTitle, false, narrow ? 0f : half + 12f, narrow ? 70f : 0f);

            void Office(Actor actor, string title, bool civil, float x, float y)
            {
                UiKit.TextAt(officeHost, title, UiPalette.ReaderDetailSize, TextAnchor.MiddleLeft, UiPalette.SlabGold,
                    x + 6f, y, half - 144f, 30f, UiFontRole.Body);
                string history = civil ? L("cn_local_governor_history", "历任太守") : L("cn_local_commander_history", "历任都尉");
                UiToolbar.CompactButton(officeHost, civil ? "governors" : "commanders", history + " · " + CountTerms(allRows, civil),
                    x + half - 134f, y, () => OpenOfficeHistory(_city, civil, officeHost), UiToolbar.ButtonTone.Stone, 132f);
                AddCurrentOfficeLinks(actor, officeHost, x, y + 33f, half, civil ? "governor" : "commander");
            }
        }
        int stripe = 0;
        foreach (var row in rows)
        {
            ClanRecord record = row.Record;
            var go = new GameObject("cn_local_branch", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(_list.content, false);
            var rect = (RectTransform)go.transform;
            bool compact = width < 650f;
            float rowHeight = compact ? 106f : 70f;
            UiKit.TopLeft(rect, 0f, 0f, width, rowHeight);
            go.GetComponent<LayoutElement>().preferredHeight = rowHeight;
            Image band = go.AddComponent<Image>();
            band.color = stripe++ % 2 == 0 ? UiPalette.Transparent : UiPalette.SlabRowEven;
            Button button = go.AddComponent<Button>();
            button.targetGraphic = band;
            button.onClick.AddListener(() => OpenClan(record, transform));
            const float left = 70f;
            ClanEmblem.Draw(rect, record.clanId, record.surname, 8f, (rowHeight - 52f) / 2f, 52f);
            string name = ClanIndexData.ClanName(record);
            string standing = ClanResidenceService.Standing(record);
            string rank = Tier(row.Tier);
            if (standing.Length == 0) rank += " · " + L("cn_local_unformed", "尚未成望");
            else if (name != standing) rank += " · " + standing;
            if (standing.Length > 0) rank += " · " + (row.LocalStanding(_city.getID())
                ? L("cn_local_local", "本郡郡望") : L("cn_local_external", "外郡郡望"));
            string people = string.Format(L("cn_clan_city_people", "本郡{0}人 · 全族{1}人"), row.LocalPopulation, row.Population);
            var roles = new List<string>();
            if (row.GovernorActor != null) roles.Add(PersonIdentityService.ReadGovernorTitle(_city));
            if (row.CommanderActor != null) roles.Add(UiKit.Localize(MilitaryOfficerTitle.LocaleKey(row.CommanderActor), MilitaryOfficerTitle.Fallback(row.CommanderActor)));
            if (ClanEthosUi.HasEthos(record.ethos)) roles.Add(ClanEthosUi.Name(record.ethos));
            string detail = string.Join(" · ", roles);
            float split = compact ? width - 8f : width * 0.55f;
            float second = compact ? left : split + 10f;
            Line(name, left, compact ? 1f : 6f, split - left, UiPalette.ReaderBodySize, UiPalette.SlabGold);
            Line(rank, left, compact ? 27f : 34f, split - left, UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted);
            Line(people, second, compact ? 52f : 6f, width - second - 8f, UiPalette.ReaderDetailSize, UiPalette.SlabInk);
            Line(detail, second, compact ? 77f : 34f, width - second - 8f, UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted);
            void Line(string value, float x, float y, float available, int size, Color color)
            {
                var text = UiKit.TextAt(rect, UiTextFit.Fit(value, null, available, size), size,
                    TextAnchor.MiddleLeft, color, x, y, available, 26f, UiFontRole.Body);
                text.supportRichText = false;
                text.raycastTarget = false;
            }
        }
        if (rows.Count == 0)
            UiKit.TextAt(_list.content, L("cn_local_empty", "尚无可证的氏族记录"), 14, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, 8, 8, width - 16, 30, UiFontRole.Body);
        UiKit.ApplyFont(transform);
        Canvas.ForceUpdateCanvases();
        if (_list.scroll != null) _list.scroll.verticalNormalizedPosition = _hasRendered ? scrollPosition : 1f;
        _hasRendered = true;
    }

    private static void AddCurrentOfficeLinks(Actor actor, Transform host, float x, float y, float width, string kind)
    {
        string person = actor == null ? L("cn_local_none", "暂无") : actor.getName();
        UiToolbar.CompactButton(host, "cn_local_" + kind + "_person", person, x, y,
            actor == null ? (UnityAction)null : () => ClanHistoryTab.OpenActor(actor.getID()),
            UiToolbar.ButtonTone.Stone, width * 0.40f - 2f);
        string clanName = actor == null ? string.Empty : ClanLabel(actor);
        if (actor?.clan?.data == null) return;
        UiToolbar.CompactButton(host, "cn_local_" + kind + "_clan", clanName, x + width * 0.40f + 2f, y,
            () => OpenActorClan(actor, host), UiToolbar.ButtonTone.Stone, width * 0.60f - 2f);
    }

    private static void OpenActorClan(Actor actor, Transform anchor)
    {
        if (actor?.clan?.data == null) return;
        ClanRecord record = LineageLedger.FindClan(actor.clan.getID());
        if (record != null) OpenClan(record, anchor);
    }

    private static string ClanLabel(Actor actor)
    {
        if (actor?.clan?.data == null) return L("cn_local_unrecorded_clan", "未载氏族");
        ClanRecord record = LineageLedger.FindClan(actor.clan.getID());
        return record == null ? actor.clan.data.name : ClanIndexData.ClanName(record);
    }

    private static int CountTerms(List<ClanLocalityData.Row> rows, bool governor)
    {
        var people = new HashSet<long>();
        foreach (ClanLocalityData.Row row in rows)
            foreach (long actorId in governor ? row.Governors : row.Commanders) people.Add(actorId);
        return people.Count;
    }

    private static void OpenClan(ClanRecord record, Transform anchor)
    {
        Clan live = ClanIndexData.FindLiveClan(record.clanId);
        if (live != null)
        {
            UiWindow reader = anchor.GetComponentInParent<UiWindow>();
            if (reader != null) reader.VisitClan(live);
        }
        else ClanArchiveWindow.Open(record.clanId, anchor, true);
    }

    private static void OpenOfficeHistory(City city, bool governor, Transform anchor)
    {
        if (city?.data == null || anchor == null) return;
        List<ClanLocalityData.OfficeEntry> entries = ClanLocalityData.CityOfficeHistory(city, governor);
        entries.Sort((a, b) => b.Year.CompareTo(a.Year));
        string title = city.name + " · " + L(governor ? "cn_local_governor_history" : "cn_local_commander_history",
            governor ? "历任太守" : "历任都尉");
        UiWindow window = UiWindow.OpenReader(anchor, PlaqueStyle.Clan, title,
            UiWindow.ReaderDesignWidth, UiWindow.ReaderDesignHeight, null);
        if (window == null) return;
        ClanScrollList list = ClanScrollList.Create(window.Content, window.Content, window.ContentWidth, 8f, 4f,
            "cn_local_office_history");
        UiKit.TopLeft((RectTransform)list.transform, 8f, 4f, window.ContentWidth - 16f, window.ContentHeight - 8f);
        float y = 4f;
        var grouped = new Dictionary<long, List<ClanLocalityData.OfficeEntry>>();
        foreach (ClanLocalityData.OfficeEntry entry in entries)
        {
            if (!grouped.TryGetValue(entry.ActorId, out List<ClanLocalityData.OfficeEntry> terms))
                grouped[entry.ActorId] = terms = new List<ClanLocalityData.OfficeEntry>();
            terms.Add(entry);
        }
        foreach (var person in grouped)
        {
            ClanLocalityData.OfficeEntry entry = person.Value[0];
            string details = string.Join("；", person.Value.ConvertAll(term =>
                (term.Year < 0 ? L("cn_local_unknown_year", "年份未载") : term.Year.ToString())
                + (string.IsNullOrEmpty(term.City) ? "" : " · " + term.City)));
            string text = entry.Name + " · " + person.Value.Count + "任\n" + details;
            Actor actor = ClanLineageCanvas.Live(person.Key);
            float height = Mathf.Max(34f, 28f + 15f * person.Value.Count);
            if (actor != null)
                UiToolbar.CompactButton(list.content, "cn_local_office_person", text, 4f, y,
                    () => ClanHistoryTab.OpenActor(person.Key), UiToolbar.ButtonTone.Stone,
                    list.ListWidth - 12f, height, 11);
            else
                UiKit.TextAt(list.content, text, 11, TextAnchor.MiddleLeft, UiPalette.SlabInk,
                    8f, y, list.ListWidth - 16f, height, UiFontRole.Body);
            y += height + 2f;
        }
        if (entries.Count == 0)
            UiKit.TextAt(list.content, L("cn_local_no_office_history", "尚无可查的任职记录"), 13,
                TextAnchor.MiddleLeft, UiPalette.SlabInkMuted, 8f, 8f, list.ListWidth - 16f, 30f, UiFontRole.Body);
        UiKit.ApplyFont(window.Frame);
    }
}
