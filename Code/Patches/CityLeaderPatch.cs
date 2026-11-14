using System;
using ai.behaviours;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 太守任命的唯一挂接（宪法 2.7、v1.28）：在 CityBehCheckLeader.execute 之前由宗法内核先算。
///
/// 接管范围只有「谁当太守」：checkLeaderClan 里的建族交给 ClanFoundingPatch 的成年单入口，
/// setLeader 的 profession / addRuler / 忠诚变化仍由原版方法完成，不在这里复制一份。
/// 关闭开关即整段放行，回到原版任选（2.7.7）。
/// </summary>
public class CityLeaderPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(CityLeaderPatch));
        harmony.Patch(
            AccessTools.Method(typeof(CityBehCheckLeader), nameof(CityBehCheckLeader.execute)),
            prefix: new HarmonyMethod(GetType(), nameof(before_check_leader)));
    }

    private static bool before_check_leader(City pCity)
    {
        if (!PatriarchalSystem.MagistrateTakeover) return true;
        if (pCity == null || pCity.data == null || pCity.kingdom == null) return true;

        try
        {
            // 在位者合资格时放行原版：checkLeaderClan 还要替无族太守立族（2.7.6），
            // checkFindLeader 见城主已在位会自己早退，不会把宗法选的人换掉。
            return MagistrateService.Maintain(pCity);
        }
        catch (Exception pException)
        {
            // 失败要放行原版：宁可这一帧回到原版任选，也不要把城守永久卡空。
            UnityEngine.Debug.LogWarning("[CN_Lineage] 太守任命异常（" + pCity.name + "）：" + pException);
            return true;
        }
    }
}