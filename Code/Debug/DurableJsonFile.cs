using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

/// <summary>
/// 原子写 JSON：先写 .tmp 并 fsync，再留一代 .bak，最后删除正档、改名到正名。
/// 账本与宗子表是两份独立文件，但断电语义只有一套，规则收在这里（D161/D162）。
///
/// 不用 File.Replace —— 只读父目录会抛 UnauthorizedAccessException；
/// 也不用 File.Move(src, dst, overwrite) —— NML 运行时按 .NET Standard 面编译，没有这个重载。
/// </summary>
internal static class DurableJsonFile
{
    /// <summary>序列化并原子写入。缩进只为给人看，落盘一律紧凑格式。</summary>
    internal static void Write(string pPath, object pData, bool pDurableBackup, bool pKeepBackup,
        string pBackupSuffix)
    {
        string json = JsonConvert.SerializeObject(pData, Formatting.None);
        WriteText(pPath, json, pDurableBackup, pKeepBackup, pBackupSuffix);
    }

    /// <summary>已经是 JSON 文本时直接落盘，省一次序列化。</summary>
    internal static void WriteText(string pPath, string pJson, bool pDurableBackup, bool pKeepBackup,
        string pBackupSuffix)
    {
        string temp = pPath + ".tmp";
        string backup = pPath + pBackupSuffix;
        WriteAllTextDurable(temp, pJson);

        // 写盘前的正档就是「上一代」，先留一代副本再动它。
        bool hadPrevious = File.Exists(pPath);
        if (hadPrevious && pKeepBackup) CopyFile(pPath, backup, pDurableBackup);

        try
        {
            if (hadPrevious) File.Delete(pPath);
            File.Move(temp, pPath);
        }
        catch
        {
            // 删掉或改名失败：用备份把正档还原，绝不留下「无档」状态。
            if (hadPrevious && !File.Exists(pPath) && File.Exists(backup))
            {
                try { File.Copy(backup, pPath, true); }
                catch (Exception restore)
                {
                    ModClass.LogWarning("文件回滚失败：" + restore.Message);
                }
            }
            throw;
        }
    }

    /// <summary>写文本并等它真正落盘：只进 OS 缓存的话，断电时 .tmp 可能是空壳。</summary>
    internal static void WriteAllTextDurable(string pPath, string pText)
    {
        byte[] bytes = new UTF8Encoding(false).GetBytes(pText);
        using (FileStream stream = new FileStream(pPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }
    }

    /// <summary>复制备份。正式档要求备份也落盘；可再生快照走普通复制，省一次 fsync。</summary>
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
