using Chinese_Name.constants;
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
        foreach (LoyaltyAsset item in library.list)
        {
            if (item.id == "king_diplomacy")
                item.calc = city => RulerPrestigeService.Governance(city?.kingdom?.king);
            else if (item.id == "leader_diplomacy")
                item.calc = city => -RulerPrestigeService.Governance(city?.leader);
            else if (item.id == "king_rule")
            {
                item.translation_key = "loyalty_ruler_prestige";
                item.calc = city => RulerPrestigeService.Read(city?.kingdom) / 2;
            }
            else if (item.id == "cities")
                item.calc = city => RealmCapacityService.OverCapacityLoyalty(city);
        }
        AddIfMissing(library, new LoyaltyAsset { id = AssetId, translation_key = LocaleKey,
            calc = city => DynastyPhaseSystem.LoyaltyFor(city?.kingdom) });
        AddIfMissing(library, new LoyaltyAsset { id = "chinese_imperial_title", translation_key = "loyalty_imperial_title",
            calc = city => DynastyPhaseSystem.ImperialLoyaltyFor(city?.kingdom) });
        AddIfMissing(library, new LoyaltyAsset { id = "chinese_imperial_pacification", translation_key = "loyalty_imperial_pacification",
            calc = city => DynastyPhaseSystem.PacificationLoyaltyFor(city?.kingdom) });
        AddIfMissing(library, new LoyaltyAsset { id = "chinese_war_victory", translation_key = "loyalty_war_victory",
            calc = city => LineageRules.WAR_LOYALTY_ENABLED ? WarLoyaltySystem.ReadVictory(city?.kingdom).Points : 0 });
        AddIfMissing(library, new LoyaltyAsset { id = "chinese_war_pressure", translation_key = "loyalty_war_pressure",
            calc = city => LineageRules.WAR_LOYALTY_ENABLED ? WarLoyaltySystem.ReadPressure(city?.kingdom) ?? 0 : 0 });
    }

    private static void AddIfMissing(LoyaltyLibrary library, LoyaltyAsset asset)
    {
        foreach (LoyaltyAsset item in library.list) if (item.id == asset.id) return;
        library.add(asset);
    }
}
