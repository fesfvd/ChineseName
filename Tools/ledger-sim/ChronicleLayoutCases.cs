#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>本纪分层：卷一任内 / 卷二补编 / 普通营建十年聚合。</summary>
    private static IEnumerable<(string Name, Action<string> Run)> ChronicleLayoutCases()
    {
        yield return ("卷一 only keeps in-reign events; 卷二 takes the cross-reign leftovers", LayoutPartitionBySpan);
        yield return ("Ordinary builds aggregate by decade; new city, capital move and temple stay single", LayoutAggregatesOrdinaryBuilds);
        yield return ("Capital move never joins the decade aggregate", LayoutKeepsCapitalMoveSingle);
        yield return ("Legacy build events without tags still keep new city and temple single", LayoutLegacyBuildFallback);
        yield return ("卷二 aggregates ordinary builds and keeps cross-reign war ends", LayoutSupplementAggregates);
        yield return ("A reign with no out-of-span event leaves 卷二 empty", LayoutSupplementEmpty);
        yield return ("A restored king's death sentence appears only once across both volumes", LayoutRestoredDeathNoDuplicate);
        yield return ("ReignTag packs build type without dropping evidence bits", LayoutBuildTypeBits);
    }

    private static void LayoutPartitionBySpan(string folder)
    {
        ReignRecord first = LayoutRecord(1, 10, 30);
        first.events.Add(new ReignEvent(15, ReignEvent.LAW, "任内事。"));
        first.events.Add(new ReignEvent(35, ReignEvent.WAR, "跨任收场。"));

        ReignRecord second = LayoutRecord(2, 40, 60);
        second.events.Add(new ReignEvent(5, ReignEvent.LAW, "即位前事。"));
        second.events.Add(new ReignEvent(45, ReignEvent.LAW, "任内二。"));

        List<ReignRecord> records = new List<ReignRecord> { first, second };

        List<ChronicleEntry> reign = ChronicleLayout.ReignEntries(first, 30);
        Check(LayoutHas(reign, "任内事。"), "the reign section keeps its own event");
        Check(!LayoutHas(reign, "跨任收场。"), "a war end after the reign leaves the reign section");

        List<ChronicleEntry> supplement = ChronicleLayout.SupplementEntries(records, 60, false);
        Check(LayoutHas(supplement, "跨任收场。"), "the supplement takes the cross-reign war end");
        Check(LayoutHas(supplement, "即位前事。"), "the supplement takes an event before the accession");
        Check(!LayoutHas(supplement, "任内事。"), "the supplement does not copy an in-reign event");
        Check(!LayoutHas(supplement, "任内二。"), "the supplement does not copy the second reign");
        Equal(2, supplement.Count, "the supplement holds exactly the two out-of-span events");
    }

    private static void LayoutAggregatesOrdinaryBuilds(string folder)
    {
        ReignRecord record = LayoutRecord(1, 10, 60);
        record.events.Add(LayoutBuild(12, "筑新城甲。", ReignTag.NewCity));
        record.events.Add(LayoutBuild(13, "于乙起神庙。", TempleTag()));
        record.events.Add(LayoutBuild(14, "于乙起市集。", BuildTag(ReignTag.BuildTypeMarket)));
        record.events.Add(LayoutBuild(18, "于丙起码头。", BuildTag(ReignTag.BuildTypeDocks)));
        record.events.Add(LayoutBuild(35, "于丁起市集。", BuildTag(ReignTag.BuildTypeMarket)));
        record.events.Add(LayoutBuild(36, "于戊起神庙。", TempleTag()));

        List<ChronicleEntry> entries = ChronicleLayout.ReignEntries(record, 60);

        Check(LayoutHas(entries, "筑新城甲。"), "a new city stays a single line");
        Check(LayoutHas(entries, "于乙起神庙。"), "a temple stays a single line");
        Check(LayoutHas(entries, "于戊起神庙。"), "a later temple stays a single line too");
        Check(!LayoutHas(entries, "于乙起市集。"), "an ordinary market is folded into the decade");
        Check(!LayoutHas(entries, "于丙起码头。"), "an ordinary dock is folded into the decade");

        ChronicleEntry merged = LayoutFind(entries, "十四年至十八年");
        Check(merged != null, "the decade aggregate carries the year range: " + LayoutText(entries));
        if (merged != null)
        {
            Equal("十四年至十八年，起市集一所、码头一座。", merged.text, "the aggregate counts each building type in Chinese");
            Equal(18, merged.year, "the aggregate is anchored at the last year of the bucket");
            Check(!merged.dated, "the aggregate carries its own date");
        }

        Check(LayoutHas(entries, "于丁起市集。"), "a lone ordinary build in its decade keeps the original sentence");
    }

    private static void LayoutKeepsCapitalMoveSingle(string folder)
    {
        ReignRecord record = LayoutRecord(1, 10, 60);
        record.events.Add(LayoutBuild(14, "自甲迁都乙。", ReignTag.MoveCapital));
        record.events.Add(LayoutBuild(15, "于丙起市集。", BuildTag(ReignTag.BuildTypeMarket)));
        record.events.Add(LayoutBuild(16, "于丁起市集。", BuildTag(ReignTag.BuildTypeMarket)));

        List<ChronicleEntry> entries = ChronicleLayout.ReignEntries(record, 60);
        Check(LayoutHas(entries, "自甲迁都乙。"), "a capital move is never folded into the build aggregate");
        Check(LayoutHas(entries, "十五年至十六年，起市集二所。"), "the ordinary builds still aggregate around it");
    }

    private static void LayoutLegacyBuildFallback(string folder)
    {
        ReignRecord record = LayoutRecord(1, 10, 60);
        record.events.Add(new ReignEvent(12, ReignEvent.BUILD, "筑新城甲。"));
        record.events.Add(new ReignEvent(13, ReignEvent.BUILD, "于乙起神庙。"));
        record.events.Add(new ReignEvent(14, ReignEvent.BUILD, "于丙起市集。"));
        record.events.Add(new ReignEvent(15, ReignEvent.BUILD, "于丁起市集。"));

        List<ChronicleEntry> entries = ChronicleLayout.ReignEntries(record, 60);
        Check(LayoutHas(entries, "筑新城甲。"), "a legacy new-city sentence stays single");
        Check(LayoutHas(entries, "于乙起神庙。"), "a legacy temple sentence stays single");
        Check(LayoutHas(entries, "十四年至十五年，营建凡二所。"),
            "legacy ordinary builds still aggregate without a guessed type: " + LayoutText(entries));
        Check(!LayoutHas(entries, "于丙起市集。"), "the legacy market is folded away");
    }

    private static void LayoutSupplementAggregates(string folder)
    {
        ReignRecord first = LayoutRecord(1, 10, 30);
        first.events.Add(new ReignEvent(35, ReignEvent.BUILD, "于甲起市集。", BuildTag(ReignTag.BuildTypeMarket)));
        first.events.Add(new ReignEvent(38, ReignEvent.BUILD, "于乙起码头。", BuildTag(ReignTag.BuildTypeDocks)));
        first.events.Add(new ReignEvent(40, ReignEvent.WAR, "某役罢，克之。"));

        List<ReignRecord> records = new List<ReignRecord> { first };
        List<ChronicleEntry> entries = ChronicleLayout.SupplementEntries(records, 60, false);

        Check(LayoutHas(entries, "三十五年至三十八年"), "the supplement aggregates its own ordinary builds");
        Check(LayoutHas(entries, "市集一所、码头一座"), "the supplement counts building types");
        Check(LayoutHas(entries, "某役罢，克之。"), "a cross-reign war end stays a dated line");
        Equal(2, entries.Count, "two lines: one aggregate and one war end");
    }

    private static void LayoutSupplementEmpty(string folder)
    {
        ReignRecord record = LayoutRecord(1, 10, 30);
        record.events.Add(new ReignEvent(15, ReignEvent.LAW, "任内事。"));

        List<ChronicleEntry> entries = ChronicleLayout.SupplementEntries(
            new List<ReignRecord> { record }, 30, false);
        Equal(0, entries.Count, "no out-of-span event means an empty supplement");
    }

    private static void LayoutRestoredDeathNoDuplicate(string folder)
    {
        ReignRecord first = LayoutRecord(1, 10, 30);
        first.toId = 6301L;
        first.deathYear = 60;
        first.deathNarrative = "魏武王崩，享年六十。";

        ReignRecord second = LayoutRecord(2, 40, 60);
        second.toId = 6301L;
        second.restored = true;
        second.deathYear = 60;
        second.deathNarrative = "魏武王崩，享年六十。";

        List<ReignRecord> records = new List<ReignRecord> { first, second };
        List<ChronicleEntry> firstReign = ChronicleLayout.ReignEntries(first, 30);
        List<ChronicleEntry> secondReign = ChronicleLayout.ReignEntries(second, 60);
        List<ChronicleEntry> supplement = ChronicleLayout.SupplementEntries(records, 60, false);

        Check(!LayoutHas(firstReign, "魏武王崩"), "the abdicated reign does not keep the later death");
        Check(LayoutHas(secondReign, "魏武王崩"), "the restored reign keeps the death in its own section");
        Equal(0, supplement.Count, "the same death sentence is not repeated in 卷二");
    }

    private static void LayoutBuildTypeBits(string folder)
    {
        int tag = ReignTag.WithBuildType(
            ReignTag.NewCity | ReignTag.MoveCapital, ReignTag.BuildTypeMarket);

        Equal(ReignTag.BuildTypeMarket, ReignTag.BuildTypeOf(tag), "the build type survives a round trip");
        Check(ReignTag.Has(tag, ReignTag.NewCity), "packing a build type keeps the new-city bit");
        Check(ReignTag.Has(tag, ReignTag.MoveCapital), "packing a build type keeps the capital-move bit");
        Equal("市集", ChronicleEvents.BuildingName(ReignTag.BuildTypeMarket), "the type maps to its Chinese name");
        Equal(ReignTag.BuildTypeTemple, ChronicleEvents.BuildType("type_temple"), "the asset type maps to the temple code");
        Equal(ReignTag.BuildTypeNone, ChronicleEvents.BuildType("type_unknown"), "an unknown asset type stays unclassified");
    }

    // ── 夹具 ──────────────────────────────────────────────────────

    private static ReignRecord LayoutRecord(int pSeq, int pYear, int pEndYear)
    {
        return new ReignRecord
        {
            seq = pSeq,
            year = pYear,
            reignEndYear = pEndYear,
            endKind = "Death",
            toName = "王" + pSeq
        };
    }

    private static ReignEvent LayoutBuild(int pYear, string pText, int pTag)
    {
        return new ReignEvent(pYear, ReignEvent.BUILD, pText, pTag);
    }

    private static int BuildTag(int pType)
    {
        return ReignTag.WithBuildType(ReignTag.None, pType);
    }

    private static int TempleTag()
    {
        return BuildTag(ReignTag.BuildTypeTemple);
    }

    private static bool LayoutHas(List<ChronicleEntry> pEntries, string pNeedle)
    {
        return LayoutFind(pEntries, pNeedle) != null;
    }

    private static ChronicleEntry LayoutFind(List<ChronicleEntry> pEntries, string pNeedle)
    {
        for (int i = 0; i < pEntries.Count; i++)
            if (pEntries[i].text.IndexOf(pNeedle, StringComparison.Ordinal) >= 0) return pEntries[i];
        return null;
    }

    private static string LayoutText(List<ChronicleEntry> pEntries)
    {
        List<string> lines = new List<string>();
        for (int i = 0; i < pEntries.Count; i++) lines.Add(pEntries[i].text);
        return string.Join(" | ", lines.ToArray());
    }
}
#endif
