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

            string reign = ChronicleText.Reign("太祖武王", "承光", 1, 24, 24, false);
            Check("本纪·君主行含名号年号与在位", reign == "太祖武王　承光　1–24 年　在位 24 年");
            Check("本纪·在位中不写结束年", ChronicleText.Reign("中宗光王", "光复", 131, 0, 0, true) == "中宗光王　光复　第 131 年起在位");
            Check("本纪·无名号写佚名", ChronicleText.Reign(null, null, 5, 9, 5, false) == "佚名　5–9 年　在位 5 年");

            Check("本纪·编年行年栏在前", ChronicleText.Event("三年", "伐西羌，克二城。") == "三年　伐西羌，克二城。");
            Check("本纪·谥法注", ChronicleText.Posthumous("克定祸乱曰武") == "谥法：克定祸乱曰武");
            Check("本纪·无谥法理由不占行", ChronicleText.Posthumous(null) == string.Empty);

            Check("本纪·权领入附卷", ChronicleText.Annex(true, true));
            Check("本纪·无记录入附卷", ChronicleText.Annex(false, false));
            Check("本纪·正系不入附卷", !ChronicleText.Annex(false, true));

            RunSuccessionNarrativeScenarios();
            RunDeathSentenceScenarios();
        }

        /// <summary>Q47：死亡句的用字、事实附加与稳定变体。</summary>
        private static void RunDeathSentenceScenarios()
        {
            string natural = ChronicleText.DeathSentence("太祖楚武王", "寂言",
                ChronicleText.DeathCauseNatural, "洛邑", 59, 1);
            Check("死亡·自然死用崩", natural.Contains("崩"));
            Check("死亡·带死亡城", natural.Contains("洛邑"));
            Check("死亡·享年写汉字", natural.Contains("五十九"));
            Check("死亡·称谓带庙号与谥号", natural.Contains("太祖楚武王"));
            Check("死亡·称谓带姓名", natural.Contains("寂言"));
            Check("死亡·句号收尾", natural.EndsWith("。", StringComparison.Ordinal));

            string other = ChronicleText.DeathSentence("太祖楚武王", "寂言",
                ChronicleText.DeathCauseNatural, "洛邑", 59, 7);
            Check("死亡·不同种子换句式", natural != other);
            Check("死亡·变体不改事实", other.Contains("洛邑") && other.Contains("五十九") &&
                  other.Contains("太祖楚武王"));

            string killed = ChronicleText.DeathSentence("太宗文王", "甲",
                ChronicleText.DeathCauseKilled, string.Empty, 20, 0);
            Check("死亡·被弑写遇弑见弑", killed.Contains("遇弑") || killed.Contains("见弑"));
            Check("死亡·被弑不写崩", !killed.Contains("崩"));

            string unknown = ChronicleText.DeathSentence(string.Empty, "某人",
                ChronicleText.DeathCauseUnknown, string.Empty, -1, 0);
            Check("死亡·无名号只用姓名", unknown.StartsWith("某人", StringComparison.Ordinal));
            Check("死亡·无据死因写卒薨", unknown.Contains("卒") || unknown.Contains("薨"));
            Check("死亡·缺城不写于", !unknown.Contains("于"));
            Check("死亡·缺年龄不写享年", !unknown.Contains("享年") && !unknown.Contains("春秋"));

            Check("死亡·名号姓名全缺写其君",
                ChronicleText.DeathSentence(null, null, ChronicleText.DeathCauseNatural, null, -1, 0)
                    .StartsWith("其君", StringComparison.Ordinal));
            Check("死亡·享年跨百位可读",
                ChronicleText.DeathSentence("某王", "某", ChronicleText.DeathCauseNatural, string.Empty, 105, 0)
                    .Contains("一百零五"));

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
