using System;
using System.Collections.Generic;
using Chinese_Name.constants;

namespace Chinese_Name.utils;

internal enum BriefingAlertKind { KingVacancy, ImperialCrisis, SuccessionPeril, DisloyalVassals }
internal enum BriefingSeverity { Critical = 3, Warning = 2, Watch = 1 }

internal sealed class BriefingCityInput
{
    public long kingdomId = -1L, cityId = -1L;
    public string kingdomName = string.Empty, cityName = string.Empty;
    public bool isCapital = false;
    public float loyalty = 0f;
    public int warriors = 0;
}

internal sealed class BriefingAlertItem
{
    public BriefingAlertKind kind = BriefingAlertKind.KingVacancy;
    public BriefingSeverity severity = BriefingSeverity.Watch;
    public long kingdomId = -1L, targetCityId = -1L;
    public string kingdomName = string.Empty, targetCityName = string.Empty, flagCode = string.Empty;
    public int valuePrimary = 0, valueSecondary = 0;
    public float lowestLoyalty = 0f;
}

internal sealed class BriefingProdigyItem
{
    public long actorId = -1L, kingdomId = -1L, clanId = -1L;
    public string name = string.Empty, kingdomName = string.Empty, clanName = string.Empty;
    public string roleKind = string.Empty, primaryTraitId = string.Empty;
    public readonly List<string> traitIds = new List<string>();
    public int age = 0;
}

internal sealed class BriefingEventItem
{
    public int year = 0, rank = 0;
    public string yearLabel = string.Empty, text = string.Empty;
    public long kingdomId = -1L, relatedKingdomId = -1L;
    public bool isImperial = false;
}

internal static class WorldBriefingCore
{
    public static List<BriefingAlertItem> AggregateDisloyalCities(IEnumerable<BriefingCityInput> pCities)
    {
        var groups = new Dictionary<long, BriefingAlertItem>();
        var targetStrength = new Dictionary<long, int>();
        if (pCities != null)
            foreach (BriefingCityInput city in pCities)
            {
                if (city == null || city.isCapital || city.kingdomId < 0L || city.loyalty > -35f) continue;
                bool critical = city.loyalty < LineageRules.REBELLION_LOYALTY_FLOOR;
                if (!groups.TryGetValue(city.kingdomId, out BriefingAlertItem group))
                {
                    group = new BriefingAlertItem { kind = BriefingAlertKind.DisloyalVassals,
                        severity = BriefingSeverity.Warning, kingdomId = city.kingdomId,
                        kingdomName = city.kingdomName, lowestLoyalty = float.PositiveInfinity,
                        flagCode = "disloyal" };
                    groups.Add(city.kingdomId, group);
                    targetStrength.Add(city.kingdomId, -1);
                }
                group.valuePrimary++;
                if (critical) { group.valueSecondary++; group.severity = BriefingSeverity.Critical; }
                if (city.loyalty < group.lowestLoyalty || (city.loyalty == group.lowestLoyalty
                    && (city.warriors > targetStrength[city.kingdomId]
                        || (city.warriors == targetStrength[city.kingdomId] && city.cityId < group.targetCityId))))
                {
                    group.lowestLoyalty = city.loyalty;
                    group.targetCityId = city.cityId;
                    group.targetCityName = city.cityName;
                    targetStrength[city.kingdomId] = city.warriors;
                }
            }
        var result = new List<BriefingAlertItem>(groups.Values);
        result.Sort((a, b) => a.kingdomId.CompareTo(b.kingdomId));
        return result;
    }

    public static int ProdigyRank(string pTraitId)
    {
        switch (pTraitId)
        {
            case TraitIds.HEGEMON: return 5;
            case TraitIds.MANDATE: return 4;
            case TraitIds.SUN_FACE: return 3;
            case TraitIds.PRODIGY: return 2;
            case TraitIds.PHOENIX: return 1;
            default: return 0;
        }
    }

    public static int CompareAlerts(BriefingAlertItem pLeft, BriefingAlertItem pRight)
    {
        int value = pRight.severity.CompareTo(pLeft.severity);
        if (value != 0) return value;
        value = pLeft.kind.CompareTo(pRight.kind);
        if (value != 0) return value;
        value = pLeft.kingdomId.CompareTo(pRight.kingdomId);
        return value != 0 ? value : pLeft.targetCityId.CompareTo(pRight.targetCityId);
    }

    public static int CompareProdigies(BriefingProdigyItem pLeft, BriefingProdigyItem pRight)
    {
        int value = ProdigyRank(pRight.primaryTraitId).CompareTo(ProdigyRank(pLeft.primaryTraitId));
        if (value != 0) return value;
        value = pRight.age.CompareTo(pLeft.age);
        return value != 0 ? value : pLeft.actorId.CompareTo(pRight.actorId);
    }

    public static List<BriefingEventItem> FilterRecentEvents(IEnumerable<BriefingEventItem> pEvents,
        int pCurrentYear, int pRecentYears = 10, int pOpeningRank = -1)
    {
        var result = new List<BriefingEventItem>();
        if (pEvents == null || pRecentYears <= 0) return result;
        foreach (BriefingEventItem item in pEvents)
            if (item != null && item.rank != pOpeningRank && item.year > 0 && item.year <= pCurrentYear
                && (long)pCurrentYear - item.year < pRecentYears) result.Add(item);
        result.Sort((a, b) =>
        {
            int value = b.year.CompareTo(a.year);
            if (value != 0) return value;
            value = b.isImperial.CompareTo(a.isImperial);
            if (value != 0) return value;
            value = a.rank.CompareTo(b.rank);
            if (value != 0) return value;
            value = a.kingdomId.CompareTo(b.kingdomId);
            if (value != 0) return value;
            value = a.relatedKingdomId.CompareTo(b.relatedKingdomId);
            return value != 0 ? value : string.CompareOrdinal(a.text, b.text);
        });
        return result;
    }
}
