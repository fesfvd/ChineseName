using System;
using System.Collections.Generic;
using System.Text;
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
    internal string text = string.Empty;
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

    // 同年内的叙述次序：先立国分裂，再改朝，再战事，最后亡国。
    internal const int RankFounded = 0;
    internal const int RankSplit = 1;
    internal const int RankDynasty = 2;
    internal const int RankWarStart = 3;
    internal const int RankWarEnd = 4;
    internal const int RankEnded = 5;

    /// <summary>按账本现算一本世界全史。无事件时返回空书（sections 为空、itemCount=0）。</summary>
    internal static WorldChronicleBook Build()
    {
        List<WorldChronicleEntry> entries = new List<WorldChronicleEntry>();

        // 先扫一遍裂国：子国的 Founded 写在 SplitFrom 之前，单遍处理会先把「子国立国」
        // 收进去，再看见同年同国的 SplitFrom，一件事就多出一条。
        List<CountryEvent> events = new List<CountryEvent>();
        HashSet<string> splitChildren = new HashSet<string>(StringComparer.Ordinal);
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
            }
        }

        for (int i = 0; i < events.Count; i++)
        {
            AddCountryEntry(entries, events[i], splitChildren);
        }

        AddWarEntries(entries);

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
                section = new WorldChronicleSection { year = entry.year, title = ChronicleText.Year(entry.year) };
                book.sections.Add(section);
            }
            section.entries.Add(entry);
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
        // 同档用正文 Ordinal 定序：账本是插入序，重开/重算要拿到同一本书（§零.4 稳定性）。
        return string.CompareOrdinal(pLeft.text, pRight.text);
    }

    private static void AddCountryEntry(List<WorldChronicleEntry> pEntries, CountryEvent pEvent,
                                        HashSet<string> pSplitChildren)
    {
        if (pEvent == null || pEvent.year <= 0) return;

        switch (pEvent.kind)
        {
            case CountryEventKind.Founded:
                // 裂国子国同年已有 SplitFrom，不再写「子国立国」。
                if (pSplitChildren.Contains(SplitKey(pEvent.year, pEvent.kingdomId))) return;
                Add(pEntries, pEvent.year, RankFounded, FoundedText(pEvent));
                return;

            case CountryEventKind.SplitFrom:
                Add(pEntries, pEvent.year, RankSplit, SplitText(pEvent));
                return;

            case CountryEventKind.DynastyChanged:
                Add(pEntries, pEvent.year, RankDynasty, DynastyText(pEvent));
                return;

            case CountryEventKind.Ended:
                // 只有国除才是「亡国」；DynastyFall 是前朝之亡、国家不亡，且与 DynastyChanged 重复。
                CountryRecord ended;
                if (!LineageLedger.TryGetCountry(pEvent.kingdomId, out ended) || ended == null) return;
                if (ended.EndKind() != CountryEndKind.Removed) return;
                Add(pEntries, pEvent.year, RankEnded, EndedText(pEvent, ended));
                return;
        }
        // SplitOff / Renamed / CityLost / CityTaken / Note 一律不进全史。
    }

    private static void AddWarEntries(List<WorldChronicleEntry> pEntries)
    {
        IReadOnlyList<WarRecord> wars = LineageLedger.Wars();
        for (int i = 0; i < wars.Count; i++)
        {
            WarRecord war = wars[i];
            if (war == null) continue;

            if (war.startYear > 0 && !war.startUnknown)
            {
                Add(pEntries, war.startYear, RankWarStart, WarStartText(war));
            }

            // 起年失载不影响收场：有真实结束年就写一条，但不补假的开战年。
            if (war.ended && war.endYear > 0)
            {
                Add(pEntries, war.endYear, RankWarEnd, WarEndText(war));
            }
        }
    }

    private static void Add(List<WorldChronicleEntry> pEntries, int pYear, int pRank, string pText)
    {
        if (string.IsNullOrEmpty(pText)) return;
        pEntries.Add(new WorldChronicleEntry { year = pYear, rank = pRank, text = pText });
    }

    private static string FoundedText(CountryEvent pEvent)
    {
        string name = EventName(pEvent);
        return name.Length == 0 ? string.Empty : name + "立国。";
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
        return subject + "改国号为" + ChronicleText.Quoted(realm) + "。";
    }

    private static string EndedText(CountryEvent pEvent, CountryRecord pRecord)
    {
        string name = EventName(pEvent);
        if (name.Length == 0) return string.Empty;

        string king = Trim(pRecord.lastKingName);
        return name + "亡" + (king.Length == 0 ? "。" : "，末王" + king + "。");
    }

    private static string WarStartText(WarRecord pWar)
    {
        string attacker = WarSide(pWar.attackerName, pWar.attackerKingdomId);
        string defender = WarSide(pWar.defenderName, pWar.defenderKingdomId);
        string title = WarTitle(pWar);
        return title.Length == 0
            ? attacker + "伐" + defender + "。"
            : attacker + "伐" + defender + "，役曰" + title + "。";
    }

    private static string WarEndText(WarRecord pWar)
    {
        string attacker = WarSide(pWar.attackerName, pWar.attackerKingdomId);
        string defender = WarSide(pWar.defenderName, pWar.defenderKingdomId);
        string title = WarTitle(pWar);
        string subject = title.Length == 0 ? attacker + "伐" + defender : title;

        string outcome;
        switch (pWar.winner)
        {
            case LineageLedger.WAR_WINNER_ATTACKERS:
                outcome = attacker + "克之";
                break;
            case LineageLedger.WAR_WINNER_DEFENDERS:
                outcome = defender + "却敌";
                break;
            case LineageLedger.WAR_WINNER_PEACE:
                outcome = "罢兵";
                break;
            default:
                outcome = "未分胜负";
                break;
        }

        string text = subject + "罢，" + outcome + "。";
        // 双方伤亡都可考、且确实有人死亡时才写；人口/伤亡用阿拉伯数字（§五）。
        if (pWar.deadAttackers >= 0 && pWar.deadDefenders >= 0)
        {
            int dead = pWar.deadAttackers + pWar.deadDefenders;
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
