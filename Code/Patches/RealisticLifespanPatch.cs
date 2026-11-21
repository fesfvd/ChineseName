using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 真实寿命开关（2026-11-20 用户裁决）。
///
/// 原版亚种的 lifespan 来自染色体里随机抽到的 lifespan 基因（5 / 20 / 50 / 100 求和），
/// 上帝造种族时可能掷出寿命 5 的「人」或寿命 150 的精灵。开关打开后，四个可玩人形种族
/// （human / elf / orc / dwarf）的 lifespan 在重算完基因后夹到 [70, 85]，种族之间寿命同档。
/// 判据不是 asset.is_humanoid——那个标记只给冷族/亡灵/法师/恶魔/土匪，见 LifespanRuleCore。
///
/// 挂在 Subspecies.recalcBaseStats：造新种（newSpecies 末尾 :61）、读档、加特质、
/// 基因突变、改性别比例都走它，一处收口；旧档不需要迁移——下次重算即生效。
/// 配置回调 SetRealisticLifespan 切换时调 Refresh()，让当前世界的每个亚种立刻重算。
/// </summary>
public class RealisticLifespanPatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(RealisticLifespanPatch)).Patch(
            AccessTools.Method(typeof(Subspecies), "recalcBaseStats"),
            postfix: new HarmonyMethod(GetType(), nameof(Postfix)));
    }

    private static void Postfix(Subspecies __instance)
    {
        if (!LifespanRuleCore.RealisticEnabled) return;
        if (__instance == null || __instance.data == null) return;

        ActorAsset asset = __instance.getActorAsset();
        if (asset == null || !LifespanRuleCore.IsRealisticSpecies(asset.kingdom_id_civilization)) return;

        float value = __instance.base_stats["lifespan"];
        if (value <= 0f) return;

        float clamped = LifespanRuleCore.ClampLifespan(value);
        if (clamped != value)
        {
            __instance.base_stats["lifespan"] = clamped;
        }
    }

    /// <summary>开关切换后让当前世界所有亚种重算一次（含把成员标脏重读 stats）。</summary>
    internal static void Refresh()
    {
        if (World.world == null || World.world.subspecies == null) return;
        var list = World.world.subspecies.list;
        if (list == null) return;
        for (int i = 0; i < list.Count; i++)
        {
            Subspecies subspecies = list[i];
            if (subspecies == null || subspecies.data == null) continue;
            subspecies.genesChangedEvent();
        }
    }
}
