using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>
/// 导出中心（D110）：**唯一**决定「写到哪里、叫什么、什么格式」的地方。
///
/// 落点固定在模组目录下的 <c>导出/</c>：每次导出动作建一个子目录
/// <c>存档N_yyyyMMdd-HHmmss</c>（N = 当前存档号，没存过档写「未存档」），
/// 同一秒重复导出依次追加 _2、_3……，**绝不覆盖既有目录**。
/// 模组目录取不到或建不出来时回退到 <c>Application.persistentDataPath/中文名导出</c>，
/// 真实落点交给 <see cref="LastRoot"/> / <see cref="UsedFallback"/>，供界面显示路径。
///
/// 目的二是把「格式」定死成规则而不是选项——文档用 txt（记事本可读），
/// 数据表用 csv（表格软件可读），快照用 json（机器可读）。
///
/// 单件导出（国史/本纪/传承核查窗口里的「导出」）自己就是一个动作：写之前隐式 BeginRun，
/// 落进属于自己的时间戳目录；整档导出是一次显式 Run，最后统一写 <see cref="INDEX_FILE"/> 与清单。
/// </summary>
internal static class ExportCenter
{
    /// <summary>模组目录下的导出根目录名（固定，不随本地化变，避免中英混排）。</summary>
    internal const string ROOT_NAME = "导出";

    /// <summary>模组目录不可用时的回退根目录名（落在 persistentDataPath 下）。</summary>
    internal const string FALLBACK_ROOT_NAME = "中文名导出";

    internal const string INDEX_FILE = "00-索引.txt";
    internal const string MANIFEST_FILE = "manifest.json";
    internal const string HISTORY_HTML_FILE = "史书.html";

    /// <summary>分类目录。编号只为稳定排序，改号等于搬家，不要随手动。</summary>
    internal static class Kind
    {
        internal const string Overview = "01-世界总览";
        internal const string History = "02-国史";
        internal const string Chronicle = "03-本纪";
        internal const string Lineage = "04-传承核查";
        internal const string Tables = "05-数据表";
        internal const string Raw = "06-原始账本";
        internal const string World = "07-世界全史";
        /// <summary>氏族不属于国，按族分节的表不能塞进按国分文件的那几类（D162）。</summary>
        internal const string Clans = "08-氏族";
        internal const string Annals = "09-实录";
        internal const string Biographies = "10-列传";

        internal static readonly string[] All =
        {
            Overview, History, Chronicle, Lineage, Tables, Raw, World, Clans, Annals, Biographies
        };
    }

    private sealed class Entry
    {
        internal string kind = string.Empty;
        internal string file = string.Empty;
    }

    // 一次显式整档导出的登记簿；不在 Run 内时为空，单件导出不写索引。
    private static List<Entry> _run;

    // 本次动作的根目录：BeginRun 清空，动作内重复取用返回同一个目录，EndRun 后保留。
    private static string _sessionRoot;

    // 本次动作内已发出的「分类/文件名」：按 Windows 大小写不敏感比较，UniqueFileName 靠它避重（D146）。
    private static HashSet<string> _used;

    /// <summary>最近一次动作真实写入的根目录；根目录都解析不到时为 null。界面用它显示导出位置。</summary>
    internal static string LastRoot { get; private set; }

    /// <summary>最近一次动作是否回退到了 persistentDataPath（模组目录不可写）。</summary>
    internal static bool UsedFallback { get; private set; }

    // ---------------------------------------------------------------- 路径

    /// <summary>
    /// 本次动作的导出根目录，已创建：<c>&lt;模组目录&gt;/导出/存档N_时间戳</c>。
    /// 同一动作内重复调用返回同一目录；动作内解析不到根目录时返回 null，调用方跳过导出。
    /// </summary>
    internal static string Root()
    {
        if (!string.IsNullOrEmpty(_sessionRoot)) return _sessionRoot;
        return CreateSessionRoot();
    }

    private static string CreateSessionRoot()
    {
        string root = null;
        try
        {
            string modFolder = ModFolder();
            if (!string.IsNullOrEmpty(modFolder))
                root = CreateActionFolder(Path.Combine(modFolder, ROOT_NAME));
        }
        catch (Exception e)
        {
            // 回退不是正常路径：写日志便于玩家反馈时定位，界面另用 UsedFallback 标出真实落点。
            ModClass.LogWarning("模组导出目录不可用，回退到持久化目录：" + e.Message);
            root = null;
        }

        if (root == null)
        {
            UsedFallback = true;
            try
            {
                root = CreateActionFolder(Path.Combine(Application.persistentDataPath, FALLBACK_ROOT_NAME));
            }
            catch (Exception e)
            {
                ModClass.LogWarning("导出根目录创建失败：" + e.Message);
                return null;
            }
        }

        LastRoot = root;
        _sessionRoot = root;
        return root;
    }

    /// <summary>NML 声明目录（生产 = 模组目录）；未加载或取不到时返回 null。</summary>
    private static string ModFolder()
    {
        var mod = ModClass.Instance;
        if (mod == null) return null;

        var declaration = mod.GetDeclaration();
        if (declaration == null) return null;

        return string.IsNullOrEmpty(declaration.FolderPath) ? null : declaration.FolderPath;
    }

    /// <summary>
    /// 在 pBase 下建本次动作的子目录：名 = 存档号 + 时间戳；撞名（同一秒导出两次）追加 _2、_3……
    /// 直到空目录为止。永远不写既有目录。
    /// </summary>
    private static string CreateActionFolder(string pBase)
    {
        if (string.IsNullOrEmpty(pBase)) throw new InvalidOperationException("导出根目录路径为空。");

        string baseFolder = Path.GetFullPath(pBase);
        if (!Directory.Exists(baseFolder)) Directory.CreateDirectory(baseFolder);

        string stem = ActionName();
        string folder = Path.Combine(baseFolder, stem);
        for (int suffix = 2; Directory.Exists(folder) || File.Exists(folder); suffix++)
            folder = Path.Combine(baseFolder, stem + "_" + suffix);

        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>动作目录名：存档N_yyyyMMdd-HHmmss；没存过档用「未存档」。</summary>
    private static string ActionName()
    {
        int slot = SaveManager.currentSlot;
        string label = slot > 0 ? "存档" + slot : "未存档";
        return label + "_" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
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

    /// <summary>不在显式 Run 内时，为这一次单件导出单独开一个动作。返回是否由本次调用临时开启。</summary>
    private static bool EnsureRun()
    {
        if (_run != null) return false;
        BeginRun();
        return true;
    }

    /// <summary>
    /// 写一个导出件。文本一律 UTF-8 带 BOM：Windows 老记事本不认无 BOM 的 UTF-8，中文会读成乱码。
    /// 返回落地路径（失败为 null）；在显式 Run 内会登记进索引，单件导出不写索引。
    /// </summary>
    internal static string Write(string pKind, string pFile, string pText, out string pPath)
    {
        pPath = null;
        bool implicitRun = EnsureRun();
        try
        {
            string dir = Dir(pKind);
            if (dir == null) return null;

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
        finally
        {
            if (implicitRun)
            {
                _run = null;
                _used = null;
            }
        }
    }

    /// <summary>根目录阅读件与分类原件属于同一次动作；仅成功写入后登记。</summary>
    internal static string WriteRoot(string pFile, string pText, out string pPath)
    {
        return Write(string.Empty, pFile, pText, out pPath);
    }

    /// <summary>只读取本动作已成功登记的原件，不扫描旧目录，也不把阅读件嵌回自身。</summary>
    internal static List<HistoryHtmlArtifact> ReadRunArtifacts()
    {
        List<HistoryHtmlArtifact> artifacts = new List<HistoryHtmlArtifact>();
        if (_run == null || string.IsNullOrEmpty(_sessionRoot)) return artifacts;
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < _run.Count; i++)
        {
            Entry entry = _run[i];
            if (entry.kind.Length == 0 || !seen.Add(entry.kind + "/" + entry.file)) continue;
            try
            {
                artifacts.Add(new HistoryHtmlArtifact { kind = entry.kind, name = entry.file,
                    text = File.ReadAllText(Path.Combine(_sessionRoot, entry.kind, entry.file), Encoding.UTF8) });
            }
            catch (Exception error)
            {
                ModClass.LogWarning("史书附录读取失败：" + entry.file + "：" + error.Message);
            }
        }
        return artifacts;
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
        string year = pYear > 0 ? "_" + ChronicleText.Year(pYear) : string.Empty;
        return title + year + "." + (pExt ?? "txt");
    }

    /// <summary>
    /// 同一动作内的唯一文件名（D146）：同一分类下同名会互相覆盖，撞名时按
    /// 「·区分词」→「·国&lt;id&gt;」→「·序号」逐级退让，绝不静默覆盖前一件。
    /// 单件导出（不在 Run 内）保持原名——一次动作只写一件，同名就是重导覆盖。
    /// </summary>
    internal static string UniqueFileName(string pKind, string pTitle, int pYear, string pExt,
                                          string pDisambiguator, long pKingdomId)
    {
        string plain = FileName(pTitle, pYear, pExt);
        if (_run == null) return plain;

        string file = Reserve(pKind, plain);
        if (file != null) return file;

        // 区分词优先用「本国始祖」，玩家在文件名里一眼能认出是哪一个同名国。
        string note = (pDisambiguator ?? string.Empty).Trim();
        if (note.Length > 0)
        {
            file = Reserve(pKind, FileName(pTitle + "·" + note, pYear, pExt));
            if (file != null) return file;
        }

        if (pKingdomId >= 0L)
        {
            file = Reserve(pKind, FileName(pTitle + "·国" + pKingdomId, pYear, pExt));
            if (file != null) return file;
        }

        // 前两级都被占（始祖同名、id 缺失）：序号只做最后兜底，不进常规路径。
        for (int suffix = 2; ; suffix++)
        {
            file = Reserve(pKind, FileName(pTitle + "·" + suffix, pYear, pExt));
            if (file != null) return file;
        }
    }

    /// <summary>占住一个文件名；本动作内已用过返回 null，调用方换下一个候选。</summary>
    private static string Reserve(string pKind, string pFile)
    {
        if (_used == null) _used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return _used.Add(pKind + "/" + pFile) ? pFile : null;
    }

    /// <summary>
    /// 文件名消毒（全仓唯一一份）：路径非法字符换全角下划线，首尾空白去掉。
    /// 空名按 <paramref name="pFallback"/> 处理，默认交回空串让调用方决定占位词。
    /// </summary>
    internal static string SafeName(string pName, string pFallback = "")
    {
        string name = (pName ?? string.Empty).Trim();
        if (name.Length == 0) return pFallback;

        char[] invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalid.Length; i++) name = name.Replace(invalid[i], '＿');
        return name;
    }

    // ---------------------------------------------------------------- 整档 Run

    internal static bool Running { get { return _run != null; } }

    /// <summary>开启一次导出动作：清空登记簿与会话根，下一次 Root() 建本动作自己的时间戳目录。</summary>
    internal static void BeginRun()
    {
        _run = new List<Entry>();
        _used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _sessionRoot = null;
        LastRoot = null;
        UsedFallback = false;
    }

    /// <summary>
    /// 收尾：写 00-索引.txt 与 manifest.json，返回本动作根目录。索引不进清单自身。
    /// 动作结束后保留会话根，同一动作里后续查询路径仍指向它。
    /// </summary>
    internal static string EndRun(string pTitle)
    {
        List<Entry> entries = _run;
        _run = null;
        if (entries == null) return null;

        string root = Root();
        if (root == null) return null;

        WriteIndex(entries, pTitle, root);
        WriteManifest(entries, pTitle, root);
        return root;
    }

    private static void WriteIndex(List<Entry> pEntries, string pTitle, string pRoot)
    {
        StringBuilder text = new StringBuilder(1024);
        text.Append("《").Append(string.IsNullOrEmpty(pTitle) ? "中文名" : pTitle)
            .Append("》导出索引\n");
        text.Append("====================\n");
        text.Append("导出时间：").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm")).Append('\n');
        text.Append("导出目录：").Append(pRoot).Append('\n');
        text.Append("游戏纪年：第 ").Append(Date.getCurrentYear()).Append(" 年\n");
        // 「文件数」= 磁盘上的件数：同一件在一次动作里写两遍只算一份（D146 之前记的是登记条目数）。
        HashSet<string> distinct = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < pEntries.Count; i++)
            distinct.Add(pEntries[i].kind + "/" + pEntries[i].file);
        text.Append("文件数：").Append(distinct.Count).Append('\n');
        text.Append("体例：离线阅读 html / 文档 txt / 数据表 csv / 快照 json；同名同年重导覆盖旧件。\n");
        for (int i = 0; i < pEntries.Count; i++)
            if (pEntries[i].kind.Length == 0)
                text.Append("\n[离线阅读]\n　").Append(pEntries[i].file).Append('\n');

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
            string path = Path.Combine(pRoot, INDEX_FILE);
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        }
        catch (Exception e)
        {
            ModClass.LogWarning("导出索引写入失败：" + e.Message);
        }
    }

    /// <summary>机器可读清单：给外部脚本/工具核对「这次导出了什么」。</summary>
    private static void WriteManifest(List<Entry> pEntries, string pTitle, string pRoot)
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
            string path = Path.Combine(pRoot, MANIFEST_FILE);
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
