using System;
using System.Collections.Generic;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunLineageExtinctionSearch()
        {
            MinorSonBeatsAdultBrother();
            MinorGrandsonBeatsAdultUncle();
            DeadSonLineContinues();
            NoBloodThenCity();
            IneligibleDaughterStillExpands();
            SpouseExcluded();
            DuplicateVisited();
            BloodAlwaysBeforeCity();
            UnrelatedCityMarksProvisional();
            DeepExtinctionBeyondEight();
        }

        /// <summary>
        /// 故王没有成年儿子，只有一个幼子；故王的成年弟弟是首都城主。
        /// 弟弟不是故王后代，绝嗣遍历不得把他当血亲；幼子必须排在他前面。
        /// </summary>
        private static void MinorSonBeatsAdultBrother()
        {
            KinGraph graph = Graph(
                NB(1, 0),
                NB(2, 100, father: 1),
                NB(3, 200, father: 1));

            LineageExtinctionSearch search = new LineageExtinctionSearch(graph);
            ExtinctionPlan plan = search.Build(1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                Eligible(3), Spouse(), new long[] { 2 });

            Check("绝嗣：幼子压成年旁支 只有幼子入血亲",
                plan.BloodCandidates.Count == 1 && plan.BloodCandidates[0] == 3);
            Check("绝嗣：幼子压成年旁支 城主不插队", plan.CityCandidates.Count == 0);
        }

        /// <summary>
        /// 儿子先死，留下幼孙；故王的成年弟弟仍在世。幼孙是故王直系，必须先于叔伯。
        /// </summary>
        private static void MinorGrandsonBeatsAdultUncle()
        {
            KinGraph graph = Graph(
                NB(1, 0),
                NB(2, 80, father: 1, alive: false),
                NB(3, 160, father: 2),
                NB(4, 60, father: 99));

            LineageExtinctionSearch search = new LineageExtinctionSearch(graph);
            ExtinctionPlan plan = search.Build(1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                Eligible(3), Spouse(), new long[] { 4 });

            Check("绝嗣：幼孙压成年叔伯 穿已故父亲",
                plan.BloodCandidates.Count == 1 && plan.BloodCandidates[0] == 3);
            Check("绝嗣：幼孙压成年叔伯 城主不插队", plan.CityCandidates.Count == 0);
        }

        /// <summary>儿子已死，但孙子活着：女儿线/子女线必须继续下探，不能断在死者。</summary>
        private static void DeadSonLineContinues()
        {
            KinGraph graph = Graph(
                NB(1, 0),
                NB(2, 50, father: 1, alive: false),
                NB(3, 120, father: 2));

            LineageExtinctionSearch search = new LineageExtinctionSearch(graph);
            ExtinctionPlan plan = search.Build(1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                Eligible(3), Spouse(), new long[] { 9 });

            Check("绝嗣：已故儿子线仍延续",
                plan.BloodCandidates.Count == 1 && plan.BloodCandidates[0] == 3);
        }

        /// <summary>完全没有后代时，才允许本国城主维持国家。</summary>
        private static void NoBloodThenCity()
        {
            KinGraph graph = Graph(NB(1, 0), NB(5, 40), NB(6, 30));

            LineageExtinctionSearch search = new LineageExtinctionSearch(graph);
            ExtinctionPlan plan = search.Build(1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                Eligible(5, 6), Spouse(), new long[] { 6, 5 });

            Check("绝嗣：无血亲才给城主", plan.BloodCandidates.Count == 0 && plan.CityCandidates.Count == 2);
            Check("绝嗣：城主保持传入顺序", plan.CityCandidates[0] == 6 && plan.CityCandidates[1] == 5);
        }

        /// <summary>
        /// 女儿本人不能继位（MaleOnly），但她的儿子可以。平权/母系线必须能穿过不合格的中间人。
        /// </summary>
        private static void IneligibleDaughterStillExpands()
        {
            KinGraph graph = Graph(
                NB(1, 0),
                NB(2, 60, father: 1),
                NB(3, 130, mother: 2));

            LineageExtinctionSearch search = new LineageExtinctionSearch(graph);
            ExtinctionPlan plan = search.Build(1, GenderLaw.MaleOnly, DescentLaw.Bilateral,
                Eligible(3), Spouse(), new long[] { 8 });

            Check("绝嗣：不合格女儿仍展开其子女",
                plan.BloodCandidates.Count == 1 && plan.BloodCandidates[0] == 3);
        }

        /// <summary>配偶不得继位，但其子女仍承故王血统，遍历不得因配偶而断线。</summary>
        private static void SpouseExcluded()
        {
            KinGraph graph = Graph(
                NB(1, 0),
                NB(2, 70, father: 1),
                NB(3, 140, father: 2));

            LineageExtinctionSearch search = new LineageExtinctionSearch(graph);
            ExtinctionPlan plan = search.Build(1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                Eligible(2, 3), Spouse(2), new long[] { 2 });

            Check("绝嗣：配偶不入血亲", !Contains(plan.BloodCandidates, 2));
            Check("绝嗣：配偶之后仍继续下探", Contains(plan.BloodCandidates, 3));
        }

        /// <summary>同一后代若被父母两条边同时指向，只能出现一次。</summary>
        private static void DuplicateVisited()
        {
            KinGraph graph = Graph(
                NB(1, 0),
                NB(2, 40, father: 1),
                NB(3, 41, father: 1),
                NB(4, 90, father: 2, mother: 3));

            LineageExtinctionSearch search = new LineageExtinctionSearch(graph);
            ExtinctionPlan plan = search.Build(1, GenderLaw.Equal, DescentLaw.Bilateral,
                Eligible(2, 3, 4), Spouse(), new long[0]);

            Check("绝嗣：重复后代只保留一次", CountOf(plan.BloodCandidates, 4) == 1);
            Check("绝嗣：重复后代仍在血亲中", Contains(plan.BloodCandidates, 4));
        }

        /// <summary>只要还有一个血亲，无血缘城主就不得插到前面。</summary>
        private static void BloodAlwaysBeforeCity()
        {
            KinGraph graph = Graph(NB(1, 0), NB(2, 100, father: 1), NB(7, 30));

            LineageExtinctionSearch search = new LineageExtinctionSearch(graph);
            ExtinctionPlan plan = search.Build(1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                Eligible(2, 7), Spouse(), new long[] { 7 });

            Check("绝嗣：血亲存在时城主列表为空", plan.BloodCandidates.Count == 1 &&
                plan.BloodCandidates[0] == 2 && plan.CityCandidates.Count == 0);
        }

        /// <summary>无血亲、由城主维持国家：法统进入临时状态，太祖不得改写。</summary>
        private static void UnrelatedCityMarksProvisional()
        {
            KinGraph graph = Graph(NB(1, 0), NB(9, 40));

            LineageExtinctionSearch search = new LineageExtinctionSearch(graph);
            ExtinctionPlan plan = search.Build(1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                Eligible(9), Spouse(), new long[] { 9 });

            Check("绝嗣：无血亲时城主可用", plan.BloodCandidates.Count == 0 &&
                plan.CityCandidates.Count == 1 && plan.CityCandidates[0] == 9);

            PolityState before = PolityState.Dynastic(3L);
            PolityState after = PolityStateMachine.ApplyCityFallback(before, 9L);
            Check("绝嗣：城主继位进入临时法统", after.IsProvisional);
            Expect("绝嗣：城主继位保留旧朝太祖", after.DynastyFounderId, 3);
            Expect("绝嗣：城主是临时持有人", after.ProvisionalHolderId, 9);
        }

        /// <summary>超过八代仍须搜到；旧实现的 8 代硬限会漏掉远代血亲。</summary>
        private static void DeepExtinctionBeyondEight()
        {
            KinGraph graph = new KinGraph();
            graph.Set(NB(1, 0));
            for (long id = 2; id <= 12; id++)
            {
                graph.Set(NB(id, (int)(id * 10), father: id - 1));
            }

            LineageExtinctionSearch search = new LineageExtinctionSearch(graph);
            ExtinctionPlan plan = search.Build(1, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                Eligible(12), Spouse(), new long[] { 99 });

            Check("绝嗣：超过八代仍能搜到",
                plan.BloodCandidates.Count == 1 && plan.BloodCandidates[0] == 12);
        }

        private static KinNode NB(long pId, int pBirth, long father = -1L, long mother = -1L,
            bool alive = true)
        {
            return new KinNode
            {
                id = pId,
                father = father,
                mother = mother,
                alive = alive,
                birth = pBirth
            };
        }

        private static Func<long, bool> Eligible(params long[] pIds)
        {
            HashSet<long> allowed = new HashSet<long>(pIds);
            return delegate(long pId) { return allowed.Contains(pId); };
        }

        private static Func<long, bool> Spouse(params long[] pIds)
        {
            HashSet<long> spouses = new HashSet<long>(pIds);
            return delegate(long pId) { return spouses.Contains(pId); };
        }

        private static bool Contains(IReadOnlyList<long> pIds, long pId)
        {
            for (int i = 0; i < pIds.Count; i++)
            {
                if (pIds[i] == pId) return true;
            }

            return false;
        }

        private static int CountOf(IReadOnlyList<long> pIds, long pId)
        {
            int count = 0;
            for (int i = 0; i < pIds.Count; i++)
            {
                if (pIds[i] == pId) count++;
            }

            return count;
        }
    }
}
