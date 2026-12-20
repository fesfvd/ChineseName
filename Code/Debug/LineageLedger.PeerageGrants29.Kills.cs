using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    internal static void ObservePeerageKill29(Actor killer, Actor victim, Kingdom victimKingdom)
    {
        if (!WorldReady || ReadOnly || killer?.data == null || victim?.data == null || victimKingdom?.data == null) return;
        Kingdom kingdom = killer.kingdom;
        if (kingdom?.data == null || kingdom == victimKingdom || !kingdom.isCiv() || !victimKingdom.isCiv()) return;
        int grade = PeerageRules29.VictimGrade(victimKingdom.king == victim, victim.army?.getCaptain() == victim);
        if (grade == 0 || !TryGetCountry(kingdom.getID(), out var country)) return;
        int dynasty = country.Current()?.index ?? -1;
        if (dynasty <= 0) return;
        War war = World.world?.wars?.getWar(kingdom, victimKingdom, false);
        if (war?.data == null || war.hasEnded() || !war.isInWarWith(kingdom, victimKingdom)) return;
        var fact = new PeerageKill29 { actorId = killer.getID(), victimId = victim.getID(), kingdomId = kingdom.getID(),
            victimKingdomId = victimKingdom.getID(), warId = war.data.id, dynastyIndex = dynasty,
            year = Date.getCurrentYear(), grade = grade, place = victim.current_tile?.zone?.city?.name ?? string.Empty };
        bool recorded = RecordPeerageKill29(fact);
        AuditPeerageTrial29(recorded ? "peerage29-kill" : "peerage29-kill-rejected", fact);
    }

    private static void ObservePeerageKillTrials29(Kingdom kingdom, int dynasty, int year)
    {
        var best = new Dictionary<long, PeerageKill29>();
        foreach (PeerageKill29 fact in PeerageKills29(kingdom.getID(), dynasty))
        {
            if (IsPeerageMeritUsed29(fact.MeritKey)) continue;
            if (!best.TryGetValue(fact.actorId, out var other) || fact.grade > other.grade
                || fact.grade == other.grade && fact.victimId < other.victimId) best[fact.actorId] = fact;
        }
        foreach (PeerageKill29 fact in best.Values)
        {
            Actor actor = World.world?.units?.get(fact.actorId);
            if (!EligiblePeerageActor29(actor, kingdom)) continue;
            PeerageEvent29 prior = CurrentPeerage29(fact.actorId);
            if (prior != null && (!LineageRules.PEERAGE_PROMOTION_ENABLED || prior.grade >= fact.grade
                || prior.year >= fact.year || prior.kingdomId != kingdom.getID() || prior.dynastyIndex != dynasty)) continue;
            AuditPeerageTrial29("peerage29-kill-grant-trial", new { fact.actorId, fact.victimId, fact.kingdomId,
                year, fact.grade, age = actor.getAge(), previousGrade = prior?.grade ?? 0 });
            if (!LineageRules.PEERAGE_KILL_GRANTS_ENABLED) continue;
            var request = NewPeerageGrant29(kingdom, dynasty, fact.actorId, fact.grade, prior,
                prior == null ? PeerageKinds29.Grant : PeerageKinds29.Promote, "WarKill",
                fact.grade == PeerageRules29.Viscount ? "亲斩敌王" : "亲斩敌将", fact.MeritKey, fact.place);
            if (request != null) TryApplyPeerage29(request, out _);
        }
    }
}
