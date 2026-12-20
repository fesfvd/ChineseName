using System;
using System.Reflection;
using ai.behaviours;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 开国门禁：女性不得成为新王国的太祖。
///
/// 原版所有建国路径最终都落到 KingdomManager.makeNewCivKingdom：
///   1 Actor.buildCityAndStartCivilization          —— 世界开局第一文明
///   2 ai.behaviours.BehJoinCity.execute            —— 中立城入城
///   3 KingdomBehCheckKing.checkKingdomChaos        —— 无王多城，非首都城主自立
///   4 KingdomBehCheckKing.checkShatteredCrownEvent —— 破碎王冠，宗室分封
///   5 City.useInspire                              —— 神之启示
///   6 DiplomacyHelpersRebellion.startRebellion     —— 叛乱
///
/// 旧实现只在 City.makeOwnKingdom 用成年男性替身代立。替身本身违反宗法：
/// 无血缘的同城男性不能继承法统，而且世界开局路径根本不经过 makeOwnKingdom。
/// 现在改为在建国调用之前拦截：女性不建国，不建城，不立族，保持游民；
/// 全女世界就是没有文明，而不是让一个陌生男人替她开国。
///
/// 这里同时保留 makeNewCivKingdom 的前置总闸：任何遗漏的调用点也过不去。
/// </summary>
public class KingdomFoundingPatch : IPatch
{
    private static long _last_blocked_actor = -1L;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(KingdomFoundingPatch));

        // 总闸：所有建国最终入口。
        Patch(harmony, typeof(KingdomManager), "makeNewCivKingdom",
            nameof(before_make_new_civ_kingdom), false);

        // 世界开局：女性保持游民，不建城、不建国、不立族。
        Patch(harmony, typeof(Actor), "buildCityAndStartCivilization",
            nameof(before_build_city), false);

        // 中立城入城。
        Patch(harmony, typeof(BehJoinCity), "execute",
            nameof(before_join_city), false);

        // 无王多城：没有男性城主可立时不要裂国。
        Patch(harmony, typeof(KingdomBehCheckKing), "checkKingdomChaos",
            nameof(before_check_kingdom_chaos), false);

        // 破碎王冠：候选中有女性就跳过，避免选到女性后再落空。
        Patch(harmony, typeof(KingdomBehCheckKing), "checkShatteredCrownEvent",
            nameof(before_shattered_crown), false);

        // 叛乱、神启、自立：女性不进入建国。
        Patch(harmony, typeof(DiplomacyHelpersRebellion), "startRebellion",
            nameof(before_start_rebellion), false);
        Patch(harmony, typeof(City), "useInspire",
            nameof(before_use_inspire), false);

        // 兜底：任何残余路径调用 makeOwnKingdom，也不让女性开国。
        Patch(harmony, typeof(City), "makeOwnKingdom",
            nameof(before_make_own_kingdom), false);

        // 建国后写法统；立族由配置决定，女性已被门禁挡住。
        Patch(harmony, typeof(KingdomManager), "makeNewCivKingdom",
            nameof(after_new_civ_kingdom), true);

        // 建国时还没有城市/氏族，等城市和氏族就位后再补皇家氏族。
        Patch(harmony, typeof(Actor), "buildCityAndStartCivilization",
            nameof(after_build_city), true);
        Patch(harmony, typeof(City), "makeOwnKingdom",
            nameof(after_make_own_kingdom), true);
        Patch(harmony, typeof(BehJoinCity), "execute",
            nameof(after_join_city), true);
    }

    private static void Patch(Harmony pHarmony, Type pType, string pMethod,
                              string pPrefixOrPostfix, bool pPostfix)
    {
        MethodInfo method = AccessTools.Method(pType, pMethod);
        if (method == null)
        {
            Debug.LogWarning("[CN_Founding] 找不到 " + pType.Name + "." + pMethod +
                             "，开国门禁未完全生效");
            return;
        }

        HarmonyMethod patch = new HarmonyMethod(typeof(KingdomFoundingPatch), pPrefixOrPostfix);
        if (pPostfix) pHarmony.Patch(method, postfix: patch);
        else pHarmony.Patch(method, prefix: patch);
    }

    // ------------------------------------------------------------------
    // 总闸
    // ------------------------------------------------------------------

    private static bool before_make_new_civ_kingdom(Actor pActor, string pID, bool pLog,
                                                    ref Kingdom __result)
    {
        if (pActor == null || pActor.data == null) return true;

        FoundingDecision decision = PatriarchalSystem.EvaluateFounding(pActor);
        if (decision.Kind == FoundingDecisionKind.Dynastic) return true;

        __result = null;
        if (_last_blocked_actor != pActor.data.id)
        {
            _last_blocked_actor = pActor.data.id;
            // 阻止建国的原因不止「女性」：死者、非文明成员、关闭开国开关都走这里。
            Debug.Log("[CN_Founding] 开国受阻（" + decision.Reason + "）：" + pActor.getName());
        }
        return false;
    }

    // ------------------------------------------------------------------
    // 世界开局
    // ------------------------------------------------------------------

    private static bool before_build_city(Actor __instance, ref bool __result)
    {
        if (__instance == null || __instance.data == null) return true;
        if (PatriarchalSystem.CanFoundKingdom(__instance)) return true;

        __result = false;
        return false;
    }

    // ------------------------------------------------------------------
    // 中立城入城
    // ------------------------------------------------------------------

    private static bool before_join_city(Actor pActor, ref BehResult __result)
    {
        if (pActor == null || pActor.data == null) return true;
        if (PatriarchalSystem.CanFoundKingdom(pActor)) return true;

        TileZone zone = pActor.current_zone;
        City city = zone == null ? null : zone.city;
        if (city == null || !city.isNeutral()) return true;
        if (pActor.kingdom != null && pActor.kingdom.isCiv()) return true;

        __result = BehResult.Stop;
        return false;
    }

    // ------------------------------------------------------------------
    // 无王多城 / 破碎王冠
    // ------------------------------------------------------------------

    private static bool before_check_kingdom_chaos(Kingdom pMainKingdom)
    {
        if (pMainKingdom == null) return true;

        foreach (City city in pMainKingdom.getCities())
        {
            if (city == pMainKingdom.capital || !city.hasLeader()) continue;
            if (PatriarchalSystem.CanFoundKingdom(city.leader)) return true;
        }

        return false;
    }

    private static bool before_shattered_crown(Kingdom pMainKingdom, Actor pMainKing,
                                               Clan pRoyalClan)
    {
        if (pRoyalClan == null) return true;

        foreach (Actor actor in pRoyalClan.units)
        {
            if (actor == null || actor.isRekt()) continue;
            if (actor == pMainKing || actor.isKing()) continue;
            if (actor.data != null && actor.data.sex == ActorSex.Female)
            {
                return false;
            }
        }

        return true;
    }

    // ------------------------------------------------------------------
    // 叛乱 / 神启 / 自立
    // ------------------------------------------------------------------

    private static bool before_start_rebellion(Actor pActor, Plot pPlot, bool pCheckForHappiness)
    {
        if (pActor == null || pActor.data == null) return true;
        return PatriarchalSystem.CanFoundKingdom(pActor);
    }

    private static bool before_use_inspire(City __instance, Actor pActor)
    {
        if (pActor == null || pActor.data == null) return true;
        return PatriarchalSystem.CanFoundKingdom(pActor);
    }

    private static bool before_make_own_kingdom(City __instance, Actor pActor,
                                                bool pRebellion, bool pFellApart,
                                                ref Kingdom __result)
    {
        if (pActor == null || pActor.data == null) return true;
        if (!PatriarchalSystem.CanFoundKingdom(pActor))
        {
            __result = null;
            return false;
        }

        // 建国来源（v19）：断统/清君侧在我们自己的入口已声明来源，这里只在没有上下文时定性。
        // pRebellion 是原版叛乱建国（城市反出旧国），其余是城主治下自立。
        LineageLedger.EnsurePendingOrigin(
            pRebellion ? CountryOrigins.UprisingFounded : CountryOrigins.Founded,
            __instance.kingdom != null ? __instance.kingdom.getID() : -1L);
        return true;
    }

    // ------------------------------------------------------------------
    // 建国立族（男性太祖）
    // ------------------------------------------------------------------

    private static void after_new_civ_kingdom(Kingdom __result)
    {
        if (__result == null || __result.data == null) return;
        if (CivilUprisingSystem.IsMilitarySide(__result)) return;

        // 建国事实与开国礼制分开：无王的国家也可以先有档案（D103/g 源头钩子）。
        // 首朝姓氏在这里一并写入：建国瞬间国王已立，族姓可能还没写成，故取「族姓→本人姓」。
        LineageLedger.RecordCountryFounded(__result.getID(), __result.name,
            Date.getCurrentYear(), "开国", LineageLedger.ResolveHouseSurname(__result.king));

        if (!__result.hasKing()) return;

        Actor king = __result.king;
        if (king == null || king.data == null || king.isRekt()) return;

        // 男性开国即写入 Dynastic 与 dynasty_founder_id；女性已被前置门禁挡住。
        PatriarchalSystem.ApplyFounding(__result, PatriarchalSystem.EvaluateFounding(king));

        if (!PatriarchalSystem.FindClanOnNewKingdom) return;
        if (king.hasClan()) return;
        if (!king.hasCity()) return;

        World.world.clans.newClan(king, true);
    }

    private static void after_build_city(Actor __instance, bool __result)
    {
        if (!__result || __instance == null || __instance.data == null) return;
        Kingdom kingdom = __instance.kingdom;
        if (kingdom == null || kingdom.data == null) return;
        if (kingdom.king == null || kingdom.king.data == null) return;
        if (kingdom.king.data.id != __instance.data.id) return;

        PatriarchalSystem.EnsureDynasticInstitutions(kingdom, __instance);
    }

    private static void after_make_own_kingdom(City __instance, Actor pActor,
                                                bool pRebellion, bool pFellApart,
                                                Kingdom __result)
    {
        if (__result == null || __result.data == null) return;
        if (pActor == null || pActor.data == null) return;

        PatriarchalSystem.EnsureDynasticInstitutions(__result, pActor);
    }

    private static void after_join_city(Actor pActor, ref BehResult __result)
    {
        if (pActor == null || pActor.data == null) return;
        if (!pActor.isKing()) return;

        Kingdom kingdom = pActor.kingdom;
        if (kingdom == null || kingdom.data == null) return;
        if (kingdom.king == null || kingdom.king.data == null) return;
        if (kingdom.king.data.id != pActor.data.id) return;

        PatriarchalSystem.EnsureDynasticInstitutions(kingdom, pActor);
    }
}
