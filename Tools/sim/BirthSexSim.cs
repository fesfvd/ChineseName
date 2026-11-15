using Chinese_Name.constants;
using Chinese_Name.utils;

namespace SuccessionSim
{
    /// <summary>
    /// 出生性别比 105:100（宪法 2.8）。纯逻辑只吃一个 [0,1) 的骰子，
    /// 这里验证「比例 → 概率」的换算、边界骰子、以及 20 万次抽样的实际生男率。
    /// 分母写错成 100（即 105%）是这条规则最容易犯的错，第一条用例就是拦它。
    /// </summary>
    internal static partial class Program
    {
        private static void RunBirthSex()
        {
            Expect("出生性别：比例常数", LineageRules.BIRTH_MALE_PER_HUNDRED, 105);

            // 概率必须是 105/205，不是 105/100 也不是 0.5。
            Expect("出生性别：生男概率 = 105/205",
                (long)(BirthSexCore.MaleChance * 1000000f), (long)(105f / 205f * 1000000f));

            // 骰子边界：0 必男、1 必女、越界不抛异常。
            Expect("出生性别：骰子 0", BirthSexCore.IsMale(0f) ? 1 : 0, 1);
            Expect("出生性别：骰子 0.5121（概率线左侧）", BirthSexCore.IsMale(0.5121f) ? 1 : 0, 1);
            Expect("出生性别：骰子 0.5123（概率线右侧）", BirthSexCore.IsMale(0.5123f) ? 1 : 0, 0);
            Expect("出生性别：骰子 0.999", BirthSexCore.IsMale(0.999f) ? 1 : 0, 0);
            Expect("出生性别：骰子 1", BirthSexCore.IsMale(1f) ? 1 : 0, 0);

            // 20 万次抽样：应在 51.2% 附近，容差 ±0.8 个百分点。
            const int rounds = 200000;
            uint seed = 12345u;
            int male = 0;
            for (int i = 0; i < rounds; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float roll = (seed >> 8) / 16777216f;
                if (BirthSexCore.IsMale(roll)) male++;
            }

            float rate = male / (float)rounds;
            Expect("出生性别：20 万次生男率在 50.4%–52.0%",
                rate >= 0.504f && rate <= 0.520f ? 1 : 0, 1);
        }
    }
}
