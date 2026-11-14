using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 传承核查的独立宽窗（形态 B，2026-11-09 用户 m01256 拍板）。
    ///
    /// 王国窗口里的「传承」页签原样保留，只在页脚加一行「宽窗」入口；
    /// 本窗与页签共用 LineageReport 与 KingdomLineageTable，同一份账本、同一套列宽，
    /// 不另建数据源。活着按 Kingdom 构建（与页签逐字一致），亡国/失载退账本历史视图。
    /// </summary>
    internal sealed class KingdomLineageWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = UiWindow.ReaderInset;
        private const float ToolHeight = UiWindow.ReaderToolHeight;
        private const float Gap = 8f;
        private const float HeadHeight = 36f;
        private const float SubHeight = 20f;

        private static KingdomLineageWindow _instance;

        private long _kingdomId = -1L;
        private DynastyScope _scope = DynastyScope.Current;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private Text _head;
        private Text _sub;

        internal static void Open(long pKingdomId, Transform pAnchor)
        {
            if (pKingdomId < 0L || pAnchor == null) return;

            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenCardDesign(pAnchor,
                L("cn_kingdom_lineage_window", "传承核查"),
                UiWindow.ReaderWidth(pAnchor, DesignWidth), DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            KingdomLineageWindow shell = window.gameObject.AddComponent<KingdomLineageWindow>();
            shell._window = window;
            shell._kingdomId = pKingdomId;
            _instance = shell;

            UiNativeReader.Apply(window);
            shell.Build();
            shell.Render(true);
        }

        internal static void Close()
        {
            KingdomLineageWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build()
        {
            float width = _window.ContentWidth - PageInset * 2f;

            _head = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderTitleSize,
                TextAnchor.UpperLeft, UiPalette.ReaderGold, PageInset, 0f, width, 1f, UiFontRole.Title);
            _head.name = "cn_kingdom_lineage_head";

            _sub = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderDetailSize,
                TextAnchor.UpperLeft, UiPalette.ReaderMuted, PageInset, 0f, width, 1f);
            _sub.name = "cn_kingdom_lineage_sub";

            Tool("scope", L("cn_ledger_scope", "范围"), ToggleScope);
            Tool("chronicle", L("cn_kingdom_lineage_chronicle", "本纪"), OpenChronicle);
            Tool("country", L("cn_kingdom_lineage_country", "国史"), OpenCountry);
            Tool("export", L("cn_ledger_export", "导出文本"), Export);

            UiKit.Hairline(_window.Content, PageInset, 0f, width, UiPalette.Rule)
                .name = "cn_kingdom_lineage_rule";

            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, 0f, 0f,
                "cn_kingdom_lineage_window_scroll", 20f);
            _column = _scroll.content;
            Image sheet = _scroll.scroll.viewport.GetComponent<Image>();
            sheet.color = UiPalette.ReaderSheet;
        }

        private Button Tool(string pName, string pLabel, UnityAction pAction)
        {
            Button button = UiKit.Plate(_window.Content, "cn_kingdom_lineage_tool_" + pName, pLabel,
                0f, 0f, 80f, ToolHeight, pAction, UiPalette.ReaderText, UiPalette.ReaderDetailSize);
            UiNativeReader.StyleButton(button);
            return button;
        }

        private void Render(bool pResetScroll)
        {
            if (_window == null || _column == null) return;

            Kingdom live = Live();
            LedgerSummary summary;
            List<LedgerRow> rows = live != null
                ? LineageReport.Build(live, out summary, _scope)
                : LineageReport.BuildHistory(_kingdomId, out summary, _scope);

            _window.SetTitle(L("cn_kingdom_lineage_window", "传承核查"));
            _head.text = Title();
            _sub.text = L("cn_kingdom_lineage_sub", "国家传承核查") + "  ·  "
                + (_scope == DynastyScope.All
                    ? L("cn_ledger_scope_all", "历代全史")
                    : L("cn_ledger_scope_current", "本朝"))
                + "  ·  " + summary.total + " " + L("cn_kingdom_lineage_reigns", "任");

            Layout();

            UiKit.Clear(_column);
            KingdomLineageTable.Writer writer = new KingdomLineageTable.Writer(_column, _scroll.ListWidth, true, rows);
            writer.Header(L("cn_ledger_header_name", "帝系"),
                L("cn_ledger_header_relation", "承继"));

            if (rows.Count == 0)
                writer.Empty(L("cn_ledger_empty", "尚无继位记录"));

            int last_dynasty = 0;
            foreach (LedgerRow row in rows)
            {
                if (_scope == DynastyScope.All && row.recorded && row.dynastyFirst
                    && row.dynastyIndex != last_dynasty)
                {
                    writer.DynastyRow(row);
                    last_dynasty = row.dynastyIndex;
                }

                writer.Row(row, OpenLineage);
            }

            writer.Divider();

            writer.Footer(L("cn_ledger_overview", "传承概况"), summary.ShortText(),
                UiPalette.ReaderMuted, null);

            // 双击进宗谱必须有可见提示：只挂 tooltip 的话，不悬停就发现不了（D167）。
            writer.Footer(L("cn_ledger_entry", "宗谱"),
                L("cn_ledger_entry_hint", "双击任一行 · 展开世系"),
                UiPalette.ReaderMuted, null);

            writer.Footer(L("cn_ledger_scope", "范围"),
                _scope == DynastyScope.All
                    ? L("cn_ledger_scope_all", "历代全史")
                    : L("cn_ledger_scope_current", "本朝"),
                UiPalette.ReaderGold, ToggleScope);

            writer.Footer(L("cn_kingdom_lineage_chronicle", "本纪"),
                L("cn_kingdom_lineage_chronicle_hint", "整屏卷轴 · 逐年编年"),
                UiPalette.ReaderText, OpenChronicle);

            writer.Footer(L("cn_kingdom_lineage_country", "国史"),
                L("cn_kingdom_lineage_country_hint", "沿革 · 国号 · 亡国"),
                UiPalette.ReaderText, OpenCountry);

            bool canExport = live != null && live.data != null;
            if (canExport)
                writer.Footer(L("cn_ledger_export", "导出文本"),
                    L("cn_ledger_export_hint", "写入存档目录"), UiPalette.ReaderText, Export);
            else
                writer.Footer(L("cn_ledger_export", "导出文本"),
                    L("cn_ledger_export_dead", "亡国后只读"), UiPalette.ReaderMuted, null);

            UiKit.ApplyFont(_window.Content);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            if (pResetScroll) _scroll.ResetToTop();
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
            foreach (string name in new[] { "scope", "chronicle", "country", "export" })
                tools.Add(Find<Button>("cn_kingdom_lineage_tool_" + name));
            y = PlaceTools(tools, y, width) + Gap;

            UiKit.TopLeft(_window.Content.Find("cn_kingdom_lineage_rule") as RectTransform,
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

        private Kingdom Live()
        {
            if (World.world == null || World.world.kingdoms == null) return null;
            Kingdom kingdom = World.world.kingdoms.get(_kingdomId);
            if (kingdom == null && !Config.disable_db) kingdom = World.world.kingdoms.db_get(_kingdomId);
            return kingdom != null && kingdom.data != null ? kingdom : null;
        }

        private string Title()
        {
            CountryRecord record;
            if (LineageLedger.TryGetCountry(_kingdomId, out record) && record != null)
            {
                string name = CountryHistoryWindow.CountryName(record);
                if (!string.IsNullOrEmpty(name)) return name;
            }

            Kingdom live = Live();
            if (live != null && !string.IsNullOrEmpty(live.name)) return live.name;
            return L("cn_kingdom_lineage_unknown", "无考之国");
        }

        private void ToggleScope()
        {
            _scope = _scope == DynastyScope.All ? DynastyScope.Current : DynastyScope.All;
            Render(true);
        }

        private void OpenChronicle()
        {
            if (_window == null || _window.Content == null) return;
            ChronicleWindow.OpenHistory(_kingdomId, _window.Content, _scope);
        }

        private void OpenCountry()
        {
            if (_window == null || _window.Content == null) return;
            CountryHistoryWindow.Open(_kingdomId, _window.Content);
        }

        /// <summary>双击一任进宗谱：与页签、本纪共用 <see cref="LineageEntry"/>（D167）。</summary>
        private void OpenLineage(LedgerRow pRow)
        {
            if (_window == null || _window.Content == null) return;
            LineageEntry.Open(pRow, _window.Content, "纪略宽窗");
        }

        private void Export()
        {
            Kingdom live = Live();
            if (live == null)
            {
                WorldTip.showNowTop(L("cn_ledger_export_dead", "亡国后只读"), false);
                return;
            }

            string path = LineageReport.Export(live, _scope);
            if (string.IsNullOrEmpty(path))
            {
                WorldTip.showNowTop("导出失败，详见日志", false);
                return;
            }

            WorldTip.showNowTop("已导出：" + path, false);
            Debug.Log("[CN_Lineage] 宽窗传承核查导出：" + path);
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
