using System;
using System.Reflection;
using Chinese_Name.lineage;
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
            AddBranchInformation(__instance);
            AddSurnameEntry(__instance);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("氏族世系页注入失败: " + e.Message);
        }
    }

    private static void AddSurnameEntry(ClanWindow window)
    {
        Clan clan = SelectedMetas.selected_clan;
        if (!HeavenlyPenModal.CanEditClan(clan)) return;
        MethodInfo method = ResolveShowStatRow();
        if (method == null) return;
        KeyValueField row = AddRow(window, method, HeavenlyPenModal.ClanLabel,
            UiKit.Localize("cn_settings_open", "打开"), "iconClan");
        if (row == null) return;
        row.transform.SetAsFirstSibling();
        UiStatAction.Bind(row, () =>
        {
            if (window != null && SelectedMetas.selected_clan == clan)
                HeavenlyPenModal.OpenClan(window.transform, clan);
        });
    }

    /// <summary>
    /// 统计页直接展示宗支身份与始祖宗；点身份仍可打开宗族树。
    /// 原版每次刷新都会回收统计行，必须随当前选中氏族重新填写。
    /// </summary>
    private static void AddBranchInformation(ClanWindow pWindow)
    {
        Clan clan = SelectedMetas.selected_clan;
        if (pWindow == null || clan?.data == null) return;

        MethodInfo method = ResolveShowStatRow();
        if (method == null) return;

        ClanOriginService.Origin origin = ClanOriginService.Resolve(clan.getID());
        KeyValueField identity = AddRow(pWindow, method,
            UiKit.Localize("cn_clan_branch_status", "宗支身份"),
            origin.IsBranch ? UiKit.Localize("cn_clan_tree_branch", "小宗")
                : UiKit.Localize("cn_clan_tree_root", "大宗"), "iconClanList");
        if (identity != null)
        {
            identity.name = "cn_clan_branch_status";
            identity.transform.SetSiblingIndex(0);
            identity.on_click_value = delegate { ClanHistoryTab.OpenClanTreeWindow(pWindow); };
        }

        string rootName = origin.Complete ? origin.RootName
            : UiKit.Localize("cn_clan_index_unrecorded", "未载");
        if (origin.Complete && origin.RootEnded)
            rootName += "（" + UiKit.Localize("cn_clan_tree_ended", "已灭") + "）";
        KeyValueField root = AddRow(pWindow, method,
            UiKit.Localize("cn_clan_origin_root", "始祖宗"), rootName, "iconClan");
        if (root != null)
        {
            root.name = "cn_clan_origin_root";
            root.transform.SetSiblingIndex(1);
        }
    }

    private static KeyValueField AddRow(ClanWindow pWindow, MethodInfo pMethod, string pLabel,
        string pValue, string pIcon)
    {
        return pMethod.Invoke(pWindow, new object[]
        {
            pLabel, pValue, UiPalette.GoldHex, MetaType.None, -1L, false, pIcon,
            null, null, false
        }) as KeyValueField;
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
