using System;
using Chinese_Name.traits;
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
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(TraitAssetsPatch));

        harmony.Patch(AccessTools.Method(typeof(AssetManager), nameof(AssetManager.init)),
            postfix: new HarmonyMethod(GetType(), nameof(on_asset_manager_init)));
        harmony.Patch(AccessTools.Method(typeof(ActorTraitLibrary), nameof(ActorTraitLibrary.linkAssets)),
            postfix: new HarmonyMethod(GetType(), nameof(on_traits_linked)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.checkTraitMutationOnBirth)),
            postfix: new HarmonyMethod(GetType(), nameof(on_trait_mutation_birth)));

        // 模组晚于资源初始化加载时，资源已经建好，直接补一次。
        EnsureAssets();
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
