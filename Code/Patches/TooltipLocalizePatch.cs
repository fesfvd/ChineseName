using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 根治模组动态文案触发的 missing text error（P1，save15 审查登记 2026-11-18；
/// 2026-11-21 重建：旧版 patch 错了回调，从未生效）。
///
/// 根因链（反编译逐一核对）：
/// · 模组所有动态中文 tooltip 都走原版 tooltip 类型 "tip"（TooltipLibrary :315 绑回调
///   showTip），包括 UiRowTip（行提示）与 ClanLineageCanvas（宗谱节点悬停）；
/// · TooltipLibrary.showTip（:1378）对 tip_name 先 stringExists 再取词（缺键不打日志），
///   但对 tip_description **无条件 getText(原文)**，且是 raw 直查——不经过
///   StringExtension.Localize() 的 Underscore() 预处理（StringExtension :188）；
/// · LocalizedTextManager.getText（:203）缺键时 Debug.LogError 一次并写 missing_locale 文件；
///   显示不受影响（缺键原样返回 key），症状只是日志噪音与 error 转储膨胀。
/// 旧补丁 patch 的是 showNormal——那是另一类 tooltip（.Localize() 路径，先 Underscore），
/// 模组没有任何入口走它，所以注册从未被命中，missing text 照旧。
///
/// 修法：漏斗收口到 getText 本身。prefix 只处理「含 CJK 且字典缺键」的 key，
/// 经私有字典直写 key→key（raw 进 raw 出，绕开 LocalizedTextManager.add 的强制
/// Underscore——add 后的键与 showTip 的 raw 查询永远对不上）。一处覆盖 showTip /
/// showNormal / UiKit.Localize / LocalizedText 组件全部取词路径。
/// 显示逐字不变：命中的 value 就是 key 原文，与原版「缺键返回 key」逐字一致；
/// ASCII key（原版本地化键全是 ASCII 蛇形）走 ContainsKey 早退或 HasCjk 否决，热路径无感。
/// </summary>
public class TooltipLocalizePatch : IPatch
{
    private static FieldInfo _dictField;
    private static object _cachedInstance;
    private static Dictionary<string, string> _cachedDict;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(TooltipLocalizePatch));
        var get_text = AccessTools.Method(typeof(LocalizedTextManager), "getText");
        if (get_text == null)
        {
            Debug.LogWarning("[CN_Lineage] TooltipLocalizePatch：找不到 LocalizedTextManager.getText，补丁跳过。");
            return;
        }
        if (Harmony.GetPatchInfo(get_text)?.Owners.Contains(harmony.Id) != true)
            harmony.Patch(get_text, prefix: new HarmonyMethod(GetType(), nameof(before_getText)));
    }

    private static void before_getText(string pKey)
    {
        if (string.IsNullOrEmpty(pKey)) return;
        Dictionary<string, string> dict = GetDict();
        if (dict == null || dict.ContainsKey(pKey)) return;
        if (!HasCjk(pKey)) return;
        dict[pKey] = pKey;
    }

    /// <summary>
    /// 取 _localized_text 字典（private，instance 字段）。instance 在 setLanguage 时可能整体换新，
    /// 按引用变化重取一次；UI 单线程调用，无并发问题。
    /// </summary>
    private static Dictionary<string, string> GetDict()
    {
        LocalizedTextManager inst = LocalizedTextManager.instance;
        if (inst == null) return null;
        if (!ReferenceEquals(inst, _cachedInstance) || _cachedDict == null)
        {
            if (_dictField == null) _dictField = AccessTools.Field(typeof(LocalizedTextManager), "_localized_text");
            _cachedDict = _dictField.GetValue(inst) as Dictionary<string, string>;
            _cachedInstance = inst;
        }
        return _cachedDict;
    }

    private static bool HasCjk(string pText)
    {
        for (int i = 0; i < pText.Length; i++)
        {
            char c = pText[i];
            if (c >= '\u4e00' && c <= '\u9fff') return true;   // CJK 统一汉字
            if (c >= '\u3400' && c <= '\u4dbf') return true;   // CJK 扩展 A
        }
        return false;
    }
}
