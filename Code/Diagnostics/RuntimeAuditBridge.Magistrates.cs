using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using Newtonsoft.Json;

namespace Chinese_Name.diagnostics;

internal static partial class RuntimeAuditBridge
{
    private const int MagistrateLimit = 512;
    private static readonly Queue<object> MagistratePending = new();
    private static long _magistrateCaptured, _magistrateLost;

    internal static IDisposable ObserveMagistrate(City city, List<MagistrateCandidate> candidates,
        bool equalLaw, long kingId, long previousId, MagistrateCandidate incumbent, long pick,
        string reason, int? since = null)
    {
        if (!CanObserve || _mode != "full") return null;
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
            var before = new
            {
                schema = 1, session = Session, generation = _generation, capturedUnixMs = Now(),
                year = Date.getCurrentYear(), kingdomId = country.id, kingdomName = Clip(country.name),
                cityId = city.data.id, cityName = Clip(city.data.name), capital = city.isCapitalCity(),
                kingId, royalClanId = country.royal_clan_id, equalLaw, reason, since, previousId,
                incumbent = previousId > 0 && incumbent.Id == previousId ? MagistrateRow(incumbent) : null,
                eligibleCount = eligible.Count, truncated = rows.Count < eligible.Count, candidates = rows, pick
            };
            return new MagistrateSelection(city, before, previousId, pick, reason);
        }
        catch (Exception error) { _magistrateLost++; Warn(error); return null; }
    }

    private static object MagistrateRow(MagistrateCandidate candidate)
    {
        Actor actor = World.world.units.get(candidate.Id);
        return new
        {
            id = candidate.Id, name = Clip(actor?.data?.name), age = candidate.Age, female = candidate.Female,
            originCityId = actor?.city?.data?.id, originCityName = Clip(actor?.city?.data?.name),
            resident = candidate.Resident, clanId = actor?.clan?.data?.id, royal = candidate.RoyalClan,
            inLaw = candidate.RoyalInLaw, hasLordship = LineageLedger.HasLordship(candidate.Id),
            civic = actor?.clan?.hasTrait(TraitIds.ETHOS_CIVIC), governor = actor?.hasTrait(TraitIds.GOVERNOR),
            stewardship = candidate.Stewardship, bonus = candidate.AppointmentBonus, score = candidate.AppointmentScore
        };
    }

    private sealed class MagistrateSelection : IDisposable
    {
        private readonly City _city;
        private readonly Kingdom _country;
        private readonly object _before;
        private readonly long _previous, _pick;
        private readonly string _reason;
        private readonly int _worldGeneration = _generation;

        internal MagistrateSelection(City city, object before, long previous, long pick, string reason)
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
            try
            {
                if (_worldGeneration != _generation) { _magistrateLost++; return; }
                Actor leader = _city.leader;
                long leaderId = leader?.data?.id ?? MagistrateCore.None;
                bool seated = leader != null && leader.isAlive() && leader.city == _city &&
                    leader.kingdom == _country && _city.kingdom == _country;
                string outcome = _pick != MagistrateCore.None
                    ? seated && leaderId == _pick ? "appointed" : "unconfirmed"
                    : leader == null ? "vacant"
                    : seated && leaderId == _previous && _reason == "review" ? "retained"
                    : seated && leaderId == _previous ? "deferred" : "unconfirmed";
                if (MagistratePending.Count >= RingCapacity) { MagistratePending.Dequeue(); _magistrateLost++; }
                MagistratePending.Enqueue(new { selection = _before, leaderId, outcome });
                _magistrateCaptured++;
            }
            catch (Exception error) { _magistrateLost++; Warn(error); }
        }
    }

    private static void FlushMagistrates()
    {
        for (int index = 0; index < 4 && MagistratePending.Count > 0; index++)
        {
            try
            {
                string json = JsonConvert.SerializeObject(MagistratePending.Dequeue(), Formatting.None);
                long bytes = Encoding.UTF8.GetByteCount(json) + 1;
                if (bytes > SegmentBytes) throw new InvalidDataException("magistrate sample exceeds segment size");
                AppendSample("magistrates", json, bytes);
            }
            catch (Exception error) { _magistrateLost++; Warn(error); }
        }
    }
}
