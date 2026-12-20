using System;
using System.Collections.Generic;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>一行可显示、可导出的传承记录。UI 与导出共用同一份数据，避免两处判定不一致。</summary>
internal sealed class LedgerRow
{
    internal int recordIndex = -1;
    public long kingdomId = -1L;
    public string sourceStage = string.Empty;
    public int index;
    public int year;
    public string fromName = string.Empty;
    public string toName = string.Empty;
    public string relation = string.Empty;
    public string tier = string.Empty;
    public bool recorded;       // false = 从原版 past_rulers 补录，没有族谱快照
    public bool isFirst;        // 王朝首任，没有前任
    public KinDegree degree = KinDegree.Unknown;
    public bool sameClan;
    public string clanName = string.Empty;
    /// <summary>谱系证据（共祖、代距、两条姓名路径）：只给核查与导出核对，不做玩家正文。</summary>
    public string detail = string.Empty;
    /// <summary>玩家叙述：把证据翻成宗法句子。不落盘，每次按账本证据确定性派生，旧档也显示。</summary>
    public string narrative = string.Empty;
    public string brief = string.Empty;

    // 王朝内第几世；generationKnown = false 时显示「?」
    public int generation = 1;
    public bool generationKnown = true;

    // 朝纪：本朝卷次、朝序号与朝界快照（D104）
    public int volume;
    public int dynastyIndex = -1;
    public long reignId = -1L;
    public string endKind = string.Empty;
    public bool dynastyFirst;
    public bool dynastyCurrent;
    public string dynastyRealm = string.Empty;
    public string dynastyName = string.Empty;   // 朝代名（10.8.7）：郭氏太原国；旧档无姓时等于国号
    public int dynastyStartYear = -1;

    /// <summary>朝标题用：有王室姓写朝代名，旧档无姓退回国号（10.8.7）。</summary>
    public string DynastyLabel { get { return string.IsNullOrEmpty(dynastyName) ? dynastyRealm : dynastyName; } }

    internal bool StartsSection(DynastyScope scope, LedgerRow previous) => recorded && dynastyFirst
        && (scope == DynastyScope.All || !string.IsNullOrEmpty(sourceStage))
        && (previous == null || previous.kingdomId != kingdomId || previous.dynastyIndex != dynastyIndex);

    public bool restored;       // 同一人第二次在位
    public string accessionKind = string.Empty;   // P5：LawfulAccession / DynastyFounded
    public long regentId = -1L;                   // P5：幼主辅政（只记录）
    public string regentKind = string.Empty;
    public string title = string.Empty;   // 年号 · 谥号（旧版列）
    public string regnal = string.Empty;  // 庙号 + 谥号 + 王，如「太祖昭襄王」
    public string realm = string.Empty;   // 国号：一朝一号，改朝换号（见 RealmName）
    public string era = string.Empty;     // 年号
    public int eraStartYear = -1;
    public string restorationRole = string.Empty;
    internal int EventEraYear(int eventYear) => ReignRecord.EventEraStart(year, eraStartYear, eventYear);
    public string posthumous = string.Empty;  // 谥号：即位时定年号，卸任时定谥（与 era 分列显示）
    public bool imperial;                     // 卸任当年该国已称帝：谥号收尾写「帝」不写「王」
    public string imperialHonorText = string.Empty;
    public string temple = string.Empty;      // 庙号（太祖、太宗…）：与谥号、年号三者并列显示（D66/Q20）
    public string posthumousReason = string.Empty;  // 谥法判据，与谥号一起落盘
    public List<ReignEvent> events = new List<ReignEvent>();  // 编年，文本在发生时写定

    // 在位区间：退位年 = 下一任继位年；现任算到当前年
    public int reignUntil;
    public bool reigning;
    public long toId;

    // ── 在位纪略：账本里记下的国力与战事。补录行没有，旧档行也没有
    public bool hasReignStats;
    public int startCities;
    public int startPopulation;
    public int endCities;
    public int endPopulation;
    /// <summary>疆格与在编兵力：v17 才有，旧档 -1 = 失载。</summary>
    public int startLand = -1;
    public int endLand = -1;
    public int startTroops = -1;
    public int endTroops = -1;
    /// <summary>首都：旧档空串 = 失载。</summary>
    public string startCapital = string.Empty;
    public string endCapital = string.Empty;
    public int warsWon;
    public int warsLost;
    public int warsPeace;
    public int warsOngoing;
    public int deadOurs;
    public int deadTheirs;

    public string ReignText
    {
        get
        {
            if (!string.IsNullOrEmpty(restorationRole))
                return ChronicleText.Year(year) + restorationRole
                    + (eraStartYear >= 0 ? " · " + ChronicleText.Year(eraStartYear) + "接统" :
                        reigning ? " · 仍统领" : " · " + ChronicleText.Year(reignUntil) + "止");
            if (reigning) return ChronicleText.Year(year) + "起在位";

            int years = ChronicleText.ReignYears(year, reignUntil);
            if (years == 0) return ChronicleText.Year(year) + "起 · 去位年失载";
            return ChronicleText.Year(year) + "至" + ChronicleText.Year(reignUntil)
                + " · 在位" + ChronicleText.Count(years) + "年";
        }
    }

    /// <summary>旁支继位才算断代。兄终弟及是宗法内的正常继承，不能算断代。</summary>
    public bool IsGap { get { return recorded && degree == KinDegree.Collateral; } }

    public string Marker
    {
        get
        {
            if (!recorded) return "补录";
            if (accessionKind == AccessionKinds.Provisional) return "摄政";
            if (accessionKind == AccessionKinds.CoupWithinDynasty) return "宗室夺位";
            if (AccessionKinds.IsUsurpation(accessionKind)) return "篡位";
            if (accessionKind == AccessionKinds.DynastyFounded) return "改朝";
            if (regentId > 0L || regentKind == RegentKinds.RecordedCounsel) return "幼主";
            if (isFirst) return "开国";
            if (degree == KinDegree.Direct) return "直系";
            if (degree == KinDegree.Sibling) return "同辈";
            if (degree == KinDegree.Collateral) return "旁支";
            if (degree == KinDegree.Ancestor) return "长辈";
            // 无共同祖先时分两种：同族 → 族内入继；换族 → 改朝
            if (degree == KinDegree.Unrelated) return sameClan ? "入继" : "改朝";
            return "?";
        }
    }

    public string GenerationText
    {
        get { return generationKnown ? "第" + ChronicleText.Count(generation) + "世" : "?"; }
    }

    public string KingText
    {
        get { return restored ? toName + "（复辟）" : toName; }
    }

    /// <summary>
    /// 法统徽记（宪法 10.10.1）：只在非常之君出现，合法继位留空。
    /// 表内、悬停与导出共用这一份判定，优先级：补录 &gt; 复辟 &gt; 摄政 &gt; 篡位 &gt; 改朝 &gt; 幼主。
    /// </summary>
    public string LawBadge
    {
        get
        {
            if (!recorded) return "补录";
            if (restored) return "复辟";
            if (accessionKind == AccessionKinds.Provisional) return "摄政";
            if (accessionKind == AccessionKinds.CoupWithinDynasty) return "宗室夺位";
            if (AccessionKinds.IsUsurpation(accessionKind)) return "篡位";
            if (accessionKind == AccessionKinds.DynastyFounded) return "改朝";
            if (regentId > 0L || regentKind == RegentKinds.RecordedCounsel) return "幼主";
            return string.Empty;
        }
    }

    /// <summary>
    /// 法统事实（宪法 10.10.1 悬停 / 10.10.2 导出）：即位性质 + 复辟 + 辅政，两处共用。
    /// 只读账本已有字段，证据另见 <see cref="detail"/>，两处不得各算一套。
    /// </summary>
    public string LawFacts
    {
        get
        {
            StringBuilder facts = new StringBuilder();
            facts.Append("即位：").Append(AccessionText);
            if (restored) facts.Append("\n复辟：同人二次在位");
            if (regentId > 0L || !string.IsNullOrEmpty(regentKind))
                facts.Append("\n辅政：").Append(LineageReport.RegentText(regentKind));
            return facts.ToString();
        }
    }

    private string AccessionText
    {
        get
        {
            if (!recorded) return "补录（无族谱快照）";
            if (accessionKind == AccessionKinds.Provisional) return "摄政（空悬期满临时执政）";
            if (accessionKind == AccessionKinds.CoupWithinDynasty) return "宗室夺位";
            if (accessionKind == AccessionKinds.CoupFoundedDynasty) return "夺位改朝";
            if (AccessionKinds.IsUsurpation(accessionKind)) return "篡位";
            if (accessionKind == AccessionKinds.DynastyFounded) return isFirst ? "开国" : "改朝";
            if (accessionKind == AccessionKinds.LawfulAccession)
                return isFirst ? "开国" : "合法继位";
            return isFirst ? "开国" : "旧档未记";
        }
    }

    /// <summary>谥号全称：单字补「王」，已带王/帝/君/后的不再叠。没有谥号返回空串。</summary>
    public string Honorific
    {
        get
        {
            string word = (posthumous ?? string.Empty).Trim();
            if (imperialHonorText.Length > 0) return ReignTitling.ImperialHonorTitle(word);
            if (word.Length == 0) return string.Empty;
            char last = word[word.Length - 1];
            if (last == '王' || last == '帝' || last == '君' || last == '后') return word;
            return word + (imperial ? "帝" : "王");
        }
    }

    /// <summary>
    /// 古制称谓（Q21）：庙号 + 谥号（王/帝）+ 姓名，如「太宗文皇帝 李世民」。
    /// 没有庙号就用国号起头，如「秦孝文王 嬴柱」；两样都没有就只剩姓名。
    /// 年号、庙号、谥号要同时可见（Q20），所以年号写成括注：太宗昭襄王（光武） 梦寂言。
    /// </summary>
    public string Style
    {
        get
        {
            string title = StyleTitle;
            return title.Length == 0 ? KingText : title + "　" + KingText;
        }
    }

    /// <summary>
    /// 称谓前段：庙号 + 谥号 + 年号括注，不含姓名（Q45 要分色显示，整串同色就不能叫分语义）。
    /// 没有谥号时返回空串，调用方只画姓名。
    /// </summary>
    public string StyleTitle
    {
        get
        {
            string honorific = Honorific;
            if (honorific.Length == 0 && !string.IsNullOrEmpty(restorationRole) && eraStartYear < 0) return restorationRole;
            if (honorific.Length == 0) return string.Empty;

            string head = !string.IsNullOrEmpty(temple) ? temple : (realm ?? string.Empty).Trim();
            string era_part = string.IsNullOrEmpty(era) ? string.Empty : "（" + era + "）";
            return head + honorific + era_part;
        }
    }

    /// <summary>
    /// 关系列：只回答「继任者是前任的什么」（D146），不写共祖、代距这类谱系证据。
    /// 无血缘写「异姓」/「同族疏属」，首任写「—」；谱系证据留给「判定」列。
    /// </summary>
    public string RelationText
    {
        get
        {
            return ChronicleText.RelationLabel(relation, degree, sameClan, recorded, isFirst,
                restored, AccessionKinds.StartsDynasty(accessionKind));
        }
    }
}

internal sealed class LedgerSummary
{
    public int total;
    public int recorded;
    public int direct;
    public int sibling;
    public int collateral;
    public int unrelated;
    public int firstGapYear = -1;
    public int spans = 1;          // 王朝内最高世
    public int schisms;            // P5：群雄逐鹿次数
    public int pendings;           // P5：空位待续次数
    public bool hasTitles;         // 是否已经有年号/谥号可显示
    public string currentKing = string.Empty;
    public string realm = string.Empty;   // 当今这一朝的国号

    // 朝纪（D104）：本视图包含的朝数、账本总朝数、本朝序号与享国年数
    public int dynasties = 1;
    public int totalDynasties;
    public int dynastyIndex;
    public int dynastyStartYear = -1;
    public int dynastyEndYear = -1;
    public int dynastyYears = -1;
    public int years = -1;

    /// <summary>一行装得下的概括，给原版统计行用。</summary>
    public string ShortText()
    {
        if (total == 0) return "尚无记录";

        string text = total + " 任 · " + spans + " 世";
        if (dynasties > 1) text = "历 " + dynasties + " 朝 · " + text;
        if (collateral > 0) text += " · 旁支 " + collateral;
        if (unrelated > 0) text += " · 改朝 " + unrelated;
        if (schisms > 0) text += " · 裂国 " + schisms;
        if (pendings > 0) text += " · 空位 " + pendings;
        return text;
    }

    public string Text()
    {
        if (total == 0) return "尚无继位记录";

        string text = "继位 " + total + " 次";
        if (recorded > 0) text += " · 共 " + spans + " 世";
        if (direct > 0) text += " · 直系 " + direct;
        if (sibling > 0) text += " · 同辈 " + sibling;
        if (collateral > 0) text += " · 旁支 " + collateral;
        if (unrelated > 0) text += " · 改朝 " + unrelated;
        if (firstGapYear >= 0) text += " · 首次旁支 第 " + firstGapYear + " 年";
        return text;
    }
}

/// <summary>
/// 把账本整理成「可读的传承表」，并写成 txt。
///
/// 导出格式刻意保持纯文本 + 制表符：记事本、Excel 都能直接看，
/// 不依赖任何游戏内 UI，方便拿出去逐行核对规则。
/// </summary>
internal static class LineageReport
{
    /// <summary>只读谥议：初谥与自动追改分别留痕，敕定只改变通称，不抹去史官原评。</summary>
    internal static string PosthumousReason(ReignRecord record)
    {
        if (record == null) return string.Empty;
        string initial = record.posthumous ?? string.Empty;
        string revised = record.revisedPosthumous ?? string.Empty;
        string originalReason = record.posthumousReason ?? string.Empty;
        string reason;
        if (revised.Length == 0) reason = originalReason;
        else if (initial.Length == 0) reason = record.revisedPosthumousReason ?? string.Empty;
        else
        {
            reason = "初谥" + ChronicleText.Quoted(initial) + "；" + (record.revisedPosthumousReason ?? string.Empty);
            if (originalReason.Length > 0) reason += "初议：" + originalReason;
        }
        if (!record.HasPosthumousDecree) return reason;
        if (revised.Length == 0 && initial.Length > 0)
            reason = "初谥" + ChronicleText.Quoted(initial)
                + (originalReason.Length == 0 ? string.Empty : "；史官原评：" + originalReason);
        string decree = "敕定" + ChronicleText.Quoted(record.EffectivePosthumous);
        return reason.Length == 0 ? decree : decree + "（原评：" + reason + "）";
    }

    /// <summary>
    /// 当今国王的年号（Q26/Q28）。按在位记录取最后一条属于现任的记录；
    /// 旧档没有即位记录、或国王不是记过位的人，返回空串——调用方写「—」，不要抛。
    /// </summary>
    public static string CurrentEra(Kingdom pKingdom)
    {
        ReignRecord record = CurrentReign(pKingdom);
        return record == null ? string.Empty : record.EffectiveEra;
    }

    /// <summary>
    /// 当今国王的年号纪年（用户要求：王国页不能只写「光武」，要写「光武二十三年」）。
    /// 即位当年为元年；没有即位记录/没有年号时返回空串，调用方写「—」。
    /// </summary>
    public static string CurrentEraText(Kingdom pKingdom)
    {
        ReignRecord record = CurrentReign(pKingdom);
        if (record == null || string.IsNullOrEmpty(record.EffectiveEra)) return string.Empty;

        return record.EffectiveEra + ChronicleText.YearLabel(Date.getCurrentYear(), record.EraYear);
    }

    private static ReignRecord CurrentReign(Kingdom pKingdom)
    {
        KingdomLedger ledger;
        if (pKingdom == null || !LineageLedger.TryGet(pKingdom.getID(), out ledger)) return null;

        long king_id = pKingdom.hasKing() && pKingdom.king != null && pKingdom.king.data != null
            ? pKingdom.king.data.id
            : -1L;

        for (int i = ledger.records.Count - 1; i >= 0; i--)
        {
            ReignRecord record = ledger.records[i];
            if (record == null) continue;
            if (king_id >= 0L && record.toId == king_id) return record;
        }

        return null;
    }

    public static List<LedgerRow> Build(Kingdom pKingdom, out LedgerSummary pSummary)
    {
        return Build(pKingdom, out pSummary, DynastyScope.Current);
    }

    public static List<LedgerRow> Build(Kingdom pKingdom, out LedgerSummary pSummary,
                                        DynastyScope pScope)
    {
        pSummary = new LedgerSummary();
        if (pKingdom == null || pKingdom.data == null) return new List<LedgerRow>();

        long king_id = pKingdom.hasKing() && pKingdom.king != null && pKingdom.king.data != null
            ? pKingdom.king.data.id
            : -1L;
        CountryRecord country;
        LineageLedger.TryGetCountry(pKingdom.getID(), out country);
        int current_year = country != null && country.HasEnded() && country.EndedYear() > 0
            ? country.EndedYear()
            : Date.getCurrentYear();

        return BuildCore(pKingdom.getID(), pKingdom.data.past_rulers, pKingdom, king_id,
            pScope, current_year, out pSummary);
    }

    /// <summary>亡国/旧档的 ledger-only 本纪：不读活 Kingdom，现任统计一律走冻结快照。</summary>
    public static List<LedgerRow> BuildHistory(long pKingdomId, out LedgerSummary pSummary,
                                               DynastyScope pScope, int pOnlyDynasty = 0)
    {
        CountryRecord country;
        LineageLedger.TryGetCountry(pKingdomId, out country);
        int current_year = country != null && country.HasEnded() && country.EndedYear() > 0
            ? country.EndedYear()
            : Date.getCurrentYear();

        return BuildCore(pKingdomId, null, null, -1L, pScope, current_year, out pSummary, pOnlyDynasty);
    }

    private static List<LedgerRow> BuildCore(long pKingdomId, List<LeaderEntry> pPast,
        Kingdom pLiveKingdom, long pLiveKingId, DynastyScope pScope, int pCurrentYear,
        out LedgerSummary pSummary, int pOnlyDynasty = 0, bool pContinue = true)
    {
        pSummary = new LedgerSummary();

        List<LedgerRow> rows = new List<LedgerRow>();

        KingdomLedger ledger;
        bool has_ledger = LineageLedger.TryGet(pKingdomId, out ledger);
        List<DynastyEpoch> epochs = has_ledger
            ? DynastyEpochs.Build(ledger)
            : new List<DynastyEpoch>();
        DynastyEpoch current = epochs.Find(epoch => epoch.current);
        if (pOnlyDynasty > 0) current = epochs.Find(epoch => epoch.index == pOnlyDynasty);
        bool hasDynastyFacts = LineageLedger.PolitiesOf(pKingdomId).Count > 0;

        int from = 0;
        int to = has_ledger ? ledger.records.Count : 0;
        if (pScope == DynastyScope.Current && current != null)
        {
            from = current.start;
            to = current.end;
        }

        HashSet<long> known = new HashSet<long>();
        if (has_ledger)
        {
            foreach (ReignRecord record in ledger.records) known.Add(record.toId);
        }

        bool first_is_reform = has_ledger && ledger.records.Count > 0
            && ledger.records[0] != null
            && ledger.records[0].fromId >= 0L
            && AccessionKinds.StartsDynasty(ledger.records[0].accessionKind);
        bool show_past = pScope == DynastyScope.All || (epochs.Count <= 1 && !first_is_reform);

        // 原版 past_rulers 只留最近 30 任，够补出「本模组装上之前的王朝」。
        // 多朝本朝视图不显示补录：它无法判断这些王属于哪一朝（D104）。
        List<LeaderEntry> past = pPast;
        if (show_past && past != null)
        {
            for (int i = 0; i < past.Count; i++)
            {
                LeaderEntry entry = past[i];
                if (entry == null || known.Contains(entry.id)) continue;

                rows.Add(new LedgerRow
                {
                    kingdomId = pKingdomId,
                    index = rows.Count + 1,
                    volume = 0,
                    year = Math.Max(0, pCurrentYear - Date.getYearsSince(entry.timestamp_ago)),
                    fromName = "（未记录）",
                    toName = string.IsNullOrEmpty(entry.name) ? "（无名）" : entry.name,
                    relation = "未记录",
                    tier = "原版补录",
                    recorded = false,
                    generation = 0,
                    generationKnown = false,
                    toId = -1L,
                    detail = "来自原版历任统治者列表，早于本模组的族谱快照"
                });
            }
        }

        if (has_ledger)
        {
            for (int i = from; i < to; i++)
            {
                ReignRecord record = ledger.records[i];
                if (record == null) continue;

                // 旧档可能在五代窗口内固化为「无共同祖先」，而当前谱图已能完整追出血缘。
                // 只修正本次只读投影，不回写冻结叙事或存档字段。
                KinshipResult displayKinship;
                bool correctedKinship = TryCorrectLegacyKinship(record, out displayKinship);
                string displayRelation = correctedKinship
                    ? KinTermText.Normalize(displayKinship.term)
                    : KinTermText.Normalize(record.relation);
                string displayTier = correctedKinship ? displayKinship.tier : record.tier;
                KinDegree displayDegree = correctedKinship ? displayKinship.degree : (KinDegree)record.degree;

                DynastyEpoch epoch = record.dynastyIndex > 0
                    ? epochs.Find(candidate => candidate.index == record.dynastyIndex)
                    : !hasDynastyFacts ? DynastyEpochs.Find(epochs, i) : null;
                if (pScope == DynastyScope.Current && (current == null || epoch != current)) continue;

                rows.Add(new LedgerRow
                {
                    kingdomId = pKingdomId,
                    index = rows.Count + 1,
                    // 帝系任数按朝代段从 1 重计（宪法 10.8.2/10.8.3「每朝重置卷次与任数」）。
                    recordIndex = i,
                    // epoch.start 即该朝首任在 records 里的下标；朝界推不出（旧档）视作一朝，
                    // 保留全局 seq 作为任数，与 10.8.5「不猜旧档」一致。
                    volume = epoch != null && i >= epoch.start
                        ? i - epoch.start + 1
                        : record.seq > 0 ? record.seq : i + 1,
                    reignId = record.reignId,
                    endKind = record.endKind,
                    year = record.year,
                    fromName = record.fromName,
                    toName = LineageLedger.PersonDisplayName(record.toId, record.toName),
                    // 旧存档里落盘的是「第 2 子」，显示与导出统一翻成「次子」
                    relation = displayRelation,
                    tier = displayTier,
                    recorded = true,
                    isFirst = record.fromId < 0L,
                    degree = displayDegree,
                    sameClan = record.sameClan,
                    clanName = record.clanName,
                    detail = correctedKinship ? BuildDetail(record, displayKinship) : BuildDetail(record),
                    narrative = correctedKinship ? BuildNarrative(record, displayKinship) : BuildNarrative(record),
                    brief = displayDegree == KinDegree.Direct
                        ? string.Empty
                        : correctedKinship ? (displayKinship.note ?? string.Empty) : (record.note ?? string.Empty),
                    generation = record.dynastyGeneration,
                    generationKnown = record.generationKnown,
                    restored = record.restored,
                    accessionKind = record.accessionKind ?? string.Empty,
                    regentId = record.regentId,
                    regentKind = record.regentKind ?? string.Empty,
                    title = record.Title,
                    regnal = record.Regnal,
                    realm = record.realm,
                    era = record.EffectiveEra,
                    eraStartYear = record.eraStartYear,
                    restorationRole = record.restorationRole,
                    posthumous = record.EffectivePosthumous,
                    imperial = record.imperial,
                    imperialHonorText = ReignTitling.ImperialHonorText(record),
                    temple = record.EffectiveTemple,
                    posthumousReason = PosthumousReason(record),
                    events = ChronicleLayout.KingEvents(record, record.EndYear(pCurrentYear)),
                    toId = record.toId,
                    hasReignStats = record.statsKnown,
                    startCities = record.reignCities,
                    startPopulation = record.reignPopulation,
                    endCities = record.endCities,
                    endPopulation = record.endPopulation,
                    startLand = record.reignLand,
                    endLand = record.endLand,
                    startTroops = record.reignTroops,
                    endTroops = record.endTroops,
                    startCapital = record.reignCapital ?? string.Empty,
                    endCapital = record.endCapital ?? string.Empty,
                    warsWon = record.warWon,
                    warsLost = record.warLost,
                    warsPeace = record.warPeace,
                    deadOurs = record.deadOurs,
                    deadTheirs = record.deadTheirs,
                    reignUntil = record.EndYear(pCurrentYear),
                    dynastyIndex = epoch == null ? -1 : epoch.index,
                    dynastyFirst = epoch != null && i == epoch.start,
                    dynastyCurrent = epoch != null && epoch.current,
                    dynastyRealm = epoch == null ? string.Empty : epoch.realm,
                    dynastyName = epoch == null ? string.Empty : epoch.dynastyName,
                    dynastyStartYear = epoch == null ? -1 : epoch.startYear
                });
            }
        }

        // 在位区间：补录行止于下一行；账本行止于下一任即位年；末任算到今年/亡国年。
        long king_id = pLiveKingId;

        for (int i = 0; i < rows.Count; i++)
        {
            LedgerRow row = rows[i];
            if (!row.recorded)
            {
                row.reignUntil = i + 1 < rows.Count ? rows[i + 1].year : pCurrentYear;
                row.reigning = false;
                continue;
            }

            bool last = i + 1 >= rows.Count;
            row.reigning = last && king_id >= 0L && row.toId == king_id && string.IsNullOrEmpty(row.endKind);
        }

        // 现任的「在位末」就是此刻：城池、人口、进行中的战事都读活体数据。
        // 卸任的那一任不改——它的末快照是交接那一刻拍的，不能再被后来的战事改写。
        for (int i = 0; i < rows.Count; i++)
        {
            LedgerRow row = rows[i];
            if (!row.reigning || !row.hasReignStats) continue;
            if (pLiveKingdom == null) continue;

            int cities, land, population, troops;
            string capital;
            // 五项一处分叉就会「城里涨了、疆里没动」，所以整组只走账本的读取函数。
            LineageLedger.ReadRealmStats(pLiveKingdom, out cities, out land, out population,
                out troops, out capital);
            if (cities >= 0) row.endCities = cities;
            if (land >= 0) row.endLand = land;
            if (population >= 0) row.endPopulation = population;
            if (troops >= 0) row.endTroops = troops;
            if (!string.IsNullOrEmpty(capital)) row.endCapital = capital;

            row.warsOngoing = CountOngoingWars(pLiveKingdom);
        }

        List<PolityView> predecessors = pContinue
            ? RestorationContinuity.Predecessors(pKingdomId, pScope) : new List<PolityView>();
        if (predecessors.Count > 0)
        {
            List<PolityView> localStages = LineageLedger.PolitiesOf(pKingdomId);
            foreach (LedgerRow row in rows)
            {
                PolityView stage = localStages.Find(p => p.index == row.dynastyIndex);
                if (stage == null) continue;
                row.sourceStage = RestorationContinuity.Label(stage);
                row.dynastyName = row.sourceStage;
            }
            var preceding = new List<LedgerRow>();
            foreach (PolityView stage in predecessors)
            {
                int end = stage.endedKnown && stage.endedYear > 0 ? stage.endedYear : pCurrentYear;
                List<LedgerRow> old = BuildCore(stage.kingdomId, null, null, -1L,
                    DynastyScope.Current, end, out _, stage.index, false);
                foreach (LedgerRow row in old)
                {
                    row.sourceStage = RestorationContinuity.Label(stage);
                    row.dynastyName = row.sourceStage;
                    row.dynastyCurrent = false;
                    row.reigning = false;
                }
                preceding.AddRange(old);
            }
            preceding.AddRange(rows);
            rows = preceding;
            for (int i = 0; i < rows.Count; i++) rows[i].index = i + 1;
        }

        pSummary.total = rows.Count;
        if (predecessors.Count > 0)
            foreach (LedgerRow row in rows)
                if (row.recorded && LineageLedger.TryGet(row.kingdomId, out KingdomLedger source))
                {
                    ReignRecord reign = source.records.Find(r => r != null && r.reignId == row.reignId);
                    if (reign != null) row.temple = RestorationContinuity.Temple(pKingdomId,
                        RestorationContinuity.ViewDynasty(pKingdomId, row.kingdomId, row.dynastyIndex), reign);
                }
        pSummary.recorded = 0;
        pSummary.currentKing = CurrentKingText(pLiveKingdom, rows);
        pSummary.totalDynasties = epochs.Count;
        pSummary.dynasties = epochs.Count == 0 ? 0
            : (pScope == DynastyScope.All ? epochs.Count : 1);
        pSummary.dynastyIndex = current == null ? 0 : current.index;
        pSummary.dynastyStartYear = current == null ? -1 : current.startYear;
        pSummary.dynastyEndYear = current == null ? -1 : current.endYearExclusive;
        pSummary.dynastyYears = current == null ? -1 : current.Duration(pCurrentYear);
        pSummary.realm = current == null ? string.Empty : current.realm;
        pSummary.years = pScope == DynastyScope.All && epochs.Count > 0
            ? pCurrentYear + 1 - epochs[0].startYear
            : pSummary.dynastyYears;
        if (predecessors.Count > 0)
        {
            var spans = new List<PolityView>(predecessors);
            List<PolityView> local = LineageLedger.PolitiesOf(pKingdomId);
            spans.AddRange(pScope == DynastyScope.All ? local : local.FindAll(p => p.current));
            pSummary.years = RestorationContinuity.Years(spans, pCurrentYear);
            if (pScope == DynastyScope.Current) pSummary.dynastyYears = pSummary.years;
        }

        // P5：法统事件计数（裂国 / 空位）进入统计行，UI 与导出共用。
        IReadOnlyList<LedgerEvent> ledger_events = RestorationContinuity.Events(pKingdomId, pScope, pOnlyDynasty, pContinue);
        for (int i = 0; i < ledger_events.Count; i++)
        {
            LedgerEvent item = ledger_events[i];
            if (item == null) continue;
            if (item.kind == "DynasticSchism") pSummary.schisms++;
            else if (item.kind == "SuccessionPending") pSummary.pendings++;
        }

        foreach (LedgerRow row in rows)
        {
            // 原版补录的没有族谱快照，不计入分类统计，只算进总次数
            if (!row.recorded) continue;

            pSummary.recorded++;
            if (row.generationKnown && row.generation > pSummary.spans) pSummary.spans = row.generation;
            if (!string.IsNullOrEmpty(row.title)) pSummary.hasTitles = true;
            if (string.IsNullOrEmpty(pSummary.realm) && !string.IsNullOrEmpty(row.realm)) pSummary.realm = row.realm;
            if (row.isFirst) continue;      // 首任不参与亲等统计

            switch (row.degree)
            {
                case KinDegree.Direct: pSummary.direct++; break;
                case KinDegree.Sibling: pSummary.sibling++; break;
                case KinDegree.Unrelated: pSummary.unrelated++; break;
                case KinDegree.Collateral:
                    pSummary.collateral++;
                    if (pSummary.firstGapYear < 0) pSummary.firstGapYear = row.year;
                    break;
            }
        }

        return rows;
    }

    /// <summary>活国取当今国王；历史模式取账本最后一任，不碰活对象。</summary>
    private static string CurrentKingText(Kingdom pLiveKingdom, List<LedgerRow> pRows)
    {
        if (pLiveKingdom != null)
        {
            return pLiveKingdom.hasKing() && pLiveKingdom.king != null
                ? pLiveKingdom.king.getName()
                : "（无）";
        }

        for (int i = pRows.Count - 1; i >= 0; i--)
        {
            if (pRows[i].recorded && !string.IsNullOrEmpty(pRows[i].toName)) return pRows[i].toName;
        }

        return "（无）";
    }

    /// <summary>进行中的战事数：给「在位纪略」的战事行用，收场之后再算进胜/败/和。</summary>
    private static int CountOngoingWars(Kingdom pKingdom)
    {
        try
        {
            // 游戏签名是 IEnumerable<War>（World.wars.getWars），不是 List，别在这里按列表写。
            IEnumerable<War> wars = pKingdom.getWars();
            if (wars == null) return 0;

            int alive = 0;
            foreach (War war in wars)
            {
                if (war != null && war.isAlive()) alive++;
            }

            return alive;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>事件随稳定王任归属；补终局原文但不重写旧冻结文本。</summary>
    internal static List<ReignEvent> ChronicleEventsFor(ReignRecord pRecord, int pCurrentYear)
    {
        List<ReignEvent> events = ReignEvent.SortedCopy(pRecord.events);
        if (pRecord.reignEndYear > 0 && pRecord.endKind != ReignEndKind.Death)
        {
            int years = ChronicleText.ReignYears(pRecord.year, pRecord.reignEndYear);
            string leave = ChronicleText.DepartureSentence("王", pRecord.toId, pRecord.reignEndYear, pRecord.endKind == ReignEndKind.Deposed, pRecord.endKind);
            if (years > 0) leave = leave.TrimEnd('。') + "，在位 " + years + " 年。";
            if (!events.Exists(entry => entry != null && entry.year == pRecord.reignEndYear
                && ((entry.text ?? string.Empty).Contains("去位") || (entry.text ?? string.Empty).Contains("退位"))))
                events.Add(new ReignEvent { year = pRecord.reignEndYear, kind = ReignEvent.LAW, text = leave });
        }
        if (pRecord.deathYear > 0 && !string.IsNullOrEmpty(pRecord.deathNarrative)
            && !events.Exists(entry => entry != null && entry.year == pRecord.deathYear
                && entry.text == pRecord.deathNarrative))
            events.Add(new ReignEvent { year = pRecord.deathYear, kind = ReignEvent.LAW, text = pRecord.deathNarrative });
        return ReignEvent.SortedCopy(events);
    }

    private static string BuildDetail(ReignRecord pRecord)
    {
        if (pRecord.fromId < 0L) return "王朝首任，无前任可比";

        // 直系（父子/祖孙）的关系词已经写明，旧档里存的「共祖：前任本人 / 继任一线」
        // 全部丢掉；旁支才需要共祖与两条向下路径。
        bool direct = pRecord.degree == (int)KinDegree.Direct;

        StringBuilder builder = new StringBuilder();
        if (!direct) builder.Append(pRecord.note);

        if (pRecord.regentId > 0L || !string.IsNullOrEmpty(pRecord.regentKind))
        {
            builder.Append("\n      辅政记录：").Append(RegentText(pRecord.regentKind));
        }

        if (direct) return builder.ToString();

        // 旧档的路径是「本人 → 共祖」，显示前反转；新档 pathVersion=1 已经是「共祖 → 本人」。
        string from_path = ChronicleText.PathFromAncestor(pRecord.fromPath, pRecord.pathVersion)
            .Replace(" → ", "至");
        string to_path = ChronicleText.PathFromAncestor(pRecord.toPath, pRecord.pathVersion)
            .Replace(" → ", "至");

        if (!string.IsNullOrEmpty(from_path))
        {
            builder.Append("\n      前任一线：").Append(from_path);
        }

        if (!string.IsNullOrEmpty(to_path))
        {
            builder.Append("\n      继任一线：").Append(to_path);
        }

        return builder.ToString();
    }

    private static string BuildDetail(ReignRecord pRecord, KinshipResult pKinship)
    {
        if (pRecord.fromId < 0L) return "王朝首任，无前任可比";
        StringBuilder builder = new StringBuilder(pKinship.note ?? string.Empty);
        if (pRecord.regentId > 0L || !string.IsNullOrEmpty(pRecord.regentKind))
            builder.Append("\n      辅政记录：").Append(RegentText(pRecord.regentKind));

        string fromPath = (pKinship.fromPath ?? string.Empty).Replace(" → ", "至");
        string toPath = (pKinship.toPath ?? string.Empty).Replace(" → ", "至");
        if (!string.IsNullOrEmpty(fromPath)) builder.Append("\n      前任一线：").Append(fromPath);
        if (!string.IsNullOrEmpty(toPath)) builder.Append("\n      继任一线：").Append(toPath);
        return builder.ToString();
    }

    internal static bool TryCorrectLegacyKinship(ReignRecord pRecord, out KinshipResult pKinship)
    {
        pKinship = new KinshipResult();
        if (pRecord == null || pRecord.fromId < 0L || pRecord.toId < 0L
            || pRecord.degree != (int)KinDegree.Unrelated)
            return false;

        pKinship = KinshipRules.Describe(LineageLedger.Graph, pRecord.fromId, pRecord.toId);
        return pKinship.known && pKinship.related;
    }

    /// <summary>承继叙述：只用账本里固化的证据，旧档也能确定性派生（Q46）。</summary>
    private static string BuildNarrative(ReignRecord pRecord)
    {
        return ChronicleText.SuccessionNarrative(true, pRecord.fromId < 0L, pRecord.restored,
            pRecord.accessionKind == AccessionKinds.DynastyFounded, (KinDegree)pRecord.degree, pRecord.sameClan,
            pRecord.relation, pRecord.lcaName, pRecord.fromDistance, pRecord.toDistance,
            pRecord.fromPath, pRecord.toPath, pRecord.pathVersion,
            pRecord.accessionKind == AccessionKinds.Usurped,
            pRecord.accessionKind == AccessionKinds.Provisional,
            pRecord.accessionKind == AccessionKinds.CoupWithinDynasty,
            pRecord.accessionKind == AccessionKinds.CoupFoundedDynasty);
    }

    private static string BuildNarrative(ReignRecord pRecord, KinshipResult pKinship)
    {
        return ChronicleText.SuccessionNarrative(true, pRecord.fromId < 0L, pRecord.restored,
            pRecord.accessionKind == AccessionKinds.DynastyFounded, pKinship.degree, pRecord.sameClan,
            KinTermText.Normalize(pKinship.term), pKinship.lcaName, pKinship.fromDistance, pKinship.toDistance,
            pKinship.fromPath, pKinship.toPath, 1,
            pRecord.accessionKind == AccessionKinds.Usurped,
            pRecord.accessionKind == AccessionKinds.Provisional,
            pRecord.accessionKind == AccessionKinds.CoupWithinDynasty,
            pRecord.accessionKind == AccessionKinds.CoupFoundedDynasty);
    }

    /// <summary>
    /// 序号口径：一律朝内任次（D146 修订，T-20261114-016）——volume 已按朝代段重计
    /// （宪法 10.8.2/10.8.3「每朝重置卷次与任数」），所以不再按视图分口径、也不收 scope。
    /// 表格、本纪、在位纪略与旁支逐条共用这一处；补录行没有任数，照旧写「—」。
    /// </summary>
    private static string SeqText(LedgerRow pRow)
    {
        return pRow.volume > 0 ? pRow.volume.ToString() : "—";
    }

    /// <summary>写一份完整的传承核查报告，返回文件路径；失败返回 null。</summary>
    public static string Export(Kingdom pKingdom)
    {
        return Export(pKingdom, DynastyScope.Current);
    }

    public static string Export(Kingdom pKingdom, DynastyScope pScope)
    {
        if (pKingdom == null || pKingdom.data == null) return null;

        LedgerSummary summary;
        List<LedgerRow> rows = Build(pKingdom, out summary, pScope);

        int year = Date.getCurrentYear();
        string name = ExportCenter.SafeName(pKingdom.name, "无名王国");
        string scope = pScope == DynastyScope.All ? "_全史" : "_本朝";
        // 同一动作内两个同名王国（跨国改名/分裂后同名）会互相覆盖，撞名时按「现任国王→国 id」让位（D146）。
        string file = ExportCenter.UniqueFileName(ExportCenter.Kind.Lineage,
            "传承核查_" + name + scope, year, "txt", summary.currentKing, pKingdom.getID());
        string path;

        try
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine(pScope == DynastyScope.All ? "历代传承核查" : "王朝传承核查");
            text.AppendLine("====================");
            text.AppendLine("王国：\t" + pKingdom.name);
            text.AppendLine("生成于：\t" + ChronicleText.Year(year));
            text.AppendLine("现任国王：\t" + summary.currentKing);
            text.AppendLine("皇家氏族：\t" + RoyalClanName(pKingdom));
            text.AppendLine("国号：\t" + (string.IsNullOrEmpty(summary.realm) ? "—" : summary.realm));
            text.AppendLine("朝代：\t" + (summary.totalDynasties > 1
                ? "第" + ChronicleText.Count(summary.dynastyIndex) + "朝 / 共"
                  + ChronicleText.Count(summary.totalDynasties) + "朝"
                : "—"));
            text.AppendLine("享国：\t" + (summary.dynastyYears > 0
                ? ChronicleText.Count(summary.dynastyYears) + "年" : "—"));
            text.AppendLine("统计：\t" + summary.Text());
            text.AppendLine("体例：\t「关系」只写继任者相对前任的称谓：直系＝子/女/孙；同辈＝兄终弟及；旁支＝侄/堂/族；无血缘＝异姓或同族疏属。");
            text.AppendLine("\t「状态」按承继档位记直系/同辈/旁支/长辈/入继，另标开国/改朝/摄政/篡位/幼主/补录；「法统」记即位性质、复辟与辅政，与行悬停同源；谱系证据写在「判定」列。");
            text.AppendLine("\t「序号」本朝视图为本朝内任次，全史视图为通任序号（跨朝连续）；补录行没有任次，写「—」。");
            text.AppendLine();

            // 「判定」列是谱系证据（共祖、代距、路径），给核对用；玩家叙述另见「承继叙述」。
            text.AppendLine("序号\t在位\t前任\t继任\t关系\t世\t状态\t法统\t名号\t判定（谱系证据）");
            text.AppendLine("----\t----\t----\t----\t----\t--\t----\t----\t----\t----");

            LedgerRow previous = null;
            foreach (LedgerRow row in rows)
            {
                if (row.StartsSection(pScope, previous))
                {
                    text.AppendLine();
                    text.AppendLine("【" + (row.dynastyCurrent ? "本朝" : "前朝") + " · "
                        + row.DynastyLabel
                        + (row.dynastyStartYear > 0 ? "（第 " + row.dynastyStartYear + " 年起）" : string.Empty)
                        + "】");
                }
                previous = row;

                string detail = row.detail.Replace("\n", " ");
                string state = row.recorded ? row.Marker : "—";
                string law = row.LawFacts.Replace("\n", "；");

                text.Append(SeqText(row)).Append('\t')
                    .Append(row.ReignText).Append('\t')
                    .Append(row.fromName).Append('\t')
                    .Append(row.KingText).Append('\t')
                    .Append(row.RelationText).Append('\t')
                    .Append(row.GenerationText).Append('\t')
                    .Append(state).Append('\t')
                    .Append(law).Append('\t')
                    .Append(string.IsNullOrEmpty(row.title) ? "—" : row.title).Append('\t')
                    .Append(detail).AppendLine();
            }

            // P5：法统事件流水——正常继位 / 改朝 / 裂国 / 空位 / 幼主辅政。
            IReadOnlyList<LedgerEvent> ledger_events = RestorationContinuity.Events(pKingdom.getID(), pScope);
            if (ledger_events.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("法统事件");
                text.AppendLine("====================");
                text.AppendLine("体例：\t每条事件按当时写下的文本记录；群雄逐鹿另记自立城/新国 id 与开战家数（争立或清君侧）。");
                text.AppendLine();

                foreach (LedgerEvent item in ledger_events)
                {
                    if (item == null) continue;

                    text.Append('[').Append(item.seq).Append("] 第 ")
                        .Append(item.year).Append(" 年\t")
                        .Append(KindText(item.kind));
                    if (item.kingdomId != pKingdom.getID() &&
                        LineageLedger.TryGetCountry(item.kingdomId, out CountryRecord source))
                        text.Append("　前承　").Append(source.Name());

                    if (!string.IsNullOrEmpty(item.note)) text.Append("　").Append(item.note);
                    if (item.wars > 0) text.Append("　开战家数=").Append(item.wars);
                    if (!string.IsNullOrEmpty(item.cities)) text.Append("　自立城=").Append(item.cities);
                    if (!string.IsNullOrEmpty(item.newKingdoms)) text.Append("　新国=").Append(item.newKingdoms);
                    text.AppendLine();
                }
            }

            // 在位纪略：定谥要用「国土增减、战争胜负、战损比」，导出也照同一份数据给一遍
            List<LedgerRow> stats_rows = new List<LedgerRow>();
            foreach (LedgerRow row in rows)
            {
                if (row.recorded && row.hasReignStats) stats_rows.Add(row);
            }

            if (stats_rows.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("在位纪略（供定谥参考）");
                text.AppendLine("====================");
                text.AppendLine("体例：\t战事按本国参战时的王任归属；去位后结局仍归原任，阵营伤亡不冒充本国战损。");
                text.AppendLine("\t战损比「1 : 2.8」= 我方每阵亡 1 人，敌方阵亡 2.8 人。");
                text.AppendLine();

                foreach (LedgerRow row in stats_rows)
                {
                    text.AppendLine("[" + SeqText(row) + "] 第 " + row.year + " 年　" + row.KingText);
                    text.AppendLine("      " + ReignStatsText.Cities(row.startCities, row.endCities)
                        + "　" + ReignStatsText.Population(row.startPopulation, row.endPopulation));
                    text.AppendLine("      " + ReignStatsText.Wars(row.warsWon, row.warsLost, row.warsPeace, row.warsOngoing));
                    text.AppendLine("      " + ReignStatsText.Losses(row.deadOurs, row.deadTheirs));
                    text.AppendLine();
                }
            }

            // 本纪：名号与编年。数据先于样式——这里先给出可直接核对的纯文本形态。
            List<LedgerRow> chronicle = new List<LedgerRow>();
            foreach (LedgerRow row in rows)
            {
                if (row.recorded) chronicle.Add(row);
            }

            if (chronicle.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("本纪（编年）");
                text.AppendLine("====================");
                text.AppendLine("体例：\t「名号」= 庙号 + 谥号；谥号在死亡确认后按已冻结在位事实定，判据附在同一行。");
                text.AppendLine("\t编年只记当时写下的文本，事后再算不出当时的数字。");
                text.AppendLine();

                // 朝界由账本派生（D104）：每朝第一任前单起一行，不靠国号是否变化来猜。
                foreach (LedgerRow row in chronicle)
                {
                    if (row.dynastyFirst)
                    {
                        text.AppendLine("── 第 " + row.dynastyIndex + " 朝 · " + row.DynastyLabel + " ──");
                        text.AppendLine();
                    }

                    string head = "[" + SeqText(row) + "] "
                        + row.ReignText + "　" + row.KingText;
                    if (!string.IsNullOrEmpty(row.era)) head += "　年号 " + row.era;
                    if (!string.IsNullOrEmpty(row.regnal)) head += "　" + row.regnal;
                    text.AppendLine(head);

                    text.AppendLine(row.isFirst
                        ? "      先君：—（开国）"
                        : "      先君：" + row.fromName + "　关系：" + row.RelationText);

                    if (!string.IsNullOrEmpty(row.narrative))
                    {
                        text.AppendLine("      承继：" + row.narrative);
                    }

                    if (!string.IsNullOrEmpty(row.posthumousReason))
                    {
                        text.AppendLine("      " + ChronicleText.Posthumous(row.posthumousReason));
                    }
                    if (row.imperialHonorText.Length > 0) text.AppendLine("      " + row.imperialHonorText);

                    if (row.events.Count == 0)
                    {
                        text.AppendLine("      （无编年）");
                    }
                    else
                    {
                        bool eraShown = false;
                        foreach (ReignEvent item in row.events)
                        {
                            int eraYear = row.EventEraYear(item.year);
                            bool annotate = !eraShown && eraYear > 0 && item.year >= eraYear && item.year <= row.reignUntil;
                            text.AppendLine("      "
                                + ChronicleText.DatedYear(row.era, item.year, eraYear, row.reignUntil, annotate)
                                + "，" + item.text);
                            if (annotate) eraShown = true;
                        }
                    }

                    text.AppendLine();
                }
            }

            List<LedgerRow> gaps = new List<LedgerRow>();
            foreach (LedgerRow row in rows)
            {
                if (!row.recorded || row.isFirst) continue;
                if (row.degree == KinDegree.Direct || row.degree == KinDegree.Sibling) continue;

                gaps.Add(row);
            }

            if (gaps.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("旁支与改朝逐条（供核对规则）");
                text.AppendLine("====================");

                foreach (LedgerRow row in gaps)
                {
                    text.AppendLine("[" + SeqText(row) + "] 第 " + row.year + " 年　" + row.fromName + " → " + row.toName);
                    text.AppendLine("      关系：" + row.RelationText);
                    if (!string.IsNullOrEmpty(row.clanName)) text.AppendLine("      继任者氏族：" + row.clanName);
                    if (!string.IsNullOrEmpty(row.narrative)) text.AppendLine("      承继叙述：" + row.narrative);
                    if (!string.IsNullOrEmpty(row.detail))
                        text.AppendLine("      谱系证据：" + row.detail.Replace("\n", " "));
                    text.AppendLine();
                }
            }

            ExportCenter.Write(ExportCenter.Kind.Lineage, file, text.ToString(), out path);
            return path;
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 导出失败：" + e);
            return null;
        }
    }

    /// <summary>辅政类型的中文标签（账本存英文枚举，显示不能直接写 Mother）。</summary>
    public static string RegentText(string pKind)
    {
        switch (pKind)
        {
            case RegentKinds.Mother: return "母后";
            case RegentKinds.ClanElder: return "宗正";
            case RegentKinds.RecordedCounsel: return "已记录";
            default: return string.IsNullOrEmpty(pKind) ? "已记录" : pKind;
        }
    }

    /// <summary>事件类型的中文标签（导出与 UI 共用）。</summary>
    public static string KindText(string pKind)
    {
        switch (pKind)
        {
            case AccessionKinds.LawfulAccession: return "正常继位";
            case AccessionKinds.Provisional: return "摄政";
            case AccessionKinds.CoupWithinDynasty: return "宗室夺位";
            case AccessionKinds.CoupFoundedDynasty: return "夺位改朝";
            case "CoupSucceeded": return "谋位成功";
            case "CoupFailed": return "谋位失败";
            case AccessionKinds.Usurped: return "篡位";
            case AccessionKinds.DynastyFounded: return "改朝";
            case "DynastyEnded": return "旧朝结束";
            case "DynasticSchism": return "群雄逐鹿";
            case "SuccessionPending": return "王位空悬";
            case "RegencyRecorded": return "幼主辅政";
            case "ChiefAccession": return "宗子继任";
            case "NoChief": return "无合法宗子";
            case ClanEventKinds.BranchSplit: return "五服别族";
            case ClanEventKinds.ChiefVacant: return "宗祧空位";
            case "MigrationWarning": return "旧档告警";
            default: return string.IsNullOrEmpty(pKind) ? "—" : pKind;
        }
    }

    internal static string RoyalClanName(Kingdom pKingdom)
    {
        if (pKingdom.data.royal_clan_id < 0L) return "（无）";

        Clan clan = World.world.clans.get(pKingdom.data.royal_clan_id);
        if (clan == null || clan.isRekt()) return "（已灭）";

        return clan.name;
    }

}
