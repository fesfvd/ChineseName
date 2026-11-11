using System;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>
/// 一次「君王死亡」的作用域（Q47）。
///
/// 原版 <c>Kingdom.logKingDead(Actor)</c> 是自然死与被弑的唯一分发口，它内部直接调
/// <c>WorldLog.logKingDead / logKingMurder</c> 造消息并 <c>add()</c>。这条链上没有「死者是谁」的
/// 落盘字段（king_dead 的 unit 为空，king_killed 的 unit 是凶手），事后只能按姓名倒查，
/// 同名同国就串账。所以在这一进一出之间开一个作用域：
///
///   Begin（Kingdom.logKingDead 前缀）
///     → 在 Actor 还活着、城市还没被清空时冻结死亡事实并定谥（LineageLedger.FreezeDeath）；
///   add 之后（WorldLogMessageExtensions.add 后置）
///     → 把死者 unit_id / kingdom_id 写到**恰好这一条**消息上；
///   End（Kingdom.logKingDead 后置 / 终结器）
///     → 关作用域。终结器负责异常路径，免得作用域漏到下一条无关播报。
///
/// 作用域只服务当前线程的这一次调用，不缓存姓名，也不做任何模糊匹配。
/// </summary>
internal static class ChronicleDeath
{
    private static bool _active;
    private static long _kingdomId = -1L;
    private static long _actorId = -1L;
    private static ReignRecord _record;
    private static DeathFact _fact;
    private static string _narrative = string.Empty;

    internal static bool Active { get { return _active; } }

    internal static long ActorId { get { return _active ? _actorId : -1L; } }

    internal static long KingdomId { get { return _active ? _kingdomId : -1L; } }

    /// <summary>本次死亡冻结到的那一任；没有账本记录时为空。</summary>
    internal static ReignRecord Record { get { return _active ? _record : null; } }

    /// <summary>冻结时写定的最终句；没有记录时为空。</summary>
    internal static string Narrative { get { return _active ? _narrative : string.Empty; } }

    /// <summary>本次死亡冻结的死因事实；不在作用域内时为空结构。</summary>
    internal static DeathFact Fact { get { return _active ? _fact : default(DeathFact); } }

    /// <summary>进入死亡路径。事实由 DeathFacts 在 Actor 还活着时取齐，这里只落账。</summary>
    internal static void Begin(Kingdom pKingdom, Actor pActor, DeathFact pFact)
    {
        End();
        if (!LineageLedger.WorldReady || pActor == null || pActor.data == null || pActor.isAlive()) return;

        _active = true;
        _actorId = pActor.data.id;
        _kingdomId = pKingdom == null || pKingdom.data == null ? -1L : pKingdom.getID();
        _fact = pFact;

        try
        {
            if (_kingdomId >= 0L) _record = LineageLedger.FreezeDeath(pKingdom, pActor, pFact);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("死亡事实冻结失败：" + e.Message);
        }

        _narrative = _record == null ? string.Empty : (_record.deathNarrative ?? string.Empty);
    }

    internal static void End()
    {
        _active = false;
        _kingdomId = -1L;
        _actorId = -1L;
        _record = null;
        _fact = default(DeathFact);
        _narrative = string.Empty;
    }
}
