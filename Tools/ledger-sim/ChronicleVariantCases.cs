#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// D119：史书/播报变体。规矩只有三条——同种子同句、候选[0] 就是改造前的旧句、
    /// 每条候选都带着原句的事实（国名/城名/人名/数字），变体只换措辞不换事实。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> ChronicleVariantCases()
    {
        yield return ("D119：变体句同种子稳定，seed=0 就是旧句", VariantStableAndLegacyFirst);
        yield return ("D119：每条候选都带着原句的事实", VariantKeepsFacts);
        yield return ("D119：国史开战/收场按种子挑句，事实与纪年不变", CountryVariantKeepsFacts);
        yield return ("D119：群雄逐鹿的账本口径不写内部计数", SchismNoteKeepsHistorianVoice);
    }

    /// <summary>候选[0] 必须是改造前那句；同一种子重复调用必须同句；种子扫一遍要覆盖所有候选。</summary>
    private static void VariantStableAndLegacyFirst(string folder)
    {
        Equal("甲", ChronicleText.Pick(0, "甲", "乙"), "seed 0 picks the first candidate");
        Equal("乙", ChronicleText.Pick(1, "甲", "乙"), "seed 1 picks the second");
        Equal("甲", ChronicleText.Pick(2, "甲", "乙"), "seed wraps around");
        Equal("甲", ChronicleText.Pick(-2, "甲", "乙"), "negative seed still maps to a candidate");
        Equal(ChronicleText.Pick(-2, "甲", "乙"), ChronicleText.Pick(-2, "甲", "乙"),
            "negative seed stays deterministic");
        Equal(string.Empty, ChronicleText.Pick(3), "no candidates renders empty");

        // seed=0 即旧句：老账本、老调用点（不带 pSeed）读出来仍是改造前的原文。
        Equal("筑新城长安。", ChronicleEvents.BuildText("长安", 0), "build keeps the legacy sentence");
        Equal("西羌国与南蛮国构兵。", ChronicleEvents.WarBeginText("西羌国", "南蛮国"), "war begin legacy");
        Equal("西羌国裂，强藩自立。", ChronicleEvents.FractureText("西羌国"), "fracture baseline (v1.13 起只有部分强藩裂出)");
        Equal("长安城陷。", ChronicleEvents.CityLostText("长安城"), "city lost legacy");
        Equal("魏军破长安城。", ChronicleEvents.CityTakenText("长安城", "魏"), "city taken legacy");
        Equal("西羌国亡。", ChronicleEvents.KingdomFallText("西羌国"), "kingdom fall legacy");
        Equal("王位空悬，待续。", ChronicleEvents.InterregnumText(), "interregnum legacy");
        Equal("王立某某为宗子。", ChronicleEvents.ClanChiefText("某某", false), "clan chief legacy");
        // 受立者即本国国君时不写宾语（CHRONICLE_STYLE §3.3）：兼任是制度结果，不是「王立自己」的事件。
        Equal("王为宗子。", ChronicleEvents.ClanChiefText("某某", true), "clan chief as king");
        Equal("长安守臣举兵，声言清君侧。", ChronicleEvents.QingJunCeText("长安"), "qingjunce legacy");

        CheckVariants(seed => ChronicleEvents.WarBeginText("西羌国", "南蛮国", seed), 3, "war begin");
        CheckVariants(seed => ChronicleEvents.FractureText("西羌国", seed), 3, "fracture");
        CheckVariants(seed => ChronicleEvents.CityLostText("长安城", seed), 3, "city lost");
        CheckVariants(seed => ChronicleEvents.CityTakenText("长安城", "魏", seed), 3, "city taken");
        // 亡国是国体大事，收敛为唯一句式「国号＋亡」（§四 B4），不再轮换。
        CheckVariants(seed => ChronicleEvents.KingdomFallText("西羌国", seed), 1, "kingdom fall");
        CheckVariants(seed => ChronicleEvents.InterregnumText(seed), 2, "interregnum");
        CheckVariants(seed => ChronicleEvents.QingJunCeText("长安", seed), 3, "qingjunce");
        CheckVariants(seed => ChronicleEvents.BuildText("长安", 2, seed), 3, "build");
        CheckVariants(seed => ChronicleEvents.BranchSplitText("某甲", "某氏", seed), 2, "branch split");
    }

    /// <summary>种子扫一遍：同种子两次同句，且一定能把候选数种句子都凑齐。</summary>
    private static void CheckVariants(Func<int, string> pRender, int pCandidates, string pMessage)
    {
        List<string> seen = new List<string>();
        for (int seed = 0; seed < 40 && seen.Count < pCandidates; seed++)
        {
            string first = pRender(seed);
            Equal(first, pRender(seed), pMessage + " must be stable for seed " + seed);
            if (!seen.Contains(first)) seen.Add(first);
        }
        Equal(pCandidates, seen.Count, pMessage + " must cover every candidate");
    }

    /// <summary>逐条候选检查事实词：措辞可以换，国名、城名、人名、数字不能掉。</summary>
    private static void VariantKeepsFacts(string folder)
    {
        for (int seed = 0; seed < 30; seed++)
        {
            string war = ChronicleEvents.WarBeginText("西羌国", "南蛮国", seed);
            Check(war.Contains("西羌国") && war.Contains("南蛮国"), "war begin keeps both nations: " + war);

            string attack = ChronicleEvents.AttackText("南蛮国", seed);
            Check(attack.Contains("南蛮国"), "attack keeps the target: " + attack);

            string defend = ChronicleEvents.DefendText("南蛮国", seed);
            Check(defend.Contains("南蛮国"), "defend keeps the attacker: " + defend);

            string build = ChronicleEvents.BuildText("长安", 300, seed);
            Check(build.Contains("长安") && build.Contains("徙民"), "build keeps place and moved people: " + build);

            string clan = ChronicleEvents.RoyalClanChangedText("西羌国", "赵氏", "钱氏", seed);
            Check(clan.Contains("西羌国") && clan.Contains("赵氏") && clan.Contains("钱氏"),
                "clan change keeps nation and both clans: " + clan);

            string qing = ChronicleEvents.QingJunCeText("长安", seed);
            Check(qing.Contains("长安") && qing.Contains("清君侧"), "qingjunce keeps city and pretext: " + qing);

            string split = ChronicleEvents.BranchSplitText("某甲", "某氏", seed);
            Check(split.Contains("某甲") && split.Contains("某氏"), "branch split keeps both names: " + split);

            string chief = ChronicleEvents.ClanChiefText("某某", false, seed);
            Check(chief.Contains("某某") && chief.Contains("宗子"), "clan chief keeps the name: " + chief);
            Check(ChronicleEvents.ClanChiefText("某某", true, seed) == "王为宗子。",
                "clan chief as king omits the object");

            string taken = ChronicleEvents.CityTakenText("长安城", "魏", seed);
            Check(taken.Contains("长安") && taken.Contains("魏军"), "city taken keeps city and taker: " + taken);

            string shatter = ChronicleEvents.ShatterText("西羌国", seed);
            Check(shatter.Contains("西羌国") && shatter.Contains("诸城"), "shatter keeps nation: " + shatter);
        }
    }

    /// <summary>
    /// 国史是渲染时挑句（种子取账本国 id + 年份 + 对手），所以同一存档反复导出必须同文；
    /// 换国（种子变）只换措辞，纪年、王名、对手、胜负与伤亡一个字都不许少。
    /// </summary>
    private static void CountryVariantKeepsFacts(string folder)
    {
        string[] nations = { "商", "周", "鲁", "卫", "陈" };
        for (int i = 0; i < nations.Length; i++)
        {
            long id = 1190 + i;
            long otherId = 1290 + i;
            Date.CurrentYear = 100;

            Kingdom kingdom = MakeKingdom(id);
            kingdom.name = nations[i];
            Actor king = Make(id * 10 + 1, "王" + i, age: 40);
            World.world.units.Add(king);
            LineageLedger.RecordAccession(kingdom, -1L, string.Empty, king, false);
            kingdom.data.kingID = king.data.id;
            kingdom.king = king;
            World.world.kingdoms.Add(kingdom);
            LineageLedger.RecordCountryFounded(id, nations[i], 100, "始封");

            Kingdom other = MakeKingdom(otherId);
            other.name = nations[(i + 1) % nations.Length];
            World.world.kingdoms.Add(other);
            LineageLedger.RecordCountryFounded(otherId, other.name, 100, "始封");

            string warName = "战" + i;
            string cityName = "郢" + i;
            War war = WarFixture(kingdom, other, 9100L + i, warName, "王" + i);
            LineageLedger.RecordWarStart(kingdom, other, war);

            Date.CurrentYear = 105;
            war.data.winner = WarWinner.Attackers;
            war.data.dead_attackers = 10;
            war.data.dead_defenders = 20;
            war.Ended = true; LineageLedger.RecordWarClosed(war);
            LineageLedger.RecordCountryCityTransfer(50 + i, cityName, id, nations[i],
                otherId, other.name, 105, "拔" + cityName);

            string text = ChronicleExport.BuildCountryHistory(id);
            Equal(text, ChronicleExport.BuildCountryHistory(id), "re-export must not change wording");

            string openLine = LineWith(text, "役曰「" + warName + "」");
            Check(openLine != null && openLine.StartsWith("一百年，", StringComparison.Ordinal)
                && openLine.Contains("王" + i) && openLine.Contains(other.name),
                "war opening keeps year, king and opponent: " + openLine);

            // 得失城留在账本，不进纪年（2026-11-18 用户裁决）。
            Check(LineWith(text, cityName) == null && !text.Contains(cityName),
                "the city loss stays out of the timeline: " + text);
            Check(CountKind(CountryEventsOf(id), CountryEventKind.CityLost) == 1,
                "the city loss is still recorded in the ledger");

            string closeLine = LineWith(text, "克之");
            Check(closeLine != null && closeLine.StartsWith("一百零五年，", StringComparison.Ordinal)
                && closeLine.Contains(warName), "war closing keeps year and name: " + closeLine);
            Check(closeLine.Contains("「" + warName + "」") && !closeLine.Contains(warName + "之役"),
                "war closing quotes the same bare war name without a suffix: " + closeLine);
            Check(LineWith(text, "我折 10，彼折 20") != null, "war losses are a data row: " + text);
        }
    }

    /// <summary>
    /// 群雄逐鹿的 note 直接进国史法统流水，只能是史官口径：不写「家」「a/b」「roll」这类内部计数；
    /// 自立城、新国清单与开战家数另存结构化字段，由报告渲染（roll 已退役，报告不渲染）。
    /// </summary>
    private static void SchismNoteKeepsHistorianVoice(string folder)
    {
        Kingdom kingdom = MakeKingdom(1399);
        kingdom.name = "商";
        World.world.kingdoms.Add(kingdom);

        LedgerEvent warred = LineageLedger.RecordSchism(kingdom, 1L,
            new List<long> { 2L, 3L }, new List<long> { 4L, 5L }, 2);
        Check(warred != null, "schism event is recorded");
        Check(warred.note.Contains("国无嗣") && warred.note.Contains("诸城自立"),
            "note says the house died out and cities stood alone: " + warred.note);
        Check(warred.note.Contains("强藩举兵") && warred.note.Contains("清君侧"),
            "note keeps the righteous pretext: " + warred.note);
        Check(!warred.note.Contains("家") && !warred.note.Contains("roll") && !warred.note.Contains("/"),
            "note carries no internal counts: " + warred.note);

        LedgerEvent peaceful = LineageLedger.RecordSchism(kingdom, 1L,
            new List<long>(), new List<long>(), 0);
        LedgerEvent contested = LineageLedger.RecordSchism(kingdom, 1L,
            new List<long> { 2 }, new List<long> { 4 }, 1, 0);
        Equal("国无嗣，强藩争立", contested.note, "extinction does not claim qingjunce");
        Equal(1, contested.wars, "schism war count is structured");
        CheckVariants(seed => ChronicleEvents.ContestedSuccessionText("长安", seed), 3, "contested");
        for (int seed = 0; seed < 30; seed++)
            Check(!ChronicleEvents.ContestedSuccessionText("长安", seed).Contains("清君侧"), "extinction pretext is absent");
        LineageLedger.Save(folder); Reload(folder);
        KingdomLedger loaded; LineageLedger.TryGet(kingdom.getID(), out loaded);
        Equal(warred.note, loaded.ledgerEvents[0].note, "legacy frozen note survives load");
        Equal("国无嗣，强藩争立", loaded.ledgerEvents[2].note, "new note survives load");
        Equal("国无嗣，诸城自立", peaceful.note, "no war, no war sentence");
    }
}
#endif
