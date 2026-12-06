using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>宪法 2.9.8：在城镇原有的一次募兵机会内择人。</summary>
public sealed class CityRecruitmentPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        var harmony = new Harmony(nameof(CityRecruitmentPatch));
        harmony.Patch(AccessTools.Method(typeof(City), "tryToMakeWarrior", new[] { typeof(Actor) }),
            prefix: new HarmonyMethod(typeof(CityRecruitmentPatch), nameof(ChooseRecruit)),
            postfix: new HarmonyMethod(typeof(CityRecruitmentPatch), nameof(ContinueCivilianJob)));
        _initialized = true;
    }

    private static void ChooseRecruit(City __instance, ref Actor __0, out bool __state)
    {
        __state = false;
        if (!__instance.checkCanMakeWarrior(__0)) return;

        Actor first = null;
        Actor second = null;
        int eligible = 0;
        foreach (Actor resident in __instance.units)
        {
            if (resident == null || resident == __0 || resident.city != __instance ||
                resident.isRekt() || !resident.isAlive() || resident.getProfession() != UnitProfession.Unit ||
                resident.current_tile == null || !resident.isInCityIsland() || !resident.canWork() ||
                !__instance.checkCanMakeWarrior(resident))
                continue;

            // 从合格居民中等概率留两人，避免为全城计算军力。
            eligible++;
            int slot = eligible <= 2 ? eligible - 1 : Randy.randomInt(0, eligible);
            if (slot == 0) first = resident;
            if (slot == 1) second = resident;
        }

        if (first == null) return;
        Actor winner = __0;
        decimal best = ReadStrength(__0);
        Consider(first, ref winner, ref best);
        Consider(second, ref winner, ref best);
        if (winner == __0) return;
        __0 = winner;
        __state = true;
    }

    private static void Consider(Actor candidate, ref Actor winner, ref decimal best)
    {
        if (candidate == null) return;
        decimal strength = ReadStrength(candidate);
        if (strength <= best) return;
        winner = candidate;
        best = strength;
    }

    private static decimal ReadStrength(Actor actor)
    {
        if (actor.isStatsDirty()) MilitaryOfficerService.RefreshStats(actor);
        return SoldierStrength.TryRead(actor, out decimal strength) ? strength : -1;
    }

    // 原版返回值表示找工者是否已入伍。替补已入伍时，找工者仍需分配民职。
    private static void ContinueCivilianJob(bool __state, ref bool __result)
    {
        if (__state) __result = false;
    }
}
