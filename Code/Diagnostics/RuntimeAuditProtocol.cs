using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Chinese_Name.diagnostics
{
    internal sealed class RuntimeAuditRequest
    {
        internal string Command;
        internal long? EntityId;
        internal int Offset;
        internal int Limit;
        internal long Since;
    }

    /// <summary>Local opt-in file protocol. No game API, mutation command, or save access.</summary>
    internal static class RuntimeAuditProtocol
    {
        internal const int Version = 1;
        internal const int MaxRequestBytes = 16384;
        internal const int MaxResponseBytes = 524288;

        internal static bool IsToken(string token)
        {
            if (token == null || token.Length != 32) return false;
            foreach (char c in token)
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
            return true;
        }

        internal static void AtomicJson(string path, object value)
        {
            string text = JsonConvert.SerializeObject(value, Formatting.None);
            if (Encoding.UTF8.GetByteCount(text) > MaxResponseBytes)
                throw new InvalidDataException("response exceeds byte budget");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, text, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // At most one inbox file per pump; consumers cannot request arbitrary code or paths.
        internal static void ProcessNext(string root, string session, int generation,
            bool ready, long now, Func<RuntimeAuditRequest, object> handler)
        {
            string inbox = Path.Combine(root, "inbox");
            if (!Directory.Exists(inbox)) return;
            foreach (string path in Directory.EnumerateFiles(inbox, "*.json"))
            {
                ProcessFile(path, root, session, generation, ready, now, handler);
                break;
            }
        }

        private static void ProcessFile(string path, string root, string session,
            int generation, bool ready, long now, Func<RuntimeAuditRequest, object> handler)
        {
            string token = Path.GetFileNameWithoutExtension(path);
            if (!IsToken(token)) { File.Delete(path); return; }
            string response = Path.Combine(root, "responses", token + ".json");
            if (File.Exists(response)) { File.Delete(path); return; }
            string status = "rejected";
            string error = null;
            object data = null;
            try
            {
                RuntimeAuditRequest request = Parse(path, token, session, generation, now);
                if (!ready) { status = "not_ready"; error = "world or ledger not ready"; }
                else
                {
                    try { data = handler(request); status = "done"; }
                    catch (Exception e) { status = "failed"; error = e.GetType().Name + ": " + e.Message; }
                }
            }
            catch (Exception e) { error = e.GetType().Name + ": " + e.Message; }
            try
            {
                var envelope = new { protocol = Version, token, session, generation, status,
                    completedUnixMs = now, error, data };
                try { AtomicJson(response, envelope); }
                catch (InvalidDataException)
                {
                    AtomicJson(response, new { protocol = Version, token, session, generation,
                        status = "failed", error = "response exceeds byte budget", completedUnixMs = now });
                }
            }
            finally { File.Delete(path); }
        }

        private static RuntimeAuditRequest Parse(string path, string token, string session, int generation, long now)
        {
            if (new FileInfo(path).Length > MaxRequestBytes) throw new InvalidDataException("request too large");
            JObject json;
            using (var reader = new JsonTextReader(new StringReader(File.ReadAllText(path, Encoding.UTF8))))
            { reader.MaxDepth = 8; json = JObject.Load(reader); }
            if (Number(json, "protocol") != Version || (string)json["token"] != token)
                throw new InvalidDataException("protocol or token mismatch");
            if ((string)json["session"] != session || Number(json, "generation") != generation)
                throw new InvalidDataException("session or generation changed; never replay across worlds");
            long deadline = Number(json, "deadlineUnixMs");
            if (deadline <= now || deadline > now + 120000) throw new InvalidDataException("deadline expired or excessive");
            string command = (string)json["command"];
            if (command != "status" && command != "kingdoms" && command != "clans" &&
                command != "decisions" && command != "military-stats" && command != "army-orders" &&
                command != "performance" && command != "military-audit")
                throw new InvalidDataException("command not in read-only whitelist");
            long offset = Number(json, "offset"), limit = Number(json, "limit"), since = Number(json, "since");
            if (offset < 0 || offset > int.MaxValue || limit < 1 || limit > 100 || since < 0)
                throw new InvalidDataException("invalid page bounds");
            long? entity = json["entityId"] == null || json["entityId"].Type == JTokenType.Null
                ? (long?)null : Number(json, "entityId");
            if (entity.HasValue && entity.Value <= 0) throw new InvalidDataException("entityId must be positive");
            if (command == "military-stats" && !entity.HasValue)
                throw new InvalidDataException("military-stats requires entityId");
            return new RuntimeAuditRequest { Command = command, EntityId = entity,
                Offset = (int)offset, Limit = (int)limit, Since = since };
        }

        private static long Number(JObject json, string key)
        {
            if (json[key] == null || json[key].Type != JTokenType.Integer)
                throw new InvalidDataException("integer required: " + key);
            return json[key].Value<long>();
        }
    }

    /// <summary>Bounded deep copy of pure DTO public fields, never invokes business getters.</summary>
    internal sealed class RuntimeAuditSnapshot
    {
        internal JToken Value;
        internal readonly JArray Truncated = new JArray();
        internal readonly JObject CollectionCounts = new JObject();
        internal bool Complete { get { return Truncated.Count == 0; } }
        private int _nodes;
        private const int MaxItems = 128;
        private const int MaxNodes = 5000;

        internal static RuntimeAuditSnapshot Capture(object value)
        {
            var snapshot = new RuntimeAuditSnapshot();
            snapshot.Value = snapshot.Copy(value, "$", 0);
            return snapshot;
        }

        private void Cut(string path, int originalCount)
        {
            if (Truncated.Count < 128)
                Truncated.Add(new JObject { ["path"] = path, ["originalCount"] = originalCount });
        }

        private JToken Copy(object value, string path, int depth)
        {
            if (value == null) return JValue.CreateNull();
            if (++_nodes > MaxNodes || depth > 12) { Cut(path, -1); return JValue.CreateNull(); }
            var type = value.GetType();
            if (type.IsEnum) return new JValue(Convert.ToInt32(value, CultureInfo.InvariantCulture));
            if (type.IsPrimitive || value is decimal) return new JValue(value);
            if (value is string)
            {
                string text = (string)value;
                if (text.Length > 2048) { Cut(path, text.Length); text = text.Substring(0, 2048); }
                return new JValue(text);
            }
            if (value is IDictionary)
            {
                var source = (IDictionary)value; var map = new JObject(); int copied = 0;
                CollectionCounts[path] = source.Count;
                foreach (DictionaryEntry pair in source)
                {
                    if (copied >= MaxItems || _nodes >= MaxNodes) break;
                    string key = Convert.ToString(pair.Key, CultureInfo.InvariantCulture);
                    map[key] = Copy(pair.Value, path + "." + key, depth + 1); copied++;
                }
                if (copied < source.Count) Cut(path, source.Count);
                return map;
            }
            if (value is IEnumerable)
            {
                var array = new JArray(); int count = -1;
                if (value is ICollection) count = ((ICollection)value).Count;
                CollectionCounts[path] = count;
                foreach (object item in (IEnumerable)value)
                {
                    if (array.Count >= MaxItems || _nodes >= MaxNodes) { Cut(path, count); break; }
                    array.Add(Copy(item, path + "[" + array.Count + "]", depth + 1));
                }
                return array;
            }
            var result = new JObject();
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                if (_nodes >= MaxNodes) { Cut(path, -1); break; }
                result[field.Name] = Copy(field.GetValue(value), path + "." + field.Name, depth + 1);
            }
            return result;
        }
    }
}
