using System;
using System.Collections.Generic;
using System.Linq;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class CourtOverviewWindow : MonoBehaviour
{
    private enum Book { Cities, Royals, Clans, Armies }

    private static CourtOverviewWindow _current;
    internal static CourtOverviewWindow Current => _current;
    internal RectTransform GuideBook(bool armies) => _tabs[(int)(armies ? Book.Armies : Book.Clans)].rect;
    internal bool ShowingBook(bool armies) => _book == (armies ? Book.Armies : Book.Clans);
    private UiWindow _window;
    private Kingdom _kingdom;
    private CourtOverview _court;
    private ClanScrollList _list, _detail;
    private UiToolbar.StoneButton _back, _filter, _sort;
    private readonly List<UiToolbar.StoneButton> _tabs = new();
    private RectTransform _banner, _head, _table, _sheet, _filterMenu;
    private Text _counter, _caption, _summary;
    private Text _estateHeading;
    private InputField _search;
    private readonly Stack<(object Item, float Position)> _history = new();
    private object _focus;
    private Book _book;
    private string _query = string.Empty;
    private int _filterIndex;
    private bool _sorted, _narrow;
    private float _nextCheck;

    private static string L(string key, string fallback) => UiKit.Localize("cn_court_" + key, fallback);
    private static string Unknown => UiKit.Localize("cn_army_loyalty_unknown", "缺证");
    private static string Vacant => UiKit.Localize("cn_military_officer_vacant", "暂缺");
    private static string Count(int? value) => value?.ToString() ?? Unknown;
    private static string Governor(bool capital) => capital ? L("prefect", "京尹") : UiKit.Localize("trait_cn_governor", "太守");
    private static string Officer(bool guard) => guard ? UiKit.Localize("cn_capital_guard_officer", "禁军都尉") : UiKit.Localize("cn_army_roster_commander", "都尉");

    internal static void Open(Kingdom kingdom, Transform anchor)
    {
        if (kingdom?.data == null || anchor == null) return;
        if (_current != null) _current._window.Close();
        UiWindow window = UiWindow.OpenReader(anchor, PlaqueStyle.Court, L("title", "朝堂"), 1180f, 860f, () => _current = null);
        if (window == null) return;
        _current = window.gameObject.AddComponent<CourtOverviewWindow>();
        _current._window = window;
        _current._kingdom = kingdom;
        _current.Build();
    }

    private void Update()
    {
        if (_kingdom?.data == null || SelectedMetas.selected_kingdom != _kingdom || !_kingdom.isAlive())
        {
            _window.Close();
            return;
        }
        if (Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + 1f;
        if (!CourtOverviewService.IsCurrent(_kingdom, _court)) Refresh();
    }

    private void Build()
    {
        RectTransform root = _window.Content;
        float width = _window.ContentWidth - 24f;
        _narrow = width < 914f;
        float height = _window.ContentHeight - 8f;
        const float bannerHeight = 116f;
        _banner = Block(root, "cn_court_vista", 12f, 6f, width, bannerHeight, UiPalette.SlabRecess);
        string[] tabs = { L("cities", "京师与地方"), L("royals", "君主与宗室"), L("clans", "氏族和门第"), L("armies", "军团名册") };
        float top = bannerHeight + 14f;
        int columns = width < 428f ? 2 : 4;
        float tabWidth = (width + 4f) / columns;
        for (int index = 0; index < tabs.Length; index++)
        {
            int book = index;
            _tabs.Add(UiToolbar.CompactButton(root, "cn_court_book_" + index, tabs[index],
                12f + tabWidth * (index % columns), top + index / columns * 38f, () => SelectBook(book),
                UiToolbar.ButtonTone.Stone, tabWidth - 4f, 35f, UiPalette.ReaderDetailSize));
        }
        top += 38f * (4 / columns) + 6f;
        BuildClanViews(root, width, top);
        top += 35f;
        float left = _narrow ? width : Mathf.Floor(width * 0.692f);
        float right = _narrow ? width : width - left - 10f;
        float body = height - top - 37f;
        _table = Block(root, "cn_court_table", 12f, top, left, body, UiPalette.SlabRecess);
        _sheet = Block(root, "cn_court_sheet", width + 12f - right, top, right, body, UiPalette.SlabRecess);
        bool stacked = left < 498f;
        float toolsTop = stacked ? 44f : 8f;
        float toolsLeft = stacked ? 8f : left - 338f;
        BuildSearch(_table, stacked ? left - 16f : toolsLeft - 16f, 8f);
        float filterWidth = Mathf.Min(128f, (left - 90f) / 2f);
        _filter = UiToolbar.CompactButton(_table, "cn_court_filter", string.Empty, toolsLeft, toolsTop,
            ChooseFilter, UiToolbar.ButtonTone.Stone, filterWidth);
        _sort = UiToolbar.CompactButton(_table, "cn_court_order", string.Empty, toolsLeft + filterWidth + 6f, toolsTop,
            ChangeOrder, UiToolbar.ButtonTone.Stone, filterWidth);
        _counter = Caption(_table, string.Empty, UiPalette.SlabInkMuted, left - 72f, toolsTop, 66f, 29f);
        _estateHeading = Caption(_table, L("estate_distribution", "门第分布") + " · " + L("registered", "国内在籍人口") + " / " + L("power", "兵权占比"),
            UiPalette.SlabGold, 8f, toolsTop, left - 86f, 29f, UiPalette.ReaderDetailSize, TextAnchor.MiddleLeft);
        _head = Block(_table, "cn_court_head", 2f, toolsTop + 36f, left - 16f, 32f, UiPalette.SlabRaised);
        _list = Scroll(_table, toolsTop + 70f, "cn_court_list");
        _back = UiToolbar.CompactButton(_sheet, "cn_court_back", UiKit.Localize("cn_lineage_back", "返回"), 6f, 4f, Back);
        _caption = Caption(_sheet, string.Empty, UiPalette.SlabGold, 66f, 3f, right - 132f, 30f, UiPalette.ReaderDetailSize);
        _detail = Scroll(_sheet, 39f, "cn_court_detail");
        _detail.content.GetComponent<VerticalLayoutGroup>().childControlHeight = true;
        float legend = width >= 785f ? 390f : 0f;
        if (legend > 0f)
        {
            const int lower = LocalOfficeLoyaltyBreakdown.OppositionThreshold;
            const int upper = LocalOfficeLoyaltyBreakdown.CourtThreshold;
            Caption(root, UiKit.Localize("cn_loyalty_for", "护朝") + " ≥ " + upper, UiPalette.SlabAlive, 12f, height - 32f, 86f, 30f);
            Caption(root, UiKit.Localize("cn_loyalty_compare", "择主") + $" {lower}–{upper - 1}", UiPalette.SlabGold, 98f, height - 32f, 106f, 30f);
            Caption(root, UiKit.Localize("cn_loyalty_against", "反对") + " < " + lower, UiPalette.Negative, 204f, height - 32f, 86f, 30f);
            Caption(root, Unknown, UiPalette.SlabInkMuted, 290f, height - 32f, 56f, 30f);
        }
        _summary = Caption(root, string.Empty, UiPalette.SlabInkMuted, 12f + legend, height - 32f, width - 70f - legend, 30f);
        UiToolbar.CompactButton(root, "cn_court_refresh", L("refresh", "刷新"), width - 48f, height - 32f,
            Refresh, UiToolbar.ButtonTone.Stone, 60f);
        Refresh();
        UiKit.ApplyFont(_window.Frame);
    }

    private static ClanScrollList Scroll(RectTransform root, float top, string name)
    {
        float width = root.sizeDelta.x;
        var list = ClanScrollList.Create(root, root, width, top + 3f, 2f, name, 12f);
        UiKit.TopLeft((RectTransform)list.transform, 0f, top, width, root.sizeDelta.y - top - 3f);
        return list;
    }

    private void BuildSearch(RectTransform root, float width, float top)
    {
        var box = new GameObject("cn_court_search", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(InputField));
        box.transform.SetParent(root, false);
        UiKit.TopLeft((RectTransform)box.transform, 8f, top, width, UiToolbar.ButtonHeight);
        _search = box.GetComponent<InputField>();
        var field = _search;
        var face = box.GetComponent<Image>();
        face.sprite = UiChrome.RecessWell(true);
        face.type = Image.Type.Sliced;
        field.targetGraphic = face;
        field.textComponent = Label(string.Empty, UiPalette.SlabInk);
        field.placeholder = Label(L("search", "查城池、人物、氏族或军团"), UiPalette.SlabInkMuted);
        field.characterLimit = 128;
        field.onValueChanged.AddListener(value => { _query = value.Trim(); RenderList(); });

        Text Label(string value, Color color)
        {
            Text label = UiKit.TextAt(box.transform, value, UiToolbar.DefaultFontSize, TextAnchor.MiddleLeft,
                color, 8f, 0f, width - 16f, UiToolbar.ButtonHeight);
            label.supportRichText = false;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            return label;
        }
    }

    private void Refresh()
    {
        float listPosition = _court == null ? 1f : _list.scroll.verticalNormalizedPosition;
        float detailPosition = _detail.scroll.verticalNormalizedPosition;
        object focus = _focus;
        var path = _history.ToArray();
        _court = CourtOverviewService.Read(_kingdom);
        if (_court == null) { _window.Close(); return; }
        DrawRealmDate();
        UiKit.Clear(_banner);
        DrawBanner(_banner, _banner.sizeDelta.x, _banner.sizeDelta.y);
        _summary.text = string.Format(_summary.rectTransform.sizeDelta.x < 310f ? L("short_summary", "{0}城  {1}军  在役 {2}") :
            L("summary", "{0}城  ·  {1}军  ·  在役 {2}  ·  未归族 {3}"),
            _court.Cities.Count, _court.Armies.Count, _court.Troops, _court.UnassignedTroops);
        RenderList(listPosition);
        if (focus == null) return;
        for (int index = path.Length - 1; index >= 0; index--)
        {
            object parent = Resolve(path[index].Item);
            if (parent != null) _history.Push((parent, path[index].Position));
        }
        object updated = Resolve(focus);
        if (updated == null) Back();
        else Show(updated, detailPosition);
    }

    private object Resolve(object previous) => previous switch
    {
        CourtCity city => _court.Cities.Find(current => current.Id == city.Id),
        CourtPerson person => _court.People.Find(current => current.Id == person.Id),
        CourtClan clan => _court.Clans.Find(current => current.Id == clan.Id),
        CourtArmy army => _court.Armies.Find(current => current.Id == army.Id),
        CourtEstate estate => _court.Estates.Find(current => current.Tier == estate.Tier),
        _ => null
    };

    private void SelectBook(int index)
    {
        _book = (Book)index;
        _filterIndex = 0;
        _sorted = false;
        _query = string.Empty;
        _search.SetTextWithoutNotify(string.Empty);
        RenderList();
    }

    private void ChooseFilter()
    {
        string[] choices = Filters();
        if (_book == Book.Clans)
        {
            _filterIndex = (_filterIndex + 1) % choices.Length;
            RenderList();
            return;
        }
        _filterMenu = Block(_table, "cn_court_options", 0f, 0f, _table.sizeDelta.x, _table.sizeDelta.y, UiPalette.Transparent);
        var surface = _filterMenu.GetComponent<Image>();
        surface.raycastTarget = true;
        var close = _filterMenu.gameObject.AddComponent<Button>();
        close.targetGraphic = surface;
        close.onClick.AddListener(CloseFilter);
        var origin = _filter.rect.anchoredPosition;
        for (int index = 0; index < choices.Length; index++)
        {
            int selected = index;
            UiToolbar.CompactButton(_filterMenu, "choice", choices[index], origin.x, -origin.y + 31f + index * 30f,
                () => { _filterIndex = selected; RenderList(); },
                index == _filterIndex ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone, _filter.width);
        }
    }

    private void CloseFilter()
    {
        if (_filterMenu == null) return;
        _filterMenu.gameObject.SetActive(false);
        Destroy(_filterMenu.gameObject);
        _filterMenu = null;
    }

    private bool Match(params string[] terms) => _query.Length == 0 ||
        terms.Any(term => term != null && term.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0);

    private void RenderList(float position = 1f)
    {
        CloseFilter();
        UiKit.Clear(_list.content);
        UiKit.Clear(_head);
        _history.Clear();
        for (int index = 0; index < _tabs.Count; index++)
            _tabs[index].SetTone(index == (int)_book ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
        _filter.SetText(Filters()[_filterIndex]);
        _filter.SetTone(_filterIndex > 0 ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
        bool clans = _book == Book.Clans;
        bool distribution = clans && _clanView == ClanView.Estates;
        _clanViewBar.gameObject.SetActive(clans);
        _filter.rect.gameObject.SetActive(!distribution);
        _sort.rect.gameObject.SetActive(!distribution);
        _search.gameObject.SetActive(!distribution);
        _estateHeading.gameObject.SetActive(distribution);
        _sort.SetText(_book == Book.Clans ? ClanOrderLabel : _sorted ? L("reset_order", "恢复原序") : L("orders", "忠诚从低到高|年长在前|领兵从多到少|兵员从多到少").Split('|')[(int)_book]);
        _sort.SetTone((clans ? _clanOrder != 0 : _sorted) ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
        _table.gameObject.SetActive(true);
        var rows = Entries().ToList();
        DrawTable(rows);
        _counter.text = string.Format(L("count", "共 {0} 条"), rows.Count);
        if (rows.Count == 0)
        {
            Row(_list, L("empty", "本册没有相符的条目"));
            if (_filterIndex != 0 || _query.Length > 0)
                Row(_list, L("clear", "清除筛选"), () => SelectBook((int)_book));
        }
        Show(_narrow ? null : rows.FirstOrDefault());
        Restore(_list, position);
    }

    private void Back()
    {
        if (_history.Count == 0) { if (_narrow) Show(null); return; }
        var previous = _history.Pop();
        Show(previous.Item, previous.Position);
    }

    private void Link(object item)
    {
        if (item == null) return;
        var (name, description, value, color) = item switch
        {
            CourtPerson person => (person.Name, person.Title + " · " + (person.City?.Name ?? person.Clan?.Name ?? Unknown),
                person.Loyalty.HasValue ? Standing(person.Loyalty) : "", Attitude(person.Loyalty)),
            CourtCity city => (city.Name, UiKit.Localize("cn_city_base_loyalty", "城市忠诚"),
                LocalAreaLoyaltyPatch.AlertText(city.Alert) ?? Count(city.Loyalty), LocalAreaLoyaltyPatch.AlertColor(city.Alert)),
            CourtArmy army => (army.Name, army.City.Name + " · " + (army.Commander?.Name ?? Vacant),
                L("troops", "在役") + " " + army.Troops, UiPalette.SlabGold),
            CourtClan clan => (clan.Name, L("troops", "在役") + " " + clan.Troops, Share(clan.Troops), UiPalette.SlabGold),
            _ => throw new ArgumentException(nameof(item))
        };
        if (_focus is CourtArmy command && item == command.Commander)
        {
            description = Officer(command.IsGuard) + " · " + command.City.Name;
            value = Standing(command.City.OfficerLoyalty);
            color = Attitude(command.City.OfficerLoyalty);
        }
        float width = _detail.ListWidth - 4f;
        var link = Block(_detail.content, "cn_court_link", 0f, 0f, width, 60f, UiPalette.SlabRowEven);
        float end = value.Length > 0 ? Mathf.Min(width * 0.36f, UiTextFit.Estimate(value, UiPalette.ReaderNoteSize) + 8f) : 0f;
        float space = width - 76f - end;
        var title = Caption(link, name, UiPalette.SlabInk, 52f, 4f, space, 24f, UiPalette.ReaderDetailSize, TextAnchor.MiddleLeft);
        float lines = Mathf.Max(24f, Mathf.Ceil(title.preferredHeight) + 2f);
        title.rectTransform.sizeDelta = new Vector2(space, lines);
        var note = Caption(link, description, UiPalette.SlabInkMuted, 52f, lines + 4f, space, 22f,
            UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft);
        float sub = Mathf.Max(22f, Mathf.Ceil(note.preferredHeight) + 2f);
        note.rectTransform.sizeDelta = new Vector2(space, sub);
        float height = lines + sub + 10f;
        var layout = link.gameObject.AddComponent<LayoutElement>();
        layout.minHeight = layout.preferredHeight = height;
        layout.preferredWidth = width;
        if (end > 0f) Caption(link, value, color, width - end - 22f, 0f, end, height);
        Caption(link, ">", UiPalette.SlabGold, width - 22f, 0f, 18f, height, UiPalette.ReaderBodySize);
        var button = link.gameObject.AddComponent<Button>();
        button.targetGraphic = link.GetComponent<Image>();
        button.targetGraphic.raycastTarget = true;
        button.onClick.AddListener(() =>
        {
            _history.Push((_focus, _detail.scroll.verticalNormalizedPosition));
            Show(item);
        });
        Emblem(link, item, 8f, (height - 36f) / 2f, 36f);
    }

    private void Fact(string label, string value, Color? color = null)
    {
        float width = _detail.ListWidth - 4f;
        var line = Block(_detail.content, "cn_court_fact", 0f, 0f, width, 32f, UiPalette.SlabRecess);
        float split = Mathf.Min(116f, width * 0.45f);
        var key = Caption(line, label, UiPalette.SlabInkMuted, 10f, 2f, split - 12f, 28f,
            UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft);
        var text = Caption(line, value ?? Unknown, color ?? UiPalette.SlabInk, split, 2f, width - split - 10f, 28f,
            UiPalette.ReaderDetailSize, TextAnchor.MiddleRight);
        float height = Mathf.Max(28f, Mathf.Ceil(Mathf.Max(key.preferredHeight, text.preferredHeight)) + 3f);
        key.rectTransform.sizeDelta = new Vector2(split - 12f, height);
        text.rectTransform.sizeDelta = new Vector2(width - split - 10f, height);
        var layout = line.gameObject.AddComponent<LayoutElement>();
        layout.minHeight = layout.preferredHeight = height + 4f;
        layout.preferredWidth = width;
    }

    private void Show(object item, float position = 1f)
    {
        CloseFilter();
        _focus = item;
        _table.gameObject.SetActive(!_narrow || item == null);
        _sheet.gameObject.SetActive(!_narrow || item != null);
        _back.rect.gameObject.SetActive(item != null && (_narrow || _history.Count > 0));
        if (_highlight != null) _highlight.color = _originalColor;
        _highlight = null;
        if (item != null && _rows.TryGetValue(item, out _highlight))
        {
            _originalColor = _highlight.color;
            _highlight.color = UiPalette.SlabRowSelected;
        }
        _caption.text = item switch
        {
            CourtCity => L("local", "地方文武"), CourtPerson => L("person", "人物详情"),
            CourtClan => L("clans", "氏族和门第"), CourtEstate => L("estate_distribution", "门第分布"), CourtArmy => L("garrison", "驻军与统领"), _ => string.Empty
        };
        UiKit.Clear(_detail.content);
        switch (item)
        {
            case CourtCity city:
                CityDetails(city);
                break;
            case CourtPerson person:
                DetailHeader(person, person.Name, person.Title + "  ·  " + string.Format(L("age", "{0}岁"), person.Age));
                if (person == _court.Ruler) ReignDetails(_court.Review);
                else Fact(L("relation", "与君主的关系"), person.Relation);
                if (person.Loyalty is LocalOfficeLoyaltyBreakdown score) OfficeDetails(person, score);
                Link(person.City);
                Link(person.Army);
                Link(person.Clan);
                Fact(L("branch", "房支"), person.Branch);
                Row(_detail, person.Marriage);
                break;
            case CourtClan clan:
                DetailHeader(clan, clan.Name, L("power", "兵权占比") + "  " + Share(clan.Troops));
                ClanFacts(clan);
                Fact(Governor(false) + " / " + Officer(false), clan.Governors + " / " + clan.Commanders);
                Fact(L("troops", "在役"), clan.Troops.ToString());
                foreach (CourtPerson member in clan.Members) Link(member);
                foreach (CourtArmy army in clan.Armies) Link(army);
                foreach (string marriage in clan.Marriages) Row(_detail, marriage);
                break;
            case CourtEstate estate:
                EstateDetails(estate);
                break;
            case CourtArmy army:
                DetailHeader(army, army.Name, L("power", "兵权占比") + "  " + Share(army.Troops));
                Fact(L("troops", "在役"), army.Troops.ToString());
                Fact(L("veterans", "老兵"), Count(army.Veterans));
                if (army.Commander == null) Fact(Officer(army.IsGuard), Vacant);
                else Link(army.Commander);
                Link(army.Commander?.Clan);
                Link(army.City);
                Row(_detail, UiKit.Localize("cn_army_history_tab_name", "军志"), () => ArmyHistoryWindow.Open(army.Army, transform));
                break;
            default:
                if (!_narrow) Row(_detail, L("empty", "本册没有相符的条目"));
                break;
        }
        Restore(_detail, position);
    }

    private void DetailHeader(object item, string name, string detail)
    {
        float width = _detail.ListWidth - 4f;
        var header = Block(_detail.content, "cn_court_focus", 0f, 0f, width, 78f, UiPalette.SlabRowSelected);
        var layout = header.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = width;
        var title = Caption(header, name, UiPalette.SlabGold, 72f, 6f, width - 82f, 32f,
            UiPalette.ReaderBodySize, TextAnchor.MiddleLeft);
        float height = Mathf.Max(32f, Mathf.Ceil(title.preferredHeight) + 3f);
        title.rectTransform.sizeDelta = new Vector2(width - 82f, height);
        var note = Caption(header, detail, UiPalette.SlabInk, 72f, height + 6f, width - 82f, 30f,
            UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft);
        float sub = Mathf.Max(30f, Mathf.Ceil(note.preferredHeight) + 3f);
        note.rectTransform.sizeDelta = new Vector2(width - 82f, sub);
        layout.minHeight = layout.preferredHeight = height + sub + 14f;
        Emblem(header, item, 10f, (layout.preferredHeight - 52f) / 2f, 52f);
    }

    private static void Restore(ClanScrollList list, float position)
    {
        if (!list.gameObject.activeInHierarchy) return;
        UiMobile.PrepareControls(list.content);
        LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
        list.scroll.StopMovement();
        list.scroll.verticalNormalizedPosition = Mathf.Clamp01(position);
    }

    private static void Row(ClanScrollList list, string text, UnityEngine.Events.UnityAction open = null, bool heading = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var row = new GameObject("cn_court_row", typeof(RectTransform), typeof(LayoutElement), typeof(Image));
        row.transform.SetParent(list.content, false);
        float width = list.ListWidth - 4f;
        Image face = row.GetComponent<Image>();
        face.color = heading ? UiPalette.SlabRaised : open == null ? UiPalette.SlabRecess : UiPalette.SlabRowEven;
        face.raycastTarget = open != null;
        float available = width - (open == null ? 20f : 34f);
        Text label = Caption(row.transform, text, heading || open != null ? UiPalette.SlabGold : UiPalette.SlabInkMuted,
            10f, 6f, available, 24f, heading || open != null ? UiPalette.ReaderDetailSize : UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft);
        float height = Mathf.Max(24f, Mathf.Ceil(label.preferredHeight) + 3f);
        label.rectTransform.sizeDelta = new Vector2(available, height);
        var layout = row.GetComponent<LayoutElement>();
        layout.preferredHeight = layout.minHeight = height + 12f;
        layout.preferredWidth = width;
        ((RectTransform)row.transform).sizeDelta = new Vector2(width, height + 12f);
        if (open == null) return;
        var button = row.AddComponent<Button>();
        button.targetGraphic = face;
        button.onClick.AddListener(open);
        UiKit.TextAt(row.transform, ">", UiPalette.ReaderBodySize, TextAnchor.MiddleCenter,
            UiPalette.SlabGold, width - 22f, 6f, 18f, height).raycastTarget = false;
    }
}
