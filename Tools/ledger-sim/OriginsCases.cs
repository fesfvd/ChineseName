#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// 宪法 v1.35 / 5.5.5、11.39：立国来源（origin）只增不改，旧档空串＝来源失载；
    /// 开国首朝的朝代名取当朝君主之姓（族姓缺失时回退本人姓）。
    /// 链接的是生产账本源码，不证明 Harmony 挂载与界面。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> OriginsCases()
    {
        yield return ("v1.35：开国首朝记下当朝君主之姓，朝代名成刘氏汉国", FoundingTakesKingSurname);
        yield return ("v1.35：立国来源随建国一次写档，重入不改", OriginWrittenOnce);
        yield return ("v1.35：来源与来源国随存档往返保留", OriginSurvivesSaveAndLoad);
        yield return ("v1.35：未设来源的建国记为自立建国，不失载", MissingOriginFallsBackToFounded);
        yield return ("v1.35：并入记 Annexed 事件并指向受主", AnnexedEventPointsAtReceiver);
    }

    private static void FoundingTakesKingSurname(string folder)
    {
        MakeKingdom(940);
        LineageLedger.RecordCountryFounded(940, "汉", 100, "开国", "刘");

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(940, out record), "country record exists");
        Equal("刘", record.Root().houseSurname, "首朝记下王室姓");
        Equal("刘氏汉国", LineageLedger.PolitiesOf(940)[0].dynastyName, "首朝朝代名");
        Equal("汉", LineageLedger.PolitiesOf(940)[0].realm, "国号仍是汉");
    }

    private static void OriginWrittenOnce(string folder)
    {
        MakeKingdom(941);
        LineageLedger.SetPendingOrigin(CountryOrigins.Seceded, 777L);
        LineageLedger.RecordCountryFounded(941, "代", 120, "断统分地，诸侯自立");

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(941, out record), "country record exists");
        Equal(CountryOrigins.Seceded, record.origin, "来源落档");
        Equal(777L, record.originKingdomId, "来源国落档");

        CountryEvent again = LineageLedger.RecordCountryFounded(941, "代", 120, "断统分地，诸侯自立",
            null, CountryOrigins.Founded);
        Check(again == null, "重入不再建国");
        Check(LineageLedger.TryGetCountry(941, out record), "country record still there");
        Equal(CountryOrigins.Seceded, record.origin, "重入不改来源");
        Equal(777L, record.originKingdomId, "重入不改来源国");
    }

    private static void OriginSurvivesSaveAndLoad(string folder)
    {
        MakeKingdom(942);
        LineageLedger.SetPendingOrigin(CountryOrigins.RebellionFounded, 888L);
        LineageLedger.RecordCountryFounded(942, "周", 130, "起兵清君侧，遂立国", "姬");
        LineageLedger.Save(folder);
        Reload(folder);

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(942, out record), "country record after reload");
        Equal(CountryOrigins.RebellionFounded, record.origin, "来源往返保留");
        Equal(888L, record.originKingdomId, "来源国往返保留");
        Equal("姬", record.Root().houseSurname, "首朝姓往返保留");
        Equal("姬氏周国", LineageLedger.PolitiesOf(942)[0].dynastyName, "朝代名往返保留");
    }

    private static void MissingOriginFallsBackToFounded(string folder)
    {
        MakeKingdom(943);
        LineageLedger.ClearPendingOrigin();
        LineageLedger.RecordCountryFounded(943, "卫", 140, "开国");

        CountryRecord record;
        Check(LineageLedger.TryGetCountry(943, out record), "country record exists");
        Equal(CountryOrigins.Founded, record.origin, "缺省自立建国");
        Equal(-1L, record.originKingdomId, "无来源国");
        Equal("自立建国", CountryOrigins.Text(record.origin), "中文名");
    }

    private static void AnnexedEventPointsAtReceiver(string folder)
    {
        MakeKingdom(944);
        MakeKingdom(945);
        LineageLedger.RecordCountryFounded(944, "韩", 150, "开国");
        LineageLedger.RecordCountryAnnexed(944, "韩", 945L, "魏", 400);

        List<CountryEvent> events = CountryEventsOf(944);
        CountryEvent found = null;
        for (int i = 0; i < events.Count; i++)
        {
            if (events[i].kind == CountryEventKind.Annexed) found = events[i];
        }
        Check(found != null, "Annexed event recorded");
        Equal(945L, found.relatedKingdomId, "指向受主");
        Equal("魏", found.relatedKingdomName, "受主国名");
        Equal("韩", found.newName, "原国名");
    }
}
#endif
