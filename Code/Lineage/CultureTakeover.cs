using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.lineage;

/// <summary>
/// 文化接管（宪法 2.6、D164）：
///   1. 所有文化剥离 matriarchy —— 母系法度从此不可达，法度只由种族判定；
///   2. 精灵王国换用唯一的「平权」文化对象（名字 + 美术抄自来源文化）；
///   3. 原版 BehChangeKingdomCulture 在补丁层被拦下，文化不再中途被改写。
/// 只动可见形态与原版的行为入口，不碰建国继承与读档写入。
/// 总开关关掉时三条全部停用，回到原版（2.6.7）。
/// </summary>
internal static class CultureTakeover
{
    private const string SUCCESSION_GROUP = "succession";

    // removeTrait 内部会再进 recalcBaseStats，补丁后置又会回来剥一次：用重入标记挡住递归。
    private static bool _stripping;

    /// <summary>剥掉母系特质（幂等）。没有这个特质时什么都不做。</summary>
    public static void StripMatriarchy(Culture pCulture)
    {
        if (pCulture == null || _stripping) return;
        if (!pCulture.hasTrait(CultureLawCore.MATRIARCHY)) return;

        _stripping = true;
        try
        {
            pCulture.removeTrait(CultureLawCore.MATRIARCHY);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 剥离母系文化特质失败：" + e.Message);
        }
        finally
        {
            _stripping = false;
        }
    }

    /// <summary>年度巡检：先剥全图文化，再把精灵王国的文化指向「平权」（2.6.2、2.6.4）。</summary>
    public static void SweepAll()
    {
        if (!PatriarchalSystem.CultureTakeover) return;
        if (World.world == null || World.world.cultures == null) return;

        foreach (Culture culture in World.world.cultures) StripMatriarchy(culture);

        if (World.world.kingdoms == null) return;

        Culture equal = null;
        foreach (Kingdom kingdom in World.world.kingdoms)
        {
            if (kingdom == null || kingdom.isRekt()) continue;
            if (!CultureLawCore.IsEqualCultureSpecies(kingdom.getSpecies())) continue;

            if (equal == null) equal = FindEqualCulture();
            if (equal == null) equal = CreateEqualCulture(kingdom);
            // 建不出来（该族无王、无在世精灵）就跳过本年度，法度仍按 2.4.1 判定（2.6.8）。
            if (equal == null) return;

            if (kingdom.culture != equal) kingdom.setCulture(equal);
        }
    }

    /// <summary>按名字 + 原始种族找那一个平权文化；不用持久键，旧档照样认得。</summary>
    private static Culture FindEqualCulture()
    {
        foreach (Culture culture in World.world.cultures)
        {
            if (culture == null || culture.data == null) continue;
            if (culture.name != LineageRules.EQUAL_CULTURE_NAME) continue;
            if (!CultureLawCore.IsEqualCultureSpecies(culture.data.original_actor_asset)) continue;
            return culture;
        }
        return null;
    }

    private static Culture CreateEqualCulture(Kingdom pKingdom)
    {
        Actor founder = pKingdom.king != null && !pKingdom.king.isRekt() ? pKingdom.king : FindLivingElf(pKingdom);
        if (founder == null) return null;

        Culture source = pKingdom.culture;
        Culture created = null;
        try
        {
            created = World.world.cultures.newCulture(founder, false);
            if (created == null) return null;

            // newCulture 会顺带加生物群系特质与一个随机特质：清空，只留来源文化的非继承特质。
            List<CultureTrait> own = new List<CultureTrait>(created.getTraits());
            for (int i = 0; i < own.Count; i++) created.removeTrait(own[i]);

            if (source != null && source.data != null)
            {
                List<CultureTrait> copy = new List<CultureTrait>();
                foreach (CultureTrait trait in source.getTraits())
                {
                    if (trait != null && !IsSuccessionTrait(trait)) copy.Add(trait);
                }
                if (copy.Count > 0) created.copyTraits(copy);

                // 美术照抄来源文化：旗帜装饰/元素是取用时现读 data 的 id，颜色要顺手刷掉缓存。
                created.data.banner_decor_id = source.data.banner_decor_id;
                created.data.banner_element_id = source.data.banner_element_id;
                created.updateColor(source.getColor());
            }

            created.setName(LineageRules.EQUAL_CULTURE_NAME, true);
            Debug.Log("[CN_Lineage] 已建立平权文化（原始种族 " + created.data.original_actor_asset + "）");
            return created;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 建立平权文化失败：" + e);
            if (created != null) World.world.cultures.removeObject(created);
            return null;
        }
    }

    private static bool IsSuccessionTrait(CultureTrait pTrait)
    {
        BaseCategoryAsset group = pTrait.getGroup();
        return group != null && group.id == SUCCESSION_GROUP;
    }

    private static Actor FindLivingElf(Kingdom pKingdom)
    {
        if (World.world.units == null) return null;
        List<Actor> alive = World.world.units.units_only_alive;
        for (int i = 0; i < alive.Count; i++)
        {
            Actor actor = alive[i];
            if (actor == null || actor.isRekt() || actor.asset == null) continue;
            if (actor.kingdom != pKingdom) continue;
            if (CultureLawCore.IsEqualCultureSpecies(actor.asset.id)) return actor;
        }
        return null;
    }
}
