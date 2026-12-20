using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.traits;
using Chinese_Name.constants;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 特质资产的注册与出生禀性的挂点（分则 T1、T3）。
///
/// 时序：本模组的 IPatch.Initialize() 可能早于也可能晚于 AssetManager.init()，
/// 而特质组必须在 AssetManager.trait_groups 建好之后才能 add，
/// 所以两处都调一次 TraitCatalog.Ensure()（按 id 幂等，重复调用无副作用）：
///   1. 加载时直接补一次（晚于资源初始化的情况）；
///   2. AssetManager.init 的 postfix（早于资源初始化的情况）。
///
/// 禀性掷骰挂 Actor.checkTraitMutationOnBirth 的 postfix：
///   原版这条路被亚种 mutation=0 闸死（Actor.cs:9582），文明种族永远不会随机得特质，
///   所以自己掷；挂点上同时覆盖新生儿（BabyMaker.cs:252）与刷出的人物（Actor.cs:1393）。
/// </summary>
public class TraitAssetsPatch : IPatch
{
    private static bool _initialized;
    [ThreadStatic] private static Actor _growingActor;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(TraitAssetsPatch));

        harmony.Patch(AccessTools.Method(typeof(AssetManager), nameof(AssetManager.init)),
            postfix: new HarmonyMethod(GetType(), nameof(on_asset_manager_init)));
        harmony.Patch(AccessTools.Method(typeof(ActorTraitLibrary), nameof(ActorTraitLibrary.linkAssets)),
            postfix: new HarmonyMethod(GetType(), nameof(on_traits_linked)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.checkTraitMutationOnBirth)),
            postfix: new HarmonyMethod(GetType(), nameof(on_trait_mutation_birth)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.addTrait), new[] { typeof(ActorTrait), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeAddTrait)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterAddTrait)));
        Harmony biography = new Harmony(nameof(TraitAssetsPatch) + ".Biography");
        var observeBefore = new HarmonyMethod(GetType(), nameof(BeforeTraitObservation));
        var observeAfter = new HarmonyMethod(GetType(), nameof(AfterTraitObservation));
        biography.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.addTrait), new[] { typeof(ActorTrait), typeof(bool) }),
            prefix: observeBefore, postfix: observeAfter);
        biography.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.removeTrait), new[] { typeof(ActorTrait) }),
            prefix: observeBefore, postfix: observeAfter);
        biography.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.removeTraits), new[] { typeof(ICollection<ActorTrait>) }),
            prefix: observeBefore, postfix: observeAfter);
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.checkTraitMutationGrowUp)),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeGrowUp)),
            finalizer: new HarmonyMethod(GetType(), nameof(AfterGrowUp)));
        harmony.Patch(AccessTools.Method(typeof(TraitTools), nameof(TraitTools.loadTraits)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterLoadTraits)));

        // 模组晚于资源初始化加载时，资源已经建好，直接补一次。
        EnsureAssets();
        _initialized = true;
    }

    private static bool BeforeAddTrait(Actor __instance, ActorTrait __0, ref bool __result)
    {
        // 原版只看待添加资产的互斥表。反向保护宽仁，同时保留原版资产及其互斥组合。
        bool conflicts = __0.id switch
        {
            TraitIds.VANILLA_CRUEL or TraitIds.VANILLA_BLOODLUST => __instance.hasTrait(TraitIds.MERCIFUL),
            TraitIds.STRATEGIST => ReferenceEquals(__instance, _growingActor) &&
                TraitLifecycle.ShouldSkipGrowUpStrategist(__instance),
            TraitIds.MERCIFUL => __instance.hasTrait(TraitIds.VANILLA_CRUEL) || __instance.hasTrait(TraitIds.VANILLA_BLOODLUST),
            TraitIds.DELIBERATE => __instance.hasTrait(TraitIds.RISK_TAKING),
            TraitIds.RISK_TAKING => __instance.hasTrait(TraitIds.DELIBERATE),
            _ => false
        };
        if (!conflicts) return true;
        __result = false;
        return false;
    }

    private static void BeforeGrowUp(Actor __instance, out Actor __state)
    {
        __state = _growingActor;
        _growingActor = __instance;
    }

    private static void AfterGrowUp(Actor __state)
    {
        _growingActor = __state;
    }

    private static void AfterAddTrait(Actor __instance, ActorTrait __0, bool __result)
    {
        if (__result && __0.id == TraitIds.HEGEMON) __instance.addTrait(TraitIds.VANILLA_FIRE_PROOF);
    }

    private static void BeforeTraitObservation(Actor __instance, out int? __state)
    {
        __state = null;
        try { __state = LineageLedger.BeginBiographyTraitChange(__instance); }
        catch (Exception error) { ModClass.LogWarning("[CN_Chronicle] 特质取证失败：" + error.Message); }
    }

    private static void AfterTraitObservation(Actor __instance, int? __state)
    {
        try { LineageLedger.FinishBiographyTraitChange(__instance, __state); }
        catch (Exception error) { ModClass.LogWarning("[CN_Chronicle] 特质变动入账失败：" + error.Message); }
    }

    private static void AfterLoadTraits(Actor __0, List<string> __1)
    {
        if (__1?.Contains(TraitIds.HEGEMON) == true) __0.addTrait(TraitIds.VANILLA_FIRE_PROOF);
    }

    [Hotfixable]
    private static void on_asset_manager_init()
    {
        EnsureAssets();
    }

    /// <summary>
    /// 原版 linkAssets 建完随机池之后再补我们的资产与德行池：
    /// 资产必须在池之前，池的幂等重建在 TraitCatalog.EnsurePools 里。
    /// </summary>
    [Hotfixable]
    private static void on_traits_linked()
    {
        EnsureAssets();
    }

    [Hotfixable]
    private static void on_trait_mutation_birth(Actor __instance)
    {
        try
        {
            TraitLifecycle.RollBirthTraits(__instance);
        }
        catch (Exception pException)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 禀性掷骰失败: " + pException);
        }
    }

    private static void EnsureAssets()
    {
        try
        {
            TraitCatalog.Ensure();
        }
        catch (Exception pException)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 特质注册失败: " + pException);
        }
    }
}
