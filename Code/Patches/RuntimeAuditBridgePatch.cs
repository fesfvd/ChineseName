using System;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name
{
    /// <summary>Independent observer; no changes to succession inputs, output, or game control.</summary>
    public sealed class RuntimeAuditBridgePatch : IPatch
    {
        private static bool _initialized;
        public void Initialize()
        {
            if (_initialized) return;
            var harmony = new Harmony(nameof(RuntimeAuditBridgePatch));
            // Clean up our own partial registration if a previous initialization failed.
            harmony.UnpatchSelf();
            try
            {
                harmony.Patch(AccessTools.Method(typeof(MapBox), "Update"),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(Pump)));
                harmony.Patch(AccessTools.Method(typeof(MapBox), "generateNewMap"),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(Invalidate)) { priority = Priority.First });
                harmony.Patch(AccessTools.Method(typeof(SaveManager), "loadData"),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(Invalidate)) { priority = Priority.First });
                harmony.Patch(typeof(SuccessionKernel).GetMethod(nameof(SuccessionKernel.SelectKing)),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(BeforeKing)),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterKing)),
                    finalizer: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterFailure)));
                harmony.Patch(typeof(SuccessionKernel).GetMethod(nameof(SuccessionKernel.SelectChief)),
                    prefix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(BeforeChief)),
                    postfix: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterChief)),
                    finalizer: new HarmonyMethod(typeof(RuntimeAuditBridgePatch), nameof(AfterFailure)));
                RuntimeAuditBridge.Initialize();
                _initialized = true;
            }
            catch { harmony.UnpatchSelf(); throw; }
        }
        private static void Pump() { RuntimeAuditBridge.Pump(); }
        private static void Invalidate() { RuntimeAuditBridge.Invalidate(); }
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
