using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name;

public class WordLibraryManager : AssetLibrary<WordLibraryAsset>
{
    /// <summary>基础词库：不做风格解析。</summary>
    internal const string StyleBase = "base";
    /// <summary>写实词库：优先取 "<id>@写实"，缺失回退基础词库。</summary>
    internal const string StyleRealistic = "写实";
    /// <summary>风格变体文件名分隔符：<id>@<风格>.txt。</summary>
    internal const string VariantSeparator = "@";

    internal static readonly WordLibraryManager Instance = new();
    private static HashSet<string> submitted_dir = new HashSet<string>();
    private static string current_style_tag = StyleBase;

    /// <summary>当前风格 tag，供诊断与校验使用。</summary>
    internal static string CurrentStyleTag
    {
        get { return current_style_tag; }
    }

    /// <summary>切换取词风格；传空或 base 表示只用基础词库。</summary>
    internal static void SetStyleTag(string pStyleTag)
    {
        current_style_tag = string.IsNullOrEmpty(pStyleTag) ? StyleBase : pStyleTag;
    }

    public override void init()
    {
        base.init();
        id = "WordLibraryManager";
        SubmitDirectoryToLoad(Path.Combine(ModClass.Instance.GetDeclaration().FolderPath, "word_libraries/default"));
    }
    internal void Reload()
    {
        HashSet<string> reload_dir = new HashSet<string>(submitted_dir);
        submitted_dir.Clear();
        foreach (var dir in reload_dir)
        {
            SubmitDirectoryToLoad(dir);
        }
    }
    /// <summary>
    /// 从指定的词库中随机获取一个词
    /// </summary>
    /// <param name="pId">指定词库的id, 为对应文件文件名去除后缀</param>
    /// <returns>指定词库中随机一个词, 如果词库不存在则返回空串</returns>
    public static string GetRandomWord(string pId)
    {
        if (string.IsNullOrEmpty(pId)) return "";
        if (current_style_tag != StyleBase)
        {
            if (Instance.dict.TryGetValue(pId + VariantSeparator + current_style_tag, out WordLibraryAsset variant) && variant.words.Count > 0)
            {
                return variant.GetRandom();
            }
        }
        if (Instance.dict.TryGetValue(pId, out WordLibraryAsset asset) && asset.words.Count > 0)
        {
            return asset.GetRandom();
        }
        return "";
    }
    /// <summary>
    /// 当前风格下实际会被取词的词库 id；未做该风格变体时回退基础 id。
    /// </summary>
    internal static string ResolveWordLibraryId(string pId)
    {
        if (string.IsNullOrEmpty(pId)) return "";
        if (current_style_tag != StyleBase)
        {
            string variantId = pId + VariantSeparator + current_style_tag;
            if (Instance.dict.TryGetValue(variantId, out WordLibraryAsset variant) && variant.words.Count > 0)
            {
                return variantId;
            }
        }
        return pId;
    }
    public static void SubmitDirectoryToLoad(string pDirectory)
    {
        if (submitted_dir.Contains(pDirectory)) return;
        TextAsset[] text_assets = GeneralUtils.LoadAllFrom(pDirectory);
        Dictionary<string, List<string>> words_by_id = new();
        foreach (TextAsset text_asset in text_assets)
        {
            if (!words_by_id.TryGetValue(text_asset.name, out var words))
            {
                words = new List<string>();
                words_by_id[text_asset.name] = words;
            }

            words.AddRange(text_asset.text.Replace("\r", "").Split('\n'));
        }

        foreach (var entry in words_by_id)
        {
            Instance.add(new WordLibraryAsset(entry.Key, entry.Value));
        }
        submitted_dir.Add(pDirectory);
    }

    public static void Submit(string pId, List<string> pWords)
    {
        Instance.add(new WordLibraryAsset(pId, pWords));
    }

    public static void SubmitForPatch(string pId, List<string> pWords)
    {
        if (Instance.dict.ContainsKey(pId))
        {
            Instance.dict[pId].words.AddRange(pWords);
        }
        else
        {
            Instance.add(new WordLibraryAsset(pId, pWords));
        }
    }
}
