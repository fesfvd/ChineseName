using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    /// <summary>
    /// P3 边界层推演：一生一次即位流水（ReignedIds）。
    /// 群雄逐鹿的一次门自 v1.16 起改由 RebellionPlanner 的版本化门负责，不再有 SchismGate。
    /// 只测纯逻辑；游戏挂接（DataS 读写、事务抑制）在实机清单里验。
    /// </summary>
    internal static partial class Program
    {
        private static void RunSuccessionBoundary()
        {
            Boundary_追加与查重();
            Boundary_重复即位只留一条();
            Boundary_解析与容错();
        }

        private static void ExpectFloat(string pName, float pActual, float pExpected)
        {
            Check(pName, Math.Abs(pActual - pExpected) < 0.0001f);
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

    }
}
