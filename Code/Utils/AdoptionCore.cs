using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>
/// 入继候选（宪法 6.6）。只带规则判定需要的数，不带 Actor / Clan：
/// 宗祧与君统两侧都由 PatriarchalSystem 填好再交给本类排序。
/// </summary>
public struct AdoptionCandidate
{
    /// <summary>候选人 id；排序最后才比 id，保证确定性。</summary>
    public long id;

    /// <summary>存活。</summary>
    public bool alive;

    /// <summary>成年。</summary>
    public bool adult;

    /// <summary>女性（按法度性别判定，见 HeirGenderMode）。</summary>
    public bool female;

    /// <summary>是他所出小宗的现任宗子：本宗不能同时绝嗣去补大宗。</summary>
    public bool isSourceChief;

    /// <summary>是本生父唯一活着的男嗣：出继即绝本生父之嗣，不许。</summary>
    public bool isSoleSon;

    /// <summary>与大宗有可证共同祖先（对大宗始祖的谱系证明为 Direct）。</summary>
    public bool hasCommonAncestor;

    /// <summary>相对大宗始祖的世次，1 基（始祖 = 1），与 LineageRuleCore.GenerationRank 同口径。</summary>
    public int generation;

    /// <summary>谱系证明：候选人上行到共同祖先的步数。</summary>
    public int upDepth;

    /// <summary>谱系证明：共同祖先下行到候选人的步数。</summary>
    public int downDepth;

    /// <summary>出生序（同父兄弟间）。</summary>
    public int birthOrder;

    /// <summary>年龄，只用于同分时取年长者。</summary>
    public int age;

    /// <summary>来源档：0 = 直系小宗，1 = 根宗及其他支。先近后远（宪法 6.6.2）。</summary>
    public int sourceRank;
}

/// <summary>
/// 入继的纯规则内核（宪法 6.6.3 / 6.6.5）。只做资格判定与排序，不碰游戏对象，
/// 可被 Tools/sim 直链。族籍迁移、账本留痕由 PatriarchalSystem 负责。
///
/// 入继是「同宗小宗昭穆相当者承大宗之嗣」：只改族籍与承嗣资格，
/// 不改 father_id / parent 槽，也不改 founder_actor_id（3.1.4、9.3.3）。
/// </summary>
public static class AdoptionCore
{
    /// <summary>来源档：直系小宗（parent_clan_id 指向本族）。</summary>
    public const int SOURCE_DIRECT_BRANCH = 0;

    /// <summary>来源档：根宗及其他支。</summary>
    public const int SOURCE_ROOT_CLAN = 1;

    /// <summary>
    /// 昭穆相当（6.6.3）：只取前任宗子的下一世（嗣子辈）。同世即 6.2.1 明令不认的
    /// 兄终弟及，低两世则乱昭穆（出现「孙继祖」的错位）；两者都不取，
    /// 宁可空位摄理也不跨辈拉人。
    /// </summary>
    public static bool IsAdoptiveGeneration(int pCandidateGeneration, int pPreviousGeneration)
    {
        if (pPreviousGeneration <= 0 || pCandidateGeneration <= 0) return false;
        return pCandidateGeneration - pPreviousGeneration == 1;
    }

    /// <summary>
    /// 入继资格（宪法 6.6.3）。返回 false 时 pReason 写明卡在哪一条，
    /// 供零入继时补一条日志（与五服别族的 ReportNoSplit 同思路）。
    /// </summary>
    public static bool Eligible(AdoptionCandidate pCandidate, int pPreviousGeneration,
        HeirGenderMode pGender, out string pReason)
    {
        pReason = string.Empty;

        if (!pCandidate.alive)
        {
            pReason = "已故";
            return false;
        }

        if (!pCandidate.adult)
        {
            pReason = "未成年";
            return false;
        }

        if (!SexAllowed(pCandidate.female, pGender))
        {
            pReason = "性别不合宗祧法度";
            return false;
        }

        if (pPreviousGeneration <= 0)
        {
            pReason = "前任宗子世次不可考";
            return false;
        }

        if (!pCandidate.hasCommonAncestor)
        {
            pReason = "与大宗无可证共同祖先";
            return false;
        }

        if (!IsAdoptiveGeneration(pCandidate.generation, pPreviousGeneration))
        {
            pReason = "昭穆不相当";
            return false;
        }

        if (pCandidate.isSourceChief)
        {
            pReason = "所出小宗的现任宗子";
            return false;
        }

        if (pCandidate.isSoleSon)
        {
            pReason = "本生父唯一男嗣";
            return false;
        }

        return true;
    }

    /// <summary>法度性别：父系/母系只认对应性别，平权不限（与 SuccessionKernel 同口径）。</summary>
    public static bool SexAllowed(bool pFemale, HeirGenderMode pGender)
    {
        switch (pGender)
        {
            case HeirGenderMode.Male: return !pFemale;
            case HeirGenderMode.Female: return pFemale;
            default: return true;
        }
    }

    /// <summary>
    /// 排序取一人（宪法 6.6.5）：来源档（直系小宗先）→ 证明距离（upDepth + downDepth，
    /// 越近越先）→ 出生序 → 年长 → id 小。世次不再分门：6.6.3 已把资格定死在下一世。
    /// 房秩不参与：跨支的房秩不可比，条文里已写明理由。
    /// 没有合格者返回 -1。
    /// </summary>
    public static long PickBest(IReadOnlyList<AdoptionCandidate> pPool, int pPreviousGeneration,
        HeirGenderMode pGender)
    {
        if (pPool == null || pPool.Count == 0) return -1L;

        AdoptionCandidate best = default(AdoptionCandidate);
        bool has_best = false;
        int best_distance = int.MaxValue;

        for (int i = 0; i < pPool.Count; i++)
        {
            AdoptionCandidate candidate = pPool[i];
            string ignored;
            if (!Eligible(candidate, pPreviousGeneration, pGender, out ignored)) continue;

            int distance = candidate.upDepth + candidate.downDepth;

            bool better = !has_best
                || candidate.sourceRank < best.sourceRank
                || (candidate.sourceRank == best.sourceRank && distance < best_distance)
                || (candidate.sourceRank == best.sourceRank && distance == best_distance &&
                    candidate.birthOrder < best.birthOrder)
                || (candidate.sourceRank == best.sourceRank && distance == best_distance &&
                    candidate.birthOrder == best.birthOrder && candidate.age > best.age)
                || (candidate.sourceRank == best.sourceRank && distance == best_distance &&
                    candidate.birthOrder == best.birthOrder && candidate.age == best.age &&
                    candidate.id < best.id);

            if (!better) continue;

            best = candidate;
            best_distance = distance;
            has_best = true;
        }

        return has_best ? best.id : -1L;
    }

    /// <summary>
    /// 房祖与房内世次（宪法 8.5.15，v1.42）：以「候选与现任宗子的最近共同祖先在候选一侧的
    /// 那个儿子」为房祖——他父亲在承重线上、本人没有继位，就是别子。
    ///
    /// pDepthFromFounder = Prove(始祖→候选).DownDepth（0 基），
    /// pDepthFromChief   = Prove(宗子→候选).DownDepth（0 基，须为旁支且 ≥1）。
    /// 房祖在始祖路径上的下标 = 始祖深度 − 宗子深度 + 1；
    /// 房内世次 = GenerationRank(pDepthFromChief − 1) = pDepthFromChief（房祖为第一世）。
    ///
    /// 证明不可用（候选即宗子、候选在宗子线上、两证明不自洽）时返回 false：房祖不可考，
    /// 调用方必须 Keep，不得按始祖或 Actor.data.generation 兜底（8.5.15）。
    /// </summary>
    public static bool ResolveHouse(int pDepthFromFounder, int pDepthFromChief,
        out int pHousePathIndex, out int pHouseGeneration)
    {
        pHousePathIndex = -1;
        pHouseGeneration = 0;

        if (pDepthFromChief < 1) return false;
        if (pDepthFromFounder < pDepthFromChief) return false;

        pHousePathIndex = pDepthFromFounder - pDepthFromChief + 1;
        pHouseGeneration = LineageRuleCore.GenerationRank(pDepthFromChief - 1);
        return true;
    }

    /// <summary>
    /// 承嗣候补保护（宪法 8.5.14，v1.42 收窄）：候选落在承嗣线 L(r) 上即 Keep。
    /// L(r) = Prove(宗子→r).Path ∪ {r} ∪ LegalDescendants(r)，r 为宗祧第一顺位。
    /// 宗子直系与宗子祖先链由 8.5.3 第 6 条另行无条件保护，这里不重复。
    /// </summary>
    public static bool IsOnHeirLine(long pCandidateId, long pHeirId, long[] pChiefToHeirPath,
        bool pIsLegalDescendantOfHeir)
    {
        if (pHeirId <= 0) return false;
        if (pCandidateId == pHeirId) return true;
        if (pIsLegalDescendantOfHeir) return true;
        if (pChiefToHeirPath == null) return false;
        for (int i = 0; i < pChiefToHeirPath.Length; i++)
        {
            if (pChiefToHeirPath[i] == pCandidateId) return true;
        }

        return false;
    }

    /// <summary>
    /// 保护是否生效（宪法 8.5.14）：关掉开关即整体失效；族到硬保险丝时也整体失效，
    /// 否则一个上千人的大宗永远分不出小宗，五服别族被保护条款饿死。
    /// </summary>
    public static bool ProtectionActive(bool pEnabled, int pMemberCount, int pHardLimit)
    {
        if (!pEnabled) return false;
        if (pHardLimit <= 0) return true;
        return pMemberCount < pHardLimit;
    }
}
