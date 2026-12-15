using System;
using System.Runtime.CompilerServices;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using Newtonsoft.Json;

namespace Chinese_Name.lineage;

internal static class LocalIdentityService
{
    private sealed class Snapshot
    {
        internal string Encoded;
        internal LocalIdentityState State;
    }

    private static readonly ConditionalWeakTable<CityData, Snapshot> Snapshots = new();

    internal static int? ProgressPercent(City city)
    {
        LocalIdentityReading reading = Read(city);
        return reading.Known ? reading.Progress : (int?)null;
    }

    internal static LocalIdentityReading Read(City city)
    {
        LocalIdentityState state = Capture(city);
        return state == null ? default : LocalIdentityCore.Read(state, World.world.getCurWorldTime());
    }

    internal static LocalIdentityState Capture(City city)
    {
        if (!LineageLedger.WorldReady || World.world == null || city?.data == null || city.kingdom?.data == null)
            return null;
        long kingdomId = city.kingdom.getID();
        long owner = Identity(kingdomId);
        CityData data = city.data;
        data.get(DataS.city_local_identity, out string encoded, null);
        if (string.IsNullOrEmpty(encoded))
        {
            data.get(DataS.city_founder_kingdom_id, out long founder, -1L);
            double since = Math.Max(data.created_time, data.timestamp_kingdom);
            return LocalIdentityCore.Start(Identity(founder), owner, since);
        }

        Snapshot snapshot = Snapshots.GetOrCreateValue(data);
        if (snapshot.Encoded != encoded)
        {
            snapshot.Encoded = encoded;
            snapshot.State = null;
            try
            {
                var state = JsonConvert.DeserializeObject<LocalIdentityState>(encoded);
                if (state != null && LocalIdentityCore.IsValid(state)) snapshot.State = state;
            }
            catch (JsonException) { return null; }
        }
        LocalIdentityState stored = snapshot.State;
        if (stored == null || stored.OwnerId == owner) return stored;
        return stored.OwnerId == kingdomId ? LocalIdentityCore.Succeed(stored, owner) : null;
    }

    internal static void Transfer(City city, LocalIdentityState before, Kingdom recipient)
    {
        if (before == null || !LineageLedger.WorldReady || LineageLedger.ReadOnly || city?.data == null ||
            recipient?.data == null || city.kingdom != recipient) return;
        long owner = Identity(recipient.getID());
        LocalIdentityState next = LocalIdentityCore.Transfer(before, owner, World.world.getCurWorldTime());
        if (next == null || next.OwnerId != owner || !LocalIdentityCore.IsValid(next)) return;
        string encoded = JsonConvert.SerializeObject(next, Formatting.None);
        city.data.set(DataS.city_local_identity, encoded);
        Snapshot snapshot = Snapshots.GetOrCreateValue(city.data);
        snapshot.Encoded = encoded;
        snapshot.State = next;
    }

    private static long Identity(long kingdomId)
    {
        if (kingdomId < 0 || !LineageLedger.TryGetCountry(kingdomId, out var country) ||
            country.restoration?.status != RestorationStatus.Confirmed) return kingdomId;
        return LineageLedger.TryReadRestorationRoot(kingdomId, country.restoration.claimedDynastyIndex, out var root)
            ? root.RootKingdomId : kingdomId;
    }
}
