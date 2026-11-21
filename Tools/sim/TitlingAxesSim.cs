using Chinese_Name.debug;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 谥法两轴（`docs/design/TITLING_TWO_AXIS.md`）：A 治绩定谥等、B 失德定能否落恶字、
        /// C 作为度只判弱主。这里锁的是**判据本身**，不是选字——P2 才把它接进 ReignScore。
        /// </summary>
        private static void RunTitlingAxesScenarios()
        {
            // ── A：治绩只算事功与治下后果 ──────────────────────────────
            TitlingAxes.Facts open = new TitlingAxes.Facts
            {
                known = true, years = 61,
                realm = 0.8f, people = 0.3f, war = 0.5f, tenure = 1f,
                legitimacy = 0.8f, benevolence = 0.5f, unrest = 1f, paranoid = true
            };
            Check("治绩·开国君主扣完内乱仍有 72.5（实际 " + TitlingAxes.Merit(open) + "）",
                Near(TitlingAxes.Merit(open), 72.5f));

            TitlingAxes.Facts killed = open;
            killed.personalKills = 500;
            Check("治绩·亲杀不进治绩（" + TitlingAxes.Merit(killed) + "）",
                Near(TitlingAxes.Merit(killed), TitlingAxes.Merit(open)));

            TitlingAxes.Facts unknown = new TitlingAxes.Facts();
            Check("治绩·无可考返回 0 而不是 50", TitlingAxes.Merit(unknown) == 0f);
            Check("判定·无可考走 RouteNone", TitlingAxes.Judge(unknown).route == TitlingAxes.RouteNone);

            // ── B：失德只认行为，特质要叠加 ────────────────────────────
            TitlingAxes.Facts cruelAlone = new TitlingAxes.Facts
            {
                known = true, years = 20, evil = true, personalKills = 40
            };
            Check("失德·凶虐加亲杀到 1.5 仍是 1 档（" + TitlingAxes.Vice(cruelAlone) + "）",
                Near(TitlingAxes.Vice(cruelAlone), 1.5f));
            Check("失德·1 档不给恶字（" + TitlingAxes.RouteName(TitlingAxes.Judge(cruelAlone).route) + "）",
                TitlingAxes.Judge(cruelAlone).route != TitlingAxes.RouteDark);

            TitlingAxes.Facts mereKills = new TitlingAxes.Facts
            {
                known = true, years = 20, personalKills = 400
            };
            Check("失德·亲杀本身为 0（" + TitlingAxes.Vice(mereKills) + "）",
                TitlingAxes.Vice(mereKills) == 0f);

            TitlingAxes.Facts traitor = new TitlingAxes.Facts
            {
                known = true, years = 20, evil = true, personalKills = 40,
                brokenAlliances = 1
            };
            Check("失德·凶虐叠背盟到 2 档（" + TitlingAxes.Vice(traitor) + "）",
                TitlingAxes.ViceTier(TitlingAxes.Vice(traitor)) == 2);

            TitlingAxes.Facts capped = new TitlingAxes.Facts
            {
                known = true, years = 30, destructiveRites = 6, ascensions = 3, greedy = true, lustful = true
            };
            Check("失德·单项封顶后总档只到 3（" + TitlingAxes.Vice(capped) + "）",
                TitlingAxes.ViceTier(TitlingAxes.Vice(capped)) == 3);
            Check("失德·疯狂也算一项",
                TitlingAxes.Vice(new TitlingAxes.Facts { known = true, madness = true }) == 1f);

            TitlingAxes.Facts suspicious = new TitlingAxes.Facts { known = true, paranoid = true, unrest = 0.2f };
            Check("失德·猜忌未致乱不算", TitlingAxes.Vice(suspicious) == 0f);
            TitlingAxes.Facts paranoid = new TitlingAxes.Facts { known = true, paranoid = true, unrest = 1f };
            Check("失德·猜忌致乱满值 2 档", TitlingAxes.Vice(paranoid) == 2f && TitlingAxes.ViceTier(2f) == 2);

            // ── R1 / R2：恶字只给无功者；功上档而不带过才走美字 ──────────
            TitlingAxes.Verdict great = TitlingAxes.Judge(open);
            Check("R2·功 86.5 仍算高功业，但任内重乱降档走中谥（" + TitlingAxes.RouteName(great.route) + "）",
                great.route == TitlingAxes.RouteMiddle);
            Check("R2·降一档后的档位是中（grade " + great.grade + "）", great.grade == TitlingAxes.GradeMiddle);
            Check("R2·同一份证据确实够 2 档（tier " + great.viceTier + "）", great.viceTier == 2);

            TitlingAxes.Facts clean = open;
            clean.unrest = 0f;
            clean.paranoid = false;
            Check("R2·功到上档且任内无过才走美字（" + TitlingAxes.RouteName(TitlingAxes.Judge(clean).route) + "）",
                TitlingAxes.Judge(clean).route == TitlingAxes.RoutePraise);

            TitlingAxes.Facts failed = new TitlingAxes.Facts
            {
                known = true, years = 61, tenure = 0.2f, paranoid = true, unrest = 1f
            };
            Check("R1·无功而失德 2 档落恶字（功 " + TitlingAxes.Gong(failed) + "）",
                TitlingAxes.Judge(failed).route == TitlingAxes.RouteDark);

            // 功档线是 66（上）/ 30（下）；过 0/1 不降、2 降一档、3 降两档。
            TitlingAxes.Facts borderline = new TitlingAxes.Facts { known = true, years = 61, tenure = 4f };
            Check("R2·功课恰好 66 算上档（功 " + TitlingAxes.Gong(borderline) + "）",
                Near(TitlingAxes.Gong(borderline), 66f) &&
                TitlingAxes.Judge(borderline).grade == TitlingAxes.GradeUpper);
            TitlingAxes.Facts justBelow = borderline;
            justBelow.tenure = 3.9f;
            Check("R6·功课 65.6 落到中档（功 " + TitlingAxes.Gong(justBelow) + "）",
                TitlingAxes.Judge(justBelow).grade == TitlingAxes.GradeMiddle);

            TitlingAxes.Facts lightFault = clean;
            lightFault.unrest = 0.35f;
            Check("两轴·过一档不降功档（grade " + TitlingAxes.Judge(lightFault).grade + "）",
                TitlingAxes.Judge(lightFault).grade == TitlingAxes.GradeUpper);
            TitlingAxes.Facts heavyFault = clean;
            heavyFault.unrest = 0.8f;
            Check("两轴·过二档降一档（grade " + TitlingAxes.Judge(heavyFault).grade + "）",
                TitlingAxes.Judge(heavyFault).grade == TitlingAxes.GradeMiddle);
            TitlingAxes.Facts fatalFault = clean;
            fatalFault.unrest = 0.8f;
            fatalFault.loss = 0.6f;
            Check("两轴·过三档降到下档（grade " + TitlingAxes.Judge(fatalFault).grade + "）",
                TitlingAxes.Judge(fatalFault).grade == TitlingAxes.GradeLower);

            // ── R4：弱主只判「无为且无成」 ──────────────────────────────
            TitlingAxes.Facts idle = new TitlingAxes.Facts
            {
                known = true, years = 40, tenure = 1f, peace = 0.5f, people = 0.05f
            };
            Check("R4·四十年无作为判弱主（" + TitlingAxes.RouteName(TitlingAxes.Judge(idle).route) + "）",
                TitlingAxes.Judge(idle).route == TitlingAxes.RouteWeak);

            TitlingAxes.Facts growing = idle;
            growing.people = 0.2f;
            Check("R4·人口实质增长即算守成（" + TitlingAxes.RouteName(TitlingAxes.Judge(growing).route) + "）",
                TitlingAxes.Judge(growing).route != TitlingAxes.RouteWeak);

            TitlingAxes.Facts builder = idle;
            builder.buildCount = 1;
            Check("R4·有营建就不算弱主", TitlingAxes.Judge(builder).route != TitlingAxes.RouteWeak);

            TitlingAxes.Facts shortReign = idle;
            shortReign.years = 10;
            Check("R4·在位不足十五年不算弱主", TitlingAxes.Judge(shortReign).route != TitlingAxes.RouteWeak);

            TitlingAxes.Facts troubled = idle;
            troubled.unrest = 0.4f;
            Check("R4·内乱过线不算弱主", TitlingAxes.Judge(troubled).route != TitlingAxes.RouteWeak);

            // ── R5：遭难优先，但暴君不装可怜 ────────────────────────────
            TitlingAxes.Facts childKing = new TitlingAxes.Facts
            {
                known = true, years = 3, minor = true, child = true,
                destructiveRites = 2, ascensions = 2
            };
            Check("R5·幼主无条件走幼主路线", TitlingAxes.Judge(childKing).route == TitlingAxes.RouteMinor);

            TitlingAxes.Facts fallen = new TitlingAxes.Facts
            {
                known = true, years = 20, countryEnded = true, deceitful = true
            };
            Check("R5·终国而失德 1 档走遭难（tier " + TitlingAxes.Judge(fallen).viceTier + "）",
                TitlingAxes.Judge(fallen).route == TitlingAxes.RouteMourning);

            TitlingAxes.Facts tyrantFell = failed;
            tyrantFell.countryEnded = true;
            Check("R5·终国的暴君仍落恶字", TitlingAxes.Judge(tyrantFell).route == TitlingAxes.RouteDark);

            // ── C：作为度是次数，不是比重 ──────────────────────────────
            Check("作为·亲征算半项（" + TitlingAxes.Agency(mereKills) + "）",
                Near(TitlingAxes.Agency(mereKills), 0.5f));
            TitlingAxes.Facts busy = new TitlingAxes.Facts { warCount = 1, buildCount = 2 };
            Check("作为·有战事有营建即满（" + TitlingAxes.Agency(busy) + "）",
                Near(TitlingAxes.Agency(busy), 2f));

            // ── P2：B 拆条（实机样本 2026-11-14）──────────────────────
            TitlingAxes.Facts hoarder = new TitlingAxes.Facts
            {
                known = true, years = 40, greedy = true, personalLoot = 868
            };
            Check("失德·贪财叠加聚敛到 2 档（" + TitlingAxes.Vice(hoarder) + "）",
                Near(TitlingAxes.Vice(hoarder), 2f));

            TitlingAxes.Facts lecher = new TitlingAxes.Facts
            {
                known = true, years = 15, lustful = true, people = -0.3f
            };
            Check("失德·好内致耗是两条罪状（" + TitlingAxes.Vice(lecher) + "）",
                Near(TitlingAxes.Vice(lecher), 2f) && TitlingAxes.ViceTier(2f) == 2);

            TitlingAxes.Facts brawler = new TitlingAxes.Facts
            {
                known = true, years = 20, evil = true, personalKills = 10
            };
            Check("失德·凶虐亲杀十人只算凶虐（" + TitlingAxes.Vice(brawler) + "）",
                Near(TitlingAxes.Vice(brawler), 1f));

            // ── R5 第三段：收编旧「战败户口大跌」兜底 ──────────────────
            TitlingAxes.Facts collapsed = new TitlingAxes.Facts
            {
                known = true, years = 18, people = -0.4f, war = -0.6f
            };
            Check("R5·户口大跌且战败走遭难（" + TitlingAxes.RouteName(TitlingAxes.Judge(collapsed).route) + "）",
                TitlingAxes.Judge(collapsed).route == TitlingAxes.RouteMourning);

            TitlingAxes.Facts ruinedTyrant = collapsed;
            ruinedTyrant.paranoid = true;
            ruinedTyrant.unrest = 1f;
            Check("R5·同一场崩溃的暴君仍落恶字", TitlingAxes.Judge(ruinedTyrant).route == TitlingAxes.RouteDark);

            // ── 恶字表：一张表、一个入口，字与证据都要对得上 ───────────
            CheckDark("戾·双凶虐且亲杀三十",
                new TitlingAxes.Facts { known = true, evil = true, psychopath = true, personalKills = 30 }, "戾");
            CheckDark("厉·凶虐而无亲杀", new TitlingAxes.Facts { known = true, evil = true, personalKills = 5 }, "厉");
            CheckDark("厉·篡弑", new TitlingAxes.Facts { known = true, ascensions = 1 }, "厉");
            CheckDark("丑·贪财且聚敛", new TitlingAxes.Facts { known = true, greedy = true, personalLoot = 600 }, "丑");
            CheckDark("抗·三次毁庙满档", new TitlingAxes.Facts { known = true, destructiveRites = 3 }, "抗");
            CheckDark("幽·猜忌致乱", new TitlingAxes.Facts { known = true, paranoid = true, unrest = 1f }, "幽");
            CheckDark("携·背盟两次", new TitlingAxes.Facts { known = true, deceitful = true, brokenAlliances = 2 }, "携");
            CheckDark("缪·背盟一次", new TitlingAxes.Facts { known = true, deceitful = true, brokenAlliances = 1 }, "缪");
            CheckDark("炀·好内致耗", new TitlingAxes.Facts { known = true, lustful = true, people = -0.3f }, "炀");
            CheckDark("荒·凶虐且失地", new TitlingAxes.Facts { known = true, evil = true, unrest = 0.5f, realm = -0.4f }, "荒");
            CheckDark("灵·狂悖而未失地", new TitlingAxes.Facts { known = true, madness = true, unrest = 0.5f }, "灵");
            CheckDark("躁·刚愎屡败", new TitlingAxes.Facts { known = true, hotheaded = true, warLost = 2 }, "躁");
            CheckDark("丁·愚暗屡败", new TitlingAxes.Facts { known = true, stupid = true, warLost = 2 }, "丁");
            CheckDark("夸·虚志失地", new TitlingAxes.Facts { known = true, ambitious = true, warLost = 2, realm = -0.4f }, "夸");
            CheckDark("易·刚愎改俗", new TitlingAxes.Facts { known = true, hotheaded = true, cultureChanges = 3 }, "易");

            TitlingAxes.Facts bothYin = new TitlingAxes.Facts
            {
                known = true, paranoid = true, unrest = 1f, lustful = true, people = -0.3f
            };
            CheckDark("同分取表序·猜忌压过好内", bothYin, "幽");
        }

        private static void CheckDark(string pLabel, TitlingAxes.Facts pFacts, string pExpected)
        {
            TitlingAxes.Verdict verdict = TitlingAxes.Judge(pFacts);
            string reason = string.Empty;
            string word = TitlingAxes.DarkWord(pFacts, verdict, out reason);
            Check("恶字·" + pLabel + " → " + word + "（" + reason + "）",
                word == pExpected && reason.Length > 0);
        }

        private static bool Near(float pLeft, float pRight)
        {
            return System.Math.Abs(pLeft - pRight) < 0.01f;
        }
    }
}
