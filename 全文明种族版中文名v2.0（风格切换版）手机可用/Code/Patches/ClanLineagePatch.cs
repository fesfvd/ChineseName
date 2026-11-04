using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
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
    private static readonly int MAX_RECRUIT = LineageRules.MAX_RECRUIT;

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
    private static void on_clan_created(Clan __result, Actor pFounder, bool pAddDefaultTraits)
    {
        if (__result == null || __result.data == null) return;
        if (pFounder == null || pFounder.data == null) return;

        // 名字是懒生成的，氏族名要用始祖的姓，这里必须先落名
        pFounder.getName();

        // 建族瞬间已在族内的人。不能用 clan.units：setClan 只置脏标记，列表尚未重建。
        List<Actor> existing = CollectFounderLine(__result, pFounder);

        string surname = KinUtils.GetSurname(pFounder);
        if (string.IsNullOrEmpty(surname))
        {
            Actor father = KinUtils.GetFather(pFounder);
            if (KinUtils.IsAvailable(father)) surname = KinUtils.GetSurname(father);
        }

        // 始祖代数与宗支层级：新族默认是大宗（从别族分出来的会在 ClanFoundingPatch 里改成小宗）
        __result.data.set(DataS.founder_generation, pFounder.data.generation);
        __result.data.set(DataS.clan_tier, 1);

        if (!string.IsNullOrEmpty(surname))
        {
            __result.data.set(DataS.clan_surname, surname);
            // 原版在 ClanManager.newClan 内部就先 convertFamilyToClan 把无族子女拉进来了，
            // 那一刻族姓还没写入，setClan 的改姓钩子什么也没做。
            // 这里补一刀，否则建族瞬间就是「族名张氏、子女李姓」。
            // 不能遍历 clan.units：那批人只是置了脏标记，列表还没重建。
            foreach (Actor member in existing)
            {
                NormalizeOne(member, surname);
            }
        }

        RecruitKin(__result, pFounder, existing);
        LineageLedger.CaptureFounderLine(pFounder);
    }

    /// <summary>
    /// 建族瞬间已在族内的人：始祖本人，以及原版 convertFamilyToClan 拉进来的子女。
    /// 只认「已指向本族」的人，避免误伤别的族。
    /// </summary>
    private static List<Actor> CollectFounderLine(Clan pClan, Actor pFounder)
    {
        List<Actor> members = new List<Actor>();
        if (pFounder == null || pFounder.data == null) return members;

        members.Add(pFounder);

        foreach (Actor child in pFounder.getChildren(false))
        {
            if (child == null || child.data == null || child.isRekt()) continue;
            if (!child.hasClan() || child.clan != pClan) continue;

            members.Add(child);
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
    private static void RecruitKin(Clan pClan, Actor pFounder, List<Actor> pExisting)
    {
        List<Actor> candidates = new List<Actor>();
        HashSet<long> seen = new HashSet<long>();
        AddCandidate(candidates, seen, pFounder);

        List<Actor> frontier = new List<Actor> { pFounder };
        for (int depth = 0; depth < MAX_DESCENDANT_DEPTH && frontier.Count > 0; depth++)
        {
            List<Actor> next = new List<Actor>();
            foreach (Actor parent in frontier)
            {
                if (parent == null || parent.isRekt()) continue;

                foreach (Actor child in parent.getChildren(false))
                {
                    if (child == null || child.isRekt() || !child.isAlive()) continue;
                    AddCandidate(candidates, seen, child);
                    next.Add(child);
                }
            }

            frontier = next;
        }

        int max = pClan.getMaxMembers();
        int total = pExisting.Count; // 始祖 + 原版 convertFamilyToClan 拉进来的子女，不读脏缓存
        int added = 0;

        foreach (Actor actor in candidates)
        {
            if (added >= MAX_RECRUIT) break;
            if (max > 0 && total >= max) break;
            if (actor == null || actor.isRekt() || !actor.isAlive()) continue;
            if (actor.hasClan()) continue; // 已属他族者不夺，已在本族者不重复计数

            actor.setClan(pClan);
            total++;
            added++;
        }
    }

    /// <summary>
    /// 把已在族内的成员姓氏统一成族姓。只改姓，不动族属。
    /// </summary>
    private static void AddCandidate(List<Actor> pList, HashSet<long> pSeen, Actor pActor)
    {
        if (pActor == null || pActor.data == null) return;
        if (!pSeen.Add(pActor.data.id)) return;
        pList.Add(pActor);
    }

    /// <summary>
    /// 入族即同姓：任何人进入有族姓的氏族，姓氏被族姓覆盖并重建名字。
    /// 这是「同族多姓」的收口点。
    /// </summary>
    [Hotfixable]
    private static void on_set_clan(Actor __instance, Clan pObject)
    {
        if (!LineageRules.NORMALIZE_SURNAME_ON_CLAN_JOIN) return;
        if (__instance == null || __instance.data == null || pObject == null) return;

        string clanSurname = KinUtils.GetClanSurname(pObject);
        if (string.IsNullOrEmpty(clanSurname)) return;

        if (KinUtils.GetSurname(__instance) == clanSurname) return;

        KinUtils.SetSurnameAndRename(__instance, clanSurname);
    }
}
