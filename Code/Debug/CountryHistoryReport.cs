using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>国家史里的关系边：分裂的母国/子国，名称在出报告时解析。</summary>
internal sealed class CountryRelation
{
    public string kind = string.Empty;       // SplitFrom / SplitOff
    public long kingdomId = -1L;
    public string name = string.Empty;
    public int year;
    public bool current;                     // 对方是否仍存续
}

/// <summary>显式接统链的一段；保留国家与朝次边界，不并写各国的任期。</summary>
internal sealed class RestorationStage
{
    public PolityView polity;
    public string historicalName = string.Empty;
    public string honorText = string.Empty;
    public int honorYear = -1;
    public List<ReignRecord> reigns = new List<ReignRecord>();
}

/// <summary>
/// 国家史只读模型（D103/D）。只认账本，不读活 Kingdom：
/// 亡国后仍能按 kingdomId 打开，现任统计不混进历史快照。
/// </summary>
internal sealed class CountryHistoryReport
{
    public long kingdomId = -1L;
    public string firstName = string.Empty;
    public string lastName = string.Empty;
    public List<string> nameHistory = new List<string>();
    public int firstSeenYear = -1;
    public int foundedYear = -1;
    public bool foundedKnown;
    public int endedYear = -1;
    public bool endedKnown;
    public string endKind = string.Empty;
    public string foundingCause = string.Empty;
    public string prevPolityRealm = string.Empty;
    public string endedByName = string.Empty;
    public string endedNextRealm = string.Empty;
    public string endCause = string.Empty;
    public string endRelatedKingdomName = string.Empty;

    /// <summary>立国来源（CountryOrigins，v19 起入档）。空串＝失载，旧档不回填、不推断。</summary>
    public string origin = string.Empty;

    /// <summary>由哪一国分出（断统割据/叛乱建国）；-1 表示无来源国或失载。</summary>
    public long originKingdomId = -1L;
    public long lastKingId = -1L;
    public string lastKingName = string.Empty;
    public int endCities = -1;
    public int endPopulation = -1;
    public bool endStatsKnown;
    public int currentYear;

    public List<CountryEvent> events = new List<CountryEvent>();
    public List<CountryRelation> relations = new List<CountryRelation>();
    public List<DynastyEpoch> epochs = new List<DynastyEpoch>();
    // 整国朝表（不随政体切片）：国号沿革要按整国铺，切了只剩本朝的名字。
    public List<PolityView> polities = new List<PolityView>();
    public List<ReignRecord> reigns = new List<ReignRecord>();
    public string restorationStatus = string.Empty;
    public string restorationWithdrawalText = string.Empty;
    public RestorationAccession restoration;
    public string restorationSourceName = string.Empty;
    public string restorationClaimantName = string.Empty;
    public string restorationOriginName = string.Empty;
    public string foundingKinshipText = string.Empty;
    public readonly List<(int year, long reignId, string text)> militaryAccounts = new();
    public string restorationPurposeText = string.Empty;
    public string restorationIdentityText = string.Empty;
    public string restorationHistoricalName = string.Empty;
    public int restorationYear = -1;
    public int restorationResolvedYear = -1;
    public List<RestorationStage> restorationStages = new List<RestorationStage>();
    public int RulerCount
    {
        get
        {
            if (restorationStages.Count <= 1) return reigns.Count;
            int count = 0;
            foreach (RestorationStage stage in restorationStages) count += stage.reigns.Count;
            return count;
        }
    }
    // v10 逐战事实；旧档为空时国史战事回退 ReignEvent.WAR 平铺（D107）。
    public List<WarRecord> warRecords = new List<WarRecord>();
    internal readonly Dictionary<long, WarRecord> warsById = new Dictionary<long, WarRecord>();

    /// <summary>本次报告覆盖的朝次（1 起）；0 = 未指定（等于本朝）。</summary>
    public int polityIndex;
    /// <summary>该国政体总数（已终政体 + 本朝）；0 = 无档案。</summary>
    public int polityCount;
    /// <summary>所览政体的国名（前朝与今名可能不同）。</summary>
    public string polityName = string.Empty;
    /// <summary>世系切片前被略过的任数：国史仍按全史排「第 N 任」，不从每朝重新数。</summary>
    public int reignOffset;

    // 国势统计：只数账本里已有的 kind，不解析文本。
    public int wars;
    public int diplomacy;
    public int disasters;
    public int territory;
    public int revolts;
    public int laws;
    public int people;
    public int builds;

    // 在位纪略汇总：只累计有快照的记录，失载不按 0 算。
    public int warWon;
    public int warLost;
    public int warPeace;
    public int deadOurs;
    public int deadTheirs;
    public int historyWarCount;

    /// <summary>国祚起点：建国年可考用建国年，否则退到始见年（并标部分可考）。</summary>
    public int SpanStart { get { return foundedKnown && foundedYear > 0 ? foundedYear : firstSeenYear; } }

    /// <summary>国祚终点：已亡用终结年，存续算到今年。</summary>
    public int SpanEnd { get { return endedKnown && endedYear > 0 ? endedYear : currentYear; } }

    /// <summary>国祚年数（元年算一年）；起点不可考返回 -1。</summary>
    public int SpanYears
    {
        get
        {
            if (restorationStages.Count > 1)
            {
                var stages = restorationStages.ConvertAll(stage => stage.polity);
                return RestorationContinuity.Years(stages, currentYear);
            }
            return InclusiveYears(SpanStart, SpanEnd);
        }
    }

    /// <summary>部分可考：建国年或终局统计缺失时显示标记，不伪装完整（D103/f）。</summary>
    public bool PartialKnown
    {
        get { return !foundedKnown || (endedKnown && !endStatsKnown); }
    }

    public string SpanText()
    {
        string text = SpanText(SpanStart, SpanEnd, endedKnown);
        return restorationStages.Count > 1 ? text + " · 法统累计" + ChronicleEvents.CountText(SpanYears) + "年（不计中断）" : text;
    }

    /// <summary>目录行用的轻量存续文本：只读一个政体，不建报告、不扫事件。</summary>
    public static string SpanText(PolityView pPolity, int pCurrentYear)
    {
        if (pPolity == null) return "始见不可考";

        int start = pPolity.foundedYear > 0 ? pPolity.foundedYear : pPolity.firstSeenYear;
        int end = pPolity.endedKnown && pPolity.endedYear > 0 ? pPolity.endedYear : pCurrentYear;
        string text = SpanText(start, end, pPolity.endedKnown);
        List<PolityView> stages = RestorationContinuity.Stages(pPolity.kingdomId, pPolity.index);
        return stages.Count > 1 ? text + " · 法统累计" + ChronicleEvents.CountText(RestorationContinuity.Years(stages, pCurrentYear)) + "年（不计中断）" : text;
    }

    private static string SpanText(int pStart, int pEnd, bool pEnded)
    {
        if (pStart <= 0) return pEnded ? ChronicleEvents.YearText(pEnd) + "亡国（始见不可考）" : "始见不可考";

        int years = InclusiveYears(pStart, pEnd);
        return pEnded
            ? ChronicleEvents.YearText(pStart) + " — " + ChronicleEvents.YearText(pEnd)
              + "（" + ChronicleEvents.CountText(years) + "年）"
            : ChronicleEvents.YearText(pStart) + " — 今（" + ChronicleEvents.CountText(years) + "年）";
    }

    /// <summary>
    /// 政体国祚年数（元年算一年）：起年不可考时退到始见年当地下限，仍不可考返回 -1。
    /// 前朝与本朝同一口径；目录与详情都只认这一个。
    /// </summary>
    public static int PolityYears(PolityView pPolity, int pCurrentYear)
    {
        if (pPolity == null) return -1;
        List<PolityView> stages = RestorationContinuity.Stages(pPolity.kingdomId, pPolity.index);
        if (stages.Count > 1) return RestorationContinuity.Years(stages, pCurrentYear);

        int start = pPolity.foundedYear > 0 ? pPolity.foundedYear : pPolity.firstSeenYear;
        int end = pPolity.endedKnown && pPolity.endedYear > 0 ? pPolity.endedYear : pCurrentYear;
        return InclusiveYears(start, end);
    }

    internal static int InclusiveYears(int pStart, int pEnd)
    {
        return pStart > 0 ? Math.Max(1, pEnd - pStart + 1) : -1;
    }

    /// <summary>
    /// 政体可考性：起年不可考，或该前朝是按证据推导补出来的（无当时的城/民快照）。
    /// 不把「前朝本来就不存城民」当成失载——那会把每个前朝都标成部分。
    /// </summary>
    public static bool IsPolityPartial(PolityView pPolity)
    {
        if (pPolity == null) return true;
        return pPolity.foundedYear <= 0 || pPolity.derived;
    }

    /// <summary>
    /// 目录行/导出共用的末王名：冻结名优先，退最后一条继位记录，最后用调用方给的缺载文案。
    /// 文案由调用方传入，UI 可走双语键，导出仍写「失载」。
    /// </summary>
    public static string LastKingName(CountryRecord pRecord, string pFallback)
    {
        if (pRecord == null) return pFallback;
        if (!string.IsNullOrEmpty(pRecord.lastKingName)) return pRecord.lastKingName;

        KingdomLedger ledger;
        if (LineageLedger.TryGet(pRecord.kingdomId, out ledger) && ledger != null)
            return LastKingName(string.Empty, ledger.records, pFallback);

        return pFallback;
    }

    /// <summary>报告/导出共用的末王名：冻结名优先，退最后一条继位记录。</summary>
    public static string LastKingName(string pFrozen, IReadOnlyList<ReignRecord> pReigns,
                                      string pFallback)
    {
        if (!string.IsNullOrEmpty(pFrozen)) return pFrozen;
        if (pReigns != null)
        {
            for (int i = pReigns.Count - 1; i >= 0; i--)
            {
                ReignRecord record = pReigns[i];
                if (record != null && !string.IsNullOrEmpty(record.toName)) return record.toName;
            }
        }
        return pFallback;
    }

    /// <summary>从账本组装本朝国史；国家从未入档时返回空报告，不抛。</summary>
    public static CountryHistoryReport Build(long pKingdomId, int pCurrentYear)
    {
        return Build(pKingdomId, pCurrentYear, 0);
    }

    /// <summary>
    /// 从账本组装某一政体的国史（D109）。pPolityIndex 自 1 起，0 或越界一律取本朝。
    /// 政体数对不上朝数（旧档裁剪）时不做切片，退化为整国，宁可多写也不写错。
    /// </summary>
    public static CountryHistoryReport Build(long pKingdomId, int pCurrentYear, int pPolityIndex)
    {
        CountryHistoryReport report = new CountryHistoryReport
        {
            kingdomId = pKingdomId,
            currentYear = pCurrentYear
        };

        CountryRecord record;
        if (!LineageLedger.TryGetCountry(pKingdomId, out record) || record == null) return report;

        List<PolityView> polities = LineageLedger.PolitiesOf(pKingdomId);
        report.polityCount = polities.Count;
        PolityView polity = null;
        if (polities.Count > 0)
        {
            int index = pPolityIndex;
            if (index <= 0 || index > polities.Count) index = polities.Count;
            polity = polities[index - 1];
            report.polityIndex = polity.index;
            report.polityName = polity.name ?? string.Empty;
        }

        report.firstName = record.FirstName();
        report.lastName = record.Name();
        report.nameHistory.AddRange(record.nameHistory);
        report.polities.AddRange(polities);
        report.firstSeenYear = record.firstSeenYear;
        int founded_year = record.CurrentFoundedYear();
        report.foundedYear = founded_year;
        report.foundedKnown = founded_year > 0;
        report.endedYear = record.EndedYear();
        report.endedKnown = record.HasEnded();
        report.endKind = record.EndKind();
        report.lastKingId = record.lastKingId;
        report.lastKingName = record.lastKingName ?? string.Empty;
        report.endCities = record.endCities;
        report.endPopulation = record.endPopulation;
        report.endStatsKnown = record.endStatsKnown;
        report.origin = record.origin ?? string.Empty;
        report.originKingdomId = record.originKingdomId;

        if (polity != null)
        {
            report.firstName = !string.IsNullOrEmpty(polity.firstName)
                ? polity.firstName
                : (polity.name ?? string.Empty);
            report.restoration = polity.restoration;
            report.foundedYear = polity.foundedYear;
            report.foundedKnown = polity.foundedYear > 0;
            report.endedYear = polity.endedYear;
            report.endedKnown = polity.endedKnown;
            report.endKind = polity.endKind ?? string.Empty;
            report.foundingCause = polity.foundingCause ?? string.Empty;
            report.prevPolityRealm = polity.prevPolityRealm ?? string.Empty;
            report.endedByName = polity.endedByName ?? string.Empty;
            report.endedNextRealm = polity.endedNextRealm ?? string.Empty;
            report.endCause = polity.endCause ?? string.Empty;
            report.endRelatedKingdomName = polity.endRelatedKingdomName ?? string.Empty;
            report.lastKingId = -1L;
            report.lastKingName = polity.lastKingName ?? string.Empty;
            if (polity.current)
            {
                report.lastKingId = record.lastKingId;
                report.lastKingName = record.lastKingName ?? string.Empty;
                report.endCities = record.endCities;
                report.endPopulation = record.endPopulation;
                report.endStatsKnown = record.endStatsKnown;
                if (string.IsNullOrEmpty(report.endCause) && report.endKind == CountryEndKind.Removed)
                {
                    report.endCause = record.endCause ?? string.Empty;
                    report.endRelatedKingdomName = record.endRelatedKingdomName ?? string.Empty;
                }
            }
            else
            {
                // 前朝不存城/民：不拿本朝的数字冒充。
                report.endCities = -1;
                report.endPopulation = -1;
                report.endStatsKnown = false;
            }
        }

        report.AddRestoration(record);
        report.AddFoundingKinship(record);
        report.AddEvents(pKingdomId);

        KingdomLedger ledger;
        if (LineageLedger.TryGet(pKingdomId, out ledger) && ledger != null)
        {
            report.epochs.AddRange(DynastyEpochs.Build(ledger));
            report.AddReigns(ledger, polity);
        }

        // 逐战事实优先；旧档没有 wars 时为空，导出层回退旧事件平铺（D107）。
        report.warRecords.AddRange(LineageLedger.GetWarsForKingdom(pKingdomId));
        foreach (WarRecord war in report.warRecords) report.warsById[war.id] = war;
        report.TrimToPolity();
        report.militaryAccounts.AddRange(MilitaryAccounts(report.kingdomId, report.polityIndex));

        report.events.Sort(CompareEvents);
        report.BuildRelations();

        report.Summarize();
        report.historyWarCount = report.warRecords.Count > 0 ? report.warRecords.Count
            : report.warWon + report.warLost + report.warPeace;
        // 聚合汇总保留各阶段自己的逐国战果解释；原始任期与战录不并写到本国集合。
        var warIds = new HashSet<long>();
        foreach (WarRecord war in report.warRecords) warIds.Add(war.id);
        foreach (RestorationStage stage in report.restorationStages)
        {
            if (stage.polity.kingdomId == pKingdomId && stage.polity.index == report.polityIndex) continue;
            var previous = new CountryHistoryReport { kingdomId = stage.polity.kingdomId,
                polityIndex = stage.polity.index, currentYear = pCurrentYear,
                foundedYear = stage.polity.foundedYear, foundedKnown = stage.polity.foundedYear > 0,
                firstSeenYear = stage.polity.firstSeenYear, endedYear = stage.polity.endedYear,
                endedKnown = stage.polity.endedKnown,
                polityCount = LineageLedger.PolitiesOf(stage.polity.kingdomId).Count };
            previous.reigns.AddRange(stage.reigns);
            previous.polities.AddRange(LineageLedger.PolitiesOf(stage.polity.kingdomId));
            previous.warRecords.AddRange(LineageLedger.GetWarsForKingdom(stage.polity.kingdomId));
            previous.TrimToPolity();
            previous.Summarize();
            report.warWon += previous.warWon; report.warLost += previous.warLost;
            report.warPeace += previous.warPeace;
            report.deadOurs += previous.deadOurs; report.deadTheirs += previous.deadTheirs;
            report.wars += previous.wars; report.diplomacy += previous.diplomacy;
            report.disasters += previous.disasters; report.territory += previous.territory;
            report.revolts += previous.revolts; report.laws += previous.laws;
            report.people += previous.people; report.builds += previous.builds;
            if (previous.warRecords.Count == 0)
                report.historyWarCount += previous.warWon + previous.warLost + previous.warPeace;
            else foreach (WarRecord war in previous.warRecords)
                if (warIds.Add(war.id)) report.historyWarCount++;
        }
        return report;
    }

    internal static IEnumerable<(int year, long reignId, string text)> MilitaryAccounts(long kingdomId, int polityIndex)
    {
        foreach (CoupAttempt attempt in LineageLedger.CancelledCoups(kingdomId, polityIndex))
            yield return (attempt.startedYear, attempt.targetReignId, attempt.instigatorName + "谋位而止，未行废立。");
        foreach (MilitarySuccessionCase item in LineageLedger.MilitarySuccessions(kingdomId))
        {
            if (item.dynastyIndex != polityIndex || item.year < 0) continue;
            string lead = item.coupId >= 0 ? "宫变后" : "地方兵变";
            if (item.result == "Cancelled" && item.coupId >= 0 &&
                LineageLedger.TryGetCoupAttempt(item.coupId, out CoupAttempt blocked) &&
                blocked.state == CoupStates.Cancelled && !blocked.oldReignEnded)
            {
                continue;
            }

            bool armed = item.warId >= 0;
            int support = 0;
            foreach (LoyalistCityFact city in item.cities ?? new List<LoyalistCityFact>())
                if (city != null && item.supportedActorId > 0 && city.supportedActorId == item.supportedActorId &&
                    (city.mobilized || city.action == (int)LoyalistResponsePlanner.ResponseAction.VoiceSupport))
                    support++;

            if (item.supportedActorId > 0 && (armed || support > 0))
            {
                string target = LineageLedger.Graph.TryGet(item.supportedActorId, out KinNode node) &&
                    !string.IsNullOrEmpty(node.name) ? node.name : "失名之人";
                yield return (item.year, item.targetReignId, lead + "，" +
                    (armed ? "举兵奉" : "有城声援") + target + "。");
            }

            if (!armed || !item.closureObserved || item.settledYear < 0) continue;
            string outcome = item.result switch
            {
                "Peace" => "议和罢兵。",
                "Defeat" => "举兵方败。",
                "VictoryPendingTransfer" => "举兵方胜，待定王位。",
                "VictoryWithoutControl" => "举兵方胜，未据朝廷。",
                "VictoryWithoutAccession" => "举兵方胜，拥立者未即位。",
                _ => string.Empty
            };
            if (outcome.Length > 0)
                yield return (item.settledYear, -1L, lead + "，" + outcome);
        }
    }

    private void AddRestoration(CountryRecord pCountry)
    {
        RestorationClaim claim = pCountry.restoration;
        if (claim == null || claim.claimedDynastyIndex != polityIndex) return;
        restorationStatus = LineageLedger.ReadRestorationStatus(pCountry);
        restorationYear = claim.year;
        restorationResolvedYear = claim.resolvedYear;
        if (claim.status == RestorationStatus.Withdrawn)
        {
            foreach (CountryEvent item in LineageLedger.CountryEvents(kingdomId))
                if (item.kind == CountryEventKind.RestorationWithdrawn &&
                    item.year == claim.resolvedYear && item.relatedKingdomId == claim.sourceKingdomId)
                { restorationWithdrawalText = item.note; break; }
            if (string.IsNullOrEmpty(restorationWithdrawalText)) restorationWithdrawalText = "撤复国之称";
        }
        restorationIdentityText = RestorationIdentityText(claim, polityName);
        restorationHistoricalName = RestorationHistoricalName(claim, polityName);
        if (claim.naming != null)
        {
            restorationClaimantName = claim.naming.claimantName ?? string.Empty;
            restorationOriginName = claim.naming.originName ?? string.Empty;
            restorationPurposeText = claim.naming.PurposeText();
        }
        CountryRecord source;
        if (LineageLedger.TryGetCountry(claim.sourceKingdomId, out source))
        {
            List<PolityView> sourcePolities = LineageLedger.PolitiesOf(claim.sourceKingdomId);
            PolityView old = sourcePolities.Find(p => p.index == claim.sourceDynastyIndex);
            if (old != null) restorationSourceName = old.name ?? string.Empty;
            restorationPurposeText += RestorationKinshipText(claim, source, old);
        }
        else
        {
            restorationPurposeText += RestorationKinshipText(claim, null, null);
        }
        KinNode person;
        if (string.IsNullOrEmpty(restorationClaimantName) && LineageLedger.Graph.TryGet(claim.claimantId, out person))
            restorationClaimantName = person.name ?? string.Empty;
        List<PolityView> stages = RestorationContinuity.Stages(kingdomId, polityIndex);
        if (stages.Count <= 1) return;
        foreach (PolityView stage in stages) AddRestorationStage(stage.kingdomId, stage.index);
    }

    private static string RestorationKinshipText(RestorationClaim pClaim, CountryRecord pSource, PolityView pPolity)
    {
        DynastyRecord dynasty = pSource?.dynasties?.Find(item => item != null && item.index == pClaim.sourceDynastyIndex);
        ReignRecord last = null;
        if (pPolity?.endedKnown == true && LineageLedger.TryGet(pSource.kingdomId, out KingdomLedger ledger))
            last = ledger.records?.FindLast(reign => reign != null && reign.dynastyIndex == pPolity.index &&
                reign.reignEndYear == pPolity.endedYear && reign.year <= pPolity.endedYear &&
                reign.toId > 0L && !reign.IsRebelLeader && reign.accessionKind != AccessionKinds.Provisional);

        long lastId = last?.toId ?? (pPolity?.current == true && pPolity.endedKnown ? pSource.lastKingId : -1L);
        string lastName = last?.toName ?? (pPolity?.current == true && pPolity.endedKnown
            ? pSource.lastKingName : pPolity?.lastKingName);
        if (last != null && !string.IsNullOrEmpty(last.EffectivePosthumous))
            lastName = ChronicleExport.KingTitle(last, pPolity.name);

        string claimant = pClaim.naming?.claimantName;
        if (string.IsNullOrEmpty(claimant) && LineageLedger.Graph.TryGet(pClaim.claimantId, out KinNode node))
            claimant = node.name;
        claimant = string.IsNullOrEmpty(claimant) ? "起兵者" : "起兵者" + claimant;

        RestorationSuccessFact success = pClaim.success;
        bool confirmed = pClaim.status == RestorationStatus.Confirmed;
        bool proven = confirmed && success != null && success.actorId > 0L && success.reignId >= 0L &&
            success.year == pClaim.confirmedYear;
        if (proven && success.actorId == pClaim.claimantId)
            return RestorationRoleKinship(claimant + "亦为接统者", pClaim.claimantId, dynasty, lastId, lastName);

        string text = RestorationRoleKinship(claimant, pClaim.claimantId, dynasty, lastId, lastName);
        if (proven)
            return text + RestorationRoleKinship("接统者" + success.actorName, success.actorId, dynasty, lastId, lastName);
        return confirmed ? text + "接统者亲缘失载。" : text;
    }

    private static string RestorationRoleKinship(string pWho, long pActorId, DynastyRecord pDynasty,
        long pLastId, string pLastName)
    {
        long founderId = pDynasty?.founderId ?? -1L;
        string founder = "故朝太祖" + pDynasty?.founderName;
        if (founderId > 0L && founderId == pLastId)
            return pWho + "：" + KinshipClause(pActorId, founderId, "故朝太祖兼末君" + pDynasty.founderName) + "。";
        return pWho + "：" + KinshipClause(pActorId, founderId, founder) + "，" +
            KinshipClause(pActorId, pLastId, "故朝末君" + pLastName) + "。";
    }

    private static string KinshipClause(long pActorId, long pRulerId, string pRuler)
    {
        if (pActorId > 0L && pActorId == pRulerId) return "即" + pRuler + "本人";
        KinshipResult relation = KinshipRules.Describe(LineageLedger.Graph, pRulerId, pActorId);
        return relation.related ? "为" + pRuler + "之" + relation.term : "与" + pRuler + "的亲缘失载";
    }

    private void AddFoundingKinship(CountryRecord pCountry)
    {
        if (polityIndex != 1 || !foundedKnown || !string.IsNullOrEmpty(restorationStatus) ||
            (origin != CountryOrigins.UprisingFounded && origin != CountryOrigins.RebellionFounded) ||
            !LineageLedger.TryGet(originKingdomId, out KingdomLedger source) || source?.records == null)
            return;

        DynastyRecord root = pCountry.Root();
        if (root == null || root.founderId <= 0L || root.foundedYear != foundedYear) return;
        // 严格夹在任期内才可断定当时谁在位；同年换君而无更细时点的资料保留失载。
        ReignRecord ruler = source.records.Find(reign => reign != null && reign.year < foundedYear &&
            (reign.reignEndYear > foundedYear || (reign.reignEndYear < 0 && string.IsNullOrEmpty(reign.endKind))) && reign.toId > 0L &&
            !reign.IsRebelLeader && reign.accessionKind != AccessionKinds.Provisional);
        if (ruler == null || string.IsNullOrEmpty(ruler.toName)) return;

        var ancestors = LineageLedger.Graph.Ancestors(root.founderId, KinshipRules.DEFAULT_DEPTH);
        ReignRecord ancestor = null;
        int distance = int.MaxValue;
        foreach (ReignRecord reign in source.records)
        {
            if (reign == null || reign.dynastyIndex != ruler.dynastyIndex || reign.year > foundedYear ||
                reign.IsRebelLeader || reign.accessionKind == AccessionKinds.Provisional ||
                !ancestors.TryGetValue(reign.toId, out AncestorStep step) ||
                step.distance == 0 || step.distance >= distance) continue;
            ancestor = reign;
            distance = step.distance;
        }
        if (ancestor == null) return;
        string title = string.IsNullOrEmpty(ancestor.EffectivePosthumous)
            ? ancestor.toName : ChronicleExport.KingTitle(ancestor, source.name);
        if (string.IsNullOrEmpty(title)) return;
        string sourceRealm = string.IsNullOrEmpty(ruler.realm) ? RealmName.Derive(source.name) : ruler.realm;
        if (string.IsNullOrEmpty(sourceRealm)) return;
        foundingKinshipText = root.founderName + KinshipClause(root.founderId, ancestor.toId, title) +
            "。其起兵另立" + ChronicleText.Quoted(firstName) + "时，" + sourceRealm + "朝" + ruler.toName + "仍在位。";
    }

    private void AddRestorationStage(long pKingdomId, int pDynastyIndex)
    {
        PolityView polity = LineageLedger.PolitiesOf(pKingdomId).Find(p => p.index == pDynastyIndex);
        if (polity == null) return;
        var stage = new RestorationStage { polity = polity };
        CountryRecord country;
        if (LineageLedger.TryGetCountry(pKingdomId, out country)
            && country.restoration != null && country.restoration.claimedDynastyIndex == pDynastyIndex)
        {
            RestorationClaim claim = country.restoration;
            stage.historicalName = RestorationHistoricalName(claim, polity.name);
            stage.honorText = RestorationHonorText(claim);
            stage.honorYear = claim.honor?.year ?? -1;
        }
        KingdomLedger ledger;
        if (LineageLedger.TryGet(pKingdomId, out ledger) && ledger != null && ledger.records != null)
            foreach (ReignRecord record in ledger.records)
                if (record != null && record.dynastyIndex == pDynastyIndex) stage.reigns.Add(record);
        restorationStages.Add(stage);
    }

    /// <summary>史称只据冻结起兵地、原首领和起兵年；不从现都推造东、西。</summary>
    internal static string RestorationHistoricalName(RestorationClaim pClaim, string pFallback)
    {
        string realm = pClaim?.naming?.realm?.Trim() ?? string.Empty;
        string origin = pClaim?.naming?.originName?.Trim() ?? string.Empty;
        string claimant = pClaim?.naming?.claimantName?.Trim() ?? string.Empty;
        string name = pClaim?.status == RestorationStatus.Confirmed
            ? pClaim.naming?.restoredName : pClaim?.naming?.uprisingName;
        if (string.IsNullOrEmpty(name))
            name = realm.Length > 0 ? origin + realm : (pFallback ?? string.Empty).Trim();
        if (name.Length == 0) name = "复国之军";
        if (pClaim == null) return name;
        string year = pClaim.year > 0 ? ChronicleEvents.YearText(pClaim.year) + "起兵" : "起兵年失载";
        return name + "（" + (claimant.Length > 0 ? claimant + "，" : "首领失载，") + year + "）";
    }

    internal static string RestorationArmyName(RestorationClaim pClaim)
    {
        if (!string.IsNullOrEmpty(pClaim?.naming?.uprisingName)) return pClaim.naming.uprisingName;
        string realm = pClaim?.naming?.realm?.Trim() ?? string.Empty;
        return realm.Length == 0 ? string.Empty : "复" + realm + "军";
    }

    internal static string RestorationIdentityText(RestorationClaim pClaim, string pFallback)
    {
        string realm = pClaim?.naming?.realm?.Trim() ?? string.Empty;
        string army = RestorationArmyName(pClaim);
        string self = realm.Length == 0 ? "起兵自号失载。" : "自号" + ChronicleText.Quoted(realm) + "。";
        return self + (army.Length == 0 ? string.Empty : "军称" + ChronicleText.Quoted(army) + "。")
            + "史称" + ChronicleText.Quoted(RestorationHistoricalName(pClaim, pFallback)) + "。";
    }

    internal static string RestorationHonorText(RestorationClaim pClaim)
    {
        if (pClaim?.honor == null) return string.Empty;
        string grantor = pClaim.honor.grantorName?.Trim() ?? string.Empty;
        string recipient = pClaim.honor.recipientName?.Trim() ?? string.Empty;
        if (grantor.Length == 0 || recipient.Length == 0) return "追尊授受失载。";
        string rank = pClaim.honor.rank?.Trim() ?? string.Empty;
        string posthumous = pClaim.honor.posthumous?.Trim() ?? string.Empty;
        return grantor + "追尊起兵首领" + recipient + (rank.Length == 0 ? string.Empty : "为" + rank)
            + "。" + (posthumous.Length == 0 ? string.Empty : "原谥" + ChronicleText.Quoted(posthumous) + "。");
    }

    /// <summary>一国全部国家级事件（不裁，裁在 TrimToPolity 统一做）。</summary>
    private void AddEvents(long pKingdomId)
    {
        IReadOnlyList<CountryEvent> source = LineageLedger.CountryEvents(pKingdomId);
        for (int i = 0; i < source.Count; i++)
        {
            if (source[i] != null) events.Add(LineageLedger.ReadRestorationEvent(source[i]));
        }
    }

    /// <summary>
    /// 世系只取本政体那一段。朝数与政体数对不上（旧档裁剪、迁移失败）时铺全部，
    /// 不猜某一任属于哪一朝。
    /// </summary>
    private void AddReigns(KingdomLedger pLedger, PolityView pPolity)
    {
        if (pLedger == null || pLedger.records == null) return;

        if (pPolity == null) { reigns.AddRange(pLedger.records); return; }
        for (int i = 0; i < pLedger.records.Count; i++)
        {
            ReignRecord item = pLedger.records[i];
            if (item == null || item.dynastyIndex != pPolity.index) continue;
            if (reigns.Count == 0) reignOffset = i;
            reigns.Add(item);
        }
    }

    /// <summary>
    /// 按政体年窗口裁事件与逐战事实。单朝国家不动：窗口等于整国，裁了只会丢东西。
    /// 起年失载的旧战事不硬塞进某一朝。
    /// </summary>
    private void TrimToPolity()
    {
        if (polityCount <= 0) return;

        int from = SpanStart;
        int to = SpanEnd;
        if (polityCount > 1 && from > 0 && to >= from)
            events.RemoveAll(pEvent => pEvent == null || pEvent.year > to || pEvent.year < from &&
                !(polityIndex == 1 && origin == CountryOrigins.CivilUprisingFounded &&
                  pEvent.kind == CountryEventKind.CivilUprising && pEvent.relatedKingdomId == originKingdomId));

        warRecords.RemoveAll(delegate(WarRecord pWar)
        {
            if (pWar == null) return true;
            if (polityCount <= 1) return false;
            WarParticipantRecord participant = pWar.ParticipantOf(kingdomId);
            return !IncludesWarStart(pWar, participant) && !IncludesWarYear(WarExitYear(pWar, participant));
        });
    }

    internal bool IncludesWarYear(int pYear)
    {
        if (pYear <= 0) return false;
        if (polityCount <= 1) return true;
        if (pYear < SpanStart || pYear > SpanEnd) return false;
        return !polities.Exists(polity => polity.index > polityIndex && polity.foundedYear > 0
            && polity.foundedYear <= pYear);
    }

    internal bool IncludesWarStart(WarRecord pWar, WarParticipantRecord pParticipant)
    {
        int year = WarJoinYear(pWar, pParticipant);
        if (year <= 0) return false;
        if (pParticipant != null && pParticipant.reignId >= 0)
            return reigns.Exists(reign => reign != null && reign.reignId == pParticipant.reignId);
        return IncludesWarYear(year);
    }

    internal static int WarJoinYear(WarRecord pWar, WarParticipantRecord pParticipant)
    {
        if (pParticipant != null)
            return pParticipant.source == "LateUnknown" ? -1 : pParticipant.joinedYear;
        return pWar.startUnknown ? -1 : pWar.startYear;
    }

    internal static int WarExitYear(WarRecord pWar, WarParticipantRecord pParticipant)
    {
        if (pParticipant != null && pParticipant.endYear > 0) return pParticipant.endYear;
        return pWar.ended ? pWar.endYear : -1;
    }

    internal static bool LeftWarEarly(WarRecord pWar, WarParticipantRecord pParticipant)
    {
        return pParticipant != null && pParticipant.endYear > 0
            && (pParticipant.leftBeforeWarEnd || !pWar.ended || pWar.endYear <= 0 || pParticipant.endYear < pWar.endYear);
    }

    internal static string TransferKind(CountryEvent pEvent)
    {
        if (!string.IsNullOrWhiteSpace(pEvent.cityTransferKind)) return pEvent.cityTransferKind;
        switch (pEvent.note)
        {
            case "城陷易主": return CityTransferKind.Capture;
            case "叛乱易主": return CityTransferKind.Rebellion;
            case "末城毁弃": return CityTransferKind.Destroyed;
            default: return CityTransferKind.Transfer;
        }
    }

    /// <summary>编年按 kind 计数；在位纪略只累计有快照的记录，失载不按 0 算。</summary>
    private void Summarize()
    {
        for (int i = 0; i < reigns.Count; i++)
        {
            ReignRecord record = reigns[i];
            if (record == null) continue;

            if (record.events != null)
            {
                for (int k = 0; k < record.events.Count; k++)
                {
                    ReignEvent entry = record.events[k];
                    if (entry == null) continue;
                    switch (entry.kind)
                    {
                        case ReignEvent.WAR: wars++; break;
                        case ReignEvent.DIPLOMACY: diplomacy++; break;
                        case ReignEvent.DISASTER: disasters++; break;
                        case ReignEvent.TERRITORY: territory++; break;
                        case ReignEvent.REVOLT: revolts++; break;
                        case ReignEvent.LAW: laws++; break;
                        case ReignEvent.PEOPLE: people++; break;
                        case ReignEvent.BUILD: builds++; break;
                    }
                }
            }

            if (!record.statsKnown) continue;
            warWon += record.warWon;
            warLost += record.warLost;
            warPeace += record.warPeace;
            deadOurs += record.deadOurs;
            deadTheirs += record.deadTheirs;
        }
    }

    private void BuildRelations()
    {
        for (int i = 0; i < events.Count; i++)
        {
            CountryEvent item = events[i];
            if (item == null) continue;
            if (item.kind != CountryEventKind.SplitFrom && item.kind != CountryEventKind.SplitOff) continue;

            CountryRecord other;
            LineageLedger.TryGetCountry(item.relatedKingdomId, out other);
            relations.Add(new CountryRelation
            {
                kind = item.kind,
                kingdomId = item.relatedKingdomId,
                name = item.relatedKingdomName ?? string.Empty,
                year = item.year,
                current = other == null || !other.HasEnded()
            });
        }
    }

    internal static int CompareEvents(CountryEvent pLeft, CountryEvent pRight)
    {
        int result = pLeft.year.CompareTo(pRight.year);
        return result != 0 ? result : pLeft.id.CompareTo(pRight.id);
    }

    /// <summary>国家事件类型的中文标签（UI 与导出共用）。</summary>
    public static string KindText(string pKind)
    {
        switch (pKind)
        {
            case CountryEventKind.Founded: return "建国";
            case CountryEventKind.Renamed: return "改名";
            case CountryEventKind.HeavenlyRealm: return "天赐国号";
            case CountryEventKind.ImperialHonorGranted: return "追尊先君";
            case CountryEventKind.DynastyChanged: return "改朝";
            case CountryEventKind.Usurped: return "篡位";
            case CountryEventKind.CoupWithinDynasty: return "宗室夺位";
            case CountryEventKind.Annexed: return "并入邻国";
            case CountryEventKind.PartitionDissolved: return "断统瓦解";
            case CountryEventKind.SplitFrom: return "自母国分出";
            case CountryEventKind.SplitOff: return "分出子国";
            case CountryEventKind.CityLost: return "失城";
            case CountryEventKind.CityTaken: return "得城";
            case CountryEventKind.Ended: return "亡国";
            case CountryEventKind.RestorationClaimed: return "复国宣称";
            case CountryEventKind.RestorationConfirmed: return RestorationAccession.Label;
            case CountryEventKind.RestorationFailed: return "复国未成";
            case CountryEventKind.RestorationWithdrawn: return "撤复国之称";
            case CountryEventKind.RestorationPeace: return "和议结案";
            case CountryEventKind.Note: return "附记";
            case CountryEventKind.CivilUprising: return "民变";
            case CountryEventKind.CivilUprisingOutcome: return "民变结局";
            default: return string.IsNullOrEmpty(pKind) ? "—" : pKind;
        }
    }
}
