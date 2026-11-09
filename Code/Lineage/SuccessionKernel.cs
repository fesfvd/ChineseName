using System;
using System.Collections.Generic;
using Chinese_Name.constants;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// P2 继承内核：所有「该由谁继位」的判断都收在这里，纯函数、无副作用。
    ///
    /// 输入是事实（候选、谱系证明、四维、城数、掷骰值），输出是决策；
    /// 不读 Actor / Kingdom / Clan / World.world / DataS，不取当前时间，不掷骰。
    /// P3 的 SuccessionEffects 负责把决策写回世界，P2 阶段生产代码不调用本类。
    ///
    /// 规则来源：docs/PATRIARCHAL_CONSTITUTION.md 4.2–4.6、5.1–5.4、6.2、11.9–11.11。
    /// </summary>
    public static class SuccessionKernel
    {
        public const int TierPrimaryChild = 1;
        public const int TierOtherChild = 2;
        public const int TierDescendant = 3;
        public const int TierSibling = 4;
        public const int TierSiblingChild = 5;
        public const int TierCousin = 6;
        public const int TierOtherKin = 7;

        // 宗祧档位独立编号（附录 A 只有五档），不复用王位档位常量。
        public const int ChiefTierPrimaryChild = 1;
        public const int ChiefTierOtherChild = 2;
        public const int ChiefTierDescendant = 3;
        public const int ChiefTierNephew = 4;
        public const int ChiefTierNextGeneration = 5;

        private const int ConsortPrimary = 1;
        private const int UnknownOrder = 0;

        // ── 王位 ────────────────────────────────────────────────────

        /// <summary>
        /// 选王。顺序：血亲 1–7 档 → 群雄逐鹿 → 本国领主改朝 → 举国择贤改朝 → Pending。
        /// 女性在 MaleOnly/FemaleOnly 下不进正常档；平权法度男女同池。
        /// </summary>
        public static KingdomDecision SelectKing(KingdomSuccessionRequest pRequest)
        {
            if (pRequest == null) return KingdomDecision.Of(KingdomOutcome.Pending, "REQUEST_NULL");

            KingdomCandidate best = null;
            int best_tier = 0;

            if (pRequest.Candidates != null)
            {
                for (int i = 0; i < pRequest.Candidates.Count; i++)
                {
                    KingdomCandidate candidate = pRequest.Candidates[i];
                    if (!KingEligible(candidate, pRequest)) continue;

                    int tier = KingTier(candidate, pRequest);
                    if (tier <= 0) continue;

                    if (best == null ||
                        CompareKing(candidate, tier, best, best_tier, pRequest.Descent) < 0)
                    {
                        best = candidate;
                        best_tier = tier;
                    }
                }
            }

            if (best != null)
            {
                KingdomDecision heir = KingdomDecision.Of(KingdomOutcome.Heir, "HEIR");
                heir.KingId = best.Id;
                heir.Tier = best_tier;
                heir.TierName = KingTierName(best_tier);
                heir.ConsumesReign = true;
                heir.RealmChanges = false;
                heir.NextPolity = HeirPolity(pRequest.Polity, best.Id);
                heir.FounderId = heir.NextPolity.DynastyFounderId;
                return heir;
            }

            if (CanSchism(pRequest))
            {
                KingdomDecision schism = KingdomDecision.Of(KingdomOutcome.Schism, "SCHISM");
                schism.Tier = 0;
                schism.NextPolity = pRequest.Polity;
                schism.FounderId = pRequest.Polity.DynastyFounderId;
                return schism;
            }

            LordCandidate lord = PickLord(pRequest);
            if (lord != null)
            {
                KingdomDecision reform = KingdomDecision.Of(KingdomOutcome.LordReform, "LORD_REFORM");
                reform.KingId = lord.Id;
                reform.FounderId = lord.Id;
                reform.RealmChanges = true;
                reform.ConsumesReign = true;
                reform.TierName = "Lord";
                reform.NextPolity = PolityState.Dynastic(lord.Id);
                return reform;
            }

            // 宪法 11.10.4 / 11.9.1(4)：举国择贤只在「本国连一个城主都没有」时兜底。
            // 有城主但一个都不合格（幼主、已即位过、性别不合）时不再抓个路人异姓改朝——
            // 那正是用户否掉的「和平取贤继承」；改为 Pending 等事件（成年、城主更替）重试。
            if (pRequest.Lords != null && pRequest.Lords.Count > 0)
            {
                KingdomDecision waiting = KingdomDecision.Of(KingdomOutcome.Pending,
                    "LORDS_NOT_ELIGIBLE");
                waiting.NextPolity = pRequest.Polity;
                waiting.FounderId = pRequest.Polity.DynastyFounderId;
                return waiting;
            }

            SageCandidate sage = PickSage(pRequest);
            if (sage != null)
            {
                KingdomDecision reform = KingdomDecision.Of(KingdomOutcome.SageReform, "SAGE_REFORM");
                reform.KingId = sage.Id;
                reform.FounderId = sage.Id;
                reform.RealmChanges = true;
                reform.ConsumesReign = true;
                reform.TierName = "Sage";
                reform.NextPolity = PolityState.Dynastic(sage.Id);
                return reform;
            }

            KingdomDecision pending = KingdomDecision.Of(KingdomOutcome.Pending, "NO_QUALIFIED_MALE");
            pending.NextPolity = pRequest.Polity;
            pending.FounderId = pRequest.Polity.DynastyFounderId;
            return pending;
        }

        /// <summary>
        /// 法统迁移的唯一入口。王位继承不改太祖；改朝以新君为太祖；
        /// 裂国与 Pending 保持原法统（旧国仍记旧朝）。
        /// </summary>
        public static PolityState TransitionPolity(PolityState pCurrent, KingdomDecision pDecision)
        {
            if (pDecision == null) return pCurrent;

            if (pDecision.Outcome == KingdomOutcome.Heir)
            {
                return HeirPolity(pCurrent, pDecision.KingId);
            }

            if (pDecision.Outcome == KingdomOutcome.LordReform ||
                pDecision.Outcome == KingdomOutcome.SageReform)
            {
                if (pDecision.KingId <= 0L) return pCurrent;
                return PolityState.Dynastic(pDecision.KingId);
            }

            return pCurrent;
        }

        // ── 宗祧 ────────────────────────────────────────────────────

        /// <summary>
        /// 选宗子。宗祧只纵向：嫡子 → 其余子 → 直系后代 → 兄弟之子 → 下一辈同线；
        /// 兄弟本人不算（6.2.1 不认兄终弟及），女性不为宗子 → 摄理。
        /// </summary>
        public static ChiefDecision SelectChief(ChiefRequest pRequest)
        {
            if (pRequest == null) return ChiefDecision.Of(ChiefOutcome.Vacant, "REQUEST_NULL");

            ChiefCandidate best = null;
            int best_tier = 0;

            if (pRequest.Candidates != null)
            {
                for (int i = 0; i < pRequest.Candidates.Count; i++)
                {
                    ChiefCandidate candidate = pRequest.Candidates[i];
                    if (!ChiefEligible(candidate, pRequest)) continue;

                    int tier = ChiefTier(candidate, pRequest);
                    if (tier <= 0) continue;

                    if (best == null ||
                        CompareChief(candidate, tier, best, best_tier) < 0)
                    {
                        best = candidate;
                        best_tier = tier;
                    }
                }
            }

            if (best != null)
            {
                ChiefDecision chief = ChiefDecision.Of(ChiefOutcome.Chief, "CHIEF");
                chief.ChiefId = best.Id;
                chief.Tier = best_tier;
                chief.TierName = ChiefTierName(best_tier);
                return chief;
            }

            if (pRequest.ActingCandidates != null)
            {
                for (int i = 0; i < pRequest.ActingCandidates.Count; i++)
                {
                    long acting = pRequest.ActingCandidates[i];
                    if (acting <= 0L || acting == pRequest.PreviousId) continue;

                    ChiefDecision decision = ChiefDecision.Of(ChiefOutcome.Acting, "ACTING_CHIEF");
                    decision.ActingId = acting;
                    return decision;
                }
            }

            return ChiefDecision.Of(ChiefOutcome.Vacant, "NO_CHIEF_NO_ACTING");
        }

        // ── 王位档位与排序 ──────────────────────────────────────────

        private static bool KingEligible(KingdomCandidate pCandidate, KingdomSuccessionRequest pRequest)
        {
            if (pCandidate == null) return false;
            if (pCandidate.Id <= 0L || pCandidate.Id == pRequest.PreviousId) return false;
            if (!pCandidate.Alive || !pCandidate.Eligible || !pCandidate.InKingdom) return false;
            if (IsReigned(pRequest.ReignedIds, pCandidate.Id)) return false;
            return SexAllowed(pCandidate.Female, pRequest.Gender);
        }

        /// <summary>
        /// 档位只看真实亲疏，不因未成年降档：1 嫡子、2 其余子、3 直系后代、
        /// 4 兄弟、5 兄弟之子、6 同代堂亲、7 其他同线宗亲。
        /// </summary>
        private static int KingTier(KingdomCandidate pCandidate, KingdomSuccessionRequest pRequest)
        {
            GenealogyProof proof = pCandidate.Proof;
            if (!Usable(proof, pRequest.PreviousId)) return 0;

            if (proof.Kind == RelationKind.Direct)
            {
                if (proof.UpDepth != 0) return 0;
                if (proof.DownDepth == 1)
                    return pCandidate.ConsortClass == ConsortPrimary ? TierPrimaryChild : TierOtherChild;
                if (proof.DownDepth >= 2) return TierDescendant;
                return 0;
            }

            if (proof.Kind != RelationKind.Collateral) return 0;
            if (proof.DownDepth < 1) return 0;

            if (proof.UpDepth == 1)
            {
                if (proof.DownDepth == 1) return TierSibling;
                if (proof.DownDepth == 2) return TierSiblingChild;
                return TierOtherKin;
            }

            if (proof.UpDepth == 2 && proof.DownDepth == 2) return TierCousin;
            return TierOtherKin;
        }

        private static int CompareKing(KingdomCandidate pLeft, int pLeftTier,
            KingdomCandidate pRight, int pRightTier, DescentLaw pDescent)
        {
            if (pLeftTier != pRightTier) return pLeftTier < pRightTier ? -1 : 1;

            int order = 0;
            switch (pLeftTier)
            {
                case TierPrimaryChild:
                case TierOtherChild:
                case TierSibling:
                    order = CompareOwn(pLeft, pRight);
                    break;

                case TierDescendant:
                    order = CompareHouse(pLeft, pRight);
                    if (order == 0) order = CompareOwn(pLeft, pRight);
                    break;

                case TierSiblingChild:
                case TierCousin:
                case TierOtherKin:
                    if (pLeftTier == TierOtherKin)
                    {
                        order = CompareDistance(pLeft.Proof, pRight.Proof);
                        if (order != 0) break;
                        order = CompareDirection(pLeft.Proof, pRight.Proof);
                        if (order != 0) break;
                    }

                    order = CompareBranch(pLeft, pRight);
                    if (order == 0) order = CompareBirth(pLeft.BirthOrder, pRight.BirthOrder);
                    break;
            }

            if (order != 0) return order;

            // 幼主优先：同档同键时成年人先，但绝不因为未成年而降档或提前过滤。
            if (pLeft.Adult != pRight.Adult) return pLeft.Adult ? -1 : 1;

            order = CompareDistance(pLeft.Proof, pRight.Proof);
            if (order != 0) return order;

            return pLeft.Id.CompareTo(pRight.Id);
        }

        /// <summary>候选人自己的嫡庶（嫡先）与出生序（长先）。</summary>
        private static int CompareOwn(KingdomCandidate pLeft, KingdomCandidate pRight)
        {
            if (pLeft.ConsortClass == ConsortPrimary && pRight.ConsortClass != ConsortPrimary) return -1;
            if (pRight.ConsortClass == ConsortPrimary && pLeft.ConsortClass != ConsortPrimary) return 1;
            return CompareBirth(pLeft.BirthOrder, pRight.BirthOrder);
        }

        /// <summary>王位房秩：承重序口径见 <see cref="CompareHouseCore"/>。</summary>
        private static int CompareHouse(KingdomCandidate pLeft, KingdomCandidate pRight)
        {
            return CompareHouseCore(pLeft.Proof.Path, pLeft.PathConsort, pLeft.PathBirthOrder,
                pRight.Proof.Path, pRight.PathConsort, pRight.PathBirthOrder);
        }

        /// <summary>
        /// 房秩（承重序）：沿证明路径从根往下一层层比「该层祖先是否嫡出 → 出生序」，
        /// 第一个可判定的层决定胜负；路径完全相同才轮到候选人自己（由调用方补）。
        /// 任一层证据不足即跳过该层；只有嫡庶与出生序都判不出来时才用节点 id 定序——
        /// 那只是确定性的稳定次序，不冒充礼制证据（同一次比较里保证可复现，不代表优先级）。
        /// 王位与宗祧共用本核心：D22 的用途差异在档位与后续补键，不在房秩。
        /// </summary>
        private static int CompareHouseCore(long[] pLeftPath, int[] pLeftConsort, int[] pLeftBirth,
            long[] pRightPath, int[] pRightConsort, int[] pRightBirth)
        {
            int left_length = pLeftPath == null ? 0 : pLeftPath.Length;
            int right_length = pRightPath == null ? 0 : pRightPath.Length;
            int length = Math.Min(left_length, right_length);

            for (int i = 1; i < length - 1; i++)
            {
                if (pLeftConsort == null || i >= pLeftConsort.Length) continue;
                if (pLeftBirth == null || i >= pLeftBirth.Length) continue;
                if (pRightConsort == null || i >= pRightConsort.Length) continue;
                if (pRightBirth == null || i >= pRightBirth.Length) continue;

                int left_consort = pLeftConsort[i];
                int right_consort = pRightConsort[i];
                if (left_consort != right_consort) return left_consort < right_consort ? -1 : 1;

                int left_birth = pLeftBirth[i];
                int right_birth = pRightBirth[i];
                if (left_birth > UnknownOrder && right_birth > UnknownOrder && left_birth != right_birth)
                    return left_birth < right_birth ? -1 : 1;

                // 嫡庶与出生序都没分出胜负时才比节点 id：只为排序确定性，不是礼制判据。
                long left_node = pLeftPath[i];
                long right_node = pRightPath[i];
                if (left_node != right_node) return left_node < right_node ? -1 : 1;
            }

            return 0;
        }

        /// <summary>
        /// 旁支房秩：兄弟之子看其父（兄弟）那一房，堂亲看其父（叔伯）那一房，
        /// 其他宗亲看共同祖先下的第一个下行节点；本人就是该节点时比本人。
        /// </summary>
        private static int CompareBranch(KingdomCandidate pLeft, KingdomCandidate pRight)
        {
            int left_index = BranchIndex(pLeft.Proof);
            int right_index = BranchIndex(pRight.Proof);
            if (left_index < 0 || right_index < 0) return 0;

            if (!NodeFacts(pLeft, left_index, out int left_consort, out int left_birth)) return 0;
            if (!NodeFacts(pRight, right_index, out int right_consort, out int right_birth)) return 0;

            if (left_consort != right_consort) return left_consort < right_consort ? -1 : 1;

            if (left_birth > UnknownOrder && right_birth > UnknownOrder && left_birth != right_birth)
                return left_birth < right_birth ? -1 : 1;

            long left_node = pLeft.Proof.Path[left_index];
            long right_node = pRight.Proof.Path[right_index];
            if (left_node != right_node) return left_node < right_node ? -1 : 1;
            return 0;
        }

        private static int BranchIndex(GenealogyProof pProof)
        {
            if (pProof.Path == null || pProof.Path.Length < 2) return -1;
            if (pProof.DownDepth >= 2) return pProof.UpDepth + 1;
            return pProof.Path.Length - 1;
        }

        private static bool NodeFacts(KingdomCandidate pCandidate, int pIndex,
            out int pConsort, out int pBirth)
        {
            pConsort = 0;
            pBirth = 0;
            if (pCandidate.Proof.Path == null || pIndex < 0 || pIndex >= pCandidate.Proof.Path.Length)
                return false;
            if (pCandidate.PathConsort == null || pIndex >= pCandidate.PathConsort.Length) return false;
            if (pCandidate.PathBirthOrder == null || pIndex >= pCandidate.PathBirthOrder.Length) return false;

            pConsort = pCandidate.PathConsort[pIndex];
            pBirth = pCandidate.PathBirthOrder[pIndex];
            return true;
        }

        private static int CompareBirth(int pLeft, int pRight)
        {
            if (pLeft <= UnknownOrder || pRight <= UnknownOrder || pLeft == pRight) return 0;
            return pLeft < pRight ? -1 : 1;
        }

        private static int CompareDistance(GenealogyProof pLeft, GenealogyProof pRight)
        {
            int left = ProofDistance(pLeft);
            int right = ProofDistance(pRight);
            if (left == right) return 0;
            return left < right ? -1 : 1;
        }

        private static int CompareDirection(GenealogyProof pLeft, GenealogyProof pRight)
        {
            int left = DirectionRank(pLeft);
            int right = DirectionRank(pRight);
            if (left == right) return 0;
            return left < right ? -1 : 1;
        }

        /// <summary>同辈 0 → 下行 1 → 上行 2（5.2.7）。</summary>
        private static int DirectionRank(GenealogyProof pProof)
        {
            if (pProof.UpDepth == pProof.DownDepth) return 0;
            return pProof.DownDepth > pProof.UpDepth ? 1 : 2;
        }

        private static int ProofDistance(GenealogyProof pProof)
        {
            return pProof.UpDepth + pProof.DownDepth;
        }

        private static bool Usable(GenealogyProof pProof, long pRootId)
        {
            if (pProof.Path == null || pProof.Path.Length < 2) return false;
            if (pProof.Path[0] != pRootId) return false;
            return pProof.Kind == RelationKind.Direct || pProof.Kind == RelationKind.Collateral;
        }

        // ── 宗祧档位与排序 ──────────────────────────────────────────

        private static bool ChiefEligible(ChiefCandidate pCandidate, ChiefRequest pRequest)
        {
            if (pCandidate == null) return false;
            if (pCandidate.Id <= 0L || pCandidate.Id == pRequest.PreviousId) return false;
            if (!pCandidate.Alive || !pCandidate.InClan) return false;
            return SexAllowed(pCandidate.Female, pRequest.Gender);
        }

        private static int ChiefTier(ChiefCandidate pCandidate, ChiefRequest pRequest)
        {
            GenealogyProof proof = pCandidate.Proof;
            if (proof.Path == null || proof.Path.Length < 2) return 0;
            if (proof.Path[0] != pRequest.PreviousId) return 0;

            if (proof.Kind == RelationKind.Direct)
            {
                if (proof.UpDepth != 0) return 0;
                if (proof.DownDepth == 1)
                    return pCandidate.ConsortClass == ConsortPrimary
                        ? ChiefTierPrimaryChild
                        : ChiefTierOtherChild;
                if (proof.DownDepth >= 2) return ChiefTierDescendant;
                return 0;
            }

            if (proof.Kind != RelationKind.Collateral) return 0;

            // 宗祧只纵向：候选人必须比前任低一辈（Down > Up）。
            // 不能只认 UpDepth == 1：兄弟之子是侄（Up1Down2），
            // 但「下一辈同线宗亲」还包括堂兄弟之子（Up2Down3）、从堂侄孙（Up3Down4）……
            // 旧实现 P2 把这一档写成只认 Up1，导致大宗绝嗣后明明有下一辈男丁，
            // 内核却一直返回无宗子、只能年年摄理（2026-11-07 实机反馈）。
            if (proof.DownDepth <= proof.UpDepth) return 0;

            if (proof.UpDepth == 1 && proof.DownDepth == 2) return ChiefTierNephew;
            return ChiefTierNextGeneration;
        }

        private static int CompareChief(ChiefCandidate pLeft, int pLeftTier,
            ChiefCandidate pRight, int pRightTier)
        {
            if (pLeftTier != pRightTier) return pLeftTier < pRightTier ? -1 : 1;

            int order;
            if (pLeftTier == ChiefTierDescendant)
            {
                order = CompareChiefHouse(pLeft, pRight);
                if (order == 0) order = CompareChiefOwn(pLeft, pRight);
            }
            else if (pLeftTier == ChiefTierPrimaryChild || pLeftTier == ChiefTierOtherChild)
            {
                order = CompareChiefOwn(pLeft, pRight);
            }
            else
            {
                order = CompareChiefBranch(pLeft, pRight);
                if (order == 0) order = CompareBirth(pLeft.BirthOrder, pRight.BirthOrder);
            }

            if (order != 0) return order;

            if (pLeft.Adult != pRight.Adult) return pLeft.Adult ? -1 : 1;

            order = ProofDistance(pLeft.Proof) - ProofDistance(pRight.Proof);
            if (order != 0) return order < 0 ? -1 : 1;

            return pLeft.Id.CompareTo(pRight.Id);
        }

        private static int CompareChiefOwn(ChiefCandidate pLeft, ChiefCandidate pRight)
        {
            if (pLeft.ConsortClass == ConsortPrimary && pRight.ConsortClass != ConsortPrimary) return -1;
            if (pRight.ConsortClass == ConsortPrimary && pLeft.ConsortClass != ConsortPrimary) return 1;
            return CompareBirth(pLeft.BirthOrder, pRight.BirthOrder);
        }

        /// <summary>宗祧房秩：与王位同口径，见 <see cref="CompareHouseCore"/>。</summary>
        private static int CompareChiefHouse(ChiefCandidate pLeft, ChiefCandidate pRight)
        {
            return CompareHouseCore(pLeft.Proof.Path, pLeft.PathConsort, pLeft.PathBirthOrder,
                pRight.Proof.Path, pRight.PathConsort, pRight.PathBirthOrder);
        }

        private static int CompareChiefBranch(ChiefCandidate pLeft, ChiefCandidate pRight)
        {
            int left_index = BranchIndex(pLeft.Proof);
            int right_index = BranchIndex(pRight.Proof);
            if (left_index < 0 || right_index < 0) return 0;

            if (!ChiefNodeFacts(pLeft, left_index, out int left_consort, out int left_birth)) return 0;
            if (!ChiefNodeFacts(pRight, right_index, out int right_consort, out int right_birth)) return 0;

            if (left_consort != right_consort) return left_consort < right_consort ? -1 : 1;

            if (left_birth > UnknownOrder && right_birth > UnknownOrder && left_birth != right_birth)
                return left_birth < right_birth ? -1 : 1;

            long left_node = pLeft.Proof.Path[left_index];
            long right_node = pRight.Proof.Path[right_index];
            if (left_node != right_node) return left_node < right_node ? -1 : 1;
            return 0;
        }

        private static bool ChiefNodeFacts(ChiefCandidate pCandidate, int pIndex,
            out int pConsort, out int pBirth)
        {
            pConsort = 0;
            pBirth = 0;
            if (pCandidate.Proof.Path == null || pIndex < 0 || pIndex >= pCandidate.Proof.Path.Length)
                return false;
            if (pCandidate.PathConsort == null || pIndex >= pCandidate.PathConsort.Length) return false;
            if (pCandidate.PathBirthOrder == null || pIndex >= pCandidate.PathBirthOrder.Length) return false;

            pConsort = pCandidate.PathConsort[pIndex];
            pBirth = pCandidate.PathBirthOrder[pIndex];
            return true;
        }

        // ── 改朝阶梯 ────────────────────────────────────────────────

        /// <summary>
        /// 群雄逐鹿三条门槛（宪法 11.11.3）：血亲为空由调用点保证，这里只判城、城主、骰值。
        /// 概率按城数分档（宪法 11.11.4）：2–3 城 0.70、≥4 城 0.85；请求显式给 >0 的值时以请求为准。
        /// 请求永远来自运行时决策（无王 tick / UI 预览），不从读档恢复，所以没有「读档不掷」分支；
        /// 上一轮的骰值由边界层持久化成 schism_rolled_for，再由 SchismGate 换算成有效 roll 传进来。
        /// </summary>
        private static bool CanSchism(KingdomSuccessionRequest pRequest)
        {
            if (pRequest.CityCount < 2) return false;
            if (pRequest.NonCapitalCitiesWithLeader < 1) return false;

            float chance = pRequest.SchismChance > 0f
                ? pRequest.SchismChance
                : LineageRules.SchismChance(pRequest.CityCount);
            float roll = pRequest.SchismRoll;
            if (roll < 0f) roll = 0f;
            if (roll > 1f) roll = 1f;
            return roll < chance;
        }

        /// <summary>领主排序：领城多者先，同城数 id 小者先（确定性，不掷骰）。</summary>
        private static LordCandidate PickLord(KingdomSuccessionRequest pRequest)
        {
            LordCandidate best = null;
            if (pRequest.Lords == null) return null;

            for (int i = 0; i < pRequest.Lords.Count; i++)
            {
                LordCandidate lord = pRequest.Lords[i];
                if (lord == null || lord.Id <= 0L || lord.Id == pRequest.PreviousId) continue;
                if (!lord.Alive || !lord.Adult || lord.Reigned) continue;
                if (!SexAllowed(lord.Female, pRequest.Gender)) continue;

                if (best == null ||
                    lord.CityCount > best.CityCount ||
                    (lord.CityCount == best.CityCount && lord.Id < best.Id))
                {
                    best = lord;
                }
            }

            return best;
        }

        /// <summary>择贤：30 战争 + 30 管理 + 25 外交 + 15 智略，平票比总和、年龄小、id 小。</summary>
        private static SageCandidate PickSage(KingdomSuccessionRequest pRequest)
        {
            SageCandidate best = null;
            int best_score = 0;
            int best_total = 0;
            if (pRequest.Sages == null) return null;

            for (int i = 0; i < pRequest.Sages.Count; i++)
            {
                SageCandidate sage = pRequest.Sages[i];
                if (sage == null || sage.Id <= 0L || sage.Id == pRequest.PreviousId) continue;
                if (!sage.Alive || !sage.Adult || !sage.InKingdom || sage.Reigned) continue;
                if (!SexAllowed(sage.Female, pRequest.Gender)) continue;

                int score = SageScore(sage);
                int total = sage.Warfare + sage.Stewardship + sage.Diplomacy + sage.Intelligence;

                if (best == null || score > best_score ||
                    (score == best_score && total > best_total) ||
                    (score == best_score && total == best_total && sage.Age < best.Age) ||
                    (score == best_score && total == best_total && sage.Age == best.Age && sage.Id < best.Id))
                {
                    best = sage;
                    best_score = score;
                    best_total = total;
                }
            }

            return best;
        }

        /// <summary>四维公式单独暴露，便于单测与账本复盘；整数运算，不四舍五入。</summary>
        public static int SageScore(SageCandidate pCandidate)
        {
            if (pCandidate == null) return 0;
            return 30 * pCandidate.Warfare
                   + 30 * pCandidate.Stewardship
                   + 25 * pCandidate.Diplomacy
                   + 15 * pCandidate.Intelligence;
        }

        // ── 公共小工具 ──────────────────────────────────────────────

        /// <summary>法度性别：平权不限；MaleOnly 只收男；FemaleOnly 只收女。</summary>
        public static bool SexAllowed(bool pFemale, GenderLaw pLaw)
        {
            if (pLaw == GenderLaw.Equal) return true;
            if (pLaw == GenderLaw.FemaleOnly) return pFemale;
            return !pFemale;
        }

        private static bool IsReigned(IReadOnlyList<long> pReignedIds, long pId)
        {
            if (pReignedIds == null) return false;
            for (int i = 0; i < pReignedIds.Count; i++)
            {
                if (pReignedIds[i] == pId) return true;
            }

            return false;
        }

        private static PolityState HeirPolity(PolityState pCurrent, long pKingId)
        {
            if (pKingId <= 0L) return pCurrent;

            if (pCurrent.Authority == PolityAuthority.None)
                return PolityState.Dynastic(pKingId);

            // 旧朝（含临时法统保留的旧太祖）延续；太祖缺失就留 -1，不追认。
            return PolityState.Dynastic(pCurrent.DynastyFounderId);
        }

        private static string KingTierName(int pTier)
        {
            switch (pTier)
            {
                case TierPrimaryChild: return "PrimaryChild";
                case TierOtherChild: return "OtherChild";
                case TierDescendant: return "Descendant";
                case TierSibling: return "Sibling";
                case TierSiblingChild: return "SiblingChild";
                case TierCousin: return "Cousin";
                case TierOtherKin: return "OtherKin";
                default: return string.Empty;
            }
        }

        private static string ChiefTierName(int pTier)
        {
            switch (pTier)
            {
                case ChiefTierPrimaryChild: return "PrimaryChild";
                case ChiefTierOtherChild: return "OtherChild";
                case ChiefTierDescendant: return "Descendant";
                case ChiefTierNephew: return "Nephew";
                case ChiefTierNextGeneration: return "NextGeneration";
                default: return string.Empty;
            }
        }
    }
}
