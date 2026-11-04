using System.Collections.Generic;
using HarmonyLib;

namespace Chinese_Name;

public class PlotNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(PlotNamePatch)).Patch(
            AccessTools.Method(typeof(Plot), nameof(Plot.newPlot)),
            postfix: new HarmonyMethod(typeof(PlotNamePatch), nameof(set_plot_name)));
    }

    private static void set_plot_name(Plot __instance, Actor pAuthor, PlotAsset pAsset, bool pForced)
    {
        if (__instance == null || __instance.data == null || pAsset == null) return;
        var generator = CN_NameGeneratorLibrary.Instance.get("plot_name");
        if (generator == null) return;
        var parameters = new Dictionary<string, string>();
        parameters["author"] = pAuthor?.getName() ?? string.Empty;
        parameters["city"] = pAuthor?.city?.name ?? string.Empty;
        parameters["kingdom"] = pAuthor?.kingdom?.data.name ?? string.Empty;
        parameters["plot"] = pAsset.getLocaleID()?.Localize() ?? pAsset.id;
        parameters["type"] = pAsset.id ?? string.Empty;
        string name = generator.GenerateName(parameters);
        if (!string.IsNullOrWhiteSpace(name)) __instance.data.name = name;
    }
}
