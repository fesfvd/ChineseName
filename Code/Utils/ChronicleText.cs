using System;
using System.Text;

namespace Chinese_Name.utils;

/// <summary>
/// 本纪的文本体例：年份、卷次、卷首统计、君主标题、谥法注。
///
/// 全部是纯函数，不碰 Unity、不读游戏状态——本纪窗口只负责把它们拼出来的字摆上屏，
/// 工具链（Tools/sim）也能直接断言。体例参考旧史「卷之一」「元年」「在位二十四年」，
/// 但年份栏用阿拉伯数字（第 364 年这类跨百年的数字写成汉字反而难扫）。
/// </summary>
public static class ChronicleText
{
    /// <summary>国号缺失时的卷名用字。</summary>
    public const string FallbackRealm = "未名";

    private static readonly string[] Digits =
    {
        "零", "一", "二", "三", "四", "五", "六", "七", "八", "九"
    };

    /// <summary>0..999 写成汉字；越界返回「？」。本纪只用到年份差与世次，够用。</summary>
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
    /// 卷内纪年：即位当年为「元年」，次年为「二年」。
    /// 事件年份早于即位年（旧档记错年）时也回落「元年」，绝不出现「零年」。
    /// </summary>
    public static string YearLabel(int pYear, int pStartYear)
    {
        int offset = pYear - pStartYear + 1;
        if (offset <= 1) return "元年";
        return Number(offset) + "年";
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
        text.Append("　世 ").Append(pGenerations > 0 ? Number(pGenerations) : "—");
        text.Append("　主 ").Append(pRulers > 0 ? Number(pRulers) : "—");
        text.Append("　年 ").Append(pYears > 0 ? Number(pYears) : "—");
        text.Append("　城 ").Append(pCities >= 0 ? Number(pCities) : "—");
        text.Append("　民 ").Append(pPeople >= 0 ? Number(pPeople) : "—");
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

        if (pReigning) text.Append("　第 ").Append(pStartYear).Append(" 年起在位");
        else text.Append("　").Append(pStartYear).Append('–').Append(pEndYear).Append(" 年");

        if (pYears > 0) text.Append("　在位 ").Append(pYears).Append(" 年");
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
    public static string SuccessionNarrative(bool pRecorded, bool pFirst, bool pRestored, bool pDynastyFounded,
                                             KinDegree pDegree, bool pSameClan, string pRelation,
                                             string pCommonAncestor, int pFromDistance, int pToDistance,
                                             string pFromPath, string pToPath, int pPathVersion)
    {
        if (!pRecorded) return "旧档未记承继来历。";
        if (pFirst) return "开国君主，无先君可承。";
        if (pRestored) return "此君前曾在位，今回承大统。";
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

    // ── 死亡播报（Q47） ─────────────────────────────────────────────

    /// <summary>死因：自然死亡。旧档缺字段时用「未知」，不替它猜。</summary>
    public const string DeathCauseNatural = "自然死亡";

    /// <summary>死因：被弑。</summary>
    public const string DeathCauseKilled = "被弑";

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
    /// 死亡播报（Q47）：只换句法与用字，不改事实。
    ///
    /// 称谓优先「庙号 + 谥号王号 + 姓名」；谥号缺失（旧档、未定谥）时退回该任已存的姓名，
    /// 绝不拼今天的国号或现任王。城市与享年只在字段可证时写出——没记录就不写，
    /// 也不拿首都当死亡地、不拿即位年之差当享年。
    /// </summary>
    public static string DeathSentence(string pFormalTitle, string pRecordedName, string pCause,
                                        string pCity, int pAge, int pSeed)
    {
        string title = (pFormalTitle ?? string.Empty).Trim();
        string name = (pRecordedName ?? string.Empty).Trim();

        string subject;
        if (title.Length == 0) subject = name.Length == 0 ? "其君" : name;
        else subject = name.Length == 0 ? title : title + name;

        bool killed = pCause == DeathCauseKilled;
        string[] verbs;
        if (killed) verbs = new[] { "遇弑", "见弑" };
        else if (pCause == DeathCauseNatural) verbs = new[] { "崩", "崩逝" };
        else verbs = new[] { "卒", "薨" };

        int seed = pSeed < 0 ? -pSeed : pSeed;
        string verb = verbs[seed % verbs.Length];

        string place = string.IsNullOrEmpty(pCity) ? string.Empty : "于" + pCity.Trim();
        string age = pAge > 0
            ? "，" + ((seed / 7) % 2 == 0 ? "享年" : "春秋") + Number(pAge)
            : string.Empty;

        return subject + place + verb + age + "。";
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
