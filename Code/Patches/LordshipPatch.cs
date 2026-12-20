using Chinese_Name.debug;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 城主事实层（宪法 11.35、D177）：原版 City.addRuler 每就任一次记一条，账本这一层永不裁剪。
/// 原版自己的 past_rulers 只留最近 30 任（City.cs:2568），长局里「出过领主」会越算越少；
/// 世系页统计与谱面身份牌改读事实层，原版列表照旧保留、照旧裁剪，两边互不影响。
/// City.setLeader 成功后的真实新任记录提拔者证据；采集失败只写日志。
/// </summary>
public class LordshipPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(LordshipPatch));

        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.addRuler)),
            postfix: new HarmonyMethod(GetType(), nameof(after_add_ruler)));
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.setLeader), new[] { typeof(Actor), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_set_leader)),
            postfix: new HarmonyMethod(GetType(), nameof(after_set_leader)));
        _initialized = true;
    }

    private static void before_set_leader(City __instance, Actor __0, bool __1,
        out (Kingdom Kingdom, long RulerId) __state)
    {
        __state = default;
        if (!__1 || __0?.data == null || __instance.leader?.data?.id == __0.data.id ||
            !LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        Kingdom kingdom = __instance.kingdom;
        if (kingdom?.data == null) return;
        Actor ruler = kingdom.king;
        __state = (kingdom, ruler?.data != null && ruler.isAlive() && ruler.kingdom == kingdom &&
            LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord reign) && reign.toId == ruler.getID()
            ? ruler.getID() : -1);
    }

    private static void after_set_leader(City __instance, Actor __0, (Kingdom Kingdom, long RulerId) __state)
    {
        if (__instance.leader == __0 && __0 != null)
        {
            try { ClanFoundingPatch.SettleGovernorClan(__0); }
            catch (System.Exception e) { ModClass.LogWarning("[CN_Lineage] 太守立族结算失败：" + e.Message); }
        }
        if (__state.Kingdom == null) return;
        try { LineageLedger.ConfirmLordshipAppointment(__instance, __0, __state.Kingdom, __state.RulerId); }
        catch (System.Exception e) { ModClass.LogWarning("[CN_Lineage] 城主任命取证失败：" + e.Message); }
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
