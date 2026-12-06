using System;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 国家终结的唯一源头钩子：KingdomManager.removeObject 正式移除时冻结终局快照。
///
/// 无王、无城、播报缺失都可能只是暂时状态，不得据此推定亡国（D103/d）；
/// 换图清理由账本 WorldReady 门挡住，野国与非文明实体不建档。
/// prefix 取的是移除前的完整 Kingdom 与 KingdomData——makeSurvivorsToNomads、
/// 外交清理、base.removeObject 都还没发生，末王、城数、人口仍是终局值。
/// </summary>
public class KingdomEndPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(KingdomEndPatch));

        MethodInfo target = AccessTools.Method(typeof(KingdomManager), "removeObject",
            new[] { typeof(Kingdom) });
        if (target == null)
        {
            Debug.LogWarning("[CN_Lineage] 找不到 KingdomManager.removeObject，国家终结钩子未生效");
            return;
        }

        harmony.Patch(target,
            prefix: new HarmonyMethod(typeof(KingdomEndPatch), nameof(before_remove_object)),
            postfix: new HarmonyMethod(typeof(KingdomEndPatch), nameof(after_remove_object)));
        Debug.Log("[CN_Lineage] 国家终结钩子已挂接：KingdomManager.removeObject");
    }

    private static void before_remove_object(Kingdom pKingdom)
    {
        try
        {
            if (pKingdom == null || pKingdom.data == null) return;
            if (!LineageLedger.WorldReady) return;
            if (pKingdom.wild) return;
            if (!pKingdom.isCiv()) return;

            long king_id = -1L;
            string king_name = string.Empty;
            if (pKingdom.hasKing() && pKingdom.king != null && pKingdom.king.data != null)
            {
                king_id = pKingdom.king.data.id;
                king_name = pKingdom.king.data.name ?? string.Empty;
            }

            int cities = 0;
            int population = 0;
            bool stats_known = false;
            try
            {
                cities = pKingdom.countCities();
                population = pKingdom.getPopulationPeople();
                stats_known = true;
            }
            catch
            {
                // 终局读不到就标失载，不拿 0 冒充事实（与 D100 死亡冻结同立场）。
            }

            long kingdomId = pKingdom.getID();
            long winnerId = -1L;
            string winnerName = string.Empty;
            if (stats_known && cities == 0 && RestorationUnionSystem.TryReadPendingUnionEnd(
                kingdomId, out long unionWinnerId, out long lastKingId, out string lastKingName))
            {
                winnerId = unionWinnerId;
                winnerName = World.world.kingdoms.get(winnerId)?.name ?? string.Empty;
                king_id = lastKingId;
                king_name = lastKingName;
                try { RestorationUnionSystem.BeforeKingdomRemoved(pKingdom); }
                catch (Exception e) { Debug.LogWarning("[CN_Restoration] 并统末君去位异常：" + e.Message); }
            }
            LineageLedger.RecordCountryEnded(kingdomId, pKingdom.name,
                Date.getCurrentYear(), king_id, king_name, cities, population, stats_known,
                winnerId >= 0L ? "同旗归并" : "国祚告终", winnerId, winnerName);
            ImperialSystem.RecordEmpireEnded(pKingdom);
            RestorationSystem.CaptureBanner(pKingdom);
            PatriarchalSystem.ForgetHeirPreview(pKingdom.getID());
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 国家终结入账失败：" + e.Message);
        }
    }

    private static void after_remove_object(Kingdom pKingdom, bool __runOriginal)
    {
        if (!__runOriginal) return;
        try { RestorationUnionSystem.AfterKingdomRemoved(pKingdom); }
        catch (Exception e) { Debug.LogWarning("[CN_Restoration] 并统终局确认异常：" + e.Message); }
    }
}
