using System;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 本纪的文本体例：年份、卷次、卷首统计、君主行、谥法注。
        /// 这些字会原样进玩家的卷轴，数字写法错一个字整卷都读不顺，所以全部写死断言。
        /// </summary>
        private static void RunChronicleTextScenarios()
        {
            Check("本纪·数字个位", ChronicleText.Number(7) == "七");
            Check("本纪·数字十", ChronicleText.Number(10) == "十");
            Check("本纪·数字十七", ChronicleText.Number(17) == "十七");
            Check("本纪·数字二十", ChronicleText.Number(20) == "二十");
            Check("本纪·数字九十九", ChronicleText.Number(99) == "九十九");
            Check("本纪·数字一百零五", ChronicleText.Number(105) == "一百零五");
            Check("本纪·数字一百一十", ChronicleText.Number(110) == "一百一十");
            Check("本纪·数字越界空着", ChronicleText.Number(-1) == "？" && ChronicleText.Number(1000) == "？");

            Check("本纪·即位当年称元年", ChronicleText.YearLabel(364, 364) == "元年");
            Check("本纪·次年为二年", ChronicleText.YearLabel(365, 364) == "二年");
            Check("本纪·在位末年换算", ChronicleText.YearLabel(411, 364) == "四十八年");
            Check("本纪·早于即位年也回落元年", ChronicleText.YearLabel(300, 364) == "元年");

            Check("本纪·年号纪年", ChronicleText.EraYear("绍初", 7, 1) == "绍初七年");
            Check("本纪·无年号只写年数", ChronicleText.EraYear(null, 7, 1) == "七年");
            Check("本纪·年号加元年", ChronicleText.EraYear("绍初", 1, 1) == "绍初元年");
            Check("本纪·年号纪年早于即位回落元年", ChronicleText.EraYear("绍初", 0, 1) == "绍初元年");

            Check("本纪·先君关系带亲等", ChronicleText.RelationText("次子", "直系", true, false) == "次子·直系");
            Check("本纪·先君关系缺关系", ChronicleText.RelationText(null, "直系", true, false) == "直系");
            Check("本纪·先君关系缺亲等", ChronicleText.RelationText("次子", null, true, false) == "次子");
            Check("本纪·首任写开国", ChronicleText.RelationText("首任", "—", true, true) == "开国");
            Check("本纪·补录写未记录", ChronicleText.RelationText("", "", false, false) == "未记录");
            Check("本纪·旧档排行归一", ChronicleText.RelationText("第 2 子", "直系", true, false) == "次子·直系");

            Check("本纪·世次用世代", ChronicleText.Volume(1) == "一世" && ChronicleText.Volume(8) == "八世");
            Check("本纪·无世次入附卷", ChronicleText.Volume(0) == "附卷" && ChronicleText.Volume(-2) == "附卷");
            Check("本纪·卷次按任递增", ChronicleText.Chapter(1) == "卷之一" &&
                                        ChronicleText.Chapter(12) == "卷之十二");
            Check("本纪·卷次三位数用阿拉伯", ChronicleText.Chapter(100) == "卷之100" &&
                                              ChronicleText.ChapterNumber(100) == "100");
            Check("本纪·卷次非法归零", ChronicleText.Chapter(0) == "—" &&
                                       ChronicleText.ChapterNumber(-1) == "—");

            string stats = ChronicleText.Stats("延祐", "长孙", 8, 8, 191, 17, 520);
            Check("本纪·卷首统计齐备", stats == "国 延祐　氏 长孙　世 八　主 八　年 一百九十一　城 十七　民 五百二十");
            Check("本纪·卷首缺项用破折号", ChronicleText.Stats(null, null, 0, 0, 0, -1, -1) == "国 未名　氏 —　世 —　主 —　年 —　城 —　民 —");

            Check("本纪·单朝统计保持旧格式",
                ChronicleText.DynastyStats(1, 1, "延祐", "长孙", 8, 8, 191, 17, 520)
                == ChronicleText.Stats("延祐", "长孙", 8, 8, 191, 17, 520));
            Check("本纪·多朝统计标第几朝与本朝年",
                ChronicleText.DynastyStats(2, 3, "玄晶", "玄晶", 2, 3, 12, 4, 400)
                == "第二朝　国 玄晶　氏 玄晶　世 二　主 三　本朝 十二 年　城 四　民 四百");
            Check("本纪·全史统计",
                ChronicleText.AllStats(3, 20, 300) == "历 三 朝　主 二十　年 三百");

            string reign = ChronicleText.Reign("太祖武王", "承光", 1, 24, 24, false);
            Check("本纪·君主行含名号年号与在位", reign == "太祖武王　承光　一年至二十四年　在位二十四年");
            Check("本纪·在位中不写结束年", ChronicleText.Reign("中宗光王", "光复", 131, 0, 0, true) == "中宗光王　光复　一百三十一年起在位");
            Check("本纪·无名号写佚名", ChronicleText.Reign(null, null, 5, 9, 5, false) == "佚名　五年至九年　在位五年");

            Check("本纪·编年行年栏在前", ChronicleText.Event("三年", "伐西羌，克二城。") == "三年　伐西羌，克二城。");
            Check("本纪·谥法注", ChronicleText.Posthumous("克定祸乱曰武") == "谥法：克定祸乱曰武");
            Check("本纪·无谥法理由不占行", ChronicleText.Posthumous(null) == string.Empty);

            Check("本纪·权领入附卷", ChronicleText.Annex(true, true));
            Check("本纪·无记录入附卷", ChronicleText.Annex(false, false));
            Check("本纪·正系不入附卷", !ChronicleText.Annex(false, true));

            RunSuccessionNarrativeScenarios();
            RunDeathSentenceScenarios();
            RunExileScenarios();
        }

        /// <summary>Q47：死亡句的用字、事实附加与定式。</summary>
        private static void RunDeathSentenceScenarios()
        {
            // 世界事件/本纪事件用第三人称称谓：国号 + 谥号 + 王，不用庙号。
            Check("称谓·有谥号用国号王号", ChronicleText.WorldTitle("周武王", "周", "周") == "周武王");
            // 帝号称国号，不称国名（§一 1.0/1.1、§七.4）：史书「宋太祖」用国号，不用「宋帝国」。
            Check("称谓·帝号原样用国号不换国名", ChronicleText.WorldTitle("商武王", "商帝国", "商") == "商武王");
            Check("称谓·Regnal 缺失时退国号王", ChronicleText.WorldTitle(string.Empty, "商帝国", "商") == "商王");
            // 兜底两路也必须剥通名：传进来的常是国名（「商帝国」「秦国」「东瓯国」）。
            Check("称谓·无国号退商帝国剥通名", ChronicleText.WorldTitle(string.Empty, "商帝国", string.Empty) == "商王");
            Check("称谓·无国号退秦国剥通名", ChronicleText.WorldTitle(string.Empty, string.Empty, "秦国") == "秦王");
            Check("称谓·无国号退东瓯国剥通名", ChronicleText.WorldTitle(string.Empty, "东瓯国", string.Empty) == "东瓯王");
            Check("称谓·两轮剥通名", ChronicleText.WorldTitle(string.Empty, "琉璃甸国", string.Empty) == "琉璃甸王");
            Check("称谓·帝国剥成单字国号", ChronicleText.WorldTitle(string.Empty, "元帝国", string.Empty) == "元王");
            Check("称谓·多字国号不截断", ChronicleText.WorldTitle(string.Empty, "吐谷浑", string.Empty) == "吐谷浑王");
            Check("称谓·无谥号退国号王", ChronicleText.WorldTitle(string.Empty, "周", "周") == "周王");
            Check("称谓·帝号不出现国名通名",
                !ChronicleText.WorldTitle(string.Empty, "商帝国", string.Empty).Contains("帝国"));
            Check("称谓·全缺返回空", ChronicleText.WorldTitle(null, null, null) == string.Empty);

            string natural = ChronicleText.DeathSentence("太祖楚武王", "寂言",
                DeathFact.Of(ChronicleText.DeathCauseNatural), "洛邑", 59, 0);
            Check("死亡·自然死用崩", natural.Contains("崩"));
            Check("死亡·带死亡城", natural.Contains("洛邑"));
            Check("死亡·享年写汉字", natural.Contains("五十九"));
            Check("死亡·称谓按调用方传入原样拼入", natural.Contains("太祖楚武王"));
            Check("死亡·称谓带姓名", natural.Contains("寂言"));
            Check("死亡·句号收尾", natural.EndsWith("。", StringComparison.Ordinal));

            string other = ChronicleText.DeathSentence("太祖楚武王", "寂言",
                DeathFact.Of(ChronicleText.DeathCauseNatural), "洛邑", 59, 1);
            Check("死亡·不同种子保持同一死法定式", natural == other);
            Check("死亡·换种子仍保留全部事实", other.Contains("洛邑") && other.Contains("五十九") &&
                  other.Contains("太祖楚武王"));

            // 自然死在都城之外：都城有据才写「行在」，不许把外城当王城。
            string away = ChronicleText.DeathSentence("太祖楚武王", "寂言",
                new DeathFact { cause = ChronicleText.DeathCauseNatural, away = true }, "洛邑", 59, 0);
            Check("死亡·外城写行在", away.Contains("行在洛邑"));

            string killed = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCauseSlain), string.Empty, 20, 0);
            Check("死亡·被弑写遇弑见弑", killed.Contains("遇弑") || killed.Contains("见弑"));
            Check("死亡·被弑不写崩", !killed.Contains("崩"));

            // D108：史书写政权不写凶手。他杀一律「为某国兵（姓名）所杀/所弑」。
            string raided = ChronicleText.DeathSentence("太宗文王", "甲",
                new DeathFact
                {
                    cause = ChronicleText.DeathCauseRaid, force = "魏", killer = "张三"
                }, "陈仓", 41, 0);
            Check("死亡·兵害写敌国兵", raided.Contains("魏兵"));
            Check("死亡·兵害可带姓名", raided.Contains("张三"));
            Check("死亡·兵害写所害", raided.Contains("所害") || raided.Contains("所杀"));
            Check("死亡·兵害不写崩", !raided.Contains("崩"));

            string battle = ChronicleText.DeathSentence("太宗文王", "甲",
                new DeathFact
                {
                    cause = ChronicleText.DeathCauseBattle, force = "魏", war = "邯郸"
                }, "邯郸", 41, 0);
            Check("死亡·战殁写战名", battle.Contains("殁于「邯郸」之役") && !battle.Contains("「邯郸之役」"));
            Check("死亡·战殁不写遇弑", !battle.Contains("弑"));

            string battleBare = ChronicleText.DeathSentence("太宗文王", "甲",
                new DeathFact { cause = ChronicleText.DeathCauseBattle, war = "邓巴顿共和国伐卡" },
                string.Empty, 41, 0);
            Check("死亡·裸战名只在引号外补之役", battleBare.Contains("殁于「邓巴顿共和国伐卡」之役"));

            string battleNoWar = ChronicleText.DeathSentence("太宗文王", "甲",
                new DeathFact { cause = ChronicleText.DeathCauseBattle }, string.Empty, 41, 0);
            Check("死亡·无战名不硬凑", battleNoWar.Contains("殁于") && !battleNoWar.Contains("之役"));

            string slain = ChronicleText.DeathSentence("太宗文王", "甲",
                new DeathFact
                {
                    cause = ChronicleText.DeathCauseSlain, force = "秦", killer = "赵五"
                }, string.Empty, 41, 0);
            Check("死亡·被弑写本国兵与姓名", slain.Contains("秦兵赵五所弑"));

            string beast = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCauseBeast), string.Empty, 41, 0);
            Check("死亡·兽害不写人名", beast.Contains("猛兽") || beast.Contains("野兽"));

            string plague = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCausePlague), "洛邑", 41, 0);
            Check("死亡·疫写疫", plague.Contains("疫"));

            string illness = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCauseIllness, "Tumor"), "洛邑", 41, 0);
            Check("死亡·病殁写寝疾", illness.Contains("寝疾"));
            Check("死亡·病殁仍写崩于城", illness.Contains("崩于洛邑"));

            string starved = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCauseViolent, "Starvation"), "洛邑", 41, 0);
            Check("死亡·横死饥馑", starved.Contains("饥馑"));

            string poisoned = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCauseViolent, "Poison"), "洛邑", 41, 0);
            Check("死亡·横死中毒", poisoned.Contains("中毒"));

            string drowned = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCauseViolent, "Drowning"), "洛邑", 41, 0);
            Check("死亡·横死溺水", drowned.Contains("溺于水"));

            string burned = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCauseViolent, "Fire"), "洛邑", 41, 0);
            Check("死亡·横死焚火", burned.Contains("焚于火"));

            string divine = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCauseViolent, "Divine"), "洛邑", 41, 0);
            Check("死亡·横死天罚", divine.Contains("为天所罚"));

            string gravity = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCauseViolent, "Gravity"), "洛邑", 41, 0);
            Check("死亡·横死坠亡", gravity.Contains("坠而崩"));

            string violentUnknown = ChronicleText.DeathSentence("太宗文王", "甲",
                DeathFact.Of(ChronicleText.DeathCauseViolent), "洛邑", 41, 0);
            Check("死亡·横死缺细节退暴崩", violentUnknown.Contains("暴崩"));

            Check("死亡·病殁短词", ChronicleText.DeathCauseWord(ChronicleText.DeathCauseIllness) == "病殁");
            Check("死亡·横死短词", ChronicleText.DeathCauseWord(ChronicleText.DeathCauseViolent) == "横死");

            string unknown = ChronicleText.DeathSentence(string.Empty, "某人",
                DeathFact.Of(ChronicleText.DeathCauseUnknown), string.Empty, -1, 0);
            Check("死亡·无名号只用姓名", unknown.StartsWith("某人", StringComparison.Ordinal));
            Check("死亡·无据死因仍按君主写崩",
                unknown.Contains("崩") && !unknown.Contains("薨"));
            Check("死亡·缺城不写于", !unknown.Contains("于"));
            Check("死亡·缺年龄不写享年", !unknown.Contains("享年") && !unknown.Contains("春秋"));
            Check("死亡·死因失载不再写失载", !unknown.Contains("失载"));

            // 死因失载时按年龄补或然叙述：六十以上「病笃」，未六十「暴崩」，年龄缺省只「崩」。
            string unknownOld = ChronicleText.DeathSentence(string.Empty, "某人",
                DeathFact.Of(ChronicleText.DeathCauseUnknown), "洛邑", 70, 0);
            Check("死亡·失载高龄写病笃", unknownOld.Contains("病笃") && !unknownOld.Contains("失载"));
            Check("死亡·失载高龄仍写崩于城", unknownOld.Contains("崩于洛邑"));
            Check("死亡·失载高龄写享年", unknownOld.Contains("享年七十"));

            string unknownAttacked = ChronicleText.DeathSentence(string.Empty, "某人",
                new DeathFact
                {
                    cause = ChronicleText.DeathCauseUnknown, force = "魏", killer = "张三"
                }, "洛邑", 70, 0);
            Check("死亡·失载不写临终受攻击",
                !unknownAttacked.Contains("临终受") && !unknownAttacked.Contains("攻击"));
            Check("死亡·失载仍按高龄写病笃", unknownAttacked.Contains("病笃"));

            string unknownYoung = ChronicleText.DeathSentence(string.Empty, "某人",
                DeathFact.Of(ChronicleText.DeathCauseUnknown), "洛邑", 30, 0);
            Check("死亡·失载未六十写暴崩", unknownYoung.Contains("暴崩") && !unknownYoung.Contains("失载"));
            Check("死亡·失载未六十不写病笃", !unknownYoung.Contains("病笃"));

            string unknownBoundary = ChronicleText.DeathSentence(string.Empty, "某人",
                DeathFact.Of(ChronicleText.DeathCauseUnknown), string.Empty, 60, 0);
            Check("死亡·失载六十整写病笃", unknownBoundary.Contains("病笃"));

            string unknownNoAge = ChronicleText.DeathSentence(string.Empty, "某人",
                DeathFact.Of(ChronicleText.DeathCauseUnknown), string.Empty, -1, 0);
            Check("死亡·失载缺年龄只写崩", unknownNoAge == "某人崩。");

            Check("死亡·名号姓名全缺写其君",
                ChronicleText.DeathSentence(null, null, DeathFact.Of(ChronicleText.DeathCauseNatural),
                    null, -1, 0).StartsWith("其君", StringComparison.Ordinal));
            Check("死亡·享年跨百位可读",
                ChronicleText.DeathSentence("某王", "某", DeathFact.Of(ChronicleText.DeathCauseNatural),
                    string.Empty, 105, 0).Contains("一百零五"));

            Check("死亡·种子可复算",
                ChronicleText.StableSeed(3L, 9L, 250, ChronicleText.DeathCauseNatural) ==
                ChronicleText.StableSeed(3L, 9L, 250, ChronicleText.DeathCauseNatural));
            Check("死亡·换人换种子",
                ChronicleText.StableSeed(3L, 9L, 250, ChronicleText.DeathCauseNatural) !=
                ChronicleText.StableSeed(3L, 10L, 250, ChronicleText.DeathCauseNatural));
            Check("死亡·换死因换种子",
                ChronicleText.StableSeed(3L, 9L, 250, ChronicleText.DeathCauseNatural) !=
                ChronicleText.StableSeed(3L, 9L, 250, ChronicleText.DeathCauseUnknown));
            Check("死亡·种子非负",
                ChronicleText.StableSeed(-1L, -5L, -3, null) >= 0);
        }

        /// <summary>
        /// Q47 之后：出奔与去位的变体。三件事必须钉死——
        ///   1. 同一组参数两次同句（读档、重渲染不得改口）；
        ///   2. 换种子至少换出两种说法，都城与他邑各覆盖全；
        ///   3. 换说法不换事实：主语、城名、都城/他邑的分别一个字都不许漂。
        /// </summary>
        private static void RunExileScenarios()
        {
            const string subject = "秦王苏翰笙";

            // 1. 确定性：同参两次同句，与调用次数、调用顺序无关。
            string capital = ChronicleText.ExileSentence(subject, "咸阳", true, 7);
            Check("出奔·同参两次同句", capital == ChronicleText.ExileSentence(subject, "咸阳", true, 7));
            Check("出奔·句号收尾", capital.EndsWith("。", StringComparison.Ordinal));
            Check("出奔·主语在句首", capital.StartsWith(subject, StringComparison.Ordinal));

            string city = ChronicleText.ExileSentence(subject, "长安", false, 7);
            Check("出奔·他邑同参两次同句", city == ChronicleText.ExileSentence(subject, "长安", false, 7));
            Check("出奔·他邑句首主语", city.StartsWith(subject, StringComparison.Ordinal));

            // 2. 都城四说：出奔都城 / 弃都南迁 / 南渡 / 出奔<都城名>。
            string[] capital_seen = new string[8];
            int capital_count = 0;
            for (int seed = 0; seed < 16; seed++)
            {
                string text = ChronicleText.ExileSentence(subject, "咸阳", true, seed);
                bool known = false;
                for (int i = 0; i < capital_count; i++)
                {
                    if (capital_seen[i] == text) known = true;
                }
                if (!known && capital_count < capital_seen.Length) capital_seen[capital_count++] = text;
            }

            Check("出奔·都城四种说法齐备", capital_count == 4);
            Check("出奔·都城说全带主语", HasEveryPrefix(capital_seen, capital_count, subject));
            Check("出奔·都城四说逐句", Contains2(capital_seen, capital_count,
                subject + "出奔都城。", subject + "弃都南迁。", subject + "南渡。",
                subject + "出奔咸阳。"));

            // 3. 他邑四说：出奔某城 / 奔某城 / 走某城 / 南奔某城。
            string[] city_seen = new string[8];
            int city_count = 0;
            for (int seed = 0; seed < 16; seed++)
            {
                string text = ChronicleText.ExileSentence(subject, "长安", false, seed);
                bool known = false;
                for (int i = 0; i < city_count; i++)
                {
                    if (city_seen[i] == text) known = true;
                }
                if (!known && city_count < city_seen.Length) city_seen[city_count++] = text;
            }

            Check("出奔·他邑四种说法齐备", city_count == 4);
            Check("出奔·他邑四说逐句", Contains2(city_seen, city_count,
                subject + "出奔长安。", subject + "奔长安。", subject + "走长安。", subject + "南奔长安。"));
            Check("出奔·换种子换说法", city_count >= 2 && capital_count >= 2);

            // 4. 缺项不硬凑：没城名不写「出奔。」，没主语不空着。
            Check("出奔·无都城名只说出奔都城",
                ChronicleText.ExileSentence(subject, null, true, 0) == subject + "出奔都城。");
            Check("出奔·无城名退他邑",
                ChronicleText.ExileSentence(subject, string.Empty, false, 0) == subject + "出奔他邑。");
            Check("出奔·无主语写其君",
                ChronicleText.ExileSentence(string.Empty, "长安", false, 0) == "其君出奔长安。");

            // 5. 去位（未死）：§四 用「去位」，不许混进崩、薨、弃群臣。
            string left = ChronicleText.AbdicationSentence(subject, 3);
            Check("去位·同参两次同句", left == ChronicleText.AbdicationSentence(subject, 3));
            Check("去位·只说去位退位", left == subject + "去位。" || left == subject + "退位。");
            Check("去位·不写崩薨", left.IndexOf("崩") < 0 && left.IndexOf("薨") < 0
                && left.IndexOf("弃群臣") < 0);
            Check("去位·换种子换说法",
                ChronicleText.AbdicationSentence(subject, 0) != ChronicleText.AbdicationSentence(subject, 1)
                || ChronicleText.AbdicationSentence(subject, 2) != ChronicleText.AbdicationSentence(subject, 3));

            // 6. 宗子（§3.3）：受立者就是本国国君时写「王为宗子」，不把王写成宾语。
            Check("宗子·国君本人写王为宗子", ChronicleText.ChiefSentence("甲", true, 0) == "王为宗子。");
            string chief_other = ChronicleText.ChiefSentence("乙", false, 2);
            Check("宗子·他人含姓名", chief_other.IndexOf("乙", StringComparison.Ordinal) >= 0);
            Check("宗子·他人不写王为宗子", chief_other != "王为宗子。");
            Check("宗子·同参两次同句", chief_other == ChronicleText.ChiefSentence("乙", false, 2));
            Check("宗子·换种子换说法",
                ChronicleText.ChiefSentence("乙", false, 0) != ChronicleText.ChiefSentence("乙", false, 1)
                || ChronicleText.ChiefSentence("乙", false, 1) != ChronicleText.ChiefSentence("乙", false, 2));
            Check("宗子·缺名不写同语反复", ChronicleText.ChiefSentence(string.Empty, false, 1) == "王立宗子。");

            // 7. 变体种子本身：同参可复算、换国换人换年换事都换种子。
            int seed_base = ChronicleText.StableSeed(9L, 901L, 250, "king_fled_city|甲");
            Check("出奔·种子可复算", seed_base == ChronicleText.StableSeed(9L, 901L, 250, "king_fled_city|甲"));
            Check("出奔·同年两国不撞种子", seed_base != ChronicleText.StableSeed(10L, 901L, 250, "king_fled_city|甲"));
            Check("出奔·同年两人不撞种子", seed_base != ChronicleText.StableSeed(9L, 902L, 250, "king_fled_city|甲"));
            Check("出奔·同类两事不撞种子",
                seed_base != ChronicleText.StableSeed(9L, 901L, 250, "king_fled_capital|甲"));
            Check("出奔·种子非负", seed_base >= 0);
        }

        /// <summary>第一个元素是不是都以 pPrefix 开头。</summary>
        private static bool HasEveryPrefix(string[] pItems, int pCount, string pPrefix)
        {
            for (int i = 0; i < pCount; i++)
            {
                if (!pItems[i].StartsWith(pPrefix, StringComparison.Ordinal)) return false;
            }
            return pCount > 0;
        }

        /// <summary>四种说法是否都在集合里，且集合里没有第五种。</summary>
        private static bool Contains2(string[] pItems, int pCount, string pA, string pB,
                                     string pC, string pD)
        {
            return pCount == 4 && IndexOf(pItems, pCount, pA) >= 0 && IndexOf(pItems, pCount, pB) >= 0
                && IndexOf(pItems, pCount, pC) >= 0 && IndexOf(pItems, pCount, pD) >= 0;
        }

        private static int IndexOf(string[] pItems, int pCount, string pValue)
        {
            for (int i = 0; i < pCount; i++)
            {
                if (pItems[i] == pValue) return i;
            }
            return -1;
        }

        /// <summary>
        /// Q46：证据 → 玩家叙述。所有断言都写死整句：
        /// 措辞一旦漂移，卷面就会同时出现两套说法，读者反而更糊涂。
        /// </summary>
        private static void RunSuccessionNarrativeScenarios()
        {
            // 路径方向：新档已是「共祖 → 本人」，旧档存反了，必须能统一。
            Check("叙述·新档路径不反转",
                ChronicleText.PathFromAncestor("甲 → 乙 → 丙", 1) == "甲 → 乙 → 丙");
            Check("叙述·旧档路径反转",
                ChronicleText.PathFromAncestor("丙 → 乙 → 甲", 0) == "甲 → 乙 → 丙");
            Check("叙述·单段路径不动", ChronicleText.PathFromAncestor("甲", 0) == "甲");
            Check("叙述·空路径不动", ChronicleText.PathFromAncestor(null, 0) == string.Empty);

            // 用户样例：两位君主同出苍熙，一支苍德明、一支苍九劫。
            string from_path = "苍熙 → 苍德明 → 苍破军 → 苍同震";
            string to_path = "苍熙 → 苍九劫 → 苍宝 → 苍无敌 → 苍静业";
            string collateral = ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Collateral, true, "堂兄", "苍熙", 3, 4, from_path, to_path, 1);
            Check("叙述·旁支双方路径齐备", collateral ==
                "两位君主同出苍熙：前任承苍德明一系，继任者承苍九劫一系，故由旁支宗亲承统。");

            // 旧档（pathVersion 0）给出反着的路径，叙述必须与新版一字不差。
            string legacy = ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Collateral, true, "堂兄", "苍熙", 3, 4,
                "苍同震 → 苍破军 → 苍德明 → 苍熙", "苍静业 → 苍无敌 → 苍宝 → 苍九劫 → 苍熙", 0);
            Check("叙述·旧档路径方向同句", legacy == collateral);

            // 故意不给「长幼、嫡庶、房次」的任何字眼：代距不承载这些信息。
            bool no_guess = collateral.IndexOf("堂") < 0 && collateral.IndexOf("房") < 0 &&
                            collateral.IndexOf("嫡") < 0 && collateral.IndexOf("庶") < 0 &&
                            collateral.IndexOf("长") < 0;
            Check("叙述·不从代距猜长幼嫡庶房次", no_guess);

            Check("叙述·直系按关系词", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Direct, true, "次子", string.Empty, 0, 2, string.Empty, string.Empty, 1) ==
                "以先君之次子承统。");
            Check("叙述·直系缺关系词", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Direct, true, null, string.Empty, 0, 1, string.Empty, string.Empty, 1) ==
                "以先君直系承统。");
            Check("叙述·同辈按关系词", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Sibling, true, "弟", string.Empty, 1, 1, string.Empty, string.Empty, 1) ==
                "以先君之弟承统。");
            Check("叙述·长辈按关系词", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Ancestor, true, "叔伯祖", string.Empty, 3, 0, string.Empty, string.Empty, 1) ==
                "由先君之叔伯祖承统。");

            // 证据不足：共祖缺失 / 只有共祖没有路径 / 只有一侧路径 / 段数与代距对不上。
            Check("叙述·共祖失载", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Collateral, true, "堂兄", string.Empty, 2, 3,
                "某人 → 甲", "某人 → 乙", 1) ==
                "与先君同为一族，共祖失载，具体支系关系不可考。");
            Check("叙述·只有共祖没有路径", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Collateral, true, "族兄", "苍熙", 3, 4, string.Empty, string.Empty, 1) ==
                "两位君主同出苍熙，具体支系关系失载，由旁支宗亲承统。");
            Check("叙述·只有前任一支", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Collateral, true, "堂兄", "苍熙", 3, 4, from_path, string.Empty, 1) ==
                "两位君主同出苍熙：前任承苍德明一系，继任者一支失载，由旁支宗亲承统。");
            Check("叙述·只有继任一支", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Collateral, true, "堂兄", "苍熙", 3, 4, string.Empty, to_path, 1) ==
                "两位君主同出苍熙：继任者承苍九劫一系，前任一支失载，由旁支宗亲承统。");
            Check("叙述·路径段数与代距不符按失载", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Collateral, true, "堂兄", "苍熙", 3, 4, "苍熙 → 苍德明", "苍熙 → 苍九劫", 1) ==
                "两位君主同出苍熙，具体支系关系失载，由旁支宗亲承统。");

            Check("叙述·同族入继", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Unrelated, true, "入继", string.Empty, 0, 0, string.Empty, string.Empty, 1) ==
                "族内已无可考血亲，由同族宗亲入继。");
            Check("叙述·异姓承统", ChronicleText.SuccessionNarrative(true, false, false, false,
                KinDegree.Unrelated, false, "改朝", string.Empty, 0, 0, string.Empty, string.Empty, 1) ==
                "与先君无共同祖先，承继出于宗法之外。");
            Check("叙述·改朝",
                ChronicleText.SuccessionNarrative(true, false, false, true, KinDegree.Unrelated, false,
                    "改朝", string.Empty, 0, 0, string.Empty, string.Empty, 1) ==
                "旧朝告终，由异姓承统，改朝换代。");
            Check("叙述·复辟优先于亲等",
                ChronicleText.SuccessionNarrative(true, false, true, false, KinDegree.Collateral, true,
                    "堂兄", "苍熙", 3, 4, from_path, to_path, 1) == "此君前曾在位，今回承大统。");
            Check("叙述·首任", ChronicleText.SuccessionNarrative(true, true, false, false,
                KinDegree.Unknown, true, string.Empty, string.Empty, 0, 0, string.Empty, string.Empty, 1) ==
                "开国君主，无先君可承。");
            Check("叙述·补录", ChronicleText.SuccessionNarrative(false, false, false, false,
                KinDegree.Unknown, true, string.Empty, string.Empty, 0, 0, string.Empty, string.Empty, 1) ==
                "旧档未记承继来历。");
            Check("叙述·亲等未知",
                ChronicleText.SuccessionNarrative(true, false, false, false, KinDegree.Unknown, true,
                    "某", "苍熙", 2, 2, "苍熙 → 甲 → 某", "苍熙 → 乙 → 某", 1) == "承继关系失载。");

            // D101：常规父子/兄弟不占叙述行；非常规承继才写。
            Check("叙述·常规父子不占行", !ChronicleText.ExceptionalSuccession(
                true, false, false, false, KinDegree.Direct));
            Check("叙述·常规兄弟不占行", !ChronicleText.ExceptionalSuccession(
                true, false, false, false, KinDegree.Sibling));
            Check("叙述·旁支占行", ChronicleText.ExceptionalSuccession(
                true, false, false, false, KinDegree.Collateral));
            Check("叙述·长辈占行", ChronicleText.ExceptionalSuccession(
                true, false, false, false, KinDegree.Ancestor));
            Check("叙述·入继占行", ChronicleText.ExceptionalSuccession(
                true, false, false, false, KinDegree.Unrelated));
            Check("叙述·失载占行", ChronicleText.ExceptionalSuccession(
                true, false, false, false, KinDegree.Unknown));
            Check("叙述·复辟占行", ChronicleText.ExceptionalSuccession(
                true, false, true, false, KinDegree.Direct));
            Check("叙述·改朝占行", ChronicleText.ExceptionalSuccession(
                true, false, false, true, KinDegree.Unrelated));
            Check("叙述·开国占行", ChronicleText.ExceptionalSuccession(
                true, true, false, false, KinDegree.Unknown));
            Check("叙述·补录不重复占行", !ChronicleText.ExceptionalSuccession(
                false, false, false, false, KinDegree.Unknown));
        }
    }
}
