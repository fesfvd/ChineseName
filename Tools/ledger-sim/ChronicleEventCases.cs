#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// 工作包 A：六类编年事件。文本、年份、kind 与「挂给谁」都在这一层定死，
    /// 本纪页只排版；所以用例也只看账本里存下的那一行，不看 UI。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> ChronicleEventCases()
    {
        yield return ("A plague is chronicled under the reigning king with the exact text",
            ChronicleDisaster);
        yield return ("A palace is chronicled as a building event",
            ChronicleBuild);
        yield return ("An alliance is chronicled as a diplomacy event",
            ChronicleDiplomacy);
        yield return ("A usurpation is chronicled as a revolt event",
            ChronicleRevolt);
        yield return ("Naming an heir is chronicled as a law event",
            ChronicleLaw);
        yield return ("A migration is chronicled as a people event",
            ChroniclePeople);
        yield return ("The same chronicle entry is written only once",
            ChronicleDedupe);
        yield return ("Chronicle writes are coalesced into one flush per window",
            ChronicleFlushCoalesced);
        yield return ("HasEvent answers for the reigning year only",
            ChronicleHasEventYear);
        yield return ("Each kind has a per-year admission cap that resets next year",
            ChronicleYearlyCap);
        yield return ("A capital move bypasses the yearly build cap",
            ChronicleMoveCapitalBypassesCap);
        yield return ("A kingdom without a matching reigning record is not chronicled",
            ChronicleRejectsUnknownKing);
        yield return ("Years and counts read as classical Chinese numerals",
            ChronicleNumberText);
        yield return ("Every chronicle template is pure classical Chinese without digits",
            ChronicleTemplateScan);
    }

    private static void ChronicleDisaster(string folder)
    {
        RegisterOne(610, 6101, 250, ReignEvent.DISASTER,
            ChronicleEvents.DisasterPlagueText(3000),
            "疫大作，病死者三千余。", "disaster");
    }

    private static void ChronicleBuild(string folder)
    {
        RegisterOne(611, 6111, 250, ReignEvent.BUILD,
            ChronicleEvents.BuildPalaceText("章华观"),
            "起章华观，极土木之丽。", "build");
    }

    private static void ChronicleDiplomacy(string folder)
    {
        RegisterOne(612, 6121, 250, ReignEvent.DIPLOMACY,
            ChronicleEvents.AllianceText("南越"),
            "与南越结盟，约为兄弟之国。", "diplomacy");
    }

    private static void ChronicleRevolt(string folder)
    {
        RegisterOne(613, 6131, 250, ReignEvent.REVOLT,
            ChronicleEvents.UsurpText("王莽"),
            "王莽弑君自立。", "revolt");
    }

    private static void ChronicleLaw(string folder)
    {
        RegisterOne(614, 6141, 250, ReignEvent.LAW,
            ChronicleEvents.HeirText("刘据"),
            "立刘据为太子。", "law");
    }

    private static void ChroniclePeople(string folder)
    {
        RegisterOne(615, 6151, 250, ReignEvent.PEOPLE,
            ChronicleEvents.MigrationText("东鄙", 12000),
            "徙民于东鄙，凡一万余口。", "people");
    }

    /// <summary>
    /// 造一个「在位者已在账」的王国：先 RecordAccession，再补上 kingID——
    /// 游戏里 kingID 是 setKing 之后才写的，测试里得照这个次序补，否则挂载判定找不到人。
    /// </summary>
    private static ReignRecord ReignKingdom(long pKingdomId, long pKingId, out Kingdom pKingdom)
    {
        pKingdom = MakeKingdom(pKingdomId);
        Actor king = Make(pKingId, "在位者", age: 40);
        king.clan = new Clan { name = "同族" };
        World.world.units.Add(king);
        LineageLedger.RecordAccession(pKingdom, -1, string.Empty, king, false);
        pKingdom.data.kingID = pKingId;
        pKingdom.king = king;
        KingdomLedger ledger;
        Check(LineageLedger.TryGet(pKingdomId, out ledger), "event ledger exists: " + pKingdomId);
        return ledger.records[0];
    }

    private static void RegisterOne(long pKingdomId, long pKingId, int pYear, string pKind,
                                    string pText, string pExpected, string pLabel)
    {
        Kingdom kingdom;
        ReignRecord record = ReignKingdom(pKingdomId, pKingId, out kingdom);
        Equal(1, record.events.Count, pLabel + ": accession is the only entry before it");

        // 期望文本写死，不拿构造函数自己算期望——否则函数错了用例也跟着错
        Equal(pExpected, pText, pLabel + ": template writes the exact sentence");
        Check(ChronicleEvents.Register(kingdom, pYear, pKind, pText), pLabel + ": entry registers");
        Equal(2, record.events.Count, pLabel + ": exactly one entry is added");

        ReignEvent entry = record.events[1];
        Equal(pYear, entry.year, pLabel + ": year is kept as given");
        Equal(pKind, entry.kind, pLabel + ": kind is kept as given");
        Equal(pExpected, entry.text, pLabel + ": text is stored verbatim");
        Check(ChronicleEvents.HasEvent(kingdom, pYear, pKind), pLabel + ": HasEvent sees it");
        Check(!ChronicleEvents.HasEvent(kingdom, pYear + 1, pKind),
            pLabel + ": HasEvent does not answer for another year");
        Check(ChronicleEvents.IsDuplicate(pKingdomId, pYear, pKind, pText),
            pLabel + ": the stored entry is now the dedupe key");
    }

    private static void ChronicleDedupe(string folder)
    {
        Kingdom kingdom;
        ReignRecord record = ReignKingdom(620, 6201, out kingdom);
        string text = ChronicleEvents.DisasterDroughtText();

        Check(ChronicleEvents.Register(kingdom, 250, ReignEvent.DISASTER, text), "first delivery registers");
        Check(!ChronicleEvents.Register(kingdom, 250, ReignEvent.DISASTER, text),
            "second delivery of the same entry is dropped");
        Equal(2, record.events.Count, "the duplicate leaves the ledger untouched");

        // 同年同类、开头不同，算另一条：去重只收「同一条」，不是「同一类」
        Check(ChronicleEvents.Register(kingdom, 250, ReignEvent.DISASTER, "大水，河溢，漂没城郭。"),
            "a different disaster in the same year still registers");
        Equal(3, record.events.Count, "the second disaster is a new entry");
    }

    /// <summary>
    /// 每条播报都整本重写账本会卡帧（长局账本能到 7MB），所以编年落盘有 1.5 秒合并窗口：
    /// 窗口内的一律只标脏，由帧边界的 FlushPending 整批写出，事件不丢。
    /// D183：写整份快照要上百毫秒，不能叠在分宗/即位这一刻，所以连窗口里的第一条也不当场写。
    /// 这里验证窗口与帧边界两段，再读文件验证「Flush 写诊断快照、正式档只在 Save 时写」。
    /// </summary>
    private static void ChronicleFlushCoalesced(string folder)
    {
        Kingdom kingdom;
        ReignKingdom(700, 7001, out kingdom);
        LineageLedger.Save(folder);
        // 自动诊断快照默认关（LineageLedger.AutoDiagnosticSnapshot，D185 的反面）：
        // 这条用例验的就是自动落盘这条路径，先把它打开。
        LineageLedger.AutoDiagnosticSnapshot = true;
        LineageLedger.ResetChronicleFlushClock();

        string diagnostic = LineageLedger.DiagnosticSnapshotPath;
        Check(!string.IsNullOrEmpty(diagnostic), "the diagnostic snapshot path resolves");
        string path = LedgerPath(folder);

        Check(ChronicleEvents.Register(kingdom, 250, ReignEvent.BUILD, ChronicleEvents.BuildPalaceText("章华观")),
            "first entry registers");
        Check(LineageLedger.ChronicleFlushPending, "the first entry waits for the frame boundary");
        Check(!SnapshotHas(diagnostic, "章华观"), "registering alone writes nothing");

        Check(ChronicleEvents.Register(kingdom, 250, ReignEvent.BUILD, ChronicleEvents.BuildPalaceText("姑苏台")),
            "second entry in the same window registers");
        Check(LineageLedger.ChronicleFlushPending, "the second entry joins the same pending batch");
        Check(!File.ReadAllText(path).Contains("姑苏台"), "held entry is not on disk yet");

        // 窗口已过期（时钟归零）：帧边界一次把整批写出。
        LineageLedger.FlushPending();
        Check(!LineageLedger.ChronicleFlushPending, "the frame boundary writes the whole batch");
        Check(SnapshotHas(diagnostic, "章华观") && SnapshotHas(diagnostic, "姑苏台"),
            "both held entries land in the diagnostic snapshot together");
        // Fix1：Flush 只写诊断快照；存档槽里的正式账本必须等存档动作（Save）才更新。
        Check(!File.ReadAllText(path).Contains("姑苏台"), "the frame boundary never writes the save slot");

        // 窗口内再来一条：帧边界不写，条目继续压着，等窗口过期或存档。
        Check(ChronicleEvents.Register(kingdom, 250, ReignEvent.DISASTER, ChronicleEvents.DisasterDroughtText()),
            "a third entry inside the window registers");
        LineageLedger.FlushPending();
        Check(LineageLedger.ChronicleFlushPending, "inside the window the frame boundary holds the batch");
        Check(!SnapshotHas(diagnostic, "大旱"), "nothing is written inside the window");

        LineageLedger.Flush();
        Check(!LineageLedger.ChronicleFlushPending, "flush clears the pending flag");
        Check(SnapshotHas(diagnostic, "大旱"), "flush writes the held entry");
        Check(!File.ReadAllText(path).Contains("大旱"), "flush never writes the save slot");

        LineageLedger.Save(folder);
        Check(File.ReadAllText(path).Contains("大旱"), "Save writes the held entry into the save slot");
    }

    private static bool SnapshotHas(string pDiagnostic, string pNeedle)
    {
        return !string.IsNullOrEmpty(pDiagnostic) && File.Exists(pDiagnostic)
            && File.ReadAllText(pDiagnostic).Contains(pNeedle);
    }

    private static void ChronicleHasEventYear(string folder)
    {
        Kingdom kingdom;
        ReignRecord record = ReignKingdom(621, 6211, out kingdom);
        Check(ChronicleEvents.Register(kingdom, 250, ReignEvent.BUILD, ChronicleEvents.BuildWallText("东鄙")),
            "event registers in the first year");
        Check(ChronicleEvents.Register(kingdom, 251, ReignEvent.BUILD, ChronicleEvents.BuildWallText("西鄙")),
            "event registers in the second year");

        Check(ChronicleEvents.HasEvent(kingdom, 250, ReignEvent.BUILD), "first year is found");
        Check(ChronicleEvents.HasEvent(kingdom, 251, ReignEvent.BUILD), "second year is found");
        Check(!ChronicleEvents.HasEvent(kingdom, 249, ReignEvent.BUILD), "a year before is not found");
        Check(!ChronicleEvents.HasEvent(kingdom, 252, ReignEvent.BUILD), "a year after is not found");
        Check(!ChronicleEvents.HasEvent(kingdom, 250, ReignEvent.LAW), "another kind is not found");
        Equal(3, record.events.Count, "two registered entries plus the accession");
    }

    /// <summary>每国每年每 kind 的准入上限：灾异 4 条，第 5 条同年被拒，次年恢复。</summary>
    private static void ChronicleYearlyCap(string folder)
    {
        Kingdom kingdom;
        ReignRecord record = ReignKingdom(630, 6301, out kingdom);

        for (int i = 1; i <= 4; i++)
        {
            Check(ChronicleEvents.Register(kingdom, 250, ReignEvent.DISASTER, "灾" + i + "。"),
                "disaster " + i + " is admitted");
        }
        Equal(5, record.events.Count, "accession plus four disasters");

        Check(!ChronicleEvents.Register(kingdom, 250, ReignEvent.DISASTER, "灾五。"),
            "the fifth disaster in the same year is refused");
        Equal(5, record.events.Count, "refused entry does not touch the ledger");

        Date.CurrentYear = 251;
        Check(ChronicleEvents.Register(kingdom, 251, ReignEvent.DISASTER, "灾五。"),
            "the next year opens a fresh quota");
        Equal(6, record.events.Count, "next-year entry is recorded");
    }

    private static void ChronicleMoveCapitalBypassesCap(string folder)
    {
        Kingdom kingdom;
        ReignRecord record = ReignKingdom(631, 6311, out kingdom);

        for (int i = 1; i <= 3; i++)
            Check(ChronicleEvents.Register(kingdom, 250, ReignEvent.BUILD, "起观" + i + "。"),
                "ordinary build " + i + " fills the yearly build cap");

        Check(!ChronicleEvents.Register(kingdom, 250, ReignEvent.BUILD, "起观四。"),
            "the fourth ordinary build in the same year is refused");
        int before = record.events.Count;

        Check(ChronicleEvents.Register(kingdom, 250, ReignEvent.BUILD, "自甲迁都乙。",
                ReignTag.MoveCapital),
            "a capital move is admitted even when the build cap is full");
        Equal(before + 1, record.events.Count, "the capital move reaches the ledger");
    }

    private static void ChronicleRejectsUnknownKing(string folder)
    {
        // 王位空悬：king 为空，宁可不记，也不能记到前一任名下
        Kingdom kingdom;
        ReignRecord record = ReignKingdom(622, 6221, out kingdom);
        kingdom.king = null;
        Check(!ChronicleEvents.Register(kingdom, 250, ReignEvent.DISASTER, "大旱，河渠尽涸。"),
            "no reigning king means no chronicle entry");
        Equal(1, record.events.Count, "the ledger is not written when the king is unknown");

        // 王位换人但账本还没记到新王：最后一任的 toId 对不上
        Actor unknown = Make(9999L, "未入账之王", age: 30);
        kingdom.king = unknown;
        Check(!ChronicleEvents.Register(kingdom, 250, ReignEvent.DISASTER, "大旱，河渠尽涸。"),
            "a king without a matching record is refused");
        Equal(1, record.events.Count, "the ledger is not written when the record does not match");

        // 空账本：连 TryGet 都取不到
        Kingdom empty = MakeKingdom(623);
        empty.data.kingID = 6231L;
        empty.king = Make(6231L, "空账本之王", age: 30);
        Check(!ChronicleEvents.Register(empty, 250, ReignEvent.DISASTER, "大旱，河渠尽涸。"),
            "an empty ledger refuses the entry");
        Check(!ChronicleEvents.HasEvent(empty, 250, ReignEvent.DISASTER), "an empty ledger has no event");

        // 空王国 / 空 kind / 空文本：一律 false，且不抛异常
        Check(!ChronicleEvents.Register((Kingdom)null, 250, ReignEvent.DISASTER, "大旱。"), "null kingdom is refused");
        Check(!ChronicleEvents.Register(kingdom, 250, string.Empty, "大旱。"), "empty kind is refused");
        Check(!ChronicleEvents.Register(kingdom, 250, ReignEvent.DISASTER, string.Empty), "empty text is refused");
        Equal(1, record.events.Count, "refused deliveries never touch the ledger");
    }

    private static void ChronicleNumberText(string folder)
    {
        Equal("七年", ChronicleEvents.YearText(7), "7 reads 七年");
        Equal("二十三年", ChronicleEvents.YearText(23), "23 reads 二十三年");
        Equal("一百年", ChronicleEvents.YearText(100), "100 reads 一百年");
        Equal("三百", ChronicleEvents.CountText(300), "300 reads 三百");
        Equal("一千零五", ChronicleEvents.CountText(1005), "1005 keeps the 零 gap");
        Equal("一万二千", ChronicleEvents.CountText(12000), "12000 reads 一万二千");
        Equal("零", ChronicleEvents.CountText(0), "0 reads 零");
        Equal("若干", ChronicleEvents.CountText(-3), "a negative count reads 若干");

        Equal("一万余", ChronicleEvents.ApproxCountText(12000), "12000 is about 一万余");
        Equal("三千余", ChronicleEvents.ApproxCountText(3000), "3000 is about 三千余");
        Equal("三百余", ChronicleEvents.ApproxCountText(300), "300 is about 三百余");
        Equal("七", ChronicleEvents.ApproxCountText(7), "small numbers stay exact");
    }

    private static void ChronicleTemplateScan(string folder)
    {
        List<string> texts = new List<string>
        {
            // 契约里已有的六类通用模板
            ChronicleEvents.DisasterText("大饥", "开仓赈之"),
            ChronicleEvents.BuildText("东鄙", 300),
            ChronicleEvents.DiplomacyText("和亲", "南越"),
            ChronicleEvents.RevoltText("宗室作乱", "讨平之"),
            ChronicleEvents.LawText("立嫡孙承业为嗣"),
            ChronicleEvents.PeopleText("民徙", 12000),
            // 扩充句式：每类至少两条，覆盖带名物与不带名物两种写法
            ChronicleEvents.DisasterFamineText("开仓赈之", 12000),
            ChronicleEvents.DisasterPlagueText(3000),
            ChronicleEvents.DisasterPlagueText(0),
            ChronicleEvents.DisasterVolcanoText("赤石"),
            ChronicleEvents.DisasterThunderText("太庙"),
            ChronicleEvents.DisasterDroughtText(),
            ChronicleEvents.DisasterFloodText("大河"),
            ChronicleEvents.BuildRoadText("国中", "边关"),
            ChronicleEvents.BuildPalaceText("章华观"),
            ChronicleEvents.BuildCanalText("南亩"),
            ChronicleEvents.BuildGranaryText("北仓"),
            ChronicleEvents.BuildWallText("东鄙"),
            ChronicleEvents.AllianceText("南越"),
            ChronicleEvents.MarriageText("北狄"),
            ChronicleEvents.PeaceText("西羌"),
            ChronicleEvents.TributeText("东夷"),
            ChronicleEvents.RebellionText("宗室"),
            ChronicleEvents.CivilWarText("其党"),
            ChronicleEvents.UsurpText("王莽"),
            ChronicleEvents.SeparatismText("蜀中"),
            ChronicleEvents.EntryText("宗子"),
            ChronicleEvents.AdoptionText("宗子", "先君"),
            ChronicleEvents.RestorationText("旧国"),
            ChronicleEvents.HeirText("刘据"),
            ChronicleEvents.MigrationText("东鄙", 12000),
            ChronicleEvents.MigrationText("东鄙", 0),
            ChronicleEvents.BoomText(3000),
            ChronicleEvents.BoomText(0),
            ChronicleEvents.ExileText(3000),
            ChronicleEvents.ExileText(0),
            // 空名物走回退词，同样必须是整句文言
            ChronicleEvents.DisasterVolcanoText(null),
            ChronicleEvents.BuildRoadText(null, null),
            ChronicleEvents.AllianceText(null),
            ChronicleEvents.AdoptionText(string.Empty, string.Empty),
            ChronicleEvents.SeparatismText(null)
        };

        for (int i = 0; i < texts.Count; i++)
        {
            string text = texts[i];
            Check(!string.IsNullOrEmpty(text), "template " + i + " writes a sentence");
            Check(text.EndsWith("。", StringComparison.Ordinal), "template " + i + " ends with a full stop: " + text);

            // 逐字扫，但一条文本只记一次断言：否则断言总数随句长膨胀，看不出用例真正的覆盖面
            bool hasDigit = false;
            bool hasAsciiStop = false;
            for (int c = 0; c < text.Length; c++)
            {
                char ch = text[c];
                if (ch >= '0' && ch <= '9') hasDigit = true;
                if (ch == '.') hasAsciiStop = true;
            }
            Check(!hasDigit, "template " + i + " has no Arabic digit: " + text);
            Check(!hasAsciiStop, "template " + i + " has no ASCII full stop: " + text);
        }
    }
}
#endif
