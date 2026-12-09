using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Chinese_Name.lineage;
using UnityEngine;
using UnityEngine.Profiling;

namespace Chinese_Name.diagnostics
{
    /// <summary>Game/runtime boundary. Frame path has no per-frame allocations or file operations.</summary>
    internal static class RuntimePerformanceSampler
    {
        private static double _nextMemoryMs, _cpuWallMs;
        private static double? _cpuMs;
        private static Process _process;
        private static bool _processUnavailable, _unityMemoryUnavailable;

        internal static double MonotonicMs => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

        internal static void Reset()
        {
            _nextMemoryMs = 0;
            _cpuMs = null;
            RuntimePerformance.Reset();
        }

        internal static void SetEnabled(bool enabled)
        {
            if (RuntimePerformance.Enabled != enabled)
            {
                _nextMemoryMs = 0;
                _cpuMs = null;
            }
            RuntimePerformance.SetEnabled(enabled);
        }

        internal static void Frame(bool available)
        {
            if (!RuntimePerformance.Enabled) return;
            long started = Stopwatch.GetTimestamp();
            try
            {
                double now = MonotonicMs;
                long unixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var context = !available ? RuntimePerformance.Context.Loading :
                    !Application.isFocused ? RuntimePerformance.Context.Background :
                    ArmyOrderAccess.IsPaused(World.world) ? RuntimePerformance.Context.Paused : RuntimePerformance.Context.Playing;
                RuntimePerformance.Frame(now, unixMs, context, available ? Date.getCurrentYear() : -1);
                if (now >= _nextMemoryMs)
                {
                    _nextMemoryMs = now + 1000;
                    RuntimePerformance.Memory(CaptureMemory(now, unixMs));
                }
                RuntimePerformance.Scope("Diagnostics.FrameSampler", (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency);
            }
            catch (Exception error) { RuntimePerformance.Fault(error); }
        }

        internal static object Read(RuntimeAuditRequest request)
        {
            return RuntimePerformance.Read(request.Since, request.Offset, request.Limit,
                MonotonicMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                new { focused = Application.isFocused, targetFrameRate = Application.targetFrameRate,
                    vSyncCount = QualitySettings.vSyncCount, timeScale = Time.timeScale,
                    width = Screen.width, height = Screen.height,
                    processorCount = Environment.ProcessorCount,
                    cpuPercentMeaning = "process_CPU_time_delta_divided_by_wall_time_and_logical_processors",
                    renderSkip = Config.time_scale_asset != null && Config.time_scale_asset.render_skip,
                    quality = QualitySettings.GetQualityLevel() });
        }

        private static RuntimePerformance.MemorySample CaptureMemory(double now, long unixMs)
        {
            var sample = new RuntimePerformance.MemorySample { sampledUnixMs = unixMs };
            try
            {
                sample.managedHeapBytes = GC.GetTotalMemory(false);
                sample.gc0 = GC.CollectionCount(0);
                if (GC.MaxGeneration >= 1) sample.gc1 = GC.CollectionCount(1);
                if (GC.MaxGeneration >= 2) sample.gc2 = GC.CollectionCount(2);
            }
            catch (Exception e) { sample.error = "managed:" + e.GetType().Name; }
            if (!_processUnavailable)
            {
                try
                {
                    if (_process == null) _process = Process.GetCurrentProcess();
                    _process.Refresh();
                    if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                    {
                        // Unity's Mono can return zero for both Process properties
                        // without throwing. Read the current process through Windows.
                        var counters = new ProcessMemoryCounters();
                        counters.cb = (uint)Marshal.SizeOf(typeof(ProcessMemoryCounters));
                        if (!GetProcessMemoryInfo(GetCurrentProcess(), ref counters, counters.cb))
                            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                        sample.workingSetBytes = PositiveBytes(counters.WorkingSetSize.ToUInt64());
                        sample.privateBytes = PositiveBytes(counters.PrivateUsage.ToUInt64());
                        sample.processMemorySource = "win32_GetProcessMemoryInfo";
                    }
                    else
                    {
                        sample.workingSetBytes = PositiveBytes((ulong)Math.Max(0L, _process.WorkingSet64));
                        sample.privateBytes = PositiveBytes((ulong)Math.Max(0L, _process.PrivateMemorySize64));
                        sample.processMemorySource = "System.Diagnostics.Process";
                    }
                    if (!sample.workingSetBytes.HasValue || !sample.privateBytes.HasValue)
                        sample.error = (sample.error ?? "") + " process_memory:zero_or_invalid_unavailable";
                    double cpu = _process.TotalProcessorTime.TotalMilliseconds;
                    if (_cpuMs.HasValue && now > _cpuWallMs && cpu >= _cpuMs.Value)
                        sample.processCpuPercent = (cpu - _cpuMs.Value) * 100 / (now - _cpuWallMs) / Environment.ProcessorCount;
                    _cpuMs = cpu; _cpuWallMs = now;
                }
                catch (Exception e)
                {
                    _processUnavailable = true;
                    _process?.Dispose(); _process = null;
                    sample.error = (sample.error ?? "") + " process:" + e.GetType().Name;
                }
            }
            else sample.error = (sample.error ?? "") + " process:unavailable";
            if (!_unityMemoryUnavailable)
            {
                try
                {
                    sample.unityAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong();
                    sample.unityReservedBytes = Profiler.GetTotalReservedMemoryLong();
                    sample.unityUnusedReservedBytes = Profiler.GetTotalUnusedReservedMemoryLong();
                }
                catch (Exception e)
                {
                    _unityMemoryUnavailable = true;
                    sample.error = (sample.error ?? "") + " unity_memory:" + e.GetType().Name;
                }
            }
            else sample.error = (sample.error ?? "") + " unity_memory:unavailable";
            return sample;
        }

        private static long? PositiveBytes(ulong value) =>
            value > 0 && value <= long.MaxValue ? (long?)value : null;

        // PROCESS_MEMORY_COUNTERS_EX: two DWORDs followed by nine SIZE_Ts.
        // GetCurrentProcess returns a borrowed pseudo-handle; never close it.
        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessMemoryCounters
        {
            internal uint cb, PageFaultCount;
            internal UIntPtr PeakWorkingSetSize, WorkingSetSize;
            internal UIntPtr QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage;
            internal UIntPtr QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage;
            internal UIntPtr PagefileUsage, PeakPagefileUsage, PrivateUsage;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("psapi.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetProcessMemoryInfo(IntPtr process,
            ref ProcessMemoryCounters counters, uint size);
    }
}
