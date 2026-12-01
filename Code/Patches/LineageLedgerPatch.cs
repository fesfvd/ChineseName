using System;
using System.IO;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>采集王位交接、角色最终快照，协调谱系账本与世界存档生命周期。</summary>
public class LineageLedgerPatch : IPatch
{
    private struct PreviousKing
    {
        public long id;
        public string name;
        public Actor actor;
    }

    private static bool _initialized;
    private static bool _logged_first;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(LineageLedgerPatch));
        harmony.Patch(RequireMethod(typeof(Kingdom), "removeKing", Type.EmptyTypes),
            prefix: new HarmonyMethod(GetType(), nameof(before_remove_king)),
            postfix: new HarmonyMethod(GetType(), nameof(after_remove_king)));
        harmony.Patch(RequireMethod(typeof(Kingdom), nameof(Kingdom.setKing), null),
            prefix: new HarmonyMethod(GetType(), nameof(before_set_king)),
            postfix: new HarmonyMethod(GetType(), nameof(after_set_king)));
        harmony.Patch(RequireMethod(typeof(ActorManager), "destroyObject", new Type[] { typeof(Actor) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_actor_destroy)));
        harmony.Patch(RequireMethod(typeof(SaveManager), "loadData",
                new Type[] { typeof(SavedMap), typeof(string) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_load_data)));
        harmony.Patch(RequireMethod(typeof(SaveManager), "saveWorldToDirectory",
                new Type[] { typeof(string), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_save_world)),
            postfix: new HarmonyMethod(GetType(), nameof(after_save_world)));
        harmony.Patch(RequireMethod(typeof(MapBox), nameof(MapBox.generateNewMap), null),
            prefix: new HarmonyMethod(GetType(), nameof(before_new_map)));
        harmony.Patch(RequireMethod(typeof(MapBox), nameof(MapBox.finishMakingWorld), null),
            postfix: new HarmonyMethod(GetType(), nameof(after_world_ready)));
        _initialized = true;
        Debug.Log("[CN_Lineage] 传承采集已挂接：setKing / removeKing / 国除 / 销毁前快照 / 存档生命周期 / 世界就绪");
    }

    /// <summary>
    /// 原版契约自检：关键方法不存在时立刻抛出带类型/方法名的异常，让 NML 日志能直接指出
    /// 是哪一处挂了；不要静默跳过，否则存档钩子缺失会被误当成「账本没数据」。
    /// </summary>
    private static MethodInfo RequireMethod(Type pType, string pName, Type[] pArgs)
    {
        MethodInfo method = AccessTools.Method(pType, pName, pArgs);
        if (method == null)
        {
            throw new MissingMethodException("[CN_Lineage] 原版方法不存在，无法挂接：" +
                pType.FullName + "." + pName + "（参数数 " + (pArgs == null ? 0 : pArgs.Length) + "）");
        }

        return method;
    }

    private static void before_remove_king(Kingdom __instance, out Actor __state)
    {
        __state = LineageLedger.WorldReady && __instance != null ? __instance.king : null;
    }

    private static void after_remove_king(Kingdom __instance, Actor __state)
    {
        if (SuccessionEffects.ActiveCoupInProgress(__instance)) return;
        if (__state == null || __state.data == null || __instance.king == __state) return;
        try { LineageLedger.EndReign(__instance, __state, __state.isAlive() ? ReignEndKind.Abdicated : ReignEndKind.Death); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 去位入账失败：" + e.Message); }
    }

    private static void before_actor_destroy(Actor pActor)
    {
        try { GenealogyArchive.CaptureBeforeDestroy(pActor); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 保存角色最终快照失败：" + e); }

        // P4：死亡会移除候选/旁支；空悬王国也可能因候选消失而改变结论。
        try
        {
            PatriarchalSystem.MarkClanDirty(pActor);
            PatriarchalSystem.MarkKingdomForRetry(pActor);
        }
        catch { /* 世界销毁阶段拿不到氏族/王国，忽略 */ }
    }

    private static void before_set_king(Kingdom __instance, bool pFromLoad, out PreviousKing __state)
    {
        __state = new PreviousKing { id = -1L };
        if (pFromLoad || __instance == null || __instance.data == null) return;
        try
        {
            Actor previous = __instance.king;
            if (KinUtils.IsAvailable(previous))
            {
                __state.id = previous.data.id;
                __state.actor = previous;
                __state.name = previous.getName();
                GenealogyArchive.CaptureAncestry(previous);
                return;
            }
            __instance.data.get(DataS.last_king_id, out long id, -1L);
            if (id < 0L) return;
            __state.id = id;
            __state.name = ResolvePreviousName(__instance, id);
            SeedPreviousFromData(__instance, id, __state.name);
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 读取前任失败：" + e); }
    }

    private static void after_set_king(Kingdom __instance, Actor pActor, bool pFromLoad, PreviousKing __state)
    {
        if (SuccessionEffects.ActiveCoupInProgress(__instance)) return;
        try
        {
            // setKing 闸门拦截时原方法没有执行，王位没有易主，不能记成一次交接。
            if (!__instance.hasKing() || __instance.king == null || __instance.king.data == null ||
                pActor == null || pActor.data == null || __instance.king.data.id != pActor.data.id) return;

            if (!pFromLoad && __state.actor != null && __state.id != pActor.data.id)
                LineageLedger.EndReign(__instance, __state.actor, ReignEndKind.Replaced);
            LineageLedger.RecordAccession(__instance, __state.id, __state.name, pActor, pFromLoad,
                !pFromLoad && RestorationSystem.IsUprisingLeader(__instance, pActor),
                accept => RealmNamer.GenerateName(__instance, accept));

            // setKing 内部先 trySetRoyalClan() 再返回；公族新建/更替的播报早于新王记录。
            // 记录建好后把即位瞬间挂起的几条落到新王名下；读档时这些旧播报一律丢弃。
            if (pFromLoad) ChronicleEvents.ResetWorldState();
            else ChronicleEvents.FlushPending(__instance);

            if (!pFromLoad && !_logged_first)
            {
                _logged_first = true;
                Debug.Log("[CN_Lineage] 首次继位记录：" + (pActor != null ? pActor.getName() : "?")
                    + "（前任 " + (__state.id < 0L ? "无" : __state.name) + "）");
            }
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 记录交接失败：" + e); }
    }

    private static string ResolvePreviousName(Kingdom pKingdom, long pId)
    {
        KinNode node;
        if (GenealogyArchive.TryGetNode(pId, out node) && !string.IsNullOrEmpty(node.name)) return node.name;
        if (pKingdom.data.past_rulers != null && pKingdom.data.past_rulers.Count > 0)
        {
            LeaderEntry last = pKingdom.data.past_rulers[pKingdom.data.past_rulers.Count - 1];
            if (last != null && last.id == pId && !string.IsNullOrEmpty(last.name)) return last.name;
        }
        return null;
    }

    private static void SeedPreviousFromData(Kingdom pKingdom, long pId, string pName)
    {
        if (GenealogyArchive.ContainsNode(pId)) return;
        pKingdom.data.get(DataS.last_king_father, out long father, -1L);
        pKingdom.data.get(DataS.last_king_mother, out long mother, -1L);
        pKingdom.data.get(DataS.last_king_generation, out int generation, 1);
        GenealogyArchive.SeedNode(new KinNode
        {
            id = pId, father = father, mother = mother, generation = generation, name = pName, alive = false
        });
    }

    private static void before_load_data(string pPath)
    {
        // loadData 只安排异步加载；其 postfix 还拿不到新世界角色。
        GenealogyArchive.Load(pPath);
        GenealogyArchive.BeginWorldChange();
        ImperialSystem.ResetWorldState();
        UsurpationSystem.ResetWorldState();
        DynastyPhaseSystem.ResetWorldState();
        SuccessionEffects.ResetWorld();
        PatriarchalSystem.ResetWorldState();
        ChronicleEvents.ResetWorldState();
        ChronicleYearly.ResetWorldState();
        _logged_first = false;
    }

    private static void before_save_world(string pFolder, bool pCompress)
    {
        try { GenealogyArchive.CaptureLivingActors(); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 存档前补录失败：" + e); }

        // 记下写盘前的目标地图文件状态，postfix 用它判断这次存档是否真的落到了磁盘。
        // 手动存档 pCompress=true 写 map.wbox；自动存档 pCompress=false 写 map.wbax。
        _mapWrittenAt = MapStamp(pFolder, pCompress);
    }

    private static void after_save_world(string pFolder, bool pCompress, SavedMap __result)
    {
        // __result != null 只说明 saveMapData 返回了对象：原版写盘失败时同样返回这份 SavedMap
        // （SaveManager.saveMapData 内部捕获异常后照常 return）。所以改判目标地图文件：
        //   成功路径必过 Toolbox.MoveSafely(tmp, map.wbox / map.wbax)，mtime/length 必进；
        //   失败路径删掉 tmp、正档不动，mtime/length 都不进。
        // 未前进时不写账本，避免槽里出现「地图旧、账本新」的时空错位（D144 边界，本轮收口）。
        if (__result == null) return;

        SaveFileStamp now = MapStamp(pFolder, pCompress);
        if (!SaveFileStampCore.WrittenAfter(_mapWrittenAt, now))
        {
            Debug.LogWarning("[CN_Lineage] 本次存档未确认写入 " +
                SaveFileStampCore.MapFileName(pCompress) + "，账本保持上一代、不写入存档槽：" + pFolder);
            return;
        }

        if (!GenealogyArchive.Save(pFolder))
        {
            // 地图已落盘、账本没跟上：存档槽里留下「旧谱系 + 新地图」。不能只写 warning——
            // 玩家看到的是「存档成功」，实际丢的是这一代婚育、立族与死亡记录（审查 S3）。
            ModClass.LogError("[CN_Lineage] 地图已保存，但传承账本未能写入存档槽 " + pFolder +
                "：本代谱系改动缺失。请检查磁盘空间与目录权限。");
        }
    }

    /// <summary>目标地图文件的存在性与时间戳快照；只读，失败一律视为「未写入」。</summary>
    private static SaveFileStamp MapStamp(string pFolder, bool pCompress)
    {
        SaveFileStamp stamp = default(SaveFileStamp);
        if (string.IsNullOrEmpty(pFolder)) return stamp;

        try
        {
            // 与 LineageLedger.NormalizeFolder 同一口径：原版先过 folderPath 再拼文件名。
            string folder = SaveManager.folderPath(pFolder);
            if (string.IsNullOrEmpty(folder)) return stamp;

            FileInfo map = new FileInfo(Path.Combine(folder, SaveFileStampCore.MapFileName(pCompress)));
            if (!map.Exists) return stamp;

            stamp.Exists = true;
            stamp.Length = map.Length;
            stamp.WriteTicksUtc = map.LastWriteTimeUtc.Ticks;
        }
        catch
        {
            // 取不到就按「未写入」处理：宁可账本不动，也不写进一个没确认落盘的槽。
        }

        return stamp;
    }

    private static SaveFileStamp _mapWrittenAt;

    private static void before_new_map()
    {
        GenealogyArchive.Reset();
        GenealogyArchive.BeginWorldChange();
        ImperialSystem.ResetWorldState();
        UsurpationSystem.ResetWorldState();
        DynastyPhaseSystem.ResetWorldState();
        SuccessionEffects.ResetWorld();
        PatriarchalSystem.ResetWorldState();
        ChronicleEvents.ResetWorldState();
        ChronicleYearly.ResetWorldState();
        _logged_first = false;
    }

    private static void after_world_ready()
    {
        try { GenealogyArchive.FinishWorldChange(); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 世界就绪补录失败：" + e); }

        if (LineageLedger.WorldReady)
        {
            try { DynastyPhaseSystem.Annual(); }
            catch (Exception e) { Debug.LogWarning("[CN_DynastyPhase] 世界就绪刷新失败：" + e); }
        }

        // P5 旧档迁移：账本已经证明即位过的人补回 reigned_ids，仅保留历史事实，不排除复位。
        try
        {
            foreach (Kingdom kingdom in World.world.kingdoms)
            {
                SuccessionEffects.ReconcileReigned(kingdom);
            }
        }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 即位流水重建失败：" + e); }
    }
}
