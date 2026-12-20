using System;
using System.Collections.Generic;
using System.Linq;

namespace Chinese_Name.utils
{
    internal enum AnnalsKind
    {
        Claimed, Dethroned, LostMandate, RestoredMandate, WarStarted, WarConcluded,
        RestoredCountry, ChangedDynasty, Ended, CapitalLost, CapitalRecovered, Posthumous,
        Dynasty, Reign, NoImperialTitle, NoRuler, Unknown, Disputed
    }

    internal readonly struct AnnalsYears
    {
        internal readonly int first, last;
        internal AnnalsYears(int first, int last) { this.first = first; this.last = last; }
        internal bool Known => first > 0 && last >= first;
        internal bool Contains(int year) => Known && first <= year && year <= last;
        internal AnnalsYears Intersect(AnnalsYears other) =>
            new AnnalsYears(Math.Max(first, other.first), Math.Min(last, other.last));
    }

    internal sealed class AnnalsCountry
    {
        internal long id;
        internal int observedFrom, ended;
        internal bool currentTitle, vacantNow, titleEvidenceMissing;
        internal readonly List<AnnalsRow> dynasties = new List<AnnalsRow>();
        internal readonly List<AnnalsRow> reigns = new List<AnnalsRow>();
        internal readonly List<AnnalsRow> events = new List<AnnalsRow>();
    }

    internal sealed class AnnalsRow
    {
        internal AnnalsKind kind;
        internal long country = -1, reignId = -1, actorId = -1, relatedCountry = -1, warId = -1;
        internal int dynasty = -1, sequence = -1;
        internal AnnalsYears dates;
        internal string name = string.Empty, person = string.Empty, relatedName = string.Empty,
            place = string.Empty, outcome = string.Empty, relationship = string.Empty, posthumous = string.Empty;
        internal List<AnnalsYears> imperial { get; private set; } = new List<AnnalsYears>();
        internal int ImperialYears => imperial.Sum(period => ChronicleText.ReignYears(period.first, period.last));
        internal (long country, int dynasty, AnnalsKind kind, int sequence, long reignId, int year) Key =>
            (country, dynasty, kind, sequence, reignId, dates.first);

        internal AnnalsRow Copy()
        {
            var result = (AnnalsRow)MemberwiseClone();
            result.imperial = new List<AnnalsYears>();
            return result;
        }
    }

    internal sealed class ImperialAnnalsModel
    {
        internal readonly int now;
        internal readonly List<AnnalsRow> dynasties = new List<AnnalsRow>();
        internal readonly List<AnnalsRow> rows = new List<AnnalsRow>();
        internal ImperialAnnalsModel(int now) { this.now = now; }
    }

    /// <summary>帝号由国事启闭；君主交接、追尊和争统胜负各有独立证据。</summary>
    internal static class ImperialAnnalsCore
    {
        private sealed class CountryTerms
        {
            internal readonly AnnalsCountry input;
            internal readonly List<AnnalsYears> title = new List<AnnalsYears>();
            internal readonly List<AnnalsYears> unknown = new List<AnnalsYears>();
            internal readonly List<AnnalsRow> events;
            internal CountryTerms(AnnalsCountry country, int now)
            {
                input = country;
                var seenIds = new HashSet<int>();
                var seenLegacy = new HashSet<(int, AnnalsKind, long, long, string, string, string)>();
                events = country.events.Where(row => row.dates.first <= now).OrderBy(row => row.dates.first)
                    .ThenBy(row => row.sequence).ThenBy(row => row.kind)
                    .Where(row => row.sequence >= 0 ? seenIds.Add(row.sequence) :
                        seenLegacy.Add((row.dates.first, row.kind, row.actorId, row.relatedCountry, row.name, row.place, row.outcome)))
                    .Select(row => row.Copy())
                    .ToList();
            }
        }

        internal static ImperialAnnalsModel Build(IEnumerable<AnnalsCountry> countries, int now)
        {
            var model = new ImperialAnnalsModel(now);
            var terms = new List<CountryTerms>();
            foreach (AnnalsCountry country in countries)
            {
                var item = new CountryTerms(country, now);
                ReadTitle(item, now);
                terms.Add(item);
            }

            List<AnnalsYears> disputed = AddWorldStatus(model, terms);
            foreach (CountryTerms item in terms) AddCountry(model, item, disputed);
            model.dynasties.Sort(CompareRows);
            model.rows.Sort(CompareRows);
            return model;
        }

        private static void ReadTitle(CountryTerms terms, int now)
        {
            AnnalsCountry country = terms.input;
            int cutoff = country.ended > 0 ? Math.Min(now, country.ended) : now;
            int start = -1;
            foreach (AnnalsRow row in terms.events)
            {
                int year = row.dates.first;
                if (year <= 0) continue;
                if (row.kind == AnnalsKind.Claimed && year <= cutoff)
                {
                    if (start > 0 && start < year)
                    {
                        terms.title.Add(new AnnalsYears(start, start));
                        terms.unknown.Add(new AnnalsYears(start + 1, year - 1));
                    }
                    start = year;
                }
                else if (row.kind == AnnalsKind.Dethroned || row.kind == AnnalsKind.Ended)
                {
                    if (start > 0) terms.title.Add(new AnnalsYears(start, Math.Min(year, cutoff)));
                    else if (row.kind == AnnalsKind.Dethroned)
                        terms.unknown.Add(new AnnalsYears(country.observedFrom, Math.Min(year, cutoff)));
                    start = -1;
                }
            }
            if (start > 0)
            {
                if (country.currentTitle || country.ended > 0) terms.title.Add(new AnnalsYears(start, cutoff));
                else
                {
                    terms.title.Add(new AnnalsYears(start, start));
                    terms.unknown.Add(new AnnalsYears(start + 1, cutoff));
                }
            }
            if ((country.currentTitle || country.titleEvidenceMissing) && terms.title.Count == 0)
                terms.unknown.Add(new AnnalsYears(country.observedFrom, cutoff));
            if (country.currentTitle && start < 0 && terms.title.Count > 0)
            {
                int last = terms.title[terms.title.Count - 1].last;
                terms.unknown.Add(new AnnalsYears(last + 1, cutoff));
            }
            Merge(terms.title);
            Merge(terms.unknown);
        }

        // 只沿区间边界扫描；年份跨度不增加对象数。
        private static List<AnnalsYears> AddWorldStatus(ImperialAnnalsModel model, List<CountryTerms> countries)
        {
            var changes = new SortedDictionary<int, (int confirmed, int uncertain)>();
            int firstTitle = int.MaxValue;
            int firstObserved = int.MaxValue;
            foreach (CountryTerms country in countries)
            {
                if (country.input.observedFrom > 0) firstObserved = Math.Min(firstObserved, country.input.observedFrom);
                foreach (AnnalsYears range in country.title)
                {
                    if (!range.Known) continue;
                    firstTitle = Math.Min(firstTitle, range.first);
                    Change(changes, range, true);
                }
                foreach (AnnalsYears range in country.unknown) Change(changes, range, false);
            }
            if (firstTitle < int.MaxValue && firstObserved < firstTitle)
                Change(changes, new AnnalsYears(firstObserved, firstTitle - 1), false);
            if (firstTitle < int.MaxValue && model.now < int.MaxValue && !changes.ContainsKey(model.now + 1))
                changes.Add(model.now + 1, (0, 0));

            var disputed = new List<AnnalsYears>();
            int cursor = -1, confirmed = 0, uncertain = 0;
            AnnalsRow previous = null;
            foreach (var point in changes)
            {
                var range = new AnnalsYears(cursor, point.Key - 1);
                if (range.Known)
                {
                    AnnalsKind? kind = confirmed > 1 ? AnnalsKind.Disputed : confirmed == 0 && uncertain > 0 ? AnnalsKind.Unknown :
                        confirmed == 0 && range.first >= firstTitle ? AnnalsKind.NoImperialTitle : (AnnalsKind?)null;
                    if (kind.HasValue)
                    {
                        if (kind == AnnalsKind.Disputed) disputed.Add(range);
                        if (previous != null && previous.kind == kind && previous.dates.last + 1 == range.first)
                            previous.dates = new AnnalsYears(previous.dates.first, range.last);
                        else
                        {
                            previous = new AnnalsRow { kind = kind.Value, dates = range };
                            model.rows.Add(previous);
                        }
                    }
                }
                confirmed += point.Value.confirmed;
                uncertain += point.Value.uncertain;
                cursor = point.Key;
            }
            Merge(disputed);
            return disputed;
        }

        private static void Change(SortedDictionary<int, (int confirmed, int uncertain)> changes, AnnalsYears range,
            bool confirmed)
        {
            if (!range.Known || range.last == int.MaxValue) return;
            changes.TryGetValue(range.first, out var start);
            changes.TryGetValue(range.last + 1, out var end);
            changes[range.first] = confirmed ? (start.confirmed + 1, start.uncertain) : (start.confirmed, start.uncertain + 1);
            changes[range.last + 1] = confirmed ? (end.confirmed - 1, end.uncertain) : (end.confirmed, end.uncertain - 1);
        }

        private static void AddCountry(ImperialAnnalsModel model, CountryTerms item, List<AnnalsYears> disputed)
        {
            AnnalsCountry country = item.input;
            List<AnnalsYears> verified = Subtract(item.title, disputed);
            var dynasties = country.dynasties.GroupBy(row => row.dynasty)
                .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.First().Copy());
            var reigns = country.reigns.Where(row => row.reignId >= 0).GroupBy(row => row.reignId)
                .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.First());
            var seenDynasty = new HashSet<int>();
            foreach (AnnalsRow row in dynasties.Values)
            {
                Fill(row.imperial, verified, row.dates);
                if (FirstOverlap(item.title, row.dates) < item.title.Count)
                {
                    model.dynasties.Add(row);
                    seenDynasty.Add(row.dynasty);
                }
            }

            var claims = new HashSet<int>(item.events.Where(row => row.kind == AnnalsKind.Claimed).Select(row => row.dynasty));
            foreach (AnnalsRow row in item.events)
            {
                if (row.kind == AnnalsKind.Ended && item.title.Count == 0 && item.unknown.Count == 0) continue;
                if (row.kind == AnnalsKind.CapitalLost || row.kind == AnnalsKind.CapitalRecovered ||
                    row.kind == AnnalsKind.RestoredCountry || row.kind == AnnalsKind.ChangedDynasty)
                {
                    if (FirstOverlap(item.title, row.dates) >= item.title.Count &&
                        !claims.Contains(row.dynasty)) continue;
                }
                MatchReign(row, reigns, country.reigns);
                if (row.dynasty > 0 && !seenDynasty.Contains(row.dynasty) && dynasties.TryGetValue(row.dynasty, out AnnalsRow dynasty))
                {
                    model.dynasties.Add(dynasty);
                    seenDynasty.Add(row.dynasty);
                }
                model.rows.Add(row);
            }

            var knownReigns = new List<AnnalsYears>();
            var claimants = item.events.Where(row => row.kind == AnnalsKind.Claimed && row.reignId >= 0)
                .GroupBy(row => row.dates.first).Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key, group => group.First());
            foreach (AnnalsRow source in country.reigns)
            {
                AnnalsRow row = source.Copy();
                if (FirstOverlap(item.title, row.dates) >= item.title.Count)
                {
                    if (!row.dates.Known && seenDynasty.Contains(row.dynasty)) model.rows.Add(row);
                    continue;
                }
                Fill(row.imperial, verified, row.dates);
                for (int i = row.imperial.Count - 1; i >= 0; i--)
                {
                    AnnalsYears dates = row.imperial[i];
                    if (!claimants.TryGetValue(dates.first, out AnnalsRow claim) ||
                        !reigns.TryGetValue(claim.reignId, out AnnalsRow claimant) ||
                        claimant.sequence <= row.sequence || claimant.sequence < 0 || row.sequence < 0 ||
                        claim.actorId != claimant.actorId || claim.dynasty != claimant.dynasty) continue;
                    if (dates.first == dates.last) row.imperial.RemoveAt(i);
                    else row.imperial[i] = new AnnalsYears(dates.first + 1, dates.last);
                }
                knownReigns.Add(row.dates);
                model.rows.Add(row);
            }
            Merge(knownReigns);
            foreach (AnnalsYears gap in Subtract(verified, knownReigns))
            {
                bool vacantNow = country.vacantNow && gap.last == model.now;
                if (!vacantNow || gap.first < gap.last)
                    AddGap(model, country, new AnnalsYears(gap.first, vacantNow ? gap.last - 1 : gap.last), AnnalsKind.Unknown);
            }
            var current = new AnnalsYears(model.now, model.now);
            if (country.vacantNow && country.currentTitle && FirstOverlap(verified, current) < verified.Count)
                AddGap(model, country, current, AnnalsKind.NoRuler);
        }

        private static void AddGap(ImperialAnnalsModel model, AnnalsCountry country, AnnalsYears dates, AnnalsKind kind)
        {
            AnnalsRow dynasty = country.dynasties.Find(row => row.dates.Contains(dates.first) && row.dates.Contains(dates.last));
            model.rows.Add(new AnnalsRow { kind = kind, country = country.id, dates = dates,
                dynasty = dynasty?.dynasty ?? -1, name = dynasty?.name ?? string.Empty });
        }

        private static void MatchReign(AnnalsRow row, Dictionary<long, AnnalsRow> reigns, List<AnnalsRow> candidates)
        {
            if (row.kind != AnnalsKind.Claimed) return;
            if (row.reignId >= 0)
            {
                if (reigns.TryGetValue(row.reignId, out AnnalsRow term) &&
                    (row.actorId < 0 || row.actorId == term.actorId) &&
                    (row.dynasty <= 0 || row.dynasty == term.dynasty) &&
                    (term.dates.first <= 0 || term.dates.first <= row.dates.first) &&
                    (term.dates.last < term.dates.first || term.dates.last >= row.dates.first)) Link(row, term);
                return;
            }
            if (row.dynasty <= 0 || row.dates.first <= 0) return;
            AnnalsRow unique = null;
            foreach (AnnalsRow term in candidates)
            {
                if (term.dynasty != row.dynasty || !term.dates.Contains(row.dates.first) ||
                    row.actorId >= 0 && row.actorId != term.actorId) continue;
                if (unique != null) return;
                unique = term;
            }
            if (unique != null) Link(row, unique);
        }

        private static void Link(AnnalsRow row, AnnalsRow term)
        {
            row.reignId = term.reignId;
            row.actorId = term.actorId;
            row.person = term.person;
            if (row.dynasty <= 0) row.dynasty = term.dynasty;
        }

        private static int FirstOverlap(List<AnnalsYears> ranges, AnnalsYears target)
        {
            if (!target.Known) return ranges.Count;
            int low = 0, high = ranges.Count;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (ranges[mid].last < target.first) low = mid + 1;
                else high = mid;
            }
            return low < ranges.Count && ranges[low].first <= target.last ? low : ranges.Count;
        }

        private static void Fill(List<AnnalsYears> destination, List<AnnalsYears> ranges, AnnalsYears target)
        {
            destination.Clear();
            for (int i = FirstOverlap(ranges, target); i < ranges.Count && ranges[i].first <= target.last; i++)
                destination.Add(ranges[i].Intersect(target));
        }

        private static List<AnnalsYears> Subtract(List<AnnalsYears> source, List<AnnalsYears> excluded)
        {
            var result = new List<AnnalsYears>();
            foreach (AnnalsYears range in source)
            {
                int cursor = range.first;
                for (int i = FirstOverlap(excluded, range); i < excluded.Count && excluded[i].first <= range.last; i++)
                {
                    AnnalsYears cut = excluded[i];
                    if (cut.first > cursor) result.Add(new AnnalsYears(cursor, cut.first - 1));
                    cursor = cut.last + 1;
                }
                if (cursor <= range.last) result.Add(new AnnalsYears(cursor, range.last));
            }
            return result;
        }

        private static void Merge(List<AnnalsYears> ranges)
        {
            ranges.RemoveAll(range => !range.Known);
            ranges.Sort((a, b) => a.first.CompareTo(b.first));
            int count = 0;
            for (int i = 0; i < ranges.Count; i++)
            {
                AnnalsYears range = ranges[i];
                if (count > 0 && range.first <= ranges[count - 1].last)
                {
                    AnnalsYears previous = ranges[count - 1];
                    ranges[count - 1] = new AnnalsYears(previous.first, Math.Max(previous.last, range.last));
                }
                else ranges[count++] = range;
            }
            if (count < ranges.Count) ranges.RemoveRange(count, ranges.Count - count);
        }

        private static int CompareRows(AnnalsRow a, AnnalsRow b)
        {
            int compare = (a.dates.first > 0 ? a.dates.first : int.MaxValue)
                .CompareTo(b.dates.first > 0 ? b.dates.first : int.MaxValue);
            if (compare == 0) compare = a.country.CompareTo(b.country);
            if (compare == 0) compare = a.dynasty.CompareTo(b.dynasty);
            if (compare == 0) compare = (a.kind == AnnalsKind.Reign).CompareTo(b.kind == AnnalsKind.Reign);
            if (compare == 0) compare = a.sequence.CompareTo(b.sequence);
            if (compare == 0) compare = a.kind.CompareTo(b.kind);
            if (compare == 0) compare = a.reignId.CompareTo(b.reignId);
            if (compare == 0) compare = a.actorId.CompareTo(b.actorId);
            if (compare == 0) compare = a.relatedCountry.CompareTo(b.relatedCountry);
            if (compare == 0) compare = string.CompareOrdinal(a.name, b.name);
            if (compare == 0) compare = string.CompareOrdinal(a.place, b.place);
            return compare == 0 ? string.CompareOrdinal(a.outcome, b.outcome) : compare;
        }
    }
}
