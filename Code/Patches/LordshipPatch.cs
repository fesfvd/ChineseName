using Chinese_Name.debug;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 城主事实层（宪法 11.35、D177）：原版 City.addRuler 每就任一次记一条，账本这一层永不裁剪。
/// 原版自己的 past_rulers 只留最近 30 任（City.cs:2568），长局里「出过领主」会越算越少；
/// 世系页统计与谱面身份牌改读事实层，原版列表照旧保留、照旧裁剪，两边互不影响。
/// 只记事实，不改任何玩法状态与存档结构；失败只写日志，绝不影响就任本身。
/// </summary>
public class LordshipPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(LordshipPatch));

        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.addRuler)),
            postfix: new HarmonyMethod(GetType(), nameof(after_add_ruler)));
    }

    private static void after_add_ruler(City __instance, Actor pActor)
    {
        try
        {
            LineageLedger.RecordLordship(__instance, pActor);
        }
        catch (System.Exception e)
        {
            ModClass.LogWarning("[CN_Lineage] 城主事实层记录失败：" + e.Message);
        }
    }
}
