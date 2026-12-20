using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Chinese_Name.constants;

namespace Chinese_Name.diagnostics
{
#if !CN_SHARE
    /// <summary>
    /// P0 埋点（性能计划第五章）：汇总行只在 PERF_LOG 打开时写；但**慢段永远上报**——
    /// 卡顿是玩家可见问题，不能要求先改常量再重启才看得见（见 SlowWatch）。
    /// 汇总语义不变：只累计最外层作用域，内层耗时算进外层，避免把父级时间截断。
    ///
    /// 用法：
    ///   using (PerfProbe.Measure("KingSelect")) { ... }
    /// </summary>
#endif
    internal static class PerfProbe
    {
#if !CN_SHARE
        private struct Sample
        {
            public int Count;
            public double TotalMs;
            public double MaxMs;
            public double LastMs;
        }

#endif
        internal struct SaveTiming
        {
            internal long BodyTicks;
            internal long FlushTicks;
            internal long CommitTicks;
            internal long ChiefTicks;
            internal long GenealogyPrepareTicks;
            internal long GenealogyEncodeTicks;
            internal int GenealogyEncodedNodes;
        internal int GenealogyCaptureChanges;
        internal int GenealogyParallelNodes;
            internal string GenealogyFormat;
            internal string GenealogyFallback;
            internal int DirtyBlocks;
            internal int DirtyNodes;
            internal int DiscardedBlocks;
            internal long NodesTicks;
            internal long ContextsTicks;
            internal long VeteransTicks;
            internal long DeathAffiliationsTicks;
            internal Dictionary<string, double> HistoryMs;
        }

#if !CN_SHARE
        internal static double Milliseconds(long pTicks) => pTicks * 1000.0 / Stopwatch.Frequency;

        internal static void ReportSave(long pTotal, long pCapture, long pMap, in SaveTiming pLedger)
        {
            double total = Milliseconds(pTotal);
            if (RuntimePerformance.Enabled)
            {
                try
                {
                    RuntimePerformance.Save(new {
                        completedUnixMs = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        totalMs = total, captureMs = Milliseconds(pCapture), mapMs = Milliseconds(pMap),
                        bodyMs = Milliseconds(pLedger.BodyTicks), fsyncMs = Milliseconds(pLedger.FlushTicks),
                        commitMs = Milliseconds(pLedger.CommitTicks), chiefMs = Milliseconds(pLedger.ChiefTicks),
                        genealogyPrepareMaxMs = Milliseconds(pLedger.GenealogyPrepareTicks),
                        genealogyEncodeMs = Milliseconds(pLedger.GenealogyEncodeTicks),
                        genealogyCaptureChanges = pLedger.GenealogyCaptureChanges,
                        genealogyParallelNodes = pLedger.GenealogyParallelNodes,
                        genealogyEncodedNodes = pLedger.GenealogyEncodedNodes, genealogyFormat = pLedger.GenealogyFormat,
                        genealogyFallback = pLedger.GenealogyFallback, genealogyDirtyBlocks = pLedger.DirtyBlocks,
                        genealogyDirtyNodes = pLedger.DirtyNodes, genealogyDiscardedBlocks = pLedger.DiscardedBlocks,
                        nodesMs = Milliseconds(pLedger.NodesTicks), contextsMs = Milliseconds(pLedger.ContextsTicks),
                        veteransMs = Milliseconds(pLedger.VeteransTicks), deathAffiliationsMs = Milliseconds(pLedger.DeathAffiliationsTicks),
                        historyMs = pLedger.HistoryMs
                    });
                    RuntimePerformance.Scope("Save.Total", total);
                    RuntimePerformance.Scope("Save.Capture", Milliseconds(pCapture));
                    RuntimePerformance.Scope("Save.Map", Milliseconds(pMap));
                    RuntimePerformance.Scope("Save.LedgerBody", Milliseconds(pLedger.BodyTicks));
                    RuntimePerformance.Scope("Save.Fsync", Milliseconds(pLedger.FlushTicks));
                    RuntimePerformance.Scope("Save.Commit", Milliseconds(pLedger.CommitTicks));
                    RuntimePerformance.Scope("Save.Chief", Milliseconds(pLedger.ChiefTicks));
                    RuntimePerformance.Scope("Save.GenealogyEncode", Milliseconds(pLedger.GenealogyEncodeTicks));
                }
                catch (System.Exception e) { RuntimePerformance.Fault(e); }
            }
            if (total < SlowWatch.ReportMs && !LineageRules.PERF_LOG) return;

            UnityEngine.Debug.Log(System.FormattableString.Invariant(
                $"[CN_Lineage] SavePhases total_ms={total:F1} capture_ms={Milliseconds(pCapture):F1} map_ms={Milliseconds(pMap):F1} body_ms={Milliseconds(pLedger.BodyTicks):F1} fsync_ms={Milliseconds(pLedger.FlushTicks):F1} commit_ms={Milliseconds(pLedger.CommitTicks):F1} chief_ms={Milliseconds(pLedger.ChiefTicks):F1} genealogy={pLedger.GenealogyFormat} genealogy_prepare_max_ms={Milliseconds(pLedger.GenealogyPrepareTicks):F2} genealogy_encode_ms={Milliseconds(pLedger.GenealogyEncodeTicks):F2} genealogy_encoded_nodes={pLedger.GenealogyEncodedNodes} genealogy_fallback={pLedger.GenealogyFallback ?? "none"} dirty_blocks={pLedger.DirtyBlocks} dirty_nodes={pLedger.DirtyNodes} discarded_blocks={pLedger.DiscardedBlocks} nodes_ms={Milliseconds(pLedger.NodesTicks):F1} contexts_ms={Milliseconds(pLedger.ContextsTicks):F1} veterans_ms={Milliseconds(pLedger.VeteransTicks):F1} death_affiliations_ms={Milliseconds(pLedger.DeathAffiliationsTicks):F1} history_ms={FormatHistory(pLedger.HistoryMs)}"));
        }

        private static string FormatHistory(Dictionary<string, double> pValues)
        {
            if (pValues == null || pValues.Count == 0) return "none";
            var values = new List<string>(pValues.Count);
            foreach (KeyValuePair<string, double> pair in pValues)
                values.Add(pair.Key + ":" + pair.Value.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            return string.Join(",", values);
        }

        /// <summary>只在 using 作用域里用；struct 不会装箱。</summary>
        internal struct Scope : System.IDisposable
        {
            private readonly string _name;
            private readonly long _start;
            private readonly int _level;
            private readonly long _captureEpoch;
            internal long CaptureEpoch => _captureEpoch;

            public Scope(string pName)
            {
                _name = pName;
                _start = Stopwatch.GetTimestamp();
                _level = Nest;
                _captureEpoch = RuntimePerformance.CaptureEpoch;
                Nest++;
                SlowWatch.Enter(pName);
            }

            public void Dispose()
            {
                if (Nest > 0) Nest--;
                double ms = (Stopwatch.GetTimestamp() - _start) * 1000.0 / Stopwatch.Frequency;
                SlowWatch.Report(_name, ms);
                SlowWatch.Exit();
                try { if (_captureEpoch >= 0) RuntimePerformance.Scope(_name, ms, _captureEpoch); }
                catch (System.Exception e) { RuntimePerformance.Fault(e); }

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
#else
        internal static Scope Measure(string name) => default;
        internal struct Scope : System.IDisposable
        {
            public void Dispose() { }
        }
        internal static void Reset() { }
#endif
    }
}
