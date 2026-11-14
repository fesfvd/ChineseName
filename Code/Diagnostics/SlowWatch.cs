using System.Diagnostics;
using System.Text;

namespace Chinese_Name.diagnostics
{
    /// <summary>
    /// 慢帧看门狗（常开，不依赖 PERF_LOG）：只回答一个问题——游戏卡住的这几秒，主线程停在我们
    /// 哪一段代码里。两条互补的输出：
    ///   1. SLOW：单个测点超过 ReportMs 就立刻写一行，附当前未退出的作用域链；
    ///   2. HANG：MapBox.Update 每帧报到，帧间隔 ≥1 秒说明主线程被同步计算占住，
    ///      这时把未退出的作用域链一并写出——没有退出，就说明卡在里面。
    /// 开销：每进出一次作用域两次取时间戳 + 一次数组写，不分配、无 LINQ。
    /// 看门狗只观察不干预：不抛异常、不改游戏状态，写日志失败也不影响主循环。
    /// </summary>
    internal static class SlowWatch
    {
        /// <summary>单个测点超过这个毫秒数就报 SLOW。</summary>
        internal const double ReportMs = 400.0;

        private const double HangMs = 1000.0;
        private const int MaxOpen = 24;

        private static readonly string[] Open = new string[MaxOpen];
        private static readonly StringBuilder Line = new StringBuilder(160);
        private static int _open;
        private static long _last_frame;
        private static bool _frame_seen;

        internal static void Enter(string pName)
        {
            if (_open < MaxOpen) Open[_open] = pName;
            _open++;
        }

        internal static void Exit()
        {
            if (_open <= 0) return;
            _open--;
            if (_open < MaxOpen) Open[_open] = null;
        }

        internal static void Report(string pName, double pMs)
        {
            if (pMs < ReportMs) return;
            Line.Length = 0;
            Line.Append("[CN_Lineage] SLOW ").Append(pName).Append(' ')
                .Append(pMs.ToString("0")).Append("ms");
            AppendChain(Line);
            UnityEngine.Debug.LogWarning(Line.ToString());
        }

        /// <summary>每帧一次（MapBox.Update prefix）。帧间隔过大 = 主线程被占住。</summary>
        internal static void Frame()
        {
            long now = Stopwatch.GetTimestamp();
            if (_frame_seen)
            {
                double gap = (now - _last_frame) * 1000.0 / Stopwatch.Frequency;
                if (gap >= HangMs)
                {
                    Line.Length = 0;
                    Line.Append("[CN_Lineage] HANG gap=").Append(gap.ToString("0")).Append("ms");
                    AppendChain(Line);
                    UnityEngine.Debug.LogWarning(Line.ToString());
                }
            }

            _frame_seen = true;
            _last_frame = now;
        }

        private static void AppendChain(StringBuilder pLine)
        {
            int count = _open < MaxOpen ? _open : MaxOpen;
            if (count <= 0) return;

            pLine.Append(" open=");
            for (int i = 0; i < count; i++)
            {
                if (i > 0) pLine.Append('>');
                pLine.Append(Open[i]);
            }
        }
    }
}
