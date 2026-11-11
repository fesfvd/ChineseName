using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>本纪/国史显示范围：只铺本朝，或铺全部朝代。</summary>
internal enum DynastyScope
{
    Current = 0,
    All = 1
}

/// <summary>
/// 一朝在本国账本 records 里的连续区间。纯派生视图，不落盘。
/// 朝表与王任外键决定归属；区间仅供布局。未知外键不得因落在区间内归入该朝。
/// 无朝表的独立旧账本保留 accessionKind 的只读退化视图。
/// </summary>
internal sealed class DynastyEpoch
{
    public int index;
    public int start;
    public int end;
    public int startYear;
    public int endYearExclusive;      // -1 = 本朝未终
    public bool current;
    public bool inferred;
    public string realm = string.Empty;
    public long founderId = -1L;
    public string founderName = string.Empty;

    public int retainedRulers = -1;
    public int Rulers { get { return retainedRulers >= 0 ? retainedRulers : end - start; } }

    /// <summary>享国年数：元年算一年；同年再改朝按一年计。</summary>
    public int Duration(int pCurrentYear)
    {
        int endYear = endYearExclusive > 0 ? endYearExclusive : pCurrentYear + 1;
        int years = endYear - startYear;
        return years > 0 ? years : 1;
    }
}

internal static class DynastyEpochs
{
    /// <summary>按账本顺序切朝。空账本返回空表。</summary>
    internal static List<DynastyEpoch> Build(KingdomLedger pLedger)
    {
        List<DynastyEpoch> epochs = new List<DynastyEpoch>();
        if (pLedger == null || pLedger.records == null) return epochs;

        List<PolityView> dynasties = LineageLedger.PolitiesOf(pLedger.kingdomId);
        if (dynasties.Count > 0)
        {
            foreach (PolityView polity in dynasties)
            {
                int first = -1, last = -1, rulers = 0;
                for (int i = 0; i < pLedger.records.Count; i++)
                    if (pLedger.records[i] != null && pLedger.records[i].dynastyIndex == polity.index)
                    { if (first < 0) first = i; last = i; rulers++; }
                epochs.Add(new DynastyEpoch {
                    index = polity.index, start = first < 0 ? 0 : first, end = last < 0 ? 0 : last + 1,
                    startYear = polity.foundedYear > 0 ? polity.foundedYear : first >= 0 ? YearOf(pLedger.records[first]) : -1,
                    endYearExclusive = polity.endedYear > 0 ? polity.endedYear + 1 : -1,
                    current = polity.current, inferred = polity.derived, realm = polity.realm, retainedRulers = rulers,
                    founderName = polity.founderName
                });
            }
        }
        else
        {
            // Standalone legacy views remain readable without inventing persisted facts.
            int start = 0;
            bool startInferred = false;
            for (int i = 1; i <= pLedger.records.Count; i++)
            {
                bool inferred = false;
                if (i < pLedger.records.Count && !StartsEpoch(pLedger.records[i], out inferred)) continue;
                ReignRecord founder = pLedger.records[start];
                epochs.Add(new DynastyEpoch { index = founder != null && founder.dynastyIndex > 0 ? founder.dynastyIndex : epochs.Count + 1,
                    start = start, end = i, startYear = YearOf(founder),
                    endYearExclusive = i < pLedger.records.Count ? YearOf(pLedger.records[i]) : -1,
                    current = i == pLedger.records.Count, inferred = startInferred,
                    realm = RealmOf(founder, pLedger.name), founderId = founder == null ? -1 : founder.toId,
                    founderName = founder == null ? string.Empty : founder.toName });
                start = i;
                startInferred = inferred;
            }
        }

        return epochs;
    }

    /// <summary>取某条记录所在的朝；找不到返回 null。</summary>
    internal static DynastyEpoch EpochOf(KingdomLedger pLedger, ReignRecord pRecord)
    {
        if (pLedger == null || pLedger.records == null || pRecord == null) return null;
        List<DynastyEpoch> epochs = Build(pLedger);
        if (LineageLedger.PolitiesOf(pLedger.kingdomId).Count > 0)
            return pRecord.dynastyIndex <= 0 ? null : epochs.Find(e => e.index == pRecord.dynastyIndex);
        return Find(epochs, pLedger.records.IndexOf(pRecord));
    }

    /// <summary>在已建好的朝表里按记录下标找朝。</summary>
    internal static DynastyEpoch Find(List<DynastyEpoch> pEpochs, int pRecordIndex)
    {
        if (pEpochs == null || pRecordIndex < 0) return null;
        for (int i = 0; i < pEpochs.Count; i++)
        {
            DynastyEpoch epoch = pEpochs[i];
            if (pRecordIndex >= epoch.start && pRecordIndex < epoch.end) return epoch;
        }
        return null;
    }

    /// <summary>
    /// 朝界：P5 起只认 accessionKind == DynastyFounded。
    /// P5 前旧档没有这个字段，退回旧代码实际重算世次的条件：
    /// 无共同祖先、异姓、非复辟、世次归 1。同族入继不切朝。
    /// </summary>
    internal static bool StartsEpoch(ReignRecord pRecord, out bool pInferred)
    {
        pInferred = false;
        if (pRecord == null) return false;
        if (pRecord.restored) return false;

        if (!string.IsNullOrEmpty(pRecord.accessionKind))
            return pRecord.accessionKind == AccessionKinds.DynastyFounded;

        if (pRecord.degree == (int)KinDegree.Unrelated
            && !pRecord.sameClan
            && pRecord.dynastyGeneration <= 1)
        {
            pInferred = true;
            return true;
        }

        return false;
    }

    private static int YearOf(ReignRecord pRecord)
    {
        return pRecord == null || pRecord.year <= 0 ? 1 : pRecord.year;
    }

    private static string RealmOf(ReignRecord pRecord, string pFallback)
    {
        string realm = pRecord == null ? null : pRecord.realm;
        if (!string.IsNullOrEmpty(realm)) return realm.Trim();
        return string.IsNullOrEmpty(pFallback) ? string.Empty : pFallback.Trim();
    }
}
