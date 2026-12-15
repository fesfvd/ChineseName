using System;
using System.Collections.Generic;
using System.Globalization;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

public sealed class PosthumousInput
{
    public long kingdomId = -1, reignId = -1;
    public int reignWorldLand = -1, reignWorldPop = -1, peakLand = -1, endWorldLand = -1, endWorldPop = -1;
    public int reignLand = -1, endLand = -1, reignCities = -1, peakCities = -1, endCities = -1;
    public int reignPopulation = -1, endPopulation = -1, offspringCount = -1, livingOffspringCount = -1;
    public int deathAge = -1, accessionAge = -1, years, traitMask, dynastyPriorCount;
    public double dynastyMedianGong, legitimacy;
    public int warWon, warLost, warPeace, deadOurs, deadTheirs, annexed, rebDefWins;
    public int cityRevolt, civilWar, schism, famine, plague, otherDisaster;
    public int builds, newCities, books, cultureCreated, cultureChanged, diplomacy, mercifulRites;
    public int personalKills, personalLoot, ascensions, destructiveRites, brokenAlliances, madnessRite;
    public bool isFounder, isUsurper, imperial, lostMandate, restored, countryEnded;
    public bool restorationSovereign, revival;
    public bool contemporaryScaleQualified, activeUsurpation, provenRegicide;
    public bool statsKnown = true;
    public string deathCause = "";

    internal PosthumousInput Copy() => (PosthumousInput)MemberwiseClone();
}

public sealed class PosthumousGlobalUsage
{
    public readonly Dictionary<string, int> LastCharCounts = new Dictionary<string, int>(StringComparer.Ordinal);
    public readonly Dictionary<string, int> FullPairCounts = new Dictionary<string, int>(StringComparer.Ordinal);

    public void RecordTitle(string title)
    {
        if (string.IsNullOrEmpty(title)) return;
        Increment(LastCharCounts, title.Substring(title.Length - 1));
        if (title.Length == 2) Increment(FullPairCounts, title);
    }

    private static void Increment(Dictionary<string, int> counts, string key)
    {
        counts.TryGetValue(key, out int used);
        counts[key] = used + 1;
    }
}

[Flags]
public enum PosthumousFaultTrigger { None = 0, Loss = 1, Unrest = 2, Calamity = 4 }

public enum PosthumousDispute { None, UsurperWithMerit, HighMeritWithVice, MeritWithFault }

public sealed class PosthumousOutcome
{
    public string Word = "", SenseId = "", Phrase = "", Source = "", DisputeText = "", ReasonText = "";
    public PosthumousNature Nature;
    public PosthumousAxis Axis;
    public PosthumousDispute DisputeKind;
    public PosthumousFaultTrigger FaultTriggerMask;
    public bool HasProvenVice;
    public bool IsLiterary, IsDouble, IsFaultPair, IsImperialPair, UsedSameDynastyReuse;
    public double Gong, MartialScore, CivilScore, SteadyScore, Loss, Unrest, Calamity;
    public int FaultTier, RebukeTier, ScaleTier;
}

public sealed class PosthumousRevisionInput
{
    public PosthumousInput subject;
    public PosthumousOutcome initial;
    public bool formerLeader, formerLastRuler, dead, restorationSucceeded, usurped, priorUsurperRevision;
    public int year = -1;
    public string issuer = "";
}

public sealed class PosthumousRevision
{
    public string Word, Reason, Issuer;
    public int Year, Kind;
}

public struct ContemporaryKingdomSample
{
    public long kingdomId;
    public int cities, land, pop;
    public bool landKnown, popKnown;
}

public struct PosthumousContemporaryMeasure
{
    public double landShare, popShare;
    public int landRank, popRank, comparableKingdoms;
    public bool landRank1Sole, popRank1Sole, landDimensionValid, popDimensionValid;
}

// Wave 2 holds one window per reign and starts with a default state at any tenure boundary.
public struct PosthumousContemporaryState
{
    public int lastYear, landYears, popYears;
    public bool qualified;
}

public static class PosthumousModelCore
{
    public static Dictionary<long, PosthumousContemporaryMeasure> MeasureContemporaryScale(
        IReadOnlyList<ContemporaryKingdomSample> samples)
    {
        long landTotal = 0, popTotal = 0;
        bool landValid = true, popValid = true;
        var land = new List<int>();
        var pop = new List<int>();
        foreach (var sample in samples)
        {
            if (sample.cities <= 0) continue;
            landValid &= sample.landKnown && sample.land >= 0;
            popValid &= sample.popKnown && sample.pop >= 0;
            landTotal += sample.land;
            popTotal += sample.pop;
            land.Add(sample.land);
            pop.Add(sample.pop);
        }
        landValid &= landTotal > 0;
        popValid &= popTotal > 0;
        var lands = landValid ? ContemporaryRanks(land) : null;
        var pops = popValid ? ContemporaryRanks(pop) : null;
        var result = new Dictionary<long, PosthumousContemporaryMeasure>(land.Count);
        foreach (var sample in samples)
        {
            if (sample.cities <= 0) continue;
            result.Add(sample.kingdomId, new PosthumousContemporaryMeasure
            {
                comparableKingdoms = land.Count,
                landDimensionValid = landValid,
                popDimensionValid = popValid,
                landShare = landValid ? sample.land / (double)landTotal : -1,
                popShare = popValid ? sample.pop / (double)popTotal : -1,
                landRank = landValid ? lands[sample.land] : -1,
                popRank = popValid ? pops[sample.pop] : -1,
                landRank1Sole = landValid && sample.land == land[0] && (land.Count == 1 || land[0] > land[1]),
                popRank1Sole = popValid && sample.pop == pop[0] && (pop.Count == 1 || pop[0] > pop[1])
            });
        }
        return result;
    }

    private static Dictionary<int, int> ContemporaryRanks(List<int> values)
    {
        values.Sort((a,b) => b.CompareTo(a));
        var ranks = new Dictionary<int, int>();
        for (int i = 0; i < values.Count; ++i)
            if (i == 0 || values[i] != values[i - 1])
                ranks.Add(values[i], i + 1);
        return ranks;
    }

    public static void AdvanceContemporaryWindow(ref PosthumousContemporaryState state, int year,
        int cities, int comparableKingdoms, bool landValid, double landShare, int landRank, bool landSoleFirst,
        bool popValid, double popShare, int popRank, bool popSoleFirst)
    {
        if (state.qualified || (state.landYears > 0 || state.popYears > 0) && year <= state.lastYear) return;
        bool consecutive = (long)year == (long)state.lastYear + 1;
        bool manyCities = cities >= 2 && comparableKingdoms >= 2;
        bool oneCity = cities == 1 && comparableKingdoms >= 3;
        bool landLine = landValid && landShare >= .10 && (manyCities || oneCity && landRank == 1 && landSoleFirst);
        bool popLine = popValid && popShare >= .12 && (manyCities || oneCity && popRank == 1 && popSoleFirst);
        state.landYears = landLine ? 1 + (consecutive ? state.landYears : 0) : 0;
        state.popYears = popLine ? 1 + (consecutive ? state.popYears : 0) : 0;
        state.lastYear = year;
        state.qualified = state.landYears >= 3 || state.popYears >= 3;
    }

    private static double Limit(double v, double lo = 0, double hi = 1) { return Math.Min(hi, Math.Max(lo, v)); }
    private static double Growth(int start, int finish, double floor, double factor)
    {
        return start >= 0 && finish >= 0 ? (finish - (double)start) / Math.Max(floor, factor * start) : 0;
    }
    private static double Loss(int peak, int end)
    {
        return peak > 0 && end >= 0 ? Limit((peak - (double)end) / peak) : 0;
    }
    private static bool Bit(PosthumousInput x, int bit) { return (x.traitMask & (1 << bit)) != 0; }
    private static bool Violent(string cause)
    {
        return cause == ChronicleText.DeathCauseBattle || cause == ChronicleText.DeathCauseSlain
            || cause == ChronicleText.DeathCauseRaid || cause == ChronicleText.DeathCauseBeast || cause == ChronicleText.DeathCauseViolent;
    }

    private static bool PeacefulEnd(string cause)
    {
        return cause == ChronicleText.DeathCauseNatural || cause == ChronicleText.DeathCauseIllness;
    }

    private static bool Eligible(PosthumousEligibility requirement, PosthumousInput x, Facts f)
    {
        switch (requirement)
        {
            case PosthumousEligibility.Minor: return f.minor;
            case PosthumousEligibility.ChildAccession: return f.minor && x.accessionAge > 0 && x.accessionAge <= 12;
            case PosthumousEligibility.Unavailable: return false;
            case PosthumousEligibility.Midlife: return x.deathAge >= 20 && x.deathAge <= 45;
            case PosthumousEligibility.ShortLife: return x.deathAge >= 1 && x.deathAge <= 45;
            case PosthumousEligibility.EarlyLife: return x.deathAge >= 1 && x.deathAge <= 35;
            case PosthumousEligibility.PeacefulEnd: return PeacefulEnd(x.deathCause);
            case PosthumousEligibility.Longevity: return f.longevity;
            case PosthumousEligibility.Calamity: return f.calamity;
            case PosthumousEligibility.NationalCalamity: return f.nationalCalamity;
            case PosthumousEligibility.KilledByEnemy:
                return x.deathCause == ChronicleText.DeathCauseBattle || x.deathCause == ChronicleText.DeathCauseRaid;
            default: return true;
        }
    }

    private sealed class Facts
    {
        public double growth, gain, net, agency, landShare, popShare;
        public bool longevity, weak, early, minor, calamity, nationalCalamity, defeat, martialUnfulfilled;
        public string viceWord = "", viceReason = "";
        public readonly Dictionary<string,KeyValuePair<double,string>> viceEvidence = new Dictionary<string,KeyValuePair<double,string>>(StringComparer.Ordinal);
    }

    private static Facts Measure(PosthumousInput x, PosthumousOutcome o)
    {
        var f = new Facts();
        int cities = Math.Max(x.peakCities, Math.Max(x.reignCities, x.endCities));
        int land = Math.Max(x.peakLand, Math.Max(x.reignLand, x.endLand));
        int wl = x.endWorldLand > 0 ? x.endWorldLand : x.reignWorldLand;
        int wp = x.endWorldPop > 0 ? x.endWorldPop : x.reignWorldPop;
        int pop = Math.Max(x.reignPopulation, x.endPopulation);
        f.landShare = wl > 0 && land > 0 ? (double)land / wl : -1;
        f.popShare = wp > 0 && pop > 0 ? (double)pop / wp : -1;
        bool absolute = f.landShare < 0 && f.popShare < 0;
        o.ScaleTier = cities >= 6 && (absolute ? cities >= 12 : f.landShare >= .22 || f.popShare >= .25) ? 2
            : cities >= 4 && (absolute ? cities >= 6 : f.landShare >= .10 || f.popShare >= .12) ? 1 : 0;
        double worldGain = wl > 0 && x.reignLand >= 0 ? Math.Max(0, land - x.reignLand) / (double)wl : 0;
        f.gain = Limit(Math.Max(4 * worldGain, Math.Max(Growth(x.reignCities, cities, 2, .5), Growth(x.reignLand, land, 100, .5))));
        f.growth = Limit(Growth(x.reignPopulation, x.endPopulation, 50, 1), -1, 1);
        int wars = x.warWon + x.warLost + x.warPeace;
        f.net = wars > 0 ? Limit((x.warWon - 1.25 * x.warLost) / wars, -1, 1) : 0;
        double peace = wars > 0 ? (double)x.warPeace / wars : x.years >= 5 ? .5 : 0;
        double decay = 1 + Math.Max(0, x.years) / 20.0;
        o.Loss = Math.Max(Loss(cities, x.endCities), Loss(land, x.endLand));
        double cityLoss = Loss(cities, x.endCities);
        double localScale = Limit(4.0 / Math.Max(1, cities));
        double localWeight = Math.Max(localScale, Limit(2 * cityLoss));
        bool repelledWithoutCityLoss = x.endCities >= cities && cities > 0 && o.Loss < .15 && x.rebDefWins > 0;
        double cityUnrest = x.cityRevolt * .30 * localWeight * (repelledWithoutCityLoss ? .5 : 1);
        double civilUnrest = x.civilWar * .80 * (repelledWithoutCityLoss ? .75 : 1);
        o.Unrest = Limit((cityUnrest + civilUnrest) / decay);
        o.Calamity = Limit((x.famine * .70 + x.plague * .45) / decay);
        double decline = Loss(x.reignPopulation, x.endPopulation);
        if (!x.countryEnded && o.Loss < .15 && x.endCities != 0 && wars == 0 && x.annexed == 0
            && x.rebDefWins == 0 && x.cityRevolt == 0 && x.civilWar == 0
            && x.reignPopulation > 0 && x.endPopulation >= 0)
            o.Calamity = Math.Max(o.Calamity, .50 * decline);
        RateFault(o);
        double building = Limit((x.builds + x.newCities) / (1 + x.years / 3.0));
        double letters = Limit((x.books + 2 * x.cultureCreated + .5 * (x.cultureCreated + x.cultureChanged)) / 6.0);
        double diplomacy = Limit(x.diplomacy / (1 + x.years / 5.0));
        double benevolence = Limit((x.mercifulRites + (Bit(x,7) ? 1 : 0) + (Bit(x,8) ? 1 : 0) + (Bit(x,9) ? 1 : 0)) / 3.0);
        o.MartialScore = Limit(54 * f.gain + 22 * Math.Max(0,f.net) + 8 * Limit(x.warWon / 4.0)
            + 7.5 * Limit(x.annexed,0,2) + 6.5 * Limit(x.rebDefWins,0,2)
            + (Bit(x,25) || Bit(x,27) ? 6 : 0) + (x.personalKills >= 5 ? 4 : 0), 0,100);
        o.CivilScore = Limit(40 * Math.Max(0,f.growth) + 18 * building + 16 * letters + 12 * diplomacy + 12 * benevolence
            + (Bit(x,16) || Bit(x,17) || Bit(x,18) ? 10 : 0) + (Bit(x,22) ? 6 : 0) + (Bit(x,23) ? 6 : 0),0,100);
        o.SteadyScore = Limit(35 * Limit(x.years / 25.0) + 25 * peace + (o.Unrest < .15 && o.Loss < .05 ? 20 : 0)
            + 15 * Limit((f.growth + .1) / .4) + (Bit(x,7) || Bit(x,8) || Bit(x,9) || Bit(x,23) ? 10 : 0),0,100);
        double baseGong = Limit(42 + .38 * o.MartialScore + .34 * o.CivilScore + .16 * o.SteadyScore
            + 6 * Limit(x.legitimacy) + (x.isFounder ? 6 : 0) + (x.imperial ? 6 : 0) + (x.restorationSovereign || x.revival ? 5 : 0)
            - 12 * Math.Max(0,-f.growth) - 10 * Math.Max(0,-f.net),0,100);
        o.Gong = Limit(baseGong + (x.dynastyPriorCount >= 2 && baseGong >= 45 ? Limit(.2 * (baseGong - x.dynastyMedianGong),-5,6) : 0),0,100);
        RateVice(x,o,f);
        f.agency = wars + x.annexed + x.rebDefWins + x.builds + x.newCities + x.diplomacy + x.books + x.cultureCreated
            + x.cultureChanged + x.ascensions + x.personalKills + x.mercifulRites + x.brokenAlliances;
        f.minor = x.deathAge > 0 && x.deathAge < 20;
        f.longevity = x.deathAge >= 65 && (PeacefulEnd(x.deathCause) || x.deathCause == ChronicleText.DeathCausePlague)
            && o.Loss < .15 && f.growth >= -.05;
        f.weak = f.agency == 0 && x.years >= 15 && f.gain <= .1 && Math.Abs(f.growth) <= .1 && o.Loss < .1
            && o.Unrest < .3 && o.Calamity < .3 && o.RebukeTier == 0;
        f.defeat = f.growth <= -.3 && (f.net <= -.5 || o.Loss >= .3);
        f.nationalCalamity = x.countryEnded || f.defeat || o.Calamity >= .30 || o.Unrest >= .30;
        f.calamity = Violent(x.deathCause) || f.nationalCalamity;
        bool lostGains = cities > x.reignCities && x.reignCities >= 0 && x.endCities >= 0 && x.endCities <= x.reignCities
            || land > x.reignLand && x.reignLand >= 0 && x.endLand >= 0 && x.endLand <= x.reignLand;
        f.martialUnfulfilled = x.warLost > 0 || lostGains && (x.warWon > 0 || x.annexed > 0 || x.rebDefWins > 0);
        bool shortViolent = x.years <= 2 && x.deathAge >= 20 && x.deathAge <= 50 && Violent(x.deathCause);
        f.early = o.Gong < 64 && o.RebukeTier < 2 && (shortViolent
            || x.deathAge >= 20 && x.deathAge <= 35 && x.offspringCount == 0 && (Violent(x.deathCause) || x.years <= 5));
        return f;
    }

    private static void Classify(PosthumousInput x, PosthumousOutcome o, Facts f)
    {
        if (f.minor) { o.Nature = PosthumousNature.Mourning; o.Axis = PosthumousAxis.Minor; }
        else if (x.countryEnded && o.RebukeTier <= 1) { o.Nature = PosthumousNature.Mourning; o.Axis = PosthumousAxis.CalamityFall; }
        else if (o.RebukeTier >= 2 && o.Gong < 72)
        {
            o.Nature = PosthumousNature.Rebuke;
            o.Axis = f.viceWord == "荒" || f.viceWord == "糠" || f.viceWord == "灵" && x.destructiveRites == 0
                ? PosthumousAxis.Disorder : PosthumousAxis.Dark;
        }
        else if (f.early) { o.Nature = PosthumousNature.Mourning; o.Axis = PosthumousAxis.EarlyOrTragic; }
        else if (o.Gong >= 64)
        {
            o.Nature = o.FaultTier == 3 ? PosthumousNature.Neutral : PosthumousNature.Praise;
            o.Axis = o.FaultTier == 3 ? PosthumousAxis.Steady
                : o.MartialScore > 0 && o.MartialScore >= Math.Max(o.SteadyScore, o.CivilScore) ? PosthumousAxis.Martial
                : o.CivilScore > 0 && o.CivilScore >= o.SteadyScore ? PosthumousAxis.Civil
                : PosthumousAxis.Steady;
            o.DisputeKind = o.FaultTier >= 2 ? PosthumousDispute.MeritWithFault
                : o.HasProvenVice ? PosthumousDispute.HighMeritWithVice
                : x.isUsurper ? PosthumousDispute.UsurperWithMerit : PosthumousDispute.None;
        }
        else if (f.weak) { o.Nature = PosthumousNature.Neutral; o.Axis = PosthumousAxis.Weak; }
        else if (x.years <= 2 && f.agency == 0 && o.RebukeTier == 0
            && (Eligible(PosthumousEligibility.ShortLife,x,f) || f.nationalCalamity && !Violent(x.deathCause)))
        { o.Nature = PosthumousNature.Mourning; o.Axis = PosthumousAxis.ShortReign; }
        else if (o.FaultTier >= 2 && (o.Gong < 34 || o.FaultTier == 3))
        {
            o.Nature = PosthumousNature.Rebuke;
            o.Axis = o.Unrest >= .50 ? PosthumousAxis.Disorder : PosthumousAxis.LowNoEvidence;
        }
        else { o.Nature = PosthumousNature.Neutral; o.Axis = o.CivilScore > o.SteadyScore ? PosthumousAxis.CivilNeutral : PosthumousAxis.Steady; }
        o.IsLiterary = o.Nature == PosthumousNature.Praise && o.Axis == PosthumousAxis.Civil;
    }

    public static bool VetoTemple(PosthumousNature nature) { return nature == PosthumousNature.Rebuke; }

    private static PosthumousRevision Revision(PosthumousRevisionInput r, int kind, string word, string reason)
    {
        string when = r.year >= 0 ? ChronicleText.Number(r.year) + "年，" : "";
        return new PosthumousRevision { Kind = kind, Word = word, Issuer = r.issuer, Year = r.year,
            Reason = when + r.issuer + reason + "「" + word + "」。" };
    }

    public static PosthumousRevision EvaluateRestorationPosthumous(PosthumousRevisionInput r)
    {
        if (r == null || !r.restorationSucceeded || !r.dead || !r.formerLeader || !string.IsNullOrEmpty(r.initial?.Word)) return null;
        return Revision(r,1,r.subject != null && r.subject.warWon > 0 ? "烈" : "忠","以起兵复国之功追谥");
    }

    public static PosthumousRevision EvaluateRestorationRehabilitate(PosthumousRevisionInput r)
    {
        if (r == null || !r.restorationSucceeded || !r.dead || string.IsNullOrEmpty(r.initial?.Word)) return null;
        if (!r.priorUsurperRevision && (!r.formerLastRuler || r.initial.RebukeTier >= 2)) return null;
        string word = r.priorUsurperRevision && r.initial.Nature != PosthumousNature.Rebuke ? r.initial.Word : "愍";
        return Revision(r,2,word,"复国雪冤，改谥");
    }

    internal const int DisplacedLineRevision = 4;

    internal static PosthumousRevision EvaluateDisplacedLineRevision(PosthumousRevisionInput r)
    {
        if (!r.dead || string.IsNullOrEmpty(r.initial?.Word)) return null;
        PosthumousOutcome verdict = Pick(r.subject, null, null, null);
        return string.IsNullOrEmpty(verdict.Word) ? null
            : Revision(r, DisplacedLineRevision, verdict.Word, "故支复位，重议谥为");
    }

    public static PosthumousRevision EvaluateUsurperRevision(PosthumousRevisionInput r)
    {
        if (r == null || !r.usurped || !r.formerLastRuler || !r.dead || r.subject == null || string.IsNullOrEmpty(r.initial?.Word)) return null;
        if (r.subject.deathAge <= 0 || r.subject.deathAge < 20) return null;
        var measured = new PosthumousOutcome();
        var facts = Measure(r.subject, measured);
        bool lostCountry = r.subject.countryEnded || r.subject.lostMandate;
        bool vice = measured.HasProvenVice || r.initial.Nature == PosthumousNature.Rebuke;
        if (r.initial.Nature == PosthumousNature.Praise && !vice && measured.FaultTier < 2) return null;
        if (!vice && measured.FaultTier < 2 && !lostCountry) return null;
        string word;
        if (vice)
        {
            word = facts.viceWord;
            if (word.Length == 0) word = r.initial.Word.Length == 1 ? r.initial.Word : "戾";
        }
        else
        {
            string words = r.subject.deathCause == ChronicleText.DeathCauseBattle
                || r.subject.deathCause == ChronicleText.DeathCauseRaid ? "愍湣幽"
                : "愍湣";
            word = words[(int)(DrawFraction(r.subject, "posthumous:revision") * words.Length)].ToString();
        }
        return Revision(r,3,word,vice ? "以先君失德改谥" : lostCountry ? "以失国之故改谥" : "以先君治过改谥");
    }

    public static PosthumousOutcome Evaluate(PosthumousInput input)
    {
        return Pick(input, null, null, null);
    }

    public static PosthumousOutcome EvaluateUnknownStats(int age, int accessionAge)
    {
        var o = new PosthumousOutcome();
        bool minor = age > 0 && age < 20;
        bool childKing = minor && accessionAge > 0 && accessionAge <= 12;
        o.Nature = minor ? PosthumousNature.Mourning : PosthumousNature.Unknown;
        o.Axis = minor ? PosthumousAxis.Minor : PosthumousAxis.Unknown;
        if (minor)
        {
            string id = childKing ? "chong_minor" : "shang_minor";
            foreach (var s in PosthumousSenseBank.Senses) if (s.Id == id) { Assign(o,s); break; }
            o.ReasonText = "合" + o.Source + "「" + o.Phrase + "」，年" + ChronicleText.Number(age) + "而卒。";
        }
        else o.ReasonText = "事迹失载，阙谥。";
        return o;
    }

    private static void Assign(PosthumousOutcome o, PosthumousSense sense)
    {
        o.Word = sense.Word; o.SenseId = sense.Id; o.Phrase = sense.Phrase; o.Source = sense.Source;
    }

    public static PosthumousOutcome Pick(PosthumousInput input, HashSet<string> dynastyUsed,
        Dictionary<string,int> dynastyUsedCounts, PosthumousGlobalUsage globalUsage)
    {
        if (input == null) throw new ArgumentNullException(nameof(input));
        if (!input.statsKnown)
        {
            var fallback = EvaluateUnknownStats(input.deathAge,input.accessionAge);
            if (fallback.Axis == PosthumousAxis.Minor && Used(dynastyUsed,dynastyUsedCounts,fallback.Word))
            {
                PickSingle(input,fallback,new Facts { minor = true },dynastyUsed,dynastyUsedCounts,globalUsage);
                fallback.ReasonText = "合" + fallback.Source + "「" + fallback.Phrase + "」，年"
                    + ChronicleText.Number(input.deathAge) + "而卒。";
            }
            return fallback;
        }
        var o = new PosthumousOutcome();
        var f = Measure(input,o);
        Classify(input,o,f);
        if (!TryPair(input,o,f,dynastyUsed,dynastyUsedCounts,globalUsage))
            PickSingle(input,o,f,dynastyUsed,dynastyUsedCounts,globalUsage);
        WriteReasons(input,o,f);
        return o;
    }

    private static int Count(Dictionary<string,int> counts, string word)
    {
        return counts != null && counts.TryGetValue(word,out int n) ? n : 0;
    }

    private static bool Used(HashSet<string> used, Dictionary<string,int> counts, string word)
    {
        return used != null && used.Contains(word) || Count(counts,word) > 0;
    }

    private static bool TryPair(PosthumousInput x, PosthumousOutcome o, Facts f, HashSet<string> used,
        Dictionary<string,int> counts, PosthumousGlobalUsage global)
    {
        bool serious = o.Nature == PosthumousNature.Praise && (o.FaultTier >= 2 || o.HasProvenVice);
        bool fault = o.ScaleTier >= 1 && serious && o.Gong >= 72 && (o.FaultTier == 2
            || o.HasProvenVice && o.Unrest < .5 && o.Calamity < .5);
        bool imperial = o.ScaleTier >= 1 && x.imperial && x.years >= 5 && o.FaultTier <= 1 && o.Axis != PosthumousAxis.Weak
            && (o.Nature == PosthumousNature.Praise || o.Nature == PosthumousNature.Neutral);
        bool balanced = o.MartialScore >= 55 && o.CivilScore >= 55;
        bool contemporary = o.ScaleTier == 0 && x.contemporaryScaleQualified && balanced;
        bool distinguished = balanced || f.gain > 0 && f.growth >= .25 || o.Gong >= 84;
        bool recovery = x.restorationSovereign || x.revival;
        bool combined = o.Nature == PosthumousNature.Praise && o.FaultTier <= 1 && x.years >= 8
            && (contemporary || o.ScaleTier >= 1 && (distinguished || recovery));
        if (serious ? !fault : !imperial && !combined) return false;
        int pairScale = contemporary ? 1 : o.ScaleTier;
        PosthumousPairEntry best = null;
        double bestScore = -1;
        PosthumousPairEntry special = null;
        double specialScore = -1;
        foreach (var p in PosthumousSenseBank.Pairs)
        {
            if (!Eligible(p.Eligibility,x,f)) continue;
            if (pairScale < p.MinScaleTier || Used(used,counts,p.Word) || Count(global?.FullPairCounts,p.Word) >= 2) continue;
            int score;
            if (fault)
            {
                if (!p.IsFaultPair) continue;
                switch (p.Word)
                {
                    case "悼襄": if (f.gain <= 0) continue; score = 7; break;
                    case "顷襄": if (f.gain <= 0 || o.FaultTier < 2) continue; score = 6; break;
                    case "武灵": if (o.MartialScore < 55 || !o.HasProvenVice && o.Unrest < .30) continue; score = 8; break;
                    case "景湣": if (o.CivilScore < 55 || o.FaultTier < 2) continue; score = 6; break;
                    default: continue;
                }
            }
            else
            {
                if (p.IsFaultPair || (p.IsImperial ? !imperial : !combined)) continue;
                var axis = o.Axis == PosthumousAxis.CivilNeutral ? PosthumousAxis.Civil : o.Axis == PosthumousAxis.Longevity ? PosthumousAxis.Steady : o.Axis;
                if (p.Axis != axis) continue;
                bool? qualified = p.Word switch
                {
                    "光武" => recovery,
                    "昭襄" => distinguished && f.gain > 0 && x.warWon > 0,
                    "武成" => distinguished && o.ScaleTier >= 1 && x.rebDefWins > 0 && f.growth > 0,
                    _ => null
                };
                if (qualified.HasValue)
                {
                    if (!qualified.Value) continue;
                    double draw = PairPriority(x, p.Word, 7, global);
                    if (draw > specialScore)
                    {
                        special = p;
                        specialScore = draw;
                    }
                    continue;
                }
                score = p.IsImperial ? 5 : 1;
            }
            double priority = PairPriority(x, p.Word, score, global);
            if (best == null || (p.IsImperial == best.IsImperial ? priority > bestScore : p.IsImperial))
            {
                best = p;
                bestScore = priority;
            }
        }
        if (specialScore > bestScore) best = special;
        if (best == null)
        {
            if (fault) return false;
            return TryDerivedPair(x,o,f,used,counts,global,imperial,combined);
        }
        o.Word = best.Word; o.Phrase = best.Phrase; o.Source = best.Source;
        o.SenseId = "pair_" + best.Word; o.IsDouble = true; o.IsFaultPair = best.IsFaultPair; o.IsImperialPair = best.IsImperial;
        return true;
    }

    private static double PairPriority(PosthumousInput input, string word, double fit, PosthumousGlobalUsage global)
    {
        double use = Count(global?.FullPairCounts, word);
        double weight = Math.Sqrt(1 + fit) / (1 + use * use);
        double draw = DrawFraction(input, "posthumous:pair:" + word);
        return Math.Pow(draw, 1 / weight);
    }

    private static bool TryDerivedPair(PosthumousInput x, PosthumousOutcome o, Facts f, HashSet<string> used,
        Dictionary<string,int> counts, PosthumousGlobalUsage global, bool imperial, bool combined)
    {
        if (!imperial && !combined) return false;
        string suffixes;
        var axis = o.Axis;
        if (axis == PosthumousAxis.Martial) suffixes = "武襄桓庄威烈翼";
        else if (axis == PosthumousAxis.Civil || axis == PosthumousAxis.CivilNeutral) suffixes = "文景宣昭明成康穆惠懿忠义礼信温良恭让敬肃元宪章献光正直节顺度慎悫匡戴釐";
        else suffixes = "静安定靖简夷靓平质和顷僖愿绍";
        string prefixes = imperial ? "孝" : "昭明宣景成康章穆懿敬慎恭肃惠安顺德宪简光元定";
        PosthumousSense lead = null, main = null;
        double highest = -1;
        foreach (var suffix in PosthumousSenseBank.Senses)
        {
            if (suffix.Nature != o.Nature || !suffixes.Contains(suffix.Word) || suffix.Axis != axis) continue;
            if (!Eligible(suffix.Eligibility,x,f)) continue;
            double fit = Fit(suffix,x,o,f);
            if (fit < 0) continue;
            foreach (var prefix in PosthumousSenseBank.Senses)
            {
                if (prefix.Nature != PosthumousNature.Praise || !prefixes.Contains(prefix.Word) || prefix.Word == suffix.Word) continue;
                if (!Eligible(prefix.Eligibility,x,f)) continue;
                double first = Fit(prefix,x,o,f);
                if (first < 0) continue;
                string word = prefix.Word + suffix.Word;
                if (Used(used,counts,word) || Count(global?.FullPairCounts,word) >= 2) continue;
                // Indexed historical compounds retain their own gates and citation.
                bool attested = false;
                foreach (var p in PosthumousSenseBank.Pairs) if (p.Word == word) { attested = true; break; }
                if (attested) continue;
                double total = PairPriority(x, word, fit + first, global);
                if (total <= highest) continue;
                highest = total; lead = prefix; main = suffix;
            }
        }
        if (main == null) return false;
        o.Word = lead.Word + main.Word; o.SenseId = lead.Id + "+" + main.Id;
        o.Phrase = lead.Phrase + "；" + main.Phrase;
        o.Source = lead.Source == main.Source ? lead.Source : lead.Source + "、" + main.Source;
        o.IsDouble = true; o.IsImperialPair = imperial;
        return true;
    }

    private static bool Compatible(PosthumousOutcome o, PosthumousSense s)
    {
        if (o.Axis == PosthumousAxis.Minor) return s.Nature == o.Nature && "冲殇悼哀怀".Contains(s.Word);
        if (o.Nature == PosthumousNature.Mourning) return s.Nature == o.Nature;
        if (o.Axis == PosthumousAxis.Steady && s.Axis == PosthumousAxis.Steady)
            return (o.Nature == PosthumousNature.Praise || o.Nature == PosthumousNature.Neutral)
                && (s.Nature == PosthumousNature.Praise || s.Nature == PosthumousNature.Neutral);
        if (o.Axis == PosthumousAxis.Civil && o.Nature == PosthumousNature.Praise)
            return s.Nature == o.Nature && s.Axis == PosthumousAxis.Steady && "安定静简贞谦".Contains(s.Word);
        return o.Axis == PosthumousAxis.Dark && s.Nature == PosthumousNature.Rebuke && s.Axis == PosthumousAxis.LowNoEvidence;
    }

    private static double Fit(PosthumousSense s, PosthumousInput x, PosthumousOutcome o, Facts f)
    {
        bool won = x.warWon > 0 || x.rebDefWins > 0;
        switch (s.Id)
        {
            case "shang_minor": return 6;
            case "chong_minor": return 8;
            case "ping_pacify": return x.rebDefWins > 0 ? 10 : -1;
            case "ping_steady": return o.FaultTier == 0 ? 6 : -1;
            case "ping_order": return o.FaultTier <= 1 && f.agency > 0 ? 4 : -1;
            case "huai_virtue": return x.mercifulRites > 0 || Bit(x,22) ? 8 : -1;
            case "huai_early": return Bit(x,22) || x.mercifulRites > 0 ? 9 : 4;
            case "zhuang_martial": return won ? 8 : -1;
            case "zhuang_unfulfilled": return f.martialUnfulfilled ? 8 : -1;
            case "u6b66": return won && o.FaultTier < 2 ? 8 : -1;
            case "u7ffc": return x.warWon > 0 && o.FaultTier < 2 ? 8 : -1;
            case "u5a01": return won && TraitMask.Has(x.traitMask,TraitMask.Strategist) && o.FaultTier < 2 ? 8 : -1;
            case "u5709": return won && TraitMask.Has(x.traitMask,TraitMask.Strategist | TraitMask.Hegemon) && o.CivilScore >= 35 && o.FaultTier < 2 ? 8 : -1;
            case "u52c7": return won && TraitMask.Has(x.traitMask,TraitMask.Hegemon) && o.FaultTier < 2 ? 8 : -1;
            case "u5e84": return x.warWon + x.warLost + x.warPeace >= 2 && o.FaultTier < 2 ? 8 : -1;
            case "u70c8": return won && x.reignPopulation > 0 && x.endPopulation >= x.reignPopulation
                && o.Unrest < .30 && o.FaultTier < 2 ? 8 : -1;
            case "u8944": return f.gain > 0 && o.FaultTier < 2 ? 8 : -1;
            case "u6853": return x.annexed > 0 && o.FaultTier < 2 ? 8 : -1;
            case "si_virtue": return Bit(x,17) ? 10 : x.books > 0 ? 6 : -1;
            case "si_people": return f.growth >= .25 ? 7 : -1;
            case "si_repent": return o.FaultTier == 1 && o.Loss < .15 ? 8 : -1;
            case "gong_diligent": return Bit(x,23) || x.builds > 0 ? 9 : -1;
            case "gong_reform": return x.warLost > 0 && o.Loss < .15 && o.FaultTier <= 1 ? 10 : -1;
            case "jing_diligent": case "jing_law": case "jing_watch": return x.builds > 0 || Bit(x,23) ? 7 : -1;
            case "hu_longevity": case "hu_elder": return 8;
            case "ling_disorder": return o.Unrest >= .30 && o.Loss < .30 ? 9 : -1;
            case "ling_rite": return x.destructiveRites > 0 ? 10 : -1;
            case "xuan_unfulfilled": return o.FaultTier >= 2 || o.HasProvenVice ? 12 : -1;
            case "u610d": case "min_battle": case "min_short": return x.countryEnded || f.defeat ? 8 : 4;
            case "u6e63": case "min_worry_early": case "min_worry_short":
                return o.Calamity >= .30 || o.Unrest >= .30 || f.defeat ? 8 : 4;
            case "you_enemy": return 3;
            case "u60bc": return 9;
            case "dao_short": return 8;
            case "jian_excess": return -1; // 勤俭与损礼各有所据；现有快照不能证明损礼。
        }
        if (o.Nature == PosthumousNature.Rebuke && s.Word == f.viceWord) return 12;
        if (s.Word == "糠" && x.famine == 0 && o.Calamity < .30) return -1;
        if ((o.FaultTier >= 2 || o.HasProvenVice) && o.Nature == PosthumousNature.Praise)
        {
            if (o.Axis == PosthumousAxis.Martial && !"壮毅果".Contains(s.Word)) return -1;
            if (o.Axis == PosthumousAxis.Civil && s.Word != "宣") return -1;
        }
        if (s.Word == "孝" && Bit(x,22) || s.Word == "节" && Bit(x,23)) return 7;
        return 1;
    }

    private static void PickSingle(PosthumousInput x, PosthumousOutcome o, Facts f, HashSet<string> used,
        Dictionary<string,int> counts, PosthumousGlobalUsage global, IReadOnlyList<PosthumousSense> senses = null)
    {
        senses = senses ?? PosthumousSenseBank.Senses;
        bool weighted = o.FaultTier < 2 && !o.HasProvenVice
            && (o.Nature == PosthumousNature.Praise || o.Nature == PosthumousNature.Neutral)
            && (o.Axis == PosthumousAxis.Martial || o.Axis == PosthumousAxis.Civil
                || o.Axis == PosthumousAxis.CivilNeutral || o.Axis == PosthumousAxis.Steady);
        if ((o.Nature == PosthumousNature.Mourning || weighted)
            && DrawUnusedSingle(x,o,f,used,counts,global,senses)) return;
        if (o.Nature == PosthumousNature.Rebuke && o.Axis == PosthumousAxis.Dark && PickDark(x,o,f,used,counts,global,senses)) return;
        for (int tier = 0; tier < 3; tier++)
        {
            var candidates = new List<KeyValuePair<PosthumousSense,double>>();
            double maximum = -1;
            foreach (var s in senses)
            {
                bool exact = s.Nature == o.Nature && s.Axis == o.Axis;
                if (tier == 1 ? exact || !Compatible(o,s) : !exact) continue;
                if (tier < 2 && Used(used,counts,s.Word)) continue;
                if (!Eligible(s.Eligibility,x,f)) continue;
                double fit = Fit(s,x,o,f);
                if (fit < 0) continue;
                maximum = Math.Max(maximum,fit);
                candidates.Add(new KeyValuePair<PosthumousSense,double>(s,fit));
            }
            if (candidates.Count == 0) continue;
            var usage = tier == 2 ? counts : global?.LastCharCounts;
            PosthumousSense drawn = weighted || o.Nature == PosthumousNature.Mourning
                ? DrawSingle(x,o.Nature,candidates,usage) : null;
            if (drawn != null)
            {
                Assign(o,drawn);
                o.UsedSameDynastyReuse = tier == 2;
                return;
            }
            PosthumousSense best = null;
            int fewest = int.MaxValue;
            double bestFit = -1;
            foreach (var item in candidates)
            {
                if (item.Value < maximum - (tier == 2 ? 0 : .5)) continue;
                int n = Count(usage,item.Key.Word);
                if (n > fewest || n == fewest && (item.Value < bestFit
                    || item.Value == bestFit && best != null && CompareStable(x,item.Key,best) >= 0)) continue;
                best = item.Key;
                fewest = n;
                bestFit = item.Value;
            }
            if (best == null) continue;
            Assign(o,best);
            o.UsedSameDynastyReuse = tier == 2;
            return;
        }
        throw new InvalidOperationException("无相容谥义");
    }

    private static bool SameNatureFit(PosthumousSense sense, PosthumousInput x, PosthumousOutcome o, double fit)
    {
        if (sense.Nature != o.Nature) return false;
        if (o.Axis == PosthumousAxis.Minor) return "冲殇悼哀怀".Contains(sense.Word);
        if (sense.Axis == o.Axis || o.Nature == PosthumousNature.Mourning) return true;
        if (o.Nature == PosthumousNature.Praise)
        {
            if (o.Axis == PosthumousAxis.Civil && sense.Axis == PosthumousAxis.Steady) return true;
            return o.Axis == PosthumousAxis.Steady && sense.Axis == PosthumousAxis.Civil
                && (fit >= 6 || "康穆惠懿德义礼信温良直节比顺度慎".Contains(sense.Word));
        }
        if (o.Nature != PosthumousNature.Neutral) return false;
        if (o.Axis == PosthumousAxis.CivilNeutral && sense.Axis == PosthumousAxis.Steady) return true;
        if (o.Axis != PosthumousAxis.Steady || sense.Axis != PosthumousAxis.CivilNeutral) return false;
        return "介祁儆舒淑".Contains(sense.Word)
            || sense.Word == "勤" && (x.builds > 0 || Bit(x,23));
    }

    private static bool DrawUnusedSingle(PosthumousInput x, PosthumousOutcome o, Facts f, HashSet<string> used,
        Dictionary<string,int> counts, PosthumousGlobalUsage global, IReadOnlyList<PosthumousSense> senses)
    {
        var candidates = new List<KeyValuePair<PosthumousSense,double>>();
        foreach (var sense in senses)
        {
            if (sense.Nature != o.Nature || Used(used,counts,sense.Word) || !Eligible(sense.Eligibility,x,f)) continue;
            double fit = Fit(sense,x,o,f);
            if (fit >= 0 && SameNatureFit(sense,x,o,fit))
                candidates.Add(new KeyValuePair<PosthumousSense,double>(sense,fit + (sense.Axis == o.Axis ? 2 : 0)));
        }
        var drawn = DrawSingle(x,o.Nature,candidates,global?.LastCharCounts);
        if (drawn == null) return false;
        Assign(o,drawn);
        return true;
    }

    private static bool PickDark(PosthumousInput x, PosthumousOutcome o, Facts f, HashSet<string> used,
        Dictionary<string,int> counts, PosthumousGlobalUsage global, IReadOnlyList<PosthumousSense> senses)
    {
        var candidates = new List<KeyValuePair<PosthumousSense,double>>();
        foreach (var sense in senses)
        {
            if (sense.Nature != o.Nature || !f.viceEvidence.TryGetValue(sense.Word,out var evidence)
                || !Eligible(sense.Eligibility,x,f) || Fit(sense,x,o,f) < 0) continue;
            candidates.Add(new KeyValuePair<PosthumousSense,double>(sense,2 * evidence.Key + (sense.Axis == o.Axis ? 1 : 0)));
        }
        var unused = candidates.FindAll(candidate => !Used(used,counts,candidate.Key.Word));
        var drawn = DrawSingle(x,o.Nature,unused.Count > 0 ? unused : candidates,unused.Count > 0 ? global?.LastCharCounts : counts);
        if (drawn == null) return false;
        Assign(o,drawn);
        o.UsedSameDynastyReuse = unused.Count == 0;
        f.viceReason = f.viceEvidence[drawn.Word].Value;
        return true;
    }

#if !LEDGER_SIM && !SUCCESSION_SIM && !DYNASTY_PHASE_SIM
    [NeoModLoader.api.attributes.Hotfixable]
#endif
    private static PosthumousSense DrawSingle(PosthumousInput input, PosthumousNature nature,
        List<KeyValuePair<PosthumousSense,double>> candidates, Dictionary<string,int> usage)
    {
        var words = new SortedDictionary<string,KeyValuePair<PosthumousSense,double>>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            if (candidate.Key.Nature != nature) continue;
            string word = candidate.Key.Word;
            if (!words.TryGetValue(word,out var current) || candidate.Value > current.Value
                || candidate.Value == current.Value && CompareStable(input,candidate.Key,current.Key) < 0)
                words[word] = candidate;
        }

        if (words.Count == 0) return null;
        var choices = new List<KeyValuePair<PosthumousSense,double>>(words.Count);
        double total = 0;
        foreach (var word in words.Values)
        {
            int used = Count(usage,word.Key.Word);
            total += Math.Sqrt(1 + word.Value) / (1.0 + (double)used * used);
            choices.Add(new KeyValuePair<PosthumousSense,double>(word.Key,total));
        }

        double draw = DrawFraction(input) * total;
        foreach (var choice in choices)
            if (draw < choice.Value) return choice.Key;
        return choices[choices.Count - 1].Key;
    }

    private static double DrawFraction(PosthumousInput input, string salt = "posthumous:weighted:v1")
    {
        uint seed = (uint)ChronicleText.StableSeed(input.kingdomId,input.reignId,0,salt);
        // Avalanche nearby identity seeds before using them as a fraction.
        unchecked
        {
            seed = (seed ^ (seed >> 16)) * 0x85ebca6bU;
            seed = (seed ^ (seed >> 13)) * 0xc2b2ae35U;
            seed ^= seed >> 16;
        }
        return seed / 4294967296.0;
    }

    internal static int StableSenseKey(PosthumousInput input, string senseId)
    {
        return ChronicleText.StableSeed(input.kingdomId, input.reignId, 0, "posthumous:v1:" + senseId);
    }

    private static int CompareStable(PosthumousInput input, PosthumousSense left, PosthumousSense right)
    {
        int comparison = StableSenseKey(input,left.Id).CompareTo(StableSenseKey(input,right.Id));
        return comparison != 0 ? comparison : StringComparer.Ordinal.Compare(left.Id,right.Id);
    }

    private static string FaultEvidence(PosthumousOutcome o)
    {
        var causes = new List<string>();
        void Add(PosthumousFaultTrigger bit, string name, double value)
        {
            if ((o.FaultTriggerMask & bit) != 0) causes.Add(name + " " + value.ToString("0.00", CultureInfo.InvariantCulture));
        }
        Add(PosthumousFaultTrigger.Loss,"失地",o.Loss);
        Add(PosthumousFaultTrigger.Unrest,"内乱",o.Unrest);
        Add(PosthumousFaultTrigger.Calamity,"灾异",o.Calamity);
        return string.Join("、",causes);
    }

    private static string TitlingDeathWords(string cause)
    {
        if (cause == ChronicleText.DeathCauseBattle || cause == ChronicleText.DeathCauseRaid) return "为兵所害";
        if (cause == ChronicleText.DeathCauseSlain) return "非命而卒";
        return ChronicleText.DeathCauseWord(cause);
    }

    private static void WriteReasons(PosthumousInput x, PosthumousOutcome o, Facts f)
    {
        var facts = new List<string>();
        string Num(int n) { return ChronicleText.Number(n); }
        if (x.restorationSovereign) facts.Add("复国");
        if (x.revival) facts.Add("中兴");
        if (o.Axis == PosthumousAxis.Martial || o.IsFaultPair)
        {
            if (x.annexed > 0) facts.Add("并国" + Num(x.annexed));
            if (x.rebDefWins > 0) facts.Add("定乱" + Num(x.rebDefWins) + "役");
            if (x.warWon > 0) facts.Add("克敌" + Num(x.warWon) + "役");
            if (f.gain > 0) facts.Add("拓土");
            if (o.Word == "武成") facts.Add("户口增殖");
        }
        if (o.Axis == PosthumousAxis.Civil || o.Axis == PosthumousAxis.CivilNeutral)
        {
            if (f.growth > 0) facts.Add("户口增殖");
            if (x.books + x.cultureCreated + x.cultureChanged > 0) facts.Add("兴文教");
            if (Bit(x,22)) facts.Add("性孝悌");
            if (Bit(x,23)) facts.Add("躬行勤俭");
            if (x.mercifulRites > 0) facts.Add("施惠于民");
        }
        if (o.Nature == PosthumousNature.Rebuke && f.viceReason.Length > 0) facts.Add(f.viceReason);
        if (o.SenseId == "zhuang_unfulfilled") facts.Add(x.warLost > 0 ? "败战" + Num(x.warLost) + "役" : "所拓复失");
        if (o.Nature == PosthumousNature.Mourning || o.SenseId == "pair_景湣")
        {
            if (f.defeat) facts.Add("户口凋敝");
            if (o.Unrest >= .30) facts.Add("内乱");
            if (o.Calamity >= .30) facts.Add("灾异");
            if (x.deathAge <= 0 && Violent(x.deathCause)) facts.Add(TitlingDeathWords(x.deathCause));
        }
        if (x.countryEnded) facts.Add("国亡");
        if (x.deathAge > 0 && (o.Nature == PosthumousNature.Mourning || f.longevity || Violent(x.deathCause)))
        {
            string death = Violent(x.deathCause) ? TitlingDeathWords(x.deathCause) : "而卒";
            facts.Add("年" + Num(x.deathAge) + death);
        }
        if (x.offspringCount == 0) facts.Add("无嗣");
        else if (x.offspringCount > 0 && x.livingOffspringCount == 0) facts.Add("子嗣皆先卒");
        if (facts.Count == 0 && x.years > 0) facts.Add("在位" + Num(x.years) + "年");
        string basis = string.Join("，",facts);
        string fault = FaultEvidence(o);
        o.ReasonText = (o.IsDouble || o.SenseId == "you_enemy" ? "出典" : "合") + o.Source + "「" + o.Phrase + "」" + (basis.Length == 0 ? "" : "，" + basis) + "。";
        switch (o.DisputeKind)
        {
            case PosthumousDispute.UsurperWithMerit:
                string merit = x.rebDefWins > 0 ? "平乱" + Num(x.rebDefWins) + "役"
                    : x.annexed > 0 ? "并国" + Num(x.annexed)
                    : f.gain > 0 ? "拓土" : x.warWon > 0 ? "克敌" + Num(x.warWon) + "役"
                    : f.growth > 0 ? "户口增殖" : x.books + x.cultureCreated + x.cultureChanged > 0 ? "兴文教"
                    : x.builds + x.newCities > 0 ? "有所营建" : x.mercifulRites > 0 ? "施惠于民"
                    : x.diplomacy > 0 ? "与邻邦修好" : x.restorationSovereign ? "复国" : x.revival ? "中兴" : x.isFounder ? "建国"
                    : x.years >= 5 && x.reignCities > 0 && x.endCities >= x.reignCities && o.Loss < .05 ? "守土" + Num(x.years) + "年" : "";
                o.DisputeText = merit.Length > 0
                    ? "初，礼官以其篡立拟议「僭」，群臣以" + merit + "为辩，乃驳定「" + o.Word + "」。"
                    : "初，礼官以其篡立拟议「僭」，议未从，定「" + o.Word + "」。";
                break;
            case PosthumousDispute.HighMeritWithVice:
                o.DisputeText = "初，礼官以其" + f.viceReason + "拟议「" + f.viceWord + "」，众议功著，乃定「" + o.Word + "」。";
                break;
            case PosthumousDispute.MeritWithFault:
                string causes = "";
                if ((o.FaultTriggerMask & PosthumousFaultTrigger.Loss) != 0) causes = "失地";
                if ((o.FaultTriggerMask & PosthumousFaultTrigger.Unrest) != 0) causes += (causes == "" ? "" : "、") + "内乱";
                if ((o.FaultTriggerMask & PosthumousFaultTrigger.Calamity) != 0) causes += (causes == "" ? "" : "、") + "灾异";
                o.DisputeText = "初，礼官以功著拟议「" + (o.MartialScore >= o.CivilScore ? "襄" : "文") + "」，或驳以" + causes + "，乃定「" + o.Word + "」。";
                break;
        }
        o.ReasonText += o.DisputeText;
        if (fault.Length > 0) o.ReasonText += "（过 " + o.FaultTier + " 档：" + fault + "）";
    }

    private static void RateVice(PosthumousInput x, PosthumousOutcome o, Facts f)
    {
        double sum = 0, highest = 0;
        void Add(double weight, string word, string reason)
        {
            sum += weight;
            if (!f.viceEvidence.TryGetValue(word,out var prior) || weight > prior.Key)
                f.viceEvidence[word] = new KeyValuePair<double,string>(weight,reason);
            if (weight <= highest) return;
            highest = weight;
            f.viceWord = word;
            f.viceReason = reason;
        }
        bool cruel = Bit(x,20) || Bit(x,0) || Bit(x,1);
        bool greedy = Bit(x,3) || Bit(x,14);
        bool provenKilling = cruel && x.personalKills >= 15;
        bool provenLooting = greedy && x.personalLoot >= 300;
        o.HasProvenVice = x.activeUsurpation || x.provenRegicide || x.destructiveRites > 0 || x.madnessRite > 0
            || provenKilling || provenLooting;
        if (!o.HasProvenVice && o.FaultTier < 2)
        {
            o.RebukeTier = x.isUsurper ? 1 : 0;
            return;
        }

        if (x.activeUsurpation) Add(2, "僭", "主动篡立");
        else if (x.provenRegicide) Add(2, "戾", "弑杀前君");
        if (x.destructiveRites > 0) Add(2, "灵", "毁庙乱祭");
        if (x.madnessRite > 0) Add(2, o.Loss >= .30 ? "荒" : "灵", "狂悖乱政");
        if (o.Unrest >= .50) Add(2, "荒", "外内从乱");
        if (x.famine > 0 && o.Calamity >= .50) Add(2, "糠", "饥馑伤民");
        if (Bit(x,24)) Add(1 + (o.Unrest >= .30 || x.isUsurper ? 1 : 0), "干", "悖逆犯纪");
        if (cruel) Add(1 + (o.Unrest >= .30 || provenKilling ? 1 : 0), "戾", provenKilling ? "刚戾多杀" : "刚戾");
        if ((Bit(x,21) || Bit(x,4)) && o.Unrest >= .30) Add(Limit(.5 + 1.5 * o.Unrest,1,2), "幽", "沉猜致乱");
        if (Bit(x,2)) Add(1 + (f.growth < -.15 || o.Loss >= .20 ? 1 : 0), "炀", "好内怠政");
        if (greedy) Add(1 + (provenLooting || f.growth < -.15 ? 1 : 0), "墨", provenLooting ? "劫掠聚财" : "贪财聚敛");
        if (Bit(x,5) || x.brokenAlliances >= 2) Add(x.brokenAlliances >= 1 ? 2 : 1, "携", "诡诈失信");
        if (Bit(x,15)) Add(1 + (o.Unrest >= .30 ? 1 : 0), o.Loss >= .30 ? "荒" : "灵", "狂悖乱政");
        if ((Bit(x,13) || Bit(x,12) || Bit(x,6)) && x.warLost >= 2)
            Add(1 + (o.Loss >= .30 ? 1 : 0), Bit(x,12) ? "丁" : Bit(x,6) ? "夸" : "躁", "刚愎丧师");
        o.RebukeTier = (int)Limit(Math.Floor(sum),0,3);
    }

    private static void RateFault(PosthumousOutcome o)
    {
        bool compound = o.Unrest >= .75 && o.Loss >= .50;
        bool collapse = o.Loss >= .65 && (o.Unrest >= .40 || o.Calamity >= .50);
        o.FaultTier = compound || collapse ? 3 : o.Unrest >= .50 || o.Loss >= .30 || o.Calamity >= .50 ? 2
            : o.Unrest >= .30 || o.Loss >= .15 || o.Calamity >= .30 ? 1 : 0;
        if (o.FaultTier == 0) return;
        if (o.Loss >= (o.FaultTier == 1 ? .15 : o.FaultTier == 2 ? .30 : .50)) o.FaultTriggerMask |= PosthumousFaultTrigger.Loss;
        if (o.Unrest >= (o.FaultTier == 1 ? .30 : o.FaultTier == 2 ? .50 : collapse ? .40 : .75)) o.FaultTriggerMask |= PosthumousFaultTrigger.Unrest;
        if (o.Calamity >= (o.FaultTier == 1 ? .30 : .50) && (o.FaultTier != 3 || collapse)) o.FaultTriggerMask |= PosthumousFaultTrigger.Calamity;
    }
}
