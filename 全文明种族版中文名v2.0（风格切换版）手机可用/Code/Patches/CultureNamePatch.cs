using System.Collections.Generic;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

public class CultureNamePatch : IPatch
{
    public void Initialize()
    {
        //CultureCreateListener.RegisterHandler(new RenameCulture());
        new Harmony(nameof(set_culture_name)).Patch(AccessTools.Method(typeof(Culture), nameof(Culture.createCulture)),
            postfix: new HarmonyMethod(GetType(), nameof(set_culture_name)));

    }

    private static void set_culture_name(Culture __instance, Actor pActor)
    {
        if (__instance == null || pActor == null || pActor.asset == null) return;
        string race_id = pActor.asset.id;
        string template_id = $"{race_id}_culture";

        // 添加回退检测
        if (CN_NameGeneratorLibrary.Instance.get(template_id) == null)
        {
            template_id = "human_culture"; // 回退到人类文化模板
        }
        var generator = CN_NameGeneratorLibrary.Instance.get(template_id);
        if (generator == null)
        {
            generator = CN_NameGeneratorLibrary.Instance.get("human_culture");
            if(generator == null) return;
        }

        var para = new Dictionary<string, string>();

        ParameterGetters.GetCultureParameterGetter(generator.parameter_getter)(__instance, para);
        __instance.data.name = generator.GenerateName(para);

    }

}