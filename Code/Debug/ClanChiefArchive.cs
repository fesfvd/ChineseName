using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Chinese_Name.utils;
using Newtonsoft.Json;
using UnityEngine;

namespace Chinese_Name.debug;

/// <summary>
/// 一位宗子的任期（D162）。独立成表，不再搭在宗族事件流上：
/// 事件表是全世界的流水，裁剪时最先被挤掉的就是最早那几百年的即位记录。
/// 任期本身是「谁在第几年到第几年掌族」这一条事实，族灭之后仍然成立。
/// </summary>
internal sealed class ClanChiefTerm
{
    public long clanId;
    public string clanName = string.Empty;
    public long chiefId;
    public string chiefName = string.Empty;
    public int startYear;
    /// <summary>离任年；-1 表示仍在位（族灭时会补上终年）。</summary>
    public int endYear = -1;
    /// <summary>合法宗子 / 摄理 / 在任（巡检补记，来路不明） / 旧档（从 past_chiefs 回填）。</summary>
    public string accession = string.Empty;
    /// <summary>与前任的关系词；首任、旧档或算不出时为空。</summary>
    public string relation = string.Empty;
    /// <summary>离任原因：交接 / 转正 / 空位 / 族灭 / 未记。</summary>
    public string endReason = string.Empty;

    public bool Open { get { return endYear < 0; } }
}

/// <summary>宗子表文件：一份世界一个文件，按世界而不是按族分片，索引与回填都只读一遍。</summary>
internal sealed class ClanChiefFileDto
{
    public int version;
    public List<ClanChiefTerm> terms;
}

/// <summary>
/// 宗子任期档案（D162）：只吃基本类型，不碰 Clan/Actor，可直接链进 Tools/ledger-sim。
///
/// 与账本的关系：
///   - 独立文件 <see cref="FILE_NAME"/>，不塞进 cn_lineage_ledger.json，
///     否则账本每 1.5 秒的整份序列化会随任期线性变慢；
///   - 诊断快照按写盘耗时自适应（与 D161 同一套公式），不随世界规模吃帧；
///   - 不裁剪：任期一旦落表就留到族灭之后，导出与页签都读这一份。
///
/// 旧档边界：正档、备份与临时文件均缺失才按空表读入，不猜；从 past_chiefs 回填只补最近 30 位，
/// 更早的任期在旧档里已经不存在，任何重建都是编造。
/// </summary>
internal static class ClanChiefArchive
{
    internal const string FILE_NAME = "cn_lineage_chief_terms.json";
    internal const int FILE_VERSION = 1;
    internal const string DIAGNOSTIC_FILE_NAME = "cn_lineage_chief_terms.diag.json";

    private const string DIAGNOSTIC_ROOT_NAME = "ChineseName";
    private const string DIAGNOSTIC_FOLDER_NAME = "diag-ledger";
    private const string BACKUP_SUFFIX = ".bak";

    private static List<ClanChiefTerm> _terms = new List<ClanChiefTerm>();
    private static Dictionary<long, List<ClanChiefTerm>> _byClan =
        new Dictionary<long, List<ClanChiefTerm>>();
    private static readonly ClanChiefTerm[] Empty = new ClanChiefTerm[0];

    private static string _folder;
    private static int _foreignVersion;
    private static bool _dirty;
    private static bool _diagnostic_error_logged;
    private static int _lastDiagnosticTick;
    private static int _diagnostic_interval_ms = DiagnosticPacing.MinIntervalMs;

    public static int TermCount { get { return _terms.Count; } }

    /// <summary>当前内存里的全部任期（按落表顺序）。只读快照，调用方不得改动。</summary>
    public static IReadOnlyList<ClanChiefTerm> All() { return _terms; }

    /// <summary>某一族的全部任期，按开始年升序（同年开始按落表顺序）。</summary>
    public static IReadOnlyList<ClanChiefTerm> Terms(long pClanId)
    {
        List<ClanChiefTerm> bucket;
        return _byClan.TryGetValue(pClanId, out bucket) ? bucket : Empty;
    }

    /// <summary>当前在位的任期；空位时为 null。</summary>
    public static ClanChiefTerm Current(long pClanId)
    {
        List<ClanChiefTerm> bucket;
        if (!_byClan.TryGetValue(pClanId, out bucket)) return null;
        for (int i = bucket.Count - 1; i >= 0; i--)
            if (bucket[i] != null && bucket[i].Open) return bucket[i];
        return null;
    }

    public static bool HasClan(long pClanId) { return _byClan.ContainsKey(pClanId); }

    /// <summary>
    /// 记一任。同一位宗子被重复设置（读档补设、国王复位）不重开任期；
    /// 摄理转正算换一种身份，把摄理任期到此为止，再开一条合法任期。
    /// </summary>
    public static void Record(long pClanId, string pClanName, long pChiefId, string pChiefName,
        int pYear, string pAccession, string pRelation, int pPreviousDeathYear = -1)
    {
        if (pClanId < 0L || pChiefId < 0L) return;

        List<ClanChiefTerm> bucket = Bucket(pClanId);
        ClanChiefTerm open = LastOpen(bucket);
        if (open != null && open.chiefId == pChiefId && SameAccession(open.accession, pAccession))
        {
            // 同人同身份：只补空字段，不改起始年。
            if (!string.IsNullOrEmpty(pClanName)) open.clanName = pClanName;
            if (!string.IsNullOrEmpty(pChiefName)) open.chiefName = pChiefName;
            if (string.IsNullOrEmpty(open.relation) && !string.IsNullOrEmpty(pRelation))
                open.relation = pRelation;
            _dirty = true;
            return;
        }

        // 摄理转正是「换身份」：同一个人、同一年，摄理那一任到此为止，合法任期另起一条。
        string reason = open != null && open.chiefId == pChiefId &&
                        IsActing(open.accession) && !IsActing(pAccession)
            ? "转正"
            : "交接";
        if (open != null) CloseOpen(open, pYear, reason, pPreviousDeathYear);

        bucket.Add(new ClanChiefTerm
        {
            clanId = pClanId,
            clanName = pClanName ?? string.Empty,
            chiefId = pChiefId,
            chiefName = pChiefName ?? string.Empty,
            startYear = pYear,
            accession = pAccession ?? string.Empty,
            relation = pRelation ?? string.Empty
        });
        _terms.Add(bucket[bucket.Count - 1]);
        _dirty = true;
    }

    /// <summary>结束该族当前的任期。没有在位的任期时什么也不做。</summary>
    public static void Close(long pClanId, int pYear, string pReason, int pDeathYear = -1)
    {
        List<ClanChiefTerm> bucket;
        if (!_byClan.TryGetValue(pClanId, out bucket)) return;
        ClanChiefTerm open = LastOpen(bucket);
        if (open == null) return;
        CloseOpen(open, pYear, pReason, pDeathYear);
        _dirty = true;
    }

    /// <summary>
    /// 旧档回填：只在该族一条任期都没有时接受，且只收 past_chiefs 里现存的记录。
    /// 回填得到的任期标「旧档」，来路与离任原因都不编。
    /// </summary>
    public static void Seed(long pClanId, string pClanName, List<ClanChiefTerm> pTerms)
    {
        if (pClanId < 0L || pTerms == null || pTerms.Count == 0) return;
        if (_byClan.ContainsKey(pClanId)) return;

        List<ClanChiefTerm> bucket = Bucket(pClanId);
        for (int i = 0; i < pTerms.Count; i++)
        {
            ClanChiefTerm term = pTerms[i];
            if (term == null || term.chiefId < 0L) continue;
            term.clanId = pClanId;
            if (string.IsNullOrEmpty(term.clanName)) term.clanName = pClanName ?? string.Empty;
            term.accession = "旧档";
            bucket.Add(term);
            _terms.Add(term);
        }

        SortBucket(bucket);
        _dirty = true;
    }

    // ------------------------------------------------------------ 生命周期

    public static void Reset()
    {
        _terms = new List<ClanChiefTerm>();
        _byClan = new Dictionary<long, List<ClanChiefTerm>>();
        _folder = null;
        _foreignVersion = 0;
        _dirty = false;
        _diagnostic_error_logged = false;
        _lastDiagnosticTick = 0;
        _diagnostic_interval_ms = DiagnosticPacing.MinIntervalMs;
    }

    /// <summary>
    /// 读该存档槽的宗子表。正档缺失先还原上一代备份；仅余未提交的临时文件、
    /// 还原失败或正文损坏时保持只读。版本更高时拒绝装载，避免回写丢失未知字段。
    /// </summary>
    public static void Load(string pFolder)
    {
        Reset();
        if (string.IsNullOrEmpty(pFolder)) return;
        _folder = pFolder;

        string path = Path.Combine(pFolder, FILE_NAME);
        if (!File.Exists(path))
        {
            string backup = path + BACKUP_SUFFIX;
            if (File.Exists(backup))
            {
                try
                {
                    // 与主账本相同：备份是上一代已提交历史，tmp 尚未提交，不越过它取新一代。
                    DurableJsonFile.CopyFile(backup, path, true);
                    ModClass.LogWarning("宗子表正档缺失，已从上一代备份还原：" + FILE_NAME);
                }
                catch (Exception e)
                {
                    // 复制失败可能留下不完整目标；立即只读返回，不再尝试装载这个目标。
                    _foreignVersion = int.MaxValue;
                    ModClass.LogWarning("宗子表备份还原失败，本次不写盘（备份与临时文件保留）：" + e.Message);
                    return;
                }
            }
            else
            {
                if (File.Exists(path + ".tmp"))
                {
                    _foreignVersion = int.MaxValue;
                    ModClass.LogWarning("宗子表正档与备份缺失，仅余未提交的临时文件，本次保持只读并保留该文件。");
                }
                return;
            }
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception e)
        {
            // 读不到不等于没有：保持只读，避免下一次存档用空表覆盖原文件。
            _foreignVersion = int.MaxValue;
            ModClass.LogWarning("宗子表读取失败，本次不写盘（原文件未改动）：" + e.Message);
            return;
        }

        ClanChiefFileDto data;
        try
        {
            data = JsonConvert.DeserializeObject<ClanChiefFileDto>(text);
        }
        catch (Exception e)
        {
            _foreignVersion = int.MaxValue;
            ModClass.LogWarning("宗子表解析失败，本次不写盘：" + e.Message);
            return;
        }

        if (data == null || data.terms == null)
        {
            _foreignVersion = int.MaxValue;
            ModClass.LogWarning("宗子表正文为空或缺少任期表，本次不写盘（原文件未改动）。");
            return;
        }
        if (data.version > FILE_VERSION)
        {
            _foreignVersion = data.version;
            ModClass.LogWarning("宗子表版本高于当前模组（档 v" + data.version + " > 本版 v" +
                FILE_VERSION + "），本次不写盘；请用更新版本的模组读回。");
            return;
        }

        for (int i = 0; i < data.terms.Count; i++)
        {
            ClanChiefTerm term = data.terms[i];
            if (term == null || term.clanId < 0L || term.chiefId < 0L) continue;
            if (term.endYear >= 0 && term.endYear < term.startYear) term.endYear = term.startYear;
            Bucket(term.clanId).Add(term);
            _terms.Add(term);
        }
    }

    /// <summary>写正式宗子表。返回是否真的写进去；失败只记日志，不连累账本存档。</summary>
    public static bool Save(string pFolder)
    {
        if (_foreignVersion > 0)
        {
            ModClass.LogWarning("宗子表处于只读态（档版本更高或上次读取失败），本次不写盘。");
            return false;
        }

        string folder = string.IsNullOrEmpty(pFolder) ? _folder : pFolder;
        if (string.IsNullOrEmpty(folder)) return false;

        try
        {
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
            DurableJsonFile.Write(Path.Combine(folder, FILE_NAME), BuildFileDto(), true, true, BACKUP_SUFFIX);
            _folder = folder;
            _dirty = false;
            return true;
        }
        catch (Exception e)
        {
            ModClass.LogWarning("宗子表写入失败：" + e.Message);
            return false;
        }
    }

    /// <summary>
    /// 诊断快照：与账本同目录、独立文件，写盘间隔按上次耗时自适应（占用封顶 5%）。
    /// 只写脏数据，没变过的世界不产生任何 IO。
    /// </summary>
    public static void FlushDiagnostic()
    {
        if (!_dirty || _foreignVersion > 0) return;

        int now = Environment.TickCount;
        if (_lastDiagnosticTick != 0 && unchecked(now - _lastDiagnosticTick) < _diagnostic_interval_ms) return;
        _lastDiagnosticTick = now;

        string path = DiagnosticPath();
        if (string.IsNullOrEmpty(path)) return;

        long started = Stopwatch.GetTimestamp();
        try
        {
            string folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
            DurableJsonFile.Write(path, BuildFileDto(), false, false, BACKUP_SUFFIX);
            _dirty = false;
            _diagnostic_error_logged = false;
        }
        catch (Exception e)
        {
            if (!_diagnostic_error_logged)
            {
                _diagnostic_error_logged = true;
                ModClass.LogWarning("宗子表诊断快照写入失败：" + e.Message);
            }
        }
        finally
        {
            long elapsed = Stopwatch.GetTimestamp() - started;
            _diagnostic_interval_ms = DiagnosticPacing.Next((int)(elapsed * 1000L / Stopwatch.Frequency));
        }
    }

    /// <summary>当前内存表的 JSON：导出快照用。</summary>
    public static string SnapshotJson()
    {
        return JsonConvert.SerializeObject(BuildFileDto(), Formatting.None);
    }

    /// <summary>诊断快照路径：persistentDataPath 下的独立目录，与任何存档目录无关。</summary>
    internal static string DiagnosticPath()
    {
        try
        {
            return Path.Combine(Application.persistentDataPath, DIAGNOSTIC_ROOT_NAME,
                DIAGNOSTIC_FOLDER_NAME, DIAGNOSTIC_FILE_NAME);
        }
        catch
        {
            return null;
        }
    }

    // ------------------------------------------------------------ 内部

    private static ClanChiefFileDto BuildFileDto()
    {
        ClanChiefFileDto dto = new ClanChiefFileDto();
        dto.version = FILE_VERSION;
        dto.terms = _terms;
        return dto;
    }

    private static List<ClanChiefTerm> Bucket(long pClanId)
    {
        List<ClanChiefTerm> bucket;
        if (_byClan.TryGetValue(pClanId, out bucket)) return bucket;
        bucket = new List<ClanChiefTerm>();
        _byClan[pClanId] = bucket;
        return bucket;
    }

    private static ClanChiefTerm LastOpen(List<ClanChiefTerm> pBucket)
    {
        for (int i = pBucket.Count - 1; i >= 0; i--)
            if (pBucket[i] != null && pBucket[i].Open) return pBucket[i];
        return null;
    }

    private static void CloseOpen(ClanChiefTerm pTerm, int pYear, string pReason, int pDeathYear = -1)
    {
        // 迟到的巡检/交接不能把已故宗子的任期延长；缺证、冲突与未来死亡年不猜。
        if (pDeathYear >= 0 && pDeathYear >= pTerm.startYear && pDeathYear <= pYear) pYear = pDeathYear;
        pTerm.endYear = pYear < pTerm.startYear ? pTerm.startYear : pYear;
        pTerm.endReason = pReason ?? "未记";
    }

    private static bool SameAccession(string pLeft, string pRight)
    {
        return string.Equals(pLeft ?? string.Empty, pRight ?? string.Empty, StringComparison.Ordinal);
    }

    private static bool IsActing(string pAccession)
    {
        return string.Equals(pAccession ?? string.Empty, "摄理", StringComparison.Ordinal);
    }

    private static void SortBucket(List<ClanChiefTerm> pBucket)
    {
        // 只按起始年稳定排序：同一年内的前后由落表顺序决定，不引入第二套时间语义。
        pBucket.Sort(delegate(ClanChiefTerm a, ClanChiefTerm b)
        {
            if (a == null) return b == null ? 0 : 1;
            if (b == null) return -1;
            return a.startYear.CompareTo(b.startYear);
        });
    }
}
