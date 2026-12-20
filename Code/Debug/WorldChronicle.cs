using System;
using Chinese_Name.lineage;
using System.Collections.Generic;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>
/// 世界全史的一条。只装「年份 + 排序档 + 正文」：正文不写纪年，
/// 分节标题已经是那一年的汉字纪年（CHRONICLE_STYLE 零.1 一句一事、二 纪年）。
/// </summary>
internal sealed class WorldChronicleEntry
{
    internal int year;
    internal int rank;
    internal long restorationOrder;
    internal string text = string.Empty;
    // 成句时留下可证关联，只在只读视图中存在；不按正文同名词或同年无关事件猜链接。
    internal long kingdomId = -1L;
    internal long relatedKingdomId = -1L;
}

/// <summary>世界全史的一年：标题即纪年，条目按 <see cref="WorldChronicleEntry.rank"/> 排。</summary>
internal sealed class WorldChronicleSection
{
    internal int year;
    internal string title = string.Empty;
    internal readonly List<WorldChronicleEntry> entries = new List<WorldChronicleEntry>();
}

/// <summary>
/// 世界全史成书（D…「世界全史」）。只收立国、亡国、改朝、分裂、大战五类；
/// 有书而首年无大事时补一节卷首「元年」定场句（<see cref="WorldChronicle.OpeningNotice"/>，不是事件）；
/// 空书不塞占位句——<see cref="WorldChronicle.EmptyNotice"/> 由 UI 决定怎么显示，
/// <see cref="PlainText"/> 对空书返回空串。
/// </summary>
internal sealed class WorldChronicleBook
{
    internal readonly List<WorldChronicleSection> sections = new List<WorldChronicleSection>();
    internal int itemCount;

    internal bool IsEmpty { get { return itemCount == 0; } }

    /// <summary>
    /// 纯文本全文：每节先一行纪年标题，条目各占一行、前置两个全角空格，节间空一行。
    /// 供导出与复制；空书返回空串。
    /// </summary>
    internal string PlainText()
    {
        if (itemCount == 0) return string.Empty;

        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < sections.Count; i++)
        {
            WorldChronicleSection section = sections[i];
            if (i > 0) builder.Append('\n');
            builder.Append(section.title).Append('\n');
            for (int j = 0; j < section.entries.Count; j++)
            {
                builder.Append("　　").Append(section.entries[j].text).Append('\n');
            }
        }

        return builder.ToString().TrimEnd('\n');
    }
}

/// <summary>
/// 世界全史（D…）：世界尺度的大事记。只读账本两类结构化事实——国家事件
/// （<see cref="CountryEvent"/>）与逐战事实（<see cref="WarRecord"/>），
/// 不读播报流（读档会重灌旧播报且没有年份结构），不碰 Unity/游戏类型。
///
/// 筛选口径：
///   收  Founded / Ended（仅国除 Removed）/ DynastyChanged / SplitFrom / 战争开战与收场；
///   不收 Renamed / CityLost / CityTaken / Note / SplitOff 及一切其它 kind。
/// 去重：
///   裂国一次写三条（子国 Founded、母国 SplitOff、子国 SplitFrom），全史只写子国视角一条；
///   同年同国已有 SplitFrom 时，同年那条 Founded 也不再重复。
/// 年份：
///   年 &lt;= 0 一律跳过；战争起年失载（startYear&lt;0 或 startUnknown）不拿假年份充数，
///   只写有真实结束年的收场。
/// </summary>
internal static class WorldChronicle
{
    /// <summary>空书时 UI 用的占位句；不拼进正文。</summary>
    internal const string EmptyNotice = "此世未见立国、亡国、改朝、分裂与大战。";

    /// <summary>第一年无大事时的卷首定场句：记世界开头，不编事件；正文不写纪年，年份只在节标题。</summary>
    internal const string OpeningNotice = "世界初开，尚无纪事。";

    // 卷首节占位条目的排序档：该节只有这一条，也不与真实同年条目混排（元年有真实事件时不插占位）。
    internal const int RankOpening = -1;

    // 同年内的叙述次序：先立国分裂，再改朝，再战事，最后亡国。
    internal const int RankFounded = 0;
    internal const int RankSplit = 1;
    internal const int RankDynasty = 2;
    internal const int RankWarStart = 3;
    internal const int RankWarEnd = 4;
    internal const int RankEnded = 5;
    internal const int RankImperial = 6;

    /// <summary>按账本现算一本世界全史。无事件时返回空书（sections 为空、itemCount=0）。</summary>
    internal static WorldChronicleBook Build(int pCasualtyFactor = 1)
    {
        List<WorldChronicleEntry> entries = new List<WorldChronicleEntry>();

        // 先扫一遍裂国：子国的 Founded 写在 SplitFrom 之前，单遍处理会先把「子国立国」
        // 收进去，再看见同年同国的 SplitFrom，一件事就多出一条。
        List<CountryEvent> events = new List<CountryEvent>();
        HashSet<string> splitChildren = new HashSet<string>(StringComparer.Ordinal);
        HashSet<long> removalHandled = new HashSet<long>();
        IReadOnlyList<CountryRecord> countries = LineageLedger.Countries();
        for (int i = 0; i < countries.Count; i++)
        {
            CountryRecord record = countries[i];
            if (record == null || record.kingdomId < 0L) continue;

            IReadOnlyList<CountryEvent> items = LineageLedger.CountryEvents(record.kingdomId);
            for (int j = 0; j < items.Count; j++)
            {
                CountryEvent item = items[j];
                if (item == null) continue;
                events.Add(item);
                if (item.year > 0 && item.kind == CountryEventKind.SplitFrom)
                {
                    splitChildren.Add(SplitKey(item.year, item.kingdomId));
                }
                if (item.year > 0 && (item.kind == CountryEventKind.Annexed
                    || item.kind == CountryEventKind.PartitionDissolved))
                {
                    removalHandled.Add(item.kingdomId);
                }
            }
        }

        for (int i = 0; i < events.Count; i++)
        {
            AddCountryEntry(entries, events[i], splitChildren, removalHandled);
        }

        AddWarEntries(entries, pCasualtyFactor > 0 ? pCasualtyFactor : 1);
        AddRestorationPersonalEntries(entries, countries);

        WorldChronicleBook book = new WorldChronicleBook();
        book.itemCount = entries.Count;
        if (entries.Count == 0) return book;

        entries.Sort(CompareEntries);
        WorldChronicleSection section = null;
        for (int i = 0; i < entries.Count; i++)
        {
            WorldChronicleEntry entry = entries[i];
            if (section == null || section.year != entry.year)
            {
                // 首年写「元年」：Year() 只给「一年」，卷内纪年口径归 YearLabel（旧档脏年也夹回元年，不出「零年」）。
                section = new WorldChronicleSection { year = entry.year, title = ChronicleText.YearLabel(entry.year, 1) };
                book.sections.Add(section);
            }
            section.entries.Add(entry);
        }

        if (book.sections[0].year > 1)
        {
            // 世界全史从元年起编年：第一年无大事也要有卷首，但只写定场句，不补事件。
            WorldChronicleSection opening = new WorldChronicleSection
            {
                year = 1,
                title = ChronicleText.YearLabel(1, 1)
            };
            opening.entries.Add(new WorldChronicleEntry { year = 1, rank = RankOpening, text = OpeningNotice });
            book.sections.Insert(0, opening);
            book.itemCount++;
        }

        return book;
    }

    /// <summary>同一国同一年只能有一个「分出」视角，key 用年份 + 国 id。</summary>
    private static string SplitKey(int pYear, long pKingdomId)
    {
        return pYear.ToString() + "|" + pKingdomId.ToString();
    }

    private static int CompareEntries(WorldChronicleEntry pLeft, WorldChronicleEntry pRight)
    {
        if (pLeft.year != pRight.year) return pLeft.year.CompareTo(pRight.year);
        if (pLeft.rank != pRight.rank) return pLeft.rank.CompareTo(pRight.rank);
        if (pLeft.restorationOrder != pRight.restorationOrder)
            return pLeft.restorationOrder.CompareTo(pRight.restorationOrder);
        // 同档用正文 Ordinal 定序：账本是插入序，重开/重算要拿到同一本书（§零.4 稳定性）。
        return string.CompareOrdinal(pLeft.text, pRight.text);
    }

    private static void AddCountryEntry(List<WorldChronicleEntry> pEntries, CountryEvent pEvent,
                                        HashSet<string> pSplitChildren, HashSet<long> pRemovalHandled)
    {
        if (pEvent == null || pEvent.year <= 0) return;
        pEvent = LineageLedger.ReadRestorationEvent(pEvent);

        switch (pEvent.kind)
        {
            case CountryEventKind.ImperialClaimed:
            case CountryEventKind.ImperialHonorGranted:
            case CountryEventKind.ImperialWarStarted:
            case CountryEventKind.ImperialWarWon:
            case CountryEventKind.ImperialLostMandate:
            case CountryEventKind.ImperialRestoredMandate:
            case CountryEventKind.ImperialDethroned:
                Add(pEntries, pEvent.year, RankImperial, ImperialText(pEvent), pEvent.kingdomId,
                    pEvent.relatedKingdomId, pEvent.id);
                return;
            case CountryEventKind.Founded:
                // 裂国子国同年已有 SplitFrom，不再写「子国立国」。
                if (pSplitChildren.Contains(SplitKey(pEvent.year, pEvent.kingdomId))) return;
                if (LineageLedger.TryGetCountry(pEvent.kingdomId, out CountryRecord faction) &&
                    (faction.restoration?.year == pEvent.year || faction.origin == CountryOrigins.CivilUprisingFounded)) return;
                Add(pEntries, pEvent.year, RankFounded, FoundedText(pEvent), pEvent.kingdomId);
                return;

            case CountryEventKind.SplitFrom:
                Add(pEntries, pEvent.year, RankSplit, SplitText(pEvent), pEvent.kingdomId, pEvent.relatedKingdomId);
                return;

            case CountryEventKind.DynastyChanged:
                Add(pEntries, pEvent.year, RankDynasty, DynastyText(pEvent), pEvent.kingdomId);
                return;

            case CountryEventKind.Usurped:
                Add(pEntries, pEvent.year, RankDynasty, UsurpedText(pEvent), pEvent.kingdomId);
                return;

            case CountryEventKind.CoupWithinDynasty:
                Add(pEntries, pEvent.year, RankDynasty, PalaceCoupText(pEvent), pEvent.kingdomId);
                return;

            case CountryEventKind.CivilUprising:
            case CountryEventKind.CivilUprisingOutcome:
                // 双方国史各存一条。全史只采用原朝廷视角的同一事实。
                if (!string.IsNullOrEmpty(pEvent.relatedKingdomName))
                    Add(pEntries, pEvent.year, pEvent.kind == CountryEventKind.CivilUprising ? RankDynasty : RankWarEnd,
                        pEvent.note, pEvent.kingdomId,
                        pEvent.relatedKingdomId, pEvent.id);
                return;

            case CountryEventKind.RestorationClaimed:
            case CountryEventKind.RestorationConfirmed:
            case CountryEventKind.RestorationFailed:
            case CountryEventKind.RestorationWithdrawn:
            case CountryEventKind.RestorationPeace:
                // 两国各有一条关联事实，全史只取复国新国视角；不用同名国号去重。
                CountryRecord restored;
                if (!LineageLedger.TryGetCountry(pEvent.kingdomId, out restored) || restored.restoration == null ||
                    restored.restoration.sourceKingdomId != pEvent.relatedKingdomId) return;
                Add(pEntries, pEvent.year, RankDynasty, RestorationText(pEvent, restored),
                    pEvent.kingdomId, pEvent.relatedKingdomId,
                    pEvent.kind == CountryEventKind.RestorationClaimed ? 0L : long.MaxValue - 1L);
                return;

            case CountryEventKind.Annexed:
                Add(pEntries, pEvent.year, RankEnded, AnnexedText(pEvent), pEvent.kingdomId, pEvent.relatedKingdomId);
                return;

            case CountryEventKind.PartitionDissolved:
                Add(pEntries, pEvent.year, RankEnded, PartitionDissolvedText(pEvent), pEvent.kingdomId);
                return;

            case CountryEventKind.Ended:
                // 只有国除才是「亡国」；已有 Annexed / PartitionDissolved 专条时不再重出第二条。
                if (pRemovalHandled != null && pRemovalHandled.Contains(pEvent.kingdomId)) return;
                CountryRecord ended;
                if (!LineageLedger.TryGetCountry(pEvent.kingdomId, out ended) || ended == null) return;
                if (ended.EndKind() != CountryEndKind.Removed) return;
                Add(pEntries, pEvent.year, RankEnded, EndedText(pEvent, ended), pEvent.kingdomId);
                return;
        }
        // SplitOff / Renamed / CityLost / CityTaken / Note 一律不进全史。
    }

    private static void AddWarEntries(List<WorldChronicleEntry> pEntries, int pCasualtyFactor)
    {
        IReadOnlyList<WarRecord> wars = LineageLedger.Wars();
        for (int i = 0; i < wars.Count; i++)
        {
            WarRecord war = wars[i];
            if (war == null) continue;

            if (war.startYear > 0 && !war.startUnknown)
            {
                Add(pEntries, war.startYear, RankWarStart, WarStartText(war), war.attackerKingdomId, war.defenderKingdomId);
            }

            // 起年失载不影响收场：有真实结束年就写一条，但不补假的开战年。
            if (war.ended && war.endYear > 0)
            {
                Add(pEntries, war.endYear, RankWarEnd, WarEndText(war, pCasualtyFactor), war.attackerKingdomId, war.defenderKingdomId);
            }
        }
    }

    /// <summary>继领与追尊各据本朝显式事实成条，不从战争归功之任推定接统者。</summary>
    private static void AddRestorationPersonalEntries(List<WorldChronicleEntry> pEntries,
        IReadOnlyList<CountryRecord> pCountries)
    {
        foreach (CountryRecord country in pCountries)
        {
            RestorationClaim claim = country?.restoration;
            if (claim == null) continue;
            string name = CountryHistoryReport.RestorationHistoricalName(claim, country.Name());
            KingdomLedger ledger;
            if (LineageLedger.TryGet(country.kingdomId, out ledger) && ledger.records != null)
                foreach (ReignRecord reign in ledger.records)
                    if (reign != null && reign.dynastyIndex == claim.claimedDynastyIndex
                        && reign.restorationRole == "继领" && reign.year > 0)
                        Add(pEntries, reign.year, RankDynasty, name + "，"
                            + (string.IsNullOrWhiteSpace(reign.toName) ? "继领者失载。" : reign.toName + "继领义军。"),
                            country.kingdomId, claim.sourceKingdomId, reign.seq > 0 ? reign.seq : 1L);
            string honor = CountryHistoryReport.RestorationHonorText(claim);
            if (claim.honor != null && claim.honor.year > 0 && honor.Length > 0)
                Add(pEntries, claim.honor.year, RankDynasty, name + "，" + honor,
                    country.kingdomId, claim.sourceKingdomId, long.MaxValue);
        }
    }

    private static void Add(List<WorldChronicleEntry> pEntries, int pYear, int pRank, string pText,
                            long pKingdomId = -1L, long pRelatedKingdomId = -1L, long pRestorationOrder = 0L)
    {
        if (string.IsNullOrEmpty(pText)) return;
        pEntries.Add(new WorldChronicleEntry { year = pYear, rank = pRank, text = pText,
            kingdomId = pKingdomId, relatedKingdomId = pRelatedKingdomId, restorationOrder = pRestorationOrder });
    }

    internal static string ImperialText(CountryEvent pEvent)
    {
        if (pEvent.kind == CountryEventKind.ImperialHonorGranted)
            return string.IsNullOrWhiteSpace(pEvent.note) ? string.Empty : pEvent.note.Trim();
        string name = Trim(pEvent.newName);
        if (name.Length == 0) return string.Empty;
        string other = Trim(pEvent.relatedKingdomName);
        switch (pEvent.kind)
        {
            case CountryEventKind.ImperialClaimed:
                return name + (other.Length > 0 ? "夺" + other + "帝号，称帝。" : "称帝。");
            case CountryEventKind.ImperialWarStarted:
                if (pEvent.oldName == "vacant_contest") return "帝位虚悬，" + name + "举兵伐" + other + "，争天下正统。";
                return other.Length > 0 ? name + "伐" + other + "，争天下正统。" : name + "举兵争天下正统。";
            case CountryEventKind.ImperialWarWon:
                string victory = name + (other.Length > 0 ? "胜" + other : "战胜") + "，";
                if (pEvent.oldName == "usurped") return victory + "夺其帝号。";
                if (pEvent.oldName == "defended") return victory + "帝号如故。";
                if (pEvent.oldName == "vacant") return victory + "帝号暂悬。";
                if (pEvent.oldName == "vacant_decided") return victory + "争统定鼎。";
                if (pEvent.oldName == "vacant_unclaimed") return victory + "帝位仍悬。";
                if (pEvent.oldName == "vacant_draw") return name + "与" + other + "罢兵，帝位仍悬。";
                return string.Empty;
            case CountryEventKind.ImperialLostMandate: return name + "失鼎。";
            case CountryEventKind.ImperialRestoredMandate: return name + "复鼎。";
            case CountryEventKind.ImperialDethroned:
                return pEvent.oldName == "ended" ? name + "亡，帝号绝。"
                    : pEvent.oldName == "partitioned" ? name + "断统瓦解，帝号绝。"
                    : pEvent.oldName == ImperialSystem.ForeignWarExtinction ? name + "兵祸断嗣，更朝称王，帝位暂悬。"
                    : pEvent.oldName == ImperialSystem.DynastyChanged ? name + "改朝，新君称王，帝位虚悬。"
                    : pEvent.oldName == "defeated" ? name + "去帝号，复称王。" : string.Empty;
            default: return string.Empty;
        }
    }

    private static string FoundedText(CountryEvent pEvent)
    {
        string name = EventName(pEvent);
        return name.Length == 0 ? string.Empty : name + "立国。";
    }

    private static string RestorationText(CountryEvent pEvent, CountryRecord pCountry)
    {
        RestorationClaim pClaim = pCountry.restoration;
        string name = CountryHistoryReport.RestorationHistoricalName(pClaim, EventName(pEvent));
        if (name.Length == 0) return string.Empty;
        if (pEvent.kind == CountryEventKind.RestorationConfirmed)
        {
            RestorationAccession accession = LineageLedger.ReadRestorationAccession(pCountry, pClaim.claimedDynastyIndex);
            return accession == null ? string.Empty : name + "复国，故统复续。"
                + accession.SourceText() + accession.SuccessorText();
        }
        if (pEvent.kind == CountryEventKind.RestorationFailed) return name + "复国未成。";
        if (pEvent.kind == CountryEventKind.RestorationWithdrawn) return name + "，" + pEvent.note + "。";
        if (pEvent.kind == CountryEventKind.RestorationPeace) return name + ChronicleEvents.RestorationPeaceText + "。";
        string source = Trim(pEvent.relatedKingdomName);
        string subject = string.IsNullOrEmpty(pClaim?.naming?.claimantName) ? name : name + "首领" + pClaim.naming.claimantName;
        string origin = string.IsNullOrEmpty(pClaim?.naming?.originName) ? string.Empty : "于" + pClaim.naming.originName;
        return subject + origin + "起兵，奉" + (source.Length == 0 ? "故朝" : source) + "故统。"
            + CountryHistoryReport.RestorationIdentityText(pClaim, EventName(pEvent))
            + pClaim?.naming?.PurposeText();
    }

    private static string SplitText(CountryEvent pEvent)
    {
        string child = Trim(pEvent.newName);
        if (child.Length == 0) child = RecordName(pEvent.kingdomId);
        string parent = Trim(pEvent.relatedKingdomName);
        if (parent.Length == 0) parent = RecordName(pEvent.relatedKingdomId);

        if (child.Length == 0)
        {
            if (parent.Length == 0) return string.Empty;
            child = "其国";
        }

        return parent.Length == 0 ? child + "分出。" : child + "自" + parent + "分出。";
    }

    private static string DynastyText(CountryEvent pEvent)
    {
        // 主语用改号前的国名（事件 oldName），新国号只由改号后的国名剥出——与账本定号同一条规则。
        string subject = Trim(pEvent.oldName);
        if (subject.Length == 0) subject = Trim(pEvent.newName);
        if (subject.Length == 0) subject = RecordName(pEvent.kingdomId);
        if (subject.Length == 0) return string.Empty;

        string renamed = Trim(pEvent.newName);
        string realm = RealmName.Derive(renamed.Length == 0 ? subject : renamed);
        string oldRealm = RealmName.Derive(subject);

        PolityView polity = FindPolity(pEvent);
        string cause = polity == null ? string.Empty : Trim(polity.foundingCause);
        string founder = polity == null ? string.Empty : Trim(polity.founderName);
        if (cause.Length > 0 && founder.Length > 0)
        {
            string narrativeTail = realm == oldRealm
                ? "改朝换代。"
                : "改国号曰" + ChronicleText.Quoted(realm) + "。";
            if (cause == DynastyFoundingCause.LordSuccession)
                return subject + "绝嗣无后，诸城共推领主" + founder + "代立，" + narrativeTail;
            if (cause == DynastyFoundingCause.SageSuccession)
                return subject + "久无嗣君，国人推贤者" + founder + "而立，" + narrativeTail;
            if (cause == DynastyFoundingCause.PartitionSuccession)
                return subject + "久无君而国裂，" + founder + "据土承统，" + narrativeTail;
            if (cause == DynastyFoundingCause.RestorationWithdrawal)
            {
                string note = Trim(pEvent.note).TrimEnd('。');
                return note.Length > 0 ? subject + "，" + note + "。" : subject + "去复国之号，" + narrativeTail;
            }
        }

        // 旧档或裸事件缺 foundingCause 时维持保守兼容口径。
        string tail = realm == oldRealm
            ? "改朝换代。"
            : "改国号为" + ChronicleText.Quoted(realm) + "。";
        return subject + "无嗣可继，异姓承统，" + tail;
    }

    /// <summary>异姓主动夺位改朝（Usurped）；旧档缺主谋快照时保守成文，不再混写无嗣领主。</summary>
    private static string UsurpedText(CountryEvent pEvent)
    {
        string subject = Trim(pEvent.oldName);
        if (subject.Length == 0) subject = Trim(pEvent.newName);
        if (subject.Length == 0) subject = RecordName(pEvent.kingdomId);
        if (subject.Length == 0) return string.Empty;

        string renamed = Trim(pEvent.newName);
        string realm = RealmName.Derive(renamed.Length == 0 ? subject : renamed);
        string oldRealm = RealmName.Derive(subject);
        string tail = realm.Length > 0 && realm != oldRealm
            ? "改国号曰" + ChronicleText.Quoted(realm) + "。"
            : "改朝换代。";

        CoupAttempt attempt = FindUsurpationAttempt(pEvent);
        if (attempt != null)
        {
            string actor = Trim(attempt.instigatorName);
            string actorPhrase = actor.Length > 0 ? "强臣" + actor : "强臣";
            string verb = attempt.killPredecessor ? "弑" : "废";
            string victim = Trim(attempt.targetTitle);
            if (victim.Length == 0) victim = "旧君";
            return subject + actorPhrase + "称兵作难，" + verb + victim + "自立，" + tail;
        }
        return subject + "为强臣所篡，" + tail;
    }

    /// <summary>宗室内部夺位废立（CoupWithinDynasty）：不断朝代、不改国号。</summary>
    private static string PalaceCoupText(CountryEvent pEvent)
    {
        string subject = Trim(pEvent.newName);
        if (subject.Length == 0) subject = RecordName(pEvent.kingdomId);
        if (subject.Length == 0) return string.Empty;

        CoupAttempt attempt;
        if (pEvent.coupAttemptId >= 0L && LineageLedger.TryGetCoupAttempt(pEvent.coupAttemptId, out attempt) && attempt != null)
        {
            string identity = Trim(attempt.instigatorIdentity);
            string actor = Trim(attempt.instigatorName);
            string who = identity + actor;
            if (who.Length == 0) who = "宗室";
            string verb = attempt.killPredecessor ? "弑" : "废";
            string victim = Trim(attempt.targetTitle);
            if (victim.Length == 0) victim = Trim(pEvent.oldName);
            if (victim.Length == 0) victim = "旧君";
            return subject + who + "举兵入宫，" + verb + victim + "自立。";
        }

        string note = Trim(pEvent.note).TrimEnd('。');
        return note.Length == 0 ? subject + "宗室夺位。" : subject + note + "。";
    }

    private static PolityView FindPolity(CountryEvent pEvent)
    {
        if (pEvent == null || pEvent.kingdomId < 0L) return null;
        List<PolityView> polities = LineageLedger.PolitiesOf(pEvent.kingdomId);
        if (pEvent.dynastyIndex > 0)
        {
            PolityView exact = polities.Find(p => p != null && p.index == pEvent.dynastyIndex);
            if (exact != null) return exact;
        }
        return polities.Find(p => p != null && p.index > 1 && p.foundedYear == pEvent.year);
    }

    private static CoupAttempt FindUsurpationAttempt(CountryEvent pEvent)
    {
        if (pEvent == null) return null;
        CoupAttempt attempt;
        if (pEvent.coupAttemptId >= 0L && LineageLedger.TryGetCoupAttempt(pEvent.coupAttemptId, out attempt) && attempt != null)
            return attempt;
        KingdomLedger ledger;
        if (!LineageLedger.TryGet(pEvent.kingdomId, out ledger) || ledger == null || ledger.records == null) return null;
        for (int i = ledger.records.Count - 1; i >= 0; i--)
        {
            ReignRecord reign = ledger.records[i];
            if (reign == null || reign.coupAttemptId < 0L) continue;
            if (pEvent.dynastyIndex > 0 && reign.dynastyIndex != pEvent.dynastyIndex) continue;
            if (pEvent.dynastyIndex <= 0 && reign.year != pEvent.year) continue;
            if (LineageLedger.TryGetCoupAttempt(reign.coupAttemptId, out attempt) && attempt != null)
                return attempt;
        }
        return null;
    }

    /// <summary>和平并入（宪法 5.5.5）：绝嗣无主，百姓举城归附邻国，国遂除。</summary>
    private static string AnnexedText(CountryEvent pEvent)
    {
        string name = EventName(pEvent);
        if (name.Length == 0) return string.Empty;
        string to = Trim(pEvent.relatedKingdomName);
        if (to.Length == 0) to = RecordName(pEvent.relatedKingdomId);
        return name + "绝嗣无主，百姓举城归附" + (to.Length == 0 ? "邻国" : to) + "，国遂除。";
    }

    /// <summary>断统瓦解（宪法 5.7）：久无君而国裂，诸城各自自立，国遂除。</summary>
    private static string PartitionDissolvedText(CountryEvent pEvent)
    {
        string name = EventName(pEvent);
        if (name.Length == 0) return string.Empty;
        return name + "久无君，王纲解纽，诸城各自自立，国遂除。";
    }

    private static string EndedText(CountryEvent pEvent, CountryRecord pRecord)
    {
        string name = EventName(pEvent);
        if (name.Length == 0) return string.Empty;

        string cause = Trim(pRecord.endCause);
        if (cause == CountryRemovalCause.Annexed)
        {
            string to = Trim(pRecord.endRelatedKingdomName);
            if (to.Length == 0) to = RecordName(pRecord.endRelatedKingdomId);
            return name + "绝嗣无主，百姓举城归附" + (to.Length == 0 ? "邻国" : to) + "，国遂除。";
        }
        if (cause == CountryRemovalCause.RestorationUnion)
        {
            string to = Trim(pRecord.endRelatedKingdomName);
            if (to.Length == 0) to = RecordName(pRecord.endRelatedKingdomId);
            return name + (to.Length == 0 ? "以同旗之故归并，国遂除。" : "并于" + to + "，国遂除。");
        }
        if (cause == CountryRemovalCause.Partitioned)
            return name + "久无君，王纲解纽，诸城各自自立，国遂除。";

        string king = Trim(pRecord.lastKingName);
        string destroyer = cause == CountryRemovalCause.Conquered
            ? Trim(pRecord.endRelatedKingdomName)
            : string.Empty;
        if (destroyer.Length == 0 && (cause.Length == 0 || cause == CountryRemovalCause.Conquered || cause == CountryRemovalCause.Unknown))
            destroyer = DestroyerOf(pEvent);
        // 亡国要写「谁灭谁」：优先用 v39 落盘的攻灭方，旧档再反查最后一次失城。
        if (destroyer.Length > 0)
        {
            return name + "为" + destroyer + "所灭"
                   + (king.Length == 0 ? "。" : "，末王" + king + "。");
        }
        return name + "亡" + (king.Length == 0 ? "。" : "，末王" + king + "。");
    }

    /// <summary>
    /// 灭国者：<see cref="LineageLedger.RecordCountryEnded"/> 由 KingdomEndPatch 在城已尽失时调用，
    /// 事件里只有本国终局（relatedKingdomId 恒 -1），所以反查该国最后一条失城（CityLost）——
    /// 亡国瞬间最后一次失城的受主即灭国者。旧档缺城事件、或城被野国/无主收走（不记账）时返回空。
    /// </summary>
    private static string DestroyerOf(CountryEvent pEvent)
    {
        IReadOnlyList<CountryEvent> items = LineageLedger.CountryEvents(pEvent.kingdomId);
        long bestId = -1L;
        string bestName = string.Empty;
        int bestYear = int.MinValue;

        for (int i = 0; i < items.Count; i++)
        {
            CountryEvent item = items[i];
            if (item == null || item.kind != CountryEventKind.CityLost) continue;
            if (item.relatedKingdomId < 0L || item.relatedKingdomId == pEvent.kingdomId) continue;
            if (item.year <= 0 || item.year > pEvent.year || item.year < bestYear) continue;

            bestYear = item.year;
            bestId = item.relatedKingdomId;
            bestName = Trim(item.relatedKingdomName);
        }

        if (bestName.Length == 0) bestName = RecordName(bestId);
        return bestName;
    }

    private static string WarStartText(WarRecord pWar)
    {
        string attacker = WarSide(pWar.attackerName, pWar.attackerKingdomId);
        string defender = WarSide(pWar.defenderName, pWar.defenderKingdomId);
        string title = WarTitle(pWar);
        string text = title.Length == 0
            ? attacker + "伐" + defender + "。"
            : attacker + "伐" + defender + "，役曰" + title + "。";
        // 收场标记：未结束的战争在开战条就标明「兵连不解」，已结束的靠结案条写胜负。
        if (!pWar.ended) text = text.TrimEnd('。') + "，" + ChronicleText.WarUnsettled + "。";
        return text;
    }

    private static string WarEndText(WarRecord pWar, int pCasualtyFactor)
    {
        string attacker = WarSide(pWar.attackerName, pWar.attackerKingdomId);
        string defender = WarSide(pWar.defenderName, pWar.defenderKingdomId);
        string title = WarTitle(pWar);
        string subject = title.Length == 0 ? attacker + "伐" + defender : title;

        // 胜负直写「胜/败」：旧稿一律用「克之/却敌」，读不出谁输了（2026-11-11 实机反馈）。
        string outcome;
        switch (pWar.winner)
        {
            case LineageLedger.WAR_WINNER_ATTACKERS:
                outcome = attacker + "胜，" + defender + "败";
                break;
            case LineageLedger.WAR_WINNER_DEFENDERS:
                outcome = defender + "胜，" + attacker + "败";
                break;
            case LineageLedger.WAR_WINNER_PEACE:
                outcome = "两国罢兵";
                break;
            default:
                outcome = "胜负未分";
                break;
        }

        string text = subject + "罢，" + outcome + "。";
        // 双方伤亡都可考、且确实有人死亡时才写；人口/伤亡用阿拉伯数字（§五）。
        if (pWar.deadAttackers >= 0 && pWar.deadDefenders >= 0)
        {
            long dead = ((long)pWar.deadAttackers + pWar.deadDefenders) * pCasualtyFactor;
            if (dead > 0) text += "两国死者" + dead.ToString() + "人。";
        }

        return text;
    }

    /// <summary>战名：先补成有宾语的叫法（复用国史取名规则），再补「之役」并加引号。</summary>
    private static string WarTitle(WarRecord pWar)
    {
        string name = Trim(ChronicleExport.CountryWarName(pWar));
        return ChronicleText.WarTitle(name);
    }

    /// <summary>国名：先取事件现场快照，缺失再查档案；战争两侧同理。</summary>
    private static string WarSide(string pName, long pKingdomId)
    {
        string name = Trim(pName);
        if (name.Length > 0) return name;
        name = RecordName(pKingdomId);
        return name.Length == 0 ? "邻国" : name;
    }

    private static string EventName(CountryEvent pEvent)
    {
        string name = Trim(pEvent.newName);
        return name.Length == 0 ? RecordName(pEvent.kingdomId) : name;
    }

    private static string RecordName(long pKingdomId)
    {
        CountryRecord record;
        if (!LineageLedger.TryGetCountry(pKingdomId, out record) || record == null) return string.Empty;
        return Trim(record.Name());
    }

    private static string Trim(string pText)
    {
        return pText == null ? string.Empty : pText.Trim();
    }
}
