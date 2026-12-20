using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal enum HonorKind29 { Civil = 1, Military, MilitaryTitle, Gallery }
internal enum HonorSource29 { Annual = 1, GalleryDecree, DirectDecree }
internal enum DefenseMeritKind29 { Defense = 1, Relief, Suppression, Recovery }

internal sealed class HonorEvent29
{
    public long id = -1;
    public long actorId = -1, clanId = -1, kingdomId = -1, originKingdomId = -1;
    public int dynastyIndex = -1, originDynastyIndex = -1, year = -1, galleryRank = -1;
    public string actorName = string.Empty, name = string.Empty, secondaryName = string.Empty;
    public string role = string.Empty, reason = string.Empty, meritKey = string.Empty;
    public HonorKind29 kind;
    public HonorSource29 source;
    public MeritWing track;
    public int grade, previousGrade;
    public double score, combatScore;
    public int majorActions;
    public bool posthumous;

    internal HonorEvent29 Copy() => (HonorEvent29)MemberwiseClone();
}

internal sealed class DefenseMerit29
{
    public long actorId = -1, kingdomId = -1, warId = -1, cityId = -1;
    public int dynastyIndex = -1, year = -1;
    public string actorName = string.Empty, cityName = string.Empty, battleKey = string.Empty;
    public DefenseMeritKind29 kind;
    public double points;

    internal DefenseMerit29 Copy() => (DefenseMerit29)MemberwiseClone();
}

internal sealed class HonorArchive29
{
    public int lastAnnualYear = -1;
    public List<HonorEvent29> events = new List<HonorEvent29>();
    public List<DefenseMerit29> defenses = new List<DefenseMerit29>();
}

internal static partial class LineageLedger
{
    private static readonly List<HonorEvent29> _honors29 = new List<HonorEvent29>();
    private static readonly Dictionary<long, List<HonorEvent29>> _honors29ByActor = new Dictionary<long, List<HonorEvent29>>();
    private static readonly Dictionary<long, List<HonorEvent29>> _honors29ByClan = new Dictionary<long, List<HonorEvent29>>();
    private static readonly Dictionary<(long, int), List<HonorEvent29>> _honors29ByDynasty =
        new Dictionary<(long, int), List<HonorEvent29>>();
    private static readonly Dictionary<(long, string), HashSet<long>> _generalNames29 =
        new Dictionary<(long, string), HashSet<long>>();
    private static readonly List<DefenseMerit29> _defenses29 = new List<DefenseMerit29>();
    private static readonly Dictionary<(long, int), List<DefenseMerit29>> _defenses29ByDynasty =
        new Dictionary<(long, int), List<DefenseMerit29>>();
    private static readonly HashSet<string> _defenseBattleKeys29 = new HashSet<string>(StringComparer.Ordinal);
    private static long _nextHonor29Id = 1;
    private static int _lastAnnualHonor29Year = -1;

    // 上次年巡之后仍可能出现同年事实。年界包含上次巡检所在年，由授荣事件和战果键负责去重。
    private static bool InAnnualHonorWindow29(int factYear, int year) =>
        factYear >= 0 && factYear >= _lastAnnualHonor29Year && factYear >= year - 1 && factYear <= year;

    internal static HonorArchive29 CaptureHonors29() => new HonorArchive29
    {
        lastAnnualYear = _lastAnnualHonor29Year,
        events = _honors29.ConvertAll(item => item.Copy()),
        defenses = _defenses29.ConvertAll(item => item.Copy())
    };

    internal static void RestoreHonors29(HonorArchive29 data)
    {
        _honors29.Clear();
        _honors29ByActor.Clear();
        _honors29ByClan.Clear();
        _honors29ByDynasty.Clear();
        _generalNames29.Clear();
        _defenses29.Clear();
        _defenses29ByDynasty.Clear();
        _defenseBattleKeys29.Clear();
        _nextHonor29Id = 1;
        _lastAnnualHonor29Year = data?.lastAnnualYear ?? -1;
        if (data == null) return;
        if (data.events != null)
        {
            var seen = new HashSet<long>();
            foreach (HonorEvent29 item in data.events)
            {
                if (item == null || item.id <= 0 || item.id == long.MaxValue || item.actorId < 0
                    || item.kingdomId < 0 || item.dynastyIndex <= 0 || !seen.Add(item.id)) continue;
                AppendHonor29(item.Copy());
                _nextHonor29Id = Math.Max(_nextHonor29Id, item.id + 1);
            }
        }
        if (data.defenses == null) return;
        var credited = new HashSet<(string, long)>();
        foreach (DefenseMerit29 item in data.defenses)
        {
            if (item == null || item.actorId < 0 || item.kingdomId < 0 || item.dynastyIndex <= 0
                || string.IsNullOrEmpty(item.battleKey) || item.points <= 0 || double.IsNaN(item.points)
                || double.IsInfinity(item.points) || !credited.Add((item.battleKey, item.actorId))) continue;
            AppendDefenseMerit29(item.Copy());
            _defenseBattleKeys29.Add(item.battleKey);
        }
    }

    internal static IReadOnlyList<HonorEvent29> Honors29(long actorId) => HonorSnapshot29(_honors29ByActor, actorId);
    internal static IReadOnlyList<HonorEvent29> ClanHonors29(long clanId) => HonorSnapshot29(_honors29ByClan, clanId);
    internal static IReadOnlyList<HonorEvent29> DynastyHonors29(long kingdomId, int dynastyIndex)
        => HonorSnapshot29(_honors29ByDynasty, (kingdomId, dynastyIndex));

    internal static IReadOnlyList<DefenseMerit29> DefenseMerits29(long kingdomId, int dynastyIndex)
        => _defenses29ByDynasty.TryGetValue((kingdomId, dynastyIndex), out var items)
            ? items.ConvertAll(item => item.Copy()).AsReadOnly() : Array.Empty<DefenseMerit29>();

    private static void AppendDefenseMerit29(DefenseMerit29 item)
    {
        _defenses29.Add(item);
        var key = (item.kingdomId, item.dynastyIndex);
        if (!_defenses29ByDynasty.TryGetValue(key, out var rows))
            _defenses29ByDynasty[key] = rows = new List<DefenseMerit29>();
        rows.Add(item);
    }

    private static DefenseMerit29 LatestDefense29(long kingdomId, int dynastyIndex, long actorId)
    {
        if (!_defenses29ByDynasty.TryGetValue((kingdomId, dynastyIndex), out var items)) return null;
        return items.FindLast(item => item.actorId == actorId);
    }

    private static IReadOnlyList<HonorEvent29> HonorSnapshot29<TKey>(Dictionary<TKey, List<HonorEvent29>> index, TKey key)
        => index.TryGetValue(key, out List<HonorEvent29> items)
            ? items.ConvertAll(item => item.Copy()).AsReadOnly() : Array.Empty<HonorEvent29>();

    private static void AppendHonor29(HonorEvent29 item)
    {
        _honors29.Add(item);
        IndexHonor29(_honors29ByActor, item.actorId, item);
        if (item.clanId >= 0) IndexHonor29(_honors29ByClan, item.clanId, item);
        IndexHonor29(_honors29ByDynasty, (item.kingdomId, item.dynastyIndex), item);
        if (item.posthumous || string.IsNullOrEmpty(item.secondaryName)) return;
        var key = (item.kingdomId, item.secondaryName);
        if (!_generalNames29.TryGetValue(key, out var holders)) _generalNames29[key] = holders = new HashSet<long>();
        holders.Add(item.actorId);
    }

    private static void IndexHonor29<TKey>(Dictionary<TKey, List<HonorEvent29>> index, TKey key, HonorEvent29 item)
    {
        if (!index.TryGetValue(key, out List<HonorEvent29> items))
            index[key] = items = new List<HonorEvent29>();
        items.Add(item);
    }
}
