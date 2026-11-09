using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.debug;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 原版播报没有 kingdom 字段的那几类事件的源头钩子（P1）：
///   灾异（logDisaster）、宣战/总体战（startWar）、结盟/散盟（Alliance）、
///   城陷/易主（City.joinAnotherKingdom）、有名字的营建（addBuilding）。
///
/// 这些事实的 WorldLogMessage 只带名字或坐标，Observe 拿不到王国；
/// 这里在源头拿到 Kingdom 后直接记进本纪。每条钩子单独 try/catch，
/// 一个签名对不上不能拖垮其它钩子，也不能把异常穿回原版。
/// </summary>
public class ChronicleSourcePatch : IPatch
{
    private static bool _initialized;
    private static int _failedHooks;

    private static readonly HashSet<string> NotableBuildings = new HashSet<string>
    {
        "type_temple", "type_hall", "type_library", "type_market", "type_docks",
        "type_barracks", "type_watch_tower", "type_statue", "type_mine",
        "type_well", "type_windmill", "type_stockpile"
    };

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        _failedHooks = 0;

        Harmony harmony = new Harmony(nameof(ChronicleSourcePatch));

        if (!Patch(harmony, typeof(WorldLog), "logDisaster",
            new[] { typeof(DisasterAsset), typeof(WorldTile), typeof(string), typeof(City), typeof(Actor) },
            postfix: nameof(after_disaster))) _failedHooks++;

        if (!Patch(harmony, typeof(DiplomacyManager), "startWar",
            new[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset), typeof(bool) },
            postfix: nameof(after_start_war))) _failedHooks++;

        if (!Patch(harmony, typeof(AllianceManager), "newAlliance",
            new[] { typeof(Kingdom), typeof(Kingdom) },
            postfix: nameof(after_new_alliance))) _failedHooks++;

        if (!Patch(harmony, typeof(Alliance), "leave",
            new[] { typeof(Kingdom), typeof(bool) },
            prefix: nameof(before_alliance_leave))) _failedHooks++;

        if (!Patch(harmony, typeof(AllianceManager), "dissolveAlliance",
            new[] { typeof(Alliance) },
            prefix: nameof(before_dissolve_alliance))) _failedHooks++;

        if (!Patch(harmony, typeof(City), "joinAnotherKingdom",
            new[] { typeof(Kingdom), typeof(bool), typeof(bool) },
            prefix: nameof(before_join_another_kingdom),
            postfix: nameof(after_join_another_kingdom))) _failedHooks++;

        if (!Patch(harmony, typeof(BuildingManager), "addBuilding",
            new[] { typeof(BuildingAsset), typeof(WorldTile), typeof(bool), typeof(bool), typeof(BuildPlacingType) },
            postfix: nameof(after_add_building))) _failedHooks++;

        string summary = "[CN_Chronicle] 事件源头钩子已挂接：灾异/宣战/同盟/城陷/营建";
        if (_failedHooks > 0) summary += "（" + _failedHooks + " 个失败，见日志）";
        Debug.Log(summary);
    }

    private static bool Patch(Harmony pHarmony, Type pType, string pName, Type[] pArgs,
                             string prefix = null, string postfix = null)
    {
        try
        {
            MethodInfo target = AccessTools.Method(pType, pName, pArgs);
            if (target == null)
            {
                Debug.LogWarning("[CN_Chronicle] 找不到钩子：" + pType.Name + "." + pName);
                return false;
            }

            pHarmony.Patch(target,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(ChronicleSourcePatch), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(ChronicleSourcePatch), postfix));
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 挂接 " + pType.Name + "." + pName + " 失败：" + e.Message);
            return false;
        }
    }

    // ── 灾异 ──────────────────────────────────────────────────────

    private static void after_disaster(DisasterAsset __0, WorldTile __1, City __3)
    {
        try
        {
            City city = __3;
            if (city == null && __1 != null) city = __1.zone_city;
            if (city == null) return;

            Kingdom kingdom = city.kingdom;
            if (!IsRealKingdom(kingdom)) return;

            string asset_id = __0 == null ? string.Empty : (__0.world_log ?? string.Empty);
            if (string.IsNullOrEmpty(asset_id)) return;
            string disaster = ChronicleFeed.DisasterName(asset_id);
            string text = ChronicleEvents.DisasterText(
                disaster + (string.IsNullOrEmpty(city.name) ? string.Empty : "于" + city.name), string.Empty);

            ChronicleEvents.Register(kingdom, Date.getCurrentYear(), ReignEvent.DISASTER, text);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 灾异入账失败：" + e.Message);
        }
    }

    // ── 宣战 / 总体战 ─────────────────────────────────────────────

    private static void after_start_war(Kingdom __0, Kingdom __1, WarTypeAsset __2, bool __3, War __result)
    {
        try
        {
            if (__result == null) return;

            // 逐战事实先落：pLog=false 的静默战争也要进国史（D107）。
            LineageLedger.RecordWarStart(__0, __1, __result);

            if (!__3) return;

            int year = Date.getCurrentYear();

            if (__result.isTotalWar())
            {
                if (IsRealKingdom(__0))
                {
                    ChronicleEvents.Register(__0, year, ReignEvent.WAR, ChronicleEvents.TotalWarText());

                    foreach (Kingdom defender in __result.getDefenders())
                    {
                        if (defender == null || defender == __0 || !IsRealKingdom(defender)) continue;
                        ChronicleEvents.Register(defender, year, ReignEvent.WAR,
                            ChronicleEvents.DefendText(__0.name));
                    }
                }
                return;
            }

            bool rebellion = __2 != null && __2.rebellion;

            if (IsRealKingdom(__0))
            {
                string text = ChronicleEvents.AttackText(__1 == null ? "邻国" : __1.name);
                ChronicleEvents.Register(__0, year, ReignEvent.WAR, text);
            }

            // 叛乱的守方失城由 joinAnotherKingdom 的 REVOLT 记录，这里不再另写「X叛」，
            // 否则同一场叛乱会在旧国本纪里出现两行。
            if (IsRealKingdom(__1) && !rebellion)
            {
                string text = ChronicleEvents.DefendText(__0 == null ? "邻国" : __0.name);
                ChronicleEvents.Register(__1, year, ReignEvent.WAR, text);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 宣战入账失败：" + e.Message);
        }
    }

    // ── 同盟 ──────────────────────────────────────────────────────

    private static void after_new_alliance(Kingdom __0, Kingdom __1, Alliance __result)
    {
        try
        {
            if (__result == null) return;
            int year = Date.getCurrentYear();

            if (IsRealKingdom(__0) && __1 != null)
                ChronicleEvents.Register(__0, year, ReignEvent.DIPLOMACY,
                    ChronicleEvents.AllianceText(__1.name));

            if (IsRealKingdom(__1) && __0 != null)
                ChronicleEvents.Register(__1, year, ReignEvent.DIPLOMACY,
                    ChronicleEvents.AllianceText(__0.name));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 结盟入账失败：" + e.Message);
        }
    }

    /// <summary>Leave 的 postfix 里离盟者已经从 hashset 移除了，所以在 prefix 记。</summary>
    private static void before_alliance_leave(Alliance __instance, Kingdom __0, bool __1)
    {
        try
        {
            if (__instance == null || __0 == null || !__1) return;
            if (!IsRealKingdom(__0)) return;

            // 离开后同盟散掉（原成员 <=2）时给离盟者记一笔；同盟仍存续（>2）也记离盟。
            if (__instance.kingdoms_hashset == null || __instance.kingdoms_hashset.Count <= 0) return;

            string name = string.IsNullOrEmpty(__instance.name) ? "其盟" : __instance.name;
            ChronicleEvents.Register(__0, Date.getCurrentYear(), ReignEvent.DIPLOMACY,
                ChronicleEvents.AllianceEndText(name));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 离盟入账失败：" + e.Message);
        }
    }

    private static void before_dissolve_alliance(Alliance pAlliance)
    {
        try
        {
            if (pAlliance == null || pAlliance.kingdoms_hashset == null) return;
            string name = string.IsNullOrEmpty(pAlliance.name) ? "其盟" : pAlliance.name;
            int year = Date.getCurrentYear();

            foreach (Kingdom kingdom in pAlliance.kingdoms_hashset)
            {
                if (!IsRealKingdom(kingdom)) continue;
                ChronicleEvents.Register(kingdom, year, ReignEvent.DIPLOMACY,
                    ChronicleEvents.AllianceEndText(name));
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 散盟入账失败：" + e.Message);
        }
    }

    // ── 城陷 / 易主 ───────────────────────────────────────────────

    private struct CityTransferState
    {
        public Kingdom oldKingdom;
    }

    private static void before_join_another_kingdom(City __instance, out CityTransferState __state)
    {
        __state = new CityTransferState
        {
            oldKingdom = __instance == null ? null : __instance.kingdom
        };
    }

    private static void after_join_another_kingdom(City __instance, Kingdom pNewSetKingdom,
        bool pCaptured, bool pRebellion, CityTransferState __state)
    {
        try
        {
            if (__instance == null) return;
            Kingdom oldKingdom = __state.oldKingdom;
            Kingdom newKingdom = pNewSetKingdom;

            if (!IsRealKingdom(oldKingdom) || !IsRealKingdom(newKingdom)) return;
            if (oldKingdom == newKingdom) return;
            if (!LineageLedger.WorldReady) return;

            int year = Date.getCurrentYear();
            string city = __instance.name;

            // 国家史的城池归属是结构事实，与编年播报分开记：叛乱也要记双侧转属。
            LineageLedger.RecordCountryCityTransfer(__instance.getID(), city,
                oldKingdom.getID(), oldKingdom.name, newKingdom.getID(), newKingdom.name,
                year, pRebellion ? "叛乱易主" : "城陷易主");

            if (pRebellion)
            {
                ChronicleEvents.Register(oldKingdom, year, ReignEvent.REVOLT,
                    ChronicleEvents.RevoltText(city + "叛", string.Empty));
                return;
            }

            ChronicleEvents.Register(oldKingdom, year, ReignEvent.TERRITORY,
                ChronicleEvents.CityLostText(city));
            ChronicleEvents.Register(newKingdom, year, ReignEvent.TERRITORY,
                ChronicleEvents.CityTakenText(city));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 城陷入账失败：" + e.Message);
        }
    }

    // ── 营建 ──────────────────────────────────────────────────────

    private static void after_add_building(BuildingAsset __0, WorldTile __1, bool __3,
        BuildPlacingType __4, Building __result)
    {
        try
        {
            if (__4 == BuildPlacingType.Load) return;
            if (__result == null) return;

            BuildingAsset asset = __0 ?? __result.asset;
            if (asset == null || !asset.city_building) return;
            if (!NotableBuildings.Contains(asset.type)) return;

            City city = __result.getCity();
            if (city == null && __1 != null) city = __1.zone_city;
            if (city == null) return;

            Kingdom kingdom = __result.kingdom ?? city.kingdom;
            if (!IsRealKingdom(kingdom)) return;

            string text = ChronicleEvents.BuildStructureText(
                ChronicleEvents.BuildingName(asset.type), city.name);
            ChronicleEvents.Register(kingdom, Date.getCurrentYear(), ReignEvent.BUILD, text);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 营建入账失败：" + e.Message);
        }
    }

    private static bool IsRealKingdom(Kingdom pKingdom)
    {
        if (pKingdom == null || pKingdom.data == null) return false;
        if (pKingdom.wild) return false;
        try { return pKingdom.isCiv(); }
        catch { return false; }
    }
}
