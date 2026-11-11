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
    private const float HeaderHeight = 14f;
    private const float IconSlot = 18f;
    private const float IconSize = 14f;
    private const float NameX = IconSlot;
    private const float GenColumnWidth = 56f;
    private const float RelationColumnWidth = 56f;
    private const float LocateSize = 22f;
    private const float LocateIconSize = 24f;
    private const float FooterHeight = 26f;

    private static ClanLineageGraph _graph_cache;
    private static long _graph_cache_founder = -1L;
    private static int _graph_cache_revision = -1;

    /// <summary>一行宗子：第一行姓名/关系/代际，第二行在位；文本已格式化，渲染层不再读数据。</summary>
    internal sealed class RowData
    {
        internal long actor_id;
        internal string left;
        internal string relation;
        internal string generation;
        internal string period;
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
        List<LeaderEntry> chiefs = pClan == null || pClan.data == null ? null : pClan.data.past_chiefs;
        if (chiefs == null || chiefs.Count == 0) return table;

        table.has_chiefs = true;

        int current_year = pCurrentYear;
        int founder_generation = GetFounderGeneration(pClan);
        int previous_rank = -1;

        // 摄理与宗子分开记（D58）：合法线断绝时由内核按族法性别选尊长摄理，原版 past_chiefs 照旧记他一笔。
        // 历代表把摄理者也列出来（否则整段摄理会被误读成丢记录），但不占宗子序号。
        pClan.data.get(DataS.acting_chiefs, out string acting_raw, string.Empty);
        int shown = 0;
        int acting_shown = 0;

        for (int i = 0; i < chiefs.Count; i++)
        {
            LeaderEntry entry = chiefs[i];
            if (entry == null) continue;

            string name = entry.name;
            Actor actor = ClanLineageCanvas.Live(entry.id);
            if (actor != null) name = actor.getName();
            if (string.IsNullOrEmpty(name)) name = "?";

            bool dead = actor == null;
            int start_year = Date.getYear(entry.timestamp_ago);
            bool acting = ActingChiefs.Contains(acting_raw, entry.id, start_year);

            int end_year = entry.timestamp_end > entry.timestamp_ago ? Date.getYear(entry.timestamp_end) : current_year;

            int generation = LookupGeneration(pClan, entry.id, actor);
            int generation_rank = generation > 0 && founder_generation > 0
                ? generation - founder_generation + 1
                : 0;

            string generation_text = generation_rank > 0 ? GenerationTitle(generation_rank)
                : ClanLineageCanvas.L("cn_clan_history_generation_unknown", "世代未记录");

            bool same_generation = generation_rank > 0 && generation_rank == previous_rank;
            previous_rank = generation_rank;

            int reign_years = end_year - start_year;
            string period = string.Format(ClanLineageCanvas.L("cn_clan_history_years", "{0} 年"),
                ClanPanelUi.Years(start_year, end_year));
            period += " · " + (reign_years > 0
                ? string.Format(ClanLineageCanvas.L("cn_clan_history_reign", "在位 {0} 年"), reign_years)
                : ClanLineageCanvas.L("cn_clan_history_same_year", "当年更替"));
            // 窄窗里第二行本就放不下更多字，同代标记只在宽度够时追加；代际列重复本身就是提示。
            if (same_generation && pWidth >= 220f)
            {
                period += " · " + ClanLineageCanvas.L("cn_clan_history_same_generation", "同代继任");
            }

            // 序号按表里实际列出的合法宗子数走：摄理者不占号，否则会出现「跳号」。
            string left = acting
                ? ClanLineageCanvas.L("cn_clan_history_acting", "摄理") + " · " + (dead ? "† " : string.Empty) + name
                : (shown + 1) + ". " + (dead ? "† " : string.Empty) + name;

            // 关系词在交接那一刻存进 DataS；旧档没有这条流水，第一行的语义仍然是「首任」。
            // 但 past_chiefs 满 30 条会丢掉最早一条，那时第一行已不是首任，不能硬标。
            string relation_text = LookupRelation(pClan, entry.id);
            if (string.IsNullOrEmpty(relation_text))
            {
                relation_text = i == 0 && chiefs.Count < 30
                    ? ClanLineageCanvas.L("cn_clan_history_relation_first", "首任")
                    : UnknownRelation();
            }

            RowData row = new RowData();
            row.actor_id = entry.id;
            row.left = left;
            row.relation = relation_text;
            row.generation = generation_text;
            row.period = period;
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

    /// <summary>宗谱统计：与「世系图」页同源（始祖闭包），不读 clan.units 脏缓存。</summary>
    internal static void Summary(Clan pClan, out int pCount, out int pDeepest)
    {
        pCount = 0;
        pDeepest = 0;
        int founder_generation = GetFounderGeneration(pClan);
        ClanLineageGraph graph = CachedClanGraph(pClan);
        if (graph != null && graph.nodes.Count > 0)
        {
            pCount = graph.nodes.Count;
            foreach (KinNode node in graph.nodes.Values)
            {
                int generation = node.generation - founder_generation + 1;
                if (generation > pDeepest) pDeepest = generation;
            }
            return;
        }

        // 旧档没记始祖节点，取不到闭包：退回现役族人（与 PatriarchalSystem.CountMembers
        // 同口径），既不用脏缓存，也不把一支有人的族写成「已记录 0 人」。
        if (World.world == null || World.world.units == null) return;

        List<Actor> alive = World.world.units.units_only_alive;
        for (int i = 0; i < alive.Count; i++)
        {
            Actor unit = alive[i];
            if (unit == null || unit.data == null || unit.isRekt()) continue;
            if (unit.clan != pClan) continue;

            pCount++;
            int generation = unit.data.generation - founder_generation + 1;
            if (generation > pDeepest) pDeepest = generation;
        }
    }

    private static ClanLineageGraph CachedClanGraph(Clan pClan)
    {
        KinGraph archive = LineageLedger.Graph;
        if (pClan == null || pClan.data == null || archive == null) return null;

        long founder = pClan.data.founder_actor_id;
        if (_graph_cache != null && _graph_cache_founder == founder &&
            _graph_cache_revision == archive.Revision)
            return _graph_cache;

        _graph_cache = ClanLineageGraph.Build(archive, founder);
        _graph_cache_founder = founder;
        _graph_cache_revision = archive.Revision;
        return _graph_cache;
    }

    internal static int GetFounderGeneration(Clan pClan)
    {
        if (pClan == null || pClan.data == null) return 0;

        pClan.data.get(DataS.founder_generation, out int generation, 0);
        if (generation > 0) return generation;

        KinNode founder;
        return LineageLedger.Graph.TryGet(pClan.data.founder_actor_id, out founder)
            ? founder.generation : 0;
    }

    internal static int LookupGeneration(Clan pClan, long pId, Actor pActor)
    {
        pClan.data.get(DataS.chief_generations, out string raw, string.Empty);
        if (!string.IsNullOrEmpty(raw))
        {
            string prefix = pId + ":";
            string[] parts = raw.Split(';');
            foreach (string part in parts)
            {
                if (!part.StartsWith(prefix, StringComparison.Ordinal)) continue;

                int value;
                if (int.TryParse(part.Substring(prefix.Length), out value)) return value;
            }
        }

        if (pActor != null && !pActor.isRekt() && pActor.data != null) return pActor.data.generation;
        KinNode node;
        return LineageLedger.Graph.TryGet(pId, out node) ? node.generation : 0;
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
        return ClanLineageCanvas.L("cn_clan_history_relation_unknown", "—");
    }

    /// <summary>相对本族始祖的世数，只描述代际，不把历任宗子一律称作祖先。</summary>
    internal static string GenerationTitle(int pGeneration)
    {
        if (pGeneration <= 0) return string.Empty;
        if (pGeneration == 1) return ClanLineageCanvas.L("cn_clan_history_founder", "始祖");
        return string.Format(ClanLineageCanvas.L("cn_clan_history_generation", "第 {0} 世"), pGeneration);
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
            _rowHeight = pWide ? 52f : RowHeight;
            _headerHeight = pWide ? 28f : HeaderHeight;
            _footerHeight = pWide ? 40f : FooterHeight;
            _iconSize = pWide ? 20f : IconSize;
            _locateSize = pWide ? 30f : LocateSize;
            _locateIconSize = pWide ? 32f : LocateIconSize;
            _nameHeight = pWide ? 24f : 14f;
            _nameY = pWide ? -2f : -1f;
            _periodY = pWide ? -30f : -15f;
        }

        internal void Header()
        {
            RectTransform rect = NewRow(_headerHeight, UiPalette.Transparent, null);

            float text_right, name_width, relation_x, relation_width, generation_x, generation_width;
            Columns(out text_right, out name_width, out relation_x, out relation_width,
                out generation_x, out generation_width);

            float header_icon = _wide ? 16f : 12f;
            MakeIcon(rect, "ui/Icons/iconClanList", 2f, (_headerHeight - header_icon) * 0.5f, header_icon);
            ClanPanelUi.AnchoredText(rect, ClanLineageCanvas.L("cn_clan_history_chief_header", "宗子"), _headerFontSize,
                TextAnchor.MiddleLeft, ClanPanelUi.MutedColor, NameX, -1f, name_width, _headerHeight - 2f);
            ClanPanelUi.AnchoredText(rect, ClanLineageCanvas.L("cn_clan_history_relation_header", "与前任关系"), _headerFontSize,
                TextAnchor.MiddleCenter, ClanPanelUi.MutedColor, relation_x, -1f, relation_width, _headerHeight - 2f);
            ClanPanelUi.AnchoredText(rect, ClanLineageCanvas.L("cn_clan_history_generation_header", "代际"), _headerFontSize,
                TextAnchor.MiddleRight, ClanPanelUi.MutedColor, generation_x, -1f, generation_width, _headerHeight - 2f);
        }

        internal void Empty()
        {
            ClanPanelUi.Label(_column, ClanLineageCanvas.L("cn_clan_history_empty", "尚无宗子记录"), _fontSize,
                TextAnchor.MiddleLeft, ClanPanelUi.MutedColor, _width, _wide ? 26f : 18f);
        }

        internal void Row(RowData pRow)
        {
            if (pRow.acting && !_acting_note_drawn)
            {
                _acting_note_drawn = true;
                ClanPanelUi.Label(_column, ClanLineageCanvas.L("cn_clan_history_acting_note", "「摄理」＝摄政 · 不占宗子序号"),
                    _subFontSize, TextAnchor.MiddleLeft, ClanPanelUi.MutedColor, _width, _wide ? 26f : 16f);
            }

            Color band = pRow.ordinal % 2 == 0 ? UiPalette.Row : UiPalette.RowAlt;
            RectTransform rect = NewRow(_rowHeight, band, null);

            Image background = rect.GetComponent<Image>();
            background.raycastTarget = true;
            UiHover.Attach(background, band);

            float text_right, name_width, relation_x, relation_width, generation_x, generation_width;
            Columns(out text_right, out name_width, out relation_x, out relation_width,
                out generation_x, out generation_width);

            string icon_path = pRow.ordinal == 0 && !pRow.acting ? "ui/Icons/iconKings" : "ui/Icons/iconClanList";
            MakeIcon(rect, icon_path, 2f, (_rowHeight - _iconSize) * 0.5f, _iconSize);

            Text name_text = ClanPanelUi.AnchoredText(rect,
                UiTextFit.Fit(pRow.left, pRow.left, name_width, _fontSize), _fontSize,
                TextAnchor.MiddleLeft, pRow.acting ? ClanPanelUi.MutedColor : ClanPanelUi.TextColor,
                NameX, _nameY, name_width, _nameHeight);
            ClanPanelUi.AnchoredText(rect, pRow.relation, _fontSize, TextAnchor.MiddleCenter, ClanPanelUi.MutedColor,
                relation_x, _nameY, relation_width, _nameHeight);
            ClanPanelUi.AnchoredText(rect, pRow.generation, _fontSize, TextAnchor.MiddleRight, ClanPanelUi.MutedColor,
                generation_x, _nameY, generation_width, _nameHeight);
            ClanPanelUi.AnchoredText(rect, pRow.period, _subFontSize, TextAnchor.MiddleLeft, ClanPanelUi.MutedColor,
                NameX, _periodY, Mathf.Max(40f, text_right - NameX - 2f), _wide ? 20f : 12f);

            if (_open_actor != null)
            {
                Button button = name_text.gameObject.AddComponent<Button>();
                button.targetGraphic = name_text;
                button.transition = Selectable.Transition.None;
                name_text.raycastTarget = true;
                long actor_id = pRow.actor_id;
                button.onClick.AddListener(new UnityAction(delegate { _open_actor(actor_id); }));
            }

            if (_locate != null) MakeLocate(rect, pRow.actor_id);
        }

        /// <summary>表体与页脚之间的分隔：9px 空白带，中间一根金色发丝线。</summary>
        internal void Divider()
        {
            RectTransform rect = NewRow(9f, UiPalette.Transparent, null);
            ClanPanelUi.Hairline(rect, 6f, 4f, Mathf.Max(8f, _width - 12f), ClanPanelUi.RuleColor);
        }

        /// <summary>页脚行：左标签右数值，可点行靠整行 hover 反馈。</summary>
        internal void Footer(string pName, string pValue, Color pValueColor, UnityAction pOnClick)
        {
            bool clickable = pOnClick != null;
            RectTransform rect = NewRow(_footerHeight, UiPalette.Row, pOnClick);

            float usable = Mathf.Max(80f, _width - 8f);
            float half = Mathf.Max(40f, usable * 0.45f);
            float text_height = _footerHeight - 8f;

            ClanPanelUi.AnchoredText(rect, pName, _fontSize, TextAnchor.MiddleLeft, ClanPanelUi.MutedColor,
                8f, -1f, half - 8f, text_height);
            Text value = ClanPanelUi.AnchoredText(rect,
                UiTextFit.Fit(pValue, pValue, usable - half - 6f, _fontSize), _fontSize,
                TextAnchor.MiddleRight, pValueColor, half, -1f, usable - half - 6f, text_height);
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
