using System;
using System.Collections.Generic;
using Chinese_Name.utils;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

internal static class TempleDecreeMode
{
    public const int Auto = 0;
    public const int Decreed = 1;
    public const int Revoked = 2;
}

internal sealed class TempleDecree
{
    public long actorId = -1L;
    public int mode;
    public string temple = string.Empty;
}

internal static class GeneralshipEndKind
{
    public const string Left = "Left";
    public const string Disbanded = "Disbanded";
    public const string DiedInBattle = "DiedInBattle";
    public const string DiedOther = "DiedOther";
    public const string Seeded = "Seeded";
}

internal sealed class TempleMeritDecree
{
    public long actorId = -1L;
    public string actorName = string.Empty;
    public int action;
    public int wing;
    public string note = string.Empty;
}

/// <summary>逐任队长事实，只增不裁；战争结局只关联 wars，不复制胜负。</summary>
internal sealed class GeneralshipRecord
{
    public long id = -1L;
    public long armyId = -1L;
    public string armyName = string.Empty;
    public long cityId = -1L;
    public string cityName = string.Empty;
    public long kingdomId = -1L;
    public int dynastyIndex = -1;
    public long actorId = -1L;
    public string actorName = string.Empty;
    public long clanId = -1L;
    public int startYear = -1;
    public long? appointmentReignId;
    public long appointmentStartId = -1L; // 连续任职首段；旧任和补录保留缺证。
    public int endYear = -1;
    public string endKind = string.Empty;
    public bool statsKnown = true;
    public int kills;
    public int totalKills;
    public int kingsSlain;
    public int captainsSlain;
    public int leadersSlain;
    public List<long> warIds = new List<long>();
    public int meritRuleVersion;
    public int meritCollectionVersion; // 0＝旧档采集健康未知；只在真正新任开始时写当前契约。
    public int strictWarriorKills;
    public int strictCaptainsSlain;
}

internal static partial class LineageLedger
{
    private static readonly List<GeneralshipRecord> _generalships = new List<GeneralshipRecord>();
    private static readonly Dictionary<long, GeneralshipRecord> _generalshipsById = new Dictionary<long, GeneralshipRecord>();
    private static readonly Dictionary<long, List<GeneralshipRecord>> _generalshipsByArmy = new Dictionary<long, List<GeneralshipRecord>>();
    private static readonly Dictionary<long, List<GeneralshipRecord>> _generalshipsByActor = new();
    private static readonly Dictionary<long, List<GeneralshipRecord>> GeneralshipsByCity = new();
    private static readonly Dictionary<long, List<GeneralshipRecord>> GeneralshipsByClan = new();
    private static readonly Dictionary<long, GeneralshipRecord> _activeGeneralshipByActor = new Dictionary<long, GeneralshipRecord>();
    private static readonly Dictionary<long, GeneralshipRecord> _activeGeneralshipByArmy = new Dictionary<long, GeneralshipRecord>();
    private static readonly Dictionary<long, Dictionary<long, GeneralshipRecord>> _activeGeneralshipsByKingdom = new Dictionary<long, Dictionary<long, GeneralshipRecord>>();
    private static readonly Dictionary<long, Army> _activeGeneralshipArmies = new Dictionary<long, Army>();
    private static readonly Dictionary<long, HashSet<long>> _generalshipVictims = new Dictionary<long, HashSet<long>>();
    private static long _nextGeneralshipId = 1L;
    private static bool _generalshipsSeeded;

    private static void ResetTempleGeneralships()
    {
        _generalships.Clear(); _generalshipsById.Clear();
        _generalshipsByArmy.Clear();
        _generalshipsByActor.Clear();
        GeneralshipsByCity.Clear();
        GeneralshipsByClan.Clear();
        _activeGeneralshipByActor.Clear(); _activeGeneralshipByArmy.Clear();
        _activeGeneralshipsByKingdom.Clear(); _activeGeneralshipArmies.Clear();
        _generalshipVictims.Clear();
        _nextGeneralshipId = 1L; _generalshipsSeeded = false;
    }

    private static void LoadGeneralships(List<GeneralshipRecord> records, long nextId)
    {
        _nextGeneralshipId = Math.Max(1L, nextId);
        if (records == null) return;
        foreach (GeneralshipRecord record in records)
        {
            if (record == null || record.armyId < 0 || record.actorId < 0) continue;
            if (record.id < 0) record.id = _nextGeneralshipId++;
            if (_generalshipsById.ContainsKey(record.id)) continue;
            if (record.id >= _nextGeneralshipId) _nextGeneralshipId = checked(record.id + 1L);
            if (record.warIds == null) record.warIds = new List<long>();
            record.warIds = new List<long>(new HashSet<long>(record.warIds));
            AddGeneralship(record);
            if (record.endYear < 0 && string.IsNullOrEmpty(record.endKind))
            {
                if (_activeGeneralshipByActor.ContainsKey(record.actorId) || _activeGeneralshipByArmy.ContainsKey(record.armyId))
                    throw new InvalidOperationException("将领现任索引冲突：" + record.id);
                _activeGeneralshipByActor.Add(record.actorId, record);
                _activeGeneralshipByArmy.Add(record.armyId, record);
                IndexGeneralshipKingdom(record);
            }
        }
    }

    /// <summary>按人物汇总有据的任职城名；空列表表示任过都尉但城名失载。</summary>
    internal static void MergeGeneralshipCities(Dictionary<long, List<string>> target)
    {
        foreach (GeneralshipRecord term in _generalships)
        {
            if (term.actorId <= 0L) continue;
            if (!target.TryGetValue(term.actorId, out List<string> cities))
            {
                cities = new List<string>();
                target.Add(term.actorId, cities);
            }

            if (!string.IsNullOrWhiteSpace(term.cityName) && !cities.Contains(term.cityName))
                cities.Add(term.cityName);
        }
    }

    public static List<GeneralshipRecord> CopyGeneralships(long cityId = -1L, long clanId = -1L)
    {
        var source = OfficeTerms(_generalships, GeneralshipsByCity, GeneralshipsByClan, cityId, clanId);
        List<GeneralshipRecord> result = new List<GeneralshipRecord>(source.Count);
        foreach (GeneralshipRecord r in source)
            if ((cityId < 0 || r.cityId == cityId) && (clanId < 0 || r.clanId == clanId)) result.Add(CopyGeneralship(r));
        return result;
    }

    private static void AddGeneralship(GeneralshipRecord record)
    {
        _generalships.Add(record);
        IndexOfficeTerm(GeneralshipsByCity, record.cityId, record);
        IndexOfficeTerm(GeneralshipsByClan, record.clanId, record);
        _generalshipsById.Add(record.id, record);
        if (!_generalshipsByActor.TryGetValue(record.actorId, out var appointments))
            _generalshipsByActor[record.actorId] = appointments = new List<GeneralshipRecord>();
        appointments.Add(record);
        if (!_generalshipsByArmy.TryGetValue(record.armyId, out List<GeneralshipRecord> terms))
            _generalshipsByArmy[record.armyId] = terms = new List<GeneralshipRecord>();
        terms.Add(record);
    }

    internal static bool HasGeneralship(long actorId) => actorId >= 0L && _generalshipsByActor.ContainsKey(actorId);

    internal static List<GeneralshipRecord> CopyGeneralshipsForActors(HashSet<long> actors)
    {
        var result = new List<GeneralshipRecord>();
        foreach (long actor in actors)
            if (_generalshipsByActor.TryGetValue(actor, out var terms))
                foreach (GeneralshipRecord term in terms) result.Add(CopyGeneralship(term));
        return result;
    }

    internal static List<GeneralshipRecord> CopyGeneralshipsForArmy(long armyId)
    {
        if (!_generalshipsByArmy.TryGetValue(armyId, out List<GeneralshipRecord> terms))
            return new List<GeneralshipRecord>();
        var result = new List<GeneralshipRecord>(terms.Count);
        foreach (GeneralshipRecord term in terms) result.Add(CopyGeneralship(term));
        return result;
    }

    private static GeneralshipRecord CopyGeneralship(GeneralshipRecord r)
    {
        return new GeneralshipRecord { id = r.id, armyId = r.armyId, armyName = r.armyName,
            cityId = r.cityId, cityName = r.cityName, kingdomId = r.kingdomId, dynastyIndex = r.dynastyIndex,
            actorId = r.actorId, actorName = r.actorName, clanId = r.clanId, startYear = r.startYear,
            appointmentReignId = r.appointmentReignId, appointmentStartId = r.appointmentStartId,
            endYear = r.endYear, endKind = r.endKind, statsKnown = r.statsKnown, kills = r.kills,
            totalKills = r.totalKills, kingsSlain = r.kingsSlain, captainsSlain = r.captainsSlain,
            leadersSlain = r.leadersSlain, warIds = new List<long>(r.warIds),
            meritRuleVersion = r.meritRuleVersion, meritCollectionVersion = r.meritCollectionVersion,
            strictWarriorKills = r.strictWarriorKills,
            strictCaptainsSlain = r.strictCaptainsSlain };
    }

    /// <summary>供只读报告装配：复制全部嵌套战争事实，报告不能修改账本。</summary>
    public static List<WarRecord> CopyWars()
    {
        return JsonConvert.DeserializeObject<List<WarRecord>>(JsonConvert.SerializeObject(_wars));
    }

    internal static WarRecord CopyWarById(long warId)
    {
        WarRecord war = FindWar(warId);
        return war == null ? null : JsonConvert.DeserializeObject<WarRecord>(JsonConvert.SerializeObject(war));
    }

    public static GeneralshipRecord RecordGeneralshipStart(Army army, Actor actor) =>
        OpenGeneralship(army, actor, null);

    private static GeneralshipRecord OpenGeneralship(Army army, Actor actor, GeneralshipRecord previousSegment)
    {
        if (ReadOnly || !WorldReady || army == null || army.data == null || actor == null || actor.data == null) return null;
        if (army.getCaptain() != actor || actor.isRekt() || !actor.isAlive()) return null;
        GeneralshipRecord active;
        if (_activeGeneralshipByArmy.TryGetValue(army.getID(), out active))
        {
            if (active.actorId == actor.data.id) { _activeGeneralshipArmies[active.armyId] = army; return CopyGeneralship(active); }
            CloseGeneralship(active, GeneralshipEndKind.Left, Date.getCurrentYear());
        }
        if (_activeGeneralshipByActor.TryGetValue(actor.data.id, out active))
            CloseGeneralship(active, GeneralshipEndKind.Left, Date.getCurrentYear());
        City city = army.getCity();
        Kingdom kingdom = army.getKingdom();
        CountryRecord country;
        DynastyRecord dynasty = kingdom != null && TryGetCountry(kingdom.getID(), out country) ? country.Current() : null;
        long? appointmentReignId = previousSegment?.appointmentReignId;
        if (previousSegment == null && actor.army == army && actor.kingdom == kingdom &&
            TryGetReigningRecord(kingdom, out ReignRecord ruler) && ruler.reignId > 0)
            appointmentReignId = ruler.reignId;
        GeneralshipRecord record = new GeneralshipRecord { id = _nextGeneralshipId++, armyId = army.getID(),
            armyName = army.data.name ?? string.Empty, cityId = city == null ? -1 : city.getID(),
            cityName = city == null ? string.Empty : city.name ?? string.Empty,
            kingdomId = kingdom == null ? -1 : kingdom.getID(), dynastyIndex = dynasty == null ? -1 : dynasty.index,
            actorId = actor.data.id, actorName = SafeActorName(actor), clanId = actor.clan == null ? -1 : actor.clan.getID(),
            appointmentReignId = appointmentReignId,
            startYear = Date.getCurrentYear(), meritRuleVersion = MeritHallRules.RuleVersion,
            meritCollectionVersion = MilitaryMeritCollectorsReady ? MeritCoverageCore.CollectionVersion : 0 };
        record.appointmentStartId = previousSegment == null ? record.id : previousSegment.appointmentStartId;
        AddGeneralship(record);
        if (previousSegment == null)
            RecordClanCareerFact("Generalship", record.id, 0, record.actorId, record.clanId);
        RecordBiographyTraitBoundary(actor, record.startYear, "Office", "Generalship", record.id, record.kingdomId);
        _activeGeneralshipByActor[record.actorId] = record; _activeGeneralshipByArmy[record.armyId] = record;
        _activeGeneralshipArmies[record.armyId] = army; IndexGeneralshipKingdom(record);
        // 就任时已参战的战争有据，零击杀仍然可记参战。
        if (kingdom != null)
            foreach (War war in kingdom.getWars())
                if (war != null && war.data != null && !war.hasEnded() && war.data.id >= 0) record.warIds.Add(war.data.id);
        _historyRevision++;
        return CopyGeneralship(record);
    }

    public static void RecordGeneralshipEnd(Army army, string kind)
    {
        if (ReadOnly || !WorldReady || army == null || army.data == null) return;
        GeneralshipRecord record;
        if (_activeGeneralshipByArmy.TryGetValue(army.getID(), out record)) CloseGeneralship(record, kind, Date.getCurrentYear());
    }

    private static void CloseGeneralship(GeneralshipRecord record, string kind, int year)
    {
        if (record == null || record.endYear >= 0 || !string.IsNullOrEmpty(record.endKind)) return;
        record.endYear = year; record.endKind = kind ?? GeneralshipEndKind.Left;
        if (year == Date.getCurrentYear())
            RecordBiographyTraitBoundary(World.world?.units?.get(record.actorId), year, "Departure", "Generalship", record.id, record.kingdomId);
        _activeGeneralshipByActor.Remove(record.actorId); _activeGeneralshipByArmy.Remove(record.armyId);
        _activeGeneralshipArmies.Remove(record.armyId);
        Dictionary<long, GeneralshipRecord> bucket;
        if (_activeGeneralshipsByKingdom.TryGetValue(record.kingdomId, out bucket))
        { bucket.Remove(record.actorId); if (bucket.Count == 0) _activeGeneralshipsByKingdom.Remove(record.kingdomId); }
        _generalshipVictims.Remove(record.id); _historyRevision++;
    }

    private static void IndexGeneralshipKingdom(GeneralshipRecord record)
    {
        Dictionary<long, GeneralshipRecord> bucket;
        if (!_activeGeneralshipsByKingdom.TryGetValue(record.kingdomId, out bucket))
            _activeGeneralshipsByKingdom[record.kingdomId] = bucket = new Dictionary<long, GeneralshipRecord>();
        bucket[record.actorId] = record;
    }

    private static void RecordGeneralshipParticipation(long kingdomId, War war)
    {
        if (ReadOnly || !WorldReady || war == null || war.data == null || war.data.id < 0 || war.hasEnded()) return;
        Dictionary<long, GeneralshipRecord> bucket;
        if (!_activeGeneralshipsByKingdom.TryGetValue(kingdomId, out bucket)) return;
        foreach (GeneralshipRecord record in bucket.Values)
        {
            Army army;
            if (!_activeGeneralshipArmies.TryGetValue(record.armyId, out army)) continue;
            Actor captain = army.getCaptain();
            if (captain == null || captain.data == null || captain.data.id != record.actorId || !captain.isAlive()
                || captain.army != army || captain.kingdom == null || captain.kingdom.getID() != kingdomId) continue;
            CountryRecord country;
            DynastyRecord dynasty = TryGetCountry(kingdomId, out country) ? country.Current() : null;
            if (dynasty == null || dynasty.index != record.dynastyIndex) continue;
            if (!record.warIds.Contains(war.data.id)) { record.warIds.Add(war.data.id); _historyRevision++; }
        }
    }

    public static void RecordGeneralshipAllegiance(Actor captain)
    {
        if (ReadOnly || !WorldReady || captain == null || captain.data == null
            || captain.isRekt() || !captain.isAlive()) return;
        GeneralshipRecord record;
        if (!_activeGeneralshipByActor.TryGetValue(captain.data.id, out record)) return;
        Kingdom kingdom = captain.kingdom;
        // 已销毁的国家不是已证无国；缺证时保留原任，死亡结任仍由死亡事件负责。
        if (kingdom != null && kingdom.data == null) return;
        long kingdomId = kingdom == null ? -1 : kingdom.getID();
        CountryRecord country;
        DynastyRecord dynasty = kingdom != null && TryGetCountry(kingdomId, out country) ? country.Current() : null;
        int dynastyIndex = dynasty == null ? -1 : dynasty.index;
        if (record.kingdomId == kingdomId && record.dynastyIndex == dynastyIndex) return;
        Army army = captain.army;
        CloseGeneralship(record, GeneralshipEndKind.Left, Date.getCurrentYear());
        if (army != null && army.getCaptain() == captain && captain.isAlive()) OpenGeneralship(army, captain, record);
    }

    private static void SplitGeneralshipsForDynasty(long kingdomId)
    {
        if (ReadOnly || !WorldReady) return;
        Dictionary<long, GeneralshipRecord> bucket;
        if (!_activeGeneralshipsByKingdom.TryGetValue(kingdomId, out bucket)) return;
        foreach (GeneralshipRecord record in new List<GeneralshipRecord>(bucket.Values))
        {
            Army army;
            _activeGeneralshipArmies.TryGetValue(record.armyId, out army);
            Actor actor = army == null ? null : army.getCaptain();
            if (actor == null && World.world != null && World.world.units != null) actor = World.world.units.get(record.actorId);
            if (actor != null && actor.data != null && actor.data.id == record.actorId) RecordGeneralshipAllegiance(actor);
        }
    }

    /// <summary>die前保存稳定任期身份，die后仅可更正这一任，不扫描历任。</summary>
    public static long ActiveGeneralshipId(long actorId)
    {
        GeneralshipRecord record;
        return _activeGeneralshipByActor.TryGetValue(actorId, out record) ? record.id : -1L;
    }

    internal static bool? ReadGeneralshipAppointment(long armyId, long actorId, long kingdomId, long reigningId)
    {
        if (!WorldReady || ReadOnly || reigningId <= 0 ||
            !_activeGeneralshipByArmy.TryGetValue(armyId, out GeneralshipRecord term) ||
            term.actorId != actorId || term.kingdomId != kingdomId || !(term.appointmentReignId > 0)) return null;
        return term.appointmentReignId == reigningId;
    }

    internal static long? ReadGeneralshipAppointmentRuler(long armyId, long actorId, long kingdomId)
    {
        if (!WorldReady || ReadOnly || !_activeGeneralshipByArmy.TryGetValue(armyId, out GeneralshipRecord term) ||
            term.actorId != actorId || term.kingdomId != kingdomId)
            return null;
        if (!(term.appointmentReignId > 0)) return null;
        return RulerByReign.TryGetValue(term.appointmentReignId.Value, out long ruler) ? ruler : null;
    }

    public static void RecordGeneralshipDeath(Actor actor, DeathFact fact, long generalshipId = -1L)
    {
        if (ReadOnly || !WorldReady || actor == null || actor.data == null) return;
        GeneralshipRecord record;
        if (generalshipId < 0) generalshipId = ActiveGeneralshipId(actor.data.id);
        if (!_generalshipsById.TryGetValue(generalshipId, out record) || record.actorId != actor.data.id) return;
        string kind = fact.cause == ChronicleText.DeathCauseBattle ? GeneralshipEndKind.DiedInBattle : GeneralshipEndKind.DiedOther;
        int year = fact.year > 0 ? fact.year : Date.getCurrentYear();
        if (record.endYear < 0 && string.IsNullOrEmpty(record.endKind)) CloseGeneralship(record, kind, year);
        else if (record.endKind == GeneralshipEndKind.Left && record.endYear == year)
        { record.endKind = kind; _historyRevision++; }
    }

    public static void RecordGeneralshipKill(Actor captain, Actor victim, Kingdom previousKingdom)
    {
        if (ReadOnly || !WorldReady || captain == null || captain.data == null || victim == null || victim.data == null
            || !captain.is_army_captain) return;
        GeneralshipRecord record;
        if (!_activeGeneralshipByActor.TryGetValue(captain.data.id, out record)) return;
        HashSet<long> victims;
        if (!_generalshipVictims.TryGetValue(record.id, out victims)) _generalshipVictims[record.id] = victims = new HashSet<long>();
        if (!victims.Add(victim.data.id)) return;
        record.totalKills++;
        Kingdom own = captain.kingdom;
        if (own == null || previousKingdom == null || own == previousKingdom || !own.isCiv() || !previousKingdom.isCiv()) return;
        War war = World.world.wars.getWar(own, previousKingdom, false);
        if (war == null || war.data == null || war.hasEnded()) return;
        record.kills++;
        if (victim.isKing()) record.kingsSlain++;
        if (victim.is_army_captain) record.captainsSlain++;
        if (victim.isCityLeader()) record.leadersSlain++;
        RecordStrictKill(record, victim);
        if (war.data.id >= 0 && !record.warIds.Contains(war.data.id)) record.warIds.Add(war.data.id);
        _historyRevision++;
    }

    public static void SeedGeneralshipsFromWorld()
    {
        if (ReadOnly || !WorldReady || _generalshipsSeeded || World.world == null || World.world.armies == null) return;
        // 一年可以数次复任；按原版条目逐任匹配，不能把人物与年份当作唯一身份。
        Dictionary<long, List<GeneralshipRecord>> recordedByArmy = new Dictionary<long, List<GeneralshipRecord>>();
        foreach (GeneralshipRecord record in _generalships)
        {
            List<GeneralshipRecord> records;
            if (!recordedByArmy.TryGetValue(record.armyId, out records))
                recordedByArmy[record.armyId] = records = new List<GeneralshipRecord>();
            records.Add(record);
        }
        HashSet<long> matched = new HashSet<long>();
        foreach (Army army in World.world.armies)
        {
            if (army == null || army.data == null) continue;
            List<GeneralshipRecord> recorded;
            recordedByArmy.TryGetValue(army.getID(), out recorded);
            Actor current = army.getCaptain();
            List<LeaderEntry> past = army.data.past_captains;
            if (past != null)
                for (int i = 0; i < past.Count; i++)
                {
                    LeaderEntry entry = past[i];
                    if (entry == null || entry.id < 0) continue;
                    int start = entry.timestamp_ago > 0 ? Date.getYear(entry.timestamp_ago) : -1;
                    bool active = i == past.Count - 1 && current != null && current.data != null && current.data.id == entry.id
                        && current.isAlive() && entry.timestamp_end < entry.timestamp_ago;
                    int end = !active && entry.timestamp_end > 0 ? Date.getYear(entry.timestamp_end) : -1;
                    SeedGeneralship(army, entry.id, entry.name, start, end, active, recorded, matched);
                }
            if (current != null && current.data != null && current.isAlive() && !_activeGeneralshipByActor.ContainsKey(current.data.id))
                SeedGeneralship(army, current.data.id, SafeActorName(current), -1, -1, true, recorded, matched);
        }
        _generalshipsSeeded = true;
    }

    private static void SeedGeneralship(Army army, long actorId, string name, int start, int end, bool active,
        List<GeneralshipRecord> recorded, HashSet<long> matched)
    {
        GeneralshipRecord existing;
        if (active && _activeGeneralshipByArmy.TryGetValue(army.getID(), out existing))
        { _activeGeneralshipArmies[existing.armyId] = army; return; }
        if (!active && recorded != null)
            foreach (GeneralshipRecord prior in recorded)
                if (prior.actorId == actorId && prior.startYear == start && !matched.Contains(prior.id)
                    && (prior.endYear >= 0 || !string.IsNullOrEmpty(prior.endKind)))
                { matched.Add(prior.id); return; }
        City city = army.getCity();
        // 历任归属无法由现今城市/国家反推；只有现任才采现场所属国与本朝。
        Kingdom kingdom = active ? army.getKingdom() : null;
        CountryRecord country;
        DynastyRecord dynasty = kingdom != null && TryGetCountry(kingdom.getID(), out country) ? country.Current() : null;
        GeneralshipRecord record = new GeneralshipRecord { id = _nextGeneralshipId++, armyId = army.getID(),
            armyName = army.data.name ?? string.Empty, cityId = active && city != null ? city.getID() : -1,
            cityName = active && city != null ? city.name ?? string.Empty : string.Empty,
            kingdomId = kingdom == null ? -1 : kingdom.getID(), dynastyIndex = dynasty == null ? -1 : dynasty.index,
            actorId = actorId, actorName = name ?? string.Empty, startYear = start, endYear = end,
            endKind = active ? string.Empty : GeneralshipEndKind.Seeded, statsKnown = false,
            clanId = -1 };
        AddGeneralship(record);
        if (active) { _activeGeneralshipByArmy[record.armyId] = record; _activeGeneralshipByActor[record.actorId] = record;
            _activeGeneralshipArmies[record.armyId] = army; IndexGeneralshipKingdom(record); }
        _historyRevision++;
    }

    public static bool ClearMeritDecree(long kingdomId, int dynastyIndex, long actorId, out string error)
    {
        return TrySetMeritDecree(kingdomId, dynastyIndex, actorId, 0, 0, string.Empty, out error);
    }

    public static bool TrySetMeritDecree(long kingdomId, int dynastyIndex, long actorId, int action, int wing, string note, out string error)
    {
        error = string.Empty;
        if (ReadOnly || !WorldReady) { error = "temple_read_only"; return false; }
        DynastyRecord dynasty = TempleDynasty(kingdomId, dynastyIndex);
        if (dynasty == null) { error = "temple_dynasty_not_found"; return false; }
        TempleHallReport report = TempleHallReport.Build(kingdomId, dynastyIndex);
        MeritDecreeValidation validation = MeritHallCore.ValidateMeritDecree(report.people, report.decrees, actorId, action, wing);
        if (!validation.valid) { error = validation.error; return false; }
        List<TempleMeritDecree> decrees = dynasty.templeMeritDecrees ?? new List<TempleMeritDecree>();
        decrees.RemoveAll(d => d != null && d.actorId == actorId);
        // Auto 条目只在承接链中保留，用以覆盖前段有效敕令；不改写故朝授勋记录。
        if (action != 0 || RestorationContinuity.Stages(kingdomId, dynastyIndex).Count > 1)
            decrees.Add(new TempleMeritDecree { actorId = actorId,
            actorName = report.people.Find(p => p.actorId == actorId).actorName,
            action = action, wing = wing, note = note ?? string.Empty });
        dynasty.templeMeritDecrees = decrees;
        _historyRevision++; RequestChronicleFlush(); return true;
    }

    private static DynastyRecord TempleDynasty(long kingdomId, int dynastyIndex)
    {
        CountryRecord country;
        return _countries.TryGetValue(kingdomId, out country) && country.dynasties != null
            ? country.dynasties.Find(d => d != null && d.index == dynastyIndex) : null;
    }

    public static bool TrySetTempleDecree(long kingdomId, int dynastyIndex, long actorId, int mode, string temple, out string error)
    {
        error = string.Empty;
        if (ReadOnly || !WorldReady) { error = "temple_read_only"; return false; }
        DynastyRecord dynasty = TempleDynasty(kingdomId, dynastyIndex);
        KingdomLedger ledger;
        if (dynasty == null || !_kingdoms.TryGetValue(kingdomId, out ledger)) { error = "temple_dynasty_not_found"; return false; }
        TempleHallReport report = TempleHallReport.Build(kingdomId, dynastyIndex);
        TempleDecreeValidation validation = TempleHallCore.ValidateTempleDecree(report.reigns, actorId, mode, temple);
        if (!validation.valid) { error = validation.error; return false; }
        foreach (PolityView stage in RestorationContinuity.RelatedStages(kingdomId, dynastyIndex))
        {
            if (stage.kingdomId == kingdomId && stage.index == dynastyIndex) continue;
            if (!RestorationContinuity.Stages(stage.kingdomId, stage.index).Exists(p =>
                p.kingdomId == kingdomId && p.index == dynastyIndex)) continue;
            TempleHallReport descendant = TempleHallReport.Build(stage.kingdomId, stage.index);
            // 后段已有本人的命令时，上游编辑不会改变该段有效号。
            int selected = descendant.dynastyStages.IndexOf(dynasty);
            if (descendant.dynastyStages.FindIndex(selected + 1, d => d.templeDecrees != null &&
                d.templeDecrees.Exists(c => c != null && c.actorId == actorId)) >= 0) continue;
            TempleDecreeValidation downstream = TempleHallCore.ValidateTempleDecree(descendant.reigns, actorId, mode, temple);
            if (!downstream.valid) { error = downstream.error; return false; }
        }
        List<TempleDecree> commands = dynasty.templeDecrees ?? new List<TempleDecree>();
        TempleDecree previous = commands.Find(d => d != null && d.actorId == actorId);
        if (previous != null && previous.mode == mode && previous.temple == validation.normalizedTemple) return true;
        commands.RemoveAll(d => d != null && d.actorId == actorId);
        commands.Add(new TempleDecree { actorId = actorId, mode = mode, temple = validation.normalizedTemple });
        dynasty.templeDecrees = commands;
        // 本阶段任期保留原有有效号入口；前承任期的命令只存于所选阶段。
        foreach (ReignRecord r in ledger.records)
            if (r != null && r.dynastyIndex == dynastyIndex && r.toId == actorId)
            { r.templeDecreeMode = mode; r.decreedTemple = validation.normalizedTemple; }
        RestorationClaim claim = _countries[kingdomId].restoration;
        if (claim?.claimedDynastyIndex == dynastyIndex && claim.success?.actorId == actorId)
        { claim.success.templeDecreeMode = mode; claim.success.decreedTemple = validation.normalizedTemple; }
        _historyRevision++; RequestChronicleFlush(); return true;
    }
}
