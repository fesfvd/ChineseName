using System;
using System.Globalization;
using System.Reflection;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

public sealed class LocalAreaLoyaltyPatch : IPatch
{
    private const string LoyaltyKey = "cn_city_base_loyalty";
    private const string ProgressKey = "cn_city_integration_progress";
    private static bool _initialized;
    private static MethodInfo _showStat;
    private static MethodInfo _updateStats;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(LocalAreaLoyaltyPatch));
        harmony.Patch(AccessTools.Method(typeof(LoyaltyCalculator), nameof(LoyaltyCalculator.calculate)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterCalculate)));
        harmony.Patch(AccessTools.Method(typeof(TooltipLibrary), "showLoyalty"),
            postfix: new HarmonyMethod(GetType(), nameof(AfterLoyaltyTooltip)));
        harmony.Patch(AccessTools.Method(typeof(CityListElement), "show", new[] { typeof(City) }),
            postfix: new HarmonyMethod(GetType(), nameof(AfterCityListed)));
        harmony.Patch(AccessTools.Method(typeof(CountUpOnClick), "countAnimation"),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeCountAnimation)));
        harmony.Patch(AccessTools.Method(typeof(CityWindow), "showStatsRows"),
            postfix: new HarmonyMethod(GetType(), nameof(AfterCityStats)));
        _initialized = true;
    }

    private static void AfterCalculate(City __0, ref int __result)
    {
        var reading = LocalOfficeLoyaltyService.EvaluateCity(__0, __result);
        if (reading == null) return;
        __result = reading.Total;
        LoyaltyCalculator.total = __result;
    }

    private static LocalLoyaltyAlert ReadAlert(City city, LocalOfficeLoyaltyService.CityReading reading,
        out LocalRevoltReadiness readiness)
    {
        readiness = LocalAreaLoyaltyService.Readiness(LocalOfficeCandidateService.Capture(city), reading.Governor, reading.Officer);
        return LocalAreaLoyaltyCore.Alert(reading.Total, readiness, reading.Governor, reading.Officer);
    }

    internal static Color AlertColor(LocalLoyaltyAlert alert) => alert switch
    {
        LocalLoyaltyAlert.CanRise or LocalLoyaltyAlert.Disloyal => UiPalette.Negative,
        LocalLoyaltyAlert.Opposition => UiPalette.Gold,
        LocalLoyaltyAlert.Unknown => UiPalette.Muted,
        _ => UiPalette.Positive
    };

    private static bool BeforeCountAnimation(CountUpOnClick __instance) =>
        __instance.enabled || __instance.GetComponent<CityLoyaltyElement>() == null;

    private static void AfterCityListed(City __0, CountUpOnClick ____loyalty)
    {
        if (____loyalty == null || __0 == null || __0.isNeutral()) return;
        var reading = LocalOfficeLoyaltyService.LastReading(__0);
        if (reading == null) return;
        var alert = ReadAlert(__0, reading, out _);
        if (alert == LocalLoyaltyAlert.None) return;
        var value = ____loyalty.getText();
        ____loyalty.enabled = false;
        value.color = AlertColor(alert);
        value.text = AlertText(alert);
    }

    internal static string AlertText(LocalLoyaltyAlert alert) => alert switch
    {
        LocalLoyaltyAlert.CanRise => UiKit.Localize("cn_loyalty_risk", "可叛"),
        LocalLoyaltyAlert.Disloyal => UiKit.Localize("cn_loyalty_disloyal", "离心"),
        LocalLoyaltyAlert.Opposition => UiKit.Localize("cn_loyalty_against", "反对"),
        LocalLoyaltyAlert.Unknown => UiKit.Localize("cn_city_revolt_unknown", "待查"),
        _ => null
    };

    private static void AfterLoyaltyTooltip(Tooltip __0, TooltipData __2)
    {
        City city = __2.city;
        if (city == null || !city.hasKingdom() || city.isNeutral()) return;
        var reading = LocalOfficeLoyaltyService.LastReading(city);
        if (reading == null) return;
        var alert = ReadAlert(city, reading, out var readiness);
        string summary = alert switch
        {
            LocalLoyaltyAlert.CanRise => FormatReadiness(readiness),
            LocalLoyaltyAlert.Disloyal => UiKit.Localize("cn_loyalty_local_unrest", "地方离心"),
            LocalLoyaltyAlert.Opposition => UiKit.Localize("cn_loyalty_opposed_held", "主官反对，暂难起事"),
            LocalLoyaltyAlert.Unknown => UiKit.Localize("cn_loyalty_incomplete", "主官忠心待查"),
            _ => UiKit.Localize("cn_loyalty_no_rising", "暂无主官可起事")
        };
        string color = "#" + ColorUtility.ToHtmlStringRGB(AlertColor(alert));
        __0.name.text = Toolbox.coloredText(summary, color, false);
        __0.stats_values.text = Toolbox.coloredText(reading.Total.ToString(CultureInfo.InvariantCulture), color, false)
            + "\n" + FormatProgress(city) + "\n------------\n";
        __0.stats_description.text = UiKit.Localize(LoyaltyKey, "城市忠诚") + "\n"
            + UiKit.Localize(ProgressKey, "归化") + "\n------------\n";
        AddLine(__0, UiKit.Localize("cn_court_capacity", "治城超额"), reading.Capacity);
        AddLine(__0, UiKit.Localize("cn_court_regional", "地方小计"), reading.Regional);
        AddOfficeLine(__0, PersonIdentityService.ReadGovernorTitle(city), reading.Governor);
        Actor officer = MilitaryOfficerService.Current(city);
        string title = reading.Combined ? UiKit.Localize("cn_loyalty_combined", "守尉兼任") :
            UiKit.Localize(MilitaryOfficerTitle.LocaleKey(officer), MilitaryOfficerTitle.Fallback(officer));
        AddOfficeLine(__0, title, reading.Officer, reading.Combined);
    }

    private static string FormatProgress(City city) => LocalIdentityService.ProgressPercent(city) is int progress
        ? progress.ToString(CultureInfo.InvariantCulture) + "%"
        : UiKit.Localize("cn_city_revolt_unknown", "待查");

    internal static string StanceText(LocalOfficeLoyaltyBreakdown? loyalty) =>
        loyalty?.Stance switch
        {
            LocalOfficeStance.Opposition => UiKit.Localize("cn_loyalty_against", "反对"),
            LocalOfficeStance.Court => UiKit.Localize("cn_loyalty_for", "护朝"),
            LocalOfficeStance.Compare => UiKit.Localize("cn_loyalty_compare", "择主"),
            LocalOfficeStance.Unknown => UiKit.Localize("cn_army_loyalty_unknown", "缺证"),
            _ => UiKit.Localize("cn_military_officer_vacant", "暂缺")
        };
    private static void AddOfficeLine(Tooltip tooltip, string title, LocalOfficeLoyaltyBreakdown? loyalty, bool combined = false)
    {
        string stance = StanceText(loyalty);
        int? points = combined && loyalty?.Total != null ? 0 : LocalAreaLoyaltyCore.Contribution(loyalty);
        string label = title + " " + stance;
        if (loyalty?.Total is int total) label += " " + total.ToString(CultureInfo.InvariantCulture);
        AddLine(tooltip, label, points);
    }

    private static void AddLine(Tooltip tooltip, string label, int? points)
    {
        string value = points?.ToString(CultureInfo.InvariantCulture) ?? "—";
        if (points < 0) value = Toolbox.coloredText(value, UiPalette.NegativeHex, false);
        tooltip.stats_description.text += label + "\n";
        tooltip.stats_values.text += value + "\n";
    }

    private static void AfterCityStats(CityWindow __instance)
    {
        try
        {
            City city = __instance.getMetaObject();
            if (city == null) return;
            AddRow(__instance, city, LoyaltyKey);
            AddRow(__instance, city, ProgressKey);
            AddRow(__instance, city, "cn_city_revolt_readiness");
        }
        catch (Exception error) { ModClass.LogWarning("城市忠诚与起事态势显示失败：" + error.Message); }
    }

    private static void AddRow(CityWindow window, City city, string key)
    {
        _showStat ??= AccessTools.Method(typeof(StatsWindow), "showStatRow", new[]
        {
            typeof(string), typeof(object), typeof(MetaType), typeof(long),
            typeof(string), typeof(string), typeof(TooltipDataGetter)
        });
        if (_showStat == null) throw new MissingMethodException("StatsWindow.showStatRow");
        KeyValueField row = _showStat.Invoke(window, new object[]
        {
            key, string.Empty, MetaType.None, -1L, null, null, null
        }) as KeyValueField;
        if (row == null) return;
        LocalAreaLoyaltyStat stat = row.GetComponent<LocalAreaLoyaltyStat>();
        if (stat == null) stat = row.gameObject.AddComponent<LocalAreaLoyaltyStat>();
        stat.Bind(window, city, row, key);
    }

    private sealed class LocalAreaLoyaltyStat : MonoBehaviour
    {
        private City _city;
        private CityWindow _window;
        private KeyValueField _row;
        private string _key;
        private bool _combinedOffice;
        private float _nextRefresh;

        internal void Bind(CityWindow window, City city, KeyValueField row, string key)
        {
            _window = window;
            _city = city;
            _row = row;
            _key = key;
            Refresh(rebuild: false);
        }

        private void LateUpdate()
        {
            if (_city == null || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.5f;
            Refresh(rebuild: true);
        }

        private void Refresh(bool rebuild)
        {
            if (_city == null || _row == null) return;
            if (_key == LoyaltyKey)
            {
                _row.value.text = _city.getLoyalty(false).ToString(CultureInfo.InvariantCulture);
                return;
            }
            if (_key == ProgressKey)
            {
                _row.value.text = FormatProgress(_city);
                return;
            }
            LocalRevoltReadiness readiness = LocalAreaLoyaltyService.ReadReadiness(_city, out bool combinedOffice);
            bool officeChanged = _combinedOffice != combinedOffice;
            _combinedOffice = combinedOffice;
            if (rebuild && officeChanged && _window != null && _window.getMetaObject() == _city)
            {
                _updateStats ??= AccessTools.Method(typeof(StatsWindow), "updateStatsRows", Type.EmptyTypes);
                if (_updateStats != null)
                {
                    _updateStats.Invoke(_window, null);
                    return;
                }
            }
            _row.value.text = FormatReadiness(readiness);
        }

        private void OnDisable()
        {
            _window = null;
            _city = null;
        }
    }

    internal static string FormatReadiness(LocalRevoltReadiness readiness) => readiness switch
    {
        LocalRevoltReadiness.Governor => UiKit.Localize("cn_city_revolt_governor", "太守可起事"),
        LocalRevoltReadiness.MilitaryOfficer => UiKit.Localize("cn_city_revolt_officer", "都尉可起事"),
        LocalRevoltReadiness.Both => UiKit.Localize("cn_city_revolt_both", "守尉皆可起事"),
        LocalRevoltReadiness.CombinedOffice => UiKit.Localize("cn_city_revolt_combined", "兼任主官可起事"),
        LocalRevoltReadiness.Unknown => UiKit.Localize("cn_city_revolt_unknown", "待查"),
        _ => UiKit.Localize("cn_city_revolt_no_eligible", "暂无合资格主官")
    };
}
