using Chinese_Name.lineage;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunLineageCulturePolicy()
        {
            EgalitarianFatherWins();
            EgalitarianMotherWins();
            BothEgalitarian();
            NeitherIsPatriarchy();
            EvidenceVersionIsStable();
        }

        private static void EgalitarianFatherWins()
        {
            LineageLawSet laws = LineageCulturePolicy.Resolve(true, false);
            ExpectLaws("法理：父系精灵平权", laws,
                GenderLaw.Equal, DescentLaw.Bilateral, ClanLineLaw.Ranked);
        }

        private static void EgalitarianMotherWins()
        {
            LineageLawSet laws = LineageCulturePolicy.Resolve(false, true);
            ExpectLaws("法理：母系精灵仍平权", laws,
                GenderLaw.Equal, DescentLaw.Bilateral, ClanLineLaw.Ranked);
        }

        private static void BothEgalitarian()
        {
            LineageLawSet laws = LineageCulturePolicy.Resolve(true, true);
            ExpectLaws("法理：双方皆精灵仍平权", laws,
                GenderLaw.Equal, DescentLaw.Bilateral, ClanLineLaw.Ranked);
        }

        private static void NeitherIsPatriarchy()
        {
            // v1.28：文化已退出判定，非平权种族只剩父系一种结果（宪法 2.4.1）。
            LineageLawSet laws = LineageCulturePolicy.Resolve(false, false);
            ExpectLaws("法理：非精灵一律父系", laws,
                GenderLaw.MaleOnly, DescentLaw.Patrilineal, ClanLineLaw.Patrilineal);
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