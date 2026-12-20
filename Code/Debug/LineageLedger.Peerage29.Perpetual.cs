using System;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    private const string FirstDukeBasis29 = "FirstDukeCohort";
    private const string RestorationBasisPrefix29 = "Restoration:";

    internal static bool ValidatePeerageOrder29(PeerageRequest29 request, out string error)
    {
        error = "heavenly_pen_unavailable";
        if (ReadOnly || !WorldReady) return false;
        error = "heavenly_pen_target_changed";
        if (request == null || !IsPeerageOrder29(request.kind)
            || !TryGetCountry(request.kingdomId, out var country) || country.HasEnded()
            || country.Current()?.index != request.dynastyIndex || country.Current().endedYear >= 0
            || !_currentPeerage29.TryGetValue(request.actorId, out var current)
            || current.id != request.previousId || current.lineId != request.lineId
            || current.kingdomId != request.kingdomId || current.dynastyIndex != request.dynastyIndex
            || current.grade != request.grade) return false;
        var actor = World.world?.units?.get(request.actorId);
        if (actor?.data == null || !actor.isAlive() || actor.isRekt()
            || actor.kingdom?.data?.id != request.kingdomId) return false;
        error = "cn_pen_peerage_invalid";
        int noteLength = request.reason?.Trim().Length ?? 0;
        if (noteLength == 0 || noteLength > 120) return false;
        if (request.kind != PeerageKinds29.Strip && current.grade != PeerageRules29.Duke) return false;
        if (request.kind == PeerageKinds29.Perpetual
            && (current.perpetual || PerpetualBasisFor29(request, current, Date.getCurrentYear()).Length == 0)) return false;
        if (request.kind == PeerageKinds29.RevokePerpetual && !current.perpetual) return false;
        error = string.Empty;
        return true;
    }

    private static string PerpetualBasisFor29(PeerageRequest29 request, PeerageEvent29 previous, int year)
    {
        if (request.kind == PeerageKinds29.RevokePerpetual || request.kind == PeerageKinds29.Strip
            || request.kind == PeerageKinds29.Extinct) return string.Empty;
        if (previous?.perpetual == true) return previous.perpetualBasis;
        if (!ConstitutesDuke29(request.kind, request.grade) && request.kind != PeerageKinds29.Perpetual)
            return string.Empty;

        var links = RestorationHistory(request.kingdomId, request.dynastyIndex);
        int firstYear = FirstDukeYear29(request.kingdomId, request.dynastyIndex, year, links);
        bool firstDuke = request.kind == PeerageKinds29.Perpetual
            ? _peerageByLine29[previous.lineId].Exists(item => item.actorId == request.actorId
                && item.year == firstYear && ConstitutesDuke29(item.kind, item.grade)
                && (item.kingdomId == request.kingdomId && item.dynastyIndex == request.dynastyIndex
                    || links.Exists(link => link.sourceKingdomId == item.kingdomId && link.sourceDynastyIndex == item.dynastyIndex)))
            : year == firstYear;
        if (firstYear >= 0 && firstDuke) return FirstDukeBasis29;
        if (links.Count > 0 && !string.IsNullOrEmpty(request.restorationMeritKey)
            && request.restorationMeritKey == VerifiedRestorationPeerageMerit29(request.kingdomId, request.dynastyIndex, request.actorId))
            return RestorationBasisPrefix29 + request.restorationMeritKey;
        return string.Empty;
    }

    private static int FirstDukeYear29(long kingdomId, int dynastyIndex, int currentYear,
        System.Collections.Generic.List<RestorationLink> links)
    {
        foreach (var link in links)
            if (_firstDukeYears29.TryGetValue((link.sourceKingdomId, link.sourceDynastyIndex), out int year)) return year;
        return _firstDukeYears29.TryGetValue((kingdomId, dynastyIndex), out int localYear) ? localYear : currentYear;
    }

    private static bool ValidPerpetualTransition29(PeerageEvent29 item, PeerageEvent29 previous)
    {
        if (item.perpetual != !string.IsNullOrWhiteSpace(item.perpetualBasis)
            || item.perpetual && item.grade != PeerageRules29.Duke) return false;
        if (item.kind == PeerageKinds29.RevokePerpetual)
            return previous?.perpetual == true && !item.perpetual;
        if (item.kind == PeerageKinds29.Strip || item.kind == PeerageKinds29.Extinct) return !item.perpetual;
        if (previous?.perpetual == true)
            return item.kind != PeerageKinds29.Perpetual && item.perpetual && item.perpetualBasis == previous.perpetualBasis;
        if (!item.perpetual) return item.kind != PeerageKinds29.Perpetual;
        return (item.kind == PeerageKinds29.Perpetual || ConstitutesDuke29(item.kind, item.grade))
            && (item.perpetualBasis == FirstDukeBasis29
                || item.perpetualBasis.StartsWith(RestorationBasisPrefix29, StringComparison.Ordinal)
                && item.perpetualBasis.Length > RestorationBasisPrefix29.Length);
    }
}
