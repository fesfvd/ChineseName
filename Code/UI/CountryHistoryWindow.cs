using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 国史详情（D103/F）。
    ///
    /// 目录已并入原版 <c>windows/list_kingdoms</c> 的「往昔之国」页签（见 CountryIndexTab）；
    /// 本窗口只负责单国国史的阅读版式：卷首、国号沿革、朝代、世系、战事、邦国关系、大事、国势。
    /// 「本纪」跳到 ChronicleWindow.OpenHistory(kingdomId)，亡国后仍可读。
    /// 只读账本，不要求 Kingdom 存活；结构事实由源头钩子写入（D103/g）。
    /// </summary>
    internal sealed class CountryHistoryWindow : MonoBehaviour
    {
        private const float DesignWidth = 760f;
        private const float DesignHeight = 720f;
        private const float HeadHeight = 76f;
        private const float RowHeight = 24f;
        private const float LineHeight = 16f;

        private static CountryHistoryWindow _instance;

        private long _kingdomId = -1L;
        private int _polityIndex;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;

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

            UiWindow window = UiWindow.OpenCardDesign(pAnchor, L("cn_country_history_title", "国史"),
                DesignWidth, DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            CountryHistoryWindow shell = window.gameObject.AddComponent<CountryHistoryWindow>();
            shell._window = window;
            shell._kingdomId = pKingdomId;
            shell._polityIndex = pPolityIndex;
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
            float width = _window.ContentWidth;

            UiKit.AnchoredText(_window.Content, string.Empty, UiPalette.TitleSize,
                TextAnchor.MiddleLeft, UiPalette.Gold, 2f, -6f, width - 250f, 20f, UiFontRole.Title).name = "cn_country_head";
            UiKit.AnchoredText(_window.Content, string.Empty, UiPalette.DetailSize,
                TextAnchor.MiddleRight, UiPalette.Muted, 0f, -6f, width, 20f).name = "cn_country_sub";

            float x = width - 44f;
            UiKit.Plate(_window.Content, "cn_country_export", L("cn_country_export", "导出"),
                x, 44f, 44f, 20f, Export, UiPalette.Gold, UiPalette.DetailSize);

            x -= 48f;
            UiKit.Plate(_window.Content, "cn_country_chronicle", L("cn_country_chronicle", "本纪"),
                x, 44f, 44f, 20f, OpenChronicle, UiPalette.Gold, UiPalette.DetailSize);

            x -= 64f;
            UiKit.Plate(_window.Content, "cn_country_export_all", L("cn_country_export_all", "全部导出"),
                x, 44f, 60f, 20f, ExportAll, UiPalette.Text, UiPalette.DetailSize);

            x -= 64f;
            UiKit.Plate(_window.Content, "cn_country_back", L("cn_country_back", "返回目录"),
                x, 44f, 60f, 20f, OpenIndexTab, UiPalette.Text, UiPalette.DetailSize);

            UiKit.Hairline(_window.Content, 2f, 68f, width - 4f, UiPalette.Rule);

            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width,
                HeadHeight, 1f, "cn_country_scroll");
            RectTransform host = _scroll.transform as RectTransform;
            if (host != null) UiKit.TopLeft(host, 0f, HeadHeight, width, _window.ContentHeight - HeadHeight);

            _column = _scroll.transform.Find("cn_scroll_viewport/cn_scroll_content");
        }

        private void Render()
        {
            if (_column == null || _window == null) return;
            UiKit.ApplyFont(_window.Content);

            SetTools();
            UiKit.Clear(_column);
            RenderDetail(_window.ContentWidth - 6f);
            // 新行是在 Clear 之后创建的；冷启动时 current_font 可能刚就绪，必须再补挂一次。
            UiKit.ApplyFont(_window.Content);

            RectTransform content = _column as RectTransform;
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            if (_scroll != null) _scroll.ResetToTop();
        }

        private void RenderDetail(float pWidth)
        {
            SetHead(PolityName(_kingdomId, _polityIndex));

            string text = ChronicleExport.BuildCountryHistory(_kingdomId, false, _polityIndex);
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (line.Length == 0)
                {
                    NewRow(pWidth, 6f, UiPalette.Transparent, null);
                    continue;
                }

                // 卷题判定与导出器同源：章节名只在 ChronicleSections 维护，这里不再抄一份白名单。
                bool section = ChronicleSections.IsSection(line);
                // 卷首第一句也以「《国名》者」开头，不能只看开头括号，否则会被当成书名行加粗。
                bool title = line.EndsWith(ChronicleSections.TitleSuffix, StringComparison.Ordinal);
                int size = title || section ? UiPalette.BodySize : UiPalette.DetailSize;
                Color color = title || section ? UiPalette.Gold : UiPalette.Text;
                float height = title ? 20f : LineHeight;

                RectTransform row = NewRow(pWidth, height, UiPalette.Transparent, null);
                string display = UiTextFit.Fit(line, string.Empty, pWidth - 6f, size);
                Text label = UiKit.AnchoredText(row, display, size, TextAnchor.MiddleLeft, color,
                    2f, 0f, pWidth - 6f, height);
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (!string.Equals(display, line, StringComparison.Ordinal))
                {
                    label.raycastTarget = true;
                    UiRowTip.Attach(label.gameObject, line, string.Empty);
                }
            }
        }

        // ------------------------------------------------------------ 工具条

        private void SetHead(string pName)
        {
            Text head = Find<Text>("cn_country_head");
            if (head == null) return;
            head.text = pName;
        }

        private void SetTools()
        {
            SetActive("cn_country_back", true);
            SetActive("cn_country_chronicle", true);
            SetActive("cn_country_export", true);
        }

        private void OpenIndexTab()
        {
            // 先关详情浮层，再交给原版国家列表窗；避免窗口过渡动画期间 showWindow 被拒。
            Close();
            CountryIndexTab.Open();
        }

        private void OpenChronicle()
        {
            if (_kingdomId < 0L || _window == null) return;
            ChronicleWindow.OpenHistory(_kingdomId, _window.Content);
        }

        private void Export()
        {
            string path;
            if (!ChronicleExport.TryWriteCountryHistory(_kingdomId, false, _polityIndex, out path))
            {
                WorldTip.showNowTop(L("cn_country_export_failed", "导出失败，详见日志"), false);
                return;
            }

            WorldTip.showNowTop(L("cn_country_export_done", "已导出：") + path, false);
            Debug.Log("[CN_Lineage] 国家史导出：" + path);
        }

        /// <summary>整档导出（D110）：世界总览、各国各朝国史、本纪、传承核查、数据表、原始账本。</summary>
        private void ExportAll()
        {
            string root;
            int files;
            if (!ExportRun.ExportAll(out root, out files))
            {
                WorldTip.showNowTop(L("cn_country_export_failed", "导出失败，详见日志"), false);
                return;
            }

            WorldTip.showNowTop(L("cn_country_export_all_done", "已导出 ")
                + files + L("cn_country_export_files", " 个文件至 ") + root, false);
            Debug.Log("[CN_Lineage] 整档导出：" + files + " 个文件 → " + root);
        }

        /// <summary>标题用所览政体的国名；政体越界或缺失时退回国家档案名。</summary>
        private static string PolityName(long pKingdomId, int pPolityIndex)
        {
            List<PolityView> polities = LineageLedger.PolitiesOf(pKingdomId);
            if (polities.Count > 0)
            {
                int index = pPolityIndex <= 0 || pPolityIndex > polities.Count
                    ? polities.Count
                    : pPolityIndex;
                string name = polities[index - 1].name;
                if (!string.IsNullOrEmpty(name)) return name;
            }

            CountryRecord record;
            LineageLedger.TryGetCountry(pKingdomId, out record);
            return record == null ? L("cn_country_history_title", "国史") : CountryName(record);
        }

        // ------------------------------------------------------------ 行

        private RectTransform NewRow(float pWidth, float pHeight, Color pColor,
                                     UnityEngine.Events.UnityAction pOnClick)
        {
            GameObject go = new GameObject("cn_country_row", typeof(RectTransform), typeof(Image),
                typeof(LayoutElement));
            go.transform.SetParent(_column, false);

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
                UiHover.Attach(background, pColor);
            }

            return rect;
        }

        private T Find<T>(string pName) where T : Component
        {
            if (_window == null) return null;
            Transform found = _window.Content.Find(pName);
            return found == null ? null : found.GetComponent<T>();
        }

        private void SetActive(string pName, bool pActive)
        {
            if (_window == null) return;
            Transform found = _window.Content.Find(pName);
            if (found != null) found.gameObject.SetActive(pActive);
        }

        private void Update()
        {
            if (_window == null || !LineageLedger.WorldReady) Close();
        }

        /// <summary>目录行与详情标题共用的国名：最后记录名优先，否则首见名，再退无名之国。</summary>
        internal static string CountryName(CountryRecord pRecord)
        {
            if (pRecord == null) return L("cn_country_unnamed", "无名之国");
            string name = pRecord.Name();
            return string.IsNullOrEmpty(name) ? L("cn_country_unnamed", "无名之国") : name;
        }

        private static string L(string pKey, string pFallback)
        {
            string text = LocalizedTextManager.getText(pKey);
            return string.IsNullOrEmpty(text) || text == pKey ? pFallback : text;
        }

    }
}
