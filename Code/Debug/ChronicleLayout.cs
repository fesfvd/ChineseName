using System;
using System.Collections.Generic;
using Chinese_Name.constants;

namespace Chinese_Name.debug;

/// <summary>
/// 本纪的一条呈现事件。与账本 <see cref="ReignEvent"/> 的区别只在排版：
/// <see cref="dated"/> 为假时，文本自带纪年（十年聚合句），版式层不再补年。
/// </summary>
internal sealed class ChronicleEntry
{
    public string kind = string.Empty;
    public int year;
    public int order;
    public string text = string.Empty;
    public bool dated;
}

/// <summary>
/// 本纪的事件分层与删繁（2026-11-11）：
///
///   一、卷一诸王只收「任内」事件——即位年到该任结束年（含）之间；
///   二、卷二补编只收「任外」事件——跨任战事收场、空位年、去位后的死亡；
///
/// 判定只在这一处，导出器只排版。卷一与卷二互斥，同一事件不会写两遍。
/// </summary>
internal static class ChronicleLayout
{
    /// <summary>一任的结束年：账本有 reignEndYear 用它；旧档没有时看下一任即位年；末任算到今年。</summary>
    internal static int EndYear(List<ReignRecord> pRecords, int pIndex, int pFallbackYear, bool pLegacy)
    {
        if (pRecords == null || pIndex < 0 || pIndex >= pRecords.Count) return 0;
        ReignRecord record = pRecords[pIndex];
        if (record == null) return 0;

        if (pLegacy && record.reignEndYear < 0)
            for (int i = pIndex + 1; i < pRecords.Count; i++)
                if (pRecords[i] != null && pRecords[i].year >= record.year) return pRecords[i].year;
        return record.EndYear(pFallbackYear);
    }

    internal static List<ReignEvent> KingEvents(ReignRecord pRecord, int pEndYear, HashSet<ReignEvent> covered = null,
        bool country = false)
    {
        List<ReignEvent> events = LineageReport.ChronicleEventsFor(pRecord, pEndYear);
        events.RemoveAll(entry => covered?.Contains(entry) == true || !KeepInBook(pRecord, entry)
            || country && entry.kind == ReignEvent.PLOT && !ReignTag.Has(entry.tag, ReignTag.NewReligion | ReignTag.ChangeReligion
                | ReignTag.NewCulture | ReignTag.NewLanguage));
        var edicts = new Dictionary<string, (int first, int count)>();
        var edictYears = new Dictionary<int, List<string>>();
        for (int index = 0; index < events.Count; index++)
        {
            ReignEvent entry = events[index];
            if (entry.kind != ReignEvent.PLOT || entry.year <= 0 || IsOutside(entry, pRecord, pEndYear)) continue;
            if (entry.text != "王改国俗。" && entry.text != "王改国音。" && entry.text != "王改国教。") continue;
            if (edicts.TryGetValue(entry.text, out var prior))
            {
                events[index] = null;
                edicts[entry.text] = (prior.first, prior.count + 1);
            }
            else
            {
                edicts.Add(entry.text, (index, 1));
                if (!edictYears.TryGetValue(entry.year, out var year)) edictYears.Add(entry.year, year = new List<string>());
                year.Add(entry.text);
            }
        }
        foreach (List<string> year in edictYears.Values)
        {
            int position = edicts[year[0]].first;
            ReignEvent first = events[position];
            if (year.Count == 1 && edicts[year[0]].count == 1) continue;
            int tags = 0;
            var acts = new List<string>();
            string later = string.Empty;
            foreach (string wording in year)
            {
                var group = edicts[wording];
                tags |= events[group.first].tag;
                events[group.first] = null;
                acts.Add(wording.Substring(1).TrimEnd('。'));
                string subject = wording == "王改国俗。" ? "俗" : wording == "王改国教。" ? "教" : "音";
                if (group.count > 1) later += (group.count == 2 ? "其后又更其" : "其后数更其") + subject + "。";
            }
            events[position] = new ReignEvent(first.year, first.kind, "王" + string.Join("，", acts) + "。" + later, tags);
        }
        if (edicts.Count > 0) events.RemoveAll(entry => entry == null);
        return events;
    }

    private static bool KeepInBook(ReignRecord record, ReignEvent entry)
    {
        if (string.IsNullOrWhiteSpace(entry.text)) return false;
        if (entry.year == record.year && record.fromId < 0 && !record.IsRebelLeader && !record.restored
            && (entry.text == record.realm + "开国。" || entry.text == record.realm + "建国。")) return false;
        if (entry.kind == ReignEvent.BUILD) return CityWork(entry);
        if (entry.kind == ReignEvent.DIVISION && entry.text.Contains("出为小宗，别族曰")) return false;
        if (entry.kind == ReignEvent.LAW)
        {
            if (entry.text == "王为宗子。") return false;
            if (entry.year == record.year && entry.text.EndsWith("为公族。", StringComparison.Ordinal)
                && (record.fromId < 0 || record.accessionKind == AccessionKinds.DynastyFounded)) return false;
        }
        if (entry.kind == ReignEvent.PLOT && (entry.text == "王合盟。" || entry.text == "王结盟。"
            || entry.text == "王绝盟。" || entry.text == "王兴兵。" || entry.text == "王罢兵。")) return false;
        return entry.kind != ReignEvent.TERRITORY || !entry.text.Contains("→");
    }

    internal static string BookWording(ReignEvent entry)
    {
        string text = entry.text ?? string.Empty;
        if (entry.kind == ReignEvent.WAR && text.StartsWith("王帅师伐", StringComparison.Ordinal))
            return "伐" + text.Substring("王帅师伐".Length);
        return text;
    }

    internal static List<ChronicleEntry> ReignEntries(ReignRecord pRecord, int pEndYear, bool pAnnals = false,
                                                     HashSet<ReignEvent> covered = null)
    {
        List<ReignEvent> kept = new List<ReignEvent>();
        List<int> orders = new List<int>();
        if (pRecord == null) return new List<ChronicleEntry>();

        List<ReignEvent> events = pAnnals ? LineageReport.ChronicleEventsFor(pRecord, pEndYear) : KingEvents(pRecord, pEndYear, covered);
        for (int i = 0; i < events.Count; i++)
        {
            ReignEvent entry = events[i];
            if (entry == null || entry.year <= 0) continue;
            if (IsOutside(entry, pRecord, pEndYear)) continue;
            kept.Add(entry);
            orders.Add(i);
        }
        return Arrange(kept, orders, pAnnals);
    }

    /// <summary>卷二：所有任外事件（跨任收场 / 空位年 / 去位后死亡），按绝对年排。</summary>
    internal static List<ChronicleEntry> SupplementEntries(List<ReignRecord> pRecords,
                                                           int pFallbackYear, bool pLegacy, HashSet<ReignEvent> pTold = null,
                                                           bool pAnnals = false)
    {
        List<ReignEvent> outside = new List<ReignEvent>();
        List<int> orders = new List<int>();
        if (pRecords == null) return new List<ChronicleEntry>();

        List<RecordEvents> all = new List<RecordEvents>(pRecords.Count);
        HashSet<string> inReign = new HashSet<string>();

        // 先收卷一的事件键：复辟者的死亡句会被 FreezeHistoricalDeath 写进每一任，
        // 若其中一任在任内，卷二就不再收同一句（同一事件只写一次）。
        for (int i = 0; i < pRecords.Count; i++)
        {
            ReignRecord record = pRecords[i];
            if (record == null) continue;

            int end = EndYear(pRecords, i, pFallbackYear, pLegacy);
            List<ReignEvent> events = LineageReport.ChronicleEventsFor(record, pFallbackYear);
            all.Add(new RecordEvents { record = record, end = end, events = events });

            for (int k = 0; k < events.Count; k++)
            {
                ReignEvent entry = events[k];
                if (entry == null || entry.year <= 0) continue;
                if (!IsOutside(entry, record, end)) inReign.Add(EventKey(entry));
            }
        }

        HashSet<string> seenOutside = new HashSet<string>();
        int order = 0;
        for (int i = 0; i < all.Count; i++)
        {
            RecordEvents bundle = all[i];
            for (int k = 0; k < bundle.events.Count; k++)
            {
                ReignEvent entry = bundle.events[k];
                if (entry == null || entry.year <= 0) continue;
                if (!IsOutside(entry, bundle.record, bundle.end) || pTold?.Contains(entry) == true) continue;
                if (!pAnnals && !KeepInBook(bundle.record, entry)) continue;

                string key = EventKey(entry);
                if (inReign.Contains(key) || !seenOutside.Add(key)) continue;
                outside.Add(entry);
                orders.Add(order++);
            }
        }
        return Arrange(outside, orders, pAnnals);
    }

    private sealed class RecordEvents
    {
        public ReignRecord record;
        public int end;
        public List<ReignEvent> events;
    }

    private static string EventKey(ReignEvent pEvent)
    {
        return pEvent.year + "|" + (pEvent.text ?? string.Empty);
    }

    /// <summary>任外：早于即位年，或晚于该任结束年。缺即位年/结束年时不妄判。</summary>
    private static bool IsOutside(ReignEvent pEvent, ReignRecord pRecord, int pEndYear)
    {
        if (pEvent == null || pEvent.year <= 0) return false;
        if (pRecord.year > 0 && pEvent.year < pRecord.year) return true;
        return pEndYear > 0 && pEvent.year > pEndYear;
    }

    /// <summary>普通营建：新城、迁都、神庙以外的 build 事件。</summary>
    private static bool IsOrdinaryBuild(ReignEvent pEvent)
    {
        if (pEvent == null || pEvent.kind != ReignEvent.BUILD) return false;
        if (CityWork(pEvent)) return false;
        if (ReignTag.BuildTypeOf(pEvent.tag) == ReignTag.BuildTypeTemple) return false;

        // 旧档 build 事件没有标签（tag=0）：只按我们自己的模板前缀认新城/神庙，
        // 不做通用中文解析。新档写入时已带位标，不走这里。
        if (pEvent.tag != 0) return true;
        string text = pEvent.text ?? string.Empty;
        return text.IndexOf("神庙", StringComparison.Ordinal) < 0;
    }

    /// <summary>旧档新城句的窄识别：只认 BuildText 的三种模板，不猜别的城名句。</summary>
    private static bool CityWork(ReignEvent entry)
    {
        if (entry.tag != 0) return ReignTag.Has(entry.tag, ReignTag.NewCity | ReignTag.MoveCapital);
        string pText = entry.text;
        if (string.IsNullOrEmpty(pText)) return false;
        return pText.Contains("迁都") || pText.Contains("徙都") || pText.Contains("筑新城") || pText.Contains("作新城")
            || pText.Contains("筑") && pText.EndsWith("城。", StringComparison.Ordinal) && !pText.Contains("起");
    }

    /// <summary>把事件排成呈现条目：普通营建先抽出按十年聚合，其余原样按年排。</summary>
    private static List<ChronicleEntry> Arrange(List<ReignEvent> pEvents, List<int> pOrders, bool pAnnals)
    {
        List<ChronicleEntry> entries = new List<ChronicleEntry>();
        List<ReignEvent> ordinary = new List<ReignEvent>();
        List<int> ordinaryOrders = new List<int>();

        for (int i = 0; i < pEvents.Count; i++)
        {
            ReignEvent entry = pEvents[i];
            if (pAnnals && IsOrdinaryBuild(entry))
            {
                ordinary.Add(entry);
                ordinaryOrders.Add(pOrders[i]);
                continue;
            }

            entries.Add(new ChronicleEntry
            {
                kind = entry.kind,
                year = entry.year,
                order = pOrders[i],
                text = pAnnals ? entry.text : BookWording(entry),
                dated = true
            });
        }

        AddAggregatedBuilds(entries, ordinary, ordinaryOrders);
        entries.Sort(Compare);
        return entries;
    }

    private static void AddAggregatedBuilds(List<ChronicleEntry> pEntries,
                                            List<ReignEvent> pBuilds, List<int> pOrders)
    {
        int index = 0;
        while (index < pBuilds.Count)
        {
            int bucket = pBuilds[index].year / 10;
            int end = index + 1;
            while (end < pBuilds.Count && pBuilds[end].year / 10 == bucket) end++;

            if (end - index == 1)
            {
                pEntries.Add(new ChronicleEntry
                {
                    year = pBuilds[index].year,
                    order = pOrders[index],
                    text = pBuilds[index].text,
                    dated = true
                });
            }
            else
            {
                // 聚合句以桶末年为序：先读逐年事，再读这十年的总账。
                pEntries.Add(new ChronicleEntry
                {
                    year = pBuilds[end - 1].year,
                    order = pOrders[end - 1],
                    text = AggregateText(pBuilds, index, end),
                    dated = false
                });
            }
            index = end;
        }
    }

    /// <summary>
    /// 十年营建总账：「二十三年至二十九年，起货栈三所、码头二座。」
    /// 数量用汉字（CHRONICLE_STYLE §五）；未分类的旧营建只报总数，不硬猜建筑名。
    /// </summary>
    private static string AggregateText(List<ReignEvent> pBuilds, int pFrom, int pTo)
    {
        int max = ReignTag.BuildTypeStockpile;
        int[] counts = new int[max + 1];
        int unknown = 0;
        for (int i = pFrom; i < pTo; i++)
        {
            int type = ReignTag.BuildTypeOf(pBuilds[i].tag);
            if (type > 0 && type <= max) counts[type]++;
            else unknown++;
        }

        List<string> parts = new List<string>();
        for (int type = 1; type <= max; type++)
        {
            if (counts[type] <= 0) continue;
            parts.Add(ChronicleEvents.BuildingName(type)
                + ChronicleEvents.CountText(counts[type]) + ChronicleEvents.BuildingUnit(type));
        }

        string body;
        if (parts.Count > 0)
        {
            body = "起" + string.Join("、", parts.ToArray());
            if (unknown > 0) body += "，营建凡" + ChronicleEvents.CountText(unknown) + "所";
        }
        else
        {
            body = "营建凡" + ChronicleEvents.CountText(unknown) + "所";
        }

        int first = pBuilds[pFrom].year;
        int last = pBuilds[pTo - 1].year;
        string date = first == last
            ? ChronicleEvents.YearText(first)
            : ChronicleEvents.YearText(first) + "至" + ChronicleEvents.YearText(last);
        return date + "，" + body + "。";
    }

    private static int Compare(ChronicleEntry pLeft, ChronicleEntry pRight)
    {
        int result = pLeft.year.CompareTo(pRight.year);
        if (result != 0) return result;
        return pLeft.order.CompareTo(pRight.order);
    }
}
