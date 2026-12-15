using System;

namespace Chinese_Name.utils;

internal enum OfficeReview { Wait, Compete, Replace }

internal static class OfficeTermCore
{
    internal const int Years = MilitaryOfficerCore.ReviewYears;

    internal static int Next(int year) => (int)Math.Min(int.MaxValue, (long)year + Years);

    internal static int Start(int year, int appointment, bool sameCity, int since, int seen)
    {
        if (sameCity && since >= 0 && since <= seen && seen >= year - 1 && seen <= year) return since;
        return appointment >= 0 && appointment <= year ? appointment : year;
    }

    internal static OfficeReview Review(int year, int since, int due, bool atWar)
    {
        if (atWar) return OfficeReview.Wait;
        if (since >= 0 && year - since >= 3 * Years) return OfficeReview.Replace;
        return year >= due ? OfficeReview.Compete : OfficeReview.Wait;
    }

    internal static bool Avoids(long city, long formerCity, int until, int year) =>
        city >= 0 && city == formerCity && year < until;
}
