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
    private static void on_chief_set(Clan __instance, Actor pActor)
    {
        if (__instance == null || __instance.data == null) return;
        if (pActor == null || pActor.isRekt() || pActor.data == null) return;

        // 只处理「就任」，不处理 setChief(null) 的离任
        if (__instance.getChief() != pActor) return;

        // 摄理不分宗（D58）：五服的世数与直系证明只对合法宗子成立，
        // 女性摄理者就任不该把族拆开。
        if (pActor.data.sex == ActorSex.Female) return;

        PatriarchalSystem.TrySplitBranches(__instance);
    }
}
