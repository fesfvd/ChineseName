using System;
using HarmonyLib;
using Chinese_Name.ui;
using Chinese_Name.ui.kit;

namespace Chinese_Name;

public sealed class RelationshipSelectionPatch : IPatch
{
    private const string RowKey = "cn_patriarchal_relationship";
    private static readonly System.Reflection.MethodInfo ShowStat = AccessTools.Method(typeof(StatsWindow), "showStatRow",
        new[] { typeof(string), typeof(object), typeof(MetaType), typeof(long), typeof(string), typeof(string),
            typeof(TooltipDataGetter) });

    public void Initialize()
    {
        var harmony = new Harmony(nameof(RelationshipSelectionPatch));
        if (ShowStat == null)
        {
            ModClass.LogWarning("Relationship selection: StatsWindow.showStatRow unavailable");
            return;
        }
        Patch(typeof(UnitWindow), nameof(AddUnitRow));
        Patch(typeof(ClanWindow), nameof(AddClanRow));

        void Patch(Type pWindow, string pPostfix)
        {
            var target = AccessTools.Method(pWindow, "showStatsRows");
            if (target == null)
            {
                ModClass.LogWarning("Relationship selection: showStatsRows unavailable for " + pWindow.Name);
                return;
            }
            if (Harmony.GetPatchInfo(target)?.Owners.Contains(harmony.Id) == true) return;
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(RelationshipSelectionPatch), pPostfix));
        }
    }

    private static void AddUnitRow(UnitWindow __instance)
    {
        Actor unit = SelectedUnit.unit;
        if (!WorldRelationshipSelection.Ready || unit?.data == null) return;
        KeyValueField row = AddRow(__instance, WorldRelationshipSelection.ActionText(unit.data.id));
        if (row == null) return;
        UiStatAction.Bind(row, () =>
        {
            Actor current = SelectedUnit.unit;
            if (current?.data == null || !current.isAlive()) return;
            long id = current.data.id;
            WorldRelationshipSelection.Pick(__instance.transform, id);
            row.value.text = WorldRelationshipSelection.ActionText(id);
        });
    }

    private static void AddClanRow(ClanWindow __instance)
    {
        if (!WorldRelationshipSelection.Ready || SelectedMetas.selected_clan == null) return;
        KeyValueField row = AddRow(__instance, UiKit.Localize("cn_relationship_pick_member", "选族人"));
        if (row != null)
            UiStatAction.Bind(row, () =>
                WorldRelationshipSelection.OpenClanPicker(__instance.transform, SelectedMetas.selected_clan));
    }

    private static KeyValueField AddRow(StatsWindow pWindow, string pAction)
    {
        KeyValueField row = ShowStat.Invoke(pWindow,
            new object[] { RowKey, pAction, MetaType.None, -1L, "iconFamily", null, null }) as KeyValueField;
        if (row != null) row.transform.SetAsFirstSibling();
        return row;
    }
}
