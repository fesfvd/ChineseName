using Chinese_Name.constants;

namespace Chinese_Name.utils;

/// <summary>
/// 文化接管的两条判据（宪法 2.6、D164）。纯逻辑：不引用任何游戏类型，Tools/sim 直链本文件。
///
/// 接管要解决的是「法度的一部分来自可在运行期被随机改写的文化特质」：
/// 文化一旦抽到 matriarchy，整个王国就按母系继承，而男性前任没有女系锚点，
/// 合法继承人恒为 0（莋国案）。法度改由种族唯一判定（2.4.1 不动），文化只留可见形态。
/// 注意只剥 matriarchy：其余 succession 组特质只影响原版城主偏好与叛乱门槛，剥掉属无谓连带改动。
/// </summary>
public static class CultureLawCore
{
    /// <summary>母系文化特质的原版 id。</summary>
    public const string MATRIARCHY = "matriarchy";

    /// <summary>
    /// 这个文化特质是否必须在新建、读档与年度巡检时移除（2.6.4）。
    /// 只认 matriarchy；patriarchy 与其余六项原版风味特质一律保留。
    /// </summary>
    public static bool ShouldStrip(string pTraitId)
    {
        return pTraitId != null && pTraitId == MATRIARCHY;
    }

    /// <summary>
    /// 这个种族是否该用「平权」文化（2.6.2）。直接复用 EQUAL_SUCCESSION_SPECIES，
    /// 用同一份清单：法度判定与可见文化必须是同一份事实源。
    /// </summary>
    public static bool IsEqualCultureSpecies(string pSpeciesId)
    {
        return !string.IsNullOrEmpty(pSpeciesId) && LineageRules.EQUAL_SUCCESSION_SPECIES.Contains(pSpeciesId);
    }
}
