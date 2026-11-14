using System;
using System.Collections.Generic;
using Chinese_Name.debug;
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
    internal static class ClanIndexData
    {
        internal sealed class Row
        {
            public long id;
            public string name;
            public string founder;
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
        }

        internal sealed class Relation
        {
            public bool marriage;
            public long peerId;
            public string peerName;
            public int year = -1;
            public string text;
        }

        internal static List<Row> Gather()
        {
            List<Row> rows = new List<Row>();
            IReadOnlyList<ClanRecord> records = LineageLedger.Clans();
            for (int i = 0; i < records.Count; i++)
            {
                ClanRecord record = records[i];
                if (record == null) continue;

                Row row = new Row();
                row.id = record.clanId;
                row.name = ClanName(record);
                row.founder = record.founderName;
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
                rows.Add(row);
            }

            rows.Sort(Compare);
            return rows;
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
        /// 历史族人总计：与世系图同源——始祖闭包人数（ClanChiefTable.Summary 的 count）。
        /// 始祖 id 没进账本就没有可证的闭包，返回 -1 由调用方写「未载」，不拿现役人数冒充。
        /// 蓝图随 KinGraph.Revision 失效：开多个档案窗不重复囤图。
        /// </summary>
        internal static int TotalMembers(ClanRecord pRecord)
        {
            if (pRecord == null || pRecord.founderId < 0L) return -1;
            KinGraph archive = LineageLedger.Graph;
            if (archive == null) return -1;

            // 键必须带图实例：Revision 只是单调计数，换世界后可能撞上上一世界的值，
            // 只比 Revision 会把上一世界的闭包人数套到新世界同名 id 上。
            if (!ReferenceEquals(_total_graph, archive) || _total_revision != archive.Revision)
            {
                _total_counts.Clear();
                _total_graph = archive;
                _total_revision = archive.Revision;
            }

            int cached;
            if (_total_counts.TryGetValue(pRecord.founderId, out cached)) return cached;

            ClanLineageGraph graph = ClanLineageGraph.Build(archive, pRecord.founderId);
            int total = graph == null ? -1 : graph.nodes.Count;
            if (_total_counts.Count > 16) _total_counts.Clear();
            _total_counts[pRecord.founderId] = total;
            return total;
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
        /// 起讫：立族年可考就写「350 年」/「350–420 年」；不可考只写「始见 350 年」，
        /// 不把首见年冒充立族年。两者都没有才写「年份未载」。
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
                    : string.Format(L("cn_clan_index_years", "{0} 年"), pFoundedYear);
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

        // 历史族人总计按始祖缓存（切换档案窗不重建同一棵闭包）；换图换代即整表作废。
        private static readonly Dictionary<long, int> _total_counts = new Dictionary<long, int>();
        private static KinGraph _total_graph;
        private static int _total_revision = -1;

        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
