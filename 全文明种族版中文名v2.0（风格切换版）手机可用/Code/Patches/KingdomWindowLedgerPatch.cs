using System;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.ui;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 王国窗口的「传承」页入口。
///
/// 挂两个点，因为王国窗口的布局和氏族窗口不同：
///   - <c>KingdomWindow.showStatsRows</c>：统计行容器启用时触发，顺手加一行文字入口；
///   - <c>StatsWindow.OnEnable</c>：窗口一打开就触发，用来注入左侧页签。
/// 统计行那条路在"卡片式"王国布局里可能没有容器可加，所以页签才是主入口，且用 OnEnable 兜住。
///
/// 页签注入的每个失败分支都写 Debug.Log，因为这个功能失败时屏幕上什么都没有，
/// 只能靠 Player.log 里的 [CN_Lineage] 行定位断在哪一步。
/// </summary>
public class KingdomWindowLedgerPatch : IPatch
{
    private static MethodInfo _show_stat_row;
    private static bool _logged_row;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(KingdomWindowLedgerPatch));

        MethodInfo show_rows = AccessTools.Method(typeof(KingdomWindow), "showStatsRows");
        if (show_rows != null)
        {
            harmony.Patch(show_rows, postfix: new HarmonyMethod(GetType(), nameof(on_show_stats_rows)));
        }
        else
        {
            Debug.LogWarning("[CN_Lineage] 找不到 KingdomWindow.showStatsRows，统计行入口不可用");
        }

        MethodInfo on_enable = AccessTools.Method(typeof(StatsWindow), "OnEnable");
        if (on_enable != null)
        {
            harmony.Patch(on_enable, postfix: new HarmonyMethod(GetType(), nameof(on_stats_enable)));
            Debug.Log("[CN_Lineage] 已挂接 StatsWindow.OnEnable，用于注入王国传承页签");
        }
        else
        {
            Debug.LogWarning("[CN_Lineage] 找不到 StatsWindow.OnEnable，王国传承页签不会出现");
        }
    }

    private static void on_stats_enable(StatsWindow __instance)
    {
        KingdomWindow kingdom_window = __instance as KingdomWindow;
        if (kingdom_window == null) return;

        try
        {
            KingdomLineageTab.Ensure(kingdom_window);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 注入王国传承页签失败：" + e);
        }
    }

    private static void on_show_stats_rows(KingdomWindow __instance)
    {
        try
        {
            KingdomLineageTab.Ensure(__instance);
            AddEntry(__instance);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 传承入口注入失败：" + e);
        }
    }

    /// <summary>
    /// 统计行入口：卡片式布局里可能看不到，作为补充。加不上不影响页签。
    /// </summary>
    private static void AddEntry(KingdomWindow pWindow)
    {
        if (pWindow == null) return;

        MethodInfo method = ResolveShowStatRow();
        if (method == null) return;

        AddEraRow(pWindow, method);

        object[] args =
        {
            "传承纪略",             // pLocalize = false，直接当文字用
            "查看",
            "#E8C87A",
            MetaType.None,
            -1L,
            false,
            "iconClock",
            null,
            null,
            false
        };

        KeyValueField row = method.Invoke(pWindow, args) as KeyValueField;
        if (row == null) return;

        row.transform.SetSiblingIndex(0);
        row.on_click_value = delegate { KingdomLineageTab.Activate(); };

        if (!_logged_row)
        {
            _logged_row = true;
            Debug.Log("[CN_Lineage] 统计行入口已加上");
        }
    }

    /// <summary>
    /// 「年号」行（Q26）：插在「传承纪略」与「创立于」之间。只显示当今国王的年号。
    /// 没有年号（新王未即位记录 / 旧档 / 无氏族）就写「—」，整行不吞（Q28）。
    /// </summary>
    private static void AddEraRow(KingdomWindow pWindow, MethodInfo pShowStatRow)
    {
        Kingdom kingdom = SelectedMetas.selected_kingdom;
        if (kingdom == null || kingdom.data == null) return;

        string era = LineageReport.CurrentEra(kingdom);
        if (string.IsNullOrEmpty(era)) era = "—";

        object[] args =
        {
            "年号",
            era,
            "#E8C87A",
            MetaType.None,
            -1L,
            false,
            "iconClock",
            null,
            null,
            false
        };

        KeyValueField row = pShowStatRow.Invoke(pWindow, args) as KeyValueField;
        if (row == null) return;

        row.transform.SetSiblingIndex(1);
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
