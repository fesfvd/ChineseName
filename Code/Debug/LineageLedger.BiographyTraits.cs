using System;
using System.Collections.Generic;

namespace Chinese_Name.debug;

internal sealed class BiographyTraitObservation
{
    public long actorId;
    public int year;
    public int mask;
    public string source;
    public int changedMask;
    public long officeId = -1L;
    public long kingdomId = -1L;
    public string officeKind = string.Empty;
}

internal static partial class LineageLedger
{
    private const int BiographyTraitsMask = TraitMask.Hegemon | TraitMask.Mandate | TraitMask.SunFace |
        TraitMask.Thrifty | TraitMask.Honest;
    private static readonly Dictionary<long, List<BiographyTraitObservation>> BiographyTraits =
        new Dictionary<long, List<BiographyTraitObservation>>();

    internal static IReadOnlyList<BiographyTraitObservation> ReadBiographyTraits(long actorId) =>
        BiographyTraits.TryGetValue(actorId, out List<BiographyTraitObservation> items)
            ? items : (IReadOnlyList<BiographyTraitObservation>)Array.Empty<BiographyTraitObservation>();

    private static IEnumerable<BiographyTraitObservation> AllBiographyTraits()
    {
        foreach (List<BiographyTraitObservation> items in BiographyTraits.Values)
            foreach (BiographyTraitObservation item in items) yield return item;
    }

    internal static int? ObserveBiographyTraitMask(Actor actor)
    {
        if (actor?.data == null || actor.getTraits() is not IReadOnlyCollection<ActorTrait> traits) return null;
        int mask = 0;
        foreach (ActorTrait trait in traits)
            if (trait != null) mask |= TraitMask.FromId(trait.id);
        return mask & BiographyTraitsMask;
    }

    internal static int? BeginBiographyTraitChange(Actor actor)
    {
        if (ReadOnly || !WorldReady || actor?.data == null) return null;
        long actorId = actor.data.id;
        return BiographyTraits.ContainsKey(actorId) || _lordCitiesByActor.ContainsKey(actorId) ||
            _reignsByActor.ContainsKey(actorId) || _activeGeneralshipByActor.ContainsKey(actorId)
            ? ObserveBiographyTraitMask(actor) : null;
    }

    internal static void FinishBiographyTraitChange(Actor actor, int? previous)
    {
        if (!previous.HasValue || ReadOnly || !WorldReady) return;
        int? current = ObserveBiographyTraitMask(actor);
        if (!current.HasValue) return;
        int year = Date.getCurrentYear();
        if (BiographyTraits.TryGetValue(actor.data.id, out List<BiographyTraitObservation> items) && items.Count > 0)
        {
            BiographyTraitObservation last = items[items.Count - 1];
            if (last.source == "Change" && last.year == year) previous = last.mask;
        }
        if (current != previous) RecordBiographyTrait(actor, year, "Change", current.Value, current.Value ^ previous.Value);
    }

    internal static void RecordBiographyTraitBoundary(Actor actor, int year, string source,
        string officeKind = "", long officeId = -1L, long kingdomId = -1L)
    {
        if (ReadOnly || !WorldReady || actor?.data == null) return;
        int? mask = ObserveBiographyTraitMask(actor);
        if (mask.HasValue)
            RecordBiographyTrait(actor, year, source, mask.Value, 0, officeKind, officeId, kingdomId);
    }

    private static void RecordBiographyTrait(Actor actor, int year, string source, int mask, int changedMask,
        string officeKind = "", long officeId = -1L, long kingdomId = -1L)
    {
        if (actor.data.id < 0 || year < 0) return;
        var item = new BiographyTraitObservation { actorId = actor.data.id, year = year, source = source,
            mask = mask, changedMask = changedMask, officeKind = officeKind, officeId = officeId, kingdomId = kingdomId };
        if (BiographyTraits.TryGetValue(item.actorId, out List<BiographyTraitObservation> items) && items.Count > 0)
        {
            BiographyTraitObservation last = items[items.Count - 1];
            if (last.year == year && last.source == source && last.mask == mask && last.officeKind == officeKind &&
                last.officeId == officeId && last.kingdomId == kingdomId) return;
        }
        IndexBiographyTrait(item);
        _historyRevision++;
        RequestChronicleFlush();
    }

    private static void IndexBiographyTrait(BiographyTraitObservation item)
    {
        if (item == null || item.actorId < 0L || item.year < 0) return;
        if (!BiographyTraits.TryGetValue(item.actorId, out List<BiographyTraitObservation> items))
            BiographyTraits[item.actorId] = items = new List<BiographyTraitObservation>();
        items.Add(item);
    }
}
