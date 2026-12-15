using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Chinese_Name.diagnostics;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

/// <summary>
/// 原子写 JSON：先把内容写进 .tmp 并 fsync，再把正档改名成 .bak，最后把 .tmp 改名到正名。
/// 账本与宗子表是两份独立文件，但断电语义只有一套，规则收在这里（D161/D162）。
///
/// 两处写法都为「大账本每次 15 MB、33k 节点」服务：
///   1. 序列化直接进文件流，不再先生成整份 string、再 GetBytes 成 byte[]——省掉两份等长
///      大对象分配与两次全量拷贝（存档期间正是主线程最不能停顿的时候）；
///   2. 备份用「正档改名」而不是「整份复制」——上一代正档当初就是 fsync 过的，
///      改名不动一个数据字节，省掉一次 15 MB 复制加一次 fsync。
///
/// 不用 File.Replace —— 只读父目录会抛 UnauthorizedAccessException；
/// 也不用 File.Move(src, dst, overwrite) —— NML 运行时按 .NET Standard 面编译，没有这个重载。
/// </summary>
internal static class DurableJsonFile
{
    private const string TemporarySuffix = ".tmp";
    private const int BufferBytes = 64 * 1024;

    private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

    /// <summary>序列化并原子写入。落盘一律紧凑格式。</summary>
    internal static void Write(string pPath, object pData, bool pDurableBackup, bool pKeepBackup,
        string pBackupSuffix)
    {
        WriteJsonDurable(pPath + TemporarySuffix, pData);
        Commit(pPath, pDurableBackup, pKeepBackup, pBackupSuffix);
    }

    /// <summary>
    /// 正文由调用方自己写（JsonTextWriter 回调），其余全走同一套 .tmp → .bak → 换档。
    /// 大账本用它：既不必先造一份 15 MB 的 string，也能逐条写、不给 33k 个 DTO 分配内存。
    /// </summary>
    internal static PerfProbe.SaveTiming WriteJson(string pPath, Action<JsonTextWriter> pBody, bool pDurableBackup,
        bool pKeepBackup, string pBackupSuffix)
    {
        PerfProbe.SaveTiming timing = WriteBodyDurable(pPath + TemporarySuffix, pBody);
#if !CN_SHARE
        long start = Stopwatch.GetTimestamp();
#endif
        Commit(pPath, pDurableBackup, pKeepBackup, pBackupSuffix);
#if !CN_SHARE
        timing.CommitTicks = Stopwatch.GetTimestamp() - start;
#endif
        return timing;
    }

    /// <summary>已经是 JSON 文本时直接落盘，省一次序列化。</summary>
    internal static void WriteText(string pPath, string pJson, bool pDurableBackup, bool pKeepBackup,
        string pBackupSuffix)
    {
        WriteAllTextDurable(pPath + TemporarySuffix, pJson);
        Commit(pPath, pDurableBackup, pKeepBackup, pBackupSuffix);
    }

    /// <summary>
    /// .tmp 已落盘后的提交：留备份 → 换档。备份靠改名，所以 pDurableBackup 现在只剩
    /// 一个用途——「那份正档已经是持久内容」，两代都满足，参数保留是为了不给调用方换契约。
    /// </summary>
    private static void Commit(string pPath, bool pDurableBackup, bool pKeepBackup, string pBackupSuffix)
    {
        string temp = pPath + TemporarySuffix;
        string backup = pPath + pBackupSuffix;
        bool hadPrevious = File.Exists(pPath);

        // 写盘前的正档就是「上一代」，改名即得备份（零复制，内容字节与它当初落盘时一致）。
        if (hadPrevious && pKeepBackup)
        {
            if (File.Exists(backup)) File.Delete(backup);
            File.Move(pPath, backup);
        }

        try
        {
            if (hadPrevious && !pKeepBackup) File.Delete(pPath);
            File.Move(temp, pPath);
        }
        catch
        {
            // 换档失败：用备份把正档还原，绝不留下「无档」状态。
            if (!File.Exists(pPath) && File.Exists(backup))
            {
                try { CopyFile(backup, pPath, pDurableBackup); }
                catch (Exception restore)
                {
                    ModClass.LogWarning("文件回滚失败：" + restore.Message);
                }
            }
            throw;
        }
    }

    /// <summary>序列化直接流进文件并等它真正落盘：只进 OS 缓存的话，断电时 .tmp 可能是空壳。</summary>
    private static void WriteJsonDurable(string pPath, object pData)
    {
        WriteBodyDurable(pPath, pWriter => JsonSerializer.CreateDefault().Serialize(pWriter, pData));
    }

    private static PerfProbe.SaveTiming WriteBodyDurable(string pPath, Action<JsonTextWriter> pBody)
    {
#if !CN_SHARE
        long start = Stopwatch.GetTimestamp();
#endif
        PerfProbe.SaveTiming timing = default;
        using (FileStream stream = new FileStream(pPath, FileMode.Create, FileAccess.Write, FileShare.None,
                   BufferBytes))
        {
            using (StreamWriter text = new StreamWriter(stream, Utf8NoBom, BufferBytes, true))
            using (JsonTextWriter writer = new JsonTextWriter(text) { Formatting = Formatting.None })
            {
                pBody(writer);
                writer.Flush();
            }
#if !CN_SHARE
            long flushStart = Stopwatch.GetTimestamp();
            timing.BodyTicks = flushStart - start;
#endif
            stream.Flush(true);
#if !CN_SHARE
            timing.FlushTicks = Stopwatch.GetTimestamp() - flushStart;
#endif
        }
        return timing;
    }

    /// <summary>写文本并等它真正落盘（诊断快照与本体测试用）。</summary>
    internal static void WriteAllTextDurable(string pPath, string pText)
    {
        byte[] bytes = Utf8NoBom.GetBytes(pText);
        using (FileStream stream = new FileStream(pPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }
    }

    /// <summary>复制文件。正式档要求副本也落盘；可再生快照走普通复制，省一次 fsync。</summary>
    internal static void CopyFile(string pSource, string pTarget, bool pDurable)
    {
        if (!pDurable)
        {
            File.Copy(pSource, pTarget, true);
            return;
        }

        using (FileStream source = new FileStream(pSource, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (FileStream target = new FileStream(pTarget, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            source.CopyTo(target);
            target.Flush(true);
        }
    }
}
