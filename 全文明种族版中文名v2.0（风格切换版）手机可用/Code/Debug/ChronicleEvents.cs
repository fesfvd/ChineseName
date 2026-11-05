using System;
using System.Collections.Generic;
using System.Text;

namespace Chinese_Name.debug;

/// <summary>
/// 编年事件的数据层（宗正史局）。分工：
///   本类管「一条编年怎么写成文言、挂给谁、怎么去重」——纯数据与文本，不碰 UI、不碰 Harmony；
///   ChronicleFeed 管「把原版播报 WorldLogMessage 翻译成本类的调用」；
///   本纪页只排版，不再参与任何判定。
///
/// 文本在事件发生的那一刻按当时的名字与数字拼好存下（见 ReignEvent.cs 的说明），
/// 所以这里的每个 Text 方法只接收已经解析好的字符串与数字，不回查世界。
/// </summary>
internal static class ChronicleEvents
{
    /// <summary>去重只看文本前几个字：同一年同一类、开头一样，就当作同一条。</summary>
    private const int DEDUPE_HEAD = 8;

    private static readonly string[] DigitText = { "零", "一", "二", "三", "四", "五", "六", "七", "八", "九" };

    // ── 挂载与去重 ────────────────────────────────────────────────

    /// <summary>
    /// 把一条编年挂到该王国「当前在位者」名下；成功挂上返回 true。
    /// 判定沿用 LineageLedger.RecordWarOutcome 的范式：账本最后一任的 toId 必须等于
    /// kingdom.data.kingID，否则说明账本还没记到这位王，宁可不记也不要记错人。
    /// </summary>
    public static bool Register(Kingdom pKingdom, int pYear, string pKind, string pText)
    {
        ReignRecord record = CurrentRecord(pKingdom);
        if (record == null) return false;
        if (string.IsNullOrEmpty(pKind) || string.IsNullOrEmpty(pText)) return false;
        if (IsDuplicate(record, pYear, pKind, pText)) return false;
        if (record.events == null) record.events = new List<ReignEvent>();
        record.events.Add(new ReignEvent(pYear, pKind, pText));
        LineageLedger.Flush();
        return true;
    }

    /// <summary>该王国当前在位者在 pYear 这一年纪是否已有 pKind 类编年。</summary>
    public static bool HasEvent(Kingdom pKingdom, int pYear, string pKind)
    {
        ReignRecord record = CurrentRecord(pKingdom);
        if (record == null || record.events == null) return false;
        for (int i = 0; i < record.events.Count; i++)
        {
            ReignEvent entry = record.events[i];
            if (entry != null && entry.year == pYear && entry.kind == pKind) return true;
        }
        return false;
    }

    /// <summary>去重键：(王国, 年, kind, 文本前 8 字)。</summary>
    public static bool IsDuplicate(long pKingdomId, int pYear, string pKind, string pText)
    {
        KingdomLedger ledger;
        if (!LineageLedger.TryGet(pKingdomId, out ledger) || ledger == null) return false;
        if (ledger.records == null || ledger.records.Count == 0) return false;
        return IsDuplicate(ledger.records[ledger.records.Count - 1], pYear, pKind, pText);
    }

    private static bool IsDuplicate(ReignRecord pRecord, int pYear, string pKind, string pText)
    {
        if (pRecord == null || pRecord.events == null) return false;
        string head = Head(pText);
        for (int i = 0; i < pRecord.events.Count; i++)
        {
            ReignEvent entry = pRecord.events[i];
            if (entry == null) continue;
            if (entry.year != pYear || entry.kind != pKind) continue;
            if (Head(entry.text) == head) return true;
        }
        return false;
    }

    private static ReignRecord CurrentRecord(Kingdom pKingdom)
    {
        if (pKingdom == null || pKingdom.data == null) return null;
        long kingId = pKingdom.data.kingID;
        if (kingId < 0L) return null;
        KingdomLedger ledger;
        if (!LineageLedger.TryGet(pKingdom.getID(), out ledger) || ledger == null) return null;
        if (ledger.records == null || ledger.records.Count == 0) return null;
        ReignRecord record = ledger.records[ledger.records.Count - 1];
        if (record == null || record.toId != kingId) return null;
        return record;
    }

    private static string Head(string pText)
    {
        if (string.IsNullOrEmpty(pText)) return string.Empty;
        int length = Math.Min(DEDUPE_HEAD, pText.Length);
        return pText.Substring(0, length);
    }

    // ── 数字与纪年 ────────────────────────────────────────────────

    /// <summary>阿拉伯年数 → 文言纪年，如 7 → 「七年」、23 → 「二十三年」。</summary>
    public static string YearText(int pYear)
    {
        return CountText(pYear) + "年";
    }

    /// <summary>整数 → 文言数字（三百 / 一千零五 / 二十）。史书用汉字，不用阿拉伯数字。</summary>
    public static string CountText(int pCount)
    {
        if (pCount == 0) return "零";
        if (pCount < 0) return "若干";
        StringBuilder text = new StringBuilder();
        if (pCount >= 100000000)
        {
            text.Append(CountText(pCount / 100000000)).Append("亿");
            pCount %= 100000000;
            if (pCount > 0 && pCount < 1000) text.Append("零");
        }
        if (pCount >= 10000)
        {
            text.Append(CountText(pCount / 10000)).Append("万");
            pCount %= 10000;
            if (pCount > 0 && pCount < 1000) text.Append("零");
        }
        if (pCount >= 1000)
        {
            text.Append(DigitText[pCount / 1000]).Append("千");
            pCount %= 1000;
            if (pCount > 0 && pCount < 100) text.Append("零");
        }
        if (pCount >= 100)
        {
            text.Append(DigitText[pCount / 100]).Append("百");
            pCount %= 100;
            if (pCount > 0 && pCount < 10) text.Append("零");
        }
        if (pCount >= 10)
        {
            text.Append(DigitText[pCount / 10]).Append("十");
            pCount %= 10;
        }
        if (pCount > 0) text.Append(DigitText[pCount]);
        return text.ToString();
    }

    /// <summary>史书常用的约数：万余 / 千余 / 数百。数字太小则给准确数。</summary>
    public static string ApproxCountText(int pCount)
    {
        if (pCount >= 10000) return CountText(pCount / 10000) + "万余";
        if (pCount >= 1000) return CountText(pCount / 1000) + "千余";
        if (pCount >= 100) return CountText(pCount / 100) + "百余";
        return CountText(pCount);
    }

    // ── 六类文言模板 ──────────────────────────────────────────────
    // 只做句式；名物由调用方（ChronicleFeed 的映射表）按 asset 给出。

    /// <summary>灾异：「大饥，开仓赈之。」</summary>
    public static string DisasterText(string pDisaster, string pRelief)
    {
        string disaster = Clean(pDisaster, "灾");
        if (string.IsNullOrEmpty(pRelief)) return disaster + "。";
        return disaster + "，" + pRelief + "。";
    }

    /// <summary>营建：「筑城于东鄙，徙民三百。」</summary>
    public static string BuildText(string pPlace, int pMovedPeople)
    {
        string place = Clean(pPlace, string.Empty);
        string text = string.IsNullOrEmpty(place) ? "筑城" : "筑城于" + place;
        if (pMovedPeople > 0) text += "，徙民" + CountText(pMovedPeople);
        return text + "。";
    }

    /// <summary>外交：「与南越和亲，罢兵。」</summary>
    public static string DiplomacyText(string pAct, string pOther)
    {
        string act = Clean(pAct, "通好");
        string other = Clean(pOther, string.Empty);
        return string.IsNullOrEmpty(other) ? act + "。" : "与" + other + act + "。";
    }

    /// <summary>内乱：「宗室作乱，讨平之。」</summary>
    public static string RevoltText(string pAct, string pResult)
    {
        string act = Clean(pAct, "内乱");
        if (string.IsNullOrEmpty(pResult)) return act + "。";
        return act + "，" + pResult + "。";
    }

    /// <summary>法理：「立嫡孙承业为嗣。」</summary>
    public static string LawText(string pAct)
    {
        return Clean(pAct, "更定嗣位") + "。";
    }

    /// <summary>人口：「民徙者万余，城为空。」</summary>
    public static string PeopleText(string pAct, int pCount)
    {
        string act = Clean(pAct, "民徙");
        if (pCount > 0) act += ApproxCountText(pCount);
        return act + "。";
    }

    private static string Clean(string pValue, string pFallback)
    {
        if (string.IsNullOrEmpty(pValue)) return pFallback;
        return pValue.Trim();
    }
}
