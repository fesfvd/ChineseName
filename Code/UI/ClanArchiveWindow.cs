using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 氏族档案（D153）：「往昔氏族」目录条目的阅读窗。
    ///
    /// 目录仍挂在原版 <c>list_clans</c> 的未启用页签上；本窗口只负责打开之后的版式：
    /// 一条族史（始祖、起讫、规模）与关系边（亲家 / 分家），用自绘楷体/宋体排成原版统计行的行式。
    /// 只读账本，不要求 Clan 存活；关窗不销毁页签，回目录时重新把 list_clans 打开。
    /// </summary>
    internal sealed class ClanArchiveWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = UiWindow.ReaderInset;
        private const float ToolHeight = UiWindow.ReaderToolHeight;
        private const float Gap = 8f;
        private const float StatRowHeight = 34f;
        private const float StatLabelWidth = 170f;
        private const float RelationRowHeight = 30f;

        private static ClanArchiveWindow _instance;

        private long _clanId = -1L;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private Text _head;
        private Text _sub;

        internal static void Open(long pClanId, Transform pAnchor)
        {
            if (pClanId < 0L || pAnchor == null) return;
            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenCardDesign(pAnchor, L("cn_clan_archive_title", "氏族档案"),
                UiWindow.ReaderWidth(pAnchor, DesignWidth), DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            ClanArchiveWindow shell = window.gameObject.AddComponent<ClanArchiveWindow>();
            shell._window = window;
            shell._clanId = pClanId;
            _instance = shell;

            UiNativeReader.Apply(window);
            shell.Build();
            shell.Render();
        }

        internal static void Close()
        {
            ClanArchiveWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        /// <summary>关本窗回往昔氏族宽窗。先开后关：锚点取自本窗内容，销毁前锚点必须还有效。</summary>
        internal static void OpenIndex()
        {
            Transform anchor = _instance != null && _instance._window != null
                ? _instance._window.Content
                : null;
            ClanIndexWindow.Open(anchor);
            Close();
        }

        private void Build()
        {
            float width = _window.ContentWidth - PageInset * 2f;
            _head = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderTitleSize,
                TextAnchor.UpperLeft, UiPalette.ReaderGold, PageInset, 0f, width, 1f, UiFontRole.Title);
            _head.name = "cn_clan_archive_head";
            _sub = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderDetailSize,
                TextAnchor.UpperLeft, UiPalette.ReaderMuted, PageInset, 0f, width, 1f);
            _sub.name = "cn_clan_archive_sub";

            Button back = UiKit.Plate(_window.Content, "cn_clan_archive_back",
                L("cn_clan_index_back", "← 目录"), 0f, 0f, 128f, ToolHeight,
                delegate { OpenIndex(); }, UiPalette.ReaderText, UiPalette.ReaderDetailSize);
            UiNativeReader.StyleButton(back);

            UiKit.Hairline(_window.Content, PageInset, 0f, width, UiPalette.Rule).name = "cn_clan_archive_rule";
            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, 0f, 0f,
                "cn_clan_archive_scroll", 20f);
            _column = _scroll.content;
            Image sheet = _scroll.scroll.viewport.GetComponent<Image>();
            sheet.color = UiPalette.ReaderSheet;
        }

        private void Render()
        {
            if (_column == null || _window == null) return;

            ClanRecord record = LineageLedger.FindClan(_clanId);
            _window.SetTitle(L("cn_clan_archive_title", "氏族档案"));
            if (record == null)
            {
                _head.text = L("cn_clan_index_missing", "这条档案已不在账本里");
                _sub.text = string.Empty;
                LayoutHead();
                UiKit.Clear(_column);
                Canvas.ForceUpdateCanvases();
                return;
            }

            _head.text = ClanIndexData.ClanName(record);
            _sub.text = (record.ended
                            ? Year(record.endedYear) + " · " + ClanIndexData.EndKindText(record.endKind)
                            : L("cn_clan_index_live", "存续"))
                        + "  ·  " + ClanIndexData.Span(record);

            LayoutHead();
            UiKit.Clear(_column);
            float width = _scroll.ListWidth - 4f;

            string unrecorded = L("cn_clan_index_unrecorded", "未载");
            Stat(width, 0, L("cn_clan_index_founder", "始祖"),
                string.IsNullOrEmpty(record.founderName) ? unrecorded : record.founderName);
            Stat(width, 1, L("cn_clan_stat_founded", "立族"),
                record.foundedKnown ? Year(record.foundedYear) : unrecorded);
            Stat(width, 2, L("cn_clan_stat_duration", "存续时间"), ClanIndexData.Duration(record));
            int deepest = ClanIndexData.DeepestGeneration(record);
            Stat(width, 3, L("cn_clan_stat_generations", "传世"),
                deepest > 0 ? string.Format(L("cn_clan_stat_generations_value", "传 {0} 世"), deepest) : unrecorded);
            int total = ClanIndexData.TotalMembers(record);
            Stat(width, 4, L("cn_clan_stat_total", "历史族人总计"),
                total < 0 ? unrecorded : People(total));
            // 已终族的现存族人是 0，不是「没有这一项」：显示 0 人，与存续族同口径。
            Stat(width, 5, L("cn_clan_index_living", "现存"),
                record.ended ? People(0) : People(ClanIndexData.LivingMembers(record.clanId)));
            int kings;
            int lords;
            bool offices = ClanIndexData.OfficeCounts(record, out kings, out lords);
            Stat(width, 6, L("cn_clan_stat_kings", "历代国君"),
                offices ? string.Format(L("cn_clan_stat_kings_value", "{0} 任"), kings) : unrecorded);
            Stat(width, 7, L("cn_clan_stat_lords", "历代太守"),
                offices ? string.Format(L("cn_clan_stat_lords_value", "{0} 位"), lords) : unrecorded);
            Stat(width, 8, L("cn_clan_stat_pedigree", "门第最高"), ClanIndexData.PedigreePeakText(_clanId));
            Stat(width, 9, L("cn_clan_index_first_seen", "始见"),
                record.firstSeenYear > 0 ? Year(record.firstSeenYear) : unrecorded);
            // 终局已在副标题写全（终年 · 终局），这里只补年份，不重复同一句话。
            Stat(width, 10, L("cn_clan_index_end_year", "终年"),
                record.ended ? Year(record.endedYear) : L("cn_clan_index_live", "存续"));
            Stat(width, 11, L("cn_clan_index_peak", "峰值"),
                record.peakSize > 0 ? People(record.peakSize) : unrecorded);
            // 口径小注与现存族页签同一句：闭包外的人不计，旧档只补到存档里尚存的首领与任期。
            Line(width, L("cn_clan_stat_reign_bound", "图外族人不计；旧档只含存档里尚存的首领与任期"),
                UiPalette.ReaderMuted);

            List<ClanIndexData.Relation> relations = ClanIndexData.Relations(_clanId);
            Section(width, string.Format(L("cn_clan_index_relations", "关系 · {0}"), relations.Count));
            if (relations.Count == 0)
            {
                Line(width, L("cn_clan_index_no_relations", "账本里没有这一族的通婚或分家记录"),
                    UiPalette.ReaderMuted);
            }
            else
            {
                for (int i = 0; i < relations.Count; i++)
                {
                    ClanIndexData.Relation relation = relations[i];
                    Line(width, relation.text,
                        relation.marriage ? UiPalette.ReaderGold : UiPalette.ReaderText);
                }
            }

            UiKit.ApplyFont(_window.Content);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            _scroll.ResetToTop();
        }

        private void LayoutHead()
        {
            float width = _window.ContentWidth - PageInset * 2f;
            float y = 6f;
            y += Place(_head, PageInset, y, width) + Gap;
            if (!string.IsNullOrEmpty(_sub.text)) y += Place(_sub, PageInset, y, width) + Gap;

            RectTransform back = _window.Content.Find("cn_clan_archive_back") as RectTransform;
            if (back != null) UiKit.TopLeft(back, PageInset, y, 128f, ToolHeight);
            y += ToolHeight + Gap;

            RectTransform rule = _window.Content.Find("cn_clan_archive_rule") as RectTransform;
            if (rule != null) UiKit.TopLeft(rule, PageInset, y, width, UiPalette.LineHeight);
            y += Gap;

            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset, y, width,
                _window.ContentHeight - y - 12f);
            _scroll.SetSource(_window.Content, y + 12f);
        }

        private static float Place(Text pText, float pX, float pY, float pWidth)
        {
            pText.lineSpacing = UiPalette.ReaderLineSpacing;
            pText.horizontalOverflow = HorizontalWrapMode.Wrap;
            pText.verticalOverflow = VerticalWrapMode.Overflow;
            UiKit.TopLeft(pText.rectTransform, pX, pY, pWidth, 1f);
            float height = Mathf.Ceil(pText.preferredHeight) + 2f;
            UiKit.TopLeft(pText.rectTransform, pX, pY, pWidth, height);
            pText.verticalOverflow = VerticalWrapMode.Truncate;
            return height;
        }

        // ------------------------------------------------------------ 行

        private void Stat(float pWidth, int pIndex, string pLabel, string pValue)
        {
            RectTransform row = NewRow(pWidth, StatRowHeight, "cn_clan_archive_stat_" + pIndex,
                pIndex % 2 == 0 ? UiPalette.TableRow : UiPalette.TableRowAlt);

            UiKit.TextAt(row, pLabel, UiPalette.ReaderDetailSize, TextAnchor.MiddleLeft,
                UiPalette.ReaderMuted, 18f, 0f, StatLabelWidth, StatRowHeight, UiFontRole.Body);
            float valueX = 18f + StatLabelWidth;
            float valueWidth = Mathf.Max(60f, pWidth - valueX - 18f);
            Text value = UiKit.TextAt(row,
                UiTextFit.Fit(pValue, string.Empty, valueWidth, UiPalette.ReaderBodySize),
                UiPalette.ReaderBodySize, TextAnchor.MiddleRight, UiPalette.ReaderText,
                valueX, 0f, valueWidth, StatRowHeight, UiFontRole.Title);
            FitText(value);
            UiKit.Hairline(row, 18f, StatRowHeight - 1f, Mathf.Max(40f, pWidth - 36f), UiPalette.Rule);
        }

        private void Section(float pWidth, string pText)
        {
            RectTransform row = NewRow(pWidth, 40f, "cn_clan_archive_section", UiPalette.Transparent);
            UiKit.TextAt(row, pText, UiPalette.ReaderDetailSize + 2, TextAnchor.MiddleLeft,
                UiPalette.ReaderGold, 18f, 6f, Mathf.Max(60f, pWidth - 36f), 28f, UiFontRole.Title);
            UiKit.Hairline(row, 18f, 4f, Mathf.Max(40f, pWidth - 36f), UiPalette.Rule);
        }

        private void Line(float pWidth, string pText, Color pColor)
        {
            RectTransform row = NewRow(pWidth, RelationRowHeight, "cn_clan_archive_line", UiPalette.Transparent);
            Text text = UiKit.TextAt(row,
                UiTextFit.Fit(pText, string.Empty, pWidth - 36f, UiPalette.ReaderBodySize),
                UiPalette.ReaderBodySize, TextAnchor.MiddleLeft, pColor,
                18f, 0f, Mathf.Max(60f, pWidth - 36f), RelationRowHeight, UiFontRole.Body);
            FitText(text);
        }

        private RectTransform NewRow(float pWidth, float pHeight, string pName, Color pColor)
        {
            GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(_column, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, pHeight);

            Image background = go.GetComponent<Image>();
            background.color = pColor;
            background.raycastTarget = false;

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;
            return rect;
        }

        private static void FitText(Text pText)
        {
            if (pText == null) return;
            pText.horizontalOverflow = HorizontalWrapMode.Wrap;
            pText.verticalOverflow = VerticalWrapMode.Truncate;
            pText.raycastTarget = false;
        }

        private void Update()
        {
            if (_window == null || !LineageLedger.WorldReady) Close();
        }

        // ------------------------------------------------------------ 文案

        private static string Year(int pYear)
        {
            return string.Format(L("cn_clan_index_years", "{0} 年"), pYear);
        }

        private static string People(int pCount)
        {
            return string.Format(L("cn_clan_index_people", "{0} 人"), pCount);
        }

        private static string L(string pKey, string pFallback)
        {
            return ClanLineageCanvas.L(pKey, pFallback);
        }
    }
}
