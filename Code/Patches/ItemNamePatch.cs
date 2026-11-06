using System.Collections.Generic;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

public class ItemNamePatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ItemNamePatch));
        harmony.Patch(
            AccessTools.Method(typeof(ItemManager), nameof(ItemManager.checkModName)),
            postfix: new HarmonyMethod(AccessTools.Method(GetType(), nameof(set_item_name))));
        harmony.Patch(
            AccessTools.Method(typeof(ItemManager), nameof(ItemManager.generateModsFor)),
            postfix: new HarmonyMethod(AccessTools.Method(GetType(), nameof(ensure_item_name))));
    }

    [Hotfixable]
    private static void set_item_name(ItemManager __instance, Item pItem, ItemModAsset pModAsset, EquipmentAsset pItemAsset, Actor pActor, ref string pName)
    {
        if (pModAsset == null || pModAsset.quality != Rarity.R3_Legendary) return;
        if (pItem == null || pItemAsset == null) return;

        string name = generate_chinese_item_name(pItem, pItemAsset, pActor);
        if (!string.IsNullOrWhiteSpace(name)) pName = name;
    }

    private static string generate_chinese_item_name(Item pItem, EquipmentAsset pItemAsset, Actor pActor)
    {
        const int maxAttempts = 20;
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            string templateId = pItemAsset.getRandomNameTemplate(pActor);
            var generator = CN_NameGeneratorLibrary.Instance.get(templateId);
            if (generator == null)
            {
                templateId = get_fallback_weapon_template(pItemAsset);
                generator = CN_NameGeneratorLibrary.Instance.get(templateId);
            }
            if (generator == null) continue;

            var parameters = new Dictionary<string, string>();
            ParameterGetters.GetItemParameterGetter(generator.parameter_getter)(pItem.data, pItemAsset, pActor, parameters);
            string name = generator.GenerateName(parameters);
            if (!string.IsNullOrWhiteSpace(name)) return name;
        }
        return null;
    }

    private static string get_fallback_weapon_template(EquipmentAsset pItemAsset)
    {
        if (pItemAsset == null || pItemAsset.equipment_type != EquipmentType.Weapon) return null;
        string assetId = pItemAsset.id ?? string.Empty;
        if (assetId.Contains("bow")) return "bow_name";
        if (assetId.Contains("axe")) return "axe_name";
        if (assetId.Contains("hammer")) return "hammer_name";
        if (assetId.Contains("spear")) return "spear_name";
        if (assetId.Contains("sword")) return "sword_name";
        return "sword_name";
    }

    [Hotfixable]
    private static void ensure_item_name(Item pItem, int pTries, Actor pActor, bool pAddName)
    {
        if (!pAddName || pItem == null) return;

        bool hasLegendaryMod = false;
        foreach (string modifierId in pItem.data.modifiers)
        {
            var modifier = AssetManager.items_modifiers.get(modifierId);
            if (modifier != null && modifier.quality == Rarity.R3_Legendary)
            {
                hasLegendaryMod = true;
                break;
            }
        }
        if (!hasLegendaryMod) return;

        EquipmentAsset itemAsset = pItem.getAsset();
        if (itemAsset == null) return;

        string name = generate_chinese_item_name(pItem, itemAsset, pActor);
        if (!string.IsNullOrWhiteSpace(name)) pItem.data.name = name;
    }
}
