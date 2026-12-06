using System;
using System.Globalization;

namespace Chinese_Name;

internal readonly struct RestorationUnionWarNameContext
{
    internal readonly string Realm, Attacker, Defender;
    internal readonly int Year;
    internal readonly bool Total;

    internal RestorationUnionWarNameContext(string realm, string attacker, string defender, int year, bool total)
    {
        Realm = realm;
        Attacker = attacker;
        Defender = defender;
        Year = year;
        Total = total;
    }
}

internal static class RestorationUnionWarNaming
{
    internal static bool TryGenerate(RestorationUnionWarNameContext context, bool imperial,
        Func<string, string> localize, out string name)
    {
        name = null;
        if (context.Year < 0 || string.IsNullOrWhiteSpace(context.Realm) ||
            string.IsNullOrWhiteSpace(context.Attacker) || string.IsNullOrWhiteSpace(context.Defender)) return false;
        string key = imperial ? "cn_restoration_union_war_imperial"
            : context.Total ? "cn_restoration_union_war_total" : "cn_restoration_union_war_internal";
        string format = localize(key);
        if (string.IsNullOrWhiteSpace(format) || format == key) return false;
        try
        {
            name = string.Format(CultureInfo.InvariantCulture, format,
                context.Realm, context.Attacker, context.Defender, context.Year);
            return !string.IsNullOrWhiteSpace(name);
        }
        catch (FormatException) { return false; }
    }
}
