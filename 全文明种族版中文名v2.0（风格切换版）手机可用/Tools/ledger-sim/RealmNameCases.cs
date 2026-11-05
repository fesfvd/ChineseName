#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using Chinese_Name.debug;

namespace LedgerSim;

internal static partial class Program
{
    private static void RealmNameFromNames(string folder)
    {
        // 游戏里的国名是「{国名}{后缀}」拼出来的多字串，国号必须剥到两字以内（北魏、南唐是上限）
        Equal("琉璃", RealmName.FromName("琉璃甸国"), "甸国 is a title tail");
        Equal("金狼", RealmName.FromName("金狼庭国"), "a three-character proper name keeps its first two");
        Equal("玄鹰", RealmName.FromName("玄鹰部国"), "部 is part of the generated name, not a title");
        Equal("黑水", RealmName.FromName("黑水靺鞨国"), "the longest generated names still cut to two");
        Equal("辉焰", RealmName.FromName("辉焰联邦"), "federal titles are stripped too");
        Equal("青羌", RealmName.FromName("青羌都护府"), "protectorate is a title tail");
        Equal("齐", RealmName.FromName("齐朝"), "a single-character realm name stays single");
        Equal("大唐", RealmName.FromName("大唐国"), "the leading 大 of a two-character name is historical");
        Equal("琉璃", RealmName.FromName("大琉璃甸"), "a leading 大 is dropped only when the name is longer");
        Equal("天池", RealmName.FromName("天池灵境"), "city suffixes need no stripping: the cut does the work");
        Equal("长安", RealmName.FromName("长安"), "a two-character place name is already a realm name");
        Equal("九霄", RealmName.FromName("九霄剑宗"), "sect-style kingdom names cut the same way");
        Equal("擎", RealmName.FromName("擎国邦"), "a title character left over in the cut is dropped");
        Equal("秦", RealmName.FromName("秦王国"), "a base name carrying its own title still reduces to the proper name");

        Equal(string.Empty, RealmName.FromName(null), "null is not a name");
        Equal(string.Empty, RealmName.FromName("   "), "blank is not a name");
        Equal("唐", RealmName.FromName("  唐  "), "surrounding blanks are trimmed");

        Equal("房", RealmName.FromSurname("房柳烟"), "a three-character surname keeps its first character");
        Equal("长孙", RealmName.FromSurname("长孙"), "a two-character surname is used as is");
        Equal("房", RealmName.FromSurname("房氏"), "the clan suffix is stripped");
        Equal(string.Empty, RealmName.FromSurname(null), "no surname, no name");

        Equal("天池", RealmName.Derive(false, "天池灵境", "琉璃甸国", "玄晶"), "founding prefers the capital");
        Equal("琉璃", RealmName.Derive(false, null, "琉璃甸国", "玄晶"), "no capital: fall back to the kingdom name");
        Equal("玄晶", RealmName.Derive(false, null, null, "玄晶"), "no names at all: fall back to the surname");
        Equal(RealmName.Fallback, RealmName.Derive(false, null, null, null), "nothing left: 新");
        Equal("长孙", RealmName.Derive(true, "天池灵境", "琉璃甸国", "长孙"),
            "a usurper takes his own surname, not the capital he seized");
    }

    private static void RealmNameFollowsDynasty(string folder)
    {
        Kingdom kingdom = MakeKingdom(140);
        kingdom.capital = new City { name = "天池灵境" };

        Actor founder = Make(1401, "始祖", age: 60);
        founder.clan = new Clan { name = "房氏", surname = "房柳烟" };
        World.world.units.Add(founder);
        LineageLedger.RecordAccession(kingdom, -1, string.Empty, founder, false);
        Check(LineageLedger.TryGet(140, out KingdomLedger ledger), "realm ledger exists");
        Equal("天池", ledger.records[0].realm, "the founding king names the realm after his capital");

        Actor son = Make(1402, "世子", father: 1401, parent1: 1401, age: 30);
        son.clan = new Clan { name = "房氏", surname = "房柳烟" };
        World.world.units.Add(son);
        LineageLedger.CaptureBeforeDestroy(founder);
        LineageLedger.RecordAccession(kingdom, 1401, "始祖", son, false);
        Equal("天池", ledger.records[1].realm, "a son inherits the realm name, he does not rename the dynasty");
        Equal(2, ledger.records[1].dynastyGeneration, "same dynasty keeps counting generations");

        // 改朝：没有共同祖先。国号取新君族姓——陈、齐都是以姓为号的前例
        kingdom.capital = new City { name = "玄晶城" };
        Actor usurper = Make(1403, "篡位者", age: 40);
        usurper.clan = new Clan { name = "玄晶氏族", surname = "玄晶" };
        World.world.units.Add(usurper);
        LineageLedger.CaptureBeforeDestroy(son);
        LineageLedger.RecordAccession(kingdom, 1402, "世子", usurper, false);
        Equal(3, ledger.records.Count, "the third accession is recorded");
        Equal("玄晶", ledger.records[2].realm, "a usurper renames the realm after his own clan");
        Equal(1, ledger.records[2].dynastyGeneration, "a new dynasty starts at the first generation");

        LineageLedger.Save(folder);
        Reload(folder);
        Check(LineageLedger.TryGet(140, out KingdomLedger reloaded), "the realm ledger reloads");
        Equal("玄晶", reloaded.records[2].realm, "the realm name survives save and load");
        Equal("天池", reloaded.records[0].realm, "the older dynasty keeps its own realm name");
    }
}
#endif
