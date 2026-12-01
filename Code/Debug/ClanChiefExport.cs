using System;
using System.Collections.Generic;
using System.Text;

namespace Chinese_Name.debug;

/// <summary>
/// 「氏族宗子表」导出（D162）：把 <see cref="ClanChiefArchive"/> 的任期摊成可读文本。
///
/// 为什么单独一件而不是塞进国史/本纪：宗子属于族，不属于国。一国之下可有数十族，
/// 一国灭亡也不代表它治下的族都断了；按国分文件会把同一族的任期切碎。
/// 所以一件总表、按族分节，存续族在前（按峰值规模），已亡族在后（按终年倒序）。
///
/// 族档缺失但任期还在的族单独列在文末：任期是「谁掌过这个族」的唯一记录，
/// 不能因为缺一份族档就不导出。
/// </summary>
internal static class ClanChiefExport
{
    internal static string Build()
    {
        StringBuilder text = new StringBuilder(8192);
        text.Append("氏族宗子表\n");
        text.Append("体例：一任一行，年份为游戏纪年；「至今」表示该任仍在位；「摄理」为宗祧空位时的代掌。\n");

        List<ClanRecord> clans = SortedClans();
        HashSet<long> known = new HashSet<long>();
        int living = 0;
        for (int i = 0; i < clans.Count; i++)
        {
            ClanRecord record = clans[i];
            if (record == null) continue;
            known.Add(record.clanId);
            if (!record.ended) living++;
        }

        List<long> orphans = OrphanClans(known);

        text.Append("世界：第 ").Append(Date.getCurrentYear()).Append(" 年　氏族 ")
            .Append(known.Count).Append("（存续 ").Append(living)
            .Append(" · 已亡 ").Append(known.Count - living).Append("）");
        if (orphans.Count > 0) text.Append("　未归档 ").Append(orphans.Count);
        text.Append("　任期 ").Append(ClanChiefArchive.TermCount).Append('\n');

        if (clans.Count == 0 && orphans.Count == 0)
        {
            text.Append("\n（账本里还没有氏族档案）\n");
            return text.ToString();
        }

        for (int i = 0; i < clans.Count; i++)
        {
            ClanRecord record = clans[i];
            if (record == null) continue;
            try
            {
                AppendClan(text, record);
            }
            catch (Exception e)
            {
                // 一族写不出来只丢这一节：整档导出不能让一条脏档案中断。
                text.Append("\n■ ").Append(ClanLabel(record)).Append("（本节生成失败：")
                    .Append(e.Message).Append("）\n");
            }
        }

        AppendOrphans(text, orphans);
        return text.ToString();
    }

    /// <summary>单族阅读篇与总表共用排版；只有任期的孤档也保留逐任原文。</summary>
    internal static string BuildClan(ClanRecord pRecord, long pClanId)
    {
        StringBuilder text = new StringBuilder();
        if (pRecord != null) AppendClan(text, pRecord);
        else
        {
            AppendOrphans(text, new List<long> { pClanId });
            AppendTerms(text, ClanChiefArchive.Terms(pClanId));
        }
        return text.ToString();
    }

    private static void AppendClan(StringBuilder pText, ClanRecord pRecord)
    {
        IReadOnlyList<ClanChiefTerm> terms = ClanChiefArchive.Terms(pRecord.clanId);

        pText.Append("\n■ ").Append(ClanLabel(pRecord)).Append(" #").Append(pRecord.clanId)
            .Append("　").Append(pRecord.ended ? "已亡" : "存续");

        if (!string.IsNullOrEmpty(pRecord.founderName))
            pText.Append("　始祖 ").Append(pRecord.founderName);
        if (pRecord.foundedKnown)
            pText.Append("　立族 第 ").Append(pRecord.foundedYear).Append(" 年");
        else if (pRecord.firstSeenYear > 0)
            pText.Append("　始见 第 ").Append(pRecord.firstSeenYear).Append(" 年");
        if (pRecord.ended) pText.Append("　终 第 ").Append(pRecord.endedYear).Append(" 年");
        pText.Append("　宗子 ").Append(CountChiefs(terms)).Append(" 任\n");

        AppendTerms(pText, terms);
    }

    private static void AppendTerms(StringBuilder pText, IReadOnlyList<ClanChiefTerm> terms)
    {
        if (terms.Count == 0)
        {
            pText.Append("　（旧档未留下宗子记录）\n");
            return;
        }

        int ordinal = 0;
        for (int i = 0; i < terms.Count; i++)
        {
            ClanChiefTerm term = terms[i];
            if (term == null) continue;

            bool acting = string.Equals(term.accession, "摄理", StringComparison.Ordinal);
            pText.Append("　");
            if (acting)
            {
                pText.Append("摄理　");
            }
            else
            {
                ordinal++;
                pText.Append(ordinal).Append(". ");
            }

            pText.Append(string.IsNullOrEmpty(term.chiefName) ? "名未载" : term.chiefName);
            pText.Append("\t第 ").Append(term.startYear).Append(" 年 – ");
            if (term.Open) pText.Append("至今");
            else pText.Append("第 ").Append(term.endYear).Append(" 年");

            if (!string.IsNullOrEmpty(term.relation)) pText.Append("\t").Append(term.relation);
            if (!string.IsNullOrEmpty(term.endReason) && term.endReason != "交接"
                && term.endReason != "旧档" && term.endReason != "转正")
                pText.Append("\t").Append(term.endReason);
            pText.Append('\n');
        }
    }

    private static int CountChiefs(IReadOnlyList<ClanChiefTerm> pTerms)
    {
        int count = 0;
        for (int i = 0; i < pTerms.Count; i++)
        {
            ClanChiefTerm term = pTerms[i];
            if (term == null) continue;
            if (!string.Equals(term.accession, "摄理", StringComparison.Ordinal)) count++;
        }
        return count;
    }

    /// <summary>有任期、却没有族档的族，按首次出现顺序。</summary>
    private static List<long> OrphanClans(HashSet<long> pKnown)
    {
        List<long> order = new List<long>();
        IReadOnlyList<ClanChiefTerm> all = ClanChiefArchive.All();
        for (int i = 0; i < all.Count; i++)
        {
            ClanChiefTerm term = all[i];
            if (term == null || pKnown.Contains(term.clanId)) continue;
            if (!order.Contains(term.clanId)) order.Add(term.clanId);
        }
        return order;
    }

    private static void AppendOrphans(StringBuilder pText, List<long> pOrphans)
    {
        if (pOrphans == null || pOrphans.Count == 0) return;

        pText.Append("\n■ 未归档氏族（族档缺失，仅存宗子任期）\n");
        for (int i = 0; i < pOrphans.Count; i++)
        {
            long clanId = pOrphans[i];
            IReadOnlyList<ClanChiefTerm> terms = ClanChiefArchive.Terms(clanId);
            string name = string.Empty;
            int first = int.MaxValue;
            int last = 0;
            for (int k = 0; k < terms.Count; k++)
            {
                ClanChiefTerm term = terms[k];
                if (term == null) continue;
                if (!string.IsNullOrEmpty(term.clanName)) name = term.clanName;
                if (term.startYear < first) first = term.startYear;
                int end = term.Open ? Date.getCurrentYear() : term.endYear;
                if (end > last) last = end;
            }
            if (first == int.MaxValue) first = 0;

            pText.Append("　").Append(string.IsNullOrEmpty(name) ? "族名未载" : name)
                .Append(" #").Append(clanId)
                .Append("\t宗子 ").Append(CountChiefs(terms)).Append(" 任")
                .Append("\t第 ").Append(first).Append(" – ").Append(last).Append(" 年\n");
        }
    }

    /// <summary>存续在前（峰值规模降序），已亡在后（终年降序），同规模按 id 稳定。</summary>
    private static List<ClanRecord> SortedClans()
    {
        List<ClanRecord> clans = new List<ClanRecord>(LineageLedger.Clans());
        clans.Sort(delegate(ClanRecord a, ClanRecord b)
        {
            if (a == null) return b == null ? 0 : 1;
            if (b == null) return -1;
            if (a.ended != b.ended) return a.ended ? 1 : -1;
            if (a.ended)
            {
                int byEnd = b.endedYear.CompareTo(a.endedYear);
                if (byEnd != 0) return byEnd;
            }
            else
            {
                int byPeak = b.peakSize.CompareTo(a.peakSize);
                if (byPeak != 0) return byPeak;
            }
            return a.clanId.CompareTo(b.clanId);
        });
        return clans;
    }

    private static string ClanLabel(ClanRecord pRecord)
    {
        string name = pRecord.Name();
        return string.IsNullOrEmpty(name) ? "族名未载" : name;
    }
}
