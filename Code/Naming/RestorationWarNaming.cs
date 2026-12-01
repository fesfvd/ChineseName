using System;
using System.Collections.Generic;

namespace Chinese_Name;

/// <summary>由起兵事务提供的已证名物；不从现都、现任或全局参数补猜。</summary>
internal sealed class RestorationWarNameContext
{
    internal readonly string Realm;
    internal readonly string Origin;
    internal readonly string Claimant;

    internal RestorationWarNameContext(string realm, string origin, string claimant)
    {
        Realm = (realm ?? string.Empty).Trim();
        Origin = (origin ?? string.Empty).Trim();
        Claimant = (claimant ?? string.Empty).Trim();
    }
}

/// <summary>复国命名只在显式事务调用；生成结果的首次冻结由战争／宣称账本负责。</summary>
internal static class RestorationWarNaming
{
    internal const string GeneratorId = "war_restoration";
    private const string RealmKey = "restoration_realm";
    private const string OriginKey = "restoration_origin";
    private const string ClaimantKey = "restoration_claimant";

    internal static bool TryGenerate(RestorationWarNameContext context, out string name)
    {
        name = string.Empty;
        if (context == null || context.Realm.Length == 0) return false;
        CN_NameGeneratorAsset generator = CN_NameGeneratorLibrary.Get(GeneratorId);
        if (generator == null)
        {
            ModClass.LogWarning("[CN_Restoration] 复国战争命名资源缺失，保留原战名。");
            return false;
        }
        var parameters = new Dictionary<string, string> { [RealmKey] = context.Realm };
        if (context.Origin.Length > 0) parameters[OriginKey] = context.Origin;
        if (context.Claimant.Length > 0) parameters[ClaimantKey] = context.Claimant;
        // 模板会把生成的 tag 写回参数；准入只信事务给出的原始事实。
        var suppliedContext = new Dictionary<string, string>(parameters);
        string result;
        try
        {
            result = generator.GenerateName(parameters, null, template => HasContext(template, suppliedContext));
        }
        catch (Exception error)
        {
            ModClass.LogWarning("[CN_Restoration] 复国战争命名执行失败，保留原战名：" + error);
            return false;
        }
        if (string.IsNullOrWhiteSpace(result) || result == "NO_NAME")
        {
            ModClass.LogWarning("[CN_Restoration] 复国战争模板无有效结果，保留原战名。");
            return false;
        }
        name = result;
        return true;
    }

    private static bool HasContext(CN_NameTemplate template, Dictionary<string, string> parameters)
    {
        foreach (string key in template.RequiredParameters)
            if (key.StartsWith("restoration_", StringComparison.Ordinal)
                && (!parameters.TryGetValue(key, out string value) || string.IsNullOrWhiteSpace(value)))
                return false;
        foreach (string key in template.DeclaredTags)
            if (key.StartsWith("restoration_", StringComparison.Ordinal)
                && (!parameters.TryGetValue(key, out string value) || string.IsNullOrWhiteSpace(value)))
                return false;
        return true;
    }
}
