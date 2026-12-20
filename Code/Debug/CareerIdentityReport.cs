using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>按人物读取名衔。阁中摘要只查人物索引，完整任职在点开履历时取得。</summary>
internal static class CareerIdentityReport
{
    internal sealed class Identity
    {
        internal string Name { get; set; }
        internal int DeathYear { get; set; } = -1;
        internal bool Deceased { get; set; }
        internal bool KnownUnlanded { get; set; }
        internal List<Entry> LastOffices { get; } = new();
        internal List<string> Titles { get; } = new();
        internal List<Entry> Peaks { get; } = new();
        internal List<Entry> History { get; } = new();
    }

    internal sealed class Entry
    {
        internal int Year { get; }
        internal long KingdomId { get; }
        internal int DynastyIndex { get; }
        internal string Text { get; }
        internal long RelatedActorId { get; }
        internal string RelatedActorName { get; }

        internal Entry(int year, long kingdomId, int dynastyIndex, string text,
            long relatedActorId = -1, string relatedActorName = null)
        {
            Year = year;
            KingdomId = kingdomId;
            DynastyIndex = dynastyIndex;
            Text = text;
            RelatedActorId = relatedActorId;
            RelatedActorName = relatedActorName;
        }
    }

    internal static Identity Summary(long actorId, int currentYear,
        ISet<(long kingdom, int dynasty)> stages = null, bool knownDeceased = false)
        => Read(actorId, currentYear, stages, knownDeceased, false);

    internal static Identity Detail(long actorId, int currentYear,
        ISet<(long kingdom, int dynasty)> stages = null, bool knownDeceased = false)
        => Read(actorId, currentYear, stages, knownDeceased, true);

    private static Identity Read(long actorId, int currentYear,
        ISet<(long kingdom, int dynasty)> stages, bool knownDeceased, bool includeHistory)
    {
        var result = new Identity { Deceased = knownDeceased };
        if (actorId < 0 || !LineageLedger.WorldReady) return result;
        if (LineageLedger.Graph.TryGet(actorId, out var node))
        {
            result.Name = node.name;
            if (node.deathYear > 0 && node.deathYear <= currentYear)
            {
                result.DeathYear = node.deathYear;
                result.Deceased = true;
            }
        }
        if (!result.Deceased && currentYear == Date.getCurrentYear()
            && LineageLedger.TryReadDeathAffiliation(actorId, out _)) result.Deceased = true;

        var honors = LineageLedger.Honors29(actorId);
        var peerages = LineageLedger.Peerages29(actorId);
        bool Included(long kingdom, int dynasty, int year) => year <= currentYear
            && (stages == null || stages.Contains((kingdom, dynasty)));

        foreach (HonorEvent29 honor in honors)
            if (honor.posthumous && honor.year <= currentYear) result.Deceased = true;
        foreach (PeerageEvent29 peerage in peerages)
            if (peerage.year <= currentYear && (peerage.actorId == actorId && peerage.kind == PeerageKinds29.Posthumous
                || peerage.previousActorId == actorId && peerage.actorId != actorId && peerage.kind == PeerageKinds29.Inherit))
                result.Deceased = true;

        AddHonors(result, honors, Included, includeHistory);
        AddPeerage(result, actorId, peerages, Included, includeHistory);
        if (!includeHistory) return result;

        var events = new List<(Entry entry, int source, long ordinal, Func<string> render)>();
        var awardSeries = new CareerHistoryText29.AwardSeries();
        foreach (HonorEvent29 honor in honors)
            if (Included(honor.kingdomId, honor.dynastyIndex, honor.year))
                events.Add((new Entry(honor.year, honor.kingdomId, honor.dynastyIndex, null), honor.posthumous ? 6 : 3, honor.id,
                    () => CareerHistoryText29.Honor(honor, false, series: awardSeries)));
        foreach (PeerageEvent29 peerage in peerages)
            if (Included(peerage.kingdomId, peerage.dynastyIndex, peerage.year))
            {
                bool successor = peerage.actorId != actorId;
                long related = successor ? peerage.actorId : peerage.previousActorId;
                if (related == actorId) related = -1;
                events.Add((new Entry(peerage.year, peerage.kingdomId, peerage.dynastyIndex, null, related,
                    successor ? peerage.actorName : peerage.previousActorName),
                    IsAfterDeath(peerage, result) || successor && peerage.kind == PeerageKinds29.Inherit ? 7 : 4,
                    peerage.id, () => CareerHistoryText29.Peerage(peerage, successor, awardSeries)));
            }
        if (result.DeathYear > 0)
            Add(new Entry(result.DeathYear, -1, -1, CareerHistoryText29.L("identity_death", "卒。")), 5, 0);
        AppendOffices(result, actorId, currentYear, stages, Add);

        events.Sort((left, right) => (left.entry.Year < 0 ? int.MaxValue : left.entry.Year, left.source, left.ordinal)
            .CompareTo((right.entry.Year < 0 ? int.MaxValue : right.entry.Year, right.source, right.ordinal)));
        foreach (var fact in events)
        {
            Entry entry = fact.entry;
            string text = fact.render == null ? entry.Text : fact.render();
            if (!string.IsNullOrWhiteSpace(text))
                result.History.Add(new Entry(entry.Year, entry.KingdomId, entry.DynastyIndex, text,
                    entry.RelatedActorId, entry.RelatedActorName));
        }
        return result;

        void Add(Entry entry, int source, long ordinal) => events.Add((entry, source, ordinal, null));
    }

    private static void AddHonors(Identity result, IReadOnlyList<HonorEvent29> honors,
        Func<long, int, int, bool> included, bool includePeaks)
    {
        var living = new HonorEvent29[5];
        var posthumous = new HonorEvent29[5];
        foreach (HonorEvent29 honor in honors)
        {
            int kind = (int)honor.kind;
            if (kind < 1 || kind >= living.Length || string.IsNullOrWhiteSpace(honor.name)
                || !included(honor.kingdomId, honor.dynastyIndex, honor.year)) continue;
            if (!honor.posthumous && result.DeathYear > 0 && honor.year > result.DeathYear) continue;
            var target = honor.posthumous ? posthumous : living;
            HonorEvent29 previous = target[kind];
            if (previous == null || honor.grade > previous.grade || honor.grade == previous.grade && honor.id > previous.id)
                target[kind] = honor;
        }
        foreach (HonorKind29 kind in new[] { HonorKind29.Gallery, HonorKind29.MilitaryTitle, HonorKind29.Military, HonorKind29.Civil })
        {
            HonorEvent29 highest = living[(int)kind];
            HonorEvent29 after = posthumous[(int)kind];
            HonorEvent29 final = after != null && (highest == null || after.grade >= highest.grade) ? after : highest;
            if (final != null)
            {
                AddHonorTitle(final, CareerHistoryText29.Title(final.name));
                if (kind == HonorKind29.Military && living[(int)HonorKind29.MilitaryTitle] == null
                    && posthumous[(int)HonorKind29.MilitaryTitle] == null)
                    AddHonorTitle(final, CareerHistoryText29.Title(final.secondaryName));
            }
            if (includePeaks && highest != null)
            {
                string peak = kind == HonorKind29.Military && living[(int)HonorKind29.MilitaryTitle] != null
                    ? CareerHistoryText29.Title(highest.name) : CareerHistoryText29.HonorName(highest);
                result.Peaks.Add(new Entry(highest.year, highest.kingdomId, highest.dynastyIndex,
                    peak));
            }
        }

        void AddHonorTitle(HonorEvent29 item, string title)
        {
            if (title.Length > 0) AddTitle(result, item.posthumous
                ? CareerHistoryText29.Format("identity_posthumous_honor", "追赠{0}", title) : title);
        }
    }

    private static void AddPeerage(Identity result, long actorId, IReadOnlyList<PeerageEvent29> peerages,
        Func<long, int, int, bool> included, bool includePeaks)
    {
        PeerageEvent29 held = null, peak = null, posthumous = null;
        foreach (PeerageEvent29 peerage in peerages)
        {
            if (peerage.actorId != actorId || !included(peerage.kingdomId, peerage.dynastyIndex, peerage.year)) continue;
            if (peerage.kind == PeerageKinds29.Posthumous)
            {
                posthumous = peerage;
                continue;
            }
            if (IsAfterDeath(peerage, result)) continue;
            if (LineageLedger.HoldsPeerage29(peerage.kind))
            {
                held = peerage;
                result.KnownUnlanded = false;
                if (peak == null || peerage.grade > peak.grade) peak = peerage;
            }
            else if ((peerage.kind == PeerageKinds29.Strip || peerage.kind == PeerageKinds29.CrownPrince
                || peerage.kind == PeerageKinds29.CrownRevoked || peerage.kind == PeerageKinds29.Suspended)
                && (held == null || held.lineId == peerage.lineId))
            {
                held = null;
                // 普通停传可能与死亡同年。仅有年份时，不能称其卒时已失爵。
                result.KnownUnlanded = peerage.kind != PeerageKinds29.Suspended || !result.Deceased
                    || result.DeathYear > 0 && peerage.year >= 0 && peerage.year < result.DeathYear;
            }
        }
        if (posthumous != null) AddTitle(result, CareerHistoryText29.Format("identity_posthumous_peerage", "追封{0}",
            CareerHistoryText29.PeerageTitle(posthumous.stem, posthumous.grade)));
        else if (held != null)
        {
            AddTitle(result, CareerHistoryText29.PeerageTitle(held.stem, held.grade));
            if (held.perpetual) AddTitle(result, CareerHistoryText29.PerpetualPeerageLabel);
        }
        if (includePeaks && peak != null)
            result.Peaks.Add(new Entry(peak.year, peak.kingdomId, peak.dynastyIndex,
                CareerHistoryText29.PeerageTitle(peak.stem, peak.grade)));
    }

    private static bool IsAfterDeath(PeerageEvent29 item, Identity identity)
        => item.kind == PeerageKinds29.Posthumous || item.kind == PeerageKinds29.Pending
            || item.kind == PeerageKinds29.Extinct || item.kind == PeerageKinds29.Suspended && item.reason == "DynastyEnded"
            || identity.DeathYear > 0 && item.year > identity.DeathYear;

    private static void AddTitle(Identity result, string title)
    {
        if (!string.IsNullOrWhiteSpace(title) && !result.Titles.Contains(title)) result.Titles.Add(title);
    }

    private static void AppendOffices(Identity result, long actorId, int currentYear,
        ISet<(long kingdom, int dynasty)> stages, Action<Entry, int, long> add)
    {
        var recordedReigns = new HashSet<long>();
        foreach (CountryRecord country in LineageLedger.Countries())
        {
            foreach (ReignRecord reign in LineageLedger.ReignRecordsOf(country.kingdomId))
            {
                if (reign == null || reign.toId != actorId || reign.IsRebelLeader
                    || reign.accessionKind == constants.AccessionKinds.Provisional) continue;
                if (reign.reignId > 0) recordedReigns.Add(reign.reignId);
                if (!InScope(country.kingdomId, reign.dynastyIndex, reign.year)) continue;
                Office(new Entry(reign.year, country.kingdomId, reign.dynastyIndex,
                    CareerHistoryText29.L("identity_reign_start", "即位。"), reign.fromId, reign.fromName), 0, reign.reignId);
                if (reign.reignEndYear >= reign.year && reign.reignEndYear <= currentYear)
                    add(new Entry(reign.reignEndYear, country.kingdomId, reign.dynastyIndex,
                        CareerHistoryText29.L("identity_reign_end", "任期终。")), 0, reign.reignId);
            }
        }
        if (LineageLedger.ReignCount(actorId) > recordedReigns.Count)
            foreach (ReignFact reign in LineageLedger.CopyReignFacts())
            {
                if (reign.actorId != actorId || reign.provisional || recordedReigns.Contains(reign.reignId)) continue;
                int dynasty = FindDynasty(reign.kingdomId, reign.year);
                if (InScope(reign.kingdomId, dynasty, reign.year))
                    Office(new Entry(reign.year, reign.kingdomId, dynasty, CareerHistoryText29.L("identity_reign_start", "即位。")),
                        0, reign.reignId);
            }

        var nextByCity = new Dictionary<long, LordshipRecord>();
        List<LordshipRecord> lords = LineageLedger.CopyLordships();
        for (int index = lords.Count - 1; index >= 0; index--)
        {
            LordshipRecord lord = lords[index];
            nextByCity.TryGetValue(lord.cityId, out LordshipRecord nextLord);
            if (lord.cityId >= 0) nextByCity[lord.cityId] = lord;
            if (lord.actorId != actorId || lord.year > currentYear) continue;
            int dynasty = FindDynasty(lord.kingdomId, lord.year);
            if (stages != null && !stages.Contains((lord.kingdomId, dynasty))) continue;
            Office(new Entry(lord.year, lord.kingdomId, dynasty, string.IsNullOrWhiteSpace(lord.cityName)
                ? CareerHistoryText29.L("identity_governor_unknown", "任太守，郡名失载。")
                : CareerHistoryText29.Format("identity_governor", "任{0}太守。", lord.cityName)), 1, index * 2L);
            if (nextLord != null && nextLord.actorId >= 0 && nextLord.actorId != actorId
                && lord.year >= 0 && nextLord.year >= lord.year && nextLord.year <= currentYear
                && (result.DeathYear < 0 || nextLord.year <= result.DeathYear))
                add(new Entry(nextLord.year, lord.kingdomId, dynasty,
                    CareerHistoryText29.L("identity_governor_succeeded", "有继任见载。"), nextLord.actorId, nextLord.actorName), 1, index * 2L + 1L);
        }
        List<GeneralshipRecord> terms = LineageLedger.CopyGeneralshipsForActors(new HashSet<long> { actorId });
        var continuing = new HashSet<(long startId, long armyId, int year)>();
        var shownAppointments = new HashSet<(long startId, long armyId)>();
        foreach (GeneralshipRecord term in terms)
            if (term.appointmentStartId > 0 && term.appointmentStartId != term.id && InScope(term.kingdomId, term.dynastyIndex, term.startYear))
                continuing.Add((term.appointmentStartId, term.armyId, term.startYear));
        terms.Sort((left, right) => (left.startYear < 0 ? int.MaxValue : left.startYear, left.id)
            .CompareTo((right.startYear < 0 ? int.MaxValue : right.startYear, right.id)));
        foreach (GeneralshipRecord term in terms)
        {
            if (!InScope(term.kingdomId, term.dynastyIndex, term.startYear)) continue;
            if (term.appointmentStartId <= 0 || shownAppointments.Add((term.appointmentStartId, term.armyId)))
                Office(new Entry(term.startYear, term.kingdomId, term.dynastyIndex, string.IsNullOrWhiteSpace(term.armyName)
                    ? CareerHistoryText29.L("identity_commander_unknown", "任都尉，军号失载。")
                    : CareerHistoryText29.Format("identity_commander", "任{0}都尉。", term.armyName)), 2, term.id);
            if (term.endYear >= 0 && term.endYear >= term.startYear && term.endYear <= currentYear
                && term.endKind != GeneralshipEndKind.Seeded
                && !continuing.Contains((term.appointmentStartId, term.armyId, term.endYear)))
                add(new Entry(term.endYear, term.kingdomId, term.dynastyIndex, string.IsNullOrWhiteSpace(term.armyName)
                    ? CareerHistoryText29.L("identity_commander_left_unknown", "都尉任期终。")
                    : CareerHistoryText29.Format("identity_commander_left", "{0}都尉任期终。", term.armyName)), 2, term.id);
        }
        Retirement(false);
        Retirement(true);

        bool InScope(long kingdom, int dynasty, int year) => year <= currentYear
            && (stages == null || stages.Contains((kingdom, dynasty)));

        void Office(Entry entry, int source, long id)
        {
            add(entry, source, id);
            if (result.LastOffices.Count > 0 && entry.Year < result.LastOffices[0].Year) return;
            if (result.LastOffices.Count > 0 && entry.Year > result.LastOffices[0].Year) result.LastOffices.Clear();
            result.LastOffices.Add(entry);
        }

        void Retirement(bool military)
        {
            if (!LineageLedger.TryGetOfficeRetirement(actorId, military, out var fact) || fact.year > currentYear
                || stages != null && !stages.Contains((fact.kingdomId, fact.dynastyIndex))) return;
            add(new Entry(fact.year, fact.kingdomId, fact.dynastyIndex, military
                ? CareerHistoryText29.L("identity_commander_retired", "从都尉任上致仕。")
                : CareerHistoryText29.L("identity_governor_retired", "从太守任上致仕。"), fact.successorId), military ? 2 : 1, long.MaxValue);
        }
    }

    private static int FindDynasty(long kingdomId, int year)
    {
        if (year < 0) return -1;
        int found = -1;
        foreach (PolityView polity in LineageLedger.PolitiesOf(kingdomId))
        {
            if (polity.foundedYear < 0 || year < polity.foundedYear || polity.endedYear >= 0 && year > polity.endedYear) continue;
            if (found > 0) return -1;
            found = polity.index;
        }
        return found;
    }
}
