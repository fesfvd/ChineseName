using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.ui;
using Chinese_Name.ui.kit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name;

/// <summary>
/// 王国窗口的「传承」页入口。
///
/// 挂两个点，因为王国窗口的布局和氏族窗口不同：
///   - <c>KingdomWindow.showStatsRows</c>：统计行容器启用时触发，加入传承及史书礼制入口；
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
            Debug.Log("[CN_Lineage] 已挂接 StatsWindow.OnEnable，用于注入王国传承与朝堂页签");
        }
        else
        {
            Debug.LogWarning("[CN_Lineage] 找不到 StatsWindow.OnEnable，王国传承与朝堂页签无法随窗口注入");
        }
    }

    private static void on_stats_enable(StatsWindow __instance)
    {
        KingdomWindow kingdom_window = __instance as KingdomWindow;
        if (kingdom_window == null) return;

        try
        {
            // 旧档/模组安装前已存在的国家：打开国家页时补一次被动观测（不伪造建国）。
            Kingdom selected = SelectedMetas.selected_kingdom;
            if (selected != null && selected.data != null)
                LineageLedger.ObserveCountry(selected.getID(), selected.name);

            EnsureTabs(kingdom_window);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 注入王国页签失败：" + e);
        }
    }

    private static void on_show_stats_rows(KingdomWindow __instance)
    {
        try
        {
            EnsureTabs(__instance);
            AddEntry(__instance);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 王国窗口入口注入失败：" + e);
        }
    }

    private static void EnsureTabs(KingdomWindow window)
    {
        KingdomLineageTab.Ensure(window);
        KingdomCourtTab.Ensure(window);
    }

    /// <summary>
    /// 统计行入口：卡片式布局里可能看不到，作为补充。加不上不影响页签。
    /// </summary>
    private static void AddEntry(KingdomWindow pWindow)
    {
        if (pWindow == null) return;

        MethodInfo method = ResolveShowStatRow();
        if (method == null) return;

        object[] args =
        {
            "传承纪略",             // pLocalize = false，直接当文字用
            "查看",
            UiPalette.GoldHex,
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

        int custom_rows = AddDecreeEntries(pWindow, method);
        row.transform.SetSiblingIndex(custom_rows++);
        row.on_click_value = delegate { KingdomLineageTab.Activate(); };

        custom_rows += AddWindowEntry(pWindow, method, custom_rows,
            "cn_kingdom_lineage_chronicle", "本纪", "iconClock",
            delegate(Kingdom selected, Transform anchor) { ChronicleWindow.Open(selected, anchor); });
        custom_rows += AddWindowEntry(pWindow, method, custom_rows,
            "cn_kingdom_lineage_country", "国史", "iconKingdomList",
            delegate(Kingdom selected, Transform anchor) { CountryHistoryWindow.Open(selected.getID(), anchor); });
        custom_rows += AddWindowEntry(pWindow, method, custom_rows,
            "cn_temple_title", "太庙", "iconClanList",
            delegate(Kingdom selected, Transform anchor) { TempleHallWindow.Open(selected.getID(), anchor); });
        custom_rows += AddWindowEntry(pWindow, method, custom_rows,
            "cn_lingyan_title", "凌烟阁", "iconKings",
            delegate(Kingdom selected, Transform anchor) { LingyanGalleryWindow.Open(selected.getID(), anchor); });
        if (AddEraRow(pWindow, method, custom_rows)) custom_rows++;
        if (AddStatusRow(pWindow, method, custom_rows)) custom_rows++;

        // 斑马纹（Q27）：先排好连续的自定义行，再从下面的原版行倒推深浅，
        // 兼容有无王位状态行的两种行数，不复制原版色号。
        MatchStripes(pWindow, custom_rows);

        if (!_logged_row)
        {
            _logged_row = true;
            Debug.Log("[CN_Lineage] 统计行入口已加上");
        }
    }

    private static int AddDecreeEntries(KingdomWindow window, MethodInfo showStatRow)
    {
        Kingdom kingdom = SelectedMetas.selected_kingdom;
        if (!HeavenlyPenModal.Available || kingdom?.data == null) return 0;

        int count = 0;
        long id = kingdom.getID();
        if (LineageLedger.TryGetCountry(id, out CountryRecord country) &&
            country.Current() is DynastyRecord dynasty && HeavenlyPenModal.CanEditRealm(id, dynasty.index))
        {
            int index = dynasty.index;
            count += AddAction(HeavenlyPenModal.RealmLabel, "iconKingdomList",
                () => HeavenlyPenModal.OpenRealm(window.transform, id, index));
        }
        if (HeavenlyPenModal.CanEditHeir(kingdom))
            count += AddAction(HeavenlyPenModal.HeirLabel, "iconKings",
                () => HeavenlyPenModal.OpenHeir(window.transform, kingdom));
        return count;

        int AddAction(string title, string icon, Action open)
        {
            KeyValueField row = showStatRow.Invoke(window, new object[]
            {
                title, UiKit.Localize("cn_settings_open", "打开"), UiPalette.GoldHex,
                MetaType.None, -1L, false, icon, null, null, false
            }) as KeyValueField;
            if (row == null) return 0;
            row.transform.SetSiblingIndex(count);
            UiStatAction.Bind(row, () =>
            {
                if (window != null && SelectedMetas.selected_kingdom == kingdom) open();
            });
            return 1;
        }
    }

    /// <summary>沿用原版行池、图标和数值按钮；每次点击都重取当前国家。</summary>
    private static int AddWindowEntry(KingdomWindow pWindow, MethodInfo pShowStatRow, int pSiblingIndex,
        string pTitleKey, string pTitleFallback, string pIcon, Action<Kingdom, Transform> pOpen)
    {
        object[] args =
        {
            UiKit.Localize(pTitleKey, pTitleFallback),
            "查看",
            UiPalette.GoldHex,
            MetaType.None,
            -1L,
            false,
            pIcon,
            null,
            null,
            false
        };

        KeyValueField row = pShowStatRow.Invoke(pWindow, args) as KeyValueField;
        if (row == null) return 0;

        row.transform.SetSiblingIndex(pSiblingIndex);
        row.on_click_value = delegate
        {
            Kingdom selected = SelectedMetas.selected_kingdom;
            if (selected == null || selected.data == null || pWindow == null) return;
            pOpen(selected, pWindow.transform);
        };
        return 1;
    }

    /// <summary>
    /// 「年号」行（Q26）：插在快捷入口与原版统计之间。只显示当今国王的年号。
    /// 没有年号（新王未即位记录 / 旧档 / 无氏族）就写「—」，整行不吞（Q28）。
    /// </summary>
    private static bool AddEraRow(KingdomWindow pWindow, MethodInfo pShowStatRow, int pSiblingIndex)
    {
        Kingdom kingdom = SelectedMetas.selected_kingdom;
        if (kingdom == null || kingdom.data == null) return false;

        string era = LineageReport.CurrentEraText(kingdom);
        if (string.IsNullOrEmpty(era)) era = "—";

        object[] args =
        {
            "年号",
            era,
            UiPalette.GoldHex,
            MetaType.None,
            -1L,
            false,
            "iconClock",
            null,
            null,
            false
        };

        KeyValueField row = pShowStatRow.Invoke(pWindow, args) as KeyValueField;
        if (row == null) return false;

        row.transform.SetSiblingIndex(pSiblingIndex);
        return true;
    }

    /// <summary>
    /// 王位状态行（P6）：空位 / 幼主辅政。没有异常状态就不加行，不占版面。
    /// </summary>
    private static bool AddStatusRow(KingdomWindow pWindow, MethodInfo pShowStatRow, int pSiblingIndex)
    {
        Kingdom kingdom = SelectedMetas.selected_kingdom;
        if (kingdom == null || kingdom.data == null) return false;

        string value = string.Empty;
        if (!kingdom.hasKing())
        {
            value = "空悬 · 待续";
        }
        else
        {
            // 辅政记录是即位那一刻的快照，不是现况：王已长成、或辅政人已不在，这行就过时了。
            // 2026-11-15 实机：四十九岁的国王仍挂着「幼主在位，母后辅政」。按现任国王现算，
            // 不采信持久化的旧值（键留着不动，下一次即位时 ApplyRegentRecord 会重写）。
            Actor king = kingdom.king;
            if (king != null && !king.isAdult())
            {
                kingdom.data.get(DataS.regent_reason, out string reason, string.Empty);
                value = reason ?? string.Empty;
                kingdom.data.get(DataS.regent_id, out long regentId, -1L);
                if (regentId > 0L && !IsAliveRegent(regentId)) value = "幼主在位";
            }
        }

        if (string.IsNullOrEmpty(value)) return false;

        object[] args =
        {
            "王位",
            value,
            UiPalette.GoldHex,
            MetaType.None,
            -1L,
            false,
            "iconKings",
            null,
            null,
            false
        };

        KeyValueField row = pShowStatRow.Invoke(pWindow, args) as KeyValueField;
        if (row == null) return false;

        row.transform.SetSiblingIndex(pSiblingIndex);
        return true;
    }

    /// <summary>辅政人此刻是否还在册且活着。查不到就当他已不在，退成「幼主在位」。</summary>
    private static bool IsAliveRegent(long pActorId)
    {
        if (World.world == null || World.world.units == null) return false;
        Actor actor = World.world.units.get(pActorId);
        return actor != null && actor.data != null && actor.isAlive() && !actor.isRekt();
    }

    /// <summary>
    /// 让我们插在前面的 customRows 行与下面的原版行深浅交替（Q27）。
    /// 取第一、第二行原版行（索引 customRows、customRows+1）的原色当基准。
    /// row 根上没有 Image 的版本（纯文字行）直接跳过，不猜颜色。
    /// </summary>
    private static void MatchStripes(KingdomWindow pWindow, int pCustomRows)
    {
        KeyValueField[] found = pWindow.GetComponentsInChildren<KeyValueField>(true);
        if (found == null || found.Length <= pCustomRows + 1) return;

        Transform parent = null;
        List<KeyValueField> rows = new List<KeyValueField>(found.Length);
        foreach (KeyValueField row in found)
        {
            if (row == null || row.transform.parent == null) continue;
            if (parent == null) parent = row.transform.parent;
            if (row.transform.parent != parent) continue;
            rows.Add(row);
        }

        if (rows.Count <= pCustomRows + 1) return;

        rows.Sort(delegate (KeyValueField pLeft, KeyValueField pRight)
        {
            return pLeft.transform.GetSiblingIndex().CompareTo(pRight.transform.GetSiblingIndex());
        });

        Color first;
        Color second;
        if (!TryTint(rows[pCustomRows], out first) ||
            !TryTint(rows[pCustomRows + 1], out second)) return;
        if (first == second) return;

        // 从原版第一行往上倒推，保证 customRows 与它交界处的奇偶仍然交替。
        for (int i = 0; i < pCustomRows; i++)
        {
            Paint(rows[i], (pCustomRows - i) % 2 == 0 ? first : second);
        }
    }

    private static bool TryTint(KeyValueField pRow, out Color pColor)
    {
        pColor = Color.clear;
        Image image = pRow == null ? null : pRow.GetComponent<Image>();
        if (image == null) return false;
        pColor = image.color;
        return true;
    }

    private static void Paint(KeyValueField pRow, Color pColor)
    {
        Image image = pRow == null ? null : pRow.GetComponent<Image>();
        if (image != null) image.color = pColor;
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
