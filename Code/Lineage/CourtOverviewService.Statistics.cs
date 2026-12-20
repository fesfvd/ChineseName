using System.Collections.Generic;

namespace Chinese_Name.lineage;

/// <summary>只汇总一次国家在籍人口；重复人物标识不重复计数。</summary>
internal sealed class CourtResidentTally
{
    private readonly HashSet<long> _actors = new();
    internal readonly Dictionary<long, int> ClanPopulation = new();
    internal readonly Dictionary<long, HashSet<long>> ClanCities = new();
    internal int Population { get; private set; }
    internal int UnclannedPopulation { get; private set; }
    internal long Fingerprint { get; private set; }

    internal bool Add(long actorId, long clanId, long cityId)
    {
        if (actorId < 0 || !_actors.Add(actorId)) return false;
        Population++;
        Fingerprint = unchecked(Fingerprint + (actorId * 397L ^ clanId * 31L ^ cityId));
        if (clanId < 0)
        {
            UnclannedPopulation++;
            return true;
        }
        ClanPopulation[clanId] = ClanPopulation.TryGetValue(clanId, out int count) ? count + 1 : 1;
        if (cityId >= 0)
        {
            if (!ClanCities.TryGetValue(clanId, out HashSet<long> cities))
                ClanCities.Add(clanId, cities = new HashSet<long>());
            cities.Add(cityId);
        }
        return true;
    }
}
