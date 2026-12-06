using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal enum RealmCapacityEvidence { Unavailable, NoRuler, Unobserved, Dirty, Captured }

internal readonly struct RealmCapacityReading
{
    internal readonly RealmCapacityEvidence Evidence;
    internal readonly long? RulerId;
    internal readonly float? StewardshipBeforeMultipliers;
    internal readonly int? SpeciesCapacity;
    internal readonly int? OtherActorCapacity;
    internal readonly int? VanillaManagementCapacity;
    internal readonly double ManagementMultiplier;
    internal readonly int? VanillaCapacity;
    internal readonly int? EffectiveCapacity;

    internal RealmCapacityReading(RealmCapacityEvidence evidence, double multiplier, long? rulerId = null,
        int? species = null, float? stewardship = null, int? other = null, int? management = null)
    {
        Evidence = evidence;
        RulerId = rulerId;
        StewardshipBeforeMultipliers = stewardship;
        SpeciesCapacity = species;
        OtherActorCapacity = other;
        VanillaManagementCapacity = management;
        ManagementMultiplier = multiplier;
        VanillaCapacity = EffectiveCapacity = null;
        if (species.HasValue && other.HasValue && management.HasValue)
        {
            VanillaCapacity = RealmCapacityCore.EffectiveCapacity(species.Value, other.Value, management.Value, 1d);
            EffectiveCapacity = RealmCapacityCore.EffectiveCapacity(species.Value, other.Value, management.Value, multiplier);
        }
    }
}

internal static class RealmCapacityService
{
    internal struct StatsFrame
    {
        internal Actor Actor;
        internal ActorData Data;
        internal long Id;
        internal BaseStats Stats;
        internal bool Observed;
        internal float Stewardship;
        internal float OtherCities;
    }

    private sealed class Snapshot
    {
        internal readonly ActorData Data;
        internal readonly long Id;
        internal readonly BaseStats Stats;
        internal readonly float Stewardship;
        internal readonly float FinalStewardship;
        internal readonly int Other;
        internal readonly int Management;

        internal Snapshot(StatsFrame frame, float finalStewardship, int other, int management)
        {
            Data = frame.Data;
            Id = frame.Id;
            Stats = frame.Stats;
            Stewardship = frame.Stewardship;
            FinalStewardship = finalStewardship;
            Other = other;
            Management = management;
        }
    }

    private sealed class ActorState
    {
        internal Snapshot Published;
    }

    private static readonly ConditionalWeakTable<Actor, ActorState> Actors = new();
    [ThreadStatic] private static StatsFrame _frame;

    internal static StatsFrame Begin(Actor actor)
    {
        StatsFrame previous = _frame;
        _frame = default;
        if (!actor.isStatsDirty()) return previous;

        // Clear prior evidence before the game clears its dirty flag.
        if (Actors.TryGetValue(actor, out ActorState state)) Volatile.Write(ref state.Published, null);
        if (actor.data != null && actor.isAlive() && actor.isKing())
            _frame = new StatsFrame { Actor = actor, Data = actor.data, Id = actor.data.id, Stats = actor.stats };
        return previous;
    }

    internal static void ObserveNormalized(BaseStats stats)
    {
        if (_frame.Observed || !ReferenceEquals(stats, _frame.Stats)) return;
        _frame.Stewardship = stats["stewardship"];
        _frame.OtherCities = stats["cities"];
        _frame.Observed = true;
    }

    internal static void Complete(Actor actor)
    {
        if (!_frame.Observed || !ReferenceEquals(actor, _frame.Actor) ||
            !Matches(actor, _frame.Data, _frame.Id, _frame.Stats) || !actor.isAlive() || actor.isStatsDirty() ||
            !RealmCapacityCore.TrySplit(_frame.Stewardship, _frame.OtherCities, actor.stats["cities"],
                out int other, out int management)) return;

        ActorState state = Actors.GetValue(actor, _ => new ActorState());
        Volatile.Write(ref state.Published, new Snapshot(_frame, actor.stats["stewardship"], other, management));
    }

    internal static void End(StatsFrame previous) { _frame = previous; }

    internal static RealmCapacityReading Read(Kingdom kingdom) => ReadCapacity(kingdom, null);

    internal static RealmCapacityReading Read(Kingdom kingdom, double managementMultiplier) =>
        ReadCapacity(kingdom, managementMultiplier);

    internal static int CapacityForPlay(Kingdom kingdom) =>
        Read(kingdom).EffectiveCapacity ?? kingdom.getMaxCities();

    internal static int OverCapacityLoyalty(City city)
    {
        if (city?.kingdom == null || city.isCapitalCity()) return 0;

        Kingdom kingdom = city.kingdom;
        return RealmCapacityCore.OverCapacityLoyalty(kingdom.countCities(), CapacityForPlay(kingdom), false);
    }

    internal static void RefreshAfterAccession(Kingdom kingdom)
    {
        Actor ruler = kingdom?.king;
        if (ruler == null || !ruler.isAlive()) return;

        if (Read(kingdom).Evidence != RealmCapacityEvidence.Captured)
        {
            if (!ruler.isStatsDirty()) ruler.setStatsDirty();
            MilitaryOfficerService.RefreshStats(ruler);
        }

        foreach (City city in kingdom.getCities())
            if (city.kingdom == kingdom) city.getLoyalty(true);
    }

    private static RealmCapacityReading ReadCapacity(Kingdom kingdom, double? explicitMultiplier)
    {
        double managementMultiplier = explicitMultiplier ?? 1d;
        if (kingdom?.data == null) return new RealmCapacityReading(RealmCapacityEvidence.Unavailable, managementMultiplier);

        // getActorAsset/hasKing remove a dead ruler as a side effect. Keep this read passive,
        // using the same species selection as the original game.
        Actor ruler = kingdom.king;
        if (ruler == null || !ruler.isAlive())
        {
            ActorAsset founderSpecies = kingdom.getFounderSpecies();
            return founderSpecies == null
                ? new RealmCapacityReading(RealmCapacityEvidence.Unavailable, managementMultiplier)
                : new RealmCapacityReading(RealmCapacityEvidence.NoRuler, managementMultiplier,
                    species: founderSpecies.civ_base_cities, other: 0, management: 0);
        }

        ActorAsset species = ruler.getActorAsset();
        long? rulerId = ruler.data?.id;
        if (species == null || !rulerId.HasValue)
            return new RealmCapacityReading(RealmCapacityEvidence.Unavailable, managementMultiplier, rulerId);

        int speciesCapacity = species.civ_base_cities;
        if (ruler.isStatsDirty())
            return new RealmCapacityReading(RealmCapacityEvidence.Dirty, managementMultiplier, rulerId, speciesCapacity);

        Snapshot snapshot = Actors.TryGetValue(ruler, out ActorState state) ? Volatile.Read(ref state.Published) : null;
        if (snapshot == null || !Matches(ruler, snapshot.Data, snapshot.Id, snapshot.Stats))
            return new RealmCapacityReading(RealmCapacityEvidence.Unobserved, managementMultiplier, rulerId, speciesCapacity);

        managementMultiplier = explicitMultiplier ?? RealmCapacityCore.ManagementMultiplier(snapshot.FinalStewardship);
        return new RealmCapacityReading(RealmCapacityEvidence.Captured, managementMultiplier,
            rulerId, speciesCapacity, snapshot.Stewardship, snapshot.Other, snapshot.Management);
    }

    private static bool Matches(Actor actor, ActorData data, long id, BaseStats stats)
    {
        return actor.data != null && ReferenceEquals(actor.data, data) && actor.data.id == id &&
            ReferenceEquals(actor.stats, stats);
    }
}
