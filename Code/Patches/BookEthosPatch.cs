using System;
using Chinese_Name.debug;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>从实际入库和焚毁采集书目。</summary>
public sealed class BookEthosPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        var harmony = new Harmony(nameof(BookEthosPatch));
        harmony.Patch(
            AccessTools.Method(typeof(BookManager), nameof(BookManager.generateNewBook), new[] { typeof(Actor) }),
#if !LEDGER_SIM
            prefix: new HarmonyMethod(GetType(), nameof(find_book_slot)),
#endif
            postfix: new HarmonyMethod(GetType(), nameof(on_book_generated)));
#if !LEDGER_SIM
        harmony.Patch(AccessTools.Method(typeof(BookManager), nameof(BookManager.burnBook)),
            prefix: new HarmonyMethod(GetType(), nameof(on_book_burn)));
#if !CN_SHARE
        BookAudit29.Install(harmony);
#endif
#endif
        _initialized = true;
    }

#if !LEDGER_SIM
    private static void find_book_slot(Actor pActor, out long __state)
    {
        __state = pActor?.city?.getBuildingWithBookSlot()?.data?.id ?? -1L;
    }
#endif

    private static void on_book_generated(Book __result, Actor pActor, long __state = -1)
    {
        try
        {
            if (__result?.data == null)
            {
#if !LEDGER_SIM
#if !CN_SHARE
                BookAudit29.Generation(pActor, __state, null);
#endif
#endif
                return;
            }
            LineageLedger.RecordBook29(__result, pActor?.data?.generation ?? -1, __result.data.author_city_id, __state);
#if !LEDGER_SIM
#if !CN_SHARE
            BookAudit29.Generation(pActor, __state, __result);
#endif
#endif
        }
        catch (Exception error) { UnityEngine.Debug.LogWarning("[CN_Lineage] 著书家风采集失败：" + error); }
    }

    private static void on_book_burn(Book pBook)
    {
        try
        {
            LineageLedger.RecordBookLoss29(pBook);
#if !LEDGER_SIM
#if !CN_SHARE
            BookAudit29.Loss(pBook);
#endif
#endif
        }
        catch (Exception error) { UnityEngine.Debug.LogWarning("[CN_Lineage] 书籍毁失采集失败：" + error); }
    }
}
