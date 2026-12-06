using System;
using Chinese_Name.constants;

namespace Chinese_Name.debug;

/// <summary>一次即位的冻结输入；不持有可变案件或游戏对象。</summary>
internal sealed class AccessionContext
{
    internal static readonly AccessionContext Empty = new AccessionContext();
    internal long TransactionId { get; }
    internal string Kind { get; }
    internal string HouseSurname { get; }
    internal string FoundingCause { get; }
    internal long CoupAttemptId { get; }
    internal long MilitarySuccessionId { get; }
    internal int? Year { get; }
    internal string FrozenName { get; }
    internal bool MilitaryWithinDynasty { get; }

    internal AccessionContext(long transactionId = -1L, string kind = "", string houseSurname = "",
        string foundingCause = "", long coupAttemptId = -1L, long militarySuccessionId = -1L,
        int? year = null, string frozenName = "", bool militaryWithinDynasty = false)
    {
        TransactionId = transactionId;
        Kind = kind ?? string.Empty;
        HouseSurname = houseSurname ?? string.Empty;
        FoundingCause = foundingCause ?? string.Empty;
        CoupAttemptId = coupAttemptId;
        MilitarySuccessionId = militarySuccessionId;
        Year = year;
        FrozenName = frozenName ?? string.Empty;
        MilitaryWithinDynasty = militaryWithinDynasty;
    }

    internal AccessionContext WithTransaction(long id) => new AccessionContext(id, Kind, HouseSurname,
        FoundingCause, CoupAttemptId, MilitarySuccessionId, Year, FrozenName, MilitaryWithinDynasty);

    internal AccessionContext WithAccession(string kind, string houseSurname = "", string foundingCause = "") =>
        new AccessionContext(TransactionId, kind, houseSurname, foundingCause);

    internal AccessionContext ForCoup(CoupAttempt attempt) => new AccessionContext(TransactionId,
        attempt.royalKinProven ? AccessionKinds.CoupWithinDynasty : AccessionKinds.CoupFoundedDynasty,
        attempt.houseSurname, attempt.royalKinProven ? string.Empty : DynastyFoundingCause.CoupUsurpation,
        coupAttemptId: attempt.attemptId, year: attempt.resolvedYear, frozenName: attempt.newName);

    internal AccessionContext ForMilitary(MilitarySuccessionCase item) => new AccessionContext(TransactionId,
        item.withinDynasty ? AccessionKinds.LawfulAccession : AccessionKinds.Usurped,
        item.houseSurname, item.withinDynasty ? string.Empty : DynastyFoundingCause.CoupUsurpation,
        militarySuccessionId: item.id, year: item.settledYear, frozenName: item.newName,
        militaryWithinDynasty: item.withinDynasty);
}

/// <summary>仅跨同步游戏回调传递；切世界使所有旧作用域失效。</summary>
internal static class AccessionContextBridge
{
    private static Scope _scope;
    private static long _worldEpoch;
    internal static AccessionContext Current => _scope?.Context ?? AccessionContext.Empty;
    internal static long KingdomId => _scope?.KingdomId ?? -1L;
    internal static long ActorId => _scope?.ActorId ?? -1L;
    internal static long ActiveCoupKingdomId => _scope?.ActiveCoupKingdomId ?? -1L;

    internal static IDisposable Enter(AccessionContext context, long? kingdomId = null,
        long? actorId = null, long? activeCoupKingdomId = null)
    {
        var scope = new Scope(context ?? AccessionContext.Empty, kingdomId ?? KingdomId,
            actorId ?? ActorId, activeCoupKingdomId ?? ActiveCoupKingdomId, _scope, _worldEpoch);
        _scope = scope;
        return scope;
    }

    internal static void ResetWorld()
    {
        _worldEpoch++;
        _scope = null;
    }

    private sealed class Scope : IDisposable
    {
        internal readonly AccessionContext Context;
        internal readonly long KingdomId, ActorId, ActiveCoupKingdomId;
        private readonly Scope _parent;
        private readonly long _epoch;
        private bool _disposed;

        internal Scope(AccessionContext context, long kingdomId, long actorId, long activeCoupKingdomId,
            Scope parent, long epoch)
        {
            Context = context;
            KingdomId = kingdomId;
            ActorId = actorId;
            ActiveCoupKingdomId = activeCoupKingdomId;
            _parent = parent;
            _epoch = epoch;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_epoch != _worldEpoch || _scope != this) return;
            _scope = _parent;
        }
    }
}
