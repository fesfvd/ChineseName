using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;

namespace Chinese_Name.utils;

/// <summary>
/// 把游戏对象适配成 HeirCandidate，真正的排序在 LineageRuleCore 里。
/// 这样做的好处：规则只有一份实现，Tools/sim 推演工程链接同一份源码就能跑用例。
///
/// 候选池不再只取 Clan.units：皇家血亲可能落在别支、无族或已故。
/// pExtra 由王位补丁传入（前任子女、前任兄弟姐妹），死者祖先从 LineageLedger 补进证明池，
/// 但死者只用于证明血缘，永远不进可继承池。
/// </summary>
internal static class LineageRanker
{
    public static Actor Pick(Clan pClan, long pPrevId, long pPrevSeniorParent, long pPrevPartner,
                             int pPrevGeneration, HeirGenderMode pMode, Func<Actor, bool> pFilter,
                             SuccessionKind pKind = SuccessionKind.Kingship,
                             IEnumerable<Actor> pExtra = null)
    {
        if (pClan == null) return null;

        List<HeirCandidate> eligible = new List<HeirCandidate>();
        List<HeirCandidate> whole = new List<HeirCandidate>();
        Dictionary<long, Actor> byId = new Dictionary<long, Actor>();
        Dictionary<long, HeirCandidate> wholeById = new Dictionary<long, HeirCandidate>();
        Dictionary<long, int> wholeIndex = new Dictionary<long, int>();
        HashSet<long> seenCandidates = new HashSet<long>();

        AddActors(pClan.units, pPrevId, pMode, pFilter, eligible, whole, wholeById, wholeIndex,
            seenCandidates, byId);
        AddActors(pExtra, pPrevId, pMode, pFilter, eligible, whole, wholeById, wholeIndex,
            seenCandidates, byId);

        long id = LineageRuleCore.PickId(eligible, whole, pPrevId, pPrevSeniorParent, pPrevPartner,
            pPrevGeneration, pMode, LineageRules.ADULT_FIRST, pKind);

        if (id < 0L) return null;
        return byId.TryGetValue(id, out Actor pick) ? pick : null;
    }

    private static void AddActors(IEnumerable<Actor> pActors, long pPrevId, HeirGenderMode pMode,
                                  Func<Actor, bool> pFilter, List<HeirCandidate> pEligible,
                                  List<HeirCandidate> pWhole, Dictionary<long, HeirCandidate> pWholeById,
                                  Dictionary<long, int> pWholeIndex, HashSet<long> pSeen,
                                  Dictionary<long, Actor> pById)
    {
        if (pActors == null) return;

        foreach (Actor actor in pActors)
        {
            if (actor == null || actor.data == null || actor.isRekt() || !actor.isAlive()) continue;

            long id = actor.data.id;
            if (!pSeen.Add(id)) continue;

            // 这个 id 可能先作为别人的谱系祖先被补进了证明池（FromNode，age=0、adult=false）。
            // 现在遇到活人本人：用真实年龄/成年状态覆盖占位节点，并且照样允许他进可继承池。
            // 不能因为「已在证明池」就把本人跳过——那正是两个哥哥都活着却传位给三弟的原因。
            HeirCandidate candidate = ToCandidate(actor, pMode);
            int existingIndex;
            if (pWholeIndex.TryGetValue(id, out existingIndex))
            {
                pWhole[existingIndex] = candidate;
            }
            else
            {
                pWholeIndex[id] = pWhole.Count;
                pWhole.Add(candidate);
                AddLedgerAncestors(candidate, pMode, pWhole, pWholeById, pWholeIndex);
            }

            pWholeById[id] = candidate;

            if (id == pPrevId) continue;
            if (pFilter != null && !pFilter(actor)) continue;

            pEligible.Add(candidate);
            pById[id] = actor;
        }
    }

    /// <summary>
    /// 死者祖先只补进 pWhole 作证明链：父死代位时，孙辈的父节点必须存在，
    /// 否则 LineageRuleCore 只能判 Unknown 而不敢认直系。活着的人已在候选池里，不重复补。
    /// </summary>
    private static void AddLedgerAncestors(HeirCandidate pCandidate, HeirGenderMode pMode,
                                           List<HeirCandidate> pWhole,
                                           Dictionary<long, HeirCandidate> pWholeById,
                                           Dictionary<long, int> pWholeIndex)
    {
        Queue<long> queue = new Queue<long>();
        if (pMode == HeirGenderMode.Equal)
        {
            queue.Enqueue(pCandidate.seniorParent);
            queue.Enqueue(pCandidate.otherParent);
        }
        else
        {
            queue.Enqueue(pCandidate.seniorParent);
        }

        while (queue.Count > 0)
        {
            long id = queue.Dequeue();
            if (id < 0L) continue;
            if (pWholeById.ContainsKey(id)) continue;

            KinNode node;
            if (!LineageLedger.Graph.TryGet(id, out node)) continue;

            HeirCandidate ancestor = FromNode(node, pMode);
            pWholeIndex[id] = pWhole.Count;
            pWhole.Add(ancestor);
            pWholeById[id] = ancestor;

            if (pMode == HeirGenderMode.Equal)
            {
                queue.Enqueue(node.father);
                queue.Enqueue(node.mother);
            }
            else
            {
                queue.Enqueue(pMode == HeirGenderMode.Female ? node.mother : node.father);
            }
        }
    }

    private static HeirCandidate ToCandidate(Actor pActor, HeirGenderMode pMode)
    {
        long father = KinUtils.GetFatherId(pActor);
        long mother = KinUtils.GetMotherId(pActor);
        bool femaleLine = pMode == HeirGenderMode.Female;

        return new HeirCandidate
        {
            id = pActor.data.id,
            seniorParent = femaleLine ? mother : father,
            otherParent = femaleLine ? father : mother,
            generation = pActor.data.generation,
            age = pActor.getAge(),
            female = pActor.data.sex == ActorSex.Female,
            adult = pActor.isAdult()
        };
    }

    private static HeirCandidate FromNode(KinNode pNode, HeirGenderMode pMode)
    {
        bool femaleLine = pMode == HeirGenderMode.Female;

        return new HeirCandidate
        {
            id = pNode.id,
            seniorParent = pMode == HeirGenderMode.Equal ? pNode.father
                         : femaleLine ? pNode.mother : pNode.father,
            otherParent = pMode == HeirGenderMode.Equal ? pNode.mother
                        : femaleLine ? pNode.father : pNode.mother,
            generation = pNode.generation,
            age = 0f,
            female = pNode.female,
            adult = false
        };
    }
}
