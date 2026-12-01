using System;
using System.Reflection;
using Chinese_Name.ui;
using Chinese_Name.ui.kit;
using HarmonyLib;
using UnityEngine;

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
    private static MethodInfo _show_stat_row;
    private static bool _logged_row;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ClanWindowTabPatch));
        MethodInfo target = AccessTools.Method(typeof(ClanWindow), "showStatsRows");
        if (Harmony.GetPatchInfo(target)?.Owners.Contains(harmony.Id) == true) return;
        harmony.Patch(target,
            postfix: new HarmonyMethod(GetType(), nameof(on_show_stats_rows)));
    }

    private static void on_show_stats_rows(ClanWindow __instance)
    {
        try
        {
            ClanHistoryTab.Ensure(__instance);
            AddTreeEntry(__instance);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("氏族世系页注入失败: " + e.Message);
        }
    }

    /// <summary>
    /// 统计页顶部加一行「大宗小宗」入口。页签里的第三个按钮是主入口；
    /// 这一行让玩家不必先点「世系」也能看到。
    /// </summary>
    private static void AddTreeEntry(ClanWindow pWindow)
    {
        if (pWindow == null) return;
        if (FindTreeEntry(pWindow) != null) return;

        MethodInfo method = ResolveShowStatRow();
        if (method == null) return;

        object[] args =
        {
            "大宗小宗",
            "查看",
            UiPalette.GoldHex,
            MetaType.None,
            -1L,
            false,
            "iconClanList",
            null,
            null,
            false
        };

        KeyValueField row = method.Invoke(pWindow, args) as KeyValueField;
        if (row == null) return;

        row.name = "cn_clan_tree_entry";
        row.transform.SetSiblingIndex(0);
        row.on_click_value = delegate { ClanHistoryTab.OpenClanTreeWindow(pWindow); };

        if (!_logged_row)
        {
            _logged_row = true;
            Debug.Log("[CN_Lineage] 氏族统计行「大宗小宗」入口已加上");
        }
    }

    private static KeyValueField FindTreeEntry(ClanWindow pWindow)
    {
        KeyValueField[] rows = pWindow.GetComponentsInChildren<KeyValueField>(true);
        foreach (KeyValueField row in rows)
        {
            if (row != null && row.name == "cn_clan_tree_entry") return row;
        }

        return null;
    }

    private static MethodInfo ResolveShowStatRow()
    {
        if (_show_stat_row != null) return _show_stat_row;

        Type[] signature =
        {
            typeof(string), typeof(object), typeof(string), typeof(MetaType), typeof(long),
            typeof(bool), typeof(string), typeof(string), typeof(TooltipDataGetter), typeof(bool)
        };

        _show_stat_row = typeof(StatsWindow).GetMethod("showStatRow",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, signature, null);

        return _show_stat_row;
    }
}
