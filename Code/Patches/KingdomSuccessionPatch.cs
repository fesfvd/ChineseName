using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.diagnostics;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.traits;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 王位继承补丁。按 PatriarchalSystem.KernelTakeover 分两套接线，不混用：
///
/// 内核接管（P3，方案 8）——
///   execute prefix：无王（或王已死）时整体接管，调 CheckKinglessKingdom 由内核决定、
///                  SuccessionEffects 统一写世界，原版的单城旁路与裂国从此没有决策权；
///   两个 SuccessionTool prefix：退化为只读适配器，只回内核命中的血亲继承人；
///   setKing prefix：闸门，只放行事务/读档/开国；
///   trySetRoyalClan prefix：事务期内抑制原版自动改皇家氏族，由 Effects 显式写。
///
/// 旧路回退（开关关闭）——完整保留接管前的行为：pick_king + 女性 veto + 城主兜底，
/// 不允许停在「veto 继续空转」的半状态（方案 14）。
///
/// 两种模式里 setKing 的 postfix（last_king_* 快照与宗祧锚点）与 execute 的 postfix
/// （活王在位时补回皇家氏族）都保留。
/// </summary>
public class KingdomSuccessionPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(KingdomSuccessionPatch));

        if (PatriarchalSystem.KernelTakeover)
        {
            InstallKernelWiring(harmony);
        }
        else
        {
            InstallLegacyWiring(harmony);
        }

        if (PatriarchalSystem.ShatteredCrownDisabled)
        {
            MethodInfo shattered = AccessTools.Method(typeof(ai.behaviours.KingdomBehCheckKing), "checkShatteredCrownEvent");
            if (shattered != null)
            {
                harmony.Patch(shattered, prefix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(skip_shattered_crown)));
            }
        }
    }

    // ------------------------------------------------------------------
    // P3 内核接管
    // ------------------------------------------------------------------

    private static void InstallKernelWiring(Harmony harmony)
    {
        // 第一接管点：无王分支整体接管（方案 8.1）。单城旁路（setKing(capital.leader)）
        // 与多城裂国（checkKingdomChaos）都发生在原版 execute 里，prefix 在原方法
        // （含 clearKingData）之前拦下；已死 king 引用的清理由 SuccessionEffects.Commit 补做。
        harmony.Patch(AccessTools.Method(typeof(ai.behaviours.KingdomBehCheckKing), "execute"),
            prefix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(takeover_execute)),
            postfix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(on_check_king)));

        // 第二接管点：两个工具变成只读适配器（方案 8.2）。execute 路径已被上面拦死，
        // 这里只剩 UI 的 findNextHeir 预览；内核没有结果时返回受控 null，不回退原版排序。
        harmony.Patch(AccessTools.Method(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromRoyalClan)),
            prefix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(preview_king_from_royal_clan)));

        harmony.Patch(AccessTools.Method(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromLeaders)),
            prefix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(preview_from_leaders)));

        // 第三接管点：setKing 闸门（方案 8.3）+ 受控 trySetRoyalClan（方案 7.2）。
        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.setKing)),
            prefix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(guard_set_king)),
            postfix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(on_set_king)));

        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.trySetRoyalClan)),
            prefix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(guard_try_set_royal_clan)));
    }

    /// <summary>
    /// 无王（或王已死）→ 接管，原版 execute 不再执行；有活王或正处于原版的
    /// timer_new_king 冷却期 → 放行（保持原版继位节奏）。
    /// </summary>
    [Hotfixable]
    private static bool takeover_execute(Kingdom pKingdom)
    {
        if (pKingdom == null || pKingdom.data == null) return true;
        if (SuccessionEffects.ActiveCoupInProgress(pKingdom) || LineageLedger.CoupOwnsVacancy(pKingdom) ||
            LineageLedger.MilitaryOwnsVacancy(pKingdom)) return false;
        if (pKingdom.data.timer_new_king > 0f) return true;
        if (pKingdom.hasKing() && pKingdom.king.isAlive()) return true;

        bool handled;
        using (PerfProbe.Measure("KernelTakeover"))
        {
            handled = PatriarchalSystem.CheckKinglessKingdom(pKingdom);
        }

        // 内核处置了本 tick（立君 / 裂国 / Pending / 异常年节流）→ 原版不再有决策权。
        // 内核异常也不放行：原版无王时会走 checkKingdomChaos，对非首都活城主城无条件裂国
        // （不经宪法 11.18 的确定性规划）。CheckKinglessKingdom 内部已改成 BlockPendingRetry + true，
        // 来年重试；只有入参缺失（Kingdom / data 为 null）才返回 false 交原版处理。
        return !handled;
    }

    /// <summary>血亲继承人预览：内核命中才给，否则受控 null（UI 的 findNextHeir 走这里）。</summary>
    [Hotfixable]
    private static bool preview_king_from_royal_clan(Kingdom pKingdom, Actor pExcludeActor, ref Actor __result)
    {
        if (pKingdom == null || pKingdom.data == null) return true;

        Actor pick;
        using (PerfProbe.Measure("KingSelect"))
        {
            if (PatriarchalSystem.TryPreviewKing(pKingdom, pExcludeActor, out pick) && pick != null)
            {
                __result = pick;
                return false;
            }
        }

        __result = null;
        return false;
    }

    /// <summary>城主层不再是礼制选人（宪法 11.10.6：王位路径不产生临时执政），受控 null。</summary>
    [Hotfixable]
    private static bool preview_from_leaders(Kingdom pKingdom, ref Actor __result)
    {
        __result = null;
        return false;
    }

    /// <summary>setKing 闸门：判断全部收在门面，补丁只转发结果。失败必须放行原版，不能把立王调用整个打崩。</summary>
    [Hotfixable]
    private static bool guard_set_king(Kingdom __instance, Actor pActor, bool pFromLoad)
    {
        if (SuccessionEffects.ActiveCoupInProgress(__instance))
            return SuccessionEffects.InTransaction(__instance, pActor);
        if (!pFromLoad && (LineageLedger.CoupOwnsVacancy(__instance) || LineageLedger.MilitaryOwnsVacancy(__instance))) return false;
        try
        {
            return PatriarchalSystem.AllowSetKing(__instance, pActor, pFromLoad);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] setKing 闸门异常，放行原版：" + e);
            return true;
        }
    }

    /// <summary>事务期内抑制原版 trySetRoyalClan，皇家氏族由 Effects 显式写（方案 7.2）。</summary>
    [Hotfixable]
    private static bool guard_try_set_royal_clan(Kingdom __instance)
    {
        try
        {
            return !CivilUprisingSystem.IsMilitarySide(__instance) && !SuccessionEffects.RoyalClanSuppressed(__instance);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] trySetRoyalClan 抑制异常，放行原版：" + e);
            return true;
        }
    }

    // ------------------------------------------------------------------
    // 旧路回退（KernelTakeover = false 时的完整旧行为）
    // ------------------------------------------------------------------

    private static void InstallLegacyWiring(Harmony harmony)
    {
        // prefix 负责「按宗法挑人」，postfix 负责「C21 最后一道否决」：
        // 门面挑不出而回退原版时，原版只看年龄与特质，不看性别。
        harmony.Patch(AccessTools.Method(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromRoyalClan)),
            prefix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(pick_king)),
            postfix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(veto_female_king)));

        // royal_clan_id 为 -1 时，原版不走 getKingFromRoyalClan，而是直接调这个函数用属性骰抓人。
        // 不接管它，「无王朝」阶段就仍然是掷骰决定王位。
        harmony.Patch(AccessTools.Method(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromLeaders)),
            prefix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(pick_from_leaders)));

        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.setKing)),
            prefix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(guard_legacy_set_king)),
            postfix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(on_set_king)));

        // 旧皇家氏族灭绝时原版会清 royal_clan_id；这里在每次检查后补回。
        harmony.Patch(AccessTools.Method(typeof(ai.behaviours.KingdomBehCheckKing), "execute"),
            postfix: new HarmonyMethod(typeof(KingdomSuccessionPatch), nameof(on_check_king)));
    }

    private static bool guard_legacy_set_king(Kingdom __instance, Actor __0, bool __1) =>
        __1 || __0 == null || SuccessionEffects.InTransaction(__instance, __0) ||
        PoliticalEligibility.CanHoldOffice(__0);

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
    /// P3 内核接管后本 veto 不再挂接——最终决策权在内核，不再有「原版先选、我们再否」。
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

    // ------------------------------------------------------------------
    // 两种模式共用
    // ------------------------------------------------------------------

    [Hotfixable]
    private static void on_set_king(Kingdom __instance, Actor pActor, bool pFromLoad)
    {
        try
        {
            TrackKingSet(__instance, pActor, pFromLoad);
        }
        catch (System.Exception e)
        {
            // 后置补丁出错只记日志：王已经立了，不能让异常抛回原版调用方。
            UnityEngine.Debug.LogWarning("[CN_Lineage] setKing 后置记录异常：" + e);
        }
    }

    private static void TrackKingSet(Kingdom __instance, Actor pActor, bool pFromLoad)
    {
        if (__instance == null || __instance.data == null) return;
        if (pActor == null || pActor.data == null) return;

        // 闸门拦截的调用不走原方法，王位没有真的易主；这里只给「确实即位」的人写快照。
        if (!__instance.hasKing() || __instance.king == null || __instance.king.data == null ||
            __instance.king.data.id != pActor.data.id) return;

        if (SuccessionEffects.ActiveCoupInProgress(__instance)) return;

        // 王位已落定：解除 Pending 的年度节流，下一轮绝嗣重新算。
        PatriarchalSystem.MarkKingdomForRetry(__instance);

        // 「曾即位」历史集合覆盖开国、读档恢复、直接 setKing 与内核事务；
        // 旧键只保留事实，不参与复位资格；每任身份与次数由账本分别保存。
        // 临时法统（旧档遗留）不算正常即位（方案 3.5），内核事务稍后由 Effects 补记。
        if (!PatriarchalSystem.IsProvisional(__instance))
        {
            SuccessionEffects.MarkReigned(__instance, pActor.data.id);
        }

        // 身份特质：王位真的易主才对齐国君（分则 T2.2）；临时法统由 SyncKing 自行挡掉。
        TraitLifecycle.SyncKing(__instance, pActor);

        __instance.data.set(DataS.last_king_id, pActor.data.id);
        __instance.data.set(DataS.last_king_father, KinUtils.GetFatherId(pActor));
        __instance.data.set(DataS.last_king_mother, KinUtils.GetMotherId(pActor));
        __instance.data.set(DataS.last_king_partner, KinUtils.GetPrimaryPartnerId(pActor));
        __instance.data.set(DataS.last_king_generation, pActor.data.generation);

        // D62：只有「临时法统之外、且合于法度」的在位者才更新宗祧锚点。
        // 临时摄理者若写进去，她就会变成下一任的血亲锚点，王朝再也回不到本性别血亲。
        // 内核接管下，事务里的立君都是内核按法度选出的，天然过这道门。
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
        // 内核接管下，事务期内 trySetRoyalClan 被抑制，这里只是空转，氏族由 Effects 写。
        if (PatriarchalSystem.IsProvisional(__instance)) return;

        PatriarchalSystem.EnsureDynasticInstitutions(__instance, pActor);
    }

    private static void on_check_king(Kingdom pKingdom)
    {
        try
        {
            if (pKingdom == null || !pKingdom.hasKing()) return;
            if (PatriarchalSystem.IsProvisional(pKingdom)) return;

            pKingdom.trySetRoyalClan();
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 检查后补皇家氏族异常：" + e);
        }
    }

    private static bool skip_shattered_crown()
    {
        return false;
    }
}
