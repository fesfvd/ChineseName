using Chinese_Name.constants;
using Chinese_Name.utils;

namespace SuccessionSim
{
    /// <summary>
    /// 生育与寿命规则推演（分则 T5.8/T5.9/T6.1/T6.2/T6.5）：只测纯逻辑的档位映射、保底表与死亡曲线，
    /// 不测补丁挂接与游戏内触发（那两处靠实机守）。
    /// </summary>
    internal static partial class Program
    {
        private static void RunFertilityRule()
        {
            RankPrecedence();
            RankFromClan();
            RoundTripTraitIds();
            FloorTable();
            FloorStopsAtWindow();
            DeathInsideLifespanIsZero();
            DeathAtHardCapIsCertain();
            DeathCurveMidpoint();
            ClampLifespanBounds();
        }

        private static void RankPrecedence()
        {
            Check("生育档·无身份为无", FertilityRuleCore.RankOf(false, false, false) == FertilityRuleCore.None);
            Check("生育档·命妇下", FertilityRuleCore.RankOf(true, false, false) == FertilityRuleCore.Low);
            Check("生育档·命妇上", FertilityRuleCore.RankOf(false, true, false) == FertilityRuleCore.High);
            Check("生育档·国夫人", FertilityRuleCore.RankOf(false, false, true) == FertilityRuleCore.Queen);
            Check("生育档·国夫人优先于命妇", FertilityRuleCore.RankOf(true, true, true) == FertilityRuleCore.Queen);
            Check("生育档·上档优先于下档", FertilityRuleCore.RankOf(true, true, false) == FertilityRuleCore.High);
        }

        private static void RankFromClan()
        {
            Check("生育档·皇家为上档", FertilityRuleCore.RankOfClan(true, false, false) == FertilityRuleCore.High);
            Check("生育档·卿族为上档", FertilityRuleCore.RankOfClan(false, true, false) == FertilityRuleCore.High);
            Check("生育档·望族为下档", FertilityRuleCore.RankOfClan(false, false, true) == FertilityRuleCore.Low);
            Check("生育档·无门第为无", FertilityRuleCore.RankOfClan(false, false, false) == FertilityRuleCore.None);
        }

        private static void RoundTripTraitIds()
        {
            Check("生育档·无档无特质", FertilityRuleCore.TraitIdOf(FertilityRuleCore.None) == null);
            Check("生育档·下档特质", FertilityRuleCore.TraitIdOf(FertilityRuleCore.Low) == TraitIds.CONSORT);
            Check("生育档·上档特质", FertilityRuleCore.TraitIdOf(FertilityRuleCore.High) == TraitIds.CONSORT_HIGH);
            Check("生育档·国夫人特质", FertilityRuleCore.TraitIdOf(FertilityRuleCore.Queen) == TraitIds.CONSORT_QUEEN);
        }

        private static void FloorTable()
        {
            Check("生育保底·无档不保底", FertilityRuleCore.OffspringFloor(FertilityRuleCore.None, 30) == 0);
            Check("生育保底·下档 3", FertilityRuleCore.OffspringFloor(FertilityRuleCore.Low, 30) == 3);
            Check("生育保底·上档 4", FertilityRuleCore.OffspringFloor(FertilityRuleCore.High, 30) == 4);
            Check("生育保底·国夫人 5", FertilityRuleCore.OffspringFloor(FertilityRuleCore.Queen, 30) == 5);
        }

        private static void FloorStopsAtWindow()
        {
            Check("生育保底·四十五岁仍保底", FertilityRuleCore.OffspringFloor(FertilityRuleCore.Queen, LineageRules.CONSORT_FLOOR_MAX_AGE) == 5);
            Check("生育保底·四十六岁失效", FertilityRuleCore.OffspringFloor(FertilityRuleCore.Queen, LineageRules.CONSORT_FLOOR_MAX_AGE + 1) == 0);
        }

        private static void DeathInsideLifespanIsZero()
        {
            Check("老死·寿命内不判死", LifespanRuleCore.DeathChance(70f, 75f) == 0f);
            Check("老死·恰好寿命不判死", LifespanRuleCore.DeathChance(75f, 75f) == 0f);
        }

        private static void DeathAtHardCapIsCertain()
        {
            float hard = 75f * (1f + LineageRules.OLD_AGE_GRACE);
            Check("老死·硬上限必死", LifespanRuleCore.DeathChance(hard, 75f) == 1f);
            Check("老死·超硬上限必死", LifespanRuleCore.DeathChance(hard + 5f, 75f) == 1f);
        }

        private static void DeathCurveMidpoint()
        {
            float hard = 80f * (1f + LineageRules.OLD_AGE_GRACE);
            float mid = (80f + hard) * 0.5f;
            float got = LifespanRuleCore.DeathChance(mid, 80f);
            Check("老死·窗口中点按三次方减半", System.Math.Abs(got - 0.125f) < 0.0005f);
        }

        private static void ClampLifespanBounds()
        {
            Check("寿命·低于下限抬到 70", LifespanRuleCore.ClampLifespan(5f) == LineageRules.REALISTIC_LIFESPAN_MIN);
            Check("寿命·高于上限压到 85", LifespanRuleCore.ClampLifespan(150f) == LineageRules.REALISTIC_LIFESPAN_MAX);
            Check("寿命·区间内不动", LifespanRuleCore.ClampLifespan(75f) == 75f);
            // 写实寿命只夹四个可玩人形种族，不夹动物文明、怪物、亡灵（原版 is_humanoid 只标后者）。
            Check("寿命·人类写实", LifespanRuleCore.IsRealisticSpecies("human"));
            Check("寿命·精灵写实", LifespanRuleCore.IsRealisticSpecies("elf"));
            Check("寿命·兽人写实", LifespanRuleCore.IsRealisticSpecies("orc"));
            Check("寿命·矮人写实", LifespanRuleCore.IsRealisticSpecies("dwarf"));
            Check("寿命·动物文明不写实", !LifespanRuleCore.IsRealisticSpecies("civ_cat"));
            Check("寿命·怪物不写实", !LifespanRuleCore.IsRealisticSpecies("miniciv_bandit"));
            Check("寿命·空串不写实", !LifespanRuleCore.IsRealisticSpecies(null));
        }
    }
}