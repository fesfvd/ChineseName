using System;
using Chinese_Name.debug;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

public sealed class BookReadingPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        Type type = typeof(BookReadingPatch);
        var harmony = new Harmony(nameof(BookReadingPatch));
        harmony.Patch(AccessTools.Method(typeof(BehFinishReading), nameof(BehFinishReading.execute)),
            prefix: new HarmonyMethod(type, nameof(BeforeReading)),
            postfix: new HarmonyMethod(type, nameof(AfterReading)));
        if (BookOpportunityPatch.ReadingPercent != 100)
        {
            harmony.Patch(AccessTools.Method(typeof(BehFinishReading), "checkBookAttributes"),
                prefix: new HarmonyMethod(type, nameof(ApplyAttributes)));
            harmony.Patch(AccessTools.Method(typeof(BehFinishReading), "checkBookValueBonuses"),
                prefix: new HarmonyMethod(type, nameof(ApplyValueBonuses)));
        }
        _initialized = true;
    }

    private static void BeforeReading(Actor pActor, out ReadingState __state)
    {
        Book book = pActor.beh_book_target;
        __state = new ReadingState { book = book, reads = book?.data?.times_read ?? -1 };
#if !CN_SHARE
        if (book != null && Chinese_Name.diagnostics.RuntimeAuditBridge.ObserveEstates)
            __state.before = BookAudit29.Attributes(pActor);
#endif
    }

    private static void AfterReading(Actor pActor, ReadingState __state)
    {
        if (__state.book?.data == null || __state.book.data.times_read <= __state.reads) return;
        try
        {
            bool first = LineageLedger.RecordBookRead29(__state.book, pActor.getID(), __state.reads);
#if !CN_SHARE
            BookAudit29.Read(pActor, __state.book, first, __state.before);
#endif
        }
        catch (Exception error) { Debug.LogWarning("[CN_Lineage] 阅读采集失败：" + error); }
    }

    private struct ReadingState
    {
        internal Book book;
        internal int reads;
#if !CN_SHARE
        internal object before;
#endif
    }

    private static bool ApplyAttributes(Actor pActor, Book pBook)
    {
        foreach (BaseStatsContainer stat in pBook.getBaseStats().getList())
            if (stat.asset.actor_data_attribute)
                pActor.data[stat.id] += ScaleAttribute(stat.value);
        return false;
    }

    private static bool ApplyValueBonuses(Actor pActor, Book pBook)
    {
        int happiness = pBook.getHappiness();
        int experience = pBook.getExperience();
        if (pActor.hasCulture())
        {
            if (pActor.culture.hasTrait("reading_lovers") && happiness < 0) happiness *= -1;
            if (pActor.culture.hasTrait("attentive_readers"))
                experience *= (int)(experience * CultureTraitLibrary.getValueFloat("attentive_readers"));
        }
        pActor.changeHappiness("just_read_book", ScaleInteger(happiness));
        pActor.addExperience(ScaleInteger(experience));
        pActor.addMana(ScaleInteger(pBook.getMana()));
        return false;
    }

    private static float ScaleAttribute(float value) => value <= 0 ? value : value * BookOpportunityPatch.ReadingPercent / 100f;

    private static int ScaleInteger(int value)
    {
        if (value <= 0) return value;
        long hundredths = (long)value * BookOpportunityPatch.ReadingPercent;
        int whole = (int)(hundredths / 100);
        int remainder = (int)(hundredths % 100);
        return remainder != 0 && UnityEngine.Random.Range(0, 100) < remainder ? whole + 1 : whole;
    }
}
