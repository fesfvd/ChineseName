#if LEDGER_SIM
namespace Chinese_Name.constants
{
    /// <summary>
    /// 真实开关在 Code/Constants/LineageRules.cs（游戏构建用那份，static readonly）；
    /// 推演工程不链接该文件，这里补一个可写的替身——用例要临时置 true 验收接管路径，
    /// 真实文件里读作常量，所以游戏构建不会因此多出分支。
    /// </summary>
    public static class LineageRules
    {
        public static bool CHRONICLE_TAKEOVER = false;
    }
}
#endif
