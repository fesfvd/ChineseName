#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    private static void RealmNameFromNames(string folder)
    {
        // 国号 = 国名剥掉政权通名。不截断：吐谷浑、吐火罗都是真实存在的多字国号。
        Equal("琉璃甸", RealmName.FromName("琉璃甸国"), "国 is a title tail");
        Equal("金狼庭", RealmName.FromName("金狼庭国"), "no truncation: the proper name keeps its full form");
        Equal("玄鹰部", RealmName.FromName("玄鹰部国"), "部 is part of the generated name, not a title");
        Equal("黑水靺鞨", RealmName.FromName("黑水靺鞨国"), "long names are not cut to two characters");
        Equal("辉焰", RealmName.FromName("辉焰联邦"), "federal titles are stripped too");
        Equal("青羌", RealmName.FromName("青羌都护府"), "protectorate is a title tail");
        Equal("齐", RealmName.FromName("齐朝"), "a single-character realm name stays single");
        Equal("大唐", RealmName.FromName("大唐国"), "the leading 大 is kept: 大唐 is how the histories read it");
        Equal("天池灵境", RealmName.FromName("天池灵境"), "a name without a title tail is used as is");
        Equal("长安", RealmName.FromName("长安"), "a place name is already a realm name");
        Equal("九霄剑宗", RealmName.FromName("九霄剑宗"), "sect-style names carry no title tail to strip");
        // 邦是新表里的政权通名：碧溪邦、青羌邦国都要剥。金狼庭/玄鹰部不剥，
        // 因为庭/部是国名内部的专名成分，不在通名表里。
        Equal("碧溪", RealmName.FromName("碧溪邦"), "邦 is a polity tail in the current table");
        Equal("青羌", RealmName.FromName("青羌邦国"), "inner 邦 and outer 国 both strip in two rounds");
        Equal("秦", RealmName.FromName("秦王国"), "a two-round title tail still reduces to the proper name");
        Equal("乌秅", RealmName.FromName("乌秅国"), "the real save's names reduce cleanly");
        Equal("乌贪訾离", RealmName.FromName("乌贪訾离国"), "four-character proper names survive intact");
        Equal("吐火罗", RealmName.FromName("吐火罗国"), "吐火罗 is a real realm name, not a truncation");

        // 本轮补的政权通名：西幻诸族、人类全名库、组合件。每一条都是 save10
        // 里真实出现过的国名或后缀库条目（国号==国名的 51 处由此归零）。
        Equal("苍穹", RealmName.FromName("苍穹联盟"), "联盟 is a polity tail");
        Equal("炼石", RealmName.FromName("炼石军团"), "军团 is a polity tail");
        Equal("钢焰之心", RealmName.FromName("钢焰之心部族"), "部族 is a polity tail");
        Equal("烈石", RealmName.FromName("烈石氏族"), "氏族 is a polity tail");
        Equal("霜羽", RealmName.FromName("霜羽长老会"), "长老会 is a polity tail");
        Equal("幽光", RealmName.FromName("幽光王庭"), "王庭 is a polity tail");
        Equal("星辉", RealmName.FromName("星辉之环"), "之环 is a polity tail");
        Equal("绿荫", RealmName.FromName("绿荫共和国"), "共和国 must beat the single 国 tail");
        Equal("原火", RealmName.FromName("原火教团"), "教团 is embedded in the human full-name library");
        Equal("圣焰", RealmName.FromName("圣焰教廷"), "教廷 is embedded in the human full-name library");
        Equal("天穹", RealmName.FromName("天穹议会"), "议会 is a polity tail");
        Equal("荒碑", RealmName.FromName("荒碑十字盟"), "十字盟 beats the single 盟 tail");
        Equal("锈冠", RealmName.FromName("锈冠枢机领"), "枢机领 beats the single 领 tail");
        Equal("白垩", RealmName.FromName("白垩圣约城"), "圣约城 is a polity tail");
        Equal("断剑", RealmName.FromName("断剑誓约国"), "誓约国 beats the single 国 tail");
        Equal("圣誓", RealmName.FromName("圣誓铁骑盟"), "铁骑盟 beats the single 盟 tail");

        // Keep：地名/专名不能被单字通名误剥。
        Equal("矮人深境", RealmName.FromName("矮人深境"), "深境 is a place name, not a polity tail");
        Equal("中国", RealmName.FromName("中国"), "中国 is a proper name, not 中 + 国");
        Equal("天朝", RealmName.FromName("天朝"), "天朝 is a proper name, not 天 + 朝");

        // 未来三族：表项先分类，词库落地后检查器确认命中。
        Equal("阿拔斯", RealmName.FromName("阿拔斯哈里发国"), "caliphate tail");
        Equal("塞尔柱", RealmName.FromName("塞尔柱苏丹国"), "sultanate tail");
        Equal("蒙古", RealmName.FromName("蒙古汗国"), "khanate tail");
        Equal("诺曼底", RealmName.FromName("诺曼底公国"), "duchy tail");
        Equal("条顿", RealmName.FromName("条顿骑士团"), "order tail");

        // 写实素材国名后缀库：整词后缀必须压过「国/邦/酋长国」这类短尾，
        // 否则国号会留下「联合」「伊斯兰」「民众」「自由」等形容词残片。
        Equal("阿拉伯", RealmName.FromName("阿拉伯联合酋长国"), "compound emirate tail");
        Equal("阿富汗", RealmName.FromName("阿富汗伊斯兰酋长国"), "islamic emirate tail");
        Equal("伊朗", RealmName.FromName("伊朗伊斯兰共和国"), "islamic republic tail");
        Equal("波斯", RealmName.FromName("波斯万王之王国"), "king-of-kings tail");
        Equal("尼德兰", RealmName.FromName("尼德兰联合省"), "united provinces tail");
        Equal("罗马", RealmName.FromName("罗马崇高国"), "sublime state tail");
        Equal("呼罗珊", RealmName.FromName("呼罗珊守卫疆域"), "guardian domain tail");
        Equal("利比亚", RealmName.FromName("利比亚民众国"), "jamahiriya tail");
        Equal("德意志", RealmName.FromName("德意志民族国"), "national state tail");
        Equal("乌克兰", RealmName.FromName("乌克兰独立国"), "independent state tail");
        Equal("梵蒂冈", RealmName.FromName("梵蒂冈教国"), "papal state tail");
        Equal("罗马", RealmName.FromName("罗马教区"), "diocese tail");
        Equal("科隆", RealmName.FromName("科隆采邑教区"), "prince-bishopric tail");
        Equal("爱尔兰", RealmName.FromName("爱尔兰自由邦"), "free state tail");
        Equal("罗马", RealmName.FromName("罗马元老院"), "senate tail");
        Equal("钦察", RealmName.FromName("钦察汗帐"), "khan's camp tail");
        Equal("突厥", RealmName.FromName("突厥汗庭"), "khan's court tail");
        Equal("契丹", RealmName.FromName("契丹王帐"), "royal camp tail");
        Equal("蒙古", RealmName.FromName("蒙古忽里勒台"), "kurultai tail");
        Equal("草原", RealmName.FromName("草原那达慕"), "naadam tail");
        Equal("沙俄", RealmName.FromName("沙俄专制国"), "autocratic state tail");

        // 运行时表必须按长度倒序，否则共和国会先命中「国」。
        for (int i = 1; i < RealmName.StripSuffixes.Length; i++)
        {
            Check(RealmName.StripSuffixes[i - 1].Length >= RealmName.StripSuffixes[i].Length,
                "strip suffixes are longest-first at index " + i + ": "
                + RealmName.StripSuffixes[i - 1] + " then " + RealmName.StripSuffixes[i]);
        }

        Equal(string.Empty, RealmName.FromName(null), "null is not a name");
        Equal(string.Empty, RealmName.FromName("   "), "blank is not a name");
        Equal("唐", RealmName.FromName("  唐  "), "surrounding blanks are trimmed");

        // 国号只从国名来：不看都城、不看族姓。
        Equal("琉璃甸", RealmName.Derive("琉璃甸国"), "the realm comes from the kingdom name");
        Equal("乌秅", RealmName.Derive("乌秅国"), "and follows that name alone");
        Equal(RealmName.Fallback, RealmName.Derive(null), "nothing left: 新");
        Equal(RealmName.Fallback, RealmName.Derive("   "), "blank is nothing left either");
    }

    private static void RealmNameFollowsDynasty(string folder)
    {
        Kingdom kingdom = MakeKingdom(140);
        kingdom.capital = new City { name = "天池灵境" };
        kingdom.name = "琉璃甸国";
        // 生产顺序：王国出现时先记「见到这个国」，再记即位。
        LineageLedger.ObserveCountry(140, kingdom.name);

        Actor founder = Make(1401, "始祖", age: 60);
        founder.clan = new Clan { name = "房氏", surname = "房柳烟" };
        World.world.units.Add(founder);
        LineageLedger.RecordAccession(kingdom, -1, string.Empty, founder, false);
        Check(LineageLedger.TryGet(140, out KingdomLedger ledger), "realm ledger exists");
        Equal("琉璃甸", ledger.records[0].realm,
            "the realm is stripped from the kingdom name, not taken from the capital");

        Actor son = Make(1402, "世子", father: 1401, parent1: 1401, age: 30);
        son.clan = new Clan { name = "房氏", surname = "房柳烟" };
        World.world.units.Add(son);
        LineageLedger.CaptureBeforeDestroy(founder);
        LineageLedger.RecordAccession(kingdom, 1401, "始祖", son, false);
        Equal("琉璃甸", ledger.records[1].realm, "a son inherits the realm name, he does not rename the dynasty");
        Equal(2, ledger.records[1].dynastyGeneration, "same dynasty keeps counting generations");

        // 改朝：改名之后国号随之换，且两者必须自洽。
        kingdom.capital = new City { name = "玄晶城" };
        string outgoing_realm = LineageLedger.CurrentDynastyRealm(140);
        string outgoing_name = kingdom.name;

        Actor usurper = Make(1403, "篡位者", age: 40);
        usurper.clan = new Clan { name = "玄晶氏族", surname = "玄晶" };
        World.world.units.Add(usurper);
        LineageLedger.CaptureBeforeDestroy(son);
        LineageLedger.RecordAccession(kingdom, 1402, "世子", usurper, false);
        Equal(3, ledger.records.Count, "the third accession is recorded");
        Equal(1, ledger.records[2].dynastyGeneration, "a new dynasty starts at the first generation");

        // 生产顺序：先改名，再记改朝。
        kingdom.name = "玄鹰部国";
        LineageLedger.RecordCountryRenamed(140, outgoing_name, "玄鹰部国", Date.getCurrentYear(), "改朝换号");
        LineageLedger.RecordCountryDynastyChanged(140, outgoing_realm, outgoing_name,
            kingdom.name, Date.getCurrentYear(), "改朝");

        Equal("玄鹰部", ledger.records[2].realm,
            "the new realm is stripped from the new kingdom name, not from a surname");
        Equal("玄鹰部", LineageLedger.CurrentDynastyRealm(140), "the dynasty table agrees with the reign");

        CountryRecord country;
        Check(LineageLedger.TryGetCountry(140, out country), "country record exists");
        Equal("琉璃甸", country.dynasties[0].realm, "the fallen dynasty keeps the realm it had");
        Equal("玄鹰部", country.dynasties[1].realm, "the current dynasty carries the new realm");

        LineageLedger.Save(folder);
        Reload(folder);
        Check(LineageLedger.TryGet(140, out KingdomLedger reloaded), "the realm ledger reloads");
        Equal("玄鹰部", reloaded.records[2].realm, "the realm name survives save and load");
        Equal("琉璃甸", reloaded.records[0].realm, "the older dynasty keeps its own realm name");
    }
}
#endif
