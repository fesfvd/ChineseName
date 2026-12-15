using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Chinese_Name.debug;
using Chinese_Name.lineage;

namespace Chinese_Name.diagnostics
{
#if !CN_SHARE
    /// <summary>
    /// 年度性能采样（临时诊断，见 HANDOVER 未决项；验证完把 ENABLED 关掉即可）。
    ///
    /// 回答一个问题：特质年度对账到底占多少。做法是每游戏年写一行 CSV——
    /// 年度巡检七步各自的毫秒数、特质对账内部各段的毫秒数、同帧总耗时、人口规模，
    /// 一次写盘、不分配大对象、失败一律吞掉，绝不影响主循环。
    ///
    /// 落点固定在模组目录下的 _tmp/perf-yearly.csv（模组目录取不到时退到 persistentDataPath）；
    /// 每次启动游戏追加一段，首行 # run= 标出本次启动，便于区分多局数据。
    ///
    /// 计时两种用法：
    ///   1. 需要作用域时用 using (YearlyPerfDump.Sub(槽))——包住一整段；
    ///   2. 不想改缩进时用 Stamp/Mark 成对夹住一段（TraitLifecycle 里用这种）。
    /// 同一年被调用多次时按行累加即可（报告脚本按年求和）。
    /// </summary>
#endif
    internal static class YearlyPerfDump
    {
        /// <summary>采样总开关。临时诊断，验完改 false；关掉后只多一次 bool 判断。</summary>
        internal static readonly bool ENABLED = false;

        // ── 槽位：前七步与 LineageYearlyPatch 的七段一一对应 ──────────
        internal const int StepKernel = 0;
        internal const int StepVacancy = 1;
        internal const int StepObserveClans = 2;
        internal const int StepCulture = 3;
        internal const int StepChiefTerms = 4;
        internal const int StepTraits = 5;
        internal const int StepObserveYear = 6;
        /// <summary>帝制年度判定（称帝/失鼎/正统之战），排在 traits 之前。</summary>
        internal const int StepImperial = 36;
        internal const int StepDynastyPhase = 37;

        // ── 特质对账内部段（分则 T2.7 / T5）───────────────────────────
        internal const int SegSetup = 7;
        internal const int SegIdentCollect = 8;
        internal const int SegHeirPreview = 9;
        internal const int SegIdentRevoke = 10;
        internal const int SegIdentGrant = 11;
        internal const int SegPedigree = 12;
        internal const int SegPedigreeFacts = 13;
        internal const int SegPedigreeScan = 14;
        internal const int SegPedigreeApply = 15;

        // ── 年度内核 OnGameYear 内部段（第二轮：查「为什么随年份变贵」）──
        // 都嵌套在 step.kernel 里：mark + dirty_total 约等于 kernel，
        // dirty_total 又包含 chief + split，split 包含 facts/find/build。
        internal const int SegKernelMark = 16;
        internal const int SegKernelDirty = 17;
        internal const int SegKernelChief = 18;
        internal const int SegKernelSplit = 19;
        internal const int SegKernelFacts = 20;
        internal const int SegKernelFind = 21;
        internal const int SegKernelBuild = 22;

        // ── 第三轮：把「只在特定场合发生」的几类成本也按年累计进来 ──────
        // 谱系索引重建（O(图内全部节点)，含死者）、任何来源的王储预览现算、
        // 账本诊断快照写盘、两个索引窗口的重绘。
        internal const int SegKinRebuild = 23;
        internal const int SegPreviewAll = 24;
        internal const int SegLedgerDiag = 25;
        internal const int SegUiClanIndex = 26;
        internal const int SegUiClanTree = 27;

        // ── 第四轮：分宗/建族全链分段（原先 546 ms 里拆不开的那一段）────
        // split_clan 是 newClan 整段（含建族 postfix 的全部子段），
        // 下面六个子段嵌在它里面；账面外的 migrate 段（找后代 / 规划 / 逐个 setClan）
        // 由 plan + apply 两段覆盖。建族（不是分宗）也会累计到这些子段里。
        internal const int SegSplitClan = 28;
        internal const int SegSplitLine = 29;
        internal const int SegSplitRename = 30;
        internal const int SegSplitRecruit = 31;
        internal const int SegSplitCapture = 32;
        internal const int SegSplitPlan = 33;
        internal const int SegSplitApply = 34;
        internal const int SegSplitLedger = 35;

#if !CN_SHARE
        private const int SlotCount = 38;

        private const string FolderName = "_tmp";
        // 表结构每轮都会加列，另起文件保住前几轮的数据（perf-yearly.csv / perf-yearly2.csv 原样留着）。
        private const string FileName = "perf-yearly5.csv";

        private static readonly string[] Columns =
        {
            "step.kernel", "step.vacancy", "step.observe_clans", "step.culture",
            "step.chief_terms", "step.traits", "step.observe_year",
            "seg.setup", "seg.ident_collect", "seg.heir_preview",
            "seg.ident_revoke", "seg.ident_grant", "seg.pedigree",
            "seg.pedigree_facts", "seg.pedigree_scan", "seg.pedigree_apply",
            "seg.kernel_mark", "seg.kernel_dirty", "seg.kernel_chief",
            "seg.kernel_split", "seg.kernel_facts", "seg.kernel_find",
            "seg.kernel_build",
            "seg.kin_rebuild", "seg.preview_all", "seg.ledger_diag",
            "seg.ui_clan_index", "seg.ui_clan_tree",
            "seg.split_clan", "seg.split_line", "seg.split_rename",
            "seg.split_recruit", "seg.split_capture", "seg.split_plan",
            "seg.split_apply", "seg.split_ledger",
            "step.imperial", "step.dynasty_phase"
        };

        /// <summary>
        /// 每行的整数旁证：谱系图节点数、本年处理脏族数、本年重建索引次数、各类次数，
        /// 以及托管堆大小（KB）与第 0 代 GC 累计次数——用来发现「只增不裁」的内存增长。
        /// </summary>
        private static readonly string[] ExtraColumns =
        {
            "graph_nodes", "dirty_n", "kin_rebuilds",
            "facts_calls", "preview_hit", "preview_miss",
            "clan_ties", "diag_writes", "ui_clan_index_n", "ui_clan_tree_n",
            "heap_kb", "gc0"
        };

        private static readonly double[] Ms = new double[SlotCount];
        private static readonly StringBuilder Row = new StringBuilder(320);
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        private static string _path;
        private static bool _header_written;
        private static bool _warned;
        private static long _hook_start;
        private static int _units;
        private static int _kingdoms;
        private static int _clans;
        private static int _cities;
        private static int _reign_facts;
        private static int _lordships;
        private static int _dirty_clans;
        private static int _facts_calls;
        private static int _preview_hit;
        private static int _preview_miss;
        private static int _ui_clan_index_n;
        private static int _ui_clan_tree_n;

        /// <summary>年度巡检入口调用：清空本年累计，记下人口规模与起始时刻。</summary>
        internal static void Begin()
        {
            if (!ENABLED) return;
            _hook_start = Stopwatch.GetTimestamp();
            Array.Clear(Ms, 0, Ms.Length);
            _dirty_clans = 0;
            _facts_calls = 0;
            _preview_hit = 0;
            _preview_miss = 0;
            _ui_clan_index_n = 0;
            _ui_clan_tree_n = 0;
            try
            {
                MapBox world = World.world;
                if (world == null) return;
                if (world.units != null && world.units.units_only_alive != null)
                {
                    _units = world.units.units_only_alive.Count;
                }
                if (world.kingdoms != null && world.kingdoms.list != null) _kingdoms = world.kingdoms.list.Count;
                if (world.clans != null && world.clans.list != null) _clans = world.clans.list.Count;
                if (world.cities != null && world.cities.list != null) _cities = world.cities.list.Count;
                _reign_facts = LineageLedger.ReignFactCount;
                _lordships = LineageLedger.LordshipFactCount;
            }
            catch (Exception)
            {
                // 规模只是注释用的旁证，取不到就按 0 写，不影响计时。
            }
        }

        /// <summary>年度巡检出口调用：写一行。同一年多次调用会写成多行，报告脚本按年求和。</summary>
        internal static void End()
        {
            if (!ENABLED || _hook_start == 0L) return;
            double hook_ms = (Stopwatch.GetTimestamp() - _hook_start) * 1000.0 / Stopwatch.Frequency;
            _hook_start = 0L;

            try
            {
                string path = PathOf();
                if (path == null) return;

                Row.Length = 0;
                if (!_header_written)
                {
                    _header_written = true;
                    Row.Append("# run=").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append('\n');
                    Row.Append("year,units,kingdoms,clans,cities,reign_facts,lordships,hook_ms");
                    for (int i = 0; i < Columns.Length; i++) Row.Append(',').Append(Columns[i]);
                    for (int i = 0; i < ExtraColumns.Length; i++) Row.Append(',').Append(ExtraColumns[i]);
                    Row.Append('\n');
                }

                int year;
                try { year = Date.getCurrentYear(); }
                catch (Exception) { year = -1; }

                // 旁证：谱系图节点总数（含死者，只增不裁）、本年处理的脏族数、
                // 自上一行以来索引重建次数（按图版本失效重建，成本与图内节点数成正比）。
                int graph_nodes = 0;
                int kin_rebuilds = 0;
                int clan_ties = 0;
                int diag_writes = 0;
                long heap_kb = 0L;
                int gc0 = 0;
                try { heap_kb = GC.GetTotalMemory(false) / 1024L; } catch (Exception) { }
                try { gc0 = GC.CollectionCount(0); } catch (Exception) { }
                try { graph_nodes = GenealogyArchive.Graph.Count; } catch (Exception) { }
                try
                {
                    // 两个「被动发生」的成本由被调方自己攒着，这里取走并清零（它们不能反过来依赖本类：
                    // KinIndex 与 LineageLedger 都被推演工程直链，不能引入 Unity 侧诊断）。
                    // 必须在拼 Ms 之前取：晚了这两个数就写进下一行（Begin 已清零），本列永远为 0。
                    Ms[SegKinRebuild] += KinIndex.TakeRebuildMillis();
                    kin_rebuilds = KinIndex.TakeRebuilds();
                }
                catch (Exception) { }
                try
                {
                    Ms[SegLedgerDiag] += LineageLedger.TakeDiagnosticMillis(out diag_writes);
                    clan_ties = LineageLedger.ClanTieCount;
                }
                catch (Exception) { }

                Row.Append(year).Append(',')
                    .Append(_units).Append(',').Append(_kingdoms).Append(',')
                    .Append(_clans).Append(',').Append(_cities).Append(',')
                    .Append(_reign_facts).Append(',').Append(_lordships).Append(',')
                    .Append(Number(hook_ms));
                for (int i = 0; i < SlotCount; i++) Row.Append(',').Append(Number(Ms[i]));
                Row.Append(',').Append(graph_nodes)
                    .Append(',').Append(_dirty_clans)
                    .Append(',').Append(kin_rebuilds)
                    .Append(',').Append(_facts_calls)
                    .Append(',').Append(_preview_hit)
                    .Append(',').Append(_preview_miss)
                    .Append(',').Append(clan_ties)
                    .Append(',').Append(diag_writes)
                    .Append(',').Append(_ui_clan_index_n)
                    .Append(',').Append(_ui_clan_tree_n)
                    .Append(',').Append(heap_kb)
                    .Append(',').Append(gc0);
                Row.Append('\n');

                File.AppendAllText(path, Row.ToString(), Utf8);
            }
            catch (Exception e)
            {
                if (!_warned)
                {
                    _warned = true;
                    UnityEngine.Debug.LogWarning("[CN_PERF] 年度采样写盘失败（不影响游戏）：" + e.Message);
                }
            }
        }

        /// <summary>收集了一次君统快照（CollectKingshipFacts 每次调用记一次）。</summary>
        internal static void NoteFactsCall()
        {
            if (!ENABLED) return;
            _facts_calls++;
        }

        /// <summary>王储预览：命中缓存 / 现算。</summary>
        internal static void NotePreview(bool pHit)
        {
            if (!ENABLED) return;
            if (pHit) _preview_hit++;
            else _preview_miss++;
        }

        /// <summary>往昔氏族窗口重绘了一次。</summary>
        internal static void NoteUiClanIndex(long pStamp)
        {
            if (!ENABLED || pStamp == 0L) return;
            _ui_clan_index_n++;
            Ms[SegUiClanIndex] += (Stopwatch.GetTimestamp() - pStamp) * 1000.0 / Stopwatch.Frequency;
        }

        /// <summary>宗支图窗口重绘了一次。</summary>
        internal static void NoteUiClanTree(long pStamp)
        {
            if (!ENABLED || pStamp == 0L) return;
            _ui_clan_tree_n++;
            Ms[SegUiClanTree] += (Stopwatch.GetTimestamp() - pStamp) * 1000.0 / Stopwatch.Frequency;
        }

        /// <summary>本年处理了一个脏族（帧泵 PumpPendingClanSweep 里每族调一次）。</summary>
        internal static void NoteDirtyClan()
        {
            if (!ENABLED) return;
            _dirty_clans++;
        }

        /// <summary>作用域计时；关掉采样时返回空壳，Dispose 什么都不做。</summary>
        internal static Scope Sub(int pSlot)
        {
            return ENABLED ? new Scope(pSlot) : new Scope(-1);
        }

        /// <summary>轻量计时起点：不想改缩进的地方用 Stamp/Mark 夹一段。</summary>
        internal static long Stamp()
        {
            return ENABLED ? Stopwatch.GetTimestamp() : 0L;
        }

        /// <summary>把自 pStamp 起的耗时累加进槽位；pStamp 为 0 表示采样关闭。</summary>
        internal static void Mark(int pSlot, long pStamp)
        {
            if (!ENABLED || pStamp == 0L) return;
            Ms[pSlot] += (Stopwatch.GetTimestamp() - pStamp) * 1000.0 / Stopwatch.Frequency;
        }

        /// <summary>换图/读档时清空，别把上一张图的行混进本次启动。</summary>
        internal static void Reset()
        {
            Array.Clear(Ms, 0, Ms.Length);
            _hook_start = 0L;
        }

        internal struct Scope : IDisposable
        {
            private readonly int _slot;
            private readonly long _start;

            internal Scope(int pSlot)
            {
                _slot = pSlot;
                _start = pSlot >= 0 ? Stopwatch.GetTimestamp() : 0L;
            }

            public void Dispose()
            {
                if (_slot < 0) return;
                Ms[_slot] += (Stopwatch.GetTimestamp() - _start) * 1000.0 / Stopwatch.Frequency;
            }
        }

        private static string Number(double pValue)
        {
            return pValue.ToString("0.000", CultureInfo.InvariantCulture);
        }

        private static string PathOf()
        {
            if (!string.IsNullOrEmpty(_path)) return _path;
            try
            {
                string root = null;
                if (ModClass.Instance != null)
                {
                    root = ModClass.Instance.GetDeclaration().FolderPath;
                }
                if (string.IsNullOrEmpty(root)) root = UnityEngine.Application.persistentDataPath;
                if (string.IsNullOrEmpty(root)) return null;

                string dir = Path.Combine(root, FolderName);
                Directory.CreateDirectory(dir);
                _path = Path.Combine(dir, FileName);
                UnityEngine.Debug.Log("[CN_PERF] 年度采样写入 " + _path);
                return _path;
            }
            catch (Exception e)
            {
                if (!_warned)
                {
                    _warned = true;
                    UnityEngine.Debug.LogWarning("[CN_PERF] 年度采样路径不可用：" + e.Message);
                }
                return null;
            }
        }
#else
        internal static void Begin() { }
        internal static void End() { }
        internal static void NoteFactsCall() { }
        internal static void NotePreview(bool hit) { }
        internal static void NoteUiClanIndex(long stamp) { }
        internal static void NoteUiClanTree(long stamp) { }
        internal static void NoteDirtyClan() { }
        internal static void Reset() { }
        internal static long Stamp() => 0;
        internal static void Mark(int slot, long stamp) { }
        internal static PerfProbe.Scope Sub(int slot) => default;
#endif
    }
}
