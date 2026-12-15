using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 氏族档案（D153 · UI 3.4 口径 A）：「往昔氏族」目录条目的阅读窗。
    ///
    /// - 窗壳：UiWindow.OpenReader（SlabWindowFrame + 顶栏左「← 目录」、右「世系图 / 宗谱」）；
    /// - 主体：顶部氏族身份卡 + L-1 凹槽 12 项核心统计铭格（宽 3 列 / 窄 2 列）+ 全宽氏族家风铭牌卡
    ///   + 显式三套人口口径注记 + 居中分节「关系 · N」（通婚/分家，含已灭对族 † 标记与空态暗龛）。
    /// 只读账本，不要求 Clan 存活；已灭氏族只开放有据始祖的世系图快照，不伪造活族宗谱入口。
    /// </summary>
    internal sealed class ClanArchiveWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = 12f;
        private const float SectionGap = 10f;
        private const float CardHeight = 62f;
        private const float CardGap = 8f;
        private const float RelationRowHeight = 44f;

        private static ClanArchiveWindow _instance;

        private long _clanId = -1L;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private UiToolbar.StoneButton _lineageBtn;
        private UiToolbar.StoneButton _historyBtn;

        private struct StatItem
        {
            internal string label;
            internal string value;
            internal string scope;
            internal bool unrecorded;
            internal bool gold;
        }

        internal static void Open(long pClanId, Transform pAnchor)
        {
            if (pClanId < 0L || pAnchor == null) return;
            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenReader(pAnchor, PlaqueStyle.Clan, L("cn_clan_archive_title", "氏族档案"),
                DesignWidth, DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            ClanArchiveWindow shell = window.gameObject.AddComponent<ClanArchiveWindow>();
            shell._window = window;
            shell._clanId = pClanId;
            _instance = shell;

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
            BuildHeaderControls();

            float width = Mathf.Max(200f, _window.ContentWidth - PageInset * 2f);
            float height = Mathf.Max(120f, _window.ContentHeight - 8f);
            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, 8f, SectionGap,
                "cn_clan_archive_scroll", 14f);
            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset, 4f, width, height);
            _column = _scroll.content;
            _scroll.scroll.viewport.GetComponent<Image>().color = UiPalette.Transparent;
        }

        private void BuildHeaderControls()
        {
            float btnY = (UiWindow.SlabHeaderHeight - UiToolbar.ButtonHeight) * 0.5f;
            if (_window.HeaderLeft != null)
            {
                UiToolbar.CompactButton(_window.HeaderLeft, "cn_clan_archive_back",
                    L("cn_clan_index_back", "← 目录"), 0f, btnY,
                    delegate { OpenIndex(); }, UiToolbar.ButtonTone.Stone,
                    0f, UiToolbar.ButtonHeight, 12);
            }

            if (_window.HeaderRight != null)
            {
                _lineageBtn = UiToolbar.CompactButton(_window.HeaderRight, "cn_clan_archive_lineage",
                    L("cn_clan_history_tree", "世系图"), 0f, btnY,
                    OpenLineage, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12);
                _historyBtn = UiToolbar.CompactButton(_window.HeaderRight, "cn_clan_archive_history",
                    L("cn_chronicle_lineage", "宗谱"), 0f, btnY,
                    OpenHistory, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12);
            }
        }

        private void LayoutHeaderButtons(bool pHasLineage, bool pHasLiveHistory)
        {
            if (_window.HeaderRight == null || _lineageBtn == null || _historyBtn == null) return;
            float slotW = _window.HeaderRight.sizeDelta.x;
            float btnY = (_window.HeaderRight.sizeDelta.y - UiToolbar.ButtonHeight) * 0.5f;

            _lineageBtn.SetInteractable(pHasLineage);
            if (pHasLiveHistory && slotW >= _lineageBtn.width + _historyBtn.width + 6f)
            {
                _historyBtn.rect.gameObject.SetActive(true);
                float histX = Mathf.Max(0f, slotW - _historyBtn.width);
                _historyBtn.SetPosition(histX, btnY);
                float linX = Mathf.Max(0f, histX - 6f - _lineageBtn.width);
                _lineageBtn.rect.gameObject.SetActive(true);
                _lineageBtn.SetPosition(linX, btnY);
            }
            else
            {
                _historyBtn.rect.gameObject.SetActive(false);
                bool showLineage = slotW >= _lineageBtn.width;
                _lineageBtn.rect.gameObject.SetActive(showLineage);
                if (showLineage) _lineageBtn.SetPosition(Mathf.Max(0f, slotW - _lineageBtn.width), btnY);
            }
        }

        private bool _penAvailable;
        internal static void RefreshPen() { if (_instance != null) _instance.Render(); }
        private void Render()
        {
            if (_column == null || _window == null) return;

            ClanRecord record = LineageLedger.FindClan(_clanId);
            _window.SetTitle(L("cn_clan_archive_title", "氏族档案"));
            _window.SetSubtitle(L("cn_clan_archive_title_desc", "一族的族史与关系"));

            _penAvailable = HeavenlyPenModal.Available;
            Clan liveClan = FindLiveClan(_clanId);
            bool hasSnapshot = record != null && record.founderId >= 0L
                && LineageLedger.Graph != null && LineageLedger.Graph.TryGet(record.founderId, out _);
            LayoutHeaderButtons(liveClan != null || hasSnapshot, liveClan != null);

            UiKit.Clear(_column);
            float width = _scroll.ListWidth - 4f;

            if (HeavenlyPenModal.CanEditClan(liveClan))
            {
                RectTransform actions = NewContainer("cn_pen_clan", width, 36f);
                UiToolbar.CompactButton(actions, "cn_pen_clan", HeavenlyPenModal.ClanLabel, 0f, 2f,
                    delegate { HeavenlyPenModal.OpenClan(_window.Content, liveClan); });
            }
            if (record == null)
            {
                BuildMissingNiche(width);
                FinishRender();
                return;
            }

            BuildIdentityBanner(width, record);
            BuildStatsWell(width, record);
            BuildRelationsSection(width, record);
            FinishRender();
        }

        private void FinishRender()
        {
            UiKit.ApplyFont(_window.Frame);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            _scroll.ResetToTop();
        }

        // ------------------------------------------------------------ 顶部身份牌（L+1）

        private void BuildIdentityBanner(float pWidth, ClanRecord pRecord)
        {
            const float bannerH = 74f;
            RectTransform row = NewContainer("cn_clan_archive_banner", pWidth, bannerH);
            Image bg = row.gameObject.AddComponent<Image>();
            bg.sprite = UiChrome.RaisedPlinth();
            bg.type = Image.Type.Sliced;
            bg.color = UiPalette.SlabRaised;
            bg.raycastTarget = false;
            UiKit.Hairline(row, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.LipTop);

            // 左侧 46×46 L-2 族姓印牌
            const float sealSize = 46f;
            RectTransform sealBox = MakeRecess(row, "cn_archive_seal", 14f, (bannerH - 2f - sealSize) * 0.5f,
                sealSize, sealSize, true);
            char head = string.IsNullOrEmpty(pRecord.surname) ? '族' : pRecord.surname[0];
            MakeText(sealBox, head.ToString(), 22, TextAnchor.MiddleCenter,
                pRecord.ended ? UiPalette.SlabInkMuted : UiPalette.SlabGold,
                0f, (sealSize - 32f) * 0.5f, sealSize, 32f, UiFontRole.Title);

            float textX = 14f + sealSize + 14f;
            float availW = Mathf.Max(80f, pWidth - textX - 16f);

            string statusStr = pRecord.ended
                ? L("cn_clan_tree_ended", "已灭") + " · " + ClanIndexData.EndKindText(pRecord.endKind)
                : L("cn_clan_index_live", "存续");
            float statusW = Mathf.Min(availW * 0.42f, Mathf.Ceil(UiTextFit.Estimate(statusStr, 12)) + 16f);
            float nameW = Mathf.Max(60f, availW - statusW - 10f);

            string clanName = ClanIndexData.ClanName(pRecord);
            MakeText(row, UiTextFit.Fit(clanName, string.Empty, nameW, 20), 20, TextAnchor.MiddleLeft,
                pRecord.ended ? UiPalette.SlabInk : UiPalette.SlabGold,
                textX, 9f, nameW, 30f, UiFontRole.Title);

            // 右上存续/已灭镂空小印
            RectTransform statusBox = MakeRecess(row, "cn_archive_status",
                pWidth - 16f - statusW, 12f, statusW, 22f, true);
            MakeText(statusBox, statusStr, 12, TextAnchor.MiddleCenter,
                pRecord.ended ? UiPalette.MartialInk : UiPalette.SlabAlive,
                4f, 1f, Mathf.Max(20f, statusW - 8f), 20f, UiFontRole.Body);

            string sub = (pRecord.ended
                    ? Year(pRecord.endedYear) + " · " + ClanIndexData.EndKindText(pRecord.endKind)
                    : L("cn_clan_index_live", "存续"))
                + "  ·  " + ClanIndexData.Span(pRecord);
            MakeText(row, UiTextFit.Fit(sub, string.Empty, availW, 13), 13, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, textX, 42f, availW, 20f, UiFontRole.Body);
        }

        // ------------------------------------------------------------ 12 项核心统计网格（L-1 槽 + L+1 铭格）

        private void BuildStatsWell(float pWidth, ClanRecord pRecord)
        {
            string unrec = L("cn_clan_index_unrecorded", "未载");
            ClanStatistics stats = LineageLedger.ReadClanStatistics(pRecord.clanId);
            int deepest = ClanIndexData.DeepestGeneration(pRecord, stats);
            string pedigree = ClanIndexData.PedigreePeakText(_clanId);
            int tier;
            int tierYear;
            bool highTier = LineageLedger.PedigreePeak(_clanId, out tier, out tierYear)
                && (tier == PedigreeTierCore.Imperial || tier == PedigreeTierCore.Royal);

            StatItem[] items =
            {
                new StatItem { label = L("cn_clan_index_founder", "始祖"),
                    value = string.IsNullOrEmpty(pRecord.founderName) ? unrec : pRecord.founderName,
                    unrecorded = string.IsNullOrEmpty(pRecord.founderName) },
                new StatItem { label = L("cn_clan_stat_founded", "立族"),
                    value = pRecord.foundedKnown ? Year(pRecord.foundedYear) : unrec,
                    unrecorded = !pRecord.foundedKnown },
                new StatItem { label = L("cn_clan_stat_duration", "存续时间"),
                    value = ClanIndexData.Duration(pRecord),
                    unrecorded = ClanIndexData.Duration(pRecord) == unrec },
                new StatItem { label = L("cn_clan_stat_generations", "传世"),
                    value = deepest > 0 ? string.Format(L("cn_clan_stat_generations_value", "传 {0} 世"), deepest) : unrec,
                    scope = L("cn_clan_scope_legal_gen", "法理世次"),
                    unrecorded = deepest <= 0 },
                new StatItem { label = L("cn_clan_stat_total", "历史族人总计"),
                    value = ClanIndexData.TotalMembersText(stats),
                    scope = L("cn_clan_scope_membership", "实际族籍"),
                    gold = stats.memberIds.Count > 0 },
                // 已终族的现存族人是 0，不是「没有这一项」：与存续族同口径显示 0 人。
                new StatItem { label = L("cn_clan_index_living", "现存"),
                    value = People(stats.living),
                    scope = L("cn_clan_scope_living", "在册活人") },
                new StatItem { label = L("cn_clan_stat_kings", "历任国君"),
                    value = ClanIndexData.OfficePeopleText(stats.historicalKings, stats.currentKings),
                    gold = stats.historicalKings > 0 },
                new StatItem { label = L("cn_clan_stat_emperors", "历任皇帝"),
                    value = ClanIndexData.OfficePeopleText(stats.historicalEmperors, stats.currentEmperors),
                    gold = stats.historicalEmperors > 0 },
                new StatItem { label = L("cn_clan_stat_lords", "历任太守"),
                    value = ClanIndexData.OfficePeopleText(stats.historicalLords, stats.currentLords) },
                new StatItem { label = L("cn_clan_stat_generals", "历任都尉"),
                    value = ClanIndexData.OfficePeopleText(stats.historicalGenerals, stats.currentGenerals) },
                new StatItem { label = L("cn_clan_stat_pedigree", "门第最高"),
                    value = pedigree,
                    unrecorded = pedigree == L("cn_pedigree_tier_none", "无门第"),
                    gold = highTier },
                new StatItem { label = L("cn_clan_index_first_seen", "始见"),
                    value = pRecord.firstSeenYear > 0 ? Year(pRecord.firstSeenYear) : unrec,
                    unrecorded = pRecord.firstSeenYear <= 0 },
                new StatItem { label = L("cn_clan_index_end_year", "终年"),
                    value = pRecord.ended ? Year(pRecord.endedYear) : L("cn_clan_index_live", "存续") },
                new StatItem { label = L("cn_clan_index_peak", "峰值"),
                    value = pRecord.peakSize > 0 ? People(pRecord.peakSize) : unrec,
                    scope = L("cn_clan_scope_peak", "巡检上限"),
                    unrecorded = pRecord.peakSize <= 0 }
            };

            const float pad = 11f;
            int cols = pWidth >= 580f ? 3 : 2;
            int rows = (items.Length + cols - 1) / cols;
            float innerW = Mathf.Max(120f, pWidth - pad * 2f);
            float cardW = Mathf.Floor((innerW - CardGap * (cols - 1)) / cols);
            float gridH = rows * CardHeight + (rows - 1) * CardGap;

            RectTransform well = NewContainer("cn_clan_archive_stats_well", pWidth, gridH + 80f);
            Image wellImg = well.gameObject.AddComponent<Image>();
            wellImg.sprite = UiChrome.RecessWell(false);
            wellImg.type = Image.Type.Sliced;
            wellImg.color = Color.white;
            wellImg.raycastTarget = false;

            for (int i = 0; i < items.Length; i++)
            {
                int r = i / cols;
                int c = i % cols;
                float cx = pad + c * (cardW + CardGap);
                float cy = pad + r * (CardHeight + CardGap);
                BuildStatCard(well, items[i], i, cx, cy, cardW, CardHeight);
            }

            // 全宽氏族家风铭牌卡；统计格继续按当前窗宽排成两列或三列。
            float ethosY = pad + gridH + CardGap;
            float ethosH = BuildEthosCard(well, pRecord, pad, ethosY, innerW);

            // 底部显式口径注记（L-2 深凹条，不混用三套统计口径）
            float noteY = ethosY + ethosH + 10f;
            string noteText = L("cn_clan_stat_reign_bound", "历史按任职时族属去重，在任按实职；国君含皇帝。旧档人口标已录，失载不补猜。")
                + "\n" + L("cn_clan_archive_scope_note",
                    "历史人口只计实际入族及有据旧族籍，不含仅有血缘的外族后代；旧档失载者不回推。");
            RectTransform noteBox = MakeRecess(well, "cn_archive_scope_note", pad, noteY, innerW, 40f, true);
            Text noteLabel = MakeText(noteBox, noteText, 12, TextAnchor.UpperLeft,
                UiPalette.SlabInkMuted, 10f, 7f, Mathf.Max(40f, innerW - 20f), 20f, UiFontRole.Body);
            float noteH = Mathf.Max(22f, ReaderParagraph.Place(noteLabel, 10f, 7f, Mathf.Max(40f, innerW - 20f)));
            float boxH = noteH + 14f;
            UiKit.TopLeft(noteBox, pad, noteY, innerW, boxH);

            SizeContainer(well, pWidth, noteY + boxH + pad);
        }

        private static float BuildEthosCard(Transform pParent, ClanRecord pRecord,
                                            float pX, float pY, float pWidth)
        {
            ClanEthosSummary summary;
            bool hasSummary = LineageLedger.TryGetClanEthosSummary(pRecord.clanId, out summary);
            string ethos = hasSummary ? summary.ethos : pRecord.ethos;
            int ethosYear = hasSummary ? summary.ethosYear : pRecord.ethosYear;
            string prevEthos = hasSummary ? summary.prevEthos : pRecord.prevEthos;
            int shiftedYear = hasSummary ? summary.ethosShiftedYear : pRecord.ethosShiftedYear;

            bool formed = ClanEthosUi.HasEthos(ethos);
            Color accent = formed ? ClanEthosUi.Accent(ethos) : UiPalette.SlabInkFaint;
            string formedYearText = formed ? ClanEthosUi.FormedYearText(ethosYear) : string.Empty;
            string shiftNote = formed ? ClanEthosUi.ShiftNote(prevEthos, shiftedYear) : string.Empty;
            string digestText = hasSummary ? ClanEthosUi.FactsDigest(summary) : string.Empty;

            GameObject go = new GameObject("cn_clan_archive_ethos", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, 68f);

            Image bg = go.GetComponent<Image>();
            bg.sprite = UiChrome.RaisedPlinth();
            bg.type = Image.Type.Sliced;
            bg.color = formed ? UiPalette.SlabRaised : UiPalette.SlabRowOdd;
            bg.raycastTarget = false;
            UiKit.Hairline(rect, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.LipTop);

            GameObject barGo = new GameObject("cn_ethos_bar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(rect, false);
            RectTransform barRect = barGo.transform as RectTransform;
            Image barImg = barGo.GetComponent<Image>();
            barImg.color = formed ? accent : UiPalette.BronzeDim;
            barImg.raycastTarget = false;

            const float contentX = 14f;
            float contentW = Mathf.Max(80f, pWidth - 26f);

            // 顶排：左「氏族家风」标签 + 右定风年小印（已成风时显示）
            bool hasChip = !string.IsNullOrEmpty(formedYearText);
            float chipW = hasChip
                ? Mathf.Min(contentW * 0.48f, Mathf.Ceil(UiTextFit.Estimate(formedYearText, 11)) + 16f)
                : 0f;
            float labelW = hasChip ? Mathf.Max(48f, contentW - chipW - 8f) : contentW;

            MakeText(rect, ClanEthosUi.ArchiveLabelText(), 12, TextAnchor.MiddleLeft,
                UiPalette.SlabInkFaint, contentX, 7f, labelW, 18f, UiFontRole.Body);

            if (hasChip)
            {
                RectTransform chip = MakeRecess(rect, "cn_ethos_year_chip",
                    pWidth - 12f - chipW, 6f, chipW, 20f, true);
                MakeText(chip, UiTextFit.Fit(formedYearText, string.Empty, Mathf.Max(20f, chipW - 8f), 11),
                    11, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted,
                    4f, 1f, Mathf.Max(20f, chipW - 8f), 18f, UiFontRole.Body);
            }

            // 主行：家风名（已成用语义色楷体；未成用柔和失载态）
            string mainText = formed ? ClanEthosUi.Name(ethos) : ClanEthosUi.UnformedText();
            int mainFont = formed ? 17 : 15;
            MakeText(rect, UiTextFit.Fit(mainText, string.Empty, contentW, mainFont),
                mainFont, TextAnchor.MiddleLeft, accent,
                contentX, 28f, contentW, 26f, formed ? UiFontRole.Title : UiFontRole.Body);

            float curY = 56f;

            // 副行：百年更易沿革（已更易）或克制未成提示（未成）
            if (!string.IsNullOrEmpty(shiftNote))
            {
                Text shiftLabel = MakeText(rect, shiftNote, 13, TextAnchor.UpperLeft,
                    UiPalette.SlabInkMuted, contentX, curY, contentW, 20f, UiFontRole.Body);
                float shiftH = Mathf.Max(20f, ReaderParagraph.Place(shiftLabel, contentX, curY, contentW));
                curY += shiftH + 4f;
            }
            else if (!formed)
            {
                MakeText(rect, UiTextFit.Fit(ClanEthosUi.UnformedHintText(), string.Empty, contentW, 12),
                    12, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint,
                    contentX, curY - 2f, contentW, 18f, UiFontRole.Body);
                curY += 18f;
            }

            // 低调史实副注：四轨现分与累计著书数（不堆成仪表盘，窄窗自动折行测高）
            if (!string.IsNullOrEmpty(digestText))
            {
                UiKit.Hairline(rect, contentX, curY + 1f, contentW, UiPalette.EdgeDark);
                curY += 6f;
                Text digestLabel = MakeText(rect, digestText, 11, TextAnchor.UpperLeft,
                    UiPalette.SlabInkFaint, contentX, curY, contentW, 18f, UiFontRole.Body);
                float digestH = Mathf.Max(18f, ReaderParagraph.Place(digestLabel, contentX, curY, contentW));
                curY += digestH;
            }

            float cardH = curY + 8f;
            UiKit.TopLeft(rect, pX, pY, pWidth, cardH);
            UiKit.TopLeft(barRect, 1f, 1f, 3f, Mathf.Max(4f, cardH - 2f));
            return cardH;
        }

        private static void BuildStatCard(Transform pParent, StatItem pItem, int pIndex,
                                          float pX, float pY, float pWidth, float pHeight)
        {
            GameObject go = new GameObject("cn_clan_archive_stat_" + pIndex, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

            Image bg = go.GetComponent<Image>();
            bg.sprite = UiChrome.RaisedPlinth();
            bg.type = Image.Type.Sliced;
            bg.color = pIndex % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
            bg.raycastTarget = false;
            UiKit.Hairline(rect, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.LipTop);

            float innerW = Mathf.Max(40f, pWidth - 20f);
            bool hasScope = !string.IsNullOrEmpty(pItem.scope) && pWidth >= 148f;
            float scopeW = hasScope ? Mathf.Min(68f, Mathf.Ceil(UiTextFit.Estimate(pItem.scope, 10)) + 10f) : 0f;
            float labelW = hasScope ? Mathf.Max(36f, innerW - scopeW - 6f) : innerW;

            MakeText(rect, UiTextFit.Fit(pItem.label, string.Empty, labelW, 12), 12, TextAnchor.MiddleLeft,
                UiPalette.SlabInkFaint, 10f, 6f, labelW, 18f, UiFontRole.Body);

            if (hasScope)
            {
                RectTransform chip = MakeRecess(rect, "cn_stat_scope", pWidth - 10f - scopeW, 6f, scopeW, 17f, true);
                MakeText(chip, pItem.scope, 10, TextAnchor.MiddleCenter, UiPalette.SlabInkFaint,
                    2f, 0f, Mathf.Max(16f, scopeW - 4f), 16f, UiFontRole.Body);
            }

            int valFont = pItem.unrecorded ? 14 : 16;
            Color valColor = pItem.unrecorded
                ? UiPalette.SlabInkFaint
                : pItem.gold ? UiPalette.SlabGold : UiPalette.SlabInk;
            MakeText(rect, UiTextFit.Fit(pItem.value, string.Empty, innerW, valFont),
                valFont, TextAnchor.MiddleLeft, valColor, 10f, 29f, innerW, 24f,
                pItem.unrecorded ? UiFontRole.Body : UiFontRole.Title);
        }

        // ------------------------------------------------------------ 关系区（通婚 / 分家）

        private void BuildRelationsSection(float pWidth, ClanRecord pRecord)
        {
            List<ClanIndexData.Relation> relations = ClanIndexData.Relations(_clanId);
            UiSectionHeader.Centered(_column, pWidth,
                string.Format(L("cn_clan_index_relations", "关系 · {0}"), relations.Count));

            const float pad = 9f;
            const float gap = 6f;
            if (relations.Count == 0)
            {
                RectTransform emptyWell = NewContainer("cn_archive_rel_empty_well", pWidth, 68f);
                Image wellImg = emptyWell.gameObject.AddComponent<Image>();
                wellImg.sprite = UiChrome.RecessWell(false);
                wellImg.type = Image.Type.Sliced;
                wellImg.color = Color.white;
                wellImg.raycastTarget = false;

                RectTransform niche = MakeRecess(emptyWell, "cn_archive_rel_empty", pad, pad,
                    Mathf.Max(80f, pWidth - pad * 2f), 50f, true);
                MakeText(niche, L("cn_clan_index_no_relations", "账本里没有这一族的通婚或分家记录"),
                    13, TextAnchor.MiddleCenter, UiPalette.SlabInkFaint,
                    12f, 14f, Mathf.Max(40f, pWidth - pad * 2f - 24f), 22f, UiFontRole.Body);
                return;
            }

            float innerW = Mathf.Max(100f, pWidth - pad * 2f);
            float totalH = pad * 2f + relations.Count * RelationRowHeight + (relations.Count - 1) * gap;
            RectTransform well = NewContainer("cn_archive_rel_well", pWidth, totalH);
            Image bg = well.gameObject.AddComponent<Image>();
            bg.sprite = UiChrome.RecessWell(false);
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
            bg.raycastTarget = false;

            for (int i = 0; i < relations.Count; i++)
            {
                ClanIndexData.Relation rel = relations[i];
                float ry = pad + i * (RelationRowHeight + gap);
                BuildRelationRow(well, rel, i, pad, ry, innerW, RelationRowHeight);
            }
        }

        private void BuildRelationRow(Transform pParent, ClanIndexData.Relation pRel, int pIndex,
                                      float pX, float pY, float pWidth, float pHeight)
        {
            long peerId = pRel.peerId;
            bool canOpenPeer = FindLiveClan(peerId) != null || LineageLedger.FindClan(peerId) != null;

            GameObject go = new GameObject("cn_clan_archive_rel_" + pIndex, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

            Image bg = go.GetComponent<Image>();
            bg.sprite = UiChrome.RaisedPlinth();
            bg.type = Image.Type.Sliced;
            bg.color = pIndex % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
            bg.raycastTarget = canOpenPeer;

            if (canOpenPeer)
            {
                Button btn = go.AddComponent<Button>();
                btn.targetGraphic = bg;
                btn.transition = Selectable.Transition.ColorTint;
                btn.colors = UiPalette.StoneTint();
                btn.onClick.AddListener(delegate { OpenPeer(peerId); });
            }

            UiKit.Hairline(rect, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.LipTop);

            // 左 24×24 镂空小印（婚 / 分）
            const float sealSize = 24f;
            float sealY = (pHeight - 2f - sealSize) * 0.5f;
            Color sealColor = pRel.marriage ? UiPalette.Bronze : UiPalette.CivilInk;
            Color sealInk = pRel.marriage ? UiPalette.SlabGold : UiPalette.CivilInk;
            RectTransform sealWell = MakeRecess(rect, "cn_rel_seal", 10f, sealY, sealSize, sealSize, true);
            GameObject frameGo = new GameObject("cn_rel_seal_frame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(sealWell, false);
            UiKit.TopLeft(frameGo.transform as RectTransform, 0f, 0f, sealSize, sealSize);
            Image frameImg = frameGo.GetComponent<Image>();
            frameImg.sprite = UiChrome.HollowSealFrame();
            frameImg.type = Image.Type.Sliced;
            frameImg.color = sealColor;
            frameImg.raycastTarget = false;
            MakeText(sealWell, pRel.marriage ? L("cn_rel_seal_marriage", "婚") : L("cn_rel_seal_branch", "分"),
                12, TextAnchor.MiddleCenter, sealInk, 0f, 2f, sealSize, 20f, UiFontRole.Title);

            // 右端年份
            string yearStr = pRel.year > 0 ? Year(pRel.year) : string.Empty;
            float yearW = yearStr.Length > 0 ? Mathf.Max(54f, Mathf.Ceil(UiTextFit.Estimate(yearStr, 12)) + 6f) : 0f;
            float bodyX = 10f + sealSize + 10f;
            float bodyW = Mathf.Max(60f, pWidth - bodyX - (yearW > 0f ? yearW + 16f : 12f));

            string kindStr = pRel.marriage
                ? L("cn_clan_index_peer_marriage", "通婚")
                : L("cn_clan_index_peer_branch", "分家");
            string mainText = kindStr + " · " + pRel.peerName + (pRel.peerEnded ? "  †" : string.Empty);
            MakeText(rect, UiTextFit.Fit(mainText, string.Empty, bodyW, 14), 14, TextAnchor.MiddleLeft,
                pRel.marriage ? UiPalette.SlabGold : UiPalette.SlabInk,
                bodyX, (pHeight - 22f) * 0.5f - 1f, bodyW, 22f, UiFontRole.Body);

            if (yearW > 0f)
            {
                MakeText(rect, yearStr, 12, TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                    pWidth - 12f - yearW, (pHeight - 20f) * 0.5f - 1f, yearW, 20f, UiFontRole.Body);
            }
        }

        private void BuildMissingNiche(float pWidth)
        {
            RectTransform row = NewContainer("cn_archive_missing_row", pWidth, 108f);
            RectTransform niche = MakeRecess(row, "cn_archive_missing", 0f, 12f, pWidth, 88f, true);
            MakeText(niche, L("cn_clan_index_missing", "这条档案已不在账本里"),
                17, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted,
                16f, 28f, Mathf.Max(40f, pWidth - 32f), 28f, UiFontRole.Title);
        }

        // ------------------------------------------------------------ 跨窗导航

        private void OpenLineage()
        {
            if (_window == null) return;
            Clan live = FindLiveClan(_clanId);
            if (live != null)
            {
                ClanLineageWindow.Open(live, _window.Content, ShowActor);
                return;
            }

            ClanRecord record = LineageLedger.FindClan(_clanId);
            KinGraph graph = LineageLedger.Graph;
            if (record == null || record.founderId < 0L || graph == null || !graph.TryGet(record.founderId, out _))
            {
                WorldTip.showNowTop(L("cn_chronicle_no_founder", "始祖身份缺失，无法展开宗谱"), false);
                return;
            }

            ClanLineageWindow.OpenSnapshot(graph, record.founderId, null, record.founderId, _window.Content, ShowActor);
        }

        private void OpenHistory()
        {
            if (_window == null) return;
            Clan live = FindLiveClan(_clanId);
            if (live == null) return;
            ClanHistoryWindow.Open(live, _window.Content);
        }

        private void OpenPeer(long pPeerClanId)
        {
            if (_window == null || pPeerClanId < 0L) return;
            Clan live = FindLiveClan(pPeerClanId);
            if (live != null)
            {
                Close();
                SelectedMetas.selected_clan = live;
                ScrollWindow.showWindow("clan");
                return;
            }
            if (LineageLedger.FindClan(pPeerClanId) == null) return;
            _clanId = pPeerClanId;
            Render();
        }

        private static Clan FindLiveClan(long pClanId)
        {
            if (pClanId < 0L || World.world == null || World.world.clans == null) return null;
            Clan clan = World.world.clans.get(pClanId);
            return clan != null && clan.data != null ? clan : null;
        }

        private static void ShowActor(long pActorId)
        {
            Actor actor = ClanLineageCanvas.Live(pActorId);
            if (actor == null || actor.data == null) return;
            SelectedUnit.clear();
            SelectedUnit.select(actor, true);
            ScrollWindow.showWindow("unit");
        }

        // ------------------------------------------------------------ 原语

        private RectTransform NewContainer(string pName, float pWidth, float pHeight)
        {
            GameObject go = new GameObject(pName, typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(_column, false);
            RectTransform rect = go.transform as RectTransform;
            SizeContainer(rect, pWidth, pHeight);
            return rect;
        }

        private static void SizeContainer(RectTransform pRect, float pWidth, float pHeight)
        {
            UiKit.TopLeft(pRect, 0f, 0f, pWidth, pHeight);
            LayoutElement layout = pRect.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;
        }

        private static RectTransform MakeRecess(Transform pParent, string pName, float pX, float pY,
                                                float pWidth, float pHeight, bool pDeep)
        {
            GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);
            Image img = go.GetComponent<Image>();
            img.sprite = UiChrome.RecessWell(pDeep);
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            img.raycastTarget = false;
            return rect;
        }

        private static Text MakeText(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                                     Color pColor, float pX, float pY, float pWidth, float pHeight,
                                     UiFontRole pRole)
        {
            float safeH = Mathf.Max(pHeight, Mathf.Ceil(pSize * 1.42f));
            Text text = UiKit.TextAt(pParent, pText, pSize, pAnchor, pColor, pX, pY, pWidth, safeH, pRole);
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }

        private void Update()
        {
            if (HeavenlyPenModal.GateChanged(ref _penAvailable)) RefreshPen();
            if (_window == null || !LineageLedger.WorldReady) Close();
        }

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
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
