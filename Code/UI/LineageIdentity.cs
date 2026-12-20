using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.ui;

/// <summary>谱面身份档。颜色优先级：国王 &gt; 宗子 &gt; 摄理 &gt; 太守／都尉。</summary>
internal enum LineageIdentityTier
{
    None = 0,
    Lord = 1,
    Acting = 2,
    Chief = 3,
    King = 4
}

/// <summary>
/// 个人身份摘要：王号、勋爵、宗子世次、太守与都尉官称。
/// 只装文字与档位，不持 Actor；死者也能有身份，谱面因此不再一律涂灰。
/// </summary>
internal sealed class LineageIdentity
{
    internal LineageIdentityTier tier;
    internal string awards = string.Empty;
    internal readonly List<string> lines = new List<string>();

    internal bool Has { get { return lines.Count > 0; } }

    /// <summary>描边色。国王用 UiPalette.Gold，宗子紫、摄理灰青、太守与都尉银。</summary>
    internal Color Accent
    {
        get
        {
            switch (tier)
            {
                case LineageIdentityTier.King: return UiPalette.Gold;
                case LineageIdentityTier.Chief: return UiPalette.IdentityChief;
                case LineageIdentityTier.Acting: return UiPalette.IdentityActing;
                case LineageIdentityTier.Lord: return UiPalette.IdentityLord;
                default: return UiPalette.Line;
            }
        }
    }
}

/// <summary>
/// 谱面身份索引：打开/刷新谱面时建一次，按人取用，绝不在每帧扫城市与账本。
/// 数据全部来自现有档案：账本任期（王）、氏族 past_chiefs + 摄理流水（宗子）、
/// 账本城主事实层 + 城市 leaderID/past_rulers（领主）。v16 起领主读账本事实层，
/// 不再受原版「每城只留最近 30 任」限制。都尉来自已有将领任职事实。
/// </summary>
internal sealed class LineageIdentityIndex
{
    private readonly Clan _fallbackClan;
    // 城市名可能重复（同名新城），按人收不重复的地名。
    private readonly Dictionary<long, List<string>> _lords = new Dictionary<long, List<string>>();
    private readonly Dictionary<long, LineageIdentity> _cache = new Dictionary<long, LineageIdentity>();
    private readonly List<string> _titles = new List<string>();
    private readonly List<string> _honorNotes = new List<string>();

    private Dictionary<long, List<string>> _officerCities;

    internal LineageIdentityIndex(Clan pFallbackClan)
    {
        _fallbackClan = pFallbackClan;

        if (World.world == null || World.world.cities == null) return;
        foreach (City city in World.world.cities)
        {
            if (city == null || city.data == null || string.IsNullOrEmpty(city.name)) continue;

            AddLord(city.data.leaderID, city.name);

            List<LeaderEntry> past = city.data.past_rulers;
            if (past == null) continue;
            for (int i = 0; i < past.Count; i++)
            {
                LeaderEntry entry = past[i];
                if (entry != null) AddLord(entry.id, city.name);
            }
        }

        // 事实层并进来：账本不裁剪，原版 30 任以前的城主也要出身份牌。
        LineageLedger.MergeLordships(_lords);
    }

    private void AddLord(long pId, string pCity)
    {
        if (pId <= 0L) return;

        List<string> cities;
        if (!_lords.TryGetValue(pId, out cities))
        {
            cities = new List<string>();
            _lords[pId] = cities;
        }

        if (!cities.Contains(pCity)) cities.Add(pCity);
    }

    /// <summary>此人是否任过城主（领主）：与谱面身份档同源（账本事实层 + city leaderID/past_rulers）。</summary>
    internal bool HasLordship(long pId)
    {
        List<string> cities;
        return _lords.TryGetValue(pId, out cities) && cities != null && cities.Count > 0;
    }

    internal LineageIdentity Resolve(long pId, Actor pActor)
    {
        LineageIdentity cached;
        if (_cache.TryGetValue(pId, out cached)) return cached;

        LineageIdentity info = new LineageIdentity();
        bool king = false;
        bool chief = false;
        bool acting = false;
        bool lord = false;

        // 王：账本里的历任任期（含追尊与复辟），按即位年排序去重。
        _titles.Clear();
        _honorNotes.Clear();
        LineageLedger.CollectReignTitles(pId, _titles, _honorNotes);
        for (int i = 0; i < _titles.Count && i < 3; i++) info.lines.Add(_titles[i]);
        for (int i = 0; i < _honorNotes.Count && i < 3; i++) info.lines.Add(_honorNotes[i]);
        king = _titles.Count > 0;

        // 活王可能还没落任期（或尚未生成谥号），用当前国名兜底，至少提示得出是哪一国的王。
        if (!king && pActor != null && pActor.isKing() && pActor.kingdom != null &&
            !string.IsNullOrEmpty(pActor.kingdom.name))
        {
            CountryRecord country;
            bool imperial = LineageLedger.TryGetCountry(pActor.kingdom.getID(), out country)
                && country != null && country.regime == ImperialClaimCore.RegimeEmpire;
            info.lines.Add(CivilUprisingSystem.IsMilitarySide(pActor.kingdom)
                ? pActor.kingdom.name + "首领" : pActor.kingdom.name + (imperial ? "帝" : "王"));
            king = true;
        }

        if (LineageLedger.WorldReady && CareerHistoryText29.ShowPeerages)
        {
            bool deceased = pActor == null && LineageLedger.Graph.TryGet(pId, out var person) && !person.alive;
            info.awards = CareerHistoryText29.LineageTitles(pId, deceased, LineageLedger.Honors29(pId),
                LineageLedger.CurrentPeerage29(pId), deceased ? LineageLedger.Peerages29(pId) :
                    System.Array.Empty<PeerageEvent29>(), info.lines);
        }

        // 宗子：只看合法宗祧，摄理不算（D58）。死者按氏族流水里的代际算「第 N 代」。
        Clan clan = pActor != null && pActor.clan != null ? pActor.clan : _fallbackClan;
        int rank;
        if (IsLawfulChief(clan, pId, pActor, out rank))
        {
            chief = true;
            info.lines.Add(rank > 0
                ? string.Format(UiKit.Localize("cn_lineage_tip_chief", "第 {0} 代宗子"), rank)
                : UiKit.Localize("cn_lineage_tip_chief_unknown", "宗子"));
        }

        // 摄理：代行宗主权，不是宗子（宪法 6.4、D58）。谱面上必须与宗子分开标，
        // 否则一个没有承祀资格的摄政会被读成「这一支有人继承了」。
        if (!chief && IsActingOnce(clan, pId, pActor))
        {
            acting = true;
            info.lines.Add(UiKit.Localize("cn_lineage_tip_acting", "摄理"));
        }

        List<string> cities;
        if (_lords.TryGetValue(pId, out cities) && cities.Count > 0)
        {
            lord = true;
            for (int i = 0; i < cities.Count && i < 3; i++)
                info.lines.Add(string.Format(UiKit.Localize("cn_lineage_tip_lord", "{0} 领主"), cities[i]));
        }

        // 仅统计太守人数的调用方不会解析身份，无需扫描都尉史。
        if (_officerCities == null)
        {
            _officerCities = new Dictionary<long, List<string>>();
            LineageLedger.MergeGeneralshipCities(_officerCities);
        }

        bool officer = _officerCities.TryGetValue(pId, out List<string> officerCities);
        if (officer)
        {
            if (officerCities.Count == 0)
                info.lines.Add(UiKit.Localize("cn_city_military_officer", "都尉"));
            else
                for (int i = 0; i < officerCities.Count && i < 3; i++)
                    info.lines.Add(string.Format(UiKit.Localize("cn_lineage_tip_officer", "{0}都尉"), officerCities[i]));
        }

        info.tier = king ? LineageIdentityTier.King
            : chief ? LineageIdentityTier.Chief
            : acting ? LineageIdentityTier.Acting
            : (lord || officer) ? LineageIdentityTier.Lord
            : LineageIdentityTier.None;

        _cache[pId] = info;
        return info;
    }

    /// <summary>
    /// 是否摄理过宗主权：现任直接问 PatriarchalSystem，历任看 ActingChiefs 流水（id@起始年）。
    /// 与 IsLawfulChief 同一份数据，只是回答相反的问题。
    /// </summary>
    private static bool IsActingOnce(Clan pClan, long pId, Actor pActor)
    {
        if (pClan == null || pClan.data == null || pId <= 0L) return false;
        if (pActor != null && pActor.data != null && PatriarchalSystem.IsActingChief(pClan, pActor)) return true;

        pClan.data.get(DataS.acting_chiefs, out string acting_raw, string.Empty);
        return ActingChiefs.Contains(acting_raw, pId, -1);
    }

    /// <summary>是否做过合法宗子；pRank 是相对本族始祖的「第 N 代」（1 起，0 表示查不到）。</summary>
    private static bool IsLawfulChief(Clan pClan, long pId, Actor pActor, out int pRank)
    {
        pRank = 0;
        if (pClan == null || pClan.data == null || pId <= 0L) return false;

        bool listed = false;
        int start_year = -1;
        List<LeaderEntry> past = pClan.data.past_chiefs;
        if (past != null)
        {
            for (int i = 0; i < past.Count; i++)
            {
                LeaderEntry entry = past[i];
                if (entry == null || entry.id != pId) continue;
                listed = true;
                start_year = Date.getYear(entry.timestamp_ago);
                break;
            }
        }

        bool current = false;
        Actor chief = pClan.getChief();
        if (chief != null && chief.data != null && chief.data.id == pId) current = true;

        if (!listed && !current) return false;

        if (listed)
        {
            // 摄理照旧进 past_chiefs，但不是合法宗子；按任期（起始年）排除，不能把整个人抹掉。
            pClan.data.get(DataS.acting_chiefs, out string acting_raw, string.Empty);
            if (ActingChiefs.Contains(acting_raw, pId, start_year)) return false;
        }
        else
        {
            // 现任但不在流水里：合法继位会写 last_chief_id；对不上就是未经决定的 setChief（摄理）。
            pClan.data.get(DataS.last_chief_id, out long last_chief, -1L);
            if (last_chief > 0L && last_chief != pId) return false;
        }

        // 世次只认谱系图证明（1 基，始祖 = 1），与宗子表同源；图外/证据不足返回 0。
        pRank = ClanChiefTable.LookupGenerationRank(pClan, pId);
        return true;
    }
}
