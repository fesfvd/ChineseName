using System;
using System.Collections.Generic;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static partial class NormalWarPolicyService
{
    static partial void RecordPeaceEvaluation(string phase, War war, Kingdom kingdom,
        int attackers, int defenders, long? ownLosses, long? enemyLosses, long? roundLosses,
        int? population, bool burdenUnknown, NormalWarPeaceReading reading)
    {
        if (!RuntimeAuditBridge.CanObserve) return;
        var sample = RuntimeAuditBridge.Begin("normal_war_peace", new Dictionary<string, object>
        {
            ["kingdomId"] = kingdom?.getID(), ["warId"] = war?.data?.id, ["phase"] = phase,
            ["F"] = attackers, ["E"] = defenders, ["D"] = ownLosses, ["K"] = enemyLosses,
            ["roundLosses"] = roundLosses, ["population"] = population,
            ["exchangeKnown"] = ownLosses.HasValue && enemyLosses.HasValue,
            ["burdenKnown"] = roundLosses.HasValue && population.HasValue && !burdenUnknown
        }, "normal_ai_war_peace_evaluation");
        if (sample == null) return;
        RuntimeAuditBridge.End(sample, new Dictionary<string, object>
        {
            ["decision"] = reading.Decision.ToString(), ["reason"] = reading.Reason,
            ["known"] = reading.Decision != NormalWarPeaceDecision.Unknown,
            ["R"] = reading.ForceRatio, ["T0"] = reading.BaseBudget,
            ["M"] = reading.ExchangeRatio.HasValue ? Math.Clamp(reading.ExchangeRatio.Value, 1m, 2m) : (decimal?)null,
            ["T"] = reading.MinBudget, ["TMax"] = reading.MaxBudget,
            ["B"] = reading.BurdenLower, ["BMax"] = reading.BurdenUpper, ["actionEnded"] = false
        });
    }

    static partial void RecordPeaceActionOutcome(Actor actor, War war, bool result)
    {
        if (!RuntimeAuditBridge.CanObserve) return;
        var sample = RuntimeAuditBridge.Begin("normal_war_peace_action", new Dictionary<string, object>
        {
            ["kingdomId"] = actor?.kingdom?.getID(), ["warId"] = war?.data?.id, ["phase"] = "action_result"
        }, "normal_ai_war_peace_action");
        if (sample == null) return;
        RuntimeAuditBridge.End(sample, new Dictionary<string, object>
        {
            ["actionResult"] = result, ["warEnded"] = war?.hasEnded() == true
        });
    }

    static partial void BeginTargetObservation(Kingdom kingdom, bool observe, ref Action<string> reject,
        ref Action<Kingdom, bool, NormalWarPolicyReading> finish)
    {
        if (!observe || !RuntimeAuditBridge.CanObserve) return;
        var sample = RuntimeAuditBridge.Begin("normal_war_target", new Dictionary<string, object>
        {
            ["kingdomId"] = kingdom.getID(),
            ["vanillaBlocksForExistingWar"] = World.world.wars.hasWars(kingdom)
        }, "normal_ai_war_target_evaluation");
        if (sample == null) return;
        var rejected = new Dictionary<string, int>();
        reject = reason =>
        {
            rejected.TryGetValue(reason, out int count);
            rejected[reason] = count + 1;
        };
        finish = (selected, borders, forces) => RuntimeAuditBridge.End(sample, new Dictionary<string, object>
        {
            ["targetKingdomId"] = selected?.getID(), ["sharesLandBorder"] = selected != null && borders,
            ["rejected"] = rejected,
            ["militaryTier"] = selected == null ? (int?)null : forces.Tier,
            ["selectionWeight"] = selected == null ? (float?)null : forces.SelectionWeight,
            ["homeReserve"] = selected == null ? (int?)null : forces.Reserve,
            ["committed"] = selected == null ? (int?)null : forces.Committed,
            ["available"] = selected == null ? (int?)null : forces.Available,
            ["required"] = selected == null ? (int?)null : forces.Required
        });
    }
}
