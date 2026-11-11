using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    /// <summary>从可核验路径和出生事件提取秩。数组按路径节点放置，上行边仍记在子节点上。</summary>
    public sealed class GenealogyPathFacts
    {
        public int[] Consorts;
        public int[] Orders;
        public int ConsortClass;
        public int BirthOrder;

        public static GenealogyPathFacts Build(GenealogyRepository pRepository,
            GenealogyProof pProof, DescentLaw pDescent)
        {
            var proof = pRepository.Normalize(pProof, pDescent);
            int length = proof.Path == null ? 0 : proof.Path.Length;
            var result = new GenealogyPathFacts { Consorts = new int[length], Orders = new int[length] };
            for (int i = 0; i + 1 < length; i++)
            {
                int childIndex = i < proof.UpDepth ? i : i + 1;
                long childId = proof.Path[childIndex];
                long parentId = proof.Path[i < proof.UpDepth ? i + 1 : i];
                KinNode child;
                if (!pRepository.Graph.TryGet(childId, out child) || child.birthEvidenceVersion <= 0) continue;
                bool fatherSide = child.father == parentId;
                long other = fatherSide ? child.mother : child.father;
                long primary = fatherSide ? child.fatherPrimaryPartnerAtBirth : child.motherPrimaryPartnerAtBirth;
                if (primary > 0 && other > 0) result.Consorts[childIndex] = primary == other ? 1 : 2;
                int order;
                if (pRepository.Index.TryGetReliableBirthOrder(parentId, childId, out order))
                    result.Orders[childIndex] = order;
            }
            if (length > 1)
            {
                result.ConsortClass = result.Consorts[length - 1];
                result.BirthOrder = result.Orders[length - 1];
            }
            return result;
        }
    }
}
