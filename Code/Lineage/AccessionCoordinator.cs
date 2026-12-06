using System;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>按 setKing 同步回调协调普通继位和明确改朝的即位结算。</summary>
internal static class AccessionCoordinator
{
    internal static void RecordInstalledKing(Kingdom kingdom, long previousId, string previousName,
        Actor successor, bool fromLoad, bool restorationUprising, Func<Predicate<string>, string> ordinaryName)
    {
        if (LineageLedger.ReadOnly || !LineageLedger.WorldReady || kingdom?.data == null ||
            !KinUtils.IsAvailable(successor)) return;

        AccessionContext context = AccessionContextBridge.Current;
        long kingdomId = kingdom.getID();
        long successorId = successor.data.id;
        bool reform = context.Kind == AccessionKinds.DynastyFounded &&
            IsExtinctionReformCause(context.FoundingCause);
        bool lawful = context.Kind == AccessionKinds.LawfulAccession && context.FoundingCause.Length == 0;
        if (fromLoad || restorationUprising || previousId < 0L ||
            (!lawful && !reform) || context.CoupAttemptId >= 0L ||
            context.MilitarySuccessionId >= 0L || context.MilitaryWithinDynasty ||
            AccessionContextBridge.KingdomId != kingdomId || AccessionContextBridge.ActorId != successorId ||
            kingdom.king?.data?.id != successorId ||
            !LineageLedger.TryGetCountry(kingdomId, out CountryRecord country) ||
            country.restoration != null || country.HasEnded() ||
            country.Current() is not DynastyRecord dynasty ||
            !LineageLedger.TryGetLastRecord(kingdom, out ReignRecord previous) ||
            previous.dynastyIndex != dynasty.index ||
            (previous.toId != previousId && !LineageLedger.IsRepeatAccession(previous, successorId)))
        {
            LineageLedger.RecordAccession(kingdom, previousId, previousName, successor, fromLoad,
                restorationUprising, ordinaryName, context);
            return;
        }

        LineageLedger.CaptureAncestry(successor);
        // 同人复位须有已结束的旧任。重复通知仍保留账本原有的名称观测时机。
        if (previousId == successorId && LineageLedger.IsRepeatAccession(previous, successorId)) return;
        KingdomLedger ledger = LineageLedger.Get(kingdomId, kingdom.name);
        if (LineageLedger.IsRepeatAccession(previous, successorId)) return;

        LineageLedger.FreezeAccessionPredecessor(kingdom, previous);
        int year = context.Year ?? Date.getCurrentYear();
        string newName = reform ? GenerateNewDynastyName(kingdom, country, ordinaryName) : null;
        KinshipResult kinship = LineageLedger.DescribeAccessionKinship(previousId, successorId);
        // 改朝重算世代。法定同朝仍沿用现任谱系的世代口径。
        bool resetGeneration = reform || (kinship.known && !kinship.related);
        ReignRecord record = LineageLedger.CreateAccessionRecord(kingdom, ledger, previous, previousId,
            previousName, successor, year, context, kinship, resetGeneration, newName);
        if (reform)
        {
            LineageLedger.RecordFoundedDynastyAccession(ledger, country, dynasty, record, kingdom.name, newName,
                context.HouseSurname, context.FoundingCause);
            ApplyNewDynastyName(kingdom, ledger, newName);
        }
        else
        {
            LineageLedger.RecordSameDynastyAccession(ledger, country, dynasty, record, kingdom.name, context.HouseSurname);
        }

        ReignTitling.Grant(ledger, record, previous, record.year);
        if (country.regime == ImperialClaimCore.RegimeEmpire)
            SettleImperialSuccession(kingdom, ledger, country, previous, record, reform, context.FoundingCause);
        LineageLedger.CompleteAccessionFacts(kingdom, ledger, country, record, context, reform, record.realm);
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
        ImperialSystem.OnSuccession(kingdom, country, record.year, foreignExtinction);
    }

    private static bool IsExtinctionReformCause(string cause) =>
        cause == DynastyFoundingCause.LordSuccession || cause == DynastyFoundingCause.SageSuccession ||
        cause == DynastyFoundingCause.PartitionSuccession;
}
