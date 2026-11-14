namespace Chinese_Name.lineage
{
    /// <summary>
    /// 一组法理预设：性别法、血统法、族属法。三者必须分开存，
    /// 否则「精灵男女平等」会被误写成「母系」，或者「母系文化」被误当成「女性可开国」。
    /// </summary>
    public readonly struct LineageLawSet
    {
        public readonly GenderLaw Gender;
        public readonly DescentLaw Descent;
        public readonly ClanLineLaw ClanLine;

        public LineageLawSet(GenderLaw pGender, DescentLaw pDescent, ClanLineLaw pClanLine)
        {
            Gender = pGender;
            Descent = pDescent;
            ClanLine = pClanLine;
        }

        public static LineageLawSet Patriarchy
        {
            get
            {
                return new LineageLawSet(GenderLaw.MaleOnly, DescentLaw.Patrilineal,
                    ClanLineLaw.Patrilineal);
            }
        }

        public static LineageLawSet Egalitarian
        {
            get
            {
                return new LineageLawSet(GenderLaw.Equal, DescentLaw.Bilateral,
                    ClanLineLaw.Ranked);
            }
        }
    }

    /// <summary>
    /// 出生时决定法理线的纯策略。不引用游戏类型，Tools/sim 可直接链接。
    ///
    /// 固定优先级（宪法 2.4.1 / v1.28）：
    ///   1. 父母任一方是平权种族（精灵）→ Equal / Bilateral / Ranked；
    ///   2. 其余 → MaleOnly / Patrilineal / Patrilineal。
    ///
    /// 文化不再参与判定：母系法度已废止（宪法 2.3.2、11.32），文化只保留外观，
    /// 不再影响继承与族属。这条规则只决定「合法线走父还是走母」，不决定女性能不能继承；
    /// 「女性不得开国」由宪法 C4 单独处理，不能混进这里。
    /// </summary>
    public static class LineageCulturePolicy
    {
        public const int EVIDENCE_VERSION = 1;

        /// <summary>
        /// 唯一入口：只看父母是否为平权种族（精灵）。任何一方是精灵，子女都按平权法度；
        /// 其余一律父系。文化已退出判定（宪法 2.4.1 / v1.28）。
        /// </summary>
        public static LineageLawSet Resolve(bool pFatherEgalitarian, bool pMotherEgalitarian)
        {
            if (pFatherEgalitarian || pMotherEgalitarian) return LineageLawSet.Egalitarian;
            return LineageLawSet.Patriarchy;
        }
    }
}
