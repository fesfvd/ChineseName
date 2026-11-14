using System;
using Chinese_Name.utils;

namespace SuccessionSim
{
    /// <summary>
    /// 血亲禁婚推演（宪法 8.7、D150）。链接的是 MarriageRuleCore 与 KinshipCore 本体，
    /// 所以这里跑通，等于游戏里「谁能娶谁」这套判定自洽。
    ///
    /// 图（父系为主，另有三条特例支）：
    ///   1000 始祖
    ///   ├─ 1001 ── 1003 ── 1005 ── 1007
    ///   └─ 1002 ── 1004 ── 1006
    /// </summary>
    internal static partial class Program
    {
        private const int BanDistance = 2;

        private static void RunMarriageRule()
        {
            KinGraph g = BuildMarriageTree();
            MarriageBanIndex index = MarriageBanIndex.For(g, BanDistance);

            ExpectVerdict("禁婚·同胞", index, 1001, 1002, MarriageVerdict.Forbidden);
            ExpectVerdict("禁婚·堂表（2/2）", index, 1003, 1004, MarriageVerdict.Forbidden);
            ExpectVerdict("禁婚·叔侄（1/2）", index, 1001, 1004, MarriageVerdict.Forbidden);
            ExpectVerdict("禁婚·父子（直系）", index, 1001, 1003, MarriageVerdict.Forbidden);
            ExpectVerdict("禁婚·祖孙（直系）", index, 1000, 1004, MarriageVerdict.Forbidden);
            ExpectVerdict("禁婚·曾祖孙（直系 0/3）", index, 1000, 1005, MarriageVerdict.Forbidden);
            ExpectVerdict("禁婚·高祖孙（直系 0/4）", index, 1000, 1007, MarriageVerdict.Forbidden);
            ExpectVerdict("放行·从堂（3/3）", index, 1005, 1006, MarriageVerdict.Allowed);
            ExpectVerdict("放行·从祖孙（1/3）", index, 1001, 1006, MarriageVerdict.Allowed);

            // 半同胞：一方母亲记在 parent1（性别未知的父母槽）
            ExpectVerdict("禁婚·半同胞（parent1 槽共父）", index, 2001, 2002, MarriageVerdict.Forbidden);
            ExpectVerdict("禁婚·半同胞（同母异父）", index, 4001, 4002, MarriageVerdict.Forbidden);
            ExpectVerdict("禁婚·姑表（父之姊妹之女）", index, 3003, 3004, MarriageVerdict.Forbidden);

            // 父/母没有谱系节点（旧档里更早的死者）：这个 id 仍是血缘证据。
            // 两个孩子记同一个父 id 就是同胞，不能因为父的节点缺席而落进「不明」。
            ExpectVerdict("禁婚·共同父 id 不在谱", index, 2101, 2102, MarriageVerdict.Forbidden);
            ExpectVerdict("禁婚·共同母 id 不在谱", index, 2103, 2104, MarriageVerdict.Forbidden);
            // 祖父在谱、中间一代缺节点：链断在缺失处，属实不可证，仍按 8.7.4 不明放行。
            ExpectVerdict("不明·中间代缺节点（祖孙不可证）", index, 2200, 2301, MarriageVerdict.Unknown);

            // 同姓同族不等于血亲：族籍不作证据（8.6.5）
            ExpectVerdict("放行·同族无血缘", index, 5001, 5002, MarriageVerdict.Allowed);

            // 不明放行（8.7.4）：不在账本 / 无父母记录
            ExpectVerdict("放行·一方不在账本", index, 5001, 99999, MarriageVerdict.Unknown);
            ExpectVerdict("放行·无父母记录", index, 6001, 6002, MarriageVerdict.Unknown);

            // 阈值可配：max=1 时堂表放行，同胞与直系照旧禁
            MarriageBanIndex narrow = MarriageBanIndex.For(g, 1);
            ExpectVerdict("阈值 1·堂表放行", narrow, 1003, 1004, MarriageVerdict.Allowed);
            ExpectVerdict("阈值 1·同胞仍禁", narrow, 1001, 1002, MarriageVerdict.Forbidden);
            ExpectVerdict("阈值 1·曾祖孙仍禁", narrow, 1000, 1007, MarriageVerdict.Forbidden);

            // 判定必须对称：谁先问不影响结论
            bool symmetric = index.Decide(1003, 1004) == index.Decide(1004, 1003)
                             && index.Decide(1005, 1006) == index.Decide(1006, 1005);
            Check("禁婚·判据对称", symmetric);

            // 本人对自己：禁（不应出现在择偶池里，但判定不能放行）
            ExpectVerdict("禁婚·本人", index, 1001, 1001, MarriageVerdict.Forbidden);

            // 缓存按图版本失效
            Check("禁婚·同版本复用索引", ReferenceEquals(index, MarriageBanIndex.For(g, BanDistance)));
            Check("禁婚·阈值不同另建索引", !ReferenceEquals(index, narrow));
            int revision = g.Revision;
            BanNode(g, 7001, 1000, -1);
            Check("禁婚·图变即失效", !ReferenceEquals(index, MarriageBanIndex.For(g, BanDistance)));
            Check("禁婚·失效后版本前进", g.Revision == revision + 1);

            // 亲等也要认 parent1：2001/2002 是 1/1 的同胞
            KinshipResult half = KinshipRules.Describe(g, 2001, 2002, BanDistance);
            Check("亲等·parent1 槽算出血缘", half.known && half.related && half.fromDistance == 1 && half.toDistance == 1);
        }

        private static void ExpectVerdict(string pName, MarriageBanIndex pIndex, long pLeft, long pRight,
                                          MarriageVerdict pExpected)
        {
            MarriageVerdict actual = pIndex.Decide(pLeft, pRight);
            if (actual == pExpected)
            {
                _passed++;
                if (_verbose) Console.WriteLine("  ok   " + pName + " → " + actual);
                return;
            }

            Fail(pName + ": 期望 " + pExpected + "，实际 " + actual);
        }

        private static KinGraph BuildMarriageTree()
        {
            KinGraph g = new KinGraph();

            BanNode(g, 1000, -1, -1);
            BanNode(g, 1001, 1000, -1);
            BanNode(g, 1002, 1000, -1);
            BanNode(g, 1003, 1001, -1);
            BanNode(g, 1004, 1002, -1);
            BanNode(g, 1005, 1003, -1);
            BanNode(g, 1006, 1004, -1);
            BanNode(g, 1007, 1005, -1);

            // 半同胞：母亲未知，原版只写 parent1
            BanNode(g, 2000, -1, -1);
            BanNode(g, 2001, 2000, -1);
            BanNode(g, 2002, -1, -1, 2000);

            // 姑表：3001 与 3002 是兄妹，3002 的女儿 3004 与 3001 的儿子 3003 是表亲
            BanNode(g, 3000, -1, -1);
            BanNode(g, 3001, 3000, -1);
            BanNode(g, 3002, 3000, -1);
            BanNode(g, 3100, -1, -1);
            BanNode(g, 3200, -1, -1);
            BanNode(g, 3003, 3001, 3100);
            BanNode(g, 3004, 3200, 3002);

            // 同母异父：父亲未知，母亲同一人
            BanNode(g, 4000, -1, -1);
            BanNode(g, 4001, -1, 4000);
            BanNode(g, 4002, -1, 4000);

            // 缺节点的父/母：2100、2110 故意不建节点，只被孩子引用
            BanNode(g, 2101, 2100, -1);
            BanNode(g, 2102, 2100, -1);
            BanNode(g, 2103, -1, 2110);
            BanNode(g, 2104, -1, 2110);

            // 2200 在谱，其子 2300 没有节点，2301 是 2300 的子（链断在缺节点处）
            BanNode(g, 2200, -1, -1);
            BanNode(g, 2301, 2300, -1);

            // 同族无血缘：双方谱系齐全、彼此无共同祖先
            BanNode(g, 5010, -1, -1);
            BanNode(g, 5011, -1, -1);
            BanNode(g, 5001, 5010, 5011);
            BanNode(g, 5020, -1, -1);
            BanNode(g, 5021, -1, -1);
            BanNode(g, 5002, 5020, 5021);

            // 无父母记录：人在账本，但血缘无从证明
            BanNode(g, 6001, -1, -1);
            BanNode(g, 6002, -1, -1);

            return g;
        }

        private static void BanNode(KinGraph pGraph, long pId, long pFather, long pMother, long pParent1 = -1L)
        {
            KinNode node = new KinNode();
            node.id = pId;
            node.father = pFather;
            node.mother = pMother;
            node.parent1 = pParent1;
            node.name = "推演" + pId;
            pGraph.Set(node);
        }
    }
}
