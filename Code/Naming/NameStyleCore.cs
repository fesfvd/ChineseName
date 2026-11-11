using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace Chinese_Name.naming
{
    /// <summary>Persisted style IDs. Version describes the settings schema, never the live UI revision.</summary>
    public sealed class NameStyleSettings
    {
        [JsonProperty("version")] public int Version { get; set; } = 1;
        [JsonProperty("human")] public string Human { get; set; } = "realistic";
        [JsonProperty("elf")] public string Elf { get; set; } = "realistic";
        [JsonProperty("orc")] public string Orc { get; set; } = "realistic";
        [JsonProperty("dwarf")] public string Dwarf { get; set; } = "realistic";

        public string GetStyle(string race)
        {
            switch (race)
            {
                case "human": return Human;
                case "elf": return Elf;
                case "orc": return Orc;
                case "dwarf": return Dwarf;
                default: return null;
            }
        }
        public bool SetStyle(string race, string style)
        {
            if (!IsValidStyle(race, style)) return false;
            switch (race)
            {
                case "human": Human = style; break;
                case "elf": Elf = style; break;
                case "orc": Orc = style; break;
                case "dwarf": Dwarf = style; break;
                default: return false;
            }
            return true;
        }
        public static bool IsValidStyle(string race, string style)
        {
            if (race != "human" && race != "elf" && race != "orc" && race != "dwarf") return false;
            return style == "realistic" || style == "fantasy" || style == (race == "human" ? "oriental_fantasy" : "sinicized");
        }
        public static NameStyleSettings Migrate(bool legacyFantasy, bool legacySinicized, bool legacyRealistic)
        {
            string other = legacySinicized ? "sinicized" : legacyRealistic ? "realistic" : "fantasy";
            return new NameStyleSettings
            {
                Human = legacyFantasy ? "fantasy" : legacyRealistic ? "realistic" : "oriental_fantasy",
                Elf = other, Orc = other, Dwarf = other
            };
        }
    }

    public sealed class NameContext
    {
        public string Race { get; private set; }
        public string Style { get; private set; }
        public string ObjectKind { get; private set; }
        public int Version { get; private set; }
        public string ProfileKey { get { return Race + "/" + Style; } }
        public NameContext(string race, string style, string objectKind, int version = 1)
        { Race = race; Style = style; ObjectKind = objectKind; Version = version; }
    }

    public sealed class NameStyleCatalog
    {
        [JsonProperty("version")] public int Version { get; set; } = 1;
        [JsonProperty("profiles")] public Dictionary<string, NameStyleProfile> Profiles { get; set; } = new Dictionary<string, NameStyleProfile>(StringComparer.Ordinal);
        [JsonProperty("sharedResources")] public HashSet<string> SharedResources { get; set; } = new HashSet<string>(StringComparer.Ordinal);
        [JsonProperty("resourceOwners")] public Dictionary<string, string> ResourceOwners { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public static NameStyleCatalog Load(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("Empty naming catalog.", nameof(json));
            var catalog = JsonConvert.DeserializeObject<NameStyleCatalog>(json);
            if (catalog == null || catalog.Version != 1 || catalog.Profiles == null || catalog.SharedResources == null || catalog.ResourceOwners == null)
                throw new ArgumentException("Unsupported or incomplete naming catalog.", nameof(json));
            return catalog;
        }
    }
    public sealed class NameStyleProfile
    {
        [JsonProperty("fallbackStyle")] public string FallbackStyle { get; set; }
        [JsonProperty("generators")] public Dictionary<string, GeneratorReference> Generators { get; set; } = new Dictionary<string, GeneratorReference>(StringComparer.Ordinal);
        [JsonProperty("bookGenerators")] public Dictionary<string, GeneratorReference> BookGenerators { get; set; } = new Dictionary<string, GeneratorReference>(StringComparer.Ordinal);
        [JsonProperty("libraries")] public Dictionary<string, LibraryBinding> Libraries { get; set; } = new Dictionary<string, LibraryBinding>(StringComparer.Ordinal);
        [JsonProperty("shortPersonNames")] public bool ShortPersonNames { get; set; }
        [JsonProperty("familyHomeLibrary")] public string FamilyHomeLibrary { get; set; }
    }
    public sealed class GeneratorReference
    {
        [JsonProperty("profileDir")] public string ProfileDir { get; set; }
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("inlineTemplates")] public List<NameTemplateReference> InlineTemplates { get; set; }
        [JsonProperty("libraryUses")] public List<string> LibraryUses { get; set; } = new List<string>();
        [JsonProperty("parameterLibraries")] public Dictionary<string, string> ParameterLibraries { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
    }
    public sealed class NameTemplateReference
    {
        [JsonProperty("format")] public string Format { get; set; }
        [JsonProperty("weight")] public float Weight { get; set; } = 1;
    }
    public sealed class LibraryBinding
    {
        [JsonProperty("resourceId")] public string ResourceId { get; set; }
        [JsonProperty("fallback")] public string Fallback { get; set; }
        [JsonProperty("shared")] public bool Shared { get; set; }
        [JsonProperty("reason")] public string Reason { get; set; }
    }
    public sealed class NameResolution
    {
        public bool Success { get; set; }
        public string RequestedId { get; set; }
        public string ActualId { get; set; }
        public string RequestedProfile { get; set; }
        public string ActualProfile { get; set; }
        public string FallbackReason { get; set; } = "";
        public GeneratorReference Generator { get; set; }
        public LibraryBinding Binding { get; set; }
    }

    /// <summary>Pure explicit resolver. Existence probes must reject empty resources, not just missing files.</summary>
    public sealed class NameStyleCore
    {
        public static readonly string[] ObjectKinds = { "person", "city", "kingdom", "culture", "religion", "language", "subspecies", "clan", "family" };
        private readonly NameStyleCatalog catalog;
        public NameStyleCatalog Catalog { get { return catalog; } }
        public NameStyleCore(NameStyleCatalog catalog) { this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog)); }

        public NameResolution ResolveGenerator(NameContext context, string generatorId = null, Func<string, string, bool> generatorExists = null)
        {
            var result = Start(context, generatorId ?? (context == null ? null : context.ObjectKind));
            if (!Valid(context, result)) return result;
            string profileKey = context.ProfileKey;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (seen.Add(profileKey))
            {
                NameStyleProfile profile;
                if (!catalog.Profiles.TryGetValue(profileKey, out profile) || profile == null) return Fail(result, "missing profile " + profileKey);
                GeneratorReference reference = null;
                if (context.ObjectKind == "book" && !string.IsNullOrEmpty(generatorId))
                    profile.BookGenerators.TryGetValue(generatorId, out reference);
                else if (profile.Generators != null) profile.Generators.TryGetValue(context.ObjectKind, out reference);
                if (reference != null)
                {
                    bool idMatches = context.ObjectKind == "book" || string.IsNullOrEmpty(generatorId) || generatorId == reference.Id;
                    if (!idMatches) return Fail(result, "generator does not belong to requested object " + generatorId);
                    if (!GeneratorOwned(context.Race, reference.Id)) return Fail(result, "cross-race generator " + reference.Id);
                    bool inline = reference.InlineTemplates != null && reference.InlineTemplates.Count > 0;
                    if (!string.IsNullOrEmpty(reference.Id) && !string.IsNullOrEmpty(reference.ProfileDir) &&
                        (inline || generatorExists == null || generatorExists(reference.ProfileDir, reference.Id)))
                    {
                        result.Success = true; result.ActualId = reference.Id; result.ActualProfile = profileKey; result.Generator = reference;
                        return result;
                    }
                    Note(result, "missing generator " + reference.ProfileDir + "/" + reference.Id);
                }
                else Note(result, "undeclared generator " + (generatorId ?? context.ObjectKind));
                if (!NextProfile(context, profileKey, profile.FallbackStyle, result, out profileKey)) return result;
            }
            return Fail(result, "profile fallback cycle " + profileKey);
        }

        public NameResolution ResolveLibrary(NameContext context, string logicalId, Func<string, bool> resourceExists = null)
        {
            var result = Start(context, logicalId);
            if (!Valid(context, result) || string.IsNullOrEmpty(logicalId)) return Fail(result, "empty library/context");
            string profileKey = context.ProfileKey;
            var seenProfiles = new HashSet<string>(StringComparer.Ordinal);
            while (seenProfiles.Add(profileKey))
            {
                NameStyleProfile profile;
                if (!catalog.Profiles.TryGetValue(profileKey, out profile) || profile == null) return Fail(result, "missing profile " + profileKey);
                LibraryBinding binding;
                if (profile.Libraries != null && profile.Libraries.TryGetValue(logicalId, out binding) && binding != null)
                {
                    string candidate = binding.ResourceId;
                    var seenResources = new HashSet<string>(StringComparer.Ordinal);
                    bool resourceCycle = false;
                    while (!string.IsNullOrEmpty(candidate))
                    {
                        if (!seenResources.Add(candidate)) { resourceCycle = true; break; }
                        if (!ResourceOwned(context.Race, candidate, binding.Shared)) return Fail(result, "cross-race or undeclared resource " + candidate);
                        if (resourceExists == null || resourceExists(candidate))
                        {
                            result.Success = true; result.ActualId = candidate; result.ActualProfile = profileKey; result.Binding = binding;
                            if (!string.IsNullOrEmpty(binding.Reason)) Note(result, binding.Reason);
                            return result;
                        }
                        Note(result, "missing or empty resource " + candidate);
                        string fallback = binding.Fallback;
                        if (string.IsNullOrEmpty(fallback)) break;
                        LibraryBinding next;
                        if (profile.Libraries.TryGetValue(fallback, out next) && next != null && fallback != logicalId)
                        { binding = next; candidate = binding.ResourceId; }
                        else { candidate = fallback; binding = new LibraryBinding { ResourceId = fallback, Shared = binding.Shared }; }
                    }
                    if (resourceCycle) Note(result, "resource fallback cycle " + candidate);
                }
                else Note(result, "undeclared library " + logicalId);
                if (!NextProfile(context, profileKey, profile.FallbackStyle, result, out profileKey)) return result;
            }
            return Fail(result, "profile fallback cycle " + profileKey);
        }
        private bool ResourceOwned(string race, string id, bool shared)
        {
            string owner;
            if (catalog.ResourceOwners.TryGetValue(id, out owner)) return owner == race || (owner == "shared" && shared && catalog.SharedResources.Contains(id));
            return shared && catalog.SharedResources.Contains(id);
        }
        private static bool GeneratorOwned(string race, string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            foreach (string owner in new[] { "human", "elf", "orc", "dwarf" })
                if (id.StartsWith(owner + "_", StringComparison.Ordinal)) return owner == race;
            return id == "family_name" || id.StartsWith("book_name_", StringComparison.Ordinal);
        }
        private static NameResolution Start(NameContext context, string id)
        { return new NameResolution { RequestedId = id, RequestedProfile = context == null ? null : context.ProfileKey }; }
        private bool Valid(NameContext context, NameResolution result)
        {
            if (context == null || context.Version < 0 || !NameStyleSettings.IsValidStyle(context.Race, context.Style) ||
                (context.ObjectKind != "book" && Array.IndexOf(ObjectKinds, context.ObjectKind) < 0))
            { Fail(result, "invalid context/version"); return false; }
            return true;
        }
        private static bool NextProfile(NameContext context, string current, string fallback, NameResolution result, out string next)
        {
            next = null;
            if (string.IsNullOrEmpty(fallback)) { Fail(result, "no declared fallback in " + current); return false; }
            next = fallback.Contains("/") ? fallback : context.Race + "/" + fallback;
            if (!next.StartsWith(context.Race + "/", StringComparison.Ordinal)) { Fail(result, "cross-race profile " + next); return false; }
            Note(result, "profile fallback " + current + " -> " + next);
            return true;
        }
        private static NameResolution Fail(NameResolution result, string reason) { Note(result, reason); return result; }
        private static void Note(NameResolution result, string reason)
        { result.FallbackReason = string.IsNullOrEmpty(result.FallbackReason) ? reason : result.FallbackReason + "; " + reason; }

        /// <summary>Library patterns, preserving $parameter$ placeholders for the catalog's explicit expansion contract.</summary>
        public static List<string> ExtractLibraryUses(IEnumerable<string> formats)
        {
            var uses = new SortedSet<string>(StringComparer.Ordinal);
            if (formats != null) foreach (string format in formats)
                foreach (Match match in Regex.Matches(format ?? "", @"[\{<]([^{}<>]+)[\}>]"))
                    uses.Add(match.Groups[1].Value.Split(':')[0]);
            return uses.ToList();
        }
    }

    public static class ChineseShortNameRules
    {
        public static int CountHan(string text)
        {
            int count = 0;
            if (text == null) return count;
            for (int i = 0; i < text.Length; i++)
            {
                int scalar = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                { scalar = char.ConvertToUtf32(text[i], text[i + 1]); i++; }
                if (IsHan(scalar)) count++;
            }
            return count;
        }
        public static bool IsSingleHan(string text) { return AllHan(text) && CountHan(text) == 1; }
        public static int[] GetGivenNameLengths(string surname)
        {
            if (string.IsNullOrEmpty(surname)) return Array.Empty<int>();
            // Inherited surnames retain their complete spelling; new surnames use IsSingleHan.
            return AllHan(surname) && CountHan(surname) == 1 ? new[] { 1, 2 } : new[] { 1 };
        }
        public static bool IsValid(string surname, string givenName)
        { return !string.IsNullOrEmpty(surname) && AllHan(givenName) && Array.IndexOf(GetGivenNameLengths(surname), CountHan(givenName)) >= 0; }
        private static bool AllHan(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                int scalar = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                { scalar = char.ConvertToUtf32(text[i], text[i + 1]); i++; }
                if (!IsHan(scalar)) return false;
            }
            return true;
        }
        private static bool IsHan(int scalar)
        { return (scalar >= 0x3400 && scalar <= 0x4DBF) || (scalar >= 0x4E00 && scalar <= 0x9FFF) || (scalar >= 0xF900 && scalar <= 0xFAFF) || (scalar >= 0x20000 && scalar <= 0x2FA1F) || (scalar >= 0x30000 && scalar <= 0x323AF); }
    }
}
