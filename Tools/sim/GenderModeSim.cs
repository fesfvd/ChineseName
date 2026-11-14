using Chinese_Name.constants;
using Chinese_Name.utils;

namespace SuccessionSim
{
    /// <summary>
    /// 法度性别方向的种族预设。这条基线是「女性不能进父系继承序列」的唯一依据：
    /// 只要人类/兽人/矮人恒为 Male、精灵恒为 Equal、母系自 v1.28 起不再存在，
    /// 上层任何一处漏了性别门都会被这里的用例先拦住。
    /// 见 docs/audit/save11_audit.md §4.5 与宪法 C21。
    /// </summary>
    internal static partial class Program
    {
        private static void RunGenderModePreset()
        {
            // 精灵平权：文化无论父系母系都不改（v1.28 起文化完全不参与判定）
            ExpectGenderMode("法度预设：精灵", "elf", HeirGenderMode.Equal);
            ExpectGenderMode("法度预设：精灵再判一次仍平权", "elf", HeirGenderMode.Equal);

            // v1.28：法度只由种族决定，文化不再参与——非精灵一律父系。
            ExpectGenderMode("法度预设：人类", "human", HeirGenderMode.Male);
            ExpectGenderMode("法度预设：兽人", "orc", HeirGenderMode.Male);
            ExpectGenderMode("法度预设：矮人", "dwarf", HeirGenderMode.Male);
            ExpectGenderMode("法度预设：狐狸（原母系文化）", "civ_fox", HeirGenderMode.Male);

            // 种族缺失绝不能退化成平权，否则无种族的旧档会放开女性
            ExpectGenderMode("法度预设：种族缺失", null, HeirGenderMode.Male);
            ExpectGenderMode("法度预设：空种族", "", HeirGenderMode.Male);
        }

        private static void ExpectGenderMode(string pLabel, string pSpeciesId,
            HeirGenderMode pExpected)
        {
            Expect(pLabel, (long)LineageRules.ResolveGenderMode(pSpeciesId), (long)pExpected);
        }
    }
}
