using System.Reflection;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 老死窗口（2026-11-20 用户裁决：基准人类约八十岁寿终）。
///
/// 原版过了 lifespan 就用固定 sigmoid（Actor.cs:5694），r=1 时仍有 8% 概率，
/// 长局里普遍活到 1.36 × 寿命（save2 实测均值 101.7 / 寿命 75 = 一百岁）。
/// 这里整体接管：lifespan 以内不判；[lifespan, lifespan×(1+GRACE)] 内按幂曲线加速；
/// 到硬上限必死。比例制，所以精灵 150 → 150–162，不写死八十岁。
///
/// getHitFullHealth 是 internal（Actor.cs:6122），模组里只能反射调用。
/// </summary>
public class OldAgeDeathPatch : IPatch
{
    private static MethodInfo _hit_full_health;

    public void Initialize()
    {
        _hit_full_health = AccessTools.Method(typeof(Actor), "getHitFullHealth",
            new[] { typeof(AttackType) });

        Harmony harmony = new Harmony(nameof(OldAgeDeathPatch));
        var target = AccessTools.Method(typeof(Actor), "checkNaturalDeath");
        if (Harmony.GetPatchInfo(target)?.Owners.Contains(harmony.Id) == true) return;
        harmony.Patch(target, prefix: new HarmonyMethod(GetType(), nameof(Prefix)));
    }

    /// <summary>返回 false = 跳过原方法，结果由 __result 给出。</summary>
    private static bool Prefix(Actor __instance, ref bool __result)
    {
        __result = false;
        if (__instance == null || __instance.data == null) return false;

        // 三道原版门照旧：法律没开、长生不死、没有寿命值 → 都不判。
        if (!WorldLawLibrary.world_law_old_age.isEnabled()) return false;
        if (__instance.hasTrait("immortal")) return false;
        float lifespan = __instance.stats["lifespan"];
        if (!LifespanRuleCore.IsValidLifespan(lifespan)) return false;

        float age = __instance.getAge();
        if (age <= lifespan) return false;

        float chance = LifespanRuleCore.DeathChance(age, lifespan);
        if (chance < 1f && !Randy.randomChance(chance)) return false;

        if (_hit_full_health != null)
        {
            _hit_full_health.Invoke(__instance, new object[] { AttackType.Age });
            __result = true;
        }
        return false;
    }
}
