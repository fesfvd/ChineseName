using Chinese_Name.constants;
using Chinese_Name.utils;

namespace SuccessionSim
{
    /// <summary>
    /// 法度性别方向的种族预设。这条基线是「女性不能进父系继承序列」的唯一依据：
    /// 只要人类/兽人/矮人恒为 Male、精灵恒为 Equal、母系文化恒为 Female，
    /// 上层任何一处漏了性别门都会被这里的用例先拦住。
    /// 见 docs/audit/save11_audit.md §4.5 与宪法 C21。
    /// </summary>
    internal static partial class Program
    {
        private static void RunGenderModePreset()
        {
            // 精灵平权：文化随机到父系也不改
            ExpectGenderMode("法度预设：精灵+父系文化", false, "elf", HeirGenderMode.Equal);
            ExpectGenderMode("法度预设：精灵+母系文化", true, "elf", HeirGenderMode.Equal);

            // 其余种族由文化母系特质单向决定
            ExpectGenderMode("法度预设：人类+父系文化", false, "human", HeirGenderMode.Male);
            ExpectGenderMode("法度预设：人类+母系文化", true, "human", HeirGenderMode.Female);
            ExpectGenderMode("法度预设：兽人+父系文化", false, "orc", HeirGenderMode.Male);
            ExpectGenderMode("法度预设：矮人+父系文化", false, "dwarf", HeirGenderMode.Male);

            // 种族缺失绝不能退化成平权，否则无种族的旧档会放开女性
            ExpectGenderMode("法度预设：种族缺失+父系文化", false, null, HeirGenderMode.Male);
            ExpectGenderMode("法度预设：空种族+母系文化", true, "", HeirGenderMode.Female);
        }

        private static void ExpectGenderMode(string pLabel, bool pCultureMatriarchy,
            string pSpeciesId, HeirGenderMode pExpected)
        {
            Expect(pLabel, (long)LineageRules.ResolveGenderMode(pCultureMatriarchy, pSpeciesId),
                (long)pExpected);
        }
    }
}
