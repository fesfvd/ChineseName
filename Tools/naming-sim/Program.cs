#if NAMING_SIM
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chinese_Name.naming;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class Program
{
    private static int checks;
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        try
        {
            string root = Option(args, "--root") ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
            var catalog = NameStyleCatalog.Load(File.ReadAllText(Option(args, "--catalog") ?? Path.Combine(root, "naming/style_catalog.json")));
            var assets = new AssetInventory(root);
            var core = new NameStyleCore(catalog);
            if (args.Contains("--effective"))
            {
                Console.WriteLine(JsonConvert.SerializeObject(Effective(core, catalog, assets), Formatting.Indented));
                return 0;
            }
            TestMigration();
            TestResolution();
            TestShortNames();
            TestCatalog(core, catalog, assets);
            var effective = JObject.FromObject(Effective(core, catalog, assets));
            Check(effective["libraryBindings"].Children().Count() == 12 && effective["shortProfiles"].Children().Count() == 12, "effective has all binding/short profiles");
            var familyExport = effective["profiles"]["human/realistic"]["family"];
            Check(familyExport["templates"].Count() == 2 && (string)familyExport["defaultTemplate"]["format"] == "#家族#", "effective default template separate from weighted templates");
            Check((string)effective["libraryBindings"]["elf/sinicized"]["精灵城名"]["ActualId"] == "精灵城名", "effective bindings include inherited fantasy resources");
            Console.WriteLine("naming-sim: " + checks + " assertions passed; 81 combinations; 8 migrations; 0 failures");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    private static string Option(string[] args, string key)
    {
        int i = Array.IndexOf(args, key);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception("FAIL: " + message);
    }
    private static void TestMigration()
    {
        var defaults = new NameStyleSettings();
        Check(new[] { "human", "elf", "orc", "dwarf" }.All(race => defaults.GetStyle(race) == "realistic"), "approved defaults all realistic");
        for (int mask = 0; mask < 8; mask++)
        {
            bool fantasy = (mask & 1) != 0, sinicized = (mask & 2) != 0, realistic = (mask & 4) != 0;
            var s = NameStyleSettings.Migrate(fantasy, sinicized, realistic);
            Check(s.Human == (fantasy ? "fantasy" : realistic ? "realistic" : "oriental_fantasy"), "human migration " + mask);
            foreach (string race in new[] { "elf", "orc", "dwarf" })
                Check(s.GetStyle(race) == (sinicized ? "sinicized" : realistic ? "realistic" : "fantasy"), "race migration " + mask);
            string json = JsonConvert.SerializeObject(s);
            Check(JsonConvert.SerializeObject(JsonConvert.DeserializeObject<NameStyleSettings>(json)) == json, "migration settings roundtrip " + mask);
        }
    }
    private static void TestResolution()
    {
        var c = NameStyleCatalog.Load(@"{'version':1,'sharedResources':['shared'],'profiles':{
          'elf/realistic':{'fallbackStyle':'fantasy','generators':{'person':{'profileDir':'missing','id':'elf_name'}},'libraries':{'精灵名字':{'resourceId':'empty','fallback':'精灵名字@base'},'shared':{'resourceId':'shared','shared':true}}},
          'elf/fantasy':{'generators':{'person':{'profileDir':'default','id':'elf_name'}},'libraries':{'精灵名字':{'resourceId':'精灵名字@base'}}}}}");
        var core = new NameStyleCore(c);
        c.ResourceOwners["精灵名字@base"] = "elf";
        c.ResourceOwners["empty"] = "elf";
        c.ResourceOwners["人类姓氏"] = "human";
        var ctx = new NameContext("elf", "realistic", "person");
        var g = core.ResolveGenerator(ctx, null, (dir, id) => dir == "default");
        Check(g.Success && g.ActualProfile == "elf/fantasy" && g.FallbackReason.Length > 0, "explicit same-race generator fallback");
        var l = core.ResolveLibrary(ctx, "精灵名字", id => id == "精灵名字@base");
        Check(l.Success && l.RequestedId == "精灵名字" && l.ActualId == "精灵名字@base" && l.FallbackReason.Length > 0, "empty library uses declared fallback");
        Check(!core.ResolveLibrary(ctx, "undeclared", id => true).Success, "undeclared resources fail closed");
        Check(core.ResolveLibrary(ctx, "shared", id => true).Success, "listed shared resource allowed");
        c.Profiles["elf/realistic"].Libraries["精灵名字"].Fallback = "empty";
        var cycle = core.ResolveLibrary(ctx, "精灵名字", id => false);
        Check(!cycle.Success && cycle.FallbackReason.Contains("cycle"), "resource cycle terminates with diagnostic");
        c.Profiles["elf/realistic"].Libraries["精灵名字"].Fallback = "人类姓氏";
        Check(!core.ResolveLibrary(ctx, "精灵名字", id => id == "人类姓氏").Success, "cross-race resource blocked");
        c.Profiles["elf/realistic"].FallbackStyle = "human/fantasy";
        Check(!core.ResolveGenerator(ctx, null, (dir, id) => false).Success, "cross-race profile blocked");
        c.Profiles["elf/realistic"].FallbackStyle = "fantasy";
        c.Profiles["elf/fantasy"].FallbackStyle = "realistic";
        Check(core.ResolveGenerator(ctx, null, (dir, id) => false).FallbackReason.Contains("cycle"), "fallback cycle terminates");
        Check(!core.ResolveGenerator(null).Success, "null context diagnosed");
        Check(!core.ResolveLibrary(ctx, "").Success, "empty library diagnosed");
        var emptyCatalog = NameStyleCatalog.Load("{'version':1,'profiles':{'elf/fantasy':{'libraries':{'精灵名字':{'resourceId':'empty'}}}},'resourceOwners':{'empty':'elf'}}");
        var emptyResult = new NameStyleCore(emptyCatalog).ResolveLibrary(new NameContext("elf", "fantasy", "person"), "精灵名字", id => false);
        Check(!emptyResult.Success && emptyResult.FallbackReason.Contains("empty") && !emptyResult.FallbackReason.Contains("cycle"), "missing leaf is not mislabeled a cycle");
        Check(core.ResolveGenerator(new NameContext("elf", "realistic", "person", 99), null, (dir, id) => dir == "default").Success, "live context revision independent of catalog schema");
        Check(!core.ResolveGenerator(new NameContext("elf", "realistic", "person", -1)).Success, "negative context version fails");
        Check(!core.ResolveGenerator(new NameContext("elf", "sinicized", "person")).Success, "missing profile fails");
    }
    private static void TestShortNames()
    {
        Check(ChineseShortNameRules.CountHan("𠀀王A·") == 2, "Han scalar count includes supplementary plane");
        Check(ChineseShortNameRules.IsSingleHan("𠀀") && !ChineseShortNameRules.IsSingleHan("阿尔") && !ChineseShortNameRules.IsSingleHan("A"), "single-Han filter");
        Check(ChineseShortNameRules.IsValid("李", "白") && ChineseShortNameRules.IsValid("李", "太白"), "one-Han surname 1/2 given");
        Check(ChineseShortNameRules.IsValid("欧阳", "修") && !ChineseShortNameRules.IsValid("欧阳", "太白"), "two-Han surname one given");
        Check(ChineseShortNameRules.IsValid("爱新觉罗", "玄") && !ChineseShortNameRules.IsValid("爱新觉罗", "玄烨"), "long surname preserved plus one exception");
        Check(!ChineseShortNameRules.IsValid("", "白") && !ChineseShortNameRules.IsValid("李", "") && !ChineseShortNameRules.IsValid("李", "白A"), "empty/non-Han rejected");
        Check(ChineseShortNameRules.GetGivenNameLengths(null).Length == 0 && ChineseShortNameRules.GetGivenNameLengths("").Length == 0, "missing inherited surname has no given-name lengths");
        foreach (string inheritedSurname in new[] { "Silverleaf", "银·叶", "银 叶", " Silver leaf " })
        {
            Check(ChineseShortNameRules.GetGivenNameLengths(inheritedSurname).SequenceEqual(new[] { 1 }), "legacy surname permits only one-Han given name: " + inheritedSurname);
            Check(ChineseShortNameRules.IsValid(inheritedSurname, "白") && !ChineseShortNameRules.IsValid(inheritedSurname, "太白") && !ChineseShortNameRules.IsValid(inheritedSurname, "A"), "legacy surname plus single Han compatibility: " + inheritedSurname);
            Check(!ChineseShortNameRules.IsSingleHan(inheritedSurname), "new surname filter still rejects legacy form: " + inheritedSurname);
            Check(ChineseShortNameRules.IsValid(inheritedSurname, "𠀀"), "legacy surname plus supplementary Han given name: " + inheritedSurname);
        }
    }
    private static void TestCatalog(NameStyleCore core, NameStyleCatalog catalog, AssetInventory assets)
    {
        Check(catalog.Profiles.Count == 12, "exactly twelve profiles");
        string[] races = { "human", "elf", "orc", "dwarf" };
        string[][] styles = { new[] { "realistic", "fantasy", "oriental_fantasy" }, new[] { "realistic", "fantasy", "sinicized" } };
        for (int n = 0; n < 81; n++)
        {
            int digits = n;
            var settings = new NameStyleSettings();
            for (int r = 0; r < 4; r++) { settings.SetStyle(races[r], styles[r == 0 ? 0 : 1][digits % 3]); digits /= 3; }
            foreach (string race in races)
            foreach (string kind in NameStyleCore.ObjectKinds)
            {
                var context = new NameContext(race, settings.GetStyle(race), kind);
                var result = core.ResolveGenerator(context, null, assets.GeneratorExists);
                Check(result.Success, n + ":" + context.ProfileKey + ":" + kind + ":" + result.FallbackReason);
                Check(result.ActualProfile.StartsWith(race + "/", StringComparison.Ordinal), "no cross-race profile");
            }
        }
        foreach (var pair in catalog.Profiles)
        {
            string[] key = pair.Key.Split('/');
            foreach (string bookId in catalog.Profiles[key[0] + "/fantasy"].BookGenerators.Keys)
            {
                var context = new NameContext(key[0], key[1], "book");
                var resolved = core.ResolveGenerator(context, bookId, assets.GeneratorExists);
                Check(resolved.Success, pair.Key + " book " + bookId);
                Check(resolved.ActualId.StartsWith(key[0] == "human" ? "book_name_" : key[0] + "_book_name_", StringComparison.Ordinal), "book binds to own race/public ID");
                foreach (string use in NameStyleCore.ExtractLibraryUses(assets.Templates(resolved.Generator).Select(t => t.Format)))
                {
                    Check(resolved.Generator.LibraryUses.Contains(use), "book use declared " + use);
                    Check(core.ResolveLibrary(context, use, assets.LibraryExists).Success, "book library resolves " + use);
                }
            }
            Check(pair.Value.ShortPersonNames == (key[1] == "sinicized"), "short-name scope is three sinicized races only " + pair.Key);
            if (pair.Value.ShortPersonNames)
            {
                var person = core.ResolveGenerator(new NameContext(key[0], key[1], "person")).Generator;
                foreach (string slot in new[] { "surname", "given1", "given2" })
                {
                    Check(person.ParameterLibraries.ContainsKey(slot), "explicit short-name slot " + slot);
                    Check(core.ResolveLibrary(new NameContext(key[0], key[1], "person"), person.ParameterLibraries[slot], assets.LibraryExists).Success, "short-name slot resource " + slot);
                }
            }
            var family = core.ResolveGenerator(new NameContext(key[0], key[1], "family"));
            Check(family.Generator.ParameterLibraries.ContainsKey("family_home"), "family_home declaration " + pair.Key);
            Check(core.ResolveLibrary(new NameContext(key[0], key[1], "family"), pair.Value.FamilyHomeLibrary, assets.LibraryExists).Success, "family home resource " + pair.Key);
            foreach (string kind in NameStyleCore.ObjectKinds)
            {
                var context = new NameContext(key[0], key[1], kind);
                var result = core.ResolveGenerator(context, null, assets.GeneratorExists);
                var templates = assets.Templates(result.Generator);
                var actualUses = NameStyleCore.ExtractLibraryUses(templates.Select(t => t.Format));
                foreach (string use in actualUses)
                    Check(result.Generator.LibraryUses.Contains(use), pair.Key + "/" + kind + " missing declared library use " + use);
                foreach (string use in result.Generator.LibraryUses)
                {
                    Check(!use.Contains("$"), "all dynamic uses expanded explicitly " + use);
                    var lib = core.ResolveLibrary(context, use, assets.LibraryExists);
                    Check(lib.Success, pair.Key + "/" + kind + " unresolved " + use + ":" + lib.FallbackReason);
                }
                if (key[1] == "sinicized" && kind != "person") Check(result.ActualProfile == key[0] + "/fantasy", "sinicized non-person inherits own fantasy");
                if (key[0] == "human" && key[1] == "fantasy") Check(result.Generator.ProfileDir == "W_西幻", "human fantasy all nine objects use W profile");
                if (pair.Key == "human/realistic" && kind == "person")
                    Check(templates.All(t => !t.Format.Contains("主角")), "realistic first generation excludes protagonist branch");
            }
        }
    }
    private static object Effective(NameStyleCore core, NameStyleCatalog catalog, AssetInventory assets)
    {
        var profiles = new SortedDictionary<string, object>(StringComparer.Ordinal);
        var libraryBindings = new SortedDictionary<string, object>(StringComparer.Ordinal);
        var shortProfiles = new SortedDictionary<string, bool>(StringComparer.Ordinal);
        foreach (var p in catalog.Profiles)
        {
            var key = p.Key.Split('/');
            var generators = new SortedDictionary<string, object>(StringComparer.Ordinal);
            var requests = NameStyleCore.ObjectKinds.Select(kind => new KeyValuePair<string, string>(kind, null))
                .Concat(catalog.Profiles[key[0] + "/fantasy"].BookGenerators.Keys.Select(id => new KeyValuePair<string, string>("book", id)));
            foreach (var request in requests)
            {
                string kind = request.Key;
                var ctx = new NameContext(key[0], key[1], kind);
                var resolved = core.ResolveGenerator(ctx, request.Value, assets.GeneratorExists);
                var bindings = new SortedDictionary<string, NameResolution>(StringComparer.Ordinal);
                if (resolved.Success) foreach (string use in resolved.Generator.LibraryUses) bindings[use] = core.ResolveLibrary(ctx, use, assets.LibraryExists);
                generators[request.Value == null ? kind : "book:" + request.Value] = new { resolution = resolved, templates = resolved.Success ? assets.Templates(resolved.Generator) : null, defaultTemplate = resolved.Success ? assets.DefaultTemplate(resolved.Generator) : null, bindings };
            }
            profiles[p.Key] = generators;
            var allLogicalIds = new SortedSet<string>(StringComparer.Ordinal);
            var seenProfiles = new HashSet<string>(StringComparer.Ordinal);
            string current = p.Key;
            while (seenProfiles.Add(current) && catalog.Profiles.TryGetValue(current, out var inherited))
            {
                foreach (string id in inherited.Libraries.Keys) allLogicalIds.Add(id);
                if (string.IsNullOrEmpty(inherited.FallbackStyle)) break;
                current = inherited.FallbackStyle.Contains("/") ? inherited.FallbackStyle : key[0] + "/" + inherited.FallbackStyle;
                if (!current.StartsWith(key[0] + "/", StringComparison.Ordinal)) break;
            }
            var resolvedLibraries = new SortedDictionary<string, NameResolution>(StringComparer.Ordinal);
            foreach (string id in allLogicalIds) resolvedLibraries[id] = core.ResolveLibrary(new NameContext(key[0], key[1], "person"), id, assets.LibraryExists);
            libraryBindings[p.Key] = resolvedLibraries;
            shortProfiles[p.Key] = p.Value.ShortPersonNames;
        }
        return new { version = catalog.Version, profiles, libraryBindings, shortProfiles };
    }
}

internal sealed class AssetInventory
{
    private readonly Dictionary<string, JObject> generators = new Dictionary<string, JObject>(StringComparer.Ordinal);
    private readonly HashSet<string> libraries = new HashSet<string>(StringComparer.Ordinal);
    public AssetInventory(string root)
    {
        foreach (string file in Directory.GetFiles(Path.Combine(root, "name_generators"), "*.json", SearchOption.AllDirectories))
        {
            string dir = new DirectoryInfo(Path.GetDirectoryName(file)).Name;
            foreach (JObject asset in JArray.Parse(File.ReadAllText(file))) generators[dir + "/" + (string)asset["id"]] = asset;
        }
        foreach (string file in Directory.GetFiles(Path.Combine(root, "word_libraries/default"), "*.txt", SearchOption.AllDirectories))
            if (File.ReadLines(file).Any(line => !string.IsNullOrWhiteSpace(line))) libraries.Add(Path.GetFileNameWithoutExtension(file));
    }
    public bool GeneratorExists(string dir, string id) { return generators.ContainsKey(dir + "/" + id); }
    public bool LibraryExists(string id) { return libraries.Contains(id); }
    public List<NameTemplateReference> Templates(GeneratorReference reference)
    {
        if (reference.InlineTemplates != null && reference.InlineTemplates.Count > 0) return reference.InlineTemplates;
        var asset = generators[reference.ProfileDir + "/" + reference.Id];
        return asset["templates"].ToObject<List<NameTemplateReference>>();
    }
    public NameTemplateReference DefaultTemplate(GeneratorReference reference)
    {
        if (reference.InlineTemplates != null && reference.InlineTemplates.Count > 0) return null;
        var token = generators[reference.ProfileDir + "/" + reference.Id]["default_template"];
        return token == null ? null : token.ToObject<NameTemplateReference>();
    }
}
#endif
