using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 窗口动画滞留修补（2026-11-20 用户实测：时间还在走，但任何按钮都点不开、地图也拖不动）。
///
/// 现象与根因（原版两步组合，与我们的窗口无关，但会把整局钉死到只能强退）：
/// <list type="number">
/// <item>ScrollWindow.moveTween 的 OnComplete 是「先 pCompleteCallback.Invoke()，再
/// _animations_list.Remove(...)」（ScrollWindow.cs:674-678）。</item>
/// <item>show-finished 回调链里有 WindowLibrary.post_init 注册的 checkElements()；
/// 世界刚清过 / 刚读档时 WindowHistory.list 是空的，popHistory 里 List.Pop
/// 直接抛 IndexOutOfRange（Player.log 里那条 DOTWEEN ► An error inside a tween callback）。</item>
/// <item>异常被 DOTween 安全模式吞掉，Remove 永不执行：列表里留下一个已结束的补间，
/// 于是 isAnimationActive() 永远为真。</item>
/// <item>isAnimationActive() 为真同时挡住两件事：ScrollWindow.clickShow 在 :396 直接 return
/// （所有按钮都「点了没反应」），MapBox.cs:172/179 与 MoveCamera.cs:647、PlayerControl.cs:306
/// 判定为「窗口动画中」（地图拖不动）。时间不受影响，所以看起来像「卡住了」。</item>
/// </list>
///
/// 两层修，都不用重启：
/// ① popHistory 前缀——历史为空时当作无事可做（原版此时本来也没有可弹的窗口），
///    异常不再发生，Remove 就能正常执行；
/// ② isAnimationActive 后置——把列表里已经结束/被 Kill 的补间清掉并重算返回值。
///    地图拖动每帧都会问一次 isAnimationActive，所以滞留当场自愈；
///    别的模组、旧会话抛异常留下的残留也一并清掉。
/// </summary>
public class WindowTweenGuardPatch : IPatch
{
    private static readonly FieldInfo HistoryList = AccessTools.Field(typeof(WindowHistory), "list");
    private static readonly FieldInfo AnimationsList = AccessTools.Field(typeof(ScrollWindow), "_animations_list");

    /// <summary>DG.Tweening.Tween.IsActive 的按类型缓存；不引 DOTween 程序集，避免多一个引用。</summary>
    private static readonly Dictionary<Type, MethodInfo> IsActiveCache = new Dictionary<Type, MethodInfo>();

    public void Initialize()
    {
        new Harmony(nameof(WindowTweenGuardPatch) + ".pop").Patch(
            AccessTools.Method(typeof(WindowHistory), "popHistory"),
            prefix: new HarmonyMethod(GetType(), nameof(BeforePopHistory)));
        new Harmony(nameof(WindowTweenGuardPatch) + ".tween").Patch(
            AccessTools.Method(typeof(ScrollWindow), "isAnimationActive"),
            postfix: new HarmonyMethod(GetType(), nameof(AfterIsAnimationActive)));
    }

    /// <summary>历史为空时跳过原版 —— 否则 List.Pop 抛 IndexOutOfRange，补间滞留。</summary>
    private static bool BeforePopHistory()
    {
        IList history = HistoryList == null ? null : HistoryList.GetValue(null) as IList;
        return history != null && history.Count > 0;
    }

    /// <summary>清掉已结束的补间后重算「是否还在动画中」，让滞留状态自愈。</summary>
    private static void AfterIsAnimationActive(ref bool __result)
    {
        if (!__result) return;
        IList animations = AnimationsList == null ? null : AnimationsList.GetValue(null) as IList;
        if (animations == null) return;

        int dropped = 0;
        for (int i = animations.Count - 1; i >= 0; i--)
        {
            object tween = animations[i];
            if (tween != null && IsAlive(tween)) continue;
            animations.RemoveAt(i);
            dropped++;
        }
        if (dropped <= 0) return;

        __result = animations.Count > 0;
        Debug.Log("[CN_Lineage] 窗口动画滞留自愈：清掉 " + dropped +
            " 个已结束的补间（原版回调抛异常的残留），按钮与地图拖动恢复。");
    }

    private static bool IsAlive(object pTween)
    {
        MethodInfo method;
        Type type = pTween.GetType();
        if (!IsActiveCache.TryGetValue(type, out method))
        {
            method = type.GetMethod("IsActive", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
            IsActiveCache[type] = method;
        }
        // 取不到方法时当作仍活着，宁可不清理也不误删正在跑的动画。
        if (method == null) return true;
        try
        {
            return (bool)method.Invoke(pTween, null);
        }
        catch (Exception)
        {
            return true;
        }
    }
}
