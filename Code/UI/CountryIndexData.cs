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
    /// <summary>国家目录的本地化文本、盾徽与国色；事实来自 CountryReadModel。</summary>
    internal static class CountryIndexData
    {
        private static GameObject _banner_prefab;
        private static bool _logged_no_banner;

        // ------------------------------------------------------------ 文本

        /// <summary>
        /// 目录一行是「朝代」而不是「国家」：有王室姓可考时写朝代名（刘氏汉国），
        /// 否则退回国号；旧档无 houseSurname，显示与升级前一致（宪法 10.8.7–10.8.8）。
        /// </summary>
        internal static string Name(PolityView pPolity)
        {
            return CountryReadModel.Name(pPolity, L("cn_country_unnamed", "无名之国"));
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
        internal static string Age(CountryReadModel.Row pRow)
        {
            int years = pRow.spanYears;
            if (years <= 0) return L("cn_country_lost", "失载");

            bool exact = pRow.polity.foundedYear > 0;
            return exact ? years.ToString() : years + "+";
        }

        /// <summary>
        /// 状态只写「已亡 / 部分可考」，不写亡国年：年数在下排国祚格，
        /// 两个数字并排语义打架；亡国年由目录倒序体现，详情与国史里有完整起讫。
        /// </summary>
        internal static string Status(CountryReadModel.Row pRow)
        {
            if (pRow != null && pRow.isAlivePolity) return L("cn_country_kpi_alive", "今存");
            return pRow == null ? L("cn_country_lost", "失载") : Status(pRow.polity);
        }

        internal static string Status(PolityView pPolity)
        {
            if (!pPolity.endedKnown) return L("cn_country_partial", "部分可考");
            if (!CountryHistoryReport.IsPolityPartial(pPolity)) return L("cn_country_dead", "已亡");
            return L("cn_country_dead", "已亡") + " · " + L("cn_country_partial_short", "部分");
        }

        /// <summary>国除细因悬停说明：攻灭 / 并入 / 断统瓦解 / 灾亡；无细因返回空。</summary>
        internal static string EndCauseDetail(PolityView pPolity)
        {
            if (pPolity == null || !string.Equals(pPolity.endKind, CountryEndKind.Removed, StringComparison.Ordinal))
                return string.Empty;
            if (pPolity.endCause == CountryRemovalCause.Conquered)
                return string.IsNullOrEmpty(pPolity.endRelatedKingdomName)
                    ? L("cn_country_cause_conquered", "攻灭")
                    : string.Format(L("cn_country_cause_conquered_by", "为{0}攻灭"), pPolity.endRelatedKingdomName);
            if (pPolity.endCause == CountryRemovalCause.Annexed)
                return string.IsNullOrEmpty(pPolity.endRelatedKingdomName)
                    ? L("cn_country_cause_annexed", "绝嗣并入邻国")
                    : string.Format(L("cn_country_cause_annexed_to", "绝嗣并入{0}"), pPolity.endRelatedKingdomName);
            if (pPolity.endCause == CountryRemovalCause.RestorationUnion)
                return string.IsNullOrEmpty(pPolity.endRelatedKingdomName)
                    ? L("cn_country_cause_restoration_union", "同旗归并")
                    : string.Format(L("cn_country_cause_restoration_union_to", "同旗归并于{0}"), pPolity.endRelatedKingdomName);
            if (pPolity.endCause == CountryRemovalCause.Partitioned)
                return L("cn_country_cause_partitioned", "断统瓦解");
            if (pPolity.endCause == CountryRemovalCause.Disaster)
                return L("cn_country_cause_disaster", "罹灾国除");
            return string.Empty;
        }

        internal static string EndKind(CountryReadModel.Row pRow)
        {
            if (pRow != null && pRow.isAlivePolity) return L("cn_country_end_alive", "存续");
            return pRow == null ? L("cn_country_lost", "失载") : EndKind(pRow.polity);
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
        internal static string Span(CountryReadModel.Row pRow, bool pShort)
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
        /// 盾徽视觉对象：存续国直接取活 Kingdom，亡国取 DeadKingdom；
        /// 取不到时返回 null，行会退回通用死国盾徽。
        /// </summary>
        internal static Kingdom BannerKingdom(long pKingdomId)
        {
            try
            {
                if (World.world?.kingdoms != null)
                {
                    Kingdom live = World.world.kingdoms.get(pKingdomId);
                    if (live != null && !live.isRekt()) return live;
                }
            }
            catch { }
            return DeadKingdom(pKingdomId);
        }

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

        internal static Kingdom ResolveKingdomVisual(long kingdomId)
        {
            Kingdom live = World.world == null || World.world.kingdoms == null ? null : World.world.kingdoms.get(kingdomId);
            return live ?? CountryIndexData.DeadKingdom(kingdomId);
        }

        internal static Color ResolveCountryColor(long kingdomId)
        {
            return ResolveCountryColor(kingdomId, ResolveKingdomVisual(kingdomId));
        }

        internal static Color ResolveCountryColor(long kingdomId, Kingdom source)
        {
            ColorAsset asset = source == null ? null : source.getColor();
            if (asset != null) return asset.getColorMain();
            Color[] palette = { UiPalette.IdentityActing, UiPalette.Adopted, UiPalette.ReaderGold,
                UiPalette.LineageFemale, UiPalette.LineageMale, UiPalette.ReaderMuted };
            uint hash = unchecked((uint)kingdomId ^ (uint)(kingdomId >> 32));
            return Color.Lerp(UiPalette.TableRow, palette[hash % (uint)palette.Length], 0.65f);
        }

        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
