using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.diagnostics;

internal static partial class RuntimeAuditBridge
{
    private const int MagistrateLimit = 512;
    private static long _magistrateCaptured, _magistrateSequence;

    internal static IDisposable ObserveMagistrate(City city, List<MagistrateCandidate> candidates,
        bool equalLaw, long kingId, long previousId, MagistrateCandidate incumbent, long pick,
        string reason, int? since = null)
    {
        if (!ObserveEstates) return null;
        try
        {
            var eligible = candidates.FindAll(candidate => MagistrateCore.Eligible(candidate, equalLaw, kingId, previousId));
            eligible.Sort((left, right) => left.Id == right.Id ? 0 : MagistrateCore.Better(left, right) ? -1 : 1);
            var rows = new List<object>(Math.Min(eligible.Count, MagistrateLimit));
            foreach (var candidate in eligible)
            {
                if (rows.Count == MagistrateLimit) break;
                rows.Add(MagistrateRow(candidate));
            }
            var country = city.kingdom.data;
            int generation = _generation, year = Date.getCurrentYear();
            long capturedUnixMs = Now(), kingdomId = country.id, royalClanId = country.royal_clan_id;
            long cityId = city.data.id;
            string kingdomName = Clip(country.name), cityName = Clip(city.data.name);
            bool capital = city.isCapitalCity();
            object incumbentRow = previousId > 0 && incumbent.Id == previousId ? MagistrateRow(incumbent) : null;
            int eligibleCount = eligible.Count;
            object Selection(long sequence) => new
            {
                schema = 1, assembly = AssemblyId, session = Session, generation, sequence, capturedUnixMs, year,
                kingdomId, kingdomName, cityId, cityName, capital, kingId, royalClanId, equalLaw,
                reason, since, previousId, incumbent = incumbentRow,
                eligibleCount, truncated = rows.Count < eligibleCount, candidates = rows, pick
            };
            return new MagistrateSelection(city, Selection, previousId, pick, reason);
        }
        catch (Exception error) { MagistrateEvents.CaptureLost++; Warn(error); return null; }
    }

    private static object MagistrateRow(MagistrateCandidate candidate)
    {
        Actor actor = World.world.units.get(candidate.Id);
        return new
        {
            id = candidate.Id, name = Clip(actor?.data?.name), age = candidate.Age, female = candidate.Female,
            originCityId = actor?.city?.data?.id, originCityName = Clip(actor?.city?.data?.name),
            resident = candidate.Resident, clanId = actor?.clan?.data?.id, royal = candidate.RoyalClan,
            renown = actor?.clan?.data?.renown,
            inLaw = candidate.RoyalInLaw, hasLordship = LineageLedger.HasLordship(candidate.Id),
            civic = actor?.clan?.hasTrait(TraitIds.ETHOS_CIVIC), governor = actor?.hasTrait(TraitIds.GOVERNOR),
            stewardship = candidate.Stewardship, bonus = candidate.AppointmentBonus, score = candidate.AppointmentScore
        };
    }

    private sealed class MagistrateSelection : IDisposable
    {
        private readonly City _city;
        private readonly Kingdom _country;
        private readonly Func<long, object> _before;
        private readonly long _previous, _pick;
        private readonly string _reason;
        private readonly int _worldGeneration = _generation;
        private bool _disposed;

        internal MagistrateSelection(City city, Func<long, object> before, long previous, long pick, string reason)
        {
            _city = city;
            _country = city.kingdom;
            _before = before;
            _previous = previous;
            _pick = pick;
            _reason = reason;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                if (_worldGeneration != _generation) { MagistrateEvents.TransitionLost++; return; }
                if (!ObserveEstates) { MagistrateEvents.DiscardOne(); return; }
                Actor leader = _city.leader;
                long leaderId = leader?.data?.id ?? MagistrateCore.None;
                bool seated = leader != null && leader.isAlive() && leader.city == _city &&
                    leader.kingdom == _country && _city.kingdom == _country;
                string outcome = _pick != MagistrateCore.None
                    ? seated && leaderId == _pick ? "appointed" : "unconfirmed"
                    : leader == null ? "vacant"
                    : seated && leaderId == _previous && _reason == "review" ? "retained"
                    : seated && leaderId == _previous ? "deferred" : "unconfirmed";
                if (MagistrateEvents.Enqueue(new { selection = _before(++_magistrateSequence), leaderId, outcome }))
                    _magistrateCaptured++;
            }
            catch (Exception error) { MagistrateEvents.CaptureLost++; Warn(error); }
        }
    }
}
