using System;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name;

/// <summary>
/// 原版世界播报的接管补丁：一条进账本，一条换文案。
///
/// 两处都包 try/catch：播报是随时会触发的热路径，一处异常不能把整局的事件栏拖垮。
/// 出错就退回原版白话；记账失败也只丢这一条，既有数据层不受影响。
/// </summary>
public class WorldLogPatch : IPatch
{
    private sealed class RebellionFounding
    {
        internal string city, formerRealm, era, initiator;
        internal long initiatorId;
        internal bool used;
    }

    [ThreadStatic] private static RebellionFounding _rebellion;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(WorldLogPatch));

        harmony.Patch(
            AccessTools.Method(typeof(WorldLogMessageExtensions), "add", new Type[] { typeof(WorldLogMessage) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_add)),
            postfix: new HarmonyMethod(GetType(), nameof(after_add)));

        harmony.Patch(AccessTools.Method(typeof(City), "makeOwnKingdom"),
            prefix: new HarmonyMethod(GetType(), nameof(before_founding))
                { priority = Priority.First, before = new[] { nameof(RestorationPatch) } },
            finalizer: new HarmonyMethod(GetType(), nameof(after_founding)));

        harmony.Patch(
            AccessTools.Method(typeof(WorldLogMessageExtensions), "getFormatedText",
                new Type[] { typeof(WorldLogMessage), typeof(Text) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_format)));

        Debug.Log("[CN_Chronicle] 播报接管已挂接：add / getFormatedText");
    }

    private static void before_founding(City __instance, Actor pActor, bool pRebellion, out RebellionFounding __state)
    {
        __state = _rebellion;
        _rebellion = null;
        if (!pRebellion || __instance?.kingdom == null || pActor?.data == null) return;
        try
        {
            Kingdom formerKingdom = __instance.kingdom;
            _rebellion = new RebellionFounding
            {
                city = __instance.name, formerRealm = formerKingdom.name,
                era = ChronicleFeed.RebellionEra(formerKingdom, Date.getCurrentYear()),
                initiator = pActor.getName(), initiatorId = pActor.getID()
            };
        }
        catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 起事现场采集失败：" + e); }
    }

    private static Exception after_founding(RebellionFounding __state, Exception __exception)
    {
        _rebellion = __state;
        return __exception;
    }

    private static bool before_add(WorldLogMessage __0)
    {
        if ((__0?.asset_id == "kingdom_new" || __0?.asset_id == "king_new") &&
            CivilUprisingSystem.IsMilitarySide(__0.kingdom)) return false;
        if (_rebellion == null || _rebellion.used || __0?.asset_id != "kingdom_new") return true;
        try
        {
            Kingdom kingdom = __0.kingdom;
            Actor founder = kingdom?.king;
            if (founder?.data == null) return true;
            long founderId = founder.getID();
            ChronicleFeed.AttachRebellionFounding(__0, _rebellion.city, _rebellion.formerRealm,
                _rebellion.era, _rebellion.initiator, founder.getName(), _rebellion.initiatorId == founderId,
                RestorationSystem.IsUprisingLeader(kingdom, founder));
            _rebellion.used = true;
        }
        catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 叛乱建国播报取证失败：" + e); }
        return true;
    }

    /// <summary>播报落库之后补记一笔——此时 HistoryHud 已排好版，账本晚一步也无妨。</summary>
    private static void after_add(WorldLogMessage __0, bool __runOriginal)
    {
        if (!__runOriginal) return;
        try
        {
            // 死亡播报：原版 king_dead 不带 unit（king_killed 带的还是凶手），这里在死亡作用域内
            // 补上死者 id 与国 id，供本纪归因与读档后重新排版使用。
            // 只对当前作用域这一条消息赋值，绝不按姓名/位置做模糊匹配。
            if (ChronicleDeath.Active && __0 != null)
            {
                __0.unit_id = ChronicleDeath.ActorId;
                if (ChronicleDeath.KingdomId >= 0L) __0.kingdom_id = ChronicleDeath.KingdomId;
            }

            ChronicleFeed.Observe(__0);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 采集播报失败：" + e);
        }
    }

    /// <summary>接管显示：命中文言就替掉原版文本并跳过原方法，否则原样放行。</summary>
    private static bool before_format(WorldLogMessage __0, Text __1, ref string __result)
    {
        try
        {
            string text;
            if (ChronicleFeed.Render(__0, out text))
            {
                __result = text;
                // 原方法末尾还有一步 pTextField.color = asset.color；跳过原方法后要自己补上，
                // 否则战报的赤、盟书的青会一并变成默认白。颜色不是文案，照旧取资产。
                WorldLogAsset asset = __0.getAsset();
                if (asset != null) __1.color = asset.color;
                return false;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 文言播报失败：" + e);
        }
        return true;
    }
}
