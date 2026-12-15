using System;

namespace Chinese_Name.utils;

internal static class OrthodoxPeaceCore
{
    internal static (int offer, int accept) Willingness(bool? won, int own, int enemy, int years,
        int? losses, int? population, int fronts, bool lostCities, bool ambitious, bool cautious, bool peaceful)
    {
        long total = (long)own + enemy;
        int advantage = total == 0 ? 0 : (int)(60L * (own - enemy) / total);
        int pressure = Math.Min(20, years * 2) + Math.Min(24, fronts * 12);
        if (population > 0 && losses.HasValue)
            pressure += (int)Math.Min(30, 300L * losses.Value / population.Value);
        int temperament = (peaceful ? 18 : 0) + (cautious ? 10 : 0) - (ambitious ? 16 : 0);
        int opportunity = advantage >= 12 ? (lostCities ? 18 : 10) : 0;
        int inclination = pressure + temperament - advantage - opportunity;
        int initiative = won == false ? 40 : won == true ? 20 : 30;
        return (Math.Max(2, Math.Min(95, initiative + inclination)),
            Math.Max(5, Math.Min(95, 55 + inclination)));
    }

    internal static (long proposer, bool agreed) Negotiate(long war, int year,
        (long country, long ruler, int offer, int accept) first,
        (long country, long ruler, int offer, int accept) second)
    {
        int firstMargin = first.offer - ImperialContenderCore.AnnualRoll(first.ruler, war, year);
        int secondMargin = second.offer - ImperialContenderCore.AnnualRoll(second.ruler, war, year);
        if (firstMargin <= 0 && secondMargin <= 0) return (-1L, false);
        bool firstOffers = firstMargin >= secondMargin;
        var respondent = firstOffers ? second : first;
        bool agreed = (firstMargin > 0 && secondMargin > 0) ||
            ImperialContenderCore.AnnualRoll(respondent.ruler, ~war, year) < respondent.accept;
        return (firstOffers ? first.country : second.country, agreed);
    }
}
