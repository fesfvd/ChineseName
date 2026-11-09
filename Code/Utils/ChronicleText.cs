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
        text.Append("第 ").Append(Number(pDynastyIndex)).Append(" 朝　");
        text.Append("国 ").Append(string.IsNullOrEmpty(pRealm) ? FallbackRealm : pRealm);
        text.Append("　氏 ").Append(string.IsNullOrEmpty(pSurname) ? "—" : pSurname);
        text.Append("　世 ").Append(pGenerations > 0 ? Number(pGenerations) : "—");
        text.Append("　主 ").Append(pRulers > 0 ? Number(pRulers) : "—");
        text.Append("　本朝 ").Append(pYears > 0 ? Number(pYears) : "元").Append(" 年");
        text.Append("　城 ").Append(pCities >= 0 ? Number(pCities) : "—");
        text.Append("　民 ").Append(pPeople >= 0 ? Number(pPeople) : "—");
        return text.ToString();
    }

    /// <summary>全史统计：历几朝、共几主、国祚几年。城/民只属于本朝，不放进全史行。</summary>
    public static string AllStats(int pDynasties, int pRulers, int pYears)
    {
        StringBuilder text = new StringBuilder();
        text.Append("历 ").Append(pDynasties > 0 ? Number(pDynasties) : "—").Append(" 朝");
        text.Append("　主 ").Append(pRulers > 0 ? Number(pRulers) : "—");
        text.Append("　年 ").Append(pYears > 0 ? Number(pYears) : "—");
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
    /// 第三人称称谓：国号 + 谥号 + 王（Regnal），不用庙号（D106）。
    ///
    /// 史书里「汉武帝」「唐太宗」「宋太祖」用的都是**国号**，不是国名，所以这里原样返回
    /// Regnal，不再把国号前缀替换成国名——那样会得到「陈帝国武成王」这种一句话两个名字的句子。
    /// Regnal 为空时退回「国号 + 王」；国号也缺时退回「国名 + 王」，最后才留空由调用方写姓名。
    /// </summary>
    public static string WorldTitle(string pRegnal, string pKingdomName, string pRealm)
    {
        string regnal = (pRegnal ?? string.Empty).Trim();
        if (regnal.Length > 0) return regnal;

        string realm = RealmOf(pRealm);
        if (realm.Length > 0) return realm + "王";

        string country = RealmOf(pKingdomName);
        return country.Length == 0 ? string.Empty : country + "王";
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

    /// <summary>
    /// 死亡播报（Q47 / D108）：只换句法与用字，不改事实。
    ///
    /// 主语是政权而非凶手：他杀一律写成「为{某国}兵（姓名）所杀/所弑」，
    /// 战殁优先写战名（「殁于某役」），凶手姓名只是限定语。
    /// 缺项整段省略：没城不写「于」，没年不写「享年」，没国名不硬凑。
    /// 候选句按现场可证的事实生成，再用稳定种子在类内挑一句——不猜、不填占位。
    /// </summary>
    public static string DeathSentence(string pFormalTitle, string pRecordedName, DeathFact pFact,
                                       string pCity, int pAge, int pSeed)
    {
        string subject = Subject(pFormalTitle, pRecordedName);
        string city = (pCity ?? string.Empty).Trim();
        string force = (pFact.force ?? string.Empty).Trim();
        string killer = (pFact.killer ?? string.Empty).Trim();
        string war = (pFact.war ?? string.Empty).Trim();

        string place = city.Length == 0 ? string.Empty : "于" + city;
        string host = city.Length == 0 ? string.Empty : "于行在" + city;
        // 年龄口径统一「享年」（文风 §四）：死法可以换几副笔墨，「享年」「春秋」并用
        // 会让读者以为两处是两个不同的数，且古代「春秋」多指年岁而非寿数。
        string age = pAge > 0 ? "，享年" + Number(pAge) : string.Empty;

        string[] options = new string[4];
        int count = 0;

        switch (pFact.cause)
        {
            case DeathCauseBattle:
                if (war.Length > 0) options[count++] = subject + "殁于" + war + "之役" + age + "。";
                if (force.Length > 0)
                    options[count++] = subject + "殁于阵，为" + force + "兵所斫" + age + "。";
                options[count++] = subject + "殁于王事" + age + "。";
                break;

            case DeathCauseRaid:
                if (force.Length > 0)
                {
                    if (killer.Length > 0)
                        options[count++] = subject + "为" + force + "兵" + killer + "所害" + age + "。";
                    options[count++] = subject + "为" + force + "兵所杀" + age + "。";
                }
                else
                {
                    options[count++] = subject + "为乱兵所害" + age + "。";
                    options[count++] = subject + "殁于道" + age + "。";
                }
                break;

            case DeathCauseSlain:
                if (force.Length > 0 && killer.Length > 0)
                    options[count++] = subject + "为" + force + "兵" + killer + "所弑" + age + "。";
                if (killer.Length > 0)
                    options[count++] = subject + "为帐下" + killer + "所弑" + age + "。";
                options[count++] = subject + "遇弑" + place + age + "。";
                options[count++] = subject + "见弑" + place + age + "。";
                break;

            case DeathCauseBeast:
                options[count++] = subject + "为猛兽所害" + age + "。";
                options[count++] = subject + "殁于野兽" + age + "。";
                break;

            case DeathCausePlague:
                options[count++] = subject + "遇疫，崩" + place + age + "。";
                options[count++] = subject + "寝疾，以疫崩" + age + "。";
                break;

            case DeathCauseNatural:
                if (pFact.away && host.Length > 0)
                {
                    options[count++] = subject + "崩" + host + age + "。";
                    options[count++] = subject + "崩" + place + age + "。";
                    break;
                }
                options[count++] = subject + "崩" + place + age + "。";
                options[count++] = subject + "崩逝" + place + age + "。";
                options[count++] = subject + "奄弃群臣" + age + "。";
                break;

            default:
                options[count++] = subject + "卒" + age + "。";
                options[count++] = subject + "薨" + place + age + "。";
                break;
        }

        if (count == 0) return subject + "卒" + age + "。";

        int seed = pSeed < 0 ? -pSeed : pSeed;
        return options[seed % count];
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

    /// <summary>世系行/目录用的短死因词；未记录返回空，由调用方决定写「卒」还是「去位」。</summary>
    public static string DeathCauseWord(string pCause)
    {
        switch (pCause)
        {
            case DeathCauseSlain: return "遇弑";
            case DeathCauseBattle: return "殁于阵";
            case DeathCauseRaid: return "为兵所害";
            case DeathCauseBeast: return "为兽所害";
            case DeathCausePlague: return "遇疫";
            case DeathCauseNatural: return "崩";
            case DeathCauseUnknown: return "卒";
            default: return string.Empty;
        }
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
