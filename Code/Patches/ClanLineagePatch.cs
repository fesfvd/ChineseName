using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using Chinese_Name.naming;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 宗法氏族的建立与收族。
/// 原版成立氏族时只做两件事：创立者入族、把「同一 Family 内、创立者的、尚无氏族的子女」拉进来。
/// 已婚子女、孙辈、分居出去的子女全都不收，而且是一次性的。
/// 这里按「别子为祖」的思路，以始祖为根向下收三代，并把族姓钉死在氏族上。
/// </summary>
public class ClanLineagePatch : IPatch
{
    private static readonly int MAX_RECRUIT = PatriarchalSystem.MaxRecruit;

    // 收族向下收三代：子、孙、曾孙
    private const int MAX_DESCENDANT_DEPTH = 3;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ClanLineagePatch));

        harmony.Patch(AccessTools.Method(typeof(ClanManager), nameof(ClanManager.newClan)),
            postfix: new HarmonyMethod(GetType(), nameof(on_clan_created)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.setClan)),
            postfix: new HarmonyMethod(GetType(), nameof(on_set_clan)));
    }

    [Hotfixable]
    private static void on_clan_created(Clan __result, Actor pFounder, bool pAddDefaultTraits,
        bool __runOriginal)
    {
        // 归宗前缀会返回已有族，原始祖本人归宗时始祖 ID 也相同。
        if (!__runOriginal) return;
        try
        {
            SettleClanCreated(__result, pFounder);
        }
        catch (System.Exception e)
        {
            // 建族已经完成，收族/改姓失败不能让原版 newClan 调用方拿到异常。
            UnityEngine.Debug.LogWarning("[CN_Lineage] 建族收族异常：" + e);
        }
    }

    private static void SettleClanCreated(Clan __result, Actor pFounder)
    {
        if (__result == null || __result.data == null) return;
        if (pFounder == null || pFounder.data == null) return;
        // 执行标记已排除归宗；再核对结果的始祖身份，防止其他补丁替换建族结果。
        if (__result.data.founder_actor_id != pFounder.data.id) return;

        // 名字是懒生成的，氏族名要用始祖的姓，这里必须先落名
        pFounder.getName();

        // 建族瞬间已在族内的人。不能用 clan.units：setClan 只置脏标记，列表尚未重建。
        // 谱系线只算一次：收人与补收原各算一遍同一条 LegalDescendants（N3）。
        GenderLaw line_gender;
        DescentLaw line_descent;
        PatriarchalSystem.ResolveLineLaws(pFounder, out line_gender, out line_descent);
        IReadOnlyList<long> line = GenealogyArchive.LegalDescendants(pFounder.data.id, line_descent,
            MAX_DESCENDANT_DEPTH);

        long line_stamp = YearlyPerfDump.Stamp();
        List<Actor> existing = CollectFounderLine(__result, pFounder, line);
        YearlyPerfDump.Mark(YearlyPerfDump.SegSplitLine, line_stamp);

        string surname = KinUtils.GetSurname(pFounder);
        if (string.IsNullOrEmpty(surname))
        {
            Actor father = KinUtils.GetFather(pFounder);
            if (KinUtils.IsAvailable(father)) surname = KinUtils.GetSurname(father);
        }

        // 始祖代数与宗支层级：新族默认是大宗；别子小宗的 parent_clan_id 由
        // ClanFoundingPatch 的 postfix 写，若已写就保留 tier=2（两个 postfix 顺序不确定）。
        __result.data.set(DataS.founder_generation, pFounder.data.generation);
        // 字辈诗：始祖定一次，写在氏族上，此后全族按代际取字（昭穆）。缺词库时留空哨兵。
        GenerationName.AssignPoem(__result);
        long parent_clan_id = -1L;
        __result.data.get(DataS.parent_clan_id, out parent_clan_id, -1L);
        if (parent_clan_id < 0L) __result.data.set(DataS.clan_tier, 1);

        if (!string.IsNullOrEmpty(surname))
        {
            __result.data.set(DataS.clan_surname, surname);
            // 原版在 ClanManager.newClan 内部就先 convertFamilyToClan 把无族子女拉进来了，
            // 那一刻族姓还没写入，setClan 的改姓钩子什么也没做。
            // 这里补一刀，否则建族瞬间就是「族名张氏、子女李姓」。
            // 不能遍历 clan.units：那批人只是置了脏标记，列表还没重建。
            long rename_stamp = YearlyPerfDump.Stamp();
            foreach (Actor member in existing)
            {
                NormalizeOne(member, surname);
            }
            YearlyPerfDump.Mark(YearlyPerfDump.SegSplitRename, rename_stamp);
        }

        long recruit_stamp = YearlyPerfDump.Stamp();
        RecruitKin(__result, pFounder, existing, line);
        YearlyPerfDump.Mark(YearlyPerfDump.SegSplitRecruit, recruit_stamp);
        long capture_stamp = YearlyPerfDump.Stamp();
        LineageLedger.CaptureFounderLine(pFounder);
        YearlyPerfDump.Mark(YearlyPerfDump.SegSplitCapture, capture_stamp);
        PatriarchalSystem.MarkClanDirty(__result);
    }

    /// <summary>
    /// 建族瞬间已在族内的人：始祖本人，以及原版 convertFamilyToClan 拉进来的子女。
    /// 只认「已指向本族」的人，避免误伤别的族。
    /// 谱系证据取自 GenealogyArchive（只沿合法单线向下收，父系不沿女儿下收）；
    /// 图里查不到的人不强拉入族，只计数——旧档缺证据时建族照旧完成。
    /// </summary>
    private static List<Actor> CollectFounderLine(Clan pClan, Actor pFounder,
        IReadOnlyList<long> pLine)
    {
        List<Actor> members = new List<Actor>();
        if (pFounder == null || pFounder.data == null) return members;

        members.Add(pFounder);

        int unknown = 0;
        for (int i = 0; i < pLine.Count; i++)
        {
            Actor child = World.world.units.get(pLine[i]);
            if (child == null || child.data == null || child.isRekt())
            {
                unknown++;
                continue;
            }

            if (!child.hasClan() || child.clan != pClan) continue;

            members.Add(child);
        }

        if (unknown > 0)
        {
            UnityEngine.Debug.Log("[CN_Lineage] 建族收人时 " + unknown +
                " 名后代已不在世上，未强行入族：" + pFounder.getName());
        }

        return members;
    }

    private static void NormalizeOne(Actor pActor, string pSurname)
    {
        if (pActor == null || pActor.data == null || pActor.isRekt()) return;
        if (KinUtils.GetSurname(pActor) == pSurname) return;

        KinUtils.SetSurnameAndRename(pActor, pSurname);
    }

    /// <summary>
    /// 收族只收始祖的直系后代（子、孙、曾孙）。
    /// 父辈与兄弟属于上一宗（父之宗），不能倒着并入子所立之宗——「别子为祖」，宗是往下算的。
    /// 收族占用氏族规模上限：满员之后新生旁支留在族外，由 ClanFoundingPatch 在成年时
    /// 按「归宗 → 入别支 → 别子立族」处理。
    /// </summary>
    private static void RecruitKin(Clan pClan, Actor pFounder, List<Actor> pExisting,
        IReadOnlyList<long> pKin)
    {
        if (pFounder == null || pFounder.data == null) return;

        int max = pClan.getMaxMembers();
        int total = pExisting.Count; // 始祖 + 原版 convertFamilyToClan 拉进来的子女，不读脏缓存
        int added = 0;

        for (int i = 0; i < pKin.Count; i++)
        {
            if (added >= MAX_RECRUIT) break;
            if (max > 0 && total >= max) break;

            Actor actor = World.world.units.get(pKin[i]);
            if (actor == null || actor.data == null) continue;
            if (actor.isRekt() || !actor.isAlive()) continue;
            if (actor.hasClan()) continue; // 已属他族者不夺，已在本族者不重复计数

            actor.setClan(pClan);
            total++;
            added++;
        }

        if (added > 0) PatriarchalSystem.InvalidateClanMemberCount(pClan);
    }

    /// <summary>
    /// 入族即同姓：任何人进入有族姓的氏族，姓氏被族姓覆盖并重建名字。
    /// 这是「同族多姓」的收口点。
    /// </summary>
    [Hotfixable]
    private static void on_set_clan(Actor __instance, Clan pObject)
    {
        try
        {
            // 有人入族 = 该族的人数与谱系可能变了，交给每游戏年的分宗脏集。
            PatriarchalSystem.MarkClanDirty(pObject);

            // 记录实际入族，与是否启用族姓归一无关；分宗后的新生后代只记其真实氏族。
            LineageLedger.RecordClanMembership(__instance);

            if (!PatriarchalSystem.NormalizeSurnameOnClanJoin) return;
            if (__instance == null || __instance.data == null || pObject == null) return;

            string clanSurname = KinUtils.GetClanSurname(pObject);
            if (string.IsNullOrEmpty(clanSurname)) return;

            if (KinUtils.GetSurname(__instance) == clanSurname) return;

            KinUtils.SetSurnameAndRename(__instance, clanSurname);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 入族改姓异常：" + e);
        }
    }
}
