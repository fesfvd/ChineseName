using System;
using System.Collections.Generic;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 继承权的性别法。与「法理线」（DescentLaw）分开：精灵可以男女平等，
    /// 但仍是父系/母系社会；父系社会也可以因绝嗣让女性承接，但不得开国。
    /// </summary>
    public enum GenderLaw
    {
        MaleOnly = 0,
        FemaleOnly = 1,
        Equal = 2
    }

    /// <summary>
    /// 血统与继承的证明方向。只影响「谁算前王/前宗子的后代」，
    /// 不直接影响族属；族属由 ClanLineLaw 决定。
    /// </summary>
    public enum DescentLaw
    {
        Patrilineal = 0,
        Matrilineal = 1,
        Bilateral = 2
    }

    /// <summary>
    /// 族属归属法。父系随父、母系随母；精灵等平权种族按法理层级选边，
    /// 因此不能把族属硬塞进 DescentLaw。
    /// </summary>
    public enum ClanLineLaw
    {
        Patrilineal = 0,
        Matriarchal = 1,
        Ranked = 2
    }

    public enum RelationKind
    {
        Unknown = 0,
        Direct = 1,
        Collateral = 2,
        Unrelated = 3
    }

    /// <summary>
    /// 出生时固化的法理上下文：三轴法（性别法、血统法、族属法）加实际沿用的父/母，
    /// 以及证据版本。出生、一岁、成年立族、继承、收族、分宗共用这一份，禁止各处重新读文化猜。
    /// </summary>
    public readonly struct LineageContext
    {
        public readonly long ActorId;
        public readonly GenderLaw Gender;
        public readonly DescentLaw Descent;
        public readonly ClanLineLaw ClanLine;
        public readonly long LineParentId;
        public readonly int EvidenceVersion;
        public readonly bool Valid;

        public LineageContext(long pActorId, GenderLaw pGender, DescentLaw pDescent,
            ClanLineLaw pClanLine, long pLineParentId, int pEvidenceVersion)
        {
            ActorId = pActorId;
            Gender = pGender;
            Descent = pDescent;
            ClanLine = pClanLine;
            LineParentId = pLineParentId;
            EvidenceVersion = pEvidenceVersion;
            Valid = pEvidenceVersion > 0 && pLineParentId >= 0L;
        }

        public static LineageContext Unknown(long pActorId)
        {
            return new LineageContext(pActorId, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                ClanLineLaw.Patrilineal, -1L, 0);
        }
    }

    public enum PolityAuthority
    {
        None = 0,
        Provisional = 1,
        Dynastic = 2
    }

    public enum FoundingDecisionKind
    {
        Rejected = 0,
        Provisional = 1,
        Dynastic = 2
    }

    public enum SuccessionScope
    {
        Kingship = 0,
        ClanHeadship = 1
    }

    public enum SuccessionDecisionKind
    {
        None = 0,
        Selected = 1,
        ActingChief = 2
    }

    public enum ClanFoundingDecisionKind
    {
        Reject = 0,
        JoinOrigin = 1,
        JoinBranch = 2,
        FoundNew = 3,
        FoundSubline = 4
    }

    public enum ClanSplitDecisionKind
    {
        Keep = 0,
        Split = 1
    }

    /// <summary>
    /// 谱系证明。Path 是从 RootId 到候选人的节点路径（至少包含根与候选人）；
    /// Unknown 绝不按直系处理。UpDepth 是 RootId 到共同祖先的步数，
    /// DownDepth 是共同祖先到候选人的步数。
    /// </summary>
    public readonly struct GenealogyProof
    {
        public readonly RelationKind Kind;
        public readonly long RootId;
        public readonly long CommonAncestorId;
        public readonly int UpDepth;
        public readonly int DownDepth;
        public readonly long[] Path;
        public readonly long LivingIntermediaryId;

        public GenealogyProof(RelationKind pKind, long pRootId, long pCommonAncestorId,
            int pUpDepth, int pDownDepth, long[] pPath, long pLivingIntermediaryId = -1L)
        {
            Kind = pKind;
            RootId = pRootId;
            CommonAncestorId = pCommonAncestorId;
            UpDepth = pUpDepth;
            DownDepth = pDownDepth;
            Path = pPath ?? Array.Empty<long>();
            LivingIntermediaryId = pLivingIntermediaryId;
        }

        public static GenealogyProof Unknown(long pRootId)
        {
            return new GenealogyProof(RelationKind.Unknown, pRootId, -1L, 0, 0, null);
        }
    }

    /// <summary>
    /// 候选人只携带身份、父母、代数与出生序；礼制档位由宪法计算，
    /// 不允许调用方预先塞入「成人优先」等结果。
    /// </summary>
    public readonly struct SuccessionCandidate
    {
        public readonly long Id;
        public readonly long FatherId;
        public readonly long MotherId;
        public readonly int Generation;
        public readonly int BirthOrder;
        public readonly bool Female;
        public readonly bool Adult;
        public readonly bool Alive;
        public readonly bool Eligible;
        public readonly bool IsPrimaryConsortChild;

        public SuccessionCandidate(long pId, long pFatherId, long pMotherId,
            int pGeneration, int pBirthOrder, bool pFemale, bool pAdult, bool pAlive,
            bool pEligible, bool pIsPrimaryConsortChild)
        {
            Id = pId;
            FatherId = pFatherId;
            MotherId = pMotherId;
            Generation = pGeneration;
            BirthOrder = pBirthOrder;
            Female = pFemale;
            Adult = pAdult;
            Alive = pAlive;
            Eligible = pEligible;
            IsPrimaryConsortChild = pIsPrimaryConsortChild;
        }
    }

    public sealed class SuccessionRequest
    {
        public long PreviousId;
        public long PreviousFatherId;
        public long PreviousMotherId;
        public long PreviousPartnerId;
        public long RootId = -1L;
        public long BoundaryAncestorId = -1L;
        public int PreviousGeneration;
        public GenderLaw Gender;
        public DescentLaw Descent;
        public SuccessionScope Scope;
        public bool AllowOppositeSex;
        public IReadOnlyList<SuccessionCandidate> Candidates = Array.Empty<SuccessionCandidate>();
        public IReadOnlyList<SuccessionCandidate> ActingCandidates = Array.Empty<SuccessionCandidate>();
    }

    public readonly struct RankedCandidate
    {
        public readonly SuccessionCandidate Candidate;
        public readonly int Tier;
        public readonly string TierName;
        public readonly GenealogyProof Proof;

        public RankedCandidate(SuccessionCandidate pCandidate, int pTier,
            string pTierName, GenealogyProof pProof)
        {
            Candidate = pCandidate;
            Tier = pTier;
            TierName = pTierName ?? string.Empty;
            Proof = pProof;
        }
    }

    public sealed class SuccessionDecision
    {
        public SuccessionDecisionKind Kind;
        public long CandidateId = -1L;
        public long ActingChiefId = -1L;
        public int Tier;
        public string TierName = string.Empty;
        public GenealogyProof Proof;
    }

    public sealed class FoundingRequest
    {
        public long ActorId;
        public bool Female;
        public bool Alive;
        public bool CivilizationMember;
        public bool MaleFoundingAllowed;
    }

    public sealed class FoundingDecision
    {
        public FoundingDecisionKind Kind;
        public long FounderId = -1L;
        public long ProvisionalHolderId = -1L;
        public string Reason = string.Empty;
    }

    public sealed class ClanFoundingRequest
    {
        public long ActorId;
        public bool Female;
        public bool HasClan;
        public bool EverHadClan;
        public bool HasOriginClan;
        public bool OriginFull;
        public bool HasBranchClan;
        public bool BranchFull;
        public bool EligibleAsFounder;

        /// <summary>
        /// 该人是否为合法太祖或可补立根族的现任国王（宪法 8.3.7）。
        /// 太守的立根族资格由 IsCityLeader 独立传递，不改变本字段含义。
        /// </summary>
        public bool IsLegitFounder;

        /// <summary>当前国王；即使还留有城主指针，也不能借太守资格另立根族。</summary>
        public bool IsKing;

        /// <summary>实际在任太守，不含候选或曾任；仍须先过立族硬门及归宗/入支分流。</summary>
        public bool IsCityLeader;
        public bool IsMilitaryOfficer;
    }

    public sealed class ClanFoundingDecision
    {
        public ClanFoundingDecisionKind Kind;
        public string Reason = string.Empty;
    }

    public sealed class ClanSplitRequest
    {
        public long ChiefId;
        public long FounderId;
        public long CandidateRootId;
        public int GenerationFromFounder;
        public int Threshold;
        public int SplitsUsed;
        public int MaxSplits;
        public bool CandidateOnChiefLine;

        /// <summary>
        /// 是否落在承嗣线 L(r) 上（宪法 8.5.14，v1.42）：r 为宗祧第一顺位，
        /// L(r) = Prove(宗子→r).Path ∪ {r} ∪ LegalDescendants(r)。
        /// 命中者随宗子留在原族；族到硬保险丝或开关关闭时由调用方直接置 false。
        /// </summary>
        public bool CandidateOnHeirLine;

        /// <summary>房祖可考（宪法 8.5.15）：Prove(宗子→候选) 为旁支且深度 ≥1。</summary>
        public bool HouseKnown;

        /// <summary>房内世次（1 基，房祖为第一世）；HouseKnown 为假时无意义。</summary>
        public int HouseGeneration;

        /// <summary>房祖 id，仅供日志；不参与判定（8.5.15 明禁落键）。</summary>
        public long HouseAncestorId;

        /// <summary>
        /// 候选是否属于君统直系（宪法 8.5.13）：现任国王本人、国王的君统直系祖先与
        /// 合法单线后代、王储本人。君统与宗祧分立（2.1.4 C2），王位一系永不分出，
        /// 否则会重演「第五世孙继承王位时自立为族」的旧 bug。
        /// </summary>
        public bool CandidateOnKingshipLine;
        public RelationKind CandidateRelation;
        public bool CandidateFemale;
    }

    public sealed class ClanSplitDecision
    {
        public ClanSplitDecisionKind Kind;
        public string Reason = string.Empty;
    }

    /// <summary>
    /// 摄理者流水（DataS.acting_chiefs）。两代编码并存：
    ///   "id@起始年" — 当前口径，按「任期」标记；同一人后来合法继位时只撤那一任，
    ///                 更早的摄理任期仍是摄理，不再「一人摄理终身」。
    ///   "id"        — 旧档（D58）没有任期信息，只能按「整个人」标记。读旧档仍能
    ///                 识别；合法继位时整条让位（旧记录没有任期可拆），这是旧格式
    ///                 不可逆的代价，新格式不会再产生这种歧义。
    ///
    /// 宗祧无合法宗子：合法线断了以后由内核按 6.4.1 选尊长摄理（性别按族法）；摄理者记在这里，不写宗子流水。
    /// 纯字符串逻辑，与 Tools/ledger-sim 共用同一份实现，脱开游戏程序集也能推演。
    /// </summary>
    public static class ActingChiefs
    {
        /// <summary>与原版 past_chiefs 的 30 条上限对齐，最早的先丢。</summary>
        public const int Capacity = 30;

        /// <summary>旧调用只写裸 id：仅旧档兼容/推演路径使用，生产代码必须带起始年。</summary>
        public static string Append(string pRaw, long pId)
        {
            return Append(pRaw, pId, -1);
        }

        public static string Append(string pRaw, long pId, int pStartYear)
        {
            if (pId <= 0L) return pRaw ?? string.Empty;

            string target = Token(pId, pStartYear);
            List<string> parts = new List<string>();

            if (!string.IsNullOrEmpty(pRaw))
            {
                string[] split = pRaw.Split(';');
                for (int i = 0; i < split.Length; i++)
                {
                    string item = split[i].Trim();
                    if (item.Length == 0) continue;
                    // 同一任期重复就任（读档补设、复位）只留一条；不同年份是不同任期，不能合并。
                    if (item == target) continue;
                    parts.Add(item);
                }
            }

            parts.Add(target);
            if (parts.Count > Capacity) parts.RemoveRange(0, parts.Count - Capacity);
            return string.Join(";", parts.ToArray());
        }

        /// <summary>任一任期曾摄理即命中（旧档裸 id 也在此列）。</summary>
        public static bool Contains(string pRaw, long pId)
        {
            return Contains(pRaw, pId, -1);
        }

        /// <summary>
        /// 按任期判断：裸 id（旧档）仍按整个人匹配；"id@年" 只匹配该起始年。
        /// pStartYear &lt; 0 表示任期未知，按「任一任期」保守匹配。
        /// </summary>
        public static bool Contains(string pRaw, long pId, int pStartYear)
        {
            if (string.IsNullOrEmpty(pRaw) || pId <= 0L) return false;

            string[] split = pRaw.Split(';');
            for (int i = 0; i < split.Length; i++)
            {
                long id;
                int year;
                if (!TryParse(split[i], out id, out year)) continue;
                if (id != pId) continue;
                if (year < 0 || pStartYear < 0 || year == pStartYear) return true;
            }
            return false;
        }

        /// <summary>
        /// 撤掉某一任的摄理标记。裸 id 没有任期可拆，合法继位时整条撤掉；
        /// pStartYear &lt; 0（没有 past_chiefs 任期证据）时撤掉该人全部 id@ 标记，
        /// 宁可让旧任期的摄理少标，也不能让合法任期继续挂摄理。
        /// </summary>
        public static string Remove(string pRaw, long pId, int pStartYear)
        {
            if (string.IsNullOrEmpty(pRaw) || pId <= 0L) return pRaw ?? string.Empty;

            List<string> parts = new List<string>();
            string[] split = pRaw.Split(';');
            for (int i = 0; i < split.Length; i++)
            {
                string item = split[i].Trim();
                if (item.Length == 0) continue;

                long id;
                int year;
                if (!TryParse(item, out id, out year) || id != pId)
                {
                    parts.Add(item); // 坏段与他人标记原样保留，不能因一次清理丢历史
                    continue;
                }

                if (year < 0) continue; // 旧档裸 id：无法定位任期，只整条让位
                if (pStartYear >= 0 && year != pStartYear) parts.Add(item);
            }
            return string.Join(";", parts.ToArray());
        }

        public static int Count(string pRaw)
        {
            if (string.IsNullOrEmpty(pRaw)) return 0;

            int count = 0;
            string[] split = pRaw.Split(';');
            for (int i = 0; i < split.Length; i++)
            {
                if (split[i].Trim().Length > 0) count++;
            }
            return count;
        }

        private static string Token(long pId, int pStartYear)
        {
            return pStartYear >= 0 ? pId + "@" + pStartYear : pId.ToString();
        }

        private static bool TryParse(string pItem, out long pId, out int pYear)
        {
            pId = -1L;
            pYear = -1;

            string item = pItem == null ? string.Empty : pItem.Trim();
            if (item.Length == 0) return false;

            int at = item.IndexOf('@');
            string id_part = at >= 0 ? item.Substring(0, at) : item;
            if (!long.TryParse(id_part, out pId) || pId <= 0L)
            {
                pId = -1L;
                return false;
            }

            if (at < 0) return true; // 旧档裸 id

            int year;
            if (int.TryParse(item.Substring(at + 1), out year) && year >= 0) pYear = year;
            return true;
        }
    }
}
