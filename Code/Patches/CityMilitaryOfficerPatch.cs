using System;
using System.Reflection;
using Chinese_Name.lineage;
using Chinese_Name.ui;
using Chinese_Name.ui.kit;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>城市守尉查询与忠心统计，复用原版城市详情行。</summary>
public sealed class CityMilitaryOfficerPatch : IPatch
{
    private static bool _initialized;
    private static MethodInfo _showStat;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(CityMilitaryOfficerPatch));
        harmony.Patch(AccessTools.Method(typeof(CityWindow), "showStatsRows"),
            postfix: new HarmonyMethod(GetType(), nameof(after_city_stats)));
        _initialized = true;
    }

    private static void after_city_stats(CityWindow __instance)
    {
        try
        {
            City city = __instance.getMetaObject();
            if (city == null) return;
            ClanLocalityPanel.EnsureCityTab(__instance);
            ArmyHistoryWindowView.AddGovernorLoyaltyStat(__instance, city);
            Actor actor = MilitaryOfficerService.Current(city);
            string value = actor != null ? actor.getName() : LocalizedTextManager.getText(
                city.army == null ? "cn_military_officer_no_army" : "cn_military_officer_vacant", null, false);
            if (_showStat == null)
                _showStat = AccessTools.Method(typeof(StatsWindow), "showStatRow", new[]
                {
                    typeof(string), typeof(object), typeof(string), typeof(MetaType), typeof(long),
                    typeof(bool), typeof(string), typeof(string), typeof(TooltipDataGetter), typeof(bool)
                });
            if (_showStat == null) throw new MissingMethodException("StatsWindow.showStatRow");
            // 与太守统计行同一元类型：原生人物 tooltip 与点击，不直接调 internal API。
            KeyValueField row = (KeyValueField)_showStat.Invoke(__instance, new object[]
            {
                MilitaryOfficerTitle.LocaleKey(actor), value, null, actor != null ? MetaType.Unit : MetaType.None,
                actor != null ? actor.data.id : -1L, false, "actor_traits/iconStrategist", null, null, true
            });
            CityMilitaryOfficerStat.Bind(row, city);
            LocalOfficeSnapshot offices = LocalOfficeCandidateService.Capture(city);
            if (offices.MilitaryOfficer == null || offices.DistinctMilitaryOfficer != null)
                ArmyHistoryWindowView.AddOfficerLoyaltyStat(__instance, city.army, city);
        }
        catch (Exception e) { ModClass.LogWarning("城市都尉统计行失败：" + e.Message); }
    }
}
