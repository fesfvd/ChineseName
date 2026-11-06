using System;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunKinIndex()
        {
            IndexIsCachedPerRevision();
            ChildrenRespectLegalLine();
            BirthOrderRanksKnownFirst();
            EvidenceQualityClassifies();
            EpochsTrackParentAndAlive();
            ClosureCacheInvalidatesOnChange();
            NormalizeRejectsTamperedPath();
            RepositoryIsBackedByIndex();
        }

        private static void IndexIsCachedPerRevision()
        {
            KinGraph graph = new KinGraph();
            Expect("索引：空图版本号从 0 起", KinIndex.For(graph).Revision, 0);

            graph.Set(Node(1));
            KinIndex first = KinIndex.For(graph);
            Check("索引：同版本复用实例", ReferenceEquals(first, KinIndex.For(graph)));

            graph.Set(Node(2, father: 1));
            KinIndex second = KinIndex.For(graph);
            Check("索引：图一变就重建", !ReferenceEquals(first, second));
            Expect("索引：版本号跟随图", second.Revision, graph.Revision);
            Expect("索引：节点数", second.Count, 2);

            int revision = second.Revision;
            graph.Set(Node(2, father: 1));
            Check("索引：同内容重写不推版本", graph.Revision == revision);
        }

        private static void ChildrenRespectLegalLine()
        {
            KinGraph graph = new KinGraph();
            graph.Set(Node(1));
            graph.Set(Node(2, father: 1));
            graph.Set(Node(5, father: 1));
            graph.Set(Node(3, mother: 1));
            graph.Set(Node(4, parent1: 1));

            GenealogyRepository repository = new GenealogyRepository(graph);

            var paternal = repository.LegalChildren(1, DescentLaw.Patrilineal);
            Check("索引：父系只认 father 且升序",
                paternal.Count == 2 && paternal[0] == 2 && paternal[1] == 5);

            var maternal = repository.LegalChildren(1, DescentLaw.Matrilineal);
            Check("索引：母系只认 mother", maternal.Count == 1 && maternal[0] == 3);

            var bilateral = repository.LegalChildren(1, DescentLaw.Bilateral);
            Check("索引：平权取并集",
                bilateral.Count == 3 && bilateral[0] == 2 && bilateral[1] == 3 && bilateral[2] == 5);

            Check("索引：parent1 单边不进合法线",
                !Holds(paternal, 4) && !Holds(maternal, 4) && !Holds(bilateral, 4));
            Check("索引：无子女返回空",
                repository.LegalChildren(99, DescentLaw.Patrilineal).Count == 0);
        }

        private static void BirthOrderRanksKnownFirst()
        {
            KinGraph graph = new KinGraph();
            graph.Set(Node(1));
            graph.Set(Node(20, father: 1, birth: 30));
            graph.Set(Node(21, father: 1, birth: 10));
            graph.Set(Node(23, father: 1, birth: 10));
            graph.Set(Node(22, father: 1));

            KinIndex index = KinIndex.For(graph);
            int order;

            Check("出生序：最早出生者为长",
                index.TryGetBirthOrder(1, DescentLaw.Patrilineal, 21, out order) && order == 1);
            Check("出生序：同年按 id",
                index.TryGetBirthOrder(1, DescentLaw.Patrilineal, 23, out order) && order == 2);
            Check("出生序：次年第三",
                index.TryGetBirthOrder(1, DescentLaw.Patrilineal, 20, out order) && order == 3);
            Check("出生序：不知出生年垫底",
                index.TryGetBirthOrder(1, DescentLaw.Patrilineal, 22, out order) && order == 4);
            Expect("出生序：按人取父系序次", index.BirthOrder(23), 2);
            Check("出生序：无父无母为未知", index.BirthOrder(1) == KinIndex.UnknownOrder);
        }

        private static void EvidenceQualityClassifies()
        {
            KinGraph graph = new KinGraph();
            graph.Set(Node(1));
            graph.Set(Node(2));
            graph.Set(Node(3));
            graph.Set(Node(10, father: 1, mother: 2));
            graph.Set(Node(11, father: 1));
            graph.Set(Node(12, father: 99));
            graph.Set(Node(13, father: 1, parent2: 3));
            graph.Set(Node(14, father: 1, mother: 1));

            KinIndex index = KinIndex.For(graph);

            Check("证据：父母俱全为 Confirmed",
                index.EvidenceOf(10) == EvidenceQuality.Confirmed);
            Check("证据：只知一亲为 Estimated",
                index.EvidenceOf(11) == EvidenceQuality.Estimated);
            Check("证据：父槽指向图外为 Unknown",
                index.EvidenceOf(12) == EvidenceQuality.Unknown);
            Check("证据：parent2 与父母槽冲突为 Conflicted",
                index.EvidenceOf(13) == EvidenceQuality.Conflicted);
            Check("证据：父==母为 Conflicted",
                index.EvidenceOf(14) == EvidenceQuality.Conflicted);
            Check("证据：无父母为 Unknown",
                index.EvidenceOf(1) == EvidenceQuality.Unknown);
        }

        private static void EpochsTrackParentAndAlive()
        {
            KinGraph graph = new KinGraph();
            graph.Set(Node(1));
            graph.Set(Node(3));
            graph.Set(Node(2, father: 1));

            KinIndex first = KinIndex.For(graph);
            Expect("世代号：初始父系世代", first.ParentEpoch(2), 1);
            Expect("世代号：初始生死世代", first.AliveEpoch(2), 1);

            graph.Set(Node(2, father: 3));
            KinIndex second = KinIndex.For(graph);
            Expect("世代号：改父才 +1", second.ParentEpoch(2), 2);
            Expect("世代号：改父不动生死世代", second.AliveEpoch(2), 1);

            graph.Set(Node(2, father: 3, alive: false));
            KinIndex third = KinIndex.For(graph);
            Expect("世代号：改生死不动父系世代", third.ParentEpoch(2), 2);
            Expect("世代号：卒年/生死变化 +1", third.AliveEpoch(2), 2);
        }

        private static void ClosureCacheInvalidatesOnChange()
        {
            KinGraph graph = new KinGraph();
            graph.Set(Node(1));
            graph.Set(Node(2, father: 1));

            GenealogyRepository repository = new GenealogyRepository(graph);
            Check("闭包：首次直系成立",
                repository.Prove(1, 2, DescentLaw.Patrilineal).Kind == RelationKind.Direct);

            graph.Set(Node(3, father: 2));
            GenealogyRepository deeper = new GenealogyRepository(graph);
            Expect("闭包：新增节点后深度更新",
                deeper.Prove(1, 3, DescentLaw.Patrilineal).DownDepth, 2);

            graph.Set(Node(2));
            GenealogyRepository broken = new GenealogyRepository(graph);
            Check("闭包：父槽清空后不再直系",
                broken.Prove(1, 2, DescentLaw.Patrilineal).Kind != RelationKind.Direct);
        }

        private static void NormalizeRejectsTamperedPath()
        {
            KinGraph graph = new KinGraph();
            graph.Set(Node(1));
            graph.Set(Node(2, father: 1));
            graph.Set(Node(3, father: 2));

            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof valid = repository.Prove(1, 3, DescentLaw.Patrilineal);
            Check("证明：正常路径可复核",
                repository.Normalize(valid, DescentLaw.Patrilineal).Kind == RelationKind.Direct);

            GenealogyProof gap = new GenealogyProof(RelationKind.Direct, 1L, 1L, 0, 2,
                new long[] { 1, 9, 3 });
            Check("证明：断链降级为 Unknown",
                repository.Normalize(gap, DescentLaw.Patrilineal).Kind == RelationKind.Unknown);

            GenealogyProof wrong_kind = new GenealogyProof(RelationKind.Collateral, 1L, 1L, 0, 2,
                new long[] { 1, 2, 3 });
            Check("证明：Kind 与深度不符降级为 Unknown",
                repository.Normalize(wrong_kind, DescentLaw.Patrilineal).Kind == RelationKind.Unknown);

            GenealogyProof bad_root = new GenealogyProof(RelationKind.Direct, 7L, 7L, 0, 2,
                new long[] { 1, 2, 3 });
            Check("证明：端点不是根降级为 Unknown",
                repository.Normalize(bad_root, DescentLaw.Patrilineal).Kind == RelationKind.Unknown);

            GenealogyProof ancestor = repository.Prove(2, 1, DescentLaw.Patrilineal);
            GenealogyProof normalized = repository.Normalize(ancestor, DescentLaw.Patrilineal);
            Check("证明：祖先候选仍是旁支且 DownDepth 为 0",
                normalized.Kind == RelationKind.Collateral && normalized.DownDepth == 0);
        }

        private static void RepositoryIsBackedByIndex()
        {
            KinGraph graph = new KinGraph();
            graph.Set(Node(1));
            graph.Set(Node(2, father: 1));

            KinIndex index = KinIndex.For(graph);
            GenealogyRepository repository = new GenealogyRepository(graph, index);
            Check("索引：证明层复用传入索引", ReferenceEquals(repository.Index, index));
            Check("索引：默认构造也走同一份缓存",
                ReferenceEquals(new GenealogyRepository(graph).Index, index));
            Check("索引：索引自带的证明层唯一",
                ReferenceEquals(index.Repository, KinIndex.For(graph).Repository));
        }

        private static bool Holds(System.Collections.Generic.IReadOnlyList<long> pList, long pId)
        {
            for (int i = 0; i < pList.Count; i++)
            {
                if (pList[i] == pId) return true;
            }

            return false;
        }

        private static KinNode Node(long pId, long father = -1L, long mother = -1L,
            long parent1 = -1L, long parent2 = -1L, bool alive = true, int birth = KinNode.UNKNOWN_BIRTH)
        {
            return new KinNode
            {
                id = pId,
                father = father,
                mother = mother,
                parent1 = parent1,
                parent2 = parent2,
                alive = alive,
                birth = birth
            };
        }
    }
}
