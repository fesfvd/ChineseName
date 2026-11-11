using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 五服别族。
///
/// 满员别支是「没位置了」的被动分家；这里是礼制分家：
/// 旁支距始祖满五世，就不再与大宗同宗，另立小宗。
///
/// 触发点放在宗子更替，而不是每年扫描全族：
/// 五服是随代际推进的，宗子换代时检查一次最自然，也天然限流。
/// 每次更替最多分出一支（PatriarchalConfig.MaxBranchSplitPerChief）。
/// </summary>
public class ClanBranchSplitPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ClanBranchSplitPatch));
        harmony.Patch(AccessTools.Method(typeof(Clan), nameof(Clan.setChief)),
            postfix: new HarmonyMethod(GetType(), nameof(on_chief_set)));
    }

    /// <summary>
    /// 只转发：宗子一就任就问门面「该不该分出小宗」。
    /// 世数、直系证明、满员停止、建族失败不动人，全在 PatriarchalSystem 里。
    /// </summary>
    [Hotfixable]
    [HarmonyAfter(nameof(ClanSuccessionPatch))]
    private static void on_chief_set(Clan __instance, Actor pActor)
    {
        try
        {
            SettleClanSplit(__instance, pActor);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 分宗检查异常：" + e);
        }
    }

    private static void SettleClanSplit(Clan __instance, Actor pActor)
    {
        if (__instance == null || __instance.data == null) return;
        if (pActor == null || pActor.isRekt() || pActor.data == null) return;

        // 这里**不能**再用 __instance.getChief() != pActor 做守卫。
        // setChief 的 postfix 跑完之前，Clan.data.chief 未必已经指到新宗子（原版内部
        // 还会走一段选中逻辑），守卫一旦不成立就整段静默跳过——Q1「上千人的大族
        // 一支都没分出去」正是这么来的。postfix 的 pActor 参数本身就是新任宗子，
        // 离任（setChief(null)）在上面的空值检查里已经挡掉了。

        // 摄理不分宗（D58/P4）：五服的世数与直系证明只对合法宗子成立。
        // 女性在父系/母系法度下不是合法宗子；NoChief 时原版挑的男性尊长也只是摄理。
        // 两个 postfix 的执行顺序不保证，所以 IsActingChief 同时看 NoChief 标记与
        // acting_chief_id（Whoever 先跑都能拦住）。
        if (pActor.data.sex == ActorSex.Female &&
            !PatriarchalSystem.SexMatchesLaw(
                PatriarchalSystem.ResolveClanGender(__instance, pActor), true))
        {
            return;
        }
        if (PatriarchalSystem.IsActingChief(__instance, pActor)) return;

        PatriarchalSystem.TrySplitBranches(__instance);
    }
}
