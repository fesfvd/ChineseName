using System;
using System.Collections.Generic;
using ai.behaviours;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

public sealed class ArmyAffiliationPatch : IPatch
{
    [ThreadStatic] private static CaptureContext _capture;

    private sealed class CaptureContext
    {
        internal City City;
        internal Kingdom Attacker;
        internal bool Protected;
    }

    public void Initialize()
    {
        var harmony = new Harmony(nameof(ArmyAffiliationPatch));
        var finish = AccessTools.Method(typeof(City), "finishCapture", new[] { typeof(Kingdom) });
        harmony.Patch(finish, prefix: Hook(nameof(BeginCapture)), finalizer: Hook(nameof(EndCapture)));
        harmony.Patch(AccessTools.Method(typeof(City), "checkRebelWar"), postfix: Hook(nameof(ProtectCapture)));
        harmony.Patch(AccessTools.Method(typeof(City), "removeSoldiers"), prefix: Hook(nameof(FilterCaptureCleanup)));
        harmony.Patch(AccessTools.Method(typeof(City), "forceUnitsIntoThisKingdom"),
            prefix: Hook(nameof(FilterCaptureResidents)));
        harmony.Patch(AccessTools.Method(typeof(City), "updateCapture", new[] { typeof(float) }),
            prefix: Hook(nameof(ObserveCapturePressure)));
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.destroyCity)), prefix: Hook(nameof(ProtectDestroyedCity)));
        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.decreaseHappinessFromRazedCity)),
            prefix: Hook(nameof(ProtectRazedCity)));
        harmony.Patch(AccessTools.Method(typeof(Army), nameof(Army.getKingdom)), prefix: Hook(nameof(ReadDetachedKingdom)));
        harmony.Patch(AccessTools.Method(typeof(BehCheckCityActorArmyGroup), nameof(BehCheckCityActorArmyGroup.execute)),
            prefix: Hook(nameof(KeepHostedArmy)));
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.checkIfWarriorStillOk)),
            prefix: Hook(nameof(KeepHostedWarrior)));
    }

    private static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(ArmyAffiliationPatch), name);

    private static void BeginCapture(City __instance, Kingdom __0, out CaptureContext __state)
    {
        __state = _capture;
        _capture = new CaptureContext { City = __instance, Attacker = __0 };
    }

    private static void EndCapture(CaptureContext __state) => _capture = __state;

    private static void ProtectCapture(City __instance, Kingdom __0, ListPool<War> __1, bool __result)
    {
        // checkRebelWar receives the final owner, including cities restored to an ally.
        CaptureContext context = _capture;
        Kingdom owner = __instance.kingdom;
        if (!LineageLedger.WorldReady || context?.City != __instance || __result ||
            __0 == null || __0 == owner || !IsOrdinaryWar(context.Attacker, owner, __1)) return;
        ArmyAffiliationService.PreserveForCityLoss(__instance);
        context.Protected = true;
    }

    private static void FilterCaptureCleanup(City __instance, Dictionary<UnitProfession, List<Actor>> ____professions_dict)
    {
        if (_capture?.City != __instance || !_capture.Protected) return;
        if (____professions_dict.TryGetValue(UnitProfession.Warrior, out List<Actor> warriors))
            ArmyAffiliationService.FilterFormerResidents(__instance, warriors);
    }

    private static void FilterCaptureResidents(City __instance, List<Actor> __0, bool __2)
    {
        if (_capture?.City == __instance && _capture.Protected && !__2)
            ArmyAffiliationService.FilterFormerResidents(__instance, __0);
    }

    private static void ObserveCapturePressure(City __instance, Dictionary<Kingdom, int> ____capturing_units)
    {
        if (!LineageLedger.WorldReady) return;
        // Zone recount has already populated this dictionary. Check the previous observation,
        // since the dictionary is cleared and rebuilt each zone tick even during one siege.
        ArmyAffiliationService.ObserveThreat(__instance, __instance.isGettingCaptured(),
            ____capturing_units, HasOrdinaryAttack);
    }

    private static bool HasOrdinaryAttack(Kingdom owner, Dictionary<Kingdom, int> attackers)
    {
        foreach (var entry in attackers)
        {
            Kingdom attacker = entry.Key;
            if (entry.Value > 0 && attacker != owner && IsOrdinaryWar(attacker, owner, attacker.getWars(false)))
                return true;
        }
        return false;
    }

    private static bool IsOrdinaryWar(Kingdom attacker, Kingdom owner, IEnumerable<War> wars)
    {
        if (attacker == null || owner == null) return false;
        bool ordinary = false;
        foreach (War war in wars)
        {
            if (war == null || war.hasEnded() || !war.isInWarWith(attacker, owner)) continue;
            if (war.getAsset()?.rebellion == true || ImperialSystem.IsOrthodoxWar(war) ||
                RestorationUnionSystem.HasWarPurpose(war, war.main_attacker, war.main_defender)) return false;
            if (war.getAsset() == WarTypeLibrary.normal) ordinary = true;
        }
        return ordinary;
    }

    private static void ProtectDestroyedCity(City __instance)
    {
        if (LineageLedger.WorldReady) ArmyAffiliationService.PreserveForCityLoss(__instance);
    }

    private static void ProtectRazedCity(Kingdom __instance, City __0)
    {
        // In CityBehCheckDestruction this is the first effect after all razing conditions pass.
        if (!LineageLedger.WorldReady || __0?.kingdom != __instance) return;
        Kingdom attacker = __0.getCapturingKingdom();
        if (attacker != null && IsOrdinaryWar(attacker, __instance, attacker.getWars(false)))
        {
            ArmyAffiliationService.PreserveForCityLoss(__0);
            ArmyAffiliationService.FilterFormerResidents(__0, __0.units);
        }
    }

    private static bool ReadDetachedKingdom(Army __instance, ref Kingdom __result)
    {
        if (!ArmyAffiliationService.TryReadDetachedKingdom(__instance, out Kingdom kingdom)) return true;
        __result = kingdom;
        return false;
    }

    private static bool KeepHostedArmy(Actor __0, ref BehResult __result)
    {
        if (!ArmyAffiliationService.IsHostedWarrior(__0)) return true;
        __result = BehResult.Continue;
        return false;
    }

    private static bool KeepHostedWarrior(City __instance, Actor __0,
        Dictionary<UnitProfession, List<Actor>> ____professions_dict, ref bool __result)
    {
        if (__0?.city != __instance || !__0.isWarrior()) return true;
        if (!ArmyAffiliationService.IsHostedWarrior(__0))
        {
            int current = __instance.status.warriors_current;
            int slots = __instance.status.warrior_slots;
            if (current <= slots || !__instance.hasEnoughFoodForArmy() ||
                !____professions_dict.TryGetValue(UnitProfession.Warrior, out List<Actor> warriors) ||
                ArmyAffiliationService.IsLocalRosterOverLimit(__instance, warriors, current, slots)) return true;
        }
        __result = true;
        return false;
    }
}
