using Chinese_Name.lineage;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 氏族规模重定档。
/// 原版只有 5 / 12 / 1000 三档，落差过大，且没有规模特质的氏族是无上限（0）。
/// 这里把三档改成软水位 48 / 96 / 192（宪法 8.1.5），并给无特质的氏族一个 96 的兜底上限。
/// 软水位不是入族门槛，只触发自然分家；硬保险丝（×1.5）由 PatriarchalSystem 另行判定。
///
/// 两手准备：
///   1. ClanTraitLibrary.init 之后直接改特质的 base_stats_meta 与文案键；
///   2. 若模组加载晚于资源初始化，在第一次取上限时补做一次（_assets_fixed 保证只做一次）。
/// 改数值必须同时换文案，否则会显示「五贤人」却容得下二十四人。
/// </summary>
public class ClanSizePatch : IPatch
{
    private static bool _assets_fixed;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ClanSizePatch));

        harmony.Patch(AccessTools.Method(typeof(ClanTraitLibrary), nameof(ClanTraitLibrary.init)),
            postfix: new HarmonyMethod(GetType(), nameof(on_clan_traits_init)));
        harmony.Patch(AccessTools.Method(typeof(Clan), nameof(Clan.getMaxMembers)),
            postfix: new HarmonyMethod(GetType(), nameof(on_get_max_members)));
    }

    [Hotfixable]
    private static void on_clan_traits_init(ClanTraitLibrary __instance)
    {
        ApplyAll(__instance);
    }

    private static void ApplyAll(ClanTraitLibrary pLibrary)
    {
        if (pLibrary == null) return;

        SetLimit(pLibrary, "best_five", PatriarchalSystem.ClanSizeSmall);
        SetLimit(pLibrary, "divine_dozen", PatriarchalSystem.ClanSizeMedium);
        SetLimit(pLibrary, "we_are_legion", PatriarchalSystem.ClanSizeLarge);

        _assets_fixed = true;
    }

    private static void SetLimit(ClanTraitLibrary pLibrary, string pId, int pLimit)
    {
        ClanTrait trait = pLibrary.get(pId);
        if (trait == null) return;

        trait.base_stats_meta["limit_clan_members"] = (float)pLimit;

        // 原版三个特质的名字与描述都写死了人数（五贤人 / 神之十二人），
        // 改数值后必须换文案，否则名实不符。这里指向模组自己的键，避免与本体文本冲突。
        trait.special_locale_id = $"cn_lineage_{pId}";
        trait.special_locale_description = $"cn_lineage_{pId}_info";
        trait.special_locale_description_2 = $"cn_lineage_{pId}_info_2";
    }

    [Hotfixable]
    private static void on_get_max_members(ref int __result)
    {
        bool justApplied = false;
        if (!_assets_fixed)
        {
            ClanTraitLibrary library = AssetManager.clan_traits;
            if (library != null && library.get("best_five") != null)
            {
                ApplyAll(library);
                justApplied = true;
            }
        }

        // 懒补丁路径：这一次调用取上限时特质还没改档，__result 已按原版 5 / 12 / 1000 算好，
        // 必须在本帧内重映射，否则首帧会按旧上限判满员、tooltip 显示旧值。
        if (justApplied)
        {
            if (__result == 5) __result = PatriarchalSystem.ClanSizeSmall;
            else if (__result == 12) __result = PatriarchalSystem.ClanSizeMedium;
            else if (__result == 1000) __result = PatriarchalSystem.ClanSizeLarge;
        }

        // 只兜无特质的 0（无上限）。映射只在刚刚补做改档的那一次调用里做，
        // 平时不按原值替换，避免二次改写外部来源（如其他模组）返回的上限。
        if (__result == 0) __result = PatriarchalSystem.ClanSizeDefault;
    }
}
