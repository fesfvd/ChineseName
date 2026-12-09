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
            switch (item.id)
            {
                case "king_diplomacy":
                case "leader_diplomacy":
                case "leader_loyalty":
                case "mood":
                case "clan":
                case "king_rule":
                case "loyalty_baby_king":
                case "opinion_patriarchy":
                case "opinion_matriarchy":
                case "cities":
                    item.calc = _ => 0;
                    break;
                // 原版经 getSpecies/getMainSubspecies 读取太守，改读城市登记。
                case "species":
                    item.calc = SpeciesLoyalty;
                    break;
                case "subspecies":
                    item.calc = SubspeciesLoyalty;
                    break;
                case "connected_to_capital":
                    item.calc = CapitalConnectionLoyalty;
                    break;
            }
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

    private static int SpeciesLoyalty(City city)
    {
        City capital = city?.kingdom?.capital;
        if (capital == null || capital == city) return 0;
        ActorAsset species = city.getFounderSpecies();
        ActorAsset capitalSpecies = capital.getFounderSpecies();
        if (species == null || capitalSpecies == null) return 0;
        return species.id == capitalSpecies.id ? 0 : -25;
    }

    private static int SubspeciesLoyalty(City city)
    {
        City capital = city?.kingdom?.capital;
        if (capital == null || capital == city) return 0;
        ActorAsset species = city.getFounderSpecies();
        ActorAsset capitalSpecies = capital.getFounderSpecies();
        if (species == null || capitalSpecies == null || species.id != capitalSpecies.id) return 0;
        long subspecies = city.getSubspeciesId(species.id);
        long capitalSubspecies = capital.getSubspeciesId(species.id);
        if (subspecies <= 0 || capitalSubspecies <= 0) return 0;
        return subspecies == capitalSubspecies ? 15 : -15;
    }

    private static int CapitalConnectionLoyalty(City city)
    {
        City capital = city?.kingdom?.capital;
        if (capital == null || capital == city) return 0;
        ActorAsset species = city.getFounderSpecies();
        ActorAsset capitalSpecies = capital.getFounderSpecies();
        if (species == null || capitalSpecies == null || species.id != capitalSpecies.id) return 0;
        return city.isConnectedToCapital() ? 20 : -35;
    }

    private static void AddIfMissing(LoyaltyLibrary library, LoyaltyAsset asset)
    {
        foreach (LoyaltyAsset item in library.list) if (item.id == asset.id) return;
        library.add(asset);
    }
}
