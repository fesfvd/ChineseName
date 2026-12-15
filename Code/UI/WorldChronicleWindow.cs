using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「世界全史」独立宽窗（UI 3.4 口径 A 定尺石雕阅读窗）。
    ///
    /// 只做阅读版式，数据与成文句子全部来自 <see cref="WorldChronicle"/>——
    /// 不在 UI 层筛事件、不另算排序、不另造文案。
    /// 顶栏 L-2 嵌匾标明全局年份跨度与总条数；单行 L-1 凹槽工具带含五事口径注记、
    /// 百年时代快跳与「天下年表」「全部导出」紧凑石钮；正文置于 L-1 内凹滚动石槽，
    /// 每条依 <see cref="WorldChronicleEntry.rank"/> 配克制镂空印记（立/分/革/战/亡）。
    /// </summary>
    internal sealed class WorldChronicleWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = 14f;
        private const float WellPad = 6f;
        private const float Gap = 8f;
        private const float SectionHeight = 32f;
        private const float SealSize = 22f;
        private const float EntryPadX = 10f;
        private const float EntryPadY = 7f;
        private const float EntryMinHeight = 38f;

        private static WorldChronicleWindow _instance;

        private readonly List<RectTransform> _centuryRows = new List<RectTransform>();
        private readonly List<string> _centuryLabels = new List<string>();
        private readonly List<UiToolbar.StoneButton> _centuryButtons = new List<UiToolbar.StoneButton>();
        private UiToolbar.StoneButton _eraPrevBtn;
        private UiToolbar.StoneButton _eraNextBtn;
        private Text _eraPageText;
        private int _eraPage;
        private int _eraPerPage = 8;
        private int _activeEra = -1;

        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private RectTransform _toolbarBar;
        private RectTransform _well;
        private Text _note;
        private UiToolbar.StoneButton _timelineBtn;
        private UiToolbar.StoneButton _exportBtn;
        private WorldChronicleBook _book;

        internal static void Open(Transform pAnchor)
        {
            if (pAnchor == null) return;
            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenReader(pAnchor, PlaqueStyle.History,
                L("cn_world_chronicle_title", "世界全史"),
                DesignWidth, DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            WorldChronicleWindow shell = window.gameObject.AddComponent<WorldChronicleWindow>();
            shell._window = window;
            _instance = shell;

            shell.Build();
            shell.Render();
            window.EnableResponsive(shell.Reflow);
        }

        internal static void Close()
        {
            WorldChronicleWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build()
        {
            float contentW = _window.ContentWidth;
            float width = Mathf.Max(120f, contentW - PageInset * 2f);

            // 1. L-1 凹槽工具带（五事口径注 + 时代快跳 + 天下年表 / 全部导出）
            _toolbarBar = UiToolbar.CreateBar(_window.Content, 0f, 0f, contentW, UiToolbar.BarHeight, "cn_world_chronicle_toolbar");
            _note = UiKit.TextAt(_toolbarBar,
                L("cn_world_chronicle_note", "只录立国、亡国、改朝、分裂与大战五事。"),
                13, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted, 0f, 0f, 260f, 22f);
            _note.name = "cn_world_chronicle_note";
            _note.supportRichText = false;
            _note.raycastTarget = false;

            _timelineBtn = UiToolbar.CompactButton(_toolbarBar, "cn_world_chronicle_timeline",
                L("cn_world_timeline_title", "天下年表"), 0f, 0f,
                delegate { WorldTimelineWindow.Open(_window.Content); },
                UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);

            _exportBtn = UiToolbar.CompactButton(_toolbarBar, "cn_world_chronicle_export_all",
                L("cn_country_export_all", "全部导出"), 0f, 0f,
                ExportAll, UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 13);

            // 2. L-1 内凹正文石槽 + 滚动区
            GameObject wellGo = new GameObject("cn_world_chronicle_well", typeof(RectTransform), typeof(Image));
            wellGo.transform.SetParent(_window.Content, false);
            _well = wellGo.transform as RectTransform;
            Image wellImg = wellGo.GetComponent<Image>();
            wellImg.sprite = UiChrome.RecessWell(false);
            wellImg.type = Image.Type.Sliced;
            wellImg.color = Color.white;
            wellImg.raycastTarget = false;

            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            _scroll = ClanScrollList.Create(_window.Content, _window.Content, scrollW, 0f, 4f,
                "cn_world_chronicle_scroll", 16f);
            _column = _scroll.content;
            _column.name = "cn_world_chronicle_column";
        }

        private void Reflow()
        {
            float position = _scroll.scroll.verticalNormalizedPosition;
            Render(true);
            Canvas.ForceUpdateCanvases();
            _scroll.scroll.verticalNormalizedPosition = position;
        }

        private void Render(bool pReflow = false)
        {
            if (_window == null || _column == null) return;

            if (!pReflow) _book = WorldChronicle.Build();
            WorldChronicleBook book = _book;

            _window.SetTitle(L("cn_world_chronicle_title", "世界全史"));
            string range = RangeText(book);
            string count = CountText(book);
            _window.SetSubtitle(string.IsNullOrEmpty(range) ? count : range + " · " + count);

            UiKit.ApplyFont(_window.Frame);
            UiKit.Clear(_column);
            _centuryRows.Clear();
            _centuryLabels.Clear();
            if (!pReflow)
            {
                _eraPage = 0;
                _activeEra = -1;
            }
            ClearCenturyButtons();

            List<WorldChronicleSection> sections = book == null ? null : book.sections;
            bool empty = sections == null || sections.Count == 0 || book.IsEmpty;

            // 扫描全部跨越的百年时代（不设 600 年上限），超出一行时自动分页切览
            bool showCenturies = false;
            if (!empty)
            {
                int firstCentury = CenturyOf(sections[0].year);
                int lastCentury = CenturyOf(sections[sections.Count - 1].year);
                showCenturies = lastCentury > firstCentury;
            }

            if (showCenturies)
            {
                int lastC = -1;
                for (int i = 0; i < sections.Count; i++)
                {
                    WorldChronicleSection sec = sections[i];
                    if (sec == null) continue;
                    int c = CenturyOf(sec.year);
                    if (c == lastC) continue;
                    lastC = c;
                    _centuryLabels.Add(CenturyShortLabel(c));
                }
                RebuildCenturyButtons();
            }

            Layout();

            float width = _scroll.ListWidth - 4f;
            if (empty)
            {
                UiCompactRow.EmptyRow(_column, width, L("cn_world_chronicle_empty", WorldChronicle.EmptyNotice), 0f, 0f, 84f);
            }
            else
            {
                int lastCentury = -1;
                for (int i = 0; i < sections.Count; i++)
                {
                    WorldChronicleSection section = sections[i];
                    if (section == null) continue;

                    if (showCenturies)
                    {
                        int c = CenturyOf(section.year);
                        if (c != lastCentury)
                        {
                            lastCentury = c;
                            RectTransform eraRow = UiSectionHeader.HallDivider(_column, width, CenturyFullLabel(c));
                            _centuryRows.Add(eraRow);
                        }
                    }

                    AddSection(width, section);
                    if (section.entries == null) continue;
                    for (int j = 0; j < section.entries.Count; j++)
                    {
                        WorldChronicleEntry entry = section.entries[j];
                        if (entry == null) continue;
                        AddEntry(width, entry, j % 2 == 1);
                    }
                }
            }

            UiKit.ApplyFont(_window.Frame);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            if (!pReflow) _scroll.ResetToTop();
        }

        private void ClearCenturyButtons()
        {
            for (int i = 0; i < _centuryButtons.Count; i++)
            {
                if (_centuryButtons[i] != null && _centuryButtons[i].rect != null)
                {
                    _centuryButtons[i].rect.gameObject.SetActive(false);
                    Destroy(_centuryButtons[i].rect.gameObject);
                }
            }
            _centuryButtons.Clear();
            if (_eraPrevBtn != null && _eraPrevBtn.rect != null)
            {
                _eraPrevBtn.rect.gameObject.SetActive(false);
                Destroy(_eraPrevBtn.rect.gameObject);
            }
            if (_eraNextBtn != null && _eraNextBtn.rect != null)
            {
                _eraNextBtn.rect.gameObject.SetActive(false);
                Destroy(_eraNextBtn.rect.gameObject);
            }
            if (_eraPageText != null)
            {
                _eraPageText.gameObject.SetActive(false);
                Destroy(_eraPageText.gameObject);
            }
            _eraPrevBtn = null;
            _eraNextBtn = null;
            _eraPageText = null;
        }

        private void RebuildCenturyButtons()
        {
            ClearCenturyButtons();
            if (_centuryLabels.Count == 0 || _toolbarBar == null || _window == null) return;

            float width = Mathf.Max(120f, _window.ContentWidth - PageInset * 2f);
            // 预留翻页箭与页码宽度，单行容纳尽量多的百年按钮，支持任意千年长局不丢纪元
            _eraPerPage = Mathf.Max(3, Mathf.FloorToInt((width - 118f) / 86f));
            int totalPages = (_centuryLabels.Count + _eraPerPage - 1) / _eraPerPage;
            _eraPage = Mathf.Clamp(_eraPage, 0, Mathf.Max(0, totalPages - 1));

            bool paged = totalPages > 1;
            if (paged)
            {
                _eraPrevBtn = UiToolbar.SquareButton(_toolbarBar, "cn_wc_era_prev", "‹", 0f, 0f,
                    delegate { ChangeEraPage(-1); }, 24f);
                _eraPrevBtn.SetInteractable(_eraPage > 0);
            }

            int start = _eraPage * _eraPerPage;
            int end = Mathf.Min(_centuryLabels.Count, start + _eraPerPage);
            for (int i = start; i < end; i++)
            {
                int idx = i;
                UiToolbar.ButtonTone tone = idx == _activeEra ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone;
                UiToolbar.StoneButton btn = UiToolbar.CompactButton(_toolbarBar, "cn_wc_era_" + i,
                    _centuryLabels[i], 0f, 0f, delegate { ScrollToCentury(idx); },
                    tone, 0f, 24f, 12);
                _centuryButtons.Add(btn);
            }

            if (paged)
            {
                _eraNextBtn = UiToolbar.SquareButton(_toolbarBar, "cn_wc_era_next", "›", 0f, 0f,
                    delegate { ChangeEraPage(1); }, 24f);
                _eraNextBtn.SetInteractable(_eraPage < totalPages - 1);

                string pageLabel = (_eraPage + 1) + " / " + totalPages;
                _eraPageText = UiKit.TextAt(_toolbarBar, pageLabel, 12, TextAnchor.MiddleRight,
                    UiPalette.SlabInkMuted, 0f, 0f, 44f, 24f);
                _eraPageText.name = "cn_wc_era_page";
                _eraPageText.supportRichText = false;
                _eraPageText.raycastTarget = false;
            }
        }

        private void ChangeEraPage(int pDelta)
        {
            if (_centuryLabels.Count == 0) return;
            int totalPages = (_centuryLabels.Count + _eraPerPage - 1) / _eraPerPage;
            int next = Mathf.Clamp(_eraPage + pDelta, 0, Mathf.Max(0, totalPages - 1));
            if (next == _eraPage) return;
            _eraPage = next;
            RebuildCenturyButtons();
            Layout();
            UiKit.ApplyFont(_toolbarBar);
        }

        private void Layout()
        {
            float contentW = _window.ContentWidth;
            float width = Mathf.Max(120f, contentW - PageInset * 2f);
            float padX = PageInset;
            float rowH = UiToolbar.ButtonHeight;
            float topY = 7f;

            float rightTotal = _timelineBtn.width + 6f + _exportBtn.width;
            float noteEst = Mathf.Ceil(UiTextFit.Estimate(_note.text, _note.fontSize)) + 8f;
            float noteH = Mathf.Ceil(_note.fontSize * 1.45f);
            float availForLeft = width - rightTotal - 10f;

            if (availForLeft >= 120f)
            {
                float noteW = Mathf.Min(availForLeft, noteEst);
                UiKit.TopLeft(_note.rectTransform, padX, topY + (rowH - noteH) * 0.5f, noteW, noteH);
                _timelineBtn.SetPosition(contentW - padX - rightTotal, topY);
                _exportBtn.SetPosition(contentW - padX - _exportBtn.width, topY);
            }
            else
            {
                UiKit.TopLeft(_note.rectTransform, padX, topY, width, noteH);
                topY += noteH + 6f;
                _timelineBtn.SetPosition(padX, topY);
                _exportBtn.SetPosition(padX + _timelineBtn.width + 6f, topY);
            }

            // 若有跨百年时代快跳钮，在第二紧凑行排布（超出一行时用 ‹ / › 翻页覆盖全部纪元）
            if (_centuryButtons.Count > 0)
            {
                topY += rowH + 6f;
                float cx = padX;
                const float bh = 24f;
                float rightLimit = contentW - padX;
                if (_eraPageText != null)
                {
                    const float pageW = 46f;
                    UiKit.TopLeft(_eraPageText.rectTransform, rightLimit - pageW, topY, pageW, bh);
                    rightLimit -= pageW + 4f;
                }
                if (_eraPrevBtn != null)
                {
                    _eraPrevBtn.SetPosition(cx, topY);
                    cx += _eraPrevBtn.width + 6f;
                }
                for (int i = 0; i < _centuryButtons.Count; i++)
                {
                    UiToolbar.StoneButton btn = _centuryButtons[i];
                    if (cx > padX && cx + btn.width > rightLimit - (_eraNextBtn != null ? _eraNextBtn.width + 6f : 0f))
                    {
                        cx = padX;
                        topY += bh + 5f;
                    }
                    btn.SetPosition(cx, topY);
                    cx += btn.width + 6f;
                }
                if (_eraNextBtn != null)
                {
                    _eraNextBtn.SetPosition(cx, topY);
                }
                rowH = bh;
            }

            float barH = topY + rowH + 7f;
            UiKit.TopLeft(_toolbarBar, 0f, 0f, contentW, barH);

            float wellY = barH + Gap;
            float wellH = Mathf.Max(100f, _window.ContentHeight - wellY - 10f);
            UiKit.TopLeft(_well, PageInset, wellY, width, wellH);

            float scrollTop = wellY + WellPad;
            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            float scrollH = Mathf.Max(80f, wellH - WellPad * 2f);
            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset + WellPad, scrollTop, scrollW, scrollH);
            _scroll.SetWidth(scrollW);
            _scroll.SetSource(_window.Content, scrollTop + 10f + WellPad);
        }

        private void ScrollToCentury(int pIndex)
        {
            if (pIndex < 0 || pIndex >= _centuryRows.Count) return;
            _activeEra = pIndex;
            RebuildCenturyButtons();
            Layout();
            UiKit.ApplyFont(_toolbarBar);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            _scroll.scroll.StopMovement();
            float range = _scroll.content.rect.height - _scroll.scroll.viewport.rect.height;
            float top = -_centuryRows[pIndex].anchoredPosition.y;
            _scroll.scroll.verticalNormalizedPosition = range <= 0f ? 1f : 1f - Mathf.Clamp01(top / range);
        }

        private static int CenturyOf(int pYear)
        {
            return pYear <= 1 ? 1 : ((pYear - 1) / 100) + 1;
        }

        private static string CenturyShortLabel(int pCentury)
        {
            int from = (pCentury - 1) * 100 + 1;
            int to = pCentury * 100;
            return from + "–" + to + "年";
        }

        private static string CenturyFullLabel(int pCentury)
        {
            int from = (pCentury - 1) * 100 + 1;
            int to = pCentury * 100;
            return "第 " + ChronicleText.Count(pCentury) + " 纪 · "
                + ChronicleText.YearLabel(from, 1) + "至" + ChronicleText.YearLabel(to, 1);
        }

        // ------------------------------------------------------------ 行

        /// <summary>按年分节的节标题：暖金汉字纪年 + 阴刻双底线。</summary>
        private void AddSection(float pWidth, WorldChronicleSection pSection)
        {
            RectTransform row = NewRow(pWidth, SectionHeight, UiPalette.Transparent);
            float titleH = Mathf.Ceil(UiPalette.ReaderBodySize * 1.42f);
            Text title = UiKit.TextAt(row, pSection.title, UiPalette.ReaderBodySize,
                TextAnchor.MiddleLeft, UiPalette.SlabGold, 4f, (SectionHeight - titleH) * 0.5f,
                Mathf.Max(40f, pWidth - 8f), titleH, UiFontRole.Title);
            title.name = "cn_world_chronicle_section";
            title.supportRichText = false;
            title.raycastTarget = false;

            UiKit.Hairline(row, 4f, SectionHeight - 2f, Mathf.Max(8f, pWidth - 8f), UiPalette.EdgeDark);
            UiKit.Hairline(row, 4f, SectionHeight - 1f, Mathf.Max(8f, pWidth - 8f), UiPalette.LipRecessBottom);
        }

        /// <summary>一条史事：L+1 凸起石条 + 左侧 22×22 镂空五事印记 + 完整折行正文。</summary>
        private void AddEntry(float pWidth, WorldChronicleEntry pEntry, bool pAltRow)
        {
            GameObject go = new GameObject("cn_world_chronicle_row", typeof(RectTransform),
                typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(_column, false);
            RectTransform row = go.transform as RectTransform;
            UiKit.TopLeft(row, 0f, 0f, pWidth, EntryMinHeight);

            Image bg = go.GetComponent<Image>();
            bg.sprite = UiChrome.RaisedPlinth();
            bg.type = Image.Type.Sliced;
            bg.color = pAltRow ? UiPalette.SlabRowEven : UiPalette.SlabRowOdd;
            bg.raycastTarget = false;

            UiKit.Hairline(row, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.LipTop);

            string sealChar;
            Color sealColor;
            SealOf(pEntry.rank, out sealChar, out sealColor);
            CreateEntrySeal(row, sealChar, sealColor, EntryPadX, EntryPadY + 2f, SealSize);

            float textX = EntryPadX + SealSize + 10f;
            float textWidth = Mathf.Max(60f, pWidth - textX - EntryPadX);
            Text text = UiKit.TextAt(row, pEntry.text ?? string.Empty, UiPalette.ReaderBodySize,
                TextAnchor.UpperLeft, UiPalette.SlabInk, textX, EntryPadY, textWidth,
                Mathf.Ceil(UiPalette.ReaderBodySize * 1.45f), UiFontRole.Body);
            text.name = "cn_world_chronicle_entry_text";
            text.supportRichText = false;
            text.raycastTarget = false;

            float textH = ReaderParagraph.Place(text, textX, EntryPadY, textWidth);
            float rowHeight = Mathf.Max(EntryMinHeight, textH + EntryPadY * 2f + 2f);
            row.sizeDelta = new Vector2(pWidth, rowHeight);

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = rowHeight;
            layout.minHeight = rowHeight;
        }

        private static void SealOf(int pRank, out string pChar, out Color pColor)
        {
            switch (pRank)
            {
                case WorldChronicle.RankFounded:
                    pChar = "立";
                    pColor = UiPalette.BronzeHi;
                    return;
                case WorldChronicle.RankSplit:
                    pChar = "分";
                    pColor = UiPalette.CivilInk;
                    return;
                case WorldChronicle.RankDynasty:
                    pChar = "革";
                    pColor = UiPalette.SlabGold;
                    return;
                case WorldChronicle.RankWarStart:
                case WorldChronicle.RankWarEnd:
                    pChar = "战";
                    pColor = UiPalette.MartialInk;
                    return;
                case WorldChronicle.RankEnded:
                    pChar = "亡";
                    pColor = UiPalette.SealInk;
                    return;
                default:
                    pChar = "纪";
                    pColor = UiPalette.SlabInkFaint;
                    return;
            }
        }

        private static void CreateEntrySeal(Transform pParent, string pChar, Color pColor,
                                            float pX, float pY, float pSize)
        {
            GameObject wellGo = new GameObject("cn_wc_seal_well", typeof(RectTransform), typeof(Image));
            wellGo.transform.SetParent(pParent, false);
            RectTransform wellRect = wellGo.transform as RectTransform;
            UiKit.TopLeft(wellRect, pX, pY, pSize, pSize);
            Image wellImg = wellGo.GetComponent<Image>();
            wellImg.sprite = UiChrome.RecessWell(true);
            wellImg.type = Image.Type.Sliced;
            wellImg.color = Color.white;
            wellImg.raycastTarget = false;

            GameObject frameGo = new GameObject("cn_wc_seal_frame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(wellRect, false);
            UiKit.TopLeft(frameGo.transform as RectTransform, 0f, 0f, pSize, pSize);
            Image frameImg = frameGo.GetComponent<Image>();
            frameImg.sprite = UiChrome.HollowSealFrame();
            frameImg.type = Image.Type.Sliced;
            frameImg.color = pColor;
            frameImg.raycastTarget = false;

            const int font = 12;
            float textH = Mathf.Max(pSize - 2f, Mathf.Ceil(font * 1.42f));
            Text label = UiKit.TextAt(wellRect, pChar, font, TextAnchor.MiddleCenter, pColor,
                0f, (pSize - textH) * 0.5f, pSize, textH, UiFontRole.Title);
            label.supportRichText = false;
            label.raycastTarget = false;
        }

        private RectTransform NewRow(float pWidth, float pHeight, Color pColor)
        {
            GameObject go = new GameObject("cn_world_chronicle_row", typeof(RectTransform),
                typeof(Image), typeof(LayoutElement));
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

        private void ExportAll()
        {
            string root;
            int files;
            if (!ExportRun.ExportAll(out root, out files))
            {
                WorldTip.showNowTop(L("cn_country_export_failed", "导出失败，详见日志"), false);
                return;
            }

            if (UiMobile.Touch)
                UiExportPreview.ShowDirectory(root, L("cn_mobile_open_export", "查看导出文件"));
            else
                WorldTip.showNowTop(L("cn_country_export_all_done", "已导出 ")
                    + files + L("cn_country_export_files", " 个文件至 ") + root, false);
            Debug.Log("[CN_Lineage] 世界全史导出：" + files + " 个文件 → " + root);
        }

        private static string RangeText(WorldChronicleBook pBook)
        {
            List<WorldChronicleSection> sections = pBook == null ? null : pBook.sections;
            if (sections == null || sections.Count == 0) return string.Empty;

            int first = sections[0].year;
            int last = sections[sections.Count - 1].year;
            if (first == last) return ChronicleText.YearLabel(first, 1);

            return string.Format(L("cn_world_chronicle_range", "自{0}至{1}"),
                ChronicleText.YearLabel(first, 1), ChronicleText.YearLabel(last, 1));
        }

        private static string CountText(WorldChronicleBook pBook)
        {
            int years = pBook == null || pBook.sections == null ? 0 : pBook.sections.Count;
            int items = pBook == null ? 0 : pBook.itemCount;
            return string.Format(L("cn_world_chronicle_sub", "共 {0} 年，{1} 条"), years, items);
        }

        private void Update()
        {
            if (_window == null || !LineageLedger.WorldReady) Close();
        }

        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
