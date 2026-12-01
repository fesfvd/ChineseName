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
        asset.can_be_done_by_leader = asset.can_be_done_by_clan_member = true;
        asset.check_is_possible = UsurpationSystem.CanAttempt;
        asset.check_can_be_forced = UsurpationSystem.CanAttempt;
        asset.try_to_start_advanced = TryStart;
        asset.check_should_continue = Continue;
        asset.action = actor => Resolve(actor.plot,actor);
        asset.check_target_actor = asset.check_target_kingdom = true;
    }

    internal static void ShapeAttempt(Actor actor, IList<PlotAsset> pool)
    {
        PlotAsset asset = AssetManager.plots_library.get(AssetId);
        if (asset == null || !pool.Contains(asset)) return;
        UsurpationCore.ShapeAttempt(pool, asset, asset.pot_rate, LineageRules.USURPATION_RESERVE_WEIGHT,
            UsurpationSystem.IntentMultiplier(actor),
            () => UnityEngine.Random.Range(1, int.MaxValue) / (double)int.MaxValue);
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
            if (!UsurpationSystem.ValidatePreparing(attempt, out kingdom, out actor))
            {
                UsurpationSystem.CancelPreparing(attempt, "公开前重验失败，取消不处死");
                plot.finishPlot(PlotState.Cancelled, actor);
                return false;
            }
            if (!LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord reign) ||
                !LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country)) return false;
            DynastyRecord dynasty = country.Current();
            if (!PatriarchalContextResolver.TryResolveExisting(actor, out LineageContext context)) return Pending(attempt,"主谋法理宗属待证");
            var repository = new GenealogyRepository(LineageLedger.Graph);
            GenealogyProof proof = repository.Prove(dynasty.founderId,actor.getID(),context.Descent);
            if (proof.Kind == RelationKind.Unknown) return Pending(attempt,"本朝宗属待证");
            bool cruelOrBloodthirsty = actor.hasTrait(TraitIds.VANILLA_CRUEL) || actor.hasTrait(TraitIds.VANILLA_BLOODLUST);
            bool benevolent = actor.hasTrait(TraitIds.MERCIFUL);
            if (!UsurpationCore.TryKillPredecessorPercent(cruelOrBloodthirsty,benevolent,out double killPercent))
                return Pending(attempt,"宽仁与残酷/嗜血冲突：未公开、不掷骰");
            bool royal = LineageLedger.IsRestorationRoyal(dynasty.founderId,actor.getID());
            string newName = royal ? kingdom.name : RealmNamer.GenerateName(kingdom,
                name => LineageLedger.IsCoupRealmNameAvailable(country, kingdom.name, name));
            if (string.IsNullOrWhiteSpace(newName)) return Pending(attempt,"新国号未生成，不公开掷骰");
            attempt.royalKinProven = royal;
            attempt.royalKinEvidence = "founder=" + dynasty.founderId + ";kind=" + proof.Kind;
            attempt.newName = newName; attempt.newRealm = RealmName.Derive(newName);
            attempt.houseSurname = KinUtils.GetSurname(actor);
            Actor ruler = kingdom.king;
            attempt.actualRegent = UsurpationSystem.ActualRegent(actor, kingdom, reign);
            UsurpationSystem.ReadMilitaryContext(actor, kingdom, out attempt.hasTerritory,
                out attempt.cityTroops, out attempt.capitalTroops);
            attempt.candidateTotal = UsurpationSystem.Total(actor); attempt.rulerTotal = UsurpationSystem.Total(ruler);
            attempt.candidateWar = actor.warfare; attempt.rulerWar = ruler.warfare;
            attempt.successPercent = UsurpationCore.SuccessPercent(attempt.candidateWar,attempt.rulerWar,
                attempt.actualRegent,attempt.hasTerritory,attempt.cityTroops,attempt.capitalTroops);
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
