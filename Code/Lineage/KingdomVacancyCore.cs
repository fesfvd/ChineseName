namespace Chinese_Name.lineage
{
    /// <summary>
    /// 王位空悬年限（宪法 5.5）：空悬满年限即强制群雄逐鹿。
    /// 纯逻辑，不引用任何游戏类型，由 Tools/sim 直链推演。
    /// </summary>
    public static class KingdomVacancyCore
    {
        /// <summary>
        /// 是否已满年限。pSinceYear &lt; 0 表示还没开始计时（旧档或尚未判定为空悬），
        /// 任何情况下都不算满期；pLimitYears &lt;= 0 表示不设上限。
        /// </summary>
        public static bool Expired(int pYear, int pSinceYear, int pLimitYears)
        {
            if (pSinceYear < 0) return false;
            if (pLimitYears <= 0) return false;
            return pYear - pSinceYear >= pLimitYears;
        }

    }
}
