using System.Collections.Generic;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

public class BookNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(set_book_name)).Patch(AccessTools.Method(typeof(Book), nameof(Book.newBook)),
            postfix: new HarmonyMethod(GetType(), nameof(set_book_name)));
    }
    private static void set_book_name(Book __instance, Actor pByActor, BookTypeAsset pBookType)
    {
        if (__instance == null || __instance.data == null || pBookType == null) return;
        var template_id = pBookType.name_template;
        var generator = NameStyleRuntime.GetGenerator(pByActor?.asset?.id, "book", template_id, out var context);
        if (generator == null) return;

        var para = new Dictionary<string, string>();

        ParameterGetters.GetBookParameterGetter(generator.parameter_getter)(__instance, para);

        string name = NameStyleRuntime.Generate(generator, para, context);
        if (!string.IsNullOrEmpty(name)) __instance.data.name = name;
    }
}