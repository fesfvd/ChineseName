#if LEDGER_SIM
namespace Chinese_Name.constants
{
    /// <summary>
    /// 真实开关在 Code/Constants/LineageRules.cs（游戏构建用那份，public static bool，
    /// 默认 true，由模组设置 chronicle.takeover 运行时切换）；推演工程不链接该文件，
    /// 这里补一个可写替身——用例默认 false，进入接管用例时临时置 true，避免默认值影响其余用例。
    /// </summary>
    public static class LineageRules
    {
        public static bool CHRONICLE_TAKEOVER = false;

        /// <summary>性能汇总日志开关（真实文件里是 readonly false，运行时改常量重启才生效）。</summary>
        public static bool PERF_LOG = false;

        // 门第分档阈值（分则 T5）：PedigreeTierCore.Compute 要读；数值必须与真实
        // Code/Constants/LineageRules.cs 保持一致，改真实阈值时同步这里。
        public static readonly int PEDIGREE_LORDSHIPS_HUMBLE = 1;
        public static readonly int PEDIGREE_LORDSHIPS_NOTED = 3;
        public static readonly int PEDIGREE_REIGNS_NOTED = 1;
        public static readonly int PEDIGREE_REIGNS_MINISTER = 2;
        public static readonly int PEDIGREE_REIGNS_ROYAL = 2;
    }
}
#endif
