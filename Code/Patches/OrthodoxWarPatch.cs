using System;
using System.Collections.Generic;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

public sealed class OrthodoxWarPatch : IPatch
{
    private static bool _initialized;
    [ThreadStatic] private static int _playerPeaceDepth;
    [ThreadStatic] private static int _plotSelectionDepth;
    [ThreadStatic] private static int _totalWarDepth;
    internal static bool InPlayerPeacePower => _playerPeaceDepth > 0;

    public void Initialize()
    {
        if (_initialized) return;
        PlotAsset stopWar = AssetManager.plots_library.get("attacker_stop_war");
        if (stopWar?.try_to_start_advanced == null || stopWar.action == null || stopWar.check_should_continue == null)
            throw new InvalidOperationException("[CN_Lineage] 原版停战阴谋委托缺失，正统战保护未挂接。");
        var harmony = new Harmony(nameof(OrthodoxWarPatch));
        harmony.Patch(AccessTools.Method(typeof(DiplomacyManager), "eventFriendship", new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeginPlayerPeace)) { priority = Priority.First },
            finalizer: new HarmonyMethod(GetType(), nameof(EndPlayerPeace)));
        // 原版此入口由关闭外交法则调用，也属明确停止全部战争；不伪装成 AI 和议。
        harmony.Patch(AccessTools.Method(typeof(WarManager), "stopAllWars", Type.EmptyTypes),
            prefix: new HarmonyMethod(GetType(), nameof(BeginPlayerPeace)) { priority = Priority.First },
            finalizer: new HarmonyMethod(GetType(), nameof(EndPlayerPeace)));
        harmony.Patch(AccessTools.Method(typeof(WarManager), "endWar", new[] { typeof(War), typeof(WarWinner) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeEnd)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(War), "removeFromWar", new[] { typeof(Kingdom), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeDeparture)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(War), "leaveWar", new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeLeave)) { priority = Priority.First });
        // Alliance.mergeWars 结束后无条件递归，必须同时排除比较，不能只拒绝 Merged。
        harmony.Patch(AccessTools.Method(typeof(War), "isSameAs", new[] { typeof(War) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeMergeComparison)));
        // 强制合盟在 leaveWar 被拒后仍会加入对侧，必须保持每国只在战争一侧。
        harmony.Patch(AccessTools.Method(typeof(War), nameof(War.joinAttackers), new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeJoinAttackers)));
        harmony.Patch(AccessTools.Method(typeof(War), nameof(War.joinDefenders), new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeJoinDefenders)));
        // 转全面战争的主守分支调用 lostWar 而不是 Merged；只在该转换作用域排除原正统战。
        harmony.Patch(AccessTools.Method(typeof(DiplomacyManager), "startTotalWar", new[] { typeof(Kingdom), typeof(WarTypeAsset) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeginTotalWar)),
            finalizer: new HarmonyMethod(GetType(), nameof(EndTotalWar)));
        harmony.Patch(AccessTools.Method(typeof(Kingdom), "getWars", new[] { typeof(bool) }),
            postfix: new HarmonyMethod(GetType(), nameof(FilterSelectedWars)));
        harmony.Patch(AccessTools.Method(typeof(City), "joinAnotherKingdom", new[] { typeof(Kingdom), typeof(bool), typeof(bool) }),
            postfix: new HarmonyMethod(GetType(), nameof(AfterCityTransfer)));

        var start = stopWar.try_to_start_advanced;
        var action = stopWar.action;
        var continuing = stopWar.check_should_continue;
        stopWar.try_to_start_advanced = (actor, asset, forced) =>
        {
            _plotSelectionDepth++;
            try { return start(actor, asset, forced); }
            finally { _plotSelectionDepth--; }
        };
        // 已在旧档中的停战阴谋既不能继续，也不能越过重查直接完成。
        stopWar.action = actor => !TargetsOrthodoxWar(actor) && action(actor);
        stopWar.check_should_continue = actor => !TargetsOrthodoxWar(actor) && continuing(actor);
        _initialized = true;
    }

    internal static bool AllowEnd(War pWar, WarWinner pWinner) => InPlayerPeacePower
        || (pWinner == WarWinner.Peace && OrthodoxPeace.HasAgreement(pWar))
        || (pWinner != WarWinner.Peace && pWinner != WarWinner.Merged) || !ImperialSystem.IsOrthodoxWar(pWar);

    internal static bool AllowDeparture(War pWar, Kingdom pKingdom, bool pInPeace) => !pInPeace
        || InPlayerPeacePower || !IsMainParty(pWar, pKingdom) || !ImperialSystem.IsOrthodoxWar(pWar);

    private static bool IsMainParty(War war, Kingdom kingdom) => kingdom != null && war != null
        && (ReferenceEquals(war.main_attacker, kingdom) || ReferenceEquals(war.main_defender, kingdom));

    private static bool BeforeEnd(War pWar, WarWinner pWinner) => AllowEnd(pWar, pWinner);
    private static bool BeforeDeparture(War __instance, Kingdom pKingdom, bool pInPeace) =>
        AllowDeparture(__instance, pKingdom, pInPeace);
    private static bool BeforeLeave(War __instance, Kingdom pKingdom) => AllowDeparture(__instance, pKingdom, true);

    private static bool BeforeJoinAttackers(War __instance, Kingdom pKingdom) =>
        !ImperialSystem.IsOrthodoxWar(__instance) || !__instance.data.list_defenders.Contains(pKingdom.getID());
    private static bool BeforeJoinDefenders(War __instance, Kingdom pKingdom) =>
        !ImperialSystem.IsOrthodoxWar(__instance) || !__instance.data.list_attackers.Contains(pKingdom.getID());

    private static bool BeforeMergeComparison(War __instance, War pWar, ref bool __result)
    {
        if (!ImperialSystem.IsOrthodoxWar(__instance) && !ImperialSystem.IsOrthodoxWar(pWar)) return true;
        __result = false;
        return false;
    }

    private static void BeginPlayerPeace(out int __state) { __state = _playerPeaceDepth; _playerPeaceDepth++; }
    private static Exception EndPlayerPeace(int __state, Exception __exception)
    { _playerPeaceDepth = __state; return __exception; }
    private static void BeginTotalWar(out int __state) { __state = _totalWarDepth; _totalWarDepth++; }
    private static Exception EndTotalWar(int __state, Exception __exception)
    { _totalWarDepth = __state; return __exception; }

    private static bool TargetsOrthodoxWar(Actor actor) => ImperialSystem.IsOrthodoxWar(actor?.plot?.target_war);

    private static void FilterSelectedWars(Kingdom __instance, ref IEnumerable<War> __result)
    {
        // 把选择策略按值传给迭代器，不在延迟枚举时再读已退栈的线程状态。
        if (_plotSelectionDepth > 0 || _totalWarDepth > 0)
            __result = ExcludeProtectedWars(__result, __instance, _plotSelectionDepth > 0);
    }

    private static IEnumerable<War> ExcludeProtectedWars(IEnumerable<War> wars, Kingdom kingdom, bool allOrthodox)
    {
        foreach (War war in wars)
            if ((!allOrthodox && !IsMainParty(war, kingdom)) || !ImperialSystem.IsOrthodoxWar(war)) yield return war;
    }

    private static void AfterCityTransfer(City __instance, Kingdom pNewSetKingdom, bool pCaptured, bool __runOriginal)
    {
        if (__runOriginal && pCaptured) ImperialSystem.OnCityChangedKingdom(__instance, pNewSetKingdom);
    }
}
