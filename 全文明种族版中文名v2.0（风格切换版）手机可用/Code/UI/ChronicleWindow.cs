using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 本纪：整屏卷轴，一任一卷，卷内按年编次。
    ///
    /// 与「传承核查」同源（都读 LineageReport.Build），但定位不同：那一页是核对用的简表，
    /// 这里是可以读的史传——卷首有国号、世系、总数，卷内是逐年记事，附卷收权领与无记录者。
    /// 不画朱印（用户 m06845 明确不要），卷面只靠标题、金线与留白分层。
    ///
    /// 复用 UiWindow 的壳与 ClanScrollList 的滚动结构，本文件只做三件事：
    /// 卷首统计、卷次排版、展开/收起/标注/导出四个开关。
    /// </summary>
    internal sealed class ChronicleWindow : MonoBehaviour
    {
        private const float HeadHeight = 64f;
        private const float ToolsHeight = 20f;
        private const float SectionHeight = 22f;
        private const float VolumeHeight = 26f;
        private const float SummaryHeight = 16f;
        private const float EventHeight = 16f;
        private const float AnnotHeight = 18f;
        private const float Indent = 30f;

        private static readonly Color BandColor = new Color(0f, 0f, 0f, 0.14f);
        private static readonly Color EventColor = new Color(0.90f, 0.87f, 0.78f, 1f);

        private static ChronicleWindow _instance;

        private Kingdom _kingdom;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private bool _expand_all;
        private bool _annotate;
        private readonly HashSet<string> _open = new HashSet<string>();

        internal static void Open(Kingdom pKingdom, Transform pAnchor)
        {
            if (pKingdom == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._kingdom == pKingdom)
                {
                    _instance.gameObject.SetActive(true);
                    _instance.transform.SetAsLastSibling();
                    _instance.Render();
                    return;
                }
                Close();
            }

            UiWindow window = UiWindow.Open(pAnchor, Title(pKingdom), delegate { _instance = null; });
            if (window == null) return;

            ChronicleWindow shell = window.gameObject.AddComponent<ChronicleWindow>();
            shell._window = window;
            shell._kingdom = pKingdom;
            _instance = shell;

            shell.Build();
            shell.Render();
        }

        internal static void Close()
        {
            ChronicleWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private static string Title(Kingdom pKingdom)
        {
            LedgerSummary summary;
            LineageReport.Build(pKingdom, out summary);
            string realm = string.IsNullOrEmpty(summary.realm) ? pKingdom.name : summary.realm;
            return realm + L("cn_chronicle_title", "本纪");
        }

        private void Build()
        {
            float width = _window.ContentWidth;

            // 卷首：大字国号与「本纪」，右上角卷数，下面一行统计。
            Text head = UiKit.AnchoredText(_window.Content, string.Empty, UiPalette.TitleSize + 3,
                TextAnchor.MiddleLeft, UiPalette.Gold, 2f, 0f, width - 90f, 26f);
            head.name = "cn_chronicle_head";

            Text extent = UiKit.AnchoredText(_window.Content, string.Empty, UiPalette.DetailSize,
                TextAnchor.MiddleRight, UiPalette.Muted, 0f, 2f, width, 20f);
            extent.name = "cn_chronicle_extent";

            Text stats = UiKit.AnchoredText(_window.Content, string.Empty, UiPalette.DetailSize,
                TextAnchor.MiddleLeft, UiPalette.Muted, 2f, 26f, width - 4f, UiPalette.DetailLine);
            stats.name = "cn_chronicle_stats";

            UiKit.Hairline(_window.Content, 2f, 43f, width - 4f, UiPalette.Rule);

            // 四个开关贴右：展开全卷 / 收起 / 标注 / 导出本纪。
            float exportWidth = 66f;
            float annotateWidth = 50f;
            float collapseWidth = 46f;
            float expandWidth = 62f;
            float x = width - exportWidth;
            UiKit.Plate(_window.Content, "cn_chronicle_export", L("cn_chronicle_export", "导出本纪"),
                x, 45f, exportWidth, ToolsHeight, Export, UiPalette.Gold, UiPalette.DetailSize);

            x -= annotateWidth + 4f;
            UiKit.Plate(_window.Content, "cn_chronicle_annotate", L("cn_chronicle_annotate", "标注"),
                x, 45f, annotateWidth, ToolsHeight, ToggleAnnotate, UiPalette.Text, UiPalette.DetailSize);

            x -= collapseWidth + 4f;
            UiKit.Plate(_window.Content, "cn_chronicle_collapse", L("cn_chronicle_collapse", "收起"),
                x, 45f, collapseWidth, ToolsHeight, CollapseAll, UiPalette.Text, UiPalette.DetailSize);

            x -= expandWidth + 4f;
            UiKit.Plate(_window.Content, "cn_chronicle_expand", L("cn_chronicle_expand", "展开全卷"),
                x, 45f, expandWidth, ToolsHeight, ExpandAll, UiPalette.Text, UiPalette.DetailSize);

            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, HeadHeight, 1f,
                "cn_chronicle_scroll");
            RectTransform host = _scroll.transform as RectTransform;
            if (host != null) UiKit.TopLeft(host, 0f, HeadHeight, width, _window.ContentHeight - HeadHeight);

            _column = _scroll.transform.Find("cn_scroll_viewport/cn_scroll_content");
        }

        private void ExpandAll()
        {
            _expand_all = true;
            _open.Clear();
            Render();
        }

        private void CollapseAll()
        {
            _expand_all = false;
            _open.Clear();
            Render();
        }

        private void ToggleAnnotate()
        {
            _annotate = !_annotate;
            Render();
        }

        private void Export()
        {
            string path = LineageReport.Export(_kingdom);
            if (string.IsNullOrEmpty(path))
            {
                WorldTip.showNowTop(L("cn_chronicle_export_failed", "导出失败，详见日志"), false);
                return;
            }

            WorldTip.showNowTop(L("cn_chronicle_export_done", "已导出：") + path, false);
            Debug.Log("[CN_Lineage] 本纪导出：" + path);
        }

        private void Render()
        {
            if (_column == null || _window == null) return;
            if (LocalizedTextManager.current_font != null) FindFont(_column);

            LedgerSummary summary;
            List<LedgerRow> rows = LineageReport.Build(_kingdom, out summary);

            Text head = _window.Content.Find("cn_chronicle_head").GetComponent<Text>();
            Text extent = _window.Content.Find("cn_chronicle_extent").GetComponent<Text>();
            Text stats = _window.Content.Find("cn_chronicle_stats").GetComponent<Text>();

            string realm = string.IsNullOrEmpty(summary.realm) ? _kingdom.name : summary.realm;
            if (head != null) head.text = realm + L("cn_chronicle_title", "本纪");
            if (extent != null)
                extent.text = string.Format(L("cn_chronicle_extent", "卷之一至卷之{0}"),
                    ChronicleText.Number(Mathf.Max(1, rows.Count)));

            int years = 0;
            if (rows.Count > 0)
            {
                int last = rows[rows.Count - 1].reigning ? Date.getCurrentYear() : rows[rows.Count - 1].year;
                years = Mathf.Max(0, last - rows[0].year);
            }

            if (stats != null)
                stats.text = ChronicleText.Stats(realm, RoyalSurname(rows), summary.spans, rows.Count, years,
                    LastCities(rows), LastPopulation(rows));

            UiKit.Clear(_column);

            bool in_annex = false;
            for (int i = 0; i < rows.Count; i++)
            {
                LedgerRow row = rows[i];
                bool annex = ChronicleText.Annex(row.restored, row.recorded) || (row.generationKnown && row.generation <= 0);
                if (annex != in_annex || i == 0)
                {
                    in_annex = annex;
                    AddSection(_column, _window.ContentWidth - 6f, annex);
                }

                AddVolume(_column, _window.ContentWidth - 6f, row, annex);
            }

            RectTransform content = _column as RectTransform;
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            if (_scroll != null) _scroll.ResetToTop();
        }

        private void AddSection(Transform pParent, float pWidth, bool pAnnex)
        {
            RectTransform row = Row(pParent, pWidth, SectionHeight, Color.clear, null);
            string text = pAnnex ? L("cn_chronicle_annex", "附卷") : L("cn_chronicle_main", "正卷");
            UiKit.AnchoredText(row, text, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                pAnnex ? UiPalette.Seal : UiPalette.Muted, 2f, 0f, 60f, SectionHeight);
            UiKit.Hairline(row, 2f, SectionHeight - 1f, pWidth - 4f, UiPalette.RuleDim);
        }

        private void AddVolume(Transform pParent, float pWidth, LedgerRow pRow, bool pAnnex)
        {
            bool open = _expand_all || (pRow.recorded && _open.Contains(Key(pRow)));
            int events = open && pRow.events != null ? pRow.events.Count : 0;
            bool has_annot = _annotate && !string.IsNullOrEmpty(pRow.posthumousReason);

            float height = VolumeHeight + SummaryHeight + events * EventHeight + (has_annot ? AnnotHeight : 0f);
            string key = Key(pRow);

            RectTransform row = Row(pParent, pWidth, height, BandColor, pRow.recorded
                ? (UnityAction)delegate { Toggle(key); }
                : null);

            // 卷次（竖排的「一世」）+ 名号 + 在位年，右端是继位关系。
            UiKit.AnchoredText(row, ChronicleText.Volume(pRow.generationKnown ? pRow.generation : 0),
                UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Muted, 2f, 0f, 24f, VolumeHeight);

            Text regnal = UiKit.AnchoredText(row, string.IsNullOrEmpty(pRow.regnal) ? pRow.toName : pRow.regnal,
                UiPalette.BodySize, TextAnchor.MiddleLeft,
                pRow.reigning ? UiPalette.Gold : UiPalette.Text, 28f, 0f, pWidth - 200f, VolumeHeight);
            regnal.horizontalOverflow = HorizontalWrapMode.Overflow;

            Text reign = UiKit.AnchoredText(row, pRow.ReignText, UiPalette.DetailSize, TextAnchor.MiddleRight,
                UiPalette.Muted, pWidth - 156f, 0f, 154f, VolumeHeight);
            reign.horizontalOverflow = HorizontalWrapMode.Overflow;

            string summary = string.IsNullOrEmpty(pRow.detail) ? pRow.brief : pRow.detail;
            UiKit.AnchoredText(row, summary ?? string.Empty, UiPalette.DetailSize, TextAnchor.MiddleLeft,
                UiPalette.Muted, Indent, VolumeHeight - 2f, pWidth - Indent - 8f, SummaryHeight);

            if (events > 0)
            {
                for (int i = 0; i < pRow.events.Count; i++)
                {
                    ReignEvent entry = pRow.events[i];
                    string label = ChronicleText.YearLabel(entry.year, pRow.year);
                    RectTransform line = Row(row, pWidth - Indent - 4f, EventHeight, Color.clear, null);
                    RectTransform lineRect = line;
                    UiKit.TopLeft(lineRect, Indent, VolumeHeight + SummaryHeight + i * EventHeight,
                        pWidth - Indent - 4f, EventHeight);

                    UiKit.AnchoredText(line, label, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                        UiPalette.Hint, 2f, 0f, 44f, EventHeight);
                    UiKit.AnchoredText(line, entry.text, UiPalette.DetailSize, TextAnchor.MiddleLeft,
                        EventColor, 50f, 0f, pWidth - Indent - 58f, EventHeight);
                }
            }

            if (has_annot)
            {
                float y = VolumeHeight + SummaryHeight + events * EventHeight;
                UiKit.AnchoredText(row, ChronicleText.Posthumous(pRow.posthumousReason), UiPalette.NoteSize,
                    TextAnchor.MiddleLeft, UiPalette.Hint, Indent, y, pWidth - Indent - 8f, AnnotHeight);
            }
        }

        private void Toggle(string pKey)
        {
            if (_open.Contains(pKey)) _open.Remove(pKey);
            else _open.Add(pKey);
            Render();
        }

        private static string Key(LedgerRow pRow)
        {
            return pRow.toId + ":" + pRow.year + ":" + pRow.index;
        }

        private static RectTransform Row(Transform pParent, float pWidth, float pHeight, Color pColor,
                                         UnityAction pOnClick)
        {
            GameObject go = new GameObject("cn_chronicle_row", typeof(RectTransform), typeof(Image),
                typeof(LayoutElement));
            go.transform.SetParent(pParent, false);

            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, pHeight);

            Image background = go.GetComponent<Image>();
            background.color = pColor;
            background.raycastTarget = pOnClick != null;

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;

            if (pOnClick != null)
            {
                Button button = go.AddComponent<Button>();
                button.targetGraphic = background;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(pOnClick);
            }

            return rect;
        }

        private static string RoyalSurname(List<LedgerRow> pRows)
        {
            for (int i = 0; i < pRows.Count; i++)
            {
                if (!string.IsNullOrEmpty(pRows[i].clanName)) return ShortSurname(pRows[i].clanName);
            }

            return string.Empty;
        }

        private static string ShortSurname(string pClanName)
        {
            if (string.IsNullOrEmpty(pClanName)) return string.Empty;
            string[] tails = { "氏族", "家族", "氏", "家" };
            for (int i = 0; i < tails.Length; i++)
            {
                string tail = tails[i];
                if (pClanName.Length <= tail.Length) continue;
                if (!pClanName.EndsWith(tail)) continue;
                return pClanName.Substring(0, pClanName.Length - tail.Length);
            }

            return pClanName;
        }

        private static int LastCities(List<LedgerRow> pRows)
        {
            for (int i = pRows.Count - 1; i >= 0; i--)
            {
                if (pRows[i].hasReignStats)
                {
                    return pRows[i].reigning ? pRows[i].startCities : pRows[i].endCities;
                }
            }

            return -1;
        }

        private static int LastPopulation(List<LedgerRow> pRows)
        {
            for (int i = pRows.Count - 1; i >= 0; i--)
            {
                if (pRows[i].hasReignStats)
                {
                    return pRows[i].reigning ? pRows[i].startPopulation : pRows[i].endPopulation;
                }
            }

            return -1;
        }

        private static string L(string pKey, string pFallback)
        {
            string text = LocalizedTextManager.getText(pKey);
            return string.IsNullOrEmpty(text) || text == pKey ? pFallback : text;
        }

        private void Update()
        {
            if (_kingdom == null) Close();
            else if (SelectedMetas.selected_kingdom != _kingdom) Close();
        }

        /// <summary>字体晚到：整棵树补挂一次，否则卷面空白（D35 教训）。</summary>
        private static void FindFont(Transform pRoot)
        {
            Text[] labels = pRoot.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i].font == null) labels[i].font = LocalizedTextManager.current_font;
            }
        }
    }
}
