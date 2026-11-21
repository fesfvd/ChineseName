#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// 宪法 v1.36 / 10.8.19：创业＝本朝首任且立朝（国之初代、改朝开国、篡立开朝）。
    /// 篡立者仍进创业池，但不称太祖，自高祖起取；太祖只留给正立之君。
    /// 走生产入口 RecordAccession，链接真实 ReignTitling 与账本，不证明 Harmony 与界面。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> TempleFounderCases()
    {
        yield return ("v1.36：国之初代（首朝首任）按创业发太祖", CountryFirstReignIsFounder);
        yield return ("v1.36：篡立开朝发高祖，不称太祖", UsurperSkipsTaizu);
        yield return ("v1.36：篡立者用掉高祖，太祖仍留给正立之君", UsurperDoesNotConsumeTaizu);
        yield return ("v1.38：正文裁掉开国记录后，中段之君不得祖号", TrimmedFirstReignIsNotFounder);
        yield return ("v1.38：摄政即位不算开朝，不改首任", ProvisionalDoesNotSetFounder);
    }

    /// <summary>
    /// D193 第二条判据（v1.38）：正文按 MAX_RECORDS 裁掉开国记录后，「首朝首任在账本第 0 条」
    /// 会落到中段之君；此时只认「本任即位年＝首朝元年」，不得发祖号。
    /// </summary>
    private static void TrimmedFirstReignIsNotFounder(string folder)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(950);
        kingdom.name = "汉";
        Actor founder = Make(9501, "刘甲", age: 40);
        World.world.units.Add(founder);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, founder, false);
        LineageLedger.RecordCountryFounded(950, "汉", 100, "开国", "刘");
        kingdom.data.kingID = founder.data.id;
        kingdom.king = founder;
        World.world.kingdoms.Add(kingdom);

        Date.CurrentYear = 260;
        Actor heir = Make(9502, "刘乙", age: 40);
        World.world.units.Add(heir);
        LineageLedger.RecordAccession(kingdom, founder.data.id, "刘甲", heir, false);
        kingdom.data.kingID = heir.data.id;
        kingdom.king = heir;

        Check(LineageLedger.TryGet(950, out KingdomLedger ledger), "ledger exists for 950");
        Check(ledger.records.Count == 2, "两条任次都在");
        Equal("太祖", ReignTitling.Temple(ledger, ledger.records[0], null), "夹具：开国者确实是创业");

        // 模拟 Trim 裁掉开国记录：首朝区间从第 0 条起，但第一条已不是开国者。
        ledger.records.RemoveAt(0);
        Equal(1, ledger.records.Count, "只留中段之君的任次");
        string temple = ReignTitling.Temple(ledger, ledger.records[0], null);
        Check(!"太祖".Equals(temple), "裁掉开国记录后仍发太祖 = 判据①单独放行（v1.38 前的老缺陷）：" + temple);
    }

    /// <summary>
    /// 宪法 5.4.2（v1.38）：摄政（Provisional）进入任次但不承统、不开朝，
    /// 不得把 founderId 记到临时执政头上——否则首朝首任是摄政时，真太祖即位也补不上。
    /// </summary>
    private static void ProvisionalDoesNotSetFounder(string folder)
    {
        Date.CurrentYear = 120;
        Kingdom kingdom = MakeKingdom(951);
        kingdom.name = "燕";
        Actor regent = Make(9511, "赵甲", age: 45);
        World.world.units.Add(regent);
        LineageLedger.CurrentAccessionKind = AccessionKinds.Provisional;
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, regent, false);
        LineageLedger.CurrentAccessionKind = string.Empty;
        kingdom.data.kingID = regent.data.id;
        kingdom.king = regent;
        World.world.kingdoms.Add(kingdom);

        Check(LineageLedger.TryGet(951, out KingdomLedger ledger), "ledger exists for 951");
        Check(ledger.records.Count == 1 && ledger.records[0].accessionKind == AccessionKinds.Provisional,
            "首任是摄政");
        Check(LineageLedger.TryGetCountry(951, out CountryRecord country), "country record exists");
        Check(country.dynasties.Count > 0, "摄政不新增朝，也要有当前朝");
        Equal(-1L, country.dynasties[0].founderId, "摄政不改首任，首朝 founderId 仍为 -1");
    }

    private static void CountryFirstReignIsFounder(string folder)
    {
        UsurpedCountry(947, out KingdomLedger ledger, out ReignRecord first, out ReignRecord _);
        Equal("太祖", ReignTitling.Temple(ledger, first, null), "国之初代是创业，身后发太祖");
    }

    private static void UsurperSkipsTaizu(string folder)
    {
        UsurpedCountry(948, out KingdomLedger ledger, out ReignRecord _, out ReignRecord usurper);
        Equal("高祖", ReignTitling.Temple(ledger, usurper, null), "篡立开朝从高祖起取");

        HashSet<string> used = new HashSet<string> { "高祖" };
        Equal("肇祖", ReignTitling.Temple(ledger, usurper, used), "高祖已用则取肇祖，不回头取太祖");
    }

    private static void UsurperDoesNotConsumeTaizu(string folder)
    {
        UsurpedCountry(949, out KingdomLedger ledger, out ReignRecord first, out ReignRecord usurper);
        HashSet<string> used = new HashSet<string> { "高祖" };
        Equal("肇祖", ReignTitling.Temple(ledger, usurper, used), "篡立者用掉的是高祖");
        Check(!used.Contains("太祖"), "太祖仍空着，留给正立之君");
        Equal("太祖", ReignTitling.Temple(ledger, first, used), "正立开国者仍取太祖");
    }

    /// <summary>
    /// 造一国三任：开国（LawfulAccession）→ 篡位（Usurped）→ 嗣君（LawfulAccession）。
    /// 第三人保证第二朝有继任者，避开「草头王」门，只测创业与篡立取字。
    /// </summary>
    private static void UsurpedCountry(long pKingdomId, out KingdomLedger pLedger,
        out ReignRecord pFounder, out ReignRecord pUsurper)
    {
        Date.CurrentYear = 100;
        Kingdom kingdom = MakeKingdom(pKingdomId);
        kingdom.name = "汉";

        Actor founder = Make(pKingdomId * 10 + 1, "刘甲", age: 40);
        World.world.units.Add(founder);
        LineageLedger.RecordAccession(kingdom, -1L, string.Empty, founder, false);
        kingdom.data.kingID = founder.data.id;
        kingdom.king = founder;
        World.world.kingdoms.Add(kingdom);
        LineageLedger.RecordCountryFounded(pKingdomId, "汉", 100, "开国", "刘");

        Date.CurrentYear = 130;
        Actor usurper = Make(pKingdomId * 10 + 2, "李乙", age: 40);
        World.world.units.Add(usurper);
        LineageLedger.CurrentAccessionKind = AccessionKinds.Usurped;
        LineageLedger.RecordAccession(kingdom, founder.data.id, "刘甲", usurper, false);
        LineageLedger.CurrentAccessionKind = string.Empty;
        kingdom.data.kingID = usurper.data.id;
        kingdom.king = usurper;

        Date.CurrentYear = 160;
        Actor heir = Make(pKingdomId * 10 + 3, "李丙", age: 25);
        World.world.units.Add(heir);
        LineageLedger.RecordAccession(kingdom, usurper.data.id, "李乙", heir, false);
        kingdom.data.kingID = heir.data.id;
        kingdom.king = heir;

        Check(LineageLedger.TryGet(pKingdomId, out pLedger), "ledger exists for " + pKingdomId);
        pFounder = pLedger.records[0];
        pUsurper = pLedger.records[1];
    }
}
#endif
