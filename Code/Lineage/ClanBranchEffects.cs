using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class ClanBranchEffects
{
    internal static bool CreatingHouse { get; private set; }

    internal static bool Split(Clan pOrigin, Actor pCandidate, KinNode ancestor, List<Actor> members)
    {
        Clan founded = null;
        var observation = ClanResidenceService.Batch();
        CreatingHouse = true;
        PatriarchalSystem.BeginCeremonialFounding();
        try
        {
            founded = World.world.clans.newClan(pCandidate, true);
            if (founded?.data == null || founded == pOrigin || founded.data.founder_actor_id != pCandidate.getID())
                return false;
            foreach (var member in members)
            {
                if (member.clan == pOrigin) member.setClan(founded);
                if (member.clan != founded) throw new System.InvalidOperationException("分宗转籍失败");
            }
            PatriarchalSystem.InstallBranchChief(founded, pCandidate);
            if (founded.getChief() != pCandidate) throw new System.InvalidOperationException("首任宗子未就位");
        }
        catch (System.Exception error)
        {
            founded ??= pCandidate.clan;
            if (founded?.data != null && founded != pOrigin && founded.data.founder_actor_id == pCandidate.getID())
            {
                foreach (var member in members)
                    if (member.clan == founded) member.setClan(pOrigin);
                World.world.clans.removeObject(founded);
            }
            UnityEngine.Debug.LogWarning("[CN_Lineage] 分宗中止：" + error);
            return false;
        }
        finally
        {
            PatriarchalSystem.EndCeremonialFounding();
            CreatingHouse = false;
            ClanMembershipService.Invalidate(pOrigin);
            if (founded != null) ClanMembershipService.Invalidate(founded);
            observation.Dispose();
        }

        founded.data.founder_actor_id = ancestor.id;
        founded.data.founder_actor_name = ancestor.name;
        KinUtils.BindBranchClan(pOrigin, founded, ancestor.generation);
        var record = LineageLedger.EnsureClan(founded, ancestor.id, ancestor.name, true);
        record.founderId = ancestor.id;
        record.founderName = ancestor.name;
        record.firstChiefId = pCandidate.getID();
        record.foundingCause = ClanFoundingCauses.Subline;
        foreach (var member in members) record.memberIds.Add(member.getID());
        record.peakSize = record.lastSize = members.Count;

        long ledger_stamp = YearlyPerfDump.Stamp();
        KinUtils.RenameAsBranch(founded, pCandidate, pOrigin);

        // P5：分宗事件入账（顶层 clanEvents），便于事后核对每支是谁分出去的。
        LineageLedger.RecordClanEvent(pOrigin, ClanEventKinds.BranchSplit, pOrigin.getID(),
            founded.getID(), "房祖：" + ancestor.name + "，首任宗子：" + pCandidate.getName() +
            "，新族：" + founded.data.name);
        int split_year = Date.getCurrentYear();
#if !CN_SHARE
        if (RuntimeAuditBridge.ObserveEstates)
            RuntimeAuditBridge.QueueEstate("split", new { parentId = pOrigin.data.id, branchId = founded.data.id,
                parentRenown = pOrigin.data.renown, branchRenown = founded.data.renown,
                proposedSeed = ClanRenownCore.BranchSeed(pOrigin.data.renown) });
#endif
        ChronicleEvents.RegisterForRoyalClan(pOrigin, split_year, ReignEvent.DIVISION,
            ChronicleEvents.BranchSplitText(pCandidate.getName(), founded.data.name,
                ChronicleEvents.ActorSeed(pCandidate.getID(), split_year, "branch_split")),
            ReignTag.None);
        YearlyPerfDump.Mark(YearlyPerfDump.SegSplitLedger, ledger_stamp);

        ClanBranchMigration.Settle(founded, pCandidate);
        return true;
    }
}
