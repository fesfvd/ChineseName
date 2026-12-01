using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>复用原版忠诚求和与明细；资产库重建时重新注册，Reload 不叠加同名项。</summary>
public class DynastyLoyaltyPatch : IPatch
{
    internal const string AssetId = "chinese_dynasty_authority";
    internal const string LocaleKey = "loyalty_dynasty_authority";

    public void Initialize()
    {
        var harmony = new Harmony(nameof(DynastyLoyaltyPatch));
        harmony.Patch(AccessTools.Method(typeof(LoyaltyLibrary), nameof(LoyaltyLibrary.init)),
            postfix: new HarmonyMethod(typeof(DynastyLoyaltyPatch), nameof(AfterLibraryInit)));
        Register(AssetManager.loyalty_library);
    }

    private static void AfterLibraryInit(LoyaltyLibrary __instance) { Register(__instance); }

    internal static void Register(LoyaltyLibrary library)
    {
        if (library == null) return;
        foreach (LoyaltyAsset item in library.list) if (item.id == AssetId) return;
        library.add(new LoyaltyAsset { id = AssetId, translation_key = LocaleKey,
            calc = city => DynastyPhaseSystem.LoyaltyFor(city?.kingdom) });
    }
}
