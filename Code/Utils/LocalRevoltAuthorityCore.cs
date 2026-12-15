using System;
using Chinese_Name.constants;
using Chinese_Name.lineage;

namespace Chinese_Name.utils;

// Public properties preserve the observed values in the saved city fact, including unknown dimensions.
internal struct LocalRevoltAuthorityInput
{
    public int? Governance { get; set; }
    public int? TenureYears { get; set; }
    public int? TargetSupport { get; set; }
    public int? RegionalInfluence { get; set; }
    public int? ActiveTroops { get; set; }
    public int? MaxOfficeTroops { get; set; }
    public int? Prestige { get; set; }
    public double? Warfare { get; set; }
    public double? VeteranStrength { get; set; }
}

internal struct LocalRevoltAuthorityDecision
{
    public int ModelVersion;
    public double? GovernorScore, OfficerScore, GovernorWinChance, Roll;
    public LocalOfficeKind WinnerOffice;
}

internal static class LocalRevoltAuthorityCore
{
    private const int ModelVersion = 2;
    private const int FullTenureYears = 20;

    internal static LocalRevoltAuthorityDecision Decide(in LocalRevoltAuthorityInput input, ulong drawKey)
    {
        var governor = new AuthorityScore();
        governor.Add(Normalize(input.Governance, LineageRules.RULER_GOVERNANCE_MAX), 40);
        governor.Add(Normalize(input.TenureYears, FullTenureYears), 20);
        governor.Add(Normalize(input.TargetSupport, LoyalistResponsePlanner.MaximumAuthoritySupport), 25);
        governor.Add(Normalize(input.RegionalInfluence, 100), 15);

        var officer = new AuthorityScore();
        // The same national denominator cancels when comparing shares to the largest current office.
        officer.Add(input.MaxOfficeTroops.HasValue ? Normalize(input.ActiveTroops, input.MaxOfficeTroops.Value) : null, 50);
        int[] warfareThresholds = LineageRules.ABILITY_TIER_THRESHOLDS;
        officer.Add(Normalize(input.Warfare, warfareThresholds[warfareThresholds.Length - 1]), 25);
        officer.Add(Normalize(input.VeteranStrength, 1), 15);
        officer.Add(Normalize(input.Prestige, LoyalistResponsePlanner.MaximumPersonalPrestige), 10);

        var result = new LocalRevoltAuthorityDecision
        {
            ModelVersion = ModelVersion, GovernorScore = governor.Value, OfficerScore = officer.Value
        };
        if (!result.GovernorScore.HasValue || !result.OfficerScore.HasValue) return result;

        double difference = result.GovernorScore.Value - result.OfficerScore.Value;
        double chance = Math.Max(15, Math.Min(85, 50 + 0.5 * difference));
        double roll = (drawKey >> 11) * (1.0 / (1UL << 53)) * 100.0;
        result.GovernorWinChance = chance;
        result.Roll = roll;
        result.WinnerOffice = roll < chance ? LocalOfficeKind.Governor : LocalOfficeKind.Officer;
        return result;
    }

    internal static ulong DrawKey(long worldSeed, long crisisId, long cityId, long governorId, long officerId,
        long governorTargetId = -1, long officerTargetId = -1)
    {
        ulong key = Mix(unchecked((ulong)worldSeed) ^ 0x7D5929B3444C30B9UL);
        key = Mix(key ^ unchecked((ulong)crisisId));
        key = Mix(key ^ unchecked((ulong)cityId));
        key = Mix(key ^ unchecked((ulong)governorId));
        key = Mix(key ^ unchecked((ulong)officerId));
        key = Mix(key ^ unchecked((ulong)governorTargetId));
        return Mix(key ^ unchecked((ulong)officerTargetId));
    }

    private static ulong Mix(ulong value)
    {
        // SplitMix64 finalizer keeps sequential in-world identities from biasing the draw.
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            return value ^ (value >> 31);
        }
    }

    private static double? Normalize(double? value, double maximum)
    {
        if (maximum < 0 || !value.HasValue || value.Value < 0 ||
            double.IsNaN(value.Value) || double.IsInfinity(value.Value)) return null;
        if (maximum == 0) return value.Value == 0 ? 0 : null;
        return Math.Min(value.Value, maximum) / maximum;
    }

    private struct AuthorityScore
    {
        private double _points;
        private int _weight;

        internal void Add(double? factor, int weight)
        {
            if (!factor.HasValue) return;
            _points += factor.Value * weight;
            _weight += weight;
        }

        internal double? Value => _weight == 0 ? null : 100 * _points / _weight;
    }
}
