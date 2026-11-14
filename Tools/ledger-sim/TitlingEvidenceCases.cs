#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    private static IEnumerable<(string Name, Action<string> Run)> TitlingEvidenceCases()
    {
        yield return ("V3: short reign without evidence stays middle", V3ShortReignNoDark);
        yield return ("V3: personal/event evidence gates dark posthumous", V3EvidenceGates);
        yield return ("V3: age gate and temple compatibility", V3AgeAndTemple);
        yield return ("V3: double-posthumous data corrections", V3PairData);
    }

    private static void V3ShortReignNoDark(string folder)
    {
        ReignRecord r = Known(cities: 10, endCities: 10, pop: 100, endPop: 99,
            won: 0, lost: 0, peace: 0, startYear: 100);
        r.reignEndYear = 101;
        r.deathAge = 40;
        ReignVerdict v = ReignScore.Evaluate(r, 101);
        Equal(ReignScore.Middle, v.grade, "two-year adult without evidence stays middle");
        Check(v.family != ReignScore.FamilyDark, "no dark family without evidence");
        string word = ReignTitling.Posthumous(r, 101, out _);
        Check("厉幽炀荒丑灵糠殇伤".IndexOf(word, StringComparison.Ordinal) < 0,
            "short reign is not a dark/mourning word: " + word);
    }

    private static void V3EvidenceGates(string folder)
    {
        ReignRecord evil = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        evil.reignEndYear = 120;
        evil.deathAge = 50;
        evil.traitMask = TraitMask.Evil;
        evil.personalKills = 10;
        string mild = ReignTitling.Posthumous(evil, 120, out _);
        Check("厉幽炀荒丑灵糠".IndexOf(mild, StringComparison.Ordinal) < 0,
            "evil + ten kills alone is not a dark word: " + mild);

        evil.events.Add(new ReignEvent(111, ReignEvent.DIPLOMACY, "某之盟散。"));
        Equal("厉", ReignTitling.Posthumous(evil, 120, out _), "evil + a broken alliance reads 厉");

        ReignRecord lust = Known(cities: 10, endCities: 10, pop: 100, endPop: 70,
            won: 0, lost: 0, peace: 0, startYear: 100);
        lust.reignEndYear = 120;
        lust.deathAge = 50;
        lust.traitMask = TraitMask.Lustful;
        Equal("炀", ReignTitling.Posthumous(lust, 120, out _), "lustful + population loss reads 炀");

        ReignRecord mad = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        mad.reignEndYear = 120;
        mad.deathAge = 50;
        mad.traitMask = TraitMask.Madness;
        mad.events.Add(new ReignEvent(110, ReignEvent.REVOLT, "国中裂", ReignTag.CivilWar));
        Equal("灵", ReignTitling.Posthumous(mad, 120, out _), "madness + revolt without loss reads 灵");

        ReignRecord lost = Known(cities: 10, endCities: 5, pop: 100, endPop: 60,
            won: 0, lost: 1, peace: 0, startYear: 100);
        lost.reignEndYear = 120;
        lost.deathAge = 50;
        lost.traitMask = TraitMask.Evil;
        lost.events.Add(new ReignEvent(110, ReignEvent.REVOLT, "国中裂", ReignTag.CivilWar));
        Equal("荒", ReignTitling.Posthumous(lost, 120, out _), "evil + revolt + loss reads 荒");

        ReignRecord minorLost = Known(cities: 10, endCities: 5, pop: 100, endPop: 60,
            won: 0, lost: 1, peace: 0, startYear: 100);
        minorLost.reignEndYear = 105;
        minorLost.deathAge = 8;
        minorLost.traitMask = TraitMask.Evil;
        minorLost.events.Add(new ReignEvent(104, ReignEvent.REVOLT, "国中裂", ReignTag.CivilWar));
        string minorWord = ReignTitling.Posthumous(minorLost, 105, out _);
        Check("厉幽炀荒丑灵糠".IndexOf(minorWord, StringComparison.Ordinal) < 0,
            "age gate overrides dark evidence for a child: " + minorWord);

        ReignRecord famine = Known(cities: 10, endCities: 10, pop: 100, endPop: 70,
            won: 0, lost: 0, peace: 0, startYear: 100);
        famine.reignEndYear = 120;
        famine.deathAge = 50;
        famine.events.Add(new ReignEvent(110, ReignEvent.DISASTER, "大饥", ReignTag.Famine));
        Equal("糠", ReignTitling.Posthumous(famine, 120, out _), "famine + population loss reads 糠");

        ReignRecord psychopath = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        psychopath.reignEndYear = 120;
        psychopath.deathAge = 50;
        psychopath.traitMask = TraitMask.Evil | TraitMask.Psychopath;
        psychopath.personalKills = 20;
        Equal("戾", ReignTitling.Posthumous(psychopath, 120, out _), "psychopath + twenty kills reads 戾");

        ReignRecord deceit = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        deceit.reignEndYear = 120;
        deceit.deathAge = 50;
        deceit.traitMask = TraitMask.Deceitful;
        deceit.events.Add(new ReignEvent(110, ReignEvent.DIPLOMACY, "某之盟散。"));
        deceit.events.Add(new ReignEvent(111, ReignEvent.DIPLOMACY, "某之盟解。"));
        Equal("携", ReignTitling.Posthumous(deceit, 120, out _), "deceitful + two broken alliances reads 携");

        Check(ReignScore.IsBadForTemple("武灵"), "武灵 ending in 灵 is not temple-safe");
    }

    private static void V3AgeAndTemple(string folder)
    {
        ReignRecord child = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        child.reignEndYear = 105;
        child.deathAge = 10;
        string word = ReignTitling.Posthumous(child, 105, out _);
        Check("殇伤哀悼怀愍冲".IndexOf(word, StringComparison.Ordinal) >= 0,
            "child reads as mourning: " + word);

        KingdomLedger ledger = new KingdomLedger { kingdomId = 505 };
        ReignRecord first = new ReignRecord { year = 1, reignEndYear = 20, deathAge = 50, posthumous = "武" };
        ReignRecord bad = new ReignRecord { year = 20, reignEndYear = 30, deathAge = 40, posthumous = "灵" };
        ledger.records.Add(first);
        ledger.records.Add(bad);
        Equal(string.Empty, ReignTitling.Temple(ledger, bad, null), "灵/荒 gets no temple");
    }

    private static void V3PairData(string folder)
    {
        string phrase = ReignScore.PairPhrase("武灵");
        Check(phrase.Contains("灵"), "武灵判据含灵: " + phrase);
        Check(!phrase.Contains("桓"), "武灵判据不再误写桓: " + phrase);
        Equal(ReignScore.Middle, ReignScore.PairGrade("武灵"), "武灵是美恶合谥，列中谥");
        Equal(ReignScore.Middle, ReignScore.PairGrade("景湣"), "景湣含湣，列中谥");
        Check(Array.IndexOf(ReignScore.WordsInGrade(ReignScore.Middle), "靖") < 0,
            "靖不再重复出现在中谥");
        Check(Array.IndexOf(ReignScore.WordsInGrade(ReignScore.Upper), "靖") >= 0,
            "靖保留在上谥");
    }
}
#endif
