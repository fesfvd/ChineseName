// 旧排序 API 已标 [Obsolete]（宗法宪法 D26 接管）。这里保留它们只为守住历史用例，
// 不在生产路径上；关掉 0618 以免整树编译把提示当 warning 卡住 verify-build。
#pragma warning disable 0618
using System;
using System.Collections.Generic;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.ui;
using Chinese_Name.utils;

namespace SuccessionSim
{
    /// <summary>
    /// 继承规则推演。直接链接模组的 LineageRuleCore，跑固定用例 + 随机模糊测试。
    /// 只验证"规则选出谁"，不验证游戏里的触发时机。
    /// </summary>
    internal static partial class Program
    {
        private static int _passed;
        private static int _failed;
        private static bool _verbose;
        private static bool _bench;

        private static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
            }
            catch
            {
                // 某些终端不支持切换编码，忽略即可
            }

            _verbose = args.Length > 0 && (args[0] == "--verbose" || args[0] == "-v");
            _bench = Array.IndexOf(args, "--bench") >= 0;
            if (Array.IndexOf(args, "--lineage-regressions") >= 0)
            {
                RunApprovedLineageRegressions();
                Console.WriteLine($"规则修复回归：通过 {_passed}，失败 {_failed}");
                return _failed == 0 ? 0 : 1;
            }

            Console.WriteLine("== 宗法继承规则推演 ==");
            Console.WriteLine($"ADULT_FIRST = {LineageRules.ADULT_FIRST}");
            Console.WriteLine();

            Scenario_嫡长子优先于年长庶子();
            Scenario_无嫡则庶长子();
            Scenario_无子则兄终弟及();
            Scenario_子未成年且有成年弟();
            Scenario_全族皆幼则立幼();
            Scenario_无子无弟则立侄();
            Scenario_母系镜像选长女();
            Scenario_平等模式选最年长子女();
            Scenario_绝嗣立女();
            Scenario_发妻未知时退化为长子();
            Scenario_空池返回无候选();
            Scenario_前任已不在池中仍按血缘找子();
            Scenario_成年堂亲优先于幼子();
            Scenario_子女档内成人优先();
            Scenario_幼孙压成年叔伯();
            Scenario_断谱不冒充直系();
            Scenario_精灵女王子女继承();
            Scenario_精灵女王兄弟不越子女();
            Scenario_同档同龄继承稳定();
            Scenario_种族决定性别方向();
            Scenario_族属归属();
            Scenario_立族判定();
            Scenario_绝嗣立后();
            Scenario_五服别族();
            Scenario_宗祧();

            RunPatriarchalTypes();
            RunPatriarchalConstitution();
            RunClanSweep();
            RunAdoptionCore();
            RunGenealogyRepository();
            RunKinIndex();
            RunMarriageRule();
            RunChiefVacancy();
            RunCultureLaw();
            RunKingdomVacancy();
            RunVacancyPartition();
            RunSuccessionKernel();
            RunApprovedLineageRegressions();
            RunSuccessionBoundary();
            RunLineageCulturePolicy();
            RunMagistrateCore();
            RunPedigreeTier();
            RunFertilityRule();
            RunGenderModePreset();
            RunBirthSex();
            RunPolityStateMachine();
            RunDynasticAnchor();
            RunLineageExtinctionSearch();
            RunBranchNaming();
            RunClanTreeModel();
            RunClanTreeRadial();
            RunScrollThumbScenarios();
            RunUiTextFitScenarios();
            RunPanZoomScenarios();

            RunKinshipScenarios();
            RunClanLineageGraphScenarios();
            RunClanChiefGenerationScenarios();
            RunClanLineageScopeScenarios();
            RunClanLineageCollapseScenarios();
            RunLineageTextScenarios();
            RunLineageTermsScenarios();
            RunLineageRelationScenarios();
            RunBranchFilterScenarios();
            RunLaneAllocatorScenarios();
            RunSiblingSetScenarios();
            RunChronicleTextScenarios();
            RunKinRelationsScenarios();
            RunKinAddressScenarios();
            RunKinAddressHouseScenarios();
            RunReignStatsScenarios();
            RunTitlingAxesScenarios();
            RunClanLineageScenarios();

            RunFuzz(300, 40);

            if (_bench) RunKernelBench();

            Console.WriteLine();
            Console.WriteLine($"结果：通过 {_passed}，失败 {_failed}");
            return _failed == 0 ? 0 : 1;
        }

        // ── 固定用例 ────────────────────────────────────────────────

        private static void Scenario_嫡长子优先于年长庶子()
        {
            // 前任 1，发妻 2。嫡子 10（30 岁）、庶长子 11（40 岁）
            List<HeirCandidate> pool = new List<HeirCandidate>
            {
                Male(10, 1, 2, 2, 30f),
                Male(11, 1, 3, 2, 40f)
            };

            Expect("嫡长子优先于年长庶子", Pick(pool, 1, 100, 2, 1, HeirGenderMode.Male), 10);
        }

        private static void Scenario_无嫡则庶长子()
        {
            // 前任没有发妻记录（旧存档），两个庶子取年长
            List<HeirCandidate> pool = new List<HeirCandidate>
            {
                Male(11, 1, 3, 2, 40f),
                Male(12, 1, 4, 2, 20f)
            };

            Expect("无嫡则庶长子", Pick(pool, 1, 100, -1, 1, HeirGenderMode.Male), 11);
        }

        private static void Scenario_无子则兄终弟及()
        {
            // 无子；同父兄弟 20（50 岁）、21（45 岁）
            List<HeirCandidate> pool = new List<HeirCandidate>
            {
                Male(20, 100, 101, 2, 50f),
                Male(21, 100, 101, 2, 45f)
            };

            Expect("无子则兄终弟及", Pick(pool, 1, 100, 2, 2, HeirGenderMode.Male), 20);
        }

        private static void Scenario_子未成年且有成年弟()
        {
            // 无子女时，成年同辈仍优先于未成年同辈
            List<HeirCandidate> pool = new List<HeirCandidate>
            {
                Male(10, 100, 101, 2, 5f, adult: false),
                Male(20, 100, 101, 2, 40f)
            };

            Expect("同辈档内成年弟优先", Pick(pool, 1, 100, 2, 1, HeirGenderMode.Male), 20);
        }

        private static void Scenario_全族皆幼则立幼()
        {
            // 全族无成人：嫡子 10（5 岁）优先于同父弟 20（3 岁）
            List<HeirCandidate> pool = new List<HeirCandidate>
            {
                Male(10, 1, 2, 2, 5f, adult: false),
                Male(20, 100, 101, 2, 3f, adult: false)
            };

            Expect("全族皆幼则立幼", Pick(pool, 1, 100, 2, 1, HeirGenderMode.Male), 10);
        }

        private static void Scenario_无子无弟则立侄()
        {
            // 兄弟 30 被过滤掉（例如在别的王国），其子 31 可选
            HeirCandidate uncle = Male(30, 100, 101, 2, 50f);
            HeirCandidate nephew = Male(31, 30, 301, 3, 25f);

            List<HeirCandidate> pool = new List<HeirCandidate> { nephew };
            List<HeirCandidate> clan = new List<HeirCandidate> { uncle, nephew };

            long picked = LineageRuleCore.PickId(pool, clan, 1, 100, 2, 2, HeirGenderMode.Male, LineageRules.ADULT_FIRST);
            Expect("无子无弟则立侄", picked, 31);
        }

        private static void Scenario_母系镜像选长女()
        {
            // 母系：senior=母
            HeirCandidate daughter = Female(40, 1, 200, 2, 25f);
            HeirCandidate son = Male(41, 200, 1, 2, 30f); // 父 200，母 1

            List<HeirCandidate> pool = new List<HeirCandidate> { daughter, son };
            Expect("母系镜像选长女", Pick(pool, 1, 200, 2, 1, HeirGenderMode.Female), 40);
        }

        private static void Scenario_平等模式选最年长子女()
        {
            // 精灵平权：嫡出长女（40 岁）优先于嫡出次子（30 岁）
            HeirCandidate daughter = Female(90, 1, 2, 2, 40f);
            HeirCandidate son = Male(91, 1, 2, 2, 30f);

            List<HeirCandidate> pool = new List<HeirCandidate> { son, daughter };
            Expect("平等模式选最年长子女", Pick(pool, 1, 100, 2, 1, HeirGenderMode.Equal), 90);
        }

        private static void Scenario_同档同龄继承稳定()
        {
            HeirCandidate first = Male(82, 1, 2, 2, 30f);
            HeirCandidate second = Male(81, 1, 3, 2, 30f);
            List<HeirCandidate> forward = new List<HeirCandidate> { first, second };
            List<HeirCandidate> reversed = new List<HeirCandidate> { second, first };

            Expect("同龄子嗣按 ID 稳定选择", Pick(forward, 1, 100, -1, 1, HeirGenderMode.Male), 81);
            Expect("反转候选顺序仍选择同一继承人", Pick(reversed, 1, 100, -1, 1, HeirGenderMode.Male), 81);

            List<LineageRuleCore.FallbackCandidate> fallbackForward = new List<LineageRuleCore.FallbackCandidate>
            {
                Fallback(92, 1, 30f, false),
                Fallback(91, 1, 30f, false)
            };
            List<LineageRuleCore.FallbackCandidate> fallbackReversed = new List<LineageRuleCore.FallbackCandidate>
            {
                fallbackForward[1], fallbackForward[0]
            };
            Expect("同档同龄按 ID 稳定", PickFallback(fallbackForward, HeirGenderMode.Male), 91);
            Expect("同档同龄反转顺序仍稳定", PickFallback(fallbackReversed, HeirGenderMode.Male), 91);
        }

        private static void Scenario_种族决定性别方向()
        {
            Check("精灵平权", LineageRules.ResolveGenderMode("elf") == HeirGenderMode.Equal);
            Check("人类父系", LineageRules.ResolveGenderMode("human") == HeirGenderMode.Male);
            Check("矮人父系", LineageRules.ResolveGenderMode("dwarf") == HeirGenderMode.Male);
            Check("兽人父系", LineageRules.ResolveGenderMode("orc") == HeirGenderMode.Male);
            // v1.28：母系法度废止，狐狸等种族一律父系，不再有「文化母系」这一档。
            Check("狐狸父系（母系已废止）", LineageRules.ResolveGenderMode("civ_fox") == HeirGenderMode.Male);
            Check("种族缺失不退化平权", LineageRules.ResolveGenderMode(null) == HeirGenderMode.Male);
        }

        private static void Scenario_族属归属()
        {
            // 返回 true 表示随母族

            // 父系是硬单系：女王的孩子仍归夫族
            Check("人类女王之子仍随父族",
                !LineageRuleCore.PickLineParent(true, true, 2, 3, HeirGenderMode.Male));
            Check("父系文化母亲无族仍随父",
                !LineageRuleCore.PickLineParent(true, false, 0, 3, HeirGenderMode.Male));

            // 母系随母
            Check("母系文化随母",
                LineageRuleCore.PickLineParent(true, true, 0, 0, HeirGenderMode.Female));

            // 精灵平权：按法理层级
            Check("精灵女王之子入母族",
                LineageRuleCore.PickLineParent(true, true, 2, 3, HeirGenderMode.Equal));
            Check("精灵国王之子随父族",
                !LineageRuleCore.PickLineParent(true, true, 3, 2, HeirGenderMode.Equal));
            Check("精灵女王无族则退回父族",
                !LineageRuleCore.PickLineParent(true, false, 1, 3, HeirGenderMode.Equal));
            Check("精灵双平民随父",
                !LineageRuleCore.PickLineParent(true, true, 0, 0, HeirGenderMode.Equal));
            Check("精灵父无族则随母",
                LineageRuleCore.PickLineParent(false, true, 0, 0, HeirGenderMode.Equal));
            Check("精灵女宗子之子入母族",
                LineageRuleCore.PickLineParent(false, true, 0, 1, HeirGenderMode.Equal));
        }

        private static void Scenario_立族判定()
        {
            LineageRuleCore.ClanFoundAction none = LineageRuleCore.ClanFoundAction.None;
            LineageRuleCore.ClanFoundAction join = LineageRuleCore.ClanFoundAction.JoinOrigin;
            LineageRuleCore.ClanFoundAction branch = LineageRuleCore.ClanFoundAction.JoinBranch;
            LineageRuleCore.ClanFoundAction found = LineageRuleCore.ClanFoundAction.FoundNew;

            Check("未成年不立族",
                LineageRuleCore.DecideClanFounding(false, false, false, true, true, true, false, false) == none);
            Check("已有族不重复立族",
                LineageRuleCore.DecideClanFounding(true, true, false, true, true, true, false, false) == none);
            Check("曾被逐出不自动归宗",
                LineageRuleCore.DecideClanFounding(true, false, true, true, true, true, false, false) == none);
            Check("无本宗不立族",
                LineageRuleCore.DecideClanFounding(true, false, false, true, false, false, false, false) == none);

            Check("本宗有位则归宗",
                LineageRuleCore.DecideClanFounding(true, false, false, true, true, false, false, false) == join);
            Check("本宗满但别支有位则入别支",
                LineageRuleCore.DecideClanFounding(true, false, false, true, true, true, true, false) == branch);
            Check("本宗满且无别支则立族",
                LineageRuleCore.DecideClanFounding(true, false, false, true, true, true, false, false) == found);
            Check("本宗与别支皆满则立族",
                LineageRuleCore.DecideClanFounding(true, false, false, true, true, true, true, true) == found);

            Check("父系下的女性不立族",
                LineageRuleCore.DecideClanFounding(true, false, false, false, true, true, false, false) == none);
        }

        private static void Scenario_五服别族()
        {
            const int threshold = 5;

            // 世次换算（Q1 的实锤）：谱系证明的 DownDepth 是 0 基，宪法 8.5.1 的世次是 1 基。
            // 以前把 DownDepth 直接当世次传，等于要求「满六世」，这才是零分宗的一半原因。
            Check("世次：始祖本人 = 第一世", LineageRuleCore.GenerationRank(0) == 1);
            Check("世次：谱系深度 4 段 = 第五世", LineageRuleCore.GenerationRank(4) == 5);
            Check("世次：负数按 0 处理", LineageRuleCore.GenerationRank(-1) == 0);
            Check("五服：谱系深度 4 段（第五世）即可分出",
                LineageRuleCore.ShouldSplitBranch(true, true, true, false,
                    LineageRuleCore.GenerationRank(4), threshold));
            Check("五服：谱系深度 3 段（第四世）不分",
                !LineageRuleCore.ShouldSplitBranch(true, true, true, false,
                    LineageRuleCore.GenerationRank(3), threshold));

            Check("五服：距始祖四世不分",
                !LineageRuleCore.ShouldSplitBranch(true, true, true, false, 4, threshold));
            Check("五服：距始祖五世分出",
                LineageRuleCore.ShouldSplitBranch(true, true, true, false, 5, threshold));
            Check("五服：距始祖六世分出",
                LineageRuleCore.ShouldSplitBranch(true, true, true, false, 6, threshold));
            Check("五服：宗子直系不迁",
                !LineageRuleCore.ShouldSplitBranch(true, true, true, true, 9, threshold));
            Check("五服：未成年不分",
                !LineageRuleCore.ShouldSplitBranch(true, false, true, false, 9, threshold));
            Check("五服：无族不分",
                !LineageRuleCore.ShouldSplitBranch(true, true, false, false, 9, threshold));
            Check("五服：开关关闭",
                !LineageRuleCore.ShouldSplitBranch(false, true, true, false, 9, threshold));
        }

        private static void Scenario_绝嗣立后()
        {
            // 亲疏档位优先于年龄与属性
            Expect("女系后代优先于城主",
                PickFallback(new List<LineageRuleCore.FallbackCandidate>
                {
                    Fallback(71, 3, 50f, false),
                    Fallback(70, 1, 20f, false)
                }, HeirGenderMode.Male), 70);

            Expect("女系孙辈优先于城主",
                PickFallback(new List<LineageRuleCore.FallbackCandidate>
                {
                    Fallback(71, 3, 50f, false),
                    Fallback(78, 2, 10f, false)
                }, HeirGenderMode.Male), 78);

            // 同档按长幼
            Expect("同档年长优先",
                PickFallback(new List<LineageRuleCore.FallbackCandidate>
                {
                    Fallback(73, 1, 25f, false),
                    Fallback(72, 1, 40f, false)
                }, HeirGenderMode.Male), 72);

            // 父系同档男优先于年长女性；母系镜像
            List<LineageRuleCore.FallbackCandidate> mixed = new List<LineageRuleCore.FallbackCandidate>
            {
                Fallback(74, 3, 60f, true),
                Fallback(75, 3, 30f, false)
            };
            Expect("父系同档男优先", PickFallback(mixed, HeirGenderMode.Male), 75);
            Expect("母系同档女优先", PickFallback(mixed, HeirGenderMode.Female), 74);

            // 成人优先压过亲疏：城主成人，女系后代是幼童
            Expect("幼年血亲优先于成年城主",
                PickFallback(new List<LineageRuleCore.FallbackCandidate>
                {
                    Fallback(76, 1, 8f, false, false),
                    Fallback(77, 3, 50f, false)
                }, HeirGenderMode.Male), 76);

            // 成人优先只在同一 tier 内比较
            Expect("同档成人压幼年",
                PickFallback(new List<LineageRuleCore.FallbackCandidate>
                {
                    Fallback(76, 1, 8f, false, false),
                    Fallback(79, 1, 5f, false, true)
                }, HeirGenderMode.Male), 79);

            Expect("全族皆幼时立幼",
                PickFallback(new List<LineageRuleCore.FallbackCandidate>
                {
                    Fallback(76, 1, 8f, false, false)
                }, HeirGenderMode.Male), 76);

            Expect("无候选返回 -1",
                PickFallback(new List<LineageRuleCore.FallbackCandidate>(), HeirGenderMode.Male), -1);
        }

        private static void Scenario_绝嗣立女()
        {
            // 男系文化，族内无男，只有两个女性
            HeirCandidate a = Female(50, 1, 2, 2, 20f);
            HeirCandidate b = Female(51, 1, 2, 2, 18f);

            List<HeirCandidate> pool = new List<HeirCandidate> { b, a };
            Expect("绝嗣立女", Pick(pool, 1, 100, 2, 1, HeirGenderMode.Male), 50);
        }

        private static void Scenario_发妻未知时退化为长子()
        {
            // 旧存档没有发妻记录，两个儿子按年龄
            List<HeirCandidate> pool = new List<HeirCandidate>
            {
                Male(60, 1, 2, 2, 22f),
                Male(61, 1, 3, 2, 35f)
            };

            Expect("发妻未知时退化为长子", Pick(pool, 1, 100, -1, 1, HeirGenderMode.Male), 61);
        }

        private static void Scenario_空池返回无候选()
        {
            Expect("空池返回无候选", Pick(new List<HeirCandidate>(), 1, 100, 2, 1, HeirGenderMode.Male), -1);
        }

        private static void Scenario_前任已不在池中仍按血缘找子()
        {
            // 前任 1 的 Actor 可能已被销毁，但子 70 仍带着 father=1
            List<HeirCandidate> pool = new List<HeirCandidate> { Male(70, 1, 2, 2, 18f) };
            Expect("前任不在池中仍按血缘找子", Pick(pool, 1, 100, 2, 1, HeirGenderMode.Male), 70);
        }

        private static void Scenario_成年堂亲优先于幼子()
        {
            // 有符合继承方向的亲生子女时，成年堂亲不能越过幼子
            List<HeirCandidate> pool = new List<HeirCandidate>
            {
                Male(80, 1, 2, 2, 6f, adult: false),
                Male(81, 300, 301, 2, 30f)
            };

            Expect("幼子优先于成年堂亲", Pick(pool, 1, 100, 2, 1, HeirGenderMode.Male), 80);
        }

        private static void Scenario_子女档内成人优先()
        {
            List<HeirCandidate> children = new List<HeirCandidate>
            {
                Male(83, 1, 2, 2, 6f, adult: false),
                Male(84, 1, 3, 2, 20f)
            };
            Expect("同一子女档内成年子优先", Pick(children, 1, 100, -1, 1, HeirGenderMode.Male), 84);

            List<HeirCandidate> noChildren = new List<HeirCandidate>
            {
                Male(87, 100, 101, 2, 6f, adult: false),
                Male(88, 300, 301, 2, 30f)
            };
            Expect("无子时幼弟优先于成年远亲", Pick(noChildren, 1, 100, 2, 1, HeirGenderMode.Male), 87);

            List<HeirCandidate> matrilineal = new List<HeirCandidate>
            {
                Female(89, 1, 200, 2, 6f, adult: false),
                Male(90, 300, 301, 2, 30f)
            };
            Expect("母系幼女优先于成年远亲", Pick(matrilineal, 1, 200, -1, 1, HeirGenderMode.Female), 89);

            List<HeirCandidate> equal = new List<HeirCandidate>
            {
                Female(93, 1, 2, 2, 6f, adult: false),
                Male(94, 300, 301, 2, 30f)
            };
            Expect("平权幼年子女优先于成年远亲", Pick(equal, 1, 100, -1, 1, HeirGenderMode.Equal), 93);
        }

        private static void Scenario_幼孙压成年叔伯()
        {
            // 前任 1 的儿子 2 已死，孙子 3（8 岁）承重；叔伯 20（45 岁）是兄弟档
            HeirCandidate deadFather = Male(2, 1, 100, 3, 40f);
            HeirCandidate grandson = Male(3, 2, 200, 4, 8f, adult: false);
            HeirCandidate uncle = Male(20, 100, 101, 2, 45f);

            List<HeirCandidate> pool = new List<HeirCandidate> { grandson, uncle };
            List<HeirCandidate> clan = new List<HeirCandidate> { deadFather, grandson, uncle };
            long picked = LineageRuleCore.PickId(pool, clan, 1, 100, 2, 2, HeirGenderMode.Male,
                LineageRules.ADULT_FIRST);

            Expect("幼孙压成年叔伯", picked, 3);
        }

        private static void Scenario_断谱不冒充直系()
        {
            // 父节点缺失（旧档、已销毁）时不能猜成直系；孙辈让位给同父叔伯
            HeirCandidate grandson = Male(3, 2, 200, 4, 8f, adult: false);
            HeirCandidate uncle = Male(20, 100, 101, 2, 45f);

            List<HeirCandidate> pool = new List<HeirCandidate> { grandson, uncle };
            List<HeirCandidate> clan = new List<HeirCandidate> { grandson, uncle };
            long picked = LineageRuleCore.PickId(pool, clan, 1, 100, 2, 2, HeirGenderMode.Male,
                LineageRules.ADULT_FIRST);

            Expect("断谱不冒充直系", picked, 20);
        }

        private static void Scenario_精灵女王子女继承()
        {
            // 精灵平权：女王 1，配偶 2；子女的父是 2、母是 1，仍须认作女王子女
            HeirCandidate daughter = Female(40, 2, 1, 2, 30f);
            HeirCandidate son = Male(41, 2, 1, 2, 20f);

            List<HeirCandidate> pool = new List<HeirCandidate> { son, daughter };
            Expect("精灵女王子女继承", Pick(pool, 1, 100, 2, 1, HeirGenderMode.Equal), 40);
        }

        private static void Scenario_精灵女王兄弟不越子女()
        {
            // 女王有幼女时，女王的兄弟不能越过她
            HeirCandidate daughter = Female(40, 2, 1, 2, 8f, adult: false);
            HeirCandidate brother = Male(20, 100, 101, 2, 45f);

            List<HeirCandidate> pool = new List<HeirCandidate> { daughter, brother };
            Expect("精灵女王兄弟不越子女", Pick(pool, 1, 100, 2, 1, HeirGenderMode.Equal), 40);
        }

        // ── 模糊测试 ────────────────────────────────────────────────

        private static void RunFuzz(int pTrials, int pPoolSize)
        {
            Random random = new Random(20261103);
            int cases = 0;

            for (int trial = 0; trial < pTrials; trial++)
            {
                List<HeirCandidate> pool = new List<HeirCandidate>();
                for (int i = 0; i < pPoolSize; i++)
                {
                    long id = 1000 + i;
                    long father = random.Next(0, 4) == 0 ? -1 : random.Next(0, 6);
                    long mother = random.Next(0, 6);
                    int generation = 2 + random.Next(0, 3);
                    float age = random.Next(0, 60);
                    bool female = random.Next(0, 2) == 0;
                    bool adult = age >= 18f;

                    pool.Add(new HeirCandidate
                    {
                        id = id,
                        seniorParent = father,
                        otherParent = mother,
                        generation = generation,
                        age = age,
                        female = female,
                        adult = adult
                    });
                }

                long prev = 1000 + random.Next(0, pPoolSize);
                long prevFather = random.Next(0, 6);
                long prevPartner = random.Next(0, 3) == 0 ? -1 : random.Next(0, 6);
                int prevGen = 2 + random.Next(0, 3);
                HeirGenderMode mode = (HeirGenderMode)random.Next(0, 3);

                long first = LineageRuleCore.PickId(pool, pool, prev, prevFather, prevPartner, prevGen, mode, LineageRules.ADULT_FIRST);
                long second = LineageRuleCore.PickId(pool, pool, prev, prevFather, prevPartner, prevGen, mode, LineageRules.ADULT_FIRST);

                cases++;

                if (first != second)
                {
                    Fail($"模糊#{trial}: 两次结果不一致 {first} / {second}");
                    continue;
                }

                if (first == prev)
                {
                    Fail($"模糊#{trial}: 选中了前任 {prev}");
                    continue;
                }

                if (first >= 0 && !Contains(pool, first))
                {
                    Fail($"模糊#{trial}: 选中了池外成员 {first}");
                    continue;
                }

                if (first < 0 && pool.Count > 0)
                {
                    Fail($"模糊#{trial}: 池非空却返回无候选");
                    continue;
                }

                if (LineageRules.ADULT_FIRST && first >= 0 && HasEligibleChild(pool, prev, mode) &&
                    !HasAdultChild(pool, prev, mode) && !IsChildOf(pool, first, prev, mode))
                {
                    Fail($"模糊#{trial}: 有可继承的未成年子女却选了其他亲属 {first}");
                    continue;
                }

                if (first >= 0) _passed++;
            }

            if (_verbose) Console.WriteLine($"  模糊测试 {cases} 例完成");
            else Console.WriteLine($"模糊测试 {cases} 例完成");
        }

        // ── 工具 ────────────────────────────────────────────────────

        private static long Pick(List<HeirCandidate> pPool, long pPrevId, long pPrevParent, long pPrevPartner,
                                 int pPrevGeneration, HeirGenderMode pMode)
        {
            return LineageRuleCore.PickId(pPool, pPool, pPrevId, pPrevParent, pPrevPartner,
                pPrevGeneration, pMode, LineageRules.ADULT_FIRST);
        }

        private static LineageRuleCore.FallbackCandidate Fallback(long pId, int pTier, float pAge,
                                                                 bool pFemale, bool pAdult = true)
        {
            return new LineageRuleCore.FallbackCandidate
            {
                id = pId,
                tier = pTier,
                age = pAge,
                female = pFemale,
                adult = pAdult
            };
        }

        private static long PickFallback(List<LineageRuleCore.FallbackCandidate> pPool, HeirGenderMode pMode)
        {
            return LineageRuleCore.PickFallbackId(pPool, pMode, LineageRules.ADULT_FIRST);
        }

        private static HeirCandidate Male(long pId, long pFather, long pMother, int pGeneration, float pAge, bool adult = true)
        {
            return new HeirCandidate
            {
                id = pId,
                seniorParent = pFather,
                otherParent = pMother,
                generation = pGeneration,
                age = pAge,
                female = false,
                adult = adult
            };
        }

        private static HeirCandidate Female(long pId, long pSeniorParent, long pOtherParent, int pGeneration, float pAge, bool adult = true)
        {
            return new HeirCandidate
            {
                id = pId,
                seniorParent = pSeniorParent,
                otherParent = pOtherParent,
                generation = pGeneration,
                age = pAge,
                female = true,
                adult = adult
            };
        }

        private static bool Contains(List<HeirCandidate> pPool, long pId)
        {
            foreach (HeirCandidate candidate in pPool)
            {
                if (candidate.id == pId) return true;
            }

            return false;
        }

        private static bool HasEligibleChild(List<HeirCandidate> pPool, long pParent, HeirGenderMode pMode)
        {
            foreach (HeirCandidate candidate in pPool)
            {
                if (!IsChildOf(candidate, pParent, pMode)) continue;
                if (pMode == HeirGenderMode.Male && candidate.female) continue;
                if (pMode == HeirGenderMode.Female && !candidate.female) continue;
                return true;
            }

            return false;
        }

        private static bool HasAdultChild(List<HeirCandidate> pPool, long pParent, HeirGenderMode pMode)
        {
            foreach (HeirCandidate candidate in pPool)
            {
                if (!candidate.adult || !IsChildOf(candidate, pParent, pMode)) continue;
                if (pMode == HeirGenderMode.Male && candidate.female) continue;
                if (pMode == HeirGenderMode.Female && !candidate.female) continue;
                return true;
            }

            return false;
        }

        private static bool IsChildOf(HeirCandidate pCandidate, long pParent, HeirGenderMode pMode)
        {
            if (pCandidate.seniorParent == pParent) return true;
            return pMode == HeirGenderMode.Equal && pCandidate.otherParent == pParent;
        }

        private static bool IsChildOf(List<HeirCandidate> pPool, long pId, long pParent, HeirGenderMode pMode)
        {
            foreach (HeirCandidate candidate in pPool)
            {
                if (candidate.id == pId) return IsChildOf(candidate, pParent, pMode);
            }

            return false;
        }

        private static bool IsAdult(List<HeirCandidate> pPool, long pId)
        {
            foreach (HeirCandidate candidate in pPool)
            {
                if (candidate.id == pId) return candidate.adult;
            }

            return false;
        }

        private static void Expect(string pName, long pActual, long pExpected)
        {
            if (pActual == pExpected)
            {
                _passed++;
                if (_verbose) Console.WriteLine($"  ok   {pName} → {pActual}");
                return;
            }

            Fail($"{pName}: 期望 {pExpected}，实际 {pActual}");
        }

        private static void Check(string pName, bool pCondition)
        {
            if (pCondition)
            {
                _passed++;
                if (_verbose) Console.WriteLine($"  ok   {pName}");
                return;
            }

            Fail(pName + ": 断言不成立");
        }

        private static void Fail(string pMessage)
        {
            _failed++;
            Console.WriteLine($"  FAIL {pMessage}");
        }
    }
}