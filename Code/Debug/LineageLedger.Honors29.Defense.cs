using System;
using System.Collections.Generic;
using Chinese_Name.constants;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    private static readonly bool DefenseMerit29Enabled = true;
    private const float RealSiegeTicks29 = 5f;
    private const double HoldPoints29 = 12, ReliefPoints29 = 16, SuppressionPoints29 = 15, RecoveryPoints29 = 8;

    private sealed class DefenseParticipation29
    {
        public readonly HashSet<long> victims = new HashSet<long>();
        public readonly Dictionary<long, (DefenseMerit29 fact, int actions)> contributions =
            new Dictionary<long, (DefenseMerit29, int)>();
        public float peakTicks;
    }

    internal static void RecordDefenseKill29(Actor killer, Actor victim, Kingdom victimKingdom)
    {
        if (!DefenseMerit29Enabled || !WorldReady || ReadOnly || killer?.data == null || victim?.data == null
            || killer.kingdom?.data == null || victimKingdom?.data == null || !victim.isWarrior()) return;
        City city = killer.current_tile?.zone?.city;
        if (city?.data == null || city.kingdom?.data == null || victim.current_tile?.zone?.city != city
            || !_activeSieges.TryGetValue(city.getID(), out ActiveSiegeEpisode episode) || episode.failed
            || !episode.hasObservedProgress || episode.attackerId != victimKingdom.getID()) return;
        Kingdom defender = city.kingdom;
        Kingdom beneficiary = killer.kingdom;
        bool isRelief = killer.army?.getCity() != city;
        Actor contributor;
        if (beneficiary == defender && city.leader == killer && defender.king != killer)
        {
            contributor = killer;
            isRelief = false;
        }
        else
        {
            contributor = killer.army?.getCaptain();
            if (contributor?.data == null || contributor.kingdom != beneficiary || contributor.current_tile?.zone?.city != city
                || !_activeGeneralshipByActor.TryGetValue(contributor.data.id, out var term)
                || term.kingdomId != beneficiary.getID() || term.endYear >= 0) return;
        }
        if (beneficiary != defender && (!beneficiary.isEnemy(victimKingdom) || beneficiary.isEnemy(defender))) return;
        long kingdom = beneficiary.getID();
        int dynasty = _countries.TryGetValue(kingdom, out CountryRecord country) ? country.Current()?.index ?? -1 : -1;
        if (dynasty <= 0) return;
        List<long> wars = ActiveWarIdsBetween(beneficiary.getID(), victimKingdom.getID());
        if (wars.Count != 1) return;
        long actorId = contributor.data.id;
        if (!episode.defense29.victims.Add(victim.data.id)) return;
        if (!episode.defense29.contributions.TryGetValue(actorId, out var entry))
        {
            entry.fact = new DefenseMerit29
            {
                actorId = actorId, actorName = SafeActorName(contributor), kingdomId = kingdom, dynastyIndex = dynasty,
                cityId = city.getID(), cityName = city.name ?? string.Empty, warId = wars[0],
                kind = isRelief ? DefenseMeritKind29.Relief : DefenseMeritKind29.Defense
            };
        }
        if (entry.fact.warId != wars[0] || entry.fact.kingdomId != kingdom || entry.fact.dynastyIndex != dynasty) return;
        episode.defense29.contributions[actorId] = (entry.fact, entry.actions + 1);
    }

    private static void SettleRepelledSiege29(City city, ActiveSiegeEpisode episode, bool progressExhausted)
    {
        if (!DefenseMerit29Enabled || !episode.hasObservedProgress) return;
        if (!progressExhausted || episode.failed || episode.defenderKingdomId != city.kingdom?.data?.id)
        { NoteDefenseObservation29(city.getID(), "cancelled"); return; }
        if (episode.defense29.peakTicks < RealSiegeTicks29)
        { NoteDefenseObservation29(city.getID(), "brief_pressure"); return; }
        if (episode.tickPresence.Count != 0)
        { NoteDefenseObservation29(city.getID(), "remaining_hostile_pressure"); return; }
        List<long> wars = ActiveWarIdsBetween(episode.defenderKingdomId, episode.attackerId);
        if (wars.Count != 1)
        { NoteDefenseObservation29(city.getID(), "no_unique_active_war"); return; }
        if (episode.defense29.contributions.Count == 0)
        { NoteDefenseObservation29(city.getID(), "contribution_unknown"); return; }

        int actions = 0;
        bool relief = false;
        var eligible = new List<(DefenseMerit29 fact, int actions)>();
        foreach (var contribution in episode.defense29.contributions.Values)
        {
            if (contribution.fact.warId != wars[0]) continue;
            actions += contribution.actions;
            relief |= contribution.fact.kind == DefenseMeritKind29.Relief;
            eligible.Add(contribution);
        }
        if (actions == 0)
        { NoteDefenseObservation29(city.getID(), "contribution_war_unknown"); return; }
        string key = FormattableString.Invariant($"hold/{episode.defenderKingdomId}/{episode.cityId}/{wars[0]}");
        if (_defenseBattleKeys29.Contains(key))
        { NoteDefenseObservation29(city.getID(), "already_settled"); return; }
        double total = relief ? ReliefPoints29 : HoldPoints29;
        int year = Date.getCurrentYear();
        eligible.Sort((a, b) => a.fact.actorId.CompareTo(b.fact.actorId));
        var facts = new List<DefenseMerit29>(eligible.Count);
        foreach (var contribution in eligible)
        {
            DefenseMerit29 fact = contribution.fact;
            fact.battleKey = key;
            fact.year = year;
            fact.points = total * contribution.actions / actions;
            facts.Add(fact);
        }
        PublishDefenseMerits29(key, facts);
    }

    private static void CreditRecovery29(City city, SiegeCreditRecord siege)
    {
        if (!DefenseMerit29Enabled) return;
        city.data.get(DataS.city_founder_kingdom_id, out long founder, -1);
        int dynasty = _countries.TryGetValue(siege.winnerKingdomId, out var recipient) ? recipient.Current()?.index ?? -1 : -1;
        (long lawfulOrigin, _) = HonorOrigin29(siege.winnerKingdomId, dynasty);
        bool recentLoss = RecentCityLosses.ContainsKey((siege.cityId, siege.winnerKingdomId))
            || RecentCityLosses.ContainsKey((siege.cityId, lawfulOrigin));
        // 国史转属钩子可能已消费失城索引，此时读取它在本次转属上冻结的收复证据。
        bool recordedRecovery = LatestCityTransfers.TryGetValue(siege.cityId, out CountryEvent transfer)
            && transfer.year == siege.year && transfer.cityTransferKind == CityTransferKind.Capture
            && transfer.recoveredByKingdomId == siege.winnerKingdomId && transfer.kind == CountryEventKind.CityTaken;
        if (!recentLoss && !recordedRecovery && founder != siege.winnerKingdomId && founder != lawfulOrigin)
        { NoteDefenseObservation29(siege.cityId, "recovery_origin_unknown"); return; }
        if (siege.warIds.Count != 1)
        { NoteDefenseObservation29(siege.cityId, "recovery_war_unknown"); return; }
        long warId = siege.warIds[0];
        string key = FormattableString.Invariant($"recovery/{siege.winnerKingdomId}/{siege.cityId}/{warId}");
        List<DefenseMerit29> facts = CaptureContributions29(siege, warId, DefenseMeritKind29.Recovery,
            siege.winnerKingdomId, siege.year, key, RecoveryPoints29);
        PublishDefenseMerits29(key, facts);
    }

    private static void ObserveSuppressionMerit29(int year)
    {
        if (!DefenseMerit29Enabled) return;
        foreach (WarRecord war in _wars)
        {
            if (war == null || !war.ended || war.endYear < 0 || war.warType != "rebellion") continue;
            long court = war.winner == WAR_WINNER_ATTACKERS ? war.attackerKingdomId
                : war.winner == WAR_WINNER_DEFENDERS ? war.defenderKingdomId : -1;
            long rebel = court == war.attackerKingdomId ? war.defenderKingdomId : war.attackerKingdomId;
            if (court < 0 || !_countries.TryGetValue(rebel, out var country) || country.origin != CountryOrigins.RebellionFounded
                || country.originKingdomId != court || country.Current()?.endedYear is not int defeatedYear
                || country.Current().endKind != CountryEndKind.Removed || defeatedYear < 0 || defeatedYear < war.startYear)
            {
                if (InAnnualHonorWindow29(war.endYear, year)) NoteDefenseObservation29(-1, "suppression_outcome_unknown");
                continue;
            }
            // 年界可以落在胜负和国除之间。两项齐备时再判断本次归功。
            int outcomeYear = Math.Max(war.endYear, defeatedYear);
            if (!InAnnualHonorWindow29(outcomeYear, year)) continue;
            string key = FormattableString.Invariant($"suppression/{war.id}");
            if (_defenseBattleKeys29.Contains(key)) continue;

            var byActor = new Dictionary<long, DefenseMerit29>();
            double creditedPoints = 0;
            foreach (SiegeCreditRecord siege in _siegeCredits)
            {
                if (!siege.observedForSuppression29 || siege.winnerKingdomId != court || siege.defenderKingdomId != rebel
                    || siege.warIds.Count != 1 || siege.warIds[0] != war.id) continue;
                foreach (DefenseMerit29 item in CaptureContributions29(siege, war.id, DefenseMeritKind29.Suppression,
                    court, outcomeYear, key, SuppressionPoints29))
                {
                    creditedPoints += item.points;
                    if (byActor.TryGetValue(item.actorId, out DefenseMerit29 previous)) previous.points += item.points;
                    else byActor.Add(item.actorId, item);
                }
            }
            if (byActor.Count == 0)
            { NoteDefenseObservation29(-1, "suppression_contribution_unknown"); continue; }
            var facts = new List<DefenseMerit29>(byActor.Values);
            double share = Math.Min(1, SuppressionPoints29 / creditedPoints);
            foreach (DefenseMerit29 item in facts) item.points *= share;
            PublishDefenseMerits29(key, facts);
        }
    }

    private static List<DefenseMerit29> CaptureContributions29(SiegeCreditRecord siege, long warId, DefenseMeritKind29 kind,
        long kingdom, int year, string key, double pool)
    {
        var byActor = new Dictionary<long, DefenseMerit29>();
        foreach (SiegeTermShare contribution in siege.contributions)
        {
            if (contribution.kingdomId != kingdom || contribution.share <= 0) continue;
            if (byActor.TryGetValue(contribution.actorId, out DefenseMerit29 existing))
                existing.points += pool * contribution.share;
            else byActor.Add(contribution.actorId, new DefenseMerit29
            {
                actorId = contribution.actorId, actorName = contribution.actorName, kingdomId = kingdom,
                dynastyIndex = contribution.dynastyIndex, warId = warId, cityId = siege.cityId, cityName = siege.cityName,
                year = year, kind = kind, battleKey = key, points = pool * contribution.share
            });
        }
        return new List<DefenseMerit29>(byActor.Values);
    }

    private static void PublishDefenseMerits29(string key, List<DefenseMerit29> facts)
    {
        if (facts.Count == 0 || !_defenseBattleKeys29.Add(key)) return;
        foreach (DefenseMerit29 item in facts) AppendDefenseMerit29(item);
        _historyRevision++;
        RequestChronicleFlush();
        NoteDefenseObservation29(facts[0].cityId, "credited", facts);
    }

    private static void NoteDefenseObservation29(long cityId, string result, List<DefenseMerit29> facts = null)
    {
#if !CN_SHARE && !LEDGER_SIM
        if (Chinese_Name.diagnostics.RuntimeAuditBridge.ObserveEstates)
            Chinese_Name.diagnostics.RuntimeAuditBridge.QueueEstate("honor29-battle", new { cityId, result, facts });
#endif
    }
}
