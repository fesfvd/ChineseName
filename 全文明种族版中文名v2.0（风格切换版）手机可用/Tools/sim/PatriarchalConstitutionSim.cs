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
            FemaleInheritsExistingLineButCannotFoundOne();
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

        private static void FemaleInheritsExistingLineButCannotFoundOne()
        {
            FoundingDecision founding = PatriarchalConstitution.DecideFounding(new FoundingRequest
            {
                ActorId = 9, Female = true, Alive = true,
                CivilizationMember = true, MaleFoundingAllowed = true
            });
            Check("女性开国必须被拒绝", founding.Kind == FoundingDecisionKind.Rejected);
            Check("女性开国不产生太祖", founding.FounderId == -1L);
            Check("女性开国不转临时持有人", founding.ProvisionalHolderId == -1L);

            SuccessionDecision d = Select(
                new[] { C(9, 1, 0, 1, 2, female: true) },
                new Dictionary<long, GenealogyProof>(), 1,
                GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                SuccessionScope.Kingship, allowOppositeSex: true);
            E(d, SuccessionDecisionKind.Selected, 9, "无男性时女性可承接既有法统");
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
            ClanSplitDecision female = PatriarchalConstitution.DecideClanSplit(new ClanSplitRequest
            {
                ChiefId = 1, FounderId = 1, CandidateRootId = 2, GenerationFromFounder = 5,
                Threshold = 5, SplitsUsed = 0, MaxSplits = 1, CandidateFemale = true,
                CandidateOnChiefLine = false, CandidateRelation = RelationKind.Direct
            });
            Check("女性不得为小宗始祖", female.Kind == ClanSplitDecisionKind.Keep);

            ClanSplitDecision unknown = PatriarchalConstitution.DecideClanSplit(new ClanSplitRequest
            {
                ChiefId = 1, FounderId = 1, CandidateRootId = 2, GenerationFromFounder = 5,
                Threshold = 5, SplitsUsed = 0, MaxSplits = 1,
                CandidateOnChiefLine = false, CandidateRelation = RelationKind.Unknown
            });
            Check("Unknown 不得分宗", unknown.Kind == ClanSplitDecisionKind.Keep);

            ClanSplitDecision valid = PatriarchalConstitution.DecideClanSplit(new ClanSplitRequest
            {
                ChiefId = 1, FounderId = 1, CandidateRootId = 2, GenerationFromFounder = 5,
                Threshold = 5, SplitsUsed = 0, MaxSplits = 1,
                CandidateOnChiefLine = false, CandidateRelation = RelationKind.Direct
            });
            Check("合格男性可别族", valid.Kind == ClanSplitDecisionKind.Split);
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
                ActorId = 2, Female = false, EligibleAsFounder = true
            });
            Check("合格男性可别子立族", foundNew.Kind == ClanFoundingDecisionKind.FoundNew);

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
