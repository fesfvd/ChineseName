namespace Chinese_Name.utils;

using Chinese_Name.constants;

/// <summary>
/// 寿命两条新规则的纯逻辑（分则 T6.5 / §2.10，2026-11-20）：老死窗口与真实寿命夹取。
/// 补丁只做挂接与判定搬运，数值与曲线都在这里，Tools/sim 可直链。
/// 不引用 UnityEngine（用 System.Math），也不引用任何游戏类型。
/// </summary>
public static class LifespanRuleCore
{
    public static bool IsValidLifespan(float lifespan)
    {
        return lifespan > 0f && !float.IsInfinity(lifespan);
    }

    public static double RetirementAge(float lifespan, double willingness)
    {
        return System.Math.Ceiling(lifespan * (0.90 + 0.10 * willingness));
    }

    public static double RetirementWillingness(long actorId)
    {
        // SplitMix64 尾混合：用固定致仕用途种子打散顺序分配的人物 ID。
        unchecked
        {
            ulong x = (ulong)actorId + 0xD1B54A32D192ED03UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            x ^= x >> 31;
            return (x >> 11) * (1.0 / 9007199254740992.0);
        }
    }

    /// <summary>真实寿命开关（读 LineageRules.REALISTIC_LIFESPAN，补丁不直接碰规则层）。</summary>
    public static bool RealisticEnabled
    {
        get { return LineageRules.REALISTIC_LIFESPAN; }
    }

    /// <summary>
    /// 写实寿命只管四个可玩人形种族（human / elf / orc / dwarf）。原版 ActorAsset.is_humanoid
    /// 标的是冷族、亡灵、法师、恶魔、土匪这类「人形怪」，四个文明种族反而没有这个标记
    /// （ActorAssetLibrary.cs:6195-7775），不能拿它当判据；矮人局实测寿命基因 100 没被夹。
    /// 动物文明（civ_cat 等）与怪物保持原寿命。
    /// </summary>
    public static bool IsRealisticSpecies(string pKingdomIdCivilization)
    {
        if (string.IsNullOrEmpty(pKingdomIdCivilization)) return false;
        return pKingdomIdCivilization == "human" || pKingdomIdCivilization == "elf"
            || pKingdomIdCivilization == "orc" || pKingdomIdCivilization == "dwarf";
    }

    /// <summary>人形亚种的寿命夹取：低于下限抬到下限，高于上限压到上限，其余不动。</summary>
    public static float ClampLifespan(float pValue)
    {
        if (pValue < LineageRules.REALISTIC_LIFESPAN_MIN) return LineageRules.REALISTIC_LIFESPAN_MIN;
        if (pValue > LineageRules.REALISTIC_LIFESPAN_MAX) return LineageRules.REALISTIC_LIFESPAN_MAX;
        return pValue;
    }

    /// <summary>
    /// 老死概率（分则 T6.5）：lifespan 以内 0；[lifespan, lifespan×(1+GRACE)] 内按幂曲线；
    /// 到硬上限必死（1）。原版 sigmoid 在 r=1 时就有 0.08，长局里人人活到 1.36 × 寿命。
    /// </summary>
    public static float DeathChance(float pAge, float pLifespan)
    {
        if (pLifespan <= 0f) return 0f;
        if (pAge <= pLifespan) return 0f;

        float hard = pLifespan * (1f + LineageRules.OLD_AGE_GRACE);
        if (pAge >= hard) return 1f;

        float span = hard - pLifespan;
        if (span <= 0f) return 1f;

        float t = (pAge - pLifespan) / span;
        return (float)System.Math.Pow(t, LineageRules.OLD_AGE_CURVE_POWER);
    }
}
