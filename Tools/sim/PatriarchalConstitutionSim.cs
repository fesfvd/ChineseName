using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunPatriarchalConstitution()
        {
            SonBirthOrderOutranksAdulthood();
            YoungGrandsonBeatsAdultUncle();
            UnknownIsNeverDirect();
            EligibleAndAliveAreMandatory();
            AdultOnlyBreaksAnEqualBirthOrder();
            FemaleCannotInheritKingshipUnderC21();
            ProvisionalIsNotDynastic();
            ClanHeadshipUsesProofNotGlobalGeneration();
            ClanHeadshipReturnsActingChief();
            ClanSplitNeedsProofAndMaleFounder();
            ElfQueenChildrenInherit();
            ElfPrimaryDaughterBeatsCommonerSon();
            ElfQueenBrotherDoesNotBeatChildren();
            ClanFoundingKeepsWomenOutButLetsThemJoin();
        }

        private static void SonBirthOrderOutranksAdulthood()
        {
            var proofs = new Dictionary<long, GenealogyProof>();
            SuccessionDecision d = Select(
                new[]
                {
                    C(2, 1, 0, 1, 1, adult: false),
                    C(3, 1, 0, 1, 2, adult: true)
                },
                proofs, 1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                SuccessionScope.Kingship);
            E(d, SuccessionDecisionKind.Selected, 2, "诸子按长幼，成年不越其兄");
        }

        private static void YoungGrandsonBeatsAdultUncle()
        {
            var proofs = new Dictionary<long, GenealogyProof>
            {
                [2] = Proof(RelationKind.Collateral, 1, 10, 1, 1),
                [3] = Proof(RelationKind.Direct, 1, 1, 0, 2)
            };
            SuccessionDecision d = Select(
                new[]
                {
                    C(2, 10, 0, 2, 1, adult: true),
                    C(3, 20, 0, 3, 2, adult: false)
                },
                proofs, 1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                SuccessionScope.Kingship);
            E(d, SuccessionDecisionKind.Selected, 3, "故子直系孙应压成年旁支");
        }

        private static void UnknownIsNeverDirect()
        {
            var proofs = new Dictionary<long, GenealogyProof>
            {
                [2] = GenealogyProof.Unknown(1)
            };
            SuccessionDecision d = Select(new[] { C(2, 20, 0, 2, 1) }, proofs, 1,
                GenderLaw.MaleOnly, DescentLaw.Patrilineal, SuccessionScope.Kingship);
            E(d, SuccessionDecisionKind.None, -1, "Unknown 不得冒充直系");
        }

        private static void EligibleAndAliveAreMandatory()
        {
            SuccessionDecision d = Select(
                new[]
                {
                    C(2, 1, 0, 1, 1, eligible: false),
                    C(3, 1, 0, 1, 2, alive: false)
                },
                new Dictionary<long, GenealogyProof>(), 1,
                GenderLaw.MaleOnly, DescentLaw.Patrilineal, SuccessionScope.Kingship);
            E(d, SuccessionDecisionKind.None, -1, "不合格或已死者先剔除");
        }

        private static void AdultOnlyBreaksAnEqualBirthOrder()
        {
            SuccessionDecision d = Select(
                new[]
                {
                    C(2, 1, 0, 1, 1, adult: false),
                    C(3, 1, 0, 1, 1, adult: true)
                },
                new Dictionary<long, GenealogyProof>(), 1,
                GenderLaw.MaleOnly, DescentLaw.Patrilineal, SuccessionScope.Kingship);
            E(d, SuccessionDecisionKind.Selected, 3, "成人只在同出生序时破平");
        }

        /// <summary>
        /// C21（2026-11-05）：君统不立女。父系预设下王位只在男性中选，
        /// 无男则交绝嗣层（过继 → 城主摄政 → 国除），不再有「女性承接」这一档；
        /// 母系预设是镜像（只传女）。女性开国同时仍被拒绝（C3/C10）。
        /// </summary>
        private static void FemaleCannotInheritKingshipUnderC21()
        {
            FoundingDecision founding = PatriarchalConstitution.DecideFounding(new FoundingRequest
            {
                ActorId = 9, Female = true, Alive = true,
                CivilizationMember = true, MaleFoundingAllowed = true
            });
            Check("女性开国必须被拒绝", founding.Kind == FoundingDecisionKind.Rejected);
            Check("女性开国不产生太祖", founding.FounderId == -1L);
            Check("女性开国不转临时持有人", founding.ProvisionalHolderId == -1L);

            SuccessionDecision female_only = Select(
                new[] { C(9, 1, 0, 1, 2, female: true) },
                new Dictionary<long, GenealogyProof>(), 1,
                GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                SuccessionScope.Kingship, allowOppositeSex: false);
            Check("C21 父系：只有女性候选时不立女",
                female_only.Kind != SuccessionDecisionKind.Selected && female_only.CandidateId <= 0L);

            SuccessionDecision male_only_law = Select(
                new[] { C(10, 1, 0, 1, 1) },
                new Dictionary<long, GenealogyProof>(), 1,
                GenderLaw.FemaleOnly, DescentLaw.Matrilineal,
                SuccessionScope.Kingship, allowOppositeSex: false);
            Check("C21 母系镜像：只有男性候选时不立男",
                male_only_law.Kind != SuccessionDecisionKind.Selected && male_only_law.CandidateId <= 0L);

            SuccessionDecision both = Select(
                new[] { C(11, 1, 0, 1, 1, female: true), C(12, 1, 0, 1, 2) },
                new Dictionary<long, GenealogyProof>(), 1,
                GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                SuccessionScope.Kingship, allowOppositeSex: false);
            E(both, SuccessionDecisionKind.Selected, 12, "C21 父系：男女同列时只取男");
        }

        private static void ProvisionalIsNotDynastic()
        {
            FoundingDecision d = PatriarchalConstitution.DecideFounding(new FoundingRequest
            {
                ActorId = 7, Female = false, Alive = true,
                CivilizationMember = true, MaleFoundingAllowed = false
            });
            Check("禁止建朝时保持临时法统", d.Kind == FoundingDecisionKind.Provisional);
            Check("临时持有人为本人", d.ProvisionalHolderId == 7L);
            Check("临时持有人不是太祖", d.FounderId == -1L);
        }

        private static void ClanHeadshipUsesProofNotGlobalGeneration()
        {
            var proofs = new Dictionary<long, GenealogyProof>
            {
                [2] = Proof(RelationKind.Collateral, 1, 4, 1, 2),
                [3] = GenealogyProof.Unknown(1)
            };
            SuccessionDecision d = Select(
                new[]
                {
                    C(2, 4, 0, 999, 1, adult: true),
                    C(3, 5, 0, 1, 2, adult: true)
                },
                proofs, 1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                SuccessionScope.ClanHeadship);
            E(d, SuccessionDecisionKind.Selected, 2, "宗祧按证明深度而非全局代数");
        }

        private static void ClanHeadshipReturnsActingChief()
        {
            var proofs = new Dictionary<long, GenealogyProof>
            {
                [8] = Proof(RelationKind.Collateral, 1, 4, 1, 2),
                [9] = Proof(RelationKind.Collateral, 1, 4, 1, 3)
            };
            var request = new SuccessionRequest
            {
                PreviousId = 1, RootId = 1, Scope = SuccessionScope.ClanHeadship,
                Gender = GenderLaw.MaleOnly, Descent = DescentLaw.Patrilineal,
                Candidates = Array.Empty<SuccessionCandidate>(),
                ActingCandidates = new[] { C(8, 4, 0, 2, 1), C(9, 4, 0, 2, 2) }
            };
            SuccessionDecision d = PatriarchalConstitution.SelectSuccessor(request, id => proofs[id]);
            Check("宗祧无嗣返回尊长摄理", d.Kind == SuccessionDecisionKind.ActingChief);
            Check("摄理选最近可证宗亲", d.ActingChiefId == 8L);
        }

        private static void ClanSplitNeedsProofAndMaleFounder()
        {
            ClanSplitDecision female = PatriarchalConstitution.DecideClanSplit(Split(
                RelationKind.Direct, pHouseKnown: true, pHouseGeneration: 5, pFemale: true));
            Check("女性不得为小宗始祖", female.Kind == ClanSplitDecisionKind.Keep);

            ClanSplitDecision unknown = PatriarchalConstitution.DecideClanSplit(Split(
                RelationKind.Unknown, pHouseKnown: true, pHouseGeneration: 5));
            Check("Unknown 不得分宗", unknown.Kind == ClanSplitDecisionKind.Keep);

            ClanSplitDecision valid = PatriarchalConstitution.DecideClanSplit(Split(
                RelationKind.Direct, pHouseKnown: true, pHouseGeneration: 5));
            Check("合格男性可别族", valid.Kind == ClanSplitDecisionKind.Split);

            // 宪法 8.5.14（v1.42 收窄）：落在承嗣线 L(r) 上，满五服也留在大宗。
            ClanSplitDecision heir = PatriarchalConstitution.DecideClanSplit(Split(
                RelationKind.Collateral, pHouseKnown: true, pHouseGeneration: 5, pOnHeirLine: true));
            Check("承嗣候补不分", heir.Kind == ClanSplitDecisionKind.Keep);
            Check("承嗣候补留族给明原因", heir.Reason != null && heir.Reason.Contains("8.5.14"));

            // 宪法 8.5.15：房祖算不出就不分，且原因要与「未满五服」分开。
            ClanSplitDecision no_house = PatriarchalConstitution.DecideClanSplit(Split(
                RelationKind.Collateral, pHouseKnown: false, pHouseGeneration: 9));
            Check("房祖不可考即不分", no_house.Kind == ClanSplitDecisionKind.Keep);
            Check("房祖不可考给明原因", no_house.Reason != null && no_house.Reason.Contains("房祖不可考"));

            // 房内世次边界：4 世留、5 世分。
            Check("房内四世未满五服", PatriarchalConstitution.DecideClanSplit(Split(
                RelationKind.Direct, pHouseKnown: true, pHouseGeneration: 4)).Kind ==
                ClanSplitDecisionKind.Keep);
            Check("房内五世可别族", PatriarchalConstitution.DecideClanSplit(Split(
                RelationKind.Direct, pHouseKnown: true, pHouseGeneration: 5)).Kind ==
                ClanSplitDecisionKind.Split);

            // 顺序回归：绝对禁（宗子一系）先于可计算性；量（世次）先于承嗣线。
            ClanSplitDecision chief_first = PatriarchalConstitution.DecideClanSplit(Split(
                RelationKind.Collateral, pHouseKnown: false, pHouseGeneration: 9, pChiefLine: true));
            Check("宗子一系先于房祖判定", chief_first.Reason == "宗子本人一系不分出");

            ClanSplitDecision female_first = PatriarchalConstitution.DecideClanSplit(Split(
                RelationKind.Collateral, pHouseKnown: false, pHouseGeneration: 9, pFemale: true));
            Check("女性先于房祖判定", female_first.Reason == "女性不得为小宗始祖");

            ClanSplitDecision short_first = PatriarchalConstitution.DecideClanSplit(Split(
                RelationKind.Collateral, pHouseKnown: true, pHouseGeneration: 4, pOnHeirLine: true));
            Check("未满五服先于承嗣线", short_first.Reason == "未满五服");
        }

        private static ClanSplitRequest Split(RelationKind pRelation, bool pHouseKnown,
            int pHouseGeneration, bool pFemale = false, bool pOnHeirLine = false,
            bool pChiefLine = false)
        {
            return new ClanSplitRequest
            {
                ChiefId = 1, FounderId = 1, CandidateRootId = 2, GenerationFromFounder = 12,
                Threshold = 5, SplitsUsed = 0, MaxSplits = 1,
                CandidateOnChiefLine = pChiefLine, CandidateRelation = pRelation,
                CandidateFemale = pFemale, HouseKnown = pHouseKnown,
                HouseGeneration = pHouseGeneration, CandidateOnHeirLine = pOnHeirLine
            };
        }

        private static void ElfQueenChildrenInherit()
        {
            SuccessionDecision d = Select(
                new[]
                {
                    C(2, 10, 1, 2, 1, adult: true),
                    C(3, 10, 1, 2, 2, adult: true)
                },
                new Dictionary<long, GenealogyProof>(), 1,
                GenderLaw.Equal, DescentLaw.Bilateral, SuccessionScope.Kingship,
                previousFather: 10, previousMother: 1);
            E(d, SuccessionDecisionKind.Selected, 2, "精灵女王子女按长幼继承");
        }

        private static void ElfPrimaryDaughterBeatsCommonerSon()
        {
            SuccessionDecision d = Select(
                new[]
                {
                    C(2, 10, 1, 2, 2, female: true, primary: true),
                    C(3, 10, 1, 2, 1, primary: false)
                },
                new Dictionary<long, GenealogyProof>(), 1,
                GenderLaw.Equal, DescentLaw.Bilateral, SuccessionScope.Kingship,
                previousFather: 10, previousMother: 1);
            E(d, SuccessionDecisionKind.Selected, 2, "精灵嫡女压庶长子");
        }

        private static void ElfQueenBrotherDoesNotBeatChildren()
        {
            var proofs = new Dictionary<long, GenealogyProof>
            {
                [20] = Proof(RelationKind.Collateral, 1, 10, 1, 1)
            };
            SuccessionDecision d = Select(
                new[]
                {
                    C(2, 10, 1, 2, 1),
                    C(20, 10, 0, 2, 2)
                },
                proofs, 1, GenderLaw.Equal, DescentLaw.Bilateral,
                SuccessionScope.Kingship, previousFather: 10, previousMother: 1);
            E(d, SuccessionDecisionKind.Selected, 2, "精灵女王兄弟不得越其子女");
        }

        private static void ClanFoundingKeepsWomenOutButLetsThemJoin()
        {
            ClanFoundingDecision join = PatriarchalConstitution.DecideClanFounding(new ClanFoundingRequest
            {
                ActorId = 1, Female = true, HasOriginClan = true, OriginFull = false
            });
            Check("女性可归宗", join.Kind == ClanFoundingDecisionKind.JoinOrigin);

            ClanFoundingDecision reject = PatriarchalConstitution.DecideClanFounding(new ClanFoundingRequest
            {
                ActorId = 1, Female = true, EligibleAsFounder = true
            });
            Check("女性不得新立宗族", reject.Kind == ClanFoundingDecisionKind.Reject);

            ClanFoundingDecision foundNew = PatriarchalConstitution.DecideClanFounding(new ClanFoundingRequest
            {
                ActorId = 2, Female = false, EligibleAsFounder = true, IsLegitFounder = true
            });
            Check("合法太祖可别子立族", foundNew.Kind == ClanFoundingDecisionKind.FoundNew);

            ClanFoundingDecision notFounder = PatriarchalConstitution.DecideClanFounding(new ClanFoundingRequest
            {
                ActorId = 2, Female = false, EligibleAsFounder = true
            });
            Check("非太祖不得立根族", notFounder.Kind == ClanFoundingDecisionKind.Reject);

            ClanFoundingDecision subline = PatriarchalConstitution.DecideClanFounding(new ClanFoundingRequest
            {
                ActorId = 2, Female = false, HasOriginClan = true, OriginFull = true,
                EligibleAsFounder = true
            });
            Check("本宗满可立小宗", subline.Kind == ClanFoundingDecisionKind.FoundSubline);
        }

        private static SuccessionCandidate C(long pId, long pFather, long pMother, int pGeneration,
            int pBirthOrder, bool female = false, bool adult = true, bool alive = true,
            bool eligible = true, bool primary = false)
        {
            return new SuccessionCandidate(pId, pFather, pMother, pGeneration, pBirthOrder,
                female, adult, alive, eligible, primary);
        }

        private static GenealogyProof Proof(RelationKind pKind, long pRoot, long pCommon,
            int pUp, int pDown)
        {
            return new GenealogyProof(pKind, pRoot, pCommon, pUp, pDown,
                new[] { pRoot, pCommon, -1L }, -1L);
        }

        private static SuccessionDecision Select(
            IReadOnlyList<SuccessionCandidate> pCandidates,
            IReadOnlyDictionary<long, GenealogyProof> pProofs,
            long pPrevious, GenderLaw pGender, DescentLaw pDescent,
            SuccessionScope pScope, bool allowOppositeSex = false,
            long previousFather = 10L, long previousMother = 0L)
        {
            return PatriarchalConstitution.SelectSuccessor(new SuccessionRequest
            {
                PreviousId = pPrevious, PreviousFatherId = previousFather,
                PreviousMotherId = previousMother, PreviousPartnerId = 0,
                RootId = pPrevious, PreviousGeneration = 1,
                Gender = pGender, Descent = pDescent, Scope = pScope,
                AllowOppositeSex = allowOppositeSex,
                Candidates = pCandidates
            }, id => pProofs.TryGetValue(id, out GenealogyProof proof)
                ? proof
                : GenealogyProof.Unknown(pPrevious));
        }

        private static void E(SuccessionDecision pDecision, SuccessionDecisionKind pKind,
            long pId, string pMessage)
        {
            Check(pMessage, pDecision.Kind == pKind && pDecision.CandidateId == pId);
        }
    }
}
