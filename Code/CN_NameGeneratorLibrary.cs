using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name.utils;

namespace Chinese_Name;

public class CN_NameGeneratorLibrary : AssetLibrary<CN_NameGeneratorAsset>
{
    internal static CN_NameGeneratorLibrary Instance = new();

    private static bool initialized;
    private static readonly HashSet<string> loaded_ids = new();

    public override void init()
    {
        if (initialized) return;
        base.init();
        id = "CN_NameGeneratorLibrary";
        initialized = true;
        ApplyProfile(NameModeSettings.HumanWestern, NameModeSettings.OtherSpeciesAssimilation);
    }

    public static CN_NameGeneratorAsset Get(string pId)
    {
        return Instance.get(pId);
    }

    internal void Reload()
    {
        ApplyProfile(NameModeSettings.HumanWestern, NameModeSettings.OtherSpeciesAssimilation);
    }

    internal void ApplyProfile(bool pHumanWestern, bool pOtherSpeciesAssimilation)
    {
        if (!initialized) return;

        string root = ModClass.Instance.GetDeclaration().FolderPath;

        foreach (string generatorId in loaded_ids)
        {
            dict.Remove(generatorId);
        }
        loaded_ids.Clear();

        LoadDirectory(Path.Combine(root, "name_generators/default"), null);

        var overlayIds = new HashSet<string>();
        if (pHumanWestern)
        {
            overlayIds.UnionWith(new[]
            {
                "human_name",
                "human_city",
                "human_clan",
                "human_culture",
                "human_kingdom",
                "human_lang",
                "human_religion",
                "human_subspecies",
                "family_name"
            });
        }
        if (pOtherSpeciesAssimilation)
        {
            // 第二个开关只覆盖三族人物姓名；城市、王国、文化等对象保持当前 profile。
            overlayIds.Add("elf_name");
            overlayIds.Add("orc_name");
            overlayIds.Add("dwarf_name");
        }

        if (pHumanWestern)
        {
            LoadDirectory(Path.Combine(root, "name_generators/W_西幻"), overlayIds);
        }

        if (pOtherSpeciesAssimilation)
        {
            // 第二个开关使用独立 profile，不依赖 W_西幻；只覆盖三族人物姓名。
            LoadDirectory(Path.Combine(root, "name_generators/中式西幻"),
                          new HashSet<string> { "elf_name", "orc_name", "dwarf_name" });
        }
    }

    public override CN_NameGeneratorAsset get(string pID)
    {
        if (string.IsNullOrEmpty(pID)) return null;
        return dict.TryGetValue(pID, out CN_NameGeneratorAsset asset) ? asset : null;
    }

    public static void SubmitDirectoryToLoad(string pDirectory)
    {
        LoadDirectory(pDirectory, null);
    }

    private static void LoadDirectory(string pDirectory, HashSet<string> pOnlyIds)
    {
        List<List<CN_NameGeneratorAsset>> assetGroups =
            GeneralUtils.DeserializeAllFromResource<List<CN_NameGeneratorAsset>>(pDirectory);

        foreach (List<CN_NameGeneratorAsset> assets in assetGroups)
        {
            foreach (CN_NameGeneratorAsset asset in assets)
            {
                if (pOnlyIds != null && !pOnlyIds.Contains(asset.id)) continue;
                asset.default_template?.ReParse();
                Submit(asset);
            }
        }
    }

    public static void Submit(CN_NameGeneratorAsset pAsset)
    {
        for (int i = 0; i < pAsset.templates.Count; i++)
        {
            var name_template = pAsset.templates[i];
            try
            {
                name_template.Parse();
            }
            catch (Exception e)
            {
                ModClass.LogWarning($"Failed to parse name template '{name_template.raw_format}' in {pAsset.id}");
                ModClass.LogWarning(e.Message);
                ModClass.LogInfo("Just skip it now.");

                pAsset.templates.RemoveAt(i);
                i--;
            }
        }

        if (pAsset.templates.Count == 0)
        {
            ModClass.LogWarning($"No valid name template in {pAsset.id}");
            ModClass.LogInfo("Just skip it now.");
            return;
        }

        if (Instance.dict.ContainsKey(pAsset.id))
        {
            Instance.dict[pAsset.id] = pAsset;
            loaded_ids.Add(pAsset.id);
        }
        else
        {
            Instance.add(pAsset);
            loaded_ids.Add(pAsset.id);
        }

        // 只在原生名称库没有该 ID 时创建占位；已有资源由原生库或其他名称模组管理。
        if (!AssetManager.name_generator.dict.ContainsKey(pAsset.id))
        {
            AssetManager.name_generator.add(new NameGeneratorAsset { id = pAsset.id });
        }
    }
}
