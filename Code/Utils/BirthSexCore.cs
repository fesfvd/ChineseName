using Chinese_Name.constants;

namespace Chinese_Name.utils
{
    /// <summary>
    /// 出生性别判定（宪法 2.8.1）。纯逻辑：只吃一个 [0,1) 的骰子，不碰游戏类型，
    /// 由 Tools/sim 直链同一份源码验证。
    /// 比例为 <see cref="LineageRules.BIRTH_MALE_PER_HUNDRED"/> : 100（105:100），
    /// 男婴概率 = 105 / (105 + 100) ≈ 0.5122，不是 105%。
    /// </summary>
    public static class BirthSexCore
    {
        /// <summary>生男概率。分母是男女之和（205），不是 100。</summary>
        public static float MaleChance
        {
            get
            {
                int perHundred = LineageRules.BIRTH_MALE_PER_HUNDRED;
                return perHundred / (float)(perHundred + 100);
            }
        }

        /// <summary>骰子落在生男概率左侧则为男，其余为女。骰子越界时按 0 / 1 处理，不抛异常。</summary>
        public static bool IsMale(float pRoll)
        {
            if (pRoll <= 0f) return true;
            if (pRoll >= 1f) return false;
            return pRoll < MaleChance;
        }
    }
}
