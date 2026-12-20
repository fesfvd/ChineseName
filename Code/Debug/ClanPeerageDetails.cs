using System.Collections.Generic;

namespace Chinese_Name.debug;

internal static class ClanPeerageDetails
{
    internal static string Holder(PeerageEvent29 item)
    {
        string name = string.IsNullOrWhiteSpace(item.actorName)
            ? CareerHistoryText29.L("peerage_unknown_actor", "姓名失载") : item.actorName;
        return CareerHistoryText29.PeerageTitle(item.stem, item.grade) + " · " + name;
    }

    internal static IEnumerable<(string title, string text)> Lines(long clanId)
    {
        if (!CareerHistoryText29.ShowPeerages) yield break;
        var shown = new HashSet<long>();
        foreach (var current in LineageLedger.CurrentClanPeerages29(clanId))
        {
            shown.Add(current.lineId);
            string title = CareerHistoryText29.L("clan_held", "现持") + " · " + Holder(current);
            yield return (title, Describe(LineageLedger.PeerageLine29(current.lineId)));
        }
        foreach (var item in LineageLedger.ClanPeerages29(clanId))
        {
            if (!shown.Add(item.lineId)) continue;
            var line = LineageLedger.PeerageLine29(item.lineId);
            yield return (CareerHistoryText29.L("clan_past_peerage", "历封") + " · " + Holder(line[0]), Describe(line));
        }
    }

    private static string Describe(IReadOnlyList<PeerageEvent29> line)
    {
        var series = new CareerHistoryText29.AwardSeries();
        var entries = new List<string>();
        foreach (var item in line)
        {
            string text = CareerHistoryText29.Peerage(item, true, series);
            if (item.kind == PeerageKinds29.Grant || item.kind == PeerageKinds29.Posthumous)
            {
                string grantor = LineageLedger.PeerageGrantor29(item);
                text += string.IsNullOrWhiteSpace(grantor)
                    ? CareerHistoryText29.L("clan_grantor_missing", "授爵君主未载。")
                    : CareerHistoryText29.Format("clan_grantor", "授爵君主为{0}。", grantor);
            }
            entries.Add(CareerHistoryText29.Dated(item.year, text));
        }
        return string.Join("\n", entries);
    }
}
