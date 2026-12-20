using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

internal static class PeerageRules29
{
    internal const int Baron = 1, Viscount = 2, Count = 3, Marquis = 4, Duke = 5, Prince = 6, ImperialPrince = 7;

    // 两份末档的文武分布用于设定试跑线。
    private static readonly int[] CivilTrialSteps = { 27, 45, 60, 72, 84 };
    private static readonly int[] MilitaryTrialSteps = { 22, 38, 60, 75, 88 };

#if !LEDGER_SIM
#if !CN_SHARE
    internal static IReadOnlyList<int> MilitaryMeritThresholds { get; } = Array.AsReadOnly(MilitaryTrialSteps);
#endif
#endif

    internal static int RoyalSlots(int cities, int used) =>
        Math.Max(0, (int)Math.Sqrt(Math.Max(0, cities)) - Math.Max(0, used));

    internal static int VictimGrade(bool king, bool captain) => king ? Viscount : captain ? Baron : 0;

    internal static int CombatMeritGrade(MeritCandidate person) => person?.militaryCoverage == MeritCoverage.Complete
        ? Grade(MilitaryTrialSteps, HonorRules29.CombatScore(person)) : 0;

    internal static int MeritGrade(MeritCandidate person, bool military)
    {
        if (person == null) return 0;
        if (military && (person.militaryCoverage != MeritCoverage.Complete || HonorRules29.CombatScore(person) <= 0)) return 0;
        if (!military && (person.civilCoverage != MeritCoverage.Complete || person.civilScore <= person.civilBaseB)) return 0;
        return military ? Grade(MilitaryTrialSteps, person.militaryScore) : Grade(CivilTrialSteps, person.civilScore);
    }

    private static int Grade(int[] steps, double score)
    {
        int grade = 0;
        while (grade < steps.Length && score >= steps[grade]) grade++;
        return grade;
    }

    internal static int EarnedGrade(int merit, int naturalSeat, bool imperial)
    {
        int seatLimit = naturalSeat is >= 1 and <= 3 ? Duke : naturalSeat is >= 4 and <= 6 ? Marquis
            : naturalSeat is >= 7 and <= 10 ? Count : Viscount;
        return Math.Min(merit, Math.Min(seatLimit, imperial ? Duke : Marquis));
    }
}
