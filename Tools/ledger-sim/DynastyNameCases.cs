#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    private static IEnumerable<(string Name, Action<string> Run)> DynastyNameCases()
    {
        yield return ("v1.34：朝代名＝姓＋氏＋国号＋国，同国可历多姓", DynastyNameBuildsHouseRealmName);
        yield return ("v1.34：朝代名退化（无姓／无国号／国号已带国字）", DynastyNameDegrades);
        yield return ("v1.34：篡位切朝但不换国号，同姓继续不切", EpochSplitsOnUsurpation);
    }

    private static void DynastyNameBuildsHouseRealmName(string folder)
    {
        // 宪法 10.8.7：一朝一名，姓＋氏＋国号＋国。
        Equal("刘氏汉国", DynastyName.Build("刘", "汉"), "standard form: house + 氏 + realm + 国");
        Equal("李氏汉国", DynastyName.Build("李", "汉"), "same realm under a new house");
        Equal("张氏汉国", DynastyName.Build("张", "汉"), "a third house over the same state");
        Equal("玄晶氏玄晶国", DynastyName.Build("玄晶", "玄晶"),
            "multi-character house and realm are never truncated");
    }

    private static void DynastyNameDegrades(string folder)
    {
        // 裁决 9：旧档不回填、不推断——没有姓就只回国号。
        Equal("刘氏", DynastyName.Build("刘", ""), "no realm: house only");
        Equal("刘氏", DynastyName.Build("刘", null), "null realm: house only");
        Equal("汉", DynastyName.Build("", "汉"), "legacy save without a house: realm only, never inferred");
        Equal("汉", DynastyName.Build(null, "汉"), "null house: realm only");
        Equal(string.Empty, DynastyName.Build("", ""), "nothing to show: caller falls back to the state name");
        Equal("刘氏汉国", DynastyName.Build("刘", "汉国"), "a realm already ending in 国 is not doubled");
        Equal("刘氏汉国", DynastyName.Build(" 刘 ", " 汉 "), "both sides are trimmed");
        Equal("刘氏", DynastyName.Build("刘", "国"), "a realm that is only the title word leaves the house alone");
    }

    private static void EpochSplitsOnUsurpation(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 1231, name = "汉国" };
        ledger.records.Add(EpochRecord(1, 100, -1L, "太祖", "汉", AccessionKinds.LawfulAccession, 1));
        ledger.records.Add(EpochRecord(2, 130, 1001L, "太宗", "汉", AccessionKinds.LawfulAccession, 2));
        ledger.records.Add(EpochRecord(3, 160, 1002L, "李代", "汉", AccessionKinds.Usurped, 1));
        ledger.records.Add(EpochRecord(4, 180, 1003L, "李二世", "汉", AccessionKinds.LawfulAccession, 2));

        List<DynastyEpoch> epochs = DynastyEpochs.Build(ledger);
        Equal(2, epochs.Count, "usurpation starts a new dynasty (10.8.5)");
        Equal(2, epochs[1].start, "the usurper opens the second dynasty");
        Equal(160, epochs[1].startYear, "the usurpation year is the new dynasty's first year");
        Equal("汉", epochs[1].realm, "the national title does not change on usurpation (10.8.8)");
        Check(!epochs[1].inferred, "an explicit Usurped value is declared, not inferred");

        ledger.records[2].accessionKind = AccessionKinds.LawfulAccession;
        Equal(1, DynastyEpochs.Build(ledger).Count, "without the explicit Usurped value nothing splits the dynasty");
    }
}
#endif
