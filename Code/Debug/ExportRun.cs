using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Chinese_Name.debug;

/// <summary>
/// 整档导出（D110）：把账本里能成文的数据一次铺出来，装进 <see cref="ExportCenter"/> 的分类目录。
///
/// 覆盖范围：世界总览、每国每朝国史、每国本纪、存续国的传承核查、四张数据表、原始账本快照（当前内存态）。
/// 一国失败只丢这一国：导出一百多个文件时，不能让某个脏档案把整次导出打断。
/// 只读账本，不依赖活 Kingdom（传承核查除外，它本来就要取皇家氏族与现任王）。
/// </summary>
internal static class ExportRun
{
    /// <summary>导出全部。返回根目录与文件数；根目录解析不到时返回 false。</summary>
    internal static bool ExportAll(out string pRoot, out int pFiles)
    {
        pRoot = null;
        pFiles = 0;
        // 先开动作再判根：Root() 会建本动作的时间戳目录，反序会先建出一个被丢弃的空目录。
        ExportCenter.BeginRun();
        if (ExportCenter.Root() == null) return false;

        int year = Date.getCurrentYear();
        int files = 0;

        try
        {
            files += Write(ExportCenter.Kind.Overview,
                ExportCenter.FileName("世界总览", year, "txt"), ExportTables.Overview(year));
            // 世界全史用与窗内同一本书（D142）：空书写占位句，玩家能看出「确实没有大事」而不是文件缺失。
            files += Write(ExportCenter.Kind.World,
                ExportCenter.FileName("世界全史", year, "txt"), WorldChronicleText());
            files += ExportCountries(year);
            files += Write(ExportCenter.Kind.Tables,
                ExportCenter.FileName("政体表", year, "csv"), ExportTables.PolitiesCsv());
            files += Write(ExportCenter.Kind.Tables,
                ExportCenter.FileName("君主表", year, "csv"), ExportTables.ReignsCsv());
            files += Write(ExportCenter.Kind.Tables,
                ExportCenter.FileName("战事表", year, "csv"), ExportTables.WarsCsv());
            files += Write(ExportCenter.Kind.Tables,
                ExportCenter.FileName("国家事件表", year, "csv"), ExportTables.CountryEventsCsv());
            files += ExportRaw();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 整档导出中断：" + e);
        }

        pRoot = ExportCenter.EndRun(WorldLabel());
        pFiles = files;
        return pRoot != null;
    }

    private static int ExportCountries(int pYear)
    {
        List<CountryRecord> countries = ExportTables.SortedCountries();
        int files = 0;

        for (int i = 0; i < countries.Count; i++)
        {
            CountryRecord record = countries[i];
            if (record == null) continue;

            long id = record.kingdomId;
            string country = CountryLabel(record);

            try
            {
                List<PolityView> polities = LineageLedger.PolitiesOf(id);
                for (int k = 0; k < polities.Count; k++)
                {
                    PolityView polity = polities[k];
                    string name = string.IsNullOrEmpty(polity.name) ? country : polity.name;
                    // 一国多朝时文件名带朝次：同国两朝的国史不能互相覆盖。
                    string title = polities.Count > 1 ? name + "（第" + polity.index + "朝）" : name;

                    files += Write(ExportCenter.Kind.History,
                        ExportCenter.FileName("国史_" + title, pYear, "txt"),
                        ChronicleExport.BuildCountryHistory(id, false, polity.index));
                }

                // 本纪只对「有继位流水」的国家出；只有档案没有流水的国家不写空本纪。
                KingdomLedger ledger;
                if (LineageLedger.TryGet(id, out ledger) && ledger != null)
                {
                    files += Write(ExportCenter.Kind.Chronicle,
                        ExportCenter.FileName("本纪_" + country, pYear, "txt"),
                        ChronicleExport.BuildPlainText(id));
                }

                Kingdom live = LiveKingdom(id);
                if (live != null)
                {
                    // 传承核查自己会走导出中心落盘；这里只数它是否成功。
                    if (!string.IsNullOrEmpty(LineageReport.Export(live, DynastyScope.Current))) files++;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CN_Lineage] 导出「" + country + "」失败，跳过该国：" + e.Message);
            }
        }

        return files;
    }

    /// <summary>
    /// 原始账本快照：序列化**当前内存账本**写入导出目录，不再复制存档目录的文件——
    /// 存档文件只反映上次存档那一刻，导出要的是此刻的画面（中途未存档的进度也在）。
    /// </summary>
    private static int ExportRaw()
    {
        string path;
        return ExportCenter.Write(ExportCenter.Kind.Raw, LineageLedger.FILE_NAME,
            LineageLedger.SnapshotJson(), out path) == null
            ? 0
            : 1;
    }

    /// <summary>世界全史正文：只读账本，与 <see cref="WorldChronicle.Build"/> 同一本书。</summary>
    private static string WorldChronicleText()
    {
        WorldChronicleBook book = WorldChronicle.Build();
        return book.IsEmpty ? WorldChronicle.EmptyNotice : book.PlainText();
    }

    private static int Write(string pKind, string pFile, string pText)
    {
        string path;
        return ExportCenter.Write(pKind, pFile, pText, out path) == null ? 0 : 1;
    }

    /// <summary>文件名的国名部分：取最后记到的国名，缺了退首名，再缺用 id。</summary>
    private static string CountryLabel(CountryRecord pRecord)
    {
        string name = pRecord.Name();
        return string.IsNullOrEmpty(name) ? "第" + pRecord.kingdomId + "国" : name;
    }

    /// <summary>只取活着的文明王国：野国与非文明实体不导出。</summary>
    private static Kingdom LiveKingdom(long pKingdomId)
    {
        try
        {
            if (World.world == null || World.world.kingdoms == null) return null;

            Kingdom kingdom = World.world.kingdoms.get(pKingdomId);
            if (kingdom == null || kingdom.data == null || kingdom.wild) return null;
            return kingdom.isCiv() ? kingdom : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>索引标题用存档目录名；取不到就写「中文名」。</summary>
    private static string WorldLabel()
    {
        string folder = LineageLedger.Folder;
        if (string.IsNullOrEmpty(folder)) return "中文名";

        try
        {
            string leaf = new DirectoryInfo(folder).Name;
            return string.IsNullOrEmpty(leaf) ? "中文名" : leaf;
        }
        catch
        {
            return "中文名";
        }
    }
}
