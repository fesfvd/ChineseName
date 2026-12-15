using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>宪法 9.5：一次显式复国宣称；空对象表示没有可考宣称，旧档不追认。</summary>
internal sealed class RestorationClaim
{
    public long sourceKingdomId = -1L;
    public int sourceDynastyIndex;
    public int claimedDynastyIndex;
    public long claimantId = -1L;
    public int year = -1;
    public long warId = -1L;
    public int confirmedYear = -1;
    public int resolvedYear = -1;
    public string status = RestorationStatus.Claimed;
    public RestorationNamingSnapshot naming;
    public RestorationSuccessFact success;
    public RestorationHonorFact honor;
}

internal sealed class RestorationSuccessFact
{
    public long actorId = -1L;
    public long reignId = -1L;
    public int year = -1;
    public int reignYear = -1;
    public int seq;
    public string actorName = string.Empty;
    public string era = string.Empty;
    public int templeDecreeMode;
    public string decreedTemple = string.Empty;
}

internal sealed class RestorationHonorFact
{
    public int year = -1;
    public long grantorId = -1L;
    public long grantorReignId = -1L;
    public string grantorName = string.Empty;
    public string recipientName = string.Empty; // 受尊人物 ID 即宣称的 claimantId
    public string rank = string.Empty;
    public string posthumous = string.Empty;
}

/// <summary>v27 起兵命名原始证据。旧档缺此对象时保持失载。</summary>
internal sealed class RestorationNamingSnapshot
{
    public string purposeName = string.Empty;
    public string realm = string.Empty;
    public long originCityId = -1L;
    public string originName = string.Empty;
    public string claimantName = string.Empty;
    public string uprisingName = string.Empty; // v29：游戏内军号；不是法统国号
    public string restoredName = string.Empty; // 起兵时一并冻结的成功后游戏名
    public bool nameTransitionFinalized; // 已处理成功改名，包括保留玩家改名的情形

    internal string PurposeText() => string.IsNullOrWhiteSpace(purposeName)
        ? string.Empty : "本支所图为《" + purposeName + "》。";
}

internal static class RestorationStatus
{
    public const string Claimed = "Claimed";
    public const string Confirmed = "Confirmed";
    public const string Failed = "Failed";
    public const string Peace = "Peace";
    public const string Withdrawn = "Withdrawn";
}

/// <summary>接统关系的只读副本；一项是一条已证实的复国关系，不是另造朝代表。</summary>
internal sealed class RestorationLink
{
    public long kingdomId = -1L;
    public int dynastyIndex;
    public long sourceKingdomId = -1L;
    public int sourceDynastyIndex;
    public long claimantId = -1L;
    public int year = -1;
    public int confirmedYear = -1;
    public string realm = string.Empty;
    public string name = string.Empty;
}

/// <summary>已确认复国的朝段资料，供年表与史书读取，独立于旧统太祖。</summary>
internal sealed class RestorationAccession
{
    internal const string Label = "复国接统";
    internal readonly int year;
    internal readonly long reignId;
    internal readonly string sourceName;
    internal readonly string successorName;
    internal readonly string era;

    internal RestorationAccession(RestorationClaim claim, string sourceName)
    {
        year = claim.confirmedYear;
        this.sourceName = sourceName;
        RestorationSuccessFact success = claim.success;
        bool proven = success != null && success.actorId > 0L && success.reignId >= 0L && success.year == year;
        reignId = proven ? success.reignId : -1L;
        successorName = proven ? success.actorName?.Trim() ?? string.Empty : string.Empty;
        era = proven ? success.era ?? string.Empty : string.Empty;
    }

    internal string SuccessorText() => successorName.Length == 0 ? "接统者失载。"
        : successorName + "接统。" + (era.Length == 0 ? string.Empty : "改元" + era + "。");

    internal string SourceText() => sourceName.Length == 0 ? "所续故朝失载。" : "接续" + sourceName + "故统。";

    internal string DatedText() => (year > 0 ? ChronicleEvents.YearText(year) : "接统年失载")
        + "，" + Label + "。" + SourceText() + SuccessorText();

    internal bool MatchesReign(ReignRecord reign) => reignId >= 0L && reign.reignId == reignId;
}

internal static partial class LineageLedger
{
    internal static bool IsRestorationRoyal(long founderId, long actorId)
    {
        if (actorId == founderId && actorId > 0L) return true;
        return TryGetContext(actorId, out LineageContext context) &&
            RestorationCore.IsRoyal(new GenealogyRepository(_graph), founderId, actorId, context.Descent);
    }

    private static bool IsRestorationRoyal(RestorationClaim claim, DynastyRecord source, long actorId) =>
        actorId == claim.claimantId || source != null && IsRestorationRoyal(source.founderId, actorId);

    private static bool CanWithdrawRestoration(CountryRecord country)
    {
        RestorationClaim claim = country?.restoration;
        return claim != null && !country.HasEnded() &&
            (claim.status == RestorationStatus.Claimed ||
             (claim.status == RestorationStatus.Failed || claim.status == RestorationStatus.Peace) &&
             (country.Current()?.index == claim.claimedDynastyIndex ||
              country.Name() == RestorationDynasty(country, claim.claimedDynastyIndex)?.lastName ||
              country.Name() == claim.naming?.uprisingName));
    }

    private static ReignRecord DisqualifiedRestorationReign(CountryRecord country, DynastyRecord source, int year)
    {
        if (!_kingdoms.TryGetValue(country.kingdomId, out KingdomLedger ledger)) return null;
        RestorationClaim claim = country.restoration;
        foreach (ReignRecord reign in ledger.records)
            if (reign != null && reign.year >= claim.year && reign.year <= year &&
                reign.dynastyIndex == claim.claimedDynastyIndex &&
                reign.accessionKind != AccessionKinds.Provisional &&
                !IsRestorationRoyal(claim, source, reign.toId)) return reign;
        return null;
    }

    internal static bool WithdrawRestoration(Kingdom kingdom, CountryRecord country, Actor king, int year,
        Func<Predicate<string>, string> generateName, out string ordinaryName)
    {
        ordinaryName = null;
        RestorationClaim claim = country?.restoration;
        if (!CanWithdrawRestoration(country) ||
            !KinUtils.IsAvailable(king) || !king.isAlive() || year < claim.year) return false;
        _countries.TryGetValue(claim.sourceKingdomId, out CountryRecord source);
        DynastyRecord former = RestorationDynasty(source, claim.sourceDynastyIndex);
        ReignRecord disqualified = DisqualifiedRestorationReign(country, former, year);
        if (disqualified == null && IsRestorationRoyal(claim, former, king.data.id)) return false;

        bool Accept(string name) => IsOrdinaryRestorationName(name, kingdom.name, claim, source, former);
        try { ordinaryName = generateName != null ? generateName(Accept) : RealmNamer.GenerateName(kingdom, Accept); }
        catch (Exception e) { ModClass.LogWarning("复国撤称生成普通国名失败：" + e.Message); }
        if (!Accept(ordinaryName))
        {
            ordinaryName = RealmName.Fallback + "国";
            while (!Accept(ordinaryName)) ordinaryName = RealmName.Fallback + ordinaryName;
            ModClass.LogWarning("复国撤称未取得可用命名资源，使用后备国名：" + ordinaryName);
        }

        claim.status = RestorationStatus.Withdrawn;
        claim.resolvedYear = year;
        RecordRestorationEvents(country, source, CountryEventKind.RestorationWithdrawn,
            year, (disqualified?.toName ?? king.getName()) + "即位，不能证明出自故朝宗室，撤复国之称");
        _historyRevision++;
        RequestChronicleFlush();
        return true;
    }

    private static bool IsOrdinaryRestorationName(string name, string oldName, RestorationClaim claim,
        CountryRecord source, DynastyRecord former)
    {
        string sourceRealm = former?.realm ?? claim.naming?.realm ?? string.Empty;
        return !string.IsNullOrWhiteSpace(name) && name != oldName &&
            name != former?.firstName && name != former?.lastName &&
            (source?.nameHistory == null || !source.nameHistory.Contains(name)) && RealmName.Derive(name) != sourceRealm &&
            !name.Contains("复" + sourceRealm + "军") && !name.Contains("（复");
    }

    internal static bool IsCoupRealmNameAvailable(CountryRecord country, string oldName, string name)
    {
        if (country?.Current() == null || string.IsNullOrWhiteSpace(name) || name == oldName ||
            RealmName.Derive(name) == country.Current().realm) return false;
        if (!CanWithdrawRestoration(country)) return true;
        RestorationClaim claim = country.restoration;
        _countries.TryGetValue(claim.sourceKingdomId, out CountryRecord source);
        return IsOrdinaryRestorationName(name, oldName, claim, source, RestorationDynasty(source, claim.sourceDynastyIndex));
    }

    // 较早已冻结战果先结案，不让后来登位者否定此前已经完成的复国。
    internal static void SettleEarlierRestorationWar(CountryRecord country, int year)
    {
        RestorationClaim claim = country?.restoration;
        if (claim?.status != RestorationStatus.Claimed || claim.warId < 0L) return;
        WarRecord war = FindWar(claim.warId);
        WarParticipantRecord participant = war?.ParticipantOf(country.kingdomId);
        if (participant == null || !participant.settled || participant.endYear >= year) return;
        SettleRestoration(country.kingdomId, war.id, participant.outcome, participant.endYear,
            !country.HasEnded(), null);
    }

    // 旧档或漏记即位补核。已有任期保留身份、年份与冻结正文，修正尚在任者的朝属。
    internal static bool ReconcileRestorationRuler(Kingdom kingdom, int year,
        Func<Predicate<string>, string> generateName)
    {
        if (ReadOnly || !_world_ready || kingdom?.data == null ||
            !_countries.TryGetValue(kingdom.getID(), out CountryRecord country)) return false;
        SettleEarlierRestorationWar(country, year);
        if (!CanWithdrawRestoration(country)) return false;
        Actor king = kingdom.king;
        if (!KinUtils.IsAvailable(king)) return false;
        if (PolityStateStore.Read(kingdom).IsProvisional ||
            TryGetReigningRecord(kingdom, out ReignRecord current) && current.accessionKind == AccessionKinds.Provisional)
            return false;
        CaptureAncestry(king);
        _countries.TryGetValue(country.restoration.sourceKingdomId, out CountryRecord source);
        DynastyRecord former = RestorationDynasty(source, country.restoration.sourceDynastyIndex);
        if (IsRestorationRoyal(country.restoration, former, king.data.id) &&
            DisqualifiedRestorationReign(country, former, year) == null) return false;
        KingdomLedger ledger = Get(kingdom.getID(), kingdom.name);
        ReignRecord reign = ledger.records.Count == 0 ? null : ledger.records[ledger.records.Count - 1];
        if (reign == null || reign.toId != king.data.id || reign.reignEndYear >= 0)
        {
            AccessionCoordinator.RecordAccession(kingdom, reign?.toId ?? -1L, reign?.toName, king, false,
                false, generateName);
            return country.restoration.status == RestorationStatus.Withdrawn;
        }
        if (!WithdrawRestoration(kingdom, country, king, year, generateName, out string name)) return false;
        DynastyRecord dynasty = country.Current();
        string oldName = kingdom.name;
        bool openedNewDynasty = false;
        if (dynasty?.index == country.restoration.claimedDynastyIndex)
        {
            int boundaryYear = reign.year >= country.restoration.year ? reign.year : year;
            string nextRealm = RealmName.Derive(name);
            CloseCurrentDynasty(country, dynasty.realm, oldName, boundaryYear, CountryEndKind.DynastyFall);
            dynasty.endedByName = reign.toName;
            dynasty.endedNextRealm = nextRealm;
            OpenDynasty(country, nextRealm, name, boundaryYear);
            dynasty = country.Current();
            dynasty.founderId = king.data.id;
            dynasty.founderName = king.getName();
            dynasty.foundingCause = DynastyFoundingCause.RestorationWithdrawal;
            reign.accessionKind = AccessionKinds.DynastyFounded;
            reign.dynastyIndex = dynasty.index;
            reign.dynastyGeneration = 1;
            reign.generationKnown = true;
            RecordCountryEvent(country.kingdomId, CountryEventKind.DynastyChanged, boundaryYear, -1L, -1L,
                null, oldName, name, "补核故朝宗室失位，撤称改朝", pDynastyIndex: dynasty.index);
            openedNewDynasty = true;
        }
        if (dynasty != null) dynasty.realm = RealmName.Derive(name);
        reign.realm = RealmName.Derive(name);
        reign.restorationRole = string.Empty;
        ApplyWithdrawalName(kingdom, name, year, openedNewDynasty);
        return true;
    }

    internal static void ApplyWithdrawalName(Kingdom kingdom, string name, int year, bool resetVanillaHistory = false)
    {
        string oldName = kingdom.name;
        kingdom.data.name = name;
        RecordCountryRenamed(kingdom.getID(), oldName, name, year, "撤复国之称，改用普通国名",
            _countries.TryGetValue(kingdom.getID(), out CountryRecord renamedCountry) ? renamedCountry.Current()?.index ?? -1 : -1);
        if (_kingdoms.TryGetValue(kingdom.getID(), out KingdomLedger ledger)) ledger.name = name;
        if (_countries.TryGetValue(kingdom.getID(), out CountryRecord country) && country.Current()?.founderId > 0L)
            PolityStateStore.Write(kingdom, PolityState.Dynastic(country.Current().founderId));
        if (resetVanillaHistory) RealmNamer.ResetVanillaHistoryForNewDynasty(kingdom);
        else RealmNamer.SyncKingdomArmies(kingdom);
    }

    internal static bool IsRestorationSovereign(long kingdomId, ReignRecord record)
    {
        if (record == null || record.toId <= 0L || record.reignId < 0L || record.dynastyIndex <= 0
            || !TryGetCountry(kingdomId, out CountryRecord country)) return false;
        RestorationClaim claim = country.restoration;
        return claim?.status == RestorationStatus.Confirmed && claim.claimedDynastyIndex == record.dynastyIndex
            && claim.success?.reignId == record.reignId && claim.success.actorId == record.toId
            && claim.success.year == claim.confirmedYear && claim.confirmedYear >= record.year
            && (record.reignEndYear < 0 || claim.confirmedYear <= record.reignEndYear);
    }

    internal static RestorationAccession ReadRestorationAccession(CountryRecord country, int dynastyIndex)
    {
        RestorationClaim claim = country.restoration;
        if (claim == null || claim.status != RestorationStatus.Confirmed ||
            claim.claimedDynastyIndex != dynastyIndex) return null;
        _countries.TryGetValue(claim.sourceKingdomId, out CountryRecord source);
        DynastyRecord former = RestorationDynasty(source, claim.sourceDynastyIndex);
        string name = former?.lastName;
        if (string.IsNullOrWhiteSpace(name)) name = former?.firstName;
        return new RestorationAccession(claim, name ?? string.Empty);
    }

    /// <summary>国除源头冻结一次美术事实；不从实时 UI 反写历史，调用方后续改对象也不改本档。</summary>
    public static bool RecordRestorationBanner(long pKingdomId, RestorationBanner pBanner)
    {
        if (ReadOnly || !_world_ready || pBanner == null ||
            (pBanner.iconId < 0 && pBanner.backgroundId < 0 && pBanner.colorId < 0 &&
             string.IsNullOrEmpty(pBanner.bannerAsset))) return false;
        CountryRecord country;
        if (!_countries.TryGetValue(pKingdomId, out country) || country.banner != null) return false;
        country.banner = new RestorationBanner { iconId = pBanner.iconId, backgroundId = pBanner.backgroundId,
            colorId = pBanner.colorId, bannerAsset = pBanner.bannerAsset ?? string.Empty };
        _historyRevision++;
        RequestChronicleFlush();
        return true;
    }

    /// <summary>只从起兵事务写入；血缘与在世资格由起兵入口证明，账本不按名字推断。</summary>
    public static bool RecordRestorationClaim(long pKingdomId, long pSourceKingdomId,
        int pSourceDynastyIndex, long pClaimantId, int pYear,
        long pOriginCityId = -1L, string pOriginName = null, string pClaimantName = null,
        RestorationCountryNames pCountryNames = null)
    {
        if (ReadOnly || !_world_ready || pKingdomId < 0L || pSourceKingdomId < 0L ||
            pKingdomId == pSourceKingdomId || pClaimantId <= 0L || pYear < 0) return false;
        CountryRecord country;
        CountryRecord source;
        if (!_countries.TryGetValue(pKingdomId, out country) || country.restoration != null ||
            country.HasEnded() || !_countries.TryGetValue(pSourceKingdomId, out source)) return false;
        DynastyRecord old = RestorationDynasty(source, pSourceDynastyIndex);
        DynastyRecord current = country.Current();
        if (current == null || !IsRestorableDynasty(source, old) || pYear < old.endedYear) return false;
        if (pCountryNames != null && !string.Equals(country.Name(), pCountryNames.uprising, StringComparison.Ordinal))
            return false;
        if (!CanRaiseRestorationBanner(pSourceKingdomId, pSourceDynastyIndex, pYear, out _)) return false;

        country.restoration = new RestorationClaim {
            sourceKingdomId = pSourceKingdomId, sourceDynastyIndex = pSourceDynastyIndex,
            claimedDynastyIndex = current.index, claimantId = pClaimantId, year = pYear,
            naming = pOriginCityId >= 0L || pCountryNames != null ? new RestorationNamingSnapshot {
                realm = old.realm, originCityId = pOriginCityId, originName = pOriginName ?? string.Empty,
                claimantName = pClaimantName ?? string.Empty, uprisingName = pCountryNames?.uprising ?? string.Empty,
                restoredName = pCountryNames?.restored ?? string.Empty
            } : null
        };
        if (country.restoration.naming != null)
        {
            current.realm = old.realm;
            if (_kingdoms.TryGetValue(pKingdomId, out KingdomLedger ledger))
                foreach (ReignRecord record in ledger.records)
                    if (record != null && record.dynastyIndex == current.index) record.realm = old.realm;
        }
        RecordRestorationEvents(country, source, CountryEventKind.RestorationClaimed,
            pYear, "宗室起兵，奉故朝以图恢复");
        _historyRevision++;
        RequestChronicleFlush();
        return true;
    }

    /// <summary>真实运行事务的一次性改名。旧档不补名；玩家另定的名字优先，年度重入不覆盖。</summary>
    public static bool TryConfirmRestorationName(long kingdomId, string currentName, int year, out string name)
    {
        name = string.Empty;
        if (ReadOnly || !_world_ready || !_countries.TryGetValue(kingdomId, out CountryRecord country)
            || country.HasEnded()) return false;
        RestorationClaim claim = country.restoration;
        RestorationNamingSnapshot snapshot = claim?.naming;
        if (claim == null || claim.status != RestorationStatus.Confirmed || year < claim.confirmedYear
            || country.Current()?.index != claim.claimedDynastyIndex || snapshot == null
            || snapshot.nameTransitionFinalized || string.IsNullOrEmpty(snapshot.uprisingName)
            || string.IsNullOrEmpty(snapshot.restoredName)) return false;
        bool unchanged = string.Equals(currentName, snapshot.uprisingName, StringComparison.Ordinal);
        snapshot.nameTransitionFinalized = true;
        if (unchanged)
        {
            name = snapshot.restoredName;
            RecordCountryRenamed(kingdomId, snapshot.uprisingName, name, year, "复国成功，军号更为国名");
        }
        _historyRevision++;
        RequestChronicleFlush();
        return unchanged;
    }

    // 新制军号带地点／支序，不能交普通国名剥字。只认有据宣称所绑的故朝及朝次。
    private static bool RestorationClaimRealmIsProven(CountryRecord country, DynastyRecord dynasty)
    {
        RestorationClaim claim = country.restoration;
        RestorationNamingSnapshot snapshot = claim?.naming;
        if (snapshot == null || string.IsNullOrEmpty(snapshot.realm) || claim.claimedDynastyIndex != dynasty.index
            || !_countries.TryGetValue(claim.sourceKingdomId, out CountryRecord source)) return false;
        DynastyRecord former = RestorationDynasty(source, claim.sourceDynastyIndex);
        return IsRestorableDynasty(source, former) && claim.year >= former.endedYear
            && string.Equals(former.realm, snapshot.realm, StringComparison.Ordinal)
            && string.Equals(dynasty.realm, snapshot.realm, StringComparison.Ordinal);
    }

    /// <summary>起兵时首次绑定，合战由现场另行确认。</summary>
    public static bool AttachRestorationWar(long pKingdomId, long pWarId)
    {
        if (ReadOnly || !_world_ready || pWarId < 0L) return false;
        CountryRecord country;
        if (!_countries.TryGetValue(pKingdomId, out country)) return false;
        RestorationClaim claim = country.restoration;
        if (claim == null || claim.status != RestorationStatus.Claimed || claim.warId >= 0L) return false;
        claim.warId = pWarId;
        _historyRevision++;
        RequestChronicleFlush();
        return true;
    }

    internal static void ContinueRestorationWars(War merged, War surviving)
    {
        if (ReadOnly || !_world_ready || merged?.data == null || surviving?.data == null) return;
        WarRecord previous = FindWar(merged.data.id);
        if (previous?.participants == null || previous.winner != WAR_WINNER_MERGED) return;
        bool changed = false;
        foreach (WarParticipantRecord participant in previous.participants)
        {
            if (participant == null || !_countries.TryGetValue(participant.kingdomId, out CountryRecord country)) continue;
            RestorationClaim claim = country.restoration;
            if (claim?.status != RestorationStatus.Claimed || claim.warId != previous.id || country.HasEnded()
                || country.Current()?.index != claim.claimedDynastyIndex
                || !CanContinueRestorationWar(merged, surviving, country.kingdomId)) continue;
            claim.warId = surviving.data.id;
            changed = true;
        }
        if (!changed) return;
        _historyRevision++;
        RequestChronicleFlush();
    }

    internal static bool CanContinueRestorationWar(War merged, War surviving, long kingdomId)
    {
        if (merged?.data == null || surviving?.data == null || merged.data.id < 0 || surviving.data.id < 0
            || merged.data.id == surviving.data.id || !merged.hasEnded() || merged.data.winner != WarWinner.Merged
            || !surviving.isAlive() || surviving.hasEnded()) return false;
        WarRecord previous = FindWar(merged.data.id);
        WarRecord next = FindWar(surviving.data.id);
        if (previous?.ended != true || previous.winner != WAR_WINNER_MERGED || next?.ended != false) return false;
        WarParticipantRecord origin = previous.ParticipantOf(kingdomId);
        WarParticipantRecord remaining = next.ParticipantOf(kingdomId);
        if (origin?.settled != true || origin.outcome >= 0 || remaining?.settled != false) return false;
        if (merged.data.list_attackers?.Contains(kingdomId) != true
            && merged.data.list_defenders?.Contains(kingdomId) != true) return false;
        if (surviving.data.list_attackers?.Contains(kingdomId) == true
            || surviving.data.list_defenders?.Contains(kingdomId) == true) return true;
        return next.totalWar && remaining.source == "WarStart" && next.defenderIds.Contains(kingdomId)
            && World.world.kingdoms.get(kingdomId) != null;
    }

    /// <summary>仅由起兵事务为已绑定本战的未决宣称写一次，不修改战争事实。</summary>
    public static bool RecordRestorationPurpose(long pKingdomId, long pWarId, string pName,
        string pRealm, long pOriginCityId, string pOriginName, string pClaimantName)
    {
        if (ReadOnly || !_world_ready || pWarId < 0L || string.IsNullOrWhiteSpace(pName) ||
            string.IsNullOrWhiteSpace(pRealm) || pName == "NO_NAME") return false;
        if (!_countries.TryGetValue(pKingdomId, out CountryRecord country) || country.HasEnded()) return false;
        RestorationClaim claim = country.restoration;
        if (claim == null || !string.IsNullOrEmpty(claim.naming?.purposeName) || claim.status != RestorationStatus.Claimed ||
            claim.warId != pWarId || country.Current()?.index != claim.claimedDynastyIndex) return false;
        _countries.TryGetValue(claim.sourceKingdomId, out CountryRecord source);
        DynastyRecord dynasty = RestorationDynasty(source, claim.sourceDynastyIndex);
        if (dynasty == null || !string.Equals(dynasty.realm?.Trim(), pRealm, StringComparison.Ordinal)) return false;

        claim.naming ??= new RestorationNamingSnapshot { realm = pRealm,
            originCityId = pOriginCityId, originName = pOriginName ?? string.Empty,
            claimantName = pClaimantName ?? string.Empty };
        claim.naming.purposeName = pName;
        _historyRevision++;
        RequestChronicleFlush();
        return true;
    }

    /// <summary>
    /// 真实逐国战果结算入口；返回本次是否新确认成功。旧国终局与新国阶段起年均不改写。
    /// 未知结果不关闭宣称；和议独立结案，战败/国除/战中改朝不得接统。
    /// </summary>
    public static bool SettleRestoration(long pKingdomId, long pWarId, int pOutcome,
        int pYear, bool pSurvives) =>
        SettleRestoration(pKingdomId, pWarId, pOutcome, pYear, pSurvives, null);

    private static bool SettleRestoration(long pKingdomId, long pWarId, int pOutcome,
        int pYear, bool pSurvives, ReignRecord pSovereign)
    {
        WarParticipantRecord frozen = FindWar(pWarId)?.ParticipantOf(pKingdomId);
        if (frozen != null && frozen.settled)
        {
            pOutcome = frozen.outcome;
            pYear = frozen.endYear;
        }
        if (ReadOnly || !_world_ready || pWarId < 0L || pYear < 0 ||
            (pOutcome != WAR_WON && pOutcome != WAR_LOST && pOutcome != WAR_PEACE)) return false;
        CountryRecord country;
        if (!_countries.TryGetValue(pKingdomId, out country)) return false;
        RestorationClaim claim = country.restoration;
        if (claim == null || claim.status != RestorationStatus.Claimed || claim.warId != pWarId ||
            pYear < claim.year) return false;

        Kingdom live = World.world.kingdoms.get(pKingdomId);
        if (pYear == Date.getCurrentYear() && pSurvives && live != null &&
            ReconcileRestorationRuler(live, pYear, null)) return false;

        CountryRecord source;
        _countries.TryGetValue(claim.sourceKingdomId, out source);
        DynastyRecord old = RestorationDynasty(source, claim.sourceDynastyIndex);
        DynastyRecord claimed = RestorationDynasty(country, claim.claimedDynastyIndex);
        // 已有更晚终局可以证明结战时仍在，不能用今日朝属或亡国状态否定当时的胜利。
        bool historicalSurvival = pYear < Date.getCurrentYear() && claimed != null && claimed.endedYear > pYear;
        bool currentSurvival = pSurvives && !country.HasEnded() && country.Current()?.index == claim.claimedDynastyIndex;
        bool won = pOutcome == WAR_WON && (historicalSurvival || currentSurvival) && claimed != null &&
            (claimed.foundedYear < 0 || claimed.foundedYear <= pYear) &&
            (claimed.endedYear < 0 || claimed.endedYear > pYear) && IsRestorableDynasty(source, old) &&
            DisqualifiedRestorationReign(country, old, pYear) == null;
        claim.resolvedYear = pYear;
        claim.status = won ? RestorationStatus.Confirmed
            : pOutcome == WAR_PEACE ? RestorationStatus.Peace : RestorationStatus.Failed;
        if (won)
        {
            claim.confirmedYear = pYear;
            claimed.founderId = old.founderId;
            claimed.founderName = old.founderName ?? string.Empty;
            claimed.houseSurname = old.houseSurname ?? string.Empty;
            claimed.realm = old.realm;
            ConfirmMandateSuccess(country, pYear);
            RebaseRestorationReigns(country, claimed);
            ReviseRestorationPosthumous(country, source, old, claim, pSovereign, pYear);
            if (pSovereign != null)
            {
                claim.success = new RestorationSuccessFact { year = pYear, reignId = pSovereign.reignId,
                    actorId = pSovereign.toId, actorName = pSovereign.toName, seq = pSovereign.seq,
                    reignYear = pSovereign.year, templeDecreeMode = pSovereign.templeDecreeMode,
                    decreedTemple = pSovereign.decreedTemple };
                KingdomLedger ledger = _kingdoms[pKingdomId];
                ReignTitling.GrantRestorationEra(ledger, pSovereign, pYear);
                if (pSovereign.eraStartYear == pYear) claim.success.era = pSovereign.era;
                GrantRestorationHonor(country, ledger, pSovereign, pYear);
                SettleCoupPosthumousAtAccession(ledger, pSovereign, pYear);
                if (!ReferenceEquals(country, source) && _kingdoms.TryGetValue(source.kingdomId, out KingdomLedger sourceLedger))
                    SettleCoupPosthumousAtAccession(sourceLedger, pSovereign, pYear, old.index);
            }
        }
        RecordRestorationEvents(country, source,
            won ? CountryEventKind.RestorationConfirmed
                : pOutcome == WAR_PEACE ? CountryEventKind.RestorationPeace : CountryEventKind.RestorationFailed,
            pYear, won ? "义军获胜，故统复续"
                : pOutcome == WAR_PEACE ? ChronicleEvents.RestorationPeaceText : "复国未成，故统不续");
        _historyRevision++;
        RequestChronicleFlush();
        return won;
    }

    private static bool RestorationPeaceAt(CountryRecord country, int year)
    {
        WarParticipantRecord participant = country?.restoration == null ? null
            : FindWar(country.restoration.warId)?.ParticipantOf(country.kingdomId);
        return participant != null && participant.settled && participant.endYear == year && participant.outcome == WAR_PEACE;
    }

    internal static string ReadRestorationStatus(CountryRecord country)
    {
        RestorationClaim claim = country.restoration;
        return claim?.status == RestorationStatus.Failed && RestorationPeaceAt(country, claim.resolvedYear)
            ? RestorationStatus.Peace : claim?.status ?? string.Empty;
    }

    // 旧档可能将和议记在 Failed 下。展示按冻结逐国战果派生，不修改原事件或状态。
    internal static CountryEvent ReadRestorationEvent(CountryEvent item)
    {
        if (item?.kind != CountryEventKind.RestorationFailed) return item;
        _countries.TryGetValue(item.kingdomId, out CountryRecord country);
        if (country?.restoration?.sourceKingdomId != item.relatedKingdomId)
            _countries.TryGetValue(item.relatedKingdomId, out country);
        if (country?.restoration == null ||
            country.restoration.sourceKingdomId != (country.kingdomId == item.kingdomId ? item.relatedKingdomId : item.kingdomId) ||
            !RestorationPeaceAt(country, item.year)) return item;
        return new CountryEvent { id = item.id, dynastyIndex = item.dynastyIndex, year = item.year,
            kind = CountryEventKind.RestorationPeace, kingdomId = item.kingdomId,
            relatedKingdomId = item.relatedKingdomId, relatedKingdomName = item.relatedKingdomName,
            cityId = item.cityId, cityName = item.cityName, oldName = item.oldName, newName = item.newName,
            note = ChronicleEvents.RestorationPeaceText };
    }

    // 只在逐国战果刚落账时取现任；年度补结只调用不带现场人物的入口。
    private static void SettleRestorationAtWarEnd(WarRecord war, WarParticipantRecord participant)
    {
        if (participant.outcome < 0 || !_countries.TryGetValue(participant.kingdomId, out CountryRecord country)
            || country.restoration?.warId != war.id || country.restoration.status != RestorationStatus.Claimed) return;
        Kingdom live = World.world.kingdoms.get(participant.kingdomId);
        bool survives = live != null && !live.isRekt() && live.countCities() > 0 && !country.HasEnded();
        ReignRecord sovereign = null;
        if (participant.outcome == WAR_WON && survives && TryGetReigningRecord(live, out ReignRecord record) &&
            record.reignId >= 0L && record.year <= participant.endYear &&
            record.dynastyIndex == country.restoration.claimedDynastyIndex &&
            record.accessionKind != AccessionKinds.Provisional)
            sovereign = record;
        SettleRestoration(country.kingdomId, war.id, participant.outcome, participant.endYear, survives, sovereign);
    }

    internal static string RestorationRole(CountryRecord country, ReignRecord record, bool uprising)
    {
        RestorationClaim claim = country.restoration;
        if (record.accessionKind == AccessionKinds.Provisional)
            return IsUnconfirmedRestorationTerm(claim, record) ? "摄政" : string.Empty;
        if (uprising) return "首领";
        return IsUnconfirmedRestorationTerm(claim, record) ? "继领" : string.Empty;
    }

    private static bool IsUnconfirmedRestorationTerm(RestorationClaim claim, ReignRecord record) =>
        claim != null && (claim.status == RestorationStatus.Claimed || claim.status == RestorationStatus.Failed ||
            claim.status == RestorationStatus.Peace)
        && claim.claimedDynastyIndex == record.dynastyIndex;

    private static void ReviseRestorationPosthumous(CountryRecord country, CountryRecord source, DynastyRecord old,
        RestorationClaim claim, ReignRecord sovereign, int year)
    {
        string issuer = !string.IsNullOrEmpty(sovereign?.toName) ? sovereign.toName : country.Name();
        if (_kingdoms.TryGetValue(country.kingdomId, out KingdomLedger restored))
        {
            ReignTitling.TitleScope scope = ReignTitling.Scope(restored);
            WarParticipantRecord winner = FindWar(claim.warId)?.ParticipantOf(country.kingdomId);
            foreach (ReignRecord reign in restored.records)
            {
                if (reign == null || reign.dynastyIndex != claim.claimedDynastyIndex || !reign.IsRebelLeader
                    || reign.accessionKind == AccessionKinds.Provisional || reign.deathYear < claim.year || reign.deathYear > year) continue;
                PosthumousRevisionInput input = ReignTitling.RevisionSubject(scope, reign, year, issuer);
                input.restorationSucceeded = input.formerLeader = true;
                if (winner != null && winner.settled && winner.outcome == WAR_WON && winner.reignId == reign.reignId)
                    input.subject.warWon = Math.Max(1, input.subject.warWon);
                ApplyPosthumousRevision(reign, PosthumousModelCore.EvaluateRestorationPosthumous(input));
            }
        }

        if (!_kingdoms.TryGetValue(source.kingdomId, out KingdomLedger former)) return;
        var sourceScope = ReignTitling.Scope(former);
        ReignRecord last = former.records.FindLast(r => r != null && r.dynastyIndex == old.index &&
            r.accessionKind != AccessionKinds.Provisional);
        var restoredStages = new HashSet<(long, int)> { (source.kingdomId, old.index) };
        foreach (RestorationLink link in RestorationHistory(source.kingdomId, old.index))
            restoredStages.Add((link.sourceKingdomId, link.sourceDynastyIndex));

        foreach (var stage in restoredStages)
        {
            if (!_kingdoms.TryGetValue(stage.Item1, out KingdomLedger ledger)) continue;
            ReignTitling.TitleScope scope = ReferenceEquals(ledger, former) ? sourceScope : ReignTitling.Scope(ledger);
            foreach (ReignRecord reign in ledger.records)
            {
                if (reign == null || reign.dynastyIndex != stage.Item2 || !reign.posthumousFinalized
                    || reign.deathYear <= 0 || reign.deathYear > year
                    || (!ReferenceEquals(reign, last) && reign.revisedPosthumousKind != 3)) continue;
                PosthumousRevisionInput input = ReignTitling.RevisionSubject(scope, reign, year, issuer);
                input.restorationSucceeded = true;
                input.formerLastRuler = ReferenceEquals(reign, last);
                ApplyPosthumousRevision(reign, PosthumousModelCore.EvaluateRestorationRehabilitate(input));
            }
        }
    }

    private static void SettleCoupPosthumousAfterRestoration(KingdomLedger source, ReignRecord subject, int year)
    {
        if (source == null || World.world?.kingdoms == null) return;
        int position = source.records.IndexOf(subject);
        ReignRecord displaced = position > 0 ? source.records[position - 1] : null;
        if (displaced?.toId != subject.fromId || displaced.dynastyIndex <= 0) return;
        foreach (CountryRecord country in _countries.Values)
        {
            RestorationClaim claim = country.restoration;
            if (country.kingdomId == source.kingdomId || country.HasEnded() || claim == null
                || claim.status != RestorationStatus.Confirmed || claim.confirmedYear > year
                || claim.sourceKingdomId != source.kingdomId || claim.sourceDynastyIndex != displaced.dynastyIndex
                || country.Current()?.index != claim.claimedDynastyIndex) continue;
            Kingdom restoration = World.world.kingdoms.get(country.kingdomId);
            if (!TryGetReigningRecord(restoration, out ReignRecord court)) continue;
            SettleCoupPosthumous(source, subject, court, year);
            if (subject.posthumousFinalized) return;
        }
    }

    internal static void GrantRestorationHonor(CountryRecord country, KingdomLedger ledger, ReignRecord grantor, int year)
    {
        RestorationClaim claim = country.restoration;
        if (claim == null || claim.status != RestorationStatus.Confirmed || claim.honor != null ||
            claim.confirmedYear > year || claim.claimantId == grantor.toId ||
            grantor.dynastyIndex != claim.claimedDynastyIndex || grantor.accessionKind == AccessionKinds.Provisional) return;
        ReignRecord founder = ledger.records.Find(r => r != null && r.toId == claim.claimantId &&
            r.dynastyIndex == claim.claimedDynastyIndex && r.deathYear >= claim.year && r.deathYear <= year);
        bool knownDeath = _graph.TryGet(claim.claimantId, out KinNode person) && !person.alive &&
            person.deathYear >= claim.year && person.deathYear <= year;
        if (founder == null && !knownDeath) return;
        string recipient = claim.naming?.claimantName;
        if (string.IsNullOrWhiteSpace(recipient)) recipient = founder?.toName ?? person.name;
        claim.honor = new RestorationHonorFact { year = year, grantorId = grantor.toId,
            grantorReignId = grantor.reignId, grantorName = grantor.toName, recipientName = recipient ?? string.Empty,
            rank = country.regime == ImperialClaimCore.RegimeEmpire ? "帝" : "王",
            posthumous = founder?.revisedPosthumousKind == 1 ? founder.revisedPosthumous
                : founder?.posthumous ?? string.Empty };
    }

    /// <summary>本朝已确认的接统链，依最早到最近排列；失载或成环不补猜、不改写。</summary>
    public static List<RestorationLink> RestorationHistory(long pKingdomId, int pDynastyIndex = 0)
    {
        var result = new List<RestorationLink>();
        CountryRecord country;
        if (!_countries.TryGetValue(pKingdomId, out country)) return result;
        DynastyRecord current = pDynastyIndex > 0 ? RestorationDynasty(country, pDynastyIndex) : country.Current();
        if (current == null) return result;
        int dynastyIndex = current.index;
        var visited = new HashSet<string>();
        while (country != null)
        {
            string key = country.kingdomId + "|" + dynastyIndex;
            if (!visited.Add(key)) return new List<RestorationLink>();
            RestorationClaim claim = country.restoration;
            if (claim == null || claim.status != RestorationStatus.Confirmed ||
                claim.claimedDynastyIndex != dynastyIndex) break;
            CountryRecord source;
            if (!_countries.TryGetValue(claim.sourceKingdomId, out source)) return new List<RestorationLink>();
            DynastyRecord old = RestorationDynasty(source, claim.sourceDynastyIndex);
            DynastyRecord restored = RestorationDynasty(country, dynastyIndex);
            if (old == null || restored == null) return new List<RestorationLink>();
            result.Add(new RestorationLink { kingdomId = country.kingdomId, dynastyIndex = dynastyIndex,
                sourceKingdomId = claim.sourceKingdomId, sourceDynastyIndex = claim.sourceDynastyIndex,
                claimantId = claim.claimantId, year = claim.year, confirmedYear = claim.confirmedYear,
                realm = restored.realm ?? string.Empty,
                name = !string.IsNullOrEmpty(restored.lastName) ? restored.lastName : restored.firstName ?? string.Empty });
            country = source;
            dynastyIndex = claim.sourceDynastyIndex;
        }
        result.Reverse();
        return result;
    }

    public static string RestorationLabel(long pKingdomId)
    {
        int count = RestorationHistory(pKingdomId).Count;
        return count == 0 ? string.Empty : ChronicleEvents.CountText(count + 1) + "兴";
    }

    internal static bool IsRestorableDynasty(CountryRecord country, DynastyRecord dynasty) =>
        country != null && dynasty != null && dynasty.index > 0 && dynasty.founderId > 0L &&
        dynasty.endedYear >= 0 && !string.IsNullOrEmpty(dynasty.realm) &&
        HasRestorationTerminalKind(dynasty);

    private static bool HasRestorationTerminalKind(DynastyRecord dynasty) =>
        dynasty?.endKind == CountryEndKind.Removed || dynasty?.endKind == CountryEndKind.Usurped;

    internal static DynastyRecord RestorationDynasty(CountryRecord pCountry, int pIndex)
    {
        if (pCountry == null || pCountry.dynasties == null || pIndex <= 0) return null;
        foreach (DynastyRecord dynasty in pCountry.dynasties)
            if (dynasty != null && dynasty.index == pIndex) return dynasty;
        return null;
    }

    /// <summary>成功接统只校正本国所绑定朝次的称号与世代，不重写原国或冻结纪事。</summary>
    private static void RebaseRestorationReigns(CountryRecord pCountry, DynastyRecord pDynasty)
    {
        KingdomLedger ledger;
        if (!_kingdoms.TryGetValue(pCountry.kingdomId, out ledger) || ledger.records == null) return;
        var repository = new GenealogyRepository(_graph);
        foreach (ReignRecord record in ledger.records)
            if (record != null && record.dynastyIndex == pDynasty.index)
                ApplyRestoredReignIdentity(record, pDynasty, repository);
    }

    internal static void ApplyRestoredReignIdentity(ReignRecord pRecord, DynastyRecord pDynasty,
        GenealogyRepository pRepository)
    {
        pRecord.realm = pDynasty.realm ?? string.Empty;
        if (pRecord.toId == pDynasty.founderId && pRecord.toId > 0L)
        {
            pRecord.dynastyGeneration = 1;
            pRecord.generationKnown = true;
            return;
        }
        LineageContext context;
        if (!TryGetContext(pRecord.toId, out context))
        {
            pRecord.generationKnown = false;
            return;
        }
        GenealogyProof proof = pRepository.Prove(pDynasty.founderId, pRecord.toId, context.Descent);
        pRecord.generationKnown = proof.Kind == RelationKind.Direct && proof.DownDepth > 0;
        if (pRecord.generationKnown) pRecord.dynastyGeneration = proof.DownDepth + 1;
    }

    internal static bool RestorationRealmIsProven(CountryRecord pCountry, DynastyRecord pDynasty)
    {
        RestorationClaim claim = pCountry.restoration;
        if (claim == null || claim.status != RestorationStatus.Confirmed || claim.warId < 0L ||
            claim.confirmedYear < claim.year || claim.claimedDynastyIndex != pDynasty.index ||
            claim.sourceKingdomId == pCountry.kingdomId) return false;
        CountryRecord source;
        if (!_countries.TryGetValue(claim.sourceKingdomId, out source)) return false;
        DynastyRecord old = RestorationDynasty(source, claim.sourceDynastyIndex);
        return IsRestorableDynasty(source, old) && old.founderId == pDynasty.founderId &&
            (string.Equals(old.realm, pDynasty.realm, StringComparison.Ordinal) ||
             RealmWasDecreed(pCountry.kingdomId, pDynasty.index));
    }

    private static void RecordRestorationEvents(CountryRecord pCountry, CountryRecord pSource,
        string pKind, int pYear, string pNote)
    {
        if (pCountry == null) return;
        RestorationClaim claim = pCountry.restoration;
        DynastyRecord claimed = RestorationDynasty(pCountry, claim.claimedDynastyIndex);
        DynastyRecord source = RestorationDynasty(pSource, claim.sourceDynastyIndex);
        string countryName = claimed?.lastName ?? pCountry.Name();
        string sourceName = source?.lastName ?? pSource?.Name() ?? string.Empty;
        long sourceId = pSource == null ? pCountry.restoration.sourceKingdomId : pSource.kingdomId;
        RecordCountryEvent(pCountry.kingdomId, pKind, pYear, sourceId, -1L, null, null,
            countryName, pNote, sourceName, claim.claimedDynastyIndex);
        if (pSource != null)
            RecordCountryEvent(pSource.kingdomId, pKind, pYear, pCountry.kingdomId, -1L, null, null,
                sourceName, pNote, countryName, claim.sourceDynastyIndex);
    }
}
