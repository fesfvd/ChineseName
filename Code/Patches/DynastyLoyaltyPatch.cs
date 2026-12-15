using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;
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
        LoyaltyAsset culture = null, language = null, religion = null;
        foreach (LoyaltyAsset item in library.list)
        {
            switch (item.id)
            {
                case "culture": culture = item; break;
                case "language": language = item; break;
                case "religion": religion = item; break;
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
                case "supreme_kingdom":
                case "second_best_kingdom":
                    item.calc = _ => 0;
                    break;
                case "new_conquest":
                    item.calc = ConquestLoyalty;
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
        if (culture != null && language != null && religion != null)
            AddIfMissing(library, new LoyaltyAsset { id = "chinese_local_integration", translation_key = "loyalty_local_integration",
                calc = city => IntegrationLoyalty(city, culture, language, religion) });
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

    internal static void RecordTransfer(City city, bool conquered) =>
        city.data.set(DataS.city_conquest_kingdom_id, conquered ? city.kingdom.getID() : -1L);

    private static int ConquestLoyalty(City city)
    {
        if (city?.data == null || city.kingdom == null) return 0;
        city.data.get(DataS.city_conquest_kingdom_id, out long recipient, -1L);
        if (recipient < 0 || recipient != city.kingdom.getID()) return 0;
        int years = Date.getYearsSince(city.data.timestamp_kingdom);
        return years >= 0 && years < 10 ? (10 - years) * 10 : 0;
    }

    private static int IntegrationLoyalty(City city, LoyaltyAsset culture, LoyaltyAsset language, LoyaltyAsset religion)
    {
        if (city?.data == null || city.kingdom?.capital == null || city.kingdom.capital == city) return 0;
        LocalIdentityReading reading = LocalIdentityService.Read(city);
        if (!reading.Known) return 0;
        int species = SpeciesLoyalty(city);
        int subspecies = species == 0 ? SubspeciesLoyalty(city) : 0;
        return LocalAreaLoyaltyCore.IntegrationRelief(reading, language.calc(city), culture.calc(city),
            religion.calc(city), subspecies, species);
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
