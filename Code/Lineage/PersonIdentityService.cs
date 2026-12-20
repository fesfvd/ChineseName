using System;
using System.Collections.Generic;
using Chinese_Name.constants;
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

        bool king = pActor.isKing();
        bool captain = !king && MilitaryOfficerService.IsCurrent(pActor);
        ReadOccupation(pActor, captain, profile);
        ReadWork(pActor, profile);
        var honors = LineageLedger.WorldReady ? LineageLedger.Honors29(profile.ActorId) : Array.Empty<HonorEvent29>();
        if (king)
            profile.Add(PersonIdentityAxis.Rulership, "ruler", ReadRulerTitle(pActor.kingdom), 500);
        else
        {
            if (CareerHistoryText29.ShowPeerages) ReadSuccessionTitle(pActor, profile);
            ReadOffices(pActor, captain, profile);
            ReadHonors(pActor, captain, profile, honors);
        }
        ReadEstate(pActor, profile, honors);
        ReadClan(pActor, profile);
        return profile;
    }

    private static void ReadSuccessionTitle(Actor actor, PersonIdentityProfile profile)
    {
        if (!LineageLedger.WorldReady) return;
        Kingdom kingdom = actor.kingdom;
        if (kingdom?.data != null)
        {
            kingdom.data.get(DataS.designated_heir_id, out long designatedId, -1L);
            if (designatedId == profile.ActorId && PatriarchalSystem.ReadCourtHeir(kingdom, out bool declared, out _) == actor && declared)
            {
                profile.Add(PersonIdentityAxis.Rulership, "heir", IsImperial(kingdom)
                    ? L("cn_person_imperial_heir", "太子") : L("cn_person_royal_heir", "世子"), 500);
                return;
            }
        }
        ReignRecord former = LineageLedger.ReadFormerReignForIdentity(profile.ActorId);
        if (former != null)
        {
            string title = RulerTitle(former.realm, former.EffectiveEra, former.imperial);
            profile.Add(PersonIdentityAxis.Rulership, "former", string.Format(L("cn_person_former_ruler", "{0}（退位）"), title), 500);
        }
    }

    private static void ReadHonors(Actor actor, bool captain, PersonIdentityProfile profile,
        IReadOnlyList<HonorEvent29> honors)
    {
        if (honors.Count == 0) return;
        HonorEvent29 civil = CareerHistoryText29.HighestLivingHonor(honors, HonorKind29.Civil);
        HonorEvent29 military = CareerHistoryText29.HighestLivingHonor(honors, HonorKind29.Military);
        HonorEvent29 general = CareerHistoryText29.HighestLivingHonor(honors, HonorKind29.MilitaryTitle);
        HonorEvent29 gallery = CareerHistoryText29.HighestLivingHonor(honors, HonorKind29.Gallery);

        bool civilRole = actor.isCityLeader();
        if (!civilRole && !captain)
        {
            LineageLedger.TryGetOfficeRetirement(profile.ActorId, false, out OfficeRetirementRecord civilTerm);
            LineageLedger.TryGetOfficeRetirement(profile.ActorId, true, out OfficeRetirementRecord militaryTerm);
            civilRole = (civilTerm?.year ?? civil?.year ?? -1) >= (militaryTerm?.year ?? general?.year ?? military?.year ?? -1);
        }

        Add(civil, PersonIdentityAxis.CivilRank, civilRole ? 460 : 440);
        if (military != null)
        {
            profile.Add(PersonIdentityAxis.MilitaryRank, "merit_rank", CareerHistoryText29.Title(military.name), civilRole ? 430 : 455);
            if (general == null)
                profile.Add(PersonIdentityAxis.MilitaryRank, "general", CareerHistoryText29.Title(military.secondaryName), civilRole ? 440 : 460);
        }
        Add(general, PersonIdentityAxis.MilitaryRank, civilRole ? 440 : 460);
        bool hasOrdinaryTitle = civil != null || general != null || military != null;
        MeritWing mainTrack = civilRole ? MeritWing.EastCivil : MeritWing.WestMilitary;
        HonorEvent29 primaryGallery = hasOrdinaryTitle
            ? CareerHistoryText29.HighestLivingHonor(honors, HonorKind29.Gallery, mainTrack) : gallery;
        Add(primaryGallery, PersonIdentityAxis.Honorific, 480);
        if (gallery != null && gallery != primaryGallery)
            profile.Add(PersonIdentityAxis.Honorific, "other_gallery", CareerHistoryText29.HonorName(gallery));

        void Add(HonorEvent29 item, PersonIdentityAxis axis, int prominence)
        {
            if (item != null) profile.Add(axis, item.kind.ToString(), CareerHistoryText29.HonorName(item), prominence);
        }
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
        if (pActor.isCityLeader() && pActor.city?.data != null)
        {
            string governor = ReadGovernorTitle(pActor.city);
            pProfile.Add(PersonIdentityAxis.CivilOffice, "governor", pActor.city.name + governor, 400, governor);
        }
        if (pCaptain)
        {
            var data = pActor.army.data;
            data.get(DataS.army_designation, out string designation);
            string captain = L(MilitaryOfficerTitle.LocaleKey(pActor), MilitaryOfficerTitle.Fallback(pActor));
            pProfile.AddMilitaryOffice(data.name, data.custom_name, designation, captain, L("cn_city_military_officer", "都尉"));
        }
    }

    internal static string ReadRulerTitle(Kingdom kingdom)
    {
        if (kingdom?.data == null) return string.Empty;
        LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country);
        LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord reign);
        string realm = country?.Current()?.realm;
        if (string.IsNullOrWhiteSpace(realm)) realm = reign?.realm;
        return RulerTitle(realm, reign?.EffectiveEra, country?.regime == ImperialClaimCore.RegimeEmpire);
    }

    private static string RulerTitle(string realm, string era, bool imperial)
    {
        if (string.IsNullOrWhiteSpace(realm))
            return imperial ? L("cn_person_emperor", "皇帝") : L("cn_person_ruler", "国君");
        return realm + era + (imperial ? L("cn_wl_rank_emperor", "帝") : L("cn_wl_rank_king", "王"));
    }

    internal static string GovernorTitleKey(City city) =>
        city?.isCapitalCity() == true ? "cn_person_capital_governor" : "cn_person_governor";

    internal static string GovernorLoyaltyKey(City city) =>
        city?.isCapitalCity() == true ? "cn_city_capital_governor_loyalty" : "cn_city_governor_loyalty";

    internal static string ReadGovernorTitle(City city) =>
        L(GovernorTitleKey(city), city?.isCapitalCity() == true ? "京尹" : "太守");

    private static void ReadEstate(Actor actor, PersonIdentityProfile profile,
        IReadOnlyList<HonorEvent29> honors)
    {
        bool showPeerages = CareerHistoryText29.ShowPeerages && LineageLedger.WorldReady;
        PeerageEvent29 peerage = showPeerages ? LineageLedger.CurrentPeerage29(profile.ActorId) : null;
        if (peerage != null)
        {
            profile.Add(PersonIdentityAxis.Peerage, "peerage", CareerHistoryText29.PeerageTitle(peerage.stem, peerage.grade), 450);
            if (peerage.perpetual)
                profile.Add(PersonIdentityAxis.Peerage, "perpetual", CareerHistoryText29.PerpetualPeerageLabel);
        }

        Kingdom kingdom = actor.kingdom;
        bool royalHouse = KinUtils.IsRoyalClanOf(kingdom, actor.clan) && FertilityRanker.IsReigningKing(kingdom.king);
        bool noble = showPeerages && LineageLedger.IsNoble29(profile.ActorId);
        bool decorated = false;
        if (showPeerages)
            foreach (HonorEvent29 honor in honors)
                if (!honor.posthumous)
                {
                    decorated = true;
                    break;
                }
        PersonSocialEstate estate = PersonIdentityCore.SocialEstate(royalHouse, IsImperial(kingdom), noble, decorated);
        string title = estate switch
        {
            PersonSocialEstate.Imperial => L("cn_person_estate_imperial", "皇室"),
            PersonSocialEstate.Royal => L("cn_person_estate_royal", "王室"),
            PersonSocialEstate.Noble => L("cn_person_estate_noble", "贵族"),
            PersonSocialEstate.Meritorious => L("cn_person_estate_meritorious", "功勋"),
            _ => string.Empty
        };
        profile.Add(PersonIdentityAxis.SocialEstate, estate.ToString(), title);
    }

    private static void ReadClan(Actor pActor, PersonIdentityProfile pProfile)
    {
        Clan clan = pActor.clan;
        if (clan?.data == null) return;
        if (clan.getChief() != pActor) return;
        bool acting = PatriarchalSystem.IsActingChief(clan, pActor);
        pProfile.Add(PersonIdentityAxis.ClanRole, acting ? "acting" : "chief",
            clan.name + (acting
                ? L("cn_person_acting", "摄理")
                : L("cn_person_chief", "宗子")), 100);
    }

    internal static bool IsImperial(Kingdom pKingdom) =>
        pKingdom?.data != null && LineageLedger.TryGetCountry(pKingdom.getID(), out CountryRecord country) &&
        country != null && country.regime == ImperialClaimCore.RegimeEmpire;

    private static string L(string pKey, string pFallback)
    {
        string text = LocalizedTextManager.getText(pKey, null, false);
        return string.IsNullOrEmpty(text) || text == pKey ? pFallback : text;
    }
}
