#if NAMING_RUNTIME_SIM
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chinese_Name.naming;
using Newtonsoft.Json;

// Only game/framework boundaries live here. Resolution, templates, sampling and reload use production code.
public class Asset { public string id; }
public class AssetLibrary<T> where T : Asset
{
    public string id;
    public readonly Dictionary<string, T> dict = new Dictionary<string, T>(StringComparer.Ordinal);
    public virtual void init() { }
    public virtual T get(string key) { return dict.TryGetValue(key, out var asset) ? asset : null; }
    public T add(T asset) { dict[asset.id] = asset; return asset; }
}
public sealed class NameGeneratorAsset : Asset { }
public static class AssetManager
{
    public static readonly AssetLibrary<NameGeneratorAsset> name_generator = new AssetLibrary<NameGeneratorAsset>();
}
public static class CollectionBoundary
{
    public static T GetRandom<T>(this List<T> items)
    {
        return items.Count == 0 ? default(T) : items[UnityEngine.Random.Range(0, items.Count)];
    }
}
namespace UnityEngine
{
    public sealed class TextAsset
    {
        public string name;
        public readonly string text;
        public TextAsset(string value) { text = value; }
    }
    public static class Random
    {
        private static System.Random source = new System.Random(613);
        public static void InitState(int seed) { source = new System.Random(seed); }
        public static int Range(int min, int max) { return max <= min ? min : source.Next(min, max); }
        public static float Range(float min, float max) { return min + (float)source.NextDouble() * (max - min); }
    }
}
namespace NeoModLoader.api.attributes
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HotfixableAttribute : Attribute { }
}
namespace Chinese_Name
{
    public sealed class ModDeclaration { public string FolderPath; }
    public sealed class ModClass
    {
        public static readonly ModClass Instance = new ModClass();
        public readonly Dictionary<string, string> GlobalParameters = new Dictionary<string, string>();
        public static readonly List<string> Warnings = new List<string>();
        public static readonly List<string> Errors = new List<string>();
        private readonly ModDeclaration declaration = new ModDeclaration();
        public ModDeclaration GetDeclaration() { return declaration; }
        public static void LogInfo(string message) { }
        public static void LogWarning(string message) { Warnings.Add(message); }
        public static void LogError(string message) { Errors.Add(message); }
    }
    public static class NameModeSettings
    {
        private static readonly NameStyleSettings settings = new NameStyleSettings();
        public static int Version { get; private set; }
        public static string GetStyle(string race) { return settings.GetStyle(race); }
        public static void SetStyle(string race, string style)
        {
            if (GetStyle(race) == style) return;
            if (!settings.SetStyle(race, style)) throw new ArgumentException("Invalid simulated UI selection");
            Version++;
            NameStyleRuntime.ApplySettings();
        }
    }
}
namespace Chinese_Name.utils
{
    internal static class GeneralUtils
    {
        // Filesystem replacement for the Unity TextAsset boundary; do not implement naming here.
        public static UnityEngine.TextAsset[] LoadAllFrom(string directory)
        {
            if (!Directory.Exists(directory)) return Array.Empty<UnityEngine.TextAsset>();
            return Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
                .Select(path => new UnityEngine.TextAsset(File.ReadAllText(path)) { name = Path.GetFileNameWithoutExtension(path) })
                .ToArray();
        }
        public static List<T> DeserializeAllFromResource<T>(string directory)
        {
            return LoadAllFrom(directory).Select(text => JsonConvert.DeserializeObject<T>(text.text))
                .Where(asset => asset != null).ToList();
        }
    }
}
#endif
