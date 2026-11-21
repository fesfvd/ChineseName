#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using Newtonsoft.Json.Linq;

namespace LedgerSim;

internal static partial class Program
{
    private static int _assertions;

    /// <summary>
    /// 宗正史局三段工作（编年事件 / 播报接管 / 谥法庙号与导出）与国家史数据层的用例挂在各自文件里，
    /// 每个用例仍走 Main 里统一的 Reset + 新世界 + 新目录准备。
    /// </summary>
    private static (string Name, Action<string> Run)[] WithChronicleCases((string Name, Action<string> Run)[] pBase)
    {
        var all = new List<(string Name, Action<string> Run)>(pBase);
        all.AddRange(ChronicleEventCases());
        all.AddRange(ChronicleFeedCases());
        all.AddRange(TitlingPoolCases());
        all.AddRange(TitlingEvidenceCases());
        all.AddRange(TitlingAxisCases());
        all.AddRange(ActingChiefCases());
        all.AddRange(TextFitCases());
        all.AddRange(ChronicleLayoutCases());
        all.AddRange(ChronicleExportCases());
        all.AddRange(LedgerEventCases());
        all.AddRange(DeathCases());
        all.AddRange(CountryHistoryCases());
        all.AddRange(ExportCenterCases());
        all.AddRange(RelationLabelCases());
        all.AddRange(LineageReportTextCases());
        all.AddRange(ChronicleWordingCases());
        all.AddRange(DynastyEpochCases());
        all.AddRange(DynastyNameCases());
        all.AddRange(UsurpationCases());
        all.AddRange(OriginsCases());
        all.AddRange(TempleFounderCases());
        all.AddRange(WarRecordCases());
        all.AddRange(WorldChronicleCases());
        all.AddRange(ChronicleVariantCases());
        all.AddRange(BackendRepairCases());
        all.AddRange(AuditSaveCases());
        all.AddRange(PersistenceCases());
        all.AddRange(ClanArchiveCases());
        all.AddRange(ChiefTermCases());
        all.AddRange(RetentionCases());
        all.AddRange(HistoryFactCases());
        return all.ToArray();
    }

    private static int Main()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (args.Length > 1 && args[1] == "--dump-names") { DumpNames(); return 0; }
        if (args.Length > 1 && args[1] == "--dump-realms") { DumpRealms(); return 0; }
        if (args.Length > 2 && args[1] == "--dump-text")
        {
            int year = 0;
            if (args.Length > 3) int.TryParse(args[3], out year);
            return DumpChronicleText(args[2], year);
        }
        if (args.Length > 2 && args[1] == "--audit-save")
        {
            bool jsonOut = args.Length > 3 && args[3] == "--json";
            return AuditSave(args[2], jsonOut);
        }
        if (args.Length > 2 && args[1] == "--audit-titles") return AuditTitles(args[2]);
        if (args.Length > 2 && args[1] == "--titling-report") return TitlingReport(args[2]);

        var tests = new (string Name, Action<string> Run)[]
        {
            ("KinNode constructor has unknown/default sentinels", NodeDefaults),
            ("Save/Load preserves four parent IDs, identity and death metadata", RoundTrip),
            ("Touch missing values preserves confirmed parents and name", MissingTouch),
            ("Touch accepts newly confirmed parent IDs", UpdatedParents),
            ("Destroy snapshot preserves parents after native references clear", DestroyMissingParents),
            ("Pre-destroy capture survives Actor removal and reload into descendant graph", DestroyReloadGraph),
            ("BeginWorldChange blocks old-world callbacks for a new map", NewMapTransition),
            ("Load + BeginWorldChange protects a loaded ledger from old Actors", LoadedWorldTransition),
            ("FinishWorldChange backfills new-world Actors with correct filtering", FinishBackfill),
            ("CaptureKin refreshes only the selected person's near kin", CaptureKinScope),
            ("Native legacy JSON missing added fields uses -1/unknown defaults", LegacyJson),
            ("Version 3 ledger loads nodes and leaves contexts unknown", LegacyVersion3Contexts),
            ("Version 4 context round-trips through save and load", ContextRoundTrip),
            ("Context store dedupes by actor and rejects unknown evidence", ContextStoreSemantics),
            ("Revived Actor clears a stale death year after another Save/Load", Resurrection),
            ("Second Save replaces existing valid JSON without losing data", SecondSave),
            ("Snapshots do not invoke name generation", NoEarlyNameGeneration),
            ("Destroy snapshot without died_time uses current year", DeathYearFallback),
            ("Accession records survive reload; from-load accession adds no duplicate", AccessionRoundTrip),
            ("War outcomes accumulate on the reigning record and close on handover", WarChronicle),
            ("Eras are two characters and unique inside one kingdom", TitlingEraIsUnique),
            ("Temple names are judged after death; accession grants none", TitlingTempleRules),
            ("Temple judgment: ancestors by three deeds, zongs by five gates", TitlingTempleTable),
            ("Posthumous names follow the recorded facts and keep a reason", TitlingPosthumousRules),
            ("Temple and posthumous names never repeat inside one dynasty", TitlingNeverRepeatsInsideDynasty),
            ("Derived double posthumous names stay readable and sourced", TitlingDerivedPairsAreReadable),
            ("Handover defers posthumous name until death", TitlingGrantWritesBackToPrevious),
            ("War outcomes become chronicle events with losses", TitlingWarEventText),
        ("A war settled after the king's death is not his expedition", TitlingPosthumousWarText),
            ("Realm names cut multi-character kingdom and city names to two characters", RealmNameFromNames),
            ("Realm name follows the dynasty: kept on succession, changed on usurpation", RealmNameFollowsDynasty),
            ("Reset clears graph, kingdoms and folder and restores capture", ResetState)
        };

        tests = WithChronicleCases(tests);

        int failed = 0;
        OwnedSandbox sandbox = null;
        try
        {
            sandbox = new OwnedSandbox();
            Console.WriteLine("Real linked sources: LineageLedger.cs / KinshipCore.cs");
#if HAS_LINEAGE_GRAPH
            Console.WriteLine("Real linked graph: ClanLineageGraph.cs");
#else
            Console.WriteLine("No ClanLineageGraph.cs present: checking reloaded KinGraph child links.");
#endif
            Console.WriteLine("JSON assembly: " + typeof(JObject).Assembly.Location);
            Console.WriteLine("Owned temporary GUID directory: " + sandbox.Root);
            foreach (var test in tests)
            {
                LineageLedger.Reset();
                ChronicleEvents.ResetWorldState();
                World.world = new World();
                Date.CurrentYear = 250;
                ModClass.Warnings.Clear();
                string folder = sandbox.NewCaseFolder();
                try
                {
                    test.Run(folder);
                    Equal(0, ModClass.Warnings.Count, "ledger warnings: " + string.Join(" | ", ModClass.Warnings));
                    Console.WriteLine("PASS " + test.Name);
                }
                catch (Exception error)
                {
                    failed++;
                    Console.WriteLine("FAIL " + test.Name + " :: " + error.Message);
                    foreach (string warning in ModClass.Warnings) Console.WriteLine("  ledger warning: " + warning);
                }
            }
        }
        catch (Exception error)
        {
            failed++;
            Console.WriteLine("FAIL test harness :: " + error);
        }
        finally
        {
            LineageLedger.Reset();
            World.world = new World();
            if (sandbox != null)
            {
                try
                {
                    string root = sandbox.Root;
                    sandbox.Dispose();
                    Check(!Directory.Exists(root), "owned GUID directory must be removed");
                    Console.WriteLine("CLEANUP PASS owned GUID directory removed");
                }
                catch (Exception error)
                {
                    failed++;
                    Console.WriteLine("CLEANUP FAIL " + error.Message);
                }
            }
        }
        Console.WriteLine("RESULT " + tests.Length + " cases, " + _assertions + " assertions, " + failed + " failures");
        return failed == 0 ? 0 : 1;
    }

    private static void NodeDefaults(string folder)
    {
        KinNode node = new KinNode();
        Equal(-1L, node.id, "unknown identity");
        Equal(-1L, node.father, "unknown father");
        Equal(-1L, node.mother, "unknown mother");
        Equal(-1L, node.parent1, "unknown native parent1");
        Equal(-1L, node.parent2, "unknown native parent2");
        Equal(-1L, node.partner, "unknown partner");
        Equal(-1L, node.lastPartner, "unknown last partner");
        Equal(KinNode.UNKNOWN_BIRTH, node.birth, "unknown birth");
        Equal(KinNode.UNKNOWN_BIRTH, node.deathYear, "unknown death year");
        Check(node.alive, "new KinNode must be alive");
    }

    private static void RoundTrip(string folder)
    {
        // Long values above 2^53 catch accidental lossy numeric conversions.
        const long actorId = 9007199254741101L;
        Actor actor = Make(actorId, "谱系·甲", father: actorId + 1, mother: actorId + 2,
                           parent1: actorId + 3, parent2: actorId + 4, age: 37);
        actor.data.sex = ActorSex.Female;
        actor.data.generation = 9;
        actor.PartnerId = actorId + 5;
        actor.lover = new Actor { data = new ActorData { id = actorId + 6 } };
        actor.Alive = false;
        actor.data.died_time = (237 - 1) * 60.0 + 30.0;
        LineageLedger.CaptureBeforeDestroy(actor);
        KinNode expected = Node(actorId);
        Equal(237, expected.deathYear, "timestamp conversion");
        Check(!expected.alive, "destroy snapshot is dead");
        Equal(213, expected.birth, "birth year from age");
        LineageLedger.Save(folder);
        JObject json = ReadJson(folder);
        JToken dto = json["nodes"]?[actorId.ToString()];
        Check(dto != null, "actor key must be serialized");
        Equal(actorId + 3, dto.Value<long>("parent1"), "raw JSON native parent1");
        Equal(actorId + 4, dto.Value<long>("parent2"), "raw JSON native parent2");
        Equal(actorId + 1, dto.Value<long>("father"), "raw JSON father");
        Equal(actorId + 2, dto.Value<long>("mother"), "raw JSON mother");
        Equal(actorId + 5, dto.Value<long>("partner"), "raw JSON partner");
        Equal(actorId + 6, dto.Value<long>("lastPartner"), "raw JSON last partner");
        Equal(false, dto.Value<bool>("alive"), "raw JSON alive");
        Equal(237, dto.Value<int>("deathYear"), "raw JSON death year");
        Reload(folder);
        Equal(1, LineageLedger.Graph.Count, "reloaded count");
        SameNode(expected, Node(actorId));
    }

    private static void MissingTouch(string folder)
    {
        Actor actor = Make(101, "已确认姓名", father: 11, mother: 12, parent1: 13, parent2: 14);
        LineageLedger.Touch(actor);
        actor.FatherId = actor.MotherId = actor.data.parent_id_1 = actor.data.parent_id_2 = -1L;
        actor.data.name = string.Empty;
        LineageLedger.Touch(actor);
        KinNode node = Node(101);
        Equal(11L, node.father, "missing Touch father must not overwrite");
        Equal(12L, node.mother, "missing Touch mother must not overwrite");
        Equal(13L, node.parent1, "missing Touch parent1 must not overwrite");
        Equal(14L, node.parent2, "missing Touch parent2 must not overwrite");
        Equal("已确认姓名", node.name, "missing Touch name must not overwrite");
        LineageLedger.Save(folder);
        Reload(folder);
        SameNode(node, Node(101));
    }

    private static void UpdatedParents(string folder)
    {
        Actor actor = Make(102, "补全", father: 11, mother: 12, parent1: 13, parent2: 14);
        LineageLedger.Touch(actor);
        actor.FatherId = 21;
        actor.MotherId = 22;
        actor.data.parent_id_1 = 23;
        actor.data.parent_id_2 = 24;
        LineageLedger.Touch(actor);
        LineageLedger.Save(folder);
        Reload(folder);
        KinNode node = Node(102);
        Equal(21L, node.father, "new confirmed father");
        Equal(22L, node.mother, "new confirmed mother");
        Equal(23L, node.parent1, "new confirmed native parent1");
        Equal(24L, node.parent2, "new confirmed native parent2");
    }

    private static void DestroyMissingParents(string folder)
    {
        Actor actor = Make(103, "销毁清理", father: 31, mother: 32, parent1: 33, parent2: 34);
        LineageLedger.Touch(actor);
        actor.FatherId = actor.MotherId = actor.data.parent_id_1 = actor.data.parent_id_2 = -1L;
        actor.Rekt = true;
        actor.data.died_time = (244 - 1) * 60.0 + 1.0;
        LineageLedger.CaptureBeforeDestroy(actor);
        LineageLedger.Save(folder);
        Reload(folder);
        KinNode node = Node(103);
        Equal(31L, node.father, "pre-destroy merge father");
        Equal(32L, node.mother, "pre-destroy merge mother");
        Equal(33L, node.parent1, "pre-destroy merge native parent1");
        Equal(34L, node.parent2, "pre-destroy merge native parent2");
        Check(!node.alive, "pre-destroy capture must override stale isAlive=true");
        Equal(244, node.deathYear, "pre-destroy timestamp");
    }

    private static void DestroyReloadGraph(string folder)
    {
        Actor founder = Make(201, "始祖", age: 80);
        // First edge has only native parent1: father/mother are deliberately unknown.
        Actor child = Make(202, "原生单亲", parent1: 201, age: 50);
        Actor grandchild = Make(203, "孙辈", father: 202, parent1: 202, age: 25);
        World.world.units.Add(founder);
        World.world.units.Add(child);
        World.world.units.Add(grandchild);
        LineageLedger.CaptureFounderLine(founder);
        LineageLedger.CaptureBeforeDestroy(founder);
        LineageLedger.CaptureBeforeDestroy(child);
        founder.Rekt = child.Rekt = true;
        founder.data = child.data = null;
        World.world.units.Remove(201);
        World.world.units.Remove(202);
        LineageLedger.Save(folder);
        Reload(folder); // New empty World: no Actor is available to reconstruct these links.
        Equal(3, LineageLedger.Graph.Count, "reloaded snapshot count");
        Equal(-1L, Node(202).father, "fixture must remain native-only");
        Check(!Node(201).alive && !Node(202).alive && Node(203).alive, "dead and living descendants persist");
        Equal(250, Node(201).deathYear, "dead founder year");
        Check(LineageLedger.Graph.TryGetChildIds(201, out List<long> children), "native-only child index");
        Check(children.Contains(202), "native-only link survives reload");
        Check(LineageLedger.Graph.TryGetChildIds(202, out List<long> grandchildren), "grandchild index");
        Check(grandchildren.Contains(203), "grandchild survives reload");
#if HAS_LINEAGE_GRAPH
        ClanLineageGraph graph = ClanLineageGraph.Build(LineageLedger.Graph, 201);
        Equal(3, graph.nodes.Count, "actual descendant graph includes dead founder/child and grandchild");
        Equal(2, graph.edges.Count, "deduplicated parent edges");
        Check(graph.edges.Exists(edge => edge.parentId == 201 && edge.childId == 202 &&
                                         edge.kind == LineageParentKind.Parent), "native parent edge kind");
        Check(graph.edges.Exists(edge => edge.parentId == 202 && edge.childId == 203 &&
                                         edge.kind == LineageParentKind.Father), "father edge kind");
        Equal(0, graph.rejectedEdgeCount, "valid reloaded graph rejects no edges");
#endif
    }

    private static void NewMapTransition(string folder)
    {
        Actor oldActor = Make(301, "旧世界残留");
        World.world.units.Add(oldActor);
        LineageLedger.Touch(oldActor);
        LineageLedger.Reset();
        LineageLedger.BeginWorldChange();
        oldActor.Alive = false;
        LineageLedger.CaptureBeforeDestroy(oldActor);
        LineageLedger.Touch(oldActor);
        LineageLedger.CaptureLivingActors();
        LineageLedger.CaptureAncestry(oldActor);
        LineageLedger.CaptureFounderLine(oldActor);
        LineageLedger.RecordAccession(MakeKingdom(1), -1, "", oldActor, false);
        Equal(0, LineageLedger.Graph.Count, "all transition captures are blocked");
        Check(!LineageLedger.TryGet(1, out _), "transition accession is blocked");
        LineageLedger.Save(folder);
        Equal(0, ((JObject)ReadJson(folder)["nodes"]).Count, "no old Actors persisted during switch");
        World.world = new World();
        Actor newActor = Make(301, "新世界复用ID");
        World.world.units.Add(newActor);
        LineageLedger.FinishWorldChange();
        Equal(1, LineageLedger.Graph.Count, "new world backfill after ready");
        Equal("新世界复用ID", Node(301).name, "new Actor owns reused id");
        Check(Node(301).alive, "new Actor is not marked dead by prior callback");
    }

    private static void LoadedWorldTransition(string folder)
    {
        Actor nextActor = Make(401, "目标存档角色", father: 410);
        LineageLedger.Touch(nextActor);
        LineageLedger.Save(folder);
        LineageLedger.Reset();
        Actor oldActor = Make(401, "旧世界同ID", father: 999);
        Actor oldOnly = Make(402, "旧世界独有");
        World.world.units.Add(oldActor);
        World.world.units.Add(oldOnly);
        // This is the actual before_load_data ordering in LineageLedgerPatch.
        LineageLedger.Load(folder);
        LineageLedger.BeginWorldChange();
        KinNode saved = Node(401);
        LineageLedger.CaptureBeforeDestroy(oldActor);
        LineageLedger.Touch(oldActor);
        LineageLedger.CaptureBeforeDestroy(oldOnly);
        LineageLedger.Touch(oldOnly);
        LineageLedger.CaptureLivingActors();
        SameNode(saved, Node(401));
        Equal(1, LineageLedger.Graph.Count, "loaded graph must reject old-only Actor");
        World.world = new World();
        nextActor.data.name = "目标存档就绪";
        World.world.units.Add(nextActor);
        LineageLedger.FinishWorldChange();
        Equal("目标存档就绪", Node(401).name, "new-world actor refreshed when ready");
        Equal(410L, Node(401).father, "old-world father did not leak");
        Check(Node(401).alive, "old destroy did not leak");
        LineageLedger.Save(folder);
        Reload(folder);
        Equal(1, LineageLedger.Graph.Count, "saved new-world count");
        Check(!LineageLedger.Graph.Contains(402), "old-only Actor never persisted");
    }

    private static void FinishBackfill(string folder)
    {
        Actor retained = Make(501, "已追踪的非文明角色");
        retained.Sapient = false;
        LineageLedger.Touch(retained);
        Actor fresh = Make(502, "新世界文明角色", parent1: 501);
        Actor animal = Make(503, "未追踪动物");
        animal.Sapient = false;
        Actor removed = Make(504, "已销毁对象");
        removed.Rekt = true;
        World.world.units.Add(retained);
        World.world.units.Add(fresh);
        World.world.units.Add(animal);
        World.world.units.Add(removed);
        LineageLedger.BeginWorldChange();
        retained.data.name = "更新后的已追踪角色";
        LineageLedger.CaptureLivingActors();
        Check(!LineageLedger.Graph.Contains(502), "backfill waits for ready");
        LineageLedger.FinishWorldChange();
        Equal(2, LineageLedger.Graph.Count, "ready backfill filters untracked animals and destroyed objects");
        Equal("更新后的已追踪角色", Node(501).name, "tracked non-sapient snapshot refreshes");
        Equal(501L, Node(502).parent1, "new-world native parent recorded");
        LineageLedger.Save(folder);
        Reload(folder);
        Equal(2, LineageLedger.Graph.Count, "backfill persists");
    }

    private static void CaptureKinScope(string folder)
    {
        Actor root = Make(701, "根", father: 702, mother: 703, age: 40);
        Actor father = Make(702, "父", age: 70);
        Actor mother = Make(703, "母", age: 68);
        Actor sibling = Make(704, "同胞", father: 702, mother: 703, age: 38);
        Actor spouse = Make(706, "配偶", age: 35);
        Actor child = Make(705, "子", father: 701, mother: 706, age: 10);
        Actor unrelated = Make(707, "路人", age: 30);
        root.lover = spouse;
        root.data.lover = spouse.data.id;
        root.PartnerId = spouse.data.id;

        World.world.units.Add(root);
        World.world.units.Add(father);
        World.world.units.Add(mother);
        World.world.units.Add(sibling);
        World.world.units.Add(spouse);
        World.world.units.Add(child);
        World.world.units.Add(unrelated);
        foreach (Actor actor in new[] { root, father, mother, sibling, spouse, child, unrelated })
            LineageLedger.Touch(actor);

        root.data.name = "根新";
        father.data.name = "父新";
        mother.data.name = "母新";
        sibling.data.name = "同胞新";
        spouse.data.name = "配偶新";
        child.data.name = "子新";
        unrelated.data.name = "路新";
        LineageLedger.CaptureKin(root);

        Equal("根新", Node(701).name, "selected person refreshed");
        Equal("父新", Node(702).name, "living father refreshed");
        Equal("母新", Node(703).name, "living mother refreshed");
        Equal("同胞新", Node(704).name, "same-father/mother sibling refreshed");
        Equal("配偶新", Node(706).name, "lover refreshed");
        Equal("子新", Node(705).name, "direct child refreshed");
        Equal("路人", Node(707).name, "unrelated actor must stay untouched");
    }

    private static void LegacyJson(string folder)
    {
        // Literal old schema; generating it with current DTOs would conceal missing-field bugs.
        File.WriteAllText(LedgerPath(folder),
            "{\"version\":1,\"nodes\":{\"601\":{\"id\":601,\"father\":-1,\"mother\":-1," +
            "\"female\":false,\"birth\":120,\"generation\":2,\"name\":\"旧版本\"}},\"kingdoms\":[]}");
        Reload(folder);
        KinNode legacy = Node(601);
        Equal(-1L, legacy.father, "legacy father sentinel");
        Equal(-1L, legacy.mother, "legacy mother sentinel");
        Equal(-1L, legacy.parent1, "missing native parent1 must not become actor zero");
        Equal(-1L, legacy.parent2, "missing native parent2 must not become actor zero");
        Equal(KinNode.UNKNOWN_BIRTH, legacy.deathYear, "missing death year must stay unknown");
        Check(legacy.alive, "legacy missing alive defaults to true");
        Equal(120, legacy.birth, "legacy birth remains intact");
        LineageLedger.Save(folder);
        Reload(folder);
        SameNode(legacy, Node(601));
    }

    private static void LegacyVersion3Contexts(string folder)
    {
        // Version 3 had nodes and kingdoms but no contexts. It must load silently with no guessed law.
        File.WriteAllText(LedgerPath(folder),
            "{\"version\":3,\"nodes\":{\"611\":{\"id\":611,\"father\":-1,\"mother\":-1," +
            "\"female\":false,\"birth\":100,\"generation\":1,\"name\":\"三版旧档\"}},\"kingdoms\":[]}");
        Reload(folder);
        Equal(1, LineageLedger.Graph.Count, "version 3 node loads");
        Equal("三版旧档", Node(611).name, "version 3 node content intact");
        Check(!LineageLedger.TryGetContext(611, out LineageContext missing), "version 3 has no frozen context");
        Equal(-1L, missing.LineParentId, "missing context falls back to unknown parent");
        Equal(0, missing.EvidenceVersion, "missing context has no evidence");
        LineageLedger.Save(folder);
        Equal(LineageLedger.FILE_VERSION, ReadJson(folder).Value<int>("version"), "next save upgrades to the current version");
    }

    private static void ContextRoundTrip(string folder)
    {
        LineageContext expected = new LineageContext(1401L, GenderLaw.Equal, DescentLaw.Bilateral,
            ClanLineLaw.Ranked, 1400L, 3);
        LineageLedger.StoreContext(expected);
        LineageLedger.StoreContext(new LineageContext(1402L, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
            ClanLineLaw.Patrilineal, 1400L, LineageCulturePolicy.EVIDENCE_VERSION));
        LineageLedger.Save(folder);
        JObject json = ReadJson(folder);
        Equal(LineageLedger.FILE_VERSION, json.Value<int>("version"), "context save uses the current version");
        Equal(2, ((JObject)json["contexts"]).Count, "both contexts are written");
        Equal((int)GenderLaw.Equal, json["contexts"]?["1401"]?.Value<int>("gender"), "gender serialized");
        Equal((int)DescentLaw.Bilateral, json["contexts"]?["1401"]?.Value<int>("descent"), "descent serialized");
        Equal((int)ClanLineLaw.Ranked, json["contexts"]?["1401"]?.Value<int>("clanLine"), "clan line serialized");
        Equal(1400L, json["contexts"]?["1401"]?.Value<long>("lineParentId"), "line parent serialized");
        Equal(3, json["contexts"]?["1401"]?.Value<int>("evidenceVersion"), "evidence version serialized");

        Reload(folder);
        Check(LineageLedger.TryGetContext(1401L, out LineageContext actual), "context reloads");
        SameContext(expected, actual);
        Check(LineageLedger.TryGetContext(1402L, out LineageContext second), "second context reloads");
        Equal(LineageCulturePolicy.EVIDENCE_VERSION, second.EvidenceVersion, "second evidence version reloads");
    }

    private static void ContextStoreSemantics(string folder)
    {
        LineageContext first = new LineageContext(1501L, GenderLaw.MaleOnly, DescentLaw.Patrilineal,
            ClanLineLaw.Patrilineal, 1500L, 1);
        LineageLedger.StoreContext(first);
        LineageLedger.StoreContext(first);
        Equal(1, LineageLedger.Contexts.Count, "same actor and value is stored once");

        LineageContext newer = new LineageContext(1501L, GenderLaw.Equal, DescentLaw.Bilateral,
            ClanLineLaw.Ranked, 1502L, 2);
        LineageLedger.StoreContext(newer);
        Equal(1, LineageLedger.Contexts.Count, "newer evidence replaces the same actor");
        Check(LineageLedger.TryGetContext(1501L, out LineageContext stored), "replacement is readable");
        SameContext(newer, stored);

        LineageLedger.StoreContext(LineageContext.Unknown(1503L));
        Check(!LineageLedger.Contexts.ContainsKey(1503L), "unknown context is never stored");
        LineageLedger.Save(folder);
        Reload(folder);
        Check(LineageLedger.TryGetContext(1501L, out LineageContext after), "replacement survives disk");
        SameContext(newer, after);
    }

    private static void Resurrection(string folder)
    {
        Actor actor = Make(701, "复活角色", father: 11, parent1: 11);
        actor.Alive = false;
        actor.data.died_time = (230 - 1) * 60.0 + 1.0;
        LineageLedger.CaptureBeforeDestroy(actor);
        LineageLedger.Save(folder);
        Reload(folder);
        Check(!Node(701).alive, "fixture was dead on disk");
        Equal(230, Node(701).deathYear, "fixture death year");
        actor.Alive = true;
        // A stale died_time must not retain deathYear once isAlive becomes true.
        LineageLedger.Touch(actor);
        Check(Node(701).alive, "same id revived");
        Equal(KinNode.UNKNOWN_BIRTH, Node(701).deathYear, "revival clears death year");
        LineageLedger.Save(folder);
        Reload(folder);
        Check(Node(701).alive, "revival survives disk round trip");
        Equal(KinNode.UNKNOWN_BIRTH, Node(701).deathYear, "disk no longer carries stale death year");
        Equal(11L, Node(701).father, "revival preserves lineage");
    }

    private static void SecondSave(string folder)
    {
        Actor first = Make(801, "第一次保存", father: 811, mother: 812, parent1: 813, parent2: 814);
        LineageLedger.RecordAccession(MakeKingdom(80), -1, "", first, false);
        LineageLedger.Save(folder);
        string path = LedgerPath(folder);
        Check(File.Exists(path), "first Save creates destination");
        JObject before = ReadJson(folder);
        Equal(1, ((JObject)before["nodes"]).Count, "first Save node count");
        JToken originalRecords = before["kingdoms"].DeepClone();
        first.data.name = "第二次保存更新";
        LineageLedger.Touch(first);
        Actor added = Make(802, "第二次新增", parent1: 801);
        LineageLedger.CaptureBeforeDestroy(added);
        KinNode firstExpected = Node(801);
        KinNode addedExpected = Node(802);
        LineageLedger.Save(folder); // Existing path: executes production overwrite branch (delete + rename).
        JObject after = ReadJson(folder);
        Equal(LineageLedger.FILE_VERSION, after.Value<int>("version"), "current file version");
        Equal(2, ((JObject)after["nodes"]).Count, "second Save keeps old node and adds new node");
        Check(JToken.DeepEquals(originalRecords, after["kingdoms"]), "second Save loses no accession records");
        Equal("第二次保存更新", after["nodes"]?["801"]?.Value<string>("name"), "replacement actually wrote new bytes");
        Check(!File.Exists(path + ".tmp"), "successful replacement consumes temporary file");
        Reload(folder);
        SameNode(firstExpected, Node(801));
        SameNode(addedExpected, Node(802));
        Check(LineageLedger.TryGet(80, out KingdomLedger ledger), "kingdom survived replacement");
        Equal(1, ledger.records.Count, "accession count after replacement and reload");
        Equal(801L, ledger.records[0].toId, "accession actor identity survived");
    }

    private static void NoEarlyNameGeneration(string folder)
    {
        Actor baby = Make(901, string.Empty, age: 0);
        baby.RejectNameGeneration = true;
        World.world.units.Add(baby);
        LineageLedger.Touch(baby);
        LineageLedger.CaptureAncestry(baby);
        LineageLedger.CaptureLivingActors();
        LineageLedger.CaptureFounderLine(baby);
        LineageLedger.CaptureBeforeDestroy(baby);
        Equal(0, baby.NameCalls, "snapshot paths must read data.name without getName");
        Equal(string.Empty, Node(901).name, "unnamed newborn stays unnamed");
        LineageLedger.Save(folder);
        Reload(folder);
        Equal(string.Empty, Node(901).name, "empty name survives persistence");
    }

    private static void DeathYearFallback(string folder)
    {
        Date.CurrentYear = 333;
        Actor actor = Make(1001, "缺死亡时间");
        Equal(0.0, actor.data.died_time, "fixture has no native timestamp");
        LineageLedger.CaptureBeforeDestroy(actor);
        LineageLedger.Save(folder);
        Reload(folder);
        Check(!Node(1001).alive, "pre-destroy snapshot is always dead");
        Equal(333, Node(1001).deathYear, "missing timestamp uses current year");
    }

    private static void AccessionRoundTrip(string folder)
    {
        Kingdom kingdom = MakeKingdom(110);
        Actor father = Make(1101, "前王", age: 60);
        Actor son = Make(1102, "继王", father: 1101, parent1: 1101, age: 30);
        son.BirthOrder = 2;
        son.clan = father.clan = new Clan { name = "同族" };
        World.world.units.Add(father);
        World.world.units.Add(son);
        LineageLedger.RecordAccession(kingdom, -1, "", father, false);
        LineageLedger.CaptureBeforeDestroy(father);
        LineageLedger.RecordAccession(kingdom, 1101, "前王", son, false);
        LineageLedger.Save(folder);
        Reload(folder);
        Check(LineageLedger.TryGet(110, out KingdomLedger ledger), "accession ledger reloads");
        Equal(2, ledger.records.Count, "both accessions persisted");
        ReignRecord record = ledger.records[1];
        Equal(1101L, record.fromId, "previous actor");
        Equal(1102L, record.toId, "new actor");
        // 排行落盘为汉字：第 2 子 → 次子（见 KinTermText）
        Equal("次子", record.relation, "stored relationship survives removed Actors");
        Equal(2, record.dynastyGeneration, "dynasty generation");
        Check(record.sameClan && record.generationKnown, "clan and generation flags");
        Equal(4, record.reignCities, "city snapshot");
        Equal(123, record.reignPopulation, "population snapshot");
        LineageLedger.RecordAccession(kingdom, 1101, "前王", son, true);
        Equal(2, ledger.records.Count, "from-load does not add another accession");
        LineageLedger.RecordAccession(kingdom, 1102, "继王", son, false);
        Equal(2, ledger.records.Count, "same-king assignment does not duplicate accession");
    }

    private static void WarChronicle(string folder)
    {
        Kingdom kingdom = MakeKingdom(130);
        Actor king = Make(1301, "在位者", age: 40);
        king.clan = new Clan { name = "同族" };
        World.world.units.Add(king);
        LineageLedger.RecordAccession(kingdom, -1, "", king, false);
        kingdom.data.kingID = 1301;
        kingdom.king = king;
        Check(LineageLedger.TryGet(130, out KingdomLedger ledger), "chronicle ledger exists");
        ReignRecord record = ledger.records[0];
        Check(record.statsKnown, "fresh record knows its stats");
        Equal(4, record.reignCities, "accession city snapshot");

        Kingdom other = MakeKingdom(131);
        War asAttacker = new War
        {
            main_attacker = kingdom,
            main_defender = other,
            data = new WarData { dead_attackers = 10, dead_defenders = 40 }
        };
        kingdom.Cities = 6;
        kingdom.Population = 200;
        LineageLedger.RecordWarOutcome(kingdom, asAttacker, LineageLedger.WAR_WON);
        Equal(1, record.warWon, "won war counted");
        Equal(0, record.deadOurs, "side totals are not national losses");
        Equal(0, record.deadTheirs, "side totals are not national enemy losses");
        Equal(4, record.endCities, "war outcomes do not refresh reign snapshot");

        War asDefender = new War
        {
            main_attacker = other,
            main_defender = kingdom,
            data = new WarData { dead_attackers = 30, dead_defenders = 5 }
        };
        LineageLedger.RecordWarOutcome(kingdom, asDefender, LineageLedger.WAR_LOST);
        Equal(1, record.warLost, "lost war counted");
        Equal(0, record.deadOurs, "own losses accumulate from either side");
        Equal(0, record.deadTheirs, "enemy losses accumulate from either side");

        War spectator = new War { main_attacker = other, main_defender = MakeKingdom(132) };
        LineageLedger.RecordWarOutcome(kingdom, spectator, LineageLedger.WAR_PEACE);
        Equal(1, record.warPeace, "peace counted");
        Equal(0, record.deadOurs, "a war the kingdom stayed out of adds no losses");

        // Outcomes must land on the record of the king who is actually reigning.
        kingdom.king = null;
        LineageLedger.RecordWarOutcome(kingdom, asAttacker, LineageLedger.WAR_WON);
        Equal(1, record.warWon, "outcome for a king without a matching record is dropped");

        // Handover closes the outgoing reign at the snapshot taken right then.
        kingdom.king = king;
        kingdom.Cities = 7;
        kingdom.Population = 250;
        Actor heir = Make(1302, "继任者", father: 1301, parent1: 1301, age: 20);
        heir.clan = king.clan;
        World.world.units.Add(heir);
        LineageLedger.RecordAccession(kingdom, 1301, "在位者", heir, false);
        kingdom.king = heir;
        Equal(7, record.endCities, "handover closes the outgoing reign size");
        Equal(250, record.endPopulation, "handover closes the outgoing population");

        LineageLedger.Save(folder);
        Reload(folder);
        Check(LineageLedger.TryGet(130, out ledger), "chronicle reloads");
        Equal(1, ledger.records[0].warWon, "war tally survives save");
        Equal(0, ledger.records[0].deadTheirs, "losses survive save");
    }

    private static void ResetState(string folder)
    {
        Actor actor = Make(1201, "重置前");
        LineageLedger.RecordAccession(MakeKingdom(120), -1, "", actor, false);
        LineageLedger.Save(folder);
        Check(!string.IsNullOrEmpty(LineageLedger.Folder), "save established folder");
        LineageLedger.BeginWorldChange();
        LineageLedger.Reset();
        Equal(0, LineageLedger.Graph.Count, "Reset clears graph");
        Check(!LineageLedger.TryGet(120, out _), "Reset clears kingdoms");
        Equal<string>(null, LineageLedger.Folder, "Reset clears folder");
        LineageLedger.Touch(actor);
        Check(LineageLedger.Graph.Contains(1201), "Reset restores capture readiness");
    }

    private static Actor Make(long id, string name, long father = -1, long mother = -1,
                              long parent1 = -1, long parent2 = -1, int age = 25)
    {
        return new Actor
        {
            data = new ActorData { id = id, name = name, parent_id_1 = parent1, parent_id_2 = parent2 },
            FatherId = father, MotherId = mother, Age = age
        };
    }

    private static Kingdom MakeKingdom(long id)
    {
        return new Kingdom { data = new KingdomData { id = id }, name = "测试王国", Cities = 4, Population = 123 };
    }

    private static KinNode Node(long id)
    {
        Check(LineageLedger.Graph.TryGet(id, out KinNode node), "missing real ledger node " + id);
        return node;
    }

    private static void Reload(string folder)
    {
        LineageLedger.Reset();
        World.world = new World();
        Equal(0, LineageLedger.Graph.Count, "reload starts with empty graph");
        LineageLedger.Load(folder);
    }

    private static string LedgerPath(string folder)
    {
        return OwnedSandbox.Current.RequireOwned(Path.Combine(folder, LineageLedger.FILE_NAME));
    }

    private static JObject ReadJson(string folder)
    {
        string path = LedgerPath(folder);
        Check(File.Exists(path), "ledger file must exist: " + path);
        // System.Text.Json checks complete JSON syntax independently of production Newtonsoft.
        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        Check(document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object, "file root must be a JSON object");
        return JObject.Parse(File.ReadAllText(path));
    }

    private static void SameContext(LineageContext expected, LineageContext actual)
    {
        Equal(expected.ActorId, actual.ActorId, "context actor");
        Equal(expected.Gender, actual.Gender, "context gender law");
        Equal(expected.Descent, actual.Descent, "context descent law");
        Equal(expected.ClanLine, actual.ClanLine, "context clan line law");
        Equal(expected.LineParentId, actual.LineParentId, "context line parent");
        Equal(expected.EvidenceVersion, actual.EvidenceVersion, "context evidence version");
        Equal(expected.Valid, actual.Valid, "context validity");
    }

    private static void SameNode(KinNode expected, KinNode actual)
    {
        Equal(expected.id, actual.id, "node id");
        Equal(expected.father, actual.father, "node father");
        Equal(expected.mother, actual.mother, "node mother");
        Equal(expected.parent1, actual.parent1, "node native parent1");
        Equal(expected.parent2, actual.parent2, "node native parent2");
        Equal(expected.partner, actual.partner, "node partner");
        Equal(expected.lastPartner, actual.lastPartner, "node last partner");
        Equal(expected.female, actual.female, "node sex");
        Equal(expected.birth, actual.birth, "node birth");
        Equal(expected.generation, actual.generation, "node generation");
        Equal(expected.name, actual.name, "node name");
        Equal(expected.alive, actual.alive, "node alive");
        Equal(expected.deathYear, actual.deathYear, "node death year");
    }

    private static void Check(bool condition, string message)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Equal<T>(T expected, T actual, string message)
    {
        _assertions++;
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException(message + "; expected=" + expected + ", actual=" + actual);
    }

    /// <summary>取第一个包含 pKeyword 的行（按换行切）；没有则返回 null，由调用方 Check。</summary>
    private static string LineWith(string pText, string pKeyword)
    {
        if (string.IsNullOrEmpty(pText)) return null;
        string[] lines = pText.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            // 史书行有缩进（全角空格），比较前去掉行首空白，断言才盯得住「第 N 年」。
            if (lines[i].IndexOf(pKeyword, StringComparison.Ordinal) >= 0) return lines[i].Trim();
        }
        return null;
    }

    /// <summary>
    /// 变体句断言：实际文本必须是候选之一（CHRONICLE_STYLE 变体：只换措辞不换事实）。
    /// 逐个候选列出，失败时能把候选集打出来，不放宽成「非空即可」。
    /// </summary>
    private static void OneOf(string actual, string message, params string[] candidates)
    {
        _assertions++;
        for (int i = 0; i < candidates.Length; i++)
        {
            if (string.Equals(candidates[i], actual, StringComparison.Ordinal)) return;
        }
        throw new InvalidOperationException(message + "; actual=" + actual
            + ", candidates=[" + string.Join(" | ", candidates) + "]");
    }
}
#endif
