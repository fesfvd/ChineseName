using System;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>统一组织同步立君回调与显式补核、谋位、军事继统的即位结算。</summary>
internal static class AccessionCoordinator
{
    internal static void RecordInstalledKing(Kingdom kingdom, long previousId, string previousName,
        Actor successor, bool fromLoad, bool restorationUprising, Func<Predicate<string>, string> ordinaryName)
    {
        RecordAccession(kingdom, previousId, previousName, successor, fromLoad, restorationUprising,
            ordinaryName, AccessionContextBridge.Current);
    }

    internal static void RecordAccession(Kingdom pKingdom, long pPrevId, string pPrevName,
        Actor pNewKing, bool pFromLoad, bool pRestorationUprising = false,
        Func<Predicate<string>, string> pRestorationOrdinaryName = null, AccessionContext pContext = null)
    {
        Kingdom kingdom = pKingdom;
        long previousId = pPrevId;
        string previousName = pPrevName;
        Actor successor = pNewKing;
        bool fromLoad = pFromLoad;
        bool restorationUprising = pRestorationUprising;
        Func<Predicate<string>, string> restorationOrdinaryName = pRestorationOrdinaryName;
        AccessionContext context = pContext ?? AccessionContextBridge.Current;
        if (LineageLedger.ReadOnly || !LineageLedger.WorldReady || kingdom?.data == null ||
            !KinUtils.IsAvailable(successor)) return;

        LineageLedger.CaptureAncestry(successor);
        // 读档时只补谱系快照；不把已存在的在位君主再记成一次交接。
        if (fromLoad || CivilUprisingSystem.IsMilitarySide(kingdom, successor)) return;

        long successorId = successor.data.id;
        if (previousId == successorId)
        {
            if (!LineageLedger.TryGetLastRecord(kingdom, out ReignRecord sameActor) ||
                sameActor.toId != successorId || sameActor.reignEndYear < 0) return;
        }

        long kingdomId = kingdom.getID();
        KingdomLedger ledger = LineageLedger.Get(kingdomId, kingdom.name);
        ReignRecord previous = ledger.records.Count > 0 ? ledger.records[ledger.records.Count - 1] : null;

        if (LineageLedger.TryGetCountry(kingdomId, out CountryRecord observedCountry))
            LineageLedger.SettleEarlierRestorationWar(observedCountry, Date.getCurrentYear());

        if (LineageLedger.IsRepeatAccession(previous, successorId)) return;
        LineageLedger.FreezeAccessionPredecessor(kingdom, previous);

        int accessionYear = context.Year ?? Date.getCurrentYear();
        LineageLedger.TryGetCountry(kingdomId, out CountryRecord existingCountry);
        string ordinaryName = null;
        string frozenMilitaryName = context.MilitarySuccessionId >= 0L ? context.FrozenName : null;
        Func<Predicate<string>, string> ordinaryGenerator = !string.IsNullOrEmpty(frozenMilitaryName)
            ? accept => accept(frozenMilitaryName) ? frozenMilitaryName
                : throw new InvalidOperationException("地方争位冻结国号不符合现行复国撤称规则")
            : context.CoupAttemptId >= 0L
            ? accept => accept(context.FrozenName) ? context.FrozenName
                : throw new InvalidOperationException("主动谋位冻结国号不符合现行复国撤称规则")
            : restorationOrdinaryName;
        bool withdrew = context.Kind != AccessionKinds.Provisional &&
            LineageLedger.WithdrawRestoration(kingdom, existingCountry, successor, accessionYear,
                ordinaryGenerator, out ordinaryName);
        string foundingCause = context.FoundingCause;
        if (withdrew && foundingCause != DynastyFoundingCause.CoupUsurpation)
            foundingCause = DynastyFoundingCause.RestorationWithdrawal;
        string newDynastyName = withdrew ? ordinaryName
            : context.CoupAttemptId >= 0L && foundingCause == DynastyFoundingCause.CoupUsurpation ? context.FrozenName
            : !string.IsNullOrEmpty(foundingCause)
                ? GenerateNewDynastyName(kingdom, existingCountry, ordinaryGenerator)
                : null;
        KinshipResult kinship = LineageLedger.DescribeAccessionKinship(previousId, successorId);

        // 改朝：前任存在、亲缘证据完整且无共同祖先；同宗旁支仍属一朝。
        bool startsNewDynasty = previous != null && previousId >= 0L && kinship.known && !kinship.related;
        if (withdrew || AccessionKinds.StartsDynasty(context.Kind)) startsNewDynasty = true;
        if (context.Kind == AccessionKinds.Provisional || context.Kind == AccessionKinds.CoupWithinDynasty ||
            context.MilitaryWithinDynasty) startsNewDynasty = false;

        ReignRecord record = LineageLedger.CreateAccessionRecord(kingdom, ledger, previous, previousId,
            previousName, successor, accessionYear, context, kinship, startsNewDynasty, newDynastyName);
        string realm = record.realm;
        record.accessionKind = withdrew && context.Kind != AccessionKinds.CoupFoundedDynasty
            ? AccessionKinds.DynastyFounded
            : !string.IsNullOrEmpty(context.Kind)
                ? context.Kind
                : (startsNewDynasty ? AccessionKinds.DynastyFounded : AccessionKinds.LawfulAccession);
        bool isReform = AccessionKinds.StartsDynasty(record.accessionKind);

        CountryRecord country = LineageLedger.EnsureCountry(kingdomId, kingdom.name, record.year);
        DynastyRecord dynasty = country.Current();
        string houseSurname = context.HouseSurname ?? string.Empty;
        if (isReform && (previous != null || withdrew || !string.IsNullOrEmpty(foundingCause)))
            dynasty = LineageLedger.OpenAccessionDynasty(country, dynasty, record, newDynastyName,
                houseSurname, foundingCause);
        if (dynasty != null)
        {
            bool provisional = record.accessionKind == AccessionKinds.Provisional;
            LineageLedger.AssignAccessionDynasty(record, dynasty, houseSurname, isReform,
                recordFounder: !provisional && (isReform || previous == null));
            if (isReform && newDynastyName == null) record.realm = string.Empty;
            if (LineageLedger.RestorationRealmIsProven(country, dynasty))
                LineageLedger.ApplyRestoredReignIdentity(record, dynasty,
                    new GenealogyRepository(LineageLedger.Graph));
        }
        record.restorationRole = LineageLedger.RestorationRole(country, record, restorationUprising);
        LineageLedger.AppendAccessionRecord(ledger, record);
        if (withdrew)
        {
            string oldName = kingdom.name;
            LineageLedger.ApplyWithdrawalName(kingdom, ordinaryName, accessionYear, resetVanillaHistory: true);
            if (!AccessionKinds.StartsDynasty(context.Kind))
                LineageLedger.RecordCountryDynastyChanged(kingdomId, null, oldName, ordinaryName, accessionYear,
                    "故朝宗室失位，撤称改朝", CountryEndKind.DynastyFall, houseSurname);
        }
        else if (newDynastyName != null && context.CoupAttemptId < 0L)
            ApplyNewDynastyName(kingdom, ledger, newDynastyName);

        ReignTitling.Grant(ledger, record, previous, record.year);
        if (previous != null && previous.posthumousFinalized &&
            AccessionKinds.EndsDynastyByUsurpation(record.accessionKind))
            LineageLedger.ReviseUsurpedPredecessor(ReignTitling.Scope(ledger), previous, record);
        if (record.accessionKind != AccessionKinds.Provisional && country.regime == ImperialClaimCore.RegimeEmpire)
            SettleImperialSuccession(kingdom, ledger, country, previous, record, isReform, foundingCause);
        LineageLedger.GrantRestorationHonor(country, ledger, record, record.year);
        LineageLedger.CompleteAccessionFacts(kingdom, ledger, country, record, context, isReform, realm);
    }

    internal static string GenerateNewDynastyName(Kingdom kingdom, CountryRecord country,
        Func<Predicate<string>, string> generateName)
    {
        string oldName = kingdom.name;
        string oldRealm = RealmName.Derive(oldName);
        bool Accept(string candidate) => !string.IsNullOrWhiteSpace(candidate) && RealmName.Derive(candidate) != oldRealm &&
            (country?.Current() == null || LineageLedger.IsCoupRealmNameAvailable(country, oldName, candidate));
        try
        {
            string name = generateName != null ? generateName(Accept) : RealmNamer.GenerateName(kingdom, Accept);
            if (Accept(name)) return name;
        }
        catch (Exception error) { ModClass.LogWarning("改朝生成国名失败：" + error.Message); }

        string fallback = RealmName.Fallback + "国";
        while (!Accept(fallback)) fallback = RealmName.Fallback + fallback;
        ModClass.LogWarning("改朝未取得可用命名资源，使用后备国名：" + fallback);
        return fallback;
    }

    internal static void ApplyNewDynastyName(Kingdom kingdom, KingdomLedger ledger, string name)
    {
        kingdom.setName(name, false);
        ledger.name = name;
        RealmNamer.ResetVanillaHistoryForNewDynasty(kingdom);
    }

    internal static void SettleImperialSuccession(Kingdom kingdom, KingdomLedger ledger, CountryRecord country,
        ReignRecord previous, ReignRecord record, bool reform, string foundingCause)
    {
        ReignRecord outgoing = previous;
        for (int i = ledger.records.Count - 3; outgoing?.accessionKind == AccessionKinds.Provisional && i >= 0; i--)
            outgoing = ledger.records[i];
        bool foreignExtinction = reform && outgoing?.deathForeignWarId >= 0L &&
            outgoing.dynastyIndex > 0 && outgoing.dynastyIndex != record.dynastyIndex &&
            IsExtinctionReformCause(foundingCause);
        string vacancyReason = !reform ? null
            : foundingCause == DynastyFoundingCause.PartitionSuccession ? "partitioned"
            : foreignExtinction ? ImperialSystem.ForeignWarExtinction : ImperialSystem.DynastyChanged;
        ImperialSystem.OnSuccession(kingdom, country, record.year, vacancyReason);
    }

    private static bool IsExtinctionReformCause(string cause) =>
        cause == DynastyFoundingCause.LordSuccession || cause == DynastyFoundingCause.SageSuccession ||
        cause == DynastyFoundingCause.PartitionSuccession;
}
