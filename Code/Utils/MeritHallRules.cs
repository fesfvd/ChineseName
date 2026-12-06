using System;

namespace Chinese_Name.utils;

/// <summary>宪法 10.13 文武累计功绩模型常量（规则版本 2）；所有校准只改这一份单一事实源。</summary>
internal static class MeritHallRules
{
    public const int RuleVersion = 2;
    public const double QualifyThreshold = 60.0;

    // 文治 C = B + N + G + R
    public const double CivilTenurePerYear = 1.0;
    public const double CivilTenureCap = 30.0;
    public static readonly double CivilPopScaleK = 2.0 / (Math.Sqrt(110.0) - Math.Sqrt(100.0));
    public const double CivilPeacetimeLossRate = 1.0;
    public const double CivilWartimeLossRate = 0.5;
    // 历史落盘与事实装配沿用 5*Δu 单位；只在评分时换算，不改变旧字段语义。
    public const double CivilMaterialStoredPerRatio = 5.0;
    public const double CivilMaterialStoredCap = 5.0;
    public const double CivilMaterialScoreMultiplier = 2.0;
    public const double CivilMaterialCap = 10.0;
    public const int CivilMaterialConfirmYears = 3;
    public const int CivilMaterialRefPopFloor = 20;
    public const double CivilRegencyPerTerm = 5.0;
    public const double CivilRegencyCap = 10.0;

    // 武功 M = S + 20*A + 0.75*K + 15*J + 30*King + 5*Fallen
    public const double MilitaryTenurePerYear = 1.0;
    public const double MilitaryTenureCap = 30.0;
    public const double MilitarySiegePoints = 20.0;
    public const double MilitaryWarriorKillPoints = 0.75;
    public const double MilitaryCaptainBonusPoints = 15.0;
    public const double MilitaryKingPoints = 30.0;
    public const double MilitaryFallenPoints = 5.0;

    // 席位与安全上限
    public const int DefaultWingCap = 12;
    public const int MaxWingCap = 24;
    public const int GalleryCap = 24;

    // 一次性 v25→v26 旧规迁移快照只读阈值（不参与现行 60 分自动排位）
    public const int LegacyCivilYearsThreshold = 25;
    public const int LegacyCivilMultiCityYears = 15;
    public const int LegacyCivilMultiCityCount = 2;
    public const int LegacyCivilClanChiefYears = 10;
    public const int LegacyMilitaryCampaignMinWars = 2;
    public const int LegacyMilitaryCampaignMinWins = 1;
    public const int LegacyMilitaryCampaignMinKills = 15;
    public const int LegacyMilitaryHighKillsThreshold = 30;
    public const int LegacyMilitarySlainKingThreshold = 1;
    public const int LegacyMilitarySlainLeadersThreshold = 2;
    public const int LegacyMilitaryFallenMinKills = 10;
}
