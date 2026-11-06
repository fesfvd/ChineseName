using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.diagnostics;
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

        // prefix 负责「按宗法挑人」，postfix 负责「C21 最后一道否决」：
        // 门面挑不出而回退原版时，原版只看年龄与特质，不看性别。
        harmony.Patch(AccessTools.Method(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromRoyalClan)),
            prefix: new HarmonyMethod(GetType(), nameof(pick_king)),
            postfix: new HarmonyMethod(GetType(), nameof(veto_female_king)));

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
        bool selected;
        using (PerfProbe.Measure("KingSelect"))
        {
            selected = PatriarchalSystem.TrySelectKing(pKingdom, pExcludeActor, out pick);
        }
        if (!selected) return true;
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
        bool selected;
        using (PerfProbe.Measure("LeaderSelect"))
        {
            selected = PatriarchalSystem.TrySelectFromLeaders(pKingdom, out pick);
        }
        if (!selected) return true;
        if (pick == null || pick.data == null) return true;

        __result = pick;
        return false;
    }

    /// <summary>
    /// C21 君统不立女：原版 getKingFromRoyalClan 只按年龄与特质排序，从不看性别。
    /// 门面偶尔会把这一层让回原版（例如法度证据不足、候选池为空），那时就可能挑出女王。
    /// 这里只否决「皇家氏族这一层」，置空后原版会自己走到城主摄政或裂国；
    /// 城主层（getKingFromLeaders）是临时执政，C21 允许男女不限，故不拦。
    /// </summary>
    private static void veto_female_king(Kingdom pKingdom, Actor pExcludeActor, ref Actor __result)
    {
        if (pKingdom == null || pKingdom.data == null) return;
        if (__result == null || __result.data == null) return;

        bool female = __result.data.sex == ActorSex.Female;
        GenderLaw gender = PatriarchalSystem.ResolveKingdomGender(pKingdom, __result);
        if (PatriarchalSystem.SexMatchesLaw(gender, female)) return;

        UnityEngine.Debug.Log("[CN_Lineage] 君统不立女：否决原版人选 " + __result.getName()
            + "（" + pKingdom.name + "），改由旁支、摄政或裂国承接。");
        __result = null;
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

        // D62：只有「临时法统之外、且合于法度」的在位者才更新宗祧锚点。
        // 临时摄理者若写进去，她就会变成下一任的血亲锚点，王朝再也回不到本性别血亲。
        bool law_female = pActor.data.sex == ActorSex.Female;
        if (!PatriarchalSystem.IsProvisional(__instance) &&
            PatriarchalSystem.SexMatchesLaw(
                PatriarchalSystem.ResolveKingdomGender(__instance, pActor), law_female))
        {
            __instance.data.set(DataS.last_dynastic_king, pActor.data.id);
            __instance.data.set(DataS.last_dynastic_father, KinUtils.GetFatherId(pActor));
            __instance.data.set(DataS.last_dynastic_mother, KinUtils.GetMotherId(pActor));
            __instance.data.set(DataS.last_dynastic_partner, KinUtils.GetPrimaryPartnerId(pActor));
            __instance.data.set(DataS.last_dynastic_generation, pActor.data.generation);
        }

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
