using System.Collections.Generic;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// P2 纯规则内核的结果类型。只描述「这一次该由谁继位／该走哪条路」，
    /// 不写世界、不碰 Actor：执行在 P3 的 SuccessionEffects。
    /// </summary>
    public enum KingdomOutcome
    {
        None = 0,

        /// <summary>血亲档位命中，王朝延续（太祖不变）。</summary>
        Heir = 1,

        /// <summary>断统分地：全境含首都参与分地（宪法 5.7）；拿不到分地快照时不自己裂国，只留在 Pending 等空悬计时（5.5）。</summary>
        Schism = 2,

        /// <summary>无血亲，本国男性领主继统即篡位（换太祖、换朝代，国号与国家不变）。</summary>
        LordReform = 3,

        /// <summary>无血亲也无合格领主，举国四维择贤改朝。</summary>
        SageReform = 4,

        /// <summary>连一名合格男性都没有：保王国、空王位，等事件重试。</summary>
        Pending = 5,

        /// <summary>
        /// 空悬到期而分地计划为空时的摄政（宪法 5.4.2／5.5.5，v1.35）：立一名境内男城主为
        /// 临时执政（Provisional），不开新朝、不算承统、不注销。
        /// </summary>
        Regency = 6,

        /// <summary>
        /// 空悬到期且无任何城主时的和平并入（宪法 5.5.5，v1.35）：城市逐座转归最近的有主邻国，
        /// 本国 0 城后按 5.6 注销。
        /// </summary>
        Annex = 7
    }

    public enum ChiefOutcome
    {
        None = 0,

        /// <summary>宗祧命中，合法宗子。</summary>
        Chief = 1,

        /// <summary>无合法宗子（性别按族法），由摄理主持（不是宗子）。</summary>
        Acting = 2,

        /// <summary>连摄理都没有，宗位空悬。</summary>
        Vacant = 3
    }

    /// <summary>
    /// 王位候选。所有字段都是事实，由边界层从 Actor / 谱系证据填好；
    /// 嫡庶、房秩、档位、排序全部由内核算，调用方不许预先筛掉未成年人。
    /// </summary>
    public sealed class KingdomCandidate
    {
        public long Id;
        public int BirthOrder;
        public int Generation;
        public bool Female;
        public bool Adult;
        public bool Alive;
        public bool Eligible;
        public bool InKingdom;

        /// <summary>1 = 嫡出（三条证据齐全）、2 = 其余子、0 = 证据不足。</summary>
        public int ConsortClass;

        /// <summary>相对前任的谱系证明；Path 从 root（前任）到本人。</summary>
        public GenealogyProof Proof;

        /// <summary>与 Proof.Path 等长：该层祖先相对其父母的嫡庶（1/2/0）。</summary>
        public int[] PathConsort;

        /// <summary>与 Proof.Path 等长：该层祖先的出生序（1 基，0 未知）。</summary>
        public int[] PathBirthOrder;
    }

    /// <summary>领主候选：有实际治理基础的人，用于无血亲时的改朝第一级。</summary>
    public sealed class LordCandidate
    {
        public long Id;
        public long CityId;
        public int Warriors;
        public bool Female;
        public bool Adult;
        public bool Alive;
        public bool Reigned;
    }

    /// <summary>
    /// 举国择贤候选。四维一律取 Actor.stats 原值，不由调用方先算分：
    /// 公式与平票次序属于规则，必须留在内核里。
    /// </summary>
    public sealed class SageCandidate
    {
        public long Id;
        public int Warfare;
        public int Stewardship;
        public int Diplomacy;
        public int Intelligence;
        public int Age;
        public bool Female;
        public bool Adult;
        public bool Alive;
        public bool InKingdom;
        public bool Reigned;
    }

    /// <summary>
    /// 一次王位继承的事实快照；规划与资格均不读取游戏对象。
    /// </summary>
    public sealed class KingdomSuccessionRequest
    {
        public long PreviousId = -1L;
        public string OutgoingClanSurname = string.Empty;
        public long PrimaryPartnerId = -1L;
        public int PreviousGeneration;

        public GenderLaw Gender = GenderLaw.MaleOnly;
        public DescentLaw Descent = DescentLaw.Patrilineal;
        public PolityState Polity = PolityState.None;

        public IReadOnlyList<KingdomCandidate> Candidates;
        public IReadOnlyList<LordCandidate> Lords;
        public IReadOnlyList<SageCandidate> Sages;

        /// <summary>一生一次即位：历次已即位者，永不再次入选。</summary>
        public IReadOnlyList<long> ReignedIds;

        /// <summary>断统分地的冻结快照（宪法 5.7.2）：全境含首都，不含忠诚。</summary>
        public IReadOnlyList<VacancyCity> VacancyCities;

        /// <summary>断统分地计划（宪法 5.7.4–5.7.6）。</summary>
        public VacancyPartition VacancyPartition;

        /// <summary>空悬到期时的摄政人选（Regency，宪法 5.4.2）；决策里的 KingId 与它一致。</summary>
        public long VacancyRegentId = -1L;

        /// <summary>空悬到期时的并入对象（Annex，宪法 5.5.5）；-1 表示并入决策还没有目标（读方按 &gt; 0 判）。</summary>
        public long VacancyAnnexKingdomId = -1L;

    }

    /// <summary>一次继承的结论。KingId <= 0 表示本 tick 不立君（Schism / Pending）。</summary>
    public sealed class KingdomDecision
    {
        public KingdomOutcome Outcome = KingdomOutcome.None;
        public long KingId = -1L;
        public long FounderId = -1L;
        public bool RealmChanges;
        public bool ConsumesReign;
        public int Tier;
        public string TierName = string.Empty;
        public string Reason = string.Empty;

        /// <summary>Pending 的池子证据（各项候选人数与淘汰原因），只用于诊断日志；空表示没有。</summary>
        public string Detail = string.Empty;

        public PolityState NextPolity = PolityState.None;

        public bool HasKing { get { return KingId > 0L; } }

        public static KingdomDecision Of(KingdomOutcome pOutcome, string pReason)
        {
            KingdomDecision decision = new KingdomDecision();
            decision.Outcome = pOutcome;
            decision.Reason = pReason;
            return decision;
        }
    }

    /// <summary>宗祧候选：与王位共用证据，但档位表不同（只纵向、不横向）。</summary>
    public sealed class ChiefCandidate
    {
        public long Id;
        public int BirthOrder;
        public bool Female;
        public bool Adult;
        public bool Alive;
        public bool InClan;
        public int ConsortClass;
        public GenealogyProof Proof;
        public int[] PathConsort;
        public int[] PathBirthOrder;
    }

    public sealed class ChiefRequest
    {
        public long PreviousId = -1L;
        public GenderLaw Gender = GenderLaw.MaleOnly;
        public DescentLaw Descent = DescentLaw.Patrilineal;
        public IReadOnlyList<ChiefCandidate> Candidates;

        /// <summary>摄理候选，已由边界层按族老／宗正顺序排好；内核取第一个。</summary>
        public IReadOnlyList<long> ActingCandidates;

        /// <summary>宗子与国王分离：宗祧不看王位是谁。</summary>
        public long KingId = -1L;
    }

    public sealed class ChiefDecision
    {
        public ChiefOutcome Outcome = ChiefOutcome.None;
        public long ChiefId = -1L;
        public long ActingId = -1L;
        public int Tier;
        public string TierName = string.Empty;
        public string Reason = string.Empty;

        public bool HasChief { get { return ChiefId > 0L; } }

        public static ChiefDecision Of(ChiefOutcome pOutcome, string pReason)
        {
            ChiefDecision decision = new ChiefDecision();
            decision.Outcome = pOutcome;
            decision.Reason = pReason;
            return decision;
        }
    }
}
