using System;
using System.Collections.Generic;
using Chinese_Name.constants;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// P2 继承内核：所有「该由谁继位」的判断都收在这里，纯函数、无副作用。
    ///
    /// 输入是事实（候选、谱系证明、四维、一次门状态），输出是决策；
    /// 不读 Actor / Kingdom / Clan / World.world / DataS，不取当前时间，不掷骰。
    /// 生产入口是 PatriarchalSystem 的请求构建与 SelectKing；SuccessionEffects 负责把决策写回世界。
    ///
    /// 规则来源：docs/PATRIARCHAL_CONSTITUTION.md 4.2–4.6、5.1–5.4、6.2、11.9–11.11、11.18、11.21。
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
        /// 选王。顺序：血亲 1–7 档 → 断统分地 → 本国领主改朝 → 举国择贤改朝 → Pending。
        /// 女性在 MaleOnly/FemaleOnly 下不进正常档；平权法度男女同池。
        /// 改朝（领主/择贤，宪法 11.21）任何法度都只出男性：女性可承接既有法统，不得为太祖。
        /// </summary>
        public static KingdomDecision SelectKing(KingdomSuccessionRequest pRequest)
        {
            if (pRequest == null) return KingdomDecision.Of(KingdomOutcome.Pending, "REQUEST_NULL");

            KingdomCandidate best = null;
            int best_tier = 0;
            var eligible_heirs = CollectKingPool(pRequest);
            var snapshot = new RankSnapshot();

            foreach (var entry in eligible_heirs)
            {
                KingdomCandidate candidate = entry.Candidate;
                if (candidate.Id == pRequest.DesignatedHeirId)
                {
                    best = candidate;
                    best_tier = entry.Tier;
                    break;
                }
                snapshot.Add(candidate.Proof, candidate.PathConsort, candidate.PathBirthOrder);
            }

            if (best == null)
            {
                foreach (var entry in eligible_heirs)
                {
                    if (best != null && CompareKing(entry.Candidate, entry.Tier, best, best_tier, snapshot) >= 0)
                        continue;
                    best = entry.Candidate;
                    best_tier = entry.Tier;
                }
            }

            if (best != null)
            {
                KingdomDecision heir = KingdomDecision.Of(KingdomOutcome.Heir, "HEIR");
                heir.KingId = best.Id;
                heir.Tier = best_tier;
                heir.TierName = best.Id == pRequest.DesignatedHeirId
                    ? "敕立储君 · " + KingTierName(best_tier)
                    : KingTierName(best_tier);
                heir.ConsumesReign = true;
                heir.RealmChanges = false;
                heir.NextPolity = HeirPolity(pRequest.Polity, best.Id);
                heir.FounderId = heir.NextPolity.DynastyFounderId;
                return heir;
            }

            LordCandidate lord = PickLord(pRequest);
            if (lord != null)
            {
                KingdomDecision reform = KingdomDecision.Of(KingdomOutcome.LordReform, "LORD_REFORM");
                reform.KingId = lord.Id;
                reform.FounderId = lord.Id;
                reform.RealmChanges = true;
                reform.ConsumesReign = true;
                reform.TierName = "异姓权臣";
                reform.NextPolity = PolityState.Dynastic(lord.Id);
                return reform;
            }

            // 宪法 11.10.4 / 11.9.1(4)：举国择贤只在「本国连一个城主都没有」时兜底。
            // 有城主但一个都不合格（幼主、性别不合）时不再抓个路人异姓改朝——
            // 那正是用户否掉的「和平取贤继承」；改为 Pending 等事件（成年、城主更替）重试。
            if (pRequest.Lords != null && pRequest.Lords.Count > 0)
            {
                KingdomDecision waiting = KingdomDecision.Of(KingdomOutcome.Pending,
                    "LORDS_NOT_ELIGIBLE");
                waiting.Detail = DescribePools(pRequest, eligible_heirs.Count, false);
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
                reform.TierName = "异姓贤者";
                reform.NextPolity = PolityState.Dynastic(sage.Id);
                return reform;
            }

            KingdomDecision pending = KingdomDecision.Of(KingdomOutcome.Pending, "NO_QUALIFIED_MALE");
            pending.Detail = DescribePools(pRequest, eligible_heirs.Count, true);
            pending.NextPolity = pRequest.Polity;
            pending.FounderId = pRequest.Polity.DynastyFounderId;
            return pending;
        }

        /// <summary>
        /// Pending 的池子证据：每一项候选有多少人，以及性别、成年等资格缺口。
        /// 只写进日志，不参与裁决；目的是让「确实没人」这句话可核对，而不是靠猜。
        /// </summary>
        private static string DescribePools(KingdomSuccessionRequest pRequest, int pEligibleHeirs,
            bool pSagesChecked)
        {
            int lords = 0;
            int lord_female = 0;
            int lord_minor = 0;
            int lord_ineligible = 0;
            if (pRequest.Lords != null)
            {
                for (int i = 0; i < pRequest.Lords.Count; i++)
                {
                    LordCandidate lord = pRequest.Lords[i];
                    if (lord == null || lord.Id <= 0L) continue;
                    lords++;
                    if (lord.Female) lord_female++;
                    if (!lord.Adult) lord_minor++;
                    if (lord.PoliticalIneligible) lord_ineligible++;
                }
            }

            string text = "血亲 " + pEligibleHeirs + " · 城主 " + lords + "（女 " + lord_female +
                " · 幼 " + lord_minor + " · 无政治资格 " + lord_ineligible + "）";

            if (!pSagesChecked)
                return text + " · 贤者未及评估（有城主即不再择贤）";

            int sages = 0;
            int sage_female = 0;
            int sage_minor = 0;
            if (pRequest.Sages != null)
            {
                for (int i = 0; i < pRequest.Sages.Count; i++)
                {
                    SageCandidate sage = pRequest.Sages[i];
                    if (sage == null || sage.Id <= 0L) continue;
                    sages++;
                    if (sage.Female) sage_female++;
                    if (!sage.Adult) sage_minor++;
                }
            }

            return text + " · 贤者 " + sages + "（女 " + sage_female + " · 幼 " + sage_minor + "）";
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

            // 摄政不是开朝：太祖仍是旧朝那位，只把行政权交给临时执政（宪法 5.4.2）。
            if (pDecision.Outcome == KingdomOutcome.Regency)
            {
                if (pDecision.KingId <= 0L) return pCurrent;
                return PolityState.Provisional(pDecision.KingId, pCurrent.DynastyFounderId);
            }

            return pCurrent;
        }

        // ── 宗祧 ────────────────────────────────────────────────────

        /// <summary>
        /// 选宗子。宗祧只纵向：嫡子 → 其余子 → 直系后代 → 兄弟之子 → 下一辈同线；
        /// 兄弟本人不算（6.2.1 不认兄终弟及）；性别按族法（6.5：MaleOnly 只收男、
        /// FemaleOnly 只收女、Equal 男女都收），无合法宗子才由摄理补位。
        /// </summary>
        public static ChiefDecision SelectChief(ChiefRequest pRequest)
        {
            if (pRequest == null) return ChiefDecision.Of(ChiefOutcome.Vacant, "REQUEST_NULL");

            ChiefCandidate best = null;
            int best_tier = 0;
            var snapshot = new RankSnapshot();

            if (pRequest.Candidates != null)
            {
                foreach (var c in pRequest.Candidates)
                    if (ChiefEligible(c, pRequest) && ChiefTier(c, pRequest) > 0)
                        snapshot.Add(c.Proof, c.PathConsort, c.PathBirthOrder);
                for (int i = 0; i < pRequest.Candidates.Count; i++)
                {
                    ChiefCandidate candidate = pRequest.Candidates[i];
                    if (!ChiefEligible(candidate, pRequest)) continue;

                    int tier = ChiefTier(candidate, pRequest);
                    if (tier <= 0) continue;

                    if (best == null ||
                        CompareChief(candidate, tier, best, best_tier, snapshot) < 0)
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

        internal static long ResolveDesignatedHeirId(PolityState pPolity, long pPreviousId, long pBoundKingId, long pHeirId)
        {
            return !pPolity.IsProvisional && pPreviousId > 0L && pPreviousId == pBoundKingId && pHeirId > 0L
                ? pHeirId : -1L;
        }

        internal static List<(KingdomCandidate Candidate, int Tier)> RankKingPool(KingdomSuccessionRequest pRequest)
        {
            var pool = CollectKingPool(pRequest);
            var snapshot = new RankSnapshot();
            foreach (var entry in pool)
            {
                KingdomCandidate candidate = entry.Candidate;
                snapshot.Add(candidate.Proof, candidate.PathConsort, candidate.PathBirthOrder);
            }
            pool.Sort((left, right) => CompareKing(left.Candidate, left.Tier, right.Candidate, right.Tier, snapshot));
            return pool;
        }

        private static List<(KingdomCandidate Candidate, int Tier)> CollectKingPool(KingdomSuccessionRequest pRequest)
        {
            var pool = new List<(KingdomCandidate, int)>();
            if (pRequest.Candidates == null) return pool;
            foreach (KingdomCandidate candidate in pRequest.Candidates)
            {
                int tier = EligibleKingTier(candidate, pRequest);
                if (tier > 0) pool.Add((candidate, tier));
            }
            return pool;
        }

        internal static int EligibleKingTier(KingdomCandidate pCandidate, KingdomSuccessionRequest pRequest)
        {
            return KingEligible(pCandidate, pRequest) ? KingTier(pCandidate, pRequest) : 0;
        }

        private static bool KingEligible(KingdomCandidate pCandidate, KingdomSuccessionRequest pRequest)
        {
            if (pCandidate == null) return false;
            if (pCandidate.Id <= 0L || pCandidate.Id == pRequest.PreviousId) return false;
            if (!pCandidate.Alive || !pCandidate.Eligible || !pCandidate.InKingdom) return false;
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
                    return pCandidate.ConsortClass == GenealogyPathFacts.Adopted || pCandidate.ConsortClass == ConsortPrimary ? TierPrimaryChild : TierOtherChild;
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
            KingdomCandidate pRight, int pRightTier, RankSnapshot pSnapshot)
        {
            if (SortGroup(pLeftTier) != SortGroup(pRightTier))
                return SortGroup(pLeftTier).CompareTo(SortGroup(pRightTier));
            if (pLeftTier <= TierDescendant && pRightTier <= TierDescendant)
            {
                int house = CompareHouseCore(pLeft.Proof.Path, pLeft.PathConsort, pLeft.PathBirthOrder,
                    pRight.Proof.Path, pRight.PathConsort, pRight.PathBirthOrder, pSnapshot);
                if (house != 0) return house;
                return pLeft.Id.CompareTo(pRight.Id);
            }

            int order = 0;
            switch (pLeftTier)
            {
                case TierPrimaryChild:
                case TierOtherChild:
                case TierSibling:
                    order = CompareHouseCore(pLeft.Proof.Path, pLeft.PathConsort, pLeft.PathBirthOrder,
                        pRight.Proof.Path, pRight.PathConsort, pRight.PathBirthOrder, pSnapshot);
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

                    order = CompareBranch(pLeft, pRight, pSnapshot);

                    break;
            }

            if (order != 0) return order;

            // 幼主优先：同档同键时成年人先，但绝不因为未成年而降档或提前过滤。
            if (pLeft.Adult != pRight.Adult) return pLeft.Adult ? -1 : 1;

            order = CompareDistance(pLeft.Proof, pRight.Proof);
            if (order != 0) return order;

            return pLeft.Id.CompareTo(pRight.Id);
        }

        // 第 1–3 档（嫡子/其余子/直系后代）合成一个承重排序组，组内再按房秩比较。
        private static int SortGroup(int pTier) { return pTier <= 3 ? 1 : pTier; }

        // 同一候选快照内，各同胞组统一启用可比维度，禁止两两跳过未知造成比较环。
        private sealed class RankSnapshot
        {
            private readonly Dictionary<long, int> _complete = new Dictionary<long, int>();
            public void Add(GenealogyProof proof, int[] consorts, int[] orders)
            {
                var path = proof.Path;
                if (path == null) return;
                for (int i = 0; i + 1 < path.Length; i++)
                {
                    int child = i < proof.UpDepth ? i : i + 1;
                    long parent = path[i < proof.UpDepth ? i + 1 : i];
                    if (Fact(consorts, child) == GenealogyPathFacts.Adopted) continue;
                    int mask = consorts != null && child < consorts.Length && consorts[child] > 0 ? 1 : 0;
                    if (orders != null && child < orders.Length && orders[child] > 0) mask |= 2;
                    int before;
                    _complete[parent] = _complete.TryGetValue(parent, out before) ? before & mask : mask;
                }
            }
            public int Compare(long parent, long left, int lc, int lb, long right, int rc, int rb)
            {
                int mask;
                if (lc != rc && (lc == GenealogyPathFacts.Adopted || rc == GenealogyPathFacts.Adopted))
                    return lc.CompareTo(rc);
                _complete.TryGetValue(parent, out mask);
                if ((mask & 1) != 0 && lc != rc) return lc.CompareTo(rc);
                if ((mask & 2) != 0 && lb != rb) return lb.CompareTo(rb);
                return left.CompareTo(right);
            }
        }

        private static int Fact(int[] pFacts, int pIndex)
        { return pFacts != null && pIndex >= 0 && pIndex < pFacts.Length ? pFacts[pIndex] : 0; }

        /// <summary>
        /// 房秩（承重序）：沿证明路径从根往下一层层比「该层节点是否嫡出 → 出生序」，
        /// 第一个分叉的层决定胜负。末层就是候选人本人——同父（同房）的比较比的是
        /// 他自己的嫡庶与出生序，不是只比到父辈为止。
        /// 路径长度不同时，短的一方是同支在世亲长，先于其后代（由末尾的长度比较给出）。
        /// 任一层证据不足即跳过该层；只有嫡庶与出生序都判不出来时才用节点 id 定序——
        /// 那只是确定性的稳定次序，不冒充礼制证据（同一次比较里保证可复现，不代表优先级）。
        /// 王位与宗祧共用本核心：D22 的用途差异在档位与后续补键，不在房秩。
        /// </summary>
        private static int CompareHouseCore(long[] pLeftPath, int[] pLeftConsort, int[] pLeftBirth,
            long[] pRightPath, int[] pRightConsort, int[] pRightBirth, RankSnapshot pSnapshot = null)
        {
            int leftLength = pLeftPath == null ? 0 : pLeftPath.Length;
            int rightLength = pRightPath == null ? 0 : pRightPath.Length;
            for (int i = 1; i < Math.Min(leftLength, rightLength); i++)
            {
                if (pLeftPath[i] == pRightPath[i]) continue;
                if (pSnapshot == null) return pLeftPath[i].CompareTo(pRightPath[i]);
                return pSnapshot.Compare(pLeftPath[i - 1], pLeftPath[i], Fact(pLeftConsort, i),
                    Fact(pLeftBirth, i), pRightPath[i], Fact(pRightConsort, i), Fact(pRightBirth, i));
            }
            return leftLength.CompareTo(rightLength); // 同支合法亲长先于后代。
        }

        /// <summary>
        /// 旁支房秩：兄弟之子看其父（兄弟）那一房，堂亲看其父（叔伯）那一房，
        /// 其他宗亲看共同祖先下的第一个下行节点；本人就是该节点时比本人。
        /// </summary>
        private static int CompareBranch(KingdomCandidate pLeft, KingdomCandidate pRight, RankSnapshot pSnapshot)
        {
            int li = pLeft.Proof.UpDepth + 1;
            int ri = pRight.Proof.UpDepth + 1;
            var lp = pLeft.Proof.Path;
            var rp = pRight.Proof.Path;
            while (li < lp.Length && ri < rp.Length)
            {
                if (lp[li] != rp[ri])
                    return pSnapshot.Compare(lp[li - 1], lp[li], Fact(pLeft.PathConsort, li),
                        Fact(pLeft.PathBirthOrder, li), rp[ri], Fact(pRight.PathConsort, ri),
                        Fact(pRight.PathBirthOrder, ri));
                li++; ri++;
            }
            return (lp.Length - li).CompareTo(rp.Length - ri);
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
                    return pCandidate.ConsortClass == GenealogyPathFacts.Adopted || pCandidate.ConsortClass == ConsortPrimary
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
            if (proof.DownDepth != proof.UpDepth + 1) return 0;

            if (proof.UpDepth == 1 && proof.DownDepth == 2) return ChiefTierNephew;
            return ChiefTierNextGeneration;
        }

        private static int CompareChief(ChiefCandidate pLeft, int pLeftTier,
            ChiefCandidate pRight, int pRightTier, RankSnapshot pSnapshot)
        {
            if (SortGroup(pLeftTier) != SortGroup(pRightTier))
                return SortGroup(pLeftTier).CompareTo(SortGroup(pRightTier));
            int order;
            if (pLeftTier <= ChiefTierDescendant && pRightTier <= ChiefTierDescendant)
            {
                order = CompareHouseCore(pLeft.Proof.Path, pLeft.PathConsort, pLeft.PathBirthOrder,
                    pRight.Proof.Path, pRight.PathConsort, pRight.PathBirthOrder, pSnapshot);
            }
            else
            {
                if (pLeftTier == ChiefTierNextGeneration)
                {
                    order = CompareDistance(pLeft.Proof, pRight.Proof);
                    if (order != 0) return order;
                }
                order = CompareChiefBranch(pLeft, pRight, pSnapshot);

            }

            if (order != 0) return order;

            if (pLeft.Adult != pRight.Adult) return pLeft.Adult ? -1 : 1;

            order = ProofDistance(pLeft.Proof) - ProofDistance(pRight.Proof);
            if (order != 0) return order < 0 ? -1 : 1;

            return pLeft.Id.CompareTo(pRight.Id);
        }

        private static int CompareChiefBranch(ChiefCandidate pLeft, ChiefCandidate pRight, RankSnapshot pSnapshot)
        {
            int li = pLeft.Proof.UpDepth + 1;
            int ri = pRight.Proof.UpDepth + 1;
            var lp = pLeft.Proof.Path;
            var rp = pRight.Proof.Path;
            while (li < lp.Length && ri < rp.Length)
            {
                if (lp[li] != rp[ri])
                    return pSnapshot.Compare(lp[li - 1], lp[li], Fact(pLeft.PathConsort, li),
                        Fact(pLeft.PathBirthOrder, li), rp[ri], Fact(pRight.PathConsort, ri),
                        Fact(pRight.PathBirthOrder, ri));
                li++; ri++;
            }
            return (lp.Length - li).CompareTo(rp.Length - ri);
        }

        // ── 改朝阶梯 ────────────────────────────────────────────────

        /// <summary>领主排序：真实战士数降序 → 城市 id 升序 → id 升序（宪法 11.18.4，确定性，不掷骰）。</summary>
        private static LordCandidate PickLord(KingdomSuccessionRequest pRequest)
        {
            LordCandidate best = null;
            if (pRequest.Lords == null) return null;

            for (int i = 0; i < pRequest.Lords.Count; i++)
            {
                LordCandidate lord = pRequest.Lords[i];
                if (lord == null || lord.Id <= 0L || lord.Id == pRequest.PreviousId) continue;
                if (!lord.Alive || !lord.Adult || lord.PoliticalIneligible) continue;
                // 改朝即立新朝太祖；女性可以继承既有法统，但任何法度下都不得为太祖（宪法 11.21）。
                if (lord.Female) continue;
                if (!SexAllowed(lord.Female, pRequest.Gender)) continue;

                if (best == null ||
                    lord.Warriors > best.Warriors ||
                    (lord.Warriors == best.Warriors && lord.CityId < best.CityId) ||
                    (lord.Warriors == best.Warriors && lord.CityId == best.CityId && lord.Id < best.Id))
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
                if (!sage.Alive || !sage.Adult || !sage.InKingdom) continue;
                // 同上：择贤也意味着改朝，女性不得为太祖（宪法 11.21）。
                if (sage.Female) continue;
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

        /// <summary>法度性别：平权不限；MaleOnly 只收男；FemaleOnly 只收女。
        /// 改朝路径已先行排除女性（11.21），此处只再挡「母系法度下的男性」。</summary>
        public static bool SexAllowed(bool pFemale, GenderLaw pLaw)
        {
            if (pLaw == GenderLaw.Equal) return true;
            if (pLaw == GenderLaw.FemaleOnly) return pFemale;
            return !pFemale;
        }

        private static PolityState HeirPolity(PolityState pCurrent, long pKingId)
        {
            if (pKingId <= 0L) return pCurrent;

            // 旧档缺 polity 数据时按新君补朝界：只补法统起点，不构成开国/太祖叙事（7.6.1/C3）。
            if (pCurrent.Authority == PolityAuthority.None)
                return PolityState.Dynastic(pKingId);

            // 旧朝（含临时法统保留的旧太祖）延续；太祖缺失就留 -1，不追认。
            return PolityState.Dynastic(pCurrent.DynastyFounderId);
        }

        internal static string KingTierName(int pTier)
        {
            switch (pTier)
            {
                case TierPrimaryChild: return "嫡子";
                case TierOtherChild: return "其余子";
                case TierDescendant: return "直系孙";
                case TierSibling: return "同父弟";
                case TierSiblingChild: return "兄弟之子";
                case TierCousin: return "同代堂亲";
                case TierOtherKin: return "同线宗亲";
                default: return string.Empty;
            }
        }

        private static string ChiefTierName(int pTier)
        {
            switch (pTier)
            {
                case ChiefTierPrimaryChild: return "嫡子";
                case ChiefTierOtherChild: return "其余子";
                case ChiefTierDescendant: return "直系孙";
                case ChiefTierNephew: return "兄弟之子";
                case ChiefTierNextGeneration: return "下一辈同线宗亲";
                default: return string.Empty;
            }
        }
    }
}
