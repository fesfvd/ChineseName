using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 王位继承只做一层安全壳：把「谁该继位」整体交给 PatriarchalSystem，
/// 补丁不再自己读 last_king_*、不再自己挑候选、不再自己判断法度。
///
/// 门面返回 false 时 prefix 返回 true，让原版继续走城主/裂国兜底，绝不能把继承卡死。
/// 玩家能在存档里看到的继承顺序，必须与《宗法宪法》完全一致。
/// </summary>
public class KingdomSuccessionPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(KingdomSuccessionPatch));

        harmony.Patch(AccessTools.Method(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromRoyalClan)),
            prefix: new HarmonyMethod(GetType(), nameof(pick_king)));

        // royal_clan_id 为 -1 时，原版不走 getKingFromRoyalClan，而是直接调这个函数用属性骰抓人。
        // 不接管它，「无王朝」阶段就仍然是掷骰决定王位。
        harmony.Patch(AccessTools.Method(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromLeaders)),
            prefix: new HarmonyMethod(GetType(), nameof(pick_from_leaders)));

        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.setKing)),
            postfix: new HarmonyMethod(GetType(), nameof(on_set_king)));

        // 旧皇家氏族灭绝时原版会清 royal_clan_id；这里在每次检查后补回。
        harmony.Patch(AccessTools.Method(typeof(ai.behaviours.KingdomBehCheckKing), "execute"),
            postfix: new HarmonyMethod(GetType(), nameof(on_check_king)));

        if (PatriarchalSystem.ShatteredCrownDisabled)
        {
            MethodInfo shattered = AccessTools.Method(typeof(ai.behaviours.KingdomBehCheckKing), "checkShatteredCrownEvent");
            if (shattered != null)
            {
                harmony.Patch(shattered, prefix: new HarmonyMethod(GetType(), nameof(skip_shattered_crown)));
            }
        }
    }

    [Hotfixable]
    private static bool pick_king(Kingdom pKingdom, Actor pExcludeActor, ref Actor __result)
    {
        if (pKingdom == null || pKingdom.data == null) return true;

        Actor pick;
        if (!PatriarchalSystem.TrySelectKing(pKingdom, pExcludeActor, out pick)) return true;
        if (pick == null || pick.data == null) return true;

        __result = pick;
        return false;
    }

    /// <summary>
    /// 无皇家氏族时也先找故王血亲与女儿线；血亲一个都没有才允许无血缘城主维持国家，
    /// 并由门面把王国写成临时法统，不把城主记成太祖。
    /// </summary>
    [Hotfixable]
    private static bool pick_from_leaders(Kingdom pKingdom, ref Actor __result)
    {
        if (pKingdom == null || pKingdom.data == null) return true;

        Actor pick;
        if (!PatriarchalSystem.TrySelectFromLeaders(pKingdom, out pick)) return true;
        if (pick == null || pick.data == null) return true;

        __result = pick;
        return false;
    }

    [Hotfixable]
    private static void on_set_king(Kingdom __instance, Actor pActor, bool pFromLoad)
    {
        if (__instance == null || __instance.data == null) return;
        if (pActor == null || pActor.data == null) return;

        __instance.data.set(DataS.last_king_id, pActor.data.id);
        __instance.data.set(DataS.last_king_father, KinUtils.GetFatherId(pActor));
        __instance.data.set(DataS.last_king_mother, KinUtils.GetMotherId(pActor));
        __instance.data.set(DataS.last_king_partner, KinUtils.GetPrimaryPartnerId(pActor));
        __instance.data.set(DataS.last_king_generation, pActor.data.generation);

        // 临时法统下不得补皇家氏族：那会把无血缘城主写成新朝太祖。
        if (PatriarchalSystem.IsProvisional(__instance)) return;

        PatriarchalSystem.EnsureDynasticInstitutions(__instance, pActor);
    }

    private static void on_check_king(Kingdom pKingdom)
    {
        if (pKingdom == null || !pKingdom.hasKing()) return;
        if (PatriarchalSystem.IsProvisional(pKingdom)) return;

        pKingdom.trySetRoyalClan();
    }

    private static bool skip_shattered_crown()
    {
        return false;
    }
}
