using System;
using Chinese_Name.debug;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 王国的胜、败、和三个收场回调，用来给「在位纪略」记战事数与战损。
///
/// 为什么挂这三个而不是挂 WarManager.endWar：
///   endWar 里还没有逐国广播胜负，且 Peace / Merged 两种收场走的不是 win/lose 分支；
///   而 War.endForSides 对参战双方逐个调 checkEndWar + wonWar/lostWar/madePeace，
///   每调一次我们都能拿到「本国 + 这场 war + 本方胜负」，不需要自己判谁是赢家。
/// 重复计数风险：一场战事里同一国只会收到一次对应回调（它在 hashset 里只有一份）。
/// </summary>
public class KingdomWarPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(KingdomWarPatch));

        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.wonWar), new Type[] { typeof(War) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_won)));

        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.lostWar), new Type[] { typeof(War) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_lost)));

        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.madePeace), new Type[] { typeof(War) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_peace)));

        Debug.Log("[CN_Lineage] 战事采集已挂接：wonWar / lostWar / madePeace");
    }

    private static void after_won(Kingdom __instance, War pWar)
    {
        try { LineageLedger.RecordWarOutcome(__instance, pWar, LineageLedger.WAR_WON); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 记录胜仗失败：" + e); }
    }

    private static void after_lost(Kingdom __instance, War pWar)
    {
        try { LineageLedger.RecordWarOutcome(__instance, pWar, LineageLedger.WAR_LOST); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 记录败仗失败：" + e); }
    }

    private static void after_peace(Kingdom __instance, War pWar)
    {
        try { LineageLedger.RecordWarOutcome(__instance, pWar, LineageLedger.WAR_PEACE); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 记录和议失败：" + e); }
    }
}
