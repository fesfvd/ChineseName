using System;
using System.Collections.Generic;

namespace Chinese_Name.debug
{
    internal enum CountryLiveState { Unknown, Alive, Absent }

    /// <summary>开窗时采集的活态边界；未知与账本有据终局分别保留。</summary>
    internal sealed class CountryReadContext
    {
        internal readonly int currentYear;
        private readonly Dictionary<long, CountryLiveState> _states;

        internal CountryReadContext(int pCurrentYear, Dictionary<long, CountryLiveState> pStates)
        {
            currentYear = pCurrentYear;
            _states = new Dictionary<long, CountryLiveState>(pStates);
        }

        internal CountryLiveState LiveState(long pKingdomId)
        {
            CountryLiveState state;
            return _states.TryGetValue(pKingdomId, out state) ? state : CountryLiveState.Unknown;
        }
    }

    /// <summary>国家目录只读事实投影：不采集活游戏对象，不持有视觉资源。</summary>
    internal static class CountryReadModel
    {
        /// <summary>目录排序（窗口按钮行单选）。默认与既有目录一致：终年由近及远。</summary>
        internal enum CountryIndexSort
        {
            RecentEnd = 0,   // 最近灭亡
            LongestSpan = 1, // 国祚最久
            LargestPeak = 2  // 峰值最大
        }

        /// <summary>目录过滤（窗口按钮行单选）。亡因口径与 EndKind 同源。</summary>
        internal enum CountryIndexFilter
        {
            All = 0,
            RemovedOnly = 1,    // 只看国除
            DynastyFallOnly = 2,// 只看改朝
            UsurpedOnly = 3     // 只看篡位（朝代被篡，国号与国家不变，宪法 10.8.10）
        }

        /// <summary>目录一行：一个政体（前朝一行政体，已亡国的本朝一行，含今存模式时含存续本朝）。</summary>
        internal sealed class Row
        {
            internal PolityView polity;
            internal string displayName = string.Empty;
            internal int firstSeenYear = -1;
            /// <summary>所属王国总朝次数（>=1）。</summary>
            internal int polityCount = 1;
            /// <summary>是否为当前仍在存续的本朝。</summary>
            internal bool isAlivePolity;
            /// <summary>上一朝代名（同国前朝；无则为空）。</summary>
            internal string prevDynastyName = string.Empty;
            /// <summary>下一朝代名（同国后朝；无则为空）。</summary>
            internal string nextDynastyName = string.Empty;
            /// <summary>峰值人口（历任快照上限）：reignPopulation / 卸任 endPopulation / 亡国 endPopulation 取最大；-1 = 未载。</summary>
            internal int peakPopulation = -1;
            /// <summary>国祚年数（排序键）：起年=建国年>0 否则始见年；终年=灭亡年>0 否则当年；起年无据则 -1。</summary>
            internal int spanYears = -1;
            /// <summary>只读复国期视图（零副作用）：处于宣称期内且无存续复国政权时为 true。</summary>
            internal bool restorationActive;
            internal int restorationRemainingYears = -1;
            internal bool restorationBlockedBySurvivor;
        }

        // ------------------------------------------------------------ 数据

        internal static List<Row> Gather(CountryReadContext pContext, CountryIndexSort pSort, CountryIndexFilter pFilter, string pUnnamed)
        {
            return Gather(pContext, pSort, pFilter, false, null, pUnnamed);
        }

        /// <summary>
        /// 目录数据源 = 各国政体摊平（D109）：默认只列已终结政体，开启 pIncludeAlive 后
        /// 一并纳入存续国本朝；pQuery 支持按朝代名/国号/国名/开国君/末君关键词实时检索。
        /// </summary>
        internal static List<Row> Gather(CountryReadContext pContext, CountryIndexSort pSort, CountryIndexFilter pFilter,
                                         bool pIncludeAlive, string pQuery, string pUnnamed)
        {
            int current_year = pContext.currentYear;
            string[] terms = SplitQuery(pQuery);
            List<Row> rows = new List<Row>();
            IReadOnlyList<CountryRecord> all = LineageLedger.Countries();
            for (int i = 0; i < all.Count; i++)
            {
                CountryRecord record = all[i];
                if (record == null || record.kingdomId < 0L) continue;

                bool gone = IsPast(record, pContext);
                List<PolityView> polities = LineageLedger.PolitiesOf(record.kingdomId);
                int peak = -1;
                bool peak_done = false;
                for (int k = 0; k < polities.Count; k++)
                {
                    PolityView polity = polities[k];
                    if (polity == null) continue;
                    bool alivePolity = polity.current && !gone;
                    if (alivePolity && !pIncludeAlive) continue;
                    if (pFilter == CountryIndexFilter.RemovedOnly &&
                        (alivePolity || !string.Equals(polity.endKind, CountryEndKind.Removed, StringComparison.Ordinal))) continue;
                    if (pFilter == CountryIndexFilter.DynastyFallOnly &&
                        (alivePolity || !string.Equals(polity.endKind, CountryEndKind.DynastyFall, StringComparison.Ordinal))) continue;
                    if (pFilter == CountryIndexFilter.UsurpedOnly &&
                        (alivePolity || !string.Equals(polity.endKind, CountryEndKind.Usurped, StringComparison.Ordinal))) continue;

                    string prevName = k > 0 && polities[k - 1] != null ? Name(polities[k - 1], pUnnamed) : string.Empty;
                    string nextName = k + 1 < polities.Count && polities[k + 1] != null ? Name(polities[k + 1], pUnnamed) : string.Empty;
                    if (terms != null && !MatchesQuery(polity, prevName, nextName, terms)) continue;

                    if (!peak_done)
                    {
                        peak = CountryPeak(record);
                        peak_done = true;
                    }

                    Row row = new Row
                    {
                        polity = polity,
                        displayName = Name(polity, pUnnamed),
                        firstSeenYear = record.firstSeenYear,
                        polityCount = polities.Count,
                        isAlivePolity = alivePolity,
                        prevDynastyName = prevName,
                        nextDynastyName = nextName
                    };
                    row.peakPopulation = peak;
                    row.spanYears = CountryHistoryReport.PolityYears(polity, current_year);
                    if (!alivePolity)
                    {
                        RestorationMandateView mandate = LineageLedger.ReadRestorationMandateStatus(
                            polity.kingdomId, polity.index, current_year);
                        if (mandate != null)
                        {
                            row.restorationActive = mandate.active;
                            row.restorationRemainingYears = mandate.remainingYears;
                            row.restorationBlockedBySurvivor = mandate.blockedBySurvivor;
                        }
                    }
                    rows.Add(row);
                }
            }

            switch (pSort)
            {
                case CountryIndexSort.LongestSpan: rows.Sort(CompareLongestSpan); break;
                case CountryIndexSort.LargestPeak: rows.Sort(CompareLargestPeak); break;
                default: rows.Sort(Compare); break;
            }
            return rows;
        }

        private static string[] SplitQuery(string pQuery)
        {
            if (string.IsNullOrWhiteSpace(pQuery)) return null;
            string[] raw = pQuery.Trim().Split(new[] { ' ', '\t', '　' }, StringSplitOptions.RemoveEmptyEntries);
            return raw.Length == 0 ? null : raw;
        }

        private static bool MatchesQuery(PolityView pPolity, string pPrevName, string pNextName, string[] pTerms)
        {
            for (int i = 0; i < pTerms.Length; i++)
            {
                string term = pTerms[i];
                bool hit = ContainsText(pPolity.dynastyName, term)
                    || ContainsText(pPolity.realm, term)
                    || ContainsText(pPolity.name, term)
                    || ContainsText(pPolity.firstName, term)
                    || ContainsText(pPolity.founderName, term)
                    || ContainsText(pPolity.lastKingName, term)
                    || ContainsText(pPolity.endedByName, term)
                    || ContainsText(pPrevName, term)
                    || ContainsText(pNextName, term);
                if (!hit) return false;
            }
            return true;
        }

        private static bool ContainsText(string pSource, string pTerm)
        {
            return !string.IsNullOrEmpty(pSource)
                && pSource.IndexOf(pTerm, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>峰值人口：历任快照（即位 reignPopulation、卸任 endPopulation）与亡国终局取最大；全无则 -1。</summary>
        private static int CountryPeak(CountryRecord pRecord)
        {
            int peak = -1;
            IReadOnlyList<ReignRecord> reigns = LineageLedger.ReignRecordsOf(pRecord.kingdomId);
            for (int i = 0; i < reigns.Count; i++)
            {
                ReignRecord reign = reigns[i];
                if (reign == null) continue;
                if (reign.reignPopulation > peak) peak = reign.reignPopulation;
                if (reign.statsKnown && reign.endPopulation > peak) peak = reign.endPopulation;
            }
            if (pRecord.endStatsKnown && pRecord.endPopulation > peak) peak = pRecord.endPopulation;
            return peak;
        }

        /// <summary>今存居前；其后按终年由近及远；终年未载者列后；再按始见年与国名定序。</summary>
        internal static int Compare(Row pLeft, Row pRight)
        {
            PolityView left = pLeft == null ? null : pLeft.polity;
            PolityView right = pRight == null ? null : pRight.polity;
            if (left == null || right == null) return left == null ? 1 : -1;

            if (pLeft.isAlivePolity != pRight.isAlivePolity) return pLeft.isAlivePolity ? -1 : 1;
            if (pLeft.isAlivePolity && pRight.isAlivePolity)
            {
                int bySpan = pRight.spanYears.CompareTo(pLeft.spanYears);
                if (bySpan != 0) return bySpan;
                return string.Compare(pLeft.displayName, pRight.displayName, StringComparison.Ordinal);
            }

            if (left.endedKnown != right.endedKnown) return left.endedKnown ? -1 : 1;

            if (left.endedKnown)
            {
                int left_year = left.endedYear > 0 ? left.endedYear : int.MinValue;
                int right_year = right.endedYear > 0 ? right.endedYear : int.MinValue;
                int by_end = right_year.CompareTo(left_year);
                if (by_end != 0) return by_end;
            }

            int by_seen = pRight.firstSeenYear.CompareTo(pLeft.firstSeenYear);
            if (by_seen != 0) return by_seen;
            return string.Compare(left.name, right.name, StringComparison.Ordinal);
        }

        /// <summary>国祚最久：spanYears 降序，未载（-1）排最后；平手走通用定序链。</summary>
        internal static int CompareLongestSpan(Row pLeft, Row pRight)
        {
            int by_span = pRight.spanYears.CompareTo(pLeft.spanYears);
            if (by_span != 0) return by_span;
            return Compare(pLeft, pRight);
        }

        /// <summary>峰值最大：peakPopulation 降序，未载（-1）排最后；平手走通用定序链。</summary>
        internal static int CompareLargestPeak(Row pLeft, Row pRight)
        {
            int by_peak = pRight.peakPopulation.CompareTo(pLeft.peakPopulation);
            if (by_peak != 0) return by_peak;
            return Compare(pLeft, pRight);
        }

        internal static bool IsPast(CountryRecord pRecord, CountryReadContext pContext)
        {
            if (pRecord == null) return false;
            if (pRecord.HasEnded()) return true;
            // 旧档终局失载仍查本次活态快照；世界切换时沿用原目录的保守收录口径。
            return pContext.LiveState(pRecord.kingdomId) != CountryLiveState.Alive;
        }

        internal static string Name(PolityView pPolity, string pUnnamed)
        {
            if (!string.IsNullOrEmpty(pPolity.dynastyName)) return pPolity.dynastyName;
            return string.IsNullOrEmpty(pPolity.name) ? pUnnamed : pPolity.name;
        }

        /// <summary>稳定朝次到旧报告一基位置的唯一转换；未知 ID 与 0 沿用本朝默认。</summary>
        internal static int ReportPosition(IReadOnlyList<PolityView> pPolities, int pPolityIndex)
        {
            for (int i = 0; i < pPolities.Count; i++)
                if (pPolities[i] != null && pPolities[i].index == pPolityIndex) return i + 1;
            return pPolities.Count;
        }
    }
}
