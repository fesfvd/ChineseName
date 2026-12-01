using System;
using Chinese_Name.debug;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>只观察原版成功造书；加载与重载重复 Initialize 不叠加钩子。</summary>
public sealed class BookEthosPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        new Harmony(nameof(BookEthosPatch)).Patch(
            AccessTools.Method(typeof(BookManager), nameof(BookManager.generateNewBook), new[] { typeof(Actor) }),
            postfix: new HarmonyMethod(GetType(), nameof(on_book_generated)));
        _initialized = true;
    }

    private static void on_book_generated(Book __result)
    {
        if (__result == null || __result.data == null || __result.data.author_clan_id < 0L) return;
        try { LineageLedger.RecordClanBook(__result); }
        catch (Exception error) { UnityEngine.Debug.LogWarning("[CN_Lineage] 著书家风采集失败：" + error); }
    }
}
