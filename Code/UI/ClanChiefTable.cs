using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 历任宗子表的唯一实现。氏族窗口的「世系」页签（窄栏两行式）与
/// <see cref="ClanHistoryWindow"/> 宽窗共用这一份取值、格式化与行渲染：
/// 页签不是「另一张表」，只是同一张表放在 268px 的栏里。
///
/// 关系词、代际、摄理标记、空态与定位键都按原页签口径保留；
/// 列宽随可用宽度伸缩，窄栏仍保 56/56，宽窗把代际与关系列放大、姓名列吃掉余量。
/// </summary>
internal static class ClanChiefTable
{
    private const float RowHeight = UiPalette.ListRowHeight;
    private const float HeaderHeight = 18f;
    private const float IconSlot = 18f;
    private const float IconSize = 14f;
    private const float NameX = IconSlot;
    private const float GenColumnWidth = 56f;
    private const float RelationColumnWidth = 56f;
    private const float LocateSize = 22f;
    private const float LocateIconSize = 24f;
    private const float FooterHeight = 26f;

    private static ClanLineageGraph _graph_cache;
    private static KinGraph _graph_cache_archive;
    private static long _graph_cache_founder = -1L;
    private static int _graph_cache_revision = -1;
    // 世次表与图同生命周期，但还取决于族法（父系/母系/双系）；-1 表示无族法证据。
    private static ClanLineageGraph _rank_cache_graph;
    private static int _rank_cache_law = -1;
    private static Dictionary<long, int> _rank_cache;

    /// <summary>一行宗子：第一行姓名/关系/代际，第二行在位；文本已格式化，渲染层不再读数据。</summary>
    internal sealed class RowData
    {
        internal long actor_id;
        internal string left;
        internal string relation;
        internal string generation;
        internal string period;
        /// <summary>法统事实（宪法 10.10.1）：即位性质与终由，行悬停读出。</summary>
        internal string law;
        internal bool acting;
        internal bool dead;
        internal int ordinal;
    }

    internal sealed class TableData
    {
        internal readonly List<RowData> rows = new List<RowData>();
        /// <summary>原版 past_chiefs 里至少有记录；为假时整块是空态，连表头都不画。</summary>
        internal bool has_chiefs;
        internal bool HasAny { get { return rows.Count > 0; } }
    }

    // ------------------------------------------------------------ 数据

    internal static TableData Build(Clan pClan, float pWidth)
    {
        return Build(pClan, pWidth, Date.getCurrentYear());
    }

    /// <summary>
    /// 同上，但由调用方给定「今年」。数据层不读世界时钟，离线探针才能给固定年复算。
    /// </summary>
    internal static TableData Build(Clan pClan, float pWidth, int pCurrentYear)
    {
        TableData table = new TableData();
        if (pClan == null || pClan.data == null) return table;

        List<ChiefSource> source = ChiefSources(pClan, pCurrentYear);
        if (source.Count == 0) return table;

        table.has_chiefs = true;

        int current_year = pCurrentYear;
        int previous_rank = -1;
        int shown = 0;
        int acting_shown = 0;

        for (int i = 0; i < source.Count; i++)
        {
            ChiefSource entry = source[i];
            long chief_id = entry.id;

            string name = entry.name;
            Actor actor = ClanLineageCanvas.Live(chief_id);
            if (actor != null) name = actor.getName();
            if (string.IsNullOrEmpty(name)) name = "?";

            bool dead = actor == null;
            int start_year = entry.start_year;
            bool acting = entry.acting;

            int end_year = entry.open ? current_year : Mathf.Max(start_year, entry.end_year);

            int generation_rank;
            GenerationLookup generation_state = LookupGeneration(pClan, chief_id, out generation_rank);

            string generation_text = generation_state == GenerationLookup.Known
                ? GenerationTitle(generation_rank)
                : GenerationFallbackText(generation_state);

            bool same_generation = generation_state == GenerationLookup.Known && generation_rank == previous_rank;
            previous_rank = generation_rank;

            int reign_years = end_year - start_year;
            string period = string.Format(UiKit.Localize("cn_clan_history_years", "{0} 年"),
                ClanPanelUi.Years(start_year, end_year));
            period += " · " + (reign_years > 0
                ? string.Format(UiKit.Localize("cn_clan_history_reign", "在位 {0} 年"), reign_years)
                : UiKit.Localize("cn_clan_history_same_year", "当年更替"));
            // 窄窗里第二行本就放不下更多字，同代标记只在宽度够时追加；代际列重复本身就是提示。
            if (same_generation && pWidth >= 220f)
            {
                period += " · " + UiKit.Localize("cn_clan_history_same_generation", "同代继任");
            }
            // 摄理转正是法统事实（宪法 10.10.1）：宽窗第二行补标记，窄栏只留在悬停里。
            if (string.Equals(entry.end_reason, "转正", StringComparison.Ordinal) && pWidth >= 220f)
            {
                period += " · " + UiKit.Localize("cn_clan_history_promoted", "摄理转正");
            }

            // 序号按表里实际列出的合法宗子数走：摄理者不占号，否则会出现「跳号」。
            string left = acting
                ? UiKit.Localize("cn_clan_history_acting", "摄理") + " · " + (dead ? "† " : string.Empty) + name
                : (shown + 1) + ". " + (dead ? "† " : string.Empty) + name;

            // 关系词在交接那一刻存进 DataS；旧档没有这条流水，第一行的语义仍然是「首任」。
            // 但 past_chiefs 满 30 条会丢掉最早一条，那时第一行已不是首任，不能硬标。
            // 任期表存的就是交接那一刻算出的关系词（D162）：有它就不用再查 30 条上限的旧映射。
            string relation_text = entry.relation;
            if (string.IsNullOrEmpty(relation_text)) relation_text = LookupRelation(pClan, chief_id);
            if (string.IsNullOrEmpty(relation_text))
            {
                relation_text = i == 0 && entry.may_be_first
                    ? UiKit.Localize("cn_clan_history_relation_first", "首任")
                    : UnknownRelation();
            }

            string law = "即位：" + ChiefAccessionText(entry, acting);
            switch (entry.end_reason)
            {
                case "转正": law += "\n终由：摄理转正 · 同日以合法宗子续任"; break;
                case "族灭": law += "\n终由：族灭"; break;
                case "空位": law += "\n终由：宗祧空位"; break;
                case "交接": law += "\n终由：交接"; break;
                default:
                    if (!entry.open) law += "\n终由：未记";
                    break;
            }

            RowData row = new RowData();
            row.actor_id = chief_id;
            row.left = left;
            row.relation = relation_text;
            row.generation = generation_text;
            row.period = period;
            row.law = law;
            row.acting = acting;
            row.dead = dead;
            row.ordinal = shown;
            table.rows.Add(row);

            if (acting) acting_shown++;
            else shown++;
        }

        // 只有连摄理者都没有时才给空态；只出过摄理者的族仍要把那些行列出来。
        if (shown == 0 && acting_shown == 0) table.rows.Clear();
        return table;
    }

    /// <summary>即位性质：以任期表原文为准，回填路径只区分摄理与旧档，不猜来路。</summary>
    private static string ChiefAccessionText(ChiefSource pEntry, bool pActing)
    {
        if (!string.IsNullOrEmpty(pEntry.accession))
        {
            switch (pEntry.accession)
            {
                case "合法宗子": return "合法宗子";
                case "在任": return "在任（巡检补记）";
                case "摄理": return "摄理";
                case "旧档": return "旧档补录";
            }
        }
        return pActing ? "摄理" : "旧档补录";
    }

    /// <summary>一行原始任期：任期表或原版 past_chiefs 先归一成这个形态，再统一格式化。</summary>
    private struct ChiefSource
    {
        internal long id;
        internal string name;
        internal int start_year;
        internal int end_year;
        internal bool open;
        internal bool acting;
        internal string relation;
        /// <summary>任期表原文的即位性质（合法宗子/摄理/在任/旧档）；回填路径为空。</summary>
        internal string accession;
        /// <summary>任期表原文的离任原因（交接/转正/空位/族灭/未记）；回填路径为空。</summary>
        internal string end_reason;
        /// <summary>这一条可以按「首任」解释（只有第一行用得上）。</summary>
        internal bool may_be_first;
    }

    /// <summary>
    /// 取一族的全部宗子任期。**优先读任期表**（D162）：它不裁剪、族灭后仍在，
    /// 原版 past_chiefs 只滚存 30 条；任期表还没补上的旧档继续退回原版表。
    /// </summary>
    private static List<ChiefSource> ChiefSources(Clan pClan, int pCurrentYear)
    {
        List<ChiefSource> source = new List<ChiefSource>();

        IReadOnlyList<ClanChiefTerm> terms = ClanChiefArchive.Terms(pClan.getID());
        if (terms.Count > 0)
        {
            for (int i = 0; i < terms.Count; i++)
            {
                ClanChiefTerm term = terms[i];
                if (term == null || term.chiefId < 0L) continue;
                source.Add(new ChiefSource
                {
                    id = term.chiefId,
                    name = term.chiefName,
                    start_year = term.startYear,
                    end_year = term.endYear,
                    open = term.Open,
                    acting = string.Equals(term.accession, "摄理", StringComparison.Ordinal),
                    relation = term.relation,
                    accession = term.accession,
                    end_reason = term.endReason,
                    // 从 past_chiefs 回填的「旧档」任期前面可能已被裁掉，不能把第一行当首任。
                    may_be_first = !string.Equals(term.accession, "旧档", StringComparison.Ordinal)
                });
            }
            return source;
        }

        List<LeaderEntry> chiefs = pClan.data.past_chiefs;
        if (chiefs == null) return source;

        // 摄理与宗子分开记（D58）：合法线断绝时由内核按族法性别选尊长摄理，原版 past_chiefs 照旧记他一笔。
        pClan.data.get(DataS.acting_chiefs, out string acting_raw, string.Empty);
        for (int i = 0; i < chiefs.Count; i++)
        {
            LeaderEntry entry = chiefs[i];
            if (entry == null) continue;

            int start_year = Date.getYear(entry.timestamp_ago);
            bool open = entry.timestamp_end <= entry.timestamp_ago;
            source.Add(new ChiefSource
            {
                id = entry.id,
                name = entry.name,
                start_year = start_year,
                end_year = open ? pCurrentYear : Date.getYear(entry.timestamp_end),
                open = open,
                acting = ActingChiefs.Contains(acting_raw, entry.id, start_year),
                relation = string.Empty,
                accession = string.Empty,
                end_reason = string.Empty,
                // 满 30 条会丢掉最早一条，那时第一行已不是首任，不能硬标。
                may_be_first = chiefs.Count < 30
            });
        }

        return source;
    }

    /// <summary>宗谱统计：与「世系图」页同源（始祖闭包），不读 clan.units 脏缓存。</summary>
    internal static void Summary(Clan pClan, out int pCount, out int pDeepest)
    {
        pCount = 0;
        pDeepest = 0;
        Dictionary<long, int> ranks = CachedGenerationRanks(pClan);
        ClanLineageGraph graph = CachedClanGraph(pClan);
        if (graph != null && graph.nodes.Count > 0)
        {
            pCount = graph.nodes.Count;
            // 「传 N 世」说法理世次（始祖 = 1）：图里挂着的外嫁/入赘后代不算另立世次。
            if (ranks != null) foreach (int rank in ranks.Values) if (rank > pDeepest) pDeepest = rank;
            return;
        }

        // 旧档没记始祖节点，取不到闭包：退回现役族人（与 PatriarchalSystem.CountMembers
        // 同口径），既不用脏缓存，也不把一支有人的族写成「已记录 0 人」。
        // 没有谱系证据时世数显式留 0（调用方显示「传 1 世」下限），不拿原版 generation 猜。
        if (World.world == null || World.world.units == null) return;

        List<Actor> alive = World.world.units.units_only_alive;
        for (int i = 0; i < alive.Count; i++)
        {
            Actor unit = alive[i];
            if (unit == null || unit.data == null || unit.isRekt()) continue;
            if (unit.clan != pClan) continue;

            pCount++;
        }
    }

    /// <summary>
    /// 本族始祖闭包的谱系图（按族缓存，随账本版本失效）。世系图画布、宗子表与
    /// 氏族统计「出过领主」共用同一份节点集，不各自重建。
    /// </summary>
    internal static ClanLineageGraph CachedClanGraph(Clan pClan)
    {
        KinGraph archive = LineageLedger.Graph;
        if (pClan == null || pClan.data == null || archive == null) return null;

        long founder = pClan.data.founder_actor_id;
        if (_graph_cache != null && ReferenceEquals(_graph_cache_archive, archive) &&
            _graph_cache_founder == founder &&
            _graph_cache_revision == archive.Revision)
            return _graph_cache;

        _graph_cache = ClanLineageGraph.Build(archive, founder);
        _graph_cache_archive = archive;
        _graph_cache_founder = founder;
        _graph_cache_revision = archive.Revision;
        return _graph_cache;
    }

    /// <summary>
    /// 某人相对本族始祖的世数（1 基，始祖 = 1）；0 = 谱系证据不足，调用方按「未记录」处理。
    /// 世次只从谱系图证明来：不读原版 Actor.generation（生物深度，含外嫁/入赘配偶的世系），
    /// 也不读旧档 chief_generations（v2.2 前存的就是原版值，旧值不可信，读时重算）。
    /// </summary>
    internal static int LookupGenerationRank(Clan pClan, long pId)
    {
        int rank;
        LookupGeneration(pClan, pId, out rank);
        return rank;
    }

    /// <summary>
    /// 世次三态的唯一入口：有世次 / 图内但不在法理世系（外系）/ 无谱系证据。
    /// 世系图画布、家谱窗、宗子表都走这里；显示「外系」还是「世代未记录」由
    /// <see cref="GenerationFallbackText"/> 统一决定，不在各窗口各写一套分支。
    /// </summary>
    internal static GenerationLookup LookupGeneration(Clan pClan, long pId, out int pRank)
    {
        pRank = 0;
        if (pClan == null || pClan.data == null || pId < 0L) return GenerationLookup.NoEvidence;

        return ClanLineageGraph.Classify(CachedClanGraph(pClan), CachedGenerationRanks(pClan), pId, out pRank);
    }

    /// <summary>
    /// 查不到世次时的显式文案：外系与「没记」必须分开——前者是宗法事实（女系/外姓
    /// 接入），等不到；后者是本谱缺族法证据，旧档补齐后会变成数字。
    /// </summary>
    internal static string GenerationFallbackText(GenerationLookup pState)
    {
        return pState == GenerationLookup.OutsideLine
            ? UiKit.Localize("cn_clan_history_generation_outer", "外系")
            : UiKit.Localize("cn_clan_history_generation_unknown", "世代未记录");
    }

    /// <summary>
    /// 本族「距始祖第 N 世」查表；无族法证据或图为空时返回 null（调用方显示显式未知）。
    /// 图、族法任一变化都重建，避免旧档补证据后仍用上一次的世次。
    /// </summary>
    private static Dictionary<long, int> CachedGenerationRanks(Clan pClan)
    {
        ClanLineageGraph graph = CachedClanGraph(pClan);
        DescentLaw law;
        int law_key = TryResolveDescent(pClan, out law) ? (int)law : -1;
        if (_rank_cache_graph == graph && _rank_cache_law == law_key) return _rank_cache;

        _rank_cache_graph = graph;
        _rank_cache_law = law_key;
        // 空图＝始祖不在账本里（ClanLineageGraph.Build 只要有根就会收根），
        // 这时整族都没有世次可算，按「无证据」返回 null，不能把全族误判成外系。
        _rank_cache = graph == null || law_key < 0 || graph.nodes.Count == 0
            ? null
            : graph.BuildGenerationRanks((DescentLaw)law_key);
        return _rank_cache;
    }

    /// <summary>
    /// 本族法理世系（父系/母系/双系）。只认已固化的族法证据：始祖 → 历任宗子的出生上下文
    /// （账本快照，人死仍在）→ 在世始祖/现任宗子按族文化 + 种族重算。末一步与继承判定
    /// 共用 PatriarchalSystem 的族法入口，不在这里另写一套「文化→法理」映射。
    /// 全无证据返回 false：宁可显示「世代未记录」，不按默认父系猜。
    ///
    /// 世系图的默认视图（单系族起手父系、双系族起手全血缘）与入口副标题也读这一处，
    /// 免得同一页的「第 N 世」和图上的裁剪方向按两套法度算。
    /// </summary>
    internal static bool TryResolveDescent(Clan pClan, out DescentLaw pDescent)
    {
        pDescent = DescentLaw.Patrilineal;
        if (pClan == null || pClan.data == null) return false;

        LineageContext context;
        if (GenealogyArchive.TryGetContext(pClan.data.founder_actor_id, out context) && context.Valid)
        {
            pDescent = context.Descent;
            return true;
        }

        List<LeaderEntry> chiefs = pClan.data.past_chiefs;
        if (chiefs != null)
        {
            // 从最近一任往前找：越晚的上下文离当前族法越近。
            for (int i = chiefs.Count - 1; i >= 0; i--)
            {
                LeaderEntry entry = chiefs[i];
                if (entry == null) continue;
                if (!GenealogyArchive.TryGetContext(entry.id, out context) || !context.Valid) continue;

                pDescent = context.Descent;
                return true;
            }
        }

        Actor previous = ClanLineageCanvas.Live(pClan.data.founder_actor_id);
        if (previous == null) previous = pClan.getChief();
        if (previous == null) return false;

        pDescent = PatriarchalSystem.ResolveClanDescent(pClan, previous);
        return true;
    }

    /// <summary>
    /// 从宗子关系流水里取「这位宗子与前一位的关系」。查不到就返回空串，由调用方
    /// 换成破折号——不猜、也不拿现任的关系去顶替：人一旦销毁，关系就补算不出来了。
    /// </summary>
    internal static string LookupRelation(Clan pClan, long pId)
    {
        if (pClan == null || pClan.data == null) return string.Empty;

        pClan.data.get(DataS.chief_relations, out string raw, string.Empty);
        if (string.IsNullOrEmpty(raw)) return string.Empty;

        string prefix = pId + ":";
        string[] parts = raw.Split(';');
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (string.IsNullOrEmpty(part)) continue;
            if (!part.StartsWith(prefix, StringComparison.Ordinal)) continue;

            string term = part.Substring(prefix.Length);
            if (!string.IsNullOrEmpty(term)) return term;
        }

        return string.Empty;
    }

    /// <summary>关系未记录时的占位：破折号，比「未知」更像「这里本该有字」。</summary>
    internal static string UnknownRelation()
    {
        return UiKit.Localize("cn_clan_history_relation_unknown", "—");
    }

    /// <summary>相对本族始祖的世数，只描述代际，不把历任宗子一律称作祖先。</summary>
    internal static string GenerationTitle(int pGeneration)
    {
        if (pGeneration <= 0) return string.Empty;
        if (pGeneration == 1) return UiKit.Localize("cn_clan_history_founder", "始祖");
        return string.Format(UiKit.Localize("cn_clan_history_generation", "第 {0} 世"), pGeneration);
    }

    // ------------------------------------------------------------ 渲染

    /// <summary>表体写入器：页签与宽窗各建一份，行内点击回调整由宿主给出。</summary>
    internal sealed class Writer
    {
        private readonly Transform _column;
        private readonly float _width;
        private readonly Action<long> _open_actor;
        private readonly Action<long> _locate;
        private readonly bool _wide;
        private readonly int _fontSize;
        private readonly int _headerFontSize;
        private readonly int _subFontSize;
        private readonly float _rowHeight;
        private readonly float _headerHeight;
        private readonly float _footerHeight;
        private readonly float _iconSize;
        private readonly float _locateSize;
        private readonly float _locateIconSize;
        private readonly float _nameHeight;
        private readonly float _nameY;
        private readonly float _periodY;
        private bool _acting_note_drawn;

        /// <summary>
        /// 页签与宽窗共用行画法，但字号与行高按宿主给：页签是 8 号紧凑表，
        /// 宽窗对齐阅读窗语义（正文 16、次要 14），否则大窗里会出现「窗大、字小」。
        /// </summary>
        internal Writer(Transform pColumn, float pWidth, Action<long> pOpenActor, Action<long> pLocate,
            bool pWide = false)
        {
            _column = pColumn;
            _width = Mathf.Max(80f, pWidth);
            _open_actor = pOpenActor;
            _locate = pLocate;
            _wide = pWide;
            _fontSize = pWide ? UiPalette.ReaderDetailSize : UiPalette.DetailSize;
            _headerFontSize = pWide ? UiPalette.ReaderNoteSize : 8;
            _subFontSize = pWide ? UiPalette.ReaderNoteSize : 8;
            _rowHeight = pWide ? 56f : RowHeight;
            _headerHeight = pWide ? 32f : HeaderHeight;
            _footerHeight = pWide ? 40f : FooterHeight;
            _iconSize = pWide ? 20f : IconSize;
            _locateSize = pWide ? 30f : LocateSize;
            _locateIconSize = pWide ? 32f : LocateIconSize;
            _nameHeight = pWide ? 24f : 14f;
            _nameY = pWide ? -4f : -1f;
            _periodY = pWide ? -30f : -15f;
        }

        internal void Header()
        {
            RectTransform rect = NewRow(_headerHeight, _wide ? UiPalette.SlabBase : UiPalette.SlabDeep, null);

            float text_right, name_width, relation_x, relation_width, generation_x, generation_width;
            Columns(out text_right, out name_width, out relation_x, out relation_width,
                out generation_x, out generation_width);

            if (_wide)
            {
                UiKit.Hairline(rect, 0f, 0f, _width, UiPalette.LipTop);
                UiKit.Hairline(rect, 0f, _headerHeight - 1f, _width, UiPalette.Bronze);
            }
            else
            {
                UiKit.Hairline(rect, 0f, _headerHeight - 1f, _width, UiPalette.BronzeDim);
            }

            Color leftColor = UiPalette.SlabGold;
            Color mutedColor = UiPalette.SlabInkMuted;

            float header_icon = _wide ? 16f : 12f;
            MakeIcon(rect, "ui/Icons/iconClanList", 2f, (_headerHeight - header_icon) * 0.5f, header_icon);
            Text chiefHead = ClanPanelUi.AnchoredText(rect, UiKit.Localize("cn_clan_history_chief_header", "宗子"), _headerFontSize,
                TextAnchor.MiddleLeft, leftColor, NameX, -1f, name_width, _headerHeight - 2f);
            chiefHead.supportRichText = false;
            chiefHead.raycastTarget = false;
            Text relHead = ClanPanelUi.AnchoredText(rect, UiKit.Localize("cn_clan_history_relation_header", "与前任关系"), _headerFontSize,
                TextAnchor.MiddleCenter, mutedColor, relation_x, -1f, relation_width, _headerHeight - 2f);
            relHead.supportRichText = false;
            relHead.raycastTarget = false;
            Text genHead = ClanPanelUi.AnchoredText(rect, UiKit.Localize("cn_clan_history_generation_header", "代际"), _headerFontSize,
                TextAnchor.MiddleRight, mutedColor, generation_x, -1f, generation_width, _headerHeight - 2f);
            genHead.supportRichText = false;
            genHead.raycastTarget = false;
        }

        internal void Empty()
        {
            if (_wide)
            {
                UiCompactRow.EmptyRow(_column, _width, UiKit.Localize("cn_clan_history_empty", "尚无宗子记录"), 0f, 0f, 64f);
                return;
            }
            RectTransform empty = NewRow(24f, UiPalette.SlabRowOdd, null);
            Text label = ClanPanelUi.AnchoredText(empty, UiKit.Localize("cn_clan_history_empty", "尚无宗子记录"),
                _fontSize, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted, 8f, 0f, Mathf.Max(20f, _width - 16f), 24f);
            label.supportRichText = false;
            label.raycastTarget = false;
        }

        internal void Row(RowData pRow)
        {
            if (pRow.acting && !_acting_note_drawn)
            {
                _acting_note_drawn = true;
                float noteRowH = _wide ? 28f : 18f;
                RectTransform noteRow = NewRow(noteRowH, UiPalette.SlabDeep, null);
                UiKit.Hairline(noteRow, 0f, noteRowH - 1f, _width, UiPalette.EdgeDark);
                float noteH = Mathf.Ceil(_subFontSize * 1.45f);
                Text note = UiKit.TextAt(noteRow, UiKit.Localize("cn_clan_history_acting_note", "「摄理」＝摄政 · 不占宗子序号"),
                    _subFontSize, TextAnchor.MiddleLeft, UiPalette.IdentityActing, _wide ? 10f : 6f,
                    (noteRowH - noteH) * 0.5f, Mathf.Max(40f, _width - (_wide ? 20f : 12f)), noteH);
                note.supportRichText = false;
                note.raycastTarget = false;
            }

            Color odd = UiPalette.SlabRowOdd;
            Color even = UiPalette.SlabRowEven;
            Color band = pRow.ordinal % 2 == 0 ? odd : even;
            RectTransform rect = NewRow(_rowHeight, band, null);

            Image background = rect.GetComponent<Image>();
            background.raycastTarget = true;
            UiHover.Attach(background, band, UiPalette.SlabRowHover);
            UiKit.Hairline(rect, 0f, _rowHeight - 1f, _width, UiPalette.EdgeDark);

            float text_right, name_width, relation_x, relation_width, generation_x, generation_width;
            Columns(out text_right, out name_width, out relation_x, out relation_width,
                out generation_x, out generation_width);

            string icon_path = pRow.ordinal == 0 && !pRow.acting ? "ui/Icons/iconKings" : "ui/Icons/iconClanList";
            MakeIcon(rect, icon_path, 2f, (_rowHeight - _iconSize) * 0.5f, _iconSize);

            Color primaryColor = UiPalette.SlabInk;
            Color mutedColor = UiPalette.SlabInkMuted;
            Color subColor = UiPalette.SlabInkFaint;

            Text name_text = ClanPanelUi.AnchoredText(rect,
                UiTextFit.Fit(pRow.left, pRow.left, name_width, _fontSize), _fontSize,
                TextAnchor.MiddleLeft, pRow.acting ? UiPalette.IdentityActing : primaryColor,
                NameX, _nameY, name_width, _nameHeight);
            name_text.supportRichText = false;
            Text rel_text = ClanPanelUi.AnchoredText(rect, pRow.relation, _fontSize, TextAnchor.MiddleCenter, mutedColor,
                relation_x, _nameY, relation_width, _nameHeight);
            rel_text.supportRichText = false;
            rel_text.raycastTarget = false;
            Text gen_text = ClanPanelUi.AnchoredText(rect, pRow.generation, _fontSize, TextAnchor.MiddleRight, mutedColor,
                generation_x, _nameY, generation_width, _nameHeight);
            gen_text.supportRichText = false;
            gen_text.raycastTarget = false;
            Text period_text = ClanPanelUi.AnchoredText(rect, pRow.period, _subFontSize, TextAnchor.MiddleLeft, subColor,
                NameX, _periodY, Mathf.Max(40f, text_right - NameX - 2f), _wide ? 22f : 12f);
            period_text.supportRichText = false;
            period_text.raycastTarget = false;

            if (_open_actor != null)
            {
                Button button = name_text.gameObject.AddComponent<Button>();
                button.targetGraphic = name_text;
                button.transition = Selectable.Transition.None;
                name_text.raycastTarget = true;
                long actor_id = pRow.actor_id;
                button.onClick.AddListener(new UnityAction(delegate { _open_actor(actor_id); }));
            }

            if (!string.IsNullOrEmpty(pRow.law))
            {
                // 姓名可点开人物面板，指针会先落在它上面；两处都挂同一份法统事实，悬停哪一段都能读到。
                UiRowTip.Attach(background.gameObject, pRow.left, pRow.law);
                UiRowTip.Attach(name_text.gameObject, pRow.left, pRow.law);
            }

            if (_locate != null) MakeLocate(rect, pRow.actor_id);
        }

        /// <summary>表体与页脚之间的分隔：9px 空白带，中间一根金色发丝线。</summary>
        internal void Divider()
        {
            RectTransform rect = NewRow(9f, UiPalette.Transparent, null);
            ClanPanelUi.Hairline(rect, 6f, 4f, Mathf.Max(8f, _width - 12f),
                UiPalette.Alpha(UiPalette.Bronze, 0.40f));
        }

        /// <summary>页脚行：左标签右数值，可点行靠整行 hover 与左侧细古铜标区分。</summary>
        internal void Footer(string pName, string pValue, Color pValueColor, UnityAction pOnClick)
        {
            bool clickable = pOnClick != null;
            Color baseColor = clickable ? UiPalette.SlabRowOdd : UiPalette.SlabRecess;
            RectTransform rect = NewRow(_footerHeight, baseColor, pOnClick);

            UiKit.Hairline(rect, 0f, _footerHeight - 1f, _width, UiPalette.EdgeDark);
            if (clickable)
            {
                Image bg = rect.GetComponent<Image>();
                if (bg != null) UiHover.Attach(bg, baseColor, UiPalette.SlabRowHover);

                if (!_wide)
                {
                    UiKit.VLine(rect, 0f, 2f, Mathf.Max(4f, _footerHeight - 5f), UiPalette.BronzeDim);
                    UiKit.VLine(rect, 1f, 2f, Mathf.Max(4f, _footerHeight - 5f), UiPalette.EdgeDark);
                }
            }

            float usable = Mathf.Max(80f, _width - 8f);
            float half = Mathf.Max(40f, usable * 0.45f);
            float text_height = Mathf.Max(_footerHeight - 8f, Mathf.Ceil(_fontSize * 1.42f));
            float textY = -(_footerHeight - text_height) * 0.5f;

            Text nameTxt = ClanPanelUi.AnchoredText(rect, pName, _fontSize, TextAnchor.MiddleLeft,
                clickable ? UiPalette.SlabInkMuted : UiPalette.SlabInkFaint, 10f, textY, half - 10f, text_height);
            nameTxt.supportRichText = false;
            nameTxt.raycastTarget = false;
            Text value = ClanPanelUi.AnchoredText(rect,
                UiTextFit.Fit(pValue, pValue, usable - half - 6f, _fontSize), _fontSize,
                TextAnchor.MiddleRight, pValueColor, half, textY, usable - half - 6f, text_height);
            value.supportRichText = false;
            value.raycastTarget = false;
        }

        /// <summary>
        /// 历代表的列边界。表头与每一行共用这一套算法，右缘才永远停在定位键左边。
        /// 窄栏里代际/关系各 56 固定不缩；宽窗按比例放大到 110/100，姓名列吃掉余量。
        /// </summary>
        private void Columns(out float pTextRight, out float pNameWidth, out float pRelationX,
                             out float pRelationWidth, out float pGenerationX, out float pGenerationWidth)
        {
            pTextRight = Mathf.Max(40f, _width - _locateSize - 4f);
            pGenerationWidth = Mathf.Clamp(pTextRight * 0.16f, GenColumnWidth, 110f);
            pRelationWidth = Mathf.Clamp(pTextRight * 0.14f, RelationColumnWidth, 100f);
            pGenerationX = pTextRight - pGenerationWidth;
            pRelationX = pGenerationX - pRelationWidth - 2f;
            pNameWidth = Mathf.Max(30f, pRelationX - NameX - 4f);
        }

        private RectTransform NewRow(float pHeight, Color pColor, UnityAction pOnClick)
        {
            GameObject row = new GameObject("cn_chief_row", typeof(RectTransform), typeof(Image),
                typeof(LayoutElement));
            row.transform.SetParent(_column, false);

            RectTransform rect = row.GetComponent<RectTransform>();
            UiKit.AnchorTopLeft(rect);
            rect.sizeDelta = new Vector2(_width, pHeight);

            Image background = row.GetComponent<Image>();
            background.color = pColor;
            background.raycastTarget = pOnClick != null;

            if (pOnClick != null) UiHover.Attach(background, pColor);

            LayoutElement layout = row.GetComponent<LayoutElement>();
            layout.preferredWidth = _width;
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;

            if (pOnClick == null) return rect;

            Button button = row.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(pOnClick);
            return rect;
        }

        private static void MakeIcon(Transform pParent, string pSpritePath, float pX, float pY, float pSize)
        {
            Sprite sprite = SpriteTextureLoader.getSprite(pSpritePath);
            if (sprite == null) return;

            GameObject icon_object = new GameObject("cn_chief_icon", typeof(RectTransform), typeof(Image));
            icon_object.transform.SetParent(pParent, false);
            RectTransform rect = icon_object.transform as RectTransform;
            UiKit.AnchorTopLeft(rect);
            rect.anchoredPosition = new Vector2(pX, -pY);
            rect.sizeDelta = new Vector2(pSize, pSize);

            Image image = icon_object.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        /// <summary>
        /// 定位键：原版城市窗口左下角那枚「红色图钉」（ui/Icons/iconGPS）。
        /// 钮底全透明，只留图钉；反馈染在图钉自己身上。
        /// </summary>
        private void MakeLocate(Transform pParent, long pActorId)
        {
            GameObject button_object = new GameObject("cn_chief_locate",
                typeof(RectTransform), typeof(Image), typeof(Button));
            button_object.transform.SetParent(pParent, false);

            RectTransform rect = button_object.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-1f, -(_rowHeight - _locateSize) * 0.5f);
            rect.sizeDelta = new Vector2(_locateSize, _locateSize);

            Image background = button_object.GetComponent<Image>();
            background.color = Color.clear;
            background.raycastTarget = true;

            Button button = button_object.GetComponent<Button>();
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiPalette.IconTint();
            button.onClick.AddListener(new UnityAction(delegate { _locate(pActorId); }));

            GameObject icon_object = new GameObject("cn_locate_icon", typeof(RectTransform), typeof(Image));
            icon_object.transform.SetParent(button_object.transform, false);

            RectTransform icon_rect = icon_object.GetComponent<RectTransform>();
            icon_rect.anchorMin = Vector2.zero;
            icon_rect.anchorMax = Vector2.one;
            float bleed = (_locateIconSize - _locateSize) * 0.5f;
            icon_rect.offsetMin = new Vector2(-bleed, -bleed);
            icon_rect.offsetMax = new Vector2(bleed, bleed);

            Image icon = icon_object.GetComponent<Image>();
            icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconGPS");
            if (icon.sprite == null) icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconCitySelect");
            if (icon.sprite == null) icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconArrowDestination");
            icon.raycastTarget = false;
            icon.preserveAspect = true;

            button.targetGraphic = icon;
        }
    }
}
