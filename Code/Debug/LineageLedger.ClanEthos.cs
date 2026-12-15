using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal struct ClanEthosSummary
{
    internal string ethos;
    internal int ethosYear;
    internal string prevEthos;
    internal int ethosShiftedYear;
    internal int booksAuthored;
    internal double martialScore;
    internal double scholarScore;
    internal double civicScore;
    internal double warlordScore;
}

internal static partial class LineageLedger
{
    // 数据对象随原版池化书籍重新创建；弱键不保留烧毁的书，也不会误挡同一外壳的新书。
    private static ConditionalWeakTable<BookData, object> _ethosObservedBooks = new ConditionalWeakTable<BookData, object>();

    private static void NormalizeClanEthos(ClanRecord record)
    {
        record.booksAuthored = Math.Max(0, record.booksAuthored);
        if (!TraitIds.IsEthos(record.ethos))
        {
            record.ethos = string.Empty;
            record.ethosYear = -1;
            record.prevEthos = string.Empty;
            record.ethosShiftedYear = -1;
            return;
        }
        if (!TraitIds.IsEthos(record.prevEthos)) record.prevEthos = string.Empty;
    }

    /// <summary>仅成功造书的事件入口；作者族属取书籍冻结事实，不读作者今属。</summary>
    internal static void RecordClanBook(Book pBook)
    {
        if (ReadOnly || !WorldReady || pBook == null || pBook.data == null
            || pBook.data.author_clan_id < 0L) return;
        object observed;
        if (_ethosObservedBooks.TryGetValue(pBook.data, out observed)) return;
        long id = pBook.data.author_clan_id;
        ClanRecord record = FindClan(id);
        if (record == null && World.world != null && World.world.clans != null)
        {
            Clan clan = World.world.clans.get(id);
            if (clan != null && clan.data != null && !clan.isRekt())
                record = EnsureClan(clan, GetClanFounderId(clan), GetClanFounderName(clan), false);
        }
        if (record == null) return;
        // 事件在书入库之后。新书已包含于 live，不可先 max(live) 再 +1 重算本书。
        int live = 0;
        if (World.world != null && World.world.books != null)
            foreach (Book book in World.world.books)
                if (book != null && book.data != null && !book.isRekt()
                    && book.data.author_clan_id == id) live = EthosCount(live, 1);
        record.booksAuthored = Math.Max(EthosCount(Math.Max(0, record.booksAuthored), 1), live);
        _ethosObservedBooks.Add(pBook.data, new object());
        _historyRevision++;
    }

    private static Dictionary<long, int> CountEthosLiveBooks()
    {
        var result = new Dictionary<long, int>();
        if (World.world == null || World.world.books == null) return result;
        foreach (Book book in World.world.books)
        {
            if (book == null || book.data == null || book.isRekt() || book.data.author_clan_id < 0L) continue;
            int count;
            result.TryGetValue(book.data.author_clan_id, out count);
            result[book.data.author_clan_id] = EthosCount(count, 1);
        }
        return result;
    }

    /// <summary>逐事实表各扫一趟；查询与年度写入共用，不建立血缘闭包或修改状态。</summary>
    internal static Dictionary<long, ClanEthosFacts> CollectClanEthosFacts(int pYear)
    {
        return CollectClanEthosFacts(pYear, CountEthosLiveBooks());
    }

    private static Dictionary<long, ClanEthosFacts> CollectClanEthosFacts(int pYear,
        Dictionary<long, int> liveBooks)
    {
        var result = new Dictionary<long, ClanEthosFacts>(_clans.Count);
        foreach (ClanRecord clan in _clans.Values)
        {
            if (clan == null) continue;
            int live;
            liveBooks.TryGetValue(clan.clanId, out live);
            int start = clan.foundedKnown ? clan.foundedYear : clan.firstSeenYear;
            long span = (long)pYear - start;
            result[clan.clanId] = new ClanEthosFacts { clanSpanYears = start < 0 || span < 0 ? -1
                : (int)Math.Min(int.MaxValue, span), booksAuthored = Math.Max(Math.Max(0, clan.booksAuthored), live) };
        }

        var reignClans = new Dictionary<long, long>();
        var oldReignClans = new Dictionary<(long, long, int), long>();
        var actorClans = new Dictionary<long, long>();
        foreach (ReignFact fact in _reignFacts)
        {
            if (fact == null) continue;
            long clan = ResolveClanId(fact.clanId, fact.actorId);
            if (fact.reignId >= 0) NoteEthosClan(reignClans, fact.reignId, clan);
            NoteEthosClan(oldReignClans, (fact.kingdomId, fact.actorId, fact.year), clan);
            NoteEthosClan(actorClans, fact.actorId, clan);
        }
        // 文治按同人、同国、同城的冻结太守任期归属；相互冲突时保留未知，不猜今属。
        var governorClans = new Dictionary<(long, long, long), long>();
        foreach (LordshipRecord term in _lordships)
        {
            if (term == null) continue;
            long clan = ResolveClanId(term.clanId, term.actorId);
            NoteEthosClan(governorClans, (term.actorId, term.kingdomId, term.cityId), clan);
            NoteEthosClan(actorClans, term.actorId, clan);
            ClanEthosFacts f;
            if (!result.TryGetValue(clan, out f)) continue;
            f.lordshipTerms = EthosCount(f.lordshipTerms, 1);
            result[clan] = f;
        }
        var generalClans = new Dictionary<long, long>();
        foreach (GeneralshipRecord term in _generalships)
        {
            if (term == null) continue;
            long clan = ResolveClanId(term.clanId, term.actorId);
            NoteEthosClan(generalClans, term.id, clan);
            NoteEthosClan(actorClans, term.actorId, clan);
            ClanEthosFacts f;
            if (!result.TryGetValue(clan, out f)) continue;
            f.generalshipTerms = EthosCount(f.generalshipTerms, 1);
            f.strictWarriorKills = EthosCount(f.strictWarriorKills, term.strictWarriorKills);
            if (term.endKind == GeneralshipEndKind.DiedInBattle) f.fallenGenerals = EthosCount(f.fallenGenerals, 1);
            result[clan] = f;
        }
        foreach (SiegeCreditRecord siege in _siegeCredits)
        {
            if (siege == null || siege.contributions == null) continue;
            foreach (SiegeTermShare share in siege.contributions)
            {
                long clan;
                ClanEthosFacts f;
                if (share == null || !generalClans.TryGetValue(share.generalshipId, out clan)
                    || !result.TryGetValue(clan, out f)) continue;
                f.siegeShares = EthosSum(f.siegeShares, Math.Max(0, EthosFinite(share.share)));
                result[clan] = f;
            }
        }
        foreach (CivilMeritEntry entry in _civilMeritEntries)
        {
            if (entry == null) continue;
            long clan;
            if (!governorClans.TryGetValue((entry.actorId, entry.kingdomId, entry.cityId), out clan))
                clan = EthosActorClan(actorClans, entry.actorId);
            ClanEthosFacts f;
            if (!result.TryGetValue(clan, out f)) continue;
            f.netCivilMerit = EthosSum(f.netCivilMerit, EthosSum(EthosFinite(entry.popScore), EthosFinite(entry.materialScore)));
            result[clan] = f;
        }

        var rebelCountries = new HashSet<long>();
        foreach (KingdomLedger ledger in _kingdoms.Values)
        {
            if (ledger == null) continue;
            foreach (ReignRecord reign in ledger.records)
            {
                if (reign == null) continue;
                long clan;
                if (!reignClans.TryGetValue(reign.reignId, out clan)
                    && !oldReignClans.TryGetValue((ledger.kingdomId, reign.toId, reign.year), out clan))
                    clan = EthosActorClan(actorClans, reign.toId);
                ClanEthosFacts f;
                if (!result.TryGetValue(clan, out f)) continue;
                if (reign.militarySuccessionId < 0 && AccessionKinds.IsUsurpation(reign.accessionKind) &&
                    (reign.coupAttemptId < 0 || !_coupAttempts.ContainsKey(reign.coupAttemptId)))
                    f.usurpedReigns = EthosCount(f.usurpedReigns, 1);
                if (TraitMask.Has(reign.traitMask, TraitMask.Hegemon)) f.hegemonReigns = EthosCount(f.hegemonReigns, 1);
                if ((reign.traitMask & (TraitMask.Wise | TraitMask.Genius | TraitMask.Prodigy | TraitMask.Saint)) != 0)
                    f.wiseReigns = EthosCount(f.wiseReigns, 1);
                if (reign.posthumousFinalized && IsEthosLiteraryReign(reign)) f.literaryReigns = EthosCount(f.literaryReigns, 1);
                result[clan] = f;
            }
            CollectEthosRebellions(ledger.ledgerEvents, rebelCountries);
        }
        CollectEthosRebellions(_clanEvents, rebelCountries);
        CollectEthosPlots(result, actorClans, reignClans);
        foreach (CountryRecord country in _countries.Values)
        {
            if (country == null || (country.origin != CountryOrigins.RebellionFounded
                && !rebelCountries.Contains(country.kingdomId))) continue;
            DynastyRecord root = country.Root();
            if (root == null) continue;
            long clan;
            if (!oldReignClans.TryGetValue((country.kingdomId, root.founderId, root.foundedYear), out clan))
                clan = EthosActorClan(actorClans, root.founderId);
            ClanEthosFacts f;
            if (!result.TryGetValue(clan, out f)) continue;
            f.rebellionFoundings = EthosCount(f.rebellionFoundings, 1);
            result[clan] = f;
        }
        return result;
    }

    internal static Dictionary<long, long> CapturePlotClans(Actor leader, IEnumerable<Actor> participants)
    {
        var clans = new Dictionary<long, long> { [leader.getID()] = leader.clan?.getID() ?? -1L };
        foreach (Actor actor in participants)
            if (actor?.data != null && actor.kingdom == leader.kingdom)
                clans[actor.getID()] = actor.clan?.getID() ?? -1L;
        return clans;
    }

    private static void CollectEthosPlots(Dictionary<long, ClanEthosFacts> result,
        Dictionary<long, long> actorClans, Dictionary<long, long> reignClans)
    {
        foreach (CoupAttempt attempt in _coupAttempts.Values)
        {
            if (attempt.state != CoupStates.Recorded || attempt.instigatorId < 0) continue;
            long clan = PlotClan(attempt.instigatorId, attempt.plotClans, attempt.resultingReignId);
            if (result.TryGetValue(clan, out ClanEthosFacts facts))
            {
                if (attempt.won) facts.usurpedReigns = EthosCount(facts.usurpedReigns, 1);
                else facts.failedCoups = EthosCount(facts.failedCoups, 1);
                result[clan] = facts;
            }
            if (attempt.plotClans != null)
                CountSupporters(attempt.instigatorId, attempt.plotClans.Keys, attempt.plotClans);
        }

        foreach (MilitarySuccessionCase item in _militarySuccessions)
        {
            if (item.coupId >= 0 || item.localRestoration == true || item.leaderId < 0 ||
                item.leaderId != item.supportedActorId) continue;
            if (item.result == "Acceded" && !item.withinDynasty && item.resultingReignId >= 0)
            {
                long clan = PlotClan(item.leaderId, item.plotClans, item.resultingReignId);
                if (result.TryGetValue(clan, out ClanEthosFacts facts))
                {
                    facts.rebelDynasties = EthosCount(facts.rebelDynasties, 1);
                    result[clan] = facts;
                }
            }
            if (item.localPlotSupporterIds?.Count > 0)
                CountSupporters(item.leaderId, item.plotClans == null
                    ? (IEnumerable<long>)new HashSet<long>(item.localPlotSupporterIds) : item.plotClans.Keys, item.plotClans);
        }

        long PlotClan(long actor, Dictionary<long, long> snapshot, long reignId)
        {
            if (snapshot != null && snapshot.TryGetValue(actor, out long frozen)) return frozen;
            if (reignId >= 0 && reignClans.TryGetValue(reignId, out long reigning)) return reigning;
            return actorClans.TryGetValue(actor, out long known) ? known : -1L;
        }

        void CountSupporters(long leader, IEnumerable<long> members, Dictionary<long, long> snapshot)
        {
            foreach (long actor in members)
            {
                if (actor < 0 || actor == leader) continue;
                long clan = PlotClan(actor, snapshot, -1);
                if (!result.TryGetValue(clan, out ClanEthosFacts facts)) continue;
                facts.plotSupporters = EthosCount(facts.plotSupporters, 1);
                result[clan] = facts;
            }
        }
    }

    private static void CollectEthosRebellions(List<LedgerEvent> events, HashSet<long> countries)
    {
        if (events == null) return;
        foreach (LedgerEvent item in events)
        {
            if (item == null || item.kind != "DynasticSchism" || item.wars <= 0 || string.IsNullOrEmpty(item.newKingdoms)) continue;
            foreach (string part in item.newKingdoms.Split(';'))
            {
                long id;
                if (long.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) && id >= 0L) countries.Add(id);
            }
        }
    }

    private static bool IsEthosLiteraryReign(ReignRecord reign)
    {
        // 调用现有史官事实分类，避免把敕名或未知字符当文德。原谥必须已经冻结。
        return reign.posthumousLiterary < 0
            ? ReignScore.IsLiteraryPosthumous(reign.posthumous)
            : reign.posthumousLiterary == 1;
    }

    private static long EthosActorClan(Dictionary<long, long> clans, long actor)
    {
        long clan;
        return clans.TryGetValue(actor, out clan) ? clan : ClanIdOf(actor);
    }

    private static void NoteEthosClan<T>(Dictionary<T, long> clans, T key, long clan)
    {
        if (clan < 0L) return;
        long previous;
        if (clans.TryGetValue(key, out previous) && previous != clan) clans[key] = -1L;
        else if (!clans.ContainsKey(key)) clans[key] = clan;
    }

    private static int EthosCount(int current, int add)
    {
        return (int)Math.Min(int.MaxValue, (long)Math.Max(0, current) + Math.Max(0, add));
    }

    private static double EthosFinite(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0 : value;

    private static double EthosSum(double left, double right)
    {
        double sum = left + right;
        return double.IsPositiveInfinity(sum) ? double.MaxValue : double.IsNegativeInfinity(sum) ? -double.MaxValue : sum;
    }

    /// <summary>唯一年度写入入口；各记录表一次聚合，活族状态与旧档著书下限一并收敛。</summary>
    internal static bool ReconcileClanEthos()
    {
        if (ReadOnly || !WorldReady || World.world == null || World.world.clans == null) return false;
        int year = Date.getCurrentYear();
        Dictionary<long, int> books = CountEthosLiveBooks();
        Dictionary<long, ClanEthosFacts> facts = CollectClanEthosFacts(year, books);
        bool changed = false;
        foreach (ClanRecord record in _clans.Values)
        {
            ClanEthosFacts f;
            if (record == null || !facts.TryGetValue(record.clanId, out f)) continue;
            if (record.booksAuthored != f.booksAuthored) { record.booksAuthored = f.booksAuthored; changed = true; }
        }
        foreach (Clan clan in World.world.clans.list)
        {
            ClanRecord record;
            ClanEthosFacts f;
            if (clan == null || clan.data == null || clan.isRekt() || !_clans.TryGetValue(clan.getID(), out record)
                || record == null || record.ended || !facts.TryGetValue(record.clanId, out f)) continue;
            ClanEthosState state = ClanEthosCore.Evaluate(f, new ClanEthosState { ethos = record.ethos,
                ethosYear = record.ethosYear, prevEthos = record.prevEthos, ethosShiftedYear = record.ethosShiftedYear }, year);
            if (record.ethos == state.ethos && record.ethosYear == state.ethosYear
                && record.prevEthos == state.prevEthos && record.ethosShiftedYear == state.ethosShiftedYear) continue;
            record.ethos = state.ethos; record.ethosYear = state.ethosYear;
            record.prevEthos = state.prevEthos; record.ethosShiftedYear = state.ethosShiftedYear;
            changed = true;
        }
        if (changed) _historyRevision++;
        return true;
    }

    /// <summary>值快照；不改累计、状态、修订号或磁盘，不创建缺失氏族。</summary>
    internal static bool TryGetClanEthosSummary(long pClanId, out ClanEthosSummary pSummary)
    {
        pSummary = default(ClanEthosSummary);
        ClanRecord record = FindClan(pClanId);
        if (record == null) return false;
        ClanEthosFacts f;
        if (!CollectClanEthosFacts(Date.getCurrentYear()).TryGetValue(pClanId, out f)) return false;
        ClanEthosScores score = ClanEthosCore.Score(f);
        pSummary = new ClanEthosSummary { ethos = record.ethos ?? string.Empty, ethosYear = record.ethosYear,
            prevEthos = record.prevEthos ?? string.Empty, ethosShiftedYear = record.ethosShiftedYear,
            booksAuthored = f.booksAuthored, martialScore = score.martial, scholarScore = score.scholar,
            civicScore = score.civic, warlordScore = score.warlord };
        return true;
    }
}
