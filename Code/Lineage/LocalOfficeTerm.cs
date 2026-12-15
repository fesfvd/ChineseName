using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class LocalOfficeTerm
{
    internal static int Appointment(List<LeaderEntry> history, long actorId, int year)
    {
        if (history == null || history.Count == 0) return year;
        LeaderEntry entry = history[history.Count - 1];
        if (entry == null || entry.id != actorId || !(entry.timestamp_ago > 0) ||
            entry.timestamp_ago > World.world.getCurWorldTime() || entry.timestamp_end >= entry.timestamp_ago) return year;
        int start = Date.getYear(entry.timestamp_ago);
        return start >= 0 && start <= year ? start : year;
    }

    internal static int Observe(Actor actor, City city, int appointment, int year, Army army = null)
    {
        actor.data.get(DataS.local_office_city, out long previous, -1L);
        actor.data.get(DataS.local_office_since, out int since, -1);
        actor.data.get(DataS.local_office_seen, out int seen, -1);
        long cityId = city.getID();
        if (army != null && (previous != cityId || seen < year - 1 || since < 0))
            appointment = Math.Max(appointment, LineageLedger.RegistrySince(army.getID(), cityId, year));
        int start = OfficeTermCore.Start(year, appointment, previous == cityId, since, seen);
        if (previous != cityId) actor.data.set(DataS.local_office_city, cityId);
        if (since != start) actor.data.set(DataS.local_office_since, start);
        if (seen != year) actor.data.set(DataS.local_office_seen, year);
        return start;
    }

    internal static void Release(Actor actor, City city, int year)
    {
        actor.data.set(DataS.local_office_avoid_city, city.getID());
        actor.data.set(DataS.local_office_avoid_until, OfficeTermCore.Next(year));
        actor.data.set(DataS.local_office_city, -1L);
    }

    internal static bool Avoids(Actor actor, City city)
    {
        if (actor?.data == null || city?.data == null) return false;
        actor.data.get(DataS.local_office_avoid_city, out long previous, -1L);
        if (previous != city.getID()) return false;
        actor.data.get(DataS.local_office_avoid_until, out int until, -1);
        return OfficeTermCore.Avoids(city.getID(), previous, until, Date.getCurrentYear());
    }
}
