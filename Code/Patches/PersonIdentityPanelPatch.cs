using System;
using System.Reflection;
using Chinese_Name.lineage;
using Chinese_Name.ui;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>人物面板只读接入；事实装配与显示分别由服务和组件负责。</summary>
public sealed class PersonIdentityPanelPatch : IPatch
{
    private static readonly MethodInfo ShowStat = AccessTools.Method(typeof(StatsWindow), "showStatRow",
        new[] { typeof(string), typeof(object), typeof(MetaType), typeof(long), typeof(string),
            typeof(string), typeof(TooltipDataGetter) });

    public void Initialize()
    {
        MethodInfo showInfo = AccessTools.Method(typeof(UnitWindow), "showInfo");
        MethodInfo showRows = AccessTools.Method(typeof(UnitWindow), "showStatsRows");
        if (ShowStat == null || showInfo == null || showRows == null)
            throw new MissingMethodException("人物职业身份面板所需原版入口缺失");

        var harmony = new Harmony(nameof(PersonIdentityPanelPatch));
        if (Harmony.GetPatchInfo(showInfo)?.Owners.Contains(harmony.Id) != true)
            harmony.Patch(showInfo, postfix: new HarmonyMethod(typeof(PersonIdentityPanelPatch), nameof(AfterInfo)));
        if (Harmony.GetPatchInfo(showRows)?.Owners.Contains(harmony.Id) != true)
            harmony.Patch(showRows, postfix: new HarmonyMethod(typeof(PersonIdentityPanelPatch), nameof(AfterRows)));
        PatchOtherSurfaces(harmony);
        ModClass.LogInfo("[CN_PersonIdentity] 人物职业、身份明细与姓名上方名衔挂接已安装");
    }

    private static void PatchOtherSurfaces(Harmony harmony)
    {
        Patch(AccessTools.Method(typeof(StatsWindow), "tryToShowActor"), nameof(BeforeActorRow), true);
        Patch(AccessTools.Method(typeof(StatsRowsContainer), "showStatRow"), nameof(AfterStatRow), false);
        Patch(AccessTools.Method(typeof(TooltipLibrary), "showActor"), nameof(AfterActorTooltip), false);
        Patch(AccessTools.Method(typeof(Tooltip), "addLineText"), nameof(BeforeTooltipLine), true);

        void Patch(MethodInfo target, string name, bool prefix)
        {
            if (target == null) throw new MissingMethodException(name);
            if (Harmony.GetPatchInfo(target)?.Owners.Contains(harmony.Id) == true) return;
            var patch = new HarmonyMethod(typeof(PersonIdentityPanelPatch), name);
            if (prefix) harmony.Patch(target, prefix: patch);
            else harmony.Patch(target, postfix: patch);
        }
    }

    private static void BeforeActorRow(StatsWindow __instance, ref string __0)
    {
        if (__0 == "village_statistics_leader" && __instance is CityWindow window)
            __0 = PersonIdentityService.GovernorTitleKey(window.getMetaObject());
    }

    private static void AfterStatRow(string __0, string __2, MetaType __3, long __4, KeyValueField __result)
    {
        if (__0 != "king" || __3 != MetaType.Unit || __4 < 0 || __result == null) return;
        Actor actor = World.world.units.get(__4);
        if (!PersonIdentityService.IsApplicable(actor) || !actor.isKing()) return;
        string title = PersonIdentityService.ReadRulerTitle(actor.kingdom);
        if (!string.IsNullOrEmpty(title)) __result.name_text.text = Toolbox.coloredString(title, __2);
    }

    private static void AfterActorTooltip(Tooltip __1, TooltipData __2)
    {
        Actor actor = __2.actor;
        if (!PersonIdentityService.IsApplicable(actor)) return;
        string title = actor.isKing() ? PersonIdentityService.ReadRulerTitle(actor.kingdom) :
            actor.isCityLeader() ? PersonIdentityService.ReadGovernorTitle(actor.city) : string.Empty;
        if (string.IsNullOrEmpty(title)) return;
        string color = actor.kingdom.getColor().color_text;
        __1.setTitle(actor.name, string.Empty, color);
        __1.name.text += "\n<size=7>" + Toolbox.coloredText(title, Toolbox.makeDarkerColor(color, 0.8f), false) + "</size>";
    }

    private static void BeforeTooltipLine(Tooltip __instance, ref string __0)
    {
        if (__0 == "village_statistics_leader" && __instance.data.city != null)
            __0 = PersonIdentityService.GovernorTitleKey(__instance.data.city);
    }

    private static void AfterInfo(UnitWindow __instance) => PersonIdentityPanel.Bind(__instance);

    private static void AfterRows(UnitWindow __instance) => PersonIdentityPanel.BuildRows(__instance);

    internal static KeyValueField AddRow(UnitWindow pWindow, string pKey) =>
        ShowStat.Invoke(pWindow,
            new object[] { pKey, string.Empty, MetaType.None, -1L, null, null, null }) as KeyValueField;
}
