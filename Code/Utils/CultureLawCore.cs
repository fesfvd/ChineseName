using Chinese_Name.constants;

namespace Chinese_Name.utils;

/// <summary>
/// 文化接管的判据（宪法 2.6、2.9，D164/D176）。纯逻辑：不引用任何游戏类型，Tools/sim 直链本文件。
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

    /// <summary>父系法度文化必须携带的兵役特质（宪法 2.9.1，原版 id）。</summary>
    public const string CONSCRIPTION_MALE_ONLY = "conscription_male_only";

    /// <summary>女兵优先特质（宪法 2.9.1）：父系与平权文化都不得携带。</summary>
    public const string CONSCRIPTION_FEMALE_ONLY = "conscription_female_only";

    /// <summary>
    /// 必须剥离的文化特质清单（2.6.4）：生产侧按这份清单逐个摘，测试侧按 ShouldStrip 判。
    /// 要加一种，只改这里——两边同时生效，测试不会与线上分叉。
    /// </summary>
    public static readonly string[] StrippableTraitIds = { MATRIARCHY };

    /// <summary>
    /// 这个文化特质是否必须在新建、读档与年度巡检时移除（2.6.4）。
    /// 只认 matriarchy；patriarchy 与其余六项原版风味特质一律保留。
    /// </summary>
    public static bool ShouldStrip(string pTraitId)
    {
        if (string.IsNullOrEmpty(pTraitId)) return false;
        for (int i = 0; i < StrippableTraitIds.Length; i++)
        {
            if (StrippableTraitIds[i] == pTraitId) return true;
        }
        return false;
    }

    /// <summary>
    /// 这个种族是否该用「平权」文化（2.6.2）。直接复用 EQUAL_SUCCESSION_SPECIES，
    /// 用同一份清单：法度判定与可见文化必须是同一份事实源。
    /// </summary>
    public static bool IsEqualCultureSpecies(string pSpeciesId)
    {
        return !string.IsNullOrEmpty(pSpeciesId) && LineageRules.EQUAL_SUCCESSION_SPECIES.Contains(pSpeciesId);
    }

    /// <summary>
    /// 该种族的文化应携带的兵役特质（宪法 2.9.1、2.9.2）：非平权种族为男性参军优先，
    /// 平权种族两条都不带（null）。未知种族按父系处理，与 ResolveGenderMode 同一条缺省。
    /// </summary>
    public static string ConscriptionTraitFor(string pSpeciesId)
    {
        return IsEqualCultureSpecies(pSpeciesId) ? null : CONSCRIPTION_MALE_ONLY;
    }
}
