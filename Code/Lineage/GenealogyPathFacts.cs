using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    /// <summary>从可核验路径和出生事件提取秩。数组按路径节点放置，上行边仍记在子节点上。</summary>
    public sealed class GenealogyPathFacts
    {
        internal const int Adopted = -1;
        public int[] Consorts;
        public int[] Orders;
        public int ConsortClass;
        public int BirthOrder;

        /// <summary>
        /// 任意来源的证明（存档、计划、手工构造）都先规范化再取秩。
        /// 来自 <see cref="GenealogyRepository.Prove"/> 的返回值请改用 BuildVerified。
        /// </summary>
        public static GenealogyPathFacts Build(GenealogyRepository pRepository,
            GenealogyProof pProof, DescentLaw pDescent)
        {
            return BuildCore(pRepository, pRepository.Normalize(pProof, pDescent));
        }

        /// <summary>
        /// 只接受 Prove 的返回值：那里的 Accept 已经做过 Normalize（端点、共祖、逐边复核），
        /// 这里省掉第二遍同样的逐边复核。证明若来自别处，必须走 Build。
        /// </summary>
        public static GenealogyPathFacts BuildVerified(GenealogyRepository pRepository,
            GenealogyProof pProof)
        {
            return BuildCore(pRepository, pProof);
        }

        private static GenealogyPathFacts BuildCore(GenealogyRepository pRepository,
            GenealogyProof proof)
        {
            int length = proof.Path == null ? 0 : proof.Path.Length;
            var result = new GenealogyPathFacts { Consorts = new int[length], Orders = new int[length] };
            for (int i = 0; i + 1 < length; i++)
            {
                int childIndex = i < proof.UpDepth ? i : i + 1;
                long childId = proof.Path[childIndex];
                long parentId = proof.Path[i < proof.UpDepth ? i + 1 : i];
                KinNode child;
                if (!pRepository.Graph.TryGet(childId, out child)) continue;
                if (child.ritualChild)
                {
                    result.Consorts[childIndex] = Adopted;
                    continue;
                }
                if (child.birthEvidenceVersion <= 0) continue;
                // 嫡庶口径只在 KinshipRules.ConsortClass 一处实现，世系秩与 UI 称谓共用。
                result.Consorts[childIndex] = KinshipRules.ConsortClass(child, parentId);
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
