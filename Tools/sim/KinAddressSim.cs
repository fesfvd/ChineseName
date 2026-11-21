using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>带出生证据的节点：嫡庶只看出生那一刻冻结的主伴侣（1=嫡 2=庶 0=证据不足）。</summary>
        private static void SeedEvidence(KinGraph pGraph, long pId, long pFather, long pMother, int pBirth,
                                         bool pFemale, int pEvidence, long pFatherPrimary, long pMotherPrimary)
        {
            pGraph.Set(new KinNode
            {
                id = pId, father = pFather, mother = pMother, parent1 = pFather, parent2 = pMother,
                name = "P" + pId, birth = pBirth, female = pFemale,
                birthEvidenceVersion = pEvidence,
                fatherPrimaryPartnerAtBirth = pFatherPrimary,
                motherPrimaryPartnerAtBirth = pMotherPrimary
            });
        }

        /// <summary>
        /// 相对焦点的称谓（KinAddress）：上代/下代/同胞/旁支，嫡庶与同性别序次，
        /// 死者同样给称谓（世系图卡片不再只剩「卒年」），证据不足时不许前缀。
        /// 下代序次是房序（先比父的排行、同房再比年齿），嫡庶看整条链（嫡长孙 = 嫡长子的嫡子）。
        /// 谱：0 高祖 → 1 曾祖 + 2 曾祖母 → 3 祖父 + 4 祖母 → 5 父 + 6 母 → 7 本人。
        /// </summary>
        private static void RunKinAddressScenarios()
        {
            KinGraph graph = new KinGraph();
            Seed(graph, 0, -1, -1, 20, false, false, 40);          // 高祖
            Seed(graph, 1, 0, -1, 40, false, false, 80);           // 曾祖
            Seed(graph, 2, -1, -1, 42, true, false, 82);           // 曾祖母
            Seed(graph, 3, 1, 2, 60, false, false, 95);            // 祖父（已故）
            Seed(graph, 4, -1, -1, 62, true, false, 97);           // 祖母
            Seed(graph, 5, 3, 4, 80, false, false, 110);           // 父
            Seed(graph, 6, -1, -1, 82, true, true);                // 母
            Seed(graph, 7, 5, 6, 100, false, true);                // 本人（男）
            Seed(graph, 8, 5, 6, 95, false, true);                 // 长兄
            Seed(graph, 9, 5, 6, 96, true, true);                  // 长姊
            Seed(graph, 10, 5, 6, 104, false, true);               // 三弟
            Seed(graph, 11, 5, 13, 105, true, true);               // 庶二妹（同父异母）
            Seed(graph, 12, 1, 2, 65, false, true);                // 祖父的弟弟（叔祖，旁支）
            Seed(graph, 13, -1, -1, 78, true, true);               // 11 的生母
            SeedEvidence(graph, 20, 7, 70, 120, false, 1, 70, 7);  // 嫡长子
            SeedEvidence(graph, 21, 7, 71, 124, false, 1, 70, 7);  // 庶次子
            SeedEvidence(graph, 22, 7, 70, 122, true, 1, 70, 7);   // 嫡长女
            SeedEvidence(graph, 23, 7, 72, 126, true, 1, 70, 7);   // 庶次女
            SeedEvidence(graph, 24, 7, 70, 128, false, 0, 70, 7);  // 证据不足：不加嫡庶前缀
            SeedEvidence(graph, 30, 20, 73, 140, false, 1, 73, 20); // 嫡长孙
            SeedEvidence(graph, 31, 20, 73, 141, true, 1, 73, 20);  // 嫡长孙女
            SeedEvidence(graph, 32, 21, 74, 142, false, 1, 75, 21); // 庶次孙（出生时主伴侣不是生母）
            SeedEvidence(graph, 25, 7, 70, 125, false, 1, 70, 7);   // 嫡三子
            SeedEvidence(graph, 33, 21, 74, 139, true, 1, 74, 21);  // 庶房的女儿，比嫡房长女还早生
            SeedEvidence(graph, 34, 25, 75, 144, false, 1, 75, 25); // 嫡三房之子
            SeedEvidence(graph, 35, 20, 73, 145, false, 1, 73, 20); // 长房的次孙（晚于次房之孙出生）
            SeedEvidence(graph, 40, 30, 76, 150, false, 1, 76, 30); // 嫡长曾孙
            SeedEvidence(graph, 41, 35, 77, 148, false, 1, 77, 35); // 长房枝下的次曾孙（比嫡长曾孙早生）
            SeedEvidence(graph, 36, 78, 22, 146, false, 1, 22, 78); // 嫡长女之子（外孙，排在诸孙之后）
            SeedEvidence(graph, 37, 36, 79, 152, false, 1, 79, 36); // 外孙之子（外曾孙，整枝仍在外家）
            Seed(graph, 60, -1, -1, KinNode.UNKNOWN_BIRTH, false, true); // 出生年未知
            Seed(graph, 99, -1, -1, 160, false, true);             // 无关系者

            // ---- 本世与上代：到高祖（4 代）、到曾祖母（3 代）
            Check("称谓·本人", KinAddress.Of(graph, 7, 7) == LineageTerms.Self);
            Check("称谓·父/母", KinAddress.Of(graph, 5, 7) == "父" && KinAddress.Of(graph, 6, 7) == "母");
            Check("称谓·祖父/祖母", KinAddress.Of(graph, 3, 7) == "祖父" && KinAddress.Of(graph, 4, 7) == "祖母");
            Check("称谓·曾祖/曾祖母", KinAddress.Of(graph, 1, 7) == "曾祖" && KinAddress.Of(graph, 2, 7) == "曾祖母");
            Check("称谓·高祖（上 4 代）", KinAddress.Of(graph, 0, 7) == "高祖");

            // ---- 下代：同性别排行（长子=最年长的儿子）＋嫡庶前缀
            Check("称谓·嫡长子", KinAddress.Of(graph, 20, 7) == "嫡长子");
            Check("称谓·庶次子", KinAddress.Of(graph, 21, 7) == "庶次子");
            Check("称谓·嫡长女", KinAddress.Of(graph, 22, 7) == "嫡长女");
            Check("称谓·庶次女", KinAddress.Of(graph, 23, 7) == "庶次女");
            Check("称谓·证据不足不加嫡庶", KinAddress.Of(graph, 24, 7) == "四子");
            Check("称谓·嫡三子", KinAddress.Of(graph, 25, 7) == "嫡三子");

            // ---- 孙辈：房序先于年齿（长房之子排在次房之前，哪怕次房生得更早）
            Check("称谓·长孙只出长房", KinAddress.Of(graph, 30, 7) == "嫡长孙" &&
                  KinAddress.Of(graph, 35, 7) == "嫡次孙" &&
                  KinAddress.Of(graph, 32, 7) == "庶三孙" &&
                  KinAddress.Of(graph, 34, 7) == "嫡四孙");
            Check("称谓·庶房长女仍为次孙女", KinAddress.Of(graph, 31, 7) == "嫡长孙女" &&
                  KinAddress.Of(graph, 33, 7) == "庶次孙女");
            // 外亲不数嫡庶：嫡长女所出也只写「五外孙」，不带「嫡」（宪法 3.5.4）。
            Check("称谓·外孙排在诸孙之后且不标嫡庶", KinAddress.Of(graph, 36, 7) == "五外孙");
            Check("称谓·曾孙辈同按房序", KinAddress.Of(graph, 40, 7) == "嫡长曾孙" &&
                  KinAddress.Of(graph, 41, 7) == "嫡次曾孙");
            // 外家整枝都带「外」：外孙之子是外曾孙，不能混进本宗曾孙的序次里。
            string outer_great = KinAddress.Of(graph, 37, 7);
            Check("称谓·外曾孙仍在外家且不标嫡庶", outer_great.EndsWith("外曾孙") &&
                  !outer_great.StartsWith("嫡") && !outer_great.StartsWith("庶"));

            // ---- 同胞：同性别序次、把本人计入（不出现「长弟」）、庶出加庶
            Check("称谓·长兄/长姊", KinAddress.Of(graph, 8, 7) == "长兄" && KinAddress.Of(graph, 9, 7) == "长姊");
            Check("称谓·三弟（序次计入本人与兄长）", KinAddress.Of(graph, 10, 7) == "三弟");
            Check("称谓·庶二妹", KinAddress.Of(graph, 11, 7) == "庶二妹");

            // ---- 旁支：叔祖、无关系者都归旁支（D44 代价③），谱外 ID 给空串
            Check("称谓·旁支", KinAddress.Of(graph, 12, 7) == LineageTerms.Collateral &&
                  KinAddress.Of(graph, 7, 12) == LineageTerms.Collateral &&
                  KinAddress.Of(graph, 99, 7) == LineageTerms.Collateral);
            Check("称谓·谱外 ID 与空图", KinAddress.Of(graph, 7, 999) == string.Empty &&
                  KinAddress.Of(null, 7, 7) == string.Empty);

            // ---- 死者焦点：已故的祖父照样有上代/下代/同胞称谓
            Check("称谓·死者焦点上代", KinAddress.Of(graph, 1, 3) == "父" && KinAddress.Of(graph, 2, 3) == "母");
            Check("称谓·死者焦点下代", KinAddress.Of(graph, 5, 3) == "长子" &&
                  KinAddress.Of(graph, 7, 3) == "次孙" && KinAddress.Of(graph, 20, 3) == "长曾孙" &&
                  KinAddress.Of(graph, 21, 3) == "庶次曾孙");
            Check("称谓·死者焦点同胞", KinAddress.Of(graph, 12, 3) == "二弟");
            Check("称谓·死者本人", KinAddress.Of(graph, 3, 3) == LineageTerms.Self);

            // ---- 索引接口：同胞查表、焦点不在谱时 Ready=false
            KinAddressIndex index = KinAddress.Index(graph, 7);
            Check("称谓·索引同胞查表", index.Ready && index.Sibling(8) == "长兄" && index.Sibling(9) == "长姊" &&
                  index.Sibling(20) == string.Empty && index.FocusId == 7L);
            Check("称谓·索引焦点不在谱", !KinAddress.Index(graph, 999).Ready &&
                  KinAddress.Index(null, 7).Term(7) == string.Empty);

            // ---- 共享出生比较器：早者在前、未知垫底、同 ID 为 0
            Check("称谓·出生次序比较器", KinAddress.CompareBirth(graph, 8, 7) < 0 &&
                  KinAddress.CompareBirth(graph, 7, 8) > 0 &&
                  KinAddress.CompareBirth(graph, 60, 7) > 0 &&
                  KinAddress.CompareBirth(graph, 7, 7) == 0);
        }

        /// <summary>
        /// 房序与整链嫡庶：长房绝嗣时次房承「长」，但旁支的庶出不会被洗成「嫡」。
        /// 谱（相对始祖 100）：长房 110 无男嗣；次房 120（嫡）→ 庶子 130 → 嫡孙 140 → 嫡曾孙 150；
        /// 次房 120 → 嫡子 131 → 嫡孙 141 → 嫡曾孙 151。
        /// 存档实证（save2 钱幼会氏）：长房 6025 无子，次房庶子 6592 的两个嫡子被写成「嫡长玄孙」。
        /// </summary>
        private static void RunKinAddressHouseScenarios()
        {
            KinGraph graph = new KinGraph();
            Seed(graph, 100, -1, -1, 0, false, false, 200);              // 始祖
            Seed(graph, 101, 100, 80, 2, true, false, 190);              // 长房：只留女儿，男系断
            SeedEvidence(graph, 110, 100, 80, 20, false, 1, 80, 100);    // 长子（嫡，无男嗣）
            SeedEvidence(graph, 120, 100, 80, 22, false, 1, 80, 100);    // 次子（嫡）
            SeedEvidence(graph, 130, 120, 82, 45, false, 1, 81, 120);    // 次房庶子（生母非正配 81）
            SeedEvidence(graph, 131, 120, 81, 50, false, 1, 81, 120);    // 次房嫡子
            SeedEvidence(graph, 140, 130, 83, 65, false, 1, 83, 130);    // 庶房之嫡子
            SeedEvidence(graph, 141, 131, 84, 70, false, 1, 84, 131);    // 嫡房之嫡子
            SeedEvidence(graph, 150, 140, 85, 85, false, 1, 85, 140);    // 庶房之嫡孙
            SeedEvidence(graph, 151, 141, 86, 90, false, 1, 86, 141);    // 嫡房之嫡孙

            Check("称谓·长房绝嗣次房承长而嫡庶不洗白",
                  KinAddress.Of(graph, 130, 120) == "庶长子" &&
                  KinAddress.Of(graph, 131, 120) == "嫡次子");
            Check("称谓·庶房整枝仍标庶（曾孙辈）",
                  KinAddress.Of(graph, 140, 100) == "庶长曾孙" &&
                  KinAddress.Of(graph, 141, 100) == "嫡次曾孙");
            Check("称谓·庶房整枝仍标庶（玄孙辈）",
                  KinAddress.Of(graph, 150, 100) == "庶长玄孙" &&
                  KinAddress.Of(graph, 151, 100) == "嫡次玄孙");

            // 序次按谱编，不看谁还活着：长兄早卒（无嗣）仍占「长」，在世的次子不许顶成「长子」。
            KinGraph dead = new KinGraph();
            Seed(dead, 200, -1, -1, 0, false, false, 210);
            Seed(dead, 201, 200, 90, 10, false, false, 40);   // 长兄，十岁卒、无嗣
            Seed(dead, 202, 200, 90, 12, false, true);        // 次子，在世
            Check("称谓·早卒长兄仍占长序",
                  KinAddress.Of(dead, 201, 200) == "长子" &&
                  KinAddress.Of(dead, 202, 200) == "次子");
        }
    }
}
