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
/// 朝界只由 <see cref="DynastyEpochs.StartsEpoch"/> 判：P5 起看 accessionKind，
/// P5 前旧档才退回「无共同祖先、异姓、非复辟、世次归 1」。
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

    public int Rulers { get { return end - start; } }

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
        if (pLedger == null || pLedger.records == null || pLedger.records.Count == 0) return epochs;

        List<int> starts = new List<int> { 0 };
        List<bool> inferred = new List<bool> { false };
        for (int i = 1; i < pLedger.records.Count; i++)
        {
            bool boundaryInferred;
            if (!StartsEpoch(pLedger.records[i], out boundaryInferred)) continue;
            starts.Add(i);
            inferred.Add(boundaryInferred);
        }

        for (int k = 0; k < starts.Count; k++)
        {
            int start = starts[k];
            int end = k + 1 < starts.Count ? starts[k + 1] : pLedger.records.Count;
            ReignRecord founder = pLedger.records[start];

            epochs.Add(new DynastyEpoch
            {
                index = k + 1,
                start = start,
                end = end,
                startYear = YearOf(founder),
                endYearExclusive = k + 1 < starts.Count ? YearOf(pLedger.records[end]) : -1,
                current = k + 1 == starts.Count,
                inferred = inferred[k],
                realm = RealmOf(founder, pLedger.name),
                founderId = founder == null ? -1L : founder.toId,
                founderName = founder == null ? string.Empty : (founder.toName ?? string.Empty)
            });
        }

        // v12：朝表是唯一事实。段数与朝数相同时，国号、太祖、起年、推导标记一律以朝表为准；
        // 段数对不上（旧档裁剪）时保留流水切出来的结果，宁可退化也不猜配。
        List<PolityView> dynasties = LineageLedger.PolitiesOf(pLedger.kingdomId);
        if (dynasties.Count == epochs.Count)
        {
            for (int k = 0; k < epochs.Count; k++)
            {
                PolityView polity = dynasties[k];
                DynastyEpoch epoch = epochs[k];
                if (polity == null || epoch == null) continue;

                // 朝表是唯一事实：国号为空也要照抄成空，不能退回流水里那个可能错的旧值。
                epoch.realm = polity.realm ?? string.Empty;
                if (!string.IsNullOrEmpty(polity.founderName)) epoch.founderName = polity.founderName;
                if (polity.foundedYear > 0) epoch.startYear = polity.foundedYear;
                if (polity.index > 0) epoch.index = polity.index;
                epoch.current = polity.current;
                epoch.inferred = epoch.inferred || polity.derived;
            }
        }

        return epochs;
    }

    /// <summary>取某条记录所在的朝；找不到返回 null。</summary>
    internal static DynastyEpoch EpochOf(KingdomLedger pLedger, ReignRecord pRecord)
    {
        if (pLedger == null || pLedger.records == null || pRecord == null) return null;
        return Find(Build(pLedger), pLedger.records.IndexOf(pRecord));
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
