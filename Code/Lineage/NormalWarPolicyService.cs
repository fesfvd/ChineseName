using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class NormalWarPolicyService
{
    [ThreadStatic] internal static int AiAttemptDepth;
    [ThreadStatic] internal static Kingdom PolicyKingdom;
    [ThreadStatic] internal static Kingdom VanillaPeaceKingdom;
    [ThreadStatic] internal static Kingdom DefensiveAllianceApplicant;
    [ThreadStatic] private static Plot _declaringPlot;
    private static PlotAsset _boundAsset;
    private static PlotAsset _boundPeaceAsset;
    private static PlotAsset _boundAllianceAsset;
    internal static PlotAsset Asset => AssetManager.plots_library?.get("new_war");

    internal static float SelectionWeight(Actor actor)
    {
        if (!LineageRules.NORMAL_WAR_POLICY_ENABLED || actor?.kingdom == null) return 1f;
        if (actor.hasTrait(TraitIds.DELIBERATE) && SelectTarget(actor.kingdom, false, out var forces) != null)
            return forces.SelectionWeight;
        return NormalWarPolicyCore.Weight(NormalWarPolicyCore.Tier(actor.stats?["warfare"] ?? 0),
            actor.hasTrait(TraitIds.RISK_TAKING), actor.hasTrait(TraitIds.HEGEMON));
    }

    internal static void Bind()
    {
        BindDeclaration();
        BindPeace();
        BindAlliance();
    }

    private static void BindDeclaration()
    {
        PlotAsset asset = Asset;
        if (asset == null || ReferenceEquals(asset, _boundAsset)) return;
        // 原版注册了资产但未赋静态引用，其联盟同谋检查仍使用该引用。
        PlotsLibrary.new_war = asset;
        var possible = asset.check_is_possible;
        var start = asset.try_to_start_advanced;
        var continued = asset.check_should_continue;
        var action = asset.action;
        asset.check_is_possible = actor => LineageRules.NORMAL_WAR_POLICY_ENABLED && AiAttemptDepth > 0
            ? WithPolicy(actor.kingdom, () => possible(actor)) : possible(actor);
        asset.try_to_start_advanced = (actor, plotAsset, forced) =>
        {
            if (!LineageRules.NORMAL_WAR_POLICY_ENABLED || AiAttemptDepth == 0)
                return start(actor, plotAsset, forced);
            return WithPolicy(actor.kingdom, () =>
            {
                if (!plotAsset.checkIsPossible(actor, true)) return false;
                bool started = start(actor, plotAsset, forced);
                if (started && actor.plot?.data != null && actor.plot.isSameType(asset))
                    actor.plot.data.set(DataS.normal_ai_war_policy, true);
                return started;
            });
        };
        asset.check_should_continue = actor => !UsesPolicy(actor?.plot)
            ? continued(actor) : WithPolicy(actor.kingdom, () =>
                continued(actor) && TargetEligible(actor.kingdom, actor.plot.target_kingdom));
        asset.action = actor => !UsesPolicy(actor?.plot) ? action(actor) :
            WithPolicy(actor.kingdom, () => possible(actor) &&
                TargetEligible(actor.kingdom, actor.plot.target_kingdom) && Declare(actor, action));
        _boundAsset = asset;
    }

    private static bool Declare(Actor actor, PlotAction action)
    {
        Plot previous = _declaringPlot;
        _declaringPlot = actor.plot;
        try { return action(actor); }
        finally { _declaringPlot = previous; }
    }

    internal static void MarkDeclaredWar(Kingdom attacker, Kingdom defender, War war)
    {
        if (_declaringPlot == null || war?.data == null || war.getAsset() != WarTypeLibrary.normal ||
            _declaringPlot.getAuthor()?.kingdom != attacker || _declaringPlot.target_kingdom != defender) return;
        war.data.set(DataS.normal_ai_war_first_defender, defender.getID());
    }

    private static long OriginalTarget(War war)
    {
        if (war?.data == null || war.getAsset() != WarTypeLibrary.normal) return -1L;
        war.data.get(DataS.normal_ai_war_first_defender, out long target, -1L);
        return target;
    }

    internal static bool IsPolicyWar(War war) => OriginalTarget(war) >= 0;
    internal static bool IsModelPeaceWar(Kingdom kingdom, War war) =>
        IsNormalWar(war) && kingdom != null && war.isMainAttacker(kingdom) &&
        !ImperialSystem.IsOrthodoxWar(war) && !RestorationUnionSystem.IsFullPurpose(war);

    private static void BindAlliance()
    {
        PlotAsset asset = AssetManager.plots_library?.get("alliance_join");
        if (asset == null || ReferenceEquals(asset, _boundAllianceAsset)) return;
        var possible = asset.check_is_possible;
        var start = asset.try_to_start_advanced;
        var continued = asset.check_should_continue;
        var action = asset.action;
        asset.check_is_possible = actor => AiAttemptDepth > 0
            ? CheckAllianceJoin(actor, possible) : possible(actor);
        asset.try_to_start_advanced = (actor, plotAsset, forced) =>
        {
            bool started = start(actor, plotAsset, forced);
            if (started && AiAttemptDepth > 0 && LineageRules.NORMAL_WAR_POLICY_ENABLED &&
                actor.plot?.data != null && actor.plot.isSameType(asset))
                actor.plot.data.set(DataS.normal_ai_war_alliance_plot, true);
            return started;
        };
        asset.check_should_continue = actor => IsMarkedPlot(actor?.plot, DataS.normal_ai_war_alliance_plot)
            ? CheckAllianceJoin(actor, continued) : continued(actor);
        asset.action = actor => (!IsMarkedPlot(actor?.plot, DataS.normal_ai_war_alliance_plot) ||
            CheckAllianceJoin(actor, continued)) && action(actor);
        _boundAllianceAsset = asset;
    }

    private static bool CheckAllianceJoin(Actor actor, PlotCheckerDelegate original)
    {
        Kingdom kingdom = actor.kingdom;
        if (!LineageRules.NORMAL_WAR_POLICY_ENABLED || kingdom == null || kingdom.hasAlliance())
            return original(actor);
        bool defending = false;
        foreach (War war in kingdom.getWars(false))
        {
            if (!IsPolicyWar(war) || !war.isMainDefender(kingdom) ||
                ImperialSystem.IsOrthodoxWar(war) || RestorationUnionSystem.IsFullPurpose(war)) return original(actor);
            defending = true;
        }
        if (!defending) return original(actor);

        // 仅在入盟资格检查中放行。Alliance.join 必须仍能看见真实战争。
        Kingdom previous = DefensiveAllianceApplicant;
        DefensiveAllianceApplicant = kingdom;
        try { return original(actor); }
        finally { DefensiveAllianceApplicant = previous; }
    }

    private static void BindPeace()
    {
        PlotAsset asset = AssetManager.plots_library?.get("attacker_stop_war");
        if (asset == null || ReferenceEquals(asset, _boundPeaceAsset)) return;
        var start = asset.try_to_start_advanced;
        var continued = asset.check_should_continue;
        var action = asset.action;
        asset.try_to_start_advanced = (actor, plotAsset, forced) =>
        {
            if (!LineageRules.NORMAL_WAR_POLICY_ENABLED || AiAttemptDepth == 0)
                return start(actor, plotAsset, forced);

            Kingdom kingdom = actor.kingdom;
            foreach (War war in kingdom.getWars(false))
            {
                if (!CanSeekPeace(kingdom, war, "eval")) continue;
                foreach (Plot plot in World.world.plots)
                {
                    if (!plot.isActive() || !plot.isSameType(plotAsset) || plot.target_war != war ||
                        !IsMarkedPlot(plot, DataS.normal_ai_war_peace_plot) || plot.getAuthor()?.kingdom != kingdom)
                        continue;
                    actor.setPlot(plot);
                    return true;
                }
                Plot peace = World.world.plots.newPlot(actor, plotAsset, forced);
                peace.target_war = war;
                peace.data.set(DataS.normal_ai_war_peace_plot, true);
                return true;
            }

            Kingdom previous = VanillaPeaceKingdom;
            VanillaPeaceKingdom = kingdom;
            try { return start(actor, plotAsset, forced); }
            finally { VanillaPeaceKingdom = previous; }
        };
        asset.check_should_continue = actor => AllowsPeacePlot(actor, "continue") && continued(actor);
        asset.action = actor =>
        {
            if (!AllowsPeacePlot(actor, "action")) return false;
            War targetWar = actor?.plot?.target_war;
            bool result = action(actor);
            RecordPeaceActionOutcome(actor, targetWar, result);
            return result;
        };
        _boundPeaceAsset = asset;
    }

    private static bool AllowsPeacePlot(Actor actor, string phase)
    {
        if (!LineageRules.NORMAL_WAR_POLICY_ENABLED) return true;
        Plot plot = actor?.plot;
        if (plot?.target_war == null) return true;
        bool marked = IsMarkedPlot(plot, DataS.normal_ai_war_peace_plot);
        if (IsModelPeaceWar(actor?.kingdom, plot.target_war))
            return CanSeekPeace(actor.kingdom, plot.target_war, phase);
        return !marked || CanSeekPeace(actor.kingdom, plot.target_war, phase);
    }

    private static bool CanSeekPeace(Kingdom kingdom, War war, string phase)
    {
        long targetId = OriginalTarget(war);
        if (!IsNormalWar(war) || war.getAsset()?.can_end_with_plot != true || kingdom == null ||
            war.hasEnded() || !war.isMainAttacker(kingdom) ||
            ImperialSystem.IsOrthodoxWar(war) || RestorationUnionSystem.IsFullPurpose(war)) return false;

        war.data.get(DataS.normal_ai_war_target_conquered, out bool lastCityTaken, false);
        bool conquered = targetId >= 0 && lastCityTaken && war.data.died_defenders.Contains(targetId);
        int attackers = war.countAttackersWarriors(), defenders = war.countDefendersWarriors();
        WarLoyaltySystem.EnsurePeaceObservation(kingdom);
        WarLoyaltyWar facts = LineageLedger.ReadWarLoyaltyFacts(war.data.id);
        WarLoyaltySide own = facts?.sides.Find(side => side.kingdomId == kingdom.getID());
        long enemyLosses = 0;
        bool enemyUnknown = false;
        int attackerSides = 0;
        int defenderSides = 0;
        bool ownAttacker = own?.attacker ?? true;
        foreach (WarLoyaltySide side in facts?.sides ?? new List<WarLoyaltySide>())
        {
            if (side.attacker) attackerSides++;
            else defenderSides++;
            if (side.attacker != ownAttacker && side.kingdomId != kingdom.getID())
            {
                enemyLosses += side.losses.Count;
                enemyUnknown |= side.year < 0 || side.casualtyAttributionUnknown;
            }
        }
        bool hasCost = LineageLedger.TryReadPeaceCost(kingdom.getID(), out long roundLosses,
            out int peacePopulation, out bool burdenUnknown, out _);
        bool ownUnknown = own == null || own.year < 0 || own.casualtyAttributionUnknown;
        bool exchangeUnknown = ownUnknown || enemyUnknown || attackerSides != 1 || defenderSides == 0 ||
            war.data.list_attackers.Count != 1 || war.data.list_defenders.Exists(id =>
                facts?.sides.Exists(side => side.kingdomId == id && !side.attacker) != true);
        long? ownLosses = ownUnknown ? (long?)null : own.losses.Count;
        long? enemyExchangeLosses = exchangeUnknown ? (long?)null : enemyLosses;
        NormalWarPeaceReading reading = NormalWarPolicyCore.EvaluatePeace(conquered,
            attackers, defenders,
            ownLosses, enemyExchangeLosses,
            hasCost ? roundLosses : (long?)null, hasCost ? peacePopulation : (long?)null,
            exchangeUnknown,
            burdenUnknown);
        RecordPeaceEvaluation(phase, war, kingdom, attackers, defenders, ownLosses, enemyExchangeLosses,
            hasCost ? roundLosses : (long?)null, hasCost ? peacePopulation : (int?)null,
            burdenUnknown, reading);
        return reading.Decision == NormalWarPeaceDecision.SeekPeace;
    }

    private static void RecordPeaceEvaluation(string phase, War war, Kingdom kingdom,
        int attackers, int defenders, long? ownLosses, long? enemyLosses, long? roundLosses,
        int? population, bool burdenUnknown, NormalWarPeaceReading reading)
    {
        if (!RuntimeAuditBridge.CanObserve) return;
        var sample = RuntimeAuditBridge.Begin("normal_war_peace", new Dictionary<string, object>
        {
            ["kingdomId"] = kingdom?.getID(),
            ["warId"] = war?.data?.id,
            ["phase"] = phase,
            ["F"] = attackers,
            ["E"] = defenders,
            ["D"] = ownLosses,
            ["K"] = enemyLosses,
            ["roundLosses"] = roundLosses,
            ["population"] = population,
            ["exchangeKnown"] = ownLosses.HasValue && enemyLosses.HasValue,
            ["burdenKnown"] = roundLosses.HasValue && population.HasValue && !burdenUnknown
        }, "normal_ai_war_peace_evaluation");
        RuntimeAuditBridge.End(sample, new Dictionary<string, object>
        {
            ["decision"] = reading.Decision.ToString(),
            ["reason"] = reading.Reason,
            ["known"] = reading.Decision != NormalWarPeaceDecision.Unknown,
            ["R"] = reading.ForceRatio,
            ["T0"] = reading.BaseBudget,
            ["M"] = reading.ExchangeRatio.HasValue ? Math.Clamp(reading.ExchangeRatio.Value, 1m, 2m) : (decimal?)null,
            ["T"] = reading.MinBudget,
            ["TMax"] = reading.MaxBudget,
            ["B"] = reading.BurdenLower,
            ["BMax"] = reading.BurdenUpper,
            ["actionEnded"] = false
        });
    }

    private static void RecordPeaceActionOutcome(Actor actor, War war, bool result)
    {
        if (!RuntimeAuditBridge.CanObserve) return;
        var sample = RuntimeAuditBridge.Begin("normal_war_peace_action", new Dictionary<string, object>
        {
            ["kingdomId"] = actor?.kingdom?.getID(),
            ["warId"] = war?.data?.id,
            ["phase"] = "action_result"
        }, "normal_ai_war_peace_action");
        RuntimeAuditBridge.End(sample, new Dictionary<string, object>
        {
            ["actionResult"] = result,
            ["warEnded"] = war?.hasEnded() == true
        });
    }

    private static bool IsNormalWar(War war) => war?.data != null && war.getAsset() == WarTypeLibrary.normal;

    internal static void RecordCapture(Kingdom oldOwner, Kingdom newOwner)
    {
        foreach (War war in oldOwner.getWars(false))
        {
            long targetId = OriginalTarget(war);
            if (targetId < 0 || !war.isDefender(oldOwner) || !war.isAttacker(newOwner)) continue;
            war.data.set(DataS.normal_ai_war_last_capture_year, Date.getCurrentYear());
            if (oldOwner.getID() == targetId && !oldOwner.hasCities())
                war.data.set(DataS.normal_ai_war_target_conquered, true);
        }
    }

    private static bool UsesPolicy(Plot plot) => IsMarkedPlot(plot, DataS.normal_ai_war_policy);

    private static bool IsMarkedPlot(Plot plot, string key)
    {
        if (!LineageRules.NORMAL_WAR_POLICY_ENABLED || plot?.data == null) return false;
        plot.data.get(key, out bool enabled, false);
        return enabled;
    }

    private static bool WithPolicy(Kingdom kingdom, Func<bool> operation)
    {
        Kingdom previous = PolicyKingdom;
        PolicyKingdom = kingdom;
        try { return operation(); }
        finally { PolicyKingdom = previous; }
    }

    internal static bool CanConsider(Kingdom kingdom)
    {
        if (kingdom?.data == null || !kingdom.isCiv() || !kingdom.hasCities() || !kingdom.hasCapital()) return false;
        if (kingdom.data.timestamp_last_war != -1.0 &&
            Date.getYearsSince(kingdom.data.timestamp_last_war) <= SimGlobals.m.diplomacy_years_war_timeout)
            return false;
        if (kingdom.countTotalWarriors() <= SimGlobals.m.diplomacy_years_war_min_warriors) return false;
        return kingdom.countCities() >= 4 ||
            kingdom.getPopulationPeople() >= kingdom.getPopulationTotalPossible() * 0.6f;
    }

    internal static Kingdom SelectTarget(Kingdom kingdom) => SelectTarget(kingdom, true, out _);

    private static Kingdom SelectTarget(Kingdom kingdom, bool observe, out NormalWarPolicyReading selectedForces)
    {
        var sample = observe && RuntimeAuditBridge.CanObserve
            ? RuntimeAuditBridge.Begin("normal_war_target", new Dictionary<string, object>
            {
                ["kingdomId"] = kingdom.getID(),
                ["vanillaBlocksForExistingWar"] = World.world.wars.hasWars(kingdom)
            }, "normal_ai_war_target_evaluation")
            : null;
        var rejected = sample != null ? new Dictionary<string, int>() : null;
        Kingdom selected = null;
        selectedForces = default;
        var neighbours = LandNeighbours(kingdom);
        int peaceYears = OrdinaryPeaceYears(kingdom);
        bool selectedBorders = false;
        float selectedDistance = float.MaxValue;
        using var candidates = World.world.wars.getNeutralKingdoms(kingdom, false, false);
        foreach (Kingdom target in candidates)
        {
            bool borders = neighbours.Contains(target);
            string reason = TargetRejection(kingdom, target, peaceYears, borders, out NormalWarPolicyReading forces);
            if (reason != null)
            {
                if (rejected != null)
                {
                    rejected.TryGetValue(reason, out int count);
                    rejected[reason] = count + 1;
                }
                continue;
            }
            float distance = Kingdom.distanceBetweenKingdom(kingdom, target);
            if (selected != null && !NormalWarPolicyCore.PreferTarget(borders, forces.EnemyStrength, distance,
                selectedBorders, selectedForces.EnemyStrength, selectedDistance)) continue;
            selectedBorders = borders;
            selectedDistance = distance;
            selected = target;
            selectedForces = forces;
        }
        if (sample != null)
            RuntimeAuditBridge.End(sample, new Dictionary<string, object>
            {
                ["targetKingdomId"] = selected?.getID(),
                ["sharesLandBorder"] = selected != null && selectedBorders,
                ["rejected"] = rejected,
                ["militaryTier"] = selected == null ? (int?)null : selectedForces.Tier,
                ["selectionWeight"] = selected == null ? (float?)null : selectedForces.SelectionWeight,
                ["homeReserve"] = selected == null ? (int?)null : selectedForces.Reserve,
                ["committed"] = selected == null ? (int?)null : selectedForces.Committed,
                ["available"] = selected == null ? (int?)null : selectedForces.Available,
                ["required"] = selected == null ? (int?)null : selectedForces.Required
            });
        return selected;
    }

    private static HashSet<Kingdom> LandNeighbours(Kingdom kingdom)
    {
        var neighbours = new HashSet<Kingdom>();
        foreach (City city in kingdom.getCities())
        foreach (TileZone zone in city.zones)
        {
            if (zone.city != city || zone.tiles_with_ground == 0) continue;
            foreach (TileZone next in zone.neighbours)
            {
                Kingdom neighbour = next.city?.kingdom;
                if (neighbour == null || neighbour == kingdom || next.tiles_with_ground == 0 ||
                    neighbours.Contains(neighbour)) continue;
                foreach (WorldTile tile in zone.tiles)
                {
                    if (tile?.main_type?.ground != true) continue;
                    foreach (WorldTile adjacent in tile.neighbours)
                        if (adjacent.zone == next && adjacent.main_type.ground)
                        {
                            neighbours.Add(neighbour);
                            break;
                        }
                    if (neighbours.Contains(neighbour)) break;
                }
            }
        }
        return neighbours;
    }

    internal static bool TargetEligible(Kingdom kingdom, Kingdom target)
    {
        int peaceYears = OrdinaryPeaceYears(kingdom);
        bool borders = peaceYears >= NormalWarPolicyCore.LongPeaceYears && LandNeighbours(kingdom).Contains(target);
        return TargetRejection(kingdom, target, peaceYears, borders, out _) == null;
    }

    private static int OrdinaryPeaceYears(Kingdom kingdom)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || kingdom?.data == null ||
            !NormalWarPolicyCore.CanRelaxBorderWar(kingdom.king?.stats?["warfare"] ?? 0,
                kingdom.king?.hasTrait(TraitIds.RISK_TAKING) == true, kingdom.king?.hasTrait(TraitIds.HEGEMON) == true) ||
            World.world.wars.hasWars(kingdom)) return -1;

        long kingdomId = kingdom.getID();
        if (!LineageLedger.TryGetCountry(kingdomId, out CountryRecord country) || country.firstSeenYear < 0)
            return -1;

        int year = Date.getCurrentYear();
        int lastWarYear = country.firstSeenYear;
        if (year - lastWarYear < NormalWarPolicyCore.LongPeaceYears) return -1;
        string normalWar = WarTypeLibrary.normal.id;
        foreach (WarRecord war in LineageLedger.Wars())
        {
            if (war == null || (!string.IsNullOrEmpty(war.warType) && war.warType != normalWar)) continue;
            WarParticipantRecord participant = war.ParticipantOf(kingdomId);
            if (participant == null && war.attackerKingdomId != kingdomId && war.defenderKingdomId != kingdomId &&
                !war.attackerIds.Contains(kingdomId) && !war.defenderIds.Contains(kingdomId)) continue;

            int endYear = participant != null && participant.endYear >= 0 ? participant.endYear : war.endYear;
            if (endYear < 0 || year - endYear < NormalWarPolicyCore.LongPeaceYears) return -1;
            lastWarYear = Math.Max(lastWarYear, endYear);
        }
        return year - lastWarYear;
    }

    private static string TargetRejection(Kingdom kingdom, Kingdom target, int peaceYears, bool borders,
        out NormalWarPolicyReading forces)
    {
        forces = default;
        if (!CanConsider(kingdom)) return "initiator_gate";
        if (target?.data == null || !target.isAlive() || !target.isCiv() ||
            !target.hasCities() || !target.hasCapital() || kingdom == target ||
            target.getAge() < SimGlobals.m.minimum_kingdom_age_for_attack) return "target_gate";
        if (World.world.wars.isInWarWith(kingdom, target)) return "already_hostile";
        if (Alliance.isSame(kingdom.getAlliance(), target.getAlliance())) return "same_alliance";
        if (!kingdom.capital.reachableFrom(target.capital)) return "unreachable";
        if (Date.getYearsSince(World.world.diplomacy.getRelation(kingdom, target).data.timestamp_last_war_ended) <
            SimGlobals.m.minimum_years_between_wars) return "truce";
        forces = ReadForces(kingdom, target, peaceYears, borders);
        return forces.Eligible ? null : "reserve_or_strength";
    }

    private static NormalWarPolicyReading ReadForces(Kingdom kingdom, Kingdom target, int peaceYears, bool borders)
    {
        var own = new HashSet<long>();
        var occupied = new HashSet<long>();
        Collect(kingdom, own, occupied);
        var currentEnemies = new HashSet<Kingdom>();
        foreach (War war in kingdom.getWars(false))
        {
            if (war.hasEnded()) continue;
            foreach (Kingdom other in war.getAttackers())
                if (war.isInWarWith(kingdom, other) && other != kingdom) currentEnemies.Add(other);
            foreach (Kingdom other in war.getDefenders())
                if (war.isInWarWith(kingdom, other) && other != kingdom) currentEnemies.Add(other);
        }
        var existing = new HashSet<long>();
        foreach (Kingdom enemy in currentEnemies) Collect(enemy, existing, null);
        var targets = new HashSet<Kingdom> { target };
        if (WarTypeLibrary.normal.alliance_join && target.getAlliance() is Alliance alliance)
            targets.UnionWith(alliance.kingdoms_hashset);
        targets.ExceptWith(currentEnemies);
        targets.Remove(kingdom);
        var newEnemies = new HashSet<long>();
        foreach (Kingdom enemy in targets) Collect(enemy, newEnemies, null);
        newEnemies.ExceptWith(existing);
        Actor ruler = kingdom.king;
        return NormalWarPolicyCore.Evaluate(own.Count, Math.Max(occupied.Count, existing.Count),
            newEnemies.Count, 0, ruler?.stats?["warfare"] ?? 0, peaceYears, borders,
            ruler?.hasTrait(TraitIds.RISK_TAKING) == true, ruler?.hasTrait(TraitIds.HEGEMON) == true,
            ruler?.hasTrait(TraitIds.DELIBERATE) == true);
    }

    private static void Collect(Kingdom kingdom, HashSet<long> soldiers, HashSet<long> occupied)
    {
        if (kingdom?.data == null || !kingdom.isAlive()) return;
        var armies = new HashSet<long>();
        foreach (City city in kingdom.getCities())
        {
            Army army = city.getArmy();
            if (army?.data == null || !army.isAlive() || army.getCity() != city ||
                city.kingdom != kingdom || !armies.Add(army.getID())) continue;
            bool busy = city.hasAttackZoneOrder() || city.isInDanger();
            var members = new List<long>();
            foreach (Actor actor in army.units)
            {
                if (actor?.data == null || !actor.isAlive() || !actor.hasHealth() || actor.isRekt() ||
                    !actor.isWarrior() || actor.army != army || actor.kingdom != kingdom) continue;
                members.Add(actor.getID());
                busy |= actor.isFighting();
            }
            soldiers.UnionWith(members);
            if (busy) occupied?.UnionWith(members);
        }
    }
}
