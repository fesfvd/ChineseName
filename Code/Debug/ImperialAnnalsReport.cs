using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.debug
{
    internal static class ImperialAnnalsReport
    {
        internal static ImperialAnnalsModel Build(CountryReadContext context, string unnamed,
            Func<long, (ReignRecord term, bool vacant)> liveReign)
        {
            var countries = new List<AnnalsCountry>();
            if (LineageLedger.WorldReady)
            {
                foreach (CountryRecord record in LineageLedger.Countries())
                {
                    if (record == null || record.kingdomId < 0) continue;
                    AnnalsCountry country = ReadCountry(record, context, unnamed, liveReign);
                    countries.Add(country);
                }
            }
            return ImperialAnnalsCore.Build(countries, context.currentYear);
        }

        private static AnnalsCountry ReadCountry(CountryRecord record, CountryReadContext context, string unnamed,
            Func<long, (ReignRecord term, bool vacant)> liveReign)
        {
            var country = new AnnalsCountry
            {
                id = record.kingdomId, observedFrom = record.firstSeenYear,
                currentTitle = record.regime == ImperialClaimCore.RegimeEmpire,
                titleEvidenceMissing = record.imperialSinceYear > 0
            };
            IReadOnlyList<CountryEvent> events = LineageLedger.CountryEvents(country.id);
            IReadOnlyList<ReignRecord> reigns = LineageLedger.ReignRecordsOf(country.id);
            bool relevant = country.currentTitle || country.titleEvidenceMissing;
            if (!relevant)
                foreach (CountryEvent item in events)
                    if (item != null && item.year <= context.currentYear && TryKind(item, out AnnalsKind kind) &&
                        kind <= AnnalsKind.WarConcluded) { relevant = true; break; }
            if (!relevant)
                foreach (ReignRecord term in reigns)
                    if (term != null && term.year <= context.currentYear && (term.imperial || term.imperialHonor != null))
                    { relevant = true; break; }
            if (!relevant) return country;

            bool countryAlive = context.LiveState(country.id) == CountryLiveState.Alive;
            var live = countryAlive && liveReign != null ? liveReign(country.id) : default;
            country.vacantNow = live.vacant;

            var stages = new Dictionary<int, PolityView>();
            foreach (PolityView polity in LineageLedger.PolitiesOf(country.id))
            {
                stages[polity.index] = polity;
                if (polity.current && polity.endedKnown && polity.endKind == CountryEndKind.Removed)
                    country.ended = polity.endedYear;
                int last = polity.endedKnown ? polity.endedYear :
                    polity.current && countryAlive ? context.currentYear : -1;
                country.dynasties.Add(new AnnalsRow
                {
                    kind = AnnalsKind.Dynasty, country = country.id, dynasty = polity.index,
                    dates = new AnnalsYears(polity.foundedYear, last),
                    name = string.IsNullOrEmpty(polity.dynastyName) ? CountryReadModel.Name(polity, unnamed) : polity.dynastyName,
                    outcome = polity.endKind
                });
            }

            foreach (ReignRecord term in reigns)
            {
                if (term == null || term.year > context.currentYear || term.IsRebelLeader) continue;
                country.titleEvidenceMissing |= term.imperial;
                string name = TermCountryName(term, stages, unnamed);
                int end = ReferenceEquals(term, live.term) ? context.currentYear : term.reignEndYear;
                country.reigns.Add(new AnnalsRow
                {
                    kind = AnnalsKind.Reign, country = country.id, dynasty = term.dynastyIndex, name = name,
                    dates = new AnnalsYears(term.year, end), sequence = term.seq,
                    actorId = term.toId, reignId = term.reignId, person = term.toName,
                    relationship = ChronicleText.RelationText(term.relation, term.tier, term.generationKnown, term.fromId < 0),
                    outcome = term.accessionKind, posthumous = term.TitledPosthumous
                });
                if (country.observedFrom <= 0 && term.year > 0) country.observedFrom = term.year;
                if (term.imperialHonor != null && term.imperialHonor.year <= context.currentYear)
                {
                    country.events.Add(new AnnalsRow
                    {
                        kind = AnnalsKind.Posthumous, country = country.id, dynasty = term.dynastyIndex,
                        dates = new AnnalsYears(term.imperialHonor.year, term.imperialHonor.year), name = name,
                        actorId = term.toId, reignId = term.reignId, person = term.toName, posthumous = term.TitledPosthumous
                    });
                }
            }

            foreach (CountryEvent item in events)
            {
                if (item == null || item.year > context.currentYear || !TryKind(item, out AnnalsKind kind)) continue;
                int dynasty = EventDynasty(stages, item, context.currentYear);
                stages.TryGetValue(dynasty, out PolityView stage);
                string name = !string.IsNullOrEmpty(item.newName) ? item.newName :
                    !string.IsNullOrEmpty(stage?.firstName) ? stage.firstName : unnamed;
                int year = kind == AnnalsKind.Dethroned && country.ended > 0 && item.year > country.ended
                    ? country.ended : item.year;
                country.events.Add(new AnnalsRow
                {
                    kind = kind, country = country.id, dynasty = dynasty, name = name,
                    dates = new AnnalsYears(year, year), sequence = item.id, relatedCountry = item.relatedKingdomId,
                    actorId = item.imperialClaimantId, reignId = item.imperialClaimantReignId,
                    person = item.imperialClaimantId >= 0 ? LineageLedger.PersonDisplayName(item.imperialClaimantId, string.Empty) : string.Empty,
                    relatedName = item.relatedKingdomName, place = item.cityName,
                    warId = item.warId, outcome = item.oldName
                });
            }
            return country;
        }

        private static string TermCountryName(ReignRecord term, Dictionary<int, PolityView> stages, string unnamed)
        {
            if (!string.IsNullOrEmpty(term.realm)) return term.realm;
            if (stages.TryGetValue(term.dynastyIndex, out PolityView stage) && !string.IsNullOrEmpty(stage.firstName))
                return stage.firstName;
            return unnamed;
        }

        private static int EventDynasty(Dictionary<int, PolityView> stages, CountryEvent item, int now)
        {
            if (item.dynastyIndex > 0 || item.year <= 0) return item.dynastyIndex;
            int match = -1;
            foreach (PolityView stage in stages.Values)
            {
                if (stage.foundedYear <= 0 || stage.foundedYear > item.year ||
                    item.year > (stage.endedKnown ? stage.endedYear : now)) continue;
                if (match > 0) return -1;
                match = stage.index;
            }
            return match;
        }

        private static bool TryKind(CountryEvent item, out AnnalsKind kind)
        {
            switch (item.kind)
            {
                case CountryEventKind.ImperialClaimed: kind = AnnalsKind.Claimed; return true;
                case CountryEventKind.ImperialDethroned: kind = AnnalsKind.Dethroned; return true;
                case CountryEventKind.ImperialLostMandate: kind = AnnalsKind.LostMandate; return true;
                case CountryEventKind.ImperialRestoredMandate: kind = AnnalsKind.RestoredMandate; return true;
                case CountryEventKind.ImperialWarStarted: kind = AnnalsKind.WarStarted; return true;
                case CountryEventKind.ImperialWarWon: kind = AnnalsKind.WarConcluded; return true;
                case CountryEventKind.RestorationConfirmed: kind = AnnalsKind.RestoredCountry; return true;
                case CountryEventKind.Usurped:
                case CountryEventKind.DynastyChanged: kind = AnnalsKind.ChangedDynasty; return true;
                case CountryEventKind.Ended: kind = AnnalsKind.Ended; return true;
                case CountryEventKind.CityLost when item.cityWasCapital == true && item.capturingKingdomId >= 0:
                    kind = AnnalsKind.CapitalLost; return true;
                case CountryEventKind.CityTaken when item.recoveredFormerCapital == true:
                    kind = AnnalsKind.CapitalRecovered; return true;
                default: kind = default; return false;
            }
        }
    }
}
