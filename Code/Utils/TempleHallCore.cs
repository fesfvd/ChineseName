using System;
using System.Collections.Generic;
using System.Text;

namespace Chinese_Name.utils;

internal sealed class TempleReignFact
{
    public long sourceKingdomId = -1;
    public int sourceDynastyIndex;
    public int stageOrder;
    public string sourceStage = string.Empty;
    public long actorId = -1, reignId = -1;
    public string actorName = string.Empty, autoTemple = string.Empty, effectiveTemple = string.Empty, absenceReason = string.Empty;
    public int sequence, startYear = -1, endYear = -1, dynastyGeneration = -1, templeDecreeMode;
    public bool deceased, generationKnown, restorationSuccess;
}
internal sealed class TemplePersonFact
{
    public long actorId = -1, partnerId = -1, lastPartnerId = -1;
    public string actorName = string.Empty;
}
internal sealed class TempleTablet
{
    public long actorId;
    public string actorName = string.Empty, temple = string.Empty, absenceReason = string.Empty;
    public int dynastyGeneration;
    public bool generationKnown, orderFallback, decreed, restorationSuccess;
    public List<TempleReignFact> reigns = new List<TempleReignFact>();
    public List<TemplePersonFact> consorts = new List<TemplePersonFact>();
}
internal sealed class TempleHallResult
{
    public TempleTablet centerFounder;
    public bool missingFounder;
    public List<TempleTablet> ancestors = new List<TempleTablet>();
    public List<TempleTablet> leftZhao = new List<TempleTablet>();
    public List<TempleTablet> rightMu = new List<TempleTablet>();
    public List<TempleTablet> unenshrined = new List<TempleTablet>();
}
internal sealed class TempleDecreeValidation
{
    public bool valid;
    public string error = string.Empty, normalizedTemple = string.Empty;
}

/// <summary>同国同朝的正殿、别录与敕定校验，输入须经只读装配层按朝过滤。</summary>
internal static class TempleHallCore
{
    public static TempleHallResult Build(IList<TempleReignFact> pReigns, IList<TemplePersonFact> pPeople)
    {
        var result = new TempleHallResult();
        var grouped = new Dictionary<long, List<TempleReignFact>>();
        if (pReigns != null) foreach (TempleReignFact r in pReigns)
        {
            if (r == null || r.actorId < 0) continue;
            List<TempleReignFact> list;
            if (!grouped.TryGetValue(r.actorId, out list)) grouped[r.actorId] = list = new List<TempleReignFact>();
            list.Add(r);
        }
        var people = new Dictionary<long, TemplePersonFact>();
        if (pPeople != null) foreach (TemplePersonFact p in pPeople)
            if (p != null && p.actorId >= 0 && !people.ContainsKey(p.actorId)) people[p.actorId] = p;
        var tablets = new List<TempleTablet>();
        foreach (List<TempleReignFact> list in grouped.Values)
        {
            list.Sort(CompareReigns);
            if (!list.Exists(r => r.deceased)) continue;
            TempleReignFact first = list[0];
            bool revoked = list.Exists(r => r.templeDecreeMode == 2);
            // 玩家敕定在各任一致；自动旧事实允许某次复辟未发号，取首个有据有效号。
            TempleReignFact titled = revoked ? null : list.Find(r => !string.IsNullOrEmpty(r.effectiveTemple));
            var tablet = new TempleTablet { actorId = first.actorId, actorName = first.actorName ?? string.Empty,
                dynastyGeneration = first.dynastyGeneration, generationKnown = first.generationKnown && first.dynastyGeneration > 0,
                temple = titled == null ? string.Empty : titled.effectiveTemple,
                decreed = list.Exists(r => r.templeDecreeMode != 0),
                restorationSuccess = list.Exists(r => r.restorationSuccess) };
            foreach (TempleReignFact r in list) tablet.reigns.Add(Copy(r));
            if (titled == null)
            {
                tablet.absenceReason = list.Exists(r => r.templeDecreeMode == 2) ? "Revoked" : string.Empty;
                if (tablet.absenceReason.Length == 0)
                {
                    TempleReignFact reason = list.Find(r => !string.IsNullOrEmpty(r.absenceReason));
                    tablet.absenceReason = reason == null ? "NotGranted" : reason.absenceReason;
                }
            }
            TemplePersonFact person;
            if (people.TryGetValue(first.actorId, out person))
            {
                AddConsort(tablet, person.partnerId, people);
                AddConsort(tablet, person.lastPartnerId, people);
            }
            tablets.Add(tablet);
        }
        tablets.Sort((a, b) => CompareReigns(a.reigns[0], b.reigns[0]));
        int fallback = 0;
        foreach (TempleTablet tablet in tablets)
        {
            if (tablet.absenceReason == "Revoked" ||
                (string.IsNullOrEmpty(tablet.temple) && !tablet.restorationSuccess))
            { result.unenshrined.Add(tablet); continue; }
            if (tablet.temple.IndexOf('祖') >= 0)
            {
                if (result.centerFounder == null) result.centerFounder = tablet;
                else result.ancestors.Add(tablet);
                continue;
            }
            bool left;
            if (tablet.generationKnown) left = tablet.dynastyGeneration % 2 == 0;
            else { tablet.orderFallback = true; left = fallback++ % 2 == 0; }
            (left ? result.leftZhao : result.rightMu).Add(tablet);
        }
        result.missingFounder = result.centerFounder == null;
        return result;
    }

    public static TempleDecreeValidation ValidateTempleDecree(IList<TempleReignFact> pReigns,
        long pActorId, int pMode, string pTemple)
    {
        if (pMode < 0 || pMode > 2) return Invalid("temple_invalid_mode");
        var target = new List<TempleReignFact>();
        if (pReigns != null) foreach (TempleReignFact r in pReigns)
            if (r != null && r.actorId == pActorId) target.Add(r);
        if (pActorId < 0 || target.Count == 0) return Invalid("temple_actor_not_found");
        if (!target.Exists(r => r.deceased)) return Invalid("temple_deceased_required");
        string name = string.Empty;
        var restoredNames = new HashSet<string>();
        if (pMode == 1)
        {
            var text = new StringBuilder();
            if (pTemple != null) foreach (char ch in pTemple) if (!char.IsWhiteSpace(ch)) text.Append(ch);
            name = text.ToString();
            foreach (char ch in name)
                if (!IsBmpHan(ch)) return Invalid("temple_invalid_characters");
            if (name.Length < 2 || name.Length > 4) return Invalid("temple_invalid_length");
            restoredNames.Add(name);
        }
        else if (pMode == 0)
        {
            foreach (TempleReignFact r in target)
            {
                if (string.IsNullOrEmpty(r.autoTemple)) continue;
                restoredNames.Add(r.autoTemple);
            }
        }
        if (restoredNames.Count > 0 && pReigns != null) foreach (TempleReignFact other in pReigns)
            if (other != null && other.actorId != pActorId && restoredNames.Contains(other.effectiveTemple))
                return Invalid("temple_duplicate");
        return new TempleDecreeValidation { valid = true, normalizedTemple = pMode == 1 ? name : string.Empty };
    }

    private static bool IsBmpHan(char c)
    { return c >= '\u3400' && c <= '\u4dbf' || c >= '\u4e00' && c <= '\u9fff' || c >= '\uf900' && c <= '\ufaff'; }
    private static TempleDecreeValidation Invalid(string key) { return new TempleDecreeValidation { error = key }; }
    private static int CompareReigns(TempleReignFact a, TempleReignFact b)
    {
        int n = a.stageOrder.CompareTo(b.stageOrder);
        if (n == 0) n = Order(a.sequence).CompareTo(Order(b.sequence));
        if (n == 0) n = Order(a.startYear).CompareTo(Order(b.startYear));
        if (n == 0) n = a.reignId.CompareTo(b.reignId);
        return n != 0 ? n : a.actorId.CompareTo(b.actorId);
    }
    private static int Order(int value) { return value > 0 ? value : int.MaxValue; }
    private static void AddConsort(TempleTablet t, long id, Dictionary<long, TemplePersonFact> people)
    {
        TemplePersonFact p;
        if (id < 0 || id == t.actorId || t.consorts.Exists(c => c.actorId == id) ||
            !people.TryGetValue(id, out p) || string.IsNullOrEmpty(p.actorName)) return;
        t.consorts.Add(new TemplePersonFact { actorId = p.actorId, actorName = p.actorName,
            partnerId = p.partnerId, lastPartnerId = p.lastPartnerId });
    }
    private static TempleReignFact Copy(TempleReignFact r)
    {
        return new TempleReignFact { actorId = r.actorId, reignId = r.reignId, actorName = r.actorName,
            sourceKingdomId = r.sourceKingdomId, sourceDynastyIndex = r.sourceDynastyIndex, sourceStage = r.sourceStage,
            stageOrder = r.stageOrder,
            autoTemple = r.autoTemple, effectiveTemple = r.effectiveTemple, absenceReason = r.absenceReason,
            sequence = r.sequence, startYear = r.startYear, endYear = r.endYear, dynastyGeneration = r.dynastyGeneration,
            templeDecreeMode = r.templeDecreeMode, deceased = r.deceased, generationKnown = r.generationKnown,
            restorationSuccess = r.restorationSuccess };
    }
}
