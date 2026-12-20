using System.Collections.Generic;
using System.Linq;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.ui;

internal sealed partial class CourtOverviewWindow
{
    private enum ClanView { Residents, Power, Estates }
    private ClanView _clanView;
    private int _clanOrder;
    private RectTransform _clanViewBar;
    private UiToolbar.SegmentedGroup _clanViews;
    private string[] ClanOrders => L("estate_orders", "在任人数|国内人口|门第|声望|分布城数|实际领兵").Split('|');
    private string ClanOrderLabel => ClanOrders[_clanOrder];
    private static string EstateName(int tier) => L("estate_names", "无族|寒门|望族|世族|高门|甲族").Split('|')[Mathf.Clamp(tier, 0, 5)];
    private static string Ratio(int value, int total) => total == 0 ? "—" : (100d * value / total).ToString("0.#") + "%";
    private int GovernorSeats => _court.Cities.Count(city => city.Governor != null);
    private int CommanderSeats => _court.Cities.Count(city => city.Officer != null);

    private void BuildClanViews(RectTransform root, float width, float top)
    {
        _clanViewBar = Block(root, "cn_court_clan_views", 12f, top, width, 32f, UiPalette.Transparent);
        string[] labels = L("estate_views", "国内氏族|仕宦与兵权|门第分布").Split('|');
        _clanViews = UiToolbar.CreateSegmented(_clanViewBar, "cn_court_estate_tabs", labels, (int)_clanView,
            index => { _clanView = (ClanView)index; RenderList(); }, 0f, 0f, 13, width < 400f ? 10f : 24f);
    }

    private void ChangeOrder()
    {
        if (_book == Book.Clans) _clanOrder = (_clanOrder + 1) % ClanOrders.Length;
        else _sorted = !_sorted;
        RenderList();
    }

    private IEnumerable<object> ClanEntries()
    {
        _clanViews.SetSelected((int)_clanView);
        if (_clanView == ClanView.Estates) return _court.Estates;
        var clans = _court.Clans.Where(clan => clan.Population > 0 &&
            (_filterIndex == 0 || (clan.Royal || clan.InLaw) == (_filterIndex == 1)) &&
            (Match(clan.Name, clan.Standing, Affiliation(clan), EstateName(clan.PedigreeTier)) ||
             clan.ResidentCities.Values.Any(city => Match(city)) ||
             clan.Members.Any(member => Match(member.Name, member.City?.Name, member.Army?.Name))));
        return clans.OrderByDescending(clan => _clanOrder switch
        {
            1 => clan.Population, 2 => clan.PedigreeTier, 3 => clan.Renown,
            4 => clan.CityCount, 5 => clan.Troops, _ => clan.Governors + clan.Commanders
        }).ThenByDescending(clan => clan.Renown).ThenBy(clan => clan.Id);
    }

    private (string, int[]) ClanColumns() => _clanView switch
    {
        ClanView.Residents => (L("estate_resident_cols", "氏族与门第|国内人口|城数|在任文武|声望"), new[] { 35, 17, 12, 20, 16 }),
        ClanView.Power => (L("estate_power_cols", "氏族与声望|太守席位|都尉席位|领兵|兵权占比"), new[] { 30, 19, 19, 14, 18 }),
        _ => (L("estate_tier_cols", "门第|氏族数|国内人口|太守|都尉|兵权占比"), new[] { 17, 14, 20, 14, 14, 21 })
    };

    private void ClanFacts(CourtClan clan)
    {
        Fact(L("estate", "门第"), EstateName(clan.PedigreeTier) + " · " + Affiliation(clan));
        if (clan.Standing.Length > 0) Fact(L("standing", "郡望"), clan.Standing);
        Fact(L("renown", "本支声望"), clan.Renown.ToString());
        Fact(L("registered", "国内在籍人口"), clan.Population.ToString());
        Fact(L("city_count", "分布城市"), clan.CityCount.ToString());
        foreach (string city in clan.ResidentCities.Values.OrderBy(value => value)) Row(_detail, city);
        Fact(L("governor_share", "太守席位占比"), Ratio(clan.Governors, GovernorSeats));
        Fact(L("commander_share", "都尉席位占比"), Ratio(clan.Commanders, CommanderSeats));
        Row(_detail, L("view_clan", "查看氏族"), () =>
        {
            if (clan.Clan == null || clan.Clan.isRekt()) return;
            _window.VisitClan(clan.Clan);
        });
    }

    private void EstateDetails(CourtEstate estate)
    {
        Row(_detail, EstateName(estate.Tier), heading: true);
        if (estate.Tier > 0) Fact(L("clan_count", "氏族数"), estate.ClanCount.ToString());
        Fact(L("registered", "国内在籍人口"), estate.Population + " · " + Ratio(estate.Population, _court.Population));
        Fact(Governor(false), estate.Governors + " · " + Ratio(estate.Governors, GovernorSeats));
        Fact(Officer(false), estate.Commanders + " · " + Ratio(estate.Commanders, CommanderSeats));
        Fact(L("troops", "在役"), estate.Troops + " · " + Share(estate.Troops));
        var upper = _court.Estates.Where(item => item.Tier >= 4).ToList();
        Row(_detail, L("upper_estates", "高门以上集中度"), heading: true);
        Fact(L("clan_share", "氏族占比"), Ratio(upper.Sum(item => item.ClanCount), _court.Estates.Sum(item => item.ClanCount)));
        Fact(L("governor_share", "太守席位占比"), Ratio(upper.Sum(item => item.Governors), GovernorSeats));
        Fact(L("power", "兵权占比"), Share(upper.Sum(item => item.Troops)));
        if (estate.Tier == 0)
        {
            Fact(L("vacant_seats", "太守 / 都尉空缺"), (_court.Cities.Count - GovernorSeats) + " / " + (_court.Cities.Count - CommanderSeats));
            Fact(L("unclanned_troops", "无族统领兵员"), _court.UnclannedTroops + " · " + Share(_court.UnclannedTroops));
            Fact(L("uncommanded_troops", "无统领兵员"), _court.UncommandedTroops + " · " + Share(_court.UncommandedTroops));
        }
        foreach (CourtClan clan in _court.Clans.Where(clan => clan.Population > 0 && clan.PedigreeTier == estate.Tier)
                     .OrderByDescending(clan => clan.Renown)) Link(clan);
    }

}
