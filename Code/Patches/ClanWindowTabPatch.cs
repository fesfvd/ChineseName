using System;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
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
        UiStatAction.Bind(row, () =>
        {
            if (window != null && SelectedMetas.selected_clan == clan)
                HeavenlyPenModal.OpenClan(window.transform, clan);
        });
    }

    /// <summary>
    /// 在族徽与人口细项之间展示本支身份；各行直达对应的族史或宗支页面。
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
        int nextIndex = 0;
        if (identity != null)
        {
            identity.name = "cn_clan_branch_status";
            identity.transform.SetSiblingIndex(nextIndex++);
            identity.on_click_value = delegate { ClanHistoryTab.OpenBranchTab(pWindow); };
        }

        Actor chief = clan.getChief();
        if (chief != null && chief.isAlive())
        {
            KeyValueField chiefRow = AddRow(pWindow, method,
                UiKit.Localize("cn_clan_current_chief", "当代宗子"), chief.getName(), "iconClan");
            if (chiefRow != null)
            {
                chiefRow.name = "cn_clan_current_chief";
                chiefRow.transform.SetSiblingIndex(nextIndex++);
                chiefRow.on_click_value = delegate { ClanHistoryTab.OpenActor(chief.getID()); };
            }
        }

        ClanRecord record = LineageLedger.FindClan(clan.getID());
        KeyValueField tier = AddRow(pWindow, method, UiKit.Localize("cn_local_current_tier", "门第"),
            ClanLocalityPanel.Tier(ClanRenownCore.Tier(clan.data.renown)), "iconClanList");
        if (tier != null)
        {
            tier.name = "cn_clan_current_tier";
            tier.transform.SetSiblingIndex(nextIndex++);
            UiStatAction.Bind(tier, () => ClanChronicleTab.Open(pWindow, ClanChronicleTab.Focus.Tier));
        }

        KeyValueField renown = AddRow(pWindow, method, UiKit.Localize("cn_clan_renown", "声望"),
            clan.data.renown.ToString("0"), "iconClan");
        if (renown != null)
        {
            renown.name = "cn_clan_renown";
            renown.transform.SetSiblingIndex(nextIndex++);
            UiStatAction.Bind(renown, () => ClanChronicleTab.Open(pWindow, ClanChronicleTab.Focus.Tier));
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
            root.transform.SetSiblingIndex(nextIndex++);
            UiStatAction.Bind(root, () => ClanHistoryTab.OpenBranchTab(pWindow));
        }
        string standing = ClanResidenceService.Standing(record);
        KeyValueField locality = AddRow(pWindow, method, UiKit.Localize("cn_local_standing", "郡望"),
            standing.Length == 0 ? UiKit.Localize("cn_local_unformed", "尚未成望") : standing, "iconClanList");
        if (locality != null)
        {
            locality.transform.SetSiblingIndex(nextIndex++);
            UiStatAction.Bind(locality, () => ClanChronicleTab.Open(pWindow, ClanChronicleTab.Focus.Locality));
        }
        KeyValueField ethos = AddRow(pWindow, method, ClanEthosUi.LabelText(), ClanEthosUi.Name(record == null ? string.Empty : record.ethos), "iconClan");
        if (ethos != null)
        {
            ethos.name = "cn_clan_ethos_summary";
            ethos.transform.SetSiblingIndex(nextIndex++);
            UiStatAction.Bind(ethos, () => ClanChronicleTab.Open(pWindow, ClanChronicleTab.Focus.Ethos));
        }

        KeyValueField offices = AddRow(pWindow, method, UiKit.Localize("cn_clan_current_officeholders", "在任族人"),
            UiKit.Localize("cn_settings_open", "打开"), "iconClan");
        if (offices != null)
        {
            offices.name = "cn_clan_current_officeholders";
            offices.transform.SetSiblingIndex(nextIndex++);
            UiStatAction.Bind(offices, () => ClanHistoryTab.OpenOfficers(pWindow));
        }
        if (CareerHistoryText29.ShowPeerages)
        {
            var current = LineageLedger.CurrentClanPeerages29(clan.getID());
            string label = UiKit.Localize("cn_clan_peerages", "家族爵位");
            if (current.Count > 1) label += " · " + current.Count;
            string value = current.Count == 0 ? UiKit.Localize("cn_clan_no_current_peerage", "暂无现爵")
                : ClanPeerageDetails.Holder(current[0]);
            KeyValueField peerages = AddRow(pWindow, method, label, value, "iconClanList");
            if (peerages != null)
            {
                peerages.name = "cn_clan_peerages";
                peerages.transform.SetSiblingIndex(nextIndex);
                if (current.Count > 0)
                    peerages.setMetaForTooltip(MetaType.None, -1L, "tip", () => new TooltipData
                    {
                        tip_name = label,
                        tip_description = string.Join("\n", current.ConvertAll(ClanPeerageDetails.Holder))
                    });
                UiStatAction.Bind(peerages, () => ClanHistoryTab.OpenPeerages(pWindow));
            }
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
