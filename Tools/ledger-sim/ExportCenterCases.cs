#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Chinese_Name;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>动作目录名：存档N_yyyyMMdd-HHmmss，撞名时只允许追加 _2、_3…</summary>
    private static readonly Regex ActionRootPattern =
        new Regex("^(存档[0-9]+|未存档)_[0-9]{8}-[0-9]{6}(_[0-9]+)?$", RegexOptions.CultureInvariant);

    /// <summary>
    /// D110 导出体系：目录分类、命名规则、索引与清单同源。
    /// 只证明「文件落在规定位置、内容与账本一致」，不证明游戏内按钮接线。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> ExportCenterCases()
    {
        yield return ("D110：整档导出按分类落地，索引与清单同源", ExportAllLayout);
        yield return ("D110：每次导出动作独占时间戳目录，连导两次不覆盖", ExportActionsNeverOverwrite);
        yield return ("D110：模组目录不可写时回退持久化目录并报告真实路径", ExportFallsBackWhenModFolderUnwritable);
        yield return ("D110：命名规则唯一，年份与扩展名只有一处决定", ExportNamingRules);
        yield return ("D146：同名异国的国史/本纪不互相覆盖，索引文件数等于磁盘件数", ExportSameNameCountriesKeepBothFiles);
        yield return ("D146：动作内撞名按「始祖→国 id→序号」逐级让位", ExportUniqueNameLadder);
    }

    private static void ExportAllLayout(string folder)
    {
        Date.CurrentYear = 300;
        PolityKingdom(870, 8701, 8702, "陈", 200, 250);
        LineageLedger.RecordCountryFounded(871, "卫", 260, "始封");
        LineageLedger.Save(folder);
        Date.CurrentYear = 300;

        string root;
        int files;
        Check(ExportRun.ExportAll(out root, out files), "export all succeeds");
        string owned = OwnedSandbox.Current.RequireOwned(root);
        Check(files >= 6, "the run counts what it wrote: " + files);

        // 落点：<模组声明目录>/导出/存档N_yyyyMMdd-HHmmss/，真实路径回写给界面。
        Check(Directory.Exists(owned), "the action root exists on disk");
        Check(ActionRootPattern.IsMatch(Path.GetFileName(root)),
            "action root is named 存档N_yyyyMMdd-HHmmss: " + root);
        string modFolder = ModClass.Instance.GetDeclaration().FolderPath;
        Equal(ExportFold(Path.Combine(modFolder, ExportCenter.ROOT_NAME)),
            ExportFold(Path.GetDirectoryName(root) ?? string.Empty),
            "the action root sits under the mod folder's 导出 directory");
        Check(!ExportCenter.UsedFallback, "a writable mod folder needs no fallback");
        Equal(root, ExportCenter.LastRoot, "LastRoot reports the root actually written");

        string index = Path.Combine(owned, ExportCenter.INDEX_FILE);
        Check(File.Exists(index), "index file exists");
        string indexBody = File.ReadAllText(index).TrimStart('\uFEFF');
        Check(indexBody.Contains(ExportCenter.Kind.Overview) && indexBody.Contains(ExportCenter.Kind.Tables),
            "index lists the categories");
        Check(indexBody.Contains("政体表"), "index lists the tables");
        Check(indexBody.Contains("体例："), "index states the format rules");
        Check(indexBody.Contains("导出目录：" + owned), "index records the real export path");

        string manifest = File.ReadAllText(Path.Combine(owned, ExportCenter.MANIFEST_FILE));
        Check(manifest.Contains("\"kind\"") && manifest.Contains("政体表"), "manifest is machine readable");

        string overview = Path.Combine(owned, ExportCenter.Kind.Overview,
            ExportCenter.FileName("世界总览", 300, "txt"));
        Check(File.Exists(overview), "overview is written under its category");
        string overviewBody = File.ReadAllText(overview).TrimStart('\uFEFF');
        Check(overviewBody.Contains("三百年"), "overview carries the year");
        Check(overviewBody.Contains("存续之国") && overviewBody.Contains("陈"),
            "overview lists living countries");

        // 世界全史（D142）：独立分类、独立文件，正文与全史窗同源。
        string worldChronicle = Path.Combine(owned, ExportCenter.Kind.World,
            ExportCenter.FileName("世界全史", 300, "txt"));
        Check(File.Exists(worldChronicle), "world chronicle is written under its own category");
        string worldBody = File.ReadAllText(worldChronicle).TrimStart('\uFEFF');
        Check(worldBody.Contains("卫立国。"), "world chronicle carries founding lines");

        // 国史：陈两朝两件（带朝次）+ 卫一件。
        string[] histories = Directory.GetFiles(Path.Combine(owned, ExportCenter.Kind.History));
        Equal(3, histories.Length, "one history file per polity");
        Check(Array.Exists(histories, p => p.Contains("第1朝"))
              && Array.Exists(histories, p => p.Contains("第2朝")),
            "dynasty suffixes keep the two 陈 histories apart");

        Equal(1, Directory.GetFiles(Path.Combine(owned, ExportCenter.Kind.Chronicle)).Length,
            "only countries with a reign list get a chronicle");

        string polityCsv = File.ReadAllText(Path.Combine(owned, ExportCenter.Kind.Tables,
            ExportCenter.FileName("政体表", 300, "csv"))).TrimStart('\uFEFF');
        Equal(4, CountLines(polityCsv), "header plus three polities");
        Check(polityCsv.StartsWith("国id,国名,朝次", StringComparison.Ordinal),
            "polity table starts with a stable header");

        // Fix1：原始账本是当前内存的序列化快照，不是存档目录文件的复制。
        Check(File.Exists(Path.Combine(owned, ExportCenter.Kind.Raw, LineageLedger.FILE_NAME)),
            "the live ledger snapshot is written into the export root");
        Check(indexBody.Contains(ExportCenter.Kind.Raw), "index lists the raw ledger snapshot");
        Check(manifest.Contains("原始账本"), "manifest lists the raw ledger snapshot");
        Check(!File.Exists(Path.Combine(ExportFold(folder), LineageLedger.FILE_NAME + ".bak")),
            "export leaves no stray files behind");
    }

    /// <summary>
    /// 每次导出动作一个目录：连导两次得到两个目录，旧目录一个字节都不动；
    /// 同一秒撞名时只追加 _2、_3…，绝不覆盖既有目录（用预先占住的同名目录验证）。
    /// </summary>
    private static void ExportActionsNeverOverwrite(string folder)
    {
        SaveManager.currentSlot = 0;
        Date.CurrentYear = 300;
        LineageLedger.Save(folder);

        string firstRoot;
        int files;
        Check(ExportRun.ExportAll(out firstRoot, out files), "first export succeeds");
        string firstOwned = OwnedSandbox.Current.RequireOwned(firstRoot);
        Check(Directory.Exists(firstOwned), "the first action root exists");

        string secondRoot;
        Check(ExportRun.ExportAll(out secondRoot, out files), "second export succeeds");
        string secondOwned = OwnedSandbox.Current.RequireOwned(secondRoot);
        Check(Directory.Exists(secondOwned), "the second action root exists");
        Check(firstRoot != secondRoot, "a second export never reuses the first action root");
        Check(ActionRootPattern.IsMatch(Path.GetFileName(firstRoot))
              && ActionRootPattern.IsMatch(Path.GetFileName(secondRoot)),
            "both action roots keep the timestamp naming");

        // 旧目录必须原样保留：索引与原始账本都还在。
        Check(File.Exists(Path.Combine(firstOwned, ExportCenter.INDEX_FILE)),
            "the first export keeps its index");
        Check(File.Exists(Path.Combine(firstOwned, ExportCenter.Kind.Raw, LineageLedger.FILE_NAME)),
            "the first export keeps its files");
        Check(File.Exists(Path.Combine(secondOwned, ExportCenter.INDEX_FILE)),
            "the second export writes its own index");
        Equal(secondRoot, ExportCenter.Root(), "Root stays cached for the finished action");
        Equal(secondRoot, ExportCenter.LastRoot, "LastRoot follows the latest action");

        // 存档号进目录名：存过档用「存档N」，没存过用「未存档」。
        SaveManager.currentSlot = 7;
        ExportCenter.BeginRun();
        string slotRoot = ExportCenter.Root();
        SaveManager.currentSlot = 0;
        Check(slotRoot != null && Path.GetFileName(slotRoot).StartsWith("存档7_", StringComparison.Ordinal),
            "a save slot names the action folder: " + slotRoot);

        // 预先占住一个必然出现的动作目录名：同秒导出只能落到 _2，绝不覆盖既有目录。
        // 用独立的存档号 42，避开本用例前面已经建过的「未存档 / 存档7」目录；跨秒边界重试即可。
        SaveManager.currentSlot = 42;
        string exportBase = Path.GetDirectoryName(firstRoot) ?? string.Empty;
        bool bumped = false;
        for (int attempt = 0; attempt < 4 && !bumped; attempt++)
        {
            string stem = "存档42_" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            Directory.CreateDirectory(OwnedSandbox.Current.RequireOwned(Path.Combine(exportBase, stem)));
            ExportCenter.BeginRun();
            string root = ExportCenter.Root();
            // 跨秒会让时间戳自然变化，重算一次即可（极罕见）。
            bumped = root != null && Path.GetFileName(root) == stem + "_2";
        }
        SaveManager.currentSlot = 0;
        Check(bumped, "a colliding action folder is bumped to _2 instead of overwritten");
    }

    /// <summary>
    /// 模组目录建不出来时回退 persistentDataPath/中文名导出，并把真实落点交给 LastRoot。
    /// 把声明目录指到一个已存在的文件，Path.Combine 后的建目录必抛异常。
    /// </summary>
    private static void ExportFallsBackWhenModFolderUnwritable(string folder)
    {
        Date.CurrentYear = 300;
        LineageLedger.Save(folder);

        DeclarationStub declaration = ModClass.Instance.GetDeclaration();
        string original = declaration.FolderPath;
        string blocker = Path.Combine(folder, "not-a-directory");
        File.WriteAllText(blocker, "模组目录不可用替身");

        string root = null;
        int files;
        declaration.FolderPath = blocker;
        try
        {
            ExportCenter.BeginRun();
            Check(ExportRun.ExportAll(out root, out files), "export still succeeds when the mod folder is unwritable");
        }
        finally
        {
            declaration.FolderPath = original;
        }

        string owned = OwnedSandbox.Current.RequireOwned(root);
        Check(Directory.Exists(owned), "the fallback action root exists");
        Check(ExportCenter.UsedFallback, "the fallback is reported to the UI");
        Equal(owned, ExportCenter.LastRoot, "LastRoot points at the fallback root");
        Check(owned.StartsWith(Path.Combine(OwnedSandbox.Current.Root, ExportCenter.FALLBACK_ROOT_NAME),
                StringComparison.OrdinalIgnoreCase),
            "fallback root lives under persistentDataPath/中文名导出: " + owned);
        Check(File.Exists(Path.Combine(owned, ExportCenter.INDEX_FILE)), "the fallback export writes its index");

        // 回退要留日志；这条告警是本用例故意制造的预期结果，断言后清掉，不冒充全局零告警。
        Check(ModClass.Warnings.Count > 0 && ModClass.Warnings.Exists(w => w.Contains("回退")),
            "the fallback is logged, not silent: " + string.Join(" | ", ModClass.Warnings));
        ModClass.Warnings.Clear();
    }

    private static void ExportNamingRules(string folder)
    {
        Equal("国史_陈（第2朝）_三百年.txt",
            ExportCenter.FileName("国史_陈（第2朝）", 300, "txt"), "title + year + extension");
        Equal("世界总览.txt", ExportCenter.FileName("世界总览", 0, "txt"),
            "a missing year drops the year segment");
        Equal("未名_三百年.txt", ExportCenter.FileName("  ", 300, "txt"),
            "an empty title falls back to 未名");
        Equal("a＿b", ExportCenter.SafeName("a/b"), "path separators become safe characters");
        Equal("a＿b", ExportCenter.SafeName("a\\b"), "backslashes are safe too");

        // 分类目录固定带编号：排序稳定，改号等于搬家。
        Check(ExportCenter.Kind.Overview.StartsWith("01", StringComparison.Ordinal)
              && ExportCenter.Kind.Tables.StartsWith("05", StringComparison.Ordinal),
            "category folders keep their numeric prefixes");
    }

    /// <summary>
    /// D146：不同 kingdomId 可以重名（跨国改名、分裂后同名）。旧实现只用「国名+朝次」当文件名，
    /// 同名的两份国史静默互相覆盖。这里造两个同名「陈」，各两朝，验证四份国史都在、两本本纪都在，
    /// 且索引「文件数」不再把被覆盖的写入算成件数。
    /// </summary>
    private static void ExportSameNameCountriesKeepBothFiles(string folder)
    {
        Date.CurrentYear = 300;
        PolityKingdom(880, 8801, 8802, "陈", 200, 250);
        PolityKingdom(881, 8811, 8812, "陈", 210, 260);
        LineageLedger.Save(folder);
        Date.CurrentYear = 300;

        string root;
        int files;
        Check(ExportRun.ExportAll(out root, out files), "export all succeeds with duplicate country names");
        string owned = OwnedSandbox.Current.RequireOwned(root);

        string[] histories = Directory.GetFiles(Path.Combine(owned, ExportCenter.Kind.History));
        Equal(4, histories.Length, "each polity keeps its own history file even when country names collide");
        // 两个同名国各有两朝：每个「陈（第N朝）」都必须恰好两份，说明撞名靠区分词让位而不是覆盖。
        Equal(2, CountMatching(histories, "陈（第1朝）"), "the first dynasty title keeps both files: "
            + string.Join(" | ", histories));
        Equal(2, CountMatching(histories, "陈（第2朝）"), "the second dynasty title keeps both files");

        string[] chronicles = Directory.GetFiles(Path.Combine(owned, ExportCenter.Kind.Chronicle));
        Equal(2, chronicles.Length, "two same-named countries keep two chronicle files");

        string indexBody = File.ReadAllText(Path.Combine(owned, ExportCenter.INDEX_FILE)).TrimStart('\uFEFF');
        int declared = IndexFileCount(indexBody);
        int onDisk = CountKindFiles(owned);
        Equal(onDisk, declared, "the index file count is the number of files on disk");
        Equal(onDisk, files, "the run reports the same number of files it wrote");
        Check(declared >= 4 + 2, "the export is not empty: " + declared);
    }

    /// <summary>D146：文件名撞车时的让位顺序——先带始祖名，始祖也同名再带国 id，最后才是序号。</summary>
    private static void ExportUniqueNameLadder(string folder)
    {
        ExportCenter.BeginRun();
        string first = ExportCenter.UniqueFileName(ExportCenter.Kind.History, "国史_辽", 300, "txt", "耶律阿保机", 1L);
        string second = ExportCenter.UniqueFileName(ExportCenter.Kind.History, "国史_辽", 300, "txt", "耶律阿保机", 2L);
        string third = ExportCenter.UniqueFileName(ExportCenter.Kind.History, "国史_辽", 300, "txt", "耶律阿保机", 3L);
        string fourth = ExportCenter.UniqueFileName(ExportCenter.Kind.History, "国史_辽", 300, "txt", string.Empty, 4L);

        Equal("国史_辽_三百年.txt", first, "the first file keeps the plain name");
        Equal("国史_辽·耶律阿保机_三百年.txt", second, "a collision is disambiguated by the founder name");
        Equal("国史_辽·国3_三百年.txt", third, "a repeated founder name falls back to the country id");
        Equal("国史_辽·国4_三百年.txt", fourth, "a missing founder name still gets the country id");
    }

    private static int CountMatching(string[] pFiles, string pNeedle)
    {
        int count = 0;
        for (int i = 0; i < pFiles.Length; i++)
        {
            if (pFiles[i].IndexOf(pNeedle, StringComparison.Ordinal) >= 0) count++;
        }
        return count;
    }

    /// <summary>索引里的「文件数：N」。</summary>
    private static int IndexFileCount(string pIndexBody)
    {
        const string label = "文件数：";
        int start = pIndexBody.IndexOf(label, StringComparison.Ordinal);
        if (start < 0) return -1;
        start += label.Length;
        int end = pIndexBody.IndexOf('\n', start);
        if (end < 0) end = pIndexBody.Length;
        int value;
        return int.TryParse(pIndexBody.Substring(start, end - start).Trim(), out value) ? value : -1;
    }

    /// <summary>分类目录下的真实文件数（索引与清单本身不算导出件）。</summary>
    private static int CountKindFiles(string pRoot)
    {
        int count = 0;
        for (int i = 0; i < ExportCenter.Kind.All.Length; i++)
        {
            string dir = Path.Combine(pRoot, ExportCenter.Kind.All[i]);
            if (Directory.Exists(dir)) count += Directory.GetFiles(dir).Length;
        }
        return count;
    }

    private static int CountLines(string pText)
    {
        if (string.IsNullOrEmpty(pText)) return 0;
        int lines = 0;
        string[] parts = pText.Split('\n');
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].Trim().Length > 0) lines++;
        return lines;
    }
}
#endif
