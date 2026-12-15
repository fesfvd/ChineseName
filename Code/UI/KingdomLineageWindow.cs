using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 传承核查的独立宽窗（UI 3.4 口径 A 定尺石雕宽窗）。
    ///
    /// 王国窗口里的「传承」页签原样保留原版宿主壳（绝不设法统列）；
    /// 本窗与页签共用 LineageReport 与 KingdomLineageTable，宽窗保留独立 40px「法统」列、
    /// 帝系一行制、亡国后导出只读禁用态与底部传承概况入口条。
    /// </summary>
    internal sealed class KingdomLineageWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = 14f;
        private const float WellPad = 4f;
        private const float Gap = 8f;

        private static KingdomLineageWindow _instance;

        private bool _penAvailable;
        private bool _heirAvailable;
        internal static void RefreshPen() { if (_instance != null) _instance.Render(false); }
        private UiToolbar.StoneButton _pen;
        private UiToolbar.StoneButton _heirPen;
        private long _kingdomId = -1L;
        private DynastyScope _scope = DynastyScope.Current;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private RectTransform _toolbarBar;
        private RectTransform _imperialStrip;
        private float _imperialStripHeight;
        private ImperialKingdomStatus _imperialStatus;
        private RectTransform _well;
        private UiToolbar.SegmentedGroup _scopeSeg;
        private UiToolbar.StoneButton _chronicleBtn;
        private UiToolbar.StoneButton _countryBtn;
        private UiToolbar.StoneButton _templeBtn;
        private UiToolbar.StoneButton _lingyanBtn;
        private UiToolbar.StoneButton _exportBtn;

        internal static void Open(long pKingdomId, Transform pAnchor)
        {
            if (pKingdomId < 0L || pAnchor == null) return;

            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenReader(pAnchor, PlaqueStyle.Clan,
                UiKit.Localize("cn_kingdom_lineage_window", "传承核查"),
                DesignWidth, DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            KingdomLineageWindow shell = window.gameObject.AddComponent<KingdomLineageWindow>();
            shell._window = window;
            shell._kingdomId = pKingdomId;
            _instance = shell;

            shell.Build();
            shell.Render(true);
            window.EnableResponsive(shell.Reflow);
        }

        internal static void Close()
        {
            KingdomLineageWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build()
        {
            float contentW = _window.ContentWidth;
            float width = Mathf.Max(120f, contentW - PageInset * 2f);

            // 1. L-1 凹槽工具带（L-2 范围分段 本朝｜历代全史 + 本纪/国史/太庙/导出文本）
            _toolbarBar = UiToolbar.CreateBar(_window.Content, 0f, 0f, contentW, UiToolbar.BarHeight,
                "cn_kingdom_lineage_toolbar");
            _scopeSeg = UiToolbar.CreateSegmented(_toolbarBar, "cn_kingdom_lineage_scope_seg",
                new[]
                {
                    UiKit.Localize("cn_ledger_scope_current", "本朝"),
                    UiKit.Localize("cn_ledger_scope_all", "历代全史")
                }, 0, delegate(int idx)
                {
                    DynastyScope next = idx == 1 ? DynastyScope.All : DynastyScope.Current;
                    if (_scope == next) return;
                    _scope = next;
                    Render(true);
                }, 0f, 0f, 13, 18f);

            _pen = UiToolbar.CompactButton(_toolbarBar, "cn_pen_titles", HeavenlyPenModal.ReignLabel, 0f, 0f,
                delegate { HeavenlyPenModal.OpenReigns(_window.Content, _kingdomId, _scope); });
            _heirPen = UiToolbar.CompactButton(_toolbarBar, "cn_pen_heir", HeavenlyPenModal.HeirLabel, 0f, 0f,
                delegate { HeavenlyPenModal.OpenHeir(_window.Content, Live()); });
            _chronicleBtn = UiToolbar.CompactButton(_toolbarBar, "cn_kingdom_lineage_tool_chronicle",
                UiKit.Localize("cn_kingdom_lineage_chronicle", "本纪"), 0f, 0f,
                OpenChronicle, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _countryBtn = UiToolbar.CompactButton(_toolbarBar, "cn_kingdom_lineage_tool_country",
                UiKit.Localize("cn_kingdom_lineage_country", "国史"), 0f, 0f,
                OpenCountry, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _templeBtn = UiToolbar.CompactButton(_toolbarBar, "cn_kingdom_lineage_tool_temple",
                UiKit.Localize("cn_temple_title", "太庙"), 0f, 0f,
                OpenTemple, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _lingyanBtn = UiToolbar.CompactButton(_toolbarBar, "cn_kingdom_lineage_tool_lingyan",
                UiKit.Localize("cn_lingyan_title", "凌烟阁"), 0f, 0f,
                OpenLingyan, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _exportBtn = UiToolbar.CompactButton(_toolbarBar, "cn_kingdom_lineage_tool_export",
                UiKit.Localize("cn_ledger_export", "导出文本"), 0f, 0f,
                Export, UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 13);

            // 1.5 L+1 单国称帝/失鼎进度状态带（仅宽窗工具栏下方，绝不改动原版王国统计页）
            GameObject stripGo = new GameObject("cn_kingdom_lineage_imperial_strip", typeof(RectTransform), typeof(Image));
            stripGo.transform.SetParent(_window.Content, false);
            _imperialStrip = stripGo.transform as RectTransform;
            Image stripImg = stripGo.GetComponent<Image>();
            stripImg.sprite = UiChrome.RaisedPlinth();
            stripImg.type = Image.Type.Sliced;
            stripImg.color = UiPalette.SlabRowOdd;
            stripImg.raycastTarget = false;
            stripGo.SetActive(false);

            // 2. L-1 内凹表格石槽 + 滚动列表
            GameObject wellGo = new GameObject("cn_kingdom_lineage_well", typeof(RectTransform), typeof(Image));
            wellGo.transform.SetParent(_window.Content, false);
            _well = wellGo.transform as RectTransform;
            Image wellImg = wellGo.GetComponent<Image>();
            wellImg.sprite = UiChrome.RecessWell(false);
            wellImg.type = Image.Type.Sliced;
            wellImg.color = Color.white;
            wellImg.raycastTarget = false;

            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            _scroll = ClanScrollList.Create(_window.Content, _window.Content, scrollW, 0f, 0f,
                "cn_kingdom_lineage_window_scroll", 16f);
            _column = _scroll.content;
        }

        private List<LedgerRow> _rows;
        private LedgerSummary _summary;

        private void Reflow()
        {
            float position = _scroll.scroll.verticalNormalizedPosition;
            Render(false, true);
            Canvas.ForceUpdateCanvases();
            _scroll.scroll.verticalNormalizedPosition = position;
        }

        private void Render(bool pResetScroll, bool pReuseReport = false)
        {
            if (_window == null || _column == null) return;

            Kingdom live = Live();
            bool canExport = live != null && live.data != null;
            if (!pReuseReport || _rows == null)
            {
                _rows = live != null
                    ? LineageReport.Build(live, out _summary, _scope)
                    : LineageReport.BuildHistory(_kingdomId, out _summary, _scope);
                _imperialStatus = WorldBriefingReport.EvaluateKingdom(_kingdomId);
            }
            LedgerSummary summary = _summary;
            List<LedgerRow> rows = _rows;

            string title = Title();
            string scopeText = _scope == DynastyScope.All
                ? UiKit.Localize("cn_ledger_scope_all", "历代全史")
                : UiKit.Localize("cn_ledger_scope_current", "本朝");
            _window.SetTitle(title + " · " + UiKit.Localize("cn_kingdom_lineage_window", "传承核查"));
            _window.SetSubtitle(UiKit.Localize("cn_kingdom_lineage_sub", "国家传承核查")
                + " · " + scopeText + " · " + summary.total + " "
                + UiKit.Localize("cn_kingdom_lineage_reigns", "任"));

            _scopeSeg.SetSelected(_scope == DynastyScope.All ? 1 : 0);
            _exportBtn.SetText(canExport
                ? UiKit.Localize("cn_ledger_export", "导出文本")
                : UiKit.Localize("cn_ledger_export_dead_short", "导出(只读)"));
            _exportBtn.SetTone(canExport ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
            _exportBtn.SetInteractable(canExport);
            UiRowTip.Attach(_exportBtn.rect.gameObject,
                UiKit.Localize("cn_ledger_export", "导出文本"),
                canExport
                    ? UiKit.Localize("cn_ledger_export_hint", "写入存档目录")
                    : UiKit.Localize("cn_ledger_export_dead", "亡国后只读"));

            RenderImperialStrip(Mathf.Max(120f, _window.ContentWidth - PageInset * 2f));

            Layout();

            UiKit.Clear(_column);
            KingdomLineageTable.Writer writer = new KingdomLineageTable.Writer(_column, _scroll.ListWidth, true, rows);
            writer.Header(UiKit.Localize("cn_ledger_header_name", "帝系"),
                UiKit.Localize("cn_ledger_header_relation", "承继"));

            if (rows.Count == 0)
                writer.Empty(UiKit.Localize("cn_ledger_empty", "尚无继位记录"));

            LedgerRow previous = null;
            foreach (LedgerRow row in rows)
            {
                if (row.StartsSection(_scope, previous))
                {
                    writer.DynastyRow(row);
                }
                previous = row;

                writer.Row(row, OpenLineage);
            }

            writer.Divider();

            writer.Footer(UiKit.Localize("cn_ledger_overview", "传承概况"), summary.ShortText(),
                UiPalette.SlabInkMuted, null);

            writer.Footer(UiKit.Localize("cn_ledger_entry", "宗谱"),
                UiKit.Localize("cn_ledger_entry_hint", "双击任一行 · 展开世系"),
                UiPalette.SlabInkMuted, null);

            writer.Footer(UiKit.Localize("cn_ledger_scope", "范围"),
                scopeText, UiPalette.SlabGold, ToggleScope);

            writer.Footer(UiKit.Localize("cn_kingdom_lineage_chronicle", "本纪"),
                UiKit.Localize("cn_kingdom_lineage_chronicle_hint", "整屏卷轴 · 逐年编年"),
                UiPalette.SlabInk, OpenChronicle);

            writer.Footer(UiKit.Localize("cn_kingdom_lineage_country", "国史"),
                UiKit.Localize("cn_kingdom_lineage_country_hint", "沿革 · 国号 · 亡国"),
                UiPalette.SlabInk, OpenCountry);

            if (canExport)
                writer.Footer(UiKit.Localize("cn_ledger_export", "导出文本"),
                    UiKit.Localize("cn_ledger_export_hint", "写入存档目录"), UiPalette.SlabInk, Export);
            else
                writer.Footer(UiKit.Localize("cn_ledger_export", "导出文本"),
                    UiKit.Localize("cn_ledger_export_dead", "亡国后只读"), UiPalette.SlabInkFaint, null);

            UiKit.ApplyFont(_window.Frame);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            if (pResetScroll) _scroll.ResetToTop();
        }

        private void Layout()
        {
            float contentW = _window.ContentWidth;
            float width = Mathf.Max(120f, contentW - PageInset * 2f);
            float padX = PageInset;
            float rowH = UiToolbar.ButtonHeight;
            float topY = 7f;

            _scopeSeg.SetPosition(padX, topY);
            float leftEnd = padX + _scopeSeg.width + 8f;

            _penAvailable = HeavenlyPenModal.Available;
            _heirAvailable = HeavenlyPenModal.CanEditHeir(Live());
            _pen.rect.gameObject.SetActive(_penAvailable);
            _heirPen.rect.gameObject.SetActive(_heirAvailable);
            List<UiToolbar.StoneButton> actionList = new List<UiToolbar.StoneButton>
                { _chronicleBtn, _countryBtn, _templeBtn, _lingyanBtn };
            if (_penAvailable) actionList.Add(_pen);
            if (_heirAvailable) actionList.Add(_heirPen);
            actionList.Add(_exportBtn);
            UiToolbar.StoneButton[] actions = actionList.ToArray();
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

            float nextY = barH + Gap;
            if (_imperialStrip != null && _imperialStrip.gameObject.activeSelf && _imperialStripHeight > 0f)
            {
                UiKit.TopLeft(_imperialStrip, PageInset, nextY, width, _imperialStripHeight);
                nextY += _imperialStripHeight + Gap;
            }

            float wellY = nextY;
            float wellH = Mathf.Max(100f, _window.ContentHeight - wellY - 10f);
            UiKit.TopLeft(_well, PageInset, wellY, width, wellH);

            float scrollTop = wellY + WellPad;
            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            float scrollH = Mathf.Max(80f, wellH - WellPad * 2f);
            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset + WellPad, scrollTop, scrollW, scrollH);
            _scroll.SetWidth(scrollW);
            _scroll.SetSource(_window.Content, scrollTop + 10f + WellPad);
        }

        private void Update()
        {
            bool changed = HeavenlyPenModal.GateChanged(ref _penAvailable);
            bool heirNow = HeavenlyPenModal.CanEditHeir(Live());
            if (changed || heirNow != _heirAvailable) RefreshPen();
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
            return UiKit.Localize("cn_kingdom_lineage_unknown", "无考之国");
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

        private void OpenTemple()
        {
            if (_window != null) TempleHallWindow.Open(_kingdomId, _window.Content);
        }

        private void OpenLingyan()
        {
            if (_window != null) LingyanGalleryWindow.Open(_kingdomId, _window.Content);
        }

        internal static void RefreshForKingdom(long pKingdomId)
        {
            if (_instance != null && _instance._kingdomId == pKingdomId) _instance.Render(false);
        }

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
                WorldTip.showNowTop(UiKit.Localize("cn_ledger_export_dead", "亡国后只读"), false);
                return;
            }

            string path = LineageReport.Export(live, _scope);
            if (string.IsNullOrEmpty(path))
            {
                WorldTip.showNowTop(UiKit.Localize("cn_chronicle_export_failed", "导出失败，详见日志"), false);
                return;
            }

            if (UiMobile.Touch)
                UiExportPreview.ShowFile(path, UiKit.Localize("cn_mobile_open_export", "查看导出文件"));
            else WorldTip.showNowTop(UiKit.Localize("cn_chronicle_export_done", "已导出：") + path, false);
            Debug.Log("[CN_Lineage] 宽窗传承核查导出：" + path);
        }

        // ---------------------------------------------------------------- P2 单国称帝/失鼎进度可视化

        private void RenderImperialStrip(float pWidth)
        {
            if (_imperialStrip == null) return;
            UiKit.Clear(_imperialStrip);
            _imperialStripHeight = 0f;

            ImperialKingdomStatus status = _imperialStatus;
            if (status == null || status.eval == null)
            {
                _imperialStrip.gameObject.SetActive(false);
                return;
            }

            bool everEmpire = status.imperialSinceYear >= 0;
            if (!status.alive && !everEmpire)
            {
                _imperialStrip.gameObject.SetActive(false);
                return;
            }

            _imperialStrip.gameObject.SetActive(true);
            Image bg = _imperialStrip.GetComponent<Image>();

            if (!status.alive)
            {
                // 已亡故帝国：极简单行只读态
                _imperialStripHeight = 34f;
                if (bg != null) bg.color = UiPalette.SlabRecess;
                UiKit.Hairline(_imperialStrip, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.BronzeDim);

                string formerText = status.imperialLostYear >= 0
                    ? string.Format(UiKit.Localize("cn_imperial_strip_former_lost", "故帝之国 · 第 {0} 年称帝 · 第 {1} 年失鼎"),
                        status.imperialSinceYear, status.imperialLostYear)
                    : string.Format(UiKit.Localize("cn_imperial_strip_former", "故帝之国 · 第 {0} 年称帝"),
                        status.imperialSinceYear);
                float lineH = Mathf.Ceil(12f * 1.45f);
                Text label = UiKit.TextAt(_imperialStrip,
                    UiTextFit.Truncate(formerText, Mathf.Max(60f, pWidth - 24f), 12f),
                    12, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
                    12f, (_imperialStripHeight - lineH) * 0.5f, Mathf.Max(60f, pWidth - 24f), lineH, UiFontRole.Body);
                label.supportRichText = false;
                label.raycastTarget = false;
                return;
            }

            ImperialProgressEval eval = status.eval;
            if (eval.isEmpire)
            {
                RenderEmpireMandateStrip(pWidth, status, eval, bg);
            }
            else
            {
                RenderContenderProgressStrip(pWidth, status, bg);
            }
        }

        private void RenderEmpireMandateStrip(float pWidth, ImperialKingdomStatus pStatus,
                                              ImperialProgressEval pEval, Image pBg)
        {
            _imperialStripHeight = 64f;
            if (pBg != null) pBg.color = pEval.lostMandate ? UiPalette.DecreeBarBg : UiPalette.TabletFounder;

            Color lipColor = pEval.lostMandate
                ? UiPalette.SealInk
                : (pEval.inOrthodoxWar ? UiPalette.MartialInk : UiPalette.BronzeHi);
            UiKit.Hairline(_imperialStrip, 1f, 1f, Mathf.Max(0f, pWidth - 2f), lipColor);

            Sprite iconSprite = SpriteTextureLoader.getSprite(pEval.lostMandate
                ? TraitIds.ICON_LOST_MANDATE
                : TraitIds.ICON_EMPEROR);
            float headerX = 12f;
            if (iconSprite != null)
            {
                GameObject iconGo = new GameObject("cn_imperial_strip_icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(_imperialStrip, false);
                UiKit.TopLeft(iconGo.transform as RectTransform, 12f, 8f, 20f, 20f);
                Image iconImg = iconGo.GetComponent<Image>();
                iconImg.sprite = iconSprite;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
                headerX = 38f;
            }

            string badge = pEval.inOrthodoxWar
                ? UiKit.Localize("cn_imperial_strip_emperor_war", "在位天子 · 正统之战中")
                : (pEval.lostMandate
                    ? UiKit.Localize("cn_imperial_strip_emperor_lost", "在位天子 · 失鼎")
                    : UiKit.Localize("cn_imperial_strip_emperor_safe", "在位天子 · 鼎安"));

            string extra = string.Empty;
            if (pEval.inOrthodoxWar && !string.IsNullOrEmpty(pStatus.orthodoxWarWithName))
            {
                extra = " · " + string.Format(UiKit.Localize("cn_imperial_strip_war_opponent", "对手：{0}"),
                    pStatus.orthodoxWarWithName);
            }
            if (pStatus.imperialSinceYear >= 0)
            {
                extra += " · " + string.Format(UiKit.Localize("cn_imperial_strip_since_year", "第 {0} 年称帝"),
                    pStatus.imperialSinceYear);
            }

            string headLine = badge + extra;
            float headW = Mathf.Max(80f, pWidth - headerX - 12f);
            float headH = Mathf.Ceil(13f * 1.45f);
            Color headColor = pEval.lostMandate
                ? UiPalette.DecreeBarText
                : (pEval.inOrthodoxWar ? UiPalette.MartialInk : UiPalette.SlabGold);
            Text headText = UiKit.TextAt(_imperialStrip, UiTextFit.Truncate(headLine, headW, 13f),
                13, TextAnchor.MiddleLeft, headColor, headerX, 8f, headW, headH, UiFontRole.Title);
            headText.supportRichText = false;
            headText.raycastTarget = false;

            // 35% 失鼎 / 45% 复鼎标尺进度条（0%..100%）
            float barX = 12f;
            float barY = 34f;
            float labelW = Mathf.Min(280f, Mathf.Max(150f, pWidth * 0.42f));
            float barW = Mathf.Max(80f, pWidth - barX - labelW - 22f);
            DrawMandateBar(_imperialStrip, barX, barY + 4f, barW, 10f, pStatus);
            string scaleText = FormatMandate(pStatus);
            float scaleH = Mathf.Ceil(11f * 1.45f);
            Text scaleLabel = UiKit.TextAt(_imperialStrip, UiTextFit.Truncate(scaleText, labelW, 11f),
                11, TextAnchor.MiddleRight, UiPalette.SlabInk,
                barX + barW + 10f, barY, labelW, scaleH, UiFontRole.Body);
            scaleLabel.supportRichText = false;
            scaleLabel.raycastTarget = false;
        }

        internal static string FormatMandate(ImperialKingdomStatus status) => status.MandateShare is float share
            ? string.Format(UiKit.Localize("cn_imperial_strip_mandate_scale", "辖地占比 {0:0.0}%（失鼎 < {1:0}% · 复鼎 ≥ {2:0}%）"),
                share * 100f, status.eval.lostLandRatio * 100f, status.eval.restoreLandRatio * 100f)
            : UiKit.Localize("cn_contest_waiting", "待年度评议");

        internal static void DrawMandateBar(RectTransform parent, float left, float top, float width, float height,
            ImperialKingdomStatus status)
        {
            if (!(status.MandateShare is float share)) return;
            var eval = status.eval;
            Color fill = eval.lostMandate ? UiPalette.SealInk :
                share < eval.lostLandRatio + 0.03f ? UiPalette.MartialInk : UiPalette.SlabGold;
            DrawMandateScaleBar(parent, left, top, width, height, share, eval.lostLandRatio, eval.restoreLandRatio, fill);
        }

        private void RenderContenderProgressStrip(float pWidth, ImperialKingdomStatus status, Image pBg)
        {
            _imperialStripHeight = 66f;
            if (pBg != null) pBg.color = UiPalette.SlabRowOdd;
            bool candidate = status.standing?.Candidate == true;
            UiKit.Hairline(_imperialStrip, 1f, 1f, Mathf.Max(0f, pWidth - 2f),
                candidate ? UiPalette.SlabAlive : UiPalette.LipTop);
            string title = FormatContestStanding(status);
            string statusText = FormatContestStatus(status);
            float width = Mathf.Max(1f, pWidth - 24f);
            Text titleText = UiKit.TextAt(_imperialStrip, UiTextFit.Truncate(title, width, 12f),
                12, TextAnchor.MiddleLeft, UiPalette.SlabGold, 12f, 7f, width, 19f, UiFontRole.Title);
            titleText.supportRichText = false;
            titleText.raycastTarget = false;
            Text reasonText = UiKit.TextAt(_imperialStrip, UiTextFit.Wrap(statusText, width, 11f, 2),
                11, TextAnchor.MiddleLeft, candidate ? UiPalette.SlabAlive : UiPalette.SlabInkMuted,
                12f, 29f, width, 32f, UiFontRole.Body);
            reasonText.supportRichText = false;
            reasonText.raycastTarget = true;
            UiRowTip.Attach(reasonText.gameObject, title, statusText);
        }

        internal static string FormatContestStanding(ImperialKingdomStatus status)
        {
            if (status.contest == null) return UiKit.Localize("cn_contest_waiting", "待年度评议");
            if (status.standing == null || status.standing.Rank <= 0)
                return FormatContestBlock(status.contest.Block ?? "unranked");
            return string.Format(UiKit.Localize("cn_contest_standing", "{0}年 · 天下第{1} · 国力 {2:0.0}%"),
                status.contest.Year, status.standing.Rank, status.standing.Power / 1_000_000d);
        }

        internal static string FormatContestStatus(ImperialKingdomStatus status)
        {
            if (status.contest == null || status.standing == null || status.standing.Rank <= 0) return FormatContestStanding(status);
            var entry = status.standing;
            var baseline = status.contest.Baseline;
            string qualified = entry.Candidate ? UiKit.Localize("cn_contest_candidate", "争统候选") :
                UiKit.Localize("cn_contest_not_candidate", "未入候选");
            if (ImperialContestPlots.IsOurs(World.world.kingdoms.get(status.kingdomId)?.king?.plot))
                qualified = UiKit.Localize("cn_contest_planning", "筹划争统");
            string reason = FormatContestBlock(entry.Block ?? (entry.Candidate ? status.contest.Block : null));
            string compared = string.Format(UiKit.Localize("cn_contest_relative", "对比{0} {1:0.0}%"),
                status.baselineName ?? UiKit.Localize("cn_contest_baseline", "基准国"), 100d * entry.Power / baseline.Power);
            return compared + " · " + qualified + (string.IsNullOrEmpty(reason) ? "" : " · " + reason);
        }

        internal static string FormatContestBlock(string block) => block switch
        {
            "power_unknown" => UiKit.Localize("cn_contest_block_power_unknown", "国力资料失载"),
            "unranked" => UiKit.Localize("cn_contest_block_unranked", "未列入本年榜"),
            "below_half" => UiKit.Localize("cn_contest_block_below_half", "国力未及基准一半"),
            "rank_limit" => UiKit.Localize("cn_contest_block_rank_limit", "候选名额已满"),
            "too_early" => UiKit.Localize("cn_contest_block_too_early", "天下未满百年"),
            "ruler" => UiKit.Localize("cn_contest_block_ruler", "缺适任成年君主"),
            "succession" => UiKit.Localize("cn_contest_block_succession", "继承待定"),
            "cooldown" => UiKit.Localize("cn_contest_block_cooldown", "战败冷却未满"),
            "capital_missing" => UiKit.Localize("cn_contest_block_capital_missing", "交战方缺都城"),
            "same_alliance" => UiKit.Localize("cn_contest_block_same_alliance", "双方同盟"),
            "unreachable" => UiKit.Localize("cn_contest_block_unreachable", "两都道路不通"),
            "truce" => UiKit.Localize("cn_contest_block_truce", "停战期未满"),
            "conflicting_war" => UiKit.Localize("cn_contest_block_conflicting_war", "另有战事"),
            "no_military" => UiKit.Localize("cn_contest_block_no_military", "当前无法出兵"),
            "next_year" => UiKit.Localize("cn_contest_block_next_year", "待来年重判"),
            "postwar_rest" => UiKit.Localize("cn_contest_block_postwar_rest", "争统战后休整两年"),
            "land_short" => UiKit.Localize("cn_contest_block_land_short", "榜首疆域未及各国总辖地一半"),
            "war_active" => UiKit.Localize("cn_contest_block_war_active", "争统战进行中"),
            "diplomacy_disabled" => UiKit.Localize("cn_contest_block_diplomacy_disabled", "外交法则已关闭"),
            "diplomacy_unavailable" => UiKit.Localize("cn_contest_block_diplomacy_unavailable", "外交资料失载"),
            "country_unavailable" => UiKit.Localize("cn_contest_block_country_unavailable", "国家资料失载"),
            "war_start_failed" => UiKit.Localize("cn_contest_block_war_start_failed", "宣战未成"),
            _ => string.Empty
        };

        internal static void DrawThresholdBar(Transform pParent, float pX, float pY, float pWidth,
                                              string pLabel, float pFill01, Color pFillColor)
        {
            float labelH = Mathf.Ceil(11f * 1.45f);
            Text txt = UiKit.TextAt(pParent, UiTextFit.Truncate(pLabel, pWidth, 11f),
                11, TextAnchor.MiddleLeft, UiPalette.SlabInk, pX, pY, pWidth, labelH, UiFontRole.Body);
            txt.supportRichText = false;
            txt.raycastTarget = false;

            float trackY = pY + labelH + 3f;
            float trackH = 8f;
            DrawSimpleBar(pParent, pX, trackY, pWidth, trackH, pFill01, pFillColor);
        }

        internal static void DrawSimpleBar(Transform pParent, float pX, float pY, float pWidth, float pHeight,
                                           float pFill01, Color pFillColor)
        {
            GameObject trackGo = new GameObject("cn_progress_track", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(pParent, false);
            RectTransform trackRect = trackGo.transform as RectTransform;
            UiKit.TopLeft(trackRect, pX, pY, pWidth, pHeight);
            Image trackImg = trackGo.GetComponent<Image>();
            trackImg.color = UiPalette.SlabDeep;
            trackImg.raycastTarget = false;

            float fillW = Mathf.Clamp01(pFill01) * Mathf.Max(0f, pWidth - 2f);
            if (fillW > 0.5f)
            {
                GameObject fillGo = new GameObject("cn_progress_fill", typeof(RectTransform), typeof(Image));
                fillGo.transform.SetParent(trackRect, false);
                UiKit.TopLeft(fillGo.transform as RectTransform, 1f, 1f, fillW, Mathf.Max(2f, pHeight - 2f));
                Image fillImg = fillGo.GetComponent<Image>();
                fillImg.color = pFillColor;
                fillImg.raycastTarget = false;
            }
        }

        internal static void DrawMandateScaleBar(Transform pParent, float pX, float pY, float pWidth, float pHeight,
                                                 float pLandRatio, float pLostRatio, float pRestoreRatio, Color pFillColor)
        {
            GameObject trackGo = new GameObject("cn_mandate_track", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(pParent, false);
            RectTransform trackRect = trackGo.transform as RectTransform;
            UiKit.TopLeft(trackRect, pX, pY, pWidth, pHeight);
            Image trackImg = trackGo.GetComponent<Image>();
            trackImg.color = UiPalette.SlabDeep;
            trackImg.raycastTarget = false;

            float innerW = Mathf.Max(0f, pWidth - 2f);
            float fillW = Mathf.Clamp01(pLandRatio) * innerW;
            if (fillW > 0.5f)
            {
                GameObject fillGo = new GameObject("cn_mandate_fill", typeof(RectTransform), typeof(Image));
                fillGo.transform.SetParent(trackRect, false);
                UiKit.TopLeft(fillGo.transform as RectTransform, 1f, 1f, fillW, Mathf.Max(2f, pHeight - 2f));
                Image fillImg = fillGo.GetComponent<Image>();
                fillImg.color = pFillColor;
                fillImg.raycastTarget = false;
            }

            // 35% 失鼎刻线（朱砂）与 45% 复鼎刻线（暖金）
            float lostX = 1f + Mathf.Clamp01(pLostRatio) * innerW;
            float restoreX = 1f + Mathf.Clamp01(pRestoreRatio) * innerW;
            UiKit.VLine(trackRect, lostX, 0f, pHeight, UiPalette.SealInk);
            UiKit.VLine(trackRect, restoreX, 0f, pHeight, UiPalette.BronzeHi);
        }

    }
}
