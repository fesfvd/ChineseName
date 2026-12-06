using System;

namespace Chinese_Name.utils;

internal enum RestorationUnionEligibility
{
    NotSame,
    RecruitOnly,
    WarEligible,
    Disqualified
}

internal enum RestorationBranchStatus
{
    Invalid,
    LegalUnformed,
    Confirmed
}

internal enum RestorationPowerRelation
{
    Unknown,
    Tie,
    FirstStronger,
    SecondStronger
}

internal enum RestorationPowerBand
{
    Unknown,
    Tie,
    Under115,
    From115To150,
    From150To200,
    AtLeast200
}

internal enum RestorationLeaderTrait
{
    None,
    Merciful,
    Orderly,
    Deliberate,
    Loyal,
    RiskTaking,
    Domineering,
    Covetous,
    Hegemon
}

internal enum RestorationCaptureOutcome
{
    Pending,
    NoUnion,
    AttackerVictory,
    DefenderVictory
}

internal readonly struct RestorationBranchFacts
{
    internal readonly bool RootKnown;
    internal readonly long RootKingdomId;
    internal readonly int RootDynastyIndex;
    internal readonly bool HasCity;
    internal readonly RestorationBranchStatus Status;

    internal RestorationBranchFacts(bool rootKnown, long rootKingdomId, int rootDynastyIndex,
        bool hasCity, RestorationBranchStatus status)
    {
        RootKnown = rootKnown;
        RootKingdomId = rootKingdomId;
        RootDynastyIndex = rootDynastyIndex;
        HasCity = hasCity;
        Status = status;
    }
}

internal readonly struct RestorationRouteWeights
{
    internal readonly int Recruit;
    internal readonly int OrdinaryWar;
    internal readonly int TotalWar;
    internal readonly int Wait;

    internal RestorationRouteWeights(int recruit, int ordinaryWar, int totalWar, int wait)
    {
        Recruit = recruit;
        OrdinaryWar = ordinaryWar;
        TotalWar = totalWar;
        Wait = wait;
    }

    internal bool IsValid => Recruit >= 0 && OrdinaryWar >= 0 && TotalWar >= 0 && Wait >= 0 &&
        Recruit + OrdinaryWar + TotalWar + Wait == 100;
}

internal static class RestorationUnionCore
{
    internal static RestorationUnionEligibility AssessPair(
        RestorationBranchFacts first, RestorationBranchFacts second)
    {
        if (!first.RootKnown || !second.RootKnown || first.RootKingdomId < 0 || second.RootKingdomId < 0 ||
            first.RootDynastyIndex <= 0 || second.RootDynastyIndex <= 0 ||
            first.RootKingdomId != second.RootKingdomId || first.RootDynastyIndex != second.RootDynastyIndex)
            return RestorationUnionEligibility.NotSame;

        if (!first.HasCity || !second.HasCity || first.Status == RestorationBranchStatus.Invalid ||
            second.Status == RestorationBranchStatus.Invalid)
            return RestorationUnionEligibility.Disqualified;

        if (first.Status == RestorationBranchStatus.Confirmed && second.Status == RestorationBranchStatus.Confirmed)
            return RestorationUnionEligibility.WarEligible;

        if (first.Status == RestorationBranchStatus.Confirmed && second.Status == RestorationBranchStatus.LegalUnformed ||
            second.Status == RestorationBranchStatus.Confirmed && first.Status == RestorationBranchStatus.LegalUnformed)
            return RestorationUnionEligibility.RecruitOnly;

        return RestorationUnionEligibility.Disqualified;
    }

    internal static RestorationRouteWeights Weights(RestorationPowerBand band, int diplomacyTier,
        int militaryTier, RestorationLeaderTrait highestTrait)
        => Weights(band, diplomacyTier, militaryTier, highestTrait, RestorationLeaderTrait.None);

    internal static RestorationRouteWeights Weights(RestorationPowerBand band, int diplomacyTier,
        int militaryTier, RestorationLeaderTrait highestTrait, RestorationLeaderTrait opposingTrait)
    {
        RestorationRouteWeights weights;
        switch (band)
        {
            case RestorationPowerBand.Under115: weights = new RestorationRouteWeights(35, 15, 0, 50); break;
            case RestorationPowerBand.From115To150: weights = new RestorationRouteWeights(45, 30, 5, 20); break;
            case RestorationPowerBand.From150To200: weights = new RestorationRouteWeights(35, 35, 20, 10); break;
            case RestorationPowerBand.AtLeast200: weights = new RestorationRouteWeights(20, 30, 45, 5); break;
            default: return new RestorationRouteWeights(0, 0, 0, 100);
        }

        int diplomacy = SafeTier(diplomacyTier);
        int military = SafeTier(militaryTier);
        int difference = Math.Min(4, Math.Abs(diplomacy - military));
        int abilityMoved = 0;
        if (diplomacy > military)
        {
            for (int i = 0; i < difference; i++)
            {
                int budget = 20 - abilityMoved;
                int ordinary = Math.Min(Math.Min(5, weights.OrdinaryWar), budget);
                int total = Math.Min(Math.Min(5, weights.TotalWar), budget - ordinary);
                if (ordinary + total == 0) break;
                abilityMoved += ordinary + total;
                weights = new RestorationRouteWeights(weights.Recruit + ordinary + total,
                    weights.OrdinaryWar - ordinary, weights.TotalWar - total, weights.Wait);
            }
        }
        else if (military > diplomacy)
        {
            for (int i = 0; i < difference; i++)
            {
                int move = Math.Min(10, Math.Min(20 - abilityMoved, weights.Recruit));
                if (move == 0) break;
                int ordinary = Math.Min(5, move);
                int total = move - ordinary;
                abilityMoved += move;
                weights = new RestorationRouteWeights(weights.Recruit - move, weights.OrdinaryWar + ordinary,
                    weights.TotalWar + total, weights.Wait);
            }
        }

        bool conciliatory = IsConciliatory(highestTrait);
        bool aggressive = IsAggressive(highestTrait);
        bool opposingConciliatory = IsConciliatory(opposingTrait);
        bool opposingAggressive = IsAggressive(opposingTrait);
        if (conciliatory && opposingAggressive || aggressive && opposingConciliatory)
            return weights;

        if (conciliatory)
        {
            int move = Math.Min(15, weights.TotalWar);
            weights = new RestorationRouteWeights(weights.Recruit + move, weights.OrdinaryWar,
                weights.TotalWar - move, weights.Wait);
        }
        else if (IsAggressive(highestTrait))
        {
            int move = Math.Min(15, weights.Wait + weights.Recruit);
            int fromWait = Math.Min(move, weights.Wait);
            weights = new RestorationRouteWeights(weights.Recruit - (move - fromWait), weights.OrdinaryWar,
                weights.TotalWar + move, weights.Wait - fromWait);
        }

        return weights;
    }

    internal static RestorationCaptureOutcome ResolveLastCity(bool evidenceKnown, bool targetStillEligible,
        int remainingCities, long attackerKingdomId, long defenderKingdomId, long newOwnerKingdomId)
    {
        if (!evidenceKnown || remainingCities < 0) return RestorationCaptureOutcome.Pending;
        if (!targetStillEligible) return RestorationCaptureOutcome.NoUnion;
        if (remainingCities > 0) return RestorationCaptureOutcome.Pending;
        if (newOwnerKingdomId == attackerKingdomId) return RestorationCaptureOutcome.AttackerVictory;
        if (newOwnerKingdomId == defenderKingdomId) return RestorationCaptureOutcome.DefenderVictory;
        return RestorationCaptureOutcome.NoUnion;
    }

    internal static int AcceptanceChance(RestorationPowerBand band, int recipientDiplomacyTier,
        int recipientMilitaryTier, RestorationLeaderTrait highestTrait)
        => AcceptanceChance(band, recipientDiplomacyTier, recipientMilitaryTier, highestTrait, false, false);

    internal static int AcceptanceChance(RestorationPowerBand band, int recipientDiplomacyTier,
        int recipientMilitaryTier, RestorationLeaderTrait highestTrait, bool strengthAdmiring,
        bool proposerStronger)
    {
        int bandBonus;
        switch (band)
        {
            case RestorationPowerBand.Under115: bandBonus = 0; break;
            case RestorationPowerBand.From115To150: bandBonus = 10; break;
            case RestorationPowerBand.From150To200: bandBonus = 20; break;
            case RestorationPowerBand.AtLeast200: bandBonus = 30; break;
            default: return 0;
        }

        int diplomacyLead = Math.Min(4, Math.Max(0, SafeTier(recipientDiplomacyTier) -
            SafeTier(recipientMilitaryTier)));
        int chance = 35 + bandBonus + diplomacyLead * 5;
        switch (highestTrait)
        {
            case RestorationLeaderTrait.Merciful: chance += 15; break;
            case RestorationLeaderTrait.Loyal:
            case RestorationLeaderTrait.Orderly: chance += 10; break;
            case RestorationLeaderTrait.RiskTaking:
            case RestorationLeaderTrait.Domineering: chance -= 15; break;
        }
        if (strengthAdmiring && proposerStronger) chance += 10;
        return Math.Max(5, Math.Min(90, chance));
    }

    private static int SafeTier(int tier) => Math.Max(0, tier);
    private static bool IsConciliatory(RestorationLeaderTrait trait) =>
        trait == RestorationLeaderTrait.Merciful || trait == RestorationLeaderTrait.Orderly ||
        trait == RestorationLeaderTrait.Deliberate || trait == RestorationLeaderTrait.Loyal;
    private static bool IsAggressive(RestorationLeaderTrait trait) =>
        trait == RestorationLeaderTrait.RiskTaking || trait == RestorationLeaderTrait.Domineering ||
        trait == RestorationLeaderTrait.Covetous || trait == RestorationLeaderTrait.Hegemon;
}
