using System;
using System.Collections.Generic;
using System.Linq;

namespace Chinese_Name.utils;

internal static class AllianceReviewCore
{
    private const int TermYears = 50;
    private const double StrongNeighbourRatio = 1.5;

    internal static bool IsDue(bool normal, int founded, int renewed, bool pending, int year)
    {
        int termStart = renewed >= 0 ? renewed : founded;
        return normal && (pending || (termStart >= 0 && year - (long)termStart >= TermYears));
    }

    internal static bool IsStrongNeighbour(int neighbourWarriors, int memberWarriors) =>
        neighbourWarriors > memberWarriors && neighbourWarriors >= memberWarriors * StrongNeighbourRatio;

    internal static HashSet<T> SelectRenewals<T>(IReadOnlyDictionary<T, HashSet<T>> threats,
        Func<T, T, bool> mutuallyWilling)
    {
        var candidates = threats.Where(member => member.Value.Count > 0).ToArray();
        var renewing = new HashSet<T>();
        for (int i = 0; i < candidates.Length; i++)
        for (int j = i + 1; j < candidates.Length; j++)
        {
            var first = candidates[i];
            var second = candidates[j];
            if (!first.Value.Overlaps(second.Value) || !mutuallyWilling(first.Key, second.Key)) continue;
            renewing.Add(first.Key);
            renewing.Add(second.Key);
        }
        return renewing;
    }

    internal static bool WouldChangeFront<T>(HashSet<T> departing, bool dissolving,
        IEnumerable<T> attackers, IEnumerable<T> defenders)
    {
        if (!dissolving) return departing.Overlaps(attackers) || departing.Overlaps(defenders);
        // The native dissolve keeps existing participants. Keep allied co-belligerents together while at war.
        return attackers.Where(departing.Contains).Take(2).Count() == 2 ||
            defenders.Where(departing.Contains).Take(2).Count() == 2;
    }
}
