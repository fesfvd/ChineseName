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
    private static readonly Dictionary<string, Dictionary<string, CN_NameGeneratorAsset>> profiles = new();

    public override void init()
    {
        if (initialized) return;
        base.init();
        id = "CN_NameGeneratorLibrary";
        initialized = true;
        Reload();
    }

    public static CN_NameGeneratorAsset Get(string pId)
    {
        return Instance.get(pId);
    }

    internal void Reload()
    {
        if (!initialized) return;
        foreach (string generatorId in loaded_ids) dict.Remove(generatorId);
        loaded_ids.Clear();
        profiles.Clear();
        string root = Path.Combine(ModClass.Instance.GetDeclaration().FolderPath, "name_generators");
        foreach (string profile in new[] { "default", "写实", "W_西幻", "中式西幻" })
        {
            var assets = new Dictionary<string, CN_NameGeneratorAsset>();
            profiles[profile] = assets;
            var groups = GeneralUtils.DeserializeAllFromResource<List<CN_NameGeneratorAsset>>(Path.Combine(root, profile));
            foreach (var group in groups)
            foreach (var asset in group)
            {
                if (!Prepare(asset)) continue;
                assets[asset.id] = asset;
                if (profile == "default") Submit(asset);
            }
        }
    }

    internal static CN_NameGeneratorAsset GetProfile(string profile, string generatorId)
    {
        return profiles.TryGetValue(profile, out var assets) && assets.TryGetValue(generatorId, out var asset)
            ? asset : null;
    }

    private static bool Prepare(CN_NameGeneratorAsset asset)
    {
        asset.default_template?.ReParse();
        for (int i = asset.templates.Count - 1; i >= 0; i--)
        {
            try { asset.templates[i].Parse(); }
            catch (Exception e)
            {
                ModClass.LogWarning($"Invalid name template in {asset.id}: {e.Message}");
                asset.templates.RemoveAt(i);
            }
        }
        return asset.templates.Count > 0;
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
