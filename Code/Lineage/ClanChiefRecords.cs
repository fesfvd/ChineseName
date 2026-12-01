using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>
/// 宗子任期的游戏侧接线（D162）：把「谁在哪一年接任、以什么身份、因为什么离任」翻译成
/// <see cref="ClanChiefArchive"/> 的纯数据调用。档案本身不认 Clan/Actor，才能链进推演。
///
/// 记录点只有四处：合法宗子上任、摄理上任、族灭、年度巡检（回填 + 闭合）。
/// 年度巡检是兜底而不是主路径：读档、原版直接设宗子、旧档没有任期表时，靠它把
/// 「在位者」与「档案里的在任任期」对齐，避免整族在表里永远没有现任。
/// </summary>
internal static class ClanChiefRecords
{
    /// <summary>合法宗子上任。关系词由调用方先算好（与历代表的说法同源）。</summary>
    internal static void OnAccession(Clan pClan, Actor pChief, string pRelation)
    {
        if (LineageLedger.ReadOnly || !LineageLedger.WorldReady) return;
        if (pClan == null || pChief == null || pChief.data == null) return;
        ClanChiefArchive.Record(pClan.getID(), pClan.name, pChief.getID(), pChief.getName(),
            Date.getCurrentYear(), "合法宗子", pRelation, PreviousDeathYear(pClan.getID()));
    }

    /// <summary>摄理上任。摄理不算宗子，但要占住「这一段是谁在掌族」，否则表里会出现空档。</summary>
    internal static void OnActing(Clan pClan, Actor pActor)
    {
        if (LineageLedger.ReadOnly || !LineageLedger.WorldReady) return;
        if (pClan == null || pActor == null || pActor.data == null) return;
        ClanChiefArchive.Record(pClan.getID(), pClan.name, pActor.getID(), pActor.getName(),
            Date.getCurrentYear(), "摄理", string.Empty, PreviousDeathYear(pClan.getID()));
    }

    /// <summary>族灭：任期到此为止，族名与全部任期保留（死族也要能在往昔氏族里查到宗子）。</summary>
    internal static void OnClanGone(Clan pClan)
    {
        if (LineageLedger.ReadOnly || !LineageLedger.WorldReady) return;
        if (pClan == null) return;
        ClanChiefArchive.Close(pClan.getID(), Date.getCurrentYear(), "族灭", PreviousDeathYear(pClan.getID()));
    }

    /// <summary>
    /// 年度巡检：旧档回填一次，再把「档案里的在任任期」与「族里实际的宗子」对齐。
    /// 每个族每年只做常数次字典查询，不遍历成员。
    /// </summary>
    internal static void Annual()
    {
        if (LineageLedger.ReadOnly || !LineageLedger.WorldReady) return;
        if (World.world == null || World.world.clans == null) return;

        List<Clan> clans = World.world.clans.list;
        if (clans == null) return;

        int year = Date.getCurrentYear();
        for (int i = 0; i < clans.Count; i++)
        {
            Clan clan = clans[i];
            if (clan == null || clan.data == null) continue;
            long clanId = clan.getID();
            if (clanId < 0L) continue;

            try
            {
                if (!ClanChiefArchive.HasClan(clanId)) SeedFromPastChiefs(clan);

                Actor chief = clan.getChief();
                ClanChiefTerm open = ClanChiefArchive.Current(clanId);
                if (chief == null || (chief.data != null && !chief.isAlive()))
                {
                    if (open != null) ClanChiefArchive.Close(clanId, year, "空位", PreviousDeathYear(clanId));
                    continue;
                }

                if (chief.data == null) continue;
                if (open != null && open.chiefId == chief.getID()) continue;

                // 来路不明的现任（读档补设、原版直设）：据实记一条「在任」，不冒充合法宗子。
                ClanChiefArchive.Record(clanId, clan.name, chief.getID(), chief.getName(), year,
                    "在任", string.Empty, PreviousDeathYear(clanId));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 宗子任期巡检异常（族 " + clanId + "）：" + e.Message);
            }
        }
    }

    /// <summary>只读已冻结的生命终局；不拿本次巡检年份冒充死亡，也不改旧的已结束任期。</summary>
    private static int PreviousDeathYear(long pClanId)
    {
        ClanChiefTerm open = ClanChiefArchive.Current(pClanId);
        if (open == null) return -1;
        Actor actor = World.world != null && World.world.units != null ? World.world.units.get(open.chiefId) : null;
        if (actor != null && actor.data != null && actor.isAlive()) return -1;
        KinNode node;
        return LineageLedger.Graph.TryGet(open.chiefId, out node) && !node.alive
            ? node.deathYear : -1;
    }

    /// <summary>
    /// 旧档回填：原版 past_chiefs 最多 30 条，更早的任期已不可考，只能照它给的全收。
    /// 最后一条若没有离任时间就是现任，留成在任任期，下次交接时自然闭合。
    /// </summary>
    private static void SeedFromPastChiefs(Clan pClan)
    {
        List<LeaderEntry> chiefs = pClan.data.past_chiefs;
        if (chiefs == null || chiefs.Count == 0) return;

        List<ClanChiefTerm> terms = new List<ClanChiefTerm>(chiefs.Count);
        for (int i = 0; i < chiefs.Count; i++)
        {
            LeaderEntry entry = chiefs[i];
            if (entry == null || entry.id < 0L) continue;

            int start = Date.getYear(entry.timestamp_ago);
            int end = entry.timestamp_end > entry.timestamp_ago ? Date.getYear(entry.timestamp_end) : -1;
            terms.Add(new ClanChiefTerm
            {
                chiefId = entry.id,
                chiefName = entry.name ?? string.Empty,
                startYear = start,
                endYear = end,
                accession = "旧档",
                endReason = end >= 0 ? "旧档" : string.Empty
            });
        }

        ClanChiefArchive.Seed(pClan.getID(), pClan.name, terms);
    }
}
