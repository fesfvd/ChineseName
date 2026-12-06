using System;
using Chinese_Name.debug;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>
/// 君主个人事件入账：著书、创制、改俗、战盟、宗族升格、宗教仪轨。
/// 只在事件完成时挂一条；不碰 update，不扫全表。
/// </summary>
public class PersonalChroniclePatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(PersonalChroniclePatch));
        harmony.Patch(AccessTools.Method(typeof(Plot), "finishPlot",
                new[] { typeof(PlotState), typeof(Actor) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_finish_plot)));
        harmony.Patch(AccessTools.Method(typeof(BookManager), "generateNewBook",
                new[] { typeof(Actor) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_generate_book)));
        harmony.Patch(AccessTools.Method(typeof(BehChangeKingdomLanguage), "execute",
                new[] { typeof(Actor) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_change_language)));
        harmony.Patch(AccessTools.Method(typeof(BehChangeKingdomCulture), "execute",
                new[] { typeof(Actor) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_change_culture)));
        harmony.Patch(AccessTools.Method(typeof(BehChangeKingdomReligion), "execute",
                new[] { typeof(Actor) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_change_religion)));
        _initialized = true;
        Debug.Log("[CN_Chronicle] 君主个人事件已挂接：Plot / Book / KingdomCulture");
    }

    private static void after_finish_plot(Plot __instance, PlotState pState)
    {
        if (pState != PlotState.Finished || __instance == null) return;
        try
        {
            Actor author = __instance.getAuthor();
            if (!IsKing(author)) return;
            string id = __instance.getAsset() == null ? string.Empty : __instance.getAsset().id;
            // 标签与成文句同表（PlotCatalog）：不会出现「有标签、无文本」被静默丢弃。
            PlotEntry entry = PlotCatalog.Find(id);
            if (entry == null) return;
            if (entry.Tag == ReignTag.AllianceDestroy
                && ChronicleSourcePatch.HasAllianceBreakForActor(author, Date.getCurrentYear())) return;
            string text = entry.Build(TargetName(__instance));
            if (text.Length == 0) return;
            Record(author, ReignEvent.PLOT, text, entry.Tag);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 个人 plot 入账失败：" + e.Message);
        }
    }

    private static void after_generate_book(Actor pActor, Book __result)
    {
        if (__result == null || !IsKing(pActor)) return;
        try
        {
            string title = __result.data == null || string.IsNullOrEmpty(__result.data.name)
                ? "书" : __result.data.name;
            Record(pActor, ReignEvent.BOOK, "王作《" + title + "》。", ReignTag.Book);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 著书入账失败：" + e.Message);
        }
    }

    private static void after_change_language(Actor pActor)
    {
        RecordKing(pActor, ReignEvent.PLOT, "王改国音。", ReignTag.ChangeLanguage);
    }

    private static void after_change_culture(Actor pActor)
    {
        RecordKing(pActor, ReignEvent.PLOT, "王改国俗。", ReignTag.ChangeCulture);
    }

    private static void after_change_religion(Actor pActor)
    {
        RecordKing(pActor, ReignEvent.PLOT, "王改国教。", ReignTag.ChangeReligion);
    }

    private static void RecordKing(Actor pActor, string pKind, string pText, int pTag)
    {
        if (!IsKing(pActor)) return;
        try { Record(pActor, pKind, pText, pTag); }
        catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 个人行为入账失败：" + e.Message); }
    }

    private static bool IsKing(Actor pActor)
    {
        return pActor != null && pActor.data != null && pActor.isKing()
            && pActor.kingdom != null && pActor.kingdom.data != null && !pActor.kingdom.wild;
    }

    private static void Record(Actor pActor, string pKind, string pText, int pTag)
    {
        if (!LineageLedger.WorldReady) return;
        ChronicleEvents.RegisterForActor(pActor.kingdom, pActor, Date.getCurrentYear(),
            pKind, pText, pTag);
    }

    private static string TargetName(Plot pPlot)
    {
        if (pPlot.target_city != null) return pPlot.target_city.name ?? string.Empty;
        if (pPlot.target_kingdom != null) return pPlot.target_kingdom.name ?? string.Empty;
        if (pPlot.target_actor != null) return pPlot.target_actor.getName() ?? string.Empty;
        return string.Empty;
    }
}
