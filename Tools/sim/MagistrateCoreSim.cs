using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunMagistrateCore()
        {
            SeniorInCityWins();
            AdultGate();
            SexGateFollowsLaw();
            ResidentBeforeOutsider();
            ClanBeforeClanless();
            IdBreaksTies();
            KingAndIncumbentExcluded();
            NoCandidateMeansVacancy();
            OrderIsDeterministic();
            KeepsSeatRules();
        }

        private static MagistrateCandidate Candidate(long pId, int pAge, bool pFemale = false,
            bool pResident = true, bool pHasClan = true, bool pAdult = true)
        {
            return new MagistrateCandidate(pId, pAdult, pFemale, pResident, pHasClan, pAge);
        }

        private static void SeniorInCityWins()
        {
            List<MagistrateCandidate> pool = new List<MagistrateCandidate>
            {
                Candidate(11L, 30), Candidate(12L, 52), Candidate(13L, 41)
            };
            Check("太守·本城最年长当选", MagistrateCore.Pick(pool, false, -1L, -1L) == 12L);
        }

        private static void AdultGate()
        {
            List<MagistrateCandidate> pool = new List<MagistrateCandidate>
            {
                Candidate(21L, 8, pAdult: false), Candidate(22L, 20)
            };
            Check("太守·幼者不入候选", MagistrateCore.Pick(pool, true, -1L, -1L) == 22L);
        }

        private static void SexGateFollowsLaw()
        {
            List<MagistrateCandidate> pool = new List<MagistrateCandidate>
            {
                Candidate(31L, 60, pFemale: true), Candidate(32L, 25)
            };
            Check("太守·父系法度排除女性", MagistrateCore.Pick(pool, false, -1L, -1L) == 32L);
            Check("太守·平权法度女者可当选", MagistrateCore.Pick(pool, true, -1L, -1L) == 31L);
        }

        private static void ResidentBeforeOutsider()
        {
            List<MagistrateCandidate> pool = new List<MagistrateCandidate>
            {
                Candidate(41L, 70, pResident: false), Candidate(42L, 22, pResident: true)
            };
            Check("太守·本城优先于外城年长者", MagistrateCore.Pick(pool, false, -1L, -1L) == 42L);
        }

        private static void ClanBeforeClanless()
        {
            List<MagistrateCandidate> pool = new List<MagistrateCandidate>
            {
                Candidate(51L, 66, pHasClan: false), Candidate(52L, 24, pHasClan: true)
            };
            Check("太守·有族优先于无族", MagistrateCore.Pick(pool, false, -1L, -1L) == 52L);
        }

        private static void IdBreaksTies()
        {
            List<MagistrateCandidate> pool = new List<MagistrateCandidate>
            {
                Candidate(63L, 40), Candidate(61L, 40), Candidate(62L, 40)
            };
            Check("太守·同条件按 id 升序", MagistrateCore.Pick(pool, false, -1L, -1L) == 61L);
        }

        private static void KingAndIncumbentExcluded()
        {
            List<MagistrateCandidate> pool = new List<MagistrateCandidate>
            {
                Candidate(71L, 60), Candidate(72L, 50)
            };
            Check("太守·国王不得兼任", MagistrateCore.Pick(pool, false, 71L, -1L) == 72L);
            pool.Add(Candidate(73L, 30));
            Check("太守·现任不参与重选", MagistrateCore.Pick(pool, false, 71L, 73L) == 72L);
        }

        private static void NoCandidateMeansVacancy()
        {
            List<MagistrateCandidate> pool = new List<MagistrateCandidate>
            {
                Candidate(81L, 60, pFemale: true), Candidate(82L, 9, pAdult: false)
            };
            Check("太守·无合格者允许空缺",
                MagistrateCore.Pick(pool, false, -1L, -1L) == MagistrateCore.None);
            Check("太守·空池返回空缺",
                MagistrateCore.Pick(new List<MagistrateCandidate>(), false, -1L, -1L) ==
                MagistrateCore.None);
        }

        private static void OrderIsDeterministic()
        {
            List<MagistrateCandidate> pool = new List<MagistrateCandidate>
            {
                Candidate(91L, 30), Candidate(92L, 45, pResident: false),
                Candidate(93L, 45), Candidate(94L, 20, pHasClan: false)
            };
            List<MagistrateCandidate> reversed = new List<MagistrateCandidate>
            {
                Candidate(94L, 20, pHasClan: false), Candidate(93L, 45),
                Candidate(92L, 45, pResident: false), Candidate(91L, 30)
            };
            long first = MagistrateCore.Pick(pool, false, -1L, -1L);
            Check("太守·入池顺序不改结果", first == MagistrateCore.Pick(reversed, false, -1L, -1L));
            Check("太守·结果是本城年长者", first == 93L);
        }

        private static void KeepsSeatRules()
        {
            Check("太守·父系女太守须改任", !MagistrateCore.KeepsSeat(true, true, false, false));
            Check("太守·平权女太守可留任", MagistrateCore.KeepsSeat(true, true, true, false));
            Check("太守·未成年须改任", !MagistrateCore.KeepsSeat(false, false, false, false));
            Check("太守·国王不得占城守位", !MagistrateCore.KeepsSeat(true, false, false, true));
        }
    }
}