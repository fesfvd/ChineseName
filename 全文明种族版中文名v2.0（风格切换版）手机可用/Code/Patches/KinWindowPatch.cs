using System;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 原版人物面板本来就有一页家谱（父母、祖辈、子女、同胞的头像池）。我们只在这一页右上角
/// 加一枚「家谱」键，点开画成树的那扇小窗。不另造入口，也不改原版排版。
///
/// 挂 showContent 的后置：它是那一页每次显示都会跑的入口，此时 RectTransform 已经就位。
/// </summary>
public class KinWindowPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(KinWindowPatch));

        harmony.Patch(AccessTools.Method(typeof(UnitGenealogyElement), "showContent"),
            postfix: new HarmonyMethod(GetType(), nameof(after_show_content)));

        Debug.Log("[CN_Lineage] 人物家谱入口已挂接：UnitGenealogyElement.showContent");
    }

    private static void after_show_content(UnitGenealogyElement __instance)
    {
        try { Chinese_Name.ui.KinWindow.AttachButton(__instance.transform); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 家谱入口挂接失败：" + e); }
    }
}