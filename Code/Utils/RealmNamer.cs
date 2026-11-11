using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.utils;

/// <summary>
/// 国号生成的唯一入口。原版在 newCivKingdom 时起一次国号（KingdomNamePatch 接管）；
/// P3 改朝（宪法 11.9.1(1)）时由 SuccessionEffects 再调一次，换掉旧朝国号。
/// 模板与参数取值与建国完全同源，保证改出来的名字像同一个文化的国家。
/// </summary>
internal static class RealmNamer
{
    /// <summary>
    /// 按王国原始种族的有效方案重新生成国号；资源缺失时保持原名。
    /// 建国时原版已先给过一个随机名，那次覆盖不是历史改名，只记首次观测。
    /// </summary>
    public static void RenameKingdom(Kingdom pKingdom, bool pFounding = false)
    {
        if (pKingdom == null || pKingdom.data == null) return;

        string template_id = ResolveTemplateId(pKingdom);

        string race = pKingdom.data.original_actor_asset;
        var generator = NameStyleRuntime.GetGenerator(race, "kingdom", template_id, out var context);
        if (generator == null && context == null) generator = CN_NameGeneratorLibrary.Instance.get("human_kingdom");
        if (generator == null) return;

        var para = new Dictionary<string, string>();
        ParameterGetters.GetKingdomParameterGetter(generator.parameter_getter)(pKingdom, para);

        string name = NameStyleRuntime.Generate(generator, para, context);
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

    private static string ResolveTemplateId(Kingdom pKingdom)
    {
        string race = pKingdom.data.original_actor_asset;
        return string.IsNullOrEmpty(race) ? "human_kingdom" : race + "_kingdom";
    }
}
