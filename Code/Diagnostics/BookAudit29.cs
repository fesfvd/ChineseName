#if !CN_SHARE
using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.diagnostics;
using HarmonyLib;

namespace Chinese_Name;

internal static class BookAudit29
{
    private const string BookPlot = "new_book";
    private const string Unknown = "unknown";
    private sealed class CandidateCounts
    {
        internal readonly HashSet<long> Observed = new(), Eligible = new(), Vanilla = new(), Trial = new(),
            VanillaBlocked = new(), TrialBlocked = new();

        internal void Note(long actor, bool vanilla, bool trial, bool hasSlot, bool eligible)
        {
            Observed.Add(actor);
            if (eligible) Eligible.Add(actor);
            if (vanilla) (hasSlot ? Vanilla : VanillaBlocked).Add(actor);
            if (trial) (hasSlot ? Trial : TrialBlocked).Add(actor);
        }

        internal void Clear()
        {
            Observed.Clear(); Eligible.Clear(); Vanilla.Clear(); Trial.Clear();
            VanillaBlocked.Clear(); TrialBlocked.Clear();
        }
    }

    private static readonly Dictionary<long, string> Plans = new();
    private static readonly Dictionary<long, string> Books = new();
    private static readonly CandidateCounts Candidates = new();
    private static int _generation = -1;
    private static int _year = -1;

    [ThreadStatic] private static (string source, long actor) _origin;
    [ThreadStatic] private static (long id, long actor) _completion;

    internal static void Install(Harmony harmony)
    {
        HarmonyMethod Callback(string name) => new HarmonyMethod(typeof(BookAudit29), name);
        harmony.Patch(AccessTools.Method(typeof(BehTryNewPlot), nameof(BehTryNewPlot.execute)),
            prefix: new HarmonyMethod(typeof(BookAudit29), nameof(Natural)) { priority = Priority.First },
            finalizer: Callback(nameof(RestoreOrigin)));
        harmony.Patch(AccessTools.Method(typeof(PlotsEditor), "addAugmentation", new[] { typeof(PlotButton) }),
            prefix: Callback(nameof(Manual)), finalizer: Callback(nameof(RestoreOrigin)));
        harmony.Patch(AccessTools.Method(typeof(PlotAsset), nameof(PlotAsset.checkIsPossible)),
            postfix: Callback(nameof(Qualification)));
        harmony.Patch(AccessTools.Method(typeof(PlotManager), nameof(PlotManager.newPlot)),
            postfix: Callback(nameof(Started)));
        harmony.Patch(AccessTools.Method(typeof(Plot), nameof(Plot.updateProgressTarget)),
            prefix: Callback(nameof(Completing)), finalizer: Callback(nameof(RestoreCompletion)));
        harmony.Patch(AccessTools.Method(typeof(Plot), nameof(Plot.finishPlot)),
            postfix: Callback(nameof(EndPlan)));
    }

    private static bool Observe()
    {
        if (!RuntimeAuditBridge.ObserveEstates) return false;
        int generation = RuntimeAuditBridge.BookAuditGeneration;
        if (_generation != generation)
        {
            _generation = generation;
            _year = -1;
            Plans.Clear();
            Books.Clear();
            Candidates.Clear();
        }
        return true;
    }

    private static void Natural(Actor pActor, out (string, long) __state)
    {
        __state = _origin;
        _origin = ("natural", pActor?.data?.id ?? -1);
    }

    private static void Manual(PlotsEditor __instance, PlotButton pButton, out (string, long) __state)
    {
        __state = _origin;
        _origin = pButton?.getElementAsset()?.id == BookPlot ? ("manual", __instance.getCurrentActor()?.data?.id ?? -1) : (null, -1);
    }

    private static void RestoreOrigin((string, long) __state) => _origin = __state;

    private static void Completing(Plot __instance, Actor pActor, out (long, long) __state)
    {
        __state = _completion;
        _completion = RuntimeAuditBridge.ObserveEstates && __instance.data?.plot_type_id == BookPlot && pActor?.plot == __instance
            && __instance.data.progress_current >= __instance.getProgressMax()
            ? (__instance.data.id, pActor.data.id) : (-1, -1);
    }

    private static void RestoreCompletion((long, long) __state) => _completion = __state;

    private static void Qualification(PlotAsset __instance, Actor pActor, bool pWorldLawsCheck, bool __result)
    {
        if (__instance.id != BookPlot || !Observe() || pActor?.data == null || pActor.kingdom == null
            || pActor.hasPlot() || pActor.isFighting() || !pActor.hasCity() || !pActor.hasCulture() || !pActor.hasLanguage()) return;
        if ((pWorldLawsCheck && !__instance.isAllowedByWorldLaws()) || pActor.renown < __instance.min_renown_actor
            || pActor.kingdom.getRenown() < __instance.min_renown_kingdom || pActor.diplomacy < __instance.min_diplomacy
            || pActor.warfare < __instance.min_warfare || pActor.stewardship < __instance.min_stewardship) return;

        bool vanilla = pActor.hasClan() && pActor.level >= 10 && pActor.intelligence >= 3 && pActor.hasEnoughMoney(200);
        bool trial = pActor.level >= BookOpportunityPatch.TrialLevel && pActor.intelligence >= BookOpportunityPatch.TrialIntelligence
            && pActor.hasEnoughMoney(BookOpportunityPatch.TrialMoney);
        bool hasSlot = pActor.city.hasBookSlots();
        AdvanceYear();
        Candidates.Note(pActor.data.id, vanilla, trial, hasSlot, __result);
    }

    private static void Started(Actor pAuthor, PlotAsset pAsset, Plot __result)
    {
        if (pAsset.id != BookPlot || __result?.data == null || !Observe()) return;
        long actorId = pAuthor.data.id;
        long planId = __result.data.id;
        string source = _origin.actor == actorId ? _origin.source ?? Unknown : Unknown;
        if (!Plans.TryAdd(planId, source)) return;
        RuntimeAuditBridge.QueueEstate("book_plan_started", new { planId, actorId, source, authorTrial = BookOpportunityPatch.AuthorTrial });
    }

    private static void EndPlan(Plot __instance, PlotState pState)
    {
        if (__instance.data?.plot_type_id != BookPlot || !Observe() || !Plans.Remove(__instance.data.id, out string source)) return;
        RuntimeAuditBridge.QueueEstate("book_plan_ended", new { planId = __instance.data.id, source, state = pState.ToString() });
    }

    private static void AdvanceYear()
    {
        int year = Date.getCurrentYear();
        if (_year == year) return;
        if (_year >= 0 && Candidates.Observed.Count > 0)
            RuntimeAuditBridge.QueueEstate("book_candidates", new
            {
                sampleYear = _year, authorTrial = BookOpportunityPatch.AuthorTrial,
                observed = Candidates.Observed.Count, eligible = Candidates.Eligible.Count,
                vanillaEligible = Candidates.Vanilla.Count, vanillaNoSlot = Candidates.VanillaBlocked.Count,
                trialEligible = Candidates.Trial.Count, trialNoSlot = Candidates.TrialBlocked.Count
            });
        Candidates.Clear();
        _year = year;
    }

    internal static void ObserveYear()
    {
        if (!Observe()) return;
        AdvanceYear();
        int capacity = 0, occupied = 0, scholarClans = 0;
        foreach (City city in World.world.cities.list)
        {
            if (city?.data == null || city.isRekt()) continue;
            capacity += city.countBookSlots();
            occupied += city.countBooks();
        }
        foreach (Clan clan in World.world.clans.list)
            if (clan?.data != null && !clan.isRekt() && clan.hasTrait(TraitIds.ETHOS_SCHOLAR)) scholarClans++;
        RuntimeAuditBridge.QueueEstate("book_annual", new { capacity, occupied, scholarClans });
    }

    internal static void Generation(Actor actor, long buildingId, Book book)
    {
        if (!Observe() || actor?.data == null) return;
        long planId = _completion.actor == actor.data.id ? _completion.id : -1;
        string source = planId >= 0 && Plans.TryGetValue(planId, out string origin) ? origin : Unknown;
        if (book?.data != null && !Books.TryAdd(book.data.id, source)) return;
        RuntimeAuditBridge.QueueEstate("book_generation", new
        {
            actorId = actor.data.id,
            clanId = actor.clan?.data?.id,
            generation = actor.data.generation,
            cityId = actor.city?.data?.id,
            buildingId,
            planId,
            source,
            bookId = book?.data?.id,
            type = book?.data?.book_type,
            outcome = book != null ? "written" : buildingId < 0 ? "no_slot" : "no_topic",
            capacity = actor.city?.countBookSlots(),
            occupied = actor.city?.countBooks()
        });
    }

    internal static void Loss(Book book)
    {
        if (!Observe() || book?.data == null || book.isRekt()) return;
        string source = Books.Remove(book.data.id, out string observed) ? observed : Unknown;
        RuntimeAuditBridge.QueueEstate("book_loss", new { bookId = book.data.id, source });
    }

    internal static object Attributes(Actor actor) => new
    {
        intelligence = actor.data["intelligence"], stewardship = actor.data["stewardship"],
        warfare = actor.data["warfare"], diplomacy = actor.data["diplomacy"],
        actor.data.level, actor.data.experience, actor.data.mana, actor.data.happiness
    };

    internal static void Read(Actor actor, Book book, bool first, object before)
    {
        if (!Observe()) return;
        RuntimeAuditBridge.QueueEstate("book_read", new
        {
            actorId = actor.data.id, bookId = book.data.id, type = book.data.book_type,
            source = Books.TryGetValue(book.data.id, out string origin) ? origin : Unknown,
            first, readCount = book.data.times_read, percent = BookOpportunityPatch.ReadingPercent,
            before, after = Attributes(actor)
        });
    }
}
#endif
