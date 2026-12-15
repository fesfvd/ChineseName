using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class ClanBranchEffects
{
    /// <summary>
    /// 建小宗。先建族再迁移：建族失败就一个人也不动（宁可这次不分宗）。
    /// </summary>
    internal static bool Split(Clan pOrigin, Actor pCandidate, DescentLaw pDescent,
        out Actor pNewChief)
    {
        pNewChief = null;

        // 礼制已判定该分宗，闸门不得再裁决一次（见 PatriarchalSystem 的礼制建族作用域）。
        Clan founded;
        long split_clan_stamp = YearlyPerfDump.Stamp();
        PatriarchalSystem.BeginCeremonialFounding();
        try
        {
            founded = World.world.clans.newClan(pCandidate, true);
        }
        finally
        {
            PatriarchalSystem.EndCeremonialFounding();
        }
        YearlyPerfDump.Mark(YearlyPerfDump.SegSplitClan, split_clan_stamp);

        if (founded == null || founded.data == null) return false;

        // 防御：闸门若被改回二次裁决，newClan 会把原族当结果返回。
        // 此时继续写宗支键等于把原族改成自己的小宗（tier / parent / 名字全脏），
        // 宁可这次不分宗，也不许污染本宗。
        if (founded == pOrigin || pOrigin != null && founded.getID() == pOrigin.getID())
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 分宗建族被驳回（newClan 返回原族），" +
                "本次不分宗：" + (pOrigin.data == null ? "?" : pOrigin.data.name));
            return false;
        }

        // 宗支 5 键只在 KinUtils.BindBranchClan 一处写（立族与分宗共用同一口径）。
        KinUtils.BindBranchClan(pOrigin, founded, pCandidate.data.generation);

        int left = MigrateBranch(pOrigin, founded, pCandidate, pDescent);
        if (left > 0)
        {
            UnityEngine.Debug.Log("[CN_Lineage] 分宗人数已满，" + left +
                " 名后代留在原族：" + (pOrigin.data == null ? "?" : pOrigin.data.name));
        }

        long ledger_stamp = YearlyPerfDump.Stamp();
        KinUtils.RenameAsBranch(founded, pCandidate, pOrigin);

        // P5：分宗事件入账（顶层 clanEvents），便于事后核对每支是谁分出去的。
        LineageLedger.RecordClanEvent(pOrigin, ClanEventKinds.BranchSplit, pOrigin.getID(),
            founded.getID(), "别子：" + pCandidate.getName() +
            "，新族：" + founded.data.name);
        int split_year = Date.getCurrentYear();
        ChronicleEvents.RegisterForRoyalClan(pOrigin, split_year, ReignEvent.DIVISION,
            ChronicleEvents.BranchSplitText(pCandidate.getName(), founded.data.name,
                ChronicleEvents.ActorSeed(pCandidate.getID(), split_year, "branch_split")),
            ReignTag.None);
        YearlyPerfDump.Mark(YearlyPerfDump.SegSplitLedger, ledger_stamp);

        pNewChief = pCandidate;
        return true;
    }

    /// <summary>
    /// 把别子及其全部合法后代迁进新族：不设「向下四代」截断，只迁当前仍在原族的活人；
    /// 新族满员即停，未迁者留在原族。
    /// </summary>
    private static int MigrateBranch(Clan pOrigin, Clan pFounded, Actor pCandidate,
        DescentLaw pDescent)
    {
        long plan_stamp = YearlyPerfDump.Stamp();
        IReadOnlyList<long> descendants =
            GenealogyArchive.LegalDescendants(pCandidate.data.id, pDescent, -1);

        ClanBranchPlanner.Plan plan = ClanBranchPlanner.Build(descendants,
            ClanMembershipService.CountExact(pFounded), pFounded.getMaxMembers(), delegate(long id)
            {
                Actor member = World.world.units.get(id);
                return member != null && member.data != null && member.isAlive() && !member.isRekt() &&
                    member.clan == pOrigin;
            });
        YearlyPerfDump.Mark(YearlyPerfDump.SegSplitPlan, plan_stamp);

        long apply_stamp = YearlyPerfDump.Stamp();
        for (int i = 0; i < plan.Move.Count; i++)
        {
            Actor actor = World.world.units.get(plan.Move[i]);
            if (actor == null || actor.data == null) continue;
            if (actor.isRekt() || !actor.isAlive()) continue;
            if (!actor.hasClan() || actor.clan != pOrigin) continue;

            actor.setClan(pFounded);
        }
        YearlyPerfDump.Mark(YearlyPerfDump.SegSplitApply, apply_stamp);

        // 成批迁出后两侧人数都变了：作废缓存，下次访问重扫一次该族。
        ClanMembershipService.Invalidate(pOrigin);
        ClanMembershipService.Invalidate(pFounded);

        return plan.LeftBehind;
    }

}
