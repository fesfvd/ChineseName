using Chinese_Name.constants;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 宗法规则的不可变快照。生产代码在 ModClass 启动时取一次，
    /// 测试可以显式注入一组值，避免宪法去读全局静态开关。
    /// </summary>
    public sealed class PatriarchalConfig
    {
        public readonly bool AdultFirstWithinTier;
        public readonly bool MaleOnlyFounding;
        public readonly bool FindClanOnNewKingdom;
        public readonly bool ExtinctionFallback;
        public readonly bool RoyalChiefIsKing;
        public readonly bool EnableBranchSplit;
        public readonly int BranchSplitGeneration;
        public readonly int MaxRecruit;
        public readonly int MaxBranchSplitPerChief;
        public readonly int EvidenceVersion;

        public PatriarchalConfig(bool pAdultFirstWithinTier, bool pMaleOnlyFounding,
            bool pFindClanOnNewKingdom, bool pExtinctionFallback, bool pRoyalChiefIsKing,
            bool pEnableBranchSplit, int pBranchSplitGeneration, int pMaxRecruit,
            int pMaxBranchSplitPerChief, int pEvidenceVersion)
        {
            AdultFirstWithinTier = pAdultFirstWithinTier;
            MaleOnlyFounding = pMaleOnlyFounding;
            FindClanOnNewKingdom = pFindClanOnNewKingdom;
            ExtinctionFallback = pExtinctionFallback;
            RoyalChiefIsKing = pRoyalChiefIsKing;
            EnableBranchSplit = pEnableBranchSplit;
            BranchSplitGeneration = pBranchSplitGeneration;
            MaxRecruit = pMaxRecruit;
            MaxBranchSplitPerChief = pMaxBranchSplitPerChief;
            EvidenceVersion = pEvidenceVersion;
        }

        public static PatriarchalConfig FromRules()
        {
            return new PatriarchalConfig(
                LineageRules.ADULT_FIRST,
                LineageRules.MALE_ONLY_FOUNDING,
                LineageRules.FOUND_CLAN_ON_NEW_KINGDOM,
                LineageRules.EXTINCTION_FALLBACK,
                LineageRules.ROYAL_CHIEF_IS_KING,
                LineageRules.ENABLE_BRANCH_SPLIT,
                LineageRules.BRANCH_SPLIT_GENERATION,
                LineageRules.MAX_RECRUIT,
                LineageRules.MAX_BRANCH_SPLIT_PER_CHIEF,
                LineageRules.LINE_EVIDENCE_VERSION);
        }

        public static PatriarchalConfig Default
        {
            get { return FromRules(); }
        }
    }
}
