using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal sealed class ArmyPersonnelView
{
    internal int firstObservedYear = -1;
    internal bool personnelHistoryComplete = false;
    internal readonly int[] veteranTiers = new int[4];
    internal int veteranUnknown;

    internal void AddVeteran(int tier, bool known)
    {
        if (known) veteranTiers[Math.Max(0, Math.Min(3, tier))]++;
        else veteranUnknown++;
    }
}

internal sealed class ArmyHistorySource
{
    internal ArmyRecord record;
    internal int currentYear = -1;
    internal ArmyPersonnelView personnel = new ArmyPersonnelView();
    internal readonly List<GeneralshipRecord> generalships = new List<GeneralshipRecord>();
    internal readonly List<WarRecord> wars = new List<WarRecord>();
    internal readonly List<SiegeCreditRecord> sieges = new List<SiegeCreditRecord>();
}

internal sealed class ArmyWarView
{
    internal long warId = -1L;
    internal long commanderId = -1L;
    internal string commanderName = string.Empty;
    internal string warName = string.Empty;
    internal string opponentName = string.Empty;
    internal int startYear = -1;
    internal int endYear = -1;
    internal int firstEngagementYear = -1;
    internal int lastEngagementYear = -1;
    internal bool ended;
    internal int outcome = -1;
    internal readonly List<SiegeCreditRecord> sieges = new List<SiegeCreditRecord>();
    internal readonly List<ArmyNotableKill> notableKills = new List<ArmyNotableKill>();
}

internal sealed class ArmyCommanderView
{
    internal long actorId = -1L;
    internal string actorName = string.Empty;
    internal double militaryScore;
    internal bool scoreKnown;
    internal int startYear = -1;
    internal int endYear = -1;
    internal bool activeTerm;
    internal int termCount;
    internal int warCount;
    internal int siegeCount;
    internal bool fallenInBattle;
    internal long kingdomId = -1L;
}

internal sealed class ArmyHistoryView
{
    internal long armyId = -1L;
    internal string armyName = string.Empty;
    internal int firstObservedYear = -1;
    internal int foundedYear = -1;
    internal bool personnelHistoryComplete;
    internal int serviceEntries;
    internal int rotations;
    internal int deaths;
    internal int warWins;
    internal int warLosses;
    internal int warPeaces;
    internal int warOngoing;
    internal int totalSieges;
    internal int totalKingsSlain;
    internal int totalCaptainsSlain;
    internal double totalMeritScore;
    internal bool anyMeritScoreKnown;
    internal bool allMeritScoresKnown;
    internal ArmyPersonnelView personnel = new ArmyPersonnelView();
    internal readonly List<ArmyAffiliationRecord> affiliations = new List<ArmyAffiliationRecord>();
    internal readonly List<ArmyWarView> wars = new List<ArmyWarView>();
    internal readonly List<ArmyCommanderView> commanders = new List<ArmyCommanderView>();
}

/// <summary>军志只读聚合：不回写账本，不复制战争结局，现役兵员只按调用方给出的当前军成员分桶。</summary>
internal static class ArmyHistoryReport
{
    internal static ArmyHistoryView Build(ArmyHistorySource source)
    {
        var view = new ArmyHistoryView();
        if (source == null || source.record == null) return view;
        ArmyRecord record = source.record;
        view.armyId = record.armyId;
        view.armyName = record.armyName ?? string.Empty;
        view.firstObservedYear = record.firstObservedYear;
        view.foundedYear = record.foundedYear;
        view.personnelHistoryComplete = record.historyKnown;
        view.serviceEntries = record.serviceEntries;
        view.rotations = record.rotations;
        view.deaths = record.deaths;
        view.personnel = source.personnel;
        if (record.affiliations != null) foreach (ArmyAffiliationRecord item in record.affiliations)
            if (item != null) view.affiliations.Add(item);

        var wars = new Dictionary<long, WarRecord>();
        foreach (WarRecord war in source.wars)
            if (war != null && war.id >= 0 && !wars.ContainsKey(war.id)) wars.Add(war.id, war);

        var observed = new HashSet<(long warId, long kingdomId)>();
        var battleRows = new Dictionary<(long warId, long kingdomId, long opponentId), ArmyWarView>();
        foreach (ArmyEngagementRecord engagement in record.engagements)
        {
            observed.Add((engagement.warId, engagement.kingdomId));
            wars.TryGetValue(engagement.warId, out WarRecord war);
            ArmyWarView row = WarView(war, engagement.warId, engagement.kingdomId);
            row.opponentName = engagement.opponentName;
            row.firstEngagementYear = engagement.firstYear;
            row.lastEngagementYear = engagement.lastYear;
            row.notableKills.AddRange(engagement.notableKills);
            battleRows.Add((engagement.warId, engagement.kingdomId, engagement.opponentId), row);
            view.wars.Add(row);
        }

        var termsById = new Dictionary<long, GeneralshipRecord>();
        foreach (GeneralshipRecord term in source.generalships)
            if (term != null && term.armyId == record.armyId && term.id >= 0)
                termsById.TryAdd(term.id, term);
        var commanderSiegeIds = new Dictionary<long, HashSet<long>>();
        foreach (SiegeCreditRecord siege in source.sieges)
        {
            foreach (SiegeTermShare share in siege.contributions)
            {
                if (share.share <= 0 || !termsById.TryGetValue(share.generalshipId, out GeneralshipRecord term) ||
                    share.kingdomId != term.kingdomId) continue;
                if (term.actorId >= 0)
                {
                    if (!commanderSiegeIds.TryGetValue(term.actorId, out HashSet<long> actorSieges))
                        commanderSiegeIds.Add(term.actorId, actorSieges = new HashSet<long>());
                    actorSieges.Add(siege.id);
                }
                WarRecord war = SiegeWar(siege, share.kingdomId, wars);
                if (war == null) continue;
                var key = (war.id, share.kingdomId, siege.defenderKingdomId);
                if (!battleRows.TryGetValue(key, out ArmyWarView row))
                {
                    row = WarView(war, war.id, share.kingdomId);
                    row.commanderId = term.actorId;
                    row.commanderName = term.actorName;
                    // The war's principal enemy may differ from the city defender.
                    long principalOpponent = war.attackerIds?.Contains(share.kingdomId) == true
                        ? war.defenderKingdomId : war.attackerKingdomId;
                    if (principalOpponent != siege.defenderKingdomId) row.opponentName = string.Empty;
                    battleRows.Add(key, row);
                    view.wars.Add(row);
                    observed.Add((war.id, share.kingdomId));
                }
                if (!row.sieges.Contains(siege)) row.sieges.Add(siege);
            }
        }

        var commanders = new Dictionary<long, MeritPersonFact>();
        var participationShown = new HashSet<(long warId, long kingdomId)>();
        var commanderCountries = new Dictionary<long, (int startYear, long kingdomId)>();
        foreach (GeneralshipRecord term in source.generalships)
        {
            if (term == null || term.armyId != record.armyId || term.actorId < 0) continue;
            if (term.kingdomId >= 0 && (!commanderCountries.TryGetValue(term.actorId, out var prior)
                || term.startYear > prior.startYear))
                commanderCountries[term.actorId] = (term.startYear, term.kingdomId);
            if (!commanders.TryGetValue(term.actorId, out MeritPersonFact aggregate))
            {
                aggregate = new MeritPersonFact
                {
                    actorId = term.actorId,
                    actorName = term.actorName ?? string.Empty,
                    militaryCurrentYear = source.currentYear,
                    militaryCoverage = MeritCoverage.Complete
                };
                commanders.Add(term.actorId, aggregate);
            }
            if (!term.statsKnown || term.meritRuleVersion < MeritHallRules.RuleVersion ||
                term.meritCollectionVersion < MeritCoverageCore.CollectionVersion)
                aggregate.militaryCoverage = MeritCoverage.Partial;
            var meritTerm = new MeritGeneralFact
            {
                id = term.id,
                startYear = term.startYear,
                endYear = term.endYear,
                endKind = term.endKind ?? string.Empty,
                statsKnown = term.statsKnown,
                meritRuleVersion = term.meritRuleVersion,
                kills = term.kills,
                totalKills = term.totalKills,
                kingsSlain = term.kingsSlain,
                captainsSlain = term.captainsSlain,
                leadersSlain = term.leadersSlain,
                strictWarriorKills = term.strictWarriorKills,
                strictCaptainsSlain = term.strictCaptainsSlain,
                fallenInBattle = term.endKind == GeneralshipEndKind.DiedInBattle
            };
            aggregate.generalships.Add(meritTerm);

            if (term.warIds == null) continue;
            foreach (long warId in term.warIds)
            {
                if (!wars.TryGetValue(warId, out WarRecord war)) continue;
                WarParticipantRecord participant = war.ParticipantOf(term.kingdomId);
                bool ended = war.ended || (participant != null && participant.settled);
                int outcome = Outcome(war, participant, term.kingdomId, out string opponent);
                int endYear = participant != null && participant.settled && participant.endYear >= 0
                    ? participant.endYear : war.endYear;
                meritTerm.wars.Add(new MeritWarFact
                {
                    warId = warId, warName = war.name ?? string.Empty, startYear = war.startYear,
                    endYear = endYear, ended = ended, won = outcome == LineageLedger.WAR_WON
                });
                if (observed.Contains((warId, term.kingdomId)) ||
                    !participationShown.Add((warId, term.kingdomId))) continue;
                view.wars.Add(new ArmyWarView
                {
                    warId = warId,
                    commanderId = term.actorId,
                    commanderName = term.actorName ?? string.Empty,
                    warName = war.name ?? string.Empty,
                    opponentName = opponent,
                    startYear = war.startYear,
                    endYear = endYear,
                    ended = ended,
                    outcome = outcome
                });
            }
        }

        MeritHallResult ranking = MeritHallCore.Evaluate(new List<MeritPersonFact>(commanders.Values),
            new List<MeritDecreeFact>(), MeritMode.LingyanGallery, LingyanContext.Historical);
        foreach (MeritCandidate item in ranking.candidates)
        {
            SummarizeTerms(item.generalships, out int earliestStart, out int latestEnd,
                out bool activeTerm, out int warCount, out bool fallenInBattle);
            int siegeCount = commanderSiegeIds.TryGetValue(item.actorId, out HashSet<long> actorSieges)
                ? actorSieges.Count : 0;
            bool scoreKnown = item.militaryCoverage == MeritCoverage.Complete;
            view.commanders.Add(new ArmyCommanderView
            {
                actorId = item.actorId,
                actorName = item.actorName,
                startYear = earliestStart,
                endYear = latestEnd,
                activeTerm = activeTerm,
                termCount = item.generalships == null ? 0 : item.generalships.Count,
                warCount = warCount,
                siegeCount = siegeCount,
                fallenInBattle = fallenInBattle,
                kingdomId = commanderCountries.TryGetValue(item.actorId, out var country) ? country.kingdomId : -1L,
                scoreKnown = scoreKnown,
                militaryScore = item.militaryScore
            });
            if (scoreKnown)
            {
                view.totalMeritScore += item.militaryScore;
                view.anyMeritScoreKnown = true;
            }
        }
        view.allMeritScoresKnown = view.commanders.Count > 0 && view.commanders.TrueForAll(c => c.scoreKnown);

        foreach (ArmyWarView war in view.wars)
        {
            if (!war.ended) view.warOngoing++;
            else if (war.outcome == LineageLedger.WAR_WON) view.warWins++;
            else if (war.outcome == LineageLedger.WAR_LOST) view.warLosses++;
            else if (war.outcome == LineageLedger.WAR_PEACE) view.warPeaces++;
            view.totalSieges += war.sieges.Count;
            foreach (ArmyNotableKill kill in war.notableKills)
            {
                if (kill.wasKing) view.totalKingsSlain++;
                else view.totalCaptainsSlain++;
            }
        }

        view.commanders.Sort(CompareCommander);
        view.wars.Sort(CompareWar);
        return view;
    }

    private static WarRecord SiegeWar(SiegeCreditRecord siege, long country, Dictionary<long, WarRecord> wars)
    {
        WarRecord match = null;
        foreach (long id in siege.warIds)
        {
            if (!wars.TryGetValue(id, out WarRecord war)) return null;
            long defender = siege.defenderKingdomId;
            bool opposite = (war.attackerIds?.Contains(country) == true && war.defenderIds?.Contains(defender) == true) ||
                (war.defenderIds?.Contains(country) == true && war.attackerIds?.Contains(defender) == true);
            if (!opposite) continue;
            if (match != null) return null;
            match = war;
        }
        return match;
    }

    private static ArmyWarView WarView(WarRecord war, long warId, long kingdomId)
    {
        var row = new ArmyWarView { warId = warId };
        if (war == null) return row;
        WarParticipantRecord participant = war.ParticipantOf(kingdomId);
        row.warName = war.name ?? string.Empty;
        row.startYear = war.startYear;
        row.endYear = participant?.settled == true && participant.endYear >= 0 ? participant.endYear : war.endYear;
        row.ended = war.ended || participant?.settled == true;
        row.outcome = Outcome(war, participant, kingdomId, out row.opponentName);
        return row;
    }

    private static int Outcome(WarRecord war, WarParticipantRecord participant, long kingdomId, out string opponent)
    {
        bool attacker = war.attackerIds != null && war.attackerIds.Contains(kingdomId);
        bool defender = war.defenderIds != null && war.defenderIds.Contains(kingdomId);
        opponent = attacker == defender ? string.Empty : (attacker ? war.defenderName : war.attackerName);
        if (participant != null) return participant.settled ? participant.outcome : -1;
        if (!war.ended || attacker == defender) return -1;
        if (war.winner == LineageLedger.WAR_WINNER_PEACE) return LineageLedger.WAR_PEACE;
        if (war.winner == LineageLedger.WAR_WINNER_ATTACKERS)
            return attacker ? LineageLedger.WAR_WON : LineageLedger.WAR_LOST;
        if (war.winner == LineageLedger.WAR_WINNER_DEFENDERS)
            return defender ? LineageLedger.WAR_WON : LineageLedger.WAR_LOST;
        return -1;
    }

    private static int CompareCommander(ArmyCommanderView left, ArmyCommanderView right)
    {
        if (left.scoreKnown != right.scoreKnown) return left.scoreKnown ? -1 : 1;
        int score = right.militaryScore.CompareTo(left.militaryScore);
        return score != 0 ? score : left.actorId.CompareTo(right.actorId);
    }

    private static int CompareWar(ArmyWarView left, ArmyWarView right)
    {
        int leftYear = left.lastEngagementYear >= 0 ? left.lastEngagementYear : left.startYear;
        int rightYear = right.lastEngagementYear >= 0 ? right.lastEngagementYear : right.startYear;
        int year = rightYear.CompareTo(leftYear);
        if (year != 0) return year;
        int id = left.warId.CompareTo(right.warId);
        return id != 0 ? id : left.commanderId.CompareTo(right.commanderId);
    }

    private static void SummarizeTerms(List<MeritGeneralFact> terms, out int earliestStart, out int latestEnd,
        out bool activeTerm, out int warCount, out bool fallenInBattle)
    {
        earliestStart = -1;
        latestEnd = -1;
        activeTerm = false;
        warCount = 0;
        fallenInBattle = false;
        if (terms == null) return;
        var seenWars = new HashSet<long>();
        foreach (MeritGeneralFact term in terms)
        {
            if (term == null) continue;
            if (term.startYear >= 0 && (earliestStart < 0 || term.startYear < earliestStart))
                earliestStart = term.startYear;
            if (term.endYear < 0) activeTerm = true;
            else if (term.endYear > latestEnd) latestEnd = term.endYear;
            if (term.fallenInBattle) fallenInBattle = true;
            if (term.wars == null) continue;
            foreach (MeritWarFact war in term.wars)
                if (war != null && war.warId >= 0) seenWars.Add(war.warId);
        }
        if (activeTerm) latestEnd = -1;
        warCount = seenWars.Count;
    }
}
