using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class ImperialContestPlots
{
    internal const string AssetId = "cn_imperial_contest";

    internal static void EnsureAsset()
    {
        var library = AssetManager.plots_library;
        if (library == null) return;
        var asset = library.get(AssetId);
        if (asset == null)
        {
            asset = new PlotAsset
            {
                id = AssetId, group_id = "diplomacy", path_icon = "plots/icons/plot_new_war",
                is_basic_plot = true, requires_diplomacy = true, can_be_done_by_king = true,
                check_target_kingdom = true, check_is_possible = actor => SelectTarget(actor) != null,
                check_can_be_forced = actor => false, try_to_start_advanced = Start,
                check_should_continue = Continue, action = Declare
            };
            library.add(asset);
        }
        if (!library.basic_plots.Contains(asset)) library.basic_plots.Add(asset);
    }

    internal static bool IsOurs(Plot plot) => plot?.data?.plot_type_id == AssetId;

    internal static bool WaitingForRanking() => !LineageLedger.WorldReady || LineageLedger.ReadOnly ||
        ImperialSystem.AnnualRanking?.Year != Date.getCurrentYear();

    private static Kingdom SelectTarget(Actor actor)
    {
        if (actor?.data == null || actor.kingdom?.king != actor || WaitingForRanking()) return null;
        var ranking = ImperialSystem.AnnualRanking;
        long id = ImperialContenderCore.Target(ranking, actor.kingdom.getID(), ranking.Year);
        if (id < 0) return null;
        Kingdom target = World.world.kingdoms.get(id);
        return Eligible(actor, target, ranking.ContestedVacancy) ? target : null;
    }

    internal static bool WillConsider(Actor actor)
    {
        var ranking = ImperialSystem.AnnualRanking;
        long target = ImperialContenderCore.Target(ranking, actor.kingdom.getID(), Date.getCurrentYear());
        return target >= 0 && ImperialContenderCore.WillConsider(actor.getID(), target, ranking.Year,
            NormalWarPolicyCore.Tier(actor.warfare), actor.hasTrait(TraitIds.RISK_TAKING) || actor.hasTrait(TraitIds.HEGEMON),
            actor.hasTrait(TraitIds.DELIBERATE), actor.hasTrait("pacifist") || actor.hasCulture() && actor.culture.hasTrait("serenity_now"));
    }

    private static bool Eligible(Actor actor, Kingdom target, bool vacant) =>
        actor.kingdom.countTotalWarriors() > 0 && ImperialSystem.CanPursueContest(actor, target, vacant, out _);

    private static bool Start(Actor actor, PlotAsset asset, bool forced)
    {
        if (actor?.data == null || actor.hasPlot() || !asset.isAllowedByWorldLaws()) return false;
        Kingdom target = SelectTarget(actor);
        if (target == null) return false;
        Plot plot = World.world.plots.newPlot(actor, asset, forced);
        plot.data.id_initiator_kingdom = actor.kingdom.getID();
        plot.target_kingdom = target;
        plot.data.id_target_kingdom = target.getID();
        plot.data.set(DataS.contest_plot_kind, ImperialSystem.AnnualRanking.ContestedVacancy ? 2 : 1);
        return true;
    }

    private static bool Matches(Actor actor, out bool vacant)
    {
        vacant = false;
        Plot plot = actor?.plot;
        if (!IsOurs(plot) || actor.kingdom?.king != actor || plot.data.founder_id != actor.getID() ||
            plot.data.id_initiator_kingdom != actor.kingdom.getID() || plot.target_kingdom?.data == null ||
            plot.data.id_target_kingdom != plot.target_kingdom.getID()) return false;
        plot.data.get(DataS.contest_plot_kind, out int kind, 0);
        vacant = kind == 2;
        return kind == 1 || vacant;
    }

    private static bool Continue(Actor actor) => Matches(actor, out bool vacant) &&
        (WaitingForRanking() || Eligible(actor, actor.plot.target_kingdom, vacant));

    private static bool Declare(Actor actor) => Matches(actor, out bool vacant) &&
        actor.plot.getAsset().isAllowedByWorldLaws() && actor.kingdom.countTotalWarriors() > 0 &&
        ImperialSystem.TryDeclareContest(actor, actor.plot.target_kingdom, vacant);
}
