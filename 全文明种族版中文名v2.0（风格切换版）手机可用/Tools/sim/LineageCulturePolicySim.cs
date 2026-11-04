using Chinese_Name.lineage;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunLineageCulturePolicy()
        {
            EgalitarianFatherWins();
            EgalitarianMotherWins();
            FatherMatriarchalCulture();
            MotherCultureIsTheFallback();
            FatherCulturePresentAndPatriarchalBeatsMotherMatriarchal();
            DefaultIsPatriarchy();
            ChildCultureIsLastResort();
            EvidenceVersionIsStable();
        }

        private static void EgalitarianFatherWins()
        {
            LineageLawSet laws = LineageCulturePolicy.Resolve(
                true, true, true, true, false, false, true, false);
            ExpectLaws("法理：父系精灵平权", laws,
                GenderLaw.Equal, DescentLaw.Bilateral, ClanLineLaw.Ranked);
        }

        private static void EgalitarianMotherWins()
        {
            LineageLawSet laws = LineageCulturePolicy.Resolve(
                true, true, true, false, true, true, false, false);
            ExpectLaws("法理：母系精灵仍平权", laws,
                GenderLaw.Equal, DescentLaw.Bilateral, ClanLineLaw.Ranked);
        }

        private static void FatherMatriarchalCulture()
        {
            LineageLawSet laws = LineageCulturePolicy.Resolve(
                true, true, true, false, false, true, false, false);
            ExpectLaws("法理：父文化母系", laws,
                GenderLaw.FemaleOnly, DescentLaw.Matrilineal, ClanLineLaw.Matriarchal);
        }

        private static void MotherCultureIsTheFallback()
        {
            LineageLawSet laws = LineageCulturePolicy.Resolve(
                false, true, true, false, false, false, true, false);
            ExpectLaws("法理：父文化缺失看母文化", laws,
                GenderLaw.FemaleOnly, DescentLaw.Matrilineal, ClanLineLaw.Matriarchal);
        }

        private static void FatherCulturePresentAndPatriarchalBeatsMotherMatriarchal()
        {
            LineageLawSet laws = LineageCulturePolicy.Resolve(
                true, true, true, false, false, false, true, false);
            ExpectLaws("法理：父文化存在时不因母文化翻盘", laws,
                GenderLaw.MaleOnly, DescentLaw.Patrilineal, ClanLineLaw.Patrilineal);
        }

        private static void DefaultIsPatriarchy()
        {
            LineageLawSet laws = LineageCulturePolicy.Resolve(
                false, false, false, false, false, false, false, false);
            ExpectLaws("法理：无证据默认父系", laws,
                GenderLaw.MaleOnly, DescentLaw.Patrilineal, ClanLineLaw.Patrilineal);
        }

        private static void ChildCultureIsLastResort()
        {
            LineageLawSet laws = LineageCulturePolicy.Resolve(
                false, false, true, false, false, false, false, true);
            ExpectLaws("法理：父母文化都缺失才看子文化", laws,
                GenderLaw.FemaleOnly, DescentLaw.Matrilineal, ClanLineLaw.Matriarchal);
        }

        private static void EvidenceVersionIsStable()
        {
            Check("法理：证据版本为正", LineageCulturePolicy.EVIDENCE_VERSION >= 1);
        }

        private static void ExpectLaws(string pName, LineageLawSet pLaws,
            GenderLaw pGender, DescentLaw pDescent, ClanLineLaw pClanLine)
        {
            Check(pName, pLaws.Gender == pGender && pLaws.Descent == pDescent && pLaws.ClanLine == pClanLine);
        }
    }
}
