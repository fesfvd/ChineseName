using System;

namespace Chinese_Name.lineage;

internal enum ImperialCeremonyKind
{
    Claimed, OrthodoxWarStarted, OrthodoxWarChallengerWon, OrthodoxWarEmperorDefended,
    LostMandate, RestoredMandate, EmpireEnded, VacantWarStarted, VacantWarDecided, VacantWarUnresolved, VacantWarWon
}

internal sealed class ImperialCeremonyNotice
{
    internal ImperialCeremonyKind kind;
    internal int year;
    internal long primaryKingdomId = -1L;
    internal string primaryKingdomName = string.Empty;
    internal long secondaryKingdomId = -1L;
    internal string secondaryKingdomName = string.Empty;
    internal long capitalCityId = -1L;
    internal float worldX = 0f;
    internal float worldY = 0f;
    internal bool hasWorldPos = false;
}

/// <summary>只传递本次运行的迁移；长期订阅由订阅者解除，换世界不摘订阅。</summary>
internal static class ImperialCeremonyEvents
{
    internal static event Action<ImperialCeremonyNotice> OnCeremony;
    internal static event Action OnMapVisualDirty;
    internal static event Action<bool> OnVisualsEnabledChanged;
    internal static event Action OnWorldReset;

    internal static void PublishCeremony(ImperialCeremonyNotice pNotice)
    {
        if (pNotice == null) return;
        Invoke(OnCeremony, pNotice);
    }

    internal static void NotifyMapVisualDirty() { Invoke(OnMapVisualDirty); }
    internal static void NotifyVisualsEnabledChanged(bool pEnabled) { Invoke(OnVisualsEnabledChanged, pEnabled); }
    internal static void NotifyWorldReset() { Invoke(OnWorldReset); }

    private static void Invoke(Action pHandlers)
    {
        if (pHandlers == null) return;
        foreach (Action handler in pHandlers.GetInvocationList())
        {
            try { handler(); }
            catch (Exception e) { Report(e); }
        }
    }

    private static void Invoke<T>(Action<T> pHandlers, T pValue)
    {
        if (pHandlers == null) return;
        foreach (Action<T> handler in pHandlers.GetInvocationList())
        {
            try { handler(pValue); }
            catch (Exception e) { Report(e); }
        }
    }

    private static void Report(Exception pError)
    {
        UnityEngine.Debug.LogWarning("[CN_Lineage] 帝制表现订阅失败：" + pError.Message);
    }
}
