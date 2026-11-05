#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.debug;

namespace LedgerSim;

/// <summary>
/// 名号与编年的纯逻辑用例。全部直接构造 ReignRecord，不经过游戏对象——
/// 这几条规则（年号唯一、庙号按世系、谥号按事实）本来就不该依赖 World。
/// </summary>
internal static partial class Program
{
    private static void TitlingEraIsUnique(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 500 };

        for (int i = 0; i < 5; i++)
        {
            ReignRecord record = new ReignRecord { seq = i + 1, year = 100 + i * 10, toId = 7000 + i, dynastyGeneration = i + 1 };
            ledger.records.Add(record);
            ReignTitling.Grant(ledger, record, i == 0 ? null : ledger.records[i - 1], record.year);
        }

        HashSet<string> seen = new HashSet<string>();
        for (int i = 0; i < ledger.records.Count; i++)
        {
            string era = ledger.records[i].era;
            Equal(2, era.Length, "era is two characters: " + era);
            Check(seen.Add(era), "era is unique inside the kingdom: " + era);
        }

        // 同一 input 重算必须得到同一个年号：读档不能因为随机源不同而改名
        KingdomLedger replay = new KingdomLedger { kingdomId = 500 };
        ReignRecord first = new ReignRecord { seq = 1, year = 100, toId = 7000, dynastyGeneration = 1 };
        replay.records.Add(first);
        ReignTitling.Grant(replay, first, null, first.year);
        Equal(ledger.records[0].era, first.era, "era generation is deterministic");
    }

    private static void TitlingTempleRules(string folder)
    {
        Equal("太祖", ReignTitling.Temple(new ReignRecord { dynastyGeneration = 1, relation = "首任" }),
            "founder is 太祖");
        Equal("太宗", ReignTitling.Temple(new ReignRecord { dynastyGeneration = 2, relation = "长子" }),
            "second generation is 太宗");
        Equal("中宗", ReignTitling.Temple(new ReignRecord { dynastyGeneration = 5, restored = true }),
            "restoration is 中宗");
        Equal("世宗", ReignTitling.Temple(new ReignRecord { dynastyGeneration = 3, relation = "侄孙" }),
            "first collateral entry is 世宗");
        Equal("仁宗", ReignTitling.Temple(new ReignRecord { dynastyGeneration = 4, relation = "侄孙" }),
            "later collateral entries rotate");
        Equal("高宗", ReignTitling.Temple(new ReignRecord { dynastyGeneration = 4, relation = "长子" }),
            "straight line alternates 世宗/高宗");
    }

    private static void TitlingPosthumousRules(string folder)
    {
        string reason;

        ReignRecord martial = Known(cities: 10, endCities: 12, pop: 100, endPop: 150,
            won: 4, lost: 1, peace: 0, startYear: 100);
        Equal("武", ReignTitling.Posthumous(martial, 130, out reason), "conquest is 武");
        Check(reason.Contains("胜4战"), "reason quotes the war tally: " + reason);

        ReignRecord annex = Known(cities: 10, endCities: 13, pop: 100, endPop: 150,
            won: 4, lost: 1, peace: 0, startYear: 100);
        Equal("襄", ReignTitling.Posthumous(annex, 130, out reason), "conquest plus annexation is 襄");

        ReignRecord expansion = Known(cities: 10, endCities: 14, pop: 100, endPop: 160,
            won: 0, lost: 0, peace: 0, startYear: 100);
        Equal("文", ReignTitling.Posthumous(expansion, 140, out reason), "bloodless expansion is 文");

        ReignRecord defeat = Known(cities: 10, endCities: 9, pop: 100, endPop: 60,
            won: 0, lost: 2, peace: 0, startYear: 100);
        Equal("悼", ReignTitling.Posthumous(defeat, 120, out reason), "defeat and lost cities is 悼");
        Check(reason.Contains("失城1"), "reason quotes the lost cities: " + reason);

        ReignRecord collapse = Known(cities: 10, endCities: 7, pop: 100, endPop: 40,
            won: 0, lost: 0, peace: 1, startYear: 100);
        Equal("哀", ReignTitling.Posthumous(collapse, 120, out reason), "shrinkage is 哀");

        ReignRecord steady = Known(cities: 10, endCities: 10, pop: 100, endPop: 140,
            won: 0, lost: 0, peace: 0, startYear: 100);
        Equal("景", ReignTitling.Posthumous(steady, 150, out reason), "growth without war is 景");

        ReignRecord quiet = Known(cities: 10, endCities: 10, pop: 100, endPop: 140,
            won: 0, lost: 0, peace: 0, startYear: 100);
        Equal("景", ReignTitling.Posthumous(quiet, 103, out reason), "short but peaceful still 景");

        ReignRecord unknown = new ReignRecord { year = 100, statsKnown = false };
        Equal("平", ReignTitling.Posthumous(unknown, 140, out reason), "missing data is 平");
        Check(reason.Contains("失载"), "missing data says so: " + reason);

        ReignRecord idle = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
            won: 0, lost: 0, peace: 0, startYear: 100);
        Equal("殇", ReignTitling.Posthumous(idle, 101, out reason), "short idle reign is 殇");
        Equal("平", ReignTitling.Posthumous(idle, 140, out reason), "long idle reign is 平");
    }

    private static void TitlingGrantWritesBackToPrevious(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 501 };
        ReignRecord first = Known(cities: 10, endCities: 12, pop: 100, endPop: 150,
            won: 4, lost: 1, peace: 0, startYear: 100);
        first.seq = 1;
        first.toId = 8101;
        first.dynastyGeneration = 1;
        ledger.records.Add(first);

        ReignRecord second = new ReignRecord { seq = 2, year = 130, toId = 8102, dynastyGeneration = 2, statsKnown = true };
        ledger.records.Add(second);
        ReignTitling.Grant(ledger, second, first, 130);

        Equal("武", first.posthumous, "outgoing king is judged at handover");
        Check(!string.IsNullOrEmpty(first.posthumousReason), "posthumous reason is stored with the title");
        Equal("太祖" + "武" + "皇帝", first.Regnal, "regnal name reads 太祖武皇帝");
        Check(first.events.Exists(e => e.kind == ReignEvent.TERRITORY), "territory change becomes an event");
        Check(second.events.Exists(e => e.kind == ReignEvent.ACCESSION), "accession becomes an event");
        Check(second.events[0].text.Contains(second.era), "accession event quotes the era");

        // 年号与庙号随存档走
        Equal(second.era, ReignTitling.UsedEras(ledger).Contains(second.era) ? second.era : string.Empty,
            "era is registered in the ledger");
    }

    private static void TitlingWarEventText(string folder)
    {
        ReignRecord record = new ReignRecord { year = 100 };
        ReignTitling.AddWarEvent(record, 105, LineageLedger.WAR_WON, "西羌", 12, 340);
        Equal(1, record.events.Count, "one event per outcome");
        Check(record.events[0].text.Contains("伐西羌"), "win reads as an expedition: " + record.events[0].text);
        Check(record.events[0].text.Contains("我折12"), "losses are quoted: " + record.events[0].text);

        ReignTitling.AddWarEvent(record, 106, LineageLedger.WAR_PEACE, string.Empty, 0, 0);
        Check(record.events[1].text.Contains("邻国"), "unknown opponent falls back: " + record.events[1].text);
    }

    private static ReignRecord Known(int cities, int endCities, int pop, int endPop,
                                     int won, int lost, int peace, int startYear)
    {
        return new ReignRecord
        {
            year = startYear,
            statsKnown = true,
            reignCities = cities,
            endCities = endCities,
            reignPopulation = pop,
            endPopulation = endPop,
            warWon = won,
            warLost = lost,
            warPeace = peace
        };
    }
}
#endif
