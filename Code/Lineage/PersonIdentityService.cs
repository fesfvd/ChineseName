using System;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>
/// 人物面板的现状事实装配。沿权威入口读取，不用历任身份替代现职，
/// 不把一次城市工作固化为职业，不在打开面板时授予阶层或官爵。
/// </summary>
internal static class PersonIdentityService
{
    internal static bool IsApplicable(Actor pActor) =>
        pActor != null && pActor.data != null && !pActor.isRekt() && pActor.isAlive() && pActor.isSapient();

    internal static PersonIdentityProfile Read(Actor pActor)
    {
        var profile = new PersonIdentityProfile(pActor?.data?.id ?? -1L);
        if (!IsApplicable(pActor)) return profile;

        bool captain = MilitaryOfficerService.IsCurrent(pActor);
        ReadOccupation(pActor, captain, profile);
        ReadWork(pActor, profile);
        ReadOffices(pActor, captain, profile);
        ReadClan(pActor, profile);
        return profile;
    }

    private static void ReadOccupation(Actor pActor, bool pCaptain, PersonIdentityProfile pProfile)
    {
        // 已任职者按当前主要职责显示；一次城市分工不会进入这里。
        if (pActor.isKing())
            pProfile.Add(PersonIdentityAxis.Occupation, "monarch",
                L("cn_person_occupation_monarch", "君主"));
        else if (pActor.isCityLeader())
            pProfile.Add(PersonIdentityAxis.Occupation, "civil_official",
                L("cn_person_occupation_civil", "文官"));
        else if (pCaptain)
            pProfile.Add(PersonIdentityAxis.Occupation, "military_commander",
                L("cn_person_occupation_commander", "武将"));
        else if (pActor.isWarrior())
            pProfile.Add(PersonIdentityAxis.Occupation, "soldier",
                L("cn_person_occupation_soldier", "兵卒"));
    }

    private static void ReadWork(Actor pActor, PersonIdentityProfile pProfile)
    {
        CitizenJobAsset work = pActor.citizen_job;
        if (work == null || !work.common_job) return;
        string fallback;
        switch (work.id)
        {
            case "builder": fallback = "建造"; break;
            case "gatherer_bushes": fallback = "采集浆果"; break;
            case "gatherer_herbs": fallback = "采集草药"; break;
            case "gatherer_honey": fallback = "采集蜂蜜"; break;
            case "farmer": fallback = "农务"; break;
            case "hunter": fallback = "狩猎"; break;
            case "woodcutter": fallback = "伐木"; break;
            case "miner": fallback = "矿井采矿"; break;
            case "miner_deposit": fallback = "采集矿脉"; break;
            case "road_builder": fallback = "筑路"; break;
            case "cleaner": fallback = "清理废墟"; break;
            case "manure_cleaner": fallback = "收集粪肥"; break;
            default: fallback = L("cn_person_other_work", "其他分工"); break;
        }
        pProfile.Add(PersonIdentityAxis.CurrentWork, work.id, L("cn_person_work_" + work.id, fallback));
    }

    private static void ReadOffices(Actor pActor, bool pCaptain, PersonIdentityProfile pProfile)
    {
        if (pActor.isKing())
            pProfile.Add(PersonIdentityAxis.Rulership, "ruler", ReadRulerTitle(pActor.kingdom), 500);
        if (pActor.isCityLeader() && pActor.city?.data != null)
            pProfile.Add(PersonIdentityAxis.CivilOffice, "governor",
                pActor.city.name + ReadGovernorTitle(pActor.city), 400);
        if (pCaptain)
        {
            string armyName = pActor.army?.data?.name ?? string.Empty;
            pProfile.Add(PersonIdentityAxis.MilitaryOffice, "captain",
                armyName + L(MilitaryOfficerTitle.LocaleKey(pActor), MilitaryOfficerTitle.Fallback(pActor)), 300);
        }
    }

    internal static string ReadRulerTitle(Kingdom kingdom)
    {
        if (kingdom?.data == null) return string.Empty;
        LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country);
        LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord reign);
        string realm = country?.Current()?.realm;
        if (string.IsNullOrWhiteSpace(realm)) realm = reign?.realm;
        bool imperial = country?.regime == ImperialClaimCore.RegimeEmpire;
        if (string.IsNullOrWhiteSpace(realm))
            return imperial ? L("cn_person_emperor", "皇帝") : L("cn_person_ruler", "国君");
        return realm + reign?.EffectiveEra + (imperial ? L("cn_wl_rank_emperor", "帝") : L("cn_wl_rank_king", "王"));
    }

    internal static string GovernorTitleKey(City city) =>
        city?.isCapitalCity() == true ? "cn_person_capital_governor" : "cn_person_governor";

    internal static string GovernorLoyaltyKey(City city) =>
        city?.isCapitalCity() == true ? "cn_city_capital_governor_loyalty" : "cn_city_governor_loyalty";

    internal static string ReadGovernorTitle(City city) =>
        L(GovernorTitleKey(city), city?.isCapitalCity() == true ? "京尹" : "太守");

    private static void ReadClan(Actor pActor, PersonIdentityProfile pProfile)
    {
        Clan clan = pActor.clan;
        if (clan?.data == null) return;
        if (KinUtils.IsRoyalClanOf(pActor.kingdom, clan))
        {
            PersonSocialEstate estate = IsImperial(pActor.kingdom)
                ? PersonSocialEstate.Imperial : PersonSocialEstate.Royal;
            pProfile.Add(PersonIdentityAxis.SocialEstate, estate.ToString(),
                estate == PersonSocialEstate.Imperial
                    ? L("cn_person_estate_imperial", "皇族")
                    : L("cn_person_estate_royal", "王室"));
        }
        if (clan.getChief() != pActor) return;
        bool acting = PatriarchalSystem.IsActingChief(clan, pActor);
        pProfile.Add(PersonIdentityAxis.ClanRole, acting ? "acting" : "chief",
            clan.name + (acting
                ? L("cn_person_acting", "摄理")
                : L("cn_person_chief", "宗子")), 100);
    }

    private static bool IsImperial(Kingdom pKingdom) =>
        pKingdom?.data != null && LineageLedger.TryGetCountry(pKingdom.getID(), out CountryRecord country) &&
        country != null && country.regime == ImperialClaimCore.RegimeEmpire;

    private static string L(string pKey, string pFallback)
    {
        string text = LocalizedTextManager.getText(pKey, null, false);
        return string.IsNullOrEmpty(text) || text == pKey ? pFallback : text;
    }
}
