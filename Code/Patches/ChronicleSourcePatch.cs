using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;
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
    [ThreadStatic] private static (City city, Kingdom attacker) _capture;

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
            prefix: nameof(before_city_transfer),
            postfix: nameof(after_join_another_kingdom))) _failedHooks++;

        var capture = AccessTools.Method(typeof(City), "finishCapture", new[] { typeof(Kingdom) });
        if (capture != null)
            harmony.Patch(capture, prefix: new HarmonyMethod(typeof(ChronicleSourcePatch), nameof(before_finish_capture)),
                finalizer: new HarmonyMethod(typeof(ChronicleSourcePatch), nameof(after_finish_capture)));
        else _failedHooks++;

        if (!Patch(harmony, typeof(City), "makeOwnKingdom",
            new[] { typeof(Actor), typeof(bool), typeof(bool) },
            prefix: nameof(before_join_another_kingdom),
            postfix: nameof(after_make_own_kingdom))) _failedHooks++;

        if (!Patch(harmony, typeof(CityManager), "removeObject", new[] { typeof(City) },
            prefix: nameof(before_remove_last_city),
            postfix: nameof(after_remove_last_city))) _failedHooks++;

        if (!Patch(harmony, typeof(Kingdom), "setCapital", new[] { typeof(City) },
            prefix: nameof(before_set_capital),
            postfix: nameof(after_set_capital))) _failedHooks++;

        if (!Patch(harmony, typeof(BuildingManager), "addBuilding",
            new[] { typeof(BuildingAsset), typeof(WorldTile), typeof(bool), typeof(bool), typeof(BuildPlacingType) },
            postfix: nameof(after_add_building))) _failedHooks++;

        string summary = "[CN_Chronicle] 事件源头钩子已挂接：灾异/宣战/同盟/城陷/迁都/营建";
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
            // 与播报共用同一个模板函数，地名拼接只有一处口径（§四 G 组实现要点）。
            string text = ChronicleEvents.DisasterText(
                ChronicleFeed.DisasterLine(asset_id, city.name), string.Empty);

            ChronicleEvents.Register(kingdom, Date.getCurrentYear(), ReignEvent.DISASTER, text, ReignTag.OtherDisaster);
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
                    ChronicleEvents.Register(__0, year, ReignEvent.WAR,
                        ChronicleEvents.TotalWarText(ChronicleEvents.Seed(__0, year, "total_war")));

                    foreach (Kingdom defender in __result.getDefenders())
                    {
                        if (defender == null || defender == __0 || !IsRealKingdom(defender)) continue;
                        ChronicleEvents.Register(defender, year, ReignEvent.WAR,
                            ChronicleEvents.DefendText(__0.name,
                                ChronicleEvents.Seed(defender, year, "war_defend|" + __0.getID())));
                    }
                }
                return;
            }

            bool rebellion = __2 != null && __2.rebellion;

            if (IsRealKingdom(__0))
            {
                long other_id = __1 == null ? -1L : __1.getID();
                string text = ChronicleEvents.AttackText(__1 == null ? "邻国" : __1.name,
                    ChronicleEvents.Seed(__0, year, "war_attack|" + other_id));
                ChronicleEvents.Register(__0, year, ReignEvent.WAR, text);
            }

            // 叛乱的守方失城由 joinAnotherKingdom 的 REVOLT 记录，这里不再另写「X叛」，
            // 否则同一场叛乱会在旧国本纪里出现两行。
            if (IsRealKingdom(__1) && !rebellion)
            {
                long other_id = __0 == null ? -1L : __0.getID();
                string text = ChronicleEvents.DefendText(__0 == null ? "邻国" : __0.name,
                    ChronicleEvents.Seed(__1, year, "war_defend|" + other_id));
                ChronicleEvents.Register(__1, year, ReignEvent.WAR, text);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 宣战入账失败：" + e.Message);
        }
    }

    // ── 同盟 ──────────────────────────────────────────────────────

    internal static bool HasAllianceBreakForActor(Actor pActor, int pYear)
    {
        if (!LineageLedger.TryGetRecordForActor(pActor.kingdom, pActor.data.id, out ReignRecord record)
            || record.events == null) return false;

        foreach (ReignEvent entry in record.events)
        {
            if (entry != null && entry.year == pYear && entry.kind == ReignEvent.DIPLOMACY
                && ReignTag.Has(entry.tag, ReignTag.AllianceDestroy)) return true;
        }
        return false;
    }

    private static void after_new_alliance(Kingdom __0, Kingdom __1, Alliance __result)
    {
        try
        {
            if (__result == null) return;
            int year = Date.getCurrentYear();

            if (IsRealKingdom(__0) && __1 != null)
                ChronicleEvents.Register(__0, year, ReignEvent.DIPLOMACY,
                    ChronicleEvents.AllianceText(__1.name,
                        ChronicleEvents.Seed(__0, year, "alliance|" + __1.getID())),
                    ReignTag.AllianceCreate);

            if (IsRealKingdom(__1) && __0 != null)
                ChronicleEvents.Register(__1, year, ReignEvent.DIPLOMACY,
                    ChronicleEvents.AllianceText(__0.name,
                        ChronicleEvents.Seed(__1, year, "alliance|" + __0.getID())),
                    ReignTag.AllianceCreate);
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

            // 空名交给 AllianceEndText 统一兜底，避免占位词「其盟」被当成专名括起。
            string name = __instance.name ?? string.Empty;
            int year = Date.getCurrentYear();
            ChronicleEvents.Register(__0, year, ReignEvent.DIPLOMACY,
                ChronicleEvents.AllianceEndText(name,
                    ChronicleEvents.Seed(__0, year, "alliance_end|" + name)),
                ReignTag.AllianceDestroy);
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
            string name = pAlliance.name ?? string.Empty;
            int year = Date.getCurrentYear();

            foreach (Kingdom kingdom in pAlliance.kingdoms_hashset)
            {
                if (!IsRealKingdom(kingdom)) continue;
                ChronicleEvents.Register(kingdom, year, ReignEvent.DIPLOMACY,
                    ChronicleEvents.AllianceEndText(name,
                        ChronicleEvents.Seed(kingdom, year, "alliance_end|" + name)),
                    ReignTag.AllianceDestroy);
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
        public LocalIdentityState identity;
        // 易主前是不是旧国都城：换主之后 kingdom.capital 已经指向别处，只能提前记。
        public bool wasCapital;
        public string fromName;
        public string cityName;
        public long warId;
        public Kingdom attacker;
    }

    private static void before_join_another_kingdom(City __instance, out CityTransferState __state)
    {
        Kingdom old = __instance == null ? null : __instance.kingdom;
        __state = new CityTransferState
        {
            oldKingdom = old,
            wasCapital = old != null && __instance != null && old.capital == __instance,
            fromName = old?.name,
            cityName = __instance?.name,
            warId = -1L
        };
        try { __state.identity = LocalIdentityService.Capture(__instance); }
        catch (Exception error) { Debug.LogWarning("[CN_Chronicle] 地方认同取证失败：" + error.Message); }
    }

    private static void before_finish_capture(City __instance, Kingdom __0, out (City city, Kingdom attacker) __state)
    {
        __state = _capture;
        _capture = (__instance, __0);
    }

    private static void after_finish_capture((City city, Kingdom attacker) __state) => _capture = __state;

    private static void before_city_transfer(City __instance, Kingdom __0, bool __1, bool __2, out CityTransferState __state)
    {
        before_join_another_kingdom(__instance, out __state);
        if (!LineageLedger.WorldReady || !__1 || __2 || _capture.city != __instance) return;
        try
        {
            __state.attacker = _capture.attacker;
            __state.warId = LineageLedger.FindCityCaptureWar(__state.oldKingdom, __state.attacker, __0);
        }
        catch (Exception error) { Debug.LogWarning("[CN_Chronicle] 攻城战役取证失败：" + error.Message); }
    }

    private static void after_make_own_kingdom(City __instance, bool __1, Kingdom __result, bool __runOriginal, CityTransferState __state)
    {
        try
        {
            if (!__runOriginal || __result == null || __state.oldKingdom == __result || __instance.kingdom != __result) return;
            RecordLocalTransfer(__instance, __state, __result, false);
            if (!LineageLedger.WorldReady || !IsRealKingdom(__state.oldKingdom) || !IsRealKingdom(__result)) return;
            LineageLedger.RecordCountryCityTransfer(__instance.getID(), __state.cityName,
                __state.oldKingdom.getID(), __state.fromName, __result.getID(), __result.name, Date.getCurrentYear(),
                __1 ? "叛乱易主" : "自立转属", pTransferKind: __1 ? CityTransferKind.Rebellion : CityTransferKind.Transfer,
                pWasCapital: __state.wasCapital);
        }
        catch (Exception error) { Debug.LogWarning("[CN_Chronicle] 自立转属入账失败：" + error.Message); }
    }

    private static void RecordLocalTransfer(City city, CityTransferState before, Kingdom recipient, bool conquered)
    {
        try
        {
            CivilUprisingSystem.ResetDistress(city);
            DynastyLoyaltyPatch.RecordTransfer(city, conquered);
            LocalIdentityService.Transfer(city, before.identity, recipient);
        }
        catch (Exception error) { Debug.LogWarning("[CN_Chronicle] 地方认同结转失败：" + error.Message); }
    }

    private static void after_join_another_kingdom(City __instance, Kingdom pNewSetKingdom,
        bool pCaptured, bool pRebellion, bool __runOriginal, CityTransferState __state)
    {
        try
        {
            if (!__runOriginal || __instance == null) return;
            Kingdom oldKingdom = __state.oldKingdom;
            Kingdom newKingdom = pNewSetKingdom;

            if (oldKingdom == newKingdom || __instance.kingdom != newKingdom || newKingdom == null) return;
            RecordLocalTransfer(__instance, __state, newKingdom, pCaptured && !pRebellion);
            if (!IsRealKingdom(oldKingdom) || !IsRealKingdom(newKingdom)) return;
            if (pCaptured && !pRebellion)
                Chinese_Name.lineage.NormalWarPolicyService.RecordCapture(oldKingdom, newKingdom);
            if (!LineageLedger.WorldReady) return;

            int year = Date.getCurrentYear();
            string city = __state.cityName;

            // 国家史的城池归属是结构事实，与编年播报分开记：叛乱也要记双侧转属。
            LineageLedger.RecordCountryCityTransfer(__instance.getID(), city,
                oldKingdom.getID(), __state.fromName, newKingdom.getID(), newKingdom.name,
                year, pRebellion ? "叛乱易主" : pCaptured ? "城陷易主" : "城池易主",
                pCaptured && !pRebellion && oldKingdom.countCities() == 0 ? CountryRemovalCause.Conquered : null,
                pRebellion ? CityTransferKind.Rebellion : pCaptured ? CityTransferKind.Capture : CityTransferKind.Transfer,
                __state.wasCapital, __state.warId, __state.attacker?.getID() ?? -1L, __state.attacker?.name);

            Chinese_Name.lineage.WarLoyaltySystem.RecordCityTransfer(
                __instance, oldKingdom, newKingdom, pCaptured, pRebellion);

            if (__state.wasCapital && pCaptured && !pRebellion)
                LineageLedger.NoteCapitalFall(oldKingdom.getID(), newKingdom.getID(), city);

            if (pRebellion)
            {
                ChronicleEvents.Register(oldKingdom, year, ReignEvent.REVOLT,
                    ChronicleEvents.CityRevoltText(city,
                        ChronicleEvents.Seed(oldKingdom, year, "city_revolt|" + city)),
                    ReignTag.CityRevolt);
                return;
            }

            if (!pCaptured) return;
            ChronicleEvents.Register(oldKingdom, year, ReignEvent.TERRITORY,
                ChronicleEvents.CityLostText(city,
                    ChronicleEvents.Seed(oldKingdom, year, "city_lost|" + city)));
            ChronicleEvents.Register(newKingdom, year, ReignEvent.TERRITORY,
                ChronicleEvents.CityTakenText(city, RealmName.Derive(newKingdom.name),
                    ChronicleEvents.Seed(newKingdom, year, "city_taken|" + city)));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 城陷入账失败：" + e.Message);
        }
    }

    private static void before_remove_last_city(City pObject,
        out (Kingdom kingdom, long cityId, string cityName) __state)
    {
        __state = default;
        try
        {
            Kingdom kingdom = pObject?.kingdom;
            if (LineageLedger.WorldReady && IsRealKingdom(kingdom) && kingdom.countCities() == 1)
                __state = (kingdom, pObject.getID(), pObject.name);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 末城销毁取证失败：" + e.Message); }
    }

    private static void after_remove_last_city((Kingdom kingdom, long cityId, string cityName) __state)
    {
        try
        {
            if (__state.kingdom == null || __state.kingdom.countCities() != 0) return;
            LineageLedger.RecordCountryCityTransfer(__state.cityId, __state.cityName,
                __state.kingdom.getID(), __state.kingdom.name, -1L, null, Date.getCurrentYear(), "末城毁弃",
                CountryRemovalCause.Disaster, CityTransferKind.Destroyed);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 末城销毁入账失败：" + e.Message); }
    }

    // ── 迁都 ──────────────────────────────────────────────────────

    private static void before_set_capital(Kingdom __instance, out City __state)
    {
        __state = __instance == null ? null : __instance.capital;
    }

    private static void after_set_capital(Kingdom __instance, City pCity, City __state)
    {
        if (__state != __instance?.capital)
        {
            traits.TraitLifecycle.SyncCapitalGuardMembers(__state?.army);
            traits.TraitLifecycle.SyncCapitalGuardMembers(__instance?.capital?.army);
            ArmyDesignationService.Refresh(__state?.army);
            ArmyDesignationService.Refresh(__instance?.capital?.army);
        }
        try
        {
            // 初次设都没有旧都；清空都城没有新都。两者都不算迁都。
            if (__instance == null || __state == null || pCity == null) return;
            if (__state == pCity) return;
            if (!IsRealKingdom(__instance)) return;

            int year = Date.getCurrentYear();
            string text = ChronicleEvents.MoveCapitalText(__state.name, pCity.name,
                ChronicleEvents.Seed(__instance, year, "move_capital|" + __state.name + "|" + pCity.name));
            ChronicleEvents.Register(__instance, year, ReignEvent.BUILD, text, ReignTag.MoveCapital);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 迁都入账失败：" + e.Message);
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

            int buildYear = Date.getCurrentYear();
            int buildType = ChronicleEvents.BuildType(asset.type);
            string text = ChronicleEvents.BuildStructureText(
                ChronicleEvents.BuildingName(buildType), city.name,
                ChronicleEvents.Seed(kingdom, buildYear, "build|" + city.name + asset.type));
            // 细类落 tag：本纪按十年聚合普通营建时据此计数，不再从成文里抠建筑名。
            ChronicleEvents.Register(kingdom, buildYear, ReignEvent.BUILD, text,
                ReignTag.WithBuildType(ReignTag.None, buildType));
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
