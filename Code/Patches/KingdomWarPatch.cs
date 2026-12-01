using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>逐国退出与整战终结分别确认；嵌套 endWar 延迟至离场确认之后提交。</summary>
public class KingdomWarPatch : IPatch
{
    private static bool _initialized;
    private sealed class Departure
    {
        public War war;
        public Kingdom kingdom;
        public int outcome;
        public bool closed;
    }
    [ThreadStatic] private static Stack<Departure> _departures;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(KingdomWarPatch));
        harmony.Patch(AccessTools.Method(typeof(War), "removeFromWar", new[] { typeof(Kingdom), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_departure)),
            finalizer: new HarmonyMethod(GetType(), nameof(finalize_departure)));
        harmony.Patch(AccessTools.Method(typeof(WarManager), nameof(WarManager.endWar),
                new[] { typeof(War), typeof(WarWinner) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_close)),
            postfix: new HarmonyMethod(GetType(), nameof(after_close)));
        harmony.Patch(AccessTools.Method(typeof(War), nameof(War.joinAttackers), new[] { typeof(Kingdom) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_join)));
        harmony.Patch(AccessTools.Method(typeof(War), nameof(War.joinDefenders), new[] { typeof(Kingdom) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_join)));
        _initialized = true;
        Debug.Log("[CN_Lineage] 战事采集已挂接：removeFromWar / endWar / joinAttackers / joinDefenders");
    }

    private static void before_departure(War __instance, Kingdom pKingdom, bool pInPeace, out Departure __state)
    {
        __state = null;
        if (!LineageLedger.WorldReady || __instance == null || __instance.data == null
            || !__instance.isAlive() || __instance.hasEnded() || pKingdom == null || pKingdom.data == null
            || !IsMember(__instance, pKingdom)) return;
        __state = new Departure { war = __instance, kingdom = pKingdom,
            outcome = pInPeace ? LineageLedger.WAR_PEACE : LineageLedger.WAR_LOST };
        if (_departures == null) _departures = new Stack<Departure>();
        _departures.Push(__state);
    }

    private static Exception finalize_departure(Departure __state, Exception __exception)
    {
        if (__state == null) return __exception;
        try
        {
            // 其它 Harmony prefix 可取消原方法；只有原参战国确已离开才结算。
            if (!IsMember(__state.war, __state.kingdom))
            {
                LineageLedger.RecordWarDeparture(__state.kingdom, __state.war, __state.outcome);
                LineageLedger.ObserveKingdomWarBoundary(__state.kingdom.getID());
            }
            if (__state.closed && __state.war.hasEnded()) LineageLedger.RecordWarClosed(__state.war);
            RestorationSystem.AfterWarFacts(__state.war);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 逐国离战入账失败：" + e.Message); }
        finally
        {
            if (_departures != null && _departures.Count > 0 && ReferenceEquals(_departures.Peek(), __state))
                _departures.Pop();
        }
        return __exception;
    }

    private static void before_close(War pWar, WarWinner pWinner, bool __runOriginal, out bool __state)
    {
        __state = __runOriginal && OrthodoxWarPatch.AllowEnd(pWar, pWinner)
            && LineageLedger.WorldReady && pWar != null && pWar.data != null
            && pWar.isAlive() && !pWar.hasEnded();
        if (!__state) return;
        // 宪法 5.8.7：收场前取「谁占着谁的首都、各剩几城」，收场后再算就晚了。
        try { ImperialSystem.BeforeWarEnds(pWar); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 正统之战定胜负失败：" + e.Message); }
    }

    private static void after_close(War pWar, bool __state)
    {
        if (!__state || pWar == null || !pWar.hasEnded()) return;
        try { ImperialSystem.AfterWarEnds(pWar); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 正统之战结算失败：" + e.Message); }
        if (_departures != null)
            foreach (Departure departure in _departures)
                if (ReferenceEquals(departure.war, pWar)) { departure.closed = true; return; }
        try
        {
            LineageLedger.RecordWarClosed(pWar);
            RestorationSystem.AfterWarFacts(pWar);
            if (pWar.data != null)
            {
                if (pWar.data.list_attackers != null) foreach (long kid in pWar.data.list_attackers) LineageLedger.ObserveKingdomWarBoundary(kid);
                if (pWar.data.list_defenders != null) foreach (long kid in pWar.data.list_defenders) LineageLedger.ObserveKingdomWarBoundary(kid);
            }
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 整战终结入账失败：" + e.Message); }
    }

    // totalWar.isDefender 对任意非主攻国都为 true；真实成员只认原版维护的 ID 列表。
    private static bool IsMember(War pWar, Kingdom pKingdom)
    {
        if (pWar == null || pWar.data == null || pKingdom == null) return false;
        long id = pKingdom.getID();
        return (pWar.data.list_attackers != null && pWar.data.list_attackers.Contains(id))
            || (pWar.data.list_defenders != null && pWar.data.list_defenders.Contains(id));
    }

    private static void after_join(War __instance, Kingdom pKingdom)
    {
        if (!LineageLedger.WorldReady || __instance == null || __instance.data == null
            || pKingdom == null || !IsMember(__instance, pKingdom)) return;
        try
        {
            LineageLedger.RecordWarParticipation(pKingdom, __instance);
            LineageLedger.ObserveKingdomWarBoundary(pKingdom.getID());
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 参战入账失败：" + e.Message); }
    }
}
