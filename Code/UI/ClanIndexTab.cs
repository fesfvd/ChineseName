using System;
using System.Collections;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔氏族」入口页签（纯启动器）。
    ///
    /// 目录内容已整体迁到独立宽窗（ClanIndexWindow，与「往昔之国」同一套做法）：
    /// 页签不再往 <c>list_clans</c> 里建内容页，点击只负责打开宽窗。
    /// 原理：WindowMetaTab.doAction 只调 tab_action 监听器（反编译 WindowMetaTab.cs:12-24），
    /// 监听器不调 showTab(current) 就不会触发 startTabAction，
    /// 小窗的活动页签与内容保持原样，页签按钮可当纯启动器用。
    ///
    /// 注入槽位、去毒、图标、Tooltip 逻辑与原先一致；快捷键页签循环不再包含本页签
    /// （无内容的页签不在 _tabs_with_content 里），鼠标/触屏点击不受影响。
    /// </summary>
    internal static class ClanIndexTab
    {
        private const string TabName = "cn_clan_index_tab";

        private static bool _retrying;
        private static bool _logged_no_tab;

        internal static void Ensure(ScrollWindow pWindow)
        {
            if (pWindow == null) return;

            WindowMetaTabButtonsContainer container = pWindow.tabs;
            if (container == null) return;

            WindowMetaTab tab = LineageTabKit.FindTab(container, TabName);
            if (tab == null)
            {
                tab = LineageTabKit.TryUseHiddenTab(container, TabName, false);
                if (tab == null)
                {
                    if (!_retrying)
                    {
                        _retrying = true;
                        if (ModClass.Instance != null) ModClass.Instance.StartCoroutine(Retry(pWindow));
                    }
                    if (!_logged_no_tab)
                    {
                        _logged_no_tab = true;
                        Debug.LogWarning("[CN_Lineage] list_clans 没有可复用的未启用页签槽位，往昔氏族入口暂不可用");
                    }
                    return;
                }
            }

            Configure(tab);
        }

        private static void Configure(WindowMetaTab pTab)
        {
            // 复用的原版页签带 DragOrderElement / LocalizedText，直接激活会以空 key 取文本。
            LineageTabKit.SanitizeTabObject(pTab.gameObject);
            pTab.name = TabName;
            pTab.gameObject.SetActive(true);

            // 纯启动器：只开宽窗，不 showTab、不切小窗内容（Ensure 可重入，
            // 监听器先清后挂，不会叠加）。
            if (pTab.tab_action == null) pTab.tab_action = new WindowMetaTabEvent();
            pTab.tab_action.RemoveAllListeners();
            pTab.tab_action.AddListener(delegate(WindowMetaTab current)
            {
                ClanIndexWindow.Open(current != null ? current.transform : null);
            });

            pTab.tab_elements.Clear();
            LineageTabKit.ApplyIcon(pTab.gameObject, "ui/Icons/iconClanList");
            LineageTabKit.ConfigureTooltip(pTab, "cn_clan_index_tab", "cn_clan_index_tab_desc");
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
                    Debug.LogWarning("[CN_Lineage] 往昔氏族入口延迟注入失败：" + e.Message);
                }

                if (pWindow.tabs != null && LineageTabKit.FindTab(pWindow.tabs, TabName) != null) break;
            }

            _retrying = false;
        }
    }
}
