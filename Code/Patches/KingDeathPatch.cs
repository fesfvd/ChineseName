using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>die 前采现场，确认死亡后落账；只有 logKingDead 调用期间启用播报作用域。</summary>
public class KingDeathPatch : IPatch
{
    private static bool _initialized;
    private sealed class DeathAttempt
    {
        public Actor actor;
        public Actor spouse;
        public Clan clan;
        public bool adult;
        public DeathFact fact;
        public bool wasAlive;
        public long actorId;
        public int birthCount;
        public long armyId;
        public bool tracksDeathAffiliation;
        public long? kingdomIdAtDeath;
        public long generalshipId = -1L;
    }
    [ThreadStatic] private static Stack<DeathAttempt> _attempts;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(KingDeathPatch));
        harmony.Patch(AccessTools.Method(typeof(Actor), "die",
                new[] { typeof(bool), typeof(AttackType), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_die)),
            finalizer: new HarmonyMethod(GetType(), nameof(finalize_die)));
        MethodInfo method = AccessTools.Method(typeof(Kingdom), "logKingDead", new[] { typeof(Actor) });
        harmony.Patch(method,
            prefix: new HarmonyMethod(GetType(), nameof(before_log_king_dead)),
            finalizer: new HarmonyMethod(GetType(), nameof(finalize_log_king_dead)));
        _initialized = true;
        Debug.Log("[CN_Chronicle] 死亡取证已挂接：Actor.die / Kingdom.logKingDead");
    }

    private static void before_die(Actor __instance, AttackType __1, out DeathAttempt __state)
    {
        __state = null;
        if (!LineageLedger.WorldReady || __instance == null || __instance.data == null
            || !__instance.isAlive()) return;
        try
        {
            __state = new DeathAttempt { actor = __instance, spouse = __instance.lover, wasAlive = true,
                clan = __instance.clan, adult = __instance.isAdult(),
                actorId = __instance.data.id, birthCount = __instance.data.births,
                armyId = __instance.army?.data == null ? -1L : __instance.army.getID(),
                generalshipId = LineageLedger.ActiveGeneralshipId(__instance.data.id),
                fact = DeathFacts.Collect(__instance.kingdom, __instance, __1.ToString()) };
            if (_attempts == null) _attempts = new Stack<DeathAttempt>();
            _attempts.Push(__state);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 死亡前取证失败：" + e.Message); }
        if (__state == null) return;
        try
        {
            __state.tracksDeathAffiliation = __instance.isSapient() || GenealogyArchive.ContainsNode(__state.actorId);
            if (__state.tracksDeathAffiliation)
                __state.kingdomIdAtDeath = LineageLedger.CaptureDeathKingdomId(__instance);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 死亡前国属取证失败：" + e.Message); }
    }

    private static Exception finalize_die(Actor __instance, DeathAttempt __state, Exception __exception)
    {
        try
        {
            if (__state != null && __state.wasAlive && __instance != null && !__instance.isAlive()
                && LineageLedger.WorldReady)
            {
                if (__state.tracksDeathAffiliation)
                {
                    try { LineageLedger.RecordDeathAffiliation(__state.actorId, __state.kingdomIdAtDeath, __state.birthCount); }
                    catch (Exception e) { Debug.LogWarning("[CN_Lineage] 死亡国属落账失败：" + e.Message); }
                }
                if (__state.adult && __state.clan != null)
                {
                    try { PatriarchalSystem.AdoptAtDeath(__state.clan, __state.actorId, __state.spouse, __state.fact.year); }
                    catch (Exception e) { Debug.LogWarning("[CN_Lineage] 身后立嗣失败：" + e.Message); }
                }
                try { LineageLedger.ObservePeerageDeath29(__state.actorId, __state.birthCount, __state.fact.year); }
                catch (Exception e) { Debug.LogWarning("[CN_Lineage] 爵位承袭结算失败：" + e.Message); }
                try { Chinese_Name.traits.TraitLifecycle.SyncConsort(__state.spouse); }
                catch (Exception e) { Debug.LogWarning("[CN_Lineage] 丧偶待遇核对失败：" + e.Message); }
                try { ArmyHistoryService.ObserveDeath(__state.actorId, __state.armyId, __state.fact.year); }
                catch (Exception e) { Debug.LogWarning("[CN_Lineage] 军志死亡取证失败：" + e.Message); }
                try { LineageLedger.RecordGeneralshipDeath(__instance, __state.fact, __state.generalshipId); }
                catch (Exception e) { Debug.LogWarning("[CN_Lineage] 将领死亡结任失败：" + e.Message); }
                LineageLedger.FreezeHistoricalDeath(__instance, __state.fact);
            }
        }
        catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 历任君主死亡补录失败：" + e.Message); }
        finally
        {
            if (__state != null && _attempts != null && _attempts.Count > 0
                && ReferenceEquals(_attempts.Peek(), __state)) _attempts.Pop();
        }
        return __exception;
    }

    private static void before_log_king_dead(Kingdom __instance, Actor __0)
    {
        if (!LineageLedger.WorldReady || __0 == null || __0.data == null || __0.isAlive()) return;
        try
        {
            DeathFact fact = _attempts != null && _attempts.Count > 0
                && ReferenceEquals(_attempts.Peek().actor, __0)
                ? _attempts.Peek().fact : DeathFacts.Collect(__instance, __0);
            ChronicleDeath.Begin(__instance, __0, fact);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 死亡事实冻结失败：" + e.Message); }
    }

    private static Exception finalize_log_king_dead(Exception __exception)
    {
        ChronicleDeath.End();
        return __exception;
    }
}
