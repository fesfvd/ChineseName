#if NAMING_RUNTIME_SIM
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Chinese_Name;
using Chinese_Name.constants;
using Chinese_Name.naming;

internal static class Program
{
    private static readonly string[] Races = { "human", "elf", "orc", "dwarf" };
    private static NameStyleCatalog catalog;
    private static int assertions;
    private static int failures;
    private static int generated;
    private static int cases;

    // dotnet run --project Tools/naming-runtime-sim/NamingRuntimeSim.csproj -- --root <mod root>
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        try
        {
            int rootArg = Array.IndexOf(args, "--root");
            string root = rootArg >= 0 && rootArg + 1 < args.Length ? args[rootArg + 1]
                : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
            if (!File.Exists(Path.Combine(root, "naming/style_catalog.json")))
                throw new ArgumentException("Pass --root pointing to a mod root with naming/style_catalog.json");
            ModClass.Instance.GetDeclaration().FolderPath = Path.GetFullPath(root);
            catalog = NameStyleCatalog.Load(File.ReadAllText(Path.Combine(root, "naming/style_catalog.json")));
            Load();
            // 抽查样本要在跑「失败路径」用例之前生成：那些用例会往词库里塞假词、删真资源，
            // 跑完再抽样，抽到的是被污染的词库。
            string samplePath = Option(args, "--sample");
            if (!string.IsNullOrEmpty(samplePath)) DumpSamples(samplePath);
            Run("real files / initialization", TestLoadedFiles);
            Run("81 combinations / all object kinds / authors", TestCombinations);
            Run("sinicized non-person fantasy sources", TestNonPersonSources);
            Run("inherited surnames", TestSurnames);
            Run("empty candidates / failures", TestFailures);
            Run("reload invalidates runtime caches", TestReload);
            Console.WriteLine("naming-runtime-sim: " + cases + " cases; " + assertions + " assertions; "
                + generated + " production Generate calls; " + failures + " failures");
            return failures == 0 ? 0 : 1;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    private static void Load()
    {
        WordLibraryManager.Instance.init();
        CN_NameGeneratorLibrary.Instance.init();
        NameStyleRuntime.Initialize();
    }
    private static void Run(string name, Action test)
    {
        cases++;
        int before = failures;
        try { test(); }
        catch (Exception error) { failures++; Console.Error.WriteLine("FAIL " + name + ": " + error); }
        Console.WriteLine((failures == before ? "PASS " : "FAIL ") + name);
    }
    private static void Check(bool condition, string message)
    {
        assertions++;
        if (condition) return;
        failures++;
        if (failures <= 35) Console.Error.WriteLine("FAIL " + message);
        if (failures == 36) Console.Error.WriteLine("Further individual failures suppressed; case summaries still follow.");
    }
    private static string Option(string[] args, string key)
    {
        int i = Array.IndexOf(args, key);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>把组合号（0–80）摊成四族的档位：human 先、其余三族依次，每族三档。</summary>
    private static void ApplyStyles(int pCombo)
    {
        int digits = pCombo;
        foreach (string race in Races)
        {
            int selected = digits % 3; digits /= 3;
            NameModeSettings.SetStyle(race, selected == 0 ? "realistic" : selected == 1 ? "fantasy"
                : race == "human" ? "oriental_fantasy" : "sinicized");
        }
    }

    /// <summary>
    /// 抽查用的成稿：不判定，只把实际生成的名称摊开给人看。
    /// 分三段——12 组「族 × 档」的各类对象成稿（真正要读的部分）、81 组合下的四族人名
    /// （同族同档在各组合里必须逐字相同，用来证明四族互不串味）、自动挑出的可疑行。
    /// 随机流按 (组合, 族, 类目, 序号) 定种，重跑同参数必得同一批名字。
    /// </summary>
    private static void DumpSamples(string pPath)
    {
        const int perCell = 6;
        var report = new List<string>();
        var suspects = new List<string>();

        report.Add("# 四族命名风格抽查（81 组合 × 9 类对象）");
        report.Add("");
        report.Add("生成参数固定：姓氏「欧阳」、作者「作者甲」、故乡「故乡甲」；同一格内随机流按"
            + " (组合, 族, 类目, 序号) 定种，重跑结果逐字一致。");
        report.Add("");

        // ---- 一、12 组「族 × 档」的成稿
        report.Add("## 一、十二组「族 × 档」成稿（每组每类 6 个）");
        report.Add("");
        var pairs = new List<KeyValuePair<string, string>>();
        foreach (string race in Races)
            foreach (string style in new[] { "realistic", "fantasy", race == "human" ? "oriental_fantasy" : "sinicized" })
                pairs.Add(new KeyValuePair<string, string>(race, style));

        foreach (var pair in pairs)
        {
            NameModeSettings.SetStyle(pair.Key, pair.Value);
            report.Add("### " + pair.Key + " / " + pair.Value);
            report.Add("");
            foreach (string kind in NameStyleCore.ObjectKinds.Concat(new[] { "book" }))
            {
                var names = SampleNames(pair.Key, kind, perCell, suspects);
                report.Add("- **" + KindLabel(kind) + "**：" + string.Join("、", names));
            }
            report.Add("");
        }

        // ---- 二、81 组合下四族人名的一致性
        report.Add("## 二、八十一组合：四族人名（每格 3 个）");
        report.Add("");
        report.Add("同一族的同一档，在所有组合里必须是同一串字；不同组合之间只有该族自己的档位能影响它。");
        report.Add("");
        for (int combo = 0; combo < 81; combo++)
        {
            ApplyStyles(combo);
            var cells = new List<string>();
            foreach (string race in Races)
                cells.Add(race + "(" + NameModeSettings.GetStyle(race) + ") "
                    + string.Join("、", SampleNames(race, "person", 3, suspects)));
            report.Add("- 组合 " + combo + "：" + string.Join("　|　", cells));
        }
        report.Add("");

        // ---- 三、可疑行
        report.Add("## 三、自动挑出的可疑行");
        report.Add("");
        if (suspects.Count == 0) report.Add("- 无：没有模板残留、没有空名。");
        else for (int i = 0; i < suspects.Count; i++) report.Add("- " + suspects[i]);
        report.Add("");

        File.WriteAllText(pPath, string.Join(Environment.NewLine, report.ToArray()),
            new System.Text.UTF8Encoding(false));
        Console.WriteLine("samples: " + pPath + " (" + suspects.Count + " suspects)");
    }

    private static string KindLabel(string pKind)
    {
        switch (pKind)
        {
            case "person": return "人";
            case "city": return "城";
            case "kingdom": return "国";
            case "culture": return "文化";
            case "religion": return "宗教";
            case "language": return "语言";
            case "subspecies": return "亚种";
            case "clan": return "氏族";
            case "family": return "家族";
            default: return "书";
        }
    }

    /// <summary>
    /// 抽查用的定种：只跟「族 + 档 + 类目 + 序号」有关，与组合号无关。
    /// 这样同一族同一档在 81 个组合里必须抽出逐字相同的名字——不同组合之间只有该族
    /// 自己的档位能影响它；串味会立刻在样本里露出来。
    /// 用 FNV-1a 而不是 string.GetHashCode：后者在 .NET Core 每次进程启动都换盐。
    /// </summary>
    private static int SeedFor(string pRace, string pStyle, string pKind, int pIndex)
    {
        unchecked
        {
            uint hash = 2166136261u;
            string key = pRace + "|" + pStyle + "|" + pKind;
            for (int i = 0; i < key.Length; i++) { hash ^= key[i]; hash *= 16777619u; }
            hash ^= (uint)pIndex * 2654435761u;
            return (int)(hash & 0x7FFFFFFF);
        }
    }

    private static List<string> SampleNames(string pRace, string pKind, int pCount, List<string> pSuspects)
    {
        var names = new List<string>();
        string style = NameModeSettings.GetStyle(pRace);
        // 与生产同一条取档规则：人名走本档 profile，其余（含书籍）走 Effective——
        // 三族的「中式西幻」在非人名对象上显式复用本族幻想方案，本档 profile 里没有书籍表。
        var profile = pKind == "person" ? catalog.Profiles[pRace + "/" + style] : Effective(pRace, style);
        // 书籍的查表键是原版模板 id（BookTypeAsset.name_template），catalog 里是 key → id 的别名映射；
        // 生产侧 BookNamePatch 传的就是 key。这里若用 reference.Id 去查，key ≠ id 时必然落空
        // （写实档 key=book_name_love_story、id=book_name_love_story_plain 即属此类）。
        GeneratorReference reference;
        string lookupId;
        if (pKind == "book")
        {
            KeyValuePair<string, GeneratorReference> pair = profile.BookGenerators.First();
            reference = pair.Value;
            lookupId = pair.Key;
        }
        else
        {
            reference = profile.Generators[pKind];
            lookupId = reference.Id;
        }
        var generator = NameStyleRuntime.GetGenerator(pRace, pKind, lookupId, out var context);
        if (generator == null)
        {
            names.Add("（无生成器）");
            pSuspects.Add(pRace + "/" + style + "/" + pKind + " 取不到生成器");
            return names;
        }

        for (int i = 0; i < pCount; i++)
        {
            UnityEngine.Random.InitState(SeedFor(pRace, style, pKind, i));
            var parameters = Parameters();
            // 人物样本不塞外来姓氏：让本族姓氏池自己出姓，才看得出「会不会冒出欧阳」。
            if (pKind == "person") parameters.Remove(DataS.family_name_in_template);
            if (pKind == "family")
            {
                string home = NameStyleRuntime.GetParameterWord(context, "family_home");
                if (!string.IsNullOrEmpty(home)) parameters["family_home"] = home;
            }

            string name = Generate(generator, context, parameters);
            names.Add(name);
            string surname;
            parameters.TryGetValue(DataS.family_name_in_template, out surname);
            if (string.IsNullOrWhiteSpace(name) || name == "NO_NAME")
                pSuspects.Add(pRace + "/" + style + "/" + pKind + " 生成失败：空名或 NO_NAME");
            else if (name.IndexOf('#') >= 0 || name.IndexOf('$') >= 0 || name.IndexOf('<') >= 0)
                pSuspects.Add(pRace + "/" + style + "/" + pKind + " 模板残留：" + name);
            else if (pKind == "person" && profile.ShortPersonNames && !string.IsNullOrEmpty(surname)
                     && !name.StartsWith(surname, StringComparison.Ordinal))
                pSuspects.Add(pRace + "/" + style + "/" + pKind + " 姓氏未落在名字上：" + surname + " / " + name);
            else if (pKind == "person" && profile.ShortPersonNames && !string.IsNullOrEmpty(surname)
                     && !InSurnamePool(reference, context, surname))
                pSuspects.Add(pRace + "/" + style + "/" + pKind + " 姓氏不在本族池：" + surname + " / " + name);
        }

        return names;
    }

    /// <summary>人物姓氏必须出自本档声明的姓氏池——不是人类的百家姓，也不是别的族。</summary>
    private static bool InSurnamePool(GeneratorReference pReference, NameContext pContext, string pSurname)
    {
        if (pReference.ParameterLibraries == null) return false;
        string logical;
        if (!pReference.ParameterLibraries.TryGetValue("surname", out logical)) return false;
        string resource = NameStyleRuntime.ResolveLibrary(pContext, logical);
        if (string.IsNullOrEmpty(resource)) return false;
        if (!WordLibraryManager.Instance.dict.TryGetValue(resource, out var asset)) return false;
        return asset.words.Contains(pSurname);
    }
    private static void TestLoadedFiles()
    {
        Check(catalog.Profiles.Count == 12, "twelve real profiles");
        Check(WordLibraryManager.Instance.dict.Count > 400, "actual words loaded recursively");
        Check(CN_NameGeneratorLibrary.Instance.dict.Count > 100, "actual default generators loaded");
        Check(ModClass.Errors.Count == 0, "production loader logged no errors");
        foreach (var pair in catalog.Profiles.Where(profile => profile.Value.ShortPersonNames))
        {
            var person = pair.Value.Generators["person"];
            foreach (string slot in new[] { "surname", "given1", "given2" })
                Check(person.ParameterLibraries.TryGetValue(slot, out string logical) && !string.IsNullOrEmpty(logical),
                    pair.Key + " enabled short-name profile declares slot " + slot);
        }
        foreach (var request in new[]
        {
            (Race: "civ_cat", Kind: "person", Id: "civ_cat_name"),
            (Race: "animal", Kind: "person", Id: "animal_name"),
            (Race: "nonhuman_subspecies", Kind: "subspecies", Id: "nonhuman_subspecies")
        })
        {
            var native = CN_NameGeneratorLibrary.Get(request.Id);
            if (native == null)
            {
                native = new CN_NameGeneratorAsset { id = request.Id };
                native.templates.Add(CN_NameTemplate.Create("#unknown-race-preserved#", 1));
                CN_NameGeneratorLibrary.Submit(native);
            }
            var generator = NameStyleRuntime.GetGenerator(request.Race, request.Kind, request.Id, out var context);
            Check(context == null, request.Race + " unknown race has no four-race context");
            Check(ReferenceEquals(generator, native), request.Race + " unknown race retains default registered generator");
            Check(!string.IsNullOrWhiteSpace(Generate(generator, context, Parameters())), request.Race + " null-context Generate path works");
            Check(NameStyleRuntime.GetGenerator(request.Race, request.Kind, "missing_unknown_asset", out var missingContext) == null
                && missingContext == null, request.Race + " absent unknown generator fails without foreign context");
        }
    }
    private static NameStyleProfile Effective(string race, string style)
    {
        return catalog.Profiles[race + "/" + (style == "sinicized" ? "fantasy" : style)];
    }
    private static Dictionary<string, string> Parameters()
    {
        return new Dictionary<string, string>
        {
            [DataS.family_name_in_template] = "欧阳", ["author"] = "作者甲", ["author_clan"] = "作者氏族",
            ["author_kingdom"] = "作者国", ["author_city"] = "作者城", ["family_home"] = "故乡甲",
            ["founder_family_name"] = "欧阳", ["founder_home"] = "故乡甲", ["race"] = "human", ["locale"] = "cz",
            ["city"] = "故乡甲", ["kingdom"] = "作者国", ["culture"] = "作者文化", ["king"] = "君主甲",
            ["id"] = "1", ["type"] = "history", ["material"] = "木", ["plot"] = "故事", ["天干地支纪年"] = "甲子"
        };
    }
    private static string Generate(CN_NameGeneratorAsset generator, NameContext context, Dictionary<string, string> parameters)
    {
        generated++;
        return NameStyleRuntime.Generate(generator, parameters, context);
    }
    private static void TestCombinations()
    {
        for (int combo = 0; combo < 81; combo++)
        {
            ApplyStyles(combo);
            foreach (string race in Races)
            {
                string style = NameModeSettings.GetStyle(race);
                foreach (string kind in NameStyleCore.ObjectKinds)
                {
                    var profile = kind == "person" ? catalog.Profiles[race + "/" + style] : Effective(race, style);
                    var reference = profile.Generators[kind];
                    var generator = NameStyleRuntime.GetGenerator(race, kind, reference.Id, out var context);
                    string label = combo + ":" + race + "/" + style + "/" + kind;
                    Check(generator != null, label + " GetGenerator");
                    Check(context.Race == race && context.Style == style && context.ObjectKind == kind
                        && context.Version == NameModeSettings.Version, label + " full live context");
                    if (generator == null) continue;
                    if (reference.InlineTemplates == null || reference.InlineTemplates.Count == 0)
                        Check(ReferenceEquals(generator, CN_NameGeneratorLibrary.GetProfile(reference.ProfileDir, reference.Id)), label + " source asset");
                    for (int sample = 0; sample < 3; sample++)
                    {
                        var parameters = Parameters();
                        string name = Generate(generator, context, parameters);
                        Check(!string.IsNullOrWhiteSpace(name) && name != "NO_NAME", label + " generate " + sample);
                        Check(parameters[DataS.family_name_in_template] == "欧阳", label + " surname parameter unchanged");
                        if (kind == "person") Check(name.Contains("欧阳", StringComparison.Ordinal), label + " inherited surname retained");
                    }
                    if (kind == "family")
                    {
                        string home = NameStyleRuntime.GetParameterWord(context, "family_home");
                        string logical = reference.ParameterLibraries["family_home"];
                        string resource = NameStyleRuntime.ResolveLibrary(context, logical);
                        Check(!string.IsNullOrWhiteSpace(home) && WordLibraryManager.Instance.dict[resource].words.Contains(home), label + " family home from bound library");
                        var parameters = Parameters(); parameters["family_home"] = home;
                        Check(!string.IsNullOrWhiteSpace(Generate(generator, context, parameters)), label + " generated with runtime home");
                    }
                }
                // Both public and race-qualified book aliases must carry the author's race/style context.
                foreach (var pair in Effective(race, style).BookGenerators)
                {
                    var generator = NameStyleRuntime.GetGenerator(race, "book", pair.Key, out var context);
                    string label = combo + ":" + race + "/" + style + "/" + pair.Key;
                    Check(generator != null && context.Race == race && context.Style == style && context.ObjectKind == "book", label + " author context");
                    if (generator == null) continue;
                    Check(ReferenceEquals(generator, CN_NameGeneratorLibrary.GetProfile(pair.Value.ProfileDir, pair.Value.Id)), label + " author source");
                    var parameters = Parameters();
                    Check(!string.IsNullOrWhiteSpace(Generate(generator, context, parameters)), label + " generation");
                    Check(parameters["author"] == "作者甲", label + " author retained");
                }
            }
        }
        // Exercise every author-bearing production template directly, not just a lucky weighted sample.
        foreach (string race in Races)
        {
            foreach (string style in new[] { "realistic", "fantasy", race == "human" ? "oriental_fantasy" : "sinicized" })
            {
                NameModeSettings.SetStyle(race, style);
                foreach (var book in Effective(race, style).BookGenerators)
                {
                    var generator = NameStyleRuntime.GetGenerator(race, "book", book.Key, out var context);
                    foreach (var template in generator.templates.Where(t => t.raw_format.Contains("$author$")))
                    {
                        string title = template.GenerateName(Parameters(), context);
                        Check(title.Contains("作者甲", StringComparison.Ordinal), race + "/" + style + " actual author slot " + template.raw_format);
                    }
                }
            }
        }
    }
    private static void TestNonPersonSources()
    {
        foreach (string race in Races.Skip(1))
        {
            foreach (var kind in NameStyleCore.ObjectKinds.Where(k => k != "person").Concat(new[] { "book" }))
            {
                var references = kind == "book" ? catalog.Profiles[race + "/fantasy"].BookGenerators
                    : new Dictionary<string, GeneratorReference> { [kind] = catalog.Profiles[race + "/fantasy"].Generators[kind] };
                foreach (var pair in references)
                {
                    string id = kind == "book" ? pair.Key : pair.Value.Id;
                    NameModeSettings.SetStyle(race, "fantasy");
                    var fantasy = NameStyleRuntime.GetGenerator(race, kind, id, out var fContext);
                    NameModeSettings.SetStyle(race, "sinicized");
                    var sinicized = NameStyleRuntime.GetGenerator(race, kind, id, out var sContext);
                    Check(ReferenceEquals(fantasy, sinicized), race + "/" + kind + " sinicized uses exact fantasy asset");
                    foreach (string logical in pair.Value.LibraryUses.Where(id2 => !id2.Contains("$")))
                        Check(NameStyleRuntime.ResolveLibrary(fContext, logical) == NameStyleRuntime.ResolveLibrary(sContext, logical), race + "/" + kind + " source " + logical);
                    UnityEngine.Random.InitState(8421);
                    string expected = Generate(fantasy, fContext, Parameters());
                    UnityEngine.Random.InitState(8421);
                    Check(Generate(sinicized, sContext, Parameters()) == expected, race + "/" + kind + " equal generated output with same random stream");
                }
            }
        }
    }
    private static void TestSurnames()
    {
        foreach (string race in Races.Skip(1))
        {
            NameModeSettings.SetStyle(race, "sinicized");
            var generator = NameStyleRuntime.GetGenerator(race, "person", race + "_name", out var context);
            foreach (string surname in new[] { "李", "欧阳", "爱新觉罗", "阿尔·法", "Silverleaf", "银 叶", "𠀀" })
                for (int sample = 0; sample < 12; sample++)
                {
                    var parameters = Parameters(); parameters[DataS.family_name_in_template] = surname;
                    string name = Generate(generator, context, parameters);
                    Check(parameters[DataS.family_name_in_template] == surname, race + " exact surname parameter " + surname);
                    Check(name.StartsWith(surname, StringComparison.Ordinal) && name.Length > surname.Length, race + " surname kept " + surname + " actual=" + name);
                    if (name.Length <= surname.Length) continue;
                    string given = name.Substring(surname.Length);
                    Check(ChineseShortNameRules.IsValid(surname, given), race + " short given rule " + surname + "/" + given);
                    if (ChineseShortNameRules.IsSingleHan(surname)) Check(ChineseShortNameRules.CountHan(name) == 2 || ChineseShortNameRules.CountHan(name) == 3, race + " single surname total 2/3");
                    else Check(ChineseShortNameRules.CountHan(given) == 1, race + " compound/legacy surname plus one Han");
                }
            for (int sample = 0; sample < 30; sample++)
            {
                var parameters = Parameters(); parameters[DataS.family_name_in_template] = "";
                string name = Generate(generator, context, parameters);
                string surname = parameters[DataS.family_name_in_template];
                Check(ChineseShortNameRules.IsSingleHan(surname), race + " new surname is exactly one Han");
                Check(name.StartsWith(surname, StringComparison.Ordinal) &&
                    (ChineseShortNameRules.CountHan(name) == 2 || ChineseShortNameRules.CountHan(name) == 3), race + " new short name total 2/3");
            }
        }
    }
    private static void TestFailures()
    {
        NameModeSettings.SetStyle("elf", "sinicized");
        var generator = NameStyleRuntime.GetGenerator("elf", "person", "elf_name", out var context);
        var reference = catalog.Profiles["elf/sinicized"].Generators["person"];
        string given1 = NameStyleRuntime.ResolveLibrary(context, reference.ParameterLibraries["given1"]);
        string given2 = NameStyleRuntime.ResolveLibrary(context, reference.ParameterLibraries["given2"]);
        var first = WordLibraryManager.Instance.dict[given1];
        var second = WordLibraryManager.Instance.dict[given2];
        try
        {
            WordLibraryManager.Submit(given1, new List<string> { "A", "甲乙丙", " " });
            WordLibraryManager.Submit(given2, new List<string> { "A", "甲乙丙", " " });
            NameStyleRuntime.Initialize();
            generator = NameStyleRuntime.GetGenerator("elf", "person", "elf_name", out context);
            var parameters = Parameters();
            Check(Generate(generator, context, parameters) == "", "empty suitable candidates fail closed");
            Check(parameters[DataS.family_name_in_template] == "欧阳", "empty candidates preserve surname");
            WordLibraryManager.Submit(given1, new List<string>());
            NameStyleRuntime.Initialize();
            Check(!WordLibraryManager.HasWords(given1), "zero-entry library rejected by production existence probe");
            Check(NameStyleRuntime.ResolveLibrary(context, reference.ParameterLibraries["given1"]) == null,
                "zero-entry required library fails resolution");
            Check(WordLibraryManager.GetRandomWord(reference.ParameterLibraries["given1"], context) == "",
                "zero-entry required library never sampled");
        }
        finally { WordLibraryManager.Instance.dict[given1] = first; WordLibraryManager.Instance.dict[given2] = second; NameStyleRuntime.Initialize(); }
        Check(NameStyleRuntime.GetGenerator("elf", "person", "human_name", out _) == null, "cross-race request fails");
        Check(NameStyleRuntime.GetGenerator("elf", "book", "book_name_DOES_NOT_EXIST", out _) == null, "undeclared book fails");
        Check(NameStyleRuntime.ResolveLibrary(context, "UNDECLARED_LIBRARY") == null, "undeclared runtime library fails");
        var failedGenerator = new CN_NameGeneratorAsset { id = "elf_runtime_failure_case" };
        failedGenerator.templates.Add(CN_NameTemplate.Create("<UNDECLARED_LIBRARY>", 1));
        Check(Generate(failedGenerator, new NameContext("elf", "fantasy", "person"), Parameters()) == "NO_NAME",
            "production generator retries exhausted then executes default template");
        Check(NameStyleRuntime.GetParameterWord(new NameContext("elf", "sinicized", "family"), "not_a_slot") == "", "missing parameter binding fails");
        Check(CN_NameTemplate.Create("<UNDECLARED_LIBRARY>", 1).GenerateName(Parameters(), context) == "", "required missing library fails");
        Check(CN_NameTemplate.Create("$missing_parameter$", 1).GenerateName(new Dictionary<string, string>(), context) == "", "missing required parameter fails");
        Check(WordLibraryManager.GetRandomWord(null, context) == "", "null library fails");
        bool invalid = false;
        try { CN_NameTemplate.Create("<unclosed", 1); } catch (Exception) { invalid = true; }
        Check(invalid, "invalid production template diagnosed");
    }
    private static void TestReload()
    {
        NameModeSettings.SetStyle("elf", "sinicized");
        var before = NameStyleRuntime.GetGenerator("elf", "person", "elf_name", out var context);
        string logical = catalog.Profiles["elf/sinicized"].Generators["person"].ParameterLibraries["given1"];
        string resource = NameStyleRuntime.ResolveLibrary(context, logical);
        WordLibraryManager.Submit(resource, new List<string> { "龘" });
        NameStyleRuntime.Initialize();
        before = NameStyleRuntime.GetGenerator("elf", "person", "elf_name", out context);
        Check(Generate(before, context, Parameters()) == "欧阳龘", "short candidate cache seeded from injected boundary asset");
        Check(CacheCount("shortWords") > 0 && CacheCount("generators") > 0, "runtime caches were exercised");
        WordLibraryManager.Instance.dict.Remove(resource);
        NameStyleRuntime.Initialize();
        Check(NameStyleRuntime.ResolveLibrary(context, logical) == null, "missing real resource negatively cached");
        WordLibraryManager.Instance.Reload();
        CN_NameGeneratorLibrary.Instance.Reload();
        NameStyleRuntime.Initialize();
        Check(CacheCount("generators") == 0 && CacheCount("shortWords") == 0, "runtime Initialize clears generator/short caches after reload");
        Check(NameStyleRuntime.ResolveLibrary(context, logical) == resource, "negative library cache reset after reload");
        var after = NameStyleRuntime.GetGenerator("elf", "person", "elf_name", out context);
        Check(!ReferenceEquals(before, after), "real generator asset refreshed by reload");
        Check(WordLibraryManager.Instance.dict[resource].words.Count > 1, "real file words reloaded");
        Check(FromPool(WordLibraryManager.Instance.dict[resource].words,
            Generate(after, context, Parameters()).Substring("欧阳".Length)), "new short cache uses real reloaded words");
        Check(ModClass.Errors.Count == 0, "no production formatting errors across runtime suite");
    }
    /// <summary>名是否出自该池：要么就是池里的词，要么是池里某个双字名的拆字（单字名规则，D133）。</summary>
    private static bool FromPool(List<string> pWords, string pGiven)
    {
        if (string.IsNullOrEmpty(pGiven)) return false;
        foreach (string word in pWords)
        {
            if (string.Equals(word, pGiven, StringComparison.Ordinal)) return true;
            if (pGiven.Length == 1 && word.IndexOf(pGiven[0]) >= 0) return true;
        }
        return false;
    }

    private static int CacheCount(string field)
    {
        return ((System.Collections.IDictionary)typeof(NameStyleRuntime).GetField(field, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null)).Count;
    }
}
#endif
