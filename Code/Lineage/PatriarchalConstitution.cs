using System;
using System.Collections.Generic;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 宗法宪法的唯一排序入口。这里只做纯数据判定：
    /// 不读 Actor、不读 DataS、不用全局 generation 决定亲疏。
    /// </summary>
    public static class PatriarchalConstitution
    {
        private const int TierPrimaryChild = 1;
        private const int TierOtherChild = 2;
        private const int TierDirectGrandchild = 3;
        private const int TierSibling = 4;
        private const int TierSiblingChild = 5;
        private const int TierSameGenerationCousin = 6;
        private const int TierOtherKin = 7;
        private const int TierOppositeSex = 8;

        public static SuccessionDecision SelectSuccessor(SuccessionRequest pRequest,
            Func<long, GenealogyProof> pProof)
        {
            var decision = new SuccessionDecision();
            if (pRequest == null) return decision;

            long root = pRequest.RootId > 0L ? pRequest.RootId : pRequest.PreviousId;
            if (root <= 0L) return decision;

            var ranked = new List<RankedCandidate>();
            IReadOnlyList<SuccessionCandidate> candidates = pRequest.Candidates
                ?? Array.Empty<SuccessionCandidate>();

            for (int i = 0; i < candidates.Count; i++)
            {
                SuccessionCandidate candidate = candidates[i];
                if (!CanEnterPool(candidate, pRequest.PreviousId)) continue;

                bool sexAllowed = IsSexAllowed(candidate.Female, pRequest.Gender);
                if (!sexAllowed && !pRequest.AllowOppositeSex) continue;

                GenealogyProof proof = NormalizeProof(GetProof(candidate.Id, pProof), root);
                int tier = ResolveTier(candidate, pRequest, proof);
                if (tier <= 0) continue;

                if (!sexAllowed) tier = TierOppositeSex;

                ranked.Add(new RankedCandidate(candidate, tier,
                    TierName(tier, pRequest.Scope), proof));
            }

            ranked.Sort(CompareRanked);
            if (ranked.Count > 0)
            {
                RankedCandidate best = ranked[0];
                decision.Kind = SuccessionDecisionKind.Selected;
                decision.CandidateId = best.Candidate.Id;
                decision.Tier = best.Tier;
                decision.TierName = best.TierName;
                decision.Proof = best.Proof;
                return decision;
            }

            if (pRequest.Scope == SuccessionScope.ClanHeadship)
            {
                return SelectActingChief(pRequest, root, pProof);
            }

            return decision;
        }

        public static FoundingDecision DecideFounding(FoundingRequest pRequest)
        {
            var decision = new FoundingDecision();
            if (pRequest == null)
            {
                decision.Kind = FoundingDecisionKind.Rejected;
                decision.Reason = "缺少建国请求";
                return decision;
            }

            if (!pRequest.Alive)
            {
                decision.Kind = FoundingDecisionKind.Rejected;
                decision.Reason = "死者不能开国";
                return decision;
            }

            if (!pRequest.CivilizationMember)
            {
                decision.Kind = FoundingDecisionKind.Rejected;
                decision.Reason = "非文明成员不能开国";
                return decision;
            }

            // 女性可以承接既有法统，但开国意味着新王朝的太祖，任何种族都不允许。
            if (pRequest.Female)
            {
                decision.Kind = FoundingDecisionKind.Rejected;
                decision.Reason = "女性不得开国";
                return decision;
            }

            if (!pRequest.MaleFoundingAllowed)
            {
                decision.Kind = FoundingDecisionKind.Provisional;
                decision.ProvisionalHolderId = pRequest.ActorId;
                decision.Reason = "当前配置不允许建立王朝";
                return decision;
            }

            decision.Kind = FoundingDecisionKind.Dynastic;
            decision.FounderId = pRequest.ActorId;
            decision.Reason = "男性开国";
            return decision;
        }

        public static ClanFoundingDecision DecideClanFounding(ClanFoundingRequest pRequest)
        {
            var decision = new ClanFoundingDecision();
            if (pRequest == null)
            {
                decision.Kind = ClanFoundingDecisionKind.Reject;
                decision.Reason = "缺少立族请求";
                return decision;
            }

            if (pRequest.HasClan || pRequest.EverHadClan)
            {
                decision.Kind = ClanFoundingDecisionKind.Reject;
                decision.Reason = pRequest.HasClan ? "已有氏族，不重复立族" : "曾入族者不得自动归宗或立族";
                return decision;
            }

            // 女性可以归宗、入别支，但不得成为新氏族或小宗的始祖。
            if (pRequest.Female)
            {
                if (pRequest.HasOriginClan && !pRequest.OriginFull)
                {
                    decision.Kind = ClanFoundingDecisionKind.JoinOrigin;
                    decision.Reason = "女性归宗";
                    return decision;
                }

                if (pRequest.HasBranchClan && !pRequest.BranchFull)
                {
                    decision.Kind = ClanFoundingDecisionKind.JoinBranch;
                    decision.Reason = "女性入别支";
                    return decision;
                }

                decision.Kind = ClanFoundingDecisionKind.Reject;
                decision.Reason = "女性不得新立宗族";
                return decision;
            }

            // 男性路径与挂接层的「建族单入口」共用同一判定（宪法 8.3.1 / 8.3.7），
            // 避免宪法与补丁各写一套顺序。太守资格独立于太祖/补立资格（8.3.7）。
            Chinese_Name.utils.ClanSweepRoute route = Chinese_Name.utils.ClanSweepCore.DecideFoundingRoute(
                pRequest.HasOriginClan,
                pRequest.OriginFull,
                pRequest.HasBranchClan,
                pRequest.BranchFull,
                pRequest.EligibleAsFounder,
                pRequest.IsLegitFounder,
                (pRequest.IsCityLeader || pRequest.IsMilitaryOfficer) && !pRequest.IsKing);

            switch (route)
            {
                case Chinese_Name.utils.ClanSweepRoute.JoinOrigin:
                    decision.Kind = ClanFoundingDecisionKind.JoinOrigin;
                    decision.Reason = "归宗";
                    return decision;

                case Chinese_Name.utils.ClanSweepRoute.JoinBranch:
                    decision.Kind = ClanFoundingDecisionKind.JoinBranch;
                    decision.Reason = "入别支";
                    return decision;

                case Chinese_Name.utils.ClanSweepRoute.FoundSubline:
                    decision.Kind = ClanFoundingDecisionKind.FoundSubline;
                    decision.Reason = "本宗已满，别子立小宗";
                    return decision;

                case Chinese_Name.utils.ClanSweepRoute.FoundRoot:
                    decision.Kind = ClanFoundingDecisionKind.FoundNew;
                    decision.Reason = "别子立族";
                    return decision;

                default:
                    decision.Kind = ClanFoundingDecisionKind.Reject;
                    decision.Reason = pRequest.HasOriginClan
                        ? "本宗已满且无立族资格"
                        : "无太祖或在任太守立根族资格，保持无族";
                    return decision;
            }
        }

        public static ClanSplitDecision DecideClanSplit(ClanSplitRequest pRequest)
        {
            var decision = new ClanSplitDecision();
            if (pRequest == null)
            {
                decision.Kind = ClanSplitDecisionKind.Keep;
                decision.Reason = "缺少分宗请求";
                return decision;
            }

            // 判定阶梯（8.5.15 / v1.42）：绝对禁（关系、女性、宗子线、君统）→ 操作上限（名额）
            // → 可计算性（房祖）→ 量（房内世次）→ 承嗣线 → 放行。
            // 「还差几世」只有房祖算得出时才有意义，所以世次必须排在房祖之后。
            if (pRequest.CandidateRelation != RelationKind.Direct &&
                pRequest.CandidateRelation != RelationKind.Collateral)
            {
                decision.Kind = ClanSplitDecisionKind.Keep;
                decision.Reason = "谱系证明不足";
                return decision;
            }

            if (pRequest.CandidateFemale)
            {
                decision.Kind = ClanSplitDecisionKind.Keep;
                decision.Reason = "女性不得为小宗始祖";
                return decision;
            }

            if (pRequest.CandidateOnChiefLine)
            {
                decision.Kind = ClanSplitDecisionKind.Keep;
                decision.Reason = "宗子本人一系不分出";
                return decision;
            }

            if (pRequest.CandidateOnKingshipLine)
            {
                decision.Kind = ClanSplitDecisionKind.Keep;
                decision.Reason = "君统直系不分（8.5.13）";
                return decision;
            }

            if (pRequest.MaxSplits <= 0 || pRequest.SplitsUsed >= pRequest.MaxSplits)
            {
                decision.Kind = ClanSplitDecisionKind.Keep;
                decision.Reason = "本次宗子更替分宗名额已满";
                return decision;
            }

            // 宪法 8.5.15：房祖不可考就不分。算不出世次时按始祖或 Actor.data.generation 兜底
            // 等于又回到「单房老族永不分宗」的旧 bug。
            if (!pRequest.HouseKnown)
            {
                decision.Kind = ClanSplitDecisionKind.Keep;
                decision.Reason = "房祖不可考";
                return decision;
            }

            if (pRequest.HouseGeneration < pRequest.Threshold)
            {
                decision.Kind = ClanSplitDecisionKind.Keep;
                decision.Reason = "未满五服";
                return decision;
            }

            // 宪法 8.5.14（v1.42 收窄）：只护承嗣线 L(r)，不再整房保护。
            // 整房保护让单房族全族都算承嗣候补，save4 的 101 族 273 年零分宗。
            if (pRequest.CandidateOnHeirLine)
            {
                decision.Kind = ClanSplitDecisionKind.Keep;
                decision.Reason = "承嗣候补不分（8.5.14）";
                return decision;
            }

            decision.Kind = ClanSplitDecisionKind.Split;
            decision.Reason = "五服别族";
            return decision;
        }

        private static SuccessionDecision SelectActingChief(SuccessionRequest pRequest,
            long root, Func<long, GenealogyProof> pProof)
        {
            var decision = new SuccessionDecision();
            IReadOnlyList<SuccessionCandidate> candidates = pRequest.ActingCandidates
                ?? Array.Empty<SuccessionCandidate>();
            var ranked = new List<RankedCandidate>();

            for (int i = 0; i < candidates.Count; i++)
            {
                SuccessionCandidate candidate = candidates[i];
                if (!CanEnterPool(candidate, pRequest.PreviousId)) continue;
                if (!IsSexAllowed(candidate.Female, pRequest.Gender)) continue;

                GenealogyProof proof = NormalizeProof(GetProof(candidate.Id, pProof), root);
                if (proof.Kind != RelationKind.Direct && proof.Kind != RelationKind.Collateral)
                    continue;

                int distance = proof.UpDepth + proof.DownDepth;
                ranked.Add(new RankedCandidate(candidate, distance, "尊长摄理", proof));
            }

            if (ranked.Count == 0) return decision;

            ranked.Sort(CompareActing);
            decision.Kind = SuccessionDecisionKind.ActingChief;
            decision.ActingChiefId = ranked[0].Candidate.Id;
            decision.Tier = ranked[0].Tier;
            decision.TierName = ranked[0].TierName;
            decision.Proof = ranked[0].Proof;
            return decision;
        }

        private static bool CanEnterPool(SuccessionCandidate pCandidate, long pPreviousId)
        {
            return pCandidate.Id > 0L
                && pCandidate.Alive
                && pCandidate.Eligible
                && pCandidate.Id != pPreviousId;
        }

        /// <summary>单一事实源：性别法判定只在内核 SexAllowed 一处，这里转发。</summary>
        private static bool IsSexAllowed(bool pFemale, GenderLaw pLaw)
        {
            return SuccessionKernel.SexAllowed(pFemale, pLaw);
        }

        private static int ResolveTier(SuccessionCandidate pCandidate,
            SuccessionRequest pRequest, GenealogyProof pProof)
        {
            if (IsChildOnLine(pCandidate, pRequest))
            {
                return pCandidate.IsPrimaryConsortChild ? TierPrimaryChild : TierOtherChild;
            }

            if (pProof.Kind == RelationKind.Direct)
            {
                return TierDirectGrandchild;
            }

            if (pProof.Kind != RelationKind.Collateral)
            {
                return 0;
            }

            return pRequest.Scope == SuccessionScope.ClanHeadship
                ? ResolveClanTier(pProof, pRequest)
                : ResolveKingshipTier(pProof, pRequest);
        }

        private static bool IsChildOnLine(SuccessionCandidate pCandidate,
            SuccessionRequest pRequest)
        {
            switch (pRequest.Descent)
            {
                case DescentLaw.Patrilineal:
                    return pCandidate.FatherId == pRequest.PreviousId;
                case DescentLaw.Matrilineal:
                    return pCandidate.MotherId == pRequest.PreviousId;
                default:
                    return pCandidate.FatherId == pRequest.PreviousId ||
                           pCandidate.MotherId == pRequest.PreviousId;
            }
        }

        private static int ResolveKingshipTier(GenealogyProof pProof,
            SuccessionRequest pRequest)
        {
            if (IsSameParentSibling(pProof, pRequest)) return TierSibling;
            if (IsSiblingChild(pProof, pRequest)) return TierSiblingChild;
            if (pProof.UpDepth == 2 && pProof.DownDepth == 2)
                return TierSameGenerationCousin;
            return TierOtherKin;
        }

        private static int ResolveClanTier(GenealogyProof pProof,
            SuccessionRequest pRequest)
        {
            // 宗祧不认兄终弟及、同代堂亲或长辈；只认下一代。
            if (pProof.UpDepth == 1 && pProof.DownDepth == 1) return 0;
            if (pProof.UpDepth == 1 && pProof.DownDepth == 2) return TierSiblingChild;
            if (pProof.DownDepth > pProof.UpDepth)
            {
                int extra = pProof.DownDepth - pProof.UpDepth - 1;
                return TierSiblingChild + Math.Min(extra, 9);
            }

            return 0;
        }

        private static bool IsSameParentSibling(GenealogyProof pProof,
            SuccessionRequest pRequest)
        {
            if (pProof.UpDepth != 1 || pProof.DownDepth != 1) return false;
            return IsPreviousParent(pProof.CommonAncestorId, pRequest);
        }

        private static bool IsSiblingChild(GenealogyProof pProof,
            SuccessionRequest pRequest)
        {
            if (pProof.UpDepth != 1 || pProof.DownDepth != 2) return false;
            return IsPreviousParent(pProof.CommonAncestorId, pRequest);
        }

        private static bool IsPreviousParent(long pAncestorId, SuccessionRequest pRequest)
        {
            if (pRequest.Descent == DescentLaw.Patrilineal)
            {
                return pRequest.PreviousFatherId <= 0L ||
                       pAncestorId == pRequest.PreviousFatherId;
            }

            if (pRequest.Descent == DescentLaw.Matrilineal)
            {
                return pRequest.PreviousMotherId <= 0L ||
                       pAncestorId == pRequest.PreviousMotherId;
            }

            bool hasFather = pRequest.PreviousFatherId > 0L;
            bool hasMother = pRequest.PreviousMotherId > 0L;
            if (!hasFather && !hasMother) return true;
            if (hasFather && pAncestorId == pRequest.PreviousFatherId) return true;
            if (hasMother && pAncestorId == pRequest.PreviousMotherId) return true;
            return false;
        }

        private static GenealogyProof GetProof(long pId, Func<long, GenealogyProof> pProof)
        {
            if (pProof == null) return GenealogyProof.Unknown(-1L);
            try
            {
                return pProof(pId);
            }
            catch
            {
                return GenealogyProof.Unknown(-1L);
            }
        }

        private static GenealogyProof NormalizeProof(GenealogyProof pProof, long pRoot)
        {
            if (pProof.Kind == RelationKind.Direct)
            {
                if (pProof.RootId != pRoot ||
                    pProof.CommonAncestorId != pRoot ||
                    pProof.DownDepth < 1 ||
                    !HasCompletePath(pProof.Path, pRoot))
                {
                    return GenealogyProof.Unknown(pRoot);
                }

                return pProof;
            }

            if (pProof.Kind == RelationKind.Collateral)
            {
                if (pProof.RootId != pRoot ||
                    pProof.CommonAncestorId <= 0L ||
                    pProof.UpDepth <= 0 ||
                    pProof.DownDepth <= 0 ||
                    !HasCompletePath(pProof.Path, pRoot))
                {
                    return GenealogyProof.Unknown(pRoot);
                }

                return pProof;
            }

            return GenealogyProof.Unknown(pRoot);
        }

        private static bool HasCompletePath(long[] pPath, long pRoot)
        {
            return pPath != null && pPath.Length > 0 && pPath[0] == pRoot;
        }

        private static int CompareRanked(RankedCandidate pA, RankedCandidate pB)
        {
            int compare = pA.Tier.CompareTo(pB.Tier);
            if (compare != 0) return compare;

            compare = BirthOrder(pA.Candidate).CompareTo(BirthOrder(pB.Candidate));
            if (compare != 0) return compare;

            compare = pB.Candidate.Adult.CompareTo(pA.Candidate.Adult);
            if (compare != 0) return compare;

            compare = ProofDistance(pA).CompareTo(ProofDistance(pB));
            if (compare != 0) return compare;

            return pA.Candidate.Id.CompareTo(pB.Candidate.Id);
        }

        private static int CompareActing(RankedCandidate pA, RankedCandidate pB)
        {
            int compare = pA.Tier.CompareTo(pB.Tier);
            if (compare != 0) return compare;

            compare = BirthOrder(pA.Candidate).CompareTo(BirthOrder(pB.Candidate));
            if (compare != 0) return compare;

            compare = pB.Candidate.Adult.CompareTo(pA.Candidate.Adult);
            if (compare != 0) return compare;

            return pA.Candidate.Id.CompareTo(pB.Candidate.Id);
        }

        private static int BirthOrder(SuccessionCandidate pCandidate)
        {
            return pCandidate.BirthOrder > 0 ? pCandidate.BirthOrder : int.MaxValue;
        }

        private static int ProofDistance(RankedCandidate pRanked)
        {
            return pRanked.Proof.UpDepth + pRanked.Proof.DownDepth;
        }

        private static string TierName(int pTier, SuccessionScope pScope)
        {
            if (pTier == TierOppositeSex) return "异性承接";
            if (pTier == TierPrimaryChild) return "嫡子";
            if (pTier == TierOtherChild) return "其余子";
            if (pTier == TierDirectGrandchild) return "直系孙";

            if (pScope == SuccessionScope.ClanHeadship)
            {
                if (pTier == TierSiblingChild) return "兄弟之子";
                if (pTier > TierSiblingChild) return "下一辈同线宗亲";
                return "同线宗亲";
            }

            if (pTier == TierSibling) return "同父弟";
            if (pTier == TierSiblingChild) return "兄弟之子";
            if (pTier == TierSameGenerationCousin) return "同代堂亲";
            return "同线宗亲";
        }
    }
}
