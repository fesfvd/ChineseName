using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

internal static class PeerageNameCore
{
    internal const string BeautyLibrary = "封爵美号";
    internal const string StateLibrary = "封爵古国";
    internal const string CityLibrary = "夏人城名@写实";

    internal static string CleanPlace(string name, Func<string, bool> known)
    {
        string place = name?.Trim() ?? string.Empty;
        if (place.Length < 2) return string.Empty;
        if (place.Length == 2 || known(place)) return place;
        bool hasSuffix = "城州郡县府镇".IndexOf(place[place.Length - 1]) >= 0;
        if (!hasSuffix) return string.Empty;
        string stem = place.Substring(0, place.Length - 1);
        return stem.Length == 2 || known(stem) ? stem : string.Empty;
    }

    internal static (string stem, string source) Choose(long actorId, int grade, string battlePlace, string origin,
        Func<string, bool> known, IReadOnlyList<string> beauty, IReadOnlyList<string> states, Func<string, bool> occupied)
    {
        if (grade != PeerageRules29.ImperialPrince)
        {
            string battle = CleanPlace(battlePlace, known);
            if (CanUse(battle, grade, occupied)) return (battle, "merit_place");
            string home = CleanPlace(origin, known);
            if (home != battle && CanUse(home, grade, occupied)) return (home, "origin");
        }
        if (grade is PeerageRules29.ImperialPrince or PeerageRules29.Duke)
        {
            string state = ChooseLibrary(actorId, grade, states, occupied);
            if (state.Length > 0) return (state, "ancient_state");
        }
        return (ChooseLibrary(actorId, grade, beauty, occupied), "honorific");
    }

    private static string ChooseLibrary(long actorId, int grade, IReadOnlyList<string> choices, Func<string, bool> occupied)
    {
        if (choices == null || choices.Count == 0) return string.Empty;
        int start = (int)((ulong)actorId % (ulong)choices.Count);
        for (int i = 0; i < choices.Count; i++)
        {
            string stem = choices[(start + i) % choices.Count]?.Trim() ?? string.Empty;
            if (CanUse(stem, grade, occupied)) return stem;
        }
        return string.Empty;
    }

    private static bool CanUse(string stem, int grade, Func<string, bool> occupied) => stem.Length > 0
        && (grade != PeerageRules29.Duke || !stem.EndsWith("国", StringComparison.Ordinal))
        && (grade != PeerageRules29.Prince || !stem.EndsWith("郡", StringComparison.Ordinal))
        && !occupied(stem);
}
