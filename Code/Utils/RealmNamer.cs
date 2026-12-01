using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.utils;

/// <summary>
/// 国号生成的唯一入口。原版在 newCivKingdom 时起一次国号（KingdomNamePatch 接管）；
/// 宪法 v1.34 起改朝不动国号（10.8.7–10.8.8），SuccessionEffects 不再调用本类；
/// 国号若要改，走独立的改名事件。模板与参数取值与建国完全同源。
/// </summary>
internal static class RealmNamer
{
    /// <summary>
    /// 按王国原始种族的有效方案重新生成国号；资源缺失时保持原名。
    /// 建国时原版已先给过一个随机名，那次覆盖不是历史改名，只记首次观测。
    /// </summary>
    public static void RenameKingdom(Kingdom pKingdom, bool pFounding = false, Actor pFounder = null)
    {
        if (pKingdom == null || pKingdom.data == null) return;

        string restoredName;
        if (pFounding && RestorationSystem.TryFoundingName(pKingdom, pFounder, out restoredName))
        {
            pKingdom.data.name = restoredName;
            LineageLedger.ObserveCountry(pKingdom.getID(), restoredName);
            return;
        }

        string name = GenerateName(pKingdom);
        if (string.IsNullOrWhiteSpace(name)) return;

        string old_name = pKingdom.data.name ?? string.Empty;
        pKingdom.data.name = name;

        if (pFounding)
        {
            LineageLedger.ObserveCountry(pKingdom.getID(), name);
            return;
        }

        LineageLedger.RecordCountryRenamed(pKingdom.getID(), old_name, name,
            Date.getCurrentYear(), "改朝换号");
    }

    internal static string GenerateName(Kingdom kingdom, Predicate<string> accept = null)
    {
        string race = kingdom.data.original_actor_asset;
        var generator = NameStyleRuntime.GetGenerator(race, "kingdom", ResolveTemplateId(kingdom), out var context);
        if (generator == null && context == null) generator = CN_NameGeneratorLibrary.Instance.get("human_kingdom");
        if (generator == null) return null;

        var parameters = new Dictionary<string, string>();
        ParameterGetters.GetKingdomParameterGetter(generator.parameter_getter)(kingdom, parameters);
        int attempts = accept == null ? 1 : 12;
        for (int i = 0; i < attempts; i++)
        {
            string name = NameStyleRuntime.Generate(generator, parameters, context);
            if (!string.IsNullOrWhiteSpace(name) && (accept == null || accept(name))) return name;
        }
        return null;
    }

    private static string ResolveTemplateId(Kingdom pKingdom)
    {
        string race = pKingdom.data.original_actor_asset;
        return string.IsNullOrEmpty(race) ? "human_kingdom" : race + "_kingdom";
    }
}
