using System;
using System.Reflection;
using Chinese_Name.ui;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 往昔目录入口注入点：原版国家列表窗（<c>list_kingdoms</c>）与氏族列表窗
/// （<c>list_clans</c>）每次显示后，把左侧未启用的页签槽位改造成「往昔之国 /
/// 往昔氏族」纯启动页签——点击直接打开对应独立宽窗，小窗不再建内容页
/// （T-20261114-015：目录内容整体迁宽窗，与国史同一条做法）。
///
/// 为什么挂 <c>ScrollWindow.clickShow</c> 而不是 <c>ListWindow.Awake</c>：
/// Awake 阶段页签容器可能还没 init 完，_tabs 为空；clickShow 发生在窗口创建、
/// 页签容器初始化之后，注入不会漏。保证重复显示只注入一次（FindTab 幂等）。
/// </summary>
public class CountryIndexTabPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(CountryIndexTabPatch));

        MethodInfo click_show = AccessTools.Method(typeof(ScrollWindow), "clickShow",
            new Type[] { typeof(bool), typeof(bool) });
        if (click_show == null)
        {
            Debug.LogWarning("[CN_Lineage] 找不到 ScrollWindow.clickShow，往昔之国页签不会注入");
            return;
        }

        harmony.Patch(click_show, postfix: new HarmonyMethod(GetType(), nameof(after_click_show)));
        Debug.Log("[CN_Lineage] 已挂接 ScrollWindow.clickShow，用于注入往昔之国页签");
    }

    private static void after_click_show(ScrollWindow __instance)
    {
        try
        {
            if (__instance == null) return;
            if (__instance.screen_id == "list_kingdoms") CountryIndexTab.Ensure(__instance);
            else if (__instance.screen_id == "list_clans") ClanIndexTab.Ensure(__instance);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 注入往昔之国页签失败：" + e);
        }
    }
}
