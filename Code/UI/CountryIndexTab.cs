using System;
using System.Collections;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔之国」入口页签（纯启动器）。
    ///
    /// 目录内容已整体迁到独立宽窗（CountryIndexWindow）：页签不再往
    /// <c>list_kingdoms</c> 里建内容页，点击只负责打开宽窗。
    /// 原理：WindowMetaTab.doAction 只调 tab_action 监听器（反编译 WindowMetaTab.cs:12-24），
    /// 切内容、换高亮都在 WindowMetaTabButtonsContainer.startTabAction 里，而那个方法
    /// 只在监听器显式调 showTab 时才执行——所以监听器不调 showTab(current)，
    /// 小窗的活动页签与内容就保持原样，页签按钮可当纯启动器用。
    ///
    /// 注入槽位、去毒、图标、Tooltip 逻辑与原先一致；快捷键页签循环不再包含本页签
    /// （无内容的页签不在 _tabs_with_content 里），鼠标/触屏点击不受影响。
    /// </summary>
    internal static class CountryIndexTab
    {
        private const string TabName = "cn_country_index_tab";

        private static bool _retrying;
        private static bool _logged_no_tab;
        private static bool _logged_no_container;

        internal static void Ensure(ScrollWindow pWindow)
        {
            if (pWindow == null) return;

            WindowMetaTabButtonsContainer container = pWindow.tabs;
            if (container == null)
            {
                // list_kingdoms 同时有左侧 Tabs（List/Dead/Favorites/Statistics）和右侧
                // Tabs Right（Nooshpere/Kingdoms/Compare）。兜底必须选含 Dead 的那套，
                // 否则会把页签注入右侧导航，并且换页时不在同一个 _tabs 集合里。
                WindowMetaTabButtonsContainer[] containers =
                    pWindow.GetComponentsInChildren<WindowMetaTabButtonsContainer>(true);
                for (int i = 0; i < containers.Length; i++)
                {
                    if (containers[i] != null
                        && (LineageTabKit.FindTab(containers[i], "Dead") != null
                            || LineageTabKit.FindTab(containers[i], TabName) != null))
                    {
                        container = containers[i];
                        break;
                    }
                }
            }
            if (container == null)
            {
                if (!_logged_no_container)
                {
                    _logged_no_container = true;
                    Debug.LogWarning("[CN_Lineage] list_kingdoms 找不到可用的 WindowMetaTabButtonsContainer，往昔之国入口不可用");
                }
                return;
            }

            WindowMetaTab tab = LineageTabKit.FindTab(container, TabName);
            if (tab != null)
            {
                ConfigureTab(tab, container);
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
                    Debug.LogWarning("[CN_Lineage] list_kingdoms 没有可复用的未启用页签槽位，往昔之国入口暂不可用");
                }
                return;
            }

            ConfigureTab(hidden, container);
        }

        // ------------------------------------------------------------ 页签注入

        /// <summary>
        /// 挑一个未启用的原版页签槽。优先 list_kingdoms 的 Dead 槽（0.51.2 未启用，
        /// 位置正好在第二个页签）；Dead 槽不满足条件时交给 LineageTabKit.TryUseHiddenTab
        /// 收最靠上的可用空槽。查找/可用性判定都复用 kit，本地不再维护第二套遍历。
        /// </summary>
        private static WindowMetaTab FindHiddenTab(WindowMetaTabButtonsContainer pContainer)
        {
            WindowMetaTab dead = LineageTabKit.FindTab(pContainer, "Dead");
            if (dead != null && !dead.gameObject.activeSelf
                && LineageTabKit.HasUsableRect(dead.transform as RectTransform))
                return dead;

            return LineageTabKit.TryUseHiddenTab(pContainer, TabName, false);
        }

        private static void ConfigureTab(WindowMetaTab pTab, WindowMetaTabButtonsContainer pContainer)
        {
            // 复用的原版条件页签带 DragOrderElement / LocalizedText，直接激活会在 Start 里
            // 重复挂 Canvas、并以空 key 调 getText(null)；先关掉拆干净再激活。
            LineageTabKit.SanitizeTabObject(pTab.gameObject);
            pTab.name = TabName;

            pTab.gameObject.SetActive(true);
            LineageTabKit.ConfigureTooltip(pTab, "cn_country_index_tab", "cn_country_index_tab_desc");
            pTab.toggleActive(true);

            // 纯启动器：只开宽窗，不 showTab、不切小窗内容（Ensure 可重入，
            // 监听器先清后挂，不会叠加）。
            if (pTab.tab_action == null) pTab.tab_action = new WindowMetaTabEvent();
            pTab.tab_action.RemoveAllListeners();
            pTab.tab_action.AddListener(delegate(WindowMetaTab current)
            {
                CountryIndexWindow.Open(current != null ? current.transform : null);
            });

            pTab.tab_elements.Clear();
            ApplyIcon(pTab.gameObject);

            // 原版页签是图标式，Text 子物体默认关闭；这里再清一次，避免复用的
            // Dead 槽位残留「死亡」等旧标签。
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
            for (int i = 0; i < 10; i++)
            {
                yield return null;
                if (pWindow == null) break;

                try
                {
                    Ensure(pWindow);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[CN_Lineage] 往昔之国入口延迟注入失败：" + e.Message);
                }

                if (FindInjected(pWindow) != null) break;
            }

            _retrying = false;
        }

        /// <summary>Retry 用的成功判定：任一容器里已有本页签即算注入完成。</summary>
        private static WindowMetaTab FindInjected(ScrollWindow pWindow)
        {
            if (pWindow == null) return null;
            WindowMetaTabButtonsContainer[] containers =
                pWindow.GetComponentsInChildren<WindowMetaTabButtonsContainer>(true);
            for (int i = 0; i < containers.Length; i++)
            {
                WindowMetaTab tab = containers[i] == null ? null : LineageTabKit.FindTab(containers[i], TabName);
                if (tab != null) return tab;
            }
            return null;
        }

        private static void ApplyIcon(GameObject pTabObject)
        {
            Sprite sprite = SpriteTextureLoader.getSprite("ui/Icons/iconDeadKingdom");
            if (sprite == null) sprite = SpriteTextureLoader.getSprite("ui/Icons/iconKingdomList");
            if (sprite == null) return;

            Image root = pTabObject.GetComponent<Image>();
            Image[] images = pTabObject.GetComponentsInChildren<Image>(true);
            foreach (Image image in images)
            {
                if (image == null || image == root) continue;
                image.sprite = sprite;
                image.enabled = true;
                image.gameObject.SetActive(true);
                return;
            }

            GameObject icon = new GameObject("cn_tab_icon", typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(pTabObject.transform, false);
            RectTransform rect = icon.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(16f, 16f);
            Image icon_image = icon.GetComponent<Image>();
            icon_image.sprite = sprite;
            icon_image.raycastTarget = false;
        }
    }
}
