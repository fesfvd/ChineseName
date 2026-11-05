using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 分宗命名：必须能从新族名看出与本宗的联系。
        /// 中文保留本宗地名/族姓干，西幻保留本宗根干并用「·」分隔别子名。
        /// </summary>
        private static void RunBranchNaming()
        {
            ExpectName("分宗名·中文地名保留",
                BranchNaming.Build("玄月台武氏", "玄月台武氏", "武翰野", "武", null),
                "玄月台武翰野氏");

            ExpectName("分宗名·无地名",
                BranchNaming.Build("鲍氏", "鲍氏", "鲍乐问", "鲍", null),
                "鲍乐问氏");

            ExpectName("分宗名·家改氏",
                BranchNaming.Build("灵霄阁路家", "灵霄阁路家", "路子龙", "路", null),
                "灵霄阁路子龙氏");

            ExpectName("分宗名·精灵家族",
                BranchNaming.Build("绿谷家族", "绿谷家族", "阿斯塔妮娅·绿谷", "绿谷", null),
                "绿谷·阿斯塔妮娅家族");

            ExpectName("分宗名·兽人部落复名",
                BranchNaming.Build("狂战部落", "狂战部落", "卡扎克·哈格尔·暴熊", "暴熊", null),
                "狂战·卡扎克部落");

            ExpectName("分宗名·血脉后缀保留",
                BranchNaming.Build("风语血脉", "风语血脉", "阿斯塔妮娅·风语", "风语", null),
                "风语·阿斯塔妮娅血脉");

            // 嵌套分宗仍以根宗为基，不在父宗名上无限叠加。
            ExpectName("分宗名·嵌套回根宗",
                BranchNaming.Build("玄月台武氏", "玄月台武翰野氏", "武朔风", "武", null),
                "玄月台武朔风氏");

            // 与兄弟支同名时，插入直接父宗的别子名。
            HashSet<string> used = new HashSet<string> { "玄月台武朔风氏" };
            ExpectName("分宗名·同名插父宗",
                BranchNaming.Build("玄月台武氏", "玄月台武翰野氏", "武朔风", "武", used.Contains),
                "玄月台武翰野朔风氏");

            // 父宗名本身已是旧档分宗名（不以根干开头）时，仍能从族姓取别子名。
            HashSet<string> legacy = new HashSet<string> { "玄月台武朔风氏" };
            ExpectName("分宗名·旧档父宗兼容",
                BranchNaming.Build("玄月台武氏", "武顾铭氏", "武朔风", "武", legacy.Contains),
                "玄月台武顾铭朔风氏");

            // 父宗即根宗、同名时用房号兜底。
            HashSet<string> rootUsed = new HashSet<string> { "玄月台武翰野氏" };
            ExpectName("分宗名·根宗同名房号",
                BranchNaming.Build("玄月台武氏", "玄月台武氏", "武翰野", "武", rootUsed.Contains),
                "玄月台武翰野氏二房");

            Check("分宗名·无姓名返回空",
                string.IsNullOrEmpty(BranchNaming.Build("玄月台武氏", "玄月台武氏", string.Empty, "武", null)));

            Check("分宗名·西幻复名取首段",
                BranchNaming.ExtractGiven("卡扎克·哈格尔·暴熊", "暴熊") == "卡扎克");
        }

        private static void ExpectName(string pName, string pActual, string pExpected)
        {
            if (string.Equals(pActual, pExpected, StringComparison.Ordinal))
            {
                _passed++;
                if (_verbose) Console.WriteLine($"  ok   {pName} → {pActual}");
                return;
            }

            Fail($"{pName}: 期望 \"{pExpected}\"，实际 \"{pActual}\"");
        }
    }
}
