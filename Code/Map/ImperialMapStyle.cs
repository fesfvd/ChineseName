using Chinese_Name.debug;
using Chinese_Name.ui;
using Chinese_Name.ui.kit;
using UnityEngine;

namespace Chinese_Name.map;

internal enum ImperialMapStyle
{
    Ordinary,
    Empire,
    LostMandate
}

internal static class ImperialMapStyles
{
    internal static ImperialMapStyle Read(Kingdom kingdom)
    {
        if (kingdom?.data == null || !ImperialEdictBanner.VisualsEnabled ||
            !WorldBriefingReport.TryGetEmpireVisualState(kingdom.getID(), out bool empire, out bool lost, out _) ||
            !empire) return ImperialMapStyle.Ordinary;
        return lost ? ImperialMapStyle.LostMandate : ImperialMapStyle.Empire;
    }

    internal static Color32 Outline(ImperialMapStyle style, Color32 original)
    {
        if (style == ImperialMapStyle.Ordinary) return original;
        Color32 color = style == ImperialMapStyle.LostMandate ? UiPalette.ImperialBorderBronze : UiPalette.ImperialBorderGold;
        color.a = original.a;
        return color;
    }
}
