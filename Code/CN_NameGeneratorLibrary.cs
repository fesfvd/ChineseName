using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name.utils;
using Newtonsoft.Json;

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
        list.RemoveAll(asset => loaded_ids.Contains(asset.id));
        foreach (string generatorId in loaded_ids) dict.Remove(generatorId);
        loaded_ids.Clear();
        profiles.Clear();
        string root = Path.Combine(ModClass.Instance.GetDeclaration().FolderPath, "name_generators");
        foreach (string profile in new[] { "default", "写实", "W_西幻", "中式西幻" })
        {
            var assets = new Dictionary<string, CN_NameGeneratorAsset>();
            profiles[profile] = assets;
            var groups = ReadDirectory(Path.Combine(root, profile));
            foreach (var group in groups)
            foreach (var asset in group)
            {
                if (!Prepare(asset)) continue;
                assets[asset.id] = asset;
                if (profile == "default") Register(asset);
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
        if (asset == null || string.IsNullOrWhiteSpace(asset.id) || asset.templates == null)
        {
            ModClass.LogWarning($"Invalid name generator metadata: {asset?.id ?? "<null>"}");
            return false;
        }
        try { asset.default_template?.ReParse(); }
        catch (Exception e)
        {
            ModClass.LogWarning($"Invalid default name template in {asset.id}: {e.Message}");
            return false;
        }
        for (int i = asset.templates.Count - 1; i >= 0; i--)
        {
            try { asset.templates[i].Parse(); }
            catch (Exception e)
            {
                ModClass.LogWarning($"Invalid name template in {asset.id}: {e.Message}");
                asset.templates.RemoveAt(i);
            }
        }
        if (asset.templates.Count > 0) return true;
        ModClass.LogWarning($"No valid name template in {asset.id}");
        return false;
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

    private static List<List<CN_NameGeneratorAsset>> ReadDirectory(string directory)
    {
        var groups = new List<List<CN_NameGeneratorAsset>>();
        foreach (var resource in GeneralUtils.LoadAllFrom(directory))
        {
            try
            {
                var assets = JsonConvert.DeserializeObject<List<CN_NameGeneratorAsset>>(resource.text);
                if (assets != null) groups.Add(assets);
            }
            catch (JsonException e)
            {
                ModClass.LogWarning($"Invalid name generator resource {directory}/{resource.name}: {e.Message}");
            }
        }
        return groups;
    }

    private static void LoadDirectory(string pDirectory, HashSet<string> pOnlyIds)
    {
        List<List<CN_NameGeneratorAsset>> assetGroups =
            ReadDirectory(pDirectory);

        foreach (List<CN_NameGeneratorAsset> assets in assetGroups)
        {
            foreach (CN_NameGeneratorAsset asset in assets)
            {
                if (pOnlyIds != null && !pOnlyIds.Contains(asset.id)) continue;
                Submit(asset);
            }
        }
    }

    public static void Submit(CN_NameGeneratorAsset pAsset)
    {
        if (Prepare(pAsset)) Register(pAsset);
    }

    private static void Register(CN_NameGeneratorAsset pAsset)
    {
        if (Instance.dict.TryGetValue(pAsset.id, out var previous))
        {
            Instance.list.Remove(previous);
            Instance.dict.Remove(pAsset.id);
        }
        Instance.add(pAsset);
        loaded_ids.Add(pAsset.id);

        // 只在原生名称库没有该 ID 时创建占位；已有资源由原生库或其他名称模组管理。
        if (!AssetManager.name_generator.dict.ContainsKey(pAsset.id))
        {
            AssetManager.name_generator.add(new NameGeneratorAsset { id = pAsset.id });
        }
    }
}
