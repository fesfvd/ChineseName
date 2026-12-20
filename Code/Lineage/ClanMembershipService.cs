using System.Collections.Generic;

namespace Chinese_Name.lineage;

internal static class ClanMembershipService
{
    /// <summary>
    /// 族籍真相：活人里 actor.clan == pClan 的全部成员。clan.units 是引擎脏缓存，
    /// 只在 setClan 时置脏标记，刚建族 / 刚收族时不能当成员名单用（Q1）。
    /// 需要 Actor 对象（宗祧、分宗）时用它；只需要人数时用 Count。
    /// </summary>
    internal static List<Actor> CollectMembers(Clan pClan)
    {
        List<Actor> result = new List<Actor>();
        if (pClan == null) return result;

        List<Actor> alive = World.world.units.units_only_alive;
        for (int i = 0; i < alive.Count; i++)
        {
            Actor actor = alive[i];
            if (actor == null || actor.data == null) continue;
            if (!actor.isAlive() || actor.isRekt()) continue;
            if (!actor.hasClan() || actor.clan != pClan) continue;
            result.Add(actor);
        }

        return result;
    }

    /// <summary>
    /// 族籍人数缓存（P0-1）。族籍真相仍是「活人里 actor.clan == pClan」，但出生热路径
    /// 一年数千次逐次扫全图不可接受：缓存按游戏年重建一次，出生在缓存上 +1，
    /// 立族/分家等批量迁移显式作废对应族；年内死亡不回写缓存（只会多算、不会少算，
    /// 宁可早一点标「待分家」），靠近硬保险丝时改用精确扫描兜住规则边界。
    /// </summary>
    internal static int Count(Clan pClan)
    {
        if (pClan == null) return 0;

        EnsureClanMemberCounts();
        int count;
        if (ClanMemberCounts.TryGetValue(pClan.getID(), out count)) return count;

        // 缓存里没有（新族、或刚被批量迁移作废）：只重扫这一族，不重建整张表。
        return CountExact(pClan);
    }

    /// <summary>精确人数：扫全图并回写缓存。只在规则边界（硬保险丝、分宗规划）用。</summary>
    internal static int CountExact(Clan pClan, List<Actor> members = null)
    {
        if (pClan == null) return 0;

        List<Actor> alive = World.world.units.units_only_alive;
        int count = 0;
        for (int i = 0; i < alive.Count; i++)
        {
            Actor actor = alive[i];
            if (actor == null || actor.data == null || actor.isRekt()) continue;
            if (actor.clan != pClan) continue;
            count++;
            if (members != null && actor.isAlive() && actor.hasClan()) members.Add(actor);
        }

        EnsureClanMemberCounts();
        ClanMemberCounts[pClan.getID()] = count;
        return count;
    }

    private static void EnsureClanMemberCounts()
    {
        int year = Date.getCurrentYear();
        if (year == ClanMemberCountYear) return;

        ClanMemberCounts.Clear();
        ClanMemberCountYear = year;
        List<Actor> alive = World.world.units.units_only_alive;
        for (int i = 0; i < alive.Count; i++)
        {
            Actor actor = alive[i];
            if (actor == null || actor.data == null || actor.isRekt()) continue;
            if (!actor.hasClan() || actor.clan == null) continue;
            long id = actor.clan.getID();
            int count;
            ClanMemberCounts.TryGetValue(id, out count);
            ClanMemberCounts[id] = count + 1;
        }
    }

    /// <summary>出生入族成功后 +1；缓存不是今年时不必记，下一次访问会整体重建。</summary>
    internal static void OnBirthJoined(Clan pClan)
    {
        if (pClan == null || ClanMemberCountYear != Date.getCurrentYear()) return;

        // 只做算术：调用点已经 setClan（婴儿已在真相里），重扫会把本人再算一次。
        long id = pClan.getID();
        int count;
        ClanMemberCounts[id] = ClanMemberCounts.TryGetValue(id, out count) ? count + 1 : 1;
    }

    /// <summary>批量迁移（立族、分家、入别支、并族）后作废，下次访问重新扫一次该族。</summary>
    internal static void Invalidate(Clan pClan)
    {
        if (pClan == null) return;
        ClanMemberCounts.Remove(pClan.getID());
    }

    private static readonly Dictionary<long, int> ClanMemberCounts = new Dictionary<long, int>();
    private static int ClanMemberCountYear = int.MinValue;

    internal static void ResetWorld()
    {
        ClanMemberCounts.Clear();
        ClanMemberCountYear = int.MinValue;
    }
}
