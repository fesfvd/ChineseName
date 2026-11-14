using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    /// <summary>
    /// P2 内核推演：档位、嫡庶、房秩、幼主、一生一次、改朝阶梯、群雄逐鹿、宗祧纵向。
    /// 只测纯函数，不碰游戏对象。
    /// </summary>
    internal static partial class Program
    {
        private static void RunSuccessionKernel()
        {
            RunRebellionPlanner();
            Kernel_嫡次子压庶长子();
            Kernel_幼主压成年堂兄();
            Kernel_承重孙压次房成年孙();
            Kernel_兄弟先于侄();
            Kernel_兄弟档先兄后弟();
            Kernel_堂亲与其他宗亲();
            Kernel_女性不进男系正常档();
            Kernel_平权法度女性可继();
            Kernel_一生一次即位();
            Kernel_前任本人不入选();
            Kernel_血亲存在时不掷群雄();
            Kernel_忠诚规划接管();
            Kernel_领主按城数再按id();
            Kernel_择贤公式与平票();
            Kernel_无城主才择贤();
            Kernel_掌城者全不合格不择贤();
            Kernel_无人可立进Pending();
            Kernel_平权女领主不得改朝();
            Kernel_平权女贤才不得择贤();
            Kernel_平权男领主仍可改朝();
            Kernel_母系女领主不得改朝();
            Kernel_法统迁移();
            Kernel_宗祧不认兄终弟及();
            Kernel_宗祧下一辈同线宗亲();
            Kernel_宗祧女性只摄理();
            Kernel_宗祧直系优先于侄();
            Kernel_宗祧无摄理则空悬();
            Kernel_平权法度女性为合法宗子();
            Kernel_平权法度女性直系压旁支男();
        }

        private static void Kernel_嫡次子压庶长子()
        {
            KingdomSuccessionRequest request = Request(1L);
            KingdomCandidate eldest = King(10L, Child(1L, 10L), 2, 1, true);
            KingdomCandidate second = King(11L, Child(1L, 11L), 1, 2, true);
            request.Candidates = new List<KingdomCandidate> { eldest, second };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·嫡次子压庶长子", decision.KingId, 11L);
            Expect("内核·嫡次子档位", decision.Tier, SuccessionKernel.TierPrimaryChild);
        }

        private static void Kernel_幼主压成年堂兄()
        {
            KingdomSuccessionRequest request = Request(1L);
            KingdomCandidate child = King(10L, Child(1L, 10L), 1, 1, false);
            KingdomCandidate cousin = King(20L, Cousin(1L, 2L, 9L, 3L, 20L), 1, 1, true);
            request.Candidates = new List<KingdomCandidate> { cousin, child };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·幼主压成年堂兄", decision.KingId, 10L);
            Check("内核·幼主未被成年规则过滤", decision.Outcome == KingdomOutcome.Heir);
        }

        private static void Kernel_承重孙压次房成年孙()
        {
            KingdomSuccessionRequest request = Request(1L);
            KingdomCandidate long_house = King(12L, Grandchild(1L, 10L, 12L), 2, 1, false);
            KingdomCandidate second_house = King(13L, Grandchild(1L, 11L, 13L), 2, 1, true);
            request.Candidates = new List<KingdomCandidate> { second_house, long_house };

            // 房秩看 path[1]：长房 10 先于次房 11，长房幼孙因此压过次房成年孙。
            long_house.PathConsort = new[] { 0, 2, 2 };
            long_house.PathBirthOrder = new[] { 0, 1, 1 };
            second_house.PathConsort = new[] { 0, 2, 2 };
            second_house.PathBirthOrder = new[] { 0, 2, 1 };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·承重孙压次房成年孙", decision.KingId, 12L);
            Expect("内核·承重孙档位", decision.Tier, SuccessionKernel.TierDescendant);
        }

        private static void Kernel_兄弟先于侄()
        {
            KingdomSuccessionRequest request = Request(1L);
            KingdomCandidate brother = King(30L, Sibling(1L, 2L, 30L), 2, 1, true);
            KingdomCandidate nephew = King(31L, Nephew(1L, 2L, 30L, 31L), 2, 1, true);
            request.Candidates = new List<KingdomCandidate> { nephew, brother };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·兄弟先于侄", decision.KingId, 30L);
            Expect("内核·兄弟档位", decision.Tier, SuccessionKernel.TierSibling);
        }

        private static void Kernel_兄弟档先兄后弟()
        {
            KingdomSuccessionRequest request = Request(1L);
            KingdomCandidate younger = King(41L, Sibling(1L, 2L, 41L), 2, 2, true);
            KingdomCandidate elder = King(40L, Sibling(1L, 2L, 40L), 2, 1, true);
            request.Candidates = new List<KingdomCandidate> { younger, elder };

            Expect("内核·兄弟档先兄后弟", SuccessionKernel.SelectKing(request).KingId, 40L);
        }

        private static void Kernel_堂亲与其他宗亲()
        {
            KingdomSuccessionRequest request = Request(1L);
            KingdomCandidate cousin = King(50L, Cousin(1L, 2L, 9L, 3L, 50L), 2, 1, true);
            KingdomCandidate uncle = King(51L, Collateral(1L, 3, 1, new long[] { 1L, 2L, 9L, 4L, 51L }), 2, 1, true);
            request.Candidates = new List<KingdomCandidate> { uncle, cousin };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·堂亲压更远宗亲", decision.KingId, 50L);
            Expect("内核·堂亲档位", decision.Tier, SuccessionKernel.TierCousin);
        }

        private static void Kernel_女性不进男系正常档()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Candidates = new List<KingdomCandidate>
            {
                King(60L, Child(1L, 60L), 1, 1, true, true)
            };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·男系法度不立女", (long)decision.Outcome, (long)KingdomOutcome.Pending);
        }

        private static void Kernel_平权法度女性可继()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Gender = GenderLaw.Equal;
            request.Candidates = new List<KingdomCandidate>
            {
                King(61L, Child(1L, 61L), 2, 1, true, false),
                King(62L, Child(1L, 62L), 1, 2, true, true)
            };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·平权法度女性可继", decision.KingId, 62L);
        }

        private static void Kernel_一生一次即位()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.ReignedIds = new List<long> { 70L };
            request.Candidates = new List<KingdomCandidate>
            {
                King(70L, Child(1L, 70L), 1, 1, true),
                King(71L, Child(1L, 71L), 2, 2, true)
            };

            Expect("内核·已即位者不再入选", SuccessionKernel.SelectKing(request).KingId, 71L);
        }

        private static void Kernel_前任本人不入选()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Candidates = new List<KingdomCandidate>
            {
                King(1L, Child(1L, 1L), 1, 1, true),
                King(72L, Child(1L, 72L), 2, 2, true)
            };

            Expect("内核·前任本人不入选", SuccessionKernel.SelectKing(request).KingId, 72L);
        }

        private static void Kernel_血亲存在时不掷群雄()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Candidates = new List<KingdomCandidate> { King(80L, Child(1L, 80L), 1, 1, true) };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·血亲不掷群雄", (long)decision.Outcome, (long)KingdomOutcome.Heir);
        }

        private static void Kernel_忠诚规划接管()
        {
            var request = Request(1);
            request.RebellionCities = new[] { RCity(2, -1, true, 20) };
            request.RebellionCheckAllowed = true;
            Expect("无血亲负忠诚争立", (long)SuccessionKernel.SelectKing(request).Outcome, (long)KingdomOutcome.Schism);
            request.Candidates = new[] { King(80, Child(1, 80), 1, 1, true) };
            Expect("血亲免争立", (long)SuccessionKernel.SelectKing(request).Outcome, (long)KingdomOutcome.Heir);
            request.Candidates = null; request.RebellionCheckAllowed = false;
            request.Lords = new[] { Lord(95, 1) };
            Expect("已消费门继续领主", (long)SuccessionKernel.SelectKing(request).Outcome, (long)KingdomOutcome.LordReform);
        }

        private static void Kernel_领主按城数再按id()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Lords = new List<LordCandidate>
            {
                Lord(95L, 2), Lord(96L, 5), Lord(94L, 5)
            };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·领主先比城数", decision.KingId, 94L);
            Check("内核·领主改朝", decision.RealmChanges && decision.ConsumesReign);
            Expect("内核·改朝新太祖", decision.FounderId, 94L);
        }

        private static void Kernel_择贤公式与平票()
        {
            SageCandidate sample = Sage(100L, 10, 10, 10, 10, 30);
            Expect("内核·四维公式", SuccessionKernel.SageScore(sample), 1000L);

            KingdomSuccessionRequest request = Request(1L);
            request.Sages = new List<SageCandidate>
            {
                Sage(101L, 10, 10, 10, 10, 40),
                Sage(102L, 10, 10, 10, 10, 30),
                Sage(103L, 10, 10, 10, 10, 30)
            };

            // 同分同总和：年龄小者先，再 id 小者。
            Expect("内核·择贤平票取年少", SuccessionKernel.SelectKing(request).KingId, 102L);
        }

        private static void Kernel_无人可立进Pending()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Lords = new List<LordCandidate> { Lord(110L, 2, true) };
            request.Sages = new List<SageCandidate> { Sage(111L, 5, 5, 5, 5, 30, true) };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·无合格男性进 Pending", (long)decision.Outcome, (long)KingdomOutcome.Pending);
            Check("内核·Pending 不立君", !decision.HasKing);
        }

        // 改朝即立新朝太祖；女性可继承既有法统，但任何法度下都不得为太祖（宪法 11.21）。
        private static void Kernel_平权女领主不得改朝()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Gender = GenderLaw.Equal;
            request.Lords = new List<LordCandidate> { Lord(112L, 2, true) };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·平权女领主不改朝", (long)decision.Outcome, (long)KingdomOutcome.Pending);
            Check("内核·平权女领主不立太祖", !decision.HasKing);
        }

        private static void Kernel_平权女贤才不得择贤()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Gender = GenderLaw.Equal;
            request.Sages = new List<SageCandidate> { Sage(113L, 10, 10, 10, 10, 40, true) };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·平权女贤才不改朝", (long)decision.Outcome, (long)KingdomOutcome.Pending);
            Check("内核·平权女贤才不立太祖", !decision.HasKing);
        }

        private static void Kernel_平权男领主仍可改朝()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Gender = GenderLaw.Equal;
            request.Lords = new List<LordCandidate> { Lord(114L, 2) };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·平权男领主仍改朝", (long)decision.Outcome, (long)KingdomOutcome.LordReform);
            Expect("内核·平权男领主为太祖", decision.FounderId, 114L);
        }

        private static void Kernel_母系女领主不得改朝()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Gender = GenderLaw.FemaleOnly;
            request.Lords = new List<LordCandidate> { Lord(115L, 2, true) };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·母系女领主不改朝", (long)decision.Outcome, (long)KingdomOutcome.Pending);
            Check("内核·母系女领主不立太祖", !decision.HasKing);
        }

        private static void Kernel_无城主才择贤()
        {
            KingdomSuccessionRequest request = Request(1L);
            request.Lords = new List<LordCandidate>();
            request.Sages = new List<SageCandidate> { Sage(132L, 10, 10, 10, 10, 40) };

            Expect("内核·无城主才择贤", (long)SuccessionKernel.SelectKing(request).Outcome,
                (long)KingdomOutcome.SageReform);
        }

        private static void Kernel_掌城者全不合格不择贤()
        {
            LordCandidate reigned = Lord(130L, 2);
            reigned.Reigned = true;

            KingdomSuccessionRequest request = Request(1L);
            request.Lords = new List<LordCandidate> { reigned };
            request.Sages = new List<SageCandidate> { Sage(131L, 10, 10, 10, 10, 40) };

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            Expect("内核·有城主不择贤", (long)decision.Outcome, (long)KingdomOutcome.Pending);
            Check("内核·有城主不择贤不立君", !decision.HasKing);
            // 诊断证据：Pending 必须写清各池人数与「已即位」人数，否则日志无法核对「确实没人」。
            Check("内核·空位结论带池子证据", decision.Detail.Contains("城主 1") &&
                decision.Detail.Contains("已即位 1") && decision.Detail.Contains("贤者未及评估"));
            // 不合格原因必须分项：只看「已即位」会把「女城主不得改朝」这条真正的死路藏起来。
            LordCandidate lady = Lord(132L, 1);
            lady.Female = true;
            LordCandidate child = Lord(133L, 1);
            child.Adult = false;
            request.Lords = new List<LordCandidate> { reigned, lady, child };
            string pools = SuccessionKernel.SelectKing(request).Detail;
            Check("内核·空位证据分列女与幼", pools.Contains("城主 3") && pools.Contains("女 1") &&
                pools.Contains("幼 1") && pools.Contains("已即位 1"));
        }

        private static void Kernel_法统迁移()
        {
            KingdomDecision heir = KingdomDecision.Of(KingdomOutcome.Heir, "HEIR");
            heir.KingId = 120L;

            Expect("内核·无朝首君即太祖",
                SuccessionKernel.TransitionPolity(PolityState.None, heir).DynastyFounderId, 120L);
            Expect("内核·继位不改太祖",
                SuccessionKernel.TransitionPolity(PolityState.Dynastic(5L), heir).DynastyFounderId, 5L);

            KingdomDecision reform = KingdomDecision.Of(KingdomOutcome.LordReform, "LORD_REFORM");
            reform.KingId = 121L;
            Expect("内核·改朝换太祖",
                SuccessionKernel.TransitionPolity(PolityState.Dynastic(5L), reform).DynastyFounderId, 121L);
        }

        private static void Kernel_宗祧不认兄终弟及()
        {
            ChiefRequest request = ChiefRequestOf(1L);
            request.Candidates = new List<ChiefCandidate>
            {
                Chief(130L, Sibling(1L, 2L, 130L), 2, 1, true),
                Chief(131L, Nephew(1L, 2L, 130L, 131L), 2, 1, true)
            };

            ChiefDecision decision = SuccessionKernel.SelectChief(request);
            Expect("内核·宗祧不认兄终弟及", decision.ChiefId, 131L);
            Expect("内核·宗祧侄档", decision.Tier, SuccessionKernel.ChiefTierNephew);
        }

        private static void Kernel_宗祧下一辈同线宗亲()
        {
            // 堂兄弟之子（Up2/Down3）也是「下一辈同线宗亲」，旧内核只认 Up1，
            // 会把整族判成无宗子、年年摄理（2026-11-07 实机反馈）。
            ChiefRequest request = ChiefRequestOf(1L);
            request.Candidates = new List<ChiefCandidate>
            {
                Chief(170L, Collateral(1L, 2, 3, new[] { 1L, 10L, 20L, 30L, 170L }), 2, 1, true)
            };

            ChiefDecision decision = SuccessionKernel.SelectChief(request);
            Expect("内核·堂侄可承宗祧", decision.ChiefId, 170L);
            Expect("内核·堂侄档位", decision.Tier,
                SuccessionKernel.ChiefTierNextGeneration);
        }

        private static void Kernel_宗祧女性只摄理()
        {
            ChiefRequest request = ChiefRequestOf(1L);
            request.Candidates = new List<ChiefCandidate>
            {
                Chief(140L, Child(1L, 140L), 1, 1, true, true)
            };
            request.ActingCandidates = new List<long> { 141L };

            ChiefDecision decision = SuccessionKernel.SelectChief(request);
            Expect("内核·女性不为宗子", (long)decision.Outcome, (long)ChiefOutcome.Acting);
            Expect("内核·摄理人选", decision.ActingId, 141L);
        }

        private static void Kernel_平权法度女性为合法宗子()
        {
            // 精灵平权（Equal）：女性直系是合法宗子，不再记摄理。D81 起实现如此，
            // 但此前只有王位的平权用例，宗祧侧无回归保护（v1.12 补）。
            ChiefRequest request = ChiefRequestOf(1L);
            request.Gender = GenderLaw.Equal;
            request.Descent = DescentLaw.Bilateral;
            request.Candidates = new List<ChiefCandidate>
            {
                Chief(180L, Child(1L, 180L), 1, 1, true, true)
            };
            request.ActingCandidates = new List<long> { 181L };

            ChiefDecision decision = SuccessionKernel.SelectChief(request);
            Expect("内核·平权法度女性为合法宗子", (long)decision.Outcome, (long)ChiefOutcome.Chief);
            Expect("内核·平权女性宗子人选", decision.ChiefId, 180L);
        }

        private static void Kernel_平权法度女性直系压旁支男()
        {
            // 平权只改资格，不改档位：女性嫡子（1 档）仍先于男侄（4 档）。
            ChiefRequest request = ChiefRequestOf(1L);
            request.Gender = GenderLaw.Equal;
            request.Descent = DescentLaw.Bilateral;
            request.Candidates = new List<ChiefCandidate>
            {
                Chief(182L, Child(1L, 182L), 1, 1, true, true),
                Chief(183L, Nephew(1L, 2L, 130L, 183L), 2, 1, true, false)
            };

            ChiefDecision decision = SuccessionKernel.SelectChief(request);
            Expect("内核·平权女性直系压旁支男", decision.ChiefId, 182L);
            Expect("内核·平权女性宗子档位", decision.Tier, SuccessionKernel.ChiefTierPrimaryChild);
        }

        private static void Kernel_宗祧直系优先于侄()
        {
            ChiefRequest request = ChiefRequestOf(1L);
            request.Candidates = new List<ChiefCandidate>
            {
                Chief(150L, Grandchild(1L, 10L, 150L), 2, 1, true),
                Chief(151L, Nephew(1L, 2L, 130L, 151L), 2, 1, true)
            };

            Expect("内核·宗祧直系优先于侄", SuccessionKernel.SelectChief(request).ChiefId, 150L);
        }

        private static void Kernel_宗祧无摄理则空悬()
        {
            ChiefRequest request = ChiefRequestOf(1L);
            request.Candidates = new List<ChiefCandidate>
            {
                Chief(160L, Sibling(1L, 2L, 160L), 2, 1, true)
            };

            Expect("内核·宗祧无摄理空悬", (long)SuccessionKernel.SelectChief(request).Outcome,
                (long)ChiefOutcome.Vacant);
        }

        // ── 构造器 ──────────────────────────────────────────────────

        private static KingdomSuccessionRequest Request(long pPreviousId)
        {
            KingdomSuccessionRequest request = new KingdomSuccessionRequest();
            request.PreviousId = pPreviousId;
            request.Gender = GenderLaw.MaleOnly;
            request.Descent = DescentLaw.Patrilineal;
            request.Polity = PolityState.None;
            request.Candidates = new List<KingdomCandidate>();
            request.Lords = new List<LordCandidate>();
            request.Sages = new List<SageCandidate>();
            request.ReignedIds = new List<long>();
            return request;
        }

        private static ChiefRequest ChiefRequestOf(long pPreviousId)
        {
            ChiefRequest request = new ChiefRequest();
            request.PreviousId = pPreviousId;
            request.Gender = GenderLaw.MaleOnly;
            request.Descent = DescentLaw.Patrilineal;
            request.Candidates = new List<ChiefCandidate>();
            request.ActingCandidates = new List<long>();
            return request;
        }

        private static KingdomCandidate King(long pId, GenealogyProof pProof, int pConsort,
            int pBirth, bool pAdult, bool pFemale = false)
        {
            KingdomCandidate candidate = new KingdomCandidate();
            candidate.Id = pId;
            candidate.Proof = pProof;
            candidate.ConsortClass = pConsort;
            candidate.BirthOrder = pBirth;
            candidate.Adult = pAdult;
            candidate.Alive = true;
            candidate.Eligible = true;
            candidate.InKingdom = true;
            candidate.Female = pFemale;
            candidate.PathConsort = new int[pProof.Path.Length];
            candidate.PathBirthOrder = new int[pProof.Path.Length];
            if (pProof.Path.Length > 1)
            {
                candidate.PathConsort[pProof.Path.Length - 1] = pConsort;
                candidate.PathBirthOrder[pProof.Path.Length - 1] = pBirth;
            }

            return candidate;
        }

        private static ChiefCandidate Chief(long pId, GenealogyProof pProof, int pConsort,
            int pBirth, bool pAdult, bool pFemale = false)
        {
            ChiefCandidate candidate = new ChiefCandidate();
            candidate.Id = pId;
            candidate.Proof = pProof;
            candidate.ConsortClass = pConsort;
            candidate.BirthOrder = pBirth;
            candidate.Adult = pAdult;
            candidate.Alive = true;
            candidate.InClan = true;
            candidate.Female = pFemale;
            candidate.PathConsort = new int[pProof.Path.Length];
            candidate.PathBirthOrder = new int[pProof.Path.Length];
            if (pProof.Path.Length > 1)
            {
                candidate.PathConsort[pProof.Path.Length - 1] = pConsort;
                candidate.PathBirthOrder[pProof.Path.Length - 1] = pBirth;
            }

            return candidate;
        }

        private static LordCandidate Lord(long pId, int pCities, bool pFemale = false)
        {
            LordCandidate lord = new LordCandidate();
            lord.Id = pId;
            lord.CityId = pId;
            lord.Warriors = pCities;
            lord.Adult = true;
            lord.Alive = true;
            lord.Female = pFemale;
            return lord;
        }

        private static SageCandidate Sage(long pId, int pWar, int pStew, int pDip, int pInt,
            int pAge, bool pFemale = false)
        {
            SageCandidate sage = new SageCandidate();
            sage.Id = pId;
            sage.Warfare = pWar;
            sage.Stewardship = pStew;
            sage.Diplomacy = pDip;
            sage.Intelligence = pInt;
            sage.Age = pAge;
            sage.Adult = true;
            sage.Alive = true;
            sage.InKingdom = true;
            sage.Female = pFemale;
            return sage;
        }

        private static GenealogyProof Child(long pRoot, long pChild)
        {
            return new GenealogyProof(RelationKind.Direct, pRoot, pRoot, 0, 1,
                new[] { pRoot, pChild }, -1L);
        }

        private static GenealogyProof Grandchild(long pRoot, long pChild, long pGrandchild)
        {
            return new GenealogyProof(RelationKind.Direct, pRoot, pRoot, 0, 2,
                new[] { pRoot, pChild, pGrandchild }, -1L);
        }

        private static GenealogyProof Sibling(long pRoot, long pParent, long pSibling)
        {
            return new GenealogyProof(RelationKind.Collateral, pRoot, pParent, 1, 1,
                new[] { pRoot, pParent, pSibling }, -1L);
        }

        private static GenealogyProof Nephew(long pRoot, long pParent, long pSibling, long pNephew)
        {
            return new GenealogyProof(RelationKind.Collateral, pRoot, pParent, 1, 2,
                new[] { pRoot, pParent, pSibling, pNephew }, -1L);
        }

        private static GenealogyProof Cousin(long pRoot, long pParent, long pGrandparent,
            long pUncle, long pCousin)
        {
            return new GenealogyProof(RelationKind.Collateral, pRoot, pGrandparent, 2, 2,
                new[] { pRoot, pParent, pGrandparent, pUncle, pCousin }, -1L);
        }

        private static GenealogyProof Collateral(long pRoot, int pUp, int pDown, long[] pPath)
        {
            return new GenealogyProof(RelationKind.Collateral, pRoot,
                pPath[Math.Min(pUp, pPath.Length - 1)], pUp, pDown, pPath, -1L);
        }
    }
}
