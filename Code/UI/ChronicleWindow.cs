using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 本纪 / 实录 / 列传（UI 3.4 口径 A 定尺石雕阅读窗）。
    ///
    /// 与「传承核查」同源（都读 LineageReport.Build），但定位不同：那一页是核对用的简表，
    /// 这里是可以读的史传——顶栏居中 L-2 嵌匾、单行紧凑 L-1 凹槽工具带（L-2 三态分段开关 + 模式联动钮）、
    /// L-2 卷首摘要条与 L-1 内凹滚动阅读槽；列传遵循宪法 10.11.6/10.11.7 先出名录、点选一人成篇。
    /// </summary>
    internal sealed class ChronicleWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;

        private const float PageInset = 14f;
        private const float WellPad = 6f;
        private const float Gap = 8f;
        private const float SectionHeight = 34f;
        private readonly Dictionary<long, ChronicleExport.KingBook> _kingBooks = new Dictionary<long, ChronicleExport.KingBook>();
        private const float VolumeWidth = 68f;
        private const float ColumnGap = 12f;
        private const float ParagraphGap = 7f;
        private float ListWidth { get { return _scroll == null ? 240f : _scroll.ListWidth - 4f; } }

        private static ChronicleWindow _instance;

        private enum ReaderMode { Chronicle, Annals, Biographies }
        private bool _biographyFacts;
        private UiToolbar.StoneButton _biographyFactsBtn;
        private enum BioFilter { All, Imperial, Governor, Chief, Generalship }

        private ReaderMode _mode;
        private BioFilter _bioFilter;
        private Kingdom _kingdom;
        private long _kingdomId = -1L;
        private int _polityIndex;
        // 列传按人成篇（宪法 10.11.7）：-1 表示正在看名录，>=0 表示只看这一人。
        private long _biographyActor = -1L;
        private string _titleName = string.Empty;
        private bool _history;
        private bool _ended;
        private bool _penAvailable;
        internal static void RefreshPen() { if (_instance != null) _instance.Render(false); }
        private UiToolbar.StoneButton _pen;
        private DynastyScope _scope = DynastyScope.Current;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private RectTransform _toolbarBar;
        private RectTransform _masthead;
        private RectTransform _well;
        private UiToolbar.SegmentedGroup _modeSeg;
        private RectTransform _scopeSep;
        private UiToolbar.StoneButton _scopeBtn;
        private UiToolbar.StoneButton _lineageBtn;
        private UiToolbar.StoneButton _expandBtn;
        private UiToolbar.StoneButton _collapseBtn;
        private UiToolbar.StoneButton _dataBtn;
        private UiToolbar.StoneButton _annotateBtn;
        private UiToolbar.StoneButton _exportBtn;
        private Text _statsText;
        private Text _extentText;
        private bool _expand_all;
        private bool _annotate;
        private bool _showData;
        private readonly HashSet<string> _open = new HashSet<string>();
        private readonly Dictionary<string, VolumeSlot> _volumeSlots = new Dictionary<string, VolumeSlot>();

        internal static void Open(Kingdom pKingdom, Transform pAnchor)
        {
            Open(pKingdom, pAnchor, DynastyScope.Current);
        }

        internal static void Open(Kingdom pKingdom, Transform pAnchor, DynastyScope pScope)
        {
            if (pKingdom == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (!_instance._history && _instance._kingdom == pKingdom)
                {
                    _instance._scope = pScope;
                    _instance._mode = ReaderMode.Chronicle;
                    _instance._bioFilter = BioFilter.All;
                    _instance._biographyActor = -1L;
                    _instance._modeSeg?.SetSelected(0);
                    _instance._window.SetTitle(Title(pKingdom));
                    _instance.gameObject.SetActive(true);
                    _instance.transform.SetAsLastSibling();
                    _instance.Render(true);
                    return;
                }
                Close();
            }

            UiWindow window = UiWindow.OpenReader(pAnchor, PlaqueStyle.History, Title(pKingdom), DesignWidth, DesignHeight,
                delegate { _instance = null; });
            if (window == null) return;

            ChronicleWindow shell = window.gameObject.AddComponent<ChronicleWindow>();
            shell._window = window;
            shell._kingdom = pKingdom;
            shell._kingdomId = pKingdom.getID();
            shell._titleName = pKingdom.name;
            shell._history = false;
            shell._ended = false;
            shell._scope = pScope;
            _instance = shell;

            shell.Build();
            shell.Render(true);
            shell._window.EnableResponsive(() => shell.Reflow());
        }

        /// <summary>亡国/旧档本纪：只认 kingdomId，不要求 Kingdom 存活或被选中（D103/E）。</summary>
        internal static void OpenHistory(long pKingdomId, Transform pAnchor)
        {
            OpenHistory(pKingdomId, pAnchor, DynastyScope.Current, 0);
        }

        internal static void OpenHistory(long pKingdomId, Transform pAnchor, DynastyScope pScope, int pPolityIndex = 0)
        {
            if (pKingdomId < 0L || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._history && _instance._kingdomId == pKingdomId)
                {
                    _instance._scope = pScope;
                    _instance._polityIndex = pPolityIndex > 0 ? pPolityIndex : 0;
                    _instance._mode = ReaderMode.Chronicle;
                    _instance._bioFilter = BioFilter.All;
                    _instance._biographyActor = -1L;
                    _instance._modeSeg?.SetSelected(0);
                    _instance._window.SetTitle(_instance._titleName + L("cn_chronicle_title", "本纪"));
                    _instance.gameObject.SetActive(true);
                    _instance.transform.SetAsLastSibling();
                    _instance.Render(true);
                    return;
                }
                Close();
            }

            CountryRecord country;
            LineageLedger.TryGetCountry(pKingdomId, out country);
            string name = country == null ? string.Empty : country.Name();
            if (string.IsNullOrEmpty(name)) name = "第 " + pKingdomId + " 国";

            UiWindow window = UiWindow.OpenReader(pAnchor, PlaqueStyle.History, name + L("cn_chronicle_title", "本纪"),
                DesignWidth, DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            ChronicleWindow shell = window.gameObject.AddComponent<ChronicleWindow>();
            shell._window = window;
            shell._kingdom = null;
            shell._kingdomId = pKingdomId;
            shell._polityIndex = pPolityIndex > 0 ? pPolityIndex : 0;
            shell._titleName = name;
            shell._history = true;
            shell._ended = country != null && country.HasEnded();
            shell._scope = pScope;
            _instance = shell;

            shell.Build();
            shell.Render(true);
            shell._window.EnableResponsive(() => shell.Reflow());
        }

        internal static void OpenBiography(long pKingdomId, long pActorId, Transform pAnchor)
        {
            if (pActorId < 0 || pAnchor == null) return;
            OpenHistory(pKingdomId, pAnchor, DynastyScope.All);
            if (_instance == null || _instance._kingdomId != pKingdomId) return;
            _instance._mode = ReaderMode.Biographies;
            _instance._biographyActor = pActorId;
            _instance._biographyFacts = false;
            _instance._modeSeg?.SetSelected(2);
            _instance._window.SetTitle(_instance._titleName + L("cn_chronicle_biographies", "列传"));
            _instance.Render(true);
        }

        internal static void RefreshForKingdom(long pKingdomId)
        {
            if (_instance != null && _instance._kingdomId == pKingdomId) _instance.Render(false);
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
            float contentW = _window.ContentWidth;
            float width = Mathf.Max(120f, contentW - PageInset * 2f);

            // 1. L-1 凹槽工具带（三态分段 + 范围 + 模式联动紧凑石钮）
            _toolbarBar = UiToolbar.CreateBar(_window.Content, 0f, 0f, contentW, UiToolbar.BarHeight, "cn_chronicle_toolbar");
            _modeSeg = UiToolbar.CreateSegmented(_toolbarBar, "cn_chronicle_mode_seg",
                new[]
                {
                    L("cn_chronicle_title", "本纪"),
                    L("cn_chronicle_annals", "实录"),
                    L("cn_chronicle_biographies", "列传")
                }, 0, delegate(int idx)
                {
                    SetMode(idx == 1 ? ReaderMode.Annals : idx == 2 ? ReaderMode.Biographies : ReaderMode.Chronicle);
                }, 0f, 0f, 13, 20f);
            _pen = UiToolbar.CompactButton(_toolbarBar, "cn_pen_titles", HeavenlyPenModal.ReignLabel, 0f, 0f,
                delegate { HeavenlyPenModal.OpenReigns(_window.Content, _kingdomId, _scope); });
            _scopeSep = UiToolbar.Separator(_toolbarBar, 0f, 0f, 18f);
            _scopeBtn = UiToolbar.CompactButton(_toolbarBar, "cn_chronicle_scope", ScopeLabel(), 0f, 0f,
                ToggleScope, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _lineageBtn = UiToolbar.CompactButton(_toolbarBar, "cn_chronicle_lineage", L("cn_chronicle_lineage", "宗谱"),
                0f, 0f, OpenLineageOverview, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _expandBtn = UiToolbar.CompactButton(_toolbarBar, "cn_chronicle_expand", L("cn_chronicle_expand", "展开全卷"),
                0f, 0f, ExpandAll, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _collapseBtn = UiToolbar.CompactButton(_toolbarBar, "cn_chronicle_collapse", L("cn_chronicle_collapse", "收起"),
                0f, 0f, CollapseAll, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _dataBtn = UiToolbar.CompactButton(_toolbarBar, "cn_chronicle_data", L("cn_chronicle_data", "数据"),
                0f, 0f, ToggleData, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _annotateBtn = UiToolbar.CompactButton(_toolbarBar, "cn_chronicle_annotate", L("cn_chronicle_annotate", "标注"),
                0f, 0f, ToggleAnnotate, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _biographyFactsBtn = UiToolbar.CompactButton(_toolbarBar, "cn_chronicle_biography_record",
                L("cn_chronicle_biography_record", "纪事"), 0f, 0f, ToggleBiographyFacts,
                UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _exportBtn = UiToolbar.CompactButton(_toolbarBar, "cn_chronicle_export", L("cn_chronicle_export", "导出本纪"),
                0f, 0f, Export, UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 13);

            // 2. L-2 卷首摘要条（统计 + 卷次范围）
            GameObject mhGo = new GameObject("cn_chronicle_masthead", typeof(RectTransform), typeof(Image));
            mhGo.transform.SetParent(_window.Content, false);
            _masthead = mhGo.transform as RectTransform;
            Image mhImg = mhGo.GetComponent<Image>();
            mhImg.sprite = UiChrome.RecessWell(true);
            mhImg.type = Image.Type.Sliced;
            mhImg.color = Color.white;
            mhImg.raycastTarget = false;

            _statsText = UiKit.TextAt(_masthead, string.Empty, UiPalette.ReaderNoteSize,
                TextAnchor.UpperLeft, UiPalette.SlabInkMuted, 12f, 6f, Mathf.Max(40f, width - 24f), 22f);
            _statsText.name = "cn_chronicle_stats";
            _statsText.supportRichText = false;
            _statsText.raycastTarget = false;

            _extentText = UiKit.TextAt(_masthead, string.Empty, 13,
                TextAnchor.UpperLeft, UiPalette.Hint, 12f, 28f, Mathf.Max(40f, width - 24f), 20f);
            _extentText.name = "cn_chronicle_extent";
            _extentText.supportRichText = false;
            _extentText.raycastTarget = false;

            // 3. L-1 凿深内凹阅读石槽 + ClanScrollList
            GameObject wellGo = new GameObject("cn_chronicle_well", typeof(RectTransform), typeof(Image));
            wellGo.transform.SetParent(_window.Content, false);
            _well = wellGo.transform as RectTransform;
            Image wellImg = wellGo.GetComponent<Image>();
            wellImg.sprite = UiChrome.RecessWell(false);
            wellImg.type = Image.Type.Sliced;
            wellImg.color = Color.white;
            wellImg.raycastTarget = false;

            float scrollWidth = Mathf.Max(120f, width - WellPad * 2f);
            _scroll = ClanScrollList.Create(_window.Content, _window.Content, scrollWidth, 0f, 6f,
                "cn_chronicle_scroll", 16f);
            _column = _scroll.content;
        }

        internal void Reflow()
        {
            float position = _scroll.scroll.verticalNormalizedPosition;
            Render(false);
            Canvas.ForceUpdateCanvases();
            _scroll.scroll.verticalNormalizedPosition = position;
        }

        private void LayoutHead()
        {
            float contentW = _window.ContentWidth;
            float width = Mathf.Max(120f, contentW - PageInset * 2f);
            bool isChr = _mode == ReaderMode.Chronicle;
            bool isBio = _mode == ReaderMode.Biographies;

            // 刷新工具钮文案、显隐与高亮态（严格对齐 ChronicleWindow 模式规则）
            _scopeBtn.SetText(ScopeLabel());
            _scopeBtn.SetTone(_scope == DynastyScope.All ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
            _scopeBtn.rect.gameObject.SetActive(!isBio);
            _scopeSep.gameObject.SetActive(!isBio);

            _lineageBtn.rect.gameObject.SetActive(isChr);
            _expandBtn.rect.gameObject.SetActive(isChr);
            _collapseBtn.rect.gameObject.SetActive(isChr);
            _dataBtn.rect.gameObject.SetActive(isChr);
            _annotateBtn.rect.gameObject.SetActive(isChr);
            _biographyFactsBtn.rect.gameObject.SetActive(isBio && _biographyActor >= 0);
            _biographyFactsBtn.SetText(_biographyFacts ? L("cn_chronicle_biographies", "列传")
                : L("cn_chronicle_biography_record", "纪事"));
            _dataBtn.SetTone(_showData ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
            _annotateBtn.SetTone(_annotate ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
            _exportBtn.SetText(isChr ? L("cn_chronicle_export", "导出本纪") : L("cn_chronicle_export_volume", "导出"));

            // 排布凹槽工具带（宽屏单行左/右对齐，窄屏自动温和折为 2 行，绝不重叠）
            float padX = PageInset;
            float topY = 7f;
            float rowH = UiToolbar.ButtonHeight;
            float leftEnd = padX;

            _modeSeg.SetPosition(leftEnd, topY);
            leftEnd += _modeSeg.width + 6f;

            if (!isBio)
            {
                if (leftEnd + 10f + _scopeBtn.width > contentW - padX)
                {
                    topY += rowH + 6f;
                    leftEnd = padX;
                    _scopeSep.gameObject.SetActive(false);
                }
                else
                {
                    UiKit.TopLeft(_scopeSep, leftEnd, topY + (rowH - 18f) * 0.5f, 2f, 18f);
                    leftEnd += 8f;
                }
                _scopeBtn.SetPosition(leftEnd, topY);
                leftEnd += _scopeBtn.width + 8f;
            }

            _penAvailable = HeavenlyPenModal.Available;
            _pen.rect.gameObject.SetActive(isChr && _penAvailable);
            List<UiToolbar.StoneButton> actions = new List<UiToolbar.StoneButton>();
            if (isChr && _penAvailable) actions.Add(_pen);
            if (isChr)
            {
                actions.Add(_lineageBtn);
                actions.Add(_expandBtn);
                actions.Add(_collapseBtn);
                actions.Add(_dataBtn);
                actions.Add(_annotateBtn);
            }
            if (isBio && _biographyActor >= 0) actions.Add(_biographyFactsBtn);
            actions.Add(_exportBtn);

            float actionsTotal = 0f;
            for (int i = 0; i < actions.Count; i++)
                actionsTotal += actions[i].width + (i > 0 ? 6f : 0f);

            float x;
            if (leftEnd + actionsTotal <= contentW - padX)
            {
                // 单行容得下：右侧动作组贴右对齐
                x = contentW - padX - actionsTotal;
            }
            else
            {
                topY += rowH + 6f;
                x = padX;
            }

            for (int i = 0; i < actions.Count; i++)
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

            // 卷首摘要条：宽屏单行（左统计 + 右范围），窄屏分两行测高
            float y = barH + Gap;
            float mhInnerW = Mathf.Max(80f, width - 24f);
            float extentEst = Mathf.Ceil(UiTextFit.Estimate(_extentText.text, _extentText.fontSize)) + 8f;
            float statsEst = Mathf.Ceil(UiTextFit.Estimate(_statsText.text, _statsText.fontSize)) + 8f;
            float mhHeight;
            if (statsEst + extentEst + 16f <= mhInnerW)
            {
                float lineH = Mathf.Max(22f, Mathf.Ceil(_statsText.fontSize * 1.45f));
                _statsText.alignment = TextAnchor.MiddleLeft;
                _extentText.alignment = TextAnchor.MiddleRight;
                UiKit.TopLeft(_statsText.rectTransform, 12f, 6f, mhInnerW - extentEst - 8f, lineH);
                UiKit.TopLeft(_extentText.rectTransform, 12f + mhInnerW - extentEst, 6f, extentEst, lineH);
                mhHeight = lineH + 12f;
            }
            else
            {
                _statsText.alignment = TextAnchor.UpperLeft;
                _extentText.alignment = TextAnchor.UpperLeft;
                float sh = PlaceParagraph(_statsText, 12f, 6f, mhInnerW);
                float eh = PlaceParagraph(_extentText, 12f, 6f + sh + 2f, mhInnerW);
                mhHeight = sh + eh + 14f;
            }
            UiKit.TopLeft(_masthead, PageInset, y, width, mhHeight);
            y += mhHeight + Gap;

            // L-1 内凹阅读槽与滚动区同步落位
            float wellH = Mathf.Max(100f, _window.ContentHeight - y - 10f);
            UiKit.TopLeft(_well, PageInset, y, width, wellH);

            float scrollTop = y + WellPad;
            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            float scrollH = Mathf.Max(80f, wellH - WellPad * 2f);
            RectTransform host = _scroll.transform as RectTransform;
            UiKit.TopLeft(host, PageInset + WellPad, scrollTop, scrollW, scrollH);
            _scroll.SetWidth(scrollW);
            _scroll.SetSource(_window.Content, scrollTop + 10f + WellPad);
        }

        private static float PlaceParagraph(Text pText, float pX, float pY, float pWidth)
        {
            return ReaderParagraph.Place(pText, pX, pY, pWidth);
        }

        private static float Paragraph(Transform pParent, string pName, string pText, int pSize,
            Color pColor, float pX, float pY, float pWidth, bool pRichText = false,
            UiFontRole pRole = UiFontRole.Body)
        {
            Text text = UiKit.TextAt(pParent, pText ?? string.Empty, pSize,
                TextAnchor.UpperLeft, pColor, pX, pY, pWidth, Mathf.Ceil(pSize * 1.45f), pRole);
            text.name = pName;
            text.supportRichText = pRichText;
            text.raycastTarget = false;
            return PlaceParagraph(text, pX, pY, pWidth);
        }

        private void ExpandAll()
        {
            _expand_all = true;
            _open.Clear();
            Render(true);
        }

        private void CollapseAll()
        {
            _expand_all = false;
            _open.Clear();
            Render(true);
        }

        private void ToggleAnnotate()
        {
            _annotate = !_annotate;
            Render(false);
        }

        private void ToggleData()
        {
            _showData = !_showData;
            Render(false);
        }

        private string ScopeLabel()
        {
            if (_scope == DynastyScope.All)
                return L("cn_chronicle_scope_all", "全史");
            if (_polityIndex > 0)
                return string.Format(L("cn_chronicle_scope_polity", "第{0}朝"), ChronicleText.Count(_polityIndex));
            return L("cn_chronicle_scope_current", "本朝");
        }

        private void ToggleScope()
        {
            _scope = _scope == DynastyScope.All ? DynastyScope.Current : DynastyScope.All;
            Render(true);
        }

        private void Export()
        {
            string path;
            if (_mode == ReaderMode.Chronicle)
            {
                if (!ChronicleExport.TryWrite(_kingdomId, false, out path)) path = null;
            }
            else if (_mode == ReaderMode.Biographies && _biographyActor >= 0)
            {
                if (!ExportRun.TryWriteBiography(_kingdomId, _biographyActor, _biographyFacts, out path)) path = null;
            }
            else if (!ExportRun.TryWriteVolume(_kingdomId, _mode == ReaderMode.Biographies,
                _scope, out path)) path = null;

            if (string.IsNullOrEmpty(path))
            {
                WorldTip.showNowTop(L("cn_chronicle_export_failed", "导出失败，详见日志"), false);
                return;
            }

            if (UiMobile.Touch)
                UiExportPreview.ShowFile(path, L("cn_chronicle_export_done", "已导出："));
            else WorldTip.showNowTop(L("cn_chronicle_export_done", "已导出：") + path, false);
            Debug.Log("[CN_Lineage] 本纪导出：" + path);
        }

        /// <summary>
        /// 重画整卷。pResetScroll 只在结构变化时给真（换范围、换目标、窗口打开、全展开/全收起）；
        /// 展开或折叠某一卷必须保留滚动位置。
        /// </summary>
        private void Render(bool pResetScroll = false)
        {
            if (_column == null || _window == null) return;
            UiKit.ApplyFont(_window.Frame);
            if (_mode != ReaderMode.Chronicle)
            {
                RenderBook(pResetScroll);
                return;
            }

            LedgerSummary summary;
            List<LedgerRow> rows = _history
                ? LineageReport.BuildHistory(_kingdomId, out summary, _scope, _scope == DynastyScope.Current ? _polityIndex : 0)
                : LineageReport.Build(_kingdom, out summary, _scope);

            bool all = _scope == DynastyScope.All;
            string realm = string.IsNullOrEmpty(summary.realm) ? _titleName : summary.realm;
            string windowTitle = all
                ? _titleName + L("cn_chronicle_history_title", "国史")
                : realm + L("cn_chronicle_title", "本纪");
            string extent = all
                ? string.Format(L("cn_chronicle_extent_all", "历 {0} 朝 · 共 {1} 卷"),
                    ChronicleText.Count(summary.totalDynasties),
                    ChronicleText.Count(summary.recorded))
                : string.Format(L("cn_chronicle_extent", "卷之一至卷之{0}"),
                    ChronicleText.ChapterNumber(Mathf.Max(1, summary.recorded)));

            _window.SetTitle(windowTitle);
            _window.SetSubtitle(extent);
            _extentText.text = extent;
            _statsText.text = all
                ? ChronicleText.AllStats(summary.totalDynasties, summary.recorded, summary.years)
                : ChronicleText.DynastyStats(summary.dynastyIndex, summary.totalDynasties, realm,
                    RoyalSurname(rows), summary.spans, summary.recorded, summary.dynastyYears,
                    LastCities(rows), LastPopulation(rows));

            LayoutHead();
            UiKit.Clear(_column);
            _kingBooks.Clear();
            _volumeSlots.Clear();

            if (rows.Count == 0)
            {
                UiCompactRow.EmptyRow(_column, ListWidth, L("cn_chronicle_empty", "尚无本纪记录"), 0f, 0f, 64f);
            }

            bool in_annex = false;
            int last_generation = int.MinValue;
            bool last_generation_known = false;
            LedgerRow previous = null;
            for (int i = 0; i < rows.Count; i++)
            {
                LedgerRow row = rows[i];

                if (row.StartsSection(_scope, previous))
                {
                    AddDynastySection(_column, ListWidth, row);
                    in_annex = false;
                    last_generation = int.MinValue;
                    last_generation_known = false;
                }
                previous = row;

                bool annex = ChronicleText.Annex(row.restored, row.recorded) || (row.generationKnown && row.generation <= 0);
                bool section_change = annex != in_annex || i == 0;
                if (section_change)
                {
                    in_annex = annex;
                    AddSection(_column, ListWidth, annex);
                }

                bool generation_head = row.generationKnown && row.generation > 0
                                       && (section_change || !last_generation_known
                                           || row.generation != last_generation);

                AddVolume(_column, ListWidth, row, annex, generation_head, i % 2 == 1);

                last_generation = row.generation;
                last_generation_known = row.generationKnown;
            }

            UiKit.ApplyFont(_window.Frame);
            RectTransform content = _column as RectTransform;
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            if (pResetScroll && _scroll != null) _scroll.ResetToTop();
        }

        private void SetMode(ReaderMode pMode)
        {
            if (_mode == pMode) return;
            _mode = pMode;
            // 进入列传先出名录：单人视角与筛选不跨页签残留。
            if (pMode == ReaderMode.Biographies)
            {
                _biographyActor = -1L;
                _bioFilter = BioFilter.All;
            }
            _modeSeg?.SetSelected(pMode == ReaderMode.Annals ? 1 : pMode == ReaderMode.Biographies ? 2 : 0);
            Render(true);
        }

        private void RenderBook(bool pResetScroll)
        {
            bool biography = _mode == ReaderMode.Biographies;
            string title = L(biography ? "cn_chronicle_biographies" : "cn_chronicle_annals",
                biography ? "列传" : "实录");
            string extent = biography
                ? (_biographyActor >= 0
                    ? L("cn_chronicle_biography_single", "一人一传 · 点「返回名录」回到人名")
                    : L("cn_chronicle_biographies_extent", "历朝人物"))
                : ScopeLabel();

            _window.SetTitle(_titleName + title);
            _window.SetSubtitle(extent);
            _statsText.text = biography
                ? L("cn_chronicle_biography_facts", "君主任期与终局 · 太守实职 · 合法宗子任期")
                : L("cn_chronicle_annals_facts", "本纪冻结原文 · 任外事件补编");
            _extentText.text = extent;

            LayoutHead();
            UiKit.Clear(_column);
            _volumeSlots.Clear();

            if (biography && _biographyActor < 0) AddRoster();
            else if (biography)
            {
                AddBackRow();
                AddBook(_biographyFacts ? ChronicleVolumes.BuildBiographyFacts(_kingdomId, _biographyActor)
                    : ChronicleVolumes.BuildBiography(_kingdomId, _biographyActor), true);
            }
            else AddBook(ChronicleVolumes.BuildAnnals(_kingdomId, _scope, _scope == DynastyScope.Current ? _polityIndex : 0), false);

            UiKit.ApplyFont(_window.Frame);
            RectTransform content = _column as RectTransform;
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            if (pResetScroll) _scroll.ResetToTop();
        }

        private void ToggleBiographyFacts()
        {
            _biographyFacts = !_biographyFacts;
            Render(true);
        }

        /// <summary>整本书按行铺开：标题行用文楷暖金与阴刻石线分层，正文用米白净面排版。</summary>
        private void AddBook(string pBook, bool pBiography)
        {
            if (string.IsNullOrEmpty(pBook)) return;
            string[] lines = pBook.Split('\n');
            bool firstLine = true;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (string.IsNullOrWhiteSpace(line)) continue;

                bool isHeading = firstLine || IsBookHeading(line, pBiography);
                firstLine = false;

                if (isHeading)
                {
                    RectTransform headRow = Row(_column, ListWidth, 1f, UiPalette.Transparent, null);
                    float h = Paragraph(headRow, "cn_chronicle_book_head", line.Trim(),
                        pBiography ? UiPalette.ReaderTitleSize - 4 : UiPalette.ReaderBodySize,
                        UiPalette.SlabGold, 4f, 6f, ListWidth - 8f, false, UiFontRole.Title) + 12f;
                    SetRowHeight(headRow, h);
                    UiKit.Hairline(headRow, 4f, h - 2f, Mathf.Max(8f, ListWidth - 8f), UiPalette.EdgeDark);
                    UiKit.Hairline(headRow, 4f, h - 1f, Mathf.Max(8f, ListWidth - 8f), UiPalette.LipRecessBottom);
                    continue;
                }

                RectTransform row = Row(_column, ListWidth, 1f, UiPalette.Transparent, null);
                float height = Paragraph(row, "cn_chronicle_book_line", line,
                    UiPalette.ReaderBodySize, UiPalette.SlabInk, 4f, 3f, ListWidth - 8f) + ParagraphGap;
                SetRowHeight(row, height);
            }
        }

        private static bool IsBookHeading(string pLine, bool pBiography)
        {
            if (pBiography) return false;
            string trimmed = pLine.Trim();
            if (trimmed == "补编") return true;
            if (trimmed.StartsWith("《", StringComparison.Ordinal)) return true;
            if (trimmed.StartsWith("第", StringComparison.Ordinal) && trimmed.Contains("任　")) return true;
            return false;
        }

        /// <summary>
        /// 名录（宪法 10.11.7）：只出姓名与身份摘要，点谁才成谁的传，余人不解析。
        /// 顶部提供只读筛选分段条（全部/帝王/太守/大宗子/都尉），完全消费 ChronicleBiography 既有字段，不改 10.11.5 排位。
        /// </summary>
        private void AddRoster()
        {
            List<ChronicleBiography> people = ChronicleVolumes.Biographies(_kingdomId);
            if (people == null || people.Count == 0)
            {
                UiCompactRow.EmptyRow(_column, ListWidth, L("cn_chronicle_biography_none", "尚无可考列传。"), 0f, 0f, 64f);
                return;
            }

            // 筛选分段条（只读筛选，保序）
            RectTransform filterRow = Row(_column, ListWidth, 36f, UiPalette.Transparent, null);
            UiToolbar.CreateSegmented(filterRow, "cn_chronicle_bio_filter",
                new[]
                {
                    L("cn_chronicle_bio_filter_all", "全部"),
                    L("cn_chronicle_bio_filter_imperial", "帝王"),
                    L("cn_chronicle_bio_filter_governor", "太守"),
                    L("cn_chronicle_bio_filter_chief", "大宗子"),
                    L("cn_chronicle_bio_filter_generalship", "都尉")
                }, (int)_bioFilter, delegate(int idx)
                {
                    _bioFilter = (BioFilter)idx;
                    Render(true);
                }, 2f, 3f, 12, 16f);

            int shown = 0;
            for (int i = 0; i < people.Count; i++)
            {
                ChronicleBiography person = people[i];
                if (!MatchesBioFilter(person)) continue;

                long actorId = person.actorId;
                string name = string.IsNullOrEmpty(person.name)
                    ? L("cn_chronicle_biography_noname", "姓名失载")
                    : person.name.Trim();
                string summary = ChronicleVolumes.BiographySummary(person);
                string line = summary.Length > 0 ? name + "　·　" + summary : name;

                RectTransform row = RaisedRow(_column, ListWidth, shown % 2 == 1, delegate
                {
                    _biographyActor = actorId;
                    _biographyFacts = false;
                    Render(true);
                });
                float height = Paragraph(row, "cn_chronicle_roster_line", line,
                    UiPalette.ReaderDetailSize, UiPalette.SlabInk, 12f, 8f, ListWidth - 24f) + 16f;
                SetRowHeight(row, Mathf.Max(42f, height));
                shown++;
            }

            if (shown == 0)
            {
                UiCompactRow.EmptyRow(_column, ListWidth, L("cn_chronicle_bio_filter_empty", "该分类下尚无可考人物。"), 0f, 0f, 56f);
            }
        }

        private bool MatchesBioFilter(ChronicleBiography pPerson)
        {
            if (pPerson == null) return false;
            switch (_bioFilter)
            {
                case BioFilter.Imperial:
                    return pPerson.imperial || pPerson.kingTerms >= 2;
                case BioFilter.Governor:
                    return pPerson.governorYears >= 20;
                case BioFilter.Chief:
                    return pPerson.chiefs != null && pPerson.chiefs.Count > 0;
                case BioFilter.Generalship:
                    return pPerson.generalships != null && pPerson.generalships.Count > 0;
                default:
                    return true;
            }
        }

        /// <summary>单人传文顶部的返回行：点回名录，不关窗、不换页签。</summary>
        private void AddBackRow()
        {
            RectTransform row = Row(_column, ListWidth, 36f, UiPalette.Transparent, null);
            UiToolbar.CompactButton(row, "cn_chronicle_bio_back",
                L("cn_chronicle_biography_back", "‹ 返回名录"), 2f, 3f, delegate
                {
                    _biographyActor = -1L;
                    Render(true);
                }, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
        }

        private void AddSection(Transform pParent, float pWidth, bool pAnnex)
        {
            if (!pAnnex)
            {
                UiSectionHeader.Centered(pParent, pWidth, L("cn_chronicle_main", "正 卷"));
                return;
            }

            RectTransform row = Row(pParent, pWidth, SectionHeight, UiPalette.Transparent, null);
            float labelH = Mathf.Ceil(UiPalette.ReaderNoteSize * 1.45f);
            Text label = UiKit.TextAt(row, L("cn_chronicle_annex", "附卷"), UiPalette.ReaderNoteSize,
                TextAnchor.MiddleLeft, UiPalette.SealInk, 4f, (SectionHeight - labelH) * 0.5f, 76f, labelH, UiFontRole.Title);
            label.supportRichText = false;
            label.raycastTarget = false;
            UiKit.Hairline(row, 4f, SectionHeight - 2f, Mathf.Max(8f, pWidth - 8f), UiPalette.EdgeDark);
            UiKit.Hairline(row, 4f, SectionHeight - 1f, Mathf.Max(8f, pWidth - 8f), UiPalette.LipRecessBottom);
        }

        /// <summary>全史视图的朝标题：L-2 阴刻带 + 左端 3px 古铜标 + 本朝/前朝 + 朝代名 + 起年。</summary>
        private void AddDynastySection(Transform pParent, float pWidth, LedgerRow pRow)
        {
            GameObject go = new GameObject("cn_chronicle_dynasty_bar", typeof(RectTransform), typeof(Image),
                typeof(LayoutElement));
            go.transform.SetParent(pParent, false);
            RectTransform row = go.transform as RectTransform;
            UiKit.TopLeft(row, 0f, 0f, pWidth, SectionHeight);

            Image bg = go.GetComponent<Image>();
            bg.sprite = UiChrome.RecessWell(true);
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
            bg.raycastTarget = false;

            string state = pRow.dynastyCurrent
                ? L(_ended ? "cn_chronicle_dynasty_last" : "cn_chronicle_dynasty_current",
                    _ended ? "末朝" : "本朝")
                : L("cn_chronicle_dynasty_past", "前朝");
            string label = state + " · " + pRow.DynastyLabel;
            if (pRow.dynastyStartYear > 0) label += "（第 " + pRow.dynastyStartYear + " 年起）";

            UiToolbar.StoneButton historyBtn = null;
            float rightReserve = 22f;
            if (pRow.dynastyIndex > 0)
            {
                int targetPolity = pRow.dynastyIndex;
                historyBtn = UiToolbar.CompactButton(row, "cn_chronicle_dynasty_history",
                    L("cn_chronicle_open_country_history", "该朝国史"), 0f, 0f,
                    delegate { CountryHistoryWindow.OpenPolity(_kingdomId, targetPolity, _window.Content); },
                    UiToolbar.ButtonTone.Gold, 0f, 24f, 12);
                rightReserve = historyBtn.width + 20f;
            }

            float height = Paragraph(row, "cn_chronicle_dynasty", label, UiPalette.ReaderDetailSize,
                UiPalette.SlabGold, 14f, 7f, Mathf.Max(80f, pWidth - rightReserve), false, UiFontRole.Title) + 14f;
            float finalH = Mathf.Max(SectionHeight, height);
            if (historyBtn != null)
            {
                finalH = Mathf.Max(finalH, historyBtn.height + 8f);
                historyBtn.SetPosition(Mathf.Max(14f, pWidth - historyBtn.width - 8f), (finalH - historyBtn.height) * 0.5f);
            }
            SetRowHeight(row, finalH);

            // 左侧 3px 古铜竖标
            GameObject stripe = new GameObject("cn_dynasty_stripe", typeof(RectTransform), typeof(Image));
            stripe.transform.SetParent(row, false);
            UiKit.TopLeft(stripe.transform as RectTransform, 1f, 1f, 3f, Mathf.Max(4f, row.sizeDelta.y - 2f));
            Image stripeImg = stripe.GetComponent<Image>();
            stripeImg.color = UiPalette.Bronze;
            stripeImg.raycastTarget = false;
        }

        private void AddVolume(Transform pParent, float pWidth, LedgerRow pRow, bool pAnnex,
                               bool pGenerationHead, bool pAltRow)
        {
            string key = Key(pRow);
            RectTransform row = RaisedRow(pParent, pWidth, pAltRow,
                pRow.recorded ? (UnityAction)delegate { Toggle(key); } : null);
            row.name = "cn_chronicle_volume";
            _volumeSlots[key] = new VolumeSlot(row, pRow, pAnnex, pGenerationHead, pAltRow);
            FillVolume(row, pWidth, key, pRow, pGenerationHead, pAltRow);
        }

        private void FillVolume(RectTransform row, float pWidth, string key, LedgerRow pRow,
                                bool pGenerationHead, bool pAltRow)
        {
            bool open = _expand_all || (pRow.recorded && _open.Contains(key));
            Image bg = row.GetComponent<Image>();
            if (bg != null)
            {
                bg.color = pAltRow ? UiPalette.SlabRowEven : UiPalette.SlabRowOdd;
            }
            UiKit.Hairline(row, 1f, 1f, Mathf.Max(0f, pWidth - 2f), open ? UiPalette.Bronze : UiPalette.LipTop);

            float kingX = VolumeWidth + ColumnGap + 6f;
            float toggleW = pRow.recorded ? 56f : 0f;
            float bodyWidth = Mathf.Max(80f, pWidth - kingX - ColumnGap);
            float titleWidth = Mathf.Max(60f, bodyWidth - toggleW);
            float y = 10f;

            float chapterHeight = Paragraph(row, "cn_chronicle_chapter", ChronicleText.Chapter(pRow.volume),
                UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted, 10f, y, VolumeWidth - 6f);
            if (pGenerationHead)
                chapterHeight += Paragraph(row, "cn_chronicle_generation", ChronicleText.Volume(pRow.generation),
                    UiPalette.ReaderNoteSize, UiPalette.Hint, 10f, y + chapterHeight, VolumeWidth - 6f);

            ChronicleExport.KingBook book = null;
            if (open && pRow.recordIndex >= 0 && !_kingBooks.TryGetValue(pRow.kingdomId, out book)
                && LineageLedger.TryGet(pRow.kingdomId, out KingdomLedger ledger))
            {
                book = new ChronicleExport.KingBook(ledger, Date.getCurrentYear());
                _kingBooks.Add(pRow.kingdomId, book);
            }
            string heading = book == null ? KingCell(pRow) : book.Heading(pRow.recordIndex, pRow.temple);
            float titleHeight = Paragraph(row, "cn_chronicle_king", heading,
                UiPalette.ReaderBodySize, UiPalette.SlabInk, kingX, y, titleWidth, true);
            if (pRow.recorded)
            {
                string toggleText = open ? L("cn_chronicle_fold_mark", "收起 ▴") : L("cn_chronicle_open_mark", "展卷 ▾");
                float markH = Mathf.Ceil(12 * 1.45f);
                Text mark = UiKit.TextAt(row, toggleText, 12, TextAnchor.MiddleRight, UiPalette.SlabInkFaint,
                    kingX + titleWidth, y + 2f, toggleW, markH);
                mark.supportRichText = false;
                mark.raycastTarget = false;
            }

            Action single = pRow.recorded ? (Action)delegate { Toggle(key); } : null;
            AddKingHit(row, kingX, y, bodyWidth, titleHeight, single, delegate { OpenLineageFor(pRow); });
            y += titleHeight + 2f;

            if (book != null)
            {
                foreach (string paragraph in book.Body(pRow.recordIndex, pRow.temple).Split('\n'))
                    y += Paragraph(row, "cn_chronicle_event", paragraph, UiPalette.ReaderBodySize,
                        UiPalette.SlabInk, kingX, y, bodyWidth) + ParagraphGap;
            }
            if (book == null || _showData)
            {
                string metadata = pRow.RelationText + "　·　" + pRow.ReignText;
                y += Paragraph(row, "cn_chronicle_metadata", metadata, UiPalette.ReaderDetailSize,
                    RelationColor(pRow), kingX, y, bodyWidth) + ParagraphGap;
            }
            y = Mathf.Max(y, 10f + chapterHeight);

            if (pRow.recorded && _showData)
            {
                string realm = ReignStatsText.ReignTerritory(pRow.hasReignStats,
                    pRow.startCities, pRow.endCities, pRow.startLand, pRow.endLand,
                    pRow.startPopulation, pRow.endPopulation, pRow.startTroops, pRow.endTroops,
                    string.IsNullOrEmpty(pRow.endCapital) ? pRow.startCapital : pRow.endCapital);
                string wars = pRow.hasReignStats
                    ? ChronicleExport.WarText(pRow.warsWon, pRow.warsLost, pRow.warsPeace,
                        pRow.deadOurs, pRow.deadTheirs)
                    : ReignStatsText.MissingStats;

                // L-2 阴刻数据槽
                GameObject boxGo = new GameObject("cn_chronicle_data_box", typeof(RectTransform), typeof(Image));
                boxGo.transform.SetParent(row, false);
                RectTransform boxRect = boxGo.transform as RectTransform;
                Image boxImg = boxGo.GetComponent<Image>();
                boxImg.sprite = UiChrome.RecessWell(true);
                boxImg.type = Image.Type.Sliced;
                boxImg.color = Color.white;
                boxImg.raycastTarget = false;

                float innerW = Mathf.Max(60f, bodyWidth - 16f);
                float by = 6f;
                by += Paragraph(boxRect, "cn_chronicle_realm",
                    L("cn_chronicle_realm", "疆域") + "：" + realm,
                    UiPalette.ReaderNoteSize, UiPalette.SlabInk, 8f, by, innerW) + 4f;
                by += Paragraph(boxRect, "cn_chronicle_war",
                    L("cn_chronicle_war", "战事") + "：" + wars,
                    UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted, 8f, by, innerW) + 6f;
                UiKit.TopLeft(boxRect, kingX, y, bodyWidth, by);
                y += by + ParagraphGap;
            }

            if (_annotate || book == null)
            {
                foreach (string note in DetailLines(pRow))
                {
                    float nh = Paragraph(row, "cn_chronicle_note", note, UiPalette.ReaderNoteSize,
                        UiPalette.SlabInkMuted, kingX + 8f, y, Mathf.Max(60f, bodyWidth - 8f));
                    UiKit.VLine(row, kingX, y + 2f, Mathf.Max(10f, nh - 4f), UiPalette.BronzeDim);
                    y += nh + ParagraphGap;
                }
            }

            if (_annotate && !string.IsNullOrEmpty(pRow.posthumousReason))
                y += Paragraph(row, "cn_chronicle_annotation", ChronicleText.Posthumous(pRow.posthumousReason),
                    UiPalette.ReaderNoteSize, UiPalette.Hint, kingX, y, bodyWidth) + ParagraphGap;

            float height = y + 12f;
            SetRowHeight(row, height);
            UiKit.VLine(row, VolumeWidth + 6f, 10f, Mathf.Max(16f, height - 22f), UiPalette.Alpha(UiPalette.Bronze, 0.28f));
        }

        private static string[] DetailLines(LedgerRow pRow)
        {
            if (!pRow.recorded) return new string[0];
            if (!ChronicleText.ExceptionalSuccession(pRow.recorded, pRow.isFirst, pRow.restored,
                    pRow.accessionKind == AccessionKinds.DynastyFounded, pRow.degree))
                return new string[0];

            string text = pRow.narrative;
            if (string.IsNullOrEmpty(text)) return new string[0];

            string[] raw = text.Split('\n');
            List<string> lines = new List<string>(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                string line = raw[i].Trim();
                if (line.Length > 0) lines.Add(line);
            }

            return lines.ToArray();
        }

        private static string KingCell(LedgerRow pRow)
        {
            string king = EscapeRich(pRow.KingText);
            string title = EscapeRich(pRow.StyleTitle);
            if (string.IsNullOrEmpty(title)) return Wrap(UiPalette.SlabInk, king);
            Color color = pRow.reigning ? UiPalette.SlabGold : TitleColor(pRow);
            return Wrap(color, title) + "　" + Wrap(UiPalette.SlabInk, king);
        }

        private static string EscapeRich(string pText)
        {
            return string.IsNullOrEmpty(pText) ? string.Empty : pText.Replace('<', '＜').Replace('>', '＞');
        }

        private static Color TitleColor(LedgerRow pRow)
        {
            return string.IsNullOrEmpty(pRow.posthumous) ? UiPalette.SlabInkMuted : UiPalette.SlabInk;
        }

        private static Color RelationColor(LedgerRow pRow)
        {
            if (!pRow.recorded || pRow.isFirst) return UiPalette.SlabInkMuted;
            if (pRow.accessionKind == AccessionKinds.DynastyFounded) return UiPalette.SlabGold;
            if (pRow.restored) return UiPalette.Hint;
            if (pRow.degree == KinDegree.Collateral) return UiPalette.SlabGold;
            return UiPalette.SlabInkMuted;
        }

        private static string Wrap(Color pColor, string pText)
        {
            if (string.IsNullOrEmpty(pText)) return string.Empty;
            return "<color=#" + ColorUtility.ToHtmlStringRGB(pColor) + ">" + pText + "</color>";
        }

        private void OpenLineageOverview()
        {
            if (_window == null)
            {
                WorldTip.showNowTop(L("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主"), false);
                return;
            }

            List<LedgerRow> rows = _history
                ? LineageReport.BuildHistory(_kingdomId, out _, _scope)
                : LineageReport.Build(_kingdom, out _);
            if (rows.Count == 0)
            {
                WorldTip.showNowTop(L("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主"), false);
                return;
            }

            LedgerRow target = null;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                if (rows[i].reigning && rows[i].toId > 0L) { target = rows[i]; break; }
            }
            if (target == null)
            {
                for (int i = rows.Count - 1; i >= 0; i--)
                {
                    if (rows[i].toId > 0L) { target = rows[i]; break; }
                }
            }
            if (target == null)
            {
                WorldTip.showNowTop(L("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主"), false);
                return;
            }

            OpenLineageFor(target);
        }

        private void OpenLineageFor(LedgerRow pRow)
        {
            if (_window == null) return;
            LineageEntry.Open(pRow, _window.Content, "本纪");
        }

        private void Toggle(string pKey)
        {
            if (_open.Contains(pKey)) _open.Remove(pKey);
            else _open.Add(pKey);
            if (RebuildVolume(pKey)) return;
            Render(false);
        }

        private bool RebuildVolume(string pKey)
        {
            VolumeSlot slot;
            if (!_volumeSlots.TryGetValue(pKey, out slot)) return false;
            if (slot.row == null) return false;

            UiKit.Clear(slot.row);
            FillVolume(slot.row, ListWidth, pKey, slot.data, slot.generationHead, slot.altRow);
            UiKit.ApplyFont(slot.row);

            RectTransform content = _column as RectTransform;
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            return true;
        }

        private sealed class VolumeSlot
        {
            internal readonly RectTransform row;
            internal readonly LedgerRow data;
            internal readonly bool annex;
            internal readonly bool generationHead;
            internal readonly bool altRow;

            internal VolumeSlot(RectTransform pRow, LedgerRow pData, bool pAnnex, bool pGenerationHead, bool pAltRow)
            {
                row = pRow;
                data = pData;
                annex = pAnnex;
                generationHead = pGenerationHead;
                altRow = pAltRow;
            }
        }

        private static string Key(LedgerRow pRow)
        {
            return pRow.toId + ":" + pRow.year + ":" + pRow.index;
        }

        private static void AddKingHit(Transform pParent, float pX, float pY, float pWidth, float pHeight,
                                       Action pSingle, Action pDouble)
        {
            GameObject go = new GameObject("cn_chronicle_king_hit", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);

            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

            Image image = go.GetComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = true;

            UiHover.Attach(image, Color.clear);
            UiDoubleClick.Attach(go, pSingle, pDouble);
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

        private static RectTransform RaisedRow(Transform pParent, float pWidth, bool pAltRow, UnityAction pOnClick)
        {
            GameObject go = new GameObject("cn_chronicle_raised_row", typeof(RectTransform), typeof(Image),
                typeof(LayoutElement));
            go.transform.SetParent(pParent, false);

            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, 40f);

            Image bg = go.GetComponent<Image>();
            bg.sprite = UiChrome.RaisedPlinth();
            bg.type = Image.Type.Sliced;
            bg.color = pAltRow ? UiPalette.SlabRowEven : UiPalette.SlabRowOdd;
            bg.raycastTarget = pOnClick != null;

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = 40f;
            layout.minHeight = 40f;

            if (pOnClick != null)
            {
                Button button = go.AddComponent<Button>();
                button.targetGraphic = bg;
                button.transition = Selectable.Transition.ColorTint;
                button.colors = UiPalette.StoneTint();
                button.onClick.AddListener(pOnClick);
            }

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
            return UiKit.Localize(pKey, pFallback);
        }

        private void Update()
        {
            if (HeavenlyPenModal.GateChanged(ref _penAvailable)) RefreshPen();
            if (_history)
            {
                if (!LineageLedger.WorldReady) Close();
                return;
            }

            if (_kingdom == null) Close();
            else if (SelectedMetas.selected_kingdom != _kingdom) Close();
        }
    }
}
