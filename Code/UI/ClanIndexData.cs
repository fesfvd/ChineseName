using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔氏族」目录的只读数据层（D151 期一）。
    ///
    /// 只读账本里的氏族档案与世界里的族名，不反推史实：立族年没记录就写「年份未载」，
    /// 终年只在消亡钩子确认后才有。关系边同样只读 ClanTies（婚姻双向 + 分家派生），
    /// 这里只负责把 id 翻成当前可读的名字与一句话。所有可见文案都走 Locale，简繁一致。
    /// </summary>
    internal static partial class ClanIndexData
    {
        /// <summary>目录排序（窗口按钮行单选）。Catalog = 既有编目（已亡在前、存续按峰值殿后）。</summary>
        internal enum ClanIndexSort
        {
            Catalog = 0,     // 编目（默认；已亡按终年由近及远，即「最近灭亡」）
            LongestSpan = 1, // 存续最久
            LargestPeak = 2  // 峰值最大
        }

        /// <summary>目录范围（窗口顶行单选）：含今存 / 仅存续 / 仅往昔。</summary>
        internal enum ClanIndexScope
        {
            All = 0,
            LiveOnly = 1,
            PastOnly = 2
        }

        /// <summary>目录过滤（窗口按钮单选）。亡因口径与 EndKindText 同源。</summary>
        internal enum ClanIndexFilter
        {
            All = 0,
            LiveOnly = 1,       // 兼容旧调用：只看存续
            ExtinctOnly = 2,    // 只看绝嗣
            DisbandedOnly = 3,  // 只看散族
            EnforcedOnly = 4    // 只看被并裁
        }

        internal sealed class Row
        {
            public long id;
            public string name;
            public string firstName;
            public string surname;
            public long founderId = -1L;
            public string founder;
            public long parentClanId = -1L;
            public string parentClanName;
            public string foundingCause;
            public string foundingCauseText;
            public int foundedYear = -1;
            public bool foundedKnown;
            public int firstSeenYear = -1;
            public int endedYear = -1;
            public bool ended;
            public string endKind;
            public int peakSize;
            public int lastSize;
            public string span;
            public string status;
            /// <summary>存续年数（排序键）：起年=立族年>0 否则始见年；终年=灭亡年>0 否则当年；起年无据则 -1。</summary>
            public int spanYears = -1;
            /// <summary>门第最高档快照（O(1) 直读账本）。</summary>
            public int pedigreeTier = PedigreeTierCore.None;
            public int pedigreeYear = -1;
            public string pedigreeName;
            public int booksAuthored;
            public int imperialReigns;
            public bool hasLiveClan;
            public bool hasLineageSnapshot;
            /// <summary>家风持久化快照（O(1) 直读 ClanRecord，严禁在目录循环全表扫摘要）。</summary>
            public string ethos;
            public string ethosName;
            public int ethosYear = -1;
            public string prevEthos;
            public int ethosShiftedYear = -1;
        }

        internal sealed class Relation
        {
            public bool marriage;
            public long peerId;
            public string peerName;
            /// <summary>对族是否已亡。活氏族页里点得进对族，已亡只留记录（无原版氏族页可开）。</summary>
            public bool peerEnded;
            public int year = -1;
            public string text;
        }

        /// <summary>
        /// 目录数据源（带范围、亡因、关键词检索与排序）：排序键在收数时一次算好，
        /// 比较函数只碰 Row 字段（确定性，口径与 CountryIndexData 同链）。
        /// </summary>
        internal static List<Row> Gather(ClanIndexSort pSort, ClanIndexFilter pFilter)
        {
            return Gather(pSort, ClanIndexScope.All, pFilter, null);
        }

        internal static List<Row> Gather(ClanIndexSort pSort, ClanIndexScope pScope,
                                         ClanIndexFilter pFilter, string pQuery)
        {
            int current_year = Date.getCurrentYear();
            string[] terms = SplitTerms(pQuery);
            KinGraph graph = LineageLedger.Graph;
            List<Row> rows = new List<Row>();
            IReadOnlyList<ClanRecord> records = LineageLedger.Clans();
            for (int i = 0; i < records.Count; i++)
            {
                ClanRecord record = records[i];
                if (record == null) continue;

                Row row = new Row();
                row.id = record.clanId;
                row.name = ClanName(record);
                string first = record.FirstName();
                row.firstName = !string.IsNullOrEmpty(first) && first != row.name ? first : string.Empty;
                row.surname = record.surname;
                row.founderId = record.founderId;
                row.founder = record.founderName;
                row.parentClanId = record.parentClanId;
                row.parentClanName = record.parentClanId >= 0L ? PeerName(record.parentClanId) : string.Empty;
                row.foundingCause = record.foundingCause ?? string.Empty;
                row.foundingCauseText = string.IsNullOrEmpty(row.foundingCause)
                    ? string.Empty
                    : ClanFoundingUi.Text(record);
                row.foundedYear = record.foundedYear;
                row.foundedKnown = record.foundedKnown;
                row.firstSeenYear = record.firstSeenYear;
                row.ended = record.ended;
                row.endedYear = record.endedYear;
                row.endKind = record.endKind;
                row.peakSize = record.peakSize;
                row.lastSize = record.lastSize;
                row.span = Span(row);
                row.status = Status(row);
                row.spanYears = SpanYears(row, pCurrentYear: current_year);
                int tier;
                int tierYear;
                if (LineageLedger.PedigreePeak(record.clanId, out tier, out tierYear)
                    && tier > PedigreeTierCore.None)
                {
                    row.pedigreeTier = tier;
                    row.pedigreeYear = tierYear;
                    row.pedigreeName = TierName(tier);
                }
                else
                {
                    row.pedigreeTier = PedigreeTierCore.None;
                    row.pedigreeYear = -1;
                    row.pedigreeName = string.Empty;
                }
                row.booksAuthored = record.booksAuthored;
                row.imperialReigns = record.imperialReigns;
                row.hasLiveClan = FindLiveClan(record.clanId) != null;
                row.hasLineageSnapshot = record.founderId >= 0L && graph != null && graph.TryGet(record.founderId, out _);
                row.ethos = record.ethos;
                row.ethosName = ClanEthosUi.HasEthos(record.ethos) ? ClanEthosUi.Name(record.ethos) : string.Empty;
                row.ethosYear = record.ethosYear;
                row.prevEthos = record.prevEthos;
                row.ethosShiftedYear = record.ethosShiftedYear;

                if (!PassScope(row, pScope)) continue;
                if (!PassFilter(row, pFilter)) continue;
                if (terms != null && !MatchesTerms(row, terms)) continue;
                rows.Add(row);
            }

            switch (pSort)
            {
                case ClanIndexSort.LongestSpan: rows.Sort(CompareLongestSpan); break;
                case ClanIndexSort.LargestPeak: rows.Sort(CompareLargestPeak); break;
                default: rows.Sort(Compare); break;
            }
            return rows;
        }

        private static bool PassScope(Row pRow, ClanIndexScope pScope)
        {
            switch (pScope)
            {
                case ClanIndexScope.LiveOnly: return !pRow.ended;
                case ClanIndexScope.PastOnly: return pRow.ended;
                default: return true;
            }
        }

        private static string[] SplitTerms(string pQuery)
        {
            if (string.IsNullOrWhiteSpace(pQuery)) return null;
            string[] parts = pQuery.Trim().Split(new[] { ' ', '\t', '　' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 0 ? null : parts;
        }

        private static bool MatchesTerms(Row pRow, string[] pTerms)
        {
            for (int i = 0; i < pTerms.Length; i++)
            {
                string term = pTerms[i];
                if (!Contains(pRow.name, term)
                    && !Contains(pRow.firstName, term)
                    && !Contains(pRow.surname, term)
                    && !Contains(pRow.founder, term)
                    && !Contains(pRow.parentClanName, term)
                    && !Contains(pRow.foundingCauseText, term)
                    && !Contains(pRow.ethosName, term)
                    && !Contains(pRow.pedigreeName, term)
                    && !Contains(pRow.status, term))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool Contains(string pText, string pTerm)
        {
            return !string.IsNullOrEmpty(pText)
                && pText.IndexOf(pTerm, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static Clan FindLiveClan(long pClanId)
        {
            if (pClanId < 0L || World.world == null || World.world.clans == null) return null;
            Clan clan = World.world.clans.get(pClanId);
            return clan != null && clan.data != null ? clan : null;
        }

        private static bool PassFilter(Row pRow, ClanIndexFilter pFilter)
        {
            switch (pFilter)
            {
                case ClanIndexFilter.LiveOnly: return !pRow.ended;
                case ClanIndexFilter.ExtinctOnly: return pRow.ended && pRow.endKind == ClanEndKind.Extinct;
                case ClanIndexFilter.EnforcedOnly: return pRow.ended && pRow.endKind == ClanEndKind.Enforced;
                case ClanIndexFilter.DisbandedOnly:
                    // 亡因失载（旧档）的已亡族按 EndKindText 口径归入「散族」。
                    return pRow.ended && pRow.endKind != ClanEndKind.Extinct && pRow.endKind != ClanEndKind.Enforced;
                default: return true;
            }
        }

        /// <summary>存续年数（排序键，非展示）：起年无据返回 -1 排最后；存续族按当年收口。</summary>
        private static int SpanYears(Row pRow, int pCurrentYear)
        {
            int start = pRow.foundedKnown && pRow.foundedYear >= 0
                ? pRow.foundedYear
                : (pRow.firstSeenYear >= 0 ? pRow.firstSeenYear : -1);
            if (start < 0) return -1;
            int end = pRow.ended && pRow.endedYear >= 0 ? pRow.endedYear : pCurrentYear;
            if (end < start) end = start;
            return end - start + 1;
        }

        internal static List<Relation> Relations(long pClanId)
        {
            List<Relation> relations = new List<Relation>();
            IReadOnlyList<ClanTie> ties = LineageLedger.ClanTies(pClanId);
            for (int i = 0; i < ties.Count; i++)
            {
                ClanTie tie = ties[i];
                if (tie == null) continue;

                long peer = tie.fromClanId == pClanId ? tie.toClanId : tie.fromClanId;
                if (peer == pClanId) continue;

                Relation relation = new Relation();
                relation.marriage = tie.kind == ClanTieKind.Marriage;
                relation.peerId = peer;
                relation.peerName = PeerName(peer);
                ClanRecord peerRecord = LineageLedger.FindClan(peer);
                if (!relation.marriage)
                {
                    string standing = ClanResidenceService.Standing(peerRecord);
                    if (standing.Length > 0 && standing != relation.peerName) relation.peerName += " · " + standing;
                }
                relation.peerEnded = peerRecord != null && peerRecord.ended;
                relation.year = tie.year;
                relation.text = (relation.marriage
                                    ? L("cn_clan_index_peer_marriage", "通婚")
                                    : L("cn_clan_index_peer_branch", "分家"))
                                + " · " + relation.peerName
                                + (tie.year > 0
                                    ? " · " + string.Format(L("cn_clan_index_years", "{0} 年"), tie.year)
                                    : string.Empty);
                relations.Add(relation);
            }

            relations.Sort(delegate(Relation pLeft, Relation pRight)
            {
                if (pLeft.year != pRight.year) return pRight.year.CompareTo(pLeft.year);
                return string.Compare(pLeft.peerName, pRight.peerName, StringComparison.Ordinal);
            });
            return relations;
        }

        internal static string PeerName(long pClanId)
        {
            ClanRecord record = LineageLedger.FindClan(pClanId);
            if (record != null)
            {
                string name = record.Name();
                if (!string.IsNullOrEmpty(name)) return name;
            }

            if (World.world != null && World.world.clans != null)
            {
                Clan clan = World.world.clans.get(pClanId);
                if (clan != null && !string.IsNullOrEmpty(clan.name)) return clan.name;
            }

            // 名与活族名都取不到时写「族名未载」，不把内部 id 泄漏到界面（账本里已无可读名）。
            return L("cn_clan_index_name_unknown", "族名未载");
        }

        /// <summary>
        /// 现存族人：直接数世界里的活人，不读 clan.units 脏缓存（setClan 只置脏标记）。
        /// 与 ClanChiefTable.Summary 的退化口径同源，区别只在这里按族对象取人。
        /// </summary>
        internal static int LivingMembers(long pClanId)
        {
            if (World.world == null || World.world.clans == null || World.world.units == null) return 0;
            Clan clan = World.world.clans.get(pClanId);
            if (clan == null) return 0;

            List<Actor> alive = World.world.units.units_only_alive;
            int count = 0;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor unit = alive[i];
                if (unit == null || unit.data == null || unit.isRekt()) continue;
                if (unit.clan == clan) count++;
            }
            return count;
        }

        /// <summary>
        /// 本族人口与官职统一读实际族籍事实；旧档缺全员族籍时显式标已录下限。
        /// </summary>
        internal static string TotalMembersText(ClanStatistics pStats)
        {
            return string.Format(pStats.membershipComplete
                ? L("cn_clan_index_people", "{0} 人")
                : L("cn_clan_stat_recorded_people", "已录 {0} 人"), pStats.memberIds.Count);
        }

        internal static string OfficePeopleText(int pHistorical, int pCurrent)
        {
            return string.Format(L("cn_clan_stat_office_people", "{0} 人（在任 {1}）"),
                pHistorical, pCurrent);
        }

        /// <summary>
        /// 始祖闭包图只供法理世次证明，不作为实际族人或官职人数。
        /// 键 = 账本图实例 + Revision + 始祖 id，任一变化即重建；单条目就够——
        /// 档案窗一次渲染只开一族，换族多付一次 DFS，不在内存里囤多份图。
        /// </summary>
        private static ClanLineageGraph Closure(ClanRecord pRecord)
        {
            if (pRecord == null || pRecord.founderId < 0L) return null;
            KinGraph archive = LineageLedger.Graph;
            if (archive == null) return null;

            // 键必须带图实例：Revision 只是单调计数，换世界后可能撞上上一世界的值，
            // 只比 Revision 会把上一世界的闭包套到新世界同名 id 上。
            if (_closure_graph != null && ReferenceEquals(_closure_source, archive) &&
                _closure_revision == archive.Revision && _closure_founder == pRecord.founderId)
                return _closure_graph;

            _closure_graph = ClanLineageGraph.Build(archive, pRecord.founderId);
            _closure_source = archive;
            _closure_revision = archive.Revision;
            _closure_founder = pRecord.founderId;
            return _closure_graph;
        }

        /// <summary>
        /// 传世（档案侧）：法理世次的最大值（始祖 = 1），与现存族 ClanChiefTable.Summary 同一口径。
        /// 族法从始祖的档案上下文解析（GenealogyArchive.TryGetContext，与 ClanChiefTable 的
        /// TryResolveDescent 第一分支同源）；解不出族法或闭包为空返回 -1 由调用方写「未载」——
        /// 不猜族法，也不拿血缘深度冒充法理世次（外嫁/入赘后代不另立世次）。
        /// </summary>
        internal static int DeepestGeneration(ClanRecord pRecord, ClanStatistics pStats)
        {
            ClanLineageGraph graph = Closure(pRecord);
            if (graph == null || graph.nodes.Count == 0) return -1;
            LineageContext context;
            if (!GenealogyArchive.TryGetContext(pRecord.founderId, out context) || !context.Valid) return -1;
            Dictionary<long, int> ranks = graph.BuildGenerationRanks(context.Descent);
            int deepest = 0;
            foreach (long id in pStats.memberIds)
                if (ranks.TryGetValue(id, out int rank) && rank > deepest) deepest = rank;
            return deepest > 0 ? deepest : -1;
        }

        /// <summary>
        /// 存续时间：立族年可考就按立族年起算（已亡算到终年，存续算到当前年）；
        /// 立族年不可考退始见年，句面注明「始见起」；两者都没有写「未载」。
        /// 年份哨兵 -1，第 0 年合法，判据一律 &gt;= 0（与 Span 同一套）。
        /// </summary>
        internal static string Duration(ClanRecord pRecord)
        {
            if (pRecord == null) return L("cn_clan_index_unrecorded", "未载");
            bool closed = pRecord.ended && pRecord.endedYear >= 0;
            int start = pRecord.foundedKnown && pRecord.foundedYear >= 0 ? pRecord.foundedYear
                : pRecord.firstSeenYear >= 0 ? pRecord.firstSeenYear : -1;
            if (start < 0) return L("cn_clan_index_unrecorded", "未载");
            int years = (closed ? pRecord.endedYear : Date.getCurrentYear()) - start;
            if (years < 0) years = 0;
            if (!pRecord.foundedKnown) return string.Format(L("cn_clan_index_duration_seen", "始见起 {0} 年"), years);
            return string.Format(L("cn_clan_index_years", "{0} 年"), years);
        }

        /// <summary>
        /// 门第历史最高（档名 · 首次达成年）：档名复用门第特质的语言包词（微族/望族/卿族/天潢贵胄）。
        /// 查不到任何带年份的任职事实显示「无门第」——档案里没出过仕，不是数据缺失。
        /// </summary>
        internal static string PedigreePeakText(long pClanId)
        {
            int tier;
            int year;
            if (!LineageLedger.PedigreePeak(pClanId, out tier, out year))
                return L("cn_pedigree_tier_none", "无门第");
            return string.Format(L("cn_clan_index_pedigree_value", "{0} · 第 {1} 年"), TierName(tier), year);
        }

        private static string TierName(int pTier)
        {
            switch (pTier)
            {
                case PedigreeTierCore.Humble: return L("cn_legacy_tier_humble", "微族");
                case PedigreeTierCore.Noted: return L("cn_legacy_tier_noted", "望族");
                case PedigreeTierCore.Minister: return L("cn_legacy_tier_minister", "卿族");
                case PedigreeTierCore.Royal: return L("cn_legacy_tier_royal", "天潢贵胄");
                case PedigreeTierCore.Imperial: return L("cn_legacy_tier_imperial", "帝室");
                default: return L("cn_pedigree_tier_none", "无门第");
            }
        }

        internal static string EndKindText(string pEndKind)
        {
            if (pEndKind == ClanEndKind.Enforced) return L("cn_clan_index_end_enforced", "被并族或裁撤");
            if (pEndKind == ClanEndKind.Extinct) return L("cn_clan_index_end_extinct", "绝嗣");
            return L("cn_clan_index_end_other", "散族");
        }

        /// <summary>
        /// 族名：沿革为空只可能是「建族名没赶上钩子」，如实写未载，不拿姓冒充族名。
        /// 目录行与独立档案窗共用这一处（代码原则 2）。
        /// </summary>
        internal static string ClanName(ClanRecord pRecord)
        {
            string name = pRecord == null ? null : pRecord.Name();
            return string.IsNullOrEmpty(name) ? L("cn_clan_index_name_unknown", "族名未载") : name;
        }

        /// <summary>
        /// 起讫：立族年可考就写「第 350 年起」（存续）/「350–420 年」（已亡）；
        /// 不可考只写「始见 350 年」，不把首见年冒充立族年。两者都没有才写「年份未载」。
        ///
        /// 存续族不能只写一个裸年份：列头是「起讫」，一行「1 年」会被读成「只存续了一年」，
        /// 实际含义是「立族于第 1 年、至今仍在」。与国家目录的「第 X 年起」保持同一口径。
        ///
        /// 年份哨兵是 -1（不可考），第 0 年是合法年份，所以判据一律 `>= 0`。
        /// 目录行与独立档案窗共用这一处（代码原则 2）。
        /// </summary>
        internal static string Span(ClanRecord pRecord)
        {
            return pRecord == null
                ? L("cn_clan_index_span_unknown", "年份未载")
                : Span(pRecord.ended, pRecord.endedYear, pRecord.foundedKnown,
                       pRecord.foundedYear, pRecord.firstSeenYear);
        }

        private static string Span(Row pRow)
        {
            return Span(pRow.ended, pRow.endedYear, pRow.foundedKnown, pRow.foundedYear, pRow.firstSeenYear);
        }

        private static string Span(bool pEnded, int pEndedYear, bool pFoundedKnown, int pFoundedYear, int pFirstSeenYear)
        {
            bool closed = pEnded && pEndedYear >= 0;
            if (pFoundedKnown && pFoundedYear >= 0)
            {
                return closed
                    ? string.Format(L("cn_clan_index_span_range", "{0}–{1} 年"), pFoundedYear, pEndedYear)
                    : string.Format(L("cn_clan_index_span_from", "第 {0} 年起"), pFoundedYear);
            }

            if (pFirstSeenYear >= 0)
            {
                return closed
                    ? string.Format(L("cn_clan_index_span_seen_range", "始见 {0}–{1} 年"),
                                    pFirstSeenYear, pEndedYear)
                    : string.Format(L("cn_clan_index_span_seen", "始见 {0} 年"), pFirstSeenYear);
            }

            return closed
                ? string.Format(L("cn_clan_index_span_end", "终 {0} 年"), pEndedYear)
                : L("cn_clan_index_span_unknown", "年份未载");
        }

        /// <summary>
        /// 目录行里的峰值：peakSize 的哨兵是 0（年度巡检还没观测过），不能写成「峰值 0 人」。
        /// </summary>
        internal static string PeakText(int pPeak)
        {
            return pPeak > 0
                ? string.Format(L("cn_clan_index_row_peak", "峰值 {0} 人"), pPeak)
                : L("cn_clan_index_peak_unknown", "峰值未载");
        }

        private static string Status(Row pRow)
        {
            return pRow.ended ? EndKindText(pRow.endKind) : L("cn_clan_index_live", "存续");
        }

        /// <summary>已亡在前（终年由近及远），存续按峰值人数排；同年按族名。</summary>
        private static int Compare(Row pLeft, Row pRight)
        {
            if (pLeft.ended != pRight.ended) return pLeft.ended ? -1 : 1;
            if (pLeft.ended && pLeft.endedYear != pRight.endedYear)
                return pRight.endedYear.CompareTo(pLeft.endedYear);
            if (!pLeft.ended && pLeft.peakSize != pRight.peakSize)
                return pRight.peakSize.CompareTo(pLeft.peakSize);
            return string.Compare(pLeft.name, pRight.name, StringComparison.Ordinal);
        }

        /// <summary>存续最久：spanYears 降序，未载（-1）排最后；平手走编目定序链。</summary>
        private static int CompareLongestSpan(Row pLeft, Row pRight)
        {
            int by_span = pRight.spanYears.CompareTo(pLeft.spanYears);
            if (by_span != 0) return by_span;
            return Compare(pLeft, pRight);
        }

        /// <summary>峰值最大：peakSize 降序（未观测 0 排后）；平手走编目定序链。</summary>
        private static int CompareLargestPeak(Row pLeft, Row pRight)
        {
            int by_peak = pRight.peakSize.CompareTo(pLeft.peakSize);
            if (by_peak != 0) return by_peak;
            return Compare(pLeft, pRight);
        }

        // 法理世次证明的闭包缓存；键含图实例，换图换代即作废。
        private static ClanLineageGraph _closure_graph;
        private static KinGraph _closure_source;
        private static int _closure_revision = -1;
        private static long _closure_founder = -1L;

        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
