using System;
using System.Text;

namespace Chinese_Name.utils;

/// <summary>
/// 本纪的文本体例：年份、卷次、卷首统计、君主标题、谥法注。
///
/// 全部是纯函数，不碰 Unity、不读游戏状态——本纪窗口只负责把它们拼出来的字摆上屏，
/// 工具链（Tools/sim）也能直接断言。体例参旧史「卷之一」「元年」「在位二十四年」。
/// 纪年一律汉字（「二十七年」）：全书一套时间轴，不给读者两套换算（CHRONICLE_STYLE §2.1）。
/// </summary>
public static class ChronicleText
{
    /// <summary>国号缺失时的卷名用字。</summary>
    public const string FallbackRealm = "未名";

    /// <summary>死因失载时的年龄分界：六十以上作「病笃」，未六十作「暴崩」。只影响叙述用字，不改死因档位。</summary>
    private const int InfirmAge = 60;

    private static readonly string[] Digits =
    {
        "零", "一", "二", "三", "四", "五", "六", "七", "八", "九"
    };

    /// <summary>
    /// 0..999 写成汉字；越界返回「？」。只给卷次、世次这类不会上千的序数用。
    /// 年份、人口、君主数一律走 <see cref="Count"/>：长局到 1478 年、三千余人很正常，
    /// 用本方法会整篇吐「？」（2026-11-24 实机截图暴露过）。
    /// </summary>
    public static string Number(int pValue)
    {
        if (pValue < 0 || pValue > 999) return "？";
        if (pValue < 10) return Digits[pValue];

        if (pValue < 20)
        {
            int rest = pValue % 10;
            return rest == 0 ? "十" : "十" + Digits[rest];
        }

        if (pValue < 100)
        {
            int rest = pValue % 10;
            return Digits[pValue / 10] + "十" + (rest == 0 ? string.Empty : Digits[rest]);
        }

        int hundreds = pValue / 100;
        int remain = pValue % 100;
        StringBuilder text = new StringBuilder();
        text.Append(Digits[hundreds]).Append("百");

        if (remain == 0) return text.ToString();
        if (remain < 10) return text.Append("零").Append(Digits[remain]).ToString();
        // 110 读「一百一十」不是「一百十」：十位打头时补一个「一」。
        if (remain < 20) return text.Append("一").Append(Number(remain)).ToString();

        return text.Append(Number(remain)).ToString();
    }

    /// <summary>
    /// 整数 → 汉字，全范围（亿 / 万 / 千 / 百）。史书不用阿拉伯数字，
    /// 年份、户口、兵数、朝次都走这一处，避免两套转换分叉。
    /// <see cref="Number"/> 只到 999，年份会跨千，所以另设这一个。
    /// </summary>
    public static string Count(int pValue)
    {
        if (pValue == 0) return "零";
        if (pValue < 0) return "若干";

        StringBuilder text = new StringBuilder();
        if (pValue >= 100000000)
        {
            text.Append(Count(pValue / 100000000)).Append("亿");
            pValue %= 100000000;
            if (pValue > 0 && pValue < 1000) text.Append("零");
        }
        if (pValue >= 10000)
        {
            text.Append(Count(pValue / 10000)).Append("万");
            pValue %= 10000;
            if (pValue > 0 && pValue < 1000) text.Append("零");
        }
        if (pValue >= 1000)
        {
            text.Append(Digits[pValue / 1000]).Append("千");
            pValue %= 1000;
            // 只有百位为空才补「零」：1478 是「一千四百七十八」，1001 才是「一千零一」。
            if (pValue > 0 && pValue < 100) text.Append("零");
        }
        if (pValue >= 100)
        {
            text.Append(Digits[pValue / 100]).Append("百");
            pValue %= 100;
            if (pValue > 0 && pValue < 10) text.Append("零");
        }
        if (pValue >= 10)
        {
            int tens = pValue / 10;
            // 十至十九写「十八」不写「一十八」；百位以上按汉语习惯补「一」（一百一十、一千零一十）。
            if (tens > 1 || text.Length > 0) text.Append(Digits[tens]);
            text.Append("十");
            pValue %= 10;
        }
        if (pValue > 0) text.Append(Digits[pValue]);
        return text.ToString();
    }

    /// <summary>绝对纪年：27 → 「二十七年」。全书唯一纪年格式，四条渲染路径共用。</summary>
    public static string Year(int pYear)
    {
        return pYear > 0 ? Count(pYear) + "年" : "是年";
    }

    /// <summary>
    /// 卷内纪年：即位当年为「元年」，次年为「二年」。
    /// 事件年份早于即位年（旧档记错年）时也回落「元年」，绝不出现「零年」。
    /// 用 <see cref="Count"/> 而非 <see cref="Number"/>：世界全史把绝对年份当卷内年用，
    /// 长局跨千（1478 年）时 Number 会越界吐「？」，整卷年份全变成「？年」。
    /// </summary>
    public static string YearLabel(int pYear, int pStartYear)
    {
        int offset = pYear - pStartYear + 1;
        if (offset <= 1) return "元年";
        return Count(offset) + "年";
    }

    /// <summary>
    /// 年号纪年：「绍初」+「七年」→「绍初七年」。年号缺失（旧档）只回「七年」。
    /// </summary>
    public static string EraYear(string pEra, int pYear, int pStartYear)
    {
        string label = YearLabel(pYear, pStartYear);
        string era = (pEra ?? string.Empty).Trim();
        return era.Length == 0 ? label : era + label;
    }

    /// <summary>在位年数含首尾；缺年或倒序为未知。</summary>
    public static int ReignYears(int pStartYear, int pEndYear)
    {
        return pStartYear > 0 && pEndYear >= pStartYear ? pEndYear - pStartYear + 1 : 0;
    }

    /// <summary>绝对年为主，一律汉字纪年；只在任期内且请求附注时标年号，绝不把去位后事件延长为年号。</summary>
    public static string DatedYear(string pEra, int pYear, int pStartYear, int pEndYear, bool pAnnotate)
    {
        string year = Year(pYear);
        if (!pAnnotate || string.IsNullOrEmpty(pEra) || pStartYear <= 0 || pYear < pStartYear
            || pEndYear <= 0 || pYear > pEndYear) return year;
        return year + "（" + EraYear(pEra, pYear, pStartYear) + "）";
    }

    /// <summary>
    /// 先君关系：「次子」+「直系」→「次子·直系」；首任写「开国」，补录写「未记录」。
    /// 关系/亲等缺一项就只写另一项，不硬拼空点。
    /// </summary>
    public static string RelationText(string pRelation, string pDegree, bool pRecorded, bool pFirst)
    {
        if (!pRecorded) return "未记录";
        if (pFirst) return "开国";

        string relation = KinTermText.Normalize(pRelation ?? string.Empty).Trim();
        string degree = (pDegree ?? string.Empty).Trim();

        if (relation.Length == 0) return degree.Length == 0 ? "—" : degree;
        if (degree.Length == 0) return relation;
        return relation + "·" + degree;
    }

    /// <summary>
    /// 关系称谓（D146）：只回答「继任者是前任的什么」，不写谱系证据（共祖/代距留给判定列）。
    /// 换族（或法统上判为改朝）写「异姓」，同族无血缘写「同族疏属」，首任写「—」，复辟写「复辟」。
    /// </summary>
    public static string RelationLabel(string pRelation, KinDegree pDegree, bool pSameClan,
                                       bool pRecorded, bool pFirst, bool pRestored, bool pDynastyFounded)
    {
        if (!pRecorded) return "未记录";
        if (pFirst) return "—";
        if (pRestored) return "复辟";
        if (pDynastyFounded || (pDegree == KinDegree.Unrelated && !pSameClan)) return "异姓";
        if (pDegree == KinDegree.Unrelated) return "同族疏属";

        string relation = KinTermText.Normalize(pRelation ?? string.Empty).Trim();
        return relation.Length == 0 ? "关系失载" : relation;
    }

    /// <summary>世次：世代 1 起为「一世」，未记录世次（0 或负）归「附卷」。</summary>
    public static string Volume(int pGeneration)
    {
        return pGeneration <= 0 ? "附卷" : Number(pGeneration) + "世";
    }

    /// <summary>
    /// 卷次数字：一至九十九用汉字，三位数改用阿拉伯数字。
    /// 卷次列只有 40 宽，三位汉字（如「一百二十三」）会压到君主列；
    /// 年份栏本来就用阿拉伯数字，这里不破坏体例。
    /// </summary>
    public static string ChapterNumber(int pIndex)
    {
        if (pIndex <= 0) return "—";
        return pIndex < 100 ? Number(pIndex) : pIndex.ToString();
    }

    /// <summary>卷次：「卷之一」「卷之十二」；一任一卷，逐行递增，与世次无关。</summary>
    public static string Chapter(int pIndex)
    {
        return pIndex <= 0 ? "—" : "卷之" + ChapterNumber(pIndex);
    }

    /// <summary>
    /// 卷首统计：「国 X　氏 Y　世 N　主 N　年 N　城 N　民 N」。
    /// 缺项用「—」，不写 0——0 座城是事实，缺数据不是。
    /// </summary>
    public static string Stats(string pRealm, string pSurname, int pGenerations, int pRulers,
                               int pYears, int pCities, int pPeople)
    {
        StringBuilder text = new StringBuilder();
        text.Append("国 ").Append(string.IsNullOrEmpty(pRealm) ? FallbackRealm : pRealm);
        text.Append("　氏 ").Append(string.IsNullOrEmpty(pSurname) ? "—" : pSurname);
        text.Append("　世 ").Append(pGenerations > 0 ? Count(pGenerations) : "—");
        text.Append("　主 ").Append(pRulers > 0 ? Count(pRulers) : "—");
        text.Append("　年 ").Append(pYears > 0 ? Count(pYears) : "—");
        text.Append("　城 ").Append(pCities >= 0 ? Count(pCities) : "—");
        text.Append("　民 ").Append(pPeople >= 0 ? Count(pPeople) : "—");
        return text.ToString();
    }

    /// <summary>
    /// 本朝卷首统计：单朝时与旧 Stats 完全一致；多朝时加「第 N 朝」，
    /// 并把「年」改成「本朝 N 年」，让改朝后的纪年重置一眼可见。
    /// </summary>
    public static string DynastyStats(int pDynastyIndex, int pDynastyCount, string pRealm,
                                      string pSurname, int pGenerations, int pRulers, int pYears,
                                      int pCities, int pPeople)
    {
        if (pDynastyCount <= 1)
            return Stats(pRealm, pSurname, pGenerations, pRulers, pYears, pCities, pPeople);

        StringBuilder text = new StringBuilder();
        text.Append("第").Append(Number(pDynastyIndex)).Append("朝　");
        text.Append("国 ").Append(string.IsNullOrEmpty(pRealm) ? FallbackRealm : pRealm);
        text.Append("　氏 ").Append(string.IsNullOrEmpty(pSurname) ? "—" : pSurname);
        text.Append("　世 ").Append(pGenerations > 0 ? Count(pGenerations) : "—");
        text.Append("　主 ").Append(pRulers > 0 ? Count(pRulers) : "—");
        text.Append("　本朝 ").Append(pYears > 0 ? Count(pYears) : "元").Append(" 年");
        text.Append("　城 ").Append(pCities >= 0 ? Count(pCities) : "—");
        text.Append("　民 ").Append(pPeople >= 0 ? Count(pPeople) : "—");
        return text.ToString();
    }

    /// <summary>全史统计：历几朝、共几主、国祚几年。城/民只属于本朝，不放进全史行。</summary>
    public static string AllStats(int pDynasties, int pRulers, int pYears)
    {
        StringBuilder text = new StringBuilder();
        text.Append("历 ").Append(pDynasties > 0 ? Count(pDynasties) : "—").Append(" 朝");
        text.Append("　主 ").Append(pRulers > 0 ? Count(pRulers) : "—");
        text.Append("　年 ").Append(pYears > 0 ? Count(pYears) : "—");
        return text.ToString();
    }

    /// <summary>
    /// 君主标题行：「太祖武王　承光　1–24 年　在位 24 年」。
    /// 在位中的一任没有结束年，改写「第 530 年起在位」。
    /// </summary>
    public static string Reign(string pRegnal, string pEra, int pStartYear, int pEndYear,
                               int pYears, bool pReigning)
    {
        StringBuilder text = new StringBuilder();
        text.Append(string.IsNullOrEmpty(pRegnal) ? "佚名" : pRegnal);

        if (!string.IsNullOrEmpty(pEra)) text.Append("　").Append(pEra);

        if (pReigning) text.Append("　").Append(Year(pStartYear)).Append("起在位");
        else text.Append("　").Append(Year(pStartYear)).Append("至").Append(Year(pEndYear));

        if (pYears > 0) text.Append("　在位").Append(Count(pYears)).Append("年");
        return text.ToString();
    }

    /// <summary>编年一行：年栏 + 记事。年栏已由 YearLabel 算好。</summary>
    public static string Event(string pYearLabel, string pText)
    {
        return (pYearLabel ?? string.Empty) + "　" + (pText ?? string.Empty);
    }

    /// <summary>注文：谥法取义。空理由返回空串，调用方据此不占行。</summary>
    public static string Posthumous(string pReason)
    {
        return string.IsNullOrEmpty(pReason) ? string.Empty : "谥法：" + pReason;
    }

    /// <summary>列传终局只记授谥事实，不附谥议；敕定时以有效谥号为准。</summary>
    public static string PosthumousEnding(string pInitial, string pRevised, string pEffective, bool pDecreed)
    {
        string effective = (pEffective ?? string.Empty).Trim();
        if (effective.Length == 0) return string.Empty;
        if (pDecreed || string.IsNullOrEmpty(pRevised)) return "谥曰" + effective + "。";
        return string.IsNullOrEmpty(pInitial) ? "追谥曰" + effective + "。"
            : "初谥曰" + pInitial.Trim() + "，后改谥曰" + effective + "。";
    }

    /// <summary>入附卷的条件：无记录，或记载为「权领/复辟」这类非正系。</summary>
    public static bool Annex(bool pRestored, bool pRecorded)
    {
        return !pRecorded || pRestored;
    }

    /// <summary>
    /// 把账本里的路径统一成「共祖 → 本人」方向。
    /// pathVersion 0 是旧档，存的是「本人 → 共祖」，显示前必须反转，否则整句读反。
    /// </summary>
    public static string PathFromAncestor(string pPath, int pPathVersion)
    {
        if (string.IsNullOrEmpty(pPath)) return string.Empty;
        if (pPathVersion >= 1) return pPath;

        string[] parts = pPath.Split(new[] { " → " }, StringSplitOptions.None);
        if (parts.Length < 2) return pPath;

        StringBuilder builder = new StringBuilder();
        for (int i = parts.Length - 1; i >= 0; i--)
        {
            if (builder.Length > 0) builder.Append(" → ");
            builder.Append(parts[i]);
        }
        return builder.ToString();
    }

    /// <summary>
    /// 承继叙述（Q46）：把 KinshipCore 的「共祖/代距/两条姓名路径」翻成玩家读得懂的宗法句子。
    ///
    /// 输入全部是账本里已经固化的证据值，不收 Unity 类型、不读当前世界状态，
    /// 所以同一份老账本无论何时重开都得到同一句话。铁律：
    ///   · 不从代距反推长幼、嫡庶、几房——代距只说明「隔了几代」，不说明「哪一房」；
    ///   · 支系只用路径上共祖之子（第一段之后的那个人）来表达，那才是账本真的记下来的；
    ///   · 证据不全时如实写「失载/不可考」，不编一个听起来完整的说法。
    /// </summary>
    public static string ActiveCoupAccession(string name, string identity, string targetTitle,
        bool newDynasty, string realm, string era)
    {
        string who = string.IsNullOrEmpty(name) ? "主谋" : name;
        string intro = string.IsNullOrEmpty(identity) ? string.Empty : who + "，" + identity + "也。";
        string text = intro + who + "举事，废" + (string.IsNullOrEmpty(targetTitle) ? "旧君" : targetTitle) + "自立";
        if (!string.IsNullOrEmpty(era)) text += "，改元" + era;
        text += "。";
        if (newDynasty && !string.IsNullOrEmpty(realm)) text += "改国号" + Quoted(realm) + "。";
        return text;
    }

    public static string DepartureSentence(string who, long actorId, int year, bool deposed, string endKind)
    {
        return deposed ? who + "被废，去位。" : AbdicationSentence(who, AbdicationSeed(actorId, year, endKind));
    }

    public static string SuccessionNarrative(bool pRecorded, bool pFirst, bool pRestored, bool pDynastyFounded,
                                             KinDegree pDegree, bool pSameClan, string pRelation,
                                             string pCommonAncestor, int pFromDistance, int pToDistance,
                                             string pFromPath, string pToPath, int pPathVersion,
                                             bool pUsurped = false, bool pProvisional = false,
                                             bool pCoupWithinDynasty = false, bool pCoupFoundedDynasty = false)
    {
        if (!pRecorded) return "旧档未记承继来历。";
        if (pCoupWithinDynasty) return "宗室夺位，废旧君而承大统，国号仍旧。";
        if (pCoupFoundedDynasty) return "以臣夺君，旧朝告终，另建新朝，改定国号。";
        if (pFirst) return "开国君主，无先君可承。";
        if (pRestored) return "此君前曾在位，今回承大统。";
        if (pProvisional) return "王位久空，由境内城主摄政；未改朝，未承统。";
        if (pUsurped) return "以臣夺君，篡位改元；旧朝告终，国号仍旧。";
        if (pDynastyFounded) return "旧朝告终，由异姓承统，改朝换代。";

        string relation = KinTermText.Normalize(pRelation ?? string.Empty).Trim();
        string ancestor = (pCommonAncestor ?? string.Empty).Trim();
        string from_branch = BranchFromPath(PathFromAncestor(pFromPath, pPathVersion), pFromDistance);
        string to_branch = BranchFromPath(PathFromAncestor(pToPath, pPathVersion), pToDistance);

        switch (pDegree)
        {
            case KinDegree.Direct:
                return relation.Length == 0 ? "以先君直系承统。" : "以先君之" + relation + "承统。";

            case KinDegree.Sibling:
                return relation.Length == 0 ? "以先君同辈承统。" : "以先君之" + relation + "承统。";

            case KinDegree.Ancestor:
                return relation.Length == 0 ? "由先君之长辈承统。" : "由先君之" + relation + "承统。";

            case KinDegree.Collateral:
                if (ancestor.Length == 0)
                    return "与先君同为一族，共祖失载，具体支系关系不可考。";
                if (from_branch.Length > 0 && to_branch.Length > 0)
                    return "两位君主同出" + ancestor + "：前任承" + from_branch + "一系，继任者承" +
                           to_branch + "一系，故由旁支宗亲承统。";
                if (from_branch.Length > 0)
                    return "两位君主同出" + ancestor + "：前任承" + from_branch +
                           "一系，继任者一支失载，由旁支宗亲承统。";
                if (to_branch.Length > 0)
                    return "两位君主同出" + ancestor + "：继任者承" + to_branch +
                           "一系，前任一支失载，由旁支宗亲承统。";
                return "两位君主同出" + ancestor + "，具体支系关系失载，由旁支宗亲承统。";

            case KinDegree.Unrelated:
                return pSameClan
                    ? "族内已无可考血亲，由同族宗亲入继。"
                    : "与先君无共同祖先，承继出于宗法之外。";

            default:
                return "承继关系失载。";
        }
    }

    /// <summary>
    /// 本纪是否值得单写一行承继叙述。常规父子/兄弟承继由「先君关系」列一格说清，
    /// 再写一句「以先君之长子承统」只是重复；只有非常规承继才展开成句：
    /// 开国、复辟、改朝、旁支、长辈、入继、关系失载。
    /// </summary>
    public static bool ExceptionalSuccession(bool pRecorded, bool pFirst, bool pRestored,
                                             bool pDynastyFounded, KinDegree pDegree)
    {
        if (!pRecorded) return false; // 补录行的关系列已写「未记录」，不要逐行重复
        if (pFirst || pRestored || pDynastyFounded) return true;
        return pDegree != KinDegree.Direct && pDegree != KinDegree.Sibling;
    }

    // ── 死亡播报（Q47 / D108） ─────────────────────────────────────

    /// <summary>死因：自然死亡（无凶手、无疫病）。旧档缺字段时用「未知」，不替它猜。</summary>
    public const string DeathCauseNatural = "自然死亡";

    /// <summary>死因：本国之兵、部曲、宗室弑君。</summary>
    public const string DeathCauseSlain = "被弑";

    /// <summary>死因：与外国在册交战，死于阵。</summary>
    public const string DeathCauseBattle = "战殁";

    /// <summary>死因：他国之兵所害，但两国无在册交战（边衅、未宣而战）。</summary>
    public const string DeathCauseRaid = "兵害";

    /// <summary>死因：非人物（野兽、怪物）所害。</summary>
    public const string DeathCauseBeast = "兽害";

    /// <summary>死因：疫病。</summary>
    public const string DeathCausePlague = "疫";

    /// <summary>死因：久病、肿瘤等非疫病症。</summary>
    public const string DeathCauseIllness = "病殁";

    /// <summary>死因：饥馑、中毒、水火、坠亡、天罚等横死。</summary>
    public const string DeathCauseViolent = "横死";

    /// <summary>死因：无据可考。</summary>
    public const string DeathCauseUnknown = "未知";

    /// <summary>
    /// 稳定种子：同一身份（国 + 人 + 年 + 死因）无论重开、排序、调用多次都得同一个值。
    /// 刻意不用 string.GetHashCode()（进程内随机化、跨版本不稳定），也不用 UnityEngine.Random。
    /// </summary>
    public static int StableSeed(long pKingdomId, long pActorId, int pYear, string pCause)
    {
        const ulong offset = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;

        ulong hash = offset;
        unchecked
        {
            hash = (hash ^ (ulong)pKingdomId) * prime;
            hash = (hash ^ (ulong)pActorId) * prime;
            hash = (hash ^ (ulong)(uint)pYear) * prime;

            string cause = pCause ?? string.Empty;
            for (int i = 0; i < cause.Length; i++)
            {
                hash = (hash ^ (char)cause[i]) * prime;
            }
        }

        return (int)(hash & 0x7FFFFFFFUL);
    }

    /// <summary>
    /// 去位句的唯一种子：只按「人 + 年 + 原因」取词，不带国 id。
    /// 本纪页（LineageReport）与国史导出（ChronicleExport）写的是同一次去位，
    /// 两处必须同参，否则同一件事在页面上和导出文件里两种说法（2026-11-21 审查 N14）。
    /// </summary>
    public static int AbdicationSeed(long pActorId, int pYear, string pCause)
    {
        return StableSeed(0L, pActorId, pYear, pCause);
    }

    /// <summary>
    /// 同一桩事的几种等价说法：按稳定种子挑一句，只换措辞，不换事实。
    ///
    /// 候选句由调用方把已解析的名物拼进每一句（国名、城名、数字），本方法不做替换；
    /// 第一个候选必须是改造前的旧句——seed=0 时与旧输出逐字一致，历史账本里的旧文本、
    /// 既有推演用例都按这一条对齐。种子一律来自 <see cref="StableSeed"/>，
    /// 不用 GetHashCode / UnityEngine.Random，重开与重渲染才得到同一句（§零.4 稳定性）。
    /// </summary>
    public static string Pick(int pSeed, params string[] pOptions)
    {
        if (pOptions == null || pOptions.Length == 0) return string.Empty;
        int seed = pSeed & 0x7FFFFFFF;
        return pOptions[seed % pOptions.Length];
    }

    /// <summary>
    /// 第三人称称谓：国号 + 谥号 + 王（Regnal），不用庙号（D106）。
    ///
    /// 史书里「汉武帝」「唐太宗」「宋太祖」用的都是**国号**，不是国名，所以这里原样返回
    /// Regnal，不再把国号前缀替换成国名——那样会得到「陈帝国武成王」这种一句话两个名字的句子。
    /// Regnal 为空时退回「国号 + 王」；国号也缺时退回「国名 + 王」，最后才留空由调用方写姓名。
    /// </summary>
    public static string WorldTitle(string pRegnal, string pKingdomName, string pRealm, bool pImperial = false)
    {
        string regnal = (pRegnal ?? string.Empty).Trim();
        if (regnal.Length > 0) return regnal;

        string suffix = pImperial ? "帝" : "王";
        string realm = RealmOf(pRealm);
        if (realm.Length > 0) return realm + suffix;

        string country = RealmOf(pKingdomName);
        return country.Length == 0 ? string.Empty : country + suffix;
    }

    /// <summary>
    /// 国号：只剥政权通名。剥字表只在 RealmName 一处（§一 1.0），这里调它而不是另写一份，
    /// 免得两处剥法漂移出「秦国王」「商帝国王」两种口径。空名返回空串，由调用方决定兜底。
    /// </summary>
    private static string RealmOf(string pName)
    {
        string name = (pName ?? string.Empty).Trim();
        return name.Length == 0 ? string.Empty : Chinese_Name.debug.RealmName.FromName(name);
    }

    /// <summary>战名/盟名等事件专名一律用「」隔断，避免与国名、人名连读（CHRONICLE_STYLE 符号规则）。
    /// 空名返回空串，由调用方决定兜底；不在引号里塞占位。</summary>
    public static string Quoted(string pName)
    {
        string name = (pName ?? string.Empty).Trim();
        return name.Length == 0 ? string.Empty : "「" + name + "」";
    }

    /// <summary>战名是否自带事件后缀。自带者不再补「之役」，否则会出现「席卷之役之役」。</summary>
    public static bool HasWarSuffix(string pName)
    {
        string name = (pName ?? string.Empty).Trim();
        if (name.Length == 0) return false;
        for (int i = 0; i < WarSuffixes.Length; i++)
            if (name.EndsWith(WarSuffixes[i], StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>战殁句用的战名短语：只把战名本身加「」，缺后缀时在引号外补「之役」。
    /// 开战/收场条目引用战名时只用 Quoted，不补后缀，保证同一役两处锚点同名。</summary>
    public static string WarTitle(string pName)
    {
        string name = (pName ?? string.Empty).Trim();
        if (name.Length == 0) return string.Empty;
        return HasWarSuffix(name) ? Quoted(name) : Quoted(name) + "之役";
    }

    /// <summary>盟名是否自带「盟/会/约/军/邦」类后缀，自带者不再补「之盟」。</summary>
    public static bool HasAllianceSuffix(string pName)
    {
        string name = (pName ?? string.Empty).Trim();
        if (name.Length == 0) return false;
        char last = name[name.Length - 1];
        return last == '盟' || last == '会' || last == '约' || last == '军' || last == '邦';
    }

    /// <summary>盟名的史书短语：整段加「」，缺后缀补「之盟」。空名返回空串。</summary>
    public static string AllianceTitle(string pName)
    {
        string name = (pName ?? string.Empty).Trim();
        if (name.Length == 0) return string.Empty;
        return Quoted(HasAllianceSuffix(name) ? name : name + "之盟");
    }

    /// <summary>
    /// 未收场战事的收场标记：「兵连不解」是史书常语（战事未罢）。
    /// 开战条末尾补这一句，读者当场就知道这仗还在打，不必往下翻找并不存在的结案条。
    /// </summary>
    public const string WarUnsettled = "兵连不解";

    private static readonly string[] WarSuffixes =
    {
        "全面战争", "征服战争", "保卫战", "攻防战", "渗透战", "复仇战", "雪耻战",
        "毁灭战", "灭门战", "灭国战", "吞并战", "独立战争", "内战", "战争",
        "之役", "之战", "战役", "之争", "会战", "决战", "死战", "血战", "暗战",
        "之乱", "起义", "革命", "反正", "勤王", "中兴", "光复", "新政", "兵变",
        "之变", "事变", "之祸", "劫难", "屠戮", "兵祸", "荡寇", "冲突", "动员",
        "蓄谋", "密谋", "之影", "诡局", "风语", "蚕食", "谍影", "图变", "之谋",
        "暗潮", "之潮", "号角", "血线", "决裂", "之焰", "导火索",
        // 原版词库会拼出「兴兵举义」「讨逆征伐」这类自足短语，补「之役」成「举义之役」、
        // 「征伐之役」都是重言。2026-11-24 实机：67 场里 21 场会补，其中这两类读着别扭。
        "举义", "征伐"
    };

    /// <summary>
    /// 死亡播报（Q47 / D108 / D138）：只换句法与用字，不改事实。
    ///
    /// 六体各有其句：寿终「崩」、病殁「寝疾/染疾/久病、遇疫/罹疫，按稳定种子取一」、遇弑「为某国兵所弑」、
    /// 战殁「殁于某役」、横死「饥馑/中毒/溺/焚/爆伤/坠亡/天罚/邪祟/化异」、暴崩「病笃/暴崩/崩」。
    /// 主语是政权而非凶手：他杀一律写成「为{某国}兵（姓名）所杀/所弑」，
    /// 战殁优先写战名（「殁于某役」），凶手姓名只是限定语。
    /// 缺项整段省略：没城不写「于」，没年不写「享年」，没国名不硬凑。
    /// 不猜、不填占位，尤其不把「死因失载」写成「临终受某兵攻击」。
    /// </summary>
    public static string DeathSentence(string pFormalTitle, string pRecordedName, DeathFact pFact,
                                       string pCity, int pAge, int pSeed)
    {
        string subject = Subject(pFormalTitle, pRecordedName);
        string city = (pCity ?? string.Empty).Trim();
        string force = (pFact.force ?? string.Empty).Trim();
        string killer = (pFact.killer ?? string.Empty).Trim();
        string war = (pFact.war ?? string.Empty).Trim();
        string detail = (pFact.detail ?? string.Empty).Trim();

        string place = city.Length == 0 ? string.Empty : "于" + city;
        string host = city.Length == 0 ? string.Empty : "于行在" + city;
        // 年龄口径统一「享年」（文风 §四）：死法可以换几副笔墨，「享年」「春秋」并用
        // 会让读者以为两处是两个不同的数，且古代「春秋」多指年岁而非寿数。
        string age = pAge > 0 ? "，享年" + Number(pAge) : string.Empty;

        string body;
        switch (pFact.cause)
        {
            case DeathCauseBattle:
                // 地点并进「殁于」：有战名用战名，无战名用城名。不写「，地在X」这种白话后置（§五 语序 3）。
                if (war.Length > 0) body = "殁于" + WarTitle(war);
                else body = city.Length > 0 ? "殁于" + city + "之阵" : "殁于阵";
                if (force.Length > 0 || killer.Length > 0)
                    body += "，为" + force + (force.Length > 0 ? "兵" : string.Empty) + killer + "所杀";
                break;
            case DeathCauseRaid:
            case DeathCauseSlain:
                string verb = pFact.cause == DeathCauseSlain ? "所弑" : "所杀";
                body = force.Length > 0 || killer.Length > 0
                    ? "为" + force + (force.Length > 0 ? "兵" : string.Empty) + killer + verb
                    : pFact.cause == DeathCauseSlain ? "遇弑" : "为兵所害";
                body += place;
                break;
            case DeathCauseBeast:
                body = BeastBody(pFact.foe, pFact.foeId, detail, place);
                break;
            case DeathCausePlague:
            {
                // 疫殁两副笔墨按稳定种子取一（StableSeed 国+人+年+死因），同档重开同句；下同。
                string[] plagueOptions = { "遇疫，崩", "罹疫而崩" };
                body = plagueOptions[(pSeed & 0x7FFFFFFF) % plagueOptions.Length] + place;
                break;
            }
            case DeathCauseIllness:
            {
                string[] illnessOptions = { "寝疾，崩", "染疾而崩", "久病，崩" };
                body = illnessOptions[(pSeed & 0x7FFFFFFF) % illnessOptions.Length] + place;
                break;
            }
            case DeathCauseViolent: body = ViolentBody(detail, pFact.scene, place, war); break;
            case DeathCauseNatural: body = "崩" + (pFact.away && host.Length > 0 ? host : place); break;
            default:
                // 死因失载不等于身份失载：本函数只服务在位君主（调用方全是 ReignRecord / King），
                // 死因不明仍写「崩」，不许降格为「卒」——那是「卒」「崩」混用的根源（§四 规则 1）。
                // 死因仍记 Unknown，不伪造具体病因；只按年龄补一句或然叙述：
                // 六十以上作「病笃」，未六十作「暴崩」，年龄缺省只写「崩」（CHRONICLE_STYLE §四 规则 7）。
                if (pAge >= InfirmAge) body = "病笃，崩" + place;
                else if (pAge > 0) body = "暴崩" + place;
                else body = "崩" + place;
                // 凶手只属于可证的弑、战、兵害；死因失载时不能拿旧 attackedBy 补一句
                // 「临终受某兵攻击」，那不是史书笔法，也把「不知死因」写成了「被攻击」。
                break;
        }
        return subject + body + age + "。";
    }

    // ── 出奔 / 去位：同一件事的几副笔墨 ───────────────────────────

    /// <summary>
    /// 出奔（Q47 之后）：君主弃位出走，国都与他邑各备几种说法。
    /// 语义只到「走」为止——不添胜负、不添死生、不添谁逼走的，那些都无据（§零 一句一事、§七 禁套话）。
    /// 城名缺失时退回「出奔都城 / 出奔他邑」，不拿空串拼出半句。
    /// 种子由调用方按「国 + 人 + 年 + 事件」算（StableSeed），同一档重开、同一条播报重渲染都得同一句。
    /// </summary>
    public static string ExileSentence(string pSubject, string pCity, bool pCapital, int pSeed)
    {
        string subject = (pSubject ?? string.Empty).Trim();
        if (subject.Length == 0) subject = "其君";
        string city = (pCity ?? string.Empty).Trim();
        int seed = pSeed & 0x7FFFFFFF;

        if (pCapital)
        {
            string[] options = new string[4];
            int count = 0;
            options[count++] = subject + "出奔都城";
            options[count++] = subject + "弃都南迁";
            options[count++] = subject + "南渡";
            if (city.Length > 0) options[count++] = subject + "出奔" + city;
            return options[seed % count] + "。";
        }

        if (city.Length == 0) return subject + "出奔他邑。";

        string[] city_options =
        {
            subject + "出奔" + city,
            subject + "奔" + city,
            subject + "走" + city,
            subject + "南奔" + city
        };
        return city_options[seed % city_options.Length] + "。";
    }

    /// <summary>
    /// 去位（未死）：§四 定「去位」，不写崩、不写弃群臣；「退位」是同一件事的另一种说法。
    /// 种子由调用方带上事件种类与当事人，保证同年同国两件事不撞句。
    /// </summary>
    public static string AbdicationSentence(string pSubject, int pSeed)
    {
        string subject = (pSubject ?? string.Empty).Trim();
        if (subject.Length == 0) subject = "其君";
        int seed = pSeed & 0x7FFFFFFF;
        string[] options = { "去位", "退位" };
        return subject + options[seed % options.Length] + "。";
    }

    /// <summary>
    /// 宗子更替（CHRONICLE_STYLE §3.3）。受立者就是本国国君时写「王为宗子」：
    /// 君统与宗统由同一人兼任是制度结果，不是「王立自己」的事件，不能把王写成宾语。
    /// 受立者另有其人时才写「王立某为宗子」，三种措辞按稳定种子取一。
    /// </summary>
    public static string ChiefSentence(string pChief, bool pIsKing, int pSeed)
    {
        if (pIsKing) return "王为宗子。";

        string chief = (pChief ?? string.Empty).Trim();
        // 名字缺失时不写「王立宗子为宗子」这种同语反复，退成不带宾语的一句。
        if (chief.Length == 0) return "王立宗子。";
        int seed = pSeed & 0x7FFFFFFF;
        string[] options =
        {
            "王立" + chief + "为宗子。",
            "王命" + chief + "为宗子。",
            "王以" + chief + "为宗子。"
        };
        return options[seed % options.Length];
    }

    /// <summary>
    /// 横死的具体笔法：原版 AttackType 只在这里选词，不改变死因档位。
    /// 饥馑、中毒、水火、爆伤、坠亡、天罚、邪祟、化异各有其句，缺证据时才退回「暴崩」。
    /// 爆伤只写「为爆所伤」，不写「伤病不治」——那是病历语，史书不记治疗过程。
    /// 坠亡按现场分（D214）：掉出地图写「坠」，压死写「为物所压」，船毁写「舟毁」。
    /// 战据（pWar）在场才写「战中」，不虚构战况。
    /// </summary>
    private static string ViolentBody(string pDetail, string pScene, string pPlace, string pWar)
    {
        switch (pDetail)
        {
            case "Starvation": return "饥馑，崩" + pPlace;
            case "Poison": return "中毒，崩" + pPlace;
            case "Drowning": case "Water": return "溺于水，崩" + pPlace;
            case "Fire": return "焚于火，崩" + pPlace;
            case "Acid": return "为毒所蚀，崩" + pPlace;
            case "Gravity":
                switch (pScene)
                {
                    case "void": return "坠而崩" + pPlace;
                    case "crush": return "为物所压，崩" + pPlace;
                    case "wreck": return "舟毁，崩" + pPlace;
                    default: return "暴崩" + pPlace;
                }
            case "Divine": return "为天所罚，崩" + pPlace;
            case "Smile": return "为邪祟所摄，崩" + pPlace;
            case "Metamorphosis": return "化为异物";
            case "Explosion":
                return (pWar.Length > 0 ? "战中为爆所伤" : "为爆所伤") + "，崩" + pPlace;
            default: return "暴崩" + pPlace;
        }
    }

    /// <summary>
    /// 兽害的凶手细分（D213）：同一个「兽害」档，按凶手写不同死状。
    ///
    /// 落笔站在史官位置：他不见「僵尸」「恶魔」这类游戏概念，只知国君暴死、身上带伤。
    /// 所以不写「被鼠虫咬死」——现实里鼠啮、蜂螫致死的是伤后毒发与感染，史书就写毒发；
    /// 尸骨与妖物写「遇祟」「遇妖异」；强盗是活人，按「为盗所杀」。
    /// <c>foe</c> 为空是旧档（D213 之前冻结的句子），退回「猛兽」，不改写旧文。
    /// </summary>
    private static string BeastBody(string pFoe, string pFoeId, string pDetail, string pPlace)
    {
        switch (pFoe)
        {
            // 鼠、蟹、虫、蜂、蝎：啮伤之后毒发，不是「被虫杀死」。
            case DeathClassification.FoeVermin: return "为虫豸所啮，毒发而崩" + pPlace;
            // 骷髅、僵尸、鬼：史书语汇是「祟」。
            case DeathClassification.FoeUndead: return "遇尸祟，暴崩" + pPlace;
            // 恶魔、寒冰魔、火元素：正史《五行志》的「妖异」。
            case DeathClassification.FoeDemon: return "遇妖异，暴崩" + pPlace;
            case DeathClassification.FoeOther:
                // 强盗是活人，有明确史书句；其余说不清是什么的，作「物怪」。
                return DeathClassification.IsOutlaw(pFoeId)
                    ? "为盗所杀" + pPlace
                    : "遇物怪，暴崩" + pPlace;
            case DeathClassification.FoeBeast:
                return (pDetail == "Eaten" ? "为猛兽所啖" : "为猛兽所噬") + pPlace;
            default:
                // 旧档没有细分：保持 D213 之前冻结时的用词，不借机改写。
                return (pDetail == "Eaten" ? "为猛兽所啖" : "为猛兽所害") + pPlace;
        }
    }

    /// <summary>世系行/目录用的短死因词；未记录返回空，由调用方决定写「卒」还是「去位」。</summary>
    public static string DeathCauseWord(string pCause)
    {
        switch (pCause)
        {
            case DeathCauseSlain: return "遇弑";
            case DeathCauseBattle: return "殁于阵";
            case DeathCauseRaid: return "为兵所害";
            case DeathCauseBeast: return "兽害";
            case DeathCausePlague: return "遇疫";
            case DeathCauseIllness: return "病殁";
            case DeathCauseViolent: return "横死";
            case DeathCauseNatural: return "崩";
            case DeathCauseUnknown: return "卒";
            default: return string.Empty;
        }
    }

    /// <summary>
    /// 带凶手细分的死因短词（D213）：兽害按 foe 再分「鼠害／尸祟／魔害／异害」，
    /// 其余八档与 <see cref="DeathCauseWord(string)"/> 完全一致。
    /// 旧档没有 foe，照旧写「兽害」。
    /// </summary>
    public static string DeathCauseWord(string pCause, string pFoe)
    {
        if (pCause == DeathCauseBeast && !string.IsNullOrEmpty(pFoe))
        {
            string word = DeathClassification.FoeWord(pFoe);
            if (word.Length > 0) return word;
        }
        return DeathCauseWord(pCause);
    }

    /// <summary>称谓：谥号王号 + 姓名；缺一留一，全缺写「其君」。</summary>
    private static string Subject(string pFormalTitle, string pRecordedName)
    {
        string title = (pFormalTitle ?? string.Empty).Trim();
        string name = (pRecordedName ?? string.Empty).Trim();

        if (title.Length == 0) return name.Length == 0 ? "其君" : name;
        return name.Length == 0 ? title : title + name;
    }

    /// <summary>
    /// 共祖之子＝这一支的起点。段数必须与代距对得上（共祖 + 每代一人），
    /// 对不上说明路径是脏的或旧档没反转成功，宁可当作失载，也不拿错的段当支系。
    /// </summary>
    private static string BranchFromPath(string pPath, int pDistance)
    {
        if (pDistance <= 0 || string.IsNullOrEmpty(pPath)) return string.Empty;

        string[] parts = pPath.Split(new[] { " → " }, StringSplitOptions.None);
        if (parts.Length != pDistance + 1) return string.Empty;
        if (parts.Length < 2) return string.Empty;
        return parts[1].Trim();
    }
}
