using System;
using System.Collections.Generic;

namespace Chinese_Name.debug;

/// <summary>
/// 名号系统：年号（即位即定）、庙号（随世系定）、谥号（下一任即位时按在位事实定）。
///
/// 三条原则：
///   1. 只由「已发生的事实」推，不猜。数据缺失给「平」，不给恶谥。
///   2. 判据文字与谥号一起落盘——日后有人问「凭什么是武」，答案在同一行存档里。
///   3. 纯函数、不碰游戏类型，于是推演工程能逐条断言，不需要开游戏。
///
/// 年号取两字，同一王国不重名；庙号按世系与继位方式定；谥号按疆域、战事、人口、在位长短分类取字。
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

    /// <summary>旁支入继的庙号。用关系词判，不另存字段。</summary>
    private static readonly string[] CollateralTemples =
    {
        "世宗", "仁宗", "孝宗", "宪宗", "宣宗", "英宗", "穆宗", "神宗",
        "熙宗", "光宗", "宁宗", "理宗", "度宗", "端宗", "恭宗"
    };

    /// <summary>上一个年号用过的集合。跨王朝也算重复——同一国的年号重复会读成同一位王。</summary>
    internal static HashSet<string> UsedEras(KingdomLedger pLedger)
    {
        HashSet<string> used = new HashSet<string>();
        if (pLedger == null || pLedger.records == null) return used;
        for (int i = 0; i < pLedger.records.Count; i++)
        {
            string era = pLedger.records[i] == null ? null : pLedger.records[i].era;
            if (!string.IsNullOrEmpty(era)) used.Add(era);
        }
        return used;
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
    /// 庙号。开国/改朝第一任为太祖，第二世为太宗，复辟为中宗，
    /// 旁支入继为世宗一系，其余按世代轮转。判据全在账本已有字段里，不新增状态。
    /// </summary>
    internal static string Temple(ReignRecord pRecord)
    {
        if (pRecord == null) return string.Empty;
        if (pRecord.restored) return "中宗";
        if (pRecord.dynastyGeneration <= 1) return "太祖";
        if (pRecord.dynastyGeneration == 2) return "太宗";
        if (IsCollateral(pRecord.relation))
        {
            int index = (pRecord.dynastyGeneration - 3) % CollateralTemples.Length;
            if (index < 0) index += CollateralTemples.Length;
            return CollateralTemples[index];
        }

        // 直系：第三世起用世宗、高宗轮转
        return pRecord.dynastyGeneration % 2 == 1 ? "世宗" : "高宗";
    }

    private static bool IsCollateral(string pRelation)
    {
        if (string.IsNullOrEmpty(pRelation)) return false;
        return pRelation.IndexOf('侄') >= 0
            || pRelation.IndexOf('甥') >= 0
            || pRelation.IndexOf('族') >= 0
            || pRelation.IndexOf('从') >= 0
            || pRelation.IndexOf('堂') >= 0
            || pRelation.IndexOf('表') >= 0;
    }

    /// <summary>
    /// 谥号 + 判据。真正的判定在 ReignScore：先算八项事功与功德分，再按档位匹配谥字库。
    /// 这里只负责「什么时候不能给谥」——数据失载就给平，不拿缺失当恶政。
    /// </summary>
    internal static string Posthumous(ReignRecord pRecord, int pEndYear, out string pReason)
    {
        pReason = string.Empty;
        if (pRecord == null) return "平";

        if (!pRecord.statsKnown)
        {
            int unknownYears = pEndYear - pRecord.year;
            if (unknownYears < 0) unknownYears = 0;
            pReason = "在位" + unknownYears + "年，疆域战事失载，依例称平";
            return "平";
        }

        ReignVerdict verdict = ReignScore.Evaluate(pRecord, pEndYear);
        string phrase;
        string source;
        string word = ReignScore.Pick(verdict, out phrase, out source);
        pReason = ReignScore.Explain(verdict, phrase, source);
        return word;
    }

    /// <summary>
    /// 新君即位时补齐年号与庙号，并给上一位定谥。
    /// 定谥只能在这一刻做：上一任的卸任快照刚拍完，Actor 还没销毁，日后再算也拿不到当时的数字。
    /// </summary>
    internal static void Grant(KingdomLedger pLedger, ReignRecord pRecord, ReignRecord pPrevious, int pPreviousEndYear)
    {
        if (pLedger == null || pRecord == null) return;

        HashSet<string> used = UsedEras(pLedger);
        int seed = (int)(pRecord.toId & 0xFFFF) * 31 + pRecord.seq * 17 + pRecord.dynastyGeneration * 7;
        pRecord.era = NextEra(seed, used);
        pRecord.temple = Temple(pRecord);

        pRecord.events.Add(new ReignEvent(pRecord.year, ReignEvent.ACCESSION,
            "即位，改元" + pRecord.era + "。"));

        if (pPrevious != null)
        {
            // 旧存档（v4 及以前）只有年号没庙号，卸任时补一个，读出来的本纪才整齐
            if (string.IsNullOrEmpty(pPrevious.temple)) pPrevious.temple = Temple(pPrevious);

            string reason;
            pPrevious.posthumous = Posthumous(pPrevious, pPreviousEndYear, out reason);
            pPrevious.posthumousReason = reason;

            if (pPrevious.endCities != pPrevious.reignCities || pPrevious.endPopulation != pPrevious.reignPopulation)
            {
                pPrevious.events.Add(new ReignEvent(pPreviousEndYear, ReignEvent.TERRITORY,
                    "城" + pPrevious.reignCities + "→" + pPrevious.endCities
                    + "，民" + pPrevious.reignPopulation + "→" + pPrevious.endPopulation + "。"));
            }
        }
    }

    /// <summary>在位期间的一次战事收场。</summary>
    internal static void AddWarEvent(ReignRecord pRecord, int pYear, int pOutcome, string pOpponent,
                                     int pOurs, int pTheirs)
    {
        if (pRecord == null) return;

        string name = string.IsNullOrEmpty(pOpponent) ? "邻国" : pOpponent;
        string text;
        if (pOutcome == LineageLedger.WAR_WON) text = "伐" + name + "，克之。";
        else if (pOutcome == LineageLedger.WAR_LOST) text = "与" + name + "战，败绩。";
        else text = "与" + name + "和，罢兵。";

        if (pOurs > 0 || pTheirs > 0) text += "我折" + pOurs + "，彼折" + pTheirs + "。";

        pRecord.events.Add(new ReignEvent(pYear, ReignEvent.WAR, text));
    }

    /// <summary>
    /// 「太祖昭襄王」这种读法；没有庙号与谥号时返回空串，界面据此整列隐藏。
    /// 本作里各国君主是诸侯王而非皇帝（游戏机制上都是 king），所以收尾用「王」，
    /// 谥为双谥时整读如「昭襄王」，为单谥时如「武王」。改元不做，一任一号。
    /// </summary>
    internal static string Regnal(ReignRecord pRecord)
    {
        if (pRecord == null) return string.Empty;
        string temple = (pRecord.temple ?? string.Empty).Trim();
        string posthumous = (pRecord.posthumous ?? string.Empty).Trim();
        if (temple.Length == 0 && posthumous.Length == 0) return string.Empty;
        if (posthumous.Length == 0) return temple;
        return temple + posthumous + "王";
    }
}
