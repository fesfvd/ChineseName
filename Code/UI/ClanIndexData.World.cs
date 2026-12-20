using System;
using System.Collections.Generic;
using System.Linq;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.ui;

internal static partial class ClanIndexData
{
    internal sealed class WorldSnapshot
    {
        internal readonly List<WorldRow> Branches = new();
        internal List<WorldRow> Lineages;
        internal int PastCount;
    }

    /// <summary>一次采集族档、在世人物与四类履历；排序检索仅操作快照。</summary>
    internal static WorldSnapshot CaptureWorld()
    {
        var snapshot = new WorldSnapshot();
        var byId = new Dictionary<long, WorldRow>();
        int year = Date.getCurrentYear();
        foreach (ClanRecord record in LineageLedger.Clans())
        {
            Clan live = FindLiveClan(record.clanId);
            Chinese_Name.lineage.ClanOriginService.Origin origin = Chinese_Name.lineage.ClanOriginService.Resolve(record.clanId);
            var row = new WorldRow { Id = record.clanId, Name = live?.name ?? ClanName(record), Surname = record.surname, FounderName = record.founderName ?? "",
                Founder = record.founderId, Parent = record.parentClanId, Live = live != null,
                RootId = origin.RootId, RootKnown = origin.Complete, OriginComplete = origin.Complete,
                Complete = record.memberHistoryComplete,
                Renown = live == null ? 0 : Math.Max(0, (int)live.getRenown()), LegacyBooks = Math.Max(0, record.booksAuthored) };
            row.Tier = live == null ? 0 : ClanRenownCore.Tier(row.Renown);
            int start = record.foundedKnown && record.foundedYear >= 0 ? record.foundedYear : -1;
            row.Span = start < 0 ? -1 : Math.Max(0, (record.ended ? record.endedYear : year) - start);
            if (record.ended && record.endedYear < 0) row.Span = -1;
            row.Standing = Chinese_Name.lineage.ClanResidenceService.Standing(record);
            row.Search = string.Join(" ", record.nameHistory ?? new List<string>()) + " " + row.Name + " " + record.surname + " " + record.founderName + " " + row.Standing;
            if (row.Live) row.BranchIds.Add(row.Id);
            if (record.ended) snapshot.PastCount++;
            byId[row.Id] = row;
            snapshot.Branches.Add(row);
        }
        List<Clan> currentClans = World.world?.clans?.list;
        if (currentClans != null)
            foreach (Clan clan in currentClans)
            {
                if (clan?.data == null || clan.isRekt() || byId.ContainsKey(clan.getID())) continue;
                var row = new WorldRow { Id = clan.getID(), Name = clan.name, Search = clan.name,
                    Live = true, Renown = Math.Max(0, (int)clan.getRenown()) };
                row.Tier = ClanRenownCore.Tier(row.Renown);
                row.BranchIds.Add(row.Id);
                byId[row.Id] = row;
                snapshot.Branches.Add(row);
            }
        if (World.world?.units?.units_only_alive != null)
            foreach (Actor actor in World.world.units.units_only_alive)
            {
                if (actor?.data == null || !actor.isAlive() || actor.isRekt() || actor.clan?.data == null || actor.clan.isRekt()) continue;
                long id = actor.clan.getID();
                if (!byId.TryGetValue(id, out WorldRow row))
                {
                    row = new WorldRow { Id = id, Name = actor.clan.name, Search = actor.clan.name, Live = true,
                        Renown = Math.Max(0, (int)actor.clan.getRenown()) };
                    row.Tier = ClanRenownCore.Tier(row.Renown);
                    row.BranchIds.Add(id);
                    byId[id] = row;
                    snapshot.Branches.Add(row);
                }
                row.People.Add(actor.getID());
            }
        foreach (LordshipRecord fact in LineageLedger.CopyLordships())
            if (fact.actorId >= 0 && byId.TryGetValue(fact.clanId, out WorldRow row)) row.Governors.Add(fact.actorId);
        foreach (GeneralshipRecord fact in LineageLedger.CopyGeneralships())
            if (fact.actorId >= 0 && byId.TryGetValue(fact.clanId, out WorldRow row)) row.Commanders.Add(fact.actorId);
        foreach (ReignFact fact in LineageLedger.CopyReignFacts())
        {
            if (fact.provisional || fact.actorId < 0) continue;
            if (byId.TryGetValue(fact.clanId, out WorldRow king)) king.Kings.Add(fact.actorId);
            if (fact.imperial && byId.TryGetValue(fact.imperialClanId, out WorldRow emperor)) emperor.Emperors.Add(fact.actorId);
        }
        foreach (ClanCareerFact fact in LineageLedger.CopyClanCareerFacts())
            if (fact.kind == "Book" && fact.sourceId >= 0 && byId.TryGetValue(fact.clanId, out WorldRow row)) row.Books.Add(fact.sourceId);
        CaptureGenerations(snapshot.Branches);
        snapshot.Lineages = GroupLineages(snapshot.Branches);
        return snapshot;
    }

    /// <summary>用共享亲缘索引按始祖批量取现存成员法理世次，不为每支重建整张谱图。</summary>
    private static void CaptureGenerations(List<WorldRow> branches)
    {
        KinGraph graph = GenealogyArchive.Graph;
        if (graph == null || graph.Count == 0) return;
        KinIndex index = GenealogyArchive.Index;
        var ranksByRoot = new Dictionary<string, Dictionary<long, int>>(StringComparer.Ordinal);
        foreach (WorldRow row in branches)
        {
            if (row.Founder < 0 || row.People.Count == 0 ||
                !GenealogyArchive.TryGetContext(row.Founder, out LineageContext context) || !context.Valid)
                continue;

            string key = row.Founder + ":" + (int)context.Descent;
            if (!ranksByRoot.TryGetValue(key, out Dictionary<long, int> ranks))
            {
                ranks = new Dictionary<long, int>();
                if (graph.Contains(row.Founder))
                {
                    var pending = new Queue<long>();
                    ranks.Add(row.Founder, 1);
                    pending.Enqueue(row.Founder);
                    while (pending.Count > 0)
                    {
                        long parent = pending.Dequeue();
                        if (!index.TryGetChildren(parent, context.Descent, out IReadOnlyList<long> children)) continue;
                        int nextRank = ranks[parent] + 1;
                        foreach (long child in children)
                            if (ranks.TryAdd(child, nextRank)) pending.Enqueue(child);
                    }
                }
                ranksByRoot.Add(key, ranks);
            }

            int deepest = 0;
            foreach (long personId in row.People)
                if (ranks.TryGetValue(personId, out int rank) && rank > deepest) deepest = rank;
            if (deepest > 0) row.Generation = deepest;
        }
    }
}
