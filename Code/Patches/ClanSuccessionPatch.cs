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

        // 宗祧不立女（C21/D58）：合法线断了由内核按 6.4.1 从尊长里选摄理。
        // 摄理者照旧执掌族务，但不是合法宗子——不写宗子流水，只记一条摄理。
        // 平权种族（精灵）的女性宗子是合法的，不能按性别一刀切成摄理。
        bool no_chief = PatriarchalSystem.ConsumeNoChief(__instance, pActor);

        // 皇家氏族的宗主就是国君：国君即位即合法宗子，空位期留下的 NoChief
        // 不能把新王记成摄理。
        if (pActor.isKing() && pActor.hasClan() && pActor.clan == __instance)
        {
            no_chief = false;
        }

        bool female_illegal = pActor.data.sex == ActorSex.Female &&
            !PatriarchalSystem.SexMatchesLaw(
                PatriarchalSystem.ResolveClanGender(__instance, pActor), true);

        if (no_chief || female_illegal)
        {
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
        // 原版 addChief 已把现任追加进 past_chiefs，只有一条记录才算真正的首任。
        // 旧档没有 last_chief_id 时是「无记录」，不能拿它冒充首任。
        bool first_chief = __instance.data.past_chiefs == null
                           || __instance.data.past_chiefs.Count <= 1;

        __instance.data.set(DataS.last_chief_id, pActor.data.id);
        LineageLedger.RecordClanEvent(__instance, "ChiefAccession", previous_id, pActor.data.id,
            "合法宗子");
        ChronicleEvents.RegisterForRoyalClan(__instance, Date.getCurrentYear(), ReignEvent.LAW,
            ChronicleEvents.ClanChiefText(pActor.getName()));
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
        LineageLedger.RecordClanEvent(pClan, "NoChief", previous_id, pActor.data.id,
            "无合法男性宗子，尊长摄理");
        ChronicleEvents.RegisterForRoyalClan(pClan, Date.getCurrentYear(), ReignEvent.LAW,
            ChronicleEvents.LawText("无合法宗子，" + pActor.getName() + "摄理"));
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
    /// 礼制没给出人时也由内核先按 6.4.1 选摄理，只有「连摄理人都没有」才拦下原版；
    /// 绝不能放回原版按「族内最年长」挑人（会挑出女性，违反 6.5.1）。
    /// </summary>
    [Hotfixable]
    private static bool pick_next_chief(Clan __instance, Actor pIgnore, ref Actor __result)
    {
        try
        {
            if (__instance == null || __instance.data == null) return true;

            Actor pick;
            if (!PatriarchalSystem.TrySelectClanChief(__instance, pIgnore, out pick))
            {
                // 内核判定「无合法宗子、也无合法摄理人」：拦下原版，避免它按年龄
                // 随便挑一个女性/无谱系的人当宗子或摄理（宪法 6.4.5、6.5.1）。
                if (PatriarchalSystem.IsChiefBlocked(__instance))
                {
                    __result = null;
                    return false;
                }

                return true;
            }

            __result = pick;
            return false;
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 宗子选人异常，放行原版：" + e);
            return true;
        }
    }

    /// <summary>
    /// 国王一换，皇家氏族的宗子跟上。否则国王被废、让位之后，
    /// 族谱上还挂着上一个国王当宗主，要等他死才纠正。
    /// 读档时不动：那会在每家氏族的历任宗子里塞一堆「读档当上的宗子」。
    /// </summary>
    private static void after_king_set(Kingdom __instance, Actor pActor, bool pFromLoad)
    {
        try
        {
            if (!PatriarchalSystem.RoyalChiefIsKing) return;
            if (pFromLoad) return;
            if (__instance == null || pActor == null || pActor.data == null) return;
            if (!pActor.hasClan() || pActor.clan == null) return;

            // 只有「这次真的立上了」才同步：本王国的 setKing prefix（复辟/性别门）可能已经拦下
            // 这次即位，而 Harmony 在 prefix 返回 false 跳过原方法时仍会执行 postfix。
            if (!__instance.hasKing() || __instance.king != pActor) return;

            // 只同步本国皇家氏族：国王不能因为自己是国王就自动当别族宗子（宪法 6.1.3）。
            Clan clan = pActor.clan;
            if (!KinUtils.IsRoyalClanOf(__instance, clan)) return;

            if (clan.getChief() == pActor)
            {
                // 同人转正：空位期内核扶上来的摄理者本人即位。原版 setChief 已经追加过
                // 一条 past_chiefs，不能再 setChief 一次（同一年会出现两条同人记录）；
                // 这里只把这一任按合法册立补齐，并撤掉该任的摄理标记。
                if (!PatriarchalSystem.IsActingChief(clan, pActor)) return;
                PatriarchalSystem.ClearActingTerm(clan, pActor);
                TrackChiefSet(clan, pActor);
                return;
            }

            clan.setChief(pActor);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 同步皇家氏族宗子异常：" + e);
        }
    }
}
