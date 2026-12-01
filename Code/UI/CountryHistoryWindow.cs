using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 国史详情（UI 3.4 口径 A 定尺石雕阅读窗）。
    ///
    /// 只读账本（CountryHistoryReport / ChronicleExport），不要求 Kingdom 存活；
    /// 顶栏居中 L-2 嵌匾，工具区收口为紧凑凹槽操作带（多朝切换 + 返回目录/本纪/太庙/数据/导出）
    /// 与次级节跳转带；卷首内嵌 L-2/L+1 朝代沿革概览卡（100% 消费只读报告字段），正文置于 L-1 滚动石槽。
    /// </summary>
    internal sealed class CountryHistoryWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = 14f;
        private const float WellPad = 6f;
        private const float Gap = 8f;

        private readonly List<string> _sections = new List<string>();
        private readonly List<RectTransform> _sectionRows = new List<RectTransform>();
        private readonly List<UiToolbar.StoneButton> _sectionButtons = new List<UiToolbar.StoneButton>();
        /// <summary>工具栏「数据」开关：默认折叠，打开才显示所有任期/战事数据行。</summary>
        private bool _showData;

        private static CountryHistoryWindow _instance;

        private long _kingdomId = -1L;
        private bool _penAvailable;
        internal static void RefreshPen() { if (_instance != null) _instance.Render(false); }
        private UiToolbar.StoneButton _pen;
        private int _penDynasty;
        private int _polityIndex;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private RectTransform _toolbarBar;
        private RectTransform _secBar;
        private RectTransform _well;
        private UiToolbar.StoneButton _prevBtn;
        private UiToolbar.StoneButton _nextBtn;
        private Text _polityText;
        private UiToolbar.StoneButton _backBtn;
        private UiToolbar.StoneButton _chronicleBtn;
        private UiToolbar.StoneButton _templeBtn;
        private UiToolbar.StoneButton _lingyanBtn;
        private UiToolbar.StoneButton _dataBtn;
        private UiToolbar.StoneButton _exportBtn;

        /// <summary>打开本朝国史。</summary>
        internal static void Open(long pKingdomId, Transform pAnchor)
        {
            Open(pKingdomId, 0, pAnchor);
        }

        /// <summary>打开某一朝国史（D109）：pPolityIndex 自 1 起，0/越界取本朝。</summary>
        internal static void Open(long pKingdomId, int pPolityIndex, Transform pAnchor)
        {
            if (pKingdomId < 0L || pAnchor == null) return;
            OpenInternal(pKingdomId, pPolityIndex, pAnchor);
        }

        private static void OpenInternal(long pKingdomId, int pPolityIndex, Transform pAnchor)
        {
            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenReader(pAnchor, UiKit.Localize("cn_country_history_title", "国史"),
                DesignWidth, DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            CountryHistoryWindow shell = window.gameObject.AddComponent<CountryHistoryWindow>();
            shell._window = window;
            shell._kingdomId = pKingdomId;
            int polityCount = LineageLedger.PolitiesOf(pKingdomId).Count;
            shell._polityIndex = pPolityIndex <= 0 || pPolityIndex > polityCount ? polityCount : pPolityIndex;
            _instance = shell;

            shell.Build();
            shell.Render();
        }

        internal static void Close()
        {
            CountryHistoryWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build()
        {
            float contentW = _window.ContentWidth;
            float width = Mathf.Max(120f, contentW - PageInset * 2f);

            // 1. L-1 主凹槽工具带（多朝切换 + 5 枚紧凑石钮）
            _toolbarBar = UiToolbar.CreateBar(_window.Content, 0f, 0f, contentW, UiToolbar.BarHeight, "cn_country_toolbar");
            _prevBtn = UiToolbar.SquareButton(_toolbarBar, "cn_country_prev", "‹", 0f, 0f, delegate { ChangePolity(-1); });
            _polityText = UiKit.TextAt(_toolbarBar, string.Empty, 13, TextAnchor.MiddleLeft,
                UiPalette.SlabGold, 0f, 0f, 160f, 22f);
            _polityText.name = "cn_country_polity_label";
            _polityText.supportRichText = false;
            _polityText.raycastTarget = false;
            _nextBtn = UiToolbar.SquareButton(_toolbarBar, "cn_country_next", "›", 0f, 0f, delegate { ChangePolity(1); });

            _pen = UiToolbar.CompactButton(_toolbarBar, "cn_pen_realm", HeavenlyPenModal.RealmLabel, 0f, 0f,
                delegate { HeavenlyPenModal.OpenRealm(_window.Content, _kingdomId, _penDynasty); });
            _backBtn = UiToolbar.CompactButton(_toolbarBar, "cn_country_back",
                UiKit.Localize("cn_country_back", "返回目录"), 0f, 0f, OpenIndex, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _chronicleBtn = UiToolbar.CompactButton(_toolbarBar, "cn_country_chronicle",
                UiKit.Localize("cn_country_chronicle", "本纪"), 0f, 0f, OpenChronicle, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _templeBtn = UiToolbar.CompactButton(_toolbarBar, "cn_country_temple",
                UiKit.Localize("cn_temple_title", "太庙"), 0f, 0f, OpenTemple, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _lingyanBtn = UiToolbar.CompactButton(_toolbarBar, "cn_country_lingyan",
                UiKit.Localize("cn_lingyan_title", "凌烟阁"), 0f, 0f, OpenLingyan, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _dataBtn = UiToolbar.CompactButton(_toolbarBar, "cn_country_data",
                UiKit.Localize("cn_country_data_show", "数据"), 0f, 0f, ToggleData, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _exportBtn = UiToolbar.CompactButton(_toolbarBar, "cn_country_export",
                UiKit.Localize("cn_country_export", "导出"), 0f, 0f, Export, UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 13);

            // 2. L-2 次级章节快跳带
            GameObject secBarGo = new GameObject("cn_country_sec_bar", typeof(RectTransform), typeof(Image));
            secBarGo.transform.SetParent(_window.Content, false);
            _secBar = secBarGo.transform as RectTransform;
            Image secBarImg = secBarGo.GetComponent<Image>();
            secBarImg.sprite = UiChrome.RecessWell(true);
            secBarImg.type = Image.Type.Sliced;
            secBarImg.color = Color.white;
            secBarImg.raycastTarget = false;

            // 3. L-1 内凹正文石槽 + 滚动列表
            GameObject wellGo = new GameObject("cn_country_well", typeof(RectTransform), typeof(Image));
            wellGo.transform.SetParent(_window.Content, false);
            _well = wellGo.transform as RectTransform;
            Image wellImg = wellGo.GetComponent<Image>();
            wellImg.sprite = UiChrome.RecessWell(false);
            wellImg.type = Image.Type.Sliced;
            wellImg.color = Color.white;
            wellImg.raycastTarget = false;

            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            _scroll = ClanScrollList.Create(_window.Content, _window.Content, scrollW, 0f, 4f,
                "cn_country_scroll", 16f);
            _column = _scroll.content;
        }

        private void Render(bool pResetScroll = true)
        {
            if (_column == null || _window == null) return;
            UiKit.ApplyFont(_window.Frame);

            int[] details;
            string sourceText = ChronicleExport.BuildCountryHistory(_kingdomId, false, _polityIndex, out details);
            string[] lines = sourceText.Split('\n');
            _sections.Clear();
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (ChronicleSections.IsSection(line)) _sections.Add(line);
            }

            bool hasTitle = lines.Length > 0 && lines[0].TrimEnd().EndsWith(ChronicleSections.TitleSuffix,
                StringComparison.Ordinal);
            List<PolityView> polities = LineageLedger.PolitiesOf(_kingdomId);
            int index = SelectedPolity(polities.Count);
            string polityName = PolityName(_kingdomId, _polityIndex);

            string title = polities.Count > 0
                ? polityName + " · " + UiKit.Localize("cn_country_history_title", "国史")
                : UiKit.Localize("cn_country_history_title", "国史");
            string sub = polities.Count > 0
                ? ChronicleSections.Dynasties + " " + index + " / " + polities.Count + " · " + polityName
                : string.Empty;
            _window.SetTitle(title);
            _window.SetSubtitle(sub);
            _polityText.text = sub;

            _penAvailable = HeavenlyPenModal.Available;
            _penDynasty = index > 0 && index <= polities.Count ? polities[index - 1].index : -1;
            _pen.rect.gameObject.SetActive(HeavenlyPenModal.CanEditRealm(_kingdomId, _penDynasty));
            SetTools(polities.Count, index);
            RebuildNavigation();
            LayoutHead(polities.Count);

            UiKit.Clear(_column);
            _sectionRows.Clear();
            float width = _scroll.ListWidth - 4f;

            // 卷首 5 格朝代沿革概览凹槽卡（100% 消费 CountryHistoryReport 只读字段，缺载如实写失载）
            CountryHistoryReport report = CountryHistoryReport.Build(_kingdomId, Date.getCurrentYear(), _polityIndex);
            if (HasCountryData(report))
            {
                AddOverviewCard(report, width);
            }

            for (int i = hasTitle ? 1 : 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (string.IsNullOrWhiteSpace(line)) continue;
                bool section = ChronicleSections.IsSection(line.Trim());
                int detail = details != null && i < details.Length ? details[i] : 0;
                if (detail > 0 && !section && !_showData) continue;
                AddParagraph(line, width, section, detail);
            }

            if (_sections.Count > 0)
            {
                RectTransform foot = NewRow(width);
                SetRowHeight(foot, 42f);
                UiToolbar.CompactButton(foot, "cn_country_top", ChronicleSections.Preamble + " ↑",
                    8f, 6f, delegate { _scroll.ResetToTop(); }, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            }

            UiKit.ApplyFont(_window.Frame);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            if (pResetScroll) _scroll.ResetToTop();
        }

        private static bool HasCountryData(CountryHistoryReport pReport)
        {
            if (pReport == null) return false;
            return pReport.polityCount > 0
                || !string.IsNullOrEmpty(pReport.lastName)
                || !string.IsNullOrEmpty(pReport.firstName)
                || pReport.events.Count > 0;
        }

        private void AddOverviewCard(CountryHistoryReport pReport, float pWidth)
        {
            // 计算 5 项只读指标（严禁推断未记事实）
            string realm = ResolveRealm(pReport);
            string realmVal = string.IsNullOrEmpty(realm)
                ? UiKit.Localize("cn_country_unknown", "失载")
                : ChronicleText.Quoted(realm);

            string foundedVal;
            if (pReport.restoration != null)
            {
                foundedVal = pReport.restoration.year > 0
                    ? ChronicleEvents.YearText(pReport.restoration.year) + UiKit.Localize("cn_world_timeline_mark_8", RestorationAccession.Label)
                    : UiKit.Localize("cn_country_unknown", "失载");
            }
            else if (pReport.foundedKnown && pReport.foundedYear > 0)
            {
                string suffix = pReport.polityIndex > 1
                    ? UiKit.Localize("cn_country_kpi_dynasty_founded", "立朝")
                    : UiKit.Localize("cn_country_kpi_founded", "立国");
                foundedVal = ChronicleEvents.YearText(pReport.foundedYear) + suffix;
            }
            else if (pReport.firstSeenYear > 0)
            {
                foundedVal = UiKit.Localize("cn_country_kpi_first_seen", "始见") + ChronicleEvents.YearText(pReport.firstSeenYear);
            }
            else
            {
                foundedVal = UiKit.Localize("cn_country_unknown", "失载");
            }

            string rulersPart = pReport.RulerCount > 0
                ? pReport.RulerCount + " " + UiKit.Localize("cn_country_kpi_rulers_unit", "主")
                : UiKit.Localize("cn_country_kpi_no_rulers", "世系失载");
            string spanPart = pReport.SpanYears > 0
                ? pReport.SpanYears + " " + UiKit.Localize("cn_country_kpi_years_unit", "年")
                : UiKit.Localize("cn_country_kpi_no_span", "国祚失载");
            string rulersSpanVal = rulersPart + " · " + spanPart;

            bool ended = pReport.endedKnown && pReport.endedYear > 0;
            string statusVal = ended
                ? ChronicleEvents.YearText(pReport.endedYear) + EndKindShort(pReport.endKind)
                : UiKit.Localize("cn_country_kpi_alive", "今存");
            Color statusColor = ended ? UiPalette.SealInk : UiPalette.SlabAlive;

            int warCount = pReport.historyWarCount;
            string warVal = BuildWarKpi(warCount, pReport.warWon, pReport.warLost, pReport.warPeace);

            string[] keys =
            {
                UiKit.Localize("cn_country_kpi_realm", "国号"),
                pReport.restoration != null ? UiKit.Localize("cn_world_timeline_k_restored_year", "接统年")
                    : UiKit.Localize("cn_country_kpi_origin", "立朝"),
                UiKit.Localize("cn_country_kpi_span", "传主 · 朝祚"),
                UiKit.Localize("cn_country_kpi_status", ended ? "终局" : "存续"),
                UiKit.Localize("cn_country_kpi_wars", "战绩总账")
            };
            string[] values = { realmVal, foundedVal, rulersSpanVal, statusVal, warVal };
            Color[] colors = { UiPalette.SlabGold, UiPalette.SlabInk, UiPalette.SlabInk, statusColor, UiPalette.SlabInk };

            int cols = pWidth >= 560f ? 5 : 2;
            int rows = (keys.Length + cols - 1) / cols;
            const float pad = 8f;
            const float cellGap = 6f;
            const float cellH = 48f;
            float totalH = pad * 2f + rows * cellH + (rows - 1) * cellGap;

            RectTransform wrap = NewRow(pWidth);
            SetRowHeight(wrap, totalH + 6f);

            GameObject boxGo = new GameObject("cn_country_overview_well", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(wrap, false);
            RectTransform box = boxGo.transform as RectTransform;
            UiKit.TopLeft(box, 2f, 2f, Mathf.Max(40f, pWidth - 4f), totalH);
            Image boxImg = boxGo.GetComponent<Image>();
            boxImg.sprite = UiChrome.RecessWell(true);
            boxImg.type = Image.Type.Sliced;
            boxImg.color = Color.white;
            boxImg.raycastTarget = false;

            float innerCellW = (Mathf.Max(40f, pWidth - 4f) - pad * 2f - cellGap * (cols - 1)) / cols;
            for (int i = 0; i < keys.Length; i++)
            {
                int r = i / cols;
                int c = i % cols;
                float cx = pad + c * (innerCellW + cellGap);
                float cy = pad + r * (cellH + cellGap);
                float cw = (r == rows - 1 && cols == 2 && i == keys.Length - 1)
                    ? (innerCellW * 2f + cellGap)
                    : innerCellW;
                BuildKpiChip(box, cx, cy, cw, cellH, keys[i], values[i], colors[i]);
            }
        }

        private static void BuildKpiChip(Transform pParent, float pX, float pY, float pW, float pH,
                                         string pKey, string pValue, Color pValueColor)
        {
            GameObject go = new GameObject("cn_country_kpi", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pW, pH);

            Image bg = go.GetComponent<Image>();
            bg.sprite = UiChrome.RaisedPlinth();
            bg.type = Image.Type.Sliced;
            bg.color = UiPalette.SlabRowOdd;
            bg.raycastTarget = false;

            UiKit.Hairline(rect, 1f, 1f, Mathf.Max(0f, pW - 2f), UiPalette.LipTop);

            const int keyFont = 11;
            const int valFont = 13;
            float keyH = Mathf.Ceil(keyFont * 1.45f);
            float valH = Mathf.Ceil(valFont * 1.45f);
            float innerW = Mathf.Max(20f, pW - 14f);

            Text keyTxt = UiKit.TextAt(rect, pKey, keyFont, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint,
                7f, 4f, innerW, keyH);
            keyTxt.supportRichText = false;
            keyTxt.raycastTarget = false;

            Text valTxt = UiKit.TextAt(rect, UiTextFit.Truncate(pValue, innerW, valFont), valFont,
                TextAnchor.MiddleLeft, pValueColor, 7f, 4f + keyH + 1f, innerW, valH);
            valTxt.supportRichText = false;
            valTxt.raycastTarget = false;
        }

        private static string ResolveRealm(CountryHistoryReport pReport)
        {
            if (pReport == null) return string.Empty;
            if (pReport.polities != null && pReport.polityIndex > 0 && pReport.polityIndex <= pReport.polities.Count)
            {
                PolityView view = pReport.polities[pReport.polityIndex - 1];
                if (view != null && !string.IsNullOrEmpty(view.realm)) return view.realm.Trim();
            }
            string raw = !string.IsNullOrEmpty(pReport.firstName) ? pReport.firstName : pReport.lastName;
            return string.IsNullOrEmpty(raw) ? string.Empty : RealmName.Derive(raw);
        }

        private static string EndKindShort(string pKind)
        {
            if (pKind == CountryEndKind.Removed) return "亡";
            if (pKind == CountryEndKind.DynastyFall) return "改朝";
            if (pKind == CountryEndKind.Usurped) return "被篡";
            return string.IsNullOrEmpty(pKind) ? "亡" : pKind;
        }

        private static string BuildWarKpi(int pCount, int pWon, int pLost, int pPeace)
        {
            if (pCount <= 0) return UiKit.Localize("cn_country_kpi_no_war", "未记战事");
            List<string> parts = new List<string>();
            if (pWon > 0) parts.Add("胜" + pWon);
            if (pLost > 0) parts.Add("败" + pLost);
            if (pPeace > 0) parts.Add("和" + pPeace);
            string head = "战 " + pCount + " 役";
            return parts.Count > 0 ? head + "（" + string.Join("·", parts.ToArray()) + "）" : head;
        }

        private int SelectedPolity(int pCount)
        {
            return _polityIndex <= 0 || _polityIndex > pCount ? pCount : _polityIndex;
        }

        private void ChangePolity(int pDelta)
        {
            int count = LineageLedger.PolitiesOf(_kingdomId).Count;
            int next = SelectedPolity(count) + pDelta;
            if (next < 1 || next > count) return;
            _polityIndex = next;
            Render();
        }

        private void SetTools(int pCount, int pIndex)
        {
            bool multi = pCount > 1;
            _prevBtn.rect.gameObject.SetActive(multi);
            _nextBtn.rect.gameObject.SetActive(multi);
            _prevBtn.SetInteractable(pIndex > 1);
            _nextBtn.SetInteractable(pIndex < pCount);

            CountryRecord country;
            bool recorded = LineageLedger.TryGetCountry(_kingdomId, out country) && country != null;
            _exportBtn.SetInteractable(recorded);
            _chronicleBtn.SetInteractable(recorded);
            _dataBtn.SetTone(_showData ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
        }

        private void RebuildNavigation()
        {
            for (int i = 0; i < _sectionButtons.Count; i++)
            {
                if (_sectionButtons[i] != null && _sectionButtons[i].rect != null)
                {
                    _sectionButtons[i].rect.gameObject.SetActive(false);
                    Destroy(_sectionButtons[i].rect.gameObject);
                }
            }
            _sectionButtons.Clear();

            for (int i = 0; i < _sections.Count; i++)
            {
                int section = i;
                UiToolbar.StoneButton nav = UiToolbar.CompactButton(_secBar, "cn_country_section_" + i,
                    _sections[i], 0f, 0f, delegate { ScrollToSection(section); },
                    UiToolbar.ButtonTone.Stone, 0f, 24f, 12);
                _sectionButtons.Add(nav);
            }
        }

        private void LayoutHead(int pPolityCount)
        {
            float contentW = _window.ContentWidth;
            float width = Mathf.Max(120f, contentW - PageInset * 2f);
            float padX = PageInset;
            float rowH = UiToolbar.ButtonHeight;
            float topY = 7f;
            float leftEnd = padX;

            if (pPolityCount > 1)
            {
                _prevBtn.SetPosition(leftEnd, topY);
                leftEnd += _prevBtn.width + 6f;
            }

            bool showLabel = !string.IsNullOrEmpty(_polityText.text);
            _polityText.gameObject.SetActive(showLabel);
            if (showLabel)
            {
                float maxLabelW = Mathf.Max(80f, width * 0.38f);
                float est = Mathf.Min(maxLabelW, Mathf.Ceil(UiTextFit.Estimate(_polityText.text, _polityText.fontSize)) + 8f);
                float lh = Mathf.Ceil(_polityText.fontSize * 1.45f);
                UiKit.TopLeft(_polityText.rectTransform, leftEnd, topY + (rowH - lh) * 0.5f, est, lh);
                leftEnd += est + 6f;
            }

            if (pPolityCount > 1)
            {
                _nextBtn.SetPosition(leftEnd, topY);
                leftEnd += _nextBtn.width + 8f;
            }

            UiToolbar.StoneButton[] actions = _pen.rect.gameObject.activeSelf
                ? new[] { _backBtn, _chronicleBtn, _templeBtn, _lingyanBtn, _dataBtn, _pen, _exportBtn }
                : new[] { _backBtn, _chronicleBtn, _templeBtn, _lingyanBtn, _dataBtn, _exportBtn };
            float actionsTotal = 0f;
            for (int i = 0; i < actions.Length; i++)
                actionsTotal += actions[i].width + (i > 0 ? 6f : 0f);

            float x;
            if (leftEnd + actionsTotal <= contentW - padX)
            {
                x = contentW - padX - actionsTotal;
            }
            else
            {
                topY += rowH + 6f;
                x = padX;
            }

            for (int i = 0; i < actions.Length; i++)
            {
                UiToolbar.StoneButton btn = actions[i];
                if (x > padX && x + btn.width > contentW - padX)
                {
                    topY += rowH + 6f;
                    x = padX;
                }
                btn.SetPosition(x, topY);
                x += btn.width + 6f;
            }

            float barH = topY + rowH + 7f;
            UiKit.TopLeft(_toolbarBar, 0f, 0f, contentW, barH);
            float y = barH;

            bool hasSecNav = _sectionButtons.Count > 0;
            _secBar.gameObject.SetActive(hasSecNav);
            if (hasSecNav)
            {
                float sx = padX;
                float sy = 5f;
                float sh = 24f;
                for (int i = 0; i < _sectionButtons.Count; i++)
                {
                    UiToolbar.StoneButton btn = _sectionButtons[i];
                    if (sx > padX && sx + btn.width > contentW - padX)
                    {
                        sx = padX;
                        sy += sh + 5f;
                    }
                    btn.SetPosition(sx, sy);
                    sx += btn.width + 6f;
                }
                float secH = sy + sh + 5f;
                UiKit.TopLeft(_secBar, 0f, y, contentW, secH);
                y += secH;
            }

            y += Gap;
            float wellH = Mathf.Max(100f, _window.ContentHeight - y - 10f);
            UiKit.TopLeft(_well, PageInset, y, width, wellH);

            float scrollTop = y + WellPad;
            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            float scrollH = Mathf.Max(80f, wellH - WellPad * 2f);
            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset + WellPad, scrollTop, scrollW, scrollH);
            _scroll.SetWidth(scrollW);
            _scroll.SetSource(_window.Content, scrollTop + 10f + WellPad);
        }

        private static string TrimDetailIndent(string pText)
        {
            int i = 0;
            while (i < pText.Length && pText[i] == '　') i++;
            return i == 0 ? pText : pText.Substring(i);
        }

        /// <summary>
        /// pDetail 来自导出器（0 纪事 / 2 任期数据 / 3 战事数据），不靠数空格猜内容。
        /// </summary>
        private void AddParagraph(string pText, float pWidth, bool pSection, int pDetail)
        {
            if (pSection)
            {
                RectTransform header = UiSectionHeader.Centered(_column, pWidth, pText.Trim());
                _sectionRows.Add(header);
                return;
            }

            bool data = pDetail > 0;
            bool note = pDetail >= 3;
            if (data) pText = TrimDetailIndent(pText);

            float inset = data ? 28f : 14f;
            float top = data ? 5f : 3f;
            float textWidth = Mathf.Max(60f, pWidth - inset - 14f);
            RectTransform row = NewRow(pWidth);

            if (data)
            {
                // L-2 阴刻数据块 + 左端 2px 古铜（任期）/ 朱砂（战事）竖标
                GameObject boxGo = new GameObject("cn_country_data_well", typeof(RectTransform), typeof(Image));
                boxGo.transform.SetParent(row, false);
                RectTransform boxRect = boxGo.transform as RectTransform;
                Image boxImg = boxGo.GetComponent<Image>();
                boxImg.sprite = UiChrome.RecessWell(true);
                boxImg.type = Image.Type.Sliced;
                boxImg.color = Color.white;
                boxImg.raycastTarget = false;

                float innerW = Mathf.Max(40f, textWidth - 16f);
                Text dt = UiKit.TextAt(boxRect, pText,
                    note ? UiPalette.ReaderNoteSize : UiPalette.ReaderDetailSize,
                    TextAnchor.UpperLeft,
                    note ? UiPalette.SlabInkMuted : UiPalette.SlabInk,
                    10f, 5f, innerW, Mathf.Ceil(UiPalette.ReaderDetailSize * 1.45f), UiFontRole.Body);
                dt.name = note ? "cn_country_note" : "cn_country_data";
                dt.supportRichText = false;
                dt.raycastTarget = false;
                float dh = PlaceParagraph(dt, 10f, 5f, innerW);
                float boxH = dh + 10f;
                UiKit.TopLeft(boxRect, inset, 1f, textWidth, boxH);

                GameObject bar = new GameObject("cn_country_data_accent", typeof(RectTransform), typeof(Image));
                bar.transform.SetParent(boxRect, false);
                UiKit.TopLeft(bar.transform as RectTransform, 1f, 1f, 2f, Mathf.Max(4f, boxH - 2f));
                Image barImg = bar.GetComponent<Image>();
                barImg.color = note ? UiPalette.MartialInk : UiPalette.Bronze;
                barImg.raycastTarget = false;

                SetRowHeight(row, boxH + 4f);
                return;
            }

            Text text = UiKit.TextAt(row, pText, UiPalette.ReaderBodySize, TextAnchor.UpperLeft,
                UiPalette.SlabInk, inset, top, textWidth, Mathf.Ceil(UiPalette.ReaderBodySize * 1.45f), UiFontRole.Body);
            text.name = "cn_country_text";
            text.supportRichText = false;
            text.raycastTarget = false;
            float height = PlaceParagraph(text, inset, top, textWidth);
            SetRowHeight(row, height + 10f);
        }

        private void ToggleData()
        {
            _showData = !_showData;
            Render(false);
        }

        private void ScrollToSection(int pIndex)
        {
            if (pIndex < 0 || pIndex >= _sectionRows.Count) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            _scroll.scroll.StopMovement();
            float range = _scroll.content.rect.height - _scroll.scroll.viewport.rect.height;
            float top = -_sectionRows[pIndex].anchoredPosition.y;
            _scroll.scroll.verticalNormalizedPosition = range <= 0f ? 1f : 1f - Mathf.Clamp01(top / range);
        }

        private static float PlaceParagraph(Text pText, float pX, float pY, float pWidth)
        {
            return ReaderParagraph.Place(pText, pX, pY, pWidth);
        }

        private void OpenIndex()
        {
            Transform anchor = _window != null ? _window.Content : null;
            CountryIndexWindow.Open(anchor);
            Close();
        }

        private void OpenChronicle()
        {
            if (_kingdomId < 0L || _window == null) return;
            ChronicleWindow.OpenHistory(_kingdomId, _window.Content);
        }

        private void OpenTemple()
        {
            if (_window != null) TempleHallWindow.Open(_kingdomId, _window.Content, _polityIndex);
        }

        private void OpenLingyan()
        {
            if (_window != null) LingyanGalleryWindow.Open(_kingdomId, _window.Content, _polityIndex);
        }

        internal static void RefreshForKingdom(long pKingdomId)
        {
            if (_instance != null && _instance._kingdomId == pKingdomId) _instance.Render(false);
        }

        private void Export()
        {
            string path;
            if (!ChronicleExport.TryWriteCountryHistory(_kingdomId, false, _polityIndex, out path))
            {
                WorldTip.showNowTop(UiKit.Localize("cn_country_export_failed", "导出失败，详见日志"), false);
                return;
            }

            WorldTip.showNowTop(UiKit.Localize("cn_country_export_done", "已导出：") + path, false);
            Debug.Log("[CN_Lineage] 国家史导出：" + path);
        }

        private static string PolityName(long pKingdomId, int pPolityIndex)
        {
            List<PolityView> polities = LineageLedger.PolitiesOf(pKingdomId);
            if (polities.Count > 0)
            {
                int index = pPolityIndex <= 0 || pPolityIndex > polities.Count
                    ? polities.Count
                    : pPolityIndex;
                PolityView view = polities[index - 1];
                string name = string.IsNullOrEmpty(view.dynastyName) ? view.name : view.dynastyName;
                if (!string.IsNullOrEmpty(name)) return name;
            }

            CountryRecord record;
            LineageLedger.TryGetCountry(pKingdomId, out record);
            return record == null ? UiKit.Localize("cn_country_history_title", "国史") : CountryName(record);
        }

        private RectTransform NewRow(float pWidth)
        {
            GameObject go = new GameObject("cn_country_row", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(_column, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, 1f);
            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            return rect;
        }

        private static void SetRowHeight(RectTransform pRow, float pHeight)
        {
            if (pRow == null) return;
            pRow.sizeDelta = new Vector2(pRow.sizeDelta.x, pHeight);
            LayoutElement layout = pRow.GetComponent<LayoutElement>();
            if (layout != null)
            {
                layout.preferredHeight = pHeight;
                layout.minHeight = pHeight;
            }
        }

        private void Update()
        {
            if (HeavenlyPenModal.GateChanged(ref _penAvailable)) RefreshPen();
            if (_window == null || !LineageLedger.WorldReady) Close();
        }

        /// <summary>目录行与详情标题共用的国名：最后记录名优先，否则首见名，再退无名之国。</summary>
        internal static string CountryName(CountryRecord pRecord)
        {
            if (pRecord == null) return UiKit.Localize("cn_country_unnamed", "无名之国");
            string name = pRecord.Name();
            return string.IsNullOrEmpty(name) ? UiKit.Localize("cn_country_unnamed", "无名之国") : name;
        }
    }
}
