using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 宗子继承。族长走宗祧法度：嫡子 → 庶子 → 承重孙 → 侄 → 下代其余；
/// 昭穆必须相当，同辈的兄弟堂亲、长辈、女子都不承继，无人可立时退回原版尊长摄理。
/// 皇家氏族的宗子即国君（大宗即君统），走的是王位那套君统法度，见 KingdomSuccessionPatch。
/// </summary>
public class ClanSuccessionPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ClanSuccessionPatch));

        harmony.Patch(AccessTools.Method(typeof(Clan), nameof(Clan.setChief)),
            postfix: new HarmonyMethod(GetType(), nameof(on_chief_set)));
        harmony.Patch(AccessTools.Method(typeof(Clan), nameof(Clan.getNextChief)),
            prefix: new HarmonyMethod(GetType(), nameof(pick_next_chief)));

        // 大宗即君统：国王一换，皇家氏族的宗子跟着换
        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.setKing)),
            postfix: new HarmonyMethod(GetType(), nameof(after_king_set)));
    }

    // 记下上一任宗子的血缘，供继承时判断「子」「弟」「侄」
    private static void on_chief_set(Clan __instance, Actor pActor)
    {
        if (__instance == null || __instance.data == null) return;
        if (pActor == null || pActor.isRekt() || pActor.data == null) return;

        __instance.data.set(DataS.last_chief_id, pActor.data.id);
        __instance.data.set(DataS.last_chief_father, KinUtils.GetFatherId(pActor));
        __instance.data.set(DataS.last_chief_mother, KinUtils.GetMotherId(pActor));
        __instance.data.set(DataS.last_chief_partner, KinUtils.GetPrimaryPartnerId(pActor));
        __instance.data.set(DataS.last_chief_generation, pActor.data.generation);
        RecordChiefGeneration(__instance, pActor);
    }

    /// <summary>
    /// 另存一份「宗子 id → 代数」的映射，供氏族面板的历代表显示代际。
    /// 原版 past_chiefs 只留 id 与时间，人死对象销毁后就算不出代数了。
    /// </summary>
    private static void RecordChiefGeneration(Clan pClan, Actor pChief)
    {
        pClan.data.get(DataS.chief_generations, out string raw, string.Empty);

        List<string> parts = new List<string>();
        if (!string.IsNullOrEmpty(raw)) parts.AddRange(raw.Split(';'));

        string entry = pChief.data.id + ":" + pChief.data.generation;
        string prefix = pChief.data.id + ":";

        bool replaced = false;
        for (int i = 0; i < parts.Count; i++)
        {
            if (!parts[i].StartsWith(prefix, System.StringComparison.Ordinal)) continue;
            parts[i] = entry;
            replaced = true;
            break;
        }

        if (!replaced) parts.Add(entry);

        // 与原版 past_chiefs 的 30 条上限保持一致
        if (parts.Count > 30) parts.RemoveRange(0, parts.Count - 30);

        pClan.data.set(DataS.chief_generations, string.Join(";", parts.ToArray()));
    }

    [Hotfixable]
    private static bool pick_next_chief(Clan __instance, Actor pIgnore, ref Actor __result)
    {
        if (__instance == null || __instance.data == null) return true;
        if (__instance.units == null || __instance.units.Count == 0) return true;

        Kingdom royal = LineageRules.ROYAL_CHIEF_IS_KING ? KinUtils.FindRoyalKingdom(__instance) : null;

        // 大宗即君统。原版把族长和国王当成两条独立的线：族长只是「族内最年长者」，
        // 于是同一时刻可以既有国王又有另一个宗主，宗祧和君统对不上。
        // 皇家氏族的宗子直接取国君，不再从族内另选。
        if (royal != null)
        {
            Actor king = royal.king;
            if (KinUtils.IsAvailable(king) && king.hasClan() && king.clan == __instance)
            {
                __result = king;
                return false;
            }
        }

        __instance.data.get(DataS.last_chief_id, out long prev_id, -1L);
        if (prev_id < 0L) return true; // 首次选宗子交给原版，选完会把血缘记下来

        __instance.data.get(DataS.last_chief_father, out long father, -1L);
        __instance.data.get(DataS.last_chief_mother, out long mother, -1L);
        __instance.data.get(DataS.last_chief_partner, out long partner, -1L);
        __instance.data.get(DataS.last_chief_generation, out int generation, 1);

        bool culture_matriarchy = KinUtils.IsMatriarchy(__instance.getClanCulture());
        HeirGenderMode mode = LineageRules.ResolveGenderMode(culture_matriarchy, __instance.data.original_actor_asset);
        bool female_line = mode == HeirGenderMode.Female;
        long senior = female_line ? mother : father;

        // 宗祧与君统不是一套法度：宗祧昭穆必须相当，只在大宗世系里父子相承，
        // 兄终弟及、堂亲入继、立女都不属于它。无人可立时交回原版「族内最年长」，视作尊长摄理。
        Actor pick = LineageRanker.Pick(__instance, prev_id, senior, partner, generation, mode,
            actor => actor != pIgnore && EligibleForChief(__instance, royal, actor),
            SuccessionKind.ClanHeadship);

        if (pick == null) return true; // 全族无可用之人，交回原版

        __result = pick;
        return false;
    }

    /// <summary>
    /// 皇家氏族的宗子必须是能继位的人，否则「换了宗子却当不了国王」会立刻错位。
    /// 普通氏族的宗子只管族内，不套王国资格。
    /// </summary>
    private static bool EligibleForChief(Clan pClan, Kingdom pRoyal, Actor pActor)
    {
        if (pRoyal == null) return true;
        return pClan.fitToRule(pActor, pRoyal);
    }

    /// <summary>
    /// 国王一换，皇家氏族的宗子跟上。否则国王被废、让位之后，
    /// 族谱上还挂着上一个国王当宗主，要等他死才纠正。
    /// 读档时不动：那会在每家氏族的历任宗子里塞一堆「读档当上的宗子」。
    /// </summary>
    private static void after_king_set(Kingdom __instance, Actor pActor, bool pFromLoad)
    {
        if (!LineageRules.ROYAL_CHIEF_IS_KING) return;
        if (pFromLoad) return;
        if (__instance == null || pActor == null || pActor.data == null) return;
        if (!pActor.hasClan() || pActor.clan == null) return;

        Clan clan = pActor.clan;
        if (clan.getChief() == pActor) return;

        clan.setChief(pActor);
    }
}
