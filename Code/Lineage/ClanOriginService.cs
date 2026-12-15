using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;

namespace Chinese_Name.lineage;

/// <summary>宗支身份与根宗取证。活族读地图，已灭氏族继续沿账本追溯。</summary>
internal static class ClanOriginService
{
    internal sealed class Origin
    {
        internal bool IsBranch;
        internal bool Complete;
        internal long RootId = -1L;
        internal string RootName = string.Empty;
        internal bool RootEnded;
    }

    internal static Origin Resolve(long pClanId)
    {
        var result = new Origin();
        var seen = new HashSet<long>();
        long id = pClanId;
        while (id >= 0L && seen.Add(id))
        {
            Clan clan = World.world?.clans?.get(id);
            if (clan?.data == null || clan.isRekt()) clan = null;
            ClanRecord record = LineageLedger.FindClan(id);
            if (clan == null && record == null) return result;

            long mapParent = -1L;
            int tier = 0;
            if (clan != null)
            {
                clan.data.get(DataS.parent_clan_id, out mapParent, -1L);
                clan.data.get(DataS.clan_tier, out tier, 0);
            }
            long recordedParent = record?.parentClanId ?? -1L;
            long parent = mapParent >= 0L ? mapParent : recordedParent;
            bool branch = parent >= 0L || tier >= 2 ||
                record?.foundingCause == ClanFoundingCauses.Subline;
            if (id == pClanId) result.IsBranch = branch;

            // 两份已登记的父宗冲突时，保留缺证，交由数据修复处理。
            if (mapParent >= 0L && recordedParent >= 0L && mapParent != recordedParent)
                return result;
            if (parent >= 0L)
            {
                id = parent;
                continue;
            }
            if (branch) return result;

            result.RootId = id;
            result.RootName = clan != null ? clan.name : record.Name();
            result.RootEnded = record?.ended == true;
            result.Complete = !string.IsNullOrEmpty(result.RootName);
            return result;
        }
        return result;
    }

    /// <summary>两个建支入口共用；先确认根宗，再交给字符串命名规则。</summary>
    internal static string BuildBranchName(Clan pBranch, Clan pOrigin, string pFounderName,
        string pSurname)
    {
        if (pBranch?.data == null || pOrigin?.data == null ||
            pBranch.getID() == pOrigin.getID()) return null;
        Origin origin = Resolve(pOrigin.getID());
        if (!origin.Complete || origin.RootId == pBranch.getID()) return null;

        return BranchNaming.Build(origin.RootName, pOrigin.name, pFounderName, pSurname,
            candidate => IsNameTaken(pBranch, candidate));
    }

    private static bool IsNameTaken(Clan pSelf, string pName)
    {
        if (string.IsNullOrEmpty(pName)) return true;
        List<Clan> clans = World.world?.clans?.list;
        if (clans == null) return false;
        foreach (Clan clan in clans)
        {
            if (clan?.data == null || clan == pSelf || clan.isRekt()) continue;
            if (string.Equals(clan.name, pName, StringComparison.Ordinal)) return true;
        }
        return false;
    }
}
