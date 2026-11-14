using Chinese_Name.debug;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 氏族消亡（D151）：原版 ClanManager.removeObject 之后冻结终年与终局类别。
/// 不改族籍、不干预原版移除本身；氏族档案是只读账，出错最多是这一条记不全。
///
/// 终局只记「绝嗣」：原版 removeObject 的**唯一**调用点是
/// <c>MetaSystemManager.checkDeadObjects</c>，判据是 <c>MetaObject.isReadyForRemoval()</c>
/// 里的 <c>units.Count &lt;= 0</c>——移除瞬间在册成员必然为空，此前的「还有成员 → 被并族」
/// 分支在纯原版路径下不可达，只会把并族记成绝嗣（审查 S1）。
/// 将来真要区分并族/裁撤，必须在并族的那一处显式调 <c>LineageLedger.CloseClan(clan, ClanEndKind.Enforced)</c>，
/// 不要回到「看移除瞬间还有没有成员」这种猜测。
/// </summary>
public class ClanEndPatch : IPatch
{
    private static long _pending_clan_id = -1L;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ClanEndPatch));
        harmony.Patch(AccessTools.Method(typeof(ClanManager), nameof(ClanManager.removeObject)),
            prefix: new HarmonyMethod(GetType(), nameof(before_remove_object)),
            postfix: new HarmonyMethod(GetType(), nameof(after_remove_object)));
    }

    private static void before_remove_object(Clan pClan)
    {
        // 原版 postfix 里 pClan 仍可用，但嵌套移除会覆盖静态状态；只留 id 做兜底。
        _pending_clan_id = pClan == null ? -1L : pClan.getID();
    }

    private static void after_remove_object(Clan pClan)
    {
        long clan_id = pClan == null ? _pending_clan_id : pClan.getID();
        _pending_clan_id = -1L;
        if (clan_id < 0L) return;

        try
        {
            // 先闭宗子任期再冻结族档：任期表独立于族档，族灭之后仍要能查到最后一任。
            ClanChiefRecords.OnClanGone(pClan);
            LineageLedger.CloseClan(pClan, ClanEndKind.Extinct);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 氏族档案终结记录失败：" + e);
        }
    }
}
