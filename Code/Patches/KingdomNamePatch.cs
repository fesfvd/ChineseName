using System.Collections.Generic;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

public class KingdomNamePatch : IPatch
{
    public void Initialize()
    {
        //KingdomSetupListener.RegisterHandler(new RenameKingdom());
        new Harmony(nameof(set_kingdom_name)).Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.newCivKingdom)),
            postfix: new HarmonyMethod(AccessTools.Method(GetType(), nameof(set_kingdom_name))));
        new Harmony(nameof(set_kingdom_motto)).Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.getMotto)),
            prefix: new HarmonyMethod(AccessTools.Method(GetType(), nameof(set_kingdom_motto))));
    }
    [Hotfixable]
private static void set_kingdom_name(Kingdom __instance, Actor pActor)
{
    if (__instance == null || pActor == null || pActor.asset == null) return;
    string race_id = pActor.asset.id;
    string template_id = $"{race_id}_kingdom";
    
    // 添加回退检测（替换现有逻辑）
    if (CN_NameGeneratorLibrary.Instance.get(template_id) == null)
    {
        template_id = "human_kingdom"; // 直接回退到人类国家模板
    }

    var generator = CN_NameGeneratorLibrary.Instance.get(template_id);
    if (generator == null) 
    {
        generator = CN_NameGeneratorLibrary.Instance.get("human_kingdom");
        if(generator == null) return;
    }

        var para = new Dictionary<string, string>();

        ParameterGetters.GetKingdomParameterGetter(generator.parameter_getter)(__instance, para);

        __instance.data.name = generator.GenerateName(para);
    }
    private static bool set_kingdom_motto(Kingdom __instance)
    {
        if (__instance == null || __instance.data == null) return true;
        if (!string.IsNullOrWhiteSpace(__instance.data.motto)) return true;
        var generator = CN_NameGeneratorLibrary.Instance.get("kingdom_mottos");
        if (generator == null) return true;

        var para = new Dictionary<string, string>();

        ParameterGetters.GetKingdomParameterGetter(generator.parameter_getter)(__instance, para);

        __instance.data.motto = generator.GenerateName(para);
        return true;
    }
/*
    class RenameKingdom : KingdomSetupHandler
    {
        public override void Handle(Kingdom pKingdom, bool pCiv)
        {
            if (!pCiv) return;
            if (!string.IsNullOrWhiteSpace(pKingdom.data.name)) return;

            string name_generator_id = "human_kingdom";
            if (pKingdom.race == null)
            {
                ModClass.LogWarning(
                    $"No found race for kingdom {pKingdom.id} at {pKingdom.location}, use default name generator(human).");
            }
            else
            {
                name_generator_id = pKingdom.race.name_template_kingdom;
            }

            var asset = CN_NameGeneratorLibrary.Instance.get(name_generator_id);
            if (asset == null) return;

            var para = new Dictionary<string, string>();

            ParameterGetters.GetKingdomParameterGetter(asset.parameter_getter)(pKingdom, para);

            pKingdom.data.name = asset.GenerateName(para);
        }
    }*/
}