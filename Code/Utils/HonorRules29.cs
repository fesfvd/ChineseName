using System;

namespace Chinese_Name.utils;

internal static class HonorRules29
{
    private static readonly double[] CivilSteps = { 8, 18, 32, 50, 75 };
    private static readonly double[] MilitarySteps = { 5, 12, 20, 28, 38, 46, 55, 65, 75, 88, 102, 118 };
    private static readonly double[] CivilGallerySteps = { 72, 86, 103 };
    private static readonly double[] MilitaryGallerySteps = { 75, 100, 130 };

    internal static int CivilGrade(MeritCandidate person)
    {
        if (person.civilCoverage != MeritCoverage.Complete) return 0;
        int level = Grade(CivilSteps, person.civilScore);
        double results = person.civilScore - person.civilBaseB;
        if (results <= 0) return 0;
        return results < 12 ? Math.Min(level, 2) : level;
    }

    internal static double CombatScore(MeritCandidate person) =>
        Math.Max(0, person.militaryScore - person.militaryTenureScore
            - (person.fallenInBattle ? MeritHallRules.MilitaryFallenPoints : 0));

    internal static int MilitaryGrade(MeritCandidate person)
    {
        if (person.militaryCoverage != MeritCoverage.Complete) return 0;
        int level = Grade(MilitarySteps, person.militaryScore);
        if (CombatScore(person) <= 0) return Math.Min(level, 2);
        return MajorActions(person) == 0 ? Math.Min(level, 10) : level;
    }

    internal static bool CanAdvanceMilitaryTitle(MeritCandidate person, int militaryGrade, int lastGrade,
        int previousActions, double previousCombatScore) => militaryGrade == 12 && lastGrade < 2
        && MajorActions(person) > previousActions && CombatScore(person) > previousCombatScore;

    internal static int MajorActions(MeritCandidate person)
    {
        int count = person.kingsSlain + person.strictCaptainsJ + person.majorDefenseActions29;
        foreach (MeritSiegeDetail siege in person.siegeDetails)
            if (siege.share >= .5) count++;
        return count;
    }

    internal static int GalleryGrade(MeritCandidate person)
    {
        if (person.galleryRank < 1 || person.galleryRank > 3) return 0;
        int grade = 0;
        if (person.earnedTrack29 == MeritWing.EastCivil && person.civilCoverage == MeritCoverage.Complete
            && person.civilScore - person.civilBaseB >= 12)
            grade = Grade(CivilGallerySteps, person.civilScore);
        if (person.earnedTrack29 == MeritWing.WestMilitary && person.militaryCoverage == MeritCoverage.Complete
            && CombatScore(person) > 0)
            grade = Grade(MilitaryGallerySteps, person.militaryScore);
        return Math.Min(4 - person.galleryRank, grade);
    }

    private static int Grade(double[] steps, double score)
    {
        int grade = 0;
        while (grade < steps.Length && score + 1e-8 >= steps[grade]) grade++;
        return grade;
    }
}
