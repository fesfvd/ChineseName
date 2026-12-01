using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.traits;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 伴侣关系落地时记两件事：
///   1. 女性的夫族（女性终身不改姓，只记归属）；
///   2. 双方的「发妻/发夫」——只记第一次，后续换伴侣不覆盖，嫡庶才有区分意义。
/// 首位正式伴侣只在真实结伴事件确立；setLover 还用于读档恢复，不具有历史取证效力。
/// </summary>
public class MarriagePatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(MarriagePatch));
        var becomeLovers = AccessTools.Method(typeof(Actor), nameof(Actor.becomeLoversWith));
        if (Harmony.GetPatchInfo(becomeLovers)?.Owners.Contains(harmony.Id) != true)
            harmony.Patch(becomeLovers, postfix: new HarmonyMethod(GetType(), nameof(on_become_lovers)));

        var canFallInLove = AccessTools.Method(typeof(Actor), nameof(Actor.canFallInLoveWith));
        if (Harmony.GetPatchInfo(canFallInLove)?.Owners.Contains(harmony.Id) != true)
            harmony.Patch(canFallInLove, postfix: new HarmonyMethod(GetType(), nameof(on_can_fall_in_love_with)));
    }

    /// <summary>
    /// 血亲禁婚（宪法 8.7、D150）。等原版门全部通过（年龄、生育、物种、无伴侣、非同 family）
    /// 之后再问一次纯逻辑：只有这最后一步是我们加的，命中即把结果改回 false。
    /// 判定用派生缓存（按 KinGraph.Revision 失效），不写任何数据键，旧档无需迁移。
    /// </summary>
    private static void on_can_fall_in_love_with(Actor __instance, Actor pTarget, ref bool __result)
    {
        if (!__result) return;
        if (!PatriarchalSystem.KinshipMarriageBan) return;
        if (!LineageLedger.WorldReady) return;
        if (__instance == null || __instance.data == null) return;
        if (pTarget == null || pTarget.data == null) return;

        MarriageBanIndex index = MarriageBanIndex.For(
            LineageLedger.Graph, PatriarchalSystem.MarriageBanMaxDistance);
        if (index.Decide(__instance.data.id, pTarget.data.id) == MarriageVerdict.Forbidden)
        {
            __result = false;
        }
    }

    private static void on_become_lovers(Actor __instance, Actor __0)
    {
        RecordMarriage(__instance, __0);
        RecordMarriage(__0, __instance);
        // 成婚即授婚姻身份（分则 T1.8）：新郎的门第 / 国君之位决定新娘是命妇还是国夫人。
        TraitLifecycle.SyncCouple(__instance, __0);
    }

    private static void RecordMarriage(Actor __instance, Actor pActor)
    {
        if (__instance == null || __instance.data == null) return;
        if (pActor == null || pActor.data == null) return;

        if (KinUtils.GetPrimaryPartnerId(__instance) < 0L)
        {
            __instance.data.set(DataS.primary_partner_id, pActor.data.id);
            __instance.data.set(DataS.primary_partner_evidence_version, 1);
        }

        if (__instance.data.sex == ActorSex.Female && pActor.data.sex == ActorSex.Male)
        {
            long clan_id = pActor.hasClan() ? pActor.clan.getID() : -1L;
            __instance.data.set(DataS.spouse_clan_id, clan_id);
        }

        // 氏族档案的族际关系（D151）：两族之间记一条带年份的婚姻边，供往昔氏族目录查询。
        // 同族内部通婚不记（没有「族际」关系可言）；无族者不记。重复调用由账本去重。
        if (LineageLedger.WorldReady && __instance.hasClan() && pActor.hasClan())
        {
            long clan_a = __instance.clan.getID();
            long clan_b = pActor.clan.getID();
            if (clan_a >= 0L && clan_b >= 0L && clan_a != clan_b)
            {
                LineageLedger.RecordClanMarriage(clan_a, clan_b, __instance.data.id, pActor.data.id);
            }
        }
    }
}
