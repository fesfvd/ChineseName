using Chinese_Name.constants;
using Chinese_Name.utils;

namespace SuccessionSim
{
    /// <summary>
    /// 文化接管判据推演（宪法 2.6、D164）。
    /// 链接的是 CultureLawCore 本体：这里锁住的「只剥 matriarchy」与「平权种族清单」，
    /// 就是补丁层与年度巡检实际执行的判据。
    /// </summary>
    internal static partial class Program
    {
        private static void RunCultureLaw()
        {
            Check("文化·母系特质要剥", CultureLawCore.ShouldStrip(CultureLawCore.MATRIARCHY));

            string[] keep = new string[]
            {
                "patriarchy", "ultimogeniture", "diplomatic_ascension",
                "fames_crown", "golden_rule", "shattered_crown", "unbroken_chain"
            };
            int kept = 0;
            for (int i = 0; i < keep.Length; i++)
            {
                if (!CultureLawCore.ShouldStrip(keep[i])) kept++;
            }
            Expect("文化·其余七项原版继承特质一律保留", kept, keep.Length);

            Check("文化·空 id 不剥", !CultureLawCore.ShouldStrip(null) && !CultureLawCore.ShouldStrip(string.Empty));
            Check("文化·大小写不混用", !CultureLawCore.ShouldStrip("Matriarchy"));

            Check("文化·精灵是平权种族", CultureLawCore.IsEqualCultureSpecies("elf"));
            Check("文化·人类不是平权种族", !CultureLawCore.IsEqualCultureSpecies("human"));
            Check("文化·空种族不平权", !CultureLawCore.IsEqualCultureSpecies(null) && !CultureLawCore.IsEqualCultureSpecies(string.Empty));

            // 宪法 2.9：父系种族必带男性参军优先，平权种族两条都不带。
            Check("兵役·父系带男性参军优先",
                CultureLawCore.ConscriptionTraitFor("human") == CultureLawCore.CONSCRIPTION_MALE_ONLY);
            Check("兵役·兽人同样父系",
                CultureLawCore.ConscriptionTraitFor("orc") == CultureLawCore.CONSCRIPTION_MALE_ONLY);
            Check("兵役·平权种族两条都不带", CultureLawCore.ConscriptionTraitFor("elf") == null);
            Check("兵役·空种族按父系",
                CultureLawCore.ConscriptionTraitFor(null) == CultureLawCore.CONSCRIPTION_MALE_ONLY
                && CultureLawCore.ConscriptionTraitFor(string.Empty) == CultureLawCore.CONSCRIPTION_MALE_ONLY);
            Check("兵役·原版 id 不改写",
                CultureLawCore.CONSCRIPTION_MALE_ONLY == "conscription_male_only"
                && CultureLawCore.CONSCRIPTION_FEMALE_ONLY == "conscription_female_only");

            // 单一事实源：IsEqualCultureSpecies 必须与法度用的 EQUAL_SUCCESSION_SPECIES 逐项一致。
            int agree = 0;
            foreach (string species in LineageRules.EQUAL_SUCCESSION_SPECIES)
            {
                if (CultureLawCore.IsEqualCultureSpecies(species)) agree++;
            }
            Expect("文化·平权清单与法度同源", agree, LineageRules.EQUAL_SUCCESSION_SPECIES.Count);

            // 法度矩阵：v1.28 起文化完全退出法度判定，精灵平权、其余一律父系。
            Expect("文化·精灵平权",
                (long)LineageRules.ResolveGenderMode("elf"), (long)HeirGenderMode.Equal);
            Expect("文化·人类为父系",
                (long)LineageRules.ResolveGenderMode("human"), (long)HeirGenderMode.Male);
            Expect("文化·旧母系文化也不再改法度",
                (long)LineageRules.ResolveGenderMode("human"), (long)HeirGenderMode.Male);
        }
    }
}
