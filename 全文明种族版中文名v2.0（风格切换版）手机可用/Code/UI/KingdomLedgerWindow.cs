using System.Collections.Generic;
using System.Text;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「传承核查」整屏窗（王国侧）。
    ///
    /// 与 KingdomLineageTab 同源（LineageReport.Build），但版面按样稿重排：卷首一行
    /// 「八 任 · 六 世 · 一百八十年」，三列表头，每人两行（姓名+名号+关系 / 在位区间），
    /// 行尾箭头展开在位纪略，页脚是传承概况与金色的导出条。
    ///
    /// 之所以要另开一扇窗：原版王国窗口右栏只有 268 宽，两行式行 + 三列右对齐在那里
    /// 一定互相压，缩小到 1 行又回不到样稿的节奏。
    /// </summary>
    internal sealed class KingdomLedgerWindow : MonoBehaviour
    {
        private const float DesignWidth = 720f;
        private const float DesignHeight = 840f;

        private const string ScrollName = "cn_ledger_scroll";

        // 字号按 720 宽的设计页重排：UI 套件的 9/8/7 是 268 宽原版栏的字号，
        // 直接搬进整屏页会小四成（字高只有页宽的 1.4%，样稿约 2%）。
        private const int SizeHead = 12;
        private const int SizeHeader = 11;
        private const int SizeName = 15;
        private const int SizeBody = 12;
        private const int SizeSmall = 11;
        private const int SizeNote = 10;

        private const float HeadHeight = 96f;
        private const float FooterHeight = 28f;
        private const float RowHeight = 48f;
        private const float StatsHeight = 86f;
        private const float IconSlot = 28f;
        private const float IconSize = 18f;
        private const float RelationWidth = 104f;
        private const float RegnalWidth = 104f;
        private const float ChevronWidth = 18f;
        private const float SealSize = 48f;

        private static readonly Color RowBand = new Color(0f, 0f, 0f, 0.16f);
        private static readonly Color HeadBand = new Color(0f, 0f, 0f, 0.32f);
        private static readonly Color Hair = new Color(1f, 1f, 1f, 0.12f);
        private static readonly Color StatsBand = new Color(0f, 0f, 0f, 0.26f);
        private static readonly Color ExportBand = new Color(0.55f, 0.45f, 0.2f, 0.22f);

        private static readonly string[] Digits = { "零", "一", "二", "三", "四", "五", "六", "七", "八", "九" };
        private static readonly string[] Units = { "", "十", "百", "千" };

        private static KingdomLedgerWindow _instance;

        private Kingdom _kingdom;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;

        private readonly HashSet<string> _expanded = new HashSet<string>();
        private long _expanded_kingdom = -1L;
        private int _row_index;

        internal static bool IsOpen { get { return _instance != null; } }

        internal static void Open(Kingdom pKingdom, Transform pAnchor)
        {
            if (pKingdom == null || pKingdom.data == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._kingdom == pKingdom)
                {
                    _instance.Render(false);
                    return;
                }
                Close();
            }

            UiWindow window = UiWindow.OpenCardDesign(pAnchor, BuildTitle(pKingdom), DesignWidth, DesignHeight,
                delegate { _instance = null; });
            if (window == null) return;

            KingdomLedgerWindow shell = window.gameObject.AddComponent<KingdomLedgerWindow>();
            shell._window = window;
            shell._kingdom = pKingdom;
            _instance = shell;

            shell.Build();
            shell.Render(true);
        }

        internal static void Close()
        {
            KingdomLedgerWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private static string BuildTitle(Kingdom pKingdom)
        {
            string name = pKingdom.name;
            if (string.IsNullOrEmpty(name)) name = "?";
            return name + " · " + ClanLineageCanvas.L("cn_ledger_title", "传承核查");
        }

        private void Update()
        {
            if (_kingdom == null || _kingdom.data == null)
            {
                Close();
                return;
            }

            // 换选王国时留在这一朝的账上没有意义，跟着关掉。
            Kingdom selected = SelectedMetas.selected_kingdom;
            if (selected != null && selected != _kingdom) Close();
        }

        private void Build()
        {
            Transform root = _window.Content;
            float width = _window.ContentWidth;
            float height = _window.ContentHeight;

            // 卷首与表头钉在窗根上：放进列表里会跟着滚走，顶上还会空出一条 HeadHeight 的带子。
            BuildHeadLine(root, width);
            BuildHeader(root, width);

            float list_top = HeadHeight;
            float list_height = Mathf.Max(140f, height - list_top - FooterHeight * 2f - 8f);

            _scroll = ClanScrollList.Create(root, _window.Content, width,
                list_top + FooterHeight * 2f + 8f, 1f, ScrollName);
            RectTransform host = _scroll.transform as RectTransform;
            if (host != null) UiKit.TopLeft(host, 0f, list_top, width, list_height);
            _column = _scroll.transform.Find("cn_scroll_viewport/cn_scroll_content");

            BuildFooters(root, width, height);

            // 朱印最后画：卷首小字与表头都在它左边，印章压在最上层才不会被表头的底色盖掉。
            UiSeal.Draw(root, width - SealSize - 4f, 2f, SealSize, ClanLineageCanvas.L("cn_seal_clan", "宗正之印"));
        }

        private void BuildFooters(Transform pRoot, float pWidth, float pHeight)
        {
            float overview_y = pHeight - FooterHeight * 2f - 4f;
            float export_y = pHeight - FooterHeight - 2f;

            UiKit.Hairline(pRoot, 0f, overview_y - 2f, pWidth, Hair);

            Text overview_name = UiKit.TextAt(pRoot,
                ClanLineageCanvas.L("cn_ledger_overview", "传承概况"),
                SizeBody, TextAnchor.MiddleLeft, UiPalette.Muted, 6f, overview_y, 140f, FooterHeight);
            overview_name.raycastTarget = false;

            _overview_value = UiKit.TextAt(pRoot, string.Empty, SizeBody,
                TextAnchor.MiddleRight, UiPalette.Muted, 150f, overview_y, pWidth - 156f, FooterHeight);
            _overview_value.raycastTarget = false;

            GameObject export = new GameObject("cn_ledger_export", typeof(RectTransform), typeof(Image), typeof(Button));
            export.transform.SetParent(pRoot, false);
            RectTransform rect = export.GetComponent<RectTransform>();
            UiKit.TopLeft(rect, 0f, export_y, pWidth, FooterHeight);

            Image fill = export.GetComponent<Image>();
            fill.color = ExportBand;

            Button button = export.GetComponent<Button>();
            button.targetGraphic = fill;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiPalette.PlateTint();
            button.onClick.AddListener(Export);

            Text name = UiKit.TextAt(export.transform,
                ClanLineageCanvas.L("cn_ledger_export", "导出文本"),
                SizeBody, TextAnchor.MiddleLeft, UiPalette.Gold, 6f, 0f, 160f, FooterHeight);
            name.raycastTarget = false;

            Text value = UiKit.TextAt(export.transform,
                ClanLineageCanvas.L("cn_ledger_export_hint", "写入存档目录"),
                SizeBody, TextAnchor.MiddleRight, UiPalette.Gold, pWidth - 246f, 0f, 240f, FooterHeight);
            value.raycastTarget = false;
        }

        private Text _head_text;
        private Text _overview_value;

        internal void Render(bool pResetScroll)
        {
            if (_window == null || _column == null) return;

            Kingdom kingdom = _kingdom;
            if (kingdom == null || kingdom.data == null)
            {
                Close();
                return;
            }

            if (LocalizedTextManager.current_font != null) FindFont(_window.Content);

            long kingdom_id = kingdom.getID();
            if (kingdom_id != _expanded_kingdom)
            {
                _expanded.Clear();
                _expanded_kingdom = kingdom_id;
            }

            UiKit.Clear(_column);
            _row_index = 0;

            float width = _window.ContentWidth;
            LedgerSummary summary;
            List<LedgerRow> rows = LineageReport.Build(kingdom, out summary);

            if (_head_text != null) _head_text.text = HeadText(summary, rows);
            AddRows(width, rows);

            if (rows.Count == 0)
            {
                Text empty = UiKit.TextAt(_column, ClanLineageCanvas.L("cn_ledger_empty", "尚无继位记录"),
                    SizeBody, TextAnchor.MiddleLeft, UiPalette.Muted, 8f, 10f, width - 16f, 24f);
                empty.raycastTarget = false;
            }

            if (_overview_value != null) _overview_value.text = summary.ShortText();

            RectTransform content = _column as RectTransform;
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            if (pResetScroll && _scroll != null) _scroll.ResetToTop();
        }

        private void BuildHeadLine(Transform pRoot, float pWidth)
        {
            _head_text = UiKit.TextAt(pRoot, string.Empty, SizeHead, TextAnchor.MiddleLeft,
                UiPalette.Muted, 6f, 10f, pWidth * 0.6f, 20f);
            _head_text.raycastTarget = false;
        }

        private void BuildHeader(Transform pRoot, float pWidth)
        {
            GameObject band = new GameObject("cn_ledger_header", typeof(RectTransform), typeof(Image));
            band.transform.SetParent(pRoot, false);
            RectTransform rect = band.GetComponent<RectTransform>();
            UiKit.TopLeft(rect, 0f, 64f, pWidth, 26f);

            Image fill = band.GetComponent<Image>();
            fill.color = HeadBand;
            fill.raycastTarget = false;

            UiKit.Hairline(rect, 0f, 25f, pWidth, UiPalette.Rule);

            Text name = UiKit.TextAt(rect,
                ClanLineageCanvas.L("cn_ledger_header_name", "国王 · 在位"),
                SizeHeader, TextAnchor.MiddleLeft, UiPalette.Gold, 2f, 0f, IconSlot + 140f, 26f);
            name.raycastTarget = false;

            float regnal_x = pWidth - ChevronWidth - RelationWidth - RegnalWidth;
            Text regnal = UiKit.TextAt(rect,
                ClanLineageCanvas.L("cn_ledger_header_regnal", "名号"),
                SizeHeader, TextAnchor.MiddleLeft, UiPalette.Gold, regnal_x + 4f, 0f, RegnalWidth, 26f);
            regnal.raycastTarget = false;

            Text relation = UiKit.TextAt(rect,
                ClanLineageCanvas.L("cn_ledger_header_relation", "与前任关系"),
                SizeHeader, TextAnchor.MiddleRight, UiPalette.Gold,
                pWidth - ChevronWidth - RelationWidth - 2f, 0f, RelationWidth, 26f);
            relation.raycastTarget = false;
        }

        /// <summary>卷首小字：任数 / 世数 / 年数，全写汉字，与样稿「八 任 · 六 世 · 一百八十年」同调。</summary>
        private static string HeadText(LedgerSummary pSummary, List<LedgerRow> pRows)
        {
            int years = 0;
            if (pRows != null && pRows.Count > 0)
            {
                int first = pRows[0].year;
                int last = pRows[pRows.Count - 1].reignUntil;
                if (last <= 0) last = pRows[pRows.Count - 1].year;
                years = Mathf.Max(0, last - first);
            }

            return string.Format(ClanLineageCanvas.L("cn_ledger_head", "{0} 任 · {1} 世 · {2} 年"),
                Cn(pSummary.total), Cn(pSummary.spans), Cn(years));
        }

        private void AddRows(float pWidth, List<LedgerRow> pRows)
        {
            if (pRows == null) return;

            for (int i = 0; i < pRows.Count; i++)
            {
                LedgerRow row = pRows[i];
                bool expanded = row.recorded && _expanded.Contains(RowKey(row));
                AddRow(pWidth, row, expanded);
            }
        }

        private void AddRow(float pWidth, LedgerRow pRow, bool pExpanded)
        {
            float height = pExpanded ? RowHeight + StatsHeight : RowHeight;

            RectTransform rect = CreateLine(pWidth, height, height);

            Image band = rect.gameObject.AddComponent<Image>();
            band.color = _row_index % 2 == 0 ? RowBand : new Color(0f, 0f, 0f, 0f);
            band.raycastTarget = pRow.recorded;
            _row_index++;

            UiKit.Hairline(rect, 4f, RowHeight - 1f, pWidth - 8f, Hair);

            float regnal_x = pWidth - ChevronWidth - RelationWidth - RegnalWidth;
            float name_width = Mathf.Max(60f, regnal_x - IconSlot - 8f);

            AddIcon(rect, KingdomLineageTab.RowIcon(pRow), KingdomLineageTab.MarkerColor(pRow));

            Color name_color = pRow.recorded ? UiPalette.Text : UiPalette.Muted;
            Text name = UiKit.TextAt(rect, pRow.KingText, SizeName, TextAnchor.MiddleLeft,
                name_color, IconSlot, 5f, name_width, 24f);
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            name.raycastTarget = false;

            if (!string.IsNullOrEmpty(pRow.regnal))
            {
                Text regnal = UiKit.TextAt(rect, pRow.regnal, SizeBody, TextAnchor.MiddleLeft,
                    UiPalette.Gold, regnal_x + 4f, 6f, RegnalWidth - 6f, 24f);
                regnal.horizontalOverflow = HorizontalWrapMode.Overflow;
                regnal.raycastTarget = false;
            }

            Text relation = UiKit.TextAt(rect, pRow.relation, SizeBody, TextAnchor.MiddleRight,
                pRow.isFirst ? UiPalette.Gold : UiPalette.Muted,
                pWidth - ChevronWidth - RelationWidth - 2f, 6f, RelationWidth, 24f);
            relation.horizontalOverflow = HorizontalWrapMode.Overflow;
            relation.raycastTarget = false;

            Text period = UiKit.TextAt(rect, pRow.ReignText, SizeSmall, TextAnchor.MiddleLeft,
                UiPalette.Muted, IconSlot, 27f, pWidth - IconSlot - 30f, 17f);
            period.raycastTarget = false;

            if (pRow.recorded)
            {
                Text chevron = UiKit.TextAt(rect, pExpanded ? "▼" : "▲", SizeNote,
                    TextAnchor.MiddleCenter, pRow.isFirst ? UiPalette.Gold : UiPalette.Muted,
                    pWidth - ChevronWidth - 2f, 5f, ChevronWidth, 24f);
                chevron.raycastTarget = false;

                Button hit = rect.gameObject.AddComponent<Button>();
                hit.targetGraphic = band;
                hit.transition = Selectable.Transition.None;
                LedgerRow target = pRow;
                hit.onClick.AddListener(delegate { Toggle(target); });
            }

            if (pExpanded) AddStats(rect, pRow, pWidth);
        }

        private void AddStats(RectTransform pRow, LedgerRow pLedgerRow, float pWidth)
        {
            float top = RowHeight;
            float x = IconSlot;
            float w = Mathf.Max(80f, pWidth - x - 12f);

            GameObject band_object = new GameObject("cn_ledger_stats", typeof(RectTransform), typeof(Image));
            band_object.transform.SetParent(pRow, false);
            RectTransform band_rect = band_object.GetComponent<RectTransform>();
            UiKit.TopLeft(band_rect, 0f, top, pWidth, StatsHeight);
            Image band_image = band_object.GetComponent<Image>();
            band_image.color = StatsBand;
            band_image.raycastTarget = false;

            if (!pLedgerRow.hasReignStats)
            {
                Text unknown = UiKit.TextAt(pRow, ReignStatsText.Unknown(), SizeSmall,
                    TextAnchor.MiddleLeft, UiPalette.Muted, x, top + 8f, w, 18f);
                unknown.raycastTarget = false;
                return;
            }

            StatLine(pRow, "疆域　" + ReignStatsText.Cities(pLedgerRow.startCities, pLedgerRow.endCities), x, top + 6f, w, UiPalette.Text);
            StatLine(pRow, "　　　" + ReignStatsText.Population(pLedgerRow.startPopulation, pLedgerRow.endPopulation), x, top + 24f, w, UiPalette.Text);
            StatLine(pRow, ReignStatsText.Wars(pLedgerRow.warsWon, pLedgerRow.warsLost, pLedgerRow.warsPeace, pLedgerRow.warsOngoing), x, top + 42f, w, UiPalette.Text);
            StatLine(pRow, ReignStatsText.Losses(pLedgerRow.deadOurs, pLedgerRow.deadTheirs), x, top + 60f, w, UiPalette.Muted);
        }

        private void StatLine(RectTransform pParent, string pText, float pX, float pY, float pWidth, Color pColor)
        {
            Text text = UiKit.TextAt(pParent, pText, SizeSmall, TextAnchor.MiddleLeft, pColor,
                pX, pY, pWidth, 18f);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
        }

        private void AddIcon(RectTransform pRow, string pPath, Color pColor)
        {
            if (string.IsNullOrEmpty(pPath)) return;

            Sprite sprite = SpriteTextureLoader.getSprite(pPath);
            if (sprite == null) return;

            GameObject icon = new GameObject("cn_ledger_icon", typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(pRow, false);
            RectTransform rect = icon.GetComponent<RectTransform>();
            UiKit.TopLeft(rect, 4f, (RowHeight - IconSize) * 0.5f, IconSize, IconSize);

            Image image = icon.GetComponent<Image>();
            image.sprite = sprite;
            image.color = pColor;
            image.raycastTarget = false;
        }

        private RectTransform CreateLine(float pWidth, float pY, float pHeight)
        {
            GameObject line = new GameObject("cn_ledger_line", typeof(RectTransform), typeof(LayoutElement));
            line.transform.SetParent(_column, false);

            RectTransform rect = line.GetComponent<RectTransform>();
            UiKit.TopLeft(rect, 0f, pY, pWidth, pHeight);

            LayoutElement layout = line.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;

            return rect;
        }

        private void Toggle(LedgerRow pRow)
        {
            string key = RowKey(pRow);
            if (!_expanded.Add(key)) _expanded.Remove(key);
            Render(false);
        }

        /// <summary>展开状态按「王 + 在位起始年 + 席位」记：一个人复辟两次时两条记录各折各的。</summary>
        private static string RowKey(LedgerRow pRow)
        {
            return pRow.toId + "|" + pRow.year + "|" + pRow.index;
        }

        private void Export()
        {
            string path = LineageReport.Export(_kingdom);
            if (string.IsNullOrEmpty(path))
            {
                WorldTip.showNowTop("导出失败，详见日志", false);
                return;
            }

            WorldTip.showNowTop("已导出：" + path, false);
            Debug.Log("[CN_Ledger] 传承核查导出：" + path);
        }

        /// <summary>0..9999 的汉字写法。卷首那一行全部用它，别混阿拉伯数字。</summary>
        internal static string Cn(int pValue)
        {
            if (pValue <= 0) return Digits[0];
            if (pValue >= 10000) return pValue.ToString();

            string digits = pValue.ToString();
            StringBuilder builder = new StringBuilder();
            bool pending_zero = false;

            for (int i = 0; i < digits.Length; i++)
            {
                int digit = digits[i] - '0';
                int unit = digits.Length - 1 - i;

                if (digit == 0)
                {
                    pending_zero = true;
                    continue;
                }

                if (pending_zero && builder.Length > 0) builder.Append(Digits[0]);
                pending_zero = false;

                // 十二、十三 不写「一十二」，但 一百一十二 里的「一十」要留。
                if (!(digit == 1 && unit == 1 && builder.Length == 0)) builder.Append(Digits[digit]);
                builder.Append(Units[unit]);
            }

            return builder.ToString();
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