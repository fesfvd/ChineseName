using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.diagnostics;

internal static partial class RuntimeAuditBridge
{
    private static long _estateSequence;
    internal static bool ObserveEstates => CanObserve && _mode == "full";
    internal static int BookAuditGeneration => _generation;

    internal static void QueueEstate(string kind, object data)
    {
        if (!ObserveEstates) return;
        var queue = kind == "officers" ? EstateOfficers : EstateEvents;
        try
        {
            queue.Enqueue(new { session = Session, generation = _generation,
                sequence = ++_estateSequence, year = Date.getCurrentYear(), kind, data,
                schema = 1, assembly = AssemblyId });
        }
        catch (Exception error) { EstateCaptureFailed(queue, error); }
    }

    internal static void ObserveEstateYear()
    {
        if (!ObserveEstates || LineageLedger.ReadOnly) return;
        try { BookAudit29.ObserveYear(); }
        catch (Exception error) { EstateCaptureFailed(EstateEvents, error); }

        try
        {
            var clans = new List<object>();
            foreach (Clan clan in World.world.clans.list)
            {
                var data = clan?.data;
                if (data == null) continue;
                clans.Add(new { data.id, data.renown, births = data.total_births, population = clan.units.Count,
                    tier = ClanRenownCore.Tier(data.renown), scholar = clan.hasTrait(TraitIds.ETHOS_SCHOLAR),
                    pedigreeApplied = clan.hasTrait(ClanRenownCore.TierTrait(data.renown)),
                    royalTreatment = clan.hasTrait(TraitIds.TIER_ROYAL),
                    imperialTreatment = clan.hasTrait(TraitIds.TIER_IMPERIAL) });
            }
            var offices = new List<object>();
            void Add(string role, Actor actor, long seat)
            {
                if (actor?.data != null && actor.isAlive())
                    offices.Add(new { role, seat, actorId = actor.data.id, clanId = actor.clan?.data?.id });
            }
            foreach (Kingdom kingdom in World.world.kingdoms.list)
                if (kingdom?.data != null) Add("king", kingdom.king, kingdom.data.id);
            foreach (City city in World.world.cities.list)
                if (city?.data != null) Add("leader", city.leader, city.data.id);
            foreach (Army army in World.world.armies.list)
                if (army?.data != null && army.isAlive() && !army.isRekt())
                    Add("captain", army.getCaptain(), army.data.id);
            QueueEstate("annual", new { clans, offices,
                readingPercent = BookOpportunityPatch.ReadingPercent, authorTrial = BookOpportunityPatch.AuthorTrial });
        }
        catch (Exception error) { EstateCaptureFailed(EstateEvents, error); }

        try { QueueEstate("peerage29-population", LineageLedger.SamplePeeragePopulation29()); }
        catch (Exception error) { EstateCaptureFailed(EstateEvents, error); }
    }

    private static void EstateCaptureFailed(CareerQueue queue, Exception error)
    {
        queue.CaptureLost++;
        Warn(error);
    }
}
