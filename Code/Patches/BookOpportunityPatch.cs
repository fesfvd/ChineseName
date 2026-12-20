using System;
using ai.behaviours;
using HarmonyLib;

namespace Chinese_Name;

public sealed class BookOpportunityPatch : IPatch
{
    internal static readonly bool AuthorTrial = Environment.GetEnvironmentVariable("CN_BOOK_AUTHOR_VANILLA") != "1";
    internal const int TrialLevel = 2, TrialIntelligence = 8, TrialMoney = 50;
    internal static readonly int ReadingPercent = ReadTrialPercent();
    private static PlotAsset _book;
    private static DecisionAsset _write;
    private static DecisionAsset _read;
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized || (!AuthorTrial && ReadingPercent == 100)) return;
        var harmony = new Harmony(nameof(BookOpportunityPatch));
        BindAssets();
        harmony.Patch(AccessTools.Method(typeof(Actor), "registerDecisions"),
            postfix: new HarmonyMethod(typeof(BookOpportunityPatch), nameof(AddCivilianDecisions)));
        if (AuthorTrial)
        {
            harmony.Patch(AccessTools.Method(typeof(PlotAsset), nameof(PlotAsset.canBeDoneByRole)),
                postfix: new HarmonyMethod(typeof(BookOpportunityPatch), nameof(AllowAuthorRole)));
            harmony.Patch(AccessTools.Method(typeof(BehTryNewPlot), nameof(BehTryNewPlot.execute)),
                prefix: new HarmonyMethod(typeof(BookOpportunityPatch), nameof(StartClanlessBook)));
        }
        _initialized = true;
    }

    private static void BindAssets()
    {
        if (AuthorTrial)
        {
            _book = AssetManager.plots_library.get("new_book");
            _write = AssetManager.decisions_library.get("try_new_plot");
            if (_book != null && _write?.action_check_launch != null)
            {
                _book.min_level = TrialLevel;
                _book.min_intelligence = TrialIntelligence;
                _book.money_cost = TrialMoney;
                DecisionAction original = _write.action_check_launch;
                _write.action_check_launch = actor => original(actor)
                    || (!actor.hasClan() && !actor.hasPlot() && CanWrite(actor));
                BindBookTopics();
            }
        }
        if (ReadingPercent != 100)
        {
            _read = AssetManager.decisions_library.get("try_to_read");
            if (_read?.action_check_launch != null)
            {
                DecisionAction original = _read.action_check_launch;
                _read.action_check_launch = actor => original(actor)
                    || (actor.hasCity() && actor.city.hasBooksToRead(actor));
            }
        }
    }

    private static void BindBookTopics()
    {
        BiasTopic("stewardship_manual", actor => actor.isCityLeader() || actor.stewardship >= 8);
        BiasTopic("economy_manual", actor => actor.isCityLeader() || actor.stewardship >= 8);
        BiasTopic("warfare_manual", actor => debug.LineageLedger.GetGeneralshipCollectionId(actor: actor) >= 0
            || actor.data.kills >= 5);
        BiasTopic("history_book", actor => debug.LineageLedger.HasFoundedOrRestoredForBooks29(actor));
        BiasTopic("diplomacy_manual", actor => actor.diplomacy >= 8);
        BiasTopic("mathbook", actor => !actor.isKing() && !actor.isCityLeader() && actor.intelligence >= 8);
        BiasTopic("biology_book", actor => !actor.isKing() && !actor.isCityLeader() && actor.intelligence >= 8);
    }

    private static void BiasTopic(string id, Func<Actor, bool> favorsTopic)
    {
        BookTypeAsset topic = AssetManager.book_types.get(id);
        if (topic == null) return;
        BookRateCalc original = topic.rate_calc;
        topic.rate_calc = (actor, asset) =>
        {
            int rate = original == null ? asset.writing_rate : original(actor, asset);
            return rate > 0 && rate < 10 && favorsTopic(actor) ? Math.Min(10, rate + 3) : rate;
        };
    }

    private static void AddCivilianDecisions(Actor __instance)
    {
        if (!__instance.hasCity() || __instance.asset.is_boat) return;
        if (AuthorTrial && !__instance.hasClan()) AddDecision(__instance, _write);
        if (ReadingPercent != 100) AddDecision(__instance, _read);
    }

    private static void AddDecision(Actor actor, DecisionAsset asset)
    {
        if (asset == null || actor.decisions_counter >= actor.decisions.Length) return;
        for (int i = 0; i < actor.decisions_counter; i++)
            if (actor.decisions[i] == asset) return;
        actor.decisions[actor.decisions_counter++] = asset;
    }

    private static void AllowAuthorRole(PlotAsset __instance, Actor pActor, ref bool __result)
    {
        if (__instance == _book && pActor?.city != null && pActor.hasCulture() && pActor.hasLanguage())
            __result = true;
    }

    private static bool StartClanlessBook(Actor pActor, ref BehResult __result)
    {
        if (pActor.hasClan()) return true;
        if (!pActor.hasPlot() && !pActor.isFighting() && CanWrite(pActor))
            World.world.plots.tryStartPlot(pActor, _book, true);
        __result = BehResult.Continue;
        return false;
    }

    private static bool CanWrite(Actor actor) => _book != null && actor.kingdom != null && _book.checkIsPossible(actor);

    private static int ReadTrialPercent()
    {
        string setting = Environment.GetEnvironmentVariable("CN_BOOK_READING_PERCENT");
        return setting == "30" ? 30 : setting == "50" ? 50 : 100;
    }
}
