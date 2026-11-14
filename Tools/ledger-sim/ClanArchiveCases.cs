#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name;
using Chinese_Name.debug;
using Newtonsoft.Json.Linq;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// D151 氏族档案：只记源头钩子确认过的事实。
    ///   1. 立族只认建族钩子；旧档首次观测只写始见年，不伪称立族年；
    ///   2. 年度巡检记人数与峰值，只读世界，不改族籍；
    ///   3. 婚姻关系按「两族 + 两人 + 年」去重，双向可查；分家不重复落表；
    ///   4. 消亡冻结终年与类别，此后任何巡检都不得把它改回存续；
    ///   5. v14 旧档没有 clans/clanTies 时按空表读入，不补猜。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> ClanArchiveCases()
    {
        yield return ("D151: clan archive keeps founder, founding year and name history",
            ClanArchiveIdentity);
        yield return ("D151: annual sweep counts living members and keeps the peak",
            ClanArchiveSweep);
        yield return ("D151: marriage ties dedupe and are readable from both clans",
            ClanMarriageTies);
        yield return ("D151: closing a clan freezes year and kind; observation cannot revive it",
            ClanCloseIsFinal);
        yield return ("D151: clan archive and ties round-trip through save and load",
            ClanArchiveRoundTrip);
        yield return ("D151: a v14 ledger without clans loads with an empty archive",
            ClanArchiveLegacy);
    }

    private static void ClanArchiveIdentity(string folder)
    {
        Clan clan = MakeClan(11L, "甲氏", 101L, "甲一");
        ClanRecord record = LineageLedger.EnsureClan(clan, 101L, "甲一", true);
        Check(record != null, "founding must create a clan record");
        Equal(11L, record.clanId, "clan id");
        Equal(101L, record.founderId, "founder id");
        Equal("甲一", record.founderName, "founder name");
        Check(record.foundedKnown, "a founding hook makes the founding year known");
        Equal(Date.getCurrentYear(), record.foundedYear, "founding year");
        Check(!record.ended, "a new clan is not ended");
        Equal(1, record.nameHistory.Count, "one name at founding");

        // 改名 + 二次 Ensure：沿革累积，始祖与立族年不被后来的观测覆盖。
        clan.name = "甲氏·东支";
        ClanRecord again = LineageLedger.EnsureClan(clan, 999L, "别人", false);
        Check(ReferenceEquals(record, again), "EnsureClan must not replace an existing record");
        Equal(2, record.nameHistory.Count, "rename appends one history entry");
        Equal("甲氏·东支", record.Name(), "current name is the last history entry");
        Equal(101L, record.founderId, "founder never overwritten");
        Equal(Date.getCurrentYear(), record.foundedYear, "founding year never overwritten");
    }

    private static void ClanArchiveSweep(string folder)
    {
        Clan clan = MakeClan(21L, "乙氏", 201L, "乙一");
        AddMember(clan, 1L);
        AddMember(clan, 2L);
        AddMember(clan, 3L);
        Actor dead = AddMember(clan, 4L);
        dead.Alive = false;

        Equal(1, LineageLedger.ObserveClans(), "sweep touches the single clan");
        ClanRecord record = LineageLedger.FindClan(21L);
        Check(record != null, "sweep must create a record for an observed clan");
        Equal(3, record.lastSize, "dead members do not count");
        Equal(3, record.peakSize, "first observation sets the peak");
        Equal(-1, record.foundedYear, "observation alone never claims a founding year");
        Check(!record.foundedKnown, "observation alone leaves founding unknown");
        Equal(Date.getCurrentYear(), record.firstSeenYear, "first seen year");

        AddMember(clan, 5L);
        AddMember(clan, 6L);
        LineageLedger.ObserveClans();
        Equal(5, record.lastSize, "later observation updates the last size");
        Equal(5, record.peakSize, "peak follows the larger count");

        World.world.units.Remove(1L);
        World.world.units.Remove(2L);
        LineageLedger.ObserveClans();
        Equal(3, record.lastSize, "last size follows losses");
        Equal(5, record.peakSize, "peak never falls");
    }

    private static void ClanMarriageTies(string folder)
    {
        MakeClan(31L, "丙氏", 301L, "丙一");
        MakeClan(32L, "丁氏", 302L, "丁二");

        LineageLedger.RecordClanMarriage(31L, 32L, 10L, 20L);
        LineageLedger.RecordClanMarriage(31L, 32L, 10L, 20L);
        Equal(1, LineageLedger.ClanTies(31L).Count, "the same marriage records one tie");
        Equal(1, LineageLedger.ClanTies(32L).Count, "the tie is readable from the other clan");

        // becomeLoversWith 在双方各跑一次 postfix，第二次参数是反的；
        // 归一化后同一桩婚事不能记成两条反向关系。
        LineageLedger.RecordClanMarriage(32L, 31L, 20L, 10L);
        Equal(1, LineageLedger.ClanTies(31L).Count, "the mirrored call of the same marriage is not a second tie");

        Date.CurrentYear = 251;
        LineageLedger.RecordClanMarriage(32L, 31L, 10L, 20L);
        Equal(2, LineageLedger.ClanTies(31L).Count, "the same pair in another year is a new tie");

        LineageLedger.RecordClanMarriage(31L, 31L, 30L, 31L);
        Equal(2, LineageLedger.ClanTies(31L).Count, "same-clan marriage is not an inter-clan tie");

        Date.CurrentYear = 250;
    }

    private static void ClanCloseIsFinal(string folder)
    {
        Clan clan = MakeClan(41L, "戊氏", 401L, "戊一");
        LineageLedger.EnsureClan(clan, 401L, "戊一", true);
        LineageLedger.CloseClan(41L, ClanEndKind.Extinct);

        ClanRecord record = LineageLedger.FindClan(41L);
        Check(record.ended, "close marks the clan ended");
        Equal(Date.getCurrentYear(), record.endedYear, "end year");
        Equal(ClanEndKind.Extinct, record.endKind, "end kind");

        // 建族与消亡之间没赶上巡检的族：关闭时补档案，但不伪造立族年。
        Clan swept = MakeClan(42L, "己氏", 402L, "己二");
        LineageLedger.CloseClan(swept, ClanEndKind.Extinct);
        ClanRecord sweptRecord = LineageLedger.FindClan(42L);
        Check(sweptRecord != null && sweptRecord.ended, "closing an unobserved clan still writes a record");
        Check(!sweptRecord.foundedKnown, "closing never invents a founding year");

        Date.CurrentYear = 260;
        LineageLedger.CloseClan(41L, ClanEndKind.Enforced);
        Equal(250, record.endedYear, "a second close does not move the end year");

        clan.name = "戊氏·改";
        LineageLedger.EnsureClan(clan, 401L, "戊一", true);
        Check(record.ended, "observation cannot revive an ended clan");
        Equal(ClanEndKind.Extinct, record.endKind, "end kind is frozen");
        Date.CurrentYear = 250;
    }

    private static void ClanArchiveRoundTrip(string folder)
    {
        Clan clan = MakeClan(51L, "己氏", 501L, "己一");
        LineageLedger.EnsureClan(clan, 501L, "己一", true);
        MakeClan(52L, "庚氏", 502L, "庚二");
        LineageLedger.RecordClanMarriage(51L, 52L, 60L, 70L);
        LineageLedger.CloseClan(World.world.clans.get(52L), ClanEndKind.Enforced);

        LineageLedger.Save(folder);
        Reload(folder);

        ClanRecord first = LineageLedger.FindClan(51L);
        Check(first != null, "clan record survives reload");
        Equal("己氏", first.Name(), "name survives reload");
        Equal(501L, first.founderId, "founder survives reload");
        Equal(1, LineageLedger.ClanTies(51L).Count, "marriage tie survives reload");

        ClanRecord second = LineageLedger.FindClan(52L);
        Check(second != null && second.ended, "end state survives reload");
        Equal(ClanEndKind.Enforced, second.endKind, "end kind survives reload");
    }

    private static void ClanArchiveLegacy(string folder)
    {
        Clan clan = MakeClan(61L, "辛氏", 601L, "辛一");
        LineageLedger.EnsureClan(clan, 601L, "辛一", true);
        LineageLedger.Save(folder);

        JObject json = ReadJson(folder);
        json.Remove("clans");
        json.Remove("clanTies");
        json["version"] = 14;
        File.WriteAllText(LedgerPath(folder), json.ToString());

        Reload(folder);
        Equal(0, LineageLedger.Clans().Count, "v14 ledger has no clan archive");
        Check(!LineageLedger.TryGetClan(61L, out _), "no record is invented for an old clan");

        // 读档后世界已重建：把这一族放回世界，首次观测只写始见年。
        MakeClan(61L, "辛氏", 601L, "辛一");
        LineageLedger.ObserveClans();
        ClanRecord observed = LineageLedger.FindClan(61L);
        Check(observed != null, "observation creates the record");
        Equal(-1, observed.foundedYear, "no founding year is invented");
        Check(!observed.foundedKnown, "founding stays unknown for an old clan");
    }

    private static Clan MakeClan(long pId, string pName, long pFounderId, string pFounderName)
    {
        Clan clan = new Clan { name = pName };
        clan.data.id = pId;
        clan.data.founder_actor_id = pFounderId;
        clan.data.founder_actor_name = pFounderName;
        World.world.clans.Add(clan);
        return clan;
    }

    private static Actor AddMember(Clan pClan, long pId)
    {
        Actor actor = new Actor();
        actor.data.id = pId;
        actor.data.name = "成员" + pId;
        actor.clan = pClan;
        World.world.units.Add(actor);
        return actor;
    }
}
#endif
