using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔之国」目录的唯一数据源与文本口径。
    ///
    /// 原版 <c>list_kingdoms</c> 页签（CountryIndexTab）与本轮新增的独立宽窗
    /// （CountryIndexWindow）共用这一份：排序、状态、国祚下限、终局写法、起讫
    /// 只在这里有一处，避免两扇界面各算一套后同一个国家给出两种说法。
    ///
    /// 只读账本，不写账本。盾徽视觉只从 DeadKingdom 取颜色/纹章，
    /// 取不到时退回通用死国盾徽；目录事实不拿 DB 当历史来源。
    /// </summary>
    internal static class CountryIndexData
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

        /// <summary>目录一行：一个政体（前朝一行政体，已亡国的本朝一行）。</summary>
        internal sealed class Row
        {
            internal PolityView polity;
            internal int firstSeenYear = -1;
            /// <summary>峰值人口（历任快照上限）：reignPopulation / 卸任 endPopulation / 亡国 endPopulation 取最大；-1 = 未载。</summary>
            internal int peakPopulation = -1;
            /// <summary>国祚年数（排序键）：起年=建国年>0 否则始见年；终年=灭亡年>0 否则当年；起年无据则 -1。</summary>
            internal int spanYears = -1;
        }

        private static GameObject _banner_prefab;
        private static bool _logged_no_banner;

        // ------------------------------------------------------------ 数据

        /// <summary>
        /// 目录数据源 = 各国政体摊平（D109）：存续国的本朝不进目录，其前朝进；
        /// 已亡国的本朝与前朝都进。一国一行的旧口径会让前朝凭空消失。
        /// 过滤按亡因裁行；排序键在收数时一次算好，比较函数只碰 Row 字段（确定性）。
        /// </summary>
        internal static List<Row> Gather(CountryIndexSort pSort, CountryIndexFilter pFilter)
        {
            int current_year = Date.getCurrentYear();
            List<Row> rows = new List<Row>();
            IReadOnlyList<CountryRecord> all = LineageLedger.Countries();
            for (int i = 0; i < all.Count; i++)
            {
                CountryRecord record = all[i];
                if (record == null || record.kingdomId < 0L) continue;

                bool gone = IsPast(record);
                List<PolityView> polities = LineageLedger.PolitiesOf(record.kingdomId);
                int peak = -1;
                bool peak_done = false;
                for (int k = 0; k < polities.Count; k++)
                {
                    PolityView polity = polities[k];
                    if (polity == null) continue;
                    if (polity.current && !gone) continue;
                    if (pFilter == CountryIndexFilter.RemovedOnly &&
                        !string.Equals(polity.endKind, CountryEndKind.Removed, StringComparison.Ordinal)) continue;
                    if (pFilter == CountryIndexFilter.DynastyFallOnly &&
                        !string.Equals(polity.endKind, CountryEndKind.DynastyFall, StringComparison.Ordinal)) continue;
                    if (pFilter == CountryIndexFilter.UsurpedOnly &&
                        !string.Equals(polity.endKind, CountryEndKind.Usurped, StringComparison.Ordinal)) continue;

                    if (!peak_done)
                    {
                        peak = CountryPeak(record);
                        peak_done = true;
                    }

                    Row row = new Row { polity = polity, firstSeenYear = record.firstSeenYear };
                    row.peakPopulation = peak;
                    row.spanYears = SpanYears(polity, pRowFirstSeen: record.firstSeenYear, pCurrentYear: current_year);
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

        /// <summary>
        /// 国祚年数（排序键，非展示）：起年优先建国年，退始见年；无据返回 -1 排最后。
        /// 终年未载（部分可考的政体）按当年收口，与「存续最久」的直觉一致。
        /// </summary>
        private static int SpanYears(PolityView pPolity, int pRowFirstSeen, int pCurrentYear)
        {
            int start = pPolity.foundedYear > 0
                ? pPolity.foundedYear
                : (pPolity.firstSeenYear > 0 ? pPolity.firstSeenYear : pRowFirstSeen);
            if (start <= 0) return -1;
            int end = pPolity.endedKnown && pPolity.endedYear > 0 ? pPolity.endedYear : pCurrentYear;
            if (end < start) end = start;
            return end - start + 1;
        }

        /// <summary>
        /// 已亡判定：账本有 Ended 事件优先；旧档没有 Ended 时，用活国存在性做保守判断。
        /// 这里不查原版 DeadKingdom 的 SQLite，不依赖 <c>Config.disable_db</c>。
        /// </summary>
        internal static bool IsPast(CountryRecord pRecord)
        {
            if (pRecord == null) return false;
            if (pRecord.HasEnded()) return true;

            try
            {
                Kingdom live = World.world == null || World.world.kingdoms == null
                    ? null
                    : World.world.kingdoms.get(pRecord.kingdomId);
                return live == null || live.isRekt() || live.hasDied();
            }
            catch
            {
                // 世界正在切换/对象已释放：保守地留在目录里，避免旧档亡国凭空消失。
                return true;
            }
        }

        /// <summary>终年由近及远；终年未载者列后；再按始见年与国名定序。</summary>
        internal static int Compare(Row pLeft, Row pRight)
        {
            PolityView left = pLeft == null ? null : pLeft.polity;
            PolityView right = pRight == null ? null : pRight.polity;
            if (left == null || right == null) return left == null ? 1 : -1;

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

        // ------------------------------------------------------------ 文本

        /// <summary>
        /// 目录一行是「朝代」而不是「国家」：有王室姓可考时写朝代名（刘氏汉国），
        /// 否则退回国号；旧档无 houseSurname，显示与升级前一致（宪法 10.8.7–10.8.8）。
        /// </summary>
        internal static string Name(PolityView pPolity)
        {
            if (!string.IsNullOrEmpty(pPolity.dynastyName)) return pPolity.dynastyName;
            return string.IsNullOrEmpty(pPolity.name)
                ? L("cn_country_unnamed", "无名之国")
                : pPolity.name;
        }

        internal static string LastKing(PolityView pPolity)
        {
            return string.IsNullOrEmpty(pPolity.lastKingName)
                ? L("cn_country_lost", "失载")
                : pPolity.lastKingName;
        }

        /// <summary>
        /// 国祚年数。起年不可考时只能给「始见以来」的下限，不能写成完整国祚，
        /// 所以用 ASCII 的 N+ 而不是 ≥N：窄窗口里 ≥ 按全角算会挤出省略号。
        /// </summary>
        internal static string Age(PolityView pPolity)
        {
            int years = CountryHistoryReport.PolityYears(pPolity, Date.getCurrentYear());
            if (years <= 0) return L("cn_country_lost", "失载");

            bool exact = pPolity.foundedYear > 0;
            return exact ? years.ToString() : years + "+";
        }

        /// <summary>
        /// 状态只写「已亡 / 部分可考」，不写亡国年：年数在下排国祚格，
        /// 两个数字并排语义打架；亡国年由目录倒序体现，详情与国史里有完整起讫。
        /// </summary>
        internal static string Status(PolityView pPolity)
        {
            if (!pPolity.endedKnown) return L("cn_country_partial", "部分可考");
            if (!CountryHistoryReport.IsPolityPartial(pPolity)) return L("cn_country_dead", "已亡");
            return L("cn_country_dead", "已亡") + " · " + L("cn_country_partial_short", "部分");
        }

        /// <summary>终局：国除（整国被移除）与前朝之亡分开写，后者再分「改朝（被取代）」与「被篡」。</summary>
        internal static string EndKind(PolityView pPolity)
        {
            if (!pPolity.endedKnown) return L("cn_country_lost", "失载");
            if (string.Equals(pPolity.endKind, CountryEndKind.Removed, StringComparison.Ordinal))
                return L("cn_country_end_removed", "国除");
            if (string.Equals(pPolity.endKind, CountryEndKind.DynastyFall, StringComparison.Ordinal))
                return L("cn_country_end_dynastyfall", "改朝");
            if (string.Equals(pPolity.endKind, CountryEndKind.Usurped, StringComparison.Ordinal))
                return L("cn_country_end_usurped", "被篡");
            return string.IsNullOrEmpty(pPolity.endKind)
                ? L("cn_country_lost", "失载")
                : pPolity.endKind;
        }

        /// <summary>
        /// 起讫。起年优先用建国年；不可考时用始见年，并说明是下限而不是建国年。
        /// pShort 给窄列用的纯数字写法，长写法带「第 N 年」后缀。
        /// </summary>
        internal static string Span(Row pRow, bool pShort)
        {
            PolityView polity = pRow == null ? null : pRow.polity;
            if (polity == null) return L("cn_country_span_unknown", "起讫失载");

            bool exact = polity.foundedYear > 0;
            int start = exact ? polity.foundedYear
                : (polity.firstSeenYear > 0 ? polity.firstSeenYear : pRow.firstSeenYear);
            int end = polity.endedKnown && polity.endedYear > 0 ? polity.endedYear : -1;

            if (start > 0 && end > 0)
                return pShort
                    ? start + "—" + end
                    : string.Format(L("cn_country_span_range", "第 {0}—{1} 年"), start, end);
            if (end > 0)
                return pShort
                    ? "—" + end
                    : string.Format(L("cn_country_span_until", "至第 {0} 年"), end);
            if (start > 0)
                return pShort
                    ? start + (exact ? "—" : "+")
                    : exact
                        ? string.Format(L("cn_country_span_from", "第 {0} 年起"), start)
                        : string.Format(L("cn_country_span_seen", "第 {0} 年始见"), start);
            return L("cn_country_span_unknown", "起讫失载");
        }

        // ------------------------------------------------------------ 盾徽

        /// <summary>
        /// 盾徽只借 DeadKingdom 的视觉（颜色/纹章/国徽），不读它做历史事实；
        /// DB 被禁用或旧档无记录时返回 null，行会退回通用死国盾徽。
        /// </summary>
        internal static Kingdom DeadKingdom(long pKingdomId)
        {
            try
            {
                if (Config.disable_db || World.world == null || World.world.kingdoms == null) return null;
                return World.world.kingdoms.db_get(pKingdomId);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 从原版 list_kingdoms 的 _list_element_prefab 里取「Kingdom Banner」子物体，
        /// 只借它的盾徽视觉；行本身仍是账本数据排出来的。
        /// 页签与宽窗共用同一份 prefab，不各自再取一次。
        /// </summary>
        internal static void CacheBanner(Transform pAnchor)
        {
            if (_banner_prefab != null || pAnchor == null) return;

            try
            {
                ScrollWindow window = pAnchor.GetComponentInParent<ScrollWindow>();
                ListWindow list = window == null ? null : window.GetComponentInChildren<ListWindow>(true);
                if (list != null)
                {
                    FieldInfo field = typeof(ListWindow).GetField("_list_element_prefab",
                        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    GameObject row = field == null ? null : field.GetValue(list) as GameObject;
                    Transform banner = row == null ? null : row.transform.Find("Kingdom Banner");
                    if (banner != null) _banner_prefab = banner.gameObject;
                }

                if (_banner_prefab == null)
                {
                    GameObject row = Resources.Load<GameObject>("ui/list_element_kingdom");
                    Transform banner = row == null ? null : row.transform.Find("Kingdom Banner");
                    if (banner != null) _banner_prefab = banner.gameObject;
                }

                if (_banner_prefab == null && !_logged_no_banner)
                {
                    _logged_no_banner = true;
                    Debug.Log("[CN_Lineage] 未取到原版国家行盾徽 prefab，往昔之国改用通用死国盾徽");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CN_Lineage] 读取原版国家行 prefab 失败：" + e);
            }
        }

        /// <summary>行首盾徽：取得到死国对象时用原版 KingdomBanner，否则退回通用图标。</summary>
        internal static void AddBanner(RectTransform pRow, Kingdom pDead,
                                       float pX, float pY, float pSize)
        {
            if (_banner_prefab != null && pDead != null)
            {
                GameObject go = null;
                try
                {
                    go = UnityEngine.Object.Instantiate(_banner_prefab, pRow, false);
                    go.name = "cn_country_banner";

                    RectTransform rect = go.transform as RectTransform;
                    UiKit.TopLeft(rect, pX, pY, pSize, pSize);

                    KingdomBanner banner = go.GetComponentInChildren<KingdomBanner>(true);
                    if (banner == null)
                    {
                        UnityEngine.Object.Destroy(go);
                        AddFallbackBanner(pRow, pX, pY, pSize);
                        return;
                    }
                    banner.load(pDead);

                    // 盾徽只负责看：点击、Tooltip、EventTrigger 与射线全部让给整行按钮。
                    foreach (Button button in go.GetComponentsInChildren<Button>(true))
                        button.enabled = false;
                    foreach (TipButton tip in go.GetComponentsInChildren<TipButton>(true))
                        tip.enabled = false;
                    EventTrigger[] triggers = go.GetComponentsInChildren<EventTrigger>(true);
                    for (int i = 0; i < triggers.Length; i++)
                        UnityEngine.Object.Destroy(triggers[i]);
                    Graphic[] graphics = go.GetComponentsInChildren<Graphic>(true);
                    for (int i = 0; i < graphics.Length; i++)
                        graphics[i].raycastTarget = false;
                    return;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[CN_Lineage] 亡国盾徽加载失败：" + e);
                    if (go != null) UnityEngine.Object.Destroy(go);
                }
            }

            AddFallbackBanner(pRow, pX, pY, pSize);
        }

        private static void AddFallbackBanner(RectTransform pRow, float pX, float pY, float pSize)
        {
            GameObject go = new GameObject("cn_country_banner_fallback",
                typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pRow, false);

            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pSize, pSize);

            Image background = go.GetComponent<Image>();
            background.color = UiPalette.Lacquer;
            background.raycastTarget = false;

            Sprite icon = SpriteTextureLoader.getSprite("ui/Icons/iconDeadKingdom");
            if (icon == null) icon = SpriteTextureLoader.getSprite("ui/Icons/iconKingdomList");
            if (icon == null) return;

            float inner = Mathf.Max(12f, pSize - 26f);
            GameObject icon_object = new GameObject("cn_country_banner_icon",
                typeof(RectTransform), typeof(Image));
            icon_object.transform.SetParent(go.transform, false);
            RectTransform icon_rect = icon_object.GetComponent<RectTransform>();
            UiKit.TopLeft(icon_rect, (pSize - inner) * 0.5f, (pSize - inner) * 0.5f, inner, inner);

            Image image = icon_object.GetComponent<Image>();
            image.sprite = icon;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
