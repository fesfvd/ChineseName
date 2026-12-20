using System;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using HarmonyLib;
using System.Collections.Generic;
using System.Reflection;
using Phase = Chinese_Name.diagnostics.RuntimePerformance.Phase;

namespace Chinese_Name
{
    /// <summary>Independent observer; no changes to succession inputs, output, or game control.</summary>
    public sealed class RuntimeAuditBridgePatch : IPatch
    {
        private static bool _initialized;
        private static readonly Dictionary<MethodBase, Phase> Phases = new();
        private static Harmony _phaseHooks;
        public void Initialize()
        {
            if (_initialized) return;
            var harmony = new Harmony(nameof(RuntimeAuditBridgePatch));
            // Clean up our own partial registration if a previous initialization failed.
            harmony.UnpatchSelf();
            try
            {
                harmony.Patch(AccessTools.Method(typeof(MapBox), "Update"),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(BeforeFrame)) {
                        priority = Priority.First
                    },
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(Pump)) {
                        priority = Priority.Last
                    });
                harmony.Patch(AccessTools.Method(typeof(MapBox), "OnApplicationFocus"),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(ContextChanged)));
                harmony.Patch(AccessTools.Method(typeof(MapBox), "OnApplicationPause"),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(ContextChanged)));
                harmony.Patch(AccessTools.Method(typeof(AutoSaveManager), "autoSave"),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(BeforeAutoSave)),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterAutoSave)));
                harmony.Patch(AccessTools.Method(typeof(AutoSaveManager), "checkClearSaves"),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(BeforeCleanup)),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterCleanup)));
                harmony.Patch(AccessTools.Method(typeof(MapBox), "checkMainSimulationUpdate"),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(BeforeSimulation)),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterSimulation)));
                harmony.Patch(AccessTools.Method(typeof(MapBox), "generateNewMap"),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(Invalidate)) { priority = Priority.First });
                harmony.Patch(AccessTools.Method(typeof(SaveManager), "loadData"),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(Invalidate)) { priority = Priority.First });
                harmony.Patch(AccessTools.Method(typeof(DiplomacyManager), "startWar",
                    new[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset), typeof(bool) }),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterWarStarted)));
                harmony.Patch(typeof(SuccessionKernel).GetMethod(nameof(SuccessionKernel.SelectKing)),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(BeforeKing)),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterKing)),
                    finalizer: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterFailure)));
                harmony.Patch(typeof(SuccessionKernel).GetMethod(nameof(SuccessionKernel.SelectChief)),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(BeforeChief)),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterChief)),
                    finalizer: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterFailure)));
                RuntimeAuditBridge.Initialize();
                _phaseHooks = new Harmony("ChineseName.RuntimePhases");
                _initialized = true;
            }
            catch { harmony.UnpatchSelf(); throw; }
        }
        private static void BeforeAutoSave(out double __state) =>
            __state = RuntimePerformance.Enabled ? RuntimePerformanceSampler.MonotonicMs : double.NaN;

        private static void AfterAutoSave(double __state) =>
            RuntimePerformance.EndAutoSave(__state, RuntimePerformanceSampler.MonotonicMs);

        private static void BeforeCleanup(out double __state) =>
            __state = RuntimePerformanceSampler.MonotonicMs;

        private static void AfterCleanup(double __state)
        {
            var tail = RuntimePerformance.CurrentSaveTail;
            if (tail != null && !tail.autoReturned.HasValue)
                tail.cleanupMs = RuntimePerformanceSampler.MonotonicMs - __state;
        }

        private static void BeforeSimulation(out RuntimePerformance.SaveTail __state)
        {
            __state = RuntimePerformance.CurrentSaveTail;
            if (__state?.autoReturned != null) __state.simulationStart = RuntimePerformanceSampler.MonotonicMs;
        }

        private static void AfterSimulation(RuntimePerformance.SaveTail __state)
        {
            if (__state?.simulationStart != null) __state.simulationEnd = RuntimePerformanceSampler.MonotonicMs;
        }

        // 第一次采样时其他模组已加载。只观察已知入口，单个可选入口失效时保留其余统计。
        private static void InstallPhases()
        {
            Harmony hooks = _phaseHooks;
            _phaseHooks = null;
            void Observe(Type type, string method, Phase phase)
            {
                if (type == null) return;
                try
                {
                    MethodInfo target = AccessTools.DeclaredMethod(type, method);
                    if (target == null || Phases.ContainsKey(target)) return;
                    Phases.Add(target, phase);
                    hooks.Patch(target, prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(StartPhase)),
                        postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(EndPhase)));
                }
                catch (Exception error) { ModClass.LogWarning($"主更新计时 {phase} 挂接失败：{error.Message}"); }
            }
            Observe(typeof(MapBox), "updateSimulation", Phase.Simulation);
            Observe(typeof(MapBox), "updateActors", Phase.Actors);
            Observe(typeof(ArmyManager), "update", Phase.Armies);
            Observe(typeof(MapBox), "calcPath", Phase.Path);
            Observe(typeof(MapBox), "updateMapLayers", Phase.MapLayers);
            Observe(typeof(MapBox), "updateCities", Phase.Cities);
            Observe(typeof(MapBox), "updateBuildings", Phase.Buildings);
            Observe(typeof(WorldTilemap), "update", Phase.Tiles);
            Observe(typeof(MapBox), "calculateVisibleObjects", Phase.Visibility);
            Observe(typeof(MapBox), "renderStuff", Phase.Render);
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic) continue;
                Observe(assembly.GetType("Chronicle.ChronicleRecorder"), "Update", Phase.Chronicle);
                Observe(assembly.GetType("Chronicle.ChronicleRecorder"), "saveTo", Phase.ChronicleSave);
                Observe(assembly.GetType("GodTools.Main"), "Update", Phase.GodTools);
                Observe(assembly.GetType("SHToolkit.Main"), "Update", Phase.Toolkit);
                Observe(assembly.GetType("DiplomacyOverhaul.Perf.Perf"), "Tick", Phase.Overhaul);
                Observe(assembly.GetType("WorldBoxTestCompanion.Companion"), "LateUpdate", Phase.Companion);
                Observe(assembly.GetType("寒海的全解锁.Main"), "Update", Phase.Unlock);
            }
            UnityEngine.Debug.Log("[CN_Lineage] 主更新计时挂接：" + string.Join(",", Phases.Values));
        }

        private static void StartPhase(MethodBase __originalMethod, out RuntimePerformance.PhaseTimer __state)
        {
            __state = RuntimePerformance.Enabled && Phases.TryGetValue(__originalMethod, out Phase phase)
                ? RuntimePerformance.StartPhase(phase) : default;
        }

        private static void EndPhase(RuntimePerformance.PhaseTimer __state)
        {
            if (RuntimePerformance.Enabled) __state.Finish(System.Diagnostics.Stopwatch.GetTimestamp());
        }

        private static void BeforeFrame(out long __state)
        {
            if (!RuntimePerformance.Enabled)
            {
                __state = 0;
                return;
            }
            if (_phaseHooks != null)
            {
                try { InstallPhases(); }
                catch (Exception error) { ModClass.LogWarning("主更新计时初始化失败：" + error.Message); }
            }
            __state = System.Diagnostics.Stopwatch.GetTimestamp();
            RuntimePerformance.BeginFrame(
                __state * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }
        private static void Pump(long __state)
        {
            try
            {
                if (__state != 0)
                    RuntimePerformance.Scope("Game.MapBoxUpdate",
                        PerfProbe.Milliseconds(System.Diagnostics.Stopwatch.GetTimestamp() - __state));
            }
            catch (Exception e) { RuntimePerformance.Fault(e); }
            using (PerfProbe.Measure("Diagnostics.RuntimeAuditPump")) RuntimeAuditBridge.Pump();
        }
        private static void Invalidate() { RuntimeAuditBridge.Invalidate(); }
        private static void AfterWarStarted(War __result) { RuntimeAuditBridge.WarStarted(__result); }
        private static void ContextChanged() { RuntimePerformance.ContextChanged(); }
        private static void BeforeKing(KingdomSuccessionRequest pRequest, out RuntimeAuditBridge.Evaluation __state)
        { __state = RuntimeAuditBridge.Begin("kingship", pRequest); }
        private static void AfterKing(KingdomDecision __result, RuntimeAuditBridge.Evaluation __state)
        { RuntimeAuditBridge.End(__state, __result); }
        private static void BeforeChief(ChiefRequest pRequest, out RuntimeAuditBridge.Evaluation __state)
        { __state = RuntimeAuditBridge.Begin("clan_headship", pRequest); }
        private static void AfterChief(ChiefDecision __result, RuntimeAuditBridge.Evaluation __state)
        { RuntimeAuditBridge.End(__state, __result); }
        private static Exception AfterFailure(Exception __exception, RuntimeAuditBridge.Evaluation __state)
        { RuntimeAuditBridge.Fail(__state, __exception); return __exception; }
    }
}
