using Chinese_Name.constants;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 宗法校验点：一岁定族。
/// 原来是「无氏族 50/50 跟父或跟母」，那等于双系继嗣，直接破坏父系单系；
/// 现在改为：
///   1. 无族而父有族 → 入父族（解决世系两代即断）；
///   2. 无族且父无族 → 姓氏已在出生时定死，不动；
///   3. 有族 → 姓氏对齐族姓（同族必同姓）。
/// 全程不再有随机改姓。
/// </summary>
public class ActorAgeNamePatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ActorAgeNamePatch));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.updateAge)),
            postfix: new HarmonyMethod(GetType(), nameof(Actor_UpdateAge_Postfix)));
    }

    [Hotfixable]
    private static void Actor_UpdateAge_Postfix(Actor __instance)
    {
        // 每年每个活人都会走这里（MapStats.updateWorldTime 每年一次全表 updateAge）。
        // 绝大多数人一辈子只有满一岁那一次要结算，所以先用一次廉价判定挡掉，
        // 计时探针只为真正结算的那一次开（否则每人每年都白付一次计时开销）。
        try
        {
            if (!NeedsFirstYearSettlement(__instance)) return;
            using (PerfProbe.Measure("AgeHook"))
            {
                SettleFirstYear(__instance);
            }
        }
        catch (System.Exception e)
        {
            // 原版每年的年龄更新不能被这里打断。
            UnityEngine.Debug.LogWarning("[CN_Lineage] 一岁定族异常：" + e);
        }
    }

    /// <summary>满一岁那一次才结算；判定单列一处，探针与结算共用。</summary>
    private static bool NeedsFirstYearSettlement(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return false;
        // getAge 返回 int，不存在浮点误差。
        if (pActor.getAge() != 1) return false;
        return pActor.isSapient();
    }

    private static void SettleFirstYear(Actor __instance)
    {
        if (!NeedsFirstYearSettlement(__instance)) return;

        if (!__instance.hasClan())
        {
            Actor father = KinUtils.GetFather(__instance);
            Actor mother = KinUtils.GetMother(__instance);
            // 只读出生时固化的证据。旧档没有证据时走保守分支：父在随父、否则随母，
            // 不再实时读文化猜父系/母系。
            LineageContext context;
            Actor line_parent;
            if (PatriarchalContextResolver.TryResolveExisting(__instance, out context))
            {
                line_parent = father != null && father.data.id == context.LineParentId ? father
                            : mother != null && mother.data.id == context.LineParentId ? mother
                            : null;
            }
            else
            {
                line_parent = KinUtils.IsAvailable(father) ? father : mother;
            }

            if (KinUtils.IsAvailable(line_parent) && line_parent.hasClan())
            {
                Clan clan = line_parent.clan;
                if (clan != null)
                {
                    // 与出生入族同一条口径（宪法 8.4.4：软水位/硬保险丝 + 直系例外）。
                    if (PatriarchalSystem.TryJoinClanAtBirth(__instance, clan, line_parent))
                    {
                        return;
                    }
                }
            }

            // 无族可入：只补姓氏，绝不改姓
            if (!string.IsNullOrEmpty(KinUtils.GetSurname(__instance))) return;

            string surname = KinUtils.GetSurname(father);
            if (string.IsNullOrEmpty(surname)) surname = KinUtils.GetSurname(mother);
            if (string.IsNullOrEmpty(surname)) return;

            KinUtils.SetSurnameAndRename(__instance, surname);
            return;
        }

        string clanSurname = KinUtils.GetClanSurname(__instance.clan);
        if (string.IsNullOrEmpty(clanSurname)) return;

        string current = KinUtils.GetSurname(__instance);
        if (current == clanSurname) return;

        KinUtils.SetSurnameAndRename(__instance, clanSurname);
    }
}
