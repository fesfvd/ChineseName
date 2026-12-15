using System;

namespace Chinese_Name.utils;

internal struct LocalIdentityTrack
{
    public double Language, Culture, Religion, Subspecies, Species;

    internal double Total => Language + Culture + Religion + Subspecies + Species;

    internal bool Valid => Language >= 0 && Language <= 30 && Culture >= 0 && Culture <= 60 &&
        Religion >= 0 && Religion <= 90 && Subspecies >= 0 && Subspecies <= 120 && Species >= 0 && Species <= 150;

    internal LocalIdentityTrack Shift(double years) => new()
    {
        Language = Math.Max(0, Math.Min(30, Language + years)),
        Culture = Math.Max(0, Math.Min(60, Culture + years)),
        Religion = Math.Max(0, Math.Min(90, Religion + years)),
        Subspecies = Math.Max(0, Math.Min(120, Subspecies + years)),
        Species = Math.Max(0, Math.Min(150, Species + years))
    };
}

internal sealed class LocalIdentityState
{
    public int Version;
    public long FounderId = -1, OwnerId = -1, OtherId = -1;
    public double Since, HomeYears;
    public int FoundationYears;
    public LocalIdentityTrack Current, Founder, Other;

    internal LocalIdentityState Copy() => (LocalIdentityState)MemberwiseClone();
}

internal readonly struct LocalIdentityReading
{
    internal readonly bool Known;
    internal readonly double HomeYears;
    internal readonly int FoundationYears;
    internal readonly LocalIdentityTrack Track;
    internal bool Homeland => HomeYears > 0;
    internal double Language => Track.Language;
    internal double Culture => Track.Culture;
    internal double Religion => Track.Religion;
    internal double Subspecies => Track.Subspecies;
    internal double Species => Track.Species;
    internal double Years => Math.Max(HomeYears, Track.Species);
    internal int Progress => (int)(Math.Max(HomeYears * 3, Track.Total) * 100 / 450);

    internal LocalIdentityReading(LocalIdentityTrack track, double homeYears, int foundationYears)
    {
        Known = true;
        Track = track;
        HomeYears = homeYears;
        FoundationYears = foundationYears;
    }
}

internal static class LocalIdentityCore
{
    internal static LocalIdentityState Start(long founderId, long ownerId, double since) => new()
    {
        Version = 1, FounderId = founderId, OwnerId = ownerId, Since = since,
        FoundationYears = 30, HomeYears = founderId >= 0 ? 150 : 0
    };

    internal static bool IsValid(LocalIdentityState state) => state != null && state.Version == 1 &&
        state.OwnerId >= 0 && state.FounderId >= -1 && state.OtherId >= -1 &&
        (state.OtherId < 0 || state.OtherId != state.OwnerId && state.OtherId != state.FounderId) &&
        state.Since >= 0 && !double.IsInfinity(state.Since) && state.HomeYears >= 0 && state.HomeYears <= 150 &&
        state.FoundationYears is 30 or 35 or 40 or 45 or 50 &&
        state.Current.Valid && state.Founder.Valid && state.Other.Valid;

    internal static LocalIdentityReading Read(LocalIdentityState state, double now)
    {
        if (state == null || now < state.Since) return default;
        double elapsed = (now - state.Since) / 60;
        double home = state.OwnerId == state.FounderId && state.HomeYears > 0
            ? Math.Min(150, state.HomeYears + elapsed) : 0;
        double remaining = Math.Max(0, 30 - state.Current.Species);
        double initialTime = remaining * state.FoundationYears / 30;
        double gain = elapsed < initialTime ? elapsed * 30 / state.FoundationYears : remaining + (elapsed - initialTime);
        return new LocalIdentityReading(state.Current.Shift(gain), home, state.FoundationYears);
    }

    internal static LocalIdentityState Transfer(LocalIdentityState state, long ownerId, double now)
    {
        if (ownerId == state.OwnerId || now < state.Since) return state;
        double elapsed = (now - state.Since) / 60;
        LocalIdentityReading previous = Read(state, now);
        LocalIdentityState next = state.Copy();
        next.Since = now;
        next.HomeYears = state.OwnerId == state.FounderId ? previous.HomeYears : Math.Max(0, state.HomeYears - elapsed);
        next.Founder = state.Founder.Shift(-elapsed / 2);
        next.Other = state.Other.Shift(-elapsed / 2);
        double basis = Math.Max(elapsed, previous.Years);
        next.FoundationYears = basis >= 100 ? 50 : basis >= 60 ? 45 : basis >= 30 ? 40 : basis >= 10 ? 35 : 30;
        next.Current = default;
        SelectOwner(next, ownerId);
        if (state.OwnerId == state.FounderId)
        {
            next.Founder = state.HomeYears == 150 ? default : previous.Track;
        }
        else if (previous.Track.Total > next.Other.Total)
        {
            next.OtherId = state.OwnerId;
            next.Other = previous.Track;
        }
        return next;
    }

    internal static LocalIdentityState Succeed(LocalIdentityState state, long ownerId)
    {
        if (state.OwnerId == ownerId) return state;
        LocalIdentityState next = state.Copy();
        if (next.FounderId == state.OwnerId) next.FounderId = ownerId;
        SelectOwner(next, ownerId);
        return next;
    }

    private static void SelectOwner(LocalIdentityState next, long ownerId)
    {
        next.OwnerId = ownerId;
        if (ownerId == next.OtherId)
        {
            next.Current = next.Other;
            next.OtherId = -1;
            next.Other = default;
        }
        else if (ownerId == next.FounderId)
        {
            next.Current = next.Founder;
            next.Founder = default;
        }
    }
}
