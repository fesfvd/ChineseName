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
}

internal sealed class Actor
{
    public ActorData data { get; set; } = new ActorData();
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

internal sealed class City
{
    public string name { get; set; } = string.Empty;
}

internal sealed class KingdomData
{
    public long id { get; set; } = -1L;
    public long kingID { get; set; } = -1L;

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

internal sealed class WarData
{
    public int dead_attackers { get; set; }
    public int dead_defenders { get; set; }
}

// Wars are only read for the reign chronicle: who took part, how many died.
internal sealed class War
{
    public WarData data { get; set; } = new WarData();
    public Kingdom main_attacker { get; set; }
    public Kingdom main_defender { get; set; }
    public bool Alive { get; set; } = true;
    public Kingdom getMainAttacker() { return main_attacker; }
    public Kingdom getMainDefender() { return main_defender; }
    public bool isAttacker(Kingdom pKingdom) { return pKingdom != null && pKingdom == main_attacker; }
    public bool isDefender(Kingdom pKingdom) { return pKingdom != null && pKingdom == main_defender; }
    public int getDeadAttackers() { return data.dead_attackers; }
    public int getDeadDefenders() { return data.dead_defenders; }
    public bool isAlive() { return Alive; }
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
    public long getID() { return data.id; }
    public bool hasKing() { return king != null; }
    public int countCities() { return Cities; }
    public int getPopulationPeople() { return Population; }
    public IEnumerable<War> getWars(bool pRandom = false) { return Wars; }
}

internal sealed class ActorCollection : IEnumerable<Actor>
{
    private readonly Dictionary<long, Actor> _actors = new Dictionary<long, Actor>();
    public Actor get(long id) { return _actors.TryGetValue(id, out Actor actor) ? actor : null; }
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

internal sealed class World
{
    public static World world { get; set; } = new World();
    public ActorCollection units { get; set; } = new ActorCollection();
    public KingdomCollection kingdoms { get; set; } = new KingdomCollection();
}

internal static class Date
{
    public static int CurrentYear { get; set; } = 250;
    public static int getCurrentYear() { return CurrentYear; }
    // Matches the game's Date.getYear: 60 world-time units per year, first year = 1.
    public static int getYear(double time) { return (int)(time / 60.0) + 1; }
}

internal static class SaveManager
{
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
    internal static class ModClass
    {
        public static readonly List<string> Warnings = new List<string>();
        public static void LogWarning(string message) { Warnings.Add(message); }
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
}
#endif
