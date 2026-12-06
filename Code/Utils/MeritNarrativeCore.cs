using System;
using System.Collections.Generic;
using System.Globalization;

namespace Chinese_Name.utils;

internal enum MeritEmphasis
{
    Normal = 0,
    Gold = 1,
    Civil = 2,
    Martial = 3,
    Muted = 4,
    Warn = 5
}

internal sealed class MeritStatTile
{
    public string label = string.Empty;
    public string value = string.Empty;
    public string sub = string.Empty;
    public MeritEmphasis emphasis;
}

internal sealed class MeritDeedRow
{
    public string title = string.Empty;
    public string rightMeta = string.Empty;
    public string detail = string.Empty;
    public MeritEmphasis emphasis;
}

internal sealed class MeritScoreRow
{
    public string label = string.Empty;
    public string detail = string.Empty;
    public string value = string.Empty;
    public MeritEmphasis emphasis;
}

/// <summary>
/// 功臣叙事与事迹档案的纯逻辑投影（服务凌烟阁正榜、当朝俊彦、待证及太庙两庑详情）。
/// 只读消费 MeritCandidate，不修改计分规则、不落盘、不依赖 Unity/游戏类型。
/// </summary>
internal sealed class MeritNarrativeProfile
{
    public bool hasCivil;
    public bool hasMilitary;
    public MeritWing primaryWing = MeritWing.EastCivil;
    public string summaryParagraph = string.Empty;
    public string shortHighlight = string.Empty;
    public string slainFootnote = string.Empty;
    public string warSummary = string.Empty;
    public List<MeritStatTile> civilTiles = new List<MeritStatTile>();
    public List<MeritStatTile> militaryTiles = new List<MeritStatTile>();
    public List<MeritDeedRow> civilCityRows = new List<MeritDeedRow>();
    public List<MeritDeedRow> regencyRows = new List<MeritDeedRow>();
    public List<MeritDeedRow> siegeRows = new List<MeritDeedRow>();
    public List<MeritDeedRow> generalshipRows = new List<MeritDeedRow>();
    public List<MeritScoreRow> civilScoreRows = new List<MeritScoreRow>();
    public List<MeritScoreRow> militaryScoreRows = new List<MeritScoreRow>();
}

internal static class MeritNarrativeCore
{
    private const double Eps = 1e-6;

    public static MeritNarrativeProfile Build(MeritCandidate pCand, Func<string, string, string> pLoc = null)
    {
        Func<string, string, string> L = pLoc ?? ((_, fb) => fb);
        var profile = new MeritNarrativeProfile();
        if (pCand == null) return profile;

        profile.hasCivil = pCand.civilCoverage != MeritCoverage.None;
        profile.hasMilitary = pCand.militaryCoverage != MeritCoverage.None;
        profile.primaryWing = MeritHallCore.BestDisplayWing(pCand);
        profile.shortHighlight = BuildShortHighlight(pCand, L);

        if (profile.hasCivil)
        {
            BuildCivilTiles(pCand, profile.civilTiles, L);
            BuildCivilCityRows(pCand, profile.civilCityRows, L);
            BuildRegencyRows(pCand, profile.regencyRows, L);
            BuildCivilScoreRows(pCand, profile.civilScoreRows, L);
        }

        if (profile.hasMilitary)
        {
            BuildMilitaryTiles(pCand, profile.militaryTiles, L);
            BuildSiegeRows(pCand, profile.siegeRows, L);
            BuildGeneralshipRows(pCand, profile.generalshipRows, L);
            profile.warSummary = BuildWarSummary(pCand, L);
            BuildMilitaryScoreRows(pCand, profile.militaryScoreRows, L);
            if (pCand.leadersSlain > 0)
            {
                profile.slainFootnote = string.Format(
                    L("cn_merit_narr_leaders_note", "另有战时斩敌城主 {0} 人，载入史册以彰武勋（不另计入评分）。"),
                    pCand.leadersSlain);
            }
        }

        profile.summaryParagraph = BuildSummaryParagraph(pCand, profile, L);
        return profile;
    }

    /// <summary>供正榜画卡、当朝俊彦列表卡与太庙铭牌共用的精炼功绩亮眼短语。</summary>
    public static string BuildShortHighlight(MeritCandidate pCand, Func<string, string, string> pLoc = null)
    {
        Func<string, string, string> L = pLoc ?? ((_, fb) => fb);
        if (pCand == null) return string.Empty;
        if (pCand.decreed && !pCand.civilQualified && !pCand.militaryQualified
            && pCand.civilCoverage == MeritCoverage.None && pCand.militaryCoverage == MeritCoverage.None)
            return L("cn_lingyan_ep_decreed", "敕赐入阁绘像");

        MeritWing w = MeritHallCore.BestDisplayWing(pCand);
        if (w == MeritWing.WestMilitary)
        {
            if (pCand.kingsSlain > 0)
            {
                return pCand.fallenInBattle
                    ? string.Format(L("cn_merit_hl_king_fallen", "亲斩敌王 {0} 人 · 战殁沙场"), pCand.kingsSlain)
                    : string.Format(L("cn_merit_hl_king", "亲斩敌王 {0} 人 · 功震三军"), pCand.kingsSlain);
            }
            int siegeCount = pCand.siegeDetails != null ? pCand.siegeDetails.Count : 0;
            if (siegeCount >= 2 && pCand.fallenInBattle)
                return string.Format(L("cn_merit_hl_sieges_fallen", "破城 {0} 座 · 战殁沙场"), siegeCount);
            if (siegeCount >= 2)
                return string.Format(L("cn_merit_hl_sieges", "破城 {0} 座 · 斩敌 {1} 人"), siegeCount, DisplayKills(pCand));
            if (pCand.strictCaptainsJ > 0)
                return string.Format(L("cn_merit_hl_cap", "斩敌将 {0} 人 · 斩敌 {1} 人"), pCand.strictCaptainsJ, DisplayKills(pCand));
            if (siegeCount == 1)
            {
                string cn = CleanCityName(pCand.siegeDetails[0].cityName, pCand.siegeDetails[0].cityId, L);
                return string.Format(L("cn_merit_hl_siege_one", "攻克{0} · 斩敌 {1} 人"), cn, DisplayKills(pCand));
            }
            int kills = DisplayKills(pCand);
            if (kills > 0)
                return string.Format(L("cn_merit_hl_kill", "阵斩敌卒 {0} 人"), kills);
            if (pCand.fallenInBattle)
                return L("cn_temple_mil_fallen", "战殁沙场");
            if (pCand.wars > 0)
                return string.Format(L("cn_merit_hl_wars", "从征 {0} 役 · 胜 {1}"), pCand.wars, pCand.wins);
            if (!pCand.statsKnown && pCand.militaryCoverage == MeritCoverage.Partial)
                return L("cn_merit_hl_mil_partial", "统军有据 · 战绩失载");
            return L("cn_merit_hl_garrison", "统军守境");
        }

        if (pCand.regentCount > 0 && pCand.civilYears > 0)
            return string.Format(L("cn_merit_hl_regent_gov", "治邑 {0} 年 · 辅政 {1} 任"), pCand.civilYears, pCand.regentCount);
        if (pCand.regentCount > 0)
            return string.Format(L("cn_temple_civil_regent", "辅政 {0} 任"), pCand.regentCount);
        if (pCand.civilPopN >= 15.0)
            return string.Format(L("cn_lingyan_ep_pop", "治邑 {0} 载 · 民庶繁盛"), pCand.civilYears);
        if (pCand.civilPopN >= 1.5 && pCand.civilYears > 0)
            return string.Format(L("cn_merit_hl_pop_steady", "治邑 {0} 年 · 民生稳增"), pCand.civilYears);
        if (pCand.civilMaterialG >= 2.0 && pCand.civilYears > 0)
            return string.Format(L("cn_merit_hl_mat", "治邑 {0} 年 · 充实积储"), pCand.civilYears);
        if (pCand.civilYears > 0 && pCand.cityCount >= 2)
            return string.Format(L("cn_merit_hl_multi_city", "历守 {0} 城 · 实职 {1} 年"), pCand.cityCount, pCand.civilYears);
        if (pCand.civilYears > 0)
            return string.Format(L("cn_temple_civil_single", "太守实职 {0} 年"), pCand.civilYears);
        return L("cn_temple_civil_brief", "文治入祀");
    }

    // ---------------------------------------------------------------- 核心四宫格

    private static void BuildCivilTiles(MeritCandidate pCand, List<MeritStatTile> pTiles, Func<string, string, string> L)
    {
        bool partialNoCity = pCand.civilCoverage == MeritCoverage.Partial
            && (pCand.cityBreakdowns == null || pCand.cityBreakdowns.Count == 0);

        pTiles.Add(new MeritStatTile
        {
            label = L("cn_merit_tile_tenure", "治邑"),
            value = string.Format(L("cn_merit_val_years", "{0} 年"), pCand.civilYears),
            sub = L("cn_merit_sub_tenure", "太守实职"),
            emphasis = pCand.civilYears >= 20 ? MeritEmphasis.Gold : pCand.civilYears > 0 ? MeritEmphasis.Civil : MeritEmphasis.Muted
        });

        pTiles.Add(new MeritStatTile
        {
            label = L("cn_merit_tile_cities", "历城"),
            value = string.Format(L("cn_merit_val_cities", "{0} 座"), pCand.cityCount),
            sub = pCand.cityCount >= 2 ? L("cn_merit_sub_multi_city", "转任多郡") : L("cn_merit_sub_city", "守土郡邑"),
            emphasis = pCand.cityCount >= 2 ? MeritEmphasis.Civil : pCand.cityCount > 0 ? MeritEmphasis.Normal : MeritEmphasis.Muted
        });

        string popMood = partialNoCity ? L("cn_merit_short_lost", "失载") : PopMoodLabel(pCand.civilPopN, pCand.popHasNegative, L);
        string popSub = partialNoCity ? L("cn_merit_partial_hint", "有据片段") : SignedScore(pCand.civilPopN) + L("cn_merit_unit_pts", " 分");
        MeritEmphasis popEmph = partialNoCity ? MeritEmphasis.Muted
            : pCand.civilPopN >= 15.0 ? MeritEmphasis.Gold
            : pCand.civilPopN >= 1.5 ? MeritEmphasis.Civil
            : pCand.civilPopN <= -1.5 ? MeritEmphasis.Warn
            : MeritEmphasis.Muted;
        pTiles.Add(new MeritStatTile
        {
            label = L("cn_merit_tile_pop", "民生"),
            value = popMood,
            sub = popSub,
            emphasis = popEmph
        });

        if (pCand.regentCount > 0)
        {
            pTiles.Add(new MeritStatTile
            {
                label = L("cn_merit_tile_regent", "辅政"),
                value = string.Format(L("cn_merit_val_terms", "{0} 任"), pCand.regentCount),
                sub = L("cn_merit_sub_regent", "托孤幼主"),
                emphasis = MeritEmphasis.Gold
            });
        }
        else
        {
            string matMood = partialNoCity ? L("cn_merit_short_lost", "失载") : MaterialMoodLabel(pCand.civilMaterialG, L);
            string matSub = partialNoCity ? L("cn_merit_partial_hint", "有据片段")
                : (pCand.civilMaterialG > 0.05 ? "+" + FormatScore(pCand.civilMaterialG) + L("cn_merit_unit_pts", " 分")
                    : L("cn_merit_sub_mat_flat", "木石持平"));
            pTiles.Add(new MeritStatTile
            {
                label = L("cn_merit_tile_material", "积储"),
                value = matMood,
                sub = matSub,
                emphasis = partialNoCity ? MeritEmphasis.Muted
                    : pCand.civilMaterialG >= 4.0 ? MeritEmphasis.Gold
                    : pCand.civilMaterialG >= 0.5 ? MeritEmphasis.Civil
                    : MeritEmphasis.Muted
            });
        }
    }

    private static void BuildMilitaryTiles(MeritCandidate pCand, List<MeritStatTile> pTiles, Func<string, string, string> L)
    {
        bool statsMissing = !pCand.statsKnown && pCand.strictKillsK == 0 && pCand.kills == 0;
        bool useLegacyKills = pCand.strictKillsK == 0 && pCand.kills > 0;
        int kills = useLegacyKills ? pCand.kills : pCand.strictKillsK;
        bool useLegacyCap = pCand.strictCaptainsJ == 0 && pCand.captainsSlain > 0 && useLegacyKills;
        int captains = useLegacyCap ? pCand.captainsSlain : pCand.strictCaptainsJ;

        pTiles.Add(new MeritStatTile
        {
            label = L("cn_merit_tile_kills", "斩敌"),
            value = statsMissing ? L("cn_merit_short_lost", "失载") : string.Format(L("cn_merit_val_people", "{0} 人"), kills),
            sub = statsMissing ? L("cn_merit_sub_lost", "战绩未录")
                : useLegacyKills ? L("cn_merit_sub_kills_legacy", "旧口径战杀")
                : L("cn_merit_sub_kills", "敌军战士"),
            emphasis = statsMissing || kills == 0 ? MeritEmphasis.Muted
                : kills >= 20 ? MeritEmphasis.Gold : MeritEmphasis.Martial
        });

        string capSub = statsMissing ? L("cn_merit_sub_lost", "战绩未录")
            : pCand.leadersSlain > 0 ? string.Format(L("cn_merit_sub_also_leaders", "另斩城主 {0}"), pCand.leadersSlain)
            : L("cn_merit_sub_captains", "敌军都尉");
        pTiles.Add(new MeritStatTile
        {
            label = L("cn_merit_tile_captains", "斩将"),
            value = statsMissing ? L("cn_merit_short_lost", "失载") : string.Format(L("cn_merit_val_people", "{0} 人"), captains),
            sub = capSub,
            emphasis = statsMissing || captains == 0 ? MeritEmphasis.Muted
                : captains >= 2 ? MeritEmphasis.Gold : MeritEmphasis.Martial
        });

        pTiles.Add(new MeritStatTile
        {
            label = L("cn_merit_tile_kings", "斩王"),
            value = statsMissing ? L("cn_merit_short_lost", "失载") : string.Format(L("cn_merit_val_people", "{0} 人"), pCand.kingsSlain),
            sub = statsMissing ? L("cn_merit_sub_lost", "战绩未录")
                : pCand.kingsSlain > 0 ? L("cn_merit_sub_kings_hit", "亲斩敌君")
                : L("cn_merit_sub_none", "尚无"),
            emphasis = pCand.kingsSlain > 0 ? MeritEmphasis.Gold : MeritEmphasis.Muted
        });

        int siegeCount = pCand.siegeDetails != null ? pCand.siegeDetails.Count : 0;
        if (siegeCount > 0 || pCand.wars == 0)
        {
            string siegeSub = pCand.wars > 0
                ? string.Format(L("cn_merit_sub_wars_wins", "从征 {0} 役 · 胜 {1}"), pCand.wars, pCand.wins)
                : siegeCount > 0
                    ? string.Format(L("cn_merit_sub_siege_share", "累计 {0} 攻城功"), FormatScore(pCand.militarySiegeA))
                    : pCand.fallenInBattle ? L("cn_temple_mil_fallen", "战殁沙场") : L("cn_merit_sub_none", "尚无");
            pTiles.Add(new MeritStatTile
            {
                label = L("cn_merit_tile_sieges", "破城"),
                value = string.Format(L("cn_merit_val_cities", "{0} 座"), siegeCount),
                sub = siegeSub,
                emphasis = siegeCount >= 2 ? MeritEmphasis.Gold : siegeCount == 1 ? MeritEmphasis.Martial : MeritEmphasis.Muted
            });
        }
        else
        {
            pTiles.Add(new MeritStatTile
            {
                label = L("cn_merit_tile_wars", "从征"),
                value = string.Format(L("cn_merit_val_wars", "{0} 役"), pCand.wars),
                sub = string.Format(L("cn_merit_sub_wins", "克捷 {0} 役"), pCand.wins),
                emphasis = pCand.wins > 0 ? MeritEmphasis.Martial : MeritEmphasis.Muted
            });
        }
    }

    // ---------------------------------------------------------------- 叙事纪略

    private static string BuildSummaryParagraph(MeritCandidate pCand, MeritNarrativeProfile pProfile, Func<string, string, string> L)
    {
        var blocks = new List<string>();
        string civilText = pProfile.hasCivil ? BuildCivilNarrative(pCand, L) : string.Empty;
        string milText = pProfile.hasMilitary ? BuildMilitaryNarrative(pCand, L) : string.Empty;

        if (pProfile.hasCivil && pProfile.hasMilitary)
        {
            if (pProfile.primaryWing == MeritWing.WestMilitary)
            {
                if (!string.IsNullOrEmpty(milText)) blocks.Add(milText);
                if (!string.IsNullOrEmpty(civilText)) blocks.Add(civilText);
            }
            else
            {
                if (!string.IsNullOrEmpty(civilText)) blocks.Add(civilText);
                if (!string.IsNullOrEmpty(milText)) blocks.Add(milText);
            }
        }
        else
        {
            if (!string.IsNullOrEmpty(civilText)) blocks.Add(civilText);
            if (!string.IsNullOrEmpty(milText)) blocks.Add(milText);
        }

        if (blocks.Count == 0)
        {
            if (pCand.decreed) return L("cn_merit_narr_decreed_only", "经君主特旨敕定入榜，本朝暂无可考详细治绩或战功记录。");
            return L("cn_merit_narr_empty", "本朝尚无可考治绩或战功明细。");
        }
        return string.Join("\n", blocks);
    }

    private static string BuildCivilNarrative(MeritCandidate pCand, Func<string, string, string> L)
    {
        var sentences = new List<string>();
        List<string> cityNames = CollectCivilCityNames(pCand, L);
        string spanText = CivilOverallSpanText(pCand, L);

        if (pCand.civilYears > 0)
        {
            string cityClause = FormatNameList(cityNames, 3, L);
            if (cityNames.Count <= 1)
            {
                string place = cityNames.Count == 1 ? cityNames[0] : L("cn_merit_place_local", "郡邑");
                sentences.Add(!string.IsNullOrEmpty(spanText)
                    ? string.Format(L("cn_merit_narr_civ_one_span", "{0}任{1}太守，实职 {2} 年。"), spanText, place, pCand.civilYears)
                    : string.Format(L("cn_merit_narr_civ_one", "曾任{0}太守，实职 {1} 年。"), place, pCand.civilYears));
            }
            else
            {
                sentences.Add(!string.IsNullOrEmpty(spanText)
                    ? string.Format(L("cn_merit_narr_civ_multi_span", "{0}历守{1}等 {2} 城，累计太守实职 {3} 年。"), spanText, cityClause, pCand.cityCount, pCand.civilYears)
                    : string.Format(L("cn_merit_narr_civ_multi", "历守{0}等 {1} 城，累计太守实职 {2} 年。"), cityClause, pCand.cityCount, pCand.civilYears));
            }

            // 民生与积储评估
            var effects = new List<string>();
            if (pCand.cityBreakdowns != null && pCand.cityBreakdowns.Count > 0)
            {
                if (pCand.civilPopN >= 20.0) effects.Add(L("cn_merit_narr_pop_boom", "任内治下民庶繁盛，户口大增"));
                else if (pCand.civilPopN >= 6.0) effects.Add(L("cn_merit_narr_pop_rise", "任内治下民生兴旺，治政有成"));
                else if (pCand.civilPopN >= 1.5) effects.Add(L("cn_merit_narr_pop_steady", "任内治下民生稳增，郡境安靖"));
                else if (pCand.civilPopN <= -1.5 && pCand.popHasNegative) effects.Add(L("cn_merit_narr_pop_warloss", "任内历经兵燹，城中人口有所折损"));
                else if (pCand.civilPopN <= -1.5) effects.Add(L("cn_merit_narr_pop_drop", "任内治下人口有所回落"));
                else effects.Add(L("cn_merit_narr_pop_calm", "任内郡治平稳"));

                if (pCand.civilMaterialG >= 4.0) effects.Add(L("cn_merit_narr_mat_rich", "且充实城中木石积储"));
                else if (pCand.civilMaterialG >= 0.8) effects.Add(L("cn_merit_narr_mat_gain", "并略有木石积储增益"));
            }
            if (effects.Count > 0)
                sentences.Add(string.Join(L("cn_merit_comma", "，"), effects) + L("cn_merit_period", "。"));
        }

        if (pCand.regentCount > 0)
        {
            List<string> monarchs = CollectRegentMonarchs(pCand);
            if (monarchs.Count > 0)
            {
                sentences.Add(string.Format(L("cn_merit_narr_regent_named", "曾任幼主辅政 {0} 任，辅佐{1}稳持朝政。"),
                    pCand.regentCount, FormatNameList(monarchs, 2, L)));
            }
            else
            {
                sentences.Add(string.Format(L("cn_merit_narr_regent", "曾任幼主辅政 {0} 任，稳持朝政。"), pCand.regentCount));
            }
        }

        if (pCand.civilCoverage == MeritCoverage.Partial)
            sentences.Add(L("cn_merit_narr_civ_partial", "部分早期任期治绩记录未全，不以零计。"));

        return string.Concat(sentences);
    }

    private static string BuildMilitaryNarrative(MeritCandidate pCand, Func<string, string, string> L)
    {
        var sentences = new List<string>();
        List<string> armyNames = CollectArmyNames(pCand);
        string spanText = MilitaryOverallSpanText(pCand, L);

        // 1. 统军与从征
        var leadParts = new List<string>();
        if (armyNames.Count > 0)
        {
            string armies = FormatNameList(armyNames, 2, L);
            leadParts.Add(!string.IsNullOrEmpty(spanText)
                ? string.Format(L("cn_merit_narr_mil_lead_span", "{0}统领{1}"), spanText, armies)
                : string.Format(L("cn_merit_narr_mil_lead", "曾统领{0}"), armies));
        }
        else if (!string.IsNullOrEmpty(spanText))
        {
            leadParts.Add(string.Format(L("cn_merit_narr_mil_generic_span", "{0}领兵出征"), spanText));
        }
        else
        {
            leadParts.Add(L("cn_merit_narr_mil_generic", "曾任本朝都尉"));
        }

        if (pCand.wars > 0)
        {
            leadParts.Add(pCand.wins > 0
                ? string.Format(L("cn_merit_narr_mil_wars_win", "从征 {0} 役、克捷 {1} 役"), pCand.wars, pCand.wins)
                : string.Format(L("cn_merit_narr_mil_wars", "从征 {0} 役"), pCand.wars));
        }
        else if (DisplayKills(pCand) == 0 && (pCand.siegeDetails == null || pCand.siegeDetails.Count == 0) && pCand.statsKnown)
        {
            leadParts.Add(L("cn_merit_narr_mil_peacetime", "驻防守境，尚未经大战立功"));
        }
        sentences.Add(string.Join(L("cn_merit_comma", "，"), leadParts) + L("cn_merit_period", "。"));

        // 2. 破城与斩获（武官最核心的叙事高光）
        var featParts = new List<string>();
        if (pCand.siegeDetails != null && pCand.siegeDetails.Count > 0)
        {
            List<string> conquered = CollectSiegeCityNames(pCand, L);
            if (conquered.Count == 1)
                featParts.Add(string.Format(L("cn_merit_narr_siege_one", "参与攻克{0}"), conquered[0]));
            else
                featParts.Add(string.Format(L("cn_merit_narr_siege_multi", "先后参与攻克{0}等 {1} 城"), FormatNameList(conquered, 3, L), pCand.siegeDetails.Count));
        }

        int kills = DisplayKills(pCand);
        int caps = DisplayCaptains(pCand);
        var slayClauses = new List<string>();
        if (kills > 0) slayClauses.Add(string.Format(L("cn_merit_narr_slay_soldiers", "阵斩敌卒 {0} 人"), kills));
        if (caps > 0) slayClauses.Add(string.Format(L("cn_merit_narr_slay_caps", "斩敌将 {0} 人"), caps));
        if (pCand.kingsSlain > 0) slayClauses.Add(string.Format(L("cn_merit_narr_slay_kings", "亲斩敌王 {0} 人"), pCand.kingsSlain));
        if (pCand.leadersSlain > 0) slayClauses.Add(string.Format(L("cn_merit_narr_slay_leaders", "斩敌城主 {0} 人"), pCand.leadersSlain));
        if (slayClauses.Count > 0)
            featParts.Add(string.Join(L("cn_merit_dunhao", "、"), slayClauses));

        if (pCand.fallenInBattle)
            featParts.Add(L("cn_merit_narr_fallen", "终战殁沙场"));

        if (featParts.Count > 0)
            sentences.Add(string.Join(L("cn_merit_comma", "，"), featParts) + L("cn_merit_period", "。"));

        if (pCand.militaryCoverage == MeritCoverage.Partial)
            sentences.Add(L("cn_merit_narr_mil_partial", "部分任期属旧档补录或记录未全，战绩以已证为下界。"));

        return string.Concat(sentences);
    }

    // ---------------------------------------------------------------- 详细事迹列表

    private static void BuildCivilCityRows(MeritCandidate pCand, List<MeritDeedRow> pRows, Func<string, string, string> L)
    {
        var byCity = new Dictionary<long, CityAgg>();
        var order = new List<long>();

        if (pCand.civilServices != null)
        {
            foreach (MeritServiceSpan s in pCand.civilServices)
            {
                if (s == null || s.cityId < 0) continue;
                CityAgg agg;
                if (!byCity.TryGetValue(s.cityId, out agg))
                {
                    agg = new CityAgg { cityId = s.cityId };
                    byCity[s.cityId] = agg;
                    order.Add(s.cityId);
                }
                if (string.IsNullOrEmpty(agg.cityName) && !string.IsNullOrEmpty(s.cityName))
                    agg.cityName = s.cityName;
                agg.spans.Add(s);
            }
        }

        if (pCand.cityBreakdowns != null)
        {
            foreach (MeritCityBreakdown b in pCand.cityBreakdowns)
            {
                if (b == null) continue;
                long key = b.cityId >= 0 ? b.cityId : -(order.Count + 100);
                CityAgg agg;
                if (!byCity.TryGetValue(key, out agg))
                {
                    agg = new CityAgg { cityId = b.cityId };
                    byCity[key] = agg;
                    order.Add(key);
                }
                if (string.IsNullOrEmpty(agg.cityName) && !string.IsNullOrEmpty(b.cityName))
                    agg.cityName = b.cityName;
                agg.hasBreakdown = true;
                agg.popScore += b.popScore;
                agg.materialScore += b.materialScore;
                agg.hasNegativePop |= b.hasNegativePop;
            }
        }

        foreach (long cid in order)
        {
            CityAgg agg = byCity[cid];
            string cn = CleanCityName(agg.cityName, agg.cityId, L);
            string spanMeta = FormatCitySpans(agg.spans, pCand.deceased, L);
            string detail;
            MeritEmphasis emph = MeritEmphasis.Normal;
            if (agg.hasBreakdown)
            {
                string popPart = string.Format(L("cn_merit_city_pop_part", "{0}（{1}）"),
                    PopMoodLabel(agg.popScore, agg.hasNegativePop, L), SignedScore(agg.popScore));
                string matPart = agg.materialScore > 0.05
                    ? string.Format(L("cn_merit_city_mat_part", "{0}（+{1}）"),
                        MaterialMoodLabel(agg.materialScore, L), FormatScore(agg.materialScore))
                    : L("cn_merit_city_mat_flat", "木石积储尚平");
                detail = popPart + " · " + matPart;
                if (agg.hasNegativePop)
                    detail += " · " + L("cn_merit_city_war_note", "期间逢战乱有所折损");
                if (agg.popScore >= 10.0 || agg.materialScore >= 3.0) emph = MeritEmphasis.Civil;
                else if (agg.popScore <= -1.5) emph = MeritEmphasis.Warn;
            }
            else
            {
                detail = L("cn_merit_city_no_breakdown", "任期有据，人口与木石明细失载");
                emph = MeritEmphasis.Muted;
            }

            pRows.Add(new MeritDeedRow
            {
                title = string.Format(L("cn_merit_gov_title", "{0}太守"), cn),
                rightMeta = spanMeta,
                detail = detail,
                emphasis = emph
            });
        }
    }

    private static void BuildRegencyRows(MeritCandidate pCand, List<MeritDeedRow> pRows, Func<string, string, string> L)
    {
        if (pCand.regencies != null && pCand.regencies.Count > 0)
        {
            foreach (MeritRegencyFact r in pCand.regencies)
            {
                string monarch = !string.IsNullOrEmpty(r.monarchName)
                    ? string.Format(L("cn_merit_regent_of", "辅佐幼主 {0}"), r.monarchName)
                    : L("cn_merit_regent_unnamed", "辅佐幼主");
                string span = FormatYearRange(r.startYear, r.endYear, false, L);
                pRows.Add(new MeritDeedRow
                {
                    title = monarch,
                    rightMeta = span,
                    detail = L("cn_merit_regent_detail", "临朝辅政，稳持国柄"),
                    emphasis = MeritEmphasis.Gold
                });
            }
        }
        else if (pCand.regentCount > 0)
        {
            pRows.Add(new MeritDeedRow
            {
                title = string.Format(L("cn_merit_regent_fallback", "幼主辅政 {0} 任"), pCand.regentCount),
                rightMeta = string.Empty,
                detail = L("cn_merit_regent_detail", "临朝辅政，稳持国柄"),
                emphasis = MeritEmphasis.Gold
            });
        }
    }

    private static void BuildSiegeRows(MeritCandidate pCand, List<MeritDeedRow> pRows, Func<string, string, string> L)
    {
        if (pCand.siegeDetails == null) return;
        foreach (MeritSiegeDetail s in pCand.siegeDetails)
        {
            if (s == null) continue;
            string cn = CleanCityName(s.cityName, s.cityId, L);
            int pct = (int)Math.Round(Math.Max(0.0, Math.Min(1.0, s.share)) * 100.0);
            string role = s.share >= 0.995 ? L("cn_merit_siege_solo", "独克")
                : s.share >= 0.50 ? L("cn_merit_siege_lead", "主攻")
                : L("cn_merit_siege_assist", "协攻");
            string title = s.year > 0
                ? string.Format(L("cn_merit_siege_row_year", "{0} 年 · 攻克{1}"), s.year, cn)
                : string.Format(L("cn_merit_siege_row", "攻克{0}"), cn);
            pRows.Add(new MeritDeedRow
            {
                title = title,
                rightMeta = string.Format(L("cn_merit_siege_role_pct", "{0} · {1}%"), role, pct),
                detail = string.Empty,
                emphasis = s.share >= 0.50 ? MeritEmphasis.Gold : MeritEmphasis.Martial
            });
        }
    }

    private static void BuildGeneralshipRows(MeritCandidate pCand, List<MeritDeedRow> pRows, Func<string, string, string> L)
    {
        if (pCand.generalships == null) return;
        foreach (MeritGeneralFact g in pCand.generalships)
        {
            if (g == null) continue;
            string army = !string.IsNullOrWhiteSpace(g.armyName) ? g.armyName : L("cn_merit_army_unnamed", "军名失载");
            string title = string.Format(L("cn_merit_gen_title", "{0}都尉"), army);

            bool ongoing = g.endYear <= 0 && string.IsNullOrEmpty(g.endKind) && !pCand.deceased;
            string span = FormatYearRange(g.startYear, g.endYear, ongoing, L);
            string endWord = GeneralEndLabel(g.endKind, L);
            string rightMeta = !string.IsNullOrEmpty(span) && !string.IsNullOrEmpty(endWord)
                ? span + " · " + endWord
                : !string.IsNullOrEmpty(span) ? span : endWord;
            // 冻结军名照录；旧军名未带城名时，在履历旁单列所属城。
            if (!string.IsNullOrWhiteSpace(g.cityName) &&
                army.IndexOf("-" + g.cityName + "-", StringComparison.Ordinal) < 0)
                rightMeta = string.IsNullOrEmpty(rightMeta) ? g.cityName : g.cityName + " · " + rightMeta;

            string detail;
            MeritEmphasis emph = g.fallenInBattle ? MeritEmphasis.Gold : MeritEmphasis.Normal;
            if (!g.statsKnown)
            {
                detail = L("cn_temple_stats_unknown", "旧档补录 · 战绩失载");
                emph = MeritEmphasis.Muted;
            }
            else
            {
                var parts = new List<string>();
                int k = g.strictWarriorKills > 0 ? g.strictWarriorKills : g.kills;
                int cap = g.strictWarriorKills > 0 ? g.strictCaptainsSlain : g.captainsSlain;
                if (k > 0) parts.Add(string.Format(L("cn_merit_term_kills", "斩敌 {0}"), k));
                if (cap > 0) parts.Add(string.Format(L("cn_merit_term_caps", "斩将 {0}"), cap));
                if (g.kingsSlain > 0) parts.Add(string.Format(L("cn_merit_term_kings", "斩王 {0}"), g.kingsSlain));
                if (g.leadersSlain > 0) parts.Add(string.Format(L("cn_merit_term_leaders", "斩城主 {0}"), g.leadersSlain));
                if (g.wars != null && g.wars.Count > 0)
                {
                    int wWins = 0;
                    foreach (MeritWarFact wf in g.wars) if (wf != null && wf.won) wWins++;
                    parts.Add(string.Format(L("cn_merit_term_wars", "参战 {0} 役（胜 {1}）"), g.wars.Count, wWins));
                }
                detail = parts.Count > 0 ? string.Join(" · ", parts) : L("cn_merit_term_quiet", "驻防守境，本任未录斩获");
                if (g.kingsSlain > 0 || cap > 0) emph = MeritEmphasis.Gold;
            }

            pRows.Add(new MeritDeedRow
            {
                title = title,
                rightMeta = rightMeta,
                detail = detail,
                emphasis = emph
            });
        }
    }

    private static string BuildWarSummary(MeritCandidate pCand, Func<string, string, string> L)
    {
        if (pCand.wars <= 0) return string.Empty;
        string header = string.Format(L("cn_merit_war_header", "从征 {0} 役（克捷 {1} 役）"), pCand.wars, pCand.wins);
        if (pCand.warFacts == null || pCand.warFacts.Count == 0) return header;

        var items = new List<string>();
        int limit = Math.Min(6, pCand.warFacts.Count);
        for (int i = 0; i < limit; i++)
        {
            MeritWarFact w = pCand.warFacts[i];
            if (w == null) continue;
            string name = !string.IsNullOrEmpty(w.warName) ? "「" + w.warName + "」" : L("cn_merit_war_unnamed", "国战");
            string outcome = !w.ended ? L("cn_merit_war_ongoing", "未结")
                : w.won ? L("cn_merit_war_won", "胜") : L("cn_merit_war_lost", "未克");
            items.Add(name + outcome);
        }
        if (items.Count == 0) return header;
        string joined = string.Join("、", items);
        if (pCand.warFacts.Count > limit)
            joined += string.Format(L("cn_merit_war_more", "等 {0} 役"), pCand.warFacts.Count);
        return header + "：" + joined;
    }

    // ---------------------------------------------------------------- 可折叠评分细则（去公式字母、去调试黑话）

    private static void BuildCivilScoreRows(MeritCandidate pCand, List<MeritScoreRow> pRows, Func<string, string, string> L)
    {
        bool partialNoCity = pCand.civilCoverage == MeritCoverage.Partial
            && (pCand.cityBreakdowns == null || pCand.cityBreakdowns.Count == 0);
        pRows.Add(new MeritScoreRow
        {
            label = L("cn_merit_sc_tenure", "太守实职"),
            detail = string.Format(L("cn_merit_sc_tenure_d", "{0} 年（每年 1 分，封顶 30）"), pCand.civilYears),
            value = "+" + FormatScore(pCand.civilBaseB),
            emphasis = pCand.civilBaseB > Eps ? MeritEmphasis.Gold : MeritEmphasis.Muted
        });
        pRows.Add(new MeritScoreRow
        {
            label = L("cn_merit_sc_pop", "民生治绩"),
            detail = partialNoCity ? L("cn_merit_partial_hint", "有据片段")
                : L("cn_merit_sc_pop_d", "任内治城人口净增长（战时折损减半）"),
            value = partialNoCity ? L("cn_merit_lost", "历史失载") : SignedScore(pCand.civilPopN),
            emphasis = partialNoCity ? MeritEmphasis.Muted : pCand.civilPopN < -Eps ? MeritEmphasis.Warn : pCand.civilPopN > Eps ? MeritEmphasis.Gold : MeritEmphasis.Muted
        });
        pRows.Add(new MeritScoreRow
        {
            label = L("cn_merit_sc_mat", "木石积储"),
            detail = L("cn_merit_sc_mat_d", "任内连续三年稳超前任高水位（封顶 10）"),
            value = partialNoCity ? L("cn_merit_lost", "历史失载") : "+" + FormatScore(pCand.civilMaterialG),
            emphasis = pCand.civilMaterialG > Eps ? MeritEmphasis.Gold : MeritEmphasis.Muted
        });
        pRows.Add(new MeritScoreRow
        {
            label = L("cn_merit_sc_regent", "幼主辅政"),
            detail = string.Format(L("cn_merit_sc_regent_d", "{0} 任（每任 5 分，封顶 10）"), pCand.regentCount),
            value = "+" + FormatScore(pCand.civilRegencyR),
            emphasis = pCand.civilRegencyR > Eps ? MeritEmphasis.Gold : MeritEmphasis.Muted
        });
    }

    private static void BuildMilitaryScoreRows(MeritCandidate pCand, List<MeritScoreRow> pRows, Func<string, string, string> L)
    {
        bool partial = pCand.militaryCoverage == MeritCoverage.Partial;
        pRows.Add(new MeritScoreRow
        {
            label = L("cn_merit_sc_command", "统军实职"),
            detail = string.Format(L("cn_merit_sc_command_d", "可证领兵 {0} 年，每年 1 分，至多 30 分"), pCand.militaryYears),
            value = partial && pCand.generalships.Count == 0 ? L("cn_merit_lost", "历史失载") : "+" + FormatScore(pCand.militaryTenureScore),
            emphasis = pCand.militaryTenureScore > Eps ? MeritEmphasis.Gold : MeritEmphasis.Muted
        });
        pRows.Add(new MeritScoreRow
        {
            label = L("cn_merit_sc_siege", "攻城功勋"),
            detail = string.Format(L("cn_merit_sc_siege_d", "累计 {0} 攻城功（每功 20 分）"), pCand.militarySiegeA.ToString("0.00", CultureInfo.InvariantCulture)),
            value = partial && (pCand.siegeDetails == null || pCand.siegeDetails.Count == 0)
                ? L("cn_merit_lost", "历史失载")
                : "+" + FormatScore(pCand.militarySiegeA * MeritHallRules.MilitarySiegePoints),
            emphasis = pCand.militarySiegeA > Eps ? MeritEmphasis.Gold : MeritEmphasis.Muted
        });
        pRows.Add(new MeritScoreRow
        {
            label = L("cn_merit_sc_kills", "阵斩敌卒"),
            detail = string.Format(L("cn_merit_sc_kills_d", "敌方战士 {0} 人（每人 0.75 分）"), pCand.strictKillsK),
            value = partial && pCand.strictKillsK == 0 ? L("cn_merit_lost", "历史失载")
                : "+" + FormatScore(pCand.strictKillsK * MeritHallRules.MilitaryWarriorKillPoints),
            emphasis = pCand.strictKillsK > 0 ? MeritEmphasis.Gold : MeritEmphasis.Muted
        });
        pRows.Add(new MeritScoreRow
        {
            label = L("cn_merit_sc_caps", "阵斩敌将"),
            detail = string.Format(L("cn_merit_sc_caps_d", "敌军都尉 {0} 人（另加 15 分）"), pCand.strictCaptainsJ),
            value = partial && pCand.strictCaptainsJ == 0 ? L("cn_merit_lost", "历史失载")
                : "+" + FormatScore(pCand.strictCaptainsJ * MeritHallRules.MilitaryCaptainBonusPoints),
            emphasis = pCand.strictCaptainsJ > 0 ? MeritEmphasis.Gold : MeritEmphasis.Muted
        });
        pRows.Add(new MeritScoreRow
        {
            label = L("cn_merit_sc_kings", "亲斩敌王"),
            detail = string.Format(L("cn_merit_sc_kings_d", "国战有据斩敌王 {0} 人（每人 30 分）"), pCand.kingsSlain),
            value = partial && pCand.kingsSlain == 0 ? L("cn_merit_lost", "历史失载")
                : "+" + FormatScore(pCand.kingsSlain * MeritHallRules.MilitaryKingPoints),
            emphasis = pCand.kingsSlain > 0 ? MeritEmphasis.Gold : MeritEmphasis.Muted
        });
        if (pCand.fallenInBattle)
        {
            pRows.Add(new MeritScoreRow
            {
                label = L("cn_merit_fallen", "战殁沙场"),
                detail = L("cn_merit_sc_fallen_d", "阵亡殉国加计一次"),
                value = "+" + FormatScore(MeritHallRules.MilitaryFallenPoints),
                emphasis = MeritEmphasis.Gold
            });
        }
    }

    // ---------------------------------------------------------------- 内部辅助

    private sealed class CityAgg
    {
        public long cityId = -1;
        public string cityName = string.Empty;
        public bool hasBreakdown;
        public double popScore;
        public double materialScore;
        public bool hasNegativePop;
        public List<MeritServiceSpan> spans = new List<MeritServiceSpan>();
    }

    private static int DisplayKills(MeritCandidate pCand)
    {
        return pCand.strictKillsK > 0 ? pCand.strictKillsK : pCand.kills;
    }

    private static int DisplayCaptains(MeritCandidate pCand)
    {
        if (pCand.strictKillsK > 0 || pCand.strictCaptainsJ > 0) return pCand.strictCaptainsJ;
        return pCand.captainsSlain;
    }

    private static string PopMoodLabel(double pScore, bool pHasNeg, Func<string, string, string> L)
    {
        if (pScore >= 20.0) return L("cn_merit_mood_pop_boom", "民庶繁盛");
        if (pScore >= 6.0) return L("cn_merit_mood_pop_rise", "民生兴旺");
        if (pScore >= 1.5) return L("cn_merit_mood_pop_steady", "民生稳增");
        if (pScore > -1.5) return L("cn_merit_mood_pop_calm", "民生平稳");
        return pHasNeg ? L("cn_merit_mood_pop_war", "历经战损") : L("cn_merit_mood_pop_drop", "人口回落");
    }

    private static string MaterialMoodLabel(double pScore, Func<string, string, string> L)
    {
        if (pScore >= 5.0) return L("cn_merit_mood_mat_rich", "木石充盈");
        if (pScore >= 1.5) return L("cn_merit_mood_mat_gain", "木石积累");
        if (pScore > 0.05) return L("cn_merit_mood_mat_slight", "略有积储");
        return L("cn_merit_mood_mat_flat", "积储尚平");
    }

    private static string CleanCityName(string pName, long pId, Func<string, string, string> L)
    {
        if (!string.IsNullOrWhiteSpace(pName)) return pName.Trim();
        return pId >= 0 ? string.Format(L("cn_merit_city_id", "城邑 #{0}"), pId) : L("cn_merit_place_local", "郡邑");
    }

    private static List<string> CollectCivilCityNames(MeritCandidate pCand, Func<string, string, string> L)
    {
        var names = new List<string>();
        var seen = new HashSet<string>();
        if (pCand.civilServices != null)
        {
            foreach (MeritServiceSpan s in pCand.civilServices)
            {
                if (s == null || string.IsNullOrWhiteSpace(s.cityName)) continue;
                string n = s.cityName.Trim();
                if (seen.Add(n)) names.Add(n);
            }
        }
        if (pCand.cityBreakdowns != null)
        {
            foreach (MeritCityBreakdown b in pCand.cityBreakdowns)
            {
                if (b == null || string.IsNullOrWhiteSpace(b.cityName)) continue;
                string n = b.cityName.Trim();
                if (seen.Add(n)) names.Add(n);
            }
        }
        if (names.Count == 0 && pCand.cityCount > 0)
            names.Add(L("cn_merit_place_local", "郡邑"));
        return names;
    }

    private static List<string> CollectRegentMonarchs(MeritCandidate pCand)
    {
        var names = new List<string>();
        var seen = new HashSet<string>();
        if (pCand.regencies != null)
        {
            foreach (MeritRegencyFact r in pCand.regencies)
            {
                if (r == null || string.IsNullOrWhiteSpace(r.monarchName)) continue;
                string n = r.monarchName.Trim();
                if (seen.Add(n)) names.Add(n);
            }
        }
        return names;
    }

    private static List<string> CollectArmyNames(MeritCandidate pCand)
    {
        var names = new List<string>();
        var seen = new HashSet<string>();
        if (pCand.generalships != null)
        {
            foreach (MeritGeneralFact g in pCand.generalships)
            {
                if (g == null || string.IsNullOrWhiteSpace(g.armyName)) continue;
                string n = g.armyName.Trim();
                if (seen.Add(n)) names.Add(n);
            }
        }
        return names;
    }

    private static List<string> CollectSiegeCityNames(MeritCandidate pCand, Func<string, string, string> L)
    {
        var names = new List<string>();
        var seen = new HashSet<string>();
        if (pCand.siegeDetails != null)
        {
            foreach (MeritSiegeDetail s in pCand.siegeDetails)
            {
                if (s == null) continue;
                string n = CleanCityName(s.cityName, s.cityId, L);
                if (seen.Add(n)) names.Add(n);
            }
        }
        return names;
    }

    private static string CivilOverallSpanText(MeritCandidate pCand, Func<string, string, string> L)
    {
        if (pCand.civilServices == null || pCand.civilServices.Count == 0) return string.Empty;
        int minStart = int.MaxValue, maxEnd = -1;
        bool anyOngoing = false;
        foreach (MeritServiceSpan s in pCand.civilServices)
        {
            if (s == null || s.startYear <= 0) continue;
            if (s.startYear < minStart) minStart = s.startYear;
            if (s.endYearExclusive > maxEnd) maxEnd = s.endYearExclusive;
            if (s.ongoing && !pCand.deceased) anyOngoing = true;
        }
        if (minStart == int.MaxValue) return string.Empty;
        if (anyOngoing) return string.Format(L("cn_merit_span_ongoing", "{0}—今"), minStart);
        int endDisplay = maxEnd > minStart ? maxEnd - 1 : minStart;
        return endDisplay > minStart
            ? string.Format(L("cn_merit_span_years", "{0}—{1} 年"), minStart, endDisplay)
            : string.Format(L("cn_merit_span_single", "{0} 年"), minStart);
    }

    private static string MilitaryOverallSpanText(MeritCandidate pCand, Func<string, string, string> L)
    {
        if (pCand.generalships == null || pCand.generalships.Count == 0) return string.Empty;
        int minStart = int.MaxValue, maxEnd = -1;
        bool anyOngoing = false;
        foreach (MeritGeneralFact g in pCand.generalships)
        {
            if (g == null) continue;
            if (g.startYear > 0 && g.startYear < minStart) minStart = g.startYear;
            if (g.endYear > maxEnd) maxEnd = g.endYear;
            if (g.endYear <= 0 && string.IsNullOrEmpty(g.endKind) && !pCand.deceased) anyOngoing = true;
        }
        if (minStart == int.MaxValue) return string.Empty;
        return FormatYearRange(minStart, maxEnd, anyOngoing, L);
    }

    private static string FormatCitySpans(List<MeritServiceSpan> pSpans, bool pDeceased, Func<string, string, string> L)
    {
        if (pSpans == null || pSpans.Count == 0) return string.Empty;
        pSpans.Sort((a, b) => a.startYear.CompareTo(b.startYear));
        int totalYears = 0;
        int firstStart = pSpans[0].startYear;
        int lastEnd = pSpans[0].endYearExclusive;
        bool ongoing = false;
        int curStart = firstStart, curEnd = lastEnd;
        for (int i = 0; i < pSpans.Count; i++)
        {
            MeritServiceSpan s = pSpans[i];
            if (s.ongoing && !pDeceased) ongoing = true;
            if (s.endYearExclusive > lastEnd) lastEnd = s.endYearExclusive;
            if (i == 0) continue;
            if (s.startYear <= curEnd) curEnd = Math.Max(curEnd, s.endYearExclusive);
            else { totalYears += Math.Max(0, curEnd - curStart); curStart = s.startYear; curEnd = s.endYearExclusive; }
        }
        totalYears += Math.Max(0, curEnd - curStart);

        int inclusiveEnd = lastEnd > firstStart ? lastEnd - 1 : firstStart;
        string range = ongoing
            ? string.Format(L("cn_merit_span_ongoing", "{0}—今"), firstStart)
            : inclusiveEnd > firstStart
                ? string.Format(L("cn_merit_span_years", "{0}—{1} 年"), firstStart, inclusiveEnd)
                : string.Format(L("cn_merit_span_single", "{0} 年"), firstStart);
        return totalYears > 0
            ? range + " · " + string.Format(L("cn_merit_val_years", "{0} 年"), totalYears)
            : range;
    }

    private static string FormatYearRange(int pStart, int pEnd, bool pOngoing, Func<string, string, string> L)
    {
        if (pStart <= 0 && pEnd <= 0) return string.Empty;
        if (pStart > 0 && pOngoing) return string.Format(L("cn_merit_span_ongoing", "{0}—今"), pStart);
        if (pStart > 0 && pEnd > pStart) return string.Format(L("cn_merit_span_years", "{0}—{1} 年"), pStart, pEnd);
        if (pStart > 0) return string.Format(L("cn_merit_span_single", "{0} 年"), pStart);
        return string.Format(L("cn_merit_span_single", "{0} 年"), pEnd);
    }

    private static string GeneralEndLabel(string pEndKind, Func<string, string, string> L)
    {
        switch (pEndKind)
        {
            case "Left": return L("cn_temple_general_left", "离任");
            case "Disbanded": return L("cn_temple_general_disbanded", "军团裁撤");
            case "DiedInBattle": return L("cn_temple_general_battle", "战殁");
            case "DiedOther": return L("cn_temple_general_died", "身故");
            case "Seeded": return L("cn_temple_general_seeded", "旧档补录");
            default: return L("cn_temple_general_active", "在任");
        }
    }

    private static string FormatNameList(List<string> pNames, int pLimit, Func<string, string, string> L)
    {
        if (pNames == null || pNames.Count == 0) return string.Empty;
        int take = Math.Min(pLimit, pNames.Count);
        var slice = new List<string>(take);
        for (int i = 0; i < take; i++) slice.Add(pNames[i]);
        return string.Join(L("cn_merit_dunhao", "、"), slice);
    }

    private static string FormatScore(double pVal) { return pVal.ToString("0.0#", CultureInfo.InvariantCulture); }
    private static string SignedScore(double pVal)
    {
        return (pVal >= 0.0 ? "+" : string.Empty) + pVal.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
