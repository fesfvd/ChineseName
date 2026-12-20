using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

public sealed class VeteranCombatPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        var harmony = new Harmony(nameof(VeteranCombatPatch));
        harmony.Patch(AccessTools.Method(typeof(Actor), "setProfession", new[] { typeof(UnitProfession), typeof(bool) }),
            postfix: new HarmonyMethod(GetType(), nameof(AfterProfession)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "die", new[] { typeof(bool), typeof(AttackType), typeof(bool), typeof(bool) }),
            postfix: new HarmonyMethod(GetType(), nameof(AfterDeath)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "getHit"),
            transpiler: new HarmonyMethod(GetType(), nameof(ObserveHealthChange)));
        _initialized = true;
    }

    private static void AfterProfession(Actor __instance, UnitProfession __0)
    {
        VeteranService.ProfessionChanged(__instance, __0 == UnitProfession.Warrior);
        if (__0 != UnitProfession.Warrior) ClanBranchMigration.QueueReunion(__instance);
    }

    private static void AfterDeath(Actor __instance)
    {
        if (!__instance.isAlive()) VeteranService.ProfessionChanged(__instance, false);
    }

    private static IEnumerable<CodeInstruction> ObserveHealthChange(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        MethodInfo native = AccessTools.Method(typeof(BaseSimObject), nameof(BaseSimObject.changeHealth));
        int index = code.FindIndex(instruction => instruction.Calls(native));
        if (index < 0 || code.FindLastIndex(instruction => instruction.Calls(native)) != index)
            throw new InvalidOperationException("Actor.getHit: expected one native health change");

        // 原版已处理免伤、护甲和取整。截在回调前，避免把反伤、恢复和后续状态变化当作本次扣血。
        CodeInstruction call = code[index];
        var loadAttacker = new CodeInstruction(OpCodes.Ldarg_S, (byte)4);
        loadAttacker.labels.AddRange(call.labels);
        loadAttacker.blocks.AddRange(call.blocks);
        call.labels.Clear();
        call.blocks.Clear();
        call.opcode = OpCodes.Call;
        call.operand = ((Action<Actor, int, BaseSimObject>)ChangeHealth).Method;
        code.Insert(index, loadAttacker);
        return code;
    }

    private static void ChangeHealth(Actor victim, int delta, BaseSimObject source)
    {
        if (delta >= 0 || !(source is Actor attacker))
        {
            victim.changeHealth(delta);
            return;
        }
        int previous = victim.getHealth();
        victim.changeHealth(delta);
        if (victim.getHealth() >= previous) return;
        try { WarLoyaltySystem.RecordCombatDamage(attacker, victim); }
        catch (Exception e) { ModClass.LogWarning("战争投入记录失败：" + e.Message); }
        if (!LineageRules.VETERAN_ENABLED) return;
        try { VeteranService.ObserveDamage(attacker, victim); }
        catch (Exception e) { ModClass.LogWarning("老兵交战记录失败：" + e.Message); }
    }
}
