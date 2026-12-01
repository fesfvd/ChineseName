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
    public int foundedYear = -1;      // 立朝/开国的真实年份；-1 = 不可考（startYear 有回退，不能当证据）
    public int endYearExclusive;      // -1 = 本朝未终
    public bool current;
    public bool inferred;
    public string realm = string.Empty;
    public string dynastyName = string.Empty;   // 朝代名（10.8.7）：郭氏太原国；旧档无姓时等于国号
    public long founderId = -1L;
    public string founderName = string.Empty;

    public int retainedRulers = -1;
    public int Rulers { get { return retainedRulers >= 0 ? retainedRulers : end - start; } }

    /// <summary>朝标题用的名字：有王室姓时是朝代名，旧档无姓时退回国号。</summary>
    public string DynastyLabel { get { return string.IsNullOrEmpty(dynastyName) ? realm : dynastyName; } }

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
        if (pLedger == null || pLedger.records == null) return new List<DynastyEpoch>();
        return Build(pLedger, LineageLedger.PolitiesOf(pLedger.kingdomId));
    }

    /// <summary>
    /// 同上，但朝表由调用方一次取好再传入：判号一次要切多次朝时（一条死亡记录同时定谥、
    /// 定庙号，或整本重算），<see cref="LineageLedger.PolitiesOf"/> 不必按记录重复建列表。
    /// </summary>
    internal static List<DynastyEpoch> Build(KingdomLedger pLedger, List<PolityView> pDynasties)
    {
        List<DynastyEpoch> epochs = new List<DynastyEpoch>();
        if (pLedger == null || pLedger.records == null) return epochs;

        List<PolityView> dynasties = pDynasties;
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
                    foundedYear = polity.foundedYear,
                    endYearExclusive = polity.endedYear > 0 ? polity.endedYear + 1 : -1,
                    current = polity.current, inferred = polity.derived, realm = polity.realm,
                    dynastyName = polity.dynastyName, retainedRulers = rulers,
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
                    start = start, end = i, startYear = YearOf(founder), foundedYear = YearOf(founder),
                    endYearExclusive = i < pLedger.records.Count ? YearOf(pLedger.records[i]) : -1,
                    current = i == pLedger.records.Count, inferred = startInferred,
                    realm = RealmOf(founder, pLedger.name), founderId = founder == null ? -1 : founder.toId,
                    founderName = founder == null ? string.Empty : founder.toName });
                start = i;
                startInferred = inferred;
            }
        }

        // 旧账本没有王室姓可考：朝代名退回国号（10.8.7 退化规则），显示层不必各自判空。
        for (int i = 0; i < epochs.Count; i++)
            if (string.IsNullOrEmpty(epochs[i].dynastyName)) epochs[i].dynastyName = epochs[i].realm;

        return epochs;
    }

    /// <summary>取某条记录所在的朝；找不到返回 null。</summary>
    internal static DynastyEpoch EpochOf(KingdomLedger pLedger, ReignRecord pRecord)
    {
        if (pLedger == null || pLedger.records == null || pRecord == null) return null;
        return EpochOf(pLedger, Build(pLedger), pRecord);
    }

    /// <summary>同上，复用调用方已建好的朝表与已取好的朝表有无标志（一次判号多次查朝）。</summary>
    internal static DynastyEpoch EpochOf(KingdomLedger pLedger, List<DynastyEpoch> pEpochs,
        bool pHasDynasties, ReignRecord pRecord)
    {
        if (pLedger == null || pLedger.records == null || pRecord == null || pEpochs == null) return null;
        if (pHasDynasties)
            return pRecord.dynastyIndex <= 0 ? null : pEpochs.Find(e => e.index == pRecord.dynastyIndex);
        return Find(pEpochs, pLedger.records.IndexOf(pRecord));
    }

    /// <summary>同 <see cref="EpochOf(KingdomLedger, List{DynastyEpoch}, bool, ReignRecord)"/>，朝表有无按账本现取。</summary>
    internal static DynastyEpoch EpochOf(KingdomLedger pLedger, List<DynastyEpoch> pEpochs, ReignRecord pRecord)
    {
        bool hasDynasties = pLedger != null && LineageLedger.PolitiesOf(pLedger.kingdomId).Count > 0;
        return EpochOf(pLedger, pEpochs, hasDynasties, pRecord);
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
    /// 朝界只认AccessionKinds.StartsDynasty；旧Usurped保留旧义，主动宗室夺位不切朝。
    /// P5 前旧档没有这个字段，退回旧代码实际重算世次的条件：
    /// 无共同祖先、异姓、非复辟、世次归 1。同族入继不切朝。
    /// </summary>
    internal static bool StartsEpoch(ReignRecord pRecord, out bool pInferred)
    {
        pInferred = false;
        if (pRecord == null) return false;
        if (pRecord.restored && !AccessionKinds.IsActiveCoup(pRecord.accessionKind)) return false;

        if (!string.IsNullOrEmpty(pRecord.accessionKind))
            return AccessionKinds.StartsDynasty(pRecord.accessionKind);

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
