using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name.constants;
using Chinese_Name.naming;
using Newtonsoft.Json;

namespace Chinese_Name;

/// <summary>Game adapter for the pure style catalog. Every request keeps its own context.</summary>
internal static class NameStyleRuntime
{
    private static NameStyleCore core;
    private static readonly Dictionary<string, CN_NameGeneratorAsset> generators = new();
    private static readonly Dictionary<string, string> libraries = new();
    private static readonly Dictionary<string, List<string>> shortWords = new();
    private static readonly HashSet<string> reported = new();
    private static readonly Dictionary<string, long> resolutionCounts = new();

    internal static void Initialize()
    {
        string path = Path.Combine(ModClass.Instance.GetDeclaration().FolderPath, "naming", "style_catalog.json");
        core = new NameStyleCore(NameStyleCatalog.Load(File.ReadAllText(path)));
        generators.Clear();
        libraries.Clear();
        shortWords.Clear();
        reported.Clear();
        resolutionCounts.Clear();
        foreach (var pair in core.Catalog.Profiles)
        {
            string[] parts = pair.Key.Split('/');
            var context = new NameContext(parts[0], parts[1], "person");
            foreach (string id in pair.Value.Libraries.Keys) ResolveLibrary(context, id);
        }
        ApplySettings();
    }

    public static void ApplySettings()
    {
        if (core == null) return;
        ModClass.LogInfo("[CN_NameStyle] human=" + NameModeSettings.GetStyle("human")
            + " elf=" + NameModeSettings.GetStyle("elf") + " orc=" + NameModeSettings.GetStyle("orc")
            + " dwarf=" + NameModeSettings.GetStyle("dwarf"));
    }

    internal static CN_NameGeneratorAsset GetGenerator(string race, string objectKind, string id, out NameContext context)
    {
        string style = NameModeSettings.GetStyle(race);
        context = !NameStyleSettings.IsValidStyle(race, style) ? null : new NameContext(race, style, objectKind, NameModeSettings.Version);
        if (context == null) return CN_NameGeneratorLibrary.Instance.get(id);
        if (core == null) return null;
        string key = context.ProfileKey + "/" + objectKind + "/" + id;
        if (generators.TryGetValue(key, out var cached)) return cached;
        var result = core.ResolveGenerator(context, id, GeneratorExists);
        Record(result, "generator");
        if (!result.Success) { generators[key] = null; return null; }
        var reference = result.Generator;
        var asset = CN_NameGeneratorLibrary.GetProfile(reference.ProfileDir, reference.Id);
        if (reference.InlineTemplates != null && reference.InlineTemplates.Count > 0)
        {
            asset = JsonConvert.DeserializeObject<CN_NameGeneratorAsset>(JsonConvert.SerializeObject(new
            {
                id = reference.Id,
                templates = reference.InlineTemplates,
                default_template = reference.InlineTemplates[0]
            }));
            foreach (var template in asset.templates) template.Parse();
            asset.default_template?.ReParse();
        }
        generators[key] = asset;
        return asset;
    }

    private static bool GeneratorExists(string profile, string id)
    {
        return CN_NameGeneratorLibrary.GetProfile(profile, id) != null;
    }

    internal static string ResolveLibrary(NameContext context, string logicalId)
    {
        if (core == null) return null;
        string key = context.ProfileKey + "/" + logicalId;
        if (libraries.TryGetValue(key, out string resource)) return resource;
        var result = core.ResolveLibrary(context, logicalId, WordLibraryManager.HasWords);
        Record(result, "library");
        resource = result.Success ? result.ActualId : null;
        libraries[key] = resource;
        return resource;
    }

    internal static string GetParameterWord(NameContext context, string parameter)
    {
        if (core == null) return "";
        var result = core.ResolveGenerator(context, null, GeneratorExists);
        if (!result.Success || !result.Generator.ParameterLibraries.TryGetValue(parameter, out string logicalId)) return "";
        return WordLibraryManager.GetRandomWord(logicalId, context);
    }

    internal static string Generate(CN_NameGeneratorAsset generator, Dictionary<string, string> parameters, NameContext context)
    {
        if (context == null) return generator.GenerateName(parameters);
        if (core == null) return "";
        if (context.ObjectKind == "person" && core.Catalog.Profiles.TryGetValue(context.ProfileKey, out var profile)
            && profile.ShortPersonNames) return GenerateShortName(parameters, context);
        return generator.GenerateName(parameters, context);
    }

    private static string GenerateShortName(Dictionary<string, string> parameters, NameContext context)
    {
        var result = core.ResolveGenerator(context, null, GeneratorExists);
        if (!result.Success) return "";
        var slots = result.Generator.ParameterLibraries;
        if (!slots.TryGetValue("surname", out string surnameId) || !slots.TryGetValue("given1", out string given1Id)
            || !slots.TryGetValue("given2", out string given2Id)) return "";
        parameters.TryGetValue(DataS.family_name_in_template, out string surname);
        if (string.IsNullOrEmpty(surname)) surname = PickShortWord(context, surnameId, 1);
        if (string.IsNullOrEmpty(surname)) return "";
        int[] lengths = ChineseShortNameRules.GetGivenNameLengths(surname);
        if (lengths.Length == 0) return "";
        int length = lengths[UnityEngine.Random.Range(0, lengths.Length)];
        string given = PickShortWord(context, length == 1 ? given1Id : given2Id, length);
        if (!ChineseShortNameRules.IsValid(surname, given)) return "";
        parameters[DataS.family_name_in_template] = surname;
        if (ChineseShortNameRules.CountHan(surname) >= 3)
            ReportOnce("long-surname/" + context.Race, "inherited long surname retained: " + context.ProfileKey);
        return surname + given;
    }

    private static string PickShortWord(NameContext context, string logicalId, int length)
    {
        string resource = ResolveLibrary(context, logicalId);
        if (string.IsNullOrEmpty(resource)) return "";
        string key = resource + "/" + length;
        if (!shortWords.TryGetValue(key, out var words))
        {
            words = new List<string>();
            if (WordLibraryManager.Instance.dict.TryGetValue(resource, out var asset))
            {
                foreach (string word in asset.words)
                    if (ChineseShortNameRules.CountHan(word) == length
                        && (length == 1 ? ChineseShortNameRules.IsSingleHan(word)
                            : ChineseShortNameRules.IsValid("单", word))) words.Add(word);

                // 单字名：池里只有双字名时（三族「中式西幻」的名字池全是双字），从双字名里取一个字。
                // 不能改去借人类的「实字」池——那正是三族同池、一股人类味的来源（D133）。
                // 只认恰好二字的词：三字以上的候选本来就不适合做名，留着会让「候选不合适就失败」失效。
                if (length == 1)
                {
                    var seen = new HashSet<string>(words);
                    foreach (string word in asset.words)
                    {
                        if (ChineseShortNameRules.CountHan(word) != 2) continue;
                        foreach (char c in word)
                        {
                            string one = c.ToString();
                            if (ChineseShortNameRules.IsSingleHan(one) && seen.Add(one)) words.Add(one);
                        }
                    }
                }
            }

            shortWords[key] = words;
        }
        if (words.Count == 0)
        {
            ReportOnce(key, "no suitable short-name candidates: " + context.ProfileKey + "/" + logicalId);
            return "";
        }
        return words[UnityEngine.Random.Range(0, words.Count)];
    }

    private static void Record(NameResolution result, string kind)
    {
        string key = kind + "/" + result.RequestedProfile + "/" + result.RequestedId;
        resolutionCounts.TryGetValue(key, out long count);
        resolutionCounts[key] = count + 1;
        if (!result.Success) ReportOnce(key, key + ": " + result.FallbackReason);
    }

    private static void ReportOnce(string key, string message)
    {
        if (reported.Add(key)) ModClass.LogWarning("[CN_NameStyle] " + message);
    }
}
