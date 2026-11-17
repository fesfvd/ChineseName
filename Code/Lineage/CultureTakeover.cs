using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.lineage;

/// <summary>
/// 文化接管（宪法 2.6、2.9，D164/D176）：
///   1. 所有文化剥离 matriarchy —— 母系法度从此不可达，法度只由种族判定；
///   2. 精灵王国换用唯一的「平权」文化对象（名字 + 美术抄自来源文化）；
///   3. 原版 BehChangeKingdomCulture 在补丁层被拦下，文化不再中途被改写；
///   4. 按种族法度对齐兵役特质 —— 父系必带男性参军优先，平权两条都不带。
/// 只动可见形态与原版的行为入口，不碰建国继承与读档写入；只拦新募，不逐已募的兵。
/// 总开关关掉时回到原版（2.6.7、2.9.6）。
/// </summary>
internal static class CultureTakeover
{
    private const string SUCCESSION_GROUP = "succession";

    // removeTrait / addTrait 内部都会再进 recalcBaseStats，补丁后置又会回来改一次：用重入标记挡住递归。
    private static bool _applying;

    /// <summary>
    /// 文化法度接管的唯一入口（幂等）：剥母系特质 + 按种族法度对齐兵役特质（宪法 2.6、2.9）。
    /// 新建、读档、任何特质变更与年度巡检都走这里；两个开关都关时什么都不做。
    /// </summary>
    public static void ApplyLaw(Culture pCulture)
    {
        if (pCulture == null || _applying) return;

        bool strip = PatriarchalSystem.CultureTakeover;
        bool conscription = PatriarchalSystem.ConscriptionLaw;
        if (!strip && !conscription) return;

        _applying = true;
        try
        {
            if (strip) StripMatriarchyInner(pCulture);
            if (conscription) EnforceConscriptionInner(pCulture);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 文化法度接管失败：" + e.Message);
        }
        finally
        {
            _applying = false;
        }
    }

    /// <summary>剥掉法度接管要禁的文化特质（幂等）。清单只有一处：CultureLawCore。</summary>
    private static void StripMatriarchyInner(Culture pCulture)
    {
        for (int i = 0; i < CultureLawCore.StrippableTraitIds.Length; i++)
        {
            string traitId = CultureLawCore.StrippableTraitIds[i];
            if (!pCulture.hasTrait(traitId)) continue;
            pCulture.removeTrait(traitId);
        }
    }

    /// <summary>
    /// 兵役性别对齐（宪法 2.9）：父系种族必带 male_only、不得带 female_only；平权种族两条都不带。
    /// 只改文化特质，不动已经在役的士兵——原版特质只在征募时读，历史兵保持原样（2.9.4）。
    /// </summary>
    private static void EnforceConscriptionInner(Culture pCulture)
    {
        // 文化特质库尚未加载（启动早期或测试替身）时无从判断，留到下一次 recalc。
        if (AssetManager.culture_traits == null) return;

        string species = pCulture.data != null ? pCulture.data.original_actor_asset : null;
        string required = CultureLawCore.ConscriptionTraitFor(species);

        if (pCulture.hasTrait(CultureLawCore.CONSCRIPTION_FEMALE_ONLY))
            pCulture.removeTrait(CultureLawCore.CONSCRIPTION_FEMALE_ONLY);

        if (required != null && !pCulture.hasTrait(required))
            pCulture.addTrait(required, true);
    }

    /// <summary>年度巡检：先剥全图文化，再把精灵王国的文化指向「平权」（2.6.2、2.6.4）。</summary>
    public static void SweepAll()
    {
        if (!PatriarchalSystem.CultureTakeover && !PatriarchalSystem.ConscriptionLaw) return;
        if (World.world == null || World.world.cultures == null) return;

        foreach (Culture culture in World.world.cultures) ApplyLaw(culture);

        // 平权文化的建立与迁移仍只受文化接管开关控制（2.6.2）：只开兵役开关时不重建文化。
        if (!PatriarchalSystem.CultureTakeover) return;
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
