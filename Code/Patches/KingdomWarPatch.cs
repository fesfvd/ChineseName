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
        public Kingdom peaceOpponent;
        public bool closed;
        public War surviving;
    }
    [ThreadStatic] private static Stack<Departure> _departures;

    private sealed class MergeScope
    {
        internal MergeScope parent;
        internal Kingdom totalAttacker;
        internal War first;
        internal War second;

        internal War Survivor(War closed)
        {
            if (closed.data.winner != WarWinner.Merged) return null;
            if (totalAttacker != null)
                return !closed.isTotalWar() && closed.isMainAttacker(totalAttacker) ? first : null;
            if (ReferenceEquals(first, closed)) return second;
            return ReferenceEquals(second, closed) ? first : null;
        }
    }
    [ThreadStatic] private static MergeScope _merge;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(KingdomWarPatch));
        harmony.Patch(AccessTools.Method(typeof(WarManager), nameof(WarManager.newWar),
                new[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_start)),
            postfix: new HarmonyMethod(GetType(), nameof(after_start)) { after = new[] { WarNamePatch.HarmonyId } });
        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.wonWar), new[] { typeof(War) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_victory)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "newKillAction",
                new[] { typeof(Actor), typeof(Kingdom), typeof(AttackType) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_kill)));
        harmony.Patch(AccessTools.Method(typeof(War), "removeFromWar", new[] { typeof(Kingdom), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_departure)),
            finalizer: new HarmonyMethod(GetType(), nameof(finalize_departure)));
        harmony.Patch(AccessTools.Method(typeof(WarManager), nameof(WarManager.endWar),
                new[] { typeof(War), typeof(WarWinner) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_close)),
            postfix: new HarmonyMethod(GetType(), nameof(after_close)));
        harmony.Patch(AccessTools.Method(typeof(Alliance), nameof(Alliance.mergeWars), Type.EmptyTypes),
            prefix: new HarmonyMethod(GetType(), nameof(before_alliance_merge)),
            finalizer: new HarmonyMethod(GetType(), nameof(finish_merge)));
        harmony.Patch(AccessTools.Method(typeof(War), nameof(War.isSameAs), new[] { typeof(War) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_comparison)));
        harmony.Patch(AccessTools.Method(typeof(DiplomacyManager), "startTotalWar",
                new[] { typeof(Kingdom), typeof(WarTypeAsset) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_total_war)),
            finalizer: new HarmonyMethod(GetType(), nameof(finish_merge)));
        harmony.Patch(AccessTools.Method(typeof(War), nameof(War.joinAttackers), new[] { typeof(Kingdom) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_join)));
        harmony.Patch(AccessTools.Method(typeof(War), nameof(War.joinDefenders), new[] { typeof(Kingdom) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_join)));
        _initialized = true;
        Debug.Log("[CN_Lineage] 战事采集已挂接：newWar / removeFromWar / endWar / joinAttackers / joinDefenders / wonWar / newKillAction / mergeWars / isSameAs / startTotalWar");
    }

    private static void before_alliance_merge(out MergeScope __state) =>
        _merge = __state = new MergeScope { parent = _merge };

    private static void before_total_war(Kingdom pAttacker, out MergeScope __state) =>
        _merge = __state = new MergeScope { parent = _merge, totalAttacker = pAttacker };

    private static void finish_merge(MergeScope __state)
    {
        if (__state != null && ReferenceEquals(_merge, __state)) _merge = __state.parent;
    }

    private static void after_comparison(War __instance, War pWar, bool __runOriginal, bool __result)
    {
        if (_merge == null || _merge.totalAttacker != null || !__runOriginal || !__result) return;
        _merge.first = __instance;
        _merge.second = pWar;
    }

    private static void before_departure(War __instance, Kingdom pKingdom, bool pInPeace, out Departure __state)
    {
        __state = null;
        if (!LineageLedger.WorldReady || __instance == null || __instance.data == null
            || !__instance.isAlive() || __instance.hasEnded() || pKingdom == null || pKingdom.data == null
            || !IsMember(__instance, pKingdom)) return;
        __state = new Departure { war = __instance, kingdom = pKingdom,
            outcome = pInPeace ? LineageLedger.WAR_PEACE : LineageLedger.WAR_LOST,
            peaceOpponent = pInPeace ? UniquePeaceOpponent(__instance, pKingdom) : null };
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
                LineageLedger.RecordWarDeparture(__state.kingdom, __state.war, __state.outcome, __state.peaceOpponent,
                    leftBeforeWarEnd: !__state.closed);
                LineageLedger.ObserveKingdomWarBoundary(__state.kingdom.getID());
                WarLoyaltySystem.Departure(__state.war, __state.kingdom);
                try { RestorationUnionSystem.AfterWarDeparture(__state.war, __state.kingdom, __state.outcome == LineageLedger.WAR_PEACE); }
                catch (Exception e) { Debug.LogWarning("[CN_Restoration] 同旗逐国离战结案失败：" + e.Message); }
            }
            if (__state.closed && __state.war.hasEnded()) RecordClosed(__state.war, __state.surviving);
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
        War surviving = _merge?.Survivor(pWar);
        if (_departures != null)
            foreach (Departure departure in _departures)
                if (ReferenceEquals(departure.war, pWar))
                {
                    departure.closed = true;
                    departure.surviving = surviving;
                    return;
                }
        try
        {
            RecordClosed(pWar, surviving);
            RestorationSystem.AfterWarFacts(pWar);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 整战终结入账失败：" + e.Message); }
    }

    private static void RecordClosed(War war, War surviving)
    {
        LineageLedger.RecordWarClosed(war, surviving);
        if (surviving != null) RestorationSystem.AfterWarMerge(war, surviving);
        if (war.data.list_attackers != null)
            foreach (long id in war.data.list_attackers) ObserveClosedCountry(id);
        if (war.data.list_defenders != null)
            foreach (long id in war.data.list_defenders) ObserveClosedCountry(id);
        try { RestorationUnionSystem.AfterWarClosed(war); }
        catch (Exception e) { Debug.LogWarning("[CN_Restoration] 同旗整战结案失败：" + e.Message); }
    }

    private static void ObserveClosedCountry(long id)
    {
        LineageLedger.ObserveKingdomWarBoundary(id);
        WarLoyaltySystem.ObserveBoundary(World.world.kingdoms.get(id));
    }

    private static void before_start(Kingdom pAttacker, Kingdom pDefender, WarTypeAsset pType, out WarLoyaltyWar __state)
    {
        __state = null;
        try { __state = WarLoyaltySystem.BeforeWar(pAttacker, pDefender, pType); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 战前忠诚证据采集失败：" + e.Message); }
    }

    private static void after_start(Kingdom pAttacker, Kingdom pDefender, War __result, WarLoyaltyWar __state)
    {
        if (__result == null || !LineageLedger.WorldReady) return;
        try
        {
            LineageLedger.RecordWarStart(pAttacker, pDefender, __result);
            if (_merge?.totalAttacker != null && ReferenceEquals(pAttacker, _merge.totalAttacker)
                && pDefender == null && __result.isTotalWar() && __result.isMainAttacker(pAttacker))
                _merge.first = __result;
            WarLoyaltySystem.StartWar(__result, __state);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 战事初始入账失败：" + e.Message); }
    }

    private static void after_victory(Kingdom __instance, War pWar)
    {
        try
        {
            LineageLedger.RecordWarDeparture(__instance, pWar, LineageLedger.WAR_WON);
            WarLoyaltySystem.ObserveBoundary(__instance);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 正式获胜入账失败：" + e.Message); }
    }

    private static void after_kill(Actor __instance, Actor pDeadUnit, Kingdom pPrevKingdom)
    {
        try { WarLoyaltySystem.RecordKill(__instance, pDeadUnit, pPrevKingdom); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 战事兵员归因失败：" + e.Message); }
    }

    // totalWar.isDefender 对任意非主攻国都为 true；真实成员只认原版维护的 ID 列表。
    private static bool IsMember(War pWar, Kingdom pKingdom)
    {
        if (pWar == null || pWar.data == null || pKingdom == null) return false;
        long id = pKingdom.getID();
        return (pWar.data.list_attackers != null && pWar.data.list_attackers.Contains(id))
            || (pWar.data.list_defenders != null && pWar.data.list_defenders.Contains(id));
    }

    private static Kingdom UniquePeaceOpponent(War war, Kingdom kingdom)
    {
        List<long> opponents = war.data.list_attackers?.Contains(kingdom.getID()) == true
            ? war.data.list_defenders : war.data.list_attackers;
        return opponents?.Count == 1 ? World.world.kingdoms.get(opponents[0]) : null;
    }

    private static void after_join(War __instance, Kingdom pKingdom)
    {
        if (!LineageLedger.WorldReady || __instance == null || __instance.data == null
            || pKingdom == null || !IsMember(__instance, pKingdom)) return;
        try
        {
            LineageLedger.RecordWarParticipation(pKingdom, __instance);
            WarLoyaltySystem.Join(__instance, pKingdom);
            LineageLedger.ObserveKingdomWarBoundary(pKingdom.getID());
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 参战入账失败：" + e.Message); }
    }
}
