using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 床位 +2（2026-11-20 用户裁决：七级全抬）。
///
/// save2 实测：全存档 2301 人、床位 1628，缺 673，九座城零空床。原版生育闸门
/// BabyHelper.isMetaLimitsReached 里 City.hasFreeHouseSlots 为假就直接禁育，
/// 普通人根本轮不到 offspring 上限，养多少孩子只取决于死者腾出几张床。
/// houses_max 没卡住（每城区划只用三四成），所以不抬建房上限、不开 CityUnlimitedHouses，
/// 只抬每栋房子的容量。
///
/// 覆盖所有种族的民居与帐篷，不只 human：house_orc_* / house_elf_* / house_dwarf_*
/// 都是 clone("house_human_N") 出来的同一套床位数（BuildingLibrary.cs:2068-2338），
/// 只改 human 会让矮人、精灵、兽人城照旧零空床（save4 就是矮人局，2679 个矮人）。
///
/// 按「床位数→新床位数」查表，按资产对象记已应用值，重复回调不会叠加，
/// 后续新增的种族民居只要床位数落在 3-7 也自动跟着抬。
/// </summary>
public class HousingSlotsPatch : IPatch
{
    private sealed class AppliedSlots { public int Value; }
    private static readonly ConditionalWeakTable<BuildingAsset, AppliedSlots> Applied = new();
    /// <summary>原版床位数 → 抬后床位数（+2）。3/4/5/6/7 依次是帐篷、0-1 级、2-3 级、4 级、5 级。</summary>
    private static readonly Dictionary<int, int> Raised = new Dictionary<int, int>
    {
        { 3, 5 },   // tent_* / house_*_0
        { 4, 6 },   // house_*_1 / house_*_2
        { 5, 7 },   // house_*_3
        { 6, 8 },   // house_*_4
        { 7, 9 },   // house_*_5
    };

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(HousingSlotsPatch));
        var target = AccessTools.Method(typeof(BuildingLibrary), "init");
        if (Harmony.GetPatchInfo(target)?.Owners.Contains(harmony.Id) != true)
            harmony.Patch(target, postfix: new HarmonyMethod(GetType(), nameof(Postfix)));
        Postfix(AssetManager.buildings);
    }

    private static void Postfix(BuildingLibrary __instance)
    {
        if (__instance == null || __instance.list == null) return;
        List<BuildingAsset> list = __instance.list;
        for (int i = 0; i < list.Count; i++)
        {
            BuildingAsset asset = list[i];
            if (asset == null || string.IsNullOrEmpty(asset.id)) continue;
            // 蜂巢、火塔、冰塔这些也写 housing_slots = 5（BuildingLibrary.cs:1463/1582/1608…），
            // 但它们是生物巢穴/塔，不是民居，不能按床位数一概而论。
            if (!asset.id.StartsWith("house_") && !asset.id.StartsWith("tent_")) continue;
            if (Applied.TryGetValue(asset, out var applied) && asset.housing_slots == applied.Value) continue;
            int slots;
            if (!Raised.TryGetValue(asset.housing_slots, out slots)) continue;
            asset.setHousingSlots(slots);
            Applied.Remove(asset);
            Applied.Add(asset, new AppliedSlots { Value = slots });
        }
    }
}
