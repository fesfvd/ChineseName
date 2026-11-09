using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

namespace Chinese_Name.debug;

/// <summary>
/// 导出中心（D110）：**唯一**决定「写到哪里、叫什么、什么格式」的地方。
///
/// 目的一是别再往存档目录里扔裸文件：所有导出统一收进
/// <c>&lt;存档目录&gt;/中文名导出/</c>，按编号分类，名字、编码、覆盖规则一致；
/// 目的二是把「格式」定死成规则而不是选项——文档用 txt（记事本可读），
/// 数据表用 csv（表格软件可读），快照用 json（机器可读）。
///
/// 单件导出（国史/本纪/传承核查窗口里的「导出」）只写一个文件，不碰索引；
/// 整档导出是一次 Run：先登记，最后统一写 <see cref="INDEX_FILE"/> 与清单。
/// </summary>
internal static class ExportCenter
{
    /// <summary>导出根目录名（固定，不随本地化变，避免中英混排）。</summary>
    internal const string ROOT_NAME = "中文名导出";

    internal const string INDEX_FILE = "00-索引.txt";
    internal const string MANIFEST_FILE = "manifest.json";

    /// <summary>分类目录。编号只为稳定排序，改号等于搬家，不要随手动。</summary>
    internal static class Kind
    {
        internal const string Overview = "01-世界总览";
        internal const string History = "02-国史";
        internal const string Chronicle = "03-本纪";
        internal const string Lineage = "04-传承核查";
        internal const string Tables = "05-数据表";
        internal const string Raw = "06-原始账本";

        internal static readonly string[] All =
        {
            Overview, History, Chronicle, Lineage, Tables, Raw
        };
    }

    private sealed class Entry
    {
        internal string kind = string.Empty;
        internal string file = string.Empty;
    }

    // 一次整档导出的登记簿；不在 Run 内时为空，单件导出不写索引。
    private static List<Entry> _run;

    // ---------------------------------------------------------------- 路径

    /// <summary>
    /// 导出根目录，已创建。优先跟随存档目录（玩家在存档文件夹里就能找到），
    /// 没存过档时退到游戏根目录；两者都解析不到返回 null，调用方跳过导出。
    /// </summary>
    internal static string Root()
    {
        string baseFolder = BaseFolder();
        if (string.IsNullOrEmpty(baseFolder)) return null;

        try
        {
            string root = Path.Combine(baseFolder, ROOT_NAME);
            if (!Directory.Exists(root)) Directory.CreateDirectory(root);
            return root;
        }
        catch (Exception e)
        {
            ModClass.LogWarning("导出根目录创建失败：" + e.Message);
            return null;
        }
    }

    private static string BaseFolder()
    {
        string folder = LineageLedger.Folder;
        if (!string.IsNullOrEmpty(folder)) return folder;

        try
        {
            return SaveManager.folderPath(LineageLedger.ExportFolder());
        }
        catch (Exception e)
        {
            ModClass.LogWarning("解析导出目录失败，本次导出跳过：" + e.Message);
            return null;
        }
    }

    internal static string Dir(string pKind)
    {
        string root = Root();
        if (root == null) return null;

        try
        {
            string dir = Path.Combine(root, pKind);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }
        catch (Exception e)
        {
            ModClass.LogWarning("导出分类目录创建失败：" + pKind + "：" + e.Message);
            return null;
        }
    }

    // ---------------------------------------------------------------- 写文件

    /// <summary>
    /// 写一个导出件。文本一律 UTF-8 带 BOM：Windows 老记事本不认无 BOM 的 UTF-8，中文会读成乱码。
    /// 返回落地路径（失败为 null）；在 Run 内会登记进索引。
    /// </summary>
    internal static string Write(string pKind, string pFile, string pText, out string pPath)
    {
        pPath = null;
        string dir = Dir(pKind);
        if (dir == null) return null;

        try
        {
            string path = Path.Combine(dir, pFile);
            File.WriteAllText(path, pText ?? string.Empty, new UTF8Encoding(true));
            Register(pKind, pFile);
            pPath = path;
            return path;
        }
        catch (Exception e)
        {
            ModClass.LogWarning("导出写入失败：" + pKind + "/" + pFile + "：" + e.Message);
            return null;
        }
    }

    /// <summary>把已有文件收进导出目录（原始账本用）。返回落地路径。</summary>
    internal static string Copy(string pKind, string pSource, string pFile, out string pPath)
    {
        pPath = null;
        if (string.IsNullOrEmpty(pSource) || !File.Exists(pSource)) return null;

        string dir = Dir(pKind);
        if (dir == null) return null;

        try
        {
            string path = Path.Combine(dir, pFile);
            File.Copy(pSource, path, true);
            Register(pKind, pFile);
            pPath = path;
            return path;
        }
        catch (Exception e)
        {
            ModClass.LogWarning("导出复制失败：" + pKind + "/" + pFile + "：" + e.Message);
            return null;
        }
    }

    private static void Register(string pKind, string pFile)
    {
        if (_run == null) return;
        _run.Add(new Entry { kind = pKind, file = pFile });
    }

    // ---------------------------------------------------------------- 命名

    /// <summary>
    /// 统一文件名：<c>标题_第N年.扩展名</c>。年在前、扩展名在后，同一年同一件重导直接覆盖。
    /// 标题里的路径非法字符换成全角下划线，免得手机与同步盘报错。
    /// </summary>
    internal static string FileName(string pTitle, int pYear, string pExt)
    {
        string title = SafeName(pTitle);
        if (title.Length == 0) title = "未名";
        string year = pYear > 0 ? "_第" + pYear + "年" : string.Empty;
        return title + year + "." + (pExt ?? "txt");
    }

    internal static string SafeName(string pName)
    {
        string name = (pName ?? string.Empty).Trim();
        if (name.Length == 0) return string.Empty;

        char[] invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalid.Length; i++) name = name.Replace(invalid[i], '＿');
        return name;
    }

    // ---------------------------------------------------------------- 整档 Run

    internal static bool Running { get { return _run != null; } }

    internal static void BeginRun()
    {
        _run = new List<Entry>();
    }

    /// <summary>
    /// 收尾：写 00-索引.txt 与 manifest.json，返回根目录。索引不进清单自身。
    /// </summary>
    internal static string EndRun(string pTitle)
    {
        List<Entry> entries = _run;
        _run = null;
        if (entries == null) return null;

        string root = Root();
        if (root == null) return null;

        WriteIndex(entries, pTitle);
        WriteManifest(entries, pTitle);
        return root;
    }

    private static void WriteIndex(List<Entry> pEntries, string pTitle)
    {
        StringBuilder text = new StringBuilder(1024);
        text.Append("《").Append(string.IsNullOrEmpty(pTitle) ? "中文名" : pTitle)
            .Append("》导出索引\n");
        text.Append("====================\n");
        text.Append("导出时间：").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm")).Append('\n');
        text.Append("游戏纪年：第 ").Append(Date.getCurrentYear()).Append(" 年\n");
        text.Append("文件数：").Append(pEntries.Count).Append('\n');
        text.Append("体例：文档 txt / 数据表 csv / 快照 json；同名同年重导覆盖旧件。\n");

        for (int k = 0; k < Kind.All.Length; k++)
        {
            string kind = Kind.All[k];
            bool head = false;
            for (int i = 0; i < pEntries.Count; i++)
            {
                Entry entry = pEntries[i];
                if (entry.kind != kind) continue;
                if (!head)
                {
                    text.Append('\n').Append('[').Append(kind).Append("]\n");
                    head = true;
                }
                text.Append("　").Append(entry.file).Append('\n');
            }
        }

        try
        {
            string root = Root();
            if (root == null) return;
            string path = Path.Combine(root, INDEX_FILE);
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        }
        catch (Exception e)
        {
            ModClass.LogWarning("导出索引写入失败：" + e.Message);
        }
    }

    /// <summary>机器可读清单：给外部脚本/工具核对「这次导出了什么」。</summary>
    private static void WriteManifest(List<Entry> pEntries, string pTitle)
    {
        ManifestDto dto = new ManifestDto
        {
            title = pTitle ?? "中文名",
            year = Date.getCurrentYear(),
            time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            files = new List<ManifestFile>(pEntries.Count)
        };
        for (int i = 0; i < pEntries.Count; i++)
        {
            dto.files.Add(new ManifestFile { kind = pEntries[i].kind, file = pEntries[i].file });
        }

        try
        {
            string root = Root();
            if (root == null) return;
            string path = Path.Combine(root, MANIFEST_FILE);
            File.WriteAllText(path, JsonConvert.SerializeObject(dto, Formatting.Indented),
                new UTF8Encoding(true));
        }
        catch (Exception e)
        {
            ModClass.LogWarning("导出清单写入失败：" + e.Message);
        }
    }

    private sealed class ManifestDto
    {
        public string title;
        public int year;
        public string time;
        public List<ManifestFile> files;
    }

    private sealed class ManifestFile
    {
        public string kind;
        public string file;
    }
}
