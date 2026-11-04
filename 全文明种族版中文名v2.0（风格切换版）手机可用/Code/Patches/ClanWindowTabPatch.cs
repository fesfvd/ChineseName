using System;
using Chinese_Name.ui;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 在氏族窗口左侧按钮列挂上「世系」页。
///
/// 入口选 showStatsRows 而不是 startShowingWindow：后者是基类 virtual，
/// patch 它会连带影响所有元窗口；ClanWindow 自己 override 了 showStatsRows，
/// 从这里进只对氏族窗口生效。
/// </summary>
public class ClanWindowTabPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ClanWindowTabPatch));

        harmony.Patch(AccessTools.Method(typeof(ClanWindow), "showStatsRows"),
            postfix: new HarmonyMethod(GetType(), nameof(on_show_stats_rows)));
    }

    private static void on_show_stats_rows(ClanWindow __instance)
    {
        try
        {
            ClanHistoryTab.Ensure(__instance);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("氏族世系页注入失败: " + e.Message);
        }
    }
}
