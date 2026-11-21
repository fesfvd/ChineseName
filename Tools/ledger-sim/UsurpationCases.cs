#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// 宪法 v1.34 / 11.38：篡位（Usurped）只终结本朝，国号与国家不变；
    /// 朝代名（刘氏汉国、李氏汉国）由王室姓与国号现算，旧档无姓退回国号。
    /// 链接的是生产账本源码，不证明 Harmony 挂载与界面。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> UsurpationCases()
    {
        yield return ("v1.34：篡位只亡本朝，国号与国家不变，朝代名随王室改", UsurpationKeepsCountry);
        yield return ("v1.34：篡位之后再合法继承不切朝，朝代名沿用", LawfulContinuesUsurpedDynasty);
        yield return ("v1.34：篡位不是国除，国家仍可后来了结", UsurpationIsNotRemoval);
        yield return ("v1.34：断统分地用自己的史官口径，旧口径不受影响", PartitionSchismNote);
    }

    /// <summary>造一个「刘氏汉国」，返回王国；pYear 为建国年。</summary>
    private static Kingdom UsurpationFounder(out Actor pFirst, int pYear)
    {
        Date.CurrentYear = pYear;
        Kingdom kingdom = MakeKingdom(900);
        kingdom.name = "汉";
        Actor first = Make(9001, "刘太祖", age: 45);
        World.world.units.Add(first);
        LineageLedger.CurrentAccessionKind = AccessionKinds.DynastyFounded;
        LineageLedger.CurrentHouseSurname = "刘";
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, first, false);
        LineageLedger.CurrentAccessionKind = string.Empty;
        LineageLedger.CurrentHouseSurname = string.Empty;
        kingdom.data.kingID = 9001;
        kingdom.king = first;
        World.world.kingdoms.Add(kingdom);
        LineageLedger.RecordCountryFounded(900, "汉", pYear, "始封");
        pFirst = first;
        return kingdom;
    }

    /// <summary>领主以臣夺君：换太祖、换朝代，国号仍是「汉」。</summary>
    private static Kingdom Usurpation(Kingdom pKingdom, int pYear)
    {
        Date.CurrentYear = pYear;
        Actor second = Make(9002, "李太宗", age: 40);
        World.world.units.Add(second);
        LineageLedger.CurrentAccessionKind = AccessionKinds.Usurped;
        LineageLedger.CurrentHouseSurname = "李";
        LineageLedger.RecordAccession(pKingdom, 9001L, "刘太祖", second, false);
        LineageLedger.CurrentAccessionKind = string.Empty;
        LineageLedger.CurrentHouseSurname = string.Empty;
        pKingdom.king = second;
        LineageLedger.RecordCountryDynastyChanged(900, "汉", "汉", pKingdom.name, pYear,
            "篡位：领主继统", CountryEndKind.Usurped, "李");
        return pKingdom;
    }

    private static void UsurpationKeepsCountry(string folder)
    {
        UsurpationFounder(out _, 100);
        Kingdom kingdom = Usurpation(MakeKingdomCopy(900), 150);

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(900, out record), "country record exists");
        Equal(2, record.dynasties.Count, "篡位开新朝，朝表两条");
        Equal(CountryEndKind.Usurped, record.dynasties[0].endKind, "被篡的朝代写 Usurped");
        Equal("刘", record.dynasties[0].houseSurname, "前朝留下王室姓");
        Equal("李", record.dynasties[1].houseSurname, "新朝记下王室姓");
        Check(!record.HasEnded(), "被篡不是亡国");
        Equal(100, record.dynasties[0].foundedYear, "前朝起年不动");
        Equal(150, record.dynasties[0].endedYear, "前朝止于篡位年");

        List<PolityView> polities = LineageLedger.PolitiesOf(900);
        Equal(2, polities.Count, "两朝两政体");
        Equal("汉", polities[0].realm, "国号不随王室改（一）");
        Equal("汉", polities[1].realm, "国号不随王室改（二）");
        Equal("刘氏汉国", polities[0].dynastyName, "前朝朝代名");
        Equal("李氏汉国", polities[1].dynastyName, "新朝朝代名");
        Equal("汉", polities[1].name, "朝代名不污染国号");
    }

    private static void LawfulContinuesUsurpedDynasty(string folder)
    {
        UsurpationFounder(out _, 100);
        Kingdom kingdom = Usurpation(MakeKingdomCopy(900), 150);

        Date.CurrentYear = 170;
        Actor third = Make(9003, "李二世", age: 20);
        World.world.units.Add(third);
        LineageLedger.CurrentAccessionKind = AccessionKinds.LawfulAccession;
        LineageLedger.RecordAccession(kingdom, 9002L, "李太宗", third, false);
        LineageLedger.CurrentAccessionKind = string.Empty;

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(900, out record), "country record exists");
        Equal(2, record.dynasties.Count, "合法继承不切朝");
        Equal("李", record.dynasties[1].houseSurname, "本朝王室姓不被空值覆盖");
        Equal(CountryEndKind.Usurped, record.dynasties[0].endKind, "前朝的 Usurped 保持不变");
        Equal("李氏汉国", LineageLedger.PolitiesOf(900)[1].dynastyName, "朝代名沿用");
    }

    private static void UsurpationIsNotRemoval(string folder)
    {
        UsurpationFounder(out _, 100);
        Usurpation(MakeKingdomCopy(900), 150);

        Date.CurrentYear = 200;
        LineageLedger.RecordCountryEnded(900, "汉", 200, 9002L, "李太宗", 1, 50, true, "末城陷落");

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(900, out record), "country record exists");
        Check(record.HasEnded(), "之后仍可正常亡国");
        Equal(CountryEndKind.Usurped, record.dynasties[0].endKind, "前朝仍是被篡，不改成国除");
        Equal(CountryEndKind.Removed, record.dynasties[1].endKind, "本朝才是国除");
        Equal(2, LineageLedger.PolitiesOf(900).Count, "亡国后两朝都在表里");
    }

    /// <summary>
    /// 宪法 5.7.10：断统分地不是清君侧，法统事件的史官口径由调用方给（pNote 覆盖）；
    /// 不传 pNote 的旧调用仍按 cause 出原文本。
    /// </summary>
    private static void PartitionSchismNote(string folder)
    {
        Kingdom kingdom = MakeKingdom(1399);
        kingdom.name = "汉";
        World.world.kingdoms.Add(kingdom);

        LedgerEvent partition = LineageLedger.RecordSchism(kingdom, 9001L,
            new List<long> { 2L }, new List<long> { 4L }, 0, 0, "国无嗣，断统分地，诸城自立");
        Check(partition != null, "partition schism event is recorded");
        Equal("国无嗣，断统分地，诸城自立", partition.note, "partition wording wins over cause");
        Check(!partition.note.Contains("强藩"), "partition does not claim rival lords: " + partition.note);

        LedgerEvent legacy = LineageLedger.RecordSchism(kingdom, 9001L,
            new List<long> { 2L }, new List<long> { 4L }, 0, 0);
        Equal("国无嗣，强藩争立", legacy.note, "old call keeps the old wording");

        LineageLedger.Save(folder); Reload(folder);
        KingdomLedger loaded; LineageLedger.TryGet(kingdom.getID(), out loaded);
        Equal("国无嗣，断统分地，诸城自立", loaded.ledgerEvents[0].note, "partition note survives load");
    }

    /// <summary>重取同一个王国对象：账本以 kingdomId 记账，不依赖对象引用。</summary>
    private static Kingdom MakeKingdomCopy(long pId)
    {
        Kingdom kingdom = World.world.kingdoms.get(pId);
        if (kingdom == null) throw new InvalidOperationException("missing kingdom " + pId);
        return kingdom;
    }
}
#endif
