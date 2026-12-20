using Chinese_Name.constants;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    // 只补同一始祖、同一地点的缺项，避免把两处记录拼成一个地名。
    private static void CaptureFoundingCity(ClanRecord record, ClanData data)
    {
        if (record.founderId >= 0L && data.founder_actor_id >= 0L && record.founderId != data.founder_actor_id) return;
        if (record.founderCityId >= 0L && record.founderCityId != data.founder_city_id) return;
        if (record.founderCityName.Length > 0 && record.founderCityName != data.founder_city_name) return;

        if (data.founder_city_id >= 0L) record.founderCityId = data.founder_city_id;
        if (!string.IsNullOrWhiteSpace(data.founder_city_name)) record.founderCityName = data.founder_city_name;
    }

    /// <summary>Freeze a cause only for the actor recorded as the clan's actual founder.</summary>
    public static ClanRecord RecordClanFounding(Clan pClan, Actor pFounder, string pKnownCause = null)
    {
        if (pClan == null || pClan.data == null || pFounder == null || pFounder.data == null ||
            pClan.data.founder_actor_id != pFounder.data.id) return null;

        ClanRecord record = EnsureClan(pClan, pFounder.data.id, pFounder.getName(), true);
        if (record == null || record.ended || record.founderId != pFounder.data.id ||
            record.foundedYear != Date.getCurrentYear() || !string.IsNullOrEmpty(record.foundingCause))
            return record;

        if (IsKnownCause(pKnownCause)) record.foundingCause = pKnownCause;
        return record;
    }

    internal static string CaptureClanFoundingCause(Actor pFounder)
    {
        if (pFounder?.data == null) return string.Empty;
        Kingdom kingdom = pFounder.kingdom;
        if (kingdom?.data != null && TryGetCountry(kingdom.getID(), out CountryRecord country))
        {
            int year = Date.getCurrentYear();
            string cause = CountryFoundingCause(country, pFounder.data.id, year);
            if (IsKnownCause(cause)) return cause;

            if (pFounder.isKing())
            {
                AccessionContext context = AccessionContextBridge.Current;
                if (AccessionKinds.IsUsurpation(context.Kind) ||
                    context.FoundingCause == DynastyFoundingCause.LordSuccession)
                    return ClanFoundingCauses.Usurpation;
                if (TryGet(kingdom.getID(), out KingdomLedger ledger))
                {
                    cause = AccessionFoundingCause(country, ledger, pFounder.data.id, year);
                    if (IsKnownCause(cause)) return cause;
                }
                return string.Empty;
            }
        }

        if (kingdom != null && pFounder.city != null && pFounder.city.kingdom == kingdom &&
            pFounder.city.leader == pFounder && pFounder.isCityLeader())
            return ClanFoundingCauses.Magistrate;
        return Chinese_Name.lineage.MilitaryOfficerService.IsCurrent(pFounder)
            ? ClanFoundingCauses.MilitaryOfficer : string.Empty;
    }

    /// <summary>Once the ledger is loaded, fill only gaps backed by dated historical records.</summary>
    internal static void BackfillClanFoundingCauses()
    {
        if (ReadOnly) return;
        var datedCauses = new System.Collections.Generic.Dictionary<(long actorId, int year), string>();
        foreach (CountryRecord country in _countries.Values)
        {
            DynastyRecord root = country.Root();
            if (root?.founderId > 0L && root.foundedYear >= 0)
                AddDatedCause(datedCauses, root.founderId, root.foundedYear, CountryOriginCause(country.origin));

            if (!TryGet(country.kingdomId, out KingdomLedger ledger) || ledger?.records == null) continue;
            foreach (ReignRecord reign in ledger.records)
                if (reign?.toId > 0L && reign.year >= 0)
                    AddDatedCause(datedCauses, reign.toId, reign.year, AccessionFoundingCause(country, reign));
        }
        foreach (LedgerEvent item in _clanEvents)
        {
            if (item == null || item.kind != ClanEventKinds.BranchSplit || item.clanId != item.fromId ||
                item.fromId == item.toId || !_clans.TryGetValue(item.toId, out ClanRecord branch)) continue;
            // 旧版内部建支可能只写了地图父宗。已灭小宗仍可凭真实分宗事件补回父关系。
            RecordClanParent(item.toId, item.fromId);
            if (!branch.foundedKnown || branch.foundedYear != item.year ||
                !string.IsNullOrEmpty(branch.foundingCause)) continue;
            branch.foundingCause = ClanFoundingCauses.Subline;
        }
        foreach (ClanRecord clan in _clans.Values)
        {
            if (!clan.foundedKnown || clan.founderId <= 0L || !string.IsNullOrEmpty(clan.foundingCause)) continue;
            if (datedCauses.TryGetValue((clan.founderId, clan.foundedYear), out string cause))
                clan.foundingCause = cause;
        }
    }

    private static void AddDatedCause(System.Collections.Generic.Dictionary<(long, int), string> pCauses,
        long pActorId, int pYear, string pCause)
    {
        if (!IsKnownCause(pCause)) return;
        var key = (pActorId, pYear);
        if (!pCauses.TryGetValue(key, out string previous)) pCauses.Add(key, pCause);
        else if (previous != pCause) pCauses[key] = string.Empty;
    }

    private static string CountryFoundingCause(CountryRecord pCountry, long pFounderId, int pYear)
    {
        DynastyRecord root = pCountry.Root();
        return root?.founderId == pFounderId && root.foundedYear == pYear
            ? CountryOriginCause(pCountry.origin) : string.Empty;
    }

    private static string CountryOriginCause(string pOrigin)
    {
        switch (pOrigin)
        {
            case CountryOrigins.RebellionFounded: return ClanFoundingCauses.CleanseCourt;
            case CountryOrigins.UprisingFounded: return ClanFoundingCauses.Uprising;
            case CountryOrigins.Founded: return ClanFoundingCauses.Autonomous;
            default: return string.Empty;
        }
    }

    private static string AccessionFoundingCause(CountryRecord pCountry, KingdomLedger pLedger, long pActorId,
        int pYear)
    {
        if (pLedger?.records == null) return string.Empty;
        foreach (ReignRecord reign in pLedger.records)
            if (reign != null && reign.toId == pActorId && reign.year == pYear)
            {
                string cause = AccessionFoundingCause(pCountry, reign);
                if (IsKnownCause(cause)) return cause;
            }
        return string.Empty;
    }

    private static string AccessionFoundingCause(CountryRecord pCountry, ReignRecord pReign)
    {
        if (AccessionKinds.IsUsurpation(pReign.accessionKind)) return ClanFoundingCauses.Usurpation;
        if (pReign.accessionKind == AccessionKinds.DynastyFounded && pCountry.dynasties != null &&
            pCountry.dynasties.Exists(dynasty => dynasty != null && dynasty.index == pReign.dynastyIndex &&
                dynasty.founderId == pReign.toId && dynasty.foundedYear == pReign.year &&
                dynasty.foundingCause == DynastyFoundingCause.LordSuccession))
            return ClanFoundingCauses.Usurpation;
        return string.Empty;
    }

    private static bool IsKnownCause(string pCause)
    {
        return pCause == ClanFoundingCauses.Autonomous || pCause == ClanFoundingCauses.Usurpation ||
            pCause == ClanFoundingCauses.Magistrate || pCause == ClanFoundingCauses.MilitaryOfficer ||
            pCause == ClanFoundingCauses.Uprising || pCause == ClanFoundingCauses.CleanseCourt ||
            pCause == ClanFoundingCauses.Subline;
    }
}
