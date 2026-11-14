#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name;
using Chinese_Name.debug;
using Newtonsoft.Json.Linq;

namespace LedgerSim;

/// <summary>
/// 宗子任期表（D162）。玩家在意的是「这个族到底谁掌过、掌了几年」，而原版 past_chiefs
/// 只滚存 30 条、族灭后连族窗口都打不开，所以这张表必须自己站得住：
///   1. 每一次即位都留一任，交接时把上一任的终年补在交接那一年；
///   2. 摄理转正不是「换人」而是「换身份」，摄理那一任到此为止，合法任期另起一条；
///   3. 同一个人被重复 setChief（读档补设、国王复位）不重开任期，也不改起始年；
///   4. 独立文件落盘，与主账本同存同读；版本更高的档只读，绝不覆盖；
///   5. 族灭只闭任期、不删任期，导出照样能列出已亡族的宗子。
/// </summary>
internal static partial class Program
{
    private static (string Name, Action<string> Run)[] ChiefTermCases()
    {
        return new (string Name, Action<string> Run)[]
        {
            ("D162: every accession keeps its term and handover closes the previous one",
                ChiefTermsKeepEveryAccession),
            ("D162: an acting chief turning real closes the acting term instead of replacing it",
                ChiefTermsActingToChief),
            ("D162: repeated setChief for the same person does not reopen a term",
                ChiefTermsIdempotent),
            ("D162: chief terms round-trip through their own file",
                ChiefTermsRoundTrip),
            ("D162: a missing or newer chief file never invents or overwrites terms",
                ChiefTermsLegacy),
            ("D162: the export still lists the terms of a dead clan",
                ChiefTermsExportDeadClan)
        };
    }

    private static void ChiefTermsKeepEveryAccession(string folder)
    {
        ResetLedger();

        ClanChiefArchive.Record(7001L, "甲氏", 11L, "甲一", 1, "合法宗子", "首任");
        ClanChiefArchive.Record(7001L, "甲氏", 12L, "甲二", 20, "合法宗子", "子");

        IReadOnlyList<ClanChiefTerm> terms = ClanChiefArchive.Terms(7001L);
        Equal(2, terms.Count, "each accession is its own term");
        Equal(1, terms[0].startYear, "the first term starts at the accession year");
        Equal(20, terms[0].endYear, "the previous term ends where the next one starts");
        Equal("交接", terms[0].endReason, "a handover closes the previous term");
        Check(terms[1].Open, "the newest term stays open");
        Equal(2, ClanChiefArchive.TermCount, "both terms are in the world table");
        Equal(12L, ClanChiefArchive.Current(7001L).chiefId, "the open term is the current chief");
        Equal("子", terms[1].relation, "the relation word is stored verbatim");

        ClanChiefArchive.Close(7001L, 44, "族灭");
        Check(ClanChiefArchive.Current(7001L) == null, "closing leaves no open term");
        Equal(44, terms[1].endYear, "closing stamps the final year");
        Equal("族灭", terms[1].endReason, "closing stamps the reason");
        Equal(2, ClanChiefArchive.Terms(7001L).Count, "closing never drops terms");
    }

    private static void ChiefTermsActingToChief(string folder)
    {
        ResetLedger();

        ClanChiefArchive.Record(7002L, "乙氏", 21L, "乙一", 1, "摄理", string.Empty);
        ClanChiefArchive.Record(7002L, "乙氏", 21L, "乙一", 5, "合法宗子", "首任");

        IReadOnlyList<ClanChiefTerm> terms = ClanChiefArchive.Terms(7002L);
        Equal(2, terms.Count, "turning real opens a second term");
        Equal("摄理", terms[0].accession, "the acting term keeps its own accession kind");
        Equal(5, terms[0].endYear, "the acting term ends when the real term begins");
        Equal("转正", terms[0].endReason, "the acting term records why it ended");
        Equal("合法宗子", terms[1].accession, "the new term is a real chief");
        Check(terms[1].Open, "the real term is the open one");
        Equal(21L, ClanChiefArchive.Current(7002L).chiefId, "the same person is still in office");
    }

    private static void ChiefTermsIdempotent(string folder)
    {
        ResetLedger();

        ClanChiefArchive.Record(7003L, "丙氏", 31L, "丙一", 1, "合法宗子", string.Empty);
        ClanChiefArchive.Record(7003L, "丙氏", 31L, "丙一", 9, "合法宗子", string.Empty);
        ClanChiefArchive.Record(7003L, "丙氏", 31L, "丙一", 12, "合法宗子", "庶子");

        IReadOnlyList<ClanChiefTerm> terms = ClanChiefArchive.Terms(7003L);
        Equal(1, terms.Count, "the same person in the same role is one term");
        Equal(1, terms[0].startYear, "repeated setting never moves the start year");
        Equal("庶子", terms[0].relation, "a later relation fills the empty slot");
        Check(terms[0].Open, "the term stays open");
    }

    private static void ChiefTermsRoundTrip(string folder)
    {
        ResetLedger();

        ClanChiefArchive.Record(7004L, "丁氏", 41L, "丁一", 1, "合法宗子", "首任");
        ClanChiefArchive.Record(7004L, "丁氏", 42L, "丁二", 17, "合法宗子", "弟");
        ClanChiefArchive.Close(7004L, 30, "空位");

        Check(LineageLedger.Save(folder), "the ledger saves");
        string path = Path.Combine(folder, ClanChiefArchive.FILE_NAME);
        Check(File.Exists(path), "the chief table is its own file next to the ledger");

        ClanChiefArchive.Load(folder);
        IReadOnlyList<ClanChiefTerm> terms = ClanChiefArchive.Terms(7004L);
        Equal(2, terms.Count, "both terms survive the round trip");
        Equal("丁二", terms[1].chiefName, "chief names survive");
        Equal("弟", terms[1].relation, "relation words survive");
        Equal(30, terms[1].endYear, "the closing year survives");
        Equal("空位", terms[1].endReason, "the closing reason survives");
    }

    private static void ChiefTermsLegacy(string folder)
    {
        ResetLedger();

        // 没有文件：空表，不猜任何旧任期。
        ClanChiefArchive.Load(folder);
        Equal(0, ClanChiefArchive.TermCount, "a missing file loads as an empty table");
        Check(!ClanChiefArchive.HasClan(7005L), "no clan is invented from nothing");

        // 版本更高：只读，绝不覆盖更新版本模组写下的任期。
        string path = Path.Combine(folder, ClanChiefArchive.FILE_NAME);
        File.WriteAllText(path, "{\"version\":99,\"terms\":[\n" +
            "{\"clanId\":7005,\"chiefId\":51,\"chiefName\":\"戊一\",\"startYear\":3,\"endYear\":-1}\n]}");
        ClanChiefArchive.Load(folder);
        Equal(0, ClanChiefArchive.TermCount, "a newer file is refused, not half-read");
        Check(!ClanChiefArchive.Save(folder), "a newer file is never overwritten");
        Equal(99, JObject.Parse(File.ReadAllText(path)).Value<int>("version"),
            "the newer file keeps its version on disk");

        // 只读路径本来就是靠告警告诉玩家的，这两条是本用例故意触发的，不算告警回归。
        ModClass.Warnings.Clear();
    }

    private static void ChiefTermsExportDeadClan(string folder)
    {
        ResetLedger();

        Clan clan = MakeClan(7006L, "己氏", 61L, "己一");
        LineageLedger.EnsureClan(clan, 61L, "己一", true);
        ClanChiefArchive.Record(7006L, "己氏", 61L, "己一", 1, "合法宗子", "首任");
        ClanChiefArchive.Record(7006L, "己氏", 62L, "己二", 9, "合法宗子", "子");
        LineageLedger.CloseClan(clan, ClanEndKind.Extinct);

        string text = ClanChiefExport.Build();
        Check(text.Contains("己氏"), "the export includes the clan");
        Check(text.Contains("已亡"), "the export marks the clan as ended");
        Check(text.Contains("己二"), "the export includes the last chief");
        Check(text.Contains("第 9 年"), "the export keeps the accession year");
        Check(text.Contains("子"), "the export keeps the relation word");
        Check(!text.Contains("宗子 0 任"), "a clan with terms is not reported as empty");
    }

    private static void ResetLedger()
    {
        LineageLedger.Reset();
        World.world = new World();
        LineageLedger.FinishWorldChange();
    }
}
#endif
