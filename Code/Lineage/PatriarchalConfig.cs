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

        /// <summary>承嗣候补保护（宪法 8.5.14）：宗子同房与下一辈旁亲不分宗。</summary>
        public readonly bool EnableHeirPresumptionProtection;

        /// <summary>小宗入继（宪法 6.6 / 9.1.7）：空位时先入继、再摄理。</summary>
        public readonly bool EnableClanAdoption;

        public readonly int BranchSplitGeneration;
        public readonly int MaxRecruit;
        public readonly int MaxBranchSplitPerChief;
        public readonly int EvidenceVersion;
        public readonly bool NormalizeSurnameOnClanJoin;

        // 下面几项严格说不是礼制，而是难度/平衡参数。放在同一个快照里，
        // 是为了让补丁层一个 LineageRules 常量都不用直接读（守门脚本只认这条）。
        public readonly bool DisableShatteredCrown;
        public readonly int ClanSizeSmall;
        public readonly int ClanSizeMedium;
        public readonly int ClanSizeLarge;
        public readonly int ClanSizeDefault;

        /// <summary>宗族巡检节拍（游戏年），见宪法 8.5.2。</summary>
        public readonly int ClanSweepIntervalYears;

        /// <summary>全量复算节拍（游戏年），见宪法 8.5.2。</summary>
        public readonly int ClanFullRecalcIntervalYears;

        /// <summary>P3 继承内核总开关：true 走 SuccessionKernel + SuccessionEffects，false 走旧补丁路径。</summary>
        public readonly bool KernelTakeover;

        /// <summary>P4 宗祧内核总开关：true 走 SuccessionKernel.SelectChief，false 走旧宗祧路径。</summary>
        public readonly bool ChiefKernelTakeover;

        /// <summary>血亲禁婚总开关（宪法 8.7.7）。</summary>
        public readonly bool EnableKinshipMarriageBan;

        /// <summary>旁系禁婚代数（宪法 8.7.2）。</summary>
        public readonly int MarriageBanMaxDistance;

        /// <summary>王位空悬年限（宪法 5.5）；0 或负数表示不设上限。</summary>
        public readonly int KingVacancyMaxYears;

        /// <summary>文化接管总开关（宪法 2.6.7）。</summary>
        public readonly bool EnableCultureTakeover;

        /// <summary>城主任命接管总开关（宪法 2.7.7）。</summary>
        public readonly bool EnableMagistrateTakeover;

        /// <summary>兵役性别开关（宪法 2.9.6）：父系文化必带男性参军优先，平权文化两条都不带。</summary>
        public readonly bool EnableConscriptionLaw;

        public PatriarchalConfig(bool pAdultFirstWithinTier, bool pMaleOnlyFounding,
            bool pFindClanOnNewKingdom, bool pExtinctionFallback, bool pRoyalChiefIsKing,
            bool pEnableBranchSplit, bool pEnableHeirPresumptionProtection, bool pEnableClanAdoption,
            int pBranchSplitGeneration, int pMaxRecruit,
            int pMaxBranchSplitPerChief, int pEvidenceVersion, bool pNormalizeSurnameOnClanJoin,
            bool pDisableShatteredCrown, int pClanSizeSmall, int pClanSizeMedium,
            int pClanSizeLarge, int pClanSizeDefault, bool pKernelTakeover,
            bool pChiefKernelTakeover, int pClanSweepIntervalYears,
            int pClanFullRecalcIntervalYears, bool pEnableKinshipMarriageBan,
            int pMarriageBanMaxDistance, int pKingVacancyMaxYears,
            bool pEnableCultureTakeover, bool pEnableMagistrateTakeover,
            bool pEnableConscriptionLaw)
        {
            ClanSweepIntervalYears = pClanSweepIntervalYears;
            ClanFullRecalcIntervalYears = pClanFullRecalcIntervalYears;

            NormalizeSurnameOnClanJoin = pNormalizeSurnameOnClanJoin;
            DisableShatteredCrown = pDisableShatteredCrown;
            ClanSizeSmall = pClanSizeSmall;
            ClanSizeMedium = pClanSizeMedium;
            ClanSizeLarge = pClanSizeLarge;
            ClanSizeDefault = pClanSizeDefault;
            AdultFirstWithinTier = pAdultFirstWithinTier;
            MaleOnlyFounding = pMaleOnlyFounding;
            FindClanOnNewKingdom = pFindClanOnNewKingdom;
            ExtinctionFallback = pExtinctionFallback;
            RoyalChiefIsKing = pRoyalChiefIsKing;
            EnableBranchSplit = pEnableBranchSplit;
            EnableHeirPresumptionProtection = pEnableHeirPresumptionProtection;
            EnableClanAdoption = pEnableClanAdoption;
            BranchSplitGeneration = pBranchSplitGeneration;
            MaxRecruit = pMaxRecruit;
            MaxBranchSplitPerChief = pMaxBranchSplitPerChief;
            EvidenceVersion = pEvidenceVersion;
            KernelTakeover = pKernelTakeover;
            ChiefKernelTakeover = pChiefKernelTakeover;
            EnableKinshipMarriageBan = pEnableKinshipMarriageBan;
            MarriageBanMaxDistance = pMarriageBanMaxDistance;
            KingVacancyMaxYears = pKingVacancyMaxYears;
            EnableCultureTakeover = pEnableCultureTakeover;
            EnableMagistrateTakeover = pEnableMagistrateTakeover;
            EnableConscriptionLaw = pEnableConscriptionLaw;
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
                LineageRules.ENABLE_HEIR_PRESUMPTION_PROTECTION,
                LineageRules.ENABLE_CLAN_ADOPTION,
                LineageRules.BRANCH_SPLIT_GENERATION,
                LineageRules.MAX_RECRUIT,
                LineageRules.MAX_BRANCH_SPLIT_PER_CHIEF,
                LineageRules.LINE_EVIDENCE_VERSION,
                LineageRules.NORMALIZE_SURNAME_ON_CLAN_JOIN,
                LineageRules.DISABLE_SHATTERED_CROWN,
                LineageRules.CLAN_SIZE_SMALL,
                LineageRules.CLAN_SIZE_MEDIUM,
                LineageRules.CLAN_SIZE_LARGE,
                LineageRules.CLAN_SIZE_DEFAULT,
                LineageRules.SUCCESSION_KERNEL_TAKEOVER,
                LineageRules.CHIEF_KERNEL_TAKEOVER,
                LineageRules.CLAN_SWEEP_INTERVAL_YEARS,
                LineageRules.CLAN_FULL_RECALC_INTERVAL_YEARS,
                LineageRules.ENABLE_KINSHIP_MARRIAGE_BAN,
                LineageRules.MARRIAGE_BAN_MAX_DISTANCE,
                LineageRules.KING_VACANCY_MAX_YEARS,
                LineageRules.ENABLE_CULTURE_TAKEOVER,
                LineageRules.ENABLE_MAGISTRATE_TAKEOVER,
                LineageRules.ENABLE_CONSCRIPTION_LAW);
        }

        public static PatriarchalConfig Default
        {
            get { return FromRules(); }
        }
    }
}
