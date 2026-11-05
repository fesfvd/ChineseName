using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Chinese_Name.constants;

namespace Chinese_Name.diagnostics
{
    /// <summary>
    /// P0 埋点（性能计划第五章）：默认关闭，打开后只写汇总行，不逐事件刷屏。
    /// 关闭时每次调用只花一次 bool 判断，不分配、不取时间戳。
    ///
    /// 用法：
    ///   using (PerfProbe.Measure("KingSelect")) { ... }
    /// 嵌套调用由 _depth 兜住：内层不重新起表，其耗时算进外层，避免把父级时间截断。
    /// </summary>
    internal static class PerfProbe
    {
        private struct Sample
        {
            public int Count;
            public double TotalMs;
            public double MaxMs;
            public double LastMs;
        }

        /// <summary>只在 using 作用域里用；struct 不会装箱，关闭时两次 bool 判断。</summary>
        internal struct Scope : System.IDisposable
        {
            private readonly string _name;

            public Scope(string pName)
            {
                _name = pName;
                Begin();
            }

            public void Dispose()
            {
                End(_name);
            }
        }

        private const int LogEvery = 100;
        private const double SlowMs = 5.0;

        private static readonly Stopwatch Clock = new Stopwatch();
        private static readonly Dictionary<string, Sample> Samples = new Dictionary<string, Sample>(8);
        private static readonly StringBuilder Line = new StringBuilder(128);
        private static int _depth;

        internal static Scope Measure(string pName)
        {
            return new Scope(pName);
        }

        private static void Begin()
        {
            if (!LineageRules.PERF_LOG) return;
            if (_depth == 0) Clock.Restart();
            _depth++;
        }

        private static void End(string pName)
        {
            if (!LineageRules.PERF_LOG) return;
            if (_depth > 0) _depth--;
            if (_depth != 0) return;

            Record(pName, Clock.Elapsed.TotalMilliseconds);
        }

        private static void Record(string pName, double pMs)
        {
            Sample sample;
            if (!Samples.TryGetValue(pName, out sample))
            {
                sample = new Sample();
            }

            sample.Count++;
            sample.TotalMs += pMs;
            sample.LastMs = pMs;
            if (pMs > sample.MaxMs) sample.MaxMs = pMs;
            Samples[pName] = sample;

            if (sample.Count % LogEvery != 0 && pMs < SlowMs) return;

            Line.Length = 0;
            Line.Append("[CN_PERF] ").Append(pName)
                .Append(" last=").Append(pMs.ToString("0.000"))
                .Append(" avg=").Append((sample.TotalMs / sample.Count).ToString("0.000"))
                .Append(" max=").Append(sample.MaxMs.ToString("0.000"))
                .Append(" n=").Append(sample.Count);
            UnityEngine.Debug.Log(Line.ToString());
        }

        /// <summary>换图/读档后清空统计，避免把上一张地图的峰值混进本轮。</summary>
        internal static void Reset()
        {
            Samples.Clear();
            _depth = 0;
        }
    }
}
