using System;

namespace Chinese_Name.utils;

internal enum LocalOfficeStance { Unknown, Compare, Court, Opposition }

/// <summary>已核事实的独立百分点。null 是缺证，0 是已知无修正。</summary>
internal readonly struct LocalOfficeLoyaltyInput
{
    internal readonly bool? AppointedUnderRuler;
    internal readonly int? Kinship, RulerPrestige, SubjectTraits, RulerTraits, AbilityGap, CultureRelation;
    internal readonly int? Favor, Control, ReachPercent, Risk, Mood, MinorRuler, ConcentratedCommand;

    internal LocalOfficeLoyaltyInput(int? kinship, bool? appointedUnderRuler, int? rulerPrestige,
        int? favor, int? control, int? reachPercent, int? risk, int? subjectTraits = 0,
        int? rulerTraits = 0, int? abilityGap = 0, int? cultureRelation = 0,
        int? concentratedCommand = 0, int? mood = 0, int? minorRuler = 0)
    {
        Kinship = kinship;
        AppointedUnderRuler = appointedUnderRuler;
        RulerPrestige = rulerPrestige;
        SubjectTraits = subjectTraits;
        RulerTraits = rulerTraits;
        AbilityGap = abilityGap;
        CultureRelation = cultureRelation;
        Favor = favor;
        Control = control;
        ReachPercent = reachPercent;
        Risk = risk;
        Mood = mood;
        MinorRuler = minorRuler;
        ConcentratedCommand = concentratedCommand;
    }
}

internal readonly struct LocalOfficeLoyaltyBreakdown
{
    internal const int Baseline = 30;
    internal const int OppositionThreshold = 25;
    internal const int CourtThreshold = 55;
    internal const int AppointmentBonus = 4;
    internal const int FavorCap = 4;
    internal readonly int? Kinship, Appointment, RulerPrestige, SubjectTraits, RulerTraits, AbilityGap,
        CultureRelation, ConcentratedCommand, Favor, Control, ReachPercent, Risk, Mood, MinorRuler, Total;
    internal readonly LocalOfficeStance Stance;
    internal int? Dynasty => 0;
    internal int? Victory => 0;
    internal int? WarPressure => 0;
    internal int? RealmCapacity => 0;
    internal int? Governance => 0;
    internal bool Known => Total.HasValue;
    internal int KnownSubtotal => Baseline + (Kinship ?? 0) + (Appointment ?? 0) + (RulerPrestige ?? 0) +
        (SubjectTraits ?? 0) + (RulerTraits ?? 0) + (AbilityGap ?? 0) + (CultureRelation ?? 0) +
        (ConcentratedCommand ?? 0) + (Favor ?? 0) + (Mood ?? 0) + (MinorRuler ?? 0);

    internal LocalOfficeLoyaltyBreakdown(LocalOfficeLoyaltyInput input)
    {
        Kinship = input.Kinship;
        Appointment = input.AppointedUnderRuler.HasValue ? input.AppointedUnderRuler.Value ? AppointmentBonus : 0 : null;
        ReachPercent = input.ReachPercent;
        RulerPrestige = LocalOfficeLoyaltyCore.LocalPrestige(input.RulerPrestige, ReachPercent);
        SubjectTraits = input.SubjectTraits;
        RulerTraits = input.RulerTraits;
        AbilityGap = input.AbilityGap;
        CultureRelation = input.CultureRelation;
        ConcentratedCommand = input.ConcentratedCommand == 0 ||
            (input.ConcentratedCommand >= -15 && input.ConcentratedCommand <= -5) ? input.ConcentratedCommand : null;
        Favor = input.Favor;
        Control = input.Control;
        Risk = input.Risk;
        Mood = input.Mood;
        MinorRuler = input.MinorRuler;
        Total = Baseline + Kinship + Appointment + RulerPrestige + SubjectTraits + RulerTraits + AbilityGap +
            CultureRelation + ConcentratedCommand + Favor + Mood + MinorRuler;
        Stance = !Total.HasValue ? LocalOfficeStance.Unknown :
            Total.Value < OppositionThreshold ? LocalOfficeStance.Opposition :
            Total.Value >= CourtThreshold ? LocalOfficeStance.Court : LocalOfficeStance.Compare;
    }
}

internal static class LocalOfficeLoyaltyCore
{
    internal static LocalOfficeLoyaltyBreakdown Evaluate(LocalOfficeLoyaltyInput input) =>
        new LocalOfficeLoyaltyBreakdown(input);

    internal static int? Reach(double distanceRatio, bool? connected)
    {
        if (!(distanceRatio >= 0) || double.IsInfinity(distanceRatio)) return null;
        if (distanceRatio < .10) return 100;
        if (distanceRatio < .25) return 90;
        if (distanceRatio < .45) return 75;
        return connected.HasValue ? connected.Value ? 55 : 35 : null;
    }

    private static int Scale(double value, int percent) =>
        (int)Math.Round(value * percent / 100, MidpointRounding.AwayFromZero);

    internal static int? LocalPrestige(int? prestige, int? reach) => prestige >= 0 && reach.HasValue
        ? Scale(RulerPrestigeCore.Influence(prestige.Value), reach.Value) : null;

    internal static int? Favor(float diplomacy, bool merciful, bool fierce)
    {
        if (float.IsNaN(diplomacy) || float.IsInfinity(diplomacy)) return null;
        int percent = merciful == fierce ? 35 : merciful ? 50 : 20;
        return Math.Min(LocalOfficeLoyaltyBreakdown.FavorCap, Scale(Math.Max(0, Math.Min(30, diplomacy)), percent));
    }

    private static int? Policy(float ability, int percent) => float.IsNaN(ability) || float.IsInfinity(ability)
        ? null : Scale(Math.Max(0, Math.Min(30, ability)), percent);

    internal static int? Control(float stewardship, bool suspicious, int? reach)
    {
        int? control = Policy(stewardship, suspicious ? 65 : 50);
        if (!control.HasValue) return null;
        int percent = reach switch { 100 => 100, 90 => 85, 75 => 65, 55 => 40, 35 => 20, _ => 0 };
        return percent > 0 ? Scale(control.Value, percent) : null;
    }

    internal static int? Kinship(KinGraph graph, long holder, long ruler, bool filial, bool rebel)
    {
        if (holder == ruler) return 0;
        if (graph == null || !graph.TryGet(holder, out _) || !graph.TryGet(ruler, out _)) return null;
        var first = graph.Ancestors(holder, 4);
        var second = graph.Ancestors(ruler, 4);
        int distance = 5;
        bool complete = true;
        foreach (var entry in first)
        {
            if (second.TryGetValue(entry.Key, out var other))
                distance = Math.Min(distance, Math.Max(entry.Value.distance, other.distance));
            if (entry.Value.distance < 4 && !graph.TryGet(entry.Key, out _)) complete = false;
        }
        if (distance == 5)
        {
            if (!complete) return null;
            foreach (var entry in second)
                if (entry.Value.distance < 4 && !graph.TryGet(entry.Key, out _)) return null;
            return 0;
        }
        int points = distance switch { 1 => 15, 2 => 10, 3 => 5, _ => 2 };
        return rebel ? 0 : points + (filial ? 5 : 0);
    }

    internal static int? ActionModifier(int? risk, int? control, bool covetsThrone, bool protectsDynasty) =>
        risk - control + (covetsThrone ? 12 : 0) - (protectsDynasty ? 12 : 0);

    internal static bool CanRise(LocalOfficeLoyaltyBreakdown? loyalty, bool covetsThrone)
    {
        if (loyalty?.Stance != LocalOfficeStance.Opposition) return false;
        var score = loyalty.Value;
        return LocalOfficeLoyaltyBreakdown.OppositionThreshold - score.Total +
            ActionModifier(score.Risk, score.Control, covetsThrone, false) > 0;
    }
}
