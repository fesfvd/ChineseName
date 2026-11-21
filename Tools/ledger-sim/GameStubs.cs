#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;

// Only the game boundary used by the linked ledger is represented here.
// Capture/merge/lifecycle/serialization/graph behavior stays in production sources.
internal enum ActorSex { Male, Female }

internal sealed class ActorData
{
    public long id { get; set; } = -1L;
    public long parent_id_1 { get; set; } = -1L;
    public long parent_id_2 { get; set; } = -1L;
    public ActorSex sex { get; set; } = ActorSex.Male;
    public int generation { get; set; }
    public string name { get; set; } = string.Empty;
    public long lover { get; set; } = -1L;
    public double died_time { get; set; }
    // 个人层：生产代码在死亡时快照这几个字段。
    public int kills { get; set; }
    public int loot { get; set; }
    public int level { get; set; } = 1;
    public List<string> saved_traits { get; set; } = new List<string>();
    // 生产代码用 WorldBox 的 data.get 读自定义键；替身按字典存。
    private readonly Dictionary<string, string> _custom = new Dictionary<string, string>();
    public void get(string pKey, out string pValue, string pDefault = "")
    {
        pValue = _custom.TryGetValue(pKey, out string value) ? value : pDefault;
    }
    public void set(string pKey, string pValue) { _custom[pKey] = pValue; }
}

internal sealed class ActorTrait
{
    public string id = string.Empty;
}

// 在编与否只看有没有军队：生产代码只判 actor.army != null（宪法 10.8.18）。
internal sealed class Army
{
}

internal sealed class Actor
{
    public ActorData data { get; set; } = new ActorData();
    public Army army { get; set; }
    public Actor lover { get; set; }
    public Clan clan { get; set; }
    public City city { get; set; }
    public long FatherId { get; set; } = -1L;
    public long MotherId { get; set; } = -1L;
    public long PartnerId { get; set; } = -1L;
    public int BirthOrder { get; set; }
    public int Age { get; set; }
    public bool Alive { get; set; } = true;
    public bool Sapient { get; set; } = true;
    // Destruction and death are separate in the game: a corpse may still have data.
    public bool Rekt { get; set; }
    public bool RejectNameGeneration { get; set; }
    public int NameCalls { get; private set; }

    public bool isAlive() { return Alive; }
    public bool isSapient() { return Sapient; }
    public bool isRekt() { return Rekt; }
    public int getAge() { return Age; }
    public bool hasClan() { return clan != null; }
    public IReadOnlyCollection<ActorTrait> getTraits() { return Array.Empty<ActorTrait>(); }
    public string getName()
    {
        NameCalls++;
        if (RejectNameGeneration) throw new InvalidOperationException("Snapshot unexpectedly invoked Actor.getName().");
        return data.name;
    }
}

internal sealed class ClanData
{
    public long id { get; set; } = -1L;
    public string name { get; set; } = string.Empty;
    public long founder_actor_id { get; set; } = -1L;
    public string founder_actor_name { get; set; } = string.Empty;
    private readonly Dictionary<string, string> _custom = new Dictionary<string, string>();
    public void get(string pKey, out string pValue, string pDefault = "")
    {
        pValue = _custom.TryGetValue(pKey, out string value) ? value : pDefault;
    }
    public void set(string pKey, string pValue) { _custom[pKey] = pValue; }
}

internal sealed class Clan
{
    public ClanData data { get; set; } = new ClanData();
    public string name { get; set; } = string.Empty;
    // Real KinUtils reads the surname out of clan custom data; fixtures set it directly.
    public string surname { get; set; } = string.Empty;
    public long getID() { return data != null ? data.id : -1L; }
    public bool isRekt() { return false; }
    public IEnumerable<Kingdom> getKingdoms() { yield break; }
}

internal sealed class CityData
{
    public long id { get; set; } = -1L;
    public long leaderID { get; set; } = -1L;
    public List<LeaderEntry> past_rulers { get; set; } = new List<LeaderEntry>();
}

internal sealed class City
{
    public CityData data { get; set; } = new CityData();
    public string name { get; set; } = string.Empty;
    public Kingdom kingdom { get; set; }
    public Actor leader { get; set; }
    public long getID() { return data != null ? data.id : -1L; }
}

// Mirrors the game's LeaderEntry shape; the linked ledger only reads id/name/timestamp_ago.
internal sealed class LeaderEntry
{
    public long id;
    public int color_id = 0;
    public string name = string.Empty;
    public double timestamp_ago;
    public double timestamp_end = 0.0;
}

internal sealed class KingdomData
{
    public long id { get; set; } = -1L;
    public long kingID { get; set; } = -1L;
    public long royal_clan_id { get; set; } = -1L;
    public List<LeaderEntry> past_rulers { get; set; } = new List<LeaderEntry>();

    // Only the custom-data boundary the linked ledger touches (P5 regent keys).
    private readonly Dictionary<string, long> _longs = new Dictionary<string, long>();
    private readonly Dictionary<string, string> _strings = new Dictionary<string, string>();

    public void get(string pKey, out long pResult, long pDefault = -1L)
    {
        pResult = _longs.TryGetValue(pKey, out long value) ? value : pDefault;
    }

    public void get(string pKey, out string pResult, string pDefault = null)
    {
        pResult = _strings.TryGetValue(pKey, out string value) ? value : pDefault;
    }

    public void set(string pKey, long pValue) { _longs[pKey] = pValue; }
    public void set(string pKey, string pValue) { _strings[pKey] = pValue; }
}

// Mirrors WarWinner in the game assembly; ledger code only reads it as an int.
internal enum WarWinner
{
    Nobody,
    Attackers,
    Defenders,
    Peace,
    Merged
}

internal sealed class WarData
{
    // BaseSystemData / MetaObjectData boundary used by the war ledger (D107).
    public long id { get; set; } = -1L;
    public string name { get; set; } = string.Empty;
    public string war_type { get; set; } = "normal";
    public long main_attacker { get; set; } = -1L;
    public long main_defender { get; set; } = -1L;
    public long started_by_actor_id { get; set; } = -1L;
    public string started_by_actor_name { get; set; } = string.Empty;
    public long started_by_kingdom_id { get; set; } = -1L;
    public string started_by_kingdom_name { get; set; } = string.Empty;
    public WarWinner winner { get; set; }
    public int dead_attackers { get; set; }
    public int dead_defenders { get; set; }
    public List<long> list_attackers { get; set; } = new List<long>();
    public List<long> list_defenders { get; set; } = new List<long>();
    public List<long> past_attackers { get; set; } = new List<long>();
    public List<long> past_defenders { get; set; } = new List<long>();
}

// Wars are only read for the reign chronicle: who took part, how many died.
internal sealed class War
{
    public WarData data { get; set; } = new WarData();
    public Kingdom main_attacker { get; set; }
    public Kingdom main_defender { get; set; }
    public bool Alive { get; set; } = true;
    public bool Ended { get; set; }
    public bool TotalWar { get; set; }
    public bool hasEnded() { return Ended || !Alive; }
    public Kingdom getMainAttacker() { return main_attacker; }
    public Kingdom getMainDefender() { return main_defender; }
    public bool isAttacker(Kingdom pKingdom) { return pKingdom != null && pKingdom == main_attacker; }
    public bool isDefender(Kingdom pKingdom) { return pKingdom != null && pKingdom == main_defender; }
    public int getDeadAttackers() { return data.dead_attackers; }
    public int getDeadDefenders() { return data.dead_defenders; }
    public bool isAlive() { return Alive; }
    public bool isTotalWar() { return TotalWar; }

    public IEnumerable<Kingdom> getAttackers() { return Resolve(data.list_attackers); }
    public IEnumerable<Kingdom> getDefenders() { return Resolve(data.list_defenders); }
    public IEnumerable<Kingdom> getAllAttackers() { return ResolveAll(data.list_attackers, data.past_attackers); }
    public IEnumerable<Kingdom> getAllDefenders() { return ResolveAll(data.list_defenders, data.past_defenders); }

    private static IEnumerable<Kingdom> Resolve(List<long> pIds)
    {
        if (pIds == null) yield break;
        for (int i = 0; i < pIds.Count; i++)
        {
            Kingdom kingdom = World.world.kingdoms.get(pIds[i]);
            if (kingdom != null) yield return kingdom;
        }
    }

    private static IEnumerable<Kingdom> ResolveAll(List<long> pCurrent, List<long> pPast)
    {
        foreach (Kingdom kingdom in Resolve(pCurrent)) yield return kingdom;
        foreach (Kingdom kingdom in Resolve(pPast)) yield return kingdom;
    }
}

// 疆域格数按辖区累加：生产代码走 World.world.zone_calculator.zones，
// 只读 zone.city（归属）与 zone.tiles_with_ground（实地格数），水面不计。
internal sealed class TileZone
{
    public City city { get; set; }
    public int tiles_with_ground { get; set; }
}

internal sealed class ZoneCalculator
{
    public List<TileZone> zones { get; set; } = new List<TileZone>();
}

internal sealed class Kingdom
{
    public KingdomData data { get; set; } = new KingdomData();
    public string name { get; set; } = string.Empty;
    public City capital { get; set; }
    public Actor king { get; set; }
    public int Cities { get; set; }
    public int Population { get; set; }
    public List<War> Wars { get; set; } = new List<War>();
    // 导出中心（D110）只用来筛「活着的文明王国」，桩按默认文明国处理。
    public bool wild { get; set; }
    public bool isCiv() { return !wild; }
    public long getID() { return data.id; }
    public bool hasKing() { return king != null; }
    public int countCities() { return Cities; }
    public int getPopulationPeople() { return Population; }
    // 在编兵力分母：本国单位集合（生产代码按 actor.army 过滤）。
    public List<Actor> Units { get; set; } = new List<Actor>();
    public IEnumerable<Actor> getUnits() { return Units; }
    public IEnumerable<War> getWars(bool pRandom = false) { return Wars; }
}

internal sealed class ActorCollection : IEnumerable<Actor>
{
    private readonly Dictionary<long, Actor> _actors = new Dictionary<long, Actor>();
    public Actor get(long id) { return _actors.TryGetValue(id, out Actor actor) ? actor : null; }
    public List<Actor> getSimpleList() { return new List<Actor>(_actors.Values); }
    public void Add(Actor actor) { _actors.Add(actor.data.id, actor); }
    public void Remove(long id) { _actors.Remove(id); }
    public IEnumerator<Actor> GetEnumerator() { return _actors.Values.GetEnumerator(); }
    IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
}

// 播报凭 kingdom_id 反解王国（WorldLogMessage.kingdom）；替身只补这一条边界。
internal sealed class KingdomCollection
{
    private readonly Dictionary<long, Kingdom> _kingdoms = new Dictionary<long, Kingdom>();
    public Kingdom get(long id) { return _kingdoms.TryGetValue(id, out Kingdom kingdom) ? kingdom : null; }
    public void Add(Kingdom kingdom)
    {
        if (kingdom != null && kingdom.data != null) _kingdoms[kingdom.data.id] = kingdom;
    }
}

internal sealed class ClanCollection
{
    private readonly Dictionary<long, Clan> _clans = new Dictionary<long, Clan>();
    public List<Clan> list { get { return new List<Clan>(_clans.Values); } }
    public Clan get(long id) { return _clans.TryGetValue(id, out Clan clan) ? clan : null; }
    public void Add(Clan clan) { if (clan != null && clan.data != null) _clans[clan.data.id] = clan; }
}

internal sealed class MapStats
{
    // 与生产同名：World.world.map_stats.name。导出索引书名取它（D146），默认值即「未命名世界」。
    public string name = "WorldBox";
}

internal sealed class World
{
    public static World world { get; set; } = new World();
    public MapStats map_stats { get; set; } = new MapStats();
    public ActorCollection units { get; set; } = new ActorCollection();
    public KingdomCollection kingdoms { get; set; } = new KingdomCollection();
    public List<City> cities { get; set; } = new List<City>();
    public ClanCollection clans { get; set; } = new ClanCollection();
    public ZoneCalculator zone_calculator { get; set; } = new ZoneCalculator();
}

internal static class Date
{
    public static int CurrentYear { get; set; } = 250;
    public static int getCurrentYear() { return CurrentYear; }
    // Matches the game's Date.getYear: 60 world-time units per year, first year = 1.
    public static int getYear(double time) { return (int)(time / 60.0) + 1; }
    public static int getYearsSince(double pFrom)
    {
        int years = CurrentYear - (int)pFrom;
        return years > 0 ? years : 0;
    }
}

internal static class SaveManager
{
    // 与生产同名：导出目录名用「存档N_时间戳」，没存过档时保持 0。
    public static int currentSlot = 0;

    public static string folderPath(string folder)
    {
        // The game's method only appends a separator. The extra ownership check
        // ensures this executable can never redirect ledger I/O into a real save.
        string full = LedgerSim.OwnedSandbox.Current.RequireOwned(folder);
        return Path.EndsInDirectorySeparator(full) ? full : full + Path.DirectorySeparatorChar;
    }
}

namespace Chinese_Name
{
    // 生产代码用 ModClass.Instance.GetDeclaration().FolderPath 定位模组目录；
    // 替身把声明目录指到 sandbox 里可写的 Mods/ChineseName，保证导出不碰真实目录。
    internal sealed class DeclarationStub
    {
        public string FolderPath;
    }

    internal sealed class ModClassApi
    {
        private DeclarationStub _declaration;

        public DeclarationStub GetDeclaration()
        {
            if (_declaration == null)
            {
                string folder = Path.Combine(LedgerSim.OwnedSandbox.Current.Root, "Mods", "ChineseName");
                Directory.CreateDirectory(folder);
                _declaration = new DeclarationStub { FolderPath = folder };
            }
            return _declaration;
        }
    }

    internal static class ModClass
    {
        public static readonly List<string> Warnings = new List<string>();
        public static void LogWarning(string message) { Warnings.Add(message); }
        public static readonly ModClassApi Instance = new ModClassApi();
    }
}

namespace Chinese_Name.utils
{
    // Explicit fixture outputs for the unlinked KinUtils boundary. Parent inference
    // and custom-data caching in KinUtils are outside this executable's coverage.
    internal static class KinUtils
    {
        public static bool IsAvailable(Actor actor)
        {
            return actor != null && actor.data != null && !actor.isRekt();
        }
        public static long GetFatherId(Actor actor) { return actor.FatherId; }
        public static long GetMotherId(Actor actor) { return actor.MotherId; }
        public static long GetPrimaryPartnerId(Actor actor) { return actor == null ? -1L : actor.PartnerId; }
        public static int GetStoredBirthOrder(Actor actor) { return actor.BirthOrder; }
        public static string GetClanSurname(Clan clan) { return clan == null ? string.Empty : clan.surname ?? string.Empty; }
    }
}

namespace UnityEngine
{
    internal static class Application
    {
        public static string dataPath { get { return LedgerSim.OwnedSandbox.Current.Root; } }
        public static string persistentDataPath { get { return LedgerSim.OwnedSandbox.Current.Root; } }
    }

    internal static class Debug
    {
        public static void LogWarning(object message) { }

        public static void Log(object message) { }
    }
}
#endif
