using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    /// <summary>
    /// P3 边界层推演：一生一次即位流水（ReignedIds）与群雄逐鹿一次门（SchismGate）。
    /// 只测纯逻辑；游戏挂接（DataS 读写、事务抑制）在实机清单里验。
    /// </summary>
    internal static partial class Program
    {
        private static void RunSuccessionBoundary()
        {
            Boundary_追加与查重();
            Boundary_重复即位只留一条();
            Boundary_解析与容错();
            Boundary_群雄一次门();
        }

        private static void Boundary_追加与查重()
        {
            string raw = ReignedIds.Append(string.Empty, 10L);
            Check("边界·空流水追加", raw == "10");

            raw = ReignedIds.Append(raw, 11L);
            Check("边界·二次追加", raw == "10;11");
            Check("边界·包含已即位者", ReignedIds.Contains(raw, 10L));
            Check("边界·不含未即位者", !ReignedIds.Contains(raw, 12L));
            Check("边界·非法 id 不追加", ReignedIds.Append(raw, -1L) == "10;11");
            Check("边界·空串查重为否", !ReignedIds.Contains(null, 10L));
        }

        private static void Boundary_重复即位只留一条()
        {
            string raw = ReignedIds.Append("10;11", 10L);
            Check("边界·重复追加去重", raw == "11;10");
            Check("边界·去重后仍含本人", ReignedIds.Contains(raw, 10L));

            List<long> parsed = ReignedIds.Parse(raw);
            Expect("边界·解析条数", parsed.Count, 2L);
            Check("边界·解析保序", parsed[0] == 11L && parsed[1] == 10L);
        }

        private static void Boundary_解析与容错()
        {
            Check("边界·空串解析为空", ReignedIds.Parse(null).Count == 0);
            Check("边界·空段跳过", ReignedIds.Parse(";;5;;").Count == 1);
            Check("边界·非法项跳过", ReignedIds.Parse("7;abc;9").Count == 2);
        }

        private static void Boundary_群雄一次门()
        {
            // 同一前任已掷过：无论本次掷出什么都不再裂国（宪法 11.11.3）。
            ExpectFloat("边界·已掷过不重掷", SchismGate.EffectiveRoll(5L, 5L, 0.01f), 1f);
            // 换了前任（新一轮继承）：用本次掷出的值。
            ExpectFloat("边界·新前任用新骰", SchismGate.EffectiveRoll(5L, 6L, 0.01f), 0.01f);
            ExpectFloat("边界·未掷过用新骰", SchismGate.EffectiveRoll(-1L, 6L, 0.5f), 0.5f);
            // 越界骰值夹回 0..1。
            ExpectFloat("边界·骰值上界", SchismGate.EffectiveRoll(-1L, 6L, 1.5f), 1f);
            ExpectFloat("边界·骰值下界", SchismGate.EffectiveRoll(-1L, 6L, -0.5f), 0f);
            // 无前任（极端旧档）不命中一次门。
            ExpectFloat("边界·无前任直接用新骰", SchismGate.EffectiveRoll(5L, -1L, 0.2f), 0.2f);
        }

        private static void ExpectFloat(string pName, float pActual, float pExpected)
        {
            Check(pName, Math.Abs(pActual - pExpected) < 0.0001f);
        }
    }
}
