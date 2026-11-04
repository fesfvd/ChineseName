using System;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.utils;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 开国之君须为男性，且新国建立时立即有皇家氏族。
///
/// 原版建国路径全部收敛到 City.makeOwnKingdom：
///   1 ai.behaviours.KingdomBehCheckKing.checkKingdomChaos      —— 无王多城王国，非首都城主自立
///   2 ai.behaviours.KingdomBehCheckKing.checkShatteredCrownEvent —— 破碎王冠：宗室分封
///   3 DiplomacyHelpersRebellion.startRebellion                 —— 叛乱
///   4 City.useInspire                                          —— 神之启示
///   5 Actor.createDefaultCivilization → KingdomManager.makeNewCivKingdom —— 世界开局第一文明（不走 1–4）
/// 前四条都没有性别门槛：谁当城主，谁就能建国。
///
/// 女性开国在宗法上不成立：开国之君即太祖，女子不能为始祖。
/// 而且本模组的新生儿已按父系归父族，她的王朝到下一代就改姓，
/// 记录上会变成「一个女人开国，然后换了个姓」——那不是传承，是断代。
///
/// 所以这里拦在 City.makeOwnKingdom：女性城主要自立时，改由她的成年儿子代立；
/// 无子则退到同族成年男性、同城成年男性。城中确实没有成年男性才退回原版，
/// 不制造空引用、也不阻断原版的世界初始化。
/// </summary>
public class KingdomFoundingPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(KingdomFoundingPatch));

        if (LineageRules.MALE_ONLY_FOUNDING)
        {
            MethodInfo make_own = AccessTools.Method(typeof(City), "makeOwnKingdom");
            if (make_own == null)
            {
                Debug.LogWarning("[CN_Founding] 找不到 City.makeOwnKingdom，开国性别门槛未生效");
            }
            else
            {
                harmony.Patch(make_own, prefix: new HarmonyMethod(GetType(), nameof(before_make_own_kingdom)));
                Debug.Log("[CN_Founding] 已挂接开国性别门槛");
            }
        }

        if (LineageRules.FOUND_CLAN_ON_NEW_KINGDOM)
        {
            MethodInfo new_civ = AccessTools.Method(typeof(KingdomManager), "makeNewCivKingdom");
            if (new_civ == null)
            {
                Debug.LogWarning("[CN_Founding] 找不到 KingdomManager.makeNewCivKingdom，建国立族未生效");
            }
            else
            {
                harmony.Patch(new_civ, postfix: new HarmonyMethod(GetType(), nameof(after_new_civ_kingdom)));
                Debug.Log("[CN_Founding] 已挂接建国立族");
            }
        }
    }

    /// <summary>
    /// 返回 false 表示已经用代立者建过国，原方法体不再执行。
    /// 递归调用时入参已是男性，会直接放行到原方法体。
    /// </summary>
    private static bool before_make_own_kingdom(City __instance, Actor pActor,
                                                bool pRebellion, bool pFellApart,
                                                ref Kingdom __result)
    {
        if (__instance == null || pActor == null || pActor.data == null) return true;
        if (pActor.data.sex != ActorSex.Female) return true;

        Actor standin = FindStandIn(__instance, pActor);
        if (standin == null) return true;

        Kingdom founded = InvokeMakeOwnKingdom(__instance, standin, pRebellion, pFellApart);
        if (founded == null) return true;

        __result = founded;
        return false;
    }

    /// <summary>
    /// 建国即立族。原版是等到 AI 下一帧 checkClanCreation 才补族，
    /// 中间那一帧里 royal_clan_id 是 -1，皇家氏族无从谈起，传承账本也判不出关系。
    ///
    /// 世界开局的第一文明不走这里能覆盖的路径：那时人还没有城，族名要等城市与
    /// 文化建好之后才有上下文可依。所以只给「已有城」的开国者补族，把开局留给原版顺序。
    /// </summary>
    private static void after_new_civ_kingdom(Kingdom __result)
    {
        if (__result == null) return;
        if (!__result.hasKing()) return;

        Actor king = __result.king;
        if (king == null || king.data == null || king.isRekt()) return;
        if (king.hasClan()) return;
        if (!king.hasCity()) return;

        World.world.clans.newClan(king, true);
    }

    /// <summary>
    /// 代立者：城中的成年儿子 → 同族成年男性 → 同城成年男性。
    /// 必须是本城居民，否则新王国只有一座城，国王却在别国城里。
    /// </summary>
    private static Actor FindStandIn(City pCity, Actor pFounder)
    {
        foreach (Actor child in pFounder.getChildren(false))
        {
            if (IsStandIn(child, pCity)) return child;
        }

        if (pFounder.hasClan() && pFounder.clan != null)
        {
            foreach (Actor member in pFounder.clan.units)
            {
                if (IsStandIn(member, pCity)) return member;
            }
        }

        foreach (Actor unit in pCity.units)
        {
            if (IsStandIn(unit, pCity)) return unit;
        }

        return null;
    }

    private static bool IsStandIn(Actor pActor, City pCity)
    {
        if (pActor == null || pActor.data == null) return false;
        if (pActor.data.sex != ActorSex.Male) return false;
        if (pActor.isRekt() || !pActor.isAlive()) return false;
        if (!pActor.isAdult()) return false;
        if (pActor.isKing()) return false;
        if (!pActor.hasKingdom() || pActor.kingdom != pCity.kingdom) return false;
        if (pActor.city != pCity) return false;

        return true;
    }

    private static MethodInfo _make_own_kingdom;

    /// <summary>
    /// 运行时是真实程序集，makeOwnKingdom 是 internal，直接调用会 MethodAccessException，
    /// 只能反射调用。反射调用会再次经过本 prefix，入参已是男性，直接放行。
    /// </summary>
    private static Kingdom InvokeMakeOwnKingdom(City pCity, Actor pActor, bool pRebellion, bool pFellApart)
    {
        try
        {
            if (_make_own_kingdom == null) _make_own_kingdom = AccessTools.Method(typeof(City), "makeOwnKingdom");
            if (_make_own_kingdom == null) return null;

            return _make_own_kingdom.Invoke(pCity, new object[] { pActor, pRebellion, pFellApart }) as Kingdom;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Founding] 女性城主代立失败，交回原版：" + e.Message);
            return null;
        }
    }
}
