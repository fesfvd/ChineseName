#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.IO;

namespace LedgerSim;

internal sealed class OwnedSandbox : IDisposable
{
    public static OwnedSandbox Current { get; private set; }
    public string Root { get; }
    private readonly string _tempRoot;
    private bool _disposed;

    public OwnedSandbox()
    {
        if (Current != null) throw new InvalidOperationException("A sandbox is already active.");
        // 测试文件留在本项目已忽略的构建输出内，避免依赖宿主全局临时目录的写权限。
        _tempRoot = Path.GetFullPath(AppContext.BaseDirectory);
        Root = Path.Combine(_tempRoot, Guid.NewGuid().ToString("N"));
        if (Directory.Exists(Root) || File.Exists(Root))
            throw new IOException("Refusing to reuse an existing temporary path.");
        Directory.CreateDirectory(Root);
        Current = this;
    }

    public string NewCaseFolder()
    {
        string path = RequireOwned(Path.Combine(Root, Guid.NewGuid().ToString("N")));
        if (Directory.Exists(path) || File.Exists(path)) throw new IOException("Case path already exists.");
        Directory.CreateDirectory(path);
        return path;
    }

    public string RequireOwned(string path)
    {
        if (_disposed || string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("Invalid sandbox path.");
        string full = Path.GetFullPath(path);
        string prefix = Root + Path.DirectorySeparatorChar;
        if (!string.Equals(full, Root, StringComparison.OrdinalIgnoreCase) &&
            !full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Refusing I/O outside this run's GUID directory.");
        return full;
    }

    public void Dispose()
    {
        if (_disposed) return;
        if (!string.Equals(Path.GetDirectoryName(Root), Path.TrimEndingDirectorySeparator(_tempRoot),
                           StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(Path.GetFileName(Root), "N", out _))
            throw new InvalidOperationException("Refusing cleanup of a non-owned directory.");
        if (Directory.Exists(Root))
        {
            RejectReparsePoint(Root);
            foreach (string directory in Directory.EnumerateDirectories(Root, "*", SearchOption.AllDirectories))
                RejectReparsePoint(directory);
            foreach (string file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
                RejectReparsePoint(file);
            Directory.Delete(Root, recursive: true);
        }
        _disposed = true;
        Current = null;
    }

    private static void RejectReparsePoint(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Refusing recursive cleanup through a reparse point.");
    }
}
#endif
