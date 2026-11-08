using System;
using System.Reflection;
using Chinese_Name.debug;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 君王死亡的源头钩子（Q47）。
///
/// 挂的是 <c>Kingdom.logKingDead(Actor)</c>，不是 <c>WorldLog.logKingDead/logKingMurder</c>：
/// 这一个方法就是「自然死 / 被弑」的唯一分发口（它内部按 attackedBy 决定调哪一个），
/// 挂在一处既不会重复进作用域，也能在 Actor 还活着、城市还没被清掉的时刻取到全部事实。
///
/// 前缀冻结事实并定谥，后置/终结器关闭作用域；<c>WorldLogMessageExtensions.add</c> 的后置
/// 在这是中间跑的，正好把死者 unit_id 写到那一条消息上。
/// </summary>
public class KingDeathPatch : IPatch
{
    public void Initialize()
    {
        MethodInfo method = AccessTools.Method(typeof(Kingdom), "logKingDead", new Type[] { typeof(Actor) });
        if (method == null)
        {
            ModClass.LogWarning("找不到 Kingdom.logKingDead(Actor)，死亡事实冻结未挂接");
            return;
        }

        Harmony harmony = new Harmony(nameof(KingDeathPatch));
        harmony.Patch(method,
            prefix: new HarmonyMethod(GetType(), nameof(before_log_king_dead)),
            postfix: new HarmonyMethod(GetType(), nameof(after_log_king_dead)),
            finalizer: new HarmonyMethod(GetType(), nameof(finalize_log_king_dead)));

        Debug.Log("[CN_Chronicle] 君主死亡源头钩子已挂接：Kingdom.logKingDead");
    }

    /// <summary>在死亡播报造出来之前，趁 Actor/城市还能解析，冻结事实并定谥。</summary>
    private static void before_log_king_dead(Kingdom __instance, Actor __0)
    {
        try
        {
            Actor attacker = null;
            if (__0 != null && __0.attackedBy != null && !__0.attackedBy.isRekt() && __0.attackedBy.isActor())
            {
                attacker = __0.attackedBy.a;
            }

            ChronicleDeath.Begin(__instance, __0, attacker);
            if (ChronicleDeath.Record == null)
            {
                long kingdomId = __instance == null || __instance.data == null ? -1L : __instance.getID();
                long actorId = __0 == null || __0.data == null ? -1L : __0.data.id;
                Debug.LogWarning("[CN_Chronicle] 死亡冻结未命中账本：kingdom=" + kingdomId + " actor=" + actorId);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 死亡事实冻结失败：" + e);
        }
    }

    private static void after_log_king_dead()
    {
        ChronicleDeath.End();
    }

    /// <summary>终结器必须把异常原样抛回：返回 void 的终结器会把异常吞掉。</summary>
    private static Exception finalize_log_king_dead(Exception __exception)
    {
        ChronicleDeath.End();
        return __exception;
    }
}
