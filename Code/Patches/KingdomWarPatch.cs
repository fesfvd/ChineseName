using System;
using Chinese_Name.debug;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 战事收场采集：王国的胜、败、和三个逐国回调，加上 WarManager.endWar 的统一收场钩子。
///
/// 两路都要挂（D114）：
///   · 逐国回调（wonWar/lostWar/madePeace）给出「本国 + 这场 war + 本方胜负」，不用自己判赢家；
///     但它只覆盖收场时仍在 War 的 hashset 里的参战国，离战/被移除的一方拿不到；
///     endForSides 传 Nobody 时更是一个回调都不发（save22 的建制之役即此）。
///   · endWar 的 postfix 在收场落定后按逐战事实里的参战国名单逐国补记，漏掉的人由它补上。
/// 重复计数由账本侧 ReignRecord.warIds 去重，两路都调也只记一次。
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

        harmony.Patch(AccessTools.Method(typeof(WarManager), nameof(WarManager.endWar),
                new Type[] { typeof(War), typeof(WarWinner) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_war_closed)));

        Debug.Log("[CN_Lineage] 战事采集已挂接：wonWar / lostWar / madePeace / endWar");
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

    private static void after_war_closed(War pWar)
    {
        try { LineageLedger.RecordWarClosed(pWar); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 记录战事收场失败：" + e); }
    }
}
