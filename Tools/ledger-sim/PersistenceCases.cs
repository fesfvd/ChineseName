#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Chinese_Name.debug;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// Fix1：账本中途写盘污染存档。三条硬规矩：
    ///   1. 存档目录的 cn_lineage_ledger.json 只由存档动作（Save，经 after_save_world）写；
    ///   2. 运行期 Flush 只写 persistentDataPath 下的诊断快照，绝不碰存档目录；
    ///   3. 诊断快照与导出快照都取「当前内存账本」，不是存档文件。
    /// 用例读真实文件字节与 mtime，不靠日志或内存状态推断。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> PersistenceCases()
    {
        yield return ("Fix1: Load then repeated Flush leaves the save-slot ledger untouched",
            FlushLeavesSaveFileUntouched);
        yield return ("Fix1: replaying an old slot keeps the ledger at that slot's state",
            ReplayOldSlotStaysOld);
        yield return ("Fix1: Flush writes a parseable diagnostic snapshot under persistentDataPath",
            FlushWritesDiagnosticSnapshot);
        yield return ("Fix1: the raw export snapshots live memory instead of copying the save file",
            ExportRawUsesLiveLedger);
    }

    /// <summary>
    /// 存档槽里的账本只反映「最后一次存档」。读档后继续玩、Flush 多次，存档文件必须
    /// 一个字节都不动（内容与 mtime），否则重读同槽会把账本停在更晚的年份。
    /// 顺带证明 Flush 自身幂等，以及 Load 不读诊断快照。
    /// </summary>
    private static void FlushLeavesSaveFileUntouched(string folder)
    {
        Date.CurrentYear = 100;
        LineageLedger.Touch(Make(2101, "存档时的人"));
        LineageLedger.Save(folder);

        string path = LedgerPath(folder);
        byte[] firstSave = File.ReadAllBytes(path);

        // Save 幂等：同一份内存再存一次，字节完全一致（落盘不是追加式）。
        LineageLedger.Save(folder);
        Check(SameBytes(firstSave, File.ReadAllBytes(path)), "a repeated Save rewrites identical bytes");

        byte[] saved = File.ReadAllBytes(path);
        DateTime savedWrite = File.GetLastWriteTimeUtc(path);

        // 读档后玩到 150 年：只是内存前进，Flush 只该写诊断快照。
        Reload(folder);
        Date.CurrentYear = 150;
        LineageLedger.Touch(Make(2102, "读档后又玩了一阵的人"));
        LineageLedger.Flush();

        string diagnostic = LineageLedger.DiagnosticSnapshotPath;
        Check(!string.IsNullOrEmpty(diagnostic), "the diagnostic path resolves");
        string ownedDiagnostic = OwnedSandbox.Current.RequireOwned(diagnostic);
        Check(File.Exists(ownedDiagnostic), "Flush writes the diagnostic snapshot");
        byte[] firstDiagnostic = File.ReadAllBytes(ownedDiagnostic);

        LineageLedger.Flush();
        LineageLedger.Flush();

        Check(SameBytes(firstDiagnostic, File.ReadAllBytes(ownedDiagnostic)),
            "repeated Flush rewrites identical diagnostic bytes");
        Check(SameBytes(saved, File.ReadAllBytes(path)), "Flush never touches the save-slot ledger");
        Equal(savedWrite, File.GetLastWriteTimeUtc(path), "the save-slot file keeps its mtime");

        // 诊断快照里有 2102，但它不在存档里：Load 只能读出存档槽的人。
        Reload(folder);
        Check(LineageLedger.Graph.Contains(2101), "reload restores the saved person");
        Check(!LineageLedger.Graph.Contains(2102), "Load never reads the diagnostic snapshot");
    }

    /// <summary>
    /// 最坏情形原样复现：读 100 年的槽 → 玩到 150 年不存档 → Flush → 重读同槽。
    /// 账本必须仍是该槽的 100 年状态：不出现第二任王，弃线人物不进图。
    /// </summary>
    private static void ReplayOldSlotStaysOld(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(810);
        Actor firstKing = Make(8101, "百年的王", age: 40);
        LineageLedger.RecordAccession(kingdom, -1, string.Empty, firstKing, false);
        LineageLedger.Save(folder);

        string path = LedgerPath(folder);
        byte[] savedAtHundred = File.ReadAllBytes(path);

        // 没存档继续玩到 150 年：内存里换了一位王、又多了一个人。
        Date.CurrentYear = 150;
        Actor nextKing = Make(8102, "百五年的王", age: 40);
        LineageLedger.RecordAccession(kingdom, 8101, "百年的王", nextKing, false);
        LineageLedger.Touch(Make(8103, "弃线的人"));

        Check(SameBytes(savedAtHundred, File.ReadAllBytes(path)),
            "playing on never rewrites the save slot");
        Check(!File.ReadAllText(path).Contains("百五年的王"),
            "the save slot still holds the 100-year state");

        LineageLedger.Flush();
        LineageLedger.Flush();
        Check(SameBytes(savedAtHundred, File.ReadAllBytes(path)),
            "Flush keeps the save slot at its own year");

        Reload(folder);
        KingdomLedger ledger;
        Check(LineageLedger.TryGet(810, out ledger), "reload finds the kingdom ledger");
        Equal(1, ledger.records.Count, "the abandoned timeline adds no record");
        Equal(8101L, ledger.records[0].toId, "the slot keeps its own king");
        Check(ledger.records[0].reignEndYear < 0, "the saved reign is still open");
        Check(!LineageLedger.Graph.Contains(8102), "a king from the abandoned timeline is not in the graph");
        Check(!LineageLedger.Graph.Contains(8103), "an abandoned person is not in the graph");
    }

    /// <summary>
    /// Flush 的去处必须是 persistentDataPath 下的独立目录：可解析、带当前版本号与
    /// 当前内存的人；而且不能顺手在存档目录里建出账本。
    /// </summary>
    private static void FlushWritesDiagnosticSnapshot(string folder)
    {
        Date.CurrentYear = 200;
        LineageLedger.Touch(Make(2301, "诊断快照甲"));
        Check(!File.Exists(Path.Combine(folder, LineageLedger.FILE_NAME)),
            "a flush-only session has no save-slot ledger yet");

        LineageLedger.Flush();

        string path = LineageLedger.DiagnosticSnapshotPath;
        Check(!string.IsNullOrEmpty(path), "the diagnostic path resolves");
        // RequireOwned 同时证明「路径没有跑出 persistentDataPath」：越界会抛。
        string owned = OwnedSandbox.Current.RequireOwned(path);
        Check(File.Exists(owned), "the diagnostic snapshot exists on disk");

        string persistent = Path.GetFullPath(Application.persistentDataPath);
        Check(owned.StartsWith(persistent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
            "the snapshot lives under persistentDataPath: " + owned);
        Check(!owned.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase),
            "the snapshot is outside the save folder: " + owned);
        Check(!File.Exists(Path.Combine(folder, LineageLedger.FILE_NAME)),
            "Flush still leaves the save folder untouched");

        // 先用 System.Text.Json 独立验语法，再用 JObject 读字段（与生产反序列化同库）。
        using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(owned)))
        {
            Check(document.RootElement.ValueKind == JsonValueKind.Object, "the snapshot is a JSON object");
            Equal(LineageLedger.FILE_VERSION,
                document.RootElement.GetProperty("version").GetInt32(), "the snapshot keeps FILE_VERSION");
        }

        JObject json = JObject.Parse(File.ReadAllText(owned));
        JToken node = json["nodes"] == null ? null : json["nodes"]["2301"];
        Check(node != null, "the snapshot carries the live person");
        Equal("诊断快照甲", (string)node["name"], "the snapshot carries the live name");
    }

    /// <summary>
    /// 原始账本导出取当前内存，不复制存档文件：导出时应带上「存档之后才出生/才改名」的数据，
    /// 同时不得把导出动作写回存档目录。
    /// </summary>
    private static void ExportRawUsesLiveLedger(string folder)
    {
        Date.CurrentYear = 300;
        LineageLedger.Touch(Make(2401, "存档时的人"));
        LineageLedger.Save(folder);

        string slot = LedgerPath(folder);
        Check(!File.ReadAllText(slot).Contains("内存最新版"),
            "the save slot predates the newest in-memory person");

        LineageLedger.Touch(Make(2402, "内存最新版"));

        string root;
        int files;
        Check(ExportRun.ExportAll(out root, out files), "export all succeeds");
        string raw = OwnedSandbox.Current.RequireOwned(
            Path.Combine(root, ExportCenter.Kind.Raw, LineageLedger.FILE_NAME));
        Check(File.Exists(raw), "the export writes the raw ledger file");

        string body = File.ReadAllText(raw).TrimStart('\uFEFF');
        Check(body.Contains("内存最新版"), "the exported ledger is the live in-memory one");
        Check(body.Contains("存档时的人"), "the exported ledger keeps older saved people too");
        Check(!File.ReadAllText(slot).Contains("内存最新版"),
            "exporting does not write the save slot");
    }

    /// <summary>逐字节比较：mtime 之外，内容一个字节不同就算写过了。</summary>
    private static bool SameBytes(byte[] pExpected, byte[] pActual)
    {
        if (pExpected == null || pActual == null) return false;
        if (pExpected.Length != pActual.Length) return false;
        for (int i = 0; i < pExpected.Length; i++)
            if (pExpected[i] != pActual[i]) return false;
        return true;
    }
}
#endif
