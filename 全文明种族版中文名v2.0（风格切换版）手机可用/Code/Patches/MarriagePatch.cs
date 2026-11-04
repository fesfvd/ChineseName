using Chinese_Name.constants;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 伴侣关系落地时记两件事：
///   1. 女性的夫族（女性终身不改姓，只记归属）；
///   2. 双方的「发妻/发夫」——只记第一次，后续换伴侣不覆盖，嫡庶才有区分意义。
/// 用 setLover 而不是 becomeLoversWith，是为了连读档恢复的伴侣关系也一并覆盖。
/// </summary>
public class MarriagePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(MarriagePatch)).Patch(
            AccessTools.Method(typeof(Actor), nameof(Actor.setLover)),
            postfix: new HarmonyMethod(GetType(), nameof(on_set_lover)));
    }

    private static void on_set_lover(Actor __instance, Actor pActor)
    {
        if (__instance == null || __instance.data == null) return;
        if (pActor == null || pActor.data == null) return;

        if (KinUtils.GetPrimaryPartnerId(__instance) < 0L)
        {
            __instance.data.set(DataS.primary_partner_id, pActor.data.id);
        }

        if (__instance.data.sex == ActorSex.Female && pActor.data.sex == ActorSex.Male)
        {
            long clan_id = pActor.hasClan() ? pActor.clan.getID() : -1L;
            __instance.data.set(DataS.spouse_clan_id, clan_id);
        }
    }
}
