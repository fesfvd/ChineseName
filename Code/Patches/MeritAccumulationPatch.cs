using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.utils;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 文武累计功绩采集挂接（宪法 10.12.2 / 10.13.5–6，D218）：
/// 1. 城市换任、易手、毁城边界快照（不改原版游戏决定）；
/// 2. 攻城在场参与（City.updateConquest）、正推进权重（City.updateCapture）、
///    成功易手提交（City.finishCapture）与失败取消（City.clearCapture）。
/// 全部非 public 原版字段一律经 AccessTools.Field 读取，禁止直接访问 internal/private 成员。
/// </summary>
public sealed class MeritAccumulationPatch : IPatch
{
    private static bool _initialized;
    private static FieldInfo _fCaptureTicks;
    private static FieldInfo _fBeingCapturedBy;
    private static FieldInfo _fTargetAttackCity;
    private sealed class CaptureFrame
    {
        internal City city;
        internal long epoch;
        internal float before = -1f;
        internal bool consumed;
    }
    private static readonly Dictionary<City, Stack<CaptureFrame>> _captureFrames = new Dictionary<City, Stack<CaptureFrame>>();
    private static long _captureFramesEpoch = -1;

    public void Initialize()
    {
        if (_initialized) return;
        _fCaptureTicks = AccessTools.Field(typeof(City), "_capture_ticks");
        _fBeingCapturedBy = AccessTools.Field(typeof(City), "being_captured_by");
        _fTargetAttackCity = AccessTools.Field(typeof(City), "target_attack_city");
        if (_fCaptureTicks == null || _fBeingCapturedBy == null || _fTargetAttackCity == null)
            throw new MissingFieldException("功绩采集原版字段不完整");

        Harmony harmony = new Harmony(nameof(MeritAccumulationPatch));
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.setLeader), new[] { typeof(Actor), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_set_leader)),
            finalizer: new HarmonyMethod(GetType(), nameof(finalize_set_leader)));
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.removeLeader), Type.EmptyTypes),
            prefix: new HarmonyMethod(GetType(), nameof(before_remove_leader)),
            finalizer: new HarmonyMethod(GetType(), nameof(finalize_remove_leader)));
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.joinAnotherKingdom),
                new[] { typeof(Kingdom), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_join_kingdom)),
            finalizer: new HarmonyMethod(GetType(), nameof(finalize_join_kingdom)));
        harmony.Patch(AccessTools.Method(typeof(CityManager), nameof(CityManager.removeObject), new[] { typeof(City) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_remove_city)));
        harmony.Patch(AccessTools.Method(typeof(City), "clearCurrentCaptureAmounts", Type.EmptyTypes),
            prefix: new HarmonyMethod(GetType(), nameof(before_clear_capture_amounts)));
        harmony.Patch(AccessTools.Method(typeof(City), "updateConquest", new[] { typeof(Actor) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_update_conquest)));
        harmony.Patch(AccessTools.Method(typeof(City), "updateCapture", new[] { typeof(float) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_update_capture)),
            postfix: new HarmonyMethod(GetType(), nameof(after_update_capture)),
            finalizer: new HarmonyMethod(GetType(), nameof(finalize_update_capture)));
        harmony.Patch(AccessTools.Method(typeof(City), "finishCapture", new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_finish_capture)),
            finalizer: new HarmonyMethod(GetType(), nameof(finalize_finish_capture)));
        harmony.Patch(AccessTools.Method(typeof(City), "clearCapture", Type.EmptyTypes),
            prefix: new HarmonyMethod(GetType(), nameof(before_clear_capture)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "newKillAction", new[] { typeof(Actor), typeof(Kingdom), typeof(AttackType) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_defense_kill)));

        _initialized = true;
        LineageLedger.NotifyMeritCollectorReady();
        Debug.Log("[CN_Lineage] 文武累计功绩采集已挂接：城市治绩边界 / 攻城在场份额");
    }

    private sealed class CityBoundaryFrame
    {
        internal City city;
        internal long epoch;
        internal bool completed;
    }

    private static CityBoundaryFrame BeginCityBoundary(City city, MeritCollectionPhase phase)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || city == null) return null;
        var state = new CityBoundaryFrame { city = city, epoch = LineageLedger.MeritObservationEpoch };
        try { LineageLedger.ObserveCityLeaderChanging(city); }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(city, phase, e); }
        return state;
    }

    private static Exception EndCityBoundary(CityBoundaryFrame state, Exception error, MeritCollectionPhase phase)
    {
        if (state == null || state.completed || state.epoch != LineageLedger.MeritObservationEpoch
            || !LineageLedger.WorldReady || LineageLedger.ReadOnly) return error;
        state.completed = true;
        try
        {
            if (error != null) LineageLedger.RecordMeritCollectionFailure(state.city, phase, error);
            LineageLedger.ObserveCityLeaderChanged(state.city);
        }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(state.city, phase, e); }
        return error;
    }

    private static void before_set_leader(City __instance, out CityBoundaryFrame __state)
    { __state = BeginCityBoundary(__instance, MeritCollectionPhase.LeaderBefore); }

    private static Exception finalize_set_leader(CityBoundaryFrame __state, Exception __exception)
    { return EndCityBoundary(__state, __exception, MeritCollectionPhase.LeaderAfter); }

    private static void before_remove_leader(City __instance, out CityBoundaryFrame __state)
    { __state = BeginCityBoundary(__instance, MeritCollectionPhase.RemovalBefore); }

    private static Exception finalize_remove_leader(CityBoundaryFrame __state, Exception __exception)
    { return EndCityBoundary(__state, __exception, MeritCollectionPhase.RemovalAfter); }

    private static void before_join_kingdom(City __instance, out CityBoundaryFrame __state)
    { __state = BeginCityBoundary(__instance, MeritCollectionPhase.TransferBefore); }

    private static Exception finalize_join_kingdom(CityBoundaryFrame __state, Exception __exception)
    { return EndCityBoundary(__state, __exception, MeritCollectionPhase.TransferAfter); }

    private static void before_remove_city(City __0)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        try { LineageLedger.ObserveCityDestroyed(__0); }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(__0, MeritCollectionPhase.CityRemoval, e); }
    }

    private static void before_clear_capture_amounts(City __instance)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || __instance == null) return;
        try { LineageLedger.ClearCityCapturePresence(__instance); }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(__instance, MeritCollectionPhase.PresenceReset, e); }
    }

    private static void after_update_conquest(City __instance, Actor __0)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || __instance == null || __0 == null) return;
        try
        {
            City target = null;
            Army army = __0.army;
            City homeCity = army != null ? army.getCity() : null;
            if (homeCity != null && _fTargetAttackCity != null)
                target = _fTargetAttackCity.GetValue(homeCity) as City;
            LineageLedger.RecordCityCapturePresence(__instance, __0, target);
        }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(__instance, MeritCollectionPhase.SiegePresence, e, __0.kingdom, __0); }
    }

    private static void before_update_capture(City __instance, out CaptureFrame __state)
    {
        __state = null;
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || __instance == null) return;
        if (_captureFramesEpoch != LineageLedger.MeritObservationEpoch)
        {
            _captureFrames.Clear();
            _captureFramesEpoch = LineageLedger.MeritObservationEpoch;
        }
        __state = new CaptureFrame { city = __instance, epoch = _captureFramesEpoch };
        Stack<CaptureFrame> frames;
        if (!_captureFrames.TryGetValue(__instance, out frames)) _captureFrames[__instance] = frames = new Stack<CaptureFrame>();
        // 同城重入先结清外层已推进的部分，子帧只负责其后的区间。
        if (frames.Count > 0) after_update_capture(__instance, frames.Peek());
        frames.Push(__state);
        try
        {
            if (_fCaptureTicks == null) throw new MissingFieldException("_capture_ticks");
            __state.before = (float)_fCaptureTicks.GetValue(__instance);
        }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(__instance, MeritCollectionPhase.SiegeProgress, e); }
    }

    private static void after_update_capture(City __instance, CaptureFrame __state)
    {
        if (__state == null || __state.epoch != LineageLedger.MeritObservationEpoch || __state.before < 0f || __state.consumed || !LineageLedger.WorldReady || LineageLedger.ReadOnly || __instance == null) return;
        Kingdom by = null;
        try
        {
            float after = (float)_fCaptureTicks.GetValue(__instance);
            float delta = after - __state.before;
            if (delta == 0f) return;
            by = _fBeingCapturedBy != null ? _fBeingCapturedBy.GetValue(__instance) as Kingdom : null;
            if (by != null) LineageLedger.RecordCityCaptureProgress(__instance, by, delta, after);
            __state.before = after;
        }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(__instance, MeritCollectionPhase.SiegeProgress, e, by); }
    }

    private static Exception finalize_update_capture(CaptureFrame __state, Exception __exception)
    {
        if (__state == null) return __exception;
        try
        {
            if (__state.epoch == LineageLedger.MeritObservationEpoch && __exception != null)
                LineageLedger.RecordMeritCollectionFailure(__state.city, MeritCollectionPhase.SiegeProgress, __exception);
        }
        finally
        {
            Stack<CaptureFrame> frames;
            if (_captureFrames.TryGetValue(__state.city, out frames))
            {
                if (frames.Count > 0 && frames.Peek() == __state)
                {
                    frames.Pop();
                    if (frames.Count > 0)
                    {
                        frames.Peek().before = __state.before;
                        frames.Peek().consumed |= __state.consumed;
                    }
                }
                else if (__state.epoch == _captureFramesEpoch) frames.Clear();
                if (frames.Count == 0) _captureFrames.Remove(__state.city);
            }
        }
        return __exception;
    }

    private sealed class FinishState
    {
        public City city;
        public Kingdom prevDefender;
        public Kingdom attacker;
        public long epoch;
        public bool prepared;
    }

    private static void before_finish_capture(City __instance, Kingdom __0, out FinishState __state)
    {
        __state = null;
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || __instance == null) return;
        try
        {
            __state = new FinishState { city = __instance, prevDefender = __instance.kingdom,
                attacker = __0, epoch = LineageLedger.MeritObservationEpoch };
            float curTicks = _fCaptureTicks != null ? (float)_fCaptureTicks.GetValue(__instance) : -1f;
            Stack<CaptureFrame> frames;
            CaptureFrame frame = _captureFrames.TryGetValue(__instance, out frames) && frames.Count > 0 ? frames.Peek() : null;
            if (frame != null && frame.epoch != LineageLedger.MeritObservationEpoch) frame = null;
            __state.prepared = LineageLedger.BeginCityCaptureCommit(__instance, __0, curTicks, frame == null ? -1f : frame.before);
            if (__state.prepared && frame != null) frame.consumed = true;
        }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(__instance, MeritCollectionPhase.SiegeCommit, e, __0); }
    }

    private static Exception finalize_finish_capture(FinishState __state, Exception __exception)
    {
        if (__state == null || __state.city == null || !__state.prepared
            || __state.epoch != LineageLedger.MeritObservationEpoch) return __exception;
        __state.prepared = false;
        try
        {
            if (__exception != null) LineageLedger.RecordMeritCollectionFailure(__state.city, MeritCollectionPhase.SiegeSettlement, __exception, __state.attacker);
            LineageLedger.EndCityCaptureCommit(__state.city, __state.prevDefender,
                __exception == null ? __state.city.kingdom : null);
        }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(__state.city, MeritCollectionPhase.SiegeSettlement, e, __state.attacker); }
        return __exception;
    }

    private static void before_clear_capture(City __instance)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || __instance == null) return;
        try
        {
            bool inCaptureUpdate = _captureFrames.TryGetValue(__instance, out var frames) && frames.Count > 0
                && frames.Peek().epoch == LineageLedger.MeritObservationEpoch;
            LineageLedger.AbortCityCapture(__instance, inCaptureUpdate && (float)_fCaptureTicks.GetValue(__instance) <= 0f);
        }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(__instance, MeritCollectionPhase.SiegeAbort, e); }
    }

    private static void after_defense_kill(Actor __instance, Actor __0, Kingdom __1)
    {
        try { LineageLedger.RecordDefenseKill29(__instance, __0, __1); }
        catch (Exception e) { LineageLedger.RecordMeritCollectionFailure(__instance?.current_tile?.zone?.city,
            MeritCollectionPhase.SiegePresence, e, __1, __instance); }
    }
}
