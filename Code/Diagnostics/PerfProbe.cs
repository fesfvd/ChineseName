using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Chinese_Name.constants;

namespace Chinese_Name.diagnostics
{
    /// <summary>
    /// P0 埋点（性能计划第五章）：汇总行只在 PERF_LOG 打开时写；但**慢段永远上报**——
    /// 卡顿是玩家可见问题，不能要求先改常量再重启才看得见（见 SlowWatch）。
    /// 汇总语义不变：只累计最外层作用域，内层耗时算进外层，避免把父级时间截断。
    ///
    /// 用法：
    ///   using (PerfProbe.Measure("KingSelect")) { ... }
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

        internal struct SaveTiming
        {
            internal long BodyTicks;
            internal long FlushTicks;
            internal long CommitTicks;
            internal long ChiefTicks;
            internal long GenealogyPrepareTicks;
            internal long GenealogyEncodeTicks;
            internal int GenealogyEncodedNodes;
            internal string GenealogyFormat;
        }

        internal static double Milliseconds(long pTicks) => pTicks * 1000.0 / Stopwatch.Frequency;

        internal static void ReportSave(long pTotal, long pCapture, long pMap, in SaveTiming pLedger)
        {
            double total = Milliseconds(pTotal);
            if (total < SlowWatch.ReportMs && !LineageRules.PERF_LOG) return;

            UnityEngine.Debug.Log(System.FormattableString.Invariant(
                $"[CN_Lineage] SavePhases total_ms={total:F1} capture_ms={Milliseconds(pCapture):F1} map_ms={Milliseconds(pMap):F1} body_ms={Milliseconds(pLedger.BodyTicks):F1} fsync_ms={Milliseconds(pLedger.FlushTicks):F1} commit_ms={Milliseconds(pLedger.CommitTicks):F1} chief_ms={Milliseconds(pLedger.ChiefTicks):F1} genealogy={pLedger.GenealogyFormat} genealogy_prepare_max_ms={Milliseconds(pLedger.GenealogyPrepareTicks):F2} genealogy_encode_ms={Milliseconds(pLedger.GenealogyEncodeTicks):F2} genealogy_encoded_nodes={pLedger.GenealogyEncodedNodes}"));
        }

        /// <summary>只在 using 作用域里用；struct 不会装箱。</summary>
        internal struct Scope : System.IDisposable
        {
            private readonly string _name;
            private readonly long _start;
            private readonly int _level;

            public Scope(string pName)
            {
                _name = pName;
                _start = Stopwatch.GetTimestamp();
                _level = Nest;
                Nest++;
                SlowWatch.Enter(pName);
            }

            public void Dispose()
            {
                if (Nest > 0) Nest--;
                double ms = (Stopwatch.GetTimestamp() - _start) * 1000.0 / Stopwatch.Frequency;
                SlowWatch.Report(_name, ms);
                SlowWatch.Exit();

                if (!LineageRules.PERF_LOG) return;
                if (_level != 0) return;
                Record(_name, ms);
            }
        }

        private const int LogEvery = 100;
        private const double SlowMs = 5.0;

        private static readonly Dictionary<string, Sample> Samples = new Dictionary<string, Sample>(8);
        private static readonly StringBuilder Line = new StringBuilder(128);
        private static int Nest;

        internal static Scope Measure(string pName)
        {
            return new Scope(pName);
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
            Nest = 0;
        }
    }
}
