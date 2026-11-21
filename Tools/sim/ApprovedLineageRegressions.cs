using System.Collections.Generic;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void BirthPathFacts_父母双侧与上下行()
        {
            var graph = new Chinese_Name.utils.KinGraph();
            graph.Set(Node(1)); graph.Set(Node(2)); graph.Set(Node(3));
            var child = Node(10, father: 1, mother: 2);
            child.birthEvidenceVersion = 1;
            child.fatherPrimaryPartnerAtBirth = 2;
            child.motherPrimaryPartnerAtBirth = 3;
            child.fatherBirthOrder = 2; child.motherBirthOrder = 1;
            graph.Set(child);
            var repository = new GenealogyRepository(graph);
            var paternal = GenealogyPathFacts.Build(repository, repository.Prove(1, 10, DescentLaw.Patrilineal), DescentLaw.Patrilineal);
            Expect("F02·父侧嫡出", paternal.ConsortClass, 1);
            Expect("F02·父侧统一序", paternal.BirthOrder, 2);
            var maternal = GenealogyPathFacts.Build(repository, repository.Prove(2, 10, DescentLaw.Matrilineal), DescentLaw.Matrilineal);
            Expect("F02·母侧另立证据为庶", maternal.ConsortClass, 2);
            Expect("F02·母侧统一序", maternal.BirthOrder, 1);
            graph.Set(Node(11, father: 1, mother: 3));
            repository = new GenealogyRepository(graph);
            var sibling = GenealogyPathFacts.Build(repository, repository.Prove(10, 11, DescentLaw.Patrilineal), DescentLaw.Patrilineal);
            Expect("F03·上行边写原节点非父节点", sibling.Consorts[0], 1);
            Expect("F03·上行共祖无虚构出生秩", sibling.Consorts[1], 0);
            Expect("F02·旧出生缺证据保持unknown", sibling.ConsortClass, 0);
            child.birthEvidenceVersion = 0; graph.Set(child);
            repository = new GenealogyRepository(graph);
            var legacy = GenealogyPathFacts.Build(repository, repository.Prove(1, 10, DescentLaw.Patrilineal), DescentLaw.Patrilineal);
            Expect("F02·旧版即使有配偶字段也不追认嫡", legacy.ConsortClass, 0);
            Expect("F03·旧版排行不冒充可靠出生序", legacy.BirthOrder, 0);

            // 正室以生育确立（宪法 4.3.1 / D189）：首位无出由先诞者占位，已立正室不被继娶覆盖，
            // 没有另一方时证据不足、不猜。
            Expect("F04·首位无出由先诞者占位", Chinese_Name.utils.KinshipRules.ResolveConsort(-1L, 5L), 5L);
            Expect("F04·继娶不覆盖已立正室", Chinese_Name.utils.KinshipRules.ResolveConsort(5L, 9L), 5L);
            Expect("F04·没有另一方不猜正室", Chinese_Name.utils.KinshipRules.ResolveConsort(-1L, -1L), -1L);
        }

        private static void Index_未知出生不能生成可靠排行()
        {
            var graph = new Chinese_Name.utils.KinGraph();
            graph.Set(Node(1)); graph.Set(Node(2, father: 1)); graph.Set(Node(3, father: 1, birth: 10));
            int order;
            Check("F03·缺出生证据不得用id合成可靠序", !KinIndex.For(graph).TryGetReliableBirthOrder(1, 2, out order));
        }

        private static void BirthPathFacts_死祖先与图版本()
        {
            var graph = new Chinese_Name.utils.KinGraph();
            graph.Set(Node(1)); graph.Set(Node(2));
            var ancestor = Node(10, father: 1, mother: 2, alive: false);
            ancestor.birthEvidenceVersion = 1; ancestor.fatherPrimaryPartnerAtBirth = 2; ancestor.fatherBirthOrder = 1;
            graph.Set(ancestor);
            var child = Node(20, father: 10, mother: 2);
            child.birthEvidenceVersion = 1; child.fatherPrimaryPartnerAtBirth = 2; child.fatherBirthOrder = 2;
            graph.Set(child);
            var before = KinIndex.For(graph);
            var facts = GenealogyPathFacts.Build(before.Repository, before.Repository.Prove(1, 20, DescentLaw.Patrilineal), DescentLaw.Patrilineal);
            Expect("F03·死祖先保留嫡出房秩", facts.Consorts[1], 1);
            Expect("F03·死祖先保留可靠序", facts.Orders[1], 1);
            ancestor.fatherPrimaryPartnerAtBirth = -1; graph.Set(ancestor);
            var after = KinIndex.For(graph);
            Check("F03·出生字段变化使索引失效", !object.ReferenceEquals(before, after));
            facts = GenealogyPathFacts.Build(after.Repository, after.Repository.Prove(1, 20, DescentLaw.Patrilineal), DescentLaw.Patrilineal);
            Expect("F03·祖先嫡证据缺失保持unknown", facts.Consorts[1], 0);
            ancestor.alive = true; graph.Set(ancestor);
            Expect("F03·死祖先生死变化使alive epoch失效", KinIndex.For(graph).AliveEpoch(10), after.AliveEpoch(10) + 1);
        }

        private static void Branch_先过滤再容量且穿越死者()
        {
            var graph = new Chinese_Name.utils.KinGraph();
            graph.Set(Node(1));
            for (int i = 2; i <= 10; i++) graph.Set(Node(i, father: i - 1, alive: i != 2));
            var repository = new GenealogyRepository(graph);
            var descendants = repository.LegalDescendants(1, DescentLaw.Patrilineal, -1);
            var originalClan = new HashSet<long> { 3, 5, 6, 7, 8, 9, 10 };
            var plan = ClanBranchPlanner.Build(descendants, 1, 3, id => {
                Chinese_Name.utils.KinNode node;
                return graph.TryGet(id, out node) && node.alive && originalClan.Contains(id);
            });
            Check("F07·死亡外族不占迁移名额", plan.Move.Count == 2 && plan.Move[0] == 3 && plan.Move[1] == 5);
            Expect("F07·留守仅计合格活人在族后代", plan.LeftBehind, 5);
            var unlimited = ClanBranchPlanner.Build(descendants, 1, 0, originalClan.Contains);
            Check("F07·不截深度且穿越死亡祖先", unlimited.Move.Contains(10) && unlimited.Move.Contains(3));
        }

        private static void RunApprovedLineageRegressions()
        {
            BirthPathFacts_父母双侧与上下行();
            Index_未知出生不能生成可靠排行();
            BirthPathFacts_死祖先与图版本();
            Branch_先过滤再容量且穿越死者();
            var grandson = King(120, Grandchild(1, 10, 120), 2, 1, false);
            grandson.PathConsort = new[] { 0, 1, 2 };
            grandson.PathBirthOrder = new[] { 0, 1, 1 };
            var second = King(11, Child(1, 11), 1, 2, true);
            var request = Request(1);
            request.Candidates = new[] { second, grandson };
            var selected = SuccessionKernel.SelectKing(request);
            Expect("F04·长房幼孙压嫡次子", selected.KingId, 120L);
            Expect("F04·承重孙保留真实第三档", selected.Tier, 3);

            var father = King(10, Child(1, 10), 1, 1, true);
            request.Candidates = new[] { grandson, father };
            Expect("F04·同支在世父优先", SuccessionKernel.SelectKing(request).KingId, 10L);

            var chiefs = ChiefRequestOf(1);
            var chiefGrandson = Chief(120, Grandchild(1, 10, 120), 2, 1, false);
            chiefGrandson.PathConsort = grandson.PathConsort;
            chiefGrandson.PathBirthOrder = grandson.PathBirthOrder;
            chiefs.Candidates = new[] { Chief(11, Child(1, 11), 1, 2, true), chiefGrandson };
            Expect("F04·宗祧承重孙压次子", SuccessionKernel.SelectChief(chiefs).ChiefId, 120L);

            chiefs.Candidates = new[] {
                Chief(80, Collateral(1, 1, 3, new long[] { 1, 2, 3, 4, 80 }), 1, 1, true) };
            Expect("F06·旁支低两辈不得承祧", (long)SuccessionKernel.SelectChief(chiefs).Outcome,
                (long)ChiefOutcome.Vacant);

            var near = Chief(99, Collateral(1, 2, 3, new long[] { 1, 2, 3, 4, 5, 99 }), 2, 5, false);
            var far = Chief(20, Collateral(1, 3, 4, new long[] { 1, 2, 3, 4, 5, 6, 7, 20 }), 1, 1, true);
            near.PathConsort = new[] { 0, 0, 0, 2, 2, 2 };
            near.PathBirthOrder = new[] { 0, 0, 0, 5, 5, 5 };
            far.PathConsort = new[] { 0, 0, 0, 0, 1, 1, 1, 1 };
            far.PathBirthOrder = new[] { 0, 0, 0, 0, 1, 1, 1, 1 };
            chiefs.Candidates = new[] { far, near };
            Expect("F06·宗祧第五档距离先于房秩", SuccessionKernel.SelectChief(chiefs).ChiefId, 99L);

            var a = King(30, Child(1, 30), 2, 1, true);
            var b = King(10, Child(1, 10), 2, 0, true);
            var c = King(20, Child(1, 20), 2, 2, true);
            var permutations = new[] { new[] { a, b, c }, new[] { a, c, b }, new[] { b, a, c },
                new[] { b, c, a }, new[] { c, a, b }, new[] { c, b, a } };
            foreach (var permutation in permutations)
            {
                request.Candidates = permutation;
                Expect("F05·混合unknown同胞组所有排列同选稳定id", SuccessionKernel.SelectKing(request).KingId, 10L);
            }
            // A本身也是B的祖先：B只在祖先A处缺证据，不能把缺字段归给B本人那一层。
            var parentCandidate = King(10, Child(1, 10), 1, 1, true);
            var descendant = King(20, Grandchild(1, 10, 20), 1, 1, true);
            descendant.PathConsort = new[] { 0, 0, 1 };
            descendant.PathBirthOrder = new[] { 0, 0, 1 };
            var rival = King(30, Child(1, 30), 1, 2, true);
            foreach (var permutation in new[] { new[] { descendant, rival, parentCandidate }, new[] { parentCandidate, descendant, rival }, new[] { rival, parentCandidate, descendant } })
            {
                request.Candidates = permutation;
                Expect("F05·祖先候选与后代缺字段不串索引", SuccessionKernel.SelectKing(request).KingId, 10L);
            }
        }
    }
}
