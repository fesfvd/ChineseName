using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>观察原版本次重算的容量来源，供只读分解使用。</summary>
public sealed class RealmCapacityPatch : IPatch
{
    private static bool _initialized;
    private static readonly MethodInfo VanillaCapacity = AccessTools.Method(typeof(Kingdom), nameof(Kingdom.getMaxCities));
    private static readonly MethodInfo EffectiveCapacity = ((Func<Kingdom, int>)RealmCapacityService.CapacityForPlay).Method;

    public void Initialize()
    {
        if (_initialized) return;

        var harmony = new Harmony(nameof(RealmCapacityPatch));
        harmony.Patch(AccessTools.Method(typeof(Actor), "updateStats"),
            prefix: new HarmonyMethod(typeof(RealmCapacityPatch), nameof(BeforeUpdate)),
            postfix: new HarmonyMethod(typeof(RealmCapacityPatch), nameof(AfterUpdate)),
            finalizer: new HarmonyMethod(typeof(RealmCapacityPatch), nameof(FinishUpdate)));
        harmony.Patch(AccessTools.Method(typeof(BaseStats), nameof(BaseStats.normalize)),
            postfix: new HarmonyMethod(typeof(RealmCapacityPatch), nameof(AfterNormalize)));
        var display = new HarmonyMethod(typeof(RealmCapacityPatch), nameof(ReplaceDisplayCapacity));
        harmony.Patch(AccessTools.Method(typeof(KingdomListElement), "show", new[] { typeof(Kingdom) }), transpiler: display);
        harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(KingdomStatsElement), "showContent")),
            transpiler: display);
        harmony.Patch(AccessTools.Method(typeof(SelectedKingdom), "showStatsGeneral", new[] { typeof(Kingdom) }),
            transpiler: display);
        harmony.Patch(AccessTools.Method(typeof(TooltipLibrary), "showKingdom"), transpiler: display);
        _initialized = true;
    }

    private static IEnumerable<CodeInstruction> ReplaceDisplayCapacity(IEnumerable<CodeInstruction> instructions)
    {
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(VanillaCapacity))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = EffectiveCapacity;
            }
            yield return instruction;
        }
    }

    private static void BeforeUpdate(Actor __instance, out RealmCapacityService.StatsFrame __state)
    {
        __state = RealmCapacityService.Begin(__instance);
    }

    private static void AfterNormalize(BaseStats __instance, bool __runOriginal)
    {
        if (__runOriginal) RealmCapacityService.ObserveNormalized(__instance);
    }

    private static void AfterUpdate(Actor __instance, bool __runOriginal)
    {
        if (__runOriginal) RealmCapacityService.Complete(__instance);
    }

    private static Exception FinishUpdate(RealmCapacityService.StatsFrame __state, Exception __exception)
    {
        RealmCapacityService.End(__state);
        return __exception;
    }
}
