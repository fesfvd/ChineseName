using System;
using Chinese_Name.constants;
using Chinese_Name.traits;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>分则 T3.9。利用当前命中保留攻击来源，状态与位移入口只拦战斗控制。</summary>
public sealed class HegemonCombatPatch : IPatch
{
    private static bool _initialized;
    private static readonly AccessTools.StructFieldRef<AttackData, int> AttackTargets =
        AccessTools.StructFieldRefAccess<AttackData, int>(nameof(AttackData.targets));
    private static readonly AccessTools.StructFieldRef<AttackData, float> AttackRadius =
        AccessTools.StructFieldRefAccess<AttackData, float>(nameof(AttackData.area_of_effect));

    [ThreadStatic] private static Actor _protectedHitTarget;
    [ThreadStatic] private static bool _combatForce;
    [ThreadStatic] private static Actor _dodgingActor;

    public void Initialize()
    {
        if (_initialized) return;
        var harmony = new Harmony(nameof(HegemonCombatPatch));
        harmony.Patch(AccessTools.Method(typeof(MapBox), nameof(MapBox.newAttack)),
            prefix: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(BeforeAttack)));
        harmony.Patch(AccessTools.Method(typeof(MapBox), "applyAttack"),
            prefix: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(BeforeHit)),
            finalizer: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(AfterHit)));
        harmony.Patch(AccessTools.Method(typeof(MapBox), nameof(MapBox.applyForceOnTile)),
            prefix: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(BeforeAreaForce)),
            finalizer: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(AfterCombatForce)));
        harmony.Patch(AccessTools.Method(typeof(StatusLibrary), "checkPossessedAttackRight"),
            prefix: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(BeforePossessedKick)),
            finalizer: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(AfterCombatForce)));
        harmony.Patch(AccessTools.Method(typeof(CombatActionLibrary), "doDodgeAction"),
            prefix: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(BeforeDodge)),
            finalizer: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(AfterDodge)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.addForce)),
            prefix: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(AllowForce)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.makeStunned)),
            prefix: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(AllowControl)));
        harmony.Patch(AccessTools.Method(typeof(BaseSimObject), "addStatusEffect",
                new[] { typeof(StatusAsset), typeof(float), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(HegemonCombatPatch), nameof(BeforeStatus)));
        _initialized = true;
    }

    private static bool IsHegemon(Actor actor) => actor != null && actor.hasTrait(TraitIds.HEGEMON);

    private static void BeforeAttack(ref AttackData pData)
    {
        if (pData.attack_type != AttackType.Weapon || pData.is_projectile ||
            !IsHegemon(pData.initiator?.a)) return;

        // 在本次结算的快照上改值，保持既有暴击骰、武器和人物属性。
        HegemonCombat.ApplyMeleeReach(ref AttackTargets(ref pData), ref AttackRadius(ref pData));
    }

    private static void BeforeHit(BaseSimObject pTargetToCheck, out Actor __state)
    {
        __state = _protectedHitTarget;
        Actor actor = pTargetToCheck?.a;
        _protectedHitTarget = IsHegemon(actor) ? actor : null;
    }

    private static void AfterHit(Actor __state) => _protectedHitTarget = __state;

    private static void BeforeAreaForce(BaseSimObject pByWho, out bool __state)
    {
        __state = _combatForce;
        _combatForce = pByWho?.a != null;
    }

    private static void BeforePossessedKick(out bool __state)
    {
        __state = _combatForce;
        _combatForce = true;
    }

    private static void AfterCombatForce(bool __state) => _combatForce = __state;

    private static void BeforeDodge(Actor __0, out Actor __state)
    {
        __state = _dodgingActor;
        _dodgingActor = __0;
    }

    private static void AfterDodge(Actor __state) => _dodgingActor = __state;

    private static bool AllowForce(Actor __instance) =>
        _dodgingActor == __instance || AllowControl(__instance);

    private static bool AllowControl(Actor __instance) =>
        _protectedHitTarget != __instance && (!_combatForce || !IsHegemon(__instance));

    private static bool BeforeStatus(BaseSimObject __instance, StatusAsset pStatusAsset, ref bool __result)
    {
        if (pStatusAsset.id != "stunned" && pStatusAsset.id != "frozen") return true;
        Actor actor = __instance.a;
        if (actor == null || AllowControl(actor)) return true;
        __result = false;
        return false;
    }
}
