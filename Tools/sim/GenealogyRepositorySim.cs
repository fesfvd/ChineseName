using System;
using System.Linq;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunGenealogyRepository()
        {
            DirectSon();
            DirectGrandsonThroughDead();
            PatrilinealDoesNotUseMotherAsLegalLine();
            MatrilinealDoesNotUseFatherAsLegalLine();
            BilateralUsesEitherParent();
            MissingIntermediateIsUnknown();
            ParentSlotOnlyIsNotLegal();
            DeepLineBeyondEight();
            UnrelatedWhenBothExhausted();
            AncestorIsNotDirect();
            PathIsContiguous();
            CycleIsUnknown();

            LegalChildrenAndDescendants();
        }

        private static void DirectSon()
        {
            KinGraph graph = Graph(
                N(1), N(2, father: 1));
            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof proof = repository.Prove(1, 2, DescentLaw.Patrilineal);
            Check("谱系：直系子", proof.Kind == RelationKind.Direct);
            Expect("谱系：直系子 UpDepth", proof.UpDepth, 0);
            Expect("谱系：直系子 DownDepth", proof.DownDepth, 1);
            Expect("谱系：直系子 共祖", proof.CommonAncestorId, 1);
            Check("谱系：直系子 路径 [1,2]", proof.Path.Length == 2 && proof.Path[0] == 1 && proof.Path[1] == 2);
            Check("谱系：直系子是合法后代", repository.IsLegalDescendant(1, 2, DescentLaw.Patrilineal));
        }

        private static void DirectGrandsonThroughDead()
        {
            KinGraph graph = Graph(
                N(1), N(2, father: 1, alive: false), N(3, father: 2));
            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof proof = repository.Prove(1, 3, DescentLaw.Patrilineal);
            Check("谱系：隔代直系孙", proof.Kind == RelationKind.Direct);
            Expect("谱系：隔代直系孙 DownDepth", proof.DownDepth, 2);
            Check("谱系：隔代直系孙路径穿已故父亲", proof.Path.Length == 3 && proof.Path[1] == 2);
            Expect("谱系：中间人已故不报存活", proof.LivingIntermediaryId, -1);
        }

        private static void PatrilinealDoesNotUseMotherAsLegalLine()
        {
            KinGraph graph = Graph(N(1), N(2, mother: 1));
            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof proof = repository.Prove(1, 2, DescentLaw.Patrilineal);
            Check("谱系：父系不把母系当合法线", proof.Kind == RelationKind.Unknown);
        }

        private static void MatrilinealDoesNotUseFatherAsLegalLine()
        {
            KinGraph graph = Graph(N(1), N(2, father: 1));
            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof proof = repository.Prove(1, 2, DescentLaw.Matrilineal);
            Check("谱系：母系不把父系当合法线", proof.Kind == RelationKind.Unknown);
        }

        private static void BilateralUsesEitherParent()
        {
            KinGraph graph = Graph(
                N(1), N(2, mother: 1), N(3, father: 1));
            GenealogyRepository repository = new GenealogyRepository(graph);
            Check("谱系：平权可走母", repository.Prove(1, 2, DescentLaw.Bilateral).Kind == RelationKind.Direct);
            Check("谱系：平权可走父", repository.Prove(1, 3, DescentLaw.Bilateral).Kind == RelationKind.Direct);
        }

        private static void MissingIntermediateIsUnknown()
        {
            // 3 的父槽写 2，但 2 没有节点：断谱，既不能算直系也不能算无亲。
            KinGraph graph = Graph(N(1), N(3, father: 2));
            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof proof = repository.Prove(1, 3, DescentLaw.Patrilineal);
            Check("谱系：缺失中间人返回 Unknown", proof.Kind == RelationKind.Unknown);
        }

        private static void ParentSlotOnlyIsNotLegal()
        {
            // parent1/parent2 是血亲展示边，不能冒充 father/mother 合法线。
            KinNode child = N(2);
            child.parent1 = 1;
            KinGraph graph = Graph(N(1), child);
            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof proof = repository.Prove(1, 2, DescentLaw.Patrilineal);
            Check("谱系：parent1 不是合法继承线", proof.Kind != RelationKind.Direct);
        }

        private static void DeepLineBeyondEight()
        {
            KinGraph graph = new KinGraph();
            graph.Set(N(1));
            for (long id = 2; id <= 12; id++) graph.Set(N(id, father: id - 1));

            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof proof = repository.Prove(1, 12, DescentLaw.Patrilineal);
            Check("谱系：超过八代仍可直系", proof.Kind == RelationKind.Direct);
            Expect("谱系：超过八代 DownDepth", proof.DownDepth, 11);
            Expect("谱系：超过八代 路径长度", proof.Path.Length, 12);
        }

        private static void UnrelatedWhenBothExhausted()
        {
            KinGraph graph = Graph(N(1), N(2));
            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof proof = repository.Prove(1, 2, DescentLaw.Patrilineal);
            Check("谱系：两边闭包完整才判无亲", proof.Kind == RelationKind.Unrelated);
        }

        private static void AncestorIsNotDirect()
        {
            KinGraph graph = Graph(N(1), N(2, father: 1));
            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof proof = repository.Prove(2, 1, DescentLaw.Patrilineal);
            Check("谱系：候选人若是祖先只算旁支", proof.Kind == RelationKind.Collateral);
            Expect("谱系：祖先候选 DownDepth 为 0", proof.DownDepth, 0);
        }

        private static void PathIsContiguous()
        {
            KinGraph graph = Graph(N(1), N(2, father: 1), N(3, father: 2));
            GenealogyRepository repository = new GenealogyRepository(graph);
            GenealogyProof proof = repository.Prove(1, 3, DescentLaw.Patrilineal);
            Check("谱系：路径 1→2→3 连续", proof.Path.Length == 3 &&
                proof.Path[0] == 1 && proof.Path[1] == 2 && proof.Path[2] == 3);
        }

        private static void CycleIsUnknown()
        {
            KinGraph graph = Graph(N(10, father: 11), N(11, father: 10));
            GenealogyRepository repository = new GenealogyRepository(graph);
            Check("谱系：成环返回 Unknown", repository.Prove(10, 11, DescentLaw.Patrilineal).Kind == RelationKind.Unknown);
        }

        private static void LegalChildrenAndDescendants()
        {
            KinGraph graph = Graph(
                N(1), N(2, father: 1), N(3, father: 1, mother: 9), N(4, father: 2), N(5, mother: 1));
            GenealogyRepository repository = new GenealogyRepository(graph);
            var children = repository.LegalChildren(1, DescentLaw.Patrilineal);
            Check("谱系：合法子女只走父系", children.Count == 2 && children.Contains(2) && children.Contains(3));
            var descendants = repository.LegalDescendants(1, DescentLaw.Patrilineal, -1);
            Check("谱系：后代闭包含孙辈", descendants.Count == 3 && descendants.Contains(4));
        }

        private static KinGraph Graph(params KinNode[] pNodes)
        {
            KinGraph graph = new KinGraph();
            foreach (KinNode node in pNodes) graph.Set(node);
            return graph;
        }

        private static KinNode N(long pId, long father = -1L, long mother = -1L, bool alive = true)
        {
            return new KinNode
            {
                id = pId,
                father = father,
                mother = mother,
                alive = alive,
                birth = KinNode.UNKNOWN_BIRTH
            };
        }
    }
}
