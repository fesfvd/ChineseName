using System;
using Chinese_Name.ui.kit;
using HarmonyLib;
using UnityEngine.UI;
namespace Chinese_Name;
/// <summary>原生返回与本地化的公共接缝。前置 Esc 优先级仍由 HotkeyLibrary.escapeAction 决定。</summary>
public class UiInfrastructurePatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(UiInfrastructurePatch));
        var back = AccessTools.Method(typeof(HotkeyLibrary), "navigateWindowBack", new Type[] { typeof(HotkeyAsset) });
        var localize = AccessTools.Method(typeof(LocalizedText), "updateText", new Type[] { typeof(bool) });
        if (Harmony.GetPatchInfo(back)?.Owners.Contains(harmony.Id) != true)
            harmony.Patch(back, prefix: new HarmonyMethod(GetType(), nameof(before_back)));
        if (Harmony.GetPatchInfo(localize)?.Owners.Contains(harmony.Id) != true)
            harmony.Patch(localize, postfix: new HarmonyMethod(GetType(), nameof(after_localize)));
    }
    private static bool before_back(ref bool __result)
    {
        if (!UiWindow.TryCloseTopmost()) return true;
        __result = true;
        return false;
    }
    private static void after_localize(LocalizedText __instance)
    {
        UiFontBinding binding = __instance.GetComponent<UiFontBinding>();
        if (binding != null) binding.Apply();
    }
}
