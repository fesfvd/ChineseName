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
    /// 按王国种族模板重新生成国号并写入；模板缺失时回退人类模板，再缺失则保持原名。
    /// 建国时原版已先给过一个随机名，那次覆盖不是历史改名，只记首次观测。
    /// </summary>
    public static void RenameKingdom(Kingdom pKingdom, bool pFounding = false)
    {
        if (pKingdom == null || pKingdom.data == null) return;

        string template_id = ResolveTemplateId(pKingdom);

        var generator = CN_NameGeneratorLibrary.Instance.get(template_id);
        if (generator == null)
        {
            template_id = "human_kingdom";
            generator = CN_NameGeneratorLibrary.Instance.get(template_id);
        }
        if (generator == null) return;

        var para = new Dictionary<string, string>();
        ParameterGetters.GetKingdomParameterGetter(generator.parameter_getter)(pKingdom, para);

        string name = generator.GenerateName(para);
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
        // getActorAsset 取自现任国王（建国时即开国之君），改朝后即新太祖；取不到回退人类模板。
        ActorAsset asset = pKingdom.getActorAsset();
        if (asset != null && !string.IsNullOrEmpty(asset.id))
        {
            return asset.id + "_kingdom";
        }

        return "human_kingdom";
    }
}
