using System.Collections;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔之国」纯启动页签（挂接于原版 <c>list_kingdoms</c> 左侧未启用页签槽位）。
    /// 不再在窄小原版窗内构建拥挤的嵌入式列表，点击页签直接打开独立的
    /// <see cref="CountryIndexWindow"/> 宽窗（支持全朝搜索、含今存切换与前后朝承接脉络）。
    /// </summary>
    internal static class CountryIndexTab
    {
        private const string TabName = "cn_country_index_tab";
        private const string LegacyContentName = "cn_country_index_content";

        private static ScrollWindow _window;
        private static bool _retrying;
        private static bool _logged_no_tab;
        private static bool _logged_no_container;

        internal static void Ensure(ScrollWindow pWindow)
        {
            if (pWindow == null) return;

            WindowMetaTabButtonsContainer container = ResolveContainer(pWindow);
            if (container == null)
            {
                if (!_logged_no_container)
                {
                    _logged_no_container = true;
                    Debug.LogWarning("[CN_Lineage] list_kingdoms 找不到可用的 WindowMetaTabButtonsContainer，往昔之国页签不可用");
                }
                return;
            }

            _window = pWindow;
            CountryIndexData.CacheBanner(pWindow.transform);

            // 清理历史上可能遗留的小窗内容节点
            if (pWindow.transform_viewport != null)
            {
                Transform legacy = pWindow.transform_viewport.Find(LegacyContentName);
                if (legacy != null) Object.Destroy(legacy.gameObject);
            }

            WindowMetaTab existing = LineageTabKit.FindTab(container, TabName);
            if (existing != null)
            {
                ConfigureTab(existing, pWindow);
                return;
            }

            WindowMetaTab hidden = FindHiddenTab(container);
            if (hidden == null)
            {
                if (!_retrying)
                {
                    _retrying = true;
                    if (ModClass.Instance != null) ModClass.Instance.StartCoroutine(Retry(pWindow));
                }
                if (!_logged_no_tab)
                {
                    _logged_no_tab = true;
                    Debug.LogWarning("[CN_Lineage] list_kingdoms 没有可复用的未启用页签槽位，往昔之国页签暂不可用");
                }
                return;
            }

            ConfigureTab(hidden, pWindow);
        }

        internal static void Open()
        {
            if (_window != null) CountryIndexWindow.Open(_window.transform);
        }

        private static WindowMetaTabButtonsContainer ResolveContainer(ScrollWindow pWindow)
        {
            WindowMetaTabButtonsContainer container = pWindow.tabs;
            if (container != null) return container;

            // list_kingdoms 同时有左侧 Tabs 与右侧 Tabs Right；兜底必须选含 Dead 或本页签的那套。
            WindowMetaTabButtonsContainer[] containers =
                pWindow.GetComponentsInChildren<WindowMetaTabButtonsContainer>(true);
            for (int i = 0; i < containers.Length; i++)
            {
                if (containers[i] != null
                    && (LineageTabKit.FindTab(containers[i], "Dead") != null
                        || LineageTabKit.FindTab(containers[i], TabName) != null))
                {
                    return containers[i];
                }
            }
            return null;
        }

        private static WindowMetaTab FindHiddenTab(WindowMetaTabButtonsContainer pContainer)
        {
            WindowMetaTab dead = LineageTabKit.FindTab(pContainer, "Dead");
            if (dead != null && !dead.gameObject.activeSelf
                && LineageTabKit.HasUsableRect(dead.transform as RectTransform))
                return dead;

            return LineageTabKit.TryUseHiddenTab(pContainer, TabName, false);
        }

        private static void ConfigureTab(WindowMetaTab pTab, ScrollWindow pWindow)
        {
            LineageTabKit.SanitizeTabObject(pTab.gameObject);
            pTab.name = TabName;
            pTab.gameObject.SetActive(true);
            LineageTabKit.ConfigureTooltip(pTab, "cn_country_index_tab", "cn_country_index_tab_desc");
            pTab.toggleActive(true);

            if (pTab.tab_action == null) pTab.tab_action = new WindowMetaTabEvent();
            pTab.tab_action.RemoveAllListeners();
            ScrollWindow host = pWindow;
            pTab.tab_action.AddListener(delegate
            {
                // 纯启动页签：不切空原版窗内页签，直接弹出独立宽窗。
                if (host != null) CountryIndexWindow.Open(host.transform);
            });

            pTab.tab_elements.Clear();
            LineageTabKit.ApplyIcon(pTab.gameObject,
                "ui/Icons/iconDeadKingdom", "ui/Icons/iconKingdomList");

            Text[] labels = pTab.gameObject.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] == null) continue;
                labels[i].text = string.Empty;
                labels[i].gameObject.SetActive(false);
            }
        }

        private static IEnumerator Retry(ScrollWindow pWindow)
        {
            yield return null;
            _retrying = false;
            if (pWindow != null && pWindow.gameObject.activeInHierarchy) Ensure(pWindow);
        }
    }
}
