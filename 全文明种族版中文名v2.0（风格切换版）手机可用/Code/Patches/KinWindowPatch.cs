using System;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 原版人物面板有一页「家谱」（父母、祖辈、子女、同胞的头像池）。U51 起这一页由我们接管：
/// 页一显示就打开自己画的族谱同款窗，不再在角上另挂一枚「展开家谱」按钮。
///
/// 挂 showContent 的后置：它是那一页每次显示的入口，此时 RectTransform 已经就位。
/// 关掉窗后同一个人不再自动弹（KinWindow._dismissedId 记着），换人再看才重开。
/// </summary>
public class KinWindowPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(KinWindowPatch));

        harmony.Patch(AccessTools.Method(typeof(UnitGenealogyElement), "showContent"),
            postfix: new HarmonyMethod(GetType(), nameof(after_show_content)));

        Debug.Log("[CN_Lineage] 人物家谱已接管：UnitGenealogyElement.showContent");
    }

    private static void after_show_content(UnitGenealogyElement __instance)
    {
        try { Chinese_Name.ui.KinWindow.TakeOver(__instance.transform); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 家谱接管失败：" + e); }
    }
}