using System;
using System.Collections.Generic;

namespace Chinese_Name;

/// <summary>只接收本次正统战事务的已证短称与纪年，不从全局补猜。</summary>
internal sealed class OrthodoxWarNameContext
{
    internal readonly string ChallengerShort, EmperorShort, CyclicalYear;

    internal OrthodoxWarNameContext(string challengerShort, string emperorShort, string cyclicalYear)
    {
        ChallengerShort = (challengerShort ?? string.Empty).Trim();
        EmperorShort = (emperorShort ?? string.Empty).Trim();
        CyclicalYear = (cyclicalYear ?? string.Empty).Trim();
    }
}

internal static class OrthodoxWarNaming
{
    internal const string GeneratorId = "war_orthodox";

    internal static bool TryGenerate(OrthodoxWarNameContext context, out string name)
    {
        name = string.Empty;
        if (context == null || context.ChallengerShort.Length == 0) return false;
        CN_NameGeneratorAsset generator = CN_NameGeneratorLibrary.Get(GeneratorId);
        if (generator == null) return false;
        var parameters = new Dictionary<string, string>
        {
            ["challenger_short"] = context.ChallengerShort,
            ["emperor_short"] = context.EmperorShort,
            ["天干地支纪年"] = context.CyclicalYear
        };
        // GenerateName 会回写 tag；准入只信事务原始上下文，连默认模板也受同一门限制。
        var supplied = new Dictionary<string, string>(parameters);
        try
        {
            string result = generator.GenerateName(parameters, null, template => HasContext(template, supplied));
            if (string.IsNullOrWhiteSpace(result) || result == "NO_NAME"
                || result.IndexOfAny(new[] { '$', '{', '}', '<', '>' }) >= 0) return false;
            name = result;
            return true;
        }
        catch (Exception error)
        {
            ModClass.LogWarning("[CN_Lineage] 正统战命名失败，采用事务兜底：" + error);
            return false;
        }
    }

    private static bool HasContext(CN_NameTemplate template, Dictionary<string, string> supplied)
    {
        foreach (string key in template.RequiredParameters)
            if (!supplied.TryGetValue(key, out string value) || string.IsNullOrWhiteSpace(value)) return false;
        foreach (string key in template.DeclaredTags)
            if (supplied.ContainsKey(key) && string.IsNullOrWhiteSpace(supplied[key])) return false;
        return true;
    }
}
