using Chinese_Name.constants;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 立族。原版只有两种人能有氏族：开国者，和没有氏族的国王/城主。
/// 于是一个氏族满员之后，旁支永远无宗——「别子为祖」这条规则缺失。
///
/// 这里补上第三种：成年后仍然无族、且本宗确实已满的旁支，以自己为始祖立族。
/// 顺序是「归宗 → 入别支 → 别子立族」，避免同一代一次开出一堆小族。
/// 具体判定在 PatriarchalSystem.EvaluateClanFounding（宪法 DecideClanFounding），可被推演工程覆盖。
/// </summary>
public class ClanFoundingPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ClanFoundingPatch));

        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.updateAge)),
            postfix: new HarmonyMethod(GetType(), nameof(on_update_age)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.setClan)),
            postfix: new HarmonyMethod(GetType(), nameof(on_set_clan)));

        // 女性不得新建氏族。归宗、入别支不受影响，只拦 newClan 这个建族入口。
        harmony.Patch(AccessTools.Method(typeof(ClanManager), nameof(ClanManager.newClan)),
            prefix: new HarmonyMethod(GetType(), nameof(before_new_clan)));
    }

    private static bool before_new_clan(Actor pFounder, ref Clan __result)
    {
        try
        {
            if (pFounder == null || pFounder.data == null) return true;
            if (PatriarchalSystem.CanFoundClan(pFounder)) return true;

            __result = null;
            return false;
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 建族闸门异常，放行原版：" + e);
            return true;
        }
    }

    // 曾入过族的人（被逐出、族灭）不再自动归宗或立族
    private static void on_set_clan(Actor __instance, Clan pObject)
    {
        try
        {
            if (__instance == null || __instance.data == null || pObject == null) return;
            __instance.data.set(DataS.ever_clan, 1);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 记录入族标记异常：" + e);
        }
    }

    [Hotfixable]
    private static void on_update_age(Actor __instance)
    {
        // 与 ActorAgeNamePatch 同挂 updateAge，是性能计划 H2 的第二热点。
        try
        {
            using (PerfProbe.Measure("ClanFounding"))
            {
                SettleClanFounding(__instance);
            }
        }
        catch (System.Exception e)
        {
            // 这是原版每年的年龄更新循环，绝不能让异常穿出去。
            UnityEngine.Debug.LogWarning("[CN_Lineage] 立族结算异常：" + e);
        }
    }

    private static void SettleClanFounding(Actor __instance)
    {
        if (__instance == null || __instance.data == null) return;
        if (!__instance.isSapient()) return;
        if (__instance.hasClan()) return;

        __instance.data.get(DataS.ever_clan, out int ever, 0);
        if (ever != 0) return;

        if (!__instance.isAdult()) return;
        if (!__instance.hasKingdom() || !__instance.kingdom.isCiv()) return; // 氏族是文明建制

        Actor father = KinUtils.GetFather(__instance);

        // 廉价短路：父已亡且没有本宗记录，就没有可依附的宗
        __instance.data.get(DataS.origin_clan, out long stored_origin, -1L);
        if (stored_origin < 0L && !KinUtils.IsAvailable(father)) return;

        Actor mother = KinUtils.GetMother(__instance);

        // 只读出生时固化的证据；旧档无证据时按父在随父、否则随母的保守分支，
        // 且女性不得据此立新族（性别法未知时按男性门禁处理）。
        LineageContext context;
        Actor line_parent;
        if (PatriarchalContextResolver.TryResolveExisting(__instance, out context))
        {
            line_parent = father != null && father.data.id == context.LineParentId ? father
                        : mother != null && mother.data.id == context.LineParentId ? mother
                        : null;
        }
        else
        {
            line_parent = KinUtils.IsAvailable(father) ? father : mother;
        }

        Clan origin = null;
        if (KinUtils.IsAvailable(line_parent) && line_parent.hasClan()) origin = line_parent.clan;
        if (origin == null) origin = LoadClan(__instance.data, DataS.origin_clan);

        Clan branch = origin == null ? null : LoadClan(origin.data, DataS.branch_clan);

        // 「归宗 → 入别支 → 别子立族」的顺序与性别门禁都在宪法里，
        // 这里只把「本宗」「别支」两份证据递进去，再照判下来的结果办。
        ClanFoundingDecision decision = PatriarchalSystem.EvaluateClanFounding(__instance,
            origin, branch);

        switch (decision.Kind)
        {
            case ClanFoundingDecisionKind.JoinOrigin:
                __instance.setClan(origin);
                break;

            case ClanFoundingDecisionKind.JoinBranch:
                __instance.setClan(branch);
                break;

            case ClanFoundingDecisionKind.FoundSubline:
                // 别子为祖：本宗已满，分出去自立小宗，仍挂在原宗之下。
                FoundClan(__instance, origin);
                break;

            case ClanFoundingDecisionKind.FoundNew:
                FoundClan(__instance, null);
                break;
        }
    }

    private static void FoundClan(Actor pFounder, Clan pOrigin)
    {
        if (!pFounder.hasKingdom()) return;

        Clan founded = World.world.clans.newClan(pFounder, true);
        if (founded == null) return;

        if (pOrigin != null && pOrigin.data != null)
        {
            pOrigin.data.set(DataS.branch_clan, founded.getID());

            // 宗支关系：别子所立为小宗，始祖从别子这一代重新起算。
            // 父宗名随族保存，父宗灭绝后还看得出上宗是谁。
            founded.data.set(DataS.parent_clan_id, pOrigin.getID());
            founded.data.set(DataS.parent_clan_name,
                pOrigin.data == null ? string.Empty : (pOrigin.data.name ?? string.Empty));
            founded.data.set(DataS.clan_tier, 2);
            founded.data.set(DataS.founder_generation, pFounder.data.generation);
        }

        KinUtils.RenameAsBranch(founded, pFounder, pOrigin);
    }

    private static Clan LoadClan(object pData, string pKey)
    {
        long id = -1L;

        if (pData is BaseSystemData data)
        {
            data.get(pKey, out id, -1L);
        }

        if (id < 0L) return null;

        Clan clan = World.world.clans.get(id);
        return clan.isRekt() ? null : clan;
    }
}
