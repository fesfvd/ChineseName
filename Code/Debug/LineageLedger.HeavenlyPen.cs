using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    internal static bool HeavenlyPenAvailable => LineageRules.HEAVENLY_PEN_ENABLED && WorldReady && !ReadOnly;

    private static bool RealmWasDecreed(long kingdomId, int dynastyIndex)
    {
        foreach (CountryEvent item in CountryEvents(kingdomId))
            if (item.kind == CountryEventKind.HeavenlyRealm && item.dynastyIndex == dynastyIndex) return true;
        return false;
    }

    public static bool TrySetEraDecree(long kingdomId, long reignId, int mode, string value, out string error)
    {
        return TrySetReignDecree(kingdomId, reignId, mode, value, true, out error);
    }

    public static bool TrySetPosthumousDecree(long kingdomId, long reignId, int mode, string value, out string error)
    {
        return TrySetReignDecree(kingdomId, reignId, mode, value, false, out error);
    }

    private static bool TrySetReignDecree(long kingdomId, long reignId, int mode, string value, bool era, out string error)
    {
        error = "heavenly_pen_unavailable";
        if (!HeavenlyPenAvailable) return false;
        error = "heavenly_pen_target_changed";
        if (reignId <= 0 || !_kingdoms.TryGetValue(kingdomId, out KingdomLedger ledger)) return false;
        ReignRecord target = ledger.records.Find(r => r != null && r.reignId == reignId);
        if (target == null || target.dynastyIndex <= 0 || TempleDynasty(kingdomId, target.dynastyIndex) == null) return false;
        if (!era && mode == HeavenlyPenCore.Decreed && !target.posthumousFinalized && target.reignEndYear <= 0)
        {
            error = "heavenly_pen_no_posthumous";
            return false;
        }
        IEnumerable<string> used = era ? ReservedEraNames(ledger, target) : ReignTitling.CountryPosthumousNames(ledger, target);
        string clean;
        bool valid = era ? HeavenlyPenCore.ValidateEraDecree(mode, value, used, out clean, out error)
                         : HeavenlyPenCore.ValidatePosthumousDecree(mode, value, null, out clean, out error);
        if (!valid) return false;
        string before = era ? target.EffectiveEra : target.EffectivePosthumous;
        if (era)
        {
            if (target.eraDecreeMode == mode && target.decreedEra == clean) return true;
            target.eraDecreeMode = mode;
            target.decreedEra = clean;
        }
        else
        {
            if (target.posthumousDecreeMode == mode && target.decreedPosthumous == clean) return true;
            if (mode == HeavenlyPenCore.Decreed)
                foreach (string other in used)
                    if (other == clean) { error = "cn_pen_duplicate_posthumous"; return false; }
            target.posthumousDecreeMode = mode;
            target.decreedPosthumous = clean;
        }
        string after = era ? target.EffectiveEra : target.EffectivePosthumous;
        LedgerEvent decree = AppendLedgerEvent(ledger, new LedgerEvent(), era ? "HeavenlyEra" : "HeavenlyPosthumous",
            -1L, target.toId, "任期 " + reignId + "：" + before + " → " + after);
        decree.dynastyIndex = target.dynastyIndex;
        _historyRevision++;
        RequestChronicleFlush();
        return true;
    }

    private static IEnumerable<string> ReservedEraNames(KingdomLedger ledger, ReignRecord target)
    {
        foreach (PolityView stage in RestorationContinuity.RelatedStages(ledger.kingdomId, target.dynastyIndex))
        foreach (ReignRecord record in RestorationContinuity.Slice(stage).records)
        {
            if (record == null || record == target) continue;
            yield return record.EffectiveEra;
            // 保留史官原号，其他任期不得占用一键恢复所需的名号。
            yield return record.era;
        }
    }

    public static bool TryBestowRealm(Kingdom kingdom, int dynastyIndex, string realm, bool syncKingdomName,
        out string error)
    {
        error = "heavenly_pen_unavailable";
        if (!HeavenlyPenAvailable) return false;
        error = "heavenly_pen_target_changed";
        if (kingdom == null || kingdom.data == null || kingdom.isRekt() || !kingdom.isAlive()
            || World.world?.kingdoms?.get(kingdom.getID()) != kingdom
            || !_countries.TryGetValue(kingdom.getID(), out CountryRecord country)) return false;
        DynastyRecord dynasty = country.Current();
        if (dynasty == null || dynasty.index != dynastyIndex || dynasty.endedYear >= 0) return false;
        if (!HeavenlyPenCore.ValidateName(realm, 2, out string clean, out error)) return false;
        string oldRealm = dynasty.realm;
        if (oldRealm == clean) { error = "heavenly_pen_unchanged"; return false; }
        int year = Date.getCurrentYear();
        if (syncKingdomName)
        {
            string oldDisplay = kingdom.name;
            string display = clean + "国";
            if (oldDisplay != display)
            {
                kingdom.setName(display, true);
                RealmNamer.SyncKingdomArmies(kingdom);
                RecordCountryRenamed(kingdom.getID(), oldDisplay, display, year, "天赐国号", dynastyIndex);
            }
        }
        dynasty.realm = clean;
        // 国号并非国名。只追加本朝史事，不把国号传给 EnsureCountry 作为一次国名观测。
        CountryEvent item = new CountryEvent
        {
            id = _nextCountryEventId++, dynastyIndex = dynastyIndex, year = year, kind = CountryEventKind.HeavenlyRealm,
            kingdomId = kingdom.getID(), oldName = oldRealm, newName = clean, note = "天赐国号"
        };
        _countryEvents.Add(item);
        IndexCountryEvent(item);
        _historyRevision++;
        RequestChronicleFlush();
        return true;
    }

    public static bool TryBestowClanSurname(Clan clan, string surname, out string error)
    {
        error = "heavenly_pen_unavailable";
        if (!HeavenlyPenAvailable) return false;
        error = "heavenly_pen_target_changed";
        if (clan == null || clan.data == null || clan.isRekt() || World.world?.clans?.get(clan.getID()) != clan
            || FindClan(clan.getID())?.ended == true) return false;
        if (!HeavenlyPenCore.ValidateName(surname, 2, out string clean, out error)) return false;
        clan.data.get(DataS.clan_surname, out string oldSurname, "");
        if (string.IsNullOrEmpty(oldSurname)) oldSurname = KinUtils.GetClanSurname(clan);
        if (string.IsNullOrEmpty(oldSurname)) oldSurname = FindClan(clan.getID())?.surname ?? string.Empty;
        if (oldSurname == clean) { error = "heavenly_pen_unchanged"; return false; }
        var members = new HashSet<Actor>();
        foreach (Actor actor in clan.units) members.Add(actor);
        foreach (Actor actor in World.world.units.getSimpleList())
            if (actor != null && actor.clan == clan) members.Add(actor);
        string clanName = HeavenlyPenCore.ReplaceClanNameSurname(clan.name, oldSurname, clean);
        ClanRecord record = EnsureClan(clan, GetClanFounderId(clan), GetClanFounderName(clan), false);
        clan.data.set(DataS.clan_surname, clean);
        foreach (Actor actor in members)
        {
            if (actor == null || actor.data == null || actor.clan != clan || actor.isRekt() || !actor.isAlive()) continue;
            actor.data.get(DataS.family_name, out string personalSurname, "");
            string oldName = actor.data.name;
            actor.data.set(DataS.family_name, clean);
            if (string.IsNullOrEmpty(oldName)) actor.getName();
            else actor.data.name = HeavenlyPenCore.ReplaceSurnamePreservingGiven(oldName,
                string.IsNullOrEmpty(personalSurname) ? oldSurname : personalSurname, clean);
            if (_graph.TryGet(actor.data.id, out var node))
            {
                node.name = actor.data.name;
                _graph.Set(node);
            }
        }
        if (clan.name != clanName) clan.setName(clanName, true);
        foreach (Book book in World.world.books)
            if (book != null && !book.isRekt() && book.data.author_clan_id == clan.getID())
                book.data.author_clan_name = clanName;
        record.surname = clean;
        record.NoteName(clanName);
        foreach (CountryRecord country in _countries.Values)
        {
            DynastyRecord dynasty = country.Current();
            if (dynasty == null || dynasty.endedYear >= 0) continue;
            Kingdom kingdom = World.world.kingdoms.get(country.kingdomId);
            if (kingdom != null && kingdom.data != null && kingdom.isAlive() && kingdom.data.royal_clan_id == clan.getID())
                dynasty.houseSurname = clean;
        }
        RecordClanEvent(clan, "HeavenlyClanSurname", -1L, -1L, oldSurname + " → " + clean);
        _historyRevision++;
        RequestChronicleFlush();
        return true;
    }
}
