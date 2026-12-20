using System;
using System.Diagnostics;

namespace Chinese_Name.diagnostics;

internal static partial class RuntimePerformance
{
#if !CN_SHARE
    internal static bool Enabled
    {
        get
        {
            bool enabled = false;
            ReadEnabled(ref enabled);
            return enabled;
        }
    }

    internal static long CaptureEpoch
    {
        get
        {
            long epoch = -1;
            ReadEpoch(ref epoch);
            return epoch;
        }
    }

    internal static void MarkSave() => RecordSaveAttempt(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency);
    internal static void Save(object details) => RecordSave(details);
    internal static void Fault(Exception error) => ReportFault(error);
    internal static void Count(string name, int amount = 1) => RecordCount(name, amount);
    internal static void Scope(string name, double milliseconds, long captureEpoch = -1) =>
        RecordScope(name, milliseconds, captureEpoch);

    internal static PerformanceScope Measure(string name) => new PerformanceScope(name);

    internal struct PerformanceScope : IDisposable
    {
        private readonly string _name;
        private readonly long _started;
        private readonly long _captureEpoch;

        internal PerformanceScope(string name)
        {
            _name = name;
            _started = Enabled ? Stopwatch.GetTimestamp() : 0L;
            _captureEpoch = _started == 0L ? -1L : CaptureEpoch;
        }

        public void Dispose()
        {
            if (_started == 0L) return;
            double milliseconds = (Stopwatch.GetTimestamp() - _started) * 1000.0 / Stopwatch.Frequency;
            RuntimePerformance.Scope(_name, milliseconds, _captureEpoch);
        }
    }

    static partial void ReadEnabled(ref bool enabled);
    static partial void ReadEpoch(ref long epoch);
    static partial void RecordSaveAttempt(double nowMs);
    static partial void RecordSave(object details);
    static partial void ReportFault(Exception error);
    static partial void RecordCount(string name, int amount);
    static partial void RecordScope(string name, double milliseconds, long captureEpoch);
#else
    internal static bool Enabled => false;
    internal static void Count(string name, int amount = 1) { }
    internal static PerfProbe.Scope Measure(string name) => default;
#endif
}
