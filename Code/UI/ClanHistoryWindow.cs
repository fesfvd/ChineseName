using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 氏族宗谱的独立宽窗（UI 3.4 口径 A 定尺石雕宽窗）。
    ///
    /// 氏族窗口「世系」页签原样保留原版宿主壳；本窗与页签共用 ClanChiefTable，
    /// 读同一份任期档案与同一套列宽逻辑，宽窗保留「摄理不占序号」「摄理转正」次行标、
    /// 行悬停即位性质与终由，以及顶栏「已记录 N 人 · 传 M 世」与「世系图 / 大宗小宗」入口。
    /// </summary>
    internal sealed class ClanHistoryWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = 14f;
        private const float WellPad = 4f;
        private const float Gap = 8f;

        private static ClanHistoryWindow _instance;

        private bool _penAvailable;
        internal static void RefreshPen() { if (_instance != null) _instance.Render(false); }
        private Clan _clan;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private RectTransform _toolbarBar;
        private RectTransform _well;
        private Text _summaryText;
        private UiToolbar.StoneButton _lineageBtn;
        private UiToolbar.StoneButton _treeBtn;

        internal static void Open(Clan pClan, Transform pAnchor)
        {
            if (pClan == null || pClan.data == null || pAnchor == null) return;

            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenReader(pAnchor, PlaqueStyle.Clan,
                UiKit.Localize("cn_clan_history_window", "氏族宗谱"),
                DesignWidth, DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            ClanHistoryWindow shell = window.gameObject.AddComponent<ClanHistoryWindow>();
            shell._window = window;
            shell._clan = pClan;
            _instance = shell;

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
            float contentW = _window.ContentWidth;
            float width = Mathf.Max(120f, contentW - PageInset * 2f);

            // 1. L-1 凹槽工具带（已记录 N 人 · 传 M 世 + 世系图 / 大宗小宗）
            _toolbarBar = UiToolbar.CreateBar(_window.Content, 0f, 0f, contentW, UiToolbar.BarHeight,
                "cn_clan_history_toolbar");
            _summaryText = UiKit.TextAt(_toolbarBar, string.Empty, 13, TextAnchor.MiddleLeft,
                UiPalette.SlabGold, 0f, 0f, 240f, 22f);
            _summaryText.name = "cn_clan_history_sub";
            _summaryText.supportRichText = false;
            _summaryText.raycastTarget = false;

            _lineageBtn = UiToolbar.CompactButton(_toolbarBar, "cn_clan_history_tool_lineage",
                UiKit.Localize("cn_clan_history_tree", "世系图"), 0f, 0f,
                OpenLineage, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
            _treeBtn = UiToolbar.CompactButton(_toolbarBar, "cn_clan_history_tool_tree",
                UiKit.Localize("cn_clan_tree_tab", "大宗小宗"), 0f, 0f,
                OpenTree, UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 13);

            // 2. L-1 内凹宗子表石槽 + 滚动列表
            GameObject wellGo = new GameObject("cn_clan_history_well", typeof(RectTransform), typeof(Image));
            wellGo.transform.SetParent(_window.Content, false);
            _well = wellGo.transform as RectTransform;
            Image wellImg = wellGo.GetComponent<Image>();
            wellImg.sprite = UiChrome.RecessWell(false);
            wellImg.type = Image.Type.Sliced;
            wellImg.color = Color.white;
            wellImg.raycastTarget = false;

            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            _scroll = ClanScrollList.Create(_window.Content, _window.Content, scrollW, 0f, 0f,
                "cn_clan_history_window_scroll", 16f);
            _column = _scroll.content;
        }

        private void Render(bool pResetScroll)
        {
            if (_window == null || _column == null || _clan == null) return;

            int count;
            int deepest;
            ClanChiefTable.Summary(_clan, out count, out deepest);

            string summary = string.Format(
                UiKit.Localize("cn_lineage_card_summary", "已记录 {0} 人 · 传 {1} 世"),
                count, Mathf.Max(1, deepest));
            _window.SetTitle(ClanName() + " · " + UiKit.Localize("cn_clan_history_window", "氏族宗谱"));
            _window.SetSubtitle(summary);
            _summaryText.text = summary;

            _penAvailable = HeavenlyPenModal.Available;
            Layout();

            UiKit.Clear(_column);
            ClanChiefTable.TableData table = ClanChiefTable.Build(_clan, _scroll.ListWidth);
            ClanChiefTable.Writer writer = new ClanChiefTable.Writer(_column, _scroll.ListWidth,
                Locate, true);

            if (HeavenlyPenModal.CanEditClan(_clan))
                writer.Footer(HeavenlyPenModal.ClanLabel, ClanName(), UiPalette.SlabGold,
                    delegate { HeavenlyPenModal.OpenClan(_window.Content, _clan); });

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
            writer.Footer(UiKit.Localize("cn_clan_history_overview", "宗子概况"),
                string.Format(UiKit.Localize("cn_clan_history_chiefs_count", "{0} 位"), Count(table))
                + "  ·  " + UiKit.Localize("cn_clan_history_founder", "始祖") + " " + FounderName(),
                UiPalette.SlabInkMuted, null);

            writer.Footer(UiKit.Localize("cn_clan_history_tree", "世系图"),
                LineageEntryHint(),
                UiPalette.SlabInk, OpenLineage);

            writer.Footer(UiKit.Localize("cn_clan_tree_tab", "大宗小宗"),
                UiKit.Localize("cn_clan_history_tree_hint", "分宗树 · 以本宗为中心"),
                UiPalette.SlabInk, OpenTree);

            UiKit.ApplyFont(_window.Frame);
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
            float contentW = _window.ContentWidth;
            float width = Mathf.Max(120f, contentW - PageInset * 2f);
            float padX = PageInset;
            float rowH = UiToolbar.ButtonHeight;
            float topY = 7f;

            float rightTotal = _lineageBtn.width + 6f + _treeBtn.width;
            float sumEst = Mathf.Ceil(UiTextFit.Estimate(_summaryText.text, _summaryText.fontSize)) + 8f;
            float sumH = Mathf.Ceil(_summaryText.fontSize * 1.45f);
            float leftAvail = width - rightTotal - 10f;

            if (leftAvail >= 110f)
            {
                float sumW = Mathf.Min(leftAvail, sumEst);
                UiKit.TopLeft(_summaryText.rectTransform, padX, topY + (rowH - sumH) * 0.5f, sumW, sumH);
                _lineageBtn.SetPosition(contentW - padX - rightTotal, topY);
                _treeBtn.SetPosition(contentW - padX - _treeBtn.width, topY);
            }
            else
            {
                UiKit.TopLeft(_summaryText.rectTransform, padX, topY, width, sumH);
                topY += sumH + 6f;
                _lineageBtn.SetPosition(padX, topY);
                _treeBtn.SetPosition(padX + _lineageBtn.width + 6f, topY);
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

        private void Update()
        {
            if (_window == null || _clan == null || _clan.data == null) { Close(); return; }
            if (SelectedMetas.selected_clan != _clan) { Close(); return; }
            if (HeavenlyPenModal.GateChanged(ref _penAvailable)) RefreshPen();
        }

        private string ClanName()
        {
            string name = _clan == null ? null : _clan.name;
            return string.IsNullOrEmpty(name) ? UiKit.Localize("cn_clan_history_window", "氏族宗谱") : name;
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

        private string LineageEntryHint()
        {
            DescentLaw law;
            bool has_law = ClanChiefTable.TryResolveDescent(_clan, out law);
            return LineageRuleCore.DefaultAgnaticView(has_law, law)
                ? UiKit.Localize("cn_clan_history_lineage_hint", "整屏画布 · 默认父系")
                : UiKit.Localize("cn_clan_history_lineage_hint_all", "整屏画布 · 双系全族");
        }

        private void OpenTree()
        {
            if (_window == null || _window.Content == null || _clan == null) return;
            ClanTreeWindow.Open(_clan, _window.Content);
            Close();
        }

        private void Locate(long pActorId)
        {
            if (_window == null || _clan == null) return;
            ClanLineageWindow.Open(_clan, _window.Content, ClanHistoryTab.OpenActor, pActorId);
        }
    }
}
