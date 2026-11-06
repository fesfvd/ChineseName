using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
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

        // 宗祧不立女（C21/D58）：合法线断了由原版 getNextChief 选出族内尊长摄理，
        // 选出的人可能是女性。她照旧执掌族务，但不是合法宗子——不写宗子流水，
        // 只记一条摄理，历代表据此把她排除，下一任仍从最近一位合法宗子起算。
        if (pActor.data.sex == ActorSex.Female)
        {
            NoteActingChief(__instance, pActor);
            return;
        }

        // 前任 id 必须在覆盖之前读：写入后只剩现任，关系词就再也算不出来了。
        __instance.data.get(DataS.last_chief_id, out long previous_id, -1L);
        // 原版 addChief 已把现任追加进 past_chiefs，只有一条记录才算真正的首任。
        // 旧档没有 last_chief_id 时是「无记录」，不能拿它冒充首任。
        bool first_chief = __instance.data.past_chiefs == null
                           || __instance.data.past_chiefs.Count <= 1;

        __instance.data.set(DataS.last_chief_id, pActor.data.id);
        __instance.data.set(DataS.last_chief_father, KinUtils.GetFatherId(pActor));
        __instance.data.set(DataS.last_chief_mother, KinUtils.GetMotherId(pActor));
        __instance.data.set(DataS.last_chief_partner, KinUtils.GetPrimaryPartnerId(pActor));
        __instance.data.set(DataS.last_chief_generation, pActor.data.generation);
        RecordChiefGeneration(__instance, pActor);
        RecordChiefRelation(__instance, previous_id, first_chief, pActor);
    }

    /// <summary>
    /// 记一条摄理。只写 acting_chiefs，不动 last_chief_*：
    /// 宗祧锚点仍停在最近一位合法宗子上，摄理者不参与宗祧推演。
    /// </summary>
    private static void NoteActingChief(Clan pClan, Actor pActor)
    {
        if (pClan == null || pClan.data == null) return;
        if (pActor == null || pActor.data == null) return;

        pClan.data.get(DataS.acting_chiefs, out string raw, string.Empty);
        pClan.data.set(DataS.acting_chiefs, ActingChiefs.Append(raw, pActor.data.id));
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

    /// <summary>
    /// 另存一份「宗子 id → 与前任关系」的映射，供氏族面板的历代表显示血缘。
    /// 与 chief_generations 同一口径：按键累积，超过 30 条从最早一端丢弃，
    /// 与原版 past_chiefs 的 30 条上限对齐。
    /// </summary>
    private static void RecordChiefRelation(Clan pClan, long pPreviousId, bool pFirstChief, Actor pChief)
    {
        if (pClan == null || pClan.data == null) return;
        if (pChief == null || pChief.data == null) return;

        // 同一人重复 setChief（读档补设、国王复位）不是交接，别把已经算好的关系词冲掉
        if (pPreviousId == pChief.data.id) return;

        // 谱系快照只存在内存里：现任上位这一刻补拍一次，关系词才不至于总是「未知」
        LineageLedger.CaptureAncestry(pChief);

        string term;
        if (pFirstChief)
        {
            term = "首任";
        }
        else
        {
            if (pPreviousId < 0L) return; // 旧档没有前任记录，不编关系
            term = LineageLedger.DescribeChiefRelation(pPreviousId, pChief);
        }

        if (string.IsNullOrEmpty(term)) return;

        pClan.data.get(DataS.chief_relations, out string raw, string.Empty);

        List<string> parts = new List<string>();
        if (!string.IsNullOrEmpty(raw)) parts.AddRange(raw.Split(';'));

        string entry = pChief.data.id + ":" + term;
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

        pClan.data.set(DataS.chief_relations, string.Join(";", parts.ToArray()));
    }

    /// <summary>
    /// 宗祧只在这里转一手：皇家氏族取国君、普通氏族按宗祧法度，都在 PatriarchalSystem 里。
    /// 礼制没给出人时必须放回原版 getNextChief（族内尊长摄理），
    /// 不能自己挑一个「族内最年长」冒充宗子。
    /// </summary>
    [Hotfixable]
    private static bool pick_next_chief(Clan __instance, Actor pIgnore, ref Actor __result)
    {
        if (__instance == null || __instance.data == null) return true;

        Actor pick;
        if (!PatriarchalSystem.TrySelectClanChief(__instance, pIgnore, out pick)) return true;

        __result = pick;
        return false;
    }

    /// <summary>
    /// 国王一换，皇家氏族的宗子跟上。否则国王被废、让位之后，
    /// 族谱上还挂着上一个国王当宗主，要等他死才纠正。
    /// 读档时不动：那会在每家氏族的历任宗子里塞一堆「读档当上的宗子」。
    /// </summary>
    private static void after_king_set(Kingdom __instance, Actor pActor, bool pFromLoad)
    {
        if (!PatriarchalSystem.RoyalChiefIsKing) return;
        if (pFromLoad) return;
        if (__instance == null || pActor == null || pActor.data == null) return;
        if (!pActor.hasClan() || pActor.clan == null) return;

        Clan clan = pActor.clan;
        if (clan.getChief() == pActor) return;

        clan.setChief(pActor);
    }
}
