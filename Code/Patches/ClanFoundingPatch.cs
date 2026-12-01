using Chinese_Name.constants;
using Chinese_Name.debug;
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
///
/// 宪法 8.3.7（单入口）：原版那三条 newClan 路径也不得绕过礼制。无族国王不会再被
/// 原版直接立成根氏族（苗修贤案的根因），而是先归宗/入别支；太祖/补立资格与在任太守资格独立。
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

        // 建族单入口（宪法 8.3.7）：所有 newClan 都先问礼制。
        // 女性不得新建氏族；有本宗/别支者应先归宗；根族另核太祖/补立或在任太守资格。
        // FoundSubline 由 postfix 补写宗支键：prefix 里再调一次 newClan 会递归，
        // 而且原方法被 prefix 取消后 postfix 仍会跑，重复处理同一个新族。
        harmony.Patch(AccessTools.Method(typeof(ClanManager), nameof(ClanManager.newClan)),
            prefix: new HarmonyMethod(GetType(), nameof(before_new_clan)),
            postfix: new HarmonyMethod(GetType(), nameof(after_new_clan)));
    }

    // 原版调用方（无族国王/城主/开文明）不知道宗支键：prefix 只记下「这次是别子立小宗」，
    // 等原版 newClan 真正建出族后，postfix 再写 parent/tier/支名。不用 prefix 里递归
    // 调 newClan，因为 Harmony 在原方法被 prefix 跳过时仍会执行 postfix。
    private static long _pendingSublineFounderId = -1L;
    private static long _pendingSublineOriginId = -1L;

    /// <summary>
    /// 建族单入口（宪法 8.3.7）：原版的「无族国王 / 无族城主 / 开文明」三条路径、
    /// 以及本模组自己的立族与分宗，全都从这里过一遍 DecideClanFounding。
    ///   · 归宗 / 入别支：这里直接改族籍并取消建族（国王顺手重设皇家氏族）；
    ///   · 别子立小宗：放行原版建族，postfix 写宗支键（tier 2 + parent + 支名）；
    ///   · 立根族：太祖/补立资格或实际在任太守，仍受成年、男性等硬门约束；
    ///   · 其余：取消，保持无族（宪法 8.2.4 允许国王无族）。
    /// </summary>
    private static bool before_new_clan(Actor pFounder, ref Clan __result)
    {
        // 每次建族都先清路由；上一次的原版 newClan 失败时 postfix 可能没跑到。
        ClearPendingSubline();

        try
        {
            // 礼制内部建族（五服分宗、别子立族）已经在 PatriarchalSystem 里过过宪法，
            // 这里再按软水位裁决一次会把它判成归宗、把原族当结果返回，
            // 调用方随即把原族写成自己的小宗（存档 7 天水镇范氏案）。直接放行。
            if (PatriarchalSystem.CeremonialFoundingInProgress) return true;

            if (pFounder == null || pFounder.data == null) return true;

            // 还没有王国的建族（世界首个文明、无主城邦）没有可依的礼制：8.3.6 允许延后，
            // 这里放行原版建族，等有王国后由成年结算与皇家氏族重设归位。
            if (!pFounder.hasKingdom() || pFounder.kingdom == null) return true;

            Clan origin;
            Clan branch;
            ResolveFoundingEvidence(pFounder, out origin, out branch);

            ClanFoundingDecision decision = PatriarchalSystem.EvaluateClanFounding(pFounder,
                origin, branch);

            switch (decision.Kind)
            {
                case ClanFoundingDecisionKind.JoinOrigin:
                    return JoinClanInstead(pFounder, origin, ref __result);

                case ClanFoundingDecisionKind.JoinBranch:
                    return JoinClanInstead(pFounder, branch, ref __result);

                case ClanFoundingDecisionKind.FoundSubline:
                    // 放行原版建族；postfix 用这组路由证据补写宗支键，避免它落成 tier=1。
                    _pendingSublineFounderId = pFounder.data.id;
                    _pendingSublineOriginId = origin == null ? -1L : origin.getID();
                    return true;

                case ClanFoundingDecisionKind.FoundNew:
                    return true;

                default:
                    __result = null;
                    return false;
            }
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 建族闸门异常，取消本次建族：" + e);
            __result = null;
            return false;
        }
    }

    /// <summary>
    /// 原版 newClan 建成后补写别子小宗的宗支键。只在 prefix 记下 FoundSubline 时生效；
    /// 写键用 KinUtils 的单一入口，和本模组自己的立族/分宗共用同一口径。
    /// </summary>
    private static void after_new_clan(Clan __result, Actor pFounder, bool __runOriginal)
    {
        // 本次未执行建族时，即使归宗者就是旧始祖，也不能重记立族。
        if (!__runOriginal)
        {
            ClearPendingSubline();
            return;
        }
        long founder_id = _pendingSublineFounderId;
        long origin_id = _pendingSublineOriginId;

        // 氏族档案（D151）：执行标记已排除归宗，再核对结果始祖才记本次立族年。
        if (LineageLedger.WorldReady && __result != null && __result.data != null
            && pFounder != null && pFounder.data != null
            && __result.data.founder_actor_id == pFounder.data.id)
        {
            try
            {
                ClanRecord record = LineageLedger.EnsureClan(__result, pFounder.data.id, pFounder.getName(), true);
                if (record != null && origin_id >= 0L)
                {
                    LineageLedger.RecordClanParent(__result.getID(), origin_id);
                }
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 建族档案记录失败：" + e);
            }
        }

        if (founder_id < 0L) return;

        ClearPendingSubline();

        try
        {
            if (__result == null || __result.data == null) return;
            if (pFounder == null || pFounder.data == null || pFounder.data.id != founder_id) return;

            Clan origin = origin_id >= 0L ? World.world.clans.get(origin_id) : null;
            if (origin == null || origin.data == null || origin.isRekt()) return;

            // 自环防御：若原版/别的补丁把本宗又当成了新族，宁可这次不写。
            if (__result == origin || __result.getID() == origin.getID()) return;

            KinUtils.BindBranchClan(origin, __result, pFounder.data.generation);
            KinUtils.RenameAsBranch(__result, pFounder, origin);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 别子小宗补写宗支键失败：" + e);
        }
    }

    private static void ClearPendingSubline()
    {
        _pendingSublineFounderId = -1L;
        _pendingSublineOriginId = -1L;
    }

    /// <summary>不走新建：直接并入已有氏族，并取消本次 newClan。</summary>
    private static bool JoinClanInstead(Actor pFounder, Clan pTarget, ref Clan __result)
    {
        if (pTarget == null || pTarget.data == null) return true;

        Clan previous = pFounder.clan;
        pFounder.setClan(pTarget);
        PatriarchalSystem.InvalidateClanMemberCount(previous);
        PatriarchalSystem.InvalidateClanMemberCount(pTarget);
        __result = pTarget;

        // 原版 newClan 内置了「国王建族后重设皇家氏族」，我们取消了建族，要自己补。
        if (pFounder.isKing() && pFounder.kingdom != null)
        {
            pFounder.kingdom.trySetRoyalClan();
        }

        return false;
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
        // 与 ActorAgeNamePatch 同挂 updateAge。全表每人每年都进这里，但真正要判立族的
        // 只有「成年、文明、无族、从没入过族」那一小撮，所以先过一道廉价判定再开探针。
        try
        {
            if (!NeedsClanFoundingSettlement(__instance)) return;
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

    /// <summary>只有这一小撮人要判立族；判定单列一处，探针与结算共用。</summary>
    private static bool NeedsClanFoundingSettlement(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return false;
        if (!pActor.isSapient()) return false;
        if (pActor.hasClan()) return false;

        pActor.data.get(DataS.ever_clan, out int ever, 0);
        if (ever != 0) return false;

        if (!pActor.isAdult()) return false;
        // 氏族是文明建制。
        return pActor.hasKingdom() && pActor.kingdom != null && pActor.kingdom.isCiv();
    }

    private static void SettleClanFounding(Actor __instance)
    {
        if (!NeedsClanFoundingSettlement(__instance)) return;

        Actor father = KinUtils.GetFather(__instance);

        // 廉价短路：父已亡且没有本宗记录，就没有可依附的宗。
        // 例外：开国君主（无父可考）必须放行到宪法判定，否则原版立族被拦后
        // 他会一直无族。在任无族太守另由原版 checkLeaderClan 的单入口结算。
        __instance.data.get(DataS.origin_clan, out long stored_origin, -1L);
        bool may_found_root = __instance.isKing() && __instance.hasKingdom() &&
                              __instance.kingdom != null && __instance.kingdom.isCiv();
        if (stored_origin < 0L && !KinUtils.IsAvailable(father) && !may_found_root) return;

        Clan origin;
        Clan branch;
        ResolveFoundingEvidence(__instance, out origin, out branch);

        // 「归宗 → 入别支 → 别子立族」的顺序与性别门禁都在宪法里，
        // 这里只把「本宗」「别支」两份证据递进去，再照判下来的结果办。
        ClanFoundingDecision decision = PatriarchalSystem.EvaluateClanFounding(__instance,
            origin, branch);

        switch (decision.Kind)
        {
            case ClanFoundingDecisionKind.JoinOrigin:
                __instance.setClan(origin);
                PatriarchalSystem.InvalidateClanMemberCount(origin);
                break;

            case ClanFoundingDecisionKind.JoinBranch:
                __instance.setClan(branch);
                PatriarchalSystem.InvalidateClanMemberCount(branch);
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

    /// <summary>
    /// 立族证据：归宗目标（本宗）与别支。只读出生时固化的证据；旧档无证据时按
    /// 「父在随父、否则随母」的保守分支。性别与资格门禁一律交给宪法判定。
    /// </summary>
    private static void ResolveFoundingEvidence(Actor pActor, out Clan pOrigin,
        out Clan pBranch)
    {
        pOrigin = null;
        pBranch = null;
        if (pActor == null || pActor.data == null) return;

        Actor father = KinUtils.GetFather(pActor);
        Actor mother = KinUtils.GetMother(pActor);

        // 只读出生时固化的证据；旧档无证据时按父在随父、否则随母的保守分支，
        // 且女性不得据此立新族（性别法未知时按男性门禁处理）。
        LineageContext context;
        Actor line_parent;
        if (PatriarchalContextResolver.TryResolveExisting(pActor, out context))
        {
            line_parent = father != null && father.data.id == context.LineParentId ? father
                        : mother != null && mother.data.id == context.LineParentId ? mother
                        : null;
        }
        else
        {
            line_parent = KinUtils.IsAvailable(father) ? father : mother;
        }

        if (KinUtils.IsAvailable(line_parent) && line_parent.hasClan()) pOrigin = line_parent.clan;
        if (pOrigin == null) pOrigin = LoadClan(pActor.data, DataS.origin_clan);

        pBranch = pOrigin == null ? null : LoadClan(pOrigin.data, DataS.branch_clan);
    }

    private static Clan FoundClan(Actor pFounder, Clan pOrigin)
    {
        if (!pFounder.hasKingdom()) return null;

        // 宪法已判「别子立族」，闸门不得二次裁决（与 PatriarchalSystem.Split 同口径）。
        Clan founded;
        PatriarchalSystem.BeginCeremonialFounding();
        try
        {
            founded = World.world.clans.newClan(pFounder, true);
        }
        finally
        {
            PatriarchalSystem.EndCeremonialFounding();
        }

        if (founded == null || founded.data == null) return null;

        // 防御：若闸门仍把建族拦成归宗，newClan 会返回原族；此时写宗支键会把原族
        // 改成自己的小宗，宁可这次不立族。
        if (pOrigin != null && (founded == pOrigin || founded.getID() == pOrigin.getID()))
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 立族被驳回（newClan 返回本宗），本次不立族：" +
                (pOrigin.data == null ? "?" : pOrigin.data.name));
            return null;
        }

        // 宗支 5 键只在 KinUtils.BindBranchClan 一处写（立族与分宗共用同一口径）。
        if (pOrigin != null)
        {
            KinUtils.BindBranchClan(pOrigin, founded, pFounder.data.generation);
            KinUtils.RenameAsBranch(founded, pFounder, pOrigin);
        }

        return founded;
    }

    private static Clan LoadClan(object pData, string pKey)
    {
        long id = -1L;

        if (pData is BaseSystemData data)
        {
            data.get(pKey, out id, -1L);
        }

        // 取族收口到 KinUtils.LoadClan：本文件旧副本漏了 clan != null 判，origin_clan
        // 指向已被原版 removeObject 抹掉的族时直接解引用 isRekt()（B1）。
        return KinUtils.LoadClan(id);
    }
}
