using System;
using System.Collections.Generic;
using System.Linq;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class ClanIndexWindow
{
    private enum WorldView { Ranking, Directory, Lineages, Past }
    private WorldView _worldView;
    private ClanIndexData.WorldOrder _worldOrder;
    private int _worldTier;
    private ClanIndexData.WorldSnapshot _worldSnapshot;
    private List<ClanIndexData.WorldRow> _worldRows = new();
    private UiToolbar.SegmentedGroup _worldTabs;
    private RectTransform _worldTools, _archiveTools;
    private UiToolbar.StoneButton _worldTierButton;
    private readonly List<UiToolbar.StoneButton> _orders = new();
    private Text _worldSummary;
    private InputField _archiveSearch;
    private float _rankToolsHeight;
    private static string W(string key, string fallback) => L("cn_world_clans_" + key, fallback);
    private static string[] WorldOrders => W("orders", "声望|在世人口|分支数|历任太守|历任都尉|君主|皇帝|著书|世代|存续年数").Split('|');
    private static string[] WorldTiers => W("tiers", "全部门第|寒门|望族|世族|高门|甲族").Split('|');

    private float BuildWorldToolbar(RectTransform parent, float width)
    {
        _worldTabs = UiToolbar.CreateSegmented(parent, "world_views", W("views", "天下名门|氏族名录|宗族排行|往昔氏族").Split('|'),
            (int)_worldView, index => { _worldView = (WorldView)index; Render(); }, 8f, 5f, 13, width < 420f ? 8f : 20f);
        _worldSummary = Place(parent, "", UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
            12f, 38f, width - 24f, 48f);
        _worldSummary.raycastTarget = false;
        _worldSummary.horizontalOverflow = HorizontalWrapMode.Wrap;
        _archiveTools = MakeRecessBox(parent, "past_tools", 0f, 86f, width, 100f, false);
        float archiveHeight = BuildArchiveToolbar(_archiveTools, width);
        _archiveTools.sizeDelta = new Vector2(width, archiveHeight);
        _archiveSearch = _searchInput;
        string[] orders = WorldOrders;
        int columns = Mathf.Clamp(Mathf.FloorToInt((width - 12f) / 84f), 1, orders.Length);
        if (columns >= 5 && columns < orders.Length) columns = 5;
        float step = (width - 12f) / columns;
        float height = 44f + Mathf.CeilToInt((float)orders.Length / columns) * 33f;
        _worldTools = MakeRecessBox(parent, "world_tools", 0f, 86f, width, height, false);
        BuildSearchBox(_worldTools, 8f, 6f, width - 184f, 30f);
        _searchInput.placeholder.GetComponent<Text>().text = W("search_hint", "搜氏族名 / 姓氏 / 郡望 / 始祖…");
        _worldTierButton = UiToolbar.CompactButton(_worldTools, "tier", "", width - 170f, 6f,
            () => { _worldTier = (_worldTier + 1) % WorldTiers.Length; Render(); }, UiToolbar.ButtonTone.Stone, 94f);
        UiToolbar.CompactButton(_worldTools, "refresh", W("refresh", "刷新"), width - 70f, 6f,
            () => { _worldSnapshot = null; Render(); }, UiToolbar.ButtonTone.Stone, 62f);
        for (int i = 0; i < orders.Length; i++)
        {
            int index = i;
            _orders.Add(UiToolbar.CompactButton(_worldTools, "order_" + i, orders[i], 8f + i % columns * step,
                41f + i / columns * 33f, () => { _worldOrder = (ClanIndexData.WorldOrder)index; Render(); },
                UiToolbar.ButtonTone.Stone, step - 4f));
        }
        _rankToolsHeight = height;
        return 86f + height;
    }

    private void SyncWorldToolbar()
    {
        _worldTabs.SetSelected((int)_worldView);
        _archiveTools.gameObject.SetActive(_worldView == WorldView.Past);
        _worldTools.gameObject.SetActive(_worldView != WorldView.Past);
        bool ranking = _worldView == WorldView.Ranking || _worldView == WorldView.Lineages;
        for (int i = 0; i < _orders.Count; i++)
        {
            _orders[i].rect.gameObject.SetActive(ranking);
            _orders[i].SetTone(i == (int)_worldOrder ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
        }
        _worldTierButton.SetTone(_worldTier > 0 ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
        _worldTierButton.SetText(WorldTiers[_worldTier]);
        _searchInput.SetTextWithoutNotify(_query);
        _archiveSearch.SetTextWithoutNotify(_query);
        _clearSearchBtn.rect.gameObject.SetActive(_query.Length > 0);
        _worldSnapshot ??= ClanIndexData.CaptureWorld();
        var live = _worldSnapshot.Branches.Where(row => row.Live).ToList();
        string tiers = string.Join("  ", Enumerable.Range(1, 5).Reverse().Select(tier => WorldTiers[tier] + " " + live.Count(row => row.Tier == tier)));
        int acclaimedBranches = live.Count(row => !string.IsNullOrWhiteSpace(row.Standing));
        int standingNames = ClanIndexData.CountDistinctStandings(live);
        _worldSummary.text = string.Format(W("summary", "氏族 {0} · 今存 {1} · 已灭 {2} · 成望支 {3} · 郡望称谓 {4}\n五档门第  {5}"),
            _worldSnapshot.Branches.Count, live.Count, _worldSnapshot.PastCount, acclaimedBranches, standingNames, tiers);
        float summaryHeight = Mathf.Max(44f, Mathf.Ceil(_worldSummary.preferredHeight) + 6f);
        _worldSummary.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, summaryHeight);
        float top = 38f + summaryHeight;
        RectTransform tools = _worldView == WorldView.Past ? _archiveTools : _worldTools;
        _worldTools.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, ranking ? _rankToolsHeight : 42f);
        tools.anchoredPosition = new Vector2(0f, -top);
        SetToolbarHeight(top + tools.sizeDelta.y);
    }

    private int GatherWorld()
    {
        _worldSnapshot ??= ClanIndexData.CaptureWorld();
        IEnumerable<ClanIndexData.WorldRow> source = _worldView == WorldView.Lineages ? _worldSnapshot.Lineages : _worldSnapshot.Branches;
        _worldRows = _worldView == WorldView.Directory
            ? ClanIndexData.DirectoryWorld(source, _worldTier, _query).ToList()
            : ClanIndexData.RankWorld(source, _worldOrder, _worldTier, _query).ToList();
        return _worldRows.Count;
    }

    private void AddWorldHeader(float width)
    {
        RectTransform row = NewRow(width, 34f, UiPalette.SlabDeep, null);
        bool directory = _worldView == WorldView.Directory;
        string title = directory ? W("directory", "氏族名录 · 按族名浏览")
            : _worldView == WorldView.Lineages ? W("lineage", "按宗族") : W("branch", "按单支氏族");
        bool wide = width >= 620f;
        HeaderCell(row, 12f, width * (wide ? 0.4f : 0.56f), title, TextAnchor.MiddleLeft);
        if (wide)
        {
            HeaderCell(row, width * 0.42f, width * 0.18f, W("population", "在世人口"), TextAnchor.MiddleCenter);
            HeaderCell(row, width * 0.60f, width * 0.16f, W("branches", "分支"), TextAnchor.MiddleCenter);
        }
        float end = width * (wide ? 0.76f : 0.6f);
        HeaderCell(row, end, width - end - 14f, directory ? W("founder", "始祖") : WorldOrders[(int)_worldOrder] + " ↓",
            TextAnchor.MiddleRight);
    }

    private void RenderWorldRows(float width)
    {
        bool directory = _worldView == WorldView.Directory;
        bool wide = width >= 620f;
        float height = wide ? 64f : 88f;
        float end = width * (wide ? 0.76f : 0.6f);
        for (int i = 0; i < _worldRows.Count; i++)
        {
            ClanIndexData.WorldRow data = _worldRows[i];
            UnityEngine.Events.UnityAction open = directory && data.Live ? () => OpenEntry(data.Id) : () => OpenWorldDetail(data);
            RectTransform row = NewRow(width, height, i % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven, open);
            float sealX = directory ? 10f : 44f;
            if (!directory) Place(row, (i + 1).ToString(), UiPalette.ReaderDetailSize, TextAnchor.MiddleCenter,
                i < 3 ? UiPalette.SlabGold : UiPalette.SlabInkMuted, 2f, 0f, 40f, height).raycastTarget = false;
            ClanEmblem.Draw(row, data.Id, data.Surname, sealX, (height - 44f) / 2f, 44f);
            float left = sealX + 52f;
            float nameWidth = (wide ? width * 0.42f : end) - left - 4f;
            string rank = ClanLocalityPanel.Tier(data.Tier);
            if (!string.IsNullOrEmpty(data.Standing) && data.Name != data.Standing) rank += " · " + data.Standing;
            string branches = data.BranchCount < 0 ? W("unknown", "未载") : data.BranchCount.ToString();
            string primary = directory ? (string.IsNullOrEmpty(data.FounderName) ? W("unknown", "未载") : data.FounderName) : WorldValue(data);
            Label(data.Name, left, 3f, nameWidth, UiPalette.ReaderBodySize, UiPalette.SlabGold, TextAnchor.MiddleLeft);
            Label(rank, left, 31f, wide ? nameWidth : width - left - 8f, UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted, TextAnchor.MiddleLeft);
            Label(primary, end, wide ? 18f : 3f, width - end - 14f, UiPalette.ReaderBodySize, UiPalette.SlabInk, TextAnchor.MiddleRight);
            if (wide)
            {
                Label(data.People.Count.ToString(), width * 0.42f, 18f, width * 0.18f, UiPalette.ReaderDetailSize, UiPalette.SlabInk, TextAnchor.MiddleCenter);
                Label(branches, width * 0.60f, 18f, width * 0.16f, UiPalette.ReaderDetailSize, UiPalette.SlabInk, TextAnchor.MiddleCenter);
            }
            else Label(W("population", "在世人口") + " " + data.People.Count + " · " + W("branches", "分支") + " " + branches,
                left, 57f, width - left - 8f, UiPalette.ReaderNoteSize, UiPalette.SlabInk, TextAnchor.MiddleLeft);

            void Label(string value, float x, float y, float available, int size, Color color, TextAnchor align)
            {
                Text label = Place(row, UiTextFit.Fit(value, null, available, size), size, align, color, x, y, available, 28f);
                label.supportRichText = false;
                label.raycastTarget = false;
            }
        }
    }

    private string WorldValue(ClanIndexData.WorldRow row)
    {
        int value = row.Value(_worldOrder);
        if (value < 0) return W("unknown", "未载");
        string unit = _worldOrder switch
        {
            ClanIndexData.WorldOrder.Renown => W("renown_unit", "声望"),
            ClanIndexData.WorldOrder.Population => W("people_unit", "人"),
            ClanIndexData.WorldOrder.Branches => W("branch_unit", "支"),
            ClanIndexData.WorldOrder.Generations => W("generation_unit", "代"),
            ClanIndexData.WorldOrder.Span => W("year_unit", "年"),
            ClanIndexData.WorldOrder.Books => W("book_unit", "部"),
            _ => W("person_unit", "人")
        };
        return value + " " + unit;
    }

    private void OpenWorldDetail(ClanIndexData.WorldRow data)
    {
        UiWindow detail = UiWindow.OpenReader(Window.Content, PlaqueStyle.Clan, data.Name, 760f, 760f, null);
        if (detail == null) return;
        float width = detail.ContentWidth - 24f;
        var list = ClanScrollList.Create(detail.Content, detail.Content, width, 8f, 6f, "world_clan_detail", 12f);
        UiKit.TopLeft((RectTransform)list.transform, 12f, 4f, width, detail.ContentHeight - 10f);
        Add(data.Name, true);
        Add(WorldTiers[Mathf.Clamp(data.Tier, 0, 5)] + " · " + (string.IsNullOrEmpty(data.Standing) ? W("standing_unknown", "郡望未载") : data.Standing));
        IEnumerable<long> branches = _worldView == WorldView.Lineages ? data.BranchIds : new[] { data.Id };
        foreach (long id in branches)
        {
            string name = _worldSnapshot.Branches.Find(row => row.Id == id)?.Name ?? data.Name;
            ClanIndexData.WorldRow branch = _worldSnapshot.Branches.Find(row => row.Id == id);
            string action = branch?.Live == true ? W("open_clan", "查看氏族") : W("archive", "氏族档案");
            var button = UiToolbar.CompactButton(list.content, "branch_" + id, action + " · " + name,
                0f, 0f, () => { detail.Close(); OpenEntry(id); }, UiToolbar.ButtonTone.Stone, width - 20f, 38f);
            button.rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 38f;
        }
        if (_worldView != WorldView.Lineages && data.Live)
            AddFact(W("ranked_value", "当前比较") + " · " + WorldOrders[(int)_worldOrder], WorldValue(data));
        AddFact(W("renown", "声望"), data.Renown.ToString());
        AddFact(W("population", "在世人口"), data.People.Count + " " + W("people_unit", "人"));
        if (data.BranchCount >= 0) AddFact(W("branches", "同宗在世支数"), data.BranchCount + " " + W("branch_unit", "支"));
        AddKnown(ClanIndexData.WorldOrder.Governors, W("governors", "历任太守"), W("person_unit", "人"));
        AddKnown(ClanIndexData.WorldOrder.Commanders, W("commanders", "历任都尉"), W("person_unit", "人"));
        AddKnown(ClanIndexData.WorldOrder.Kings, W("kings", "君主"), W("person_unit", "人"));
        AddKnown(ClanIndexData.WorldOrder.Emperors, W("emperors", "皇帝"), W("person_unit", "人"));
        AddKnown(ClanIndexData.WorldOrder.Books, W("books", "著书"), W("book_unit", "部"));
        AddKnown(ClanIndexData.WorldOrder.Generations, W("generations", "世代"), W("generation_unit", "代"));
        AddKnown(ClanIndexData.WorldOrder.Span, W("span", "存续"), W("year_unit", "年"));
        if (_worldView == WorldView.Lineages) Add(W("lineage_action_hint", "选择一支，继续查看该氏族。"));
        UiMobile.PrepareControls(list.content);
        UiKit.ApplyFont(detail.Frame);

        void Add(string value, bool title = false)
        {
            var label = UiKit.TextAt(list.content, value, title ? UiPalette.ReaderBodySize : UiPalette.ReaderDetailSize,
                TextAnchor.MiddleLeft, title ? UiPalette.SlabGold : UiPalette.SlabInk, 8f, 0f, width - 30f, 40f);
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            var layout = label.gameObject.AddComponent<LayoutElement>();
            layout.preferredHeight = Mathf.Max(34f, label.preferredHeight + 12f);
            layout.preferredWidth = width - 30f;
        }

        void AddFact(string label, string value) => Add(label + " · " + value);
        void AddKnown(ClanIndexData.WorldOrder order, string label, string unit)
        {
            int value = data.Value(order);
            if (value >= 0) AddFact(label, value + " " + unit);
        }
    }
}
