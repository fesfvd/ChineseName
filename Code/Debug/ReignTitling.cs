using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>即位发年号，身后依事功与法统定庙号，死亡初谥交 PosthumousModelCore。</summary>
internal static class ReignTitling
{
    /// <summary>年号首字（偏「承天景命」一路）。</summary>
    private static readonly string[] EraHeads =
    {
        "承", "永", "景", "嘉", "延", "建", "太", "天", "开", "至",
        "大", "咸", "绍", "康", "淳", "乾", "宣", "靖", "安", "兴",
        "崇", "正", "光", "昭"
    };

    /// <summary>年号次字（偏「光熙元祐」一路）。</summary>
    private static readonly string[] EraTails =
    {
        "光", "熙", "元", "祐", "平", "宁", "昌", "和", "武", "文",
        "德", "义", "明", "章", "泰", "初", "始", "康", "靖", "兴",
        "隆", "庆", "祥", "瑞"
    };

    // ── 庙号字池 ────────────────────────────────────────────────────────
    // 宪法 10.8.19：祖有功而宗有德。祖字只有三条来路——创业、开拓、定乱；
    // 宗字只认真实德分与德据。两池互不借用：祖字用尽宁可无号，也不让开拓之主
    // 改称「X宗」；宗字用尽同理不借祖字，也不重号。
    private static readonly string[] AncestorFounding =
    { "太祖", "高祖", "肇祖", "烈祖", "显祖" };

    private static readonly string[] AncestorExpanding =
    { "世祖", "圣祖", "成祖", "昭祖", "定祖" };

    private static readonly string[] AncestorQuelling =
    { "中祖", "兴祖", "光祖", "德祖" };

    /// <summary>祖字三池，顺序＝判定优先级（创业 → 开拓 → 定乱）。</summary>
    private static readonly string[][] AncestorPools =
    { AncestorFounding, AncestorExpanding, AncestorQuelling };

    // 宗字只从旧六十二个宗号里分池，不新造字；亡国语义号（EndTemples）整体不用。
    private static readonly string[] ZongRestored =
    { "中宗", "绍宗", "光宗" };

    private static readonly string[] ZongMerit =
    { "武宗", "成宗", "宪宗", "宣宗", "烈宗", "庄宗", "襄宗", "崇宗", "兴宗" };

    private static readonly string[] ZongVirtue =
    {
        "仁宗", "文宗", "孝宗", "穆宗", "德宗", "章宗", "献宗", "安宗", "宁宗",
        "顺宗", "恭宗", "简宗", "康宗", "惠宗", "敬宗"
    };

    private const string Taizong = "太宗";

    private static readonly string[] ZongKeeping =
    {
        Taizong, "高宗", "世宗", "睿宗", "玄宗", "代宗", "明宗", "定宗", "裕宗",
        "景宗", "真宗", "道宗", "圣宗"
    };

    private static readonly string[] ZongGeneral =
    {
        "显宗", "肃宗", "神宗", "理宗", "度宗", "端宗", "昭宗", "熙宗", "毅宗",
        "义宗", "哲宗", "徽宗", "钦宗", "英宗", "桓宗", "元宗"
    };

    /// <summary>亡国/出奔语义极强的庙号；不进任何池，也不作兜底。</summary>
    private static readonly string[] EndTemples =
    { "哀宗", "怀宗", "思宗", "熹宗", "僖宗", "懿宗" };

    /// <summary>宗字五池：中兴 / 功类 / 德类 / 守成 / 通用（下标即取号次序依据）。</summary>
    private static readonly string[][] ZongPools =
    { ZongRestored, ZongMerit, ZongVirtue, ZongKeeping, ZongGeneral };

    private const int ZongKeepingIndex = 3;

    private static readonly string[] AllAncestors =
        Concat(AncestorFounding, AncestorExpanding, AncestorQuelling);

    private static readonly string[] AllZongs =
        Concat(ZongRestored, ZongMerit, ZongVirtue, ZongKeeping, ZongGeneral);

    private static string[] Concat(params string[][] pPools)
    {
        List<string> all = new List<string>();
        for (int i = 0; i < pPools.Length; i++)
        {
            string[] pool = pPools[i];
            if (pool == null) continue;
            for (int j = 0; j < pool.Length; j++)
                if (!all.Contains(pool[j])) all.Add(pool[j]);
        }
        return all.ToArray();
    }

    /// <summary>一朝不重号的宗号总数（不含祖号与亡国号）。用例与文档据此核对容量。</summary>
    internal static int TempleCapacity
    {
        get { return AllZongs.Length; }
    }

    /// <summary>祖字总数（三池并集）；同朝不重号，全尽则无号。</summary>
    internal static int AncestorCapacity
    {
        get { return AllAncestors.Length; }
    }

    /// <summary>宗字全集（副本）；字类完备性用例用。</summary>
    internal static string[] ZongWords()
    {
        string[] copy = new string[AllZongs.Length];
        AllZongs.CopyTo(copy, 0);
        return copy;
    }

    /// <summary>祖字全集（副本）。</summary>
    internal static string[] AncestorWords()
    {
        string[] copy = new string[AllAncestors.Length];
        AllAncestors.CopyTo(copy, 0);
        return copy;
    }

    /// <summary>按朝收集年号或庙号。</summary>
    private static HashSet<string> UsedIn(KingdomLedger pLedger, int pStart, int pEnd, Func<ReignRecord, string> pField)
    {
        bool hasDynastyFacts = pLedger != null && LineageLedger.PolitiesOf(pLedger.kingdomId).Count > 0;
        return UsedIn(pLedger, hasDynastyFacts, pStart, pEnd, pField);
    }

    /// <summary>已取好「本账本有没有朝表」的版本：判号现场一次取好，逐条不再重建朝表。</summary>
    private static HashSet<string> UsedIn(TitleScope pScope, int pStart, int pEnd, Func<ReignRecord, string> pField)
    {
        return UsedIn(pScope == null ? null : pScope.ledger, pScope != null && pScope.hasDynasties,
            pStart, pEnd, pField);
    }

    private static HashSet<string> UsedIn(KingdomLedger pLedger, bool pHasDynastyFacts, int pStart, int pEnd,
        Func<ReignRecord, string> pField)
    {
        HashSet<string> used = new HashSet<string>();
        if (pLedger == null || pLedger.records == null) return used;

        int start = pStart < 0 ? 0 : pStart;
        int end = pEnd > pLedger.records.Count ? pLedger.records.Count : pEnd;
        bool hasDynastyFacts = pHasDynastyFacts;
        ReignRecord first = start < pLedger.records.Count ? pLedger.records[start] : null;
        for (int i = start; i < end; i++)
        {
            ReignRecord item = pLedger.records[i];
            if (hasDynastyFacts &&
                (item == null || item.dynastyIndex <= 0 ||
                 (first != null && item.dynastyIndex != first.dynastyIndex))) continue;
            string value = item == null ? null : pField(item);
            if (!string.IsNullOrEmpty(value)) used.Add(value);
            // 敕号保留原评，后任取号也须给恢复自动留位。
            if (item != null && pField == EraOf && !string.IsNullOrEmpty(item.era)) used.Add(item.era);
        }
        if (hasDynastyFacts && first != null && first.dynastyIndex > 0)
            foreach (PolityView stage in RestorationContinuity.RelatedStages(pLedger.kingdomId, first.dynastyIndex))
            {
                if (stage.kingdomId == pLedger.kingdomId && stage.index == first.dynastyIndex) continue;
                foreach (ReignRecord item in RestorationContinuity.Slice(stage).records)
                {
                    string value = pField(item);
                    if (!string.IsNullOrEmpty(value)) used.Add(value);
                    if (pField == EraOf && !string.IsNullOrEmpty(item.era)) used.Add(item.era);
                }
            }
        if (pField == TempleOf && first != null)
            foreach (PolityView stage in RestorationContinuity.RelatedStages(pLedger.kingdomId, first.dynastyIndex))
                if (LineageLedger.TryGetCountry(stage.kingdomId, out CountryRecord country))
                {
                    DynastyRecord dynasty = country.dynasties.Find(d => d != null && d.index == stage.index);
                    if (dynasty?.templeDecrees == null) continue;
                    foreach (TempleDecree command in dynasty.templeDecrees)
                        if (command != null && command.mode == TempleDecreeMode.Decreed && !string.IsNullOrEmpty(command.temple))
                            used.Add(command.temple);
                }
        return used;
    }

    private static readonly Func<ReignRecord, string> EraOf = pRecord => pRecord.EffectiveEra;
    private static readonly Func<ReignRecord, string> TempleOf = pRecord => pRecord.EffectiveTemple;

    /// <summary>某一朝区间 [pStart, pEnd) 内已用过的年号。</summary>
    internal static HashSet<string> UsedEras(KingdomLedger pLedger, int pStart, int pEnd)
    {
        return UsedIn(pLedger, pStart, pEnd, EraOf);
    }

    /// <summary>某一朝区间 [pStart, pEnd) 内已用过的庙号。</summary>
    internal static HashSet<string> UsedTemples(KingdomLedger pLedger, int pStart, int pEnd)
    {
        return UsedIn(pLedger, pStart, pEnd, TempleOf);
    }

    /// <summary>取某条记录所在朝已用过的庙号；找不到朝时退回全表。</summary>
    internal static HashSet<string> UsedTemples(KingdomLedger pLedger, ReignRecord pRecord)
    {
        return UsedTemples(Scope(pLedger), pRecord);
    }

    /// <summary>同上，复用判号现场（朝表已切好）。</summary>
    internal static HashSet<string> UsedTemples(TitleScope pScope, ReignRecord pRecord)
    {
        DynastyEpoch epoch = pScope == null ? null : pScope.EpochOf(pRecord);
        if (epoch != null) return UsedIn(pScope, epoch.start, epoch.end, TempleOf);
        return UsedIn(pScope, 0, RecordCount(pScope), TempleOf);
    }

    internal static HashSet<string> UsedPosthumous(KingdomLedger ledger, ReignRecord target)
    {
        return new HashSet<string>(CountryPosthumousNames(ledger, target));
    }

    private static int RecordCount(TitleScope pScope)
    {
        return pScope == null || pScope.ledger == null || pScope.ledger.records == null ? 0 : pScope.ledger.records.Count;
    }

    /// <summary>
    /// 一次判号共用的只读现场（审查 N18）：朝表、守方内乱胜场、灭国年表各建一次。
    ///
    /// 以前每条记录都从 <see cref="DynastyEpochs.EpochOf"/> 重建整张朝表，再把全部 Wars
    /// 线性扫两遍；「本朝补空庙号」与整本重算都是逐条走这条链，代价 O(任数 × 战事数)。
    /// 现在调用方建一个现场，判多少条都只建一次；单条路径（死亡定谥）也照此办，语义不变。
    /// </summary>
    internal sealed class TitleScope
    {
        internal KingdomLedger ledger;
        internal List<DynastyEpoch> epochs;
        internal bool hasDynasties;
        private Dictionary<long, int> _rebellionWins;
        private List<Annexation> _annexations;
        private readonly Dictionary<long, List<(WarParticipantRecord Part, bool Rebellion)>> _settlements =
            new Dictionary<long, List<(WarParticipantRecord Part, bool Rebellion)>>();

        internal DynastyEpoch EpochOf(ReignRecord pRecord)
        {
            return DynastyEpochs.EpochOf(ledger, epochs, hasDynasties, pRecord);
        }

        internal int RebellionWins(long pReignId)
        {
            int count;
            return _rebellionWins != null && _rebellionWins.TryGetValue(pReignId, out count) ? count : 0;
        }

        /// <summary>本任之内灭掉的国家数：按国去重，只看国档终结年落在任期内。</summary>
        internal int Annexed(int pFromYear, int pToYear)
        {
            return CountAnnexed(_annexations, pFromYear, pToYear);
        }

        internal void SetWars(IReadOnlyList<WarRecord> wars)
        {
            _rebellionWins = RebellionWinsByReign(wars);
            _annexations = AnnexationsOf(wars, LineageLedger.Countries(), ledger.kingdomId);
            foreach (WarRecord war in wars)
            {
                WarParticipantRecord part = war?.ParticipantOf(ledger.kingdomId);
                if (part == null || !part.settled || part.reignId < 0L) continue;
                if (!_settlements.TryGetValue(part.reignId, out List<(WarParticipantRecord Part, bool Rebellion)> terms))
                {
                    terms = new List<(WarParticipantRecord Part, bool Rebellion)>();
                    _settlements.Add(part.reignId, terms);
                }
                terms.Add((part, IsRebellion(war.warType)));
            }
        }

        internal void ExcludeLaterWarResults(ReignRecord record, PosthumousInput input)
        {
            if (record.deathYear <= 0 || !_settlements.TryGetValue(record.reignId, out List<(WarParticipantRecord Part, bool Rebellion)> terms))
                return;
            foreach (var term in terms)
            {
                WarParticipantRecord part = term.Part;
                if (part.endYear <= record.deathYear) continue;
                if (part.outcome == LineageLedger.WAR_WON && part.stance == STANCE_DEFENDER
                    && term.Rebellion)
                    input.rebDefWins = Math.Max(0, input.rebDefWins - 1);
                if (!part.credited) continue;
                if (part.outcome == LineageLedger.WAR_WON) input.warWon = Math.Max(0, input.warWon - 1);
                if (part.outcome == LineageLedger.WAR_LOST) input.warLost = Math.Max(0, input.warLost - 1);
                if (part.outcome == LineageLedger.WAR_PEACE) input.warPeace = Math.Max(0, input.warPeace - 1);
            }
        }
    }

    internal struct Annexation
    {
        internal long loser;
        internal int endedYear;
    }

    /// <summary>建判号现场：朝表切一次，战事扫一遍，逐条判号复用。</summary>
    internal static TitleScope Scope(KingdomLedger pLedger)
    {
        TitleScope scope = new TitleScope();
        scope.ledger = pLedger;
        List<PolityView> polities = pLedger == null
            ? new List<PolityView>() : LineageLedger.PolitiesOf(pLedger.kingdomId);
        scope.hasDynasties = polities.Count > 0;
        scope.epochs = DynastyEpochs.Build(pLedger, polities);
        if (pLedger == null || pLedger.kingdomId <= 0L) return scope;

        scope.SetWars(LineageLedger.Wars());
        return scope;
    }

    /// <summary>以守方身份赢下内乱（rebellion / inspire）的场数，按 reignId 聚合；同一战对同一任只记一次。</summary>
    private static Dictionary<long, int> RebellionWinsByReign(IReadOnlyList<WarRecord> pWars)
    {
        Dictionary<long, int> wins = new Dictionary<long, int>();
        if (pWars == null) return wins;

        HashSet<long> counted = new HashSet<long>();
        for (int i = 0; i < pWars.Count; i++)
        {
            WarRecord war = pWars[i];
            if (war == null || war.participants == null || !IsRebellion(war.warType)) continue;
            counted.Clear();
            for (int j = 0; j < war.participants.Count; j++)
            {
                WarParticipantRecord part = war.participants[j];
                if (part == null || part.reignId <= 0L) continue;
                if (part.stance != STANCE_DEFENDER || part.outcome != LineageLedger.WAR_WON) continue;
                if (!counted.Add(part.reignId)) continue;
                int count;
                wins.TryGetValue(part.reignId, out count);
                wins[part.reignId] = count + 1;
            }
        }
        return wins;
    }

    /// <summary>本国打赢、且败方国档已终结的战事：每条只留「败国 id + 终结年」，供按任期区间数数。</summary>
    private static List<Annexation> AnnexationsOf(IReadOnlyList<WarRecord> pWars,
        IReadOnlyList<CountryRecord> pCountries, long pKingdomId)
    {
        List<Annexation> annexations = new List<Annexation>();
        if (pWars == null || pCountries == null || pKingdomId <= 0L) return annexations;

        Dictionary<long, CountryRecord> ended = EndedCountries(pCountries);
        for (int i = 0; i < pWars.Count; i++)
        {
            WarRecord war = pWars[i];
            if (war == null) continue;
            long loser;
            if (war.winner == LineageLedger.WAR_WINNER_ATTACKERS && war.attackerKingdomId == pKingdomId)
                loser = war.defenderKingdomId;
            else if (war.winner == LineageLedger.WAR_WINNER_DEFENDERS && war.defenderKingdomId == pKingdomId)
                loser = war.attackerKingdomId;
            else continue;
            if (loser <= 0L || loser == pKingdomId) continue;
            CountryRecord country;
            if (!ended.TryGetValue(loser, out country)) continue;
            annexations.Add(new Annexation { loser = loser, endedYear = country.EndedYear() });
        }
        return annexations;
    }

    /// <summary>已终结的国档，按 kingdomId 索引；未终结与空档不进表。</summary>
    private static Dictionary<long, CountryRecord> EndedCountries(IReadOnlyList<CountryRecord> pCountries)
    {
        Dictionary<long, CountryRecord> map = new Dictionary<long, CountryRecord>();
        if (pCountries == null) return map;
        for (int i = 0; i < pCountries.Count; i++)
        {
            CountryRecord country = pCountries[i];
            if (country == null || !country.HasEnded()) continue;
            map[country.kingdomId] = country;
        }
        return map;
    }

    /// <summary>区间内灭掉的国家数：按败国 id 去重。</summary>
    private static int CountAnnexed(List<Annexation> pAnnexations, int pFromYear, int pToYear)
    {
        if (pAnnexations == null || pToYear <= 0) return 0;
        int fromYear = pFromYear > 0 ? pFromYear : 0;
        HashSet<long> losers = new HashSet<long>();
        for (int i = 0; i < pAnnexations.Count; i++)
        {
            Annexation item = pAnnexations[i];
            if (item.endedYear < fromYear || item.endedYear > pToYear) continue;
            losers.Add(item.loser);
        }
        return losers.Count;
    }

    /// <summary>
    /// 取一个没用过的年号。用定序枚举而不是随机数：同一份存档重算得到同一个年号，
    /// 推演能断言，读档也不会因为随机源不同而改名。
    /// </summary>
    internal static string NextEra(int pSeed, HashSet<string> pUsed)
    {
        int total = EraHeads.Length * EraTails.Length;
        int start = pSeed % total;
        if (start < 0) start += total;

        for (int step = 0; step < total; step++)
        {
            int index = (start + step * 37) % total;
            string candidate = EraHeads[index / EraTails.Length] + EraTails[index % EraTails.Length];
            if (pUsed == null || !pUsed.Contains(candidate)) return candidate;
        }

        // 全用完了：宁可重一个，也不让年号空着
        return EraHeads[start / EraTails.Length] + EraTails[start % EraTails.Length];
    }

    /// <summary>
    /// 庙号判定。祖以功、宗以德（宪法 10.8.19）：
    ///   祖＝创业（本朝首任且立朝、朝祚十年以上、非失国）／开拓（倍疆，或半疆且灭国；
    ///     疆域失载时城增四分之一（至少四城）且灭国）／定乱（以守方身份赢下内乱，且不失城、不蹙疆）；
    ///   宗＝五门（非恶谥、非亡国、成年、在位五年、merit ≥ 70）加德分 ≥ 60、德据两项。
    /// 庙号一律身后定：这里只判「该不该有号」，何时调由调用方管（死亡定谥之后）。
    /// </summary>
    internal static string Temple(KingdomLedger pLedger, ReignRecord pRecord, HashSet<string> pUsed)
    {
        return Temple(Scope(pLedger), pRecord, pUsed);
    }

    /// <summary>同上，复用判号现场。</summary>
    internal static string Temple(TitleScope pScope, ReignRecord pRecord, HashSet<string> pUsed)
    {
        TempleFacts facts;
        if (!TryTempleFacts(pScope, pRecord, out facts)) return string.Empty;
        return TempleName(facts, pUsed);
    }

    /// <summary>
    /// 校准用诊断：说出这条任期走的是哪一路庙号（创业／开拓／定乱／宗），无号返回空串。
    /// 只供 `--audit-titles` 统计，不参与落盘，也不改变判号结果。
    /// </summary>
    internal static string TemplePath(KingdomLedger pLedger, ReignRecord pRecord)
    {
        TempleFacts facts;
        if (!TryTempleFacts(Scope(pLedger), pRecord, out facts)) return string.Empty;
        if (!PassesCommon(facts)) return string.Empty;
        int ancestor = AncestorKind(facts);
        if (ancestor == 0) return "创业";
        if (ancestor == 1) return "开拓";
        if (ancestor == 2) return "定乱";
        return PassesVirtue(facts) ? "宗" : string.Empty;
    }

    /// <summary>别录只解释与自动判号共用的否决门，不复制门槛，也不重新发号。</summary>
    internal static string TempleAbsenceReason(TitleScope pScope, ReignRecord pRecord)
    {
        TempleFacts facts;
        if (!TryTempleFacts(pScope, pRecord, out facts)) return "NotGranted";
        string reason = CommonFailure(facts);
        if (reason == "GrassKing")
        {
            DynastyEpoch epoch = pScope != null && pScope.hasDynasties ? pScope.EpochOf(pRecord) : null;
            // 展示起年的回退不能证明真实朝祚；别录不据此称旧档亡君为草头王。
            if (epoch == null || epoch.foundedYear <= 0) return "NotGranted";
        }
        return reason.Length == 0 ? "NotGranted" : reason;
    }

    /// <summary>
    /// 庙号判定的全部入参：由任期事实与朝表填一次，判定本身是纯函数。
    /// 失载字段各自带 *Known 标志，判定里不拿 0 冒充事实。
    /// </summary>
    internal struct TempleFacts
    {
        public bool statsKnown;      // 任期统计可知（宗号与开拓/定乱的前置）
        public string posthumous;
        public PosthumousNature posthumousNature;
        public float merit;
        public float gong;
        public float de;
        public int years;
        public int deathAge;
        public string endKind;
        public int rank;             // 本朝第几任（0 = 首任）
        public bool isFounder;       // 本朝首任且确为立朝者：国之初代、改朝开国、篡立开朝（v1.36）
        public bool isUsurper;       // 以臣夺君开的朝：创业池里跳过太祖，自高祖起取（v1.36）
        public bool isRestored;      // 复辟（同一人二次在位）：只进中兴宗池，不发祖号
        public bool prefersTaizong;
        public int dynastyYears;
        public bool hasSuccessor;
        public bool landKnown;
        public float landRatio;      // 疆域净增比例；landKnown 为假时无意义
        public int cityDelta;
        public int cityNeed;
        public bool popKnown;
        public float popRatio;
        public int warCount;
        public int deadOurs;
        public int deadTheirs;
        public int rebDefWins;       // 以守方身份赢下的 rebellion/inspire 场数
        public int annexed;          // 任内灭掉的国数（本国为胜方，对方国档在此任终结）
    }

    // 门槛常量（唯一一处）：P3 用实档校准只动这里，判定逻辑不散落数字。
    private const float LandDouble = 1.0f;             // 倍疆：无需旁证
    private const float LandHalf = 0.5f;               // 半疆：须有灭国为证
    private const int AnnexProof = 1;
    private const float LandShrinkForFounder = -0.2f;  // 创业祖的失国否决
    private const float LandShrinkForQuelling = -0.1f;
    private const float LandShrinkForVirtue = -0.05f;
    private const float VirtueFloor = 60f;
    private const int VirtueProofNeed = 2;
    private const float PopGrowFloor = 0.15f;
    private const int MiniDynastyYears = 10;
    private const int MinVirtueYears = 5;
    private const int AdultAge = 20;
    private const int TempleFoundingKind = 0;   // AncestorPools 下标：创业
    private const int TaizongDrawLimit = int.MaxValue / 4 + 1; // StableSeed 的四分之一取值范围

    /// <summary>
    /// 庙号纯判定：祖按三事（创业、开拓、定乱），宗按五门加德分与德据。
    /// 无号返回空串；宗字与祖字互不借用，同朝不重号。
    /// </summary>
    internal static string TempleName(TempleFacts pFacts, HashSet<string> pUsed)
    {
        if (!PassesCommon(pFacts)) return string.Empty;

        int ancestor = AncestorKind(pFacts);
        if (ancestor >= 0) return PickAncestor(ancestor, pUsed, pFacts.isUsurper);

        if (!PassesVirtue(pFacts)) return string.Empty;
        if (!pFacts.isRestored && pFacts.prefersTaizong && (pUsed == null || !pUsed.Contains(Taizong)))
            return Taizong;
        return PickZong(ZongKind(pFacts), pUsed);
    }

    /// <summary>祖、宗共用的前置门：草头王、恶谥、亡国、幼主一概无号。</summary>
    private static bool PassesCommon(TempleFacts pFacts)
    {
        return CommonFailure(pFacts).Length == 0;
    }

    private static string CommonFailure(TempleFacts pFacts)
    {
        // 草头王：朝祚不足十年且没有继任者——史书不为草头王立庙。
        if (!pFacts.hasSuccessor && pFacts.dynastyYears < MiniDynastyYears) return "GrassKing";
        bool rebuke = pFacts.posthumousNature == PosthumousNature.Unknown
            ? ReignScore.IsLegacyTempleRebuke(pFacts.posthumous)
            : PosthumousModelCore.VetoTemple(pFacts.posthumousNature);
        if (rebuke) return "Evil";
        if (ReignEndKind.IsCountryEnd(pFacts.endKind)) return "CountryFall";
        return pFacts.deathAge > 0 && pFacts.deathAge < AdultAge ? "Minor" : string.Empty;
    }

    /// <summary>祖号三事，返回池下标；不成立返回 -1。复辟不称祖。</summary>
    private static int AncestorKind(TempleFacts pFacts)
    {
        if (pFacts.isRestored) return -1;
        if (FounderPath(pFacts)) return 0;
        if (!pFacts.statsKnown) return -1;   // 开拓与定乱靠数据，失载即不判
        if (ExpansionPath(pFacts)) return 1;
        if (QuellingPath(pFacts)) return 2;
        return -1;
    }

    /// <summary>创业：功是事件，不看功德分；朝祚与失国否决两项把关。</summary>
    private static bool FounderPath(TempleFacts pFacts)
    {
        if (pFacts.rank != 0 || !pFacts.isFounder) return false;
        if (pFacts.dynastyYears < MiniDynastyYears) return false;
        // 失国否决：丢了二成以上疆土又少了城，不认创业；疆域失载则不判。
        return !(pFacts.landKnown && pFacts.landRatio <= LandShrinkForFounder && pFacts.cityDelta < 0);
    }

    /// <summary>开拓：倍疆自身即证；半疆须辅以灭国；疆域失载（旧档）时城增四分之一且确有灭国。</summary>
    private static bool ExpansionPath(TempleFacts pFacts)
    {
        if (pFacts.landKnown)
        {
            if (pFacts.landRatio >= LandDouble) return true;
            return pFacts.landRatio >= LandHalf && pFacts.annexed >= AnnexProof;
        }
        return pFacts.cityDelta >= pFacts.cityNeed && pFacts.annexed >= AnnexProof;
    }

    /// <summary>定乱：以守方身份赢下内乱才算镇压；叛方赢是篡夺，不算功。</summary>
    private static bool QuellingPath(TempleFacts pFacts)
    {
        if (pFacts.rebDefWins < 1) return false;
        if (pFacts.cityDelta < 0) return false;
        return !pFacts.landKnown || pFacts.landRatio > LandShrinkForQuelling;
    }

    /// <summary>宗号五门加德分、德据；德据失载项不计。</summary>
    private static bool PassesVirtue(TempleFacts pFacts)
    {
        if (!pFacts.statsKnown) return false;
        if (pFacts.years < MinVirtueYears) return false;
        if (pFacts.merit < TitlingAxes.DarkFloor) return false;
        if (pFacts.de < VirtueFloor) return false;
        return VirtueEvidence(pFacts) >= VirtueProofNeed;
    }

    /// <summary>德据：养民、守成、疆不蹙、不黩武，逐项成立计数。</summary>
    private static int VirtueEvidence(TempleFacts pFacts)
    {
        int count = 0;
        if (pFacts.popKnown && pFacts.popRatio >= PopGrowFloor) count++;
        if (pFacts.cityDelta >= 0) count++;
        if (pFacts.landKnown && pFacts.landRatio > LandShrinkForVirtue) count++;
        if (pFacts.warCount == 0 || pFacts.deadTheirs >= pFacts.deadOurs) count++;
        return count;
    }

    /// <summary>宗字归类：中兴／功类／德类／守成（两分相等）。</summary>
    private static int ZongKind(TempleFacts pFacts)
    {
        if (pFacts.isRestored) return 0;
        if (pFacts.gong > pFacts.de) return 1;
        if (pFacts.de > pFacts.gong) return 2;
        return ZongKeepingIndex;
    }

    /// <summary>
    /// 祖字：本类池尽借其他祖字；三池全尽宁缺，不落宗字。
    /// 篡立（v1.36）：创业池从第二位（高祖）起取，太祖只留给正立之君。
    /// </summary>
    private static string PickAncestor(int pKind, HashSet<string> pUsed, bool pUsurper)
    {
        int skip = pKind == TempleFoundingKind && pUsurper ? 1 : 0;
        string name = FirstFree(pUsed, AncestorPools[pKind], skip);
        for (int i = 0; i < AncestorPools.Length && string.IsNullOrEmpty(name); i++)
            if (i != pKind) name = FirstFree(pUsed, AncestorPools[i], 0);
        return name;
    }

    /// <summary>宗字：本类→守成→通用；全尽宁缺，不借祖字。</summary>
    private static string PickZong(int pKind, HashSet<string> pUsed)
    {
        string name = FirstFree(pUsed, ZongPools[pKind]);
        if (string.IsNullOrEmpty(name) && pKind != ZongKeepingIndex)
            name = FirstFree(pUsed, ZongKeeping);
        if (string.IsNullOrEmpty(name)) name = FirstFree(pUsed, ZongGeneral);
        return name;
    }

    /// <summary>按偏好序取第一个没被用过的；池尽返回空，不重号。pSkip 用于篡立跳过太祖。</summary>
    private static string FirstFree(HashSet<string> pUsed, string[] pPool, int pSkip = 0)
    {
        if (pPool == null || pPool.Length == 0) return string.Empty;
        for (int i = pSkip; i < pPool.Length; i++)
        {
            if (pUsed == null || !pUsed.Contains(pPool[i])) return pPool[i];
        }
        return string.Empty;
    }

    /// <summary>由任期事实与朝表填一份判定入参；无朝归属的旧记录返回 false。</summary>
    private static bool TryTempleFacts(TitleScope pScope, ReignRecord pRecord, out TempleFacts pFacts)
    {
        pFacts = new TempleFacts();
        if (pRecord == null) return false;

        KingdomLedger pLedger = pScope == null ? null : pScope.ledger;
        int end = pRecord.reignEndYear > 0 ? pRecord.reignEndYear
            : pRecord.deathYear > 0 ? pRecord.deathYear : pRecord.year;
        int years = pRecord.Duration(end);
        int index = 0;
        int count = 1;
        bool hasDynasties = pScope != null && pScope.hasDynasties;
        DynastyEpoch epoch = pScope == null ? null : pScope.EpochOf(pRecord);
        // 有朝表但这条记录没有朝归属：不能当成「第一任」发祖号。
        if (pLedger != null && pLedger.records != null && hasDynasties && epoch == null)
            return false;
        if (epoch != null && pLedger.records != null)
        {
            count = epoch.end - epoch.start;
            for (int i = epoch.start; i < epoch.end; i++)
                if (ReferenceEquals(pLedger.records[i], pRecord)) { index = i - epoch.start; break; }
        }

        // 草头王看「这一朝活了多少年」，不看这一任活了多少年。
        int dynastyYear = end;
        if (epoch != null && pLedger.records != null && epoch.end > epoch.start)
        {
            ReignRecord last = pLedger.records[epoch.end - 1];
            if (last != null && last.year > dynastyYear) dynastyYear = last.year;
        }
        int dynastyYears = epoch != null ? epoch.Duration(dynastyYear) : years;

        bool statsKnown = pRecord.statsKnown;
        bool landKnown = pRecord.reignLand >= 0 && pRecord.endLand >= 0;
        float landRatio = landKnown && pRecord.reignLand > 0
            ? (pRecord.endLand - pRecord.reignLand) / (float)pRecord.reignLand
            : 0f;

        TitlingAxes.Facts score = ReignScore.TempleAxes(pRecord, end);

        pFacts.statsKnown = statsKnown;
        pFacts.posthumous = pRecord.posthumous;
        pFacts.posthumousNature = (PosthumousNature)pRecord.posthumousNature;
        pFacts.merit = TitlingAxes.Merit(score);
        pFacts.gong = TitlingAxes.MeritGong(score);
        pFacts.de = TitlingAxes.MeritDe(score);
        pFacts.years = years;
        pFacts.deathAge = pRecord.deathAge;
        pFacts.endKind = pRecord.endKind ?? string.Empty;
        pFacts.rank = index;
        // 创业（v1.36）：本朝首任且立朝——国之初代（1.34 前只认 DynastyFounded，故开国者拿不到祖号）、
        // 改朝开国、篡立开朝。无朝表的独立旧账本不推断，仍按旧口径。
        // D193 两条判据：① 首朝首任在账本第 0 条；② 该朝确由此人开。
        // ②只认「本任即位年＝首朝元年」：founderId 由账本在 previous==null 时自己回填（LineageLedger.RecordAccession），
        // 与首任恒等，不能当证据。正文按 MAX_RECORDS 裁掉开国记录后，①会落到中段之君，正是②要拦的情况。
        // 元年不可考（foundedYear <= 0，如中途装档）时维持旧口径——宁可漏发，不凭空认祖。
        bool firstOfFirstDynasty = hasDynasties && epoch != null && epoch.index == 1 && epoch.start == 0;
        bool openedByThisReign = epoch != null && epoch.foundedYear > 0 && epoch.foundedYear == pRecord.year;
        bool countryFirst = firstOfFirstDynasty && (epoch.foundedYear <= 0 || openedByThisReign);
        CountryRecord country;
        RestorationClaim claim = pLedger != null && LineageLedger.TryGetCountry(pLedger.kingdomId, out country)
            ? country.restoration : null;
        // 奉故统起兵不是再次创业；未决时先阻止早卒首领获太祖，成功后亦不另认太祖。
        // 失败则按独立新朝旧规判断；只约束所绑朝次，不借个人复辟标记封掉开拓/定乱。
        bool continuingClaim = claim != null && claim.claimedDynastyIndex == pRecord.dynastyIndex &&
            (claim.status == RestorationStatus.Claimed || claim.status == RestorationStatus.Confirmed);
        pFacts.isFounder = !continuingClaim && index == 0
            && (countryFirst || AccessionKinds.StartsDynasty(pRecord.accessionKind));
        pFacts.isUsurper = AccessionKinds.IsUsurpation(pRecord.accessionKind);
        pFacts.isRestored = pRecord.restored;
        if (index == 1 && epoch.foundedYear > 0 && pLedger.kingdomId > 0 && pRecord.reignId >= 0)
        {
            ReignRecord founder = pLedger.records[epoch.start];
            // 裁剪过的朝段或旧档推定朝段，须有实际开朝任期才能确认第二任。
            pFacts.prefersTaizong = founder != null && founder.year == epoch.foundedYear
                && ((hasDynasties && !epoch.inferred) || AccessionKinds.StartsDynasty(founder.accessionKind))
                && founder.toId > 0 && founder.toId == pRecord.fromId && founder.toId != pRecord.toId
                && ChronicleText.StableSeed(pLedger.kingdomId, pRecord.reignId, 0, "temple:taizong:v1") < TaizongDrawLimit;
        }
        pFacts.dynastyYears = dynastyYears;
        pFacts.hasSuccessor = index + 1 < count;
        pFacts.landKnown = landKnown;
        pFacts.landRatio = landRatio;
        pFacts.cityDelta = pRecord.endCities - pRecord.reignCities;
        pFacts.cityNeed = Math.Max(4, (int)Math.Ceiling(pRecord.reignCities * 0.25f));
        pFacts.popKnown = statsKnown && pRecord.reignPopulation > 0;
        pFacts.popRatio = pFacts.popKnown
            ? (pRecord.endPopulation - pRecord.reignPopulation) / Math.Max(50f, pRecord.reignPopulation)
            : 0f;
        pFacts.warCount = pRecord.warWon + pRecord.warLost + pRecord.warPeace;
        pFacts.deadOurs = pRecord.deadOurs;
        pFacts.deadTheirs = pRecord.deadTheirs;
        pFacts.rebDefWins = pScope == null ? 0 : pScope.RebellionWins(pRecord.reignId);
        pFacts.annexed = pScope == null ? 0 : pScope.Annexed(pRecord.year, end);
        return true;
    }

    /// <summary>本任以防守方身份赢下的内乱（rebellion / inspire）场数。</summary>
    internal static int DefenderRebellionWins(IReadOnlyList<WarRecord> pWars, long pReignId)
    {
        if (pWars == null || pReignId <= 0L) return 0;
        int count;
        Dictionary<long, int> wins = RebellionWinsByReign(pWars);
        return wins.TryGetValue(pReignId, out count) ? count : 0;
    }

    /// <summary>
    /// 本任之内灭掉的国家数：本国为该战事胜方，败方国档在此任期间终结。
    /// 只认国档已终结与年份落在任期内，按国 id 去重；不按国名或战役规模猜。
    /// </summary>
    internal static int AnnexedCount(IReadOnlyList<WarRecord> pWars, IReadOnlyList<CountryRecord> pCountries,
        long pKingdomId, int pFromYear, int pToYear)
    {
        if (pWars == null || pCountries == null || pKingdomId <= 0L || pToYear <= 0) return 0;
        return CountAnnexed(AnnexationsOf(pWars, pCountries, pKingdomId), pFromYear, pToYear);
    }

    private static bool IsRebellion(string pWarType)
    {
        return pWarType == "rebellion" || pWarType == "inspire";
    }

    private static PosthumousInput PosthumousFacts(TitleScope scope, ReignRecord record, int endYear)
    {
        PosthumousInput input = ReignScore.PosthumousFacts(record, endYear);
        if (scope?.ledger == null || record == null) return input;
        input.kingdomId = scope.ledger.kingdomId;

        DynastyEpoch epoch = scope.EpochOf(record);
        IReadOnlyList<ReignRecord> reigns = scope.ledger.records;
        bool first = epoch != null && epoch.start < epoch.end && ReferenceEquals(reigns[epoch.start], record);
        input.isFounder = first && !record.IsRebelLeader && record.accessionKind != AccessionKinds.Provisional
            && (AccessionKinds.StartsDynasty(record.accessionKind)
                || epoch.index == 1 && epoch.foundedYear == record.year);
        input.annexed = scope.Annexed(record.year, endYear);
        input.rebDefWins = scope.RebellionWins(record.reignId);
        scope.ExcludeLaterWarResults(record, input);

        if (LineageLedger.TryGetCountry(scope.ledger.kingdomId, out CountryRecord country)
            && country.restoration is RestorationClaim claim && claim.status == RestorationStatus.Confirmed
            && claim.claimedDynastyIndex == record.dynastyIndex
            && claim.confirmedYear >= record.year && claim.confirmedYear <= endYear)
            input.restored = true;

        foreach (CountryEvent item in LineageLedger.CountryEvents(scope.ledger.kingdomId))
        {
            if (item.dynastyIndex != record.dynastyIndex || item.year < record.year || item.year > endYear) continue;
            if (item.kind == CountryEventKind.ImperialClaimed) input.imperial = true;
            if (item.kind == CountryEventKind.ImperialLostMandate) input.lostMandate = true;
        }
        return input;
    }

    private static void AddTitleCount(Dictionary<string, int> counts, string title)
    {
        if (string.IsNullOrEmpty(title)) return;
        counts.TryGetValue(title, out int used);
        counts[title] = used + 1;
    }

    internal static IEnumerable<string> CountryPosthumousNames(KingdomLedger ledger, ReignRecord target)
    {
        if (ledger == null) yield break;
        foreach (ReignRecord record in CountryReigns())
        {
            if (record == null || record == target) continue;
            if (!string.IsNullOrEmpty(record.posthumous)) yield return record.posthumous;
            if (!string.IsNullOrEmpty(record.revisedPosthumous) && record.revisedPosthumous != record.posthumous)
                yield return record.revisedPosthumous;
            if (record.HasPosthumousDecree && !string.IsNullOrEmpty(record.decreedPosthumous)
                && record.decreedPosthumous != record.revisedPosthumous && record.decreedPosthumous != record.posthumous)
                yield return record.decreedPosthumous;
        }

        IEnumerable<ReignRecord> CountryReigns()
        {
            foreach (ReignRecord record in ledger.records) yield return record;
            var seen = new HashSet<(long, int)>();
            foreach (PolityView local in LineageLedger.PolitiesOf(ledger.kingdomId))
                foreach (PolityView stage in RestorationContinuity.RelatedStages(ledger.kingdomId, local.index))
                    if (stage.kingdomId != ledger.kingdomId && seen.Add((stage.kingdomId, stage.index)))
                        foreach (ReignRecord record in RestorationContinuity.Slice(stage).records) yield return record;
        }
    }

    internal static PosthumousInput FreezePosthumousEvidence(TitleScope scope, ReignRecord record, int endYear)
    {
        PosthumousInput input = PosthumousFacts(scope, record, endYear);
        if (record?.coupAttemptId >= 0L && LineageLedger.TryGetCoupAttempt(record.coupAttemptId, out CoupAttempt coup))
            input.provenRegicide = coup.won && coup.killPredecessor && coup.executionApplied
                && coup.instigatorId == record.toId && coup.targetActorId == record.fromId;
        var priorGong = new List<double>();
        DynastyEpoch epoch = scope?.EpochOf(record);
        if (epoch != null)
            for (int i = epoch.start; i < epoch.end; i++)
            {
                ReignRecord prior = scope.ledger.records[i];
                if (prior == null || ReferenceEquals(prior, record)) continue;
                if (prior.seq < record.seq && prior.deathYear > 0
                    && prior.deathYear < record.deathYear && prior.posthumousFinalized && prior.statsKnown)
                    priorGong.Add(PosthumousModelCore.Evaluate(PosthumousFacts(scope, prior, prior.EndYear(prior.deathYear))).Gong);
            }
        if (priorGong.Count >= 2)
        {
            priorGong.Sort();
            int middle = priorGong.Count / 2;
            input.dynastyPriorCount = priorGong.Count;
            input.dynastyMedianGong = (priorGong[middle] + priorGong[(priorGong.Count - 1) / 2]) / 2;
        }
        return input;
    }

    private static PosthumousInput AdjudicationEvidence(TitleScope scope, ReignRecord record, int endYear,
        bool restoreUsurpationEvidence = false)
    {
        PosthumousInput input = record.frozenCoupPosthumous?.Copy() ?? FreezePosthumousEvidence(scope, record, endYear);
        if (restoreUsurpationEvidence)
            input.activeUsurpation = input.isUsurper = true;
        else if (record.posthumousFromOwnLine)
            input.activeUsurpation = input.isUsurper = false;
        return input;
    }

    internal static PosthumousOutcome Posthumous(TitleScope scope, ReignRecord record, int endYear,
        PosthumousGlobalUsage globalUsage)
    {
        PosthumousInput input = AdjudicationEvidence(scope, record, endYear);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string name in CountryPosthumousNames(scope?.ledger, record)) AddTitleCount(counts, name);
        return PosthumousModelCore.Pick(input, null, counts, globalUsage);
    }

    internal static PosthumousRevisionInput RevisionSubject(TitleScope scope, ReignRecord record, int year, string issuer,
        bool restoreUsurpationEvidence = false)
    {
        PosthumousInput input = AdjudicationEvidence(scope, record, record.EndYear(record.deathYear), restoreUsurpationEvidence);
        PosthumousOutcome initial = PosthumousModelCore.Evaluate(input);
        initial.Word = record.posthumous;
        if (record.posthumousNature != 0)
            initial.Nature = (PosthumousNature)record.posthumousNature;
        else if (ReignScore.IsLegacyTempleRebuke(record.posthumous))
            initial.Nature = PosthumousNature.Rebuke;
        return new PosthumousRevisionInput
        {
            subject = input,
            initial = initial,
            dead = record.deathYear > 0 && record.deathYear <= year,
            priorUsurperRevision = record.revisedPosthumousKind == 3,
            year = year,
            issuer = issuer ?? string.Empty
        };
    }

    internal static string Posthumous(ReignRecord record, int endYear, HashSet<string> used, out string reason)
    {
        return Posthumous(record, endYear, used, (PosthumousGlobalUsage)null, out reason);
    }

    internal static string Posthumous(ReignRecord record, int endYear, HashSet<string> used,
        PosthumousGlobalUsage usage, out string reason, long kingdomId = -1)
    {
        PosthumousInput input = PosthumousFacts(null, record, endYear);
        input.kingdomId = kingdomId;
        PosthumousOutcome outcome = PosthumousModelCore.Pick(input, used, null, usage);
        reason = outcome.ReasonText;
        return outcome.Word;
    }

    internal static string Posthumous(ReignRecord record, int endYear, out string reason)
    {
        return Posthumous(record, endYear, null, out reason);
    }

    /// <summary>
    /// 新君即位只定年号，不发庙号。庙号一律身后定（祖以功、宗以德），
    /// 在位者不能先领「太祖」，日后得恶谥也收不回。身后谥号与庙号由
    /// 已确认死亡入口（LineageLedger.FreezeDeathRecord）一并冻结。
    /// </summary>
    internal static void Grant(KingdomLedger pLedger, ReignRecord pRecord, ReignRecord pPrevious, int pPreviousEndYear)
    {
        if (pLedger == null || pRecord == null) return;

        // 名号池按朝取：改朝后新朝太祖重新从「太祖」起，前朝已用不占新朝位子。
        TitleScope scope = Scope(pLedger);
        DynastyEpoch newEpoch = scope.EpochOf(pRecord);
        int newStart = newEpoch != null ? newEpoch.start : 0;
        int newEnd = newEpoch != null ? newEpoch.end : pLedger.records.Count;

        if (!pRecord.IsRebelLeader) SetEra(scope, pRecord, newStart, newEnd);

        // 本朝已故而空号者补庙号：旧档可能停在「朝祚不足十年」判空的那一刻，
        // 如今朝已延续，判据该重看。一次只扫本朝记录，O(本朝任数)。
        HashSet<string> usedTemples = UsedIn(scope, newStart, newEnd, TempleOf);
        for (int i = newStart; i < newEnd; i++)
        {
            ReignRecord item = pLedger.records[i];
            if (item == null || ReferenceEquals(item, pRecord)) continue;
            if (!string.IsNullOrEmpty(item.temple) || item.deathYear <= 0
                || item.frozenCoupPosthumous != null && !item.posthumousFinalized) continue;
            string filled = Temple(scope, item, usedTemples);
            if (string.IsNullOrEmpty(filled)) continue;
            item.temple = filled;
            if (!string.IsNullOrEmpty(item.EffectiveTemple)) usedTemples.Add(item.EffectiveTemple);
        }

        pRecord.events.Add(new ReignEvent(pRecord.year, ReignEvent.ACCESSION,
            AccessionText(pRecord)));
    }

    private static void SetEra(TitleScope scope, ReignRecord record, int start, int end)
    {
        int seed = (int)(record.toId & 0xFFFF) * 31 + record.seq * 17 + record.dynastyGeneration * 7;
        record.era = NextEra(seed, UsedIn(scope, start, end, EraOf));
    }

    internal static void GrantRestorationEra(KingdomLedger ledger, ReignRecord record, int year)
    {
        if (!record.IsRebelLeader || !string.IsNullOrEmpty(record.era)) return;
        TitleScope scope = Scope(ledger);
        DynastyEpoch epoch = scope.EpochOf(record);
        SetEra(scope, record, epoch?.start ?? 0, epoch?.end ?? ledger.records.Count);
        record.eraStartYear = year;
        record.events.Add(new ReignEvent(year, ReignEvent.LAW, "复国接统，改元" + record.era + "。"));
    }

    internal static void CompleteAccessionName(ReignRecord record)
    {
        if (record == null || record.events == null) return;
        for (int i = 0; i < record.events.Count; i++)
            if (record.events[i] != null && record.events[i].kind == ReignEvent.ACCESSION)
            { record.events[i].text = AccessionText(record); return; }
    }

    /// <summary>
    /// 即位一行的来路。旧档事件文本不改；这里只给新写的记录用。
    /// 顺序：幼主 → 复辟 → 改朝 → 开国 → 旁支入继 → 普通即位。
    /// </summary>
    private static string AccessionText(ReignRecord pRecord)
    {
        if (!string.IsNullOrEmpty(pRecord.restorationRole))
            return pRecord.restorationRole == "首领" ? "举兵为首领。" : pRecord.restorationRole == "摄政" ? "摄理义军。" : "继领义军。";
        string era = string.IsNullOrEmpty(pRecord.era) ? string.Empty : "，改元" + pRecord.era;

        if (AccessionKinds.IsActiveCoup(pRecord.accessionKind))
        {
            LineageLedger.TryGetCoupAttempt(pRecord.coupAttemptId, out CoupAttempt attempt);
            return ChronicleText.ActiveCoupAccession(attempt?.instigatorName ?? pRecord.toName,
                attempt?.instigatorIdentity, attempt?.targetTitle,
                pRecord.accessionKind == AccessionKinds.CoupFoundedDynasty, pRecord.realm, pRecord.era);
        }
        if (pRecord.regentId > 0L) return "幼主即位" + era + "，设辅政。";
        if (pRecord.restored) return "复辟" + era + "。";
        if (pRecord.accessionKind == AccessionKinds.DynastyFounded)
        {
            string realm = string.IsNullOrEmpty(pRecord.realm) ? string.Empty : "，国号" + ChronicleText.Quoted(pRecord.realm);
            return "改朝" + realm + era + "。";
        }
        if (pRecord.fromId < 0L) return "开国" + era + "。";
        if (pRecord.degree == (int)KinDegree.Collateral) return "入继大统" + era + "。";
        return "即位" + era + "。";
    }

    // 战事立场：攻方 / 守方 / 盟友或第三方 / 未知。
    // 旧事件没有这个字段，读出来一律按 Unknown 处理；新事件在写入时定死文案。
    internal const int STANCE_ATTACKER = 0;
    internal const int STANCE_DEFENDER = 1;
    internal const int STANCE_ALLY = 2;
    internal const int STANCE_UNKNOWN = 3;

    /// <summary>
    /// 这一任是否以死亡收场。死亡路径会同时写 endKind=Death 与 deathYear 两处，
    /// 但旧档与部分收尾路径只落其中一处；两处有其一即按「崩」写，不冒称去位。
    /// </summary>
    internal static bool DiedInOffice(ReignRecord pRecord)
    {
        if (pRecord == null) return false;
        return pRecord.endKind == ReignEndKind.Death || pRecord.deathYear > 0;
    }

    /// <summary>在位期间的一次战事收场；不知道攻守时只写「与某战」，不冒充攻方。</summary>
    internal static void AddWarEvent(ReignRecord pRecord, int pYear, int pOutcome, string pOpponent,
                                     int pOurs, int pTheirs)
    {
        AddWarEvent(pRecord, pYear, pOutcome, pOpponent, pOurs, pTheirs, STANCE_UNKNOWN);
    }

    /// <summary>
    /// 按立场写战事句。守方获胜不能写「伐 X」——那是事实错误，不只是文风问题。
    /// </summary>
    internal static void AddWarEvent(ReignRecord pRecord, int pYear, int pOutcome, string pOpponent,
                                     int pOurs, int pTheirs, int pStance)
    {
        if (pRecord == null) return;

        string name = string.IsNullOrEmpty(pOpponent) ? "邻国" : pOpponent;

        // 结算落在本任结束年之后（身后结案）：王已崩或已去位，句面不能再写「王伐 X」——
        // 那是把死人的名义安在战果上。起句先交代时点，主语退成「我师」，机器区分另挂
        // ReignTag.AfterDeath，渲染层与统计都不必解析中文。
        bool afterEnd = pRecord.reignEndYear > 0 && pYear > pRecord.reignEndYear;
        string prefix = afterEnd
            ? (pRecord.IsRebelLeader ? pRecord.restorationRole + (DiedInOffice(pRecord) ? "卒后，" : "卸领后，")
                : DiedInOffice(pRecord) ? "王崩后，" : "王去位后，")
            : string.Empty;
        string text;
        if (pOutcome == LineageLedger.WAR_PEACE)
        {
            text = prefix + "与" + name + "罢兵。";
        }
        else
        {
            bool won = pOutcome == LineageLedger.WAR_WON;
            switch (pStance)
            {
                case STANCE_ATTACKER:
                    text = prefix + (afterEnd ? "我师伐" : "王伐") + name + (won ? "，克之。" : "，败绩。");
                    break;
                case STANCE_DEFENDER:
                    text = prefix + name + "来伐，" + (afterEnd ? "我师御之" : "王御之")
                        + (won ? "，克。" : "，我师败绩。");
                    break;
                case STANCE_ALLY:
                default:
                    text = prefix + (afterEnd ? "与" : "王与") + name + "战，" + (won ? "克之。" : "败绩。");
                    break;
            }
        }

        if (pOurs > 0 || pTheirs > 0) text += "我折 " + pOurs + "，彼折 " + pTheirs + "。";

        pRecord.events.Add(new ReignEvent(pYear, ReignEvent.WAR, text,
            afterEnd ? ReignTag.AfterDeath : ReignTag.None));
    }

    /// <summary>
    /// 王号全称：国号 + 谥号 + 王（楚武王、秦昭襄王）。没有谥号时返回空串，界面据此整列隐藏。
    /// 本作里各国君主是诸侯王而非皇帝（游戏机制上都是 king），所以收尾用「王」，
    /// 谥为双谥时整读如「秦昭襄王」，为单谥时如「楚武王」。改元不做，一任一号。
    /// 庙号是另一件事（太祖、太宗），不进王号，单独成列。
    /// </summary>
    internal static string Regnal(ReignRecord pRecord)
    {
        if (pRecord == null || pRecord.IsRebelLeader && string.IsNullOrEmpty(pRecord.revisedPosthumous))
            return string.Empty;
        return Regnal(pRecord, pRecord.EffectivePosthumous);
    }

    internal static string RegnalFromInitial(ReignRecord record)
    {
        return Regnal(record, record?.posthumous);
    }

    private static string Regnal(ReignRecord pRecord, string word)
    {
        if (pRecord == null || (pRecord.IsRebelLeader && string.IsNullOrEmpty(word))) return string.Empty;
        string realm = (pRecord.realm ?? string.Empty).Trim();
        string posthumous = (word ?? string.Empty).Trim();
        if (posthumous.Length == 0) return string.Empty;
        char last = posthumous[posthumous.Length - 1];
        // 帝号随国（5.8.8）：在位时该国已称帝，王号收尾写「帝」，否则仍写「王」。
        string suffix = pRecord.imperial ? "帝" : "王";
        string title = last == '王' || last == '帝' || last == '君' || last == '后' ? posthumous : posthumous + suffix;
        return realm.Length == 0 ? title : realm + title;
    }
}
