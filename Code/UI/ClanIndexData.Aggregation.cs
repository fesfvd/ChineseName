using System;
using System.Collections.Generic;
using System.Linq;

namespace Chinese_Name.ui;

internal static partial class ClanIndexData
{
    internal enum WorldOrder { Renown, Population, Branches, Governors, Commanders, Kings, Emperors, Books, Generations, Span }

    internal sealed class WorldRow
    {
        internal long Id, Founder = -1, Parent = -1, RootId = -1;
        internal string Name, Surname, FounderName = "", Standing = "", Search = "";
        internal bool Live, RootKnown, OriginComplete, Complete;
        internal int Renown, Tier, Generation = -1, Span = -1, LegacyBooks;
        internal readonly HashSet<long> People = new(), Governors = new(), Commanders = new(), Kings = new(), Emperors = new(), Books = new();
        internal readonly List<long> BranchIds = new();
        internal int BranchCount = -1;
        internal int BookCount => Math.Max(LegacyBooks, Books.Count);
        internal int Value(WorldOrder order) => order switch
        {
            WorldOrder.Population => People.Count, WorldOrder.Branches => BranchCount,
            WorldOrder.Governors => Governors.Count, WorldOrder.Commanders => Commanders.Count,
            WorldOrder.Kings => Kings.Count, WorldOrder.Emperors => Emperors.Count,
            WorldOrder.Books => BookCount, WorldOrder.Generations => Generation, WorldOrder.Span => Span, _ => Renown
        };
    }

    /// <summary>只按宗源服务确认的共同根宗合并；缺证或冲突的记录各自保留。</summary>
    internal static List<WorldRow> GroupLineages(IReadOnlyList<WorldRow> branches)
    {
        ApplyLiveBranchCounts(branches);
        var groups = new Dictionary<string, WorldRow>(StringComparer.Ordinal);
        var rootRows = new Dictionary<long, WorldRow>();
        foreach (WorldRow row in branches)
        {
            bool hasRoot = row.OriginComplete && row.RootId >= 0;
            long identity = hasRoot ? row.RootId : row.Id;
            string key = (hasRoot ? "root:" : "branch:") + identity;
            if (!groups.TryGetValue(key, out WorldRow group))
                groups[key] = group = new WorldRow { Id = identity,
                    Name = row.Name, Surname = row.Surname, FounderName = row.FounderName, Complete = true, RootId = hasRoot ? row.RootId : -1,
                    RootKnown = hasRoot, Founder = hasRoot ? row.RootId : row.Founder };
            if (hasRoot && row.Id == row.RootId) rootRows[identity] = row;
            group.Live |= row.Live;
            group.Complete &= row.Complete;
            group.Renown = Math.Max(group.Renown, row.Renown);
            group.Tier = Math.Max(group.Tier, row.Tier);
            if (row.Span >= 0) group.Span = group.Span < 0 ? row.Span : Math.Max(group.Span, row.Span);
            if (row.Generation >= 0) group.Generation = group.Generation < 0 ? row.Generation : Math.Max(group.Generation, row.Generation);
            group.People.UnionWith(row.People);
            group.Governors.UnionWith(row.Governors);
            group.Commanders.UnionWith(row.Commanders);
            group.Kings.UnionWith(row.Kings);
            group.Emperors.UnionWith(row.Emperors);
            group.Books.UnionWith(row.Books);
            // 旧书目没有逐书凭据，宗族只取可去重书目，不累加旧支汇总。
            group.Search = string.IsNullOrEmpty(group.Search) ? row.Search : group.Search + " " + row.Search;
            AddStanding(group, row.Standing);
            if (row.Live && !group.BranchIds.Contains(row.Id)) group.BranchIds.Add(row.Id);
        }
        foreach (var pair in rootRows)
        {
            WorldRow group = groups["root:" + pair.Key];
            group.Name = pair.Value.Name;
            group.Surname = pair.Value.Surname;
            group.FounderName = pair.Value.FounderName;
            group.Founder = pair.Value.Founder;
        }
        foreach (WorldRow group in groups.Values) group.BranchCount = group.RootKnown ? group.BranchIds.Count : -1;
        return groups.Values.Where(group => group.Live).ToList();
    }

    /// <summary>已知根宗按在世族号计支；缺少可靠宗源时保留未知。</summary>
    internal static void ApplyLiveBranchCounts(IReadOnlyList<WorldRow> rows)
    {
        var roots = new Dictionary<long, HashSet<long>>();
        foreach (WorldRow row in rows)
        {
            if (!row.Live || !row.OriginComplete || row.RootId < 0) continue;
            if (!roots.TryGetValue(row.RootId, out HashSet<long> ids)) roots[row.RootId] = ids = new HashSet<long>();
            ids.Add(row.Id);
        }

        foreach (WorldRow row in rows)
            row.BranchCount = row.Live && row.OriginComplete && row.RootId >= 0 && roots.TryGetValue(row.RootId, out HashSet<long> ids)
                ? ids.Count : -1;
    }

    private static void AddStanding(WorldRow group, string standing)
    {
        if (string.IsNullOrWhiteSpace(standing)) return;
        var known = new HashSet<string>((group.Standing ?? "").Split(new[] { '、' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
        foreach (string place in standing.Split(new[] { '、' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string exact = place.Trim();
            if (exact.Length == 0 || !known.Add(exact)) continue;
            group.Standing += (group.Standing.Length == 0 ? "" : "、") + exact;
        }
    }

    internal static int CountDistinctStandings(IEnumerable<WorldRow> rows)
    {
        return rows.SelectMany(row => (row.Standing ?? "").Split(new[] { '、' }, StringSplitOptions.RemoveEmptyEntries))
            .Select(value => value.Trim()).Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal).Count();
    }

    internal static IEnumerable<WorldRow> DirectoryWorld(IEnumerable<WorldRow> rows, int tier, string query)
    {
        return MatchingWorld(rows, tier, query)
            .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Standing, StringComparer.Ordinal)
            .ThenBy(row => row.FounderName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Id);
    }

    internal static IEnumerable<WorldRow> RankWorld(IEnumerable<WorldRow> rows, WorldOrder order, int tier, string query)
    {
        return MatchingWorld(rows, tier, query)
            .OrderByDescending(row => row.Value(order)).ThenByDescending(row => row.Renown).ThenBy(row => row.Id);
    }

    private static IEnumerable<WorldRow> MatchingWorld(IEnumerable<WorldRow> rows, int tier, string query)
    {
        string[] terms = (query ?? "").Split(new[] { ' ', '\t', '　' }, StringSplitOptions.RemoveEmptyEntries);
        return rows.Where(row => row.Live && (tier == 0 || row.Tier == tier) && terms.All(term =>
            (row.Search ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0));
    }
}
