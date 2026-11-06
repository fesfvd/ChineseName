using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「历代宗子」整屏窗。
    ///
    /// 原来是塞进原版氏族窗口右栏的一列 268 宽列表，样稿那种「宗谱卡 + 页签 + 整幅列表」
    /// 的卷面在原版布局里根本排不出来，所以照 D57/KinWindow 的路子另开一扇设计单位窗
    /// （1180x880 基准，720x840 设计像素），页签只负责把它叫出来。
    ///
    /// 数据仍走 clan.data.past_chiefs，格式与 ClanHistoryTab 完全一致：同一份世数、
    /// 同一份关系词、同一份在位年数，两边不会各说各话。
    /// </summary>
    internal sealed class ClanChiefsWindow : MonoBehaviour
    {
        private const float DesignWidth = 720f;
        private const float DesignHeight = 840f;

        private const string ScrollName = "cn_chiefs_scroll";

        // 字号按 720 宽的设计页重排。原先直接用 UI 套件的 9/8/7——那是给 268 宽的
        // 原版右栏定的字号，搬进整屏页以后字高只有页宽的 1.4%，比样稿小四成。
        private const int SizeTitle = 15;
        private const int SizeName = 15;
        private const int SizeBody = 12;
        private const int SizeSmall = 11;
        private const int SizeNote = 10;

        private const float CardTop = 58f;
        private const float CardHeight = 108f;
        private const float TabRowHeight = 30f;
        private const float RowHeight = 44f;
        private const float FooterHeight = 26f;
        private const float GenWidth = 104f;
        private const float PinSize = 24f;
        private const float SealSize = 48f;

        private static readonly Color CardFill = new Color(0f, 0f, 0f, 0.18f);
        private static readonly Color RowBand = new Color(0f, 0f, 0f, 0.14f);
        private static readonly Color Hair = new Color(1f, 1f, 1f, 0.10f);

        private static ClanChiefsWindow _instance;

        private Clan _clan;
        private Transform _anchor;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;

        private Text _card_founder;
        private Text _card_followers;
        private Text _card_counts;
        private Text _card_hint;

        private int _row_index;

        internal static bool IsOpen { get { return _instance != null; } }

        internal static void Open(Clan pClan, Transform pAnchor)
        {
            if (pClan == null || pClan.data == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._clan == pClan)
                {
                    _instance.Render();
                    return;
                }
                Close();
            }

            UiWindow window = UiWindow.OpenCardDesign(pAnchor,
                ClanLineageCanvas.L("cn_chiefs_title", "历代宗子"), DesignWidth, DesignHeight,
                delegate { _instance = null; });
            if (window == null) return;

            ClanChiefsWindow shell = window.gameObject.AddComponent<ClanChiefsWindow>();
            shell._window = window;
            shell._clan = pClan;
            shell._anchor = pAnchor;
            _instance = shell;

            shell.Build();
            shell.Render();
        }

        internal static void Close()
        {
            ClanChiefsWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Update()
        {
            // 关窗、点别处、Esc 都已在 UiWindow 里处理；这里只管氏族窗口真的没了。
            if (_clan == null || _clan.data == null) Close();
        }

        private void Build()
        {
            Transform root = _window.Content;
            float width = _window.ContentWidth;
            float height = _window.ContentHeight;

            BuildCard(root, width, CardTop);
            BuildTabs(root, width, CardTop + CardHeight + 8f);

            // 朱印最后画：卡面与页签都在它左边，印章压最上层才不会被底色盖掉。
            UiSeal.Draw(root, width - SealSize - 4f, 2f, SealSize, ClanLineageCanvas.L("cn_seal_clan", "宗正之印"));

            float list_top = CardTop + CardHeight + 8f + TabRowHeight + 8f;
            float list_height = Mathf.Max(120f, height - list_top - FooterHeight - 4f);

            _scroll = ClanScrollList.Create(root, _window.Content, width,
                list_top + FooterHeight + 4f, 1f, ScrollName);
            RectTransform host = _scroll.transform as RectTransform;
            if (host != null) UiKit.TopLeft(host, 0f, list_top, width, list_height);
            _column = _scroll.transform.Find("cn_scroll_viewport/cn_scroll_content");

            _card_hint = UiKit.TextAt(root,
                ClanLineageCanvas.L("cn_chiefs_footer", "宗祧不立女 · 摄理者不入此表"),
                SizeNote, TextAnchor.MiddleLeft, UiPalette.Hint,
                8f, height - FooterHeight + 3f, width - 16f, FooterHeight - 4f);
        }

        private void BuildCard(Transform pRoot, float pWidth, float pTop)
        {
            float card_width = pWidth - 8f;

            GameObject card = new GameObject("cn_chiefs_card", typeof(RectTransform), typeof(Image), typeof(Button));
            card.transform.SetParent(pRoot, false);
            RectTransform rect = card.GetComponent<RectTransform>();
            UiKit.TopLeft(rect, 4f, pTop, card_width, CardHeight);

            Image fill = card.GetComponent<Image>();
            fill.color = CardFill;

            Button button = card.GetComponent<Button>();
            button.targetGraphic = fill;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiPalette.PlateTint();
            button.onClick.AddListener(OpenLineage);

            // 样稿这张卡是一圈金线，四边都画，不是只压一条底线。
            UiKit.Hairline(card.transform, 0f, 0f, card_width, UiPalette.Rule);
            UiKit.Hairline(card.transform, 0f, CardHeight - 1f, card_width, UiPalette.Rule);
            UiKit.VLine(card.transform, 0f, 0f, CardHeight, UiPalette.Rule);
            UiKit.VLine(card.transform, card_width - 1f, 0f, CardHeight, UiPalette.Rule);

            Text title = UiKit.TextAt(card.transform, ClanLineageCanvas.L("cn_lineage_chronicle", "宗谱"),
                SizeTitle, TextAnchor.MiddleLeft, UiPalette.Gold, 12f, 6f, 180f, 22f);
            title.raycastTarget = false;

            _card_founder = UiKit.TextAt(card.transform, string.Empty, SizeBody,
                TextAnchor.MiddleLeft, UiPalette.Text, 12f, 32f, card_width - 24f, 17f);
            _card_followers = UiKit.TextAt(card.transform, string.Empty, SizeBody,
                TextAnchor.MiddleLeft, UiPalette.Muted, 12f, 52f, card_width - 24f, 17f);
            _card_counts = UiKit.TextAt(card.transform, string.Empty, SizeBody,
                TextAnchor.MiddleLeft, UiPalette.Muted, 12f, 72f, card_width - 24f, 17f);

            Text hint = UiKit.TextAt(card.transform,
                ClanLineageCanvas.L("cn_lineage_chronicle_hint", "点此展卷 · 整屏宗谱"),
                SizeNote, TextAnchor.MiddleRight, UiPalette.Hint,
                card_width - 252f, 88f, 240f, 16f);
            hint.raycastTarget = false;
        }

        private void BuildTabs(Transform pRoot, float pWidth, float pTabY)
        {
            float tab_y = pTabY;

            GameObject box = new GameObject("cn_chiefs_tabs", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(pRoot, false);
            RectTransform rect = box.GetComponent<RectTransform>();
            UiKit.TopLeft(rect, 4f, tab_y, 214f, TabRowHeight);

            Image fill = box.GetComponent<Image>();
            fill.color = UiPalette.Lacquer;
            fill.raycastTarget = false;

            UiKit.Hairline(box.transform, 0f, 0f, 214f, UiPalette.Rule);
            UiKit.Hairline(box.transform, 0f, TabRowHeight - 1f, 214f, UiPalette.Rule);
            UiKit.VLine(box.transform, 0f, 0f, TabRowHeight, UiPalette.Rule);
            UiKit.VLine(box.transform, 213f, 0f, TabRowHeight, UiPalette.Rule);

            UiKit.Plate(box.transform, "cn_chiefs_tab_list",
                ClanLineageCanvas.L("cn_clan_history_chiefs", "历代宗子"),
                4f, 3f, 96f, TabRowHeight - 6f, Render, UiPalette.Gold, SizeSmall);

            UiKit.Plate(box.transform, "cn_chiefs_tab_tree",
                ClanLineageCanvas.L("cn_clan_history_tree", "世系图"),
                106f, 3f, 96f, TabRowHeight - 6f, OpenLineage, UiPalette.Text, SizeSmall);

            Text header = UiKit.TextAt(pRoot, ClanLineageCanvas.L("cn_clan_history_generation_header", "世次"),
                SizeSmall, TextAnchor.MiddleRight, UiPalette.Muted,
                pWidth - GenWidth - 30f, tab_y + 6f, GenWidth, TabRowHeight - 10f);
            header.raycastTarget = false;
        }

        private void OpenLineage()
        {
            Clan clan = _clan;
            Transform anchor = _anchor;
            if (clan == null || anchor == null) return;

            // 先收掉自己再弹世系图：两扇整屏窗叠着时，关掉上面那扇会露出下面那扇的空壳。
            Close();
            ClanLineageWindow.Open(clan, anchor, ClanHistoryTab.OpenActor, 0L);
        }

        internal void Render()
        {
            if (_window == null || _column == null) return;

            Clan clan = _clan;
            if (clan == null || clan.data == null)
            {
                Close();
                return;
            }

            if (LocalizedTextManager.current_font != null) FindFont(_window.Content);

            RenderCard(clan);

            UiKit.Clear(_column);
            _row_index = 0;

            List<LeaderEntry> chiefs = clan.data.past_chiefs;
            clan.data.get(DataS.acting_chiefs, out string acting_raw, string.Empty);

            int current_year = Date.getCurrentYear();
            int founder_generation = ClanHistoryTab.GetFounderGeneration(clan);
            int previous_rank = -1;
            int shown = 0;
            float width = _window.ContentWidth;

            if (chiefs != null)
            {
                for (int i = 0; i < chiefs.Count; i++)
                {
                    LeaderEntry entry = chiefs[i];
                    if (entry == null) continue;

                    // 摄理者（D58）不进这张表：她们不占序号，也不该有世代称谓。
                    if (ActingChiefs.Contains(acting_raw, entry.id)) continue;

                    string name = entry.name;
                    Actor actor = ClanLineageCanvas.Live(entry.id);
                    if (actor != null) name = actor.getName();
                    if (string.IsNullOrEmpty(name)) name = "?";

                    int start_year = Date.getYear(entry.timestamp_ago);
                    int end_year = entry.timestamp_end > entry.timestamp_ago
                        ? Date.getYear(entry.timestamp_end)
                        : current_year;

                    int generation = ClanHistoryTab.LookupGeneration(clan, entry.id, actor);
                    int rank = generation > 0 && founder_generation > 0 ? generation - founder_generation + 1 : 0;

                    string generation_text = rank > 0
                        ? ClanHistoryTab.GenerationTitle(rank)
                        : ClanLineageCanvas.L("cn_clan_history_generation_unknown", "世代未记录");

                    bool same_generation = rank > 0 && rank == previous_rank;
                    previous_rank = rank;

                    int reign_years = end_year - start_year;
                    string period = string.Format(ClanLineageCanvas.L("cn_clan_history_years", "{0} 年"),
                        ClanPanelUi.Years(start_year, end_year));
                    period += " · " + (reign_years > 0
                        ? string.Format(ClanLineageCanvas.L("cn_clan_history_reign", "在位 {0} 年"), reign_years)
                        : ClanLineageCanvas.L("cn_clan_history_same_year", "当年更替"));
                    if (same_generation) period += " · " + ClanLineageCanvas.L("cn_clan_history_same_generation", "同代继任");

                    AddRow(width, entry.id, name, actor == null, period, generation_text);
                    shown++;
                }
            }

            if (shown == 0)
            {
                Text empty = UiKit.TextAt(_column, ClanLineageCanvas.L("cn_clan_history_empty", "尚无宗子记录"),
                    SizeBody, TextAnchor.MiddleLeft, UiPalette.Muted, 8f, 8f, width - 16f, 22f);
                empty.raycastTarget = false;
            }

            RectTransform content = _column as RectTransform;
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            if (_scroll != null) _scroll.ResetToTop();
        }

        private void RenderCard(Clan pClan)
        {
            string founder = pClan.data.founder_actor_name;
            if (string.IsNullOrEmpty(founder)) founder = ClanLineageCanvas.L("cn_chiefs_unknown_founder", "未记录");

            int members = pClan.units == null ? 0 : pClan.units.Count;
            int founder_generation = ClanHistoryTab.GetFounderGeneration(pClan);
            int deepest = 0;
            if (pClan.units != null)
            {
                for (int i = 0; i < pClan.units.Count; i++)
                {
                    Actor unit = pClan.units[i];
                    if (unit == null || !unit.isAlive()) continue;
                    int generation = ClanHistoryTab.LookupGeneration(pClan, unit.data.id, unit);
                    if (generation > deepest) deepest = generation;
                }
            }

            int spans = deepest > 0 && founder_generation > 0 ? deepest - founder_generation + 1 : 0;
            Actor chief = pClan.getChief();
            string chief_name = chief != null ? chief.getName() : ClanLineageCanvas.L("cn_chiefs_vacant", "虚位");

            List<LeaderEntry> chiefs = pClan.data.past_chiefs;
            int chief_count = chiefs == null ? 0 : chiefs.Count;
            pClan.data.get(DataS.acting_chiefs, out string acting_raw, string.Empty);
            int acting_count = ActingChiefs.Count(acting_raw);

            _card_founder.text = string.Format(ClanLineageCanvas.L("cn_chiefs_card_founder", "始祖 · {0}"), founder);
            _card_followers.text = string.Format(
                ClanLineageCanvas.L("cn_chiefs_card_followers", "已记录 {0} 人 · 传 {1} 世 · 现任宗子 {2}"),
                members, spans > 0 ? spans : 1, chief_name);
            _card_counts.text = string.Format(
                ClanLineageCanvas.L("cn_chiefs_card_counts", "宗子 {0} 任 · 摄理 {1} 任"),
                chief_count, acting_count);
        }

        private void AddRow(float pWidth, long pId, string pName, bool pDead, string pPeriod, string pGeneration)
        {
            GameObject row = new GameObject("cn_chiefs_row",
                typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            row.transform.SetParent(_column, false);

            RectTransform rect = row.GetComponent<RectTransform>();
            UiKit.TopLeft(rect, 0f, 0f, pWidth, RowHeight);

            Image band = row.GetComponent<Image>();
            band.color = _row_index % 2 == 0 ? RowBand : new Color(0f, 0f, 0f, 0f);
            band.raycastTarget = false;
            _row_index++;

            LayoutElement layout = row.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = RowHeight;
            layout.minHeight = RowHeight;

            UiKit.Hairline(rect, 4f, RowHeight - 1f, pWidth - 8f, Hair);

            float name_width = Mathf.Max(40f, pWidth - 24f - GenWidth - 34f);

            if (pDead)
            {
                Text mark = UiKit.TextAt(rect, "†", SizeSmall, TextAnchor.MiddleCenter,
                    UiPalette.Muted, 8f, 4f, 14f, 19f);
                mark.raycastTarget = false;
            }

            Text name = UiKit.TextAt(rect, pName, SizeName, TextAnchor.MiddleLeft,
                UiPalette.Text, 26f, 3f, name_width, 22f);
            name.horizontalOverflow = HorizontalWrapMode.Overflow;

            Button hit = name.gameObject.AddComponent<Button>();
            hit.targetGraphic = name;
            hit.transition = Selectable.Transition.None;
            long target = pId;
            hit.onClick.AddListener(delegate { ClanHistoryTab.OpenActor(target); });

            Text period = UiKit.TextAt(rect, pPeriod, SizeSmall, TextAnchor.MiddleLeft,
                UiPalette.Muted, 26f, 25f, Mathf.Max(40f, pWidth - 26f - 34f), 17f);
            period.raycastTarget = false;

            Text generation = UiKit.TextAt(rect, pGeneration, SizeSmall, TextAnchor.MiddleRight,
                UiPalette.Muted, pWidth - GenWidth - 32f, 4f, GenWidth, 22f);
            generation.horizontalOverflow = HorizontalWrapMode.Overflow;
            generation.raycastTarget = false;

            AddPin(rect, pWidth, pId);
        }

        private void AddPin(RectTransform pRow, float pWidth, long pId)
        {
            GameObject pin = new GameObject("cn_chiefs_pin", typeof(RectTransform), typeof(Image), typeof(Button));
            pin.transform.SetParent(pRow, false);

            RectTransform rect = pin.GetComponent<RectTransform>();
            UiKit.TopLeft(rect, pWidth - PinSize - 4f, (RowHeight - PinSize) * 0.5f, PinSize, PinSize);

            Image hit = pin.GetComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);

            Button button = pin.GetComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.None;
            long target = pId;
            button.onClick.AddListener(delegate { ClanHistoryTab.OpenActor(target); });

            Sprite sprite = SpriteTextureLoader.getSprite("ui/Icons/iconGPS");
            if (sprite == null) return;

            GameObject icon = new GameObject("cn_chiefs_pin_icon", typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(pin.transform, false);
            RectTransform iconRect = icon.GetComponent<RectTransform>();
            UiKit.TopLeft(iconRect, -1f, -1f, PinSize + 2f, PinSize + 2f);

            Image image = icon.GetComponent<Image>();
            image.sprite = sprite;
            image.color = Color.white;
            image.raycastTarget = false;
        }

        private static void FindFont(Transform pRoot)
        {
            if (pRoot == null) return;
            Text[] labels = pRoot.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] != null && labels[i].font == null) labels[i].font = LocalizedTextManager.current_font;
            }
        }
    }
}
