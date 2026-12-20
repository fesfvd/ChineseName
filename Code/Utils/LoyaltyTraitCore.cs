using System;

namespace Chinese_Name.utils;

/// <summary>君臣特质账本：同一特质按所在位置分别取为君/为臣的忠心修正，不做同特质互修。</summary>
internal static class LoyaltyTraitCore
{
    internal const int SubjectPositiveCap = 15, RulerPositiveCap = 8;

    // (特质, 为臣修正本人忠心, 为君修正臣子忠心)
    internal static readonly (string Id, int Subject, int Ruler)[] Values =
    {
        ("cn_mandate", -10, 5), ("cn_hegemon", -8, 5),
        ("cn_sun_face", -5, 4), ("cn_phoenix", -5, 4), ("cn_strategist", -5, 4),
        ("cn_saint", 5, 5),
        ("cn_suspicious", -5, -5), ("cn_fierce", 0, 0),
        ("evil", -5, -5), ("bloodlust", -10, -5),
        ("deceitful", -10, -5), ("hotheaded", -5, -3), ("ambitious", -10, -3),
        ("greedy", -5, -3), ("paranoid", -5, -3),
        ("cn_rebel", -15, -5), ("kingslayer", -15, 0),
        ("cn_merciful", 2, 3),
        ("honest", 5, 2), ("wise", 2, 2), ("content", 5, 2), ("pacifist", 5, 2),
        ("cn_loyal", 10, 2),
    };

    internal static int Subject(Func<string, bool> hasTrait)
    {
        int sum = 0;
        foreach ((string id, int subject, _) in Values)
            if (subject != 0 && hasTrait(id)) sum += subject;
        return Math.Min(sum, SubjectPositiveCap);
    }

    internal static int Ruler(Func<string, bool> hasTrait)
    {
        int sum = 0;
        foreach ((string id, _, int ruler) in Values)
            if (ruler != 0 && hasTrait(id)) sum += ruler;
        return Math.Min(sum, RulerPositiveCap);
    }

    internal static int AbilityGap(int subjectTotal, int rulerTotal)
    {
        int difference = subjectTotal - rulerTotal;
        if (difference >= 20) return -15;
        if (difference >= 10) return -10;
        if (difference >= 1) return -5;
        if (difference >= -10) return 0;
        return 5;
    }
}
