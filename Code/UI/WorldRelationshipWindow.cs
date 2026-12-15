using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class WorldRelationshipWindow : MonoBehaviour
{
    private sealed class BloodPaths
    {
        private readonly Dictionary<long, AncestorStep> _up;
        private readonly Dictionary<long, long> _down = new Dictionary<long, long>();
        private readonly Dictionary<long, int> _distance = new Dictionary<long, int>();
        internal IEnumerable<long> People => _distance.Keys;

        internal BloodPaths(Dictionary<long, AncestorStep> pUp) => _up = pUp;

        internal bool TryDistance(long pId, out int pDistance) => _distance.TryGetValue(pId, out pDistance);

        internal IEnumerable<long> Expand(KinIndex pIndex)
        {
            var waves = new List<List<long>>();
            foreach (KeyValuePair<long, AncestorStep> ancestor in _up)
            {
                Add(ancestor.Key, ancestor.Value.distance);
                yield return ancestor.Key;
            }
            for (int distance = 0; distance < waves.Count; distance++)
                foreach (long id in waves[distance])
                {
                    if (_distance[id] != distance || !pIndex.TryGetAllChildren(id, out List<long> children)) continue;
                    for (int i = 0; i < children.Count; i++)
                    {
                        long child = children[i];
                        if (!_distance.TryGetValue(child, out int known) || known > distance + 1)
                        {
                            _down[child] = id;
                            Add(child, distance + 1);
                        }
                        yield return child;
                    }
                }

            void Add(long pId, int pDistance)
            {
                while (waves.Count <= pDistance) waves.Add(new List<long>());
                waves[pDistance].Add(pId);
                _distance[pId] = pDistance;
            }
        }

        internal List<long> Route(long pId)
        {
            var branch = new List<long>();
            long cursor = pId;
            while (_down.TryGetValue(cursor, out long parent))
            {
                branch.Add(cursor);
                cursor = parent;
            }
            branch.AddRange(Path(_up, cursor));
            return branch;
        }
    }

    private static readonly long FrameBudget = Math.Max(1L, Stopwatch.Frequency / 500);
    private static WorldRelationshipWindow _instance;
    internal static WorldRelationshipWindow Current => _instance;
    internal bool ShowingPair => PairReady && !_picker.gameObject.activeSelf && _people[0] != _people[1];
    internal bool ChoosingSecond => _people[0] >= 0L;
    internal RectTransform GuideTarget => _picker.gameObject.activeSelf ? _input.transform as RectTransform :
        _portraits[ChoosingSecond ? 1 : 0].Pick.rect;
    private readonly long[] _people = { -1L, -1L };
    private UiWindow _window;
    private UiWindow _evidence;
    private UiWindow _profile;
    private RelationshipList _list;
    private InputField _input;
    private Text _status;
    private KinGraph _archive;
    private MapBox _world;
    private Func<long, bool> _locate;
    private int _slot;
    private Coroutine _work;
    private bool _resolving;

    internal static void Open(Transform pAnchor, long pFirst = -1L, Func<long, bool> pLocate = null, long pSecond = -1L)
    {
        if (pAnchor == null || World.world == null || World.world.units == null || !LineageLedger.WorldReady) return;
        if (_instance != null) _instance._window.Close();
        UiWindow window = UiWindow.OpenModal(pAnchor, L("cn_patriarchal_relationship", "查关系"), 720f, 520f, null);
        if (window == null) return;
        var reader = window.gameObject.AddComponent<WorldRelationshipWindow>();
        _instance = reader;
        reader._window = window;
        reader._world = World.world;
        reader._archive = LineageLedger.Graph;
        reader._locate = pLocate;
        reader._people[0] = pFirst >= 0L ? pFirst : WorldRelationshipSelection.First;
        reader._people[1] = pSecond;
        reader.Build();
    }

    private void Update()
    {
        if (!SameWorld()) _window.Close();
    }

    private void OnDisable()
    {
        Cancel();
        if (_profile != null) _profile.Close();
        if (_evidence != null) _evidence.Close();
    }

    private bool SameWorld() => ReferenceEquals(_world, World.world) && ReferenceEquals(_archive, LineageLedger.Graph)
        && LineageLedger.WorldReady;

    private void Pick(int pSlot)
    {
        _slot = pSlot;
        SetPicker(true);
        UpdateSelection();
        _input.SetTextWithoutNotify(string.Empty);
        SearchFor(string.Empty);
    }

    private void Swap()
    {
        (_people[0], _people[1]) = (_people[1], _people[0]);
        Query();
    }

    private void Select(long pId)
    {
        _people[_slot] = pId;
        if (_people[1 - _slot] < 0L)
            Pick(1 - _slot);
        else
            Query();
    }

    private bool PairReady => _people[0] >= 0L && _people[1] >= 0L;

    private void Query()
    {
        if (!PairReady) return;
        Cancel();
        SetPicker(false);
        UpdateSelection();
        ClearResult();
        if (_people[0] != _people[1]) WorldRelationshipSelection.ClearIfUsed(_people[0], _people[1]);
        _resolving = true;
        _work = StartCoroutine(Resolve(_people[0], _people[1]));
    }

    private void SearchFor(string pText)
    {
        Cancel();
        _list.Set(Array.Empty<RelationshipList.Row>());
        _work = StartCoroutine(Search(pText));
    }

    private void Cancel()
    {
        if (_work != null) StopCoroutine(_work);
        _work = null;
    }

    private IEnumerator Search(string pText)
    {
        string query = (pText ?? string.Empty).Trim();
        _status.text = string.Empty;
        if (query.Length == 0) yield break;
        _status.text = L("cn_relationship_working", "查询中");
        yield return new WaitForSecondsRealtime(0.16f);
        if (!SameWorld()) yield break;
        if (long.TryParse(query.TrimStart('#'), out long id))
        {
            SetSearchResult(Read(id).HasValue
                ? new[] { new RelationshipList.Row(PersonText(id), () => Select(id)) }
                : Array.Empty<RelationshipList.Row>());
            yield break;
        }

        var exact = new List<RelationshipList.Row>();
        var partial = new List<RelationshipList.Row>();
        long start = Stopwatch.GetTimestamp();
        var live = _world.units.units_only_alive;
        for (int i = 0, count = _archive.Count; i < count && i < _archive.Count; i++)
        {
            long person = _archive.PersonIdAt(i);
            Actor actor = ClanLineageCanvas.Live(person);
            if (_archive.TryGet(person, out KinNode node)) Match(person, actor?.data.name ?? node.name);
            if (Stopwatch.GetTimestamp() - start < FrameBudget) continue;
            yield return null;
            if (!SameWorld()) yield break;
            start = Stopwatch.GetTimestamp();
        }
        for (int i = 0, count = live.Count; i < count && i < live.Count; i++)
        {
            Actor actor = live[i];
            if (actor?.data != null && !_archive.Contains(actor.data.id)) Match(actor.data.id, actor.data.name);
            if (Stopwatch.GetTimestamp() - start < FrameBudget) continue;
            yield return null;
            if (!SameWorld()) yield break;
            start = Stopwatch.GetTimestamp();
        }
        exact.AddRange(partial);
        SetSearchResult(exact);

        void Match(long pId, string pName)
        {
            if (pName == null || pName.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) return;
            var item = new RelationshipList.Row(PersonText(pId), () => Select(pId));
            (string.Equals(query, pName, StringComparison.OrdinalIgnoreCase) ? exact : partial).Add(item);
        }
    }

    private void SetSearchResult(IReadOnlyList<RelationshipList.Row> pRows)
    {
        _list.Set(pRows);
        _status.text = pRows.Count > 0 ? string.Empty : L("cn_relationship_no_match", "未找到人物");
    }

    private IEnumerator Resolve(long pA, long pB)
    {
        if (pA == pB)
        {
            _resultStatus.text = L("cn_relationship_same", "同一人物");
            _resolving = false;
            yield break;
        }
        _resultStatus.text = L("cn_relationship_working", "查询中");
        yield return null;
        if (!SameWorld()) yield break;
        var snapshots = new KinGraph();
        var from = new Dictionary<long, AncestorStep>();
        var to = new Dictionary<long, AncestorStep>();
        bool missing = false;
        long start = Stopwatch.GetTimestamp();
        for (int side = 0; side < 2; side++)
        {
            var steps = side == 0 ? from : to;
            var unknown = new List<long>();
            foreach (long id in KinGraph.WalkAncestors(side == 0 ? pA : pB, KinshipRules.FULL_DEPTH, Capture, steps))
            {
                KinNode? node = Capture(id);
                if (!node.HasValue) unknown.Add(id);
                else if (node.Value.father < 0L && node.Value.mother < 0L &&
                         node.Value.parent1 < 0L && node.Value.parent2 < 0L) missing = true;
                if (Stopwatch.GetTimestamp() - start < FrameBudget) continue;
                yield return null;
                if (!SameWorld()) yield break;
                start = Stopwatch.GetTimestamp();
            }
            foreach (long id in unknown) steps.Remove(id);
            missing |= unknown.Count > 0 || steps.Count == 0;
        }

        KinshipResult blood;
        using (PerfProbe.Measure("Relationship.Blood")) blood = KinshipRules.Describe(snapshots, pA, pB, from, to);
        _resultStatus.text = string.Empty;
        if (blood.related && blood.lcaId >= 0L)
        {
            List<long> left = Path(from, blood.lcaId);
            List<long> right = Path(to, blood.lcaId);
            var towardRight = KinAddress.Along(snapshots, left, right);
            var towardLeft = KinAddress.Along(snapshots, right, left);
            SetConnection(AddressText(towardRight), AddressText(towardLeft));
            IReadOnlyList<EvidenceNode> route = BuildEvidence(false, left, right, snapshots);
            _bloodSection.Show(BloodSummary(blood, pA, pB), () => OpenEvidence(false, route));
        }
        else _bloodSection.Show(missing ? L("cn_relationship_blood_unknown", "血亲资料不足")
            : L("cn_relationship_no_blood", "现有记录未查到血亲"));
        _affinitySection.Show(L("cn_relationship_working", "查询中"));

        start = Stopwatch.GetTimestamp();
        var leftPaths = new BloodPaths(from);
        var rightPaths = new BloodPaths(to);
        KinIndex index = KinIndex.For(_archive);
        foreach (BloodPaths paths in new[] { leftPaths, rightPaths })
            foreach (long visited in paths.Expand(index))
            {
                if (Stopwatch.GetTimestamp() - start < FrameBudget) continue;
                yield return null;
                if (!SameWorld()) yield break;
                start = Stopwatch.GetTimestamp();
            }

        long spouseA = -1L, spouseB = -1L;
        int best = int.MaxValue;
        foreach (long id in leftPaths.People)
        {
            KinNode? node = Read(id);
            if (node.HasValue)
            {
                Consider(id, node.Value.partner);
                Consider(id, node.Value.lastPartner);
            }
            if (Stopwatch.GetTimestamp() - start < FrameBudget) continue;
            yield return null;
            if (!SameWorld()) yield break;
            start = Stopwatch.GetTimestamp();
        }
        foreach (long id in rightPaths.People)
        {
            KinNode? node = Read(id);
            if (node.HasValue)
            {
                Consider(node.Value.partner, id);
                Consider(node.Value.lastPartner, id);
            }
            if (Stopwatch.GetTimestamp() - start < FrameBudget) continue;
            yield return null;
            if (!SameWorld()) yield break;
            start = Stopwatch.GetTimestamp();
        }
        for (int i = 0, count = LineageLedger.ClanTieCount; i < count && i < LineageLedger.ClanTieCount; i++)
        {
            ClanTie tie = LineageLedger.ReadRecordedClanTie(i);
            if (tie != null && tie.kind == ClanTieKind.Marriage)
            {
                Consider(tie.personAId, tie.personBId);
                Consider(tie.personBId, tie.personAId);
            }
            if (Stopwatch.GetTimestamp() - start < FrameBudget) continue;
            yield return null;
            if (!SameWorld()) yield break;
            start = Stopwatch.GetTimestamp();
        }
        if (!SameWorld()) yield break;
        if (spouseA >= 0L)
        {
            if (!blood.related || blood.lcaId < 0L)
            {
                string label = spouseA == pA && spouseB == pB ? L("cn_relationship_partner_link", "伴侣") : AffinityTitle();
                SetConnection(label, label);
            }
            IReadOnlyList<EvidenceNode> route = BuildEvidence(true, leftPaths.Route(spouseA), rightPaths.Route(spouseB), snapshots);
            _affinitySection.Show(string.Format(L("cn_relationship_marriage", "经 {0} 与 {1} 的伴侣记录相连"),
                Name(spouseA), Name(spouseB)), () => OpenEvidence(true, route));
        }
        else _affinitySection.Show(L("cn_relationship_affinity_unknown", "现有伴侣记录未确认姻亲"));
        _resolving = false;

        KinNode? Capture(long pId)
        {
            if (snapshots.TryGet(pId, out KinNode saved)) return saved;
            KinNode? current = Read(pId);
            if (current.HasValue) snapshots.Set(current.Value);
            return current;
        }

        void Consider(long pLeft, long pRight)
        {
            if (pLeft == pRight || !leftPaths.TryDistance(pLeft, out int left) ||
                !rightPaths.TryDistance(pRight, out int right)) return;
            int distance = left + right;
            if (distance > best || (distance == best &&
                (pLeft > spouseA || (pLeft == spouseA && pRight >= spouseB)))) return;
            best = distance;
            spouseA = pLeft;
            spouseB = pRight;
        }
    }

    internal static List<long> Path(Dictionary<long, AncestorStep> pSteps, long pAncestor)
    {
        var path = new List<long>();
        long id = pAncestor;
        while (pSteps.TryGetValue(id, out AncestorStep step))
        {
            path.Add(id);
            if (step.distance == 0) break;
            id = step.via;
        }
        return path;
    }

    private void ShowPerson(long pId, UiWindow pEvidence)
    {
        if (!SameWorld()) { pEvidence.Close(); return; }
        KinNode? snapshot = Read(pId);
        if (!snapshot.HasValue) return;
        UiWindow details = UiWindow.OpenModal(pEvidence.Content, L("cn_relationship_profile", "人物资料"), 560f, 420f, null);
        if (details == null) return;
        if (_profile != null) _profile.Close();
        _profile = details;
        Actor actor = ClanLineageCanvas.Live(pId);
        LineageIdentity identity = (_identities ??= new LineageIdentityIndex(null)).Resolve(pId, actor);
        BuildProfile(details, pId, snapshot.Value, identity);
        if (_locate != null)
            Button(details.Content, 12f, details.ContentHeight - 36f, 112f, L("cn_relationship_graph_locate", "在世系图定位"), () =>
            {
                if (_locate(pId)) _window.Close();
                else WorldTip.showNowTop(L("cn_relationship_graph_missing", "此人不在当前世系图"), false);
            });
        if (actor != null)
            Button(details.Content, details.ContentWidth - 114f, details.ContentHeight - 36f, 102f, L("cn_kin_locate", "地图定位"), () =>
            {
                Actor current = ClanLineageCanvas.Live(pId);
                if (current == null) return;
                _window.Close();
                ActionLibrary.openUnitWindow(current);
            });
    }

    private KinNode? Read(long pId)
    {
        if (_archive.TryGet(pId, out KinNode node)) return node;
        Actor actor = ClanLineageCanvas.Live(pId);
        return actor != null ? LineageLedger.ReadLiveKinNode(actor) : (KinNode?)null;
    }

    private string Name(long pId)
    {
        string name = ClanLineageCanvas.Live(pId)?.data.name;
        if (string.IsNullOrEmpty(name) && _archive.TryGet(pId, out KinNode node)) name = node.name;
        return string.IsNullOrEmpty(name) ? "#" + pId : name;
    }

    private string PersonText(long pId)
    {
        Actor actor = ClanLineageCanvas.Live(pId);
        KinNode? person = Read(pId);
        string text = Name(pId) + " #" + pId;
        if (actor?.clan != null) text += " · " + actor.clan.name;
        if (actor?.kingdom != null) text += " · " + actor.kingdom.name;
        if (person.HasValue)
        {
            if (person.Value.birth != KinNode.UNKNOWN_BIRTH)
                text += " · " + string.Format(L("cn_relationship_born", "出生 {0} 年"), person.Value.birth);
            if (person.Value.deathYear != KinNode.UNKNOWN_BIRTH)
                text += " · " + string.Format(L("cn_relationship_died", "去世 {0} 年"), person.Value.deathYear);
        }
        return text;
    }

    private static string L(string pKey, string pFallback) => UiKit.Localize(pKey, pFallback);

    private static UiToolbar.StoneButton Button(Transform pHost, float pX, float pY, float pWidth, string pText, Action pAction)
        => UiToolbar.CompactButton(pHost, "cn_relationship_button", pText, pX, pY,
            () => pAction(), UiToolbar.ButtonTone.Stone, pWidth, 28f, UiPalette.ReaderNoteSize);
}
