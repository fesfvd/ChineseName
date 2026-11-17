using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace Chinese_Name.utils;

/// <summary>继承权的性别方向。Equal 表示男女平权，只看长幼。</summary>
public enum HeirGenderMode
{
    Male = 0,
    Female = 1,
    Equal = 2
}

/// <summary>
/// 继承候选的纯数据快照。刻意不引用任何游戏类型，
/// 这样推演工程（Tools/sim）可以链接同一份源码跑单元测试，规则不会出现两份实现。
/// </summary>
public struct HeirCandidate
{
    public long id;
    public long seniorParent; // 男系=父，母系=母
    public long otherParent;  // 男系=母，母系=父
    public int generation;
    public float age;
    public bool female;
    public bool adult;
}

/// <summary>
/// 继承的两条线。历史与礼制上不是同一套法度：
///   君统 —— 国王/王位。父死子继，兄终弟及（《皇明祖训》「朝廷无皇子，必兄终弟及」），
///            堂亲入继（汉代藩王绍统）都合法；绝嗣可以立女（本模组的扩展）。
///   宗祧 —— 氏族族长。「继别为宗」，宗子只在大宗世系里父子相承，昭穆必须相当：
///            同辈的兄弟、堂兄弟，长辈的叔伯，都不能承继宗祧；女子不承宗；承重孙优先于兄弟。
/// </summary>
public enum SuccessionKind
{
    Kingship = 0,
    ClanHeadship = 1
}

/// <summary>
/// 宗法继承的核心排序。王位与宗子共用，只依赖 HeirCandidate。
///
/// 君统顺序（Kingship）：
///   1 嫡出   —— 前任之子女，且另一亲为前任发妻/发夫
///   2 庶出   —— 前任之子女
///   3 直系后代承重 —— 孙辈及更晚，父死代位；压过兄弟（朱标死立朱允炆，不立朱棣）
///   4 同父弟 —— 兄终弟及
///   5 侄     —— 兄弟之子
///   6 同代   —— 族内堂亲入继
///   7 族内其余 —— 按代距、再按年龄
///   8 异性   —— 绝嗣时才启用（父系立女、母系立男）；平权模式不设此档
///
/// 宗祧顺序（ClanHeadship）：
///   1 嫡出 / 2 庶出 / 3 直系后代承重，同君统；
///   4 侄     —— 立嗣先尽同父周亲（明清立嗣法：同父周亲 → 大功 → 小功 → 缌麻）
///   5 下代其余 —— 侄孙、从侄、曾孙，先近后远；
///   同辈、长辈、异性一律不承继，无人可立时返回 -1，交回原版「族内最年长」作尊长摄理。
///
/// 父系/母系：每一档先只取本性别，本档无人才进下一档。
/// 平权：所有档次都不分性别，直接按长幼；双亲任一方是前任都算亲子。
/// 子女档优先于其他亲属；成人优先只在同一档内作次级比较，绝不再把整池裁成成人。
/// </summary>
public static class LineageRuleCore
{
    /// <summary>
    /// 世系图起手用哪张图：父系族按父系轴，「只看父系」默认开；双系族（精灵等平权）
    /// 与母系旧档按全血缘起手，默认关——否则图上的裁剪方向与同页世次列
    /// （双系世次会把女儿的后代算进来）互相打架，现任宗子甚至可能不在默认图里。
    ///
    /// 无族法证据时沿用旧默认（父系）：视图总得给一张，而世次可以留空说「未记录」，
    /// 两者对无证据的处理本来就不同。
    /// </summary>
    public static bool DefaultAgnaticView(bool pHasLaw, DescentLaw pDescent)
    {
        if (!pHasLaw) return true;
        return pDescent == DescentLaw.Patrilineal;
    }

    [System.Obsolete("宗法宪法（D26）已接管继承判定；此方法只为旧推演用例保留，生产路径禁止调用。")]
    public static long PickId(IReadOnlyList<HeirCandidate> pEligible,
                              IReadOnlyList<HeirCandidate> pClan,
                              long pPrevId,
                              long pPrevSeniorParent,
                              long pPrevPartner,
                              int pPrevGeneration,
                              HeirGenderMode pMode,
                              bool pAdultFirst,
                              SuccessionKind pKind = SuccessionKind.Kingship)
    {
        if (pEligible == null || pEligible.Count == 0) return -1L;

        List<HeirCandidate> pool = new List<HeirCandidate>(pEligible.Count);
        foreach (HeirCandidate candidate in pEligible)
        {
            // 防御性过滤：调用方理应已排除前任，但核心不能依赖这一点
            if (candidate.id == pPrevId) continue;
            pool.Add(candidate);
        }

        if (pool.Count == 0) return -1L;

        // null = 不限性别
        bool? mainFemale = pMode == HeirGenderMode.Male ? false
                         : pMode == HeirGenderMode.Female ? true
                         : (bool?)null;

        // 1 嫡出 / 2 庶出。亲子档先于旁支；成人优先只在当前子女档内比较。
        // 平权模式下父或母任一方是前任都算亲子；父系/母系只看本线 parent。
        List<HeirCandidate> children = Where(pool, c => IsChildOf(c, pPrevId, pMode));
        if (children.Count > 0)
        {
            if (pPrevPartner >= 0L)
            {
                List<HeirCandidate> legit = Where(children,
                    c => OtherParentOf(c, pPrevId, pMode) == pPrevPartner);
                HeirCandidate? pick = PreferredByAdult(legit, mainFemale, pAdultFirst);
                if (pick.HasValue) return pick.Value.id;
            }

            HeirCandidate? anyChild = PreferredByAdult(children, mainFemale, pAdultFirst);
            if (anyChild.HasValue) return anyChild.Value.id;
        }

        // 3 直系后代承重（两统共用）：儿子辈无人可立时，孙辈压过兄弟——代位继承。
        // 原顺序里没有这一档，儿子全死会直接立弟弟，正是「叔叔越过侄孙」的乱源。
        if (pClan != null)
        {
            HeirCandidate? heir = PickWeightBearingDescendant(pool, pClan, pPrevId, pPrevGeneration, mainFemale, pMode);
            if (heir.HasValue) return heir.Value.id;
        }

        if (pPrevSeniorParent >= 0L)
        {
            // 4 同父弟（仅君统）。兄终弟及是君统的法度；宗祧昭穆不相当，不设此档
            if (pKind == SuccessionKind.Kingship)
            {
                List<HeirCandidate> siblings = Where(pool, c => HasParent(c, pPrevSeniorParent, pMode));
                HeirCandidate? sibling = Oldest(siblings, mainFemale, pAdultFirst);
                if (sibling.HasValue) return sibling.Value.id;
            }

            // 叔伯本身可以不在候选池（例如在别的王国），所以从完整氏族里取
            HashSet<long> uncles = new HashSet<long>();
            if (pClan != null)
            {
                foreach (HeirCandidate candidate in pClan)
                {
                    if (candidate.id == pPrevId) continue;
                    if (!HasParent(candidate, pPrevSeniorParent, pMode)) continue;
                    uncles.Add(candidate.id);
                }
            }

            // 5 侄：立嗣先尽同父周亲
            if (uncles.Count > 0)
            {
                List<HeirCandidate> nephews = Where(pool, c => ParentInSet(c, uncles, pMode));
                HeirCandidate? nephew = Oldest(nephews, mainFemale, pAdultFirst);
                if (nephew.HasValue) return nephew.Value.id;
            }
        }

        if (pKind == SuccessionKind.Kingship)
        {
            // 6 同代（仅君统）：堂兄弟入继。宗祧昭穆不相当，不用
            List<HeirCandidate> sameGeneration = Where(pool, c => c.generation == pPrevGeneration);
            HeirCandidate? same = Oldest(sameGeneration, mainFemale, pAdultFirst);
            if (same.HasValue) return same.Value.id;

            // 7 族内其余本性别
            HeirCandidate? nearest = NearestByGeneration(pool, pPrevGeneration, mainFemale);
            if (nearest.HasValue) return nearest.Value.id;

            // 8 绝嗣：异性（平权模式没有这一档）
            if (mainFemale.HasValue)
            {
                HeirCandidate? opposite = NearestByGeneration(pool, pPrevGeneration, !mainFemale.Value);
                if (opposite.HasValue) return opposite.Value.id;
            }

            // 9 兜底
            HeirCandidate? last = NearestByGeneration(pool, pPrevGeneration, null);
            return last.HasValue ? last.Value.id : -1L;
        }

        // 宗祧：只认昭穆相当的下代，先近后远。同辈、长辈、异性都不承继；
        // 实在无人时返回 -1，调用方退回原版「族内最年长」，视作尊长摄理而非承继。
        HeirCandidate? forward = NearestForwardByGeneration(pool, pPrevGeneration, mainFemale);
        return forward.HasValue ? forward.Value.id : -1L;
    }

    /// <summary>
    /// 承重孙。从比儿子辈更晚的世代里挑前任的直系后代：
    /// 沿本线父母链向上走，走到前任本人 → 确定是后代；链条断在缺失节点 → 判 Unknown，
    /// 不再猜成直系（死者祖先应由调用方从谱系档案补进证明池）；走到旁支 → 不在此档。
    /// 同档先近后远（世代小者优先），再按年长。
    /// </summary>
    private static HeirCandidate? PickWeightBearingDescendant(List<HeirCandidate> pPool,
                                                              IReadOnlyList<HeirCandidate> pClan,
                                                              long pPrevId, int pPrevGeneration,
                                                              bool? pFemale, HeirGenderMode pMode)
    {
        Dictionary<long, HeirCandidate> byId = new Dictionary<long, HeirCandidate>();
        foreach (HeirCandidate candidate in pClan) byId[candidate.id] = candidate;

        HeirCandidate? best = null;

        foreach (HeirCandidate candidate in pPool)
        {
            if (candidate.generation <= pPrevGeneration + 1) continue; // 儿子辈已在前面的档处理
            if (pFemale.HasValue && candidate.female != pFemale.Value) continue;
            if (!IsLinealDescendant(candidate, byId, pPrevId, pMode)) continue;

            if (!best.HasValue || IsCloser(candidate, best.Value)) best = candidate;
        }

        return best;
    }

    /// <summary>
    /// 沿本线父母链向上走，判断是否前任的直系后代。节点缺失（旧档、已销毁、断链）
    /// 一律视为 Unknown，绝不返回 true；父死代位由调用方的谱系证明池负责补全。
    /// </summary>
    private static bool IsLinealDescendant(HeirCandidate pCandidate,
                                           Dictionary<long, HeirCandidate> pById,
                                           long pPrevId, HeirGenderMode pMode)
    {
        Stack<long> stack = new Stack<long>();
        if (pMode == HeirGenderMode.Equal)
        {
            stack.Push(pCandidate.seniorParent);
            stack.Push(pCandidate.otherParent);
        }
        else
        {
            stack.Push(pCandidate.seniorParent);
        }

        HashSet<long> visited = new HashSet<long>();
        while (stack.Count > 0)
        {
            long cursor = stack.Pop();
            if (cursor < 0L) continue;
            if (cursor == pPrevId) return true;
            if (!visited.Add(cursor)) continue;

            HeirCandidate node;
            if (!pById.TryGetValue(cursor, out node)) continue;

            if (pMode == HeirGenderMode.Equal)
            {
                stack.Push(node.seniorParent);
                stack.Push(node.otherParent);
            }
            else
            {
                stack.Push(node.seniorParent);
            }
        }

        return false;
    }

    private static bool IsChildOf(HeirCandidate pCandidate, long pParentId, HeirGenderMode pMode)
    {
        if (pParentId < 0L) return false;
        if (pCandidate.seniorParent == pParentId) return true;
        return pMode == HeirGenderMode.Equal && pCandidate.otherParent == pParentId;
    }

    private static long OtherParentOf(HeirCandidate pCandidate, long pParentId, HeirGenderMode pMode)
    {
        if (pCandidate.seniorParent == pParentId) return pCandidate.otherParent;
        if (pMode == HeirGenderMode.Equal && pCandidate.otherParent == pParentId) return pCandidate.seniorParent;
        return -1L;
    }

    private static bool HasParent(HeirCandidate pCandidate, long pParentId, HeirGenderMode pMode)
    {
        if (pParentId < 0L) return false;
        if (pCandidate.seniorParent == pParentId) return true;
        return pMode == HeirGenderMode.Equal && pCandidate.otherParent == pParentId;
    }

    private static bool ParentInSet(HeirCandidate pCandidate, HashSet<long> pParents, HeirGenderMode pMode)
    {
        if (pParents.Contains(pCandidate.seniorParent)) return true;
        return pMode == HeirGenderMode.Equal && pParents.Contains(pCandidate.otherParent);
    }

    private static bool IsCloser(HeirCandidate pCandidate, HeirCandidate pCurrent)
    {
        if (pCandidate.generation != pCurrent.generation) return pCandidate.generation < pCurrent.generation;

        return pCandidate.age > pCurrent.age ||
               (pCandidate.age == pCurrent.age && pCandidate.id < pCurrent.id);
    }

    /// <summary>宗祧专用：只在比前任晚的世代里挑，先近后远、同代年长。同辈与长辈一律不取。</summary>
    private static HeirCandidate? NearestForwardByGeneration(List<HeirCandidate> pList, int pPrevGeneration, bool? pFemale)
    {
        HeirCandidate? best = null;

        foreach (HeirCandidate candidate in pList)
        {
            if (pFemale.HasValue && candidate.female != pFemale.Value) continue;
            if (candidate.generation <= pPrevGeneration) continue;

            if (!best.HasValue || IsCloser(candidate, best.Value)) best = candidate;
        }

        return best;
    }

    /// <summary>
    /// 族属属于谁。返回 true 表示随母族。
    ///
    /// 父系 / 母系是硬单系：父系随父、母系随母，不看爵位。人类女王的孩子仍归夫族，
    /// 这是「女不承宗」的直接后果，不给例外。
    ///
    /// 只有平权种族（精灵）才按法理层级判定：母亲是女王且层级更高时，子女入母族、承母姓。
    /// </summary>
    public static bool PickLineParent(bool pFatherHasClan, bool pMotherHasClan,
                                      int pFatherRank, int pMotherRank, HeirGenderMode pMode)
    {
        if (pMode == HeirGenderMode.Female) return true;

        if (pMode == HeirGenderMode.Male) return false;

        // 平权：法理层级高者优先，但必须确实有族
        if (pFatherRank > pMotherRank && pFatherHasClan) return false;
        if (pMotherRank > pFatherRank && pMotherHasClan) return true;

        if (pFatherHasClan && !pMotherHasClan) return false;
        if (!pFatherHasClan && pMotherHasClan) return true;

        return false;
    }

    /// <summary>
    /// 立族的三种去路。成年后仍无族的角色，按这个顺序决定：归宗 → 入别支 → 别子立族。
    /// </summary>
    public enum ClanFoundAction
    {
        None = 0,
        JoinOrigin = 1,
        JoinBranch = 2,
        FoundNew = 3
    }

    /// <summary>
    /// 决定一个无族成年人该怎么处理。
    ///
    /// - 本宗还有位置 → 归宗（不进新族）
    /// - 本宗已满，但本宗开出的别支还有位置 → 入别支
    /// - 都满了 → 别子立族，以自己为始祖
    /// - 性别与继承方向不符（父系下的女性、母系下的男性）→ 不立族，女不承宗
    /// - 曾被逐出过族（ever=true）→ 不再自动归宗或立族
    /// </summary>
    [System.Obsolete("宗法宪法（D26）已接管继承判定；此方法只为旧推演用例保留，生产路径禁止调用。")]
    public static ClanFoundAction DecideClanFounding(bool pAdult, bool pHasClan, bool pEverClan,
                                                     bool pSexMatchesLine, bool pHasOrigin,
                                                     bool pOriginFull, bool pHasBranch, bool pBranchFull)
    {
        if (!pAdult || pHasClan || pEverClan) return ClanFoundAction.None;
        if (!pHasOrigin) return ClanFoundAction.None;

        if (!pOriginFull) return ClanFoundAction.JoinOrigin;

        if (pHasBranch && !pBranchFull) return ClanFoundAction.JoinBranch;

        if (!pSexMatchesLine) return ClanFoundAction.None;

        return ClanFoundAction.FoundNew;
    }

    /// <summary>
    /// 绝嗣兜底的候选。tier 表示与故王的亲疏：1 女系后代，2 女系后代的子女，3 本国城主。
    /// </summary>
    public struct FallbackCandidate
    {
        public long id;
        public int tier;
        public float age;
        public bool female;
        public bool adult;
    }

    /// <summary>
    /// 绝嗣立后：族内已无人可继时，从族外挑一个最近的人承接宗祧。
    ///
    /// 排序：亲疏档位 -> 本性别优先 -> 同档成人优先 -> 年长优先。
    /// 成人只在同一 tier 内作次级比较，绝不把整池裁成成人；幼年血亲始终压过成年城主。
    /// 返回 -1 表示无人在此列，调用方可以继续走「择贤」或放弃。
    /// </summary>
    [System.Obsolete("宗法宪法（D26）已接管继承判定；此方法只为旧推演用例保留，生产路径禁止调用。")]
    public static long PickFallbackId(IReadOnlyList<FallbackCandidate> pCandidates,
                                      HeirGenderMode pMode, bool pAdultFirst)
    {
        if (pCandidates == null || pCandidates.Count == 0) return -1L;

        List<FallbackCandidate> pool = new List<FallbackCandidate>(pCandidates);

        bool? mainFemale = pMode == HeirGenderMode.Male ? false
                         : pMode == HeirGenderMode.Female ? true
                         : (bool?)null;

        FallbackCandidate best = pool[0];
        for (int i = 1; i < pool.Count; i++)
        {
            if (IsBetterFallback(pool[i], best, mainFemale, pAdultFirst)) best = pool[i];
        }

        return best.id;
    }

    private static bool IsBetterFallback(FallbackCandidate pCandidate, FallbackCandidate pCurrent,
                                         bool? pMainFemale, bool pAdultFirst)
    {
        if (pCandidate.tier != pCurrent.tier) return pCandidate.tier < pCurrent.tier;

        if (pMainFemale.HasValue)
        {
            bool candidateMatches = pCandidate.female == pMainFemale.Value;
            bool currentMatches = pCurrent.female == pMainFemale.Value;
            if (candidateMatches != currentMatches) return candidateMatches;
        }

        if (pAdultFirst && pCandidate.adult != pCurrent.adult) return pCandidate.adult;

        return pCandidate.age > pCurrent.age ||
               (pCandidate.age == pCurrent.age && pCandidate.id < pCurrent.id);
    }

    /// <summary>
    /// 五服别族。旁支距始祖满五世、且不属于宗子直系时，分出另立小宗。
    ///
    /// pGenerationsFromFounder 从始祖算起：始祖本人 = 1，其子 = 2。
    /// pIsChiefLine：该人是宗子本人或宗子的直系后代——大宗不迁。
    /// </summary>
    /// <summary>
    /// 把谱系证明的深度换成宪法 8.5.1 的世次。
    ///
    /// `GenealogyProof.DownDepth` 是 0 基（始祖往下第一步 = 1），而 8.5.1 明写
    /// 「距始祖满五世（始祖为第一世）」——两者差一。生产代码一律走这里换算，
    /// 别再把 DownDepth 直接当世次传给 `DecideClanSplit`，否则「满五世」会变成
    /// 「满六世」，一族传了七八代也分不出宗（Q1）。
    /// </summary>
    public static int GenerationRank(int pDownDepth)
    {
        return pDownDepth < 0 ? 0 : pDownDepth + 1;
    }

    [System.Obsolete("宗法宪法（D26）已接管继承判定；此方法只为旧推演用例保留，生产路径禁止调用。")]
    public static bool ShouldSplitBranch(bool pEnabled, bool pAdult, bool pHasClan,
                                         bool pIsChiefLine, int pGenerationsFromFounder, int pThreshold)
    {
        if (!pEnabled) return false;
        if (!pAdult || !pHasClan) return false;
        if (pIsChiefLine) return false;
        if (pGenerationsFromFounder < pThreshold) return false;

        return true;
    }

    private static List<HeirCandidate> Where(List<HeirCandidate> pList, Func<HeirCandidate, bool> pPredicate)
    {
        List<HeirCandidate> result = new List<HeirCandidate>();
        foreach (HeirCandidate candidate in pList)
        {
            if (pPredicate(candidate)) result.Add(candidate);
        }

        return result;
    }

    private static HeirCandidate? Oldest(List<HeirCandidate> pList, bool? pFemale, bool pAdultFirst)
    {
        // 性别是档内第一约束，成人只是同性别之后的次级约束。
        // 若先按成人裁剪，再按性别筛选，会出现「有一个成年异姓，就漏掉同性的幼年合法继承人」。
        List<HeirCandidate> candidates = pFemale.HasValue
            ? Where(pList, c => c.female == pFemale.Value)
            : pList;

        if (pAdultFirst)
        {
            List<HeirCandidate> adults = Where(candidates, c => c.adult);
            if (adults.Count > 0) candidates = adults;
        }

        HeirCandidate? best = null;
        foreach (HeirCandidate candidate in candidates)
        {
            if (!best.HasValue || candidate.age > best.Value.age ||
                (candidate.age == best.Value.age && candidate.id < best.Value.id)) best = candidate;
        }

        return best;
    }

    private static HeirCandidate? PreferredByAdult(List<HeirCandidate> pList, bool? pFemale, bool pAdultFirst)
    {
        return Oldest(pList, pFemale, pAdultFirst);
    }

    private static HeirCandidate? NearestByGeneration(List<HeirCandidate> pList, int pPrevGeneration, bool? pFemale)
    {
        HeirCandidate? best = null;
        int bestDistance = int.MaxValue;

        foreach (HeirCandidate candidate in pList)
        {
            if (pFemale.HasValue && candidate.female != pFemale.Value) continue;

            int distance = Math.Abs(candidate.generation - pPrevGeneration);
            if (!best.HasValue || distance < bestDistance ||
                (distance == bestDistance && candidate.age > best.Value.age) ||
                (distance == bestDistance && candidate.age == best.Value.age && candidate.id < best.Value.id))
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return best;
    }
}
