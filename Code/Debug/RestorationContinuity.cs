using System;
using System.Collections.Generic;

namespace Chinese_Name.debug;

/// <summary>法统读取边界。只消费已证成功关系，保留原国家、朝次及任期，不改写账本。</summary>
internal static class RestorationContinuity
{
    internal static List<PolityView> Stages(long kingdomId, int dynastyIndex = 0)
    {
        List<PolityView> polities = LineageLedger.PolitiesOf(kingdomId);
        PolityView selected = dynastyIndex > 0 ? polities.Find(p => p.index == dynastyIndex)
            : polities.Count > 0 ? polities[polities.Count - 1] : null;
        var result = new List<PolityView>();
        if (selected == null) return result;
        List<RestorationLink> links = LineageLedger.RestorationHistory(kingdomId, selected.index);
        if (links.Count > 0)
        {
            Add(links[0].sourceKingdomId, links[0].sourceDynastyIndex);
            foreach (RestorationLink link in links) Add(link.kingdomId, link.dynastyIndex);
        }
        else result.Add(selected);
        return result;

        void Add(long id, int index)
        {
            PolityView stage = LineageLedger.PolitiesOf(id).Find(p => p.index == index);
            if (stage != null && !result.Exists(p => p.kingdomId == id && p.index == index)) result.Add(stage);
        }
    }

    internal static List<PolityView> Predecessors(long kingdomId, DynastyScope scope)
    {
        var result = new List<PolityView>();
        List<PolityView> local = LineageLedger.PolitiesOf(kingdomId);
        foreach (PolityView polity in local)
        {
            if (scope == DynastyScope.Current && !polity.current) continue;
            foreach (PolityView stage in Stages(kingdomId, polity.index))
                if (stage.kingdomId != kingdomId &&
                    !result.Exists(p => p.kingdomId == stage.kingdomId && p.index == stage.index)) result.Add(stage);
        }
        return result;
    }

    internal static KingdomLedger Slice(PolityView stage)
    {
        var result = new KingdomLedger { kingdomId = stage.kingdomId, name = stage.name };
        if (LineageLedger.TryGet(stage.kingdomId, out KingdomLedger ledger) && ledger.records != null)
            foreach (ReignRecord reign in ledger.records)
                if (reign != null && reign.dynastyIndex == stage.index) result.records.Add(reign);
        return result;
    }

    /// <summary>只取目标的前承与后继；同源的并行复国分支各自保留名号范围。</summary>
    internal static List<PolityView> RelatedStages(long kingdomId, int dynastyIndex)
    {
        List<PolityView> result = Stages(kingdomId, dynastyIndex);
        foreach (CountryRecord country in LineageLedger.Countries())
        {
            RestorationClaim claim = country.restoration;
            if (claim?.status != RestorationStatus.Confirmed) continue;
            if (result.Exists(p => p.kingdomId == country.kingdomId && p.index == claim.claimedDynastyIndex)) continue;
            List<PolityView> chain = Stages(country.kingdomId, claim.claimedDynastyIndex);
            if (!chain.Exists(p => p.kingdomId == kingdomId && p.index == dynastyIndex)) continue;
            PolityView descendant = chain.Find(p => p.kingdomId == country.kingdomId && p.index == claim.claimedDynastyIndex);
            if (descendant != null) result.Add(descendant);
        }
        return result;
    }

    /// <summary>原始事件按所选朝界筛选，接续时保留原国家身份，同一阶段只读取一次。</summary>
    internal static List<LedgerEvent> Events(long kingdomId, DynastyScope scope, int onlyDynasty = 0, bool continued = true)
    {
        var stages = continued ? Predecessors(kingdomId, scope) : new List<PolityView>();
        List<PolityView> local = LineageLedger.PolitiesOf(kingdomId);
        stages.AddRange(onlyDynasty > 0 ? local.FindAll(p => p.index == onlyDynasty)
            : scope == DynastyScope.All ? local : local.FindAll(p => p.current));
        var result = new List<LedgerEvent>();
        var seen = new HashSet<LedgerEvent>();
        if (scope == DynastyScope.All && onlyDynasty <= 0)
            foreach (LedgerEvent item in LineageLedger.LedgerEvents(kingdomId))
                if (item != null && seen.Add(item)) result.Add(item);
        if (stages.Count == 0)
        {
            foreach (LedgerEvent item in LineageLedger.LedgerEvents(kingdomId))
                if (item != null && seen.Add(item)) result.Add(item);
            return result;
        }
        foreach (PolityView stage in stages)
        {
            List<PolityView> sourceStages = LineageLedger.PolitiesOf(stage.kingdomId);
            foreach (LedgerEvent item in LineageLedger.LedgerEvents(stage.kingdomId))
            {
                if (item == null || seen.Contains(item)) continue;
                if (item.dynastyIndex > 0)
                {
                    if (item.dynastyIndex != stage.index) continue;
                }
                else
                {
                    List<PolityView> possible = sourceStages.FindAll(p => ContainsYear(p, item.year));
                    if (possible.Count != 1 || possible[0].index != stage.index) continue;
                }
                seen.Add(item);
                result.Add(item);
            }
        }
        result.Sort((a, b) => a.year != b.year ? a.year.CompareTo(b.year)
            : a.kingdomId != b.kingdomId ? a.kingdomId.CompareTo(b.kingdomId) : a.seq.CompareTo(b.seq));
        return result;
    }

    private static bool ContainsYear(PolityView stage, int year)
    {
        int start = stage.foundedYear > 0 ? stage.foundedYear : stage.firstSeenYear;
        return start > 0 && year >= start && (!stage.endedKnown || stage.endedYear <= 0 || year <= stage.endedYear);
    }

    internal static int ViewDynasty(long kingdomId, long sourceKingdomId, int sourceDynastyIndex)
    {
        if (kingdomId == sourceKingdomId) return sourceDynastyIndex;
        foreach (PolityView local in LineageLedger.PolitiesOf(kingdomId))
            if (Stages(kingdomId, local.index).Exists(p =>
                p.kingdomId == sourceKingdomId && p.index == sourceDynastyIndex)) return local.index;
        return 0;
    }

    internal static string Temple(long kingdomId, int dynastyIndex, ReignRecord reign)
    {
        string result = reign.EffectiveTemple;
        foreach (PolityView stage in Stages(kingdomId, dynastyIndex))
        {
            foreach (ReignRecord record in Slice(stage).records)
                if (record.toId == reign.toId && record.templeDecreeMode != TempleDecreeMode.Auto)
                    result = record.EffectiveTemple;
            if (!LineageLedger.TryGetCountry(stage.kingdomId, out CountryRecord country)) continue;
            DynastyRecord dynasty = country.dynasties.Find(d => d != null && d.index == stage.index);
            TempleDecree command = dynasty?.templeDecrees?.Find(d => d != null && d.actorId == reign.toId);
            if (command != null)
                result = command.mode == TempleDecreeMode.Auto ? reign.temple
                    : command.mode == TempleDecreeMode.Revoked ? string.Empty : command.temple;
        }
        return result ?? string.Empty;
    }

    internal static int Years(IList<PolityView> stages, int currentYear)
    {
        var intervals = new List<(int start, int end)>();
        foreach (PolityView stage in stages)
        {
            int start = stage.foundedYear > 0 ? stage.foundedYear : stage.firstSeenYear;
            int end = stage.endedKnown && stage.endedYear > 0 ? stage.endedYear : currentYear;
            if (start <= 0) return -1;
            intervals.Add((start, Math.Max(start, end)));
        }
        if (intervals.Count == 0) return -1;
        intervals.Sort((a, b) => a.start.CompareTo(b.start));
        int total = 0, from = intervals[0].start, to = intervals[0].end;
        for (int i = 1; i < intervals.Count; i++)
            if (intervals[i].start <= to) to = Math.Max(to, intervals[i].end);
            else { total += to - from + 1; from = intervals[i].start; to = intervals[i].end; }
        return total + to - from + 1;
    }

    internal static string Label(PolityView stage) =>
        (string.IsNullOrEmpty(stage.dynastyName) ? stage.name : stage.dynastyName)
        + " · " + (stage.foundedYear > 0 ? stage.foundedYear.ToString() : "?")
        + "—" + (stage.endedKnown && stage.endedYear > 0 ? stage.endedYear.ToString() : "今");
}
