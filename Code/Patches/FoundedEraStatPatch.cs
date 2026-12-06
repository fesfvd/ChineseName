using System;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Chinese_Name;

/// <summary>
/// 原版各元窗口统计页「创立 / 始建 / 始于」年号纪年改造补丁：
/// 1. 在 <c>CityManager.newCity</c> 记录建城所属王国（<see cref="DataS.city_founder_kingdom_id"/>），
///    使城池易主后仍可追溯最初建城时的在位年号与君主；
/// 2. 统一收口于 <c>StatsWindow.showStatRow</c>（7 参重载，全 12 个原版元窗口共用入口），
///    将 <c>founded</c> / <c>created</c> / <c>started_at</c> 改为「始建于 某年号某年（世元X年）」，
///    并在悬停时展示当时在位君主（含已故君王庙号谥号、年号任期、所属朝代与原版纪日）。
/// </summary>
public class FoundedEraStatPatch : IPatch
{
    private const double CityTransferToleranceSeconds = 60.0;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(FoundedEraStatPatch));

        MethodInfo newCity = AccessTools.Method(typeof(CityManager), "newCity",
            new Type[] { typeof(Kingdom), typeof(TileZone), typeof(Actor) });
        if (newCity != null)
        {
            harmony.Patch(newCity, postfix: new HarmonyMethod(GetType(), nameof(after_new_city)));
        }
        else
        {
            Debug.LogWarning("[CN_Lineage] FoundedEraStatPatch：找不到 CityManager.newCity，建城属国记录跳过");
        }

        MethodInfo showStatRow = AccessTools.Method(typeof(StatsWindow), "showStatRow",
            new Type[]
            {
                typeof(string), typeof(object), typeof(MetaType), typeof(long),
                typeof(string), typeof(string), typeof(TooltipDataGetter)
            });
        if (showStatRow != null)
        {
            harmony.Patch(showStatRow, postfix: new HarmonyMethod(GetType(), nameof(after_show_stat_row)));
        }
        else
        {
            Debug.LogWarning("[CN_Lineage] FoundedEraStatPatch：找不到 StatsWindow.showStatRow，年号纪年替换跳过");
        }
    }

    private static void after_new_city(Kingdom pKingdom, City __result)
    {
        try
        {
            if (__result == null || __result.data == null) return;
            if (pKingdom == null || pKingdom.data == null || !pKingdom.isCiv()) return;
            __result.data.set(DataS.city_founder_kingdom_id, pKingdom.getID());
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 记录建城属国失败：" + e.Message);
        }
    }

    private static void after_show_stat_row(StatsWindow __instance, string pId, KeyValueField __result)
    {
        if (__instance == null || __result == null || string.IsNullOrEmpty(pId)) return;
        if (pId != "founded" && pId != "created" && pId != "started_at") return;

        try
        {
            double createdTime;
            long kingdomId;
            if (!TryExtractSource(__instance, out createdTime, out kingdomId)) return;

            int worldYear = Date.getYear(createdTime);
            string vanillaDate = Date.getDate(createdTime);
            EraDateInfo info = EraDateResolver.Resolve(kingdomId, worldYear, vanillaDate, UiKit.Localize);
            if (info == null) return;

            if (__result.name_text != null)
            {
                if (pId == "founded")
                    __result.name_text.text = UiKit.Localize("cn_stat_founded_label", "始建于");
                else if (pId == "created")
                    __result.name_text.text = UiKit.Localize("cn_stat_created_label", "始现于");
                else if (pId == "started_at")
                    __result.name_text.text = UiKit.Localize("cn_stat_started_label", "始于");
            }

            if (__result.value != null)
            {
                __result.value.text = info.hasReign
                    ? Toolbox.coloredString(info.valueText, UiPalette.GoldHex)
                    : info.valueText;
            }

            string tipTitle = info.tipTitle;
            string tipDesc = info.tipDescription;
            __result.setMetaForTooltip(MetaType.None, -1L, "tip", delegate
            {
                return new TooltipData
                {
                    tip_name = tipTitle,
                    tip_description = tipDesc
                };
            });

            // 挂接对象池安全的整行悬停桥接：停在左侧「始建于」或整行空白处同样出提示，
            // 行被池复用到无 tooltip 的普通统计项时因 on_hover_value==null 自动静默。
            FoundedStatRowHover bridge = __result.gameObject.GetComponent<FoundedStatRowHover>();
            if (bridge == null) bridge = __result.gameObject.AddComponent<FoundedStatRowHover>();
            bridge.Bind(__result);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 替换统计页始建年号失败：" + e.Message);
        }
    }

    private static bool TryExtractSource(StatsWindow pWindow, out double pCreatedTime, out long pKingdomId)
    {
        pCreatedTime = 0.0;
        pKingdomId = -1L;

        KingdomWindow kw = pWindow as KingdomWindow;
        if (kw != null)
        {
            Kingdom k = kw.getMetaObject();
            if (k == null || k.data == null) return false;
            pCreatedTime = k.data.created_time;
            pKingdomId = k.getID();
            return true;
        }

        CityWindow cw = pWindow as CityWindow;
        if (cw != null)
        {
            City c = cw.getMetaObject();
            if (c == null || c.data == null) return false;
            pCreatedTime = c.data.created_time;
            pKingdomId = ResolveCityFounderKingdomId(c);
            return true;
        }

        ClanWindow clw = pWindow as ClanWindow;
        if (clw != null)
        {
            Clan cl = clw.getMetaObject();
            if (cl == null || cl.data == null) return false;
            pCreatedTime = cl.data.created_time;
            pKingdomId = cl.data.founder_kingdom_id;
            return true;
        }

        ArmyWindow aw = pWindow as ArmyWindow;
        if (aw != null)
        {
            Army a = aw.getMetaObject();
            if (a == null || a.data == null) return false;
            pCreatedTime = a.data.created_time;
            pKingdomId = LineageLedger.ReadArmyFounderKingdomId(a.getID(), Date.getYear(pCreatedTime));
            return true;
        }

        FamilyWindow fw = pWindow as FamilyWindow;
        if (fw != null)
        {
            Family f = fw.getMetaObject();
            if (f == null || f.data == null) return false;
            pCreatedTime = f.data.created_time;
            pKingdomId = f.data.founder_kingdom_id;
            return true;
        }

        CultureWindow cuw = pWindow as CultureWindow;
        if (cuw != null)
        {
            Culture cu = cuw.getMetaObject();
            if (cu == null || cu.data == null) return false;
            pCreatedTime = cu.data.created_time;
            pKingdomId = cu.data.creator_kingdom_id;
            return true;
        }

        LanguageWindow lw = pWindow as LanguageWindow;
        if (lw != null)
        {
            Language la = lw.getMetaObject();
            if (la == null || la.data == null) return false;
            pCreatedTime = la.data.created_time;
            pKingdomId = la.data.creator_kingdom_id;
            return true;
        }

        ReligionWindow rw = pWindow as ReligionWindow;
        if (rw != null)
        {
            Religion re = rw.getMetaObject();
            if (re == null || re.data == null) return false;
            pCreatedTime = re.data.created_time;
            pKingdomId = re.data.creator_kingdom_id;
            return true;
        }

        AllianceWindow alw = pWindow as AllianceWindow;
        if (alw != null)
        {
            Alliance al = alw.getMetaObject();
            if (al == null || al.data == null) return false;
            pCreatedTime = al.data.created_time;
            pKingdomId = al.data.founder_kingdom_id;
            return true;
        }

        WarWindow ww = pWindow as WarWindow;
        if (ww != null)
        {
            War w = ww.getMetaObject();
            if (w == null || w.data == null) return false;
            pCreatedTime = w.data.created_time;
            pKingdomId = w.data.started_by_kingdom_id;
            return true;
        }

        PlotWindow pw = pWindow as PlotWindow;
        if (pw != null)
        {
            Plot pl = pw.getMetaObject();
            if (pl == null || pl.data == null) return false;
            pCreatedTime = pl.data.created_time;
            if (pl.data.founder_id >= 0L && World.world != null && World.world.units != null)
            {
                Actor founder = World.world.units.get(pl.data.founder_id);
                if (founder != null && founder.kingdom != null && founder.kingdom.isCiv())
                    pKingdomId = founder.kingdom.getID();
            }
            return true;
        }

        SubspeciesWindow sw = pWindow as SubspeciesWindow;
        if (sw != null)
        {
            Subspecies sp = sw.getMetaObject();
            if (sp == null || sp.data == null) return false;
            pCreatedTime = sp.data.created_time;
            pKingdomId = -1L;
            return true;
        }

        return false;
    }

    private static long ResolveCityFounderKingdomId(City pCity)
    {
        if (pCity == null || pCity.data == null) return -1L;

        long recorded;
        pCity.data.get(DataS.city_founder_kingdom_id, out recorded, -1L);
        if (recorded >= 0L) return recorded;

        // 旧档回退：若城池从未易主（timestamp_kingdom 为 0 或在建城当年内），当前属国即建城属国；
        // 已被攻占/叛乱改属的旧城不反推史实，退归纯世元纪年。
        double transferTime = pCity.data.timestamp_kingdom;
        if (transferTime <= 0.0 || Math.Abs(transferTime - pCity.data.created_time) <= CityTransferToleranceSeconds)
        {
            if (pCity.kingdom != null && pCity.kingdom.isCiv()) return pCity.kingdom.getID();
            if (pCity.data.kingdomID >= 0L) return pCity.data.kingdomID;
        }
        return -1L;
    }

    /// <summary>
    /// 整行悬停桥接：与 KeyValueField.setMetaForTooltip 协同工作。
    /// 仅当当前行的 <c>on_hover_value</c> 非空时转发悬停，池复用到无 tooltip 的行自动静默。
    /// </summary>
    private sealed class FoundedStatRowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private KeyValueField _field;

        internal void Bind(KeyValueField pField)
        {
            _field = pField;
        }

        public void OnPointerEnter(PointerEventData pEventData)
        {
            if (_field == null || !InputHelpers.mouseSupported) return;
            if (_field.on_hover_value == null) return;
            if (Tooltip.isShowingFor(_field)) return;
            _field.on_hover_value.Invoke();
        }

        public void OnPointerExit(PointerEventData pEventData)
        {
            if (_field == null || !InputHelpers.mouseSupported) return;
            if (_field.on_hover_value_out != null && Tooltip.isShowingFor(_field))
                _field.on_hover_value_out.Invoke();
        }
    }
}
