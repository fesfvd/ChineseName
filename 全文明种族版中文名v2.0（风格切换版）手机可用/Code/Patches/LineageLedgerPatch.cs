using System;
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
    }

    private static bool _logged_first;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(LineageLedgerPatch));
        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.setKing)),
            prefix: new HarmonyMethod(GetType(), nameof(before_set_king)),
            postfix: new HarmonyMethod(GetType(), nameof(after_set_king)));
        harmony.Patch(AccessTools.Method(typeof(ActorManager), "destroyObject", new Type[] { typeof(Actor) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_actor_destroy)));
        harmony.Patch(AccessTools.Method(typeof(SaveManager), "loadData",
                new Type[] { typeof(SavedMap), typeof(string) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_load_data)));
        harmony.Patch(AccessTools.Method(typeof(SaveManager), "saveWorldToDirectory",
                new Type[] { typeof(string), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_save_world)),
            postfix: new HarmonyMethod(GetType(), nameof(after_save_world)));
        harmony.Patch(AccessTools.Method(typeof(MapBox), nameof(MapBox.generateNewMap)),
            prefix: new HarmonyMethod(GetType(), nameof(before_new_map)));
        harmony.Patch(AccessTools.Method(typeof(MapBox), nameof(MapBox.finishMakingWorld)),
            postfix: new HarmonyMethod(GetType(), nameof(after_world_ready)));
        Debug.Log("[CN_Lineage] 传承采集已挂接：setKing / 销毁前快照 / 存档生命周期 / 世界就绪");
    }

    private static void before_actor_destroy(Actor pActor)
    {
        try { GenealogyArchive.CaptureBeforeDestroy(pActor); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 保存角色最终快照失败：" + e); }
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
        try
        {
            LineageLedger.RecordAccession(__instance, __state.id, __state.name, pActor, pFromLoad);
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
        _logged_first = false;
    }

    private static void before_save_world()
    {
        try { GenealogyArchive.CaptureLivingActors(); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 存档前补录失败：" + e); }
    }

    private static void after_save_world(string pFolder, SavedMap __result)
    {
        if (__result != null) GenealogyArchive.Save(pFolder);
    }

    private static void before_new_map()
    {
        GenealogyArchive.Reset();
        GenealogyArchive.BeginWorldChange();
        _logged_first = false;
    }

    private static void after_world_ready()
    {
        try { GenealogyArchive.FinishWorldChange(); }
        catch (Exception e) { Debug.LogWarning("[CN_Lineage] 世界就绪补录失败：" + e); }
    }
}
