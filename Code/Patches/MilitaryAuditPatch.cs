using System;
using System.Reflection;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>Independent observer around actual game operations. Finalizers always preserve exceptions.</summary>
public sealed class MilitaryAuditPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        var harmony = new Harmony(nameof(MilitaryAuditPatch));
        harmony.UnpatchSelf();
        try
        {
            Hook(harmony, typeof(ArmyAffiliationService).GetMethod(nameof(ArmyAffiliationService.PreserveForCityLoss),
                BindingFlags.Static | BindingFlags.NonPublic),
                nameof(BeforeLoss), nameof(AfterTransaction));
            Hook(harmony, typeof(ArmyAffiliationService).GetMethod("Register", BindingFlags.Static | BindingFlags.NonPublic),
                nameof(BeforeRegistry), nameof(AfterTransaction));
            Hook(harmony, AccessTools.Method(typeof(City), "finishCapture", new[] { typeof(Kingdom) }),
                nameof(BeforeCapture), nameof(AfterTransaction));
            Hook(harmony, AccessTools.Method(typeof(Army), nameof(Army.setCaptain), new[] { typeof(Actor), typeof(bool) }),
                nameof(BeforeCaptain), nameof(AfterCaptain));
            Hook(harmony, AccessTools.Method(typeof(SaveManager), "saveWorldToDirectory",
                new[] { typeof(string), typeof(bool), typeof(bool) }), nameof(BeforeSave), nameof(AfterSave));
            Hook(harmony, AccessTools.Method(typeof(SaveManager), nameof(SaveManager.getMapFromPath),
                new[] { typeof(string), typeof(bool) }), nameof(BeforeMapRead), nameof(AfterMapRead));
            Hook(harmony, AccessTools.Method(typeof(SaveManager), "loadData", new[] { typeof(SavedMap), typeof(string) }),
                nameof(BeforeLoad), nameof(AfterLoad));
            harmony.Patch(typeof(ArmyMapLabelPatch).GetMethod("SetArmyLabel", BindingFlags.Static | BindingFlags.NonPublic),
                postfix: new HarmonyMethod(typeof(MilitaryAuditPatch), nameof(AfterLabel)));
            harmony.Patch(AccessTools.Method(typeof(MapBox), nameof(MapBox.generateNewMap)),
                prefix: new HarmonyMethod(typeof(MilitaryAuditPatch), nameof(BeforeNewWorld)));
            MilitaryAuditService.HooksInstalled();
            _initialized = true;
            UnityEngine.Debug.Log("[CN_MilitaryAudit] installed: city-loss / capture / registry / captain / save / load / label");
        }
        catch { harmony.UnpatchSelf(); throw; }
    }

    private static void Hook(Harmony harmony, MethodInfo target, string before, string after)
    {
        if (target == null) throw new MissingMethodException("military audit target");
        harmony.Patch(target,
            prefix: new HarmonyMethod(typeof(MilitaryAuditPatch), before) { priority = Priority.First + 1 },
            finalizer: new HarmonyMethod(typeof(MilitaryAuditPatch), after) { priority = Priority.Last - 1 });
    }

    private static void BeforeLoss(City __0, out MilitaryAuditService.Transaction __state) =>
        __state = MilitaryAuditService.Begin("city-loss", __0);
    private static void BeforeCapture(City __instance, Kingdom __0, out MilitaryAuditService.Transaction __state)
    {
        __state = MilitaryAuditService.Begin("capture", __instance);
        if (__state != null) __state.Context["captorKingdomId"] = __0?.data?.id ?? -1;
    }
    private static void BeforeRegistry(Army __0, out MilitaryAuditService.Transaction __state) =>
        __state = MilitaryAuditService.Begin("registry-transfer", army: __0);
    private static Exception AfterTransaction(Exception __exception, MilitaryAuditService.Transaction __state)
    {
        MilitaryAuditService.End(__state, __exception);
        return __exception;
    }
    private static void BeforeCaptain(Army __instance, Actor __0, bool __1, out MilitaryAuditService.Transaction __state) =>
        __state = MilitaryAuditService.CaptainBegin(__instance, __1);
    private static Exception AfterCaptain(Army __instance, Exception __exception, MilitaryAuditService.Transaction __state)
    {
        MilitaryAuditService.CaptainEnd(__state, __instance, __exception);
        return __exception;
    }
    private static void BeforeSave(string __0, bool __1, out MilitaryAuditService.Transaction __state) =>
        __state = MilitaryAuditService.BeginSave(__0, __1);
    private static Exception AfterSave(Exception __exception, MilitaryAuditService.Transaction __state)
    {
        MilitaryAuditService.EndSave(__state, __exception);
        return __exception;
    }
    private static void BeforeMapRead(string __0, bool __1, out MilitaryAuditService.Transaction __state) =>
        __state = MilitaryAuditService.BeginMapRead(__0, __1);
    private static Exception AfterMapRead(SavedMap __result, Exception __exception, MilitaryAuditService.Transaction __state)
    {
        MilitaryAuditService.EndMapRead(__state, __result, __exception);
        return __exception;
    }
    private static void BeforeLoad(SavedMap __0, string __1) => MilitaryAuditService.PrepareLoad(__1, __0);
    private static Exception AfterLoad(Exception __exception)
    {
        MilitaryAuditService.CancelLoad(__exception);
        return __exception;
    }
    private static void BeforeNewWorld() => MilitaryAuditService.NewWorld();
    private static void AfterLabel(UnityEngine.TextMesh __0, Army __2)
    {
        try
        {
            MilitaryAuditService.LabelObservation label = MilitaryAuditService.LabelDrawn(__2);
            if (label == null) return;
            UnityEngine.Renderer renderer = __0.GetComponent<UnityEngine.Renderer>();
            label.MeshId = __0.GetInstanceID();
            label.Text = __0.text;
            label.Active = __0.gameObject.activeInHierarchy;
            label.RendererEnabled = renderer != null && renderer.enabled;
            label.Visible = renderer != null && renderer.isVisible;
            label.X = __0.transform.position.x;
            label.Y = __0.transform.position.y;
            label.Complete = true;
        }
        catch (Exception error) { MilitaryAuditService.DiagnosticFault(error); }
    }
}
