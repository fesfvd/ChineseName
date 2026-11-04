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

        public static LineageLawSet Matriarchy
        {
            get
            {
                return new LineageLawSet(GenderLaw.FemaleOnly, DescentLaw.Matrilineal,
                    ClanLineLaw.Matriarchal);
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
    /// 固定优先级：
    ///   1. 父母任一方是平权种族（精灵）→ Equal / Bilateral / Ranked；
    ///   2. 否则父文化有母系证据 → FemaleOnly / Matrilineal / Matriarchal；
    ///      父文化缺失时看母文化，再缺失看子文化；
    ///   3. 其余 → MaleOnly / Patrilineal / Patrilineal。
    ///
    /// 注意：这条规则只决定「合法线走父还是走母」，不决定女性能不能继承。
    /// 「女性不得开国」由宪法 C4 单独处理，不能混进这里。
    /// </summary>
    public static class LineageCulturePolicy
    {
        public const int EVIDENCE_VERSION = 1;

        /// <summary>
        /// 带「文化是否存在」标志的完整入口。父文化存在但不是母系时，不能被母文化的母系证据翻盘。
        /// </summary>
        public static LineageLawSet Resolve(
            bool pFatherCultureKnown,
            bool pMotherCultureKnown,
            bool pChildCultureKnown,
            bool pFatherEgalitarian,
            bool pMotherEgalitarian,
            bool pFatherMatriarchal,
            bool pMotherMatriarchal,
            bool pChildMatriarchal)
        {
            // 种族平权优先于文化；任何一方是精灵，子女都按平权法度。
            if (pFatherEgalitarian || pMotherEgalitarian) return LineageLawSet.Egalitarian;

            bool matriarchal;
            if (pFatherCultureKnown)
            {
                matriarchal = pFatherMatriarchal;
            }
            else if (pMotherCultureKnown)
            {
                matriarchal = pMotherMatriarchal;
            }
            else
            {
                matriarchal = pChildCultureKnown && pChildMatriarchal;
            }

            return matriarchal ? LineageLawSet.Matriarchy : LineageLawSet.Patriarchy;
        }
    }
}
