using System;
using System.Linq;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class ClanArchiveWindow
{
    private void BuildLocalitySection(float width, ClanRecord record, ClanLocalityData.Row row,
        List<ClanHistoryText.Entry> rulers, IReadOnlyList<HonorEvent29> honors)
    {
        if (!_showingArchive)
        {
            bool first = true;
            foreach (var paragraph in ClanChronicleTab.Paragraphs(record, _focus, rulers, honors))
            {
                if (first && _returnTarget != ReturnTarget.Clan)
                    UiSectionHeader.Centered(_column, width, L("cn_local_annals", "族史选录"));
                first = false;
                RectTransform line = NewContainer("cn_clan_annals", width, 36f);
                Text text = UiKit.TextAt(line, paragraph.text, UiPalette.ReaderBodySize, TextAnchor.UpperLeft,
                    UiPalette.SlabInk, 14f, 3f, width - 28f, 30f, UiFontRole.Body);
                text.supportRichText = false;
                text.raycastTarget = false;
                // 国史正文行内留 10，行间留 4。档案外层已经给各行留了 SectionGap。
                float height = ReaderParagraph.Place(text, 14f, 3f, width - 28f);
                SizeContainer(line, width, height + 14f - SectionGap);
                if (paragraph.focus && _focusParagraph == null) _focusParagraph = line;
            }
            if (first) ArchiveRow(width, L("cn_clan_chronicle_tab_name", "族史"), L("cn_clan_history_no_events", "尚无可考的族史。"));
            if (_returnTarget == ReturnTarget.Clan) return;
        }
        if (row.Population <= 0) return;
        var cities = new List<ClanResidence>(row.Cities.Values);
        cities.Sort((a, b) => { int order = b.population.CompareTo(a.population); return order == 0 ? string.CompareOrdinal(a.cityName, b.cityName) : order; });
        int unsettled = row.Population;
        foreach (ClanResidence city in cities) unsettled -= city.population;
        RectTransform section = NewContainer("cn_archive_locality", width, 42f);
        const float buttonY = 4f;
        var distributionLines = new List<string>();
        foreach (ClanResidence city in cities)
            if (city.population > 0) distributionLines.Add(city.cityName + " · " + People(city.population));
        if (unsettled > 0) distributionLines.Add(L("cn_local_unsettled", "未归城市") + " · " + People(unsettled));
        string distribution = string.Join("\n", distributionLines);
        float detailHeight = Mathf.Max(24f, distributionLines.Count * 20f + 8f);
        float collapsedHeight = buttonY + 28f + 8f;
        float expandedHeight = collapsedHeight + detailHeight + 6f;
        bool expanded = false;
        RectTransform detail = new GameObject("cn_archive_city_distribution", typeof(RectTransform))
            .GetComponent<RectTransform>();
        detail.SetParent(section, false);
        UiKit.TopLeft(detail, 12f, buttonY + 32f, width - 24f, detailHeight);
        Text detailText = UiKit.TextAt(detail, distribution, UiPalette.ReaderDetailSize, TextAnchor.UpperLeft, UiPalette.SlabInkMuted,
            4f, 2f, width - 32f, detailHeight - 4f, UiFontRole.Body);
        detailText.supportRichText = false;
        detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
        detailText.verticalOverflow = VerticalWrapMode.Overflow;
        detailHeight = Mathf.Max(detailHeight, detailText.preferredHeight + 8f);
        detail.sizeDelta = new Vector2(width - 24f, detailHeight);
        detailText.rectTransform.sizeDelta = new Vector2(width - 32f, detailHeight - 4f);
        expandedHeight = collapsedHeight + detailHeight + 6f;
        detail.gameObject.SetActive(false);
        UiToolbar.StoneButton toggle = null;
        toggle = UiToolbar.CompactButton(section, "cn_archive_city_distribution_toggle",
            L("cn_local_distribution", "各城族人") + " · " + People(row.Population),
            12f, buttonY, delegate {
                expanded = !expanded;
                detail.gameObject.SetActive(expanded);
                toggle.SetText((expanded ? "▾ " : "▸ ") + L("cn_local_distribution", "各城族人") + " · " + People(row.Population));
                SizeContainer(section, width, expanded ? expandedHeight : collapsedHeight);
                LayoutRebuilder.MarkLayoutForRebuild(_column as RectTransform);
        }, UiToolbar.ButtonTone.Stone, Mathf.Min(224f, width - 24f), 30f, UiPalette.ReaderNoteSize);
        toggle.SetText("▸ " + L("cn_local_distribution", "各城族人") + " · " + People(row.Population));
        SizeContainer(section, width, collapsedHeight);
    }

    private void BuildHistoricPeopleSection(float width, ClanLocalityData.Row row, List<ClanHistoryText.Entry> rulers)
    {
        var people = ClanHistoryText.Careers(row, rulers).ToList();
        if (people.Count > 0) UiSectionHeader.Centered(_column, width,
            string.Format(L("cn_clan_archive_people", "历代君主与官员 · {0}人"), people.Count));
        foreach (var person in people)
            ArchiveRow(width, person.name, person.description, person.actorId);

        var authors = new Dictionary<long, (string name, int count, int firstYear, int lastYear)>();
        foreach (ClanCareerFact fact in LineageLedger.CopyClanCareerFacts())
        {
            if (fact.kind != "Book" || fact.clanId != row.Record.clanId || fact.actorId < 0) continue;
            string name = LineageLedger.Graph != null && LineageLedger.Graph.TryGet(fact.actorId, out KinNode person)
                ? person.name : string.Empty;
            authors.TryGetValue(fact.actorId, out var author);
            authors[fact.actorId] = (string.IsNullOrEmpty(author.name) ? name : author.name,
                author.count + 1, author.count == 0 ? fact.year : System.Math.Min(author.firstYear, fact.year),
                author.count == 0 ? fact.year : System.Math.Max(author.lastYear, fact.year));
        }
        if (authors.Count > 0) UiSectionHeader.Centered(_column, width,
            string.Format(L("cn_clan_archive_authors", "著述作者 · {0}人"), authors.Count));
        var orderedAuthors = new List<KeyValuePair<long, (string name, int count, int firstYear, int lastYear)>>(authors);
        orderedAuthors.Sort((a, b) =>
        {
            int order = a.Value.firstYear.CompareTo(b.Value.firstYear);
            return order == 0 ? string.CompareOrdinal(a.Value.name, b.Value.name) : order;
        });
        foreach (var entry in orderedAuthors)
        {
            string name = string.IsNullOrEmpty(entry.Value.name)
                ? L("cn_local_unrecorded_author", "作者未载") : entry.Value.name;
            string year = entry.Value.firstYear < 0 ? L("cn_local_unknown_year", "年份未载")
                : entry.Value.firstYear == entry.Value.lastYear ? Year(entry.Value.firstYear)
                : Year(entry.Value.firstYear) + "—" + Year(entry.Value.lastYear);
            string works = string.Format(L("cn_clan_archive_author_works", "著述 {0} 卷"), entry.Value.count);
            ArchiveRow(width, name, year + " · " + works, entry.Key);
        }
    }

    private void BuildHonorDetails(float width, IReadOnlyList<HonorEvent29> honors)
    {
        if (honors.Count == 0) return;
        string label = string.Format(L("cn_clan_archive_awards", "授荣详情 · {0}条"), honors.Count);
        BuildFoldout(width, "cn_archive_awards", label, parent =>
        {
            var series = new CareerHistoryText29.AwardSeries();
            foreach (var honor in honors.OrderBy(h => h.year))
            {
                string name = string.IsNullOrWhiteSpace(honor.actorName)
                    ? L("cn_clan_chronicle_unknown_person", "姓名未载") : honor.actorName;
                string text = CareerHistoryText29.Dated(honor.year, CareerHistoryText29.Honor(honor, false, series: series));
                ArchiveRow(width, name, text, honor.actorId, parent);
            }
        });
    }

    private void ArchiveRow(float width, string name, string description, long actorId = -1L, Transform parent = null)
    {
        RectTransform row = NewContainer("cn_archive_entry", width, 48f, parent);
        Actor actor = actorId >= 0 ? ClanLineageCanvas.Live(actorId) : null;
        float split = Mathf.Clamp(width * 0.28f, 112f, 204f);
        float start = actor == null ? 12f : 54f;
        Text title = Wrapped(name, start, split - start - 8f, UiPalette.SlabGold);
        Text body = Wrapped(description, split + 10f, width - split - 22f, UiPalette.SlabInk);
        float height = Mathf.Max(actor == null ? 38f : 52f, Mathf.Max(title.preferredHeight, body.preferredHeight) + 16f);
        SizeContainer(row, width, height);
        UiKit.VLine(row, split, 4f, height - 8f, UiPalette.BronzeDim);
        UiKit.Hairline(row, 8f, height - 1f, width - 16f, UiPalette.LipRecessBottom);
        if (actor == null) return;
        Image background = row.gameObject.AddComponent<Image>();
        background.color = UiPalette.SlabRowEven;
        var button = row.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.onClick.AddListener(() => ClanHistoryTab.OpenActor(actorId));
        var prefab = Resources.Load<UiUnitAvatarElement>("ui/UnitAvatarElement");
        if (prefab == null) return;
        var face = Instantiate(prefab, row);
        face.show_banner_clan = face.show_banner_kingdom = false;
        if (face.clanBanner != null) face.clanBanner.gameObject.SetActive(false);
        if (face.kingdomBanner != null) face.kingdomBanner.gameObject.SetActive(false);
        RectTransform rect = (RectTransform)face.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(28f, -26f);
        rect.localScale = Vector3.one * (40f / Mathf.Max(1f, Mathf.Max(rect.rect.width, rect.rect.height)));
        face.show(actor);
        foreach (Graphic graphic in face.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;

        Text Wrapped(string value, float left, float available, Color ink)
        {
            Text text = UiKit.TextAt(row, value, UiPalette.ReaderDetailSize, TextAnchor.UpperLeft, ink,
                left, 8f, available, 24f, UiFontRole.Body);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.raycastTarget = false;
            text.rectTransform.sizeDelta = new Vector2(available, Mathf.Ceil(text.preferredHeight));
            return text;
        }
    }
}
