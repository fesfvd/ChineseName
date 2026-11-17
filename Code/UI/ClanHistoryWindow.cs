using System.Collections.Generic;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 氏族宗谱的独立宽窗（形态 B，2026-11-09 与传承核查宽窗同一批）。
    ///
    /// 氏族窗口「世系」页签原样保留，只在页脚加一行「宽窗」入口；
    /// 本窗与页签共用 ClanChiefTable，读同一份 past_chiefs 与同一套列宽，
    /// 不另建数据源。世系图与大宗小宗仍是整屏窗，这里只做入口，不嵌画布。
    /// </summary>
    internal sealed class ClanHistoryWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = UiWindow.ReaderInset;
        private const float ToolHeight = UiWindow.ReaderToolHeight;
        private const float Gap = 8f;
        private const float HeadHeight = 36f;
        private const float SubHeight = 20f;

        private static ClanHistoryWindow _instance;

        private Clan _clan;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private Text _head;
        private Text _sub;

        internal static void Open(Clan pClan, Transform pAnchor)
        {
            if (pClan == null || pClan.data == null || pAnchor == null) return;

            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenCardDesign(pAnchor,
                L("cn_clan_history_window", "氏族宗谱"),
                UiWindow.ReaderWidth(pAnchor, DesignWidth), DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            ClanHistoryWindow shell = window.gameObject.AddComponent<ClanHistoryWindow>();
            shell._window = window;
            shell._clan = pClan;
            _instance = shell;

            UiNativeReader.Apply(window);
            shell.Build();
            shell.Render(true);
        }

        internal static void Close()
        {
            ClanHistoryWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build()
        {
            float width = _window.ContentWidth - PageInset * 2f;

            _head = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderTitleSize,
                TextAnchor.UpperLeft, UiPalette.ReaderGold, PageInset, 0f, width, 1f, UiFontRole.Title);
            _head.name = "cn_clan_history_head";

            _sub = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderDetailSize,
                TextAnchor.UpperLeft, UiPalette.ReaderMuted, PageInset, 0f, width, 1f);
            _sub.name = "cn_clan_history_sub";

            Tool("lineage", L("cn_clan_history_tree", "世系图"), OpenLineage);
            Tool("tree", L("cn_clan_tree_tab", "大宗小宗"), OpenTree);

            UiKit.Hairline(_window.Content, PageInset, 0f, width, UiPalette.Rule)
                .name = "cn_clan_history_rule";

            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, 0f, 0f,
                "cn_clan_history_window_scroll", 20f);
            _column = _scroll.content;
            Image sheet = _scroll.scroll.viewport.GetComponent<Image>();
            sheet.color = UiPalette.ReaderSheet;
        }

        private Button Tool(string pName, string pLabel, UnityAction pAction)
        {
            Button button = UiKit.Plate(_window.Content, "cn_clan_history_tool_" + pName, pLabel,
                0f, 0f, 80f, ToolHeight, pAction, UiPalette.ReaderText, UiPalette.ReaderDetailSize);
            UiNativeReader.StyleButton(button);
            return button;
        }

        private void Render(bool pResetScroll)
        {
            if (_window == null || _column == null || _clan == null) return;

            int count;
            int deepest;
            ClanChiefTable.Summary(_clan, out count, out deepest);

            _window.SetTitle(L("cn_clan_history_window", "氏族宗谱"));
            _head.text = ClanName();
            _sub.text = L("cn_clan_history_window", "氏族宗谱") + "  ·  " + string.Format(
                L("cn_lineage_card_summary", "已记录 {0} 人 · 传 {1} 世"),
                count, Mathf.Max(1, deepest));

            Layout();

            UiKit.Clear(_column);
            ClanChiefTable.TableData table = ClanChiefTable.Build(_clan, _scroll.ListWidth);
            ClanChiefTable.Writer writer = new ClanChiefTable.Writer(_column, _scroll.ListWidth,
                ClanHistoryTab.OpenActor, Locate, true);

            if (table.has_chiefs)
            {
                writer.Header();
                for (int i = 0; i < table.rows.Count; i++) writer.Row(table.rows[i]);
                if (!table.HasAny) writer.Empty();
            }
            else
            {
                writer.Empty();
            }

            writer.Divider();
            writer.Footer(L("cn_clan_history_overview", "宗子概况"),
                string.Format(L("cn_clan_history_chiefs_count", "{0} 位"), Count(table))
                + "  ·  " + L("cn_clan_history_founder", "始祖") + " " + FounderName(),
                UiPalette.ReaderMuted, null);

            writer.Footer(L("cn_clan_history_tree", "世系图"),
                LineageEntryHint(),
                UiPalette.ReaderText, OpenLineage);

            writer.Footer(L("cn_clan_tree_tab", "大宗小宗"),
                L("cn_clan_history_tree_hint", "分宗树 · 以本宗为中心"),
                UiPalette.ReaderText, OpenTree);

            UiKit.ApplyFont(_window.Content);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            if (pResetScroll) _scroll.ResetToTop();
        }

        private static int Count(ClanChiefTable.TableData pTable)
        {
            int chiefs = 0;
            if (pTable == null || pTable.rows == null) return chiefs;
            for (int i = 0; i < pTable.rows.Count; i++)
            {
                if (!pTable.rows[i].acting) chiefs++;
            }
            return chiefs;
        }

        private void Layout()
        {
            float width = _window.ContentWidth - PageInset * 2f;
            float y = 6f;

            UiKit.TopLeft(_head.rectTransform, PageInset, y, width, HeadHeight);
            y += HeadHeight;

            UiKit.TopLeft(_sub.rectTransform, PageInset, y, width, SubHeight);
            y += SubHeight + Gap;

            List<Button> tools = new List<Button>();
            foreach (string name in new[] { "lineage", "tree" })
                tools.Add(Find<Button>("cn_clan_history_tool_" + name));
            y = PlaceTools(tools, y, width) + Gap;

            UiKit.TopLeft(_window.Content.Find("cn_clan_history_rule") as RectTransform,
                PageInset, y, width, UiPalette.LineHeight);
            y += Gap;

            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset, y, width,
                _window.ContentHeight - y - 12f);
            _scroll.SetSource(_window.Content, y + 12f);
        }

        private float PlaceTools(IEnumerable<Button> pButtons, float pY, float pWidth)
        {
            float x = 0f;
            foreach (Button button in pButtons)
            {
                if (button == null || !button.gameObject.activeSelf) continue;
                Text text = button.GetComponentInChildren<Text>();
                float width = Mathf.Min(pWidth, Mathf.Max(36f, Mathf.Ceil(text.preferredWidth) + 24f));
                if (x > 0f && x + width > pWidth) { x = 0f; pY += ToolHeight + Gap; }
                UiKit.TopLeft(button.transform as RectTransform, PageInset + x, pY, width, ToolHeight);
                UiKit.TopLeft(text.rectTransform, 6f, 2f, width - 12f, ToolHeight - 4f);
                x += width + Gap;
            }
            return pY + ToolHeight;
        }

        private void Update()
        {
            // 换族或氏族窗口关闭时一起收掉，避免留在屏幕上报旧数据。
            if (_window == null || _clan == null || _clan.data == null) { Close(); return; }
            if (SelectedMetas.selected_clan != _clan) Close();
        }

        private string ClanName()
        {
            string name = _clan == null ? null : _clan.name;
            return string.IsNullOrEmpty(name) ? L("cn_clan_history_window", "氏族宗谱") : name;
        }

        private string FounderName()
        {
            string founder = _clan == null || _clan.data == null ? null : _clan.data.founder_actor_name;
            return string.IsNullOrEmpty(founder) ? "—" : founder;
        }

        private void OpenLineage()
        {
            if (_window == null || _window.Content == null || _clan == null) return;
            ClanLineageWindow.Open(_clan, _window.Content, ClanHistoryTab.OpenActor, -1L);
        }

        /// <summary>
        /// 入口副标题必须与图里的起手态一致：单系族开进去就是父系图，双系族（精灵等平权）
        /// 开进去是全血缘图。两处都读 ClanChiefTable.TryResolveDescent 与 DefaultAgnaticView，
        /// 不在这里另猜一套。
        /// </summary>
        private string LineageEntryHint()
        {
            DescentLaw law;
            bool has_law = ClanChiefTable.TryResolveDescent(_clan, out law);
            return LineageRuleCore.DefaultAgnaticView(has_law, law)
                ? L("cn_clan_history_lineage_hint", "整屏画布 · 默认父系")
                : L("cn_clan_history_lineage_hint_all", "整屏画布 · 双系全族");
        }

        private void OpenTree()
        {
            if (_window == null || _window.Content == null || _clan == null) return;
            ClanTreeWindow.Open(_clan, _window.Content);
        }

        private void Locate(long pActorId)
        {
            // 宽窗里定位等同于点名进图：复用页签那条已经验证过的路径。
            ClanHistoryTab.LocateMember(pActorId);
        }

        private T Find<T>(string pName) where T : Component
        {
            if (_window == null || _window.Content == null) return null;
            Transform found = _window.Content.Find(pName);
            return found == null ? null : found.GetComponent<T>();
        }

        private static string L(string pKey, string pFallback)
        {
            string text = LocalizedTextManager.getText(pKey);
            return string.IsNullOrEmpty(text) || text == pKey ? pFallback : text;
        }
    }
}
