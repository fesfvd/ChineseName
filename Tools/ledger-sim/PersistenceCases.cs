#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Chinese_Name;
using Chinese_Name.debug;
using Chinese_Name.utils;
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
        yield return ("Fix1: a failed Save keeps the folder and the old slot untouched",
            FailedSaveKeepsOldSlot);
        yield return ("Fix1: saving to another slot leaves the first slot alone",
            SaveToAnotherSlot);
        yield return ("T-20261113-002: every Save keeps exactly the previous generation in .bak",
            SaveKeepsPreviousGeneration);
        yield return ("T-20261113-002: a ledger from a newer module version is refused and never overwritten",
            NewerVersionIsRefused);
        yield return ("T-20261113-002: an unparsable ledger is quarantined and later Saves are blocked",
            CorruptLedgerIsQuarantined);
        yield return ("T-20261113-002: a missing ledger is restored from .bak before loading",
            MissingLedgerRestoresFromBackup);
        yield return ("T-20261113-003: a save is only accepted when map.wbox actually advanced",
            SaveStampRejectsUnwrittenSave);
        yield return ("T-20261113-009: autosaves judge map.wbax, manual saves judge map.wbox",
            SaveStampUsesTheCompressionBranch);
        yield return ("T-20261113-009: an empty-shell ledger is quarantined and stays read-only",
            EmptyShellLedgerIsQuarantined);
    }

    /// <summary>
    /// 章程 A4：原版写盘失败仍返回 SavedMap，所以判据改看 map.wbox。
    /// 这里直接测纯逻辑判据（补丁层不进 ledger-sim），覆盖：未变 / mtime 前进 / mtime 倒退 /
    /// 仅长度变化 / 文件不存在。
    /// </summary>
    private static void SaveStampRejectsUnwrittenSave(string folder)
    {
        SaveFileStamp before = new SaveFileStamp(true, 1024L, 1000L);

        Check(!SaveFileStampCore.WrittenAfter(before, new SaveFileStamp(true, 1024L, 1000L)),
            "an unchanged map.wbox means the save did not land");
        Check(SaveFileStampCore.WrittenAfter(before, new SaveFileStamp(true, 1024L, 2000L)),
            "a newer mtime means the save landed");
        Check(SaveFileStampCore.WrittenAfter(before, new SaveFileStamp(true, 2048L, 1000L)),
            "a changed length means the save landed");
        Check(SaveFileStampCore.WrittenAfter(before, new SaveFileStamp(true, 1024L, 900L)),
            "an mtime that moved backwards still means the map was rewritten");
        Check(!SaveFileStampCore.WrittenAfter(before, new SaveFileStamp(false, 0L, 0L)),
            "a missing map.wbox never counts as a successful save");
        Check(SaveFileStampCore.WrittenAfter(new SaveFileStamp(false, 0L, 0L),
                new SaveFileStamp(true, 10L, 1L)),
            "the first save into an empty slot counts as written");
        Check(!SaveFileStampCore.WrittenAfter(new SaveFileStamp(false, 0L, 0L),
                new SaveFileStamp(false, 0L, 0L)),
            "no map before and no map after is still not a save");
    }

    /// <summary>
    /// 原版 saveMapData 的 pCompress 分支：true 写 map.wbox，false（自动存档）写 map.wbax。
    /// 补丁必须按同一次调用的 pCompress 取文件，否则 autosave 槽永远判「未写入」。
    /// </summary>
    private static void SaveStampUsesTheCompressionBranch(string folder)
    {
        Check(SaveFileStampCore.MapFileName(true) == "map.wbox",
            "compressed saves judge map.wbox");
        Check(SaveFileStampCore.MapFileName(false) == "map.wbax",
            "autosaves judge map.wbax");
        Check(SaveFileStampCore.MapFileName(true) != SaveFileStampCore.MapFileName(false),
            "the two save branches never share one file name");
    }

    /// <summary>
    /// 空壳 JSON（`{}` 或 `null`）不是合法账本：没有 version、没有 nodes。
    /// 必须按坏档隔离并保持只读，不能让空账本在下一次存档覆盖原文件。
    /// </summary>
    private static void EmptyShellLedgerIsQuarantined(string folder)
    {
        string path = LedgerPath(folder);
        File.WriteAllText(path, "{}");
        byte[] broken = File.ReadAllBytes(path);

        ModClass.Warnings.Clear();
        Reload(folder);
        Check(LineageLedger.ReadOnly, "an empty shell puts the archive in read-only mode");
        Equal(0, LineageLedger.Graph.Count, "an empty shell loads nothing");
        Check(!File.Exists(path), "the empty shell is moved out of the way");

        string[] quarantined = System.IO.Directory.GetFiles(folder, LineageLedger.FILE_NAME + ".bad.*");
        Equal(1, quarantined.Length, "the empty shell leaves exactly one .bad copy");
        Check(SameBytes(broken, File.ReadAllBytes(quarantined[0])),
            "the .bad copy keeps the original bytes for manual recovery");

        LineageLedger.Touch(Make(9201, "空壳之后的人"));
        LineageLedger.Save(folder);
        Check(!File.Exists(path), "a read-only archive does not write into the empty-shell slot");
        ModClass.Warnings.Clear();
    }

    /// <summary>
    /// 章程不变量 1 的崩溃窗口收口：正档缺失、.bak 还在，说明上次写盘死在
    /// 「删了正档、还没改名」之间。Load 必须先用备份还原，而不是当作「没有账本」。
    /// </summary>
    private static void MissingLedgerRestoresFromBackup(string folder)
    {
        Date.CurrentYear = 800;
        LineageLedger.Touch(Make(2801, "备份里的一代"));
        LineageLedger.Save(folder);
        byte[] first = File.ReadAllBytes(LedgerPath(folder));

        Date.CurrentYear = 850;
        LineageLedger.Touch(Make(2802, "正档里的一代"));
        LineageLedger.Save(folder);

        string path = LedgerPath(folder);
        string backup = OwnedSandbox.Current.RequireOwned(path + LineageLedger.BACKUP_SUFFIX);
        Check(File.Exists(backup), "the previous generation exists before the crash window");
        File.Delete(path);
        Check(!File.Exists(path), "the crash window leaves the active ledger missing");

        Reload(folder);
        Check(File.Exists(path), "Load restores the missing active ledger from .bak");
        Check(SameBytes(first, File.ReadAllBytes(path)), "the restored ledger is the previous generation");
        Check(LineageLedger.Graph.Contains(2801), "the restored ledger carries its own generation");
        // 还原是有意为之的恢复路径，会写一条提示；清掉以免触发用例尾部的「无警告」断言。
        ModClass.Warnings.Clear();
    }

    /// <summary>
    /// 章程不变量 1：正式档要么完整、要么保持上一代。每次 Save 前把旧正档复制成 .bak，
    /// 只留一代：第二次 Save 之后 .bak 必须等于第一次的内容，而不是更早的。
    /// </summary>
    private static void SaveKeepsPreviousGeneration(string folder)
    {
        Date.CurrentYear = 600;
        LineageLedger.Touch(Make(2701, "第一代"));
        LineageLedger.Save(folder);

        string path = LedgerPath(folder);
        string backup = OwnedSandbox.Current.RequireOwned(path + LineageLedger.BACKUP_SUFFIX);
        byte[] first = File.ReadAllBytes(path);
        Check(!File.Exists(backup), "the very first Save has no previous generation to back up");

        Date.CurrentYear = 650;
        LineageLedger.Touch(Make(2702, "第二代"));
        LineageLedger.Save(folder);
        Check(File.Exists(backup), "the second Save writes a .bak");
        Check(SameBytes(first, File.ReadAllBytes(backup)), "the .bak holds exactly the first generation");

        byte[] second = File.ReadAllBytes(path);
        Check(!SameBytes(first, second), "the active ledger advanced past the first generation");

        Date.CurrentYear = 700;
        LineageLedger.Touch(Make(2703, "第三代"));
        LineageLedger.Save(folder);
        Check(SameBytes(second, File.ReadAllBytes(backup)), "the .bak keeps only one generation back");

        // .bak 不是正文：读档读的是正档（含第一、二、三代），不会只拿到 .bak 的第二代快照。
        Reload(folder);
        Check(LineageLedger.Graph.Contains(2703), "reload reads the active ledger, not the .bak");
        Check(LineageLedger.Graph.Contains(2701), "the active ledger still carries its full history");
    }

    /// <summary>
    /// 章程不变量 2：读到更高版本必须拒绝装载、并且不许写回覆盖。
    /// 用一个 version = FILE_VERSION + 1 的最小合法档模拟「新版模组存下的档」。
    /// </summary>
    private static void NewerVersionIsRefused(string folder)
    {
        string path = LedgerPath(folder);
        int newer = LineageLedger.FILE_VERSION + 1;
        File.WriteAllText(path,
            "{\"version\":" + newer + ",\"nextReignId\":1,\"nodes\":{\"9001\":{\"id\":9001,\"name\":\"未来的人\"}}}");
        byte[] original = File.ReadAllBytes(path);

        ModClass.Warnings.Clear();
        Reload(folder);
        Equal(newer, LineageLedger.ForeignVersion, "the newer version is remembered");
        Check(LineageLedger.ReadOnly, "a newer ledger puts the archive in read-only mode");
        Equal(0, LineageLedger.Graph.Count, "a newer ledger is not loaded");
        Check(ModClass.Warnings.Count > 0, "refusing a newer ledger is reported");
        ModClass.Warnings.Clear();

        LineageLedger.Touch(Make(9002, "本版的人"));
        LineageLedger.Save(folder);
        Check(SameBytes(original, File.ReadAllBytes(path)),
            "a read-only archive never overwrites the newer ledger");
        Check(ModClass.Warnings.Count > 0, "the blocked Save is reported");
        ModClass.Warnings.Clear();
    }

    /// <summary>
    /// 章程不变量 1 的另一半：坏档必须留证（改名 .bad），并且本轮不许再写回该槽。
    /// </summary>
    private static void CorruptLedgerIsQuarantined(string folder)
    {
        string path = LedgerPath(folder);
        File.WriteAllText(path, "{\"version\":14,\"nodes\":{\"1\":{\"id\":1,");
        byte[] broken = File.ReadAllBytes(path);

        ModClass.Warnings.Clear();
        Reload(folder);
        Check(LineageLedger.ReadOnly, "a quarantined load puts the archive in read-only mode");
        Equal(0, LineageLedger.Graph.Count, "a corrupt ledger loads nothing");
        Check(!File.Exists(path), "the corrupt file is moved out of the way");

        string[] quarantined = System.IO.Directory.GetFiles(folder, LineageLedger.FILE_NAME + ".bad.*");
        Equal(1, quarantined.Length, "the corrupt file leaves exactly one .bad copy");
        Check(SameBytes(broken, File.ReadAllBytes(quarantined[0])),
            "the .bad copy keeps the original bytes for manual recovery");

        LineageLedger.Touch(Make(9101, "坏档之后的人"));
        LineageLedger.Save(folder);
        Check(!File.Exists(path), "a read-only archive does not create a new ledger in the broken slot");
        Check(SameBytes(broken, File.ReadAllBytes(quarantined[0])), "the .bad copy is untouched by the blocked Save");
        ModClass.Warnings.Clear();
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

    /// <summary>
    /// 写失败不能改 _folder、也不能动旧槽：Save 只在 WriteTo 成功后才认这个槽。
    /// 用一个「已经是文件」的路径冒充存档目录，让 CreateDirectory 抛错。
    /// </summary>
    private static void FailedSaveKeepsOldSlot(string folder)
    {
        Date.CurrentYear = 400;
        LineageLedger.Touch(Make(2501, "甲槽的人"));
        LineageLedger.Save(folder);

        string slot = LedgerPath(folder);
        byte[] saved = File.ReadAllBytes(slot);
        string folderBefore = LineageLedger.Folder;
        Check(string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),
                Path.TrimEndingDirectorySeparator(folderBefore), StringComparison.OrdinalIgnoreCase),
            "a successful Save points the folder at the slot");

        string blocked = Path.Combine(folder, "blocked-slot");
        File.WriteAllText(blocked, "not a directory");
        LineageLedger.Touch(Make(2502, "写失败时的人"));
        LineageLedger.Save(blocked);
        Check(ModClass.Warnings.Count > 0, "a failed Save reports a warning");
        ModClass.Warnings.Clear();

        Check(string.Equals(Path.TrimEndingDirectorySeparator(folderBefore),
                Path.TrimEndingDirectorySeparator(LineageLedger.Folder), StringComparison.OrdinalIgnoreCase),
            "a failed Save keeps the previous folder");
        Check(SameBytes(saved, File.ReadAllBytes(slot)), "a failed Save leaves the old slot untouched");
        Check(!File.Exists(Path.Combine(blocked, LineageLedger.FILE_NAME)),
            "a failed Save creates no ledger under the blocked path");
    }

    /// <summary>
    /// 换槽保存（save-as）：写新槽后 _folder 指向新槽，旧槽一个字节不动；
    /// 旧槽里的人不会因新槽的写入而消失，新槽的人也不会倒灌进旧槽。
    /// </summary>
    private static void SaveToAnotherSlot(string folder)
    {
        Date.CurrentYear = 500;
        LineageLedger.Touch(Make(2601, "旧槽的人"));
        LineageLedger.Save(folder);
        byte[] oldSlot = File.ReadAllBytes(LedgerPath(folder));

        string other = Path.Combine(folder, "second-slot");
        Date.CurrentYear = 550;
        LineageLedger.Touch(Make(2602, "新槽的人"));
        LineageLedger.Save(other);

        Check(File.Exists(Path.Combine(other, LineageLedger.FILE_NAME)), "the second slot receives the ledger");
        Check(SameBytes(oldSlot, File.ReadAllBytes(LedgerPath(folder))),
            "saving elsewhere leaves the first slot alone");
        Check(string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(other)),
                Path.TrimEndingDirectorySeparator(LineageLedger.Folder), StringComparison.OrdinalIgnoreCase),
            "the folder follows the slot just written");

        Reload(other);
        Check(LineageLedger.Graph.Contains(2602), "the second slot carries the later person");
        Reload(folder);
        Check(LineageLedger.Graph.Contains(2601), "the first slot still carries its own person");
        Check(!LineageLedger.Graph.Contains(2602), "the first slot did not inherit the later person");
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
