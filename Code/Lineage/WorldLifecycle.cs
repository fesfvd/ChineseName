using System;
using Chinese_Name.debug;
using UnityEngine;

namespace Chinese_Name.lineage;

/// <summary>读档与新图共用的世界边界；各刷新步骤保留各自失败边界。</summary>
internal static class WorldLifecycle
{
    internal static void Load(string path)
    {
        // loadData 只安排异步加载；此处仍可能收到旧世界的销毁回调。
        GenealogyArchive.Load(path);
        Begin();
    }

    internal static void NewMap()
    {
        GenealogyArchive.Reset();
        Begin();
    }

    private static void Begin()
    {
        GenealogyArchive.BeginWorldChange();
        ClanBranchMigration.ResetReunions();
        ArmyOrderService.ResetWorld();
        ArmyCampaignService.ResetWorld();
        ArmyFormationService.ResetWorld();
        MilitaryCommandService.ResetWorld();
        ImperialSystem.ResetWorldState();
        UsurpationSystem.ResetWorldState();
        DynastyPhaseSystem.ResetWorldState();
        SuccessionEffects.ResetWorld();
        PatriarchalSystem.ResetWorldState();
        ChronicleEvents.ResetWorldState();
        ChronicleYearly.ResetWorldState();
    }

    internal static void Ready()
    {
        try { GenealogyArchive.FinishWorldChange(); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 世界就绪补录失败：" + e); }

        try { VeteranService.RefreshAfterLoad(); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 老兵历练读档刷新失败：" + e); }

        try { MilitaryCommandService.RefreshAfterLoad(); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 统军读档刷新失败：" + e); }

        try { ArmyHistoryService.RefreshAfterLoad(); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 军志读档刷新失败：" + e); }

        try { ClanBranchMigration.RestoreReunions(); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 宗子团聚读档恢复失败：" + e); }

        try { Chinese_Name.utils.RealmNamer.SyncStaleArmyPrefixes(); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 军团番号读档同步失败：" + e); }

        try { ArmyOrderService.Ready(); }
        catch (Exception e) { Debug.LogWarning("[CN_ArmyOrders] 世界就绪失败：" + e); }

        if (LineageLedger.WorldReady)
        {
            try { Chinese_Name.traits.TraitLifecycle.ReconcileConsort(); }
            catch (Exception e) { Debug.LogWarning("[CN_Lineage] 读档核对女性待遇失败：" + e); }

            try { DynastyPhaseSystem.Annual(); }
            catch (Exception e) { Debug.LogWarning("[CN_DynastyPhase] 世界就绪刷新失败：" + e); }
        }

        // 旧档仅补回账本已经证明的即位事实。
        try
        {
            foreach (Kingdom kingdom in World.world.kingdoms)
                SuccessionEffects.ReconcileReigned(kingdom);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 即位流水重建失败：" + e); }
    }
}
