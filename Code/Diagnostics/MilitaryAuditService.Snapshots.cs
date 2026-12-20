using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Chinese_Name.diagnostics;

internal static partial class MilitaryAuditService
{
    private static JObject Snapshot(Transaction transaction, bool after)
    {
        var selected = new HashSet<Army>(transaction.Armies);
        var members = new Dictionary<Army, JArray>();
        foreach (Army army in selected) members[army] = new JArray();
        var actors = new Dictionary<long, JObject>();
        // army.units is a deferred cache. Authoritative membership is the actor's actual army.
        foreach (Actor actor in World.world.units.getSimpleList())
        {
            if (actor?.data == null || actor.army == null || !selected.Contains(actor.army)) continue;
            JObject row = ActorSnapshot(actor);
            actors[actor.data.id] = row;
            members[actor.army].Add(row.DeepClone());
            if (!after) transaction.Members[actor.data.id] = actor;
        }
        if (after)
            foreach (var pair in transaction.Members)
            {
                if (actors.ContainsKey(pair.Key)) continue;
                Actor actor = pair.Value;
                if (actor?.data == null || actor.data.id != pair.Key)
                {
                    transaction.Complete = false;
                    actors[pair.Key] = new JObject { ["actorId"] = pair.Key, ["missing"] = true };
                }
                else actors[pair.Key] = ActorSnapshot(actor);
            }
        var armies = new JArray();
        foreach (Army army in transaction.Armies)
        {
            if (army?.data == null || !transaction.ArmyIds.TryGetValue(army, out long expected) ||
                army.data.id != expected)
            {
                transaction.Complete = false;
                continue;
            }
            JObject row = ArmySnapshot(army);
            row["members"] = new JObject
            {
                ["entries"] = members[army], ["count"] = members[army].Count, ["truncated"] = false
            };
            armies.Add(row);
        }
        var allMembers = new JArray();
        foreach (JObject member in actors.Values) allMembers.Add(member);
        return new JObject
        {
            ["armies"] = armies, ["members"] = allMembers,
            ["armyCount"] = armies.Count, ["memberCount"] = allMembers.Count,
            ["truncated"] = false, ["frame"] = Time.frameCount,
            ["worldTime"] = World.world.getCurWorldTime()
        };
    }

    private static JObject ArmySnapshot(Army army)
    {
        army.data.get(DataS.army_designation, out string designation, "");
        army.data.get(DataS.army_affiliation_city, out long registryCity, -1L);
        army.data.get(DataS.army_affiliation_kingdom, out long registryKingdom, -1L);
        Kingdom owner = ArmyAffiliationService.ReadKingdom(army);
        City registry = ArmyAffiliationService.ReadRegistryCity(army);
        return new JObject
        {
            ["armyId"] = army.data.id, ["name"] = army.data.name, ["designation"] = designation,
            ["captainId"] = army.getCaptain()?.data?.id ?? -1,
            ["kingdomId"] = owner?.data?.id ?? -1,
            ["registryCityId"] = registry?.data?.id ?? -1,
            ["registryKingdomId"] = registry?.kingdom?.data?.id ?? -1,
            ["storedRegistryCityId"] = registryCity, ["storedRegistryKingdomId"] = registryKingdom,
            ["directCityId"] = army.getCity()?.data?.id ?? -1,
            ["savedDirectCityId"] = army.data.id_city,
            ["armyAlive"] = army.isAlive() && !army.isRekt()
        };
    }

    private static JObject ActorSnapshot(Actor actor)
    {
        var row = new JObject
        {
            ["actorId"] = actor.data.id, ["armyId"] = actor.army?.data?.id ?? -1,
            ["alive"] = actor.isAlive(), ["isWarrior"] = actor.isWarrior(),
            ["cityId"] = actor.city?.data?.id ?? -1, ["kingdomId"] = actor.kingdom?.data?.id ?? -1,
            ["tile"] = actor.current_tile?.tile_id, ["x"] = actor.current_position.x,
            ["y"] = actor.current_position.y
        };
        return row;
    }

    private static MemoryStream _traceBuffer;

    private static void CaptureTrace(long now)
    {
        var active = new Dictionary<Army, List<object>>();
        var armies = new List<object>();
        var map = new ArmyRouteAdapter(World.world);
        foreach (Army army in World.world.armies)
        {
            if (army?.data == null || !army.isAlive() || army.isRekt()) continue;
            active[army] = new List<object>();
        }
        foreach (Actor actor in World.world.units.getSimpleList())
        {
            if (actor?.data == null || actor.army == null || !active.TryGetValue(actor.army, out var members)) continue;
            (string task, string action, int? target) = ArmyOrderAccess.LiveActor.Read(actor);
            int index = Math.Max(0, actor.current_path_index);
            int remaining = Math.Max(0, actor.current_path.Count - index);
            members.Add(new
            {
                actorId = actor.data.id, armyId = actor.army.data.id,
                alive = actor.isAlive(), isWarrior = actor.isWarrior(),
                cityId = actor.city?.data?.id ?? -1, kingdomId = actor.kingdom?.data?.id ?? -1,
                tile = actor.current_tile?.tile_id, x = actor.current_position.x, y = actor.current_position.y,
                task, action, moving = actor.is_moving, tileTarget = target, remainingPath = remaining,
                nextTile = remaining > 0 ? actor.current_path[index]?.tile_id : null,
                formation = ArmyFormationService.ReadMember(actor.army, actor)
            });
        }
        foreach (var pair in active)
        {
            Army army = pair.Key;
            var row = new Dictionary<string, object>();
            foreach (JProperty field in ArmySnapshot(army).Properties()) row.Add(field.Name, field.Value);
            row["campaign"] = ArmyCampaignService.Read(army);
            row["formation"] = ArmyFormationService.Read(army);
            row["terrain"] = Terrain(map, army.getCaptain()?.current_tile);
            row["captainPath"] = CaptainPath(army.getCaptain());
            row["label"] = LabelSnapshot(army);
            row["members"] = pair.Value;
            row["memberCount"] = pair.Value.Count;
            row["truncated"] = false;
            armies.Add(row);
        }
        var sample = new
        {
            schema = 1, session = _session, generation = _generation,
            sequence = ++_sequence, kind = "trajectory", capturedUnixMs = now,
            frame = Time.frameCount, year = Date.getCurrentYear(), worldTime = World.world.getCurWorldTime(),
            snapshotComplete = true, armies
        };
        string folder = Path.Combine(_root, "traces");
        Directory.CreateDirectory(folder);
        // One gzip member per complete JSON line: readers can consume all completed members.
        string path = Path.Combine(folder, _tracePart.ToString("D8") + ".jsonl.gz");
        if (File.Exists(path) && new FileInfo(path).Length >= 4 * 1024 * 1024)
            path = Path.Combine(folder, (++_tracePart).ToString("D8") + ".jsonl.gz");
        // 先完成一整个 gzip 成员再追加，序列化失败时保留此前所有可读轨迹。
        var buffer = _traceBuffer ?? new MemoryStream();
        _traceBuffer = null;
        buffer.SetLength(0);
        using (var gzip = new GZipStream(buffer, System.IO.Compression.CompressionLevel.Fastest, true))
        using (var writer = new StreamWriter(gzip, new UTF8Encoding(false), 16384))
        {
            JsonSerializer.CreateDefault().Serialize(writer, sample);
            writer.WriteLine();
        }
        using (var output = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
            buffer.WriteTo(output);
        if (buffer.Capacity <= 1024 * 1024) _traceBuffer = buffer;
        _tracesWritten++;
        _lastSampleUnixMs = now;
    }

    private static object ReadScene()
    {
        if (!_ready || World.world == null) return null;
        int count = 0, formations = 0, captainless = 0, hosted = 0;
        var cities = new Dictionary<long, List<long>>();
        foreach (Army army in World.world.armies)
        {
            if (army?.data == null || !army.isAlive() || army.isRekt()) continue;
            count++;
            if (ArmyFormationService.Read(army) != null) formations++;
            if (army.getCaptain()?.isAlive() != true) captainless++;
            City registry = ArmyAffiliationService.ReadRegistryCity(army);
            if (registry?.data == null) continue;
            if (army.getCity() != registry) hosted++;
            if (!cities.TryGetValue(registry.data.id, out List<long> armies))
                cities[registry.data.id] = armies = new List<long>();
            armies.Add(army.data.id);
        }
        var shared = new JArray();
        foreach (var city in cities)
            if (city.Value.Count > 1)
                shared.Add(new JObject { ["cityId"] = city.Key, ["armyIds"] = new JArray(city.Value) });
        return new
        {
            liveArmies = count, activeFormations = formations, withoutLivingCaptain = captainless,
            hostedArmies = hosted, sharedRegistryCities = shared
        };
    }

    private static JObject Terrain(ArmyRouteAdapter map, WorldTile centre)
    {
        if (centre == null) return null;
        var rows = new JArray();
        for (int y = centre.y - 4; y <= centre.y + 4; y++)
        {
            var row = new StringBuilder(9);
            for (int x = centre.x - 4; x <= centre.x + 4; x++)
            {
                int id = map.TileAt(x, y);
                row.Append(id >= 0 && map.CanWalk(id) ? '1' : '0');
            }
            rows.Add(row.ToString());
        }
        return new JObject
        {
            ["originX"] = centre.x - 4, ["originY"] = centre.y - 4,
            ["width"] = 9, ["height"] = 9, ["walkableRows"] = rows
        };
    }

    private static JObject CaptainPath(Actor captain)
    {
        var steps = new JArray();
        int remaining = 0;
        if (captain != null)
        {
            int first = Math.Max(0, captain.current_path_index);
            remaining = Math.Max(0, captain.current_path.Count - first);
            for (int i = first; i < captain.current_path.Count && steps.Count < 16; i++)
            {
                WorldTile tile = captain.current_path[i];
                if (tile != null)
                    steps.Add(new JObject { ["tile"] = tile.tile_id, ["x"] = tile.x, ["y"] = tile.y });
            }
        }
        return new JObject
        {
            ["steps"] = steps, ["remaining"] = remaining,
            ["truncated"] = remaining > steps.Count
        };
    }
}
