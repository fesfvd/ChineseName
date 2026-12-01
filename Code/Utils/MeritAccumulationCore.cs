using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>物理城市状态账中的一条 LIFO 恢复票据：记录曾损失的势量与当时承担率，不向后任转嫁负分。</summary>
internal sealed class MeritRecoveryTicket
{
    public double remaining;
    public double rate;
    public int ruleVersion = MeritHallRules.RuleVersion;
}

internal struct MeritPopStepResult
{
    public double deltaRaw;
    public double awarded;
    public bool hasNegative;
    public bool wartimeMitigated;
    public bool usedRecoveryTickets;
    public bool neutral;
}

/// <summary>物理城市的木石保障高水位与三年连续确认状态（跨换任、易手、改朝持续）。</summary>
internal sealed class MeritCityMaterialState
{
    public int peakPopSeen;
    public double highWatermark;
    public bool initialized;
    public long streakGovernorId = -1L;
    public long streakKingdomId = -1L;
    public int streakDynastyIndex = -1;
    public int lastSampleYear = -1;
    public List<double> streak = new List<double>();
}

internal struct MeritMaterialStepResult
{
    public double currentRatio;
    public double confirmedRatio;
    public double awarded;
    public bool confirmed;
    public bool neutral;
}

internal sealed class MeritSiegeSettlement
{
    public double totalWeight;
    public double unattributedShare;
    public Dictionary<long, double> termShares = new Dictionary<long, double>();
}

/// <summary>
/// 文治人口势差/LIFO 票据、木石三年高水位确认与攻城在场份额守恒的纯逻辑内核。
/// 零 Unity / 游戏类型依赖，可由 Tools/sim 与 Tools/ledger-sim 直接链接测试。
/// </summary>
internal static class MeritAccumulationCore
{
    private const double Eps = 1e-9;

    /// <summary>平方根人口势 F(P) = k * sqrt(P)；零或负人口势为 0，不使用 max(P0, 1) 假分母。</summary>
    public static double PopPotential(int pPop)
    {
        return pPop <= 0 ? 0.0 : MeritHallRules.CivilPopScaleK * Math.Sqrt(pPop);
    }

    /// <summary>
    /// 结算一段同城人口状态变化并维护城市级 LIFO 恢复票据。
    /// 不可比片段做中性位移（负向只压 r=0 中性票据），无主正增长仍消耗票据并丢弃恢复分。
    /// </summary>
    public static MeritPopStepResult ApplyPopulationSegment(List<MeritRecoveryTicket> pTickets,
        int pPrevPop, int pCurPop, bool pHasGovernor, bool pAtWar, bool pComparable)
    {
        int prev = Math.Max(0, pPrevPop);
        int cur = Math.Max(0, pCurPop);
        double d = PopPotential(cur) - PopPotential(prev);

        if (!pComparable)
        {
            if (d < -Eps && pTickets != null)
            {
                pTickets.Add(new MeritRecoveryTicket
                {
                    remaining = -d,
                    rate = 0.0,
                    ruleVersion = MeritHallRules.RuleVersion
                });
            }
            return new MeritPopStepResult { deltaRaw = d, awarded = 0.0, neutral = true };
        }

        if (Math.Abs(d) <= Eps) return new MeritPopStepResult();

        if (d < 0.0)
        {
            double loss = -d;
            double rate = pHasGovernor
                ? (pAtWar ? MeritHallRules.CivilWartimeLossRate : MeritHallRules.CivilPeacetimeLossRate)
                : 0.0;
            if (pTickets != null)
            {
                pTickets.Add(new MeritRecoveryTicket
                {
                    remaining = loss,
                    rate = rate,
                    ruleVersion = MeritHallRules.RuleVersion
                });
            }
            return new MeritPopStepResult
            {
                deltaRaw = d,
                awarded = pHasGovernor ? -rate * loss : 0.0,
                hasNegative = pHasGovernor && rate > 0.0,
                wartimeMitigated = pHasGovernor && pAtWar
            };
        }

        double rem = d;
        double recovery = 0.0;
        bool usedTickets = false;
        while (rem > Eps && pTickets != null && pTickets.Count > 0)
        {
            int last = pTickets.Count - 1;
            MeritRecoveryTicket ticket = pTickets[last];
            if (ticket == null || ticket.remaining <= Eps)
            {
                pTickets.RemoveAt(last);
                continue;
            }
            usedTickets = true;
            double take = Math.Min(rem, ticket.remaining);
            double clampedRate = Math.Max(0.0, Math.Min(1.0, ticket.rate));
            recovery += take * clampedRate;
            ticket.remaining -= take;
            rem -= take;
            if (ticket.remaining <= Eps) pTickets.RemoveAt(last);
        }

        double totalGain = recovery + Math.Max(0.0, rem);
        return new MeritPopStepResult
        {
            deltaRaw = d,
            awarded = pHasGovernor ? totalGain : 0.0,
            usedRecoveryTickets = usedTickets
        };
    }

    /// <summary>木石保障归一化 u = min((wood + stone) / max(20, P_ref), 1)。</summary>
    public static double MaterialRatio(int pWood, int pStone, int pRefPop)
    {
        int denom = Math.Max(MeritHallRules.CivilMaterialRefPopFloor, pRefPop);
        long stock = (long)Math.Max(0, pWood) + Math.Max(0, pStone);
        return Math.Min(1.0, (double)stock / denom);
    }

    /// <summary>
    /// 推进一次年度木石保障采样：
    /// - P_ref 跨任不降；
    /// - 首次观测、不可比边界、采样缺口(>1年)均中性接续高水位并重启三年确认；
    /// - 换任/换国/改朝不继承前任采样序列，只保留城市历史高水位；
    /// - 同一任连续三次年度采样最小值超过高水位时，按 5 * Δu 计入本任改善分。
    /// </summary>
    public static MeritMaterialStepResult ApplyMaterialSample(MeritCityMaterialState pState,
        int pWood, int pStone, int pPop, long pGovernorId, long pKingdomId, int pDynastyIndex,
        bool pComparable, int pYear)
    {
        if (pState == null) return new MeritMaterialStepResult { neutral = true };
        if (pState.streak == null) pState.streak = new List<double>();
        if (pPop > pState.peakPopSeen) pState.peakPopSeen = pPop;
        double u = MaterialRatio(pWood, pStone, pState.peakPopSeen);

        if (pState.initialized && pYear > 0 && pState.lastSampleYear == pYear)
            return new MeritMaterialStepResult { currentRatio = u, neutral = true };

        bool validOwner = pGovernorId >= 0L && pKingdomId >= 0L && pDynastyIndex > 0;
        if (!pState.initialized || !pComparable || !validOwner)
        {
            pState.initialized = true;
            if (u > pState.highWatermark) pState.highWatermark = u;
            pState.streak.Clear();
            pState.streakGovernorId = validOwner ? pGovernorId : -1L;
            pState.streakKingdomId = validOwner ? pKingdomId : -1L;
            pState.streakDynastyIndex = validOwner ? pDynastyIndex : -1;
            if (pYear > 0) pState.lastSampleYear = pYear;
            return new MeritMaterialStepResult { currentRatio = u, neutral = true };
        }

        bool gap = pState.lastSampleYear > 0 && pYear > 0 && pYear - pState.lastSampleYear > 1;
        if (gap)
        {
            if (u > pState.highWatermark) pState.highWatermark = u;
            pState.streak.Clear();
            pState.streak.Add(u);
            pState.streakGovernorId = pGovernorId;
            pState.streakKingdomId = pKingdomId;
            pState.streakDynastyIndex = pDynastyIndex;
            pState.lastSampleYear = pYear;
            return new MeritMaterialStepResult { currentRatio = u, neutral = true };
        }

        bool sameOwner = pState.streakGovernorId == pGovernorId
            && pState.streakKingdomId == pKingdomId
            && pState.streakDynastyIndex == pDynastyIndex;
        if (!sameOwner)
        {
            pState.streak.Clear();
            pState.streakGovernorId = pGovernorId;
            pState.streakKingdomId = pKingdomId;
            pState.streakDynastyIndex = pDynastyIndex;
        }

        pState.streak.Add(u);
        while (pState.streak.Count > MeritHallRules.CivilMaterialConfirmYears)
            pState.streak.RemoveAt(0);
        if (pYear > 0) pState.lastSampleYear = pYear;

        if (pState.streak.Count < MeritHallRules.CivilMaterialConfirmYears)
            return new MeritMaterialStepResult { currentRatio = u };

        double confirmed = pState.streak[0];
        for (int i = 1; i < pState.streak.Count; i++)
            if (pState.streak[i] < confirmed) confirmed = pState.streak[i];

        if (confirmed > pState.highWatermark + Eps)
        {
            double delta = confirmed - pState.highWatermark;
            pState.highWatermark = confirmed;
            return new MeritMaterialStepResult
            {
                currentRatio = u,
                confirmedRatio = confirmed,
                awarded = MeritHallRules.CivilMaterialStoredPerRatio * delta,
                confirmed = true
            };
        }

        return new MeritMaterialStepResult { currentRatio = u, confirmedRatio = confirmed, confirmed = true };
    }

    /// <summary>一次成功攻城按正推进期间在场权重守恒分配 1.0 标准功；无归属权重保留，不让少数有记录队伍瓜分全功。</summary>
    public static MeritSiegeSettlement SettleSiege(IDictionary<long, double> pTermWeights, double pUnattributedWeight)
    {
        var result = new MeritSiegeSettlement();
        double unattributed = Math.Max(0.0, pUnattributedWeight);
        double total = unattributed;
        if (pTermWeights != null)
        {
            foreach (KeyValuePair<long, double> kv in pTermWeights)
                if (kv.Key >= 0L && kv.Value > Eps) total += kv.Value;
        }
        result.totalWeight = total;
        if (total <= Eps)
        {
            result.unattributedShare = 1.0;
            return result;
        }
        result.unattributedShare = unattributed / total;
        if (pTermWeights != null)
        {
            foreach (KeyValuePair<long, double> kv in pTermWeights)
                if (kv.Key >= 0L && kv.Value > Eps)
                    result.termShares[kv.Key] = kv.Value / total;
        }
        return result;
    }

    /// <summary>生成同国同城同战的攻城首次结算去重键。</summary>
    public static string SiegeDedupeKey(long pKingdomId, long pCityId, long pWarId)
    {
        return pKingdomId + "|" + pCityId + "|" + pWarId;
    }
}
