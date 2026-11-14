using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>
/// 名号系统：年号（即位即定）、庙号（随世系定）、谥号（下一任即位时按在位事实定）。
///
/// 三条原则：
///   1. 只由「已发生的事实」推，不猜。数据缺失给「平」，不给恶谥。
///   2. 判据文字与谥号一起落盘——日后有人问「凭什么是武」，答案在同一行存档里。
///   3. 纯函数、不碰游戏类型，于是推演工程能逐条断言，不需要开游戏。
///
/// 年号、庙号、谥号三样都**一国内不重名**：年号按字池定序取空位，庙号按世系偏好序取空位，
/// 谥号先取有典双谥、再取派生双谥、最后才单字。一个王朝几十位君主也撞不上号。
/// </summary>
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
    // 祖号只给开国与复国，宗号给继体之君。史书上「祖」有功者方称（太祖、高祖、世祖、成祖），
    // 所以这里不是随便轮：开国取太祖一系，复国取中宗/世祖一系，第二世固定太宗。
    private static readonly string[] FounderTemples =
    { "太祖", "高祖", "烈祖", "显祖", "圣祖", "成祖" };

    private static readonly string[] RestoredTemples =
    { "中宗", "世祖", "中祖", "烈祖", "显祖" };

    private static readonly string[] SecondTemples =
    { "太宗", "高宗", "世宗" };

    /// <summary>亡国/出奔语义极强的庙号；不放进通用偏好序，避免长朝按位次发给普通君主。</summary>
    private static readonly string[] EndTemples =
    { "哀宗", "怀宗", "思宗", "熹宗", "僖宗", "懿宗" };

    /// <summary>
    /// 直系继统偏好的宗号。史书上一朝之内庙号不重复（唐有高祖、太宗、高宗、中宗、睿宗、玄宗……），
    /// 所以按偏好序取第一个没被本王朝用过的。旧池四十八位，按「一朝六十位」算太紧，本轮补到六十二位。
    /// </summary>
    private static readonly string[] DirectTemples =
    {
        "高宗", "显宗", "肃宗", "敬宗", "宪宗", "宣宗", "穆宗", "神宗", "光宗", "宁宗",
        "理宗", "度宗", "端宗", "恭宗", "顺宗", "德宗", "文宗", "武宗", "睿宗", "玄宗",
        "代宗", "成宗", "定宗", "康宗", "庄宗", "明宗", "昭宗", "哀宗", "熙宗", "毅宗",
        "怀宗", "简宗", "思宗", "义宗", "兴宗", "崇宗", "景宗", "襄宗", "裕宗", "哲宗",
        "徽宗", "钦宗", "世宗", "中宗", "太宗", "仁宗", "孝宗", "英宗",
        // 本轮补池：十四位历代实有的宗号，一宗一朝，不作拟名——
        // 唐懿宗/僖宗、宋真宗、金章宗、辽圣宗/道宗、明熹宗、
        // 西夏桓宗/惠宗/献宗、南明安宗/绍宗、汉赵烈宗、南唐元宗。
        "真宗", "懿宗", "僖宗", "章宗", "圣宗", "道宗", "熹宗", "桓宗", "惠宗",
        "安宗", "绍宗", "献宗", "烈宗", "元宗"
    };

    /// <summary>旁支入继偏好「世宗、仁宗、孝宗」这一路——史书上入继大统者多称世宗、孝宗、仁宗。</summary>
    private static readonly string[] CollateralTemples =
    {
        "世宗", "仁宗", "孝宗", "英宗", "中宗", "宪宗", "宣宗", "穆宗", "神宗", "哲宗",
        "徽宗", "钦宗", "光宗", "宁宗", "理宗", "度宗", "端宗", "恭宗", "显宗", "顺宗",
        "德宗", "文宗", "武宗", "睿宗", "玄宗", "肃宗", "代宗", "成宗", "定宗", "康宗",
        "庄宗", "明宗", "昭宗", "哀宗", "熙宗", "毅宗", "怀宗", "简宗", "敬宗", "思宗",
        "义宗", "兴宗", "崇宗", "景宗", "襄宗", "裕宗", "太宗", "高宗",
        // 与直系同补十四位实有宗号，两池仍同一字集、只差偏好次序。
        "真宗", "懿宗", "僖宗", "章宗", "圣宗", "道宗", "熹宗", "桓宗", "惠宗",
        "安宗", "绍宗", "献宗", "烈宗", "元宗"
    };

    // ── 晚期宗号池 ──────────────────────────────────────────────────────
    // 只借宗号，不借祖号：第 63 位直系不能因为池尽就变成「高祖」。
    // 排除开国/复国/第二世/亡国语义号；池尽宁可无庙号，也不重号。
    private static readonly string[] LaterTemples = BuildLaterTemples();

    private static string[] BuildLaterTemples()
    {
        List<string> all = new List<string>();
        AddLater(all, DirectTemples);
        AddLater(all, CollateralTemples);
        return all.ToArray();
    }

    private static void AddLater(List<string> pAll, string[] pPool)
    {
        for (int i = 0; i < pPool.Length; i++)
        {
            string name = pPool[i];
            if (pAll.Contains(name)) continue;
            if (Contains(FounderTemples, name) || Contains(RestoredTemples, name)
                || Contains(SecondTemples, name) || Contains(EndTemples, name)) continue;
            pAll.Add(name);
        }
    }

    private static bool Contains(string[] pPool, string pName)
    {
        for (int i = 0; i < pPool.Length; i++) if (pPool[i] == pName) return true;
        return false;
    }

    /// <summary>一朝不重号的宗号总数（不含祖号与亡国号）。用例与文档据此核对容量。</summary>
    internal static int TempleCapacity
    {
        get { return LaterTemples.Length; }
    }

    /// <summary>某一朝区间 [pStart, pEnd) 内已用过的年号。</summary>
    internal static HashSet<string> UsedEras(KingdomLedger pLedger, int pStart, int pEnd)
    {
        HashSet<string> used = new HashSet<string>();
        if (pLedger == null || pLedger.records == null) return used;

        int start = pStart < 0 ? 0 : pStart;
        int end = pEnd > pLedger.records.Count ? pLedger.records.Count : pEnd;
        bool hasDynastyFacts = LineageLedger.PolitiesOf(pLedger.kingdomId).Count > 0;
        for (int i = start; i < end; i++)
        {
            ReignRecord item = pLedger.records[i];
            if (hasDynastyFacts &&
                (item == null || item.dynastyIndex <= 0 ||
                 (start < pLedger.records.Count && pLedger.records[start] != null && item.dynastyIndex != pLedger.records[start].dynastyIndex))) continue;
            string era = pLedger.records[i] == null ? null : pLedger.records[i].era;
            if (!string.IsNullOrEmpty(era)) used.Add(era);
        }
        return used;
    }

    /// <summary>某一朝区间 [pStart, pEnd) 内已用过的庙号。</summary>
    internal static HashSet<string> UsedTemples(KingdomLedger pLedger, int pStart, int pEnd)
    {
        HashSet<string> used = new HashSet<string>();
        if (pLedger == null || pLedger.records == null) return used;

        int start = pStart < 0 ? 0 : pStart;
        int end = pEnd > pLedger.records.Count ? pLedger.records.Count : pEnd;
        bool hasDynastyFacts = LineageLedger.PolitiesOf(pLedger.kingdomId).Count > 0;
        for (int i = start; i < end; i++)
        {
            ReignRecord item = pLedger.records[i];
            if (hasDynastyFacts &&
                (item == null || item.dynastyIndex <= 0 ||
                 (start < pLedger.records.Count && pLedger.records[start] != null && item.dynastyIndex != pLedger.records[start].dynastyIndex))) continue;
            string temple = pLedger.records[i] == null ? null : pLedger.records[i].temple;
            if (!string.IsNullOrEmpty(temple)) used.Add(temple);
        }
        return used;
    }

    /// <summary>某一朝区间 [pStart, pEnd) 内已用过的谥号。传给 ReignScore 是为了不再给出同一个号。</summary>
    internal static HashSet<string> UsedPosthumous(KingdomLedger pLedger, int pStart, int pEnd)
    {
        HashSet<string> used = new HashSet<string>();
        if (pLedger == null || pLedger.records == null) return used;

        int start = pStart < 0 ? 0 : pStart;
        int end = pEnd > pLedger.records.Count ? pLedger.records.Count : pEnd;
        bool hasDynastyFacts = LineageLedger.PolitiesOf(pLedger.kingdomId).Count > 0;
        for (int i = start; i < end; i++)
        {
            ReignRecord item = pLedger.records[i];
            if (hasDynastyFacts &&
                (item == null || item.dynastyIndex <= 0 ||
                 (start < pLedger.records.Count && pLedger.records[start] != null && item.dynastyIndex != pLedger.records[start].dynastyIndex))) continue;
            string word = pLedger.records[i] == null ? null : pLedger.records[i].posthumous;
            if (!string.IsNullOrEmpty(word)) used.Add(word);
        }
        return used;
    }

    /// <summary>取某条记录所在朝已用过的庙号；找不到朝时退回全表。</summary>
    internal static HashSet<string> UsedTemples(KingdomLedger pLedger, ReignRecord pRecord)
    {
        DynastyEpoch epoch = DynastyEpochs.EpochOf(pLedger, pRecord);
        if (epoch != null) return UsedTemples(pLedger, epoch.start, epoch.end);
        return UsedTemples(pLedger, 0, pLedger == null || pLedger.records == null ? 0 : pLedger.records.Count);
    }

    /// <summary>取某条记录所在朝已用过的谥号；找不到朝时退回全表。</summary>
    internal static HashSet<string> UsedPosthumous(KingdomLedger pLedger, ReignRecord pRecord)
    {
        DynastyEpoch epoch = DynastyEpochs.EpochOf(pLedger, pRecord);
        if (epoch != null) return UsedPosthumous(pLedger, epoch.start, epoch.end);
        return UsedPosthumous(pLedger, 0, pLedger == null || pLedger.records == null ? 0 : pLedger.records.Count);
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
    /// 庙号。按「第几任」而不是「第几世」发：
    ///   开国第一任 → 太祖一系；第二任成年且在位≥5年 → 太宗一系；
    ///   复国 → 中宗/世祖一系；其余稳定朝 → 宗号。
    /// 草头王（≤2任且≤5年）、殇/伤/冲、恶谥、亡国之君不立庙号。
    /// 祖号只给开国/复国；晚期池尽只借宗号，不借祖号。
    /// </summary>
    internal static string Temple(KingdomLedger pLedger, ReignRecord pRecord, HashSet<string> pUsed)
    {
        if (pRecord == null) return string.Empty;

        int end = pRecord.reignEndYear > 0 ? pRecord.reignEndYear
            : pRecord.deathYear > 0 ? pRecord.deathYear : pRecord.year;
        int years = pRecord.Duration(end);
        int count = 1;
        int index = 0;
        DynastyEpoch epoch = pLedger == null ? null : DynastyEpochs.EpochOf(pLedger, pRecord);
        // 有朝表但这条记录没有朝归属：不能当成「第一任」发祖号。
        if (pLedger != null && pLedger.records != null
            && LineageLedger.PolitiesOf(pLedger.kingdomId).Count > 0 && epoch == null)
            return string.Empty;
        if (epoch != null && pLedger.records != null)
        {
            count = epoch.end - epoch.start;
            for (int i = epoch.start; i < epoch.end; i++)
                if (ReferenceEquals(pLedger.records[i], pRecord)) { index = i - epoch.start; break; }
        }

        // 草头王看「这一朝活了多少年」，不看这一任活了多少年：
        // 开国五年而子孙延续的朝仍可立太祖；一任十七年而朝祚十七年的也可立。
        // 用朝内最后一任的年份算朝祚，后补的庙号才能看见「这个朝后来活下来了」。
        int dynastyYear = end;
        if (epoch != null && pLedger.records != null && epoch.end > epoch.start)
        {
            ReignRecord last = pLedger.records[epoch.end - 1];
            if (last != null && last.year > dynastyYear) dynastyYear = last.year;
        }
        int dynastyYears = epoch != null ? epoch.Duration(dynastyYear) : years;
        bool hasSuccessor = index >= 0 && index + 1 < count && dynastyYears >= 10;
        bool ephemeral = !hasSuccessor && dynastyYears < 10;
        if (ephemeral) return string.Empty;
        if (ReignScore.IsBadForTemple(pRecord.posthumous)) return string.Empty;
        if (pRecord.endKind == "CountryEnded" || pRecord.endKind == "DynastyFall") return string.Empty;

        bool adult = pRecord.deathAge <= 0 || pRecord.deathAge >= 20;
        bool served = years >= 5;
        string[] pool;
        if (pRecord.restored) pool = RestoredTemples;
        else if (index == 0) pool = FounderTemples;
        else if (index == 1 && adult && served) pool = SecondTemples;
        else if (adult && served) pool = LaterTemples;
        else return string.Empty;

        return FirstFree(pUsed, pool);
    }

    /// <summary>无账本上下文的纯逻辑入口：只按单任/单朝退化，供旧用例与模板调用。</summary>
    internal static string Temple(ReignRecord pRecord, HashSet<string> pUsed)
    {
        return Temple(null, pRecord, pUsed);
    }

    internal static string Temple(ReignRecord pRecord)
    {
        return Temple(null, pRecord, null);
    }

    /// <summary>按偏好序取第一个没被用过的；池尽返回空，不借祖号、不重号。</summary>
    private static string FirstFree(HashSet<string> pUsed, string[] pPool)
    {
        if (pPool == null || pPool.Length == 0) return string.Empty;
        for (int i = 0; i < pPool.Length; i++)
        {
            if (pUsed == null || !pUsed.Contains(pPool[i])) return pPool[i];
        }
        return string.Empty;
    }

    /// <summary>
    /// 谥号 + 判据。真正的判定在 ReignScore：先算八项事功与功德分，再按档位匹配谥字库。
    /// 这里只负责「什么时候不能给谥」——数据失载就给平，不拿缺失当恶政。
    /// pUsed 传本王朝已用过的谥号，避免重号。
    /// </summary>
    internal static string Posthumous(ReignRecord pRecord, int pEndYear, HashSet<string> pUsed, out string pReason)
    {
        return Posthumous(pRecord, pEndYear, pUsed, null, out pReason);
    }

    /// <summary>
    /// pUsage 传全图已定谥的字频（末字计数），用于 R7 跨朝去重：贴合度并列时取全世界用得最少的那个字。
    /// 账本逐段定谥时传现扫计数；读档重算（审计）传 null，保持结果与次序无关。
    /// </summary>
    internal static string Posthumous(ReignRecord pRecord, int pEndYear, HashSet<string> pUsed,
        Dictionary<string, int> pUsage, out string pReason)
    {
        pReason = string.Empty;
        if (pRecord == null) return "平";

        if (!pRecord.statsKnown)
        {
            int unknownYears = pRecord.Duration(pEndYear);
            int age = pRecord.deathAge;
            int accessionAge = age > 0 && unknownYears > 0 ? age - unknownYears + 1 : -1;
            string ageWord = string.Empty;
            if (age > 0 && age < 18) ageWord = "殇";
            else if (age > 0 && age < 20) ageWord = "伤";
            else if (accessionAge > 0 && accessionAge <= 12) ageWord = "冲";
            if (ageWord.Length > 0 && pUsed != null && pUsed.Contains(ageWord)) ageWord = string.Empty;
            if (ageWord.Length > 0)
            {
                pReason = "享年" + age + "，疆域战事失载，依年龄称" + ageWord + "。";
                return ageWord;
            }
            pReason = "在位" + unknownYears + "年，疆域战事失载，依例称平";
            return "平";
        }

        ReignVerdict verdict = ReignScore.Evaluate(pRecord, pEndYear);
        string phrase;
        string source;
        string word = ReignScore.Pick(verdict, pUsed, pUsage, out phrase, out source);
        pReason = ReignScore.Explain(verdict, phrase, source);
        return word;
    }

    internal static string Posthumous(ReignRecord pRecord, int pEndYear, out string pReason)
    {
        return Posthumous(pRecord, pEndYear, null, out pReason);
    }

    /// <summary>
    /// 新君即位时补齐年号与庙号。身后谥号由已确认死亡入口单独冻结。
    /// </summary>
    internal static void Grant(KingdomLedger pLedger, ReignRecord pRecord, ReignRecord pPrevious, int pPreviousEndYear)
    {
        if (pLedger == null || pRecord == null) return;

        // 名号池按朝取：改朝后新朝太祖重新从「太祖」起，前朝已用不占新朝位子。
        List<DynastyEpoch> epochs = DynastyEpochs.Build(pLedger);
        DynastyEpoch newEpoch = DynastyEpochs.EpochOf(pLedger, pRecord);
        int newStart = newEpoch != null ? newEpoch.start : 0;
        int newEnd = newEpoch != null ? newEpoch.end : pLedger.records.Count;

        int previousStart = newStart;
        int previousEnd = newEnd;
        if (pPrevious != null)
        {
            DynastyEpoch previousEpoch = DynastyEpochs.EpochOf(pLedger, pPrevious);
            if (previousEpoch != null)
            {
                previousStart = previousEpoch.start;
                previousEnd = previousEpoch.end;
            }
        }
        bool sameEpoch = previousStart == newStart && previousEnd == newEnd;

        HashSet<string> usedEras = UsedEras(pLedger, newStart, newEnd);
        int seed = (int)(pRecord.toId & 0xFFFF) * 31 + pRecord.seq * 17 + pRecord.dynastyGeneration * 7;
        pRecord.era = NextEra(seed, usedEras);

        // 先给上一任补庙号（旧存档只有年号），再给新君定——新君取位子时才知道哪些号已经用过。
        // 跨朝时上一任用前朝池，新君用本朝池：新朝太祖可以是自己的太祖。
        HashSet<string> usedTemples = UsedTemples(pLedger, newStart, newEnd);
        if (pPrevious != null && string.IsNullOrEmpty(pPrevious.temple))
        {
            pPrevious.temple = Temple(pLedger, pPrevious, UsedTemples(pLedger, previousStart, previousEnd));
            if (sameEpoch && !string.IsNullOrEmpty(pPrevious.temple)) usedTemples.Add(pPrevious.temple);
        }
        pRecord.temple = Temple(pLedger, pRecord, usedTemples);
        if (!string.IsNullOrEmpty(pRecord.temple)) usedTemples.Add(pRecord.temple);

        // 新君即位是「这个朝活下来了」的证据：把本朝此前因草头王判空、
        // 但如今已够朝祚的庙号补上。一次只扫本朝记录，O(本朝任数)。
        for (int i = newStart; i < newEnd; i++)
        {
            ReignRecord item = pLedger.records[i];
            if (item == null || ReferenceEquals(item, pRecord) || !string.IsNullOrEmpty(item.temple)) continue;
            string filled = Temple(pLedger, item, usedTemples);
            if (string.IsNullOrEmpty(filled)) continue;
            item.temple = filled;
            usedTemples.Add(filled);
        }

        pRecord.events.Add(new ReignEvent(pRecord.year, ReignEvent.ACCESSION,
            AccessionText(pRecord)));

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
    /// 顺序：幼主 → 复国 → 改朝 → 开国 → 旁支入继 → 普通即位。
    /// </summary>
    private static string AccessionText(ReignRecord pRecord)
    {
        string era = string.IsNullOrEmpty(pRecord.era) ? string.Empty : "，改元" + pRecord.era;

        if (pRecord.regentId > 0L) return "幼主即位" + era + "，设辅政。";
        if (pRecord.restored) return "复国" + era + "。";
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
        string text;
        if (pOutcome == LineageLedger.WAR_PEACE)
        {
            text = "与" + name + "罢兵。";
        }
        else
        {
            bool won = pOutcome == LineageLedger.WAR_WON;
            switch (pStance)
            {
                case STANCE_ATTACKER:
                    text = "王伐" + name + (won ? "，克之。" : "，败绩。");
                    break;
                case STANCE_DEFENDER:
                    text = name + "来伐，王御之" + (won ? "，克。" : "，王师败绩。");
                    break;
                case STANCE_ALLY:
                    text = "王与" + name + "战，" + (won ? "克之。" : "败绩。");
                    break;
                default:
                    text = "与" + name + "战，" + (won ? "克之。" : "败绩。");
                    break;
            }
        }

        if (pOurs > 0 || pTheirs > 0) text += "我折 " + pOurs + "，彼折 " + pTheirs + "。";

        pRecord.events.Add(new ReignEvent(pYear, ReignEvent.WAR, text));
    }

    /// <summary>
    /// 王号全称：国号 + 谥号 + 王（楚武王、秦昭襄王）。没有谥号时返回空串，界面据此整列隐藏。
    /// 本作里各国君主是诸侯王而非皇帝（游戏机制上都是 king），所以收尾用「王」，
    /// 谥为双谥时整读如「秦昭襄王」，为单谥时如「楚武王」。改元不做，一任一号。
    /// 庙号是另一件事（太祖、太宗），不进王号，单独成列。
    /// </summary>
    internal static string Regnal(ReignRecord pRecord)
    {
        if (pRecord == null) return string.Empty;
        string realm = (pRecord.realm ?? string.Empty).Trim();
        string posthumous = (pRecord.posthumous ?? string.Empty).Trim();
        if (posthumous.Length == 0) return string.Empty;
        char last = posthumous[posthumous.Length - 1];
        string title = last == '王' || last == '帝' || last == '君' || last == '后' ? posthumous : posthumous + "王";
        return realm.Length == 0 ? title : realm + title;
    }
}