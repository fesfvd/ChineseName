using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chinese_Name.naming;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name;

public class WordLibraryManager : AssetLibrary<WordLibraryAsset>
{
    internal static readonly WordLibraryManager Instance = new();
    private static HashSet<string> submitted_dir = new HashSet<string>();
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
        dict.Clear();
        list.Clear();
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
        return GetRandomWord(pId, null);
    }

    internal static string GetRandomWord(string pId, NameContext context)
    {
        if (string.IsNullOrEmpty(pId)) return "";
        string resourceId = context == null ? pId : NameStyleRuntime.ResolveLibrary(context, pId);
        return !string.IsNullOrEmpty(resourceId) && Instance.dict.TryGetValue(resourceId, out var asset)
            && asset.words.Count > 0 ? asset.GetRandom() : "";
    }

    internal static bool HasWords(string resourceId)
    {
        return Instance.dict.TryGetValue(resourceId, out var asset) && asset.words.Exists(word => !string.IsNullOrWhiteSpace(word));
    }

    internal static bool HasWord(string resourceId, string word)
    {
        return !string.IsNullOrEmpty(word) && Instance.dict.TryGetValue(resourceId, out var asset) &&
            asset.words.Contains(word);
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

            // 文件末尾的换行会切出一个空串；空串也是「一个词」，会被随机抽到（抽中即名字缺一段、
            // 字辈诗为空）。空白行不是词，一律不收。
            words.AddRange(text_asset.text.Replace("\r", "").Split('\n').Where(word => !string.IsNullOrWhiteSpace(word)));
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

}
