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
/// 旁支须恰低一辈；性别依族法，无人可立由内核选摄理或保空位。
/// 皇家氏族同样依宗祧法度独立处理，国王不强制兼任。
/// </summary>
public class ClanSuccessionPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ClanSuccessionPatch));

        harmony.Patch(AccessTools.Method(typeof(Clan), nameof(Clan.setChief)),
            prefix: new HarmonyMethod(GetType(), nameof(before_chief_set)),
            postfix: new HarmonyMethod(GetType(), nameof(on_chief_set)));
        harmony.Patch(AccessTools.Method(typeof(Clan), nameof(Clan.getNextChief)),
            prefix: new HarmonyMethod(GetType(), nameof(pick_next_chief)));

        // 非内核直接即位时刷新宗祧；内核事务由 Effects 完整提交后统一刷新。
        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.setKing)),
            postfix: new HarmonyMethod(GetType(), nameof(after_king_set)));
    }

    // 同人重复设置和摄理同人转正不重开原版 past_chiefs 任期；postfix 仍消费本轮显式结果。
    private static bool before_chief_set(Clan __instance, Actor __0)
    {
        return __instance == null || __0 == null || __instance.getChief() != __0;
    }

    // 记下上一任宗子的血缘，供继承时判断「子」「弟」「侄」
    private static void on_chief_set(Clan __instance, Actor pActor)
    {
        try
        {
            TrackChiefSet(__instance, pActor);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] setChief 后置记录异常：" + e);
        }
    }

    private static void TrackChiefSet(Clan __instance, Actor pActor)
    {
        if (__instance == null || __instance.data == null) return;
        if (pActor == null || pActor.isRekt() || pActor.data == null) return;

        if (__instance.getChief() != pActor) return;
        ChiefOutcome outcome = PatriarchalSystem.ConsumeChiefTransfer(__instance, pActor);
        if (outcome != ChiefOutcome.Chief)
        {
            PatriarchalSystem.ConsumeNoChief(__instance, pActor);
            NoteActingChief(__instance, pActor);
            return;
        }

        // 合法宗子上任：这一任的摄理标记到此为止，分宗重新按宗子直系计算。
        // 只撤「当前任期」：他早年真正摄理的任期仍要保留，不能被今天的转正洗白。
        PatriarchalSystem.ClearActingTerm(__instance, pActor);
        // 合法册立即解除「无宗子」封锁，避免上一次空位留下的 ChiefBlocked 把
        // 下一次 getNextChief 直接拦掉。
        PatriarchalSystem.ClearNoChief(__instance);

        // 前任 id 必须在覆盖之前读：写入后只剩现任，关系词就再也算不出来了。
        __instance.data.get(DataS.last_chief_id, out long previous_id, -1L);
        if (previous_id == pActor.data.id) return;
        // 原版 addChief 已把现任追加进 past_chiefs，只有一条记录才算真正的首任。
        // 旧档没有 last_chief_id 时是「无记录」，不能拿它冒充首任。
        bool first_chief = __instance.data.past_chiefs == null
                           || __instance.data.past_chiefs.Count <= 1;

        __instance.data.set(DataS.last_chief_id, pActor.data.id);
        LineageLedger.RecordClanEvent(__instance, "ChiefAccession", previous_id, pActor.data.id,
            "合法宗子");
        int chief_year = Date.getCurrentYear();
        ChronicleEvents.RegisterForRoyalClan(__instance, chief_year, ReignEvent.LAW,
            ChronicleEvents.ClanChiefText(pActor.getName(), pActor.isKing(),
                ChronicleEvents.ActorSeed(pActor.getID(), chief_year, "clan_chief")));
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
        // 按任期记：同一个人日后的合法任期不能被这一条旧账继续标成摄理。
        pClan.data.set(DataS.acting_chiefs,
            ActingChiefs.Append(raw, pActor.data.id, Date.getCurrentYear()));
        pClan.data.set(DataS.acting_chief_id, pActor.data.id);

        pClan.data.get(DataS.last_chief_id, out long previous_id, -1L);
        // 文案按族法性别出（宪法 6.5，v1.12）：平权氏族没有「男性宗子」这回事，
        // 母系氏族缺的是女性宗子；写死「男性」会让这两类氏族的事件记录全部失实。
        Actor previous = previous_id > 0L ? World.world.units.get(previous_id) : null;
        GenderLaw gender = PatriarchalSystem.ResolveClanGender(pClan, previous);
        string no_chief_reason = gender == GenderLaw.Equal
            ? "无合法宗子，尊长摄理"
            : gender == GenderLaw.FemaleOnly
                ? "无合法女性宗子，尊长摄理"
                : "无合法男性宗子，尊长摄理";
        LineageLedger.RecordClanEvent(pClan, "NoChief", previous_id, pActor.data.id,
            no_chief_reason);
        // 「宗子」是宗法身份，「摄政」是代行政务（§四 F2）。原句「无合法宗子，X 摄理」
        // 把两件事压成一句，还带出「摄理」这个内部术语；改成因果直写。
        ChronicleEvents.RegisterForRoyalClan(pClan, Date.getCurrentYear(), ReignEvent.LAW,
            ChronicleEvents.LawText("国无宗子，" + pActor.getName() + "摄政"));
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
    /// 宗祧只在这里转一手：宗子、摄理与空位均由 PatriarchalSystem 显式给出。
    /// 所有已处理结果均拦下原版；
    /// 绝不能放回原版按「族内最年长」挑人：原版不看族法性别，父系氏族会挑出女性，
    /// 平权氏族则会把合法女性宗子漏成摄理。
    /// </summary>
    [Hotfixable]
    private static bool pick_next_chief(Clan __instance, Actor pIgnore, ref Actor __result)
    {
        try
        {
            if (__instance == null || __instance.data == null) return true;

            Actor pick;
            PatriarchalSystem.TrySelectClanChief(__instance, pIgnore, out pick);
            __result = pick;
            return false;
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 宗子选人异常，保留空位：" + e);
            __result = null;
            return false;
        }
    }

    /// <summary>
    /// 真实立君后刷新皇家氏族的空位或摄理，不覆盖在位合法宗子。
    /// 读档不产生新宗祧任期；事务期由 Effects 在皇家族策略完成后处理。
    /// </summary>
    private static void after_king_set(Kingdom __instance, Actor pActor, bool pFromLoad)
    {
        try
        {
            if (pFromLoad || __instance == null || pActor == null || pActor.data == null) return;
            if (__instance.king != pActor) return;
            if (SuccessionEffects.RoyalClanSuppressed(__instance)) return;
            PatriarchalSystem.RefreshRoyalClanAfterCommit(__instance);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 同步皇家氏族宗子异常：" + e);
        }
    }
}
