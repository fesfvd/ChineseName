using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>宪法 5.10 的原版阴谋资产及结算接缝。</summary>
internal static class UsurpationPlots
{
    internal const string AssetId = "cn_active_usurpation";
    internal static bool IsOurs(Plot plot) => plot?.data?.plot_type_id == AssetId;

    internal static void EnsureAsset()
    {
        PlotsLibrary library = AssetManager.plots_library;
        if (library == null) return;
        PlotAsset asset = library.get(AssetId);
        if (asset == null)
        {
            asset = new PlotAsset
            {
                id = AssetId,
                group_id = "diplomacy",
                path_icon = "plots/icons/plot_rebellion",
                is_basic_plot = true,
                requires_diplomacy = true,
                requires_rebellion = true,
                money_cost = 0,
                min_intelligence = 0,
                min_diplomacy = 0,
                min_warfare = 0,
                min_stewardship = 0,
                pot_rate = LineageRules.USURPATION_PLOT_WEIGHT
            };
            BindCallbacks(asset);
            library.add(asset);
        }
        if (!library.basic_plots.Contains(asset)) library.basic_plots.Add(asset);
    }

    internal static void FinishRecorded(Plot plot, Actor actor, CoupAttempt attempt)
    {
        if (!IsOurs(plot) || !plot.isActive() || attempt?.state != CoupStates.Recorded) return;
        // 原版没有失败状态；失败用取消状态清理，胜负以案件账本为准。
        plot.finishPlot(attempt.won ? PlotState.Finished : PlotState.Cancelled, attempt.won ? actor : null);
    }

    private static void BindCallbacks(PlotAsset asset)
    {
        if (asset == null || asset.id != AssetId) throw new ArgumentException("非本路谋位资产", nameof(asset));
        asset.can_be_done_by_king = false;
        asset.can_be_done_by_leader = false;
        asset.can_be_done_by_clan_member = true;
        asset.check_is_possible = UsurpationSystem.CanAttempt;
        asset.check_can_be_forced = UsurpationSystem.CanAttempt;
        asset.try_to_start_advanced = TryStart;
        asset.check_should_continue = Continue;
        asset.action = actor => Resolve(actor.plot,actor);
        asset.check_target_actor = asset.check_target_kingdom = true;
    }

    internal static void ShapeAttempt(Actor actor, IList<PlotAsset> pool)
    {
        PlotAsset coup = AssetManager.plots_library.get(AssetId);
        if (coup != null && !pool.Contains(coup)) coup = null;
        PlotAsset rebellion = PlotsLibrary.rebellion;
        double rebellionMultiplier = rebellion != null && pool.Contains(rebellion)
            ? UsurpationCore.TraitBonuses(actor.hasTrait).RebellionMultiplier : 1;
        PlotAsset foreignWar = NormalWarPolicyService.Asset;
        bool hasWar = foreignWar != null && pool.Contains(foreignWar);
        double warMultiplier = hasWar ? NormalWarPolicyService.SelectionWeight(actor) : 1;
        PlotAsset contest = actor.kingdom?.king == actor ? AssetManager.plots_library.get(ImperialContestPlots.AssetId) : null;
        if (contest != null && !pool.Contains(contest)) contest = null;
        if (contest != null && !hasWar && !ImperialContestPlots.WillConsider(actor))
        {
            pool.Remove(contest);
            contest = null;
        }
        if (coup == null && rebellionMultiplier == 1 && warMultiplier == 1 && contest == null) return;
        double contestWeight = contest == null ? 0 : hasWar ? warMultiplier : NormalWarPolicyCore.Weight(
            NormalWarPolicyCore.Tier(actor.warfare), actor.hasTrait(TraitIds.RISK_TAKING), actor.hasTrait(TraitIds.HEGEMON));
        UsurpationCore.ShapeAttempt(pool, coup, coup?.pot_rate ?? 0, LineageRules.USURPATION_RESERVE_WEIGHT,
            coup != null ? UsurpationSystem.IntentMultiplier(actor) : 0,
            () => UnityEngine.Random.Range(1, int.MaxValue) / (double)int.MaxValue,
            rebellion, rebellionMultiplier, foreignWar, warMultiplier, contest, contestWeight);
    }

    internal static bool TryStart(Actor actor, PlotAsset asset, bool forced)
    {
        // 也覆盖手动入口；PlotManager.tryStartPlot本身不复查checkIsPossible。
        if (actor?.data == null || actor.kingdom == null || actor.hasPlot() ||
            asset == null || asset.id != AssetId || !asset.checkIsPossible(actor, true)) return false;
        Kingdom kingdom = actor.kingdom;
        if (!LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord reign)) return false;
        var proposed = new CoupAttempt { kingdomId = kingdom.getID(), dynastyIndex = reign.dynastyIndex,
            targetReignId = reign.reignId, instigatorId = actor.getID(), targetActorId = reign.toId,
            startedYear = Date.getCurrentYear(), oldName = kingdom.name, oldRealm = reign.realm };
        if (!LineageLedger.TryStartCoup(proposed, out CoupAttempt attempt)) return false;
        try
        {
            Plot plot = World.world.plots.newPlot(actor, asset, forced);
            attempt.plotId = plot.getID();
            plot.target_actor = kingdom.king; plot.target_kingdom = kingdom;
            plot.data.id_target_actor = reign.toId; plot.data.id_target_kingdom = kingdom.getID();
            LineageLedger.MarkCoupStateDirty();
            return true;
        }
        catch
        {
            UsurpationSystem.CancelPreparing(attempt, "原版起案未完成");
            throw;
        }
    }

    internal static bool TryAttempt(Plot plot, out CoupAttempt attempt)
    {
        attempt = null;
        return IsOurs(plot) && LineageLedger.TryGetCoupCountryState(plot.data.id_target_kingdom, out CoupCountryState state)
            && LineageLedger.TryGetCoupAttempt(state.activeAttemptId, out attempt) && attempt.plotId == plot.getID();
    }

    internal static bool Continue(Actor actor)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return true; // 等待就绪，不制造取消或处置。
        Plot plot = actor?.plot;
        if (!TryAttempt(plot, out CoupAttempt attempt))
        {
            if (IsOurs(plot)) plot.finishPlot(PlotState.Cancelled, actor);
            return false;
        }
        if (attempt.state != CoupStates.Preparing) return !CoupStates.Terminal(attempt.state);
        if (UsurpationSystem.ValidatePreparing(attempt, out _, out _)) return true;
        UsurpationSystem.CancelPreparing(attempt, "准备中目标/主谋资格失效");
        plot.finishPlot(PlotState.Cancelled, actor);
        return false;
    }

    /// <summary>公开结算在原版Finished之前；未完成事务留在同一plot/attempt恢复。</summary>
    internal static bool Resolve(Plot plot, Actor actor)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || !TryAttempt(plot, out CoupAttempt attempt)) return false;
        Kingdom kingdom = World.world.kingdoms.get(attempt.kingdomId);
        if (attempt.state == CoupStates.Recorded) return true;
        if (attempt.state == CoupStates.Preparing)
        {
            if (!UsurpationSystem.ValidatePreparing(attempt, out kingdom, out actor, out string evidence))
            {
                UsurpationSystem.CancelPreparing(attempt, "公开前重验失败，取消不处死");
                plot.finishPlot(PlotState.Cancelled, actor);
                return false;
            }
            if (!LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord reign)) return false;
            if (!PatriarchalSystem.TryPreviewKing(kingdom, kingdom.king, out Actor heir))
                return Pending(attempt, "有效首顺位待证");
            bool cruelOrBloodthirsty = actor.hasTrait(TraitIds.VANILLA_CRUEL) || actor.hasTrait(TraitIds.VANILLA_BLOODLUST);
            bool benevolent = actor.hasTrait(TraitIds.MERCIFUL);
            if (!UsurpationCore.TryKillPredecessorPercent(cruelOrBloodthirsty,benevolent,out double killPercent))
                return Pending(attempt,"宽仁与残酷/嗜血冲突：未公开、不掷骰");
            attempt.plotClans = LineageLedger.CapturePlotClans(actor, plot.units);
            attempt.royalKinProven = true;
            attempt.royalKinEvidence = evidence + ";firstHeir=" + heir.getID() +
                ";bypassed=" + (heir != actor);
            attempt.newName = kingdom.name;
            attempt.newRealm = RealmName.Derive(kingdom.name);
            attempt.houseSurname = KinUtils.GetSurname(actor);
            Actor ruler = kingdom.king;
            attempt.actualRegent = UsurpationSystem.ActualRegent(actor, kingdom, reign);
            attempt.candidateTotal = UsurpationSystem.Total(actor); attempt.rulerTotal = UsurpationSystem.Total(ruler);
            attempt.candidateWar = actor.warfare; attempt.rulerWar = ruler.warfare;
            (double successPercent, CapitalGuardModifier guard) = UsurpationSystem.ReadSuccess(actor, kingdom, reign);
            attempt.successPercent = successPercent;
            attempt.capitalGuardStatus = guard.Status;
            attempt.capitalGuardOfficerId = guard.OfficerId;
            attempt.capitalGuardPoints = guard.Points;
            attempt.successRoll = UnityEngine.Random.value * 100d;
            attempt.won = attempt.successRoll < attempt.successPercent;
            attempt.killPercent = killPercent;
            attempt.killRoll = attempt.won ? UnityEngine.Random.value * 100d : -1;
            attempt.killPredecessor = attempt.won && attempt.killRoll < killPercent;
            attempt.resolvedYear = Date.getCurrentYear();
            attempt.state = CoupStates.ResolutionDecided;
            LineageLedger.MarkCoupStateDirty();
        }
        return ResolveDecided(attempt);
    }

    private static bool ResolveDecided(CoupAttempt attempt)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || World.world?.kingdoms == null) return false;
        return SuccessionEffects.ApplyActiveCoup(World.world.kingdoms.get(attempt.kingdomId),attempt);
    }

    private static bool Pending(CoupAttempt attempt,string reason)
    {
        if (attempt.diagnostic != reason) { attempt.diagnostic = reason; LineageLedger.MarkCoupStateDirty(); }
        return false;
    }

}
