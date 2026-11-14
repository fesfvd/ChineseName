using Chinese_Name.lineage;

namespace SuccessionSim
{
    /// <summary>
    /// 王位空悬年限推演（宪法 5.5、11.27）。链接的是 KingdomVacancyCore 本体：
    /// 游戏里 PatriarchalSystem.ApplyVacancyLimit 走的就是这两个函数。
    /// </summary>
    internal static partial class Program
    {
        private static void RunKingdomVacancy()
        {
            // 计时未起算：旧档没有 key、或还没被判为空悬，一律不算满期。
            Check("空悬·未起算不算满期", !KingdomVacancyCore.Expired(500, -1, 10));

            // 年限边界：满 10 年才到期，第 9 年不动。
            Check("空悬·第 9 年未满", !KingdomVacancyCore.Expired(109, 100, 10));
            Check("空悬·满 10 年即到期", KingdomVacancyCore.Expired(110, 100, 10));
            Check("空悬·超过年限仍算到期", KingdomVacancyCore.Expired(140, 100, 10));
            Check("空悬·当年空悬当年不算满", !KingdomVacancyCore.Expired(100, 100, 10));

            // 开关：0 与负数表示不设上限，回到 v1.23 的无限等待。
            Check("空悬·上限为 0 表示不设限", !KingdomVacancyCore.Expired(500, 100, 0));
            Check("空悬·上限为负表示不设限", !KingdomVacancyCore.Expired(500, 100, -3));

            // v1.28：母系法度废止，到期一律可强制群雄逐鹿，不再有 FEMALE_ONLY 例外。
            Check("空悬·到期即许裂国（不再按法度分支）", KingdomVacancyCore.Expired(120, 100, 10));
        }
    }
}
