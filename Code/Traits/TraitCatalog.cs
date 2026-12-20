using System.Collections.Generic;
using Chinese_Name.constants;
using UnityEngine;

namespace Chinese_Name.traits;

/// <summary>
/// 本模组特质的资产构建（分则 T1/T2/T3/T4/T6）。
///
/// 为什么不在 ActorTraitLibrary.init 的 postfix 里注册：AssetManager.initLibs 先 init
/// traits（:127）再 init trait_groups（:128），traits.init 的时刻 AssetManager.trait_groups
/// 还是 null，分组挂不上去；而 post_init/linkAssets 之后再加的资产不会自动跑
/// autoSetRarity/checkIcons，所以 rarity 与 path_icon 一律显式给。
///
/// 入口只有 Ensure()：模组晚于资源初始化加载时由 TraitAssetsPatch.Initialize 调，
/// 早于时由 AssetManager.init 的 postfix 调；两处都按 id 幂等。
/// </summary>
internal static class TraitCatalog
{
    // 原版数值键。分则 T1.6：只用原版真实键，不另造 stats。
    private const string StatDiplomacy = "diplomacy";
    private const string StatWarfare = "warfare";
    private const string StatStewardship = "stewardship";
    private const string StatCities = "cities";
    private const string StatIntelligence = "intelligence";
    private const string StatAggression = "personality_aggression";
    private const string StatRationality = "personality_rationality";
    private const string StatBirthRate = "birth_rate";
    private const string StatOffspring = "multiplier_offspring";
    // 子嗣硬上限本体（Actor.getMaxOffspring 读它，人类基准 5）。
    // 与 StatOffspring（倍率）不同：倍率乘出来仍受上限式衰减影响，长局会撞顶。
    private const string StatOffspringCap = "offspring";
    private const string StatLifespan = "lifespan";
    private const string StatCritical = "critical_chance";
    private const string StatDamage = "damage";
    private const string StatArmor = "armor";
    private const string StatMultiplierHealth = "multiplier_health";
    private const string StatMultiplierDamage = "multiplier_damage";
    private const string StatMultiplierAttackSpeed = "multiplier_attack_speed";
    private const string StatMultiplierSpeed = "multiplier_speed";
    // 体型：加法直值（Actor.cs:1867 target_scale = stats["scale"]；spawn 起步为资产基准 ×0.6）。
    // 原版 giant 仅 +0.05、fat +0.02、tiny -0.02。
    private const string StatScale = "scale";

    private static readonly string[] AllActorTraitIds =
    {
        TraitIds.SOVEREIGN, TraitIds.HEIR, TraitIds.CLAN_HEAD, TraitIds.GOVERNOR,
        TraitIds.MILITARY_OFFICER,
        TraitIds.CAPITAL_GUARD,
        TraitIds.NOBLE_WOMAN, TraitIds.PEERESS, TraitIds.CONSORT, TraitIds.CONSORT_HIGH, TraitIds.CONSORT_QUEEN,
        TraitIds.SUN_FACE, TraitIds.PRODIGY, TraitIds.SAINT,
        TraitIds.PHOENIX, TraitIds.FIERCE, TraitIds.SUSPICIOUS,
        TraitIds.FILIAL, TraitIds.THRIFTY, TraitIds.REBEL, TraitIds.STRATEGIST,
        TraitIds.EMPEROR, TraitIds.EMPRESS, TraitIds.CROWN_PRINCE,
        TraitIds.USURPER, TraitIds.LOST_MANDATE,
        TraitIds.MANDATE, TraitIds.HEGEMON,
        TraitIds.COVETOUS, TraitIds.LOYAL, TraitIds.DOMINEERING, TraitIds.ORDERLY,
        TraitIds.DELIBERATE, TraitIds.RISK_TAKING, TraitIds.STRENGTH_ADMIRING, TraitIds.MERCIFUL
    };

    private static readonly string[] AllClanTraitIds =
    {
        TraitIds.TIER_HUMBLE, TraitIds.TIER_NOTED, TraitIds.TIER_MINISTER,
        TraitIds.TIER_HIGH, TraitIds.TIER_FIRST, TraitIds.TIER_ROYAL, TraitIds.TIER_IMPERIAL, TraitIds.FRUITFUL,
        TraitIds.ETHOS_MARTIAL, TraitIds.ETHOS_SCHOLAR, TraitIds.ETHOS_CIVIC, TraitIds.ETHOS_WARLORD
    };

    private static readonly string[] AllActorGroupIds =
    {
        TraitIds.GROUP_IDENTITY, TraitIds.GROUP_NATURE, TraitIds.GROUP_VIRTUE
    };

    private static readonly string[] AllClanGroupIds =
    {
        TraitIds.GROUP_PEDIGREE, TraitIds.GROUP_HOUSE, TraitIds.GROUP_BOUNTY, TraitIds.GROUP_ETHOS
    };

    private static readonly string[] AllGroupNames =
    {
        "trait_group_" + TraitIds.GROUP_IDENTITY,
        "trait_group_" + TraitIds.GROUP_NATURE,
        "trait_group_" + TraitIds.GROUP_VIRTUE,
        "trait_group_" + TraitIds.GROUP_PEDIGREE,
        "trait_group_" + TraitIds.GROUP_HOUSE,
        "trait_group_" + TraitIds.GROUP_BOUNTY,
        "trait_group_" + TraitIds.GROUP_ETHOS
    };

    private static bool _validated;
    private static bool _groupBlockLogged;

    /// <summary>资产库齐了才能建特质：AssetManager.init 之前四个库都是 null。</summary>
    internal static bool IsReady
    {
        get
        {
            return AssetManager.traits != null && AssetManager.trait_groups != null &&
                   AssetManager.clan_traits != null && AssetManager.clan_trait_groups != null;
        }
    }

    internal static ActorTrait GetActor(string pId)
    {
        ActorTraitLibrary library = AssetManager.traits;
        return library == null || string.IsNullOrEmpty(pId) ? null : library.get(pId);
    }

    internal static ClanTrait GetClan(string pId)
    {
        ClanTraitLibrary library = AssetManager.clan_traits;
        return library == null || string.IsNullOrEmpty(pId) ? null : library.get(pId);
    }

    /// <summary>幂等建资产：分组 → 人物特质 → 氏族特质 → 成年池。</summary>
    internal static void Ensure()
    {
        if (!IsReady) return;

        EnsureActorGroups();
        EnsureClanGroups();
        EnsureActorTraits();
        EnsureClanTraits();
        ResolveOpposites();
        ResolveEthosOpposites();
        EnsurePools();
    }

    /// <summary>
    /// 互斥对的 opposite_traits 定妆。原版只在 linkAssets 里跑一次
    /// BaseTraitLibrary.fillOppositeHashsetsWithAssets，本模组的特质是在那之后才加的，
    /// 不补这一步 opposite_traits 恒为 null，addTrait 的「先得者胜」门（TraitTools.hasOppositeTrait）
    /// 就永远放行（分则 T1.4 / T3.5 / T4.3）。幂等：每次重建只覆盖本模组自己的特质。
    /// </summary>
    private static void ResolveOpposites()
    {
        ActorTraitLibrary library = AssetManager.traits;
        if (library == null) return;

        List<ActorTrait> all = library.list;
        for (int i = 0; i < all.Count; i++)
        {
            ActorTrait trait = all[i];
            if (trait == null || !IsMine(trait.id)) continue;
            if (trait.opposite_list == null || trait.opposite_list.Count == 0) continue;

            HashSet<ActorTrait> set = new HashSet<ActorTrait>();
            for (int n = 0; n < trait.opposite_list.Count; n++)
            {
                ActorTrait opposite = library.get(trait.opposite_list[n]);
                if (opposite != null) set.Add(opposite);
            }
            trait.opposite_traits = set;
        }
    }

    private static bool GroupsReady<T>(AssetLibrary<T> pLibrary, string[] pIds, string pWhat)
        where T : BaseCategoryAsset
    {
        if (pLibrary == null) return false;
        for (int i = 0; i < pIds.Length; i++)
        {
            if (pLibrary.get(pIds[i]) != null) continue;
            if (!_groupBlockLogged)
            {
                _groupBlockLogged = true;
                Debug.LogWarning("[CN_Lineage] " + pWhat + "特质分组未就绪，本批特质暂不建：" + pIds[i]);
            }
            return false;
        }
        return true;
    }

    private static bool IsMine(string pId)
    {
        return TraitIds.IsIdentity(pId) || TraitIds.IsNature(pId) || TraitIds.IsVirtue(pId) ||
               TraitIds.IsUsurpationPersonality(pId);
    }

    private static void EnsureActorGroups()
    {
        ActorTraitGroupLibrary library = AssetManager.trait_groups;
        AddActorGroup(library, TraitIds.GROUP_IDENTITY, "#C9A227");
        AddActorGroup(library, TraitIds.GROUP_NATURE, "#6E8B74");
        AddActorGroup(library, TraitIds.GROUP_VIRTUE, "#B08D4F");
    }

    private static void EnsureClanGroups()
    {
        ClanTraitGroupLibrary library = AssetManager.clan_trait_groups;
        AddClanGroup(library, TraitIds.GROUP_PEDIGREE, "#A63B2A");
        AddClanGroup(library, TraitIds.GROUP_HOUSE, "#B08D4F");
        AddClanGroup(library, TraitIds.GROUP_BOUNTY, "#7C8F4A");
        AddClanGroup(library, TraitIds.GROUP_ETHOS, "#B08D4F");
    }

    private static void AddActorGroup(ActorTraitGroupLibrary pLibrary, string pId, string pColor)
    {
        if (pLibrary == null || pLibrary.get(pId) != null) return;
        ActorTraitGroupAsset group = new ActorTraitGroupAsset();
        // id 必须显式写：AssetLibrary.add 用 pAsset.id 建 dict，id 为 null 时 dict.Add 抛异常，
        // 而 list.Add 已经执行过 —— 分组表里会留下一个 id=null 的幽灵组。编辑器
        // AugmentationsEditor.groupsBuilder 按分组建表时 dict_groups.Add(null, ...) 直接抛，
        // 整窗按钮一个都建不出来：所有原版与本模组特质一起消失（2026-11-15 实机事故）。
        group.id = pId;
        // BaseCategoryAsset.getLocaleID 直接返回 name，所以 name 必须写本地化键。
        group.name = "trait_group_" + pId;
        group.color = pColor;
        RegisterGroup(pLibrary, group, pId);
    }

    private static void AddClanGroup(ClanTraitGroupLibrary pLibrary, string pId, string pColor)
    {
        if (pLibrary == null || pLibrary.get(pId) != null) return;
        ClanTraitGroupAsset group = new ClanTraitGroupAsset();
        group.id = pId;
        group.name = "trait_group_" + pId;
        group.color = pColor;
        RegisterGroup(pLibrary, group, pId);
    }

    /// <summary>分组入库后自检：进不了 dict 就把刚塞进 list 的那条摘掉，绝不留幽灵组。</summary>
    private static void RegisterGroup<T>(AssetLibrary<T> pLibrary, T pGroup, string pId) where T : Asset
    {
        pLibrary.add(pGroup);
        if (pLibrary.get(pId) != null) return;
        pLibrary.list.Remove(pGroup);
        Debug.LogWarning("[CN_Lineage] 特质分组注册失败，已回退：" + pId);
    }

    private static void EnsureActorTraits()
    {
        ActorTraitLibrary library = AssetManager.traits;
        if (library == null) return;

        // 兜底闸：分组没进库就先不建特质。否则特质带着查不到的 group_id 进表，
        // 编辑器建按钮时 dict_groups[group_id] 抛 KeyNotFound，整窗特质全空（2026-11-15 事故）。
        if (!GroupsReady(AssetManager.trait_groups, AllActorGroupIds, "人物")) return;

        // ── 身份四特质（分则 T2）：随职位自动授予与摘除；玩家也可在特质编辑页
        //    手动给出或收回（沙盒需求，2026-11-15 用户裁决）。手动改错不影响正轨：
        //    年度对账按职位重算应有集合，多出的摘掉、缺的补上（T2.6）。
        if (library.get(TraitIds.SOVEREIGN) == null)
        {
            AddActor(library, TraitIds.SOVEREIGN, TraitIds.GROUP_IDENTITY, TraitIds.ICON_SOVEREIGN,
                Rarity.R3_Legendary, TraitType.Other);
            AddStat(TraitIds.SOVEREIGN, StatStewardship, 2f);
            AddStat(TraitIds.SOVEREIGN, StatCities, 1f);
            AddStat(TraitIds.SOVEREIGN, StatDiplomacy, 2f);
            // 国君与储君互斥（分则 T2.3）：登基的人不该同时是储君。
            AddOpposite(TraitIds.SOVEREIGN, TraitIds.HEIR);
        }

        if (library.get(TraitIds.HEIR) == null)
        {
            AddActor(library, TraitIds.HEIR, TraitIds.GROUP_IDENTITY, TraitIds.ICON_HEIR,
                Rarity.R2_Epic, TraitType.Other);
            AddStat(TraitIds.HEIR, StatDiplomacy, 2f);
            AddStat(TraitIds.HEIR, StatIntelligence, 1f);
            AddOpposite(TraitIds.HEIR, TraitIds.SOVEREIGN);
        }

        if (library.get(TraitIds.CLAN_HEAD) == null)
        {
            AddActor(library, TraitIds.CLAN_HEAD, TraitIds.GROUP_IDENTITY, TraitIds.ICON_CLAN_HEAD,
                Rarity.R2_Epic, TraitType.Other);
            AddStat(TraitIds.CLAN_HEAD, StatStewardship, 2f);
        }

        if (library.get(TraitIds.GOVERNOR) == null)
        {
            AddActor(library, TraitIds.GOVERNOR, TraitIds.GROUP_IDENTITY, TraitIds.ICON_GOVERNOR,
                Rarity.R2_Epic, TraitType.Other);
            AddStat(TraitIds.GOVERNOR, StatStewardship, 2f);
            AddStat(TraitIds.GOVERNOR, StatWarfare, 2f);
        }

        // 实职固定倍率与本军军令同键加算；赋值在创建门外，旧资产重载亦幂等升级。
        if (library.get(TraitIds.MILITARY_OFFICER) == null)
            AddActor(library, TraitIds.MILITARY_OFFICER, TraitIds.GROUP_IDENTITY,
                TraitIds.ICON_MILITARY_OFFICER, Rarity.R2_Epic, TraitType.Other);
        AddStat(TraitIds.MILITARY_OFFICER, StatMultiplierDamage, LineageRules.MILITARY_OFFICER_DAMAGE);
        AddStat(TraitIds.MILITARY_OFFICER, StatMultiplierHealth, LineageRules.MILITARY_OFFICER_HEALTH);

        if (library.get(TraitIds.CAPITAL_GUARD) == null)
            AddActor(library, TraitIds.CAPITAL_GUARD, TraitIds.GROUP_IDENTITY,
                TraitIds.ICON_CAPITAL_GUARD, Rarity.R2_Epic, TraitType.Other);
        library.get(TraitIds.CAPITAL_GUARD).path_icon = TraitIds.ICON_CAPITAL_GUARD;
        AddStat(TraitIds.CAPITAL_GUARD, StatMultiplierHealth, LineageRules.CAPITAL_GUARD_HEALTH);
        AddStat(TraitIds.CAPITAL_GUARD, StatArmor, LineageRules.CAPITAL_GUARD_ARMOR);
        AddStat(TraitIds.CAPITAL_GUARD, StatMultiplierDamage, LineageRules.CAPITAL_GUARD_DAMAGE);
        AddStat(TraitIds.CAPITAL_GUARD, "multiplier_stamina", LineageRules.CAPITAL_GUARD_STAMINA);
        AddStat(TraitIds.CAPITAL_GUARD, StatMultiplierSpeed, LineageRules.CAPITAL_GUARD_SPEED);
        AddStat(TraitIds.CAPITAL_GUARD, StatMultiplierAttackSpeed, LineageRules.CAPITAL_GUARD_ATTACK_SPEED);

        // 本人的身份与配偶待遇只授最高一档（T2.8）。
        if (library.get(TraitIds.NOBLE_WOMAN) == null)
        {
            AddActor(library, TraitIds.NOBLE_WOMAN, TraitIds.GROUP_IDENTITY, TraitIds.ICON_CONSORT,
                Rarity.R1_Rare, TraitType.Other);
            AddStat(TraitIds.NOBLE_WOMAN, StatLifespan, LineageRules.CONSORT_LIFESPAN);
        }
        if (library.get(TraitIds.PEERESS) == null)
        {
            AddActor(library, TraitIds.PEERESS, TraitIds.GROUP_IDENTITY, TraitIds.ICON_CONSORT,
                Rarity.R2_Epic, TraitType.Other);
            AddStat(TraitIds.PEERESS, StatLifespan, LineageRules.CONSORT_LIFESPAN);
        }

        // 命妇两档只差子女上限保底与稀有度；寿命统一 +5（用户裁决），国夫人 +8。
        // 三者互斥、国夫人优先；授予对象是配偶（Actor.lover），不是门第成员本人。
        if (library.get(TraitIds.CONSORT) == null)
        {
            AddActor(library, TraitIds.CONSORT, TraitIds.GROUP_IDENTITY, TraitIds.ICON_CONSORT,
                Rarity.R1_Rare, TraitType.Other);
            AddStat(TraitIds.CONSORT, StatLifespan, LineageRules.CONSORT_LIFESPAN);
            AddOpposite(TraitIds.CONSORT, TraitIds.CONSORT_HIGH);
            AddOpposite(TraitIds.CONSORT, TraitIds.CONSORT_QUEEN);
        }

        if (library.get(TraitIds.CONSORT_HIGH) == null)
        {
            AddActor(library, TraitIds.CONSORT_HIGH, TraitIds.GROUP_IDENTITY, TraitIds.ICON_CONSORT,
                Rarity.R2_Epic, TraitType.Other);
            AddStat(TraitIds.CONSORT_HIGH, StatLifespan, LineageRules.CONSORT_LIFESPAN);
            AddOpposite(TraitIds.CONSORT_HIGH, TraitIds.CONSORT);
            AddOpposite(TraitIds.CONSORT_HIGH, TraitIds.CONSORT_QUEEN);
        }

        if (library.get(TraitIds.CONSORT_QUEEN) == null)
        {
            AddActor(library, TraitIds.CONSORT_QUEEN, TraitIds.GROUP_IDENTITY, TraitIds.ICON_CONSORT_QUEEN,
                Rarity.R3_Legendary, TraitType.Other);
            AddStat(TraitIds.CONSORT_QUEEN, StatLifespan, LineageRules.CONSORT_QUEEN_LIFESPAN);
            AddOpposite(TraitIds.CONSORT_QUEEN, TraitIds.CONSORT);
            AddOpposite(TraitIds.CONSORT_QUEEN, TraitIds.CONSORT_HIGH);
        }

        // ── 帝制身份五条（宪法 5.8、分则 T2.9–T2.13，2026-11-21）────────
        // 皇帝替换国君、皇后替换国夫人、太子替换储君；僭主与失鼎是事迹状态，不占职位。
        if (library.get(TraitIds.EMPEROR) == null)
        {
            AddActor(library, TraitIds.EMPEROR, TraitIds.GROUP_IDENTITY, TraitIds.ICON_EMPEROR,
                Rarity.R3_Legendary, TraitType.Other);
            AddStat(TraitIds.EMPEROR, StatDiplomacy, 3f);
            AddStat(TraitIds.EMPEROR, StatStewardship, 3f);
            AddStat(TraitIds.EMPEROR, StatCities, 5f);
            AddStat(TraitIds.EMPEROR, StatIntelligence, 2f);
        }

        if (library.get(TraitIds.EMPRESS) == null)
        {
            AddActor(library, TraitIds.EMPRESS, TraitIds.GROUP_IDENTITY, TraitIds.ICON_EMPRESS,
                Rarity.R3_Legendary, TraitType.Other);
            AddStat(TraitIds.EMPRESS, StatLifespan, LineageRules.EMPRESS_LIFESPAN);
            // 子女上限保底不走 stats：由 OffspringFloorPatch 按档位抬 getMaxOffspring 的返回值（T6.5），
            // 写进 offspring 会变成永久加数，四十五岁后也不随年龄衰减。
        }

        if (library.get(TraitIds.CROWN_PRINCE) == null)
        {
            AddActor(library, TraitIds.CROWN_PRINCE, TraitIds.GROUP_IDENTITY, TraitIds.ICON_CROWN_PRINCE,
                Rarity.R2_Epic, TraitType.Other);
            AddStat(TraitIds.CROWN_PRINCE, StatDiplomacy, 3f);
            AddStat(TraitIds.CROWN_PRINCE, StatIntelligence, 2f);
        }

        if (library.get(TraitIds.USURPER) == null)
        {
            AddActor(library, TraitIds.USURPER, TraitIds.GROUP_IDENTITY, TraitIds.ICON_USURPER,
                Rarity.R2_Epic, TraitType.Negative);
            AddStat(TraitIds.USURPER, StatDiplomacy, -4f);
            AddStat(TraitIds.USURPER, StatStewardship, 2f);
            AddStat(TraitIds.USURPER, StatIntelligence, 1f);
        }

        if (library.get(TraitIds.LOST_MANDATE) == null)
        {
            AddActor(library, TraitIds.LOST_MANDATE, TraitIds.GROUP_IDENTITY, TraitIds.ICON_LOST_MANDATE,
                Rarity.R2_Epic, TraitType.Negative);
            AddStat(TraitIds.LOST_MANDATE, StatDiplomacy, -5f);
            AddStat(TraitIds.LOST_MANDATE, StatStewardship, -2f);
        }

        // 互斥对必须双向写：addTrait 的「先得者胜」查的是目标特质自己的相反表。
        // 皇帝压国君、皇后压国夫人、太子压储君；三条都在对账里靠授予次序决出。
        AddOpposite(TraitIds.EMPEROR, TraitIds.SOVEREIGN);
        AddOpposite(TraitIds.SOVEREIGN, TraitIds.EMPEROR);
        AddOpposite(TraitIds.NOBLE_WOMAN, TraitIds.PEERESS);
        AddOpposite(TraitIds.PEERESS, TraitIds.NOBLE_WOMAN);
        foreach (string marriage in new[] { TraitIds.CONSORT, TraitIds.CONSORT_HIGH, TraitIds.CONSORT_QUEEN, TraitIds.EMPRESS })
        {
            AddOpposite(TraitIds.NOBLE_WOMAN, marriage);
            AddOpposite(marriage, TraitIds.NOBLE_WOMAN);
            AddOpposite(TraitIds.PEERESS, marriage);
            AddOpposite(marriage, TraitIds.PEERESS);
        }
        AddOpposite(TraitIds.EMPRESS, TraitIds.CONSORT_QUEEN);
        AddOpposite(TraitIds.CONSORT_QUEEN, TraitIds.EMPRESS);
        AddOpposite(TraitIds.CROWN_PRINCE, TraitIds.HEIR);
        AddOpposite(TraitIds.HEIR, TraitIds.CROWN_PRINCE);

        // ── 天生禀性（分则 T3）：独立出生掷骰，顶级禀性不遗传 ──
        AddNature(TraitIds.SUN_FACE, TraitIds.ICON_SUN_FACE, Rarity.R3_Legendary, pInheritRate: 0, pRegen: LineageRules.TRAIT_REGEN_SUN_FACE);
        if (library.get(TraitIds.SUN_FACE) != null)
        {
            AddStat(TraitIds.SUN_FACE, StatDiplomacy, 35f);
            AddStat(TraitIds.SUN_FACE, StatWarfare, 35f);
            AddStat(TraitIds.SUN_FACE, StatStewardship, 35f);
            AddStat(TraitIds.SUN_FACE, StatCities, 8f);
            AddStat(TraitIds.SUN_FACE, StatIntelligence, 35f);
            // 帝王广嗣：宗法制最重子嗣绵延，给档位里最稀的一条加生育（少量）
            AddStat(TraitIds.SUN_FACE, StatBirthRate, 1f);
            AddStat(TraitIds.SUN_FACE, StatOffspring, 0.25f);
        }

        // 天纵之才：生而知之。主项智力 20+ 一绿，余项落在 5–8 的点缀；战力为 0——才具不在兵事。
        AddNature(TraitIds.PRODIGY, TraitIds.ICON_PRODIGY, Rarity.R3_Legendary, LineageRules.TRAIT_BONUS_INHERIT_RATE);
        if (library.get(TraitIds.PRODIGY) != null)
        {
            AddStat(TraitIds.PRODIGY, StatIntelligence, 20f);
            AddStat(TraitIds.PRODIGY, StatStewardship, 8f);
            AddStat(TraitIds.PRODIGY, StatCities, 5f);
            AddStat(TraitIds.PRODIGY, StatDiplomacy, 5f);
        }

        AddNature(TraitIds.SAINT, TraitIds.ICON_SAINT, Rarity.R2_Epic, LineageRules.TRAIT_BONUS_INHERIT_RATE);
        if (library.get(TraitIds.SAINT) != null)
        {
            AddStat(TraitIds.SAINT, StatDiplomacy, 7f);
            AddStat(TraitIds.SAINT, StatCities, 3f);
            AddStat(TraitIds.SAINT, StatIntelligence, 5f);
            // 大德必得其寿（《中庸》）
            AddStat(TraitIds.SAINT, StatLifespan, 5f);
            // 互斥对（分则 T3.5）：圣质是德性，与一切恶性不相容——沉猜、刚戾、悖逆。
            // 先得者胜由此门保证，不传 addTrait(t, true)；反向声明在对方那条里。
            AddOpposite(TraitIds.SAINT, TraitIds.SUSPICIOUS);
            AddOpposite(TraitIds.SAINT, TraitIds.FIERCE);
            AddOpposite(TraitIds.SAINT, TraitIds.REBEL);
        }

        // 龙凤之姿：主项为外交，兼具智略与管理。
        AddNature(TraitIds.PHOENIX, TraitIds.ICON_PHOENIX, Rarity.R3_Legendary, LineageRules.TRAIT_BONUS_INHERIT_RATE);
        if (library.get(TraitIds.PHOENIX) != null)
        {
            AddStat(TraitIds.PHOENIX, StatDiplomacy, 26f);
            AddStat(TraitIds.PHOENIX, StatIntelligence, 10f);
            AddStat(TraitIds.PHOENIX, StatStewardship, 6f);
            AddStat(TraitIds.PHOENIX, StatCities, 4f);
            AddStat(TraitIds.PHOENIX, StatWarfare, 2f);
        }

        AddNature(TraitIds.FIERCE, TraitIds.ICON_FIERCE, Rarity.R1_Rare);
        if (library.get(TraitIds.FIERCE) != null)
        {
            AddStat(TraitIds.FIERCE, StatAggression, 2f * LineageRules.TRAIT_PERSONALITY_STEP);
            AddStat(TraitIds.FIERCE, StatDiplomacy, -1f);
            // 狠戾者出手不容情：少量暴击，作恶性的对冲
            AddStat(TraitIds.FIERCE, StatCritical, 0.05f);
            // 刚戾与圣质互斥（分则 T3.5）：德性不放纵暴戾
            AddOpposite(TraitIds.FIERCE, TraitIds.SAINT);
        }

        AddNature(TraitIds.SUSPICIOUS, TraitIds.ICON_SUSPICIOUS, Rarity.R1_Rare);
        if (library.get(TraitIds.SUSPICIOUS) != null)
        {
            AddStat(TraitIds.SUSPICIOUS, StatRationality, -2f * LineageRules.TRAIT_PERSONALITY_STEP);
            AddStat(TraitIds.SUSPICIOUS, StatDiplomacy, -1f);
            AddOpposite(TraitIds.SUSPICIOUS, TraitIds.SAINT);
        }

        // 天子气重治国与统军。称帝资格仍依宪法 5.8。
        AddNature(TraitIds.MANDATE, TraitIds.ICON_MANDATE, Rarity.R3_Legendary, pInheritRate: 0, pRegen: LineageRules.TRAIT_REGEN_MANDATE);
        if (library.get(TraitIds.MANDATE) != null)
        {
            AddStat(TraitIds.MANDATE, StatDiplomacy, 35f);
            AddStat(TraitIds.MANDATE, StatIntelligence, 10f);
            AddStat(TraitIds.MANDATE, StatStewardship, 40f);
            AddStat(TraitIds.MANDATE, StatCities, 10f);
            AddStat(TraitIds.MANDATE, StatWarfare, 35f);
            AddStat(TraitIds.MANDATE, StatMultiplierHealth, 0.30f);
            AddStat(TraitIds.MANDATE, StatMultiplierDamage, 0.25f);
            AddStat(TraitIds.MANDATE, StatMultiplierSpeed, 0.15f);
            AddStat(TraitIds.MANDATE, StatCritical, 0.10f);
            AddStat(TraitIds.MANDATE, StatLifespan, 3f);
        }

        // 霸王的数值见分则 T3.6、T3.9，战斗命中规则由 HegemonCombatPatch 接入。
        AddNature(TraitIds.HEGEMON, TraitIds.ICON_HEGEMON, Rarity.R3_Legendary, pInheritRate: 0, pRegen: LineageRules.TRAIT_REGEN_HEGEMON);
        if (library.get(TraitIds.HEGEMON) != null)
        {
            AddStat(TraitIds.HEGEMON, StatWarfare, 40f);
            AddStat(TraitIds.HEGEMON, StatStewardship, 2f);
            AddStat(TraitIds.HEGEMON, StatCities, 3f);
            AddStat(TraitIds.HEGEMON, StatIntelligence, 2f);
            AddStat(TraitIds.HEGEMON, StatDamage, 80f);
            AddStat(TraitIds.HEGEMON, StatMultiplierHealth, 8f);
            AddStat(TraitIds.HEGEMON, StatMultiplierDamage, 4.5f);
            AddStat(TraitIds.HEGEMON, StatMultiplierAttackSpeed, 0.50f);
            AddStat(TraitIds.HEGEMON, StatArmor, 25f);
            AddStat(TraitIds.HEGEMON, StatMultiplierSpeed, 0.20f);
            AddStat(TraitIds.HEGEMON, StatCritical, 0.15f);
            AddStat(TraitIds.HEGEMON, StatScale, 0.15f);
            AddStat(TraitIds.HEGEMON, StatAggression, 2f * LineageRules.TRAIT_PERSONALITY_STEP);
            AddStat(TraitIds.HEGEMON, StatDiplomacy, -2f);
        }

        // ── 后天德行四条（分则 T4）：走原版成年突变池 ──
        AddVirtue(library, TraitIds.FILIAL, TraitIds.ICON_FILIAL, Rarity.R1_Rare,
            LineageRules.TRAIT_RATE_FILIAL, TraitType.Positive);
        if (library.get(TraitIds.FILIAL) != null)
        {
            AddStat(TraitIds.FILIAL, StatDiplomacy, 2f);
            // 「不孝有三，无后为大」：着意嗣续
            AddStat(TraitIds.FILIAL, StatOffspring, 0.2f);
            AddStat(TraitIds.FILIAL, StatAggression, -1f * LineageRules.TRAIT_PERSONALITY_STEP);
            AddOpposite(TraitIds.FILIAL, TraitIds.REBEL);
        }

        AddVirtue(library, TraitIds.THRIFTY, TraitIds.ICON_THRIFTY, Rarity.R1_Rare,
            LineageRules.TRAIT_RATE_THRIFTY, TraitType.Positive);
        if (library.get(TraitIds.THRIFTY) != null)
        {
            AddStat(TraitIds.THRIFTY, StatStewardship, 2f);
            AddStat(TraitIds.THRIFTY, StatCities, 1f);
            // 起居有节，不伤其身
            AddStat(TraitIds.THRIFTY, StatLifespan, 3f);
        }

        AddVirtue(library, TraitIds.REBEL, TraitIds.ICON_REBEL, Rarity.R1_Rare,
            LineageRules.TRAIT_RATE_REBEL, TraitType.Negative);
        if (library.get(TraitIds.REBEL) != null)
        {
            AddStat(TraitIds.REBEL, StatAggression, 2f * LineageRules.TRAIT_PERSONALITY_STEP);
            AddStat(TraitIds.REBEL, StatDiplomacy, -2f);
            AddOpposite(TraitIds.REBEL, TraitIds.FILIAL);
            // 悖逆与圣质互斥（分则 T3.5）
            AddOpposite(TraitIds.REBEL, TraitIds.SAINT);
        }

        // 雄才大略：侧重军事（战力 10），兼及军资调度（管理 5）与庙算（智力 3）。
        AddVirtue(library, TraitIds.STRATEGIST, TraitIds.ICON_STRATEGIST, Rarity.R3_Legendary,
            LineageRules.TRAIT_RATE_STRATEGIST, TraitType.Positive);
        if (library.get(TraitIds.STRATEGIST) != null)
        {
            AddStat(TraitIds.STRATEGIST, StatWarfare, 16f);
            AddStat(TraitIds.STRATEGIST, StatStewardship, 8f);
            AddStat(TraitIds.STRATEGIST, StatCities, 6f);
            AddStat(TraitIds.STRATEGIST, StatIntelligence, 5f);
            // 临阵决机，一击制胜
            AddStat(TraitIds.STRATEGIST, StatCritical, 0.05f);
        }

        const int personalityRate = LineageRules.TRAIT_RATE_USURPATION_PERSONALITY;
        AddVirtue(library, TraitIds.COVETOUS, TraitIds.ICON_COVETOUS, Rarity.R1_Rare, personalityRate, TraitType.Other);
        AddVirtue(library, TraitIds.LOYAL, TraitIds.ICON_LOYAL, Rarity.R1_Rare, personalityRate, TraitType.Other);
        AddVirtue(library, TraitIds.DOMINEERING, TraitIds.ICON_DOMINEERING, Rarity.R1_Rare, personalityRate, TraitType.Other);
        AddVirtue(library, TraitIds.ORDERLY, TraitIds.ICON_ORDERLY, Rarity.R1_Rare, personalityRate, TraitType.Other);
        AddVirtue(library, TraitIds.DELIBERATE, TraitIds.ICON_DELIBERATE, Rarity.R1_Rare, personalityRate, TraitType.Other);
        AddVirtue(library, TraitIds.RISK_TAKING, TraitIds.ICON_RISK_TAKING, Rarity.R1_Rare, personalityRate, TraitType.Other);
        AddVirtue(library, TraitIds.STRENGTH_ADMIRING, TraitIds.ICON_STRENGTH_ADMIRING, Rarity.R1_Rare, personalityRate, TraitType.Other);
        AddVirtue(library, TraitIds.MERCIFUL, TraitIds.ICON_MERCIFUL, Rarity.R1_Rare, personalityRate, TraitType.Other);
        AddOpposite(TraitIds.DELIBERATE, TraitIds.RISK_TAKING);
        AddOpposite(TraitIds.RISK_TAKING, TraitIds.DELIBERATE);
        AddOpposite(TraitIds.MERCIFUL, TraitIds.VANILLA_CRUEL);
        AddOpposite(TraitIds.MERCIFUL, TraitIds.VANILLA_BLOODLUST);
    }

    private static void EnsureClanTraits()
    {
        ClanTraitLibrary library = AssetManager.clan_traits;
        if (library == null) return;

        if (!GroupsReady(AssetManager.clan_trait_groups, AllClanGroupIds, "氏族")) return;

        AddEthos(library, TraitIds.ETHOS_MARTIAL, TraitIds.ICON_ETHOS_MARTIAL, 40);
        AddClanStat(TraitIds.ETHOS_MARTIAL, StatWarfare, LineageRules.ETHOS_MARTIAL_WARFARE);
        AddClanStat(TraitIds.ETHOS_MARTIAL, StatMultiplierDamage, LineageRules.ETHOS_MARTIAL_DAMAGE);
        AddEthos(library, TraitIds.ETHOS_SCHOLAR, TraitIds.ICON_ETHOS_SCHOLAR, 30);
        AddClanStat(TraitIds.ETHOS_SCHOLAR, StatIntelligence, LineageRules.ETHOS_SCHOLAR_INTELLIGENCE);
        AddClanStat(TraitIds.ETHOS_SCHOLAR, StatDiplomacy, LineageRules.ETHOS_SCHOLAR_DIPLOMACY);
        AddEthos(library, TraitIds.ETHOS_CIVIC, TraitIds.ICON_ETHOS_CIVIC, 20);
        AddClanStat(TraitIds.ETHOS_CIVIC, StatStewardship, LineageRules.ETHOS_CIVIC_STEWARDSHIP);
        AddClanStat(TraitIds.ETHOS_CIVIC, StatCities, LineageRules.ETHOS_CIVIC_CITIES);
        AddClanStat(TraitIds.ETHOS_CIVIC, StatDiplomacy, LineageRules.ETHOS_CIVIC_DIPLOMACY);
        AddEthos(library, TraitIds.ETHOS_WARLORD, TraitIds.ICON_ETHOS_WARLORD, 10);
        AddClanStat(TraitIds.ETHOS_WARLORD, StatWarfare, LineageRules.ETHOS_WARLORD_WARFARE);
        AddClanStat(TraitIds.ETHOS_WARLORD, StatAggression, LineageRules.ETHOS_WARLORD_AGGRESSION);
        AddClanStat(TraitIds.ETHOS_WARLORD, StatDiplomacy, LineageRules.ETHOS_WARLORD_DIPLOMACY);

        // 门第与皇家身份各自生效。高门、甲族暂用旧图，待遇先沿世族基准。
        AddTier(library, TraitIds.TIER_HUMBLE, TraitIds.ICON_TIER_HUMBLE, Rarity.R0_Normal, 10);
        AddTier(library, TraitIds.TIER_NOTED, TraitIds.ICON_TIER_NOTED, Rarity.R1_Rare, 20);
        AddClanStat(TraitIds.TIER_NOTED, StatLifespan, 3f);
        AddTier(library, TraitIds.TIER_MINISTER, TraitIds.ICON_TIER_MINISTER, Rarity.R2_Epic, 30);
        AddTier(library, TraitIds.TIER_HIGH, TraitIds.ICON_TIER_ROYAL, Rarity.R3_Legendary, 40);
        AddTier(library, TraitIds.TIER_FIRST, TraitIds.ICON_TIER_IMPERIAL, Rarity.R3_Legendary, 50);
        foreach (string id in new[] { TraitIds.TIER_MINISTER, TraitIds.TIER_HIGH, TraitIds.TIER_FIRST })
        {
            AddClanStat(id, StatLifespan, 5f);
            AddClanStat(id, StatMultiplierHealth, 0.1f);
        }

        AddTier(library, TraitIds.TIER_ROYAL, TraitIds.ICON_TIER_ROYAL, Rarity.R3_Legendary, 60);
        if (library.get(TraitIds.TIER_ROYAL) != null)
        {
            AddClanStat(TraitIds.TIER_ROYAL, StatLifespan, 7f);
            AddClanStat(TraitIds.TIER_ROYAL, StatMultiplierHealth, 0.2f);
        }

        AddTier(library, TraitIds.TIER_IMPERIAL, TraitIds.ICON_TIER_IMPERIAL, Rarity.R3_Legendary, 70);
        if (library.get(TraitIds.TIER_IMPERIAL) != null)
        {
            AddClanStat(TraitIds.TIER_IMPERIAL, StatLifespan, 10f);
            AddClanStat(TraitIds.TIER_IMPERIAL, StatMultiplierHealth, 0.3f);
        }

        // 瓜瓞绵绵（分则 T6）：手动授予、可收回、不进随机池。
        if (library.get(TraitIds.FRUITFUL) == null)
        {
            ClanTrait fruitful = new ClanTrait();
            fruitful.id = TraitIds.FRUITFUL;
            fruitful.path_icon = TraitIds.ICON_FRUITFUL;
            fruitful.group_id = TraitIds.GROUP_BOUNTY;
            fruitful.rarity = Rarity.R2_Epic;
            fruitful.needs_to_be_explored = false;
            fruitful.show_for_unlockables_ui = false;
            fruitful.show_in_knowledge_window = false;
            fruitful.spawn_random_trait_allowed = false;
            fruitful.can_be_given = true;
            fruitful.can_be_removed = true;
            ClanTrait added = library.add(fruitful);
            AddClanStat(added, StatOffspringCap, LineageRules.TRAIT_FRUITFUL_OFFSPRING_CAP);
            AddClanStat(added, StatMultiplierHealth, LineageRules.TRAIT_FRUITFUL_HEALTH);
            AddClanStat(added, StatLifespan, LineageRules.TRAIT_FRUITFUL_LIFESPAN);
        }
    }

    /// <summary>成年德行池：按 rate_acquire_grow_up 重建成精确倍数，重复 linkAssets 也不会翻倍。</summary>
    private static void EnsurePools()
    {
        ActorTraitLibrary library = AssetManager.traits;
        if (library == null) return;

        List<ActorTrait> grow_up = library.pot_traits_growup;
        if (grow_up != null)
        {
            grow_up.RemoveAll(IsGrowUpTrait);
            List<ActorTrait> all = library.list;
            for (int i = 0; i < all.Count; i++)
            {
                ActorTrait trait = all[i];
                if (!IsGrowUpTrait(trait)) continue;
                for (int n = 0; n < trait.rate_acquire_grow_up; n++) grow_up.Add(trait);
            }
        }

        // 禀性与身份不靠原版出生池（分则 T3.4）：原版 pot_traits_birth 在文明种族里
        // 被 mutation=0 闸死，禀性改由 TraitLifecycle.RollBirthTraits 自掷；这里清干净，
        // 防止将来有人给禀性填了 rate_birth 又回到「永远不出现」的旧路上。
        List<ActorTrait> birth = library.pot_traits_birth;
        if (birth != null) birth.RemoveAll(IsNotBirthPoolTrait);
    }

    private static bool IsGrowUpTrait(ActorTrait pTrait)
    {
        return pTrait != null && (TraitIds.IsVirtue(pTrait.id) || TraitIds.IsUsurpationPersonality(pTrait.id));
    }

    private static bool IsNotBirthPoolTrait(ActorTrait pTrait)
    {
        if (pTrait == null) return false;
        return IsMine(pTrait.id);
    }

    private static void AddNature(string pId, string pIcon, Rarity pRarity,
        int pInheritRate = LineageRules.TRAIT_INHERIT_RATE, float pRegen = 0f)
    {
        ActorTraitLibrary library = AssetManager.traits;
        if (library == null) return;

        ActorTrait trait = library.get(pId);
        if (trait == null)
        {
            trait = NewActor(pId, TraitIds.GROUP_NATURE, pIcon, pRarity,
                pId == TraitIds.FIERCE || pId == TraitIds.SUSPICIOUS ? TraitType.Negative : TraitType.Positive);
            library.add(trait);
        }

        // BabyHelper 的遗传和克隆均检查这两个权重，重入时也要同步已有资产。
        trait.rate_birth = 0;
        trait.rate_inherit = pInheritRate;
        if (pRegen > 0f)
        {
            trait.special_effect_interval = LineageRules.TRAIT_REGEN_INTERVAL;
            trait.action_special_effect = (target, tile) =>
            {
                if (target is Actor actor && actor.isAlive()) actor.restoreHealthPercent(pRegen);
                return true;
            };
        }
    }

    private static void AddVirtue(ActorTraitLibrary pLibrary, string pId, string pIcon, Rarity pRarity,
        int pRate, TraitType pType)
    {
        if (pLibrary.get(pId) != null) return;

        ActorTrait trait = NewActor(pId, TraitIds.GROUP_VIRTUE, pIcon, pRarity, pType);
        trait.rate_acquire_grow_up = pRate;
        // 原版成年突变对 sapient 之外的生物也开（random.acquire_grow_up_sapient_only 可关），
        // 德行只给人（分则 T1.5）。
        trait.acquire_grow_up_sapient_only = true;
        pLibrary.add(trait);
    }

    private static ActorTrait NewActor(string pId, string pGroup, string pIcon, Rarity pRarity,
        TraitType pType)
    {
        return NewActorLibraryEntry(pId, pGroup, pIcon, pRarity, pType);
    }

    /// <summary>身份四特质：与禀性德行同一套构造，差别只在分组与互斥。</summary>
    private static ActorTrait AddActor(ActorTraitLibrary pLibrary, string pId, string pGroup,
        string pIcon, Rarity pRarity, TraitType pType)
    {
        ActorTrait trait = NewActorLibraryEntry(pId, pGroup, pIcon, pRarity, pType);
        return pLibrary.add(trait);
    }

    private static ActorTrait NewActorLibraryEntry(string pId, string pGroup, string pIcon,
        Rarity pRarity, TraitType pType)
    {
        ActorTrait trait = new ActorTrait();
        trait.id = pId;
        trait.path_icon = pIcon;
        trait.group_id = pGroup;
        trait.rarity = pRarity;
        trait.type = pType;
        // 在 post_init 之后加入的资产不会自动跑 autoSetRarity：显式关掉「待探索」，
        // 否则特质栏会把它当未发现内容藏起来。
        trait.needs_to_be_explored = false;
        trait.show_for_unlockables_ui = false;
        trait.show_in_knowledge_window = false;
        trait.spawn_random_trait_allowed = false;
        // 玩家可在特质编辑页手动增删（分则 T1.9）：编辑器只看 can_be_given，
        // 为 false 时点击直接 return，特质等于玩家碰不到。自动授予走同一批资产，
        // 玩家改错由年度对账自愈。
        trait.can_be_given = true;
        trait.can_be_removed = true;
        return trait;
    }

    private static void AddTier(ClanTraitLibrary pLibrary, string pId, string pIcon, Rarity pRarity,
        int pPriority)
    {
        if (pLibrary.get(pId) != null) return;

        ClanTrait trait = new ClanTrait();
        trait.id = pId;
        trait.path_icon = pIcon;
        trait.group_id = TraitIds.IsPedigreeTier(pId) ? TraitIds.GROUP_PEDIGREE : TraitIds.GROUP_HOUSE;
        trait.rarity = pRarity;
        // 编辑器 getOrderedAugmentationsList 先比 priority（降序）再比 id 序数，
        trait.priority = pPriority;
        trait.needs_to_be_explored = false;
        trait.show_for_unlockables_ui = false;
        trait.show_in_knowledge_window = false;
        trait.spawn_random_trait_allowed = false;
        // 门第也一样可手动授予与收回（沙盒）；次年对账按账本重算，改错自愈。
        trait.can_be_given = true;
        trait.can_be_removed = true;
        pLibrary.add(trait);
    }

    private static void AddEthos(ClanTraitLibrary pLibrary, string pId, string pIcon, int pPriority)
    {
        ClanTrait trait = pLibrary.get(pId);
        if (trait == null)
        {
            trait = new ClanTrait { id = pId, path_icon = pIcon, group_id = TraitIds.GROUP_ETHOS,
                rarity = Rarity.R2_Epic, priority = pPriority, needs_to_be_explored = false,
                show_for_unlockables_ui = false, show_in_knowledge_window = false,
                spawn_random_trait_allowed = false, can_be_given = true, can_be_removed = true,
                special_locale_id = "trait_" + pId, special_locale_description = "trait_" + pId + "_info",
                special_locale_description_2 = "trait_" + pId + "_info_2" };
            pLibrary.add(trait);
        }
    }

    private static void ResolveEthosOpposites()
    {
        // 本模组在原版 linkAssets 后注册，必须同时补 opposite_list 与实际判定用的集合。
        foreach (string id in AllClanTraitIds)
        {
            if (!TraitIds.IsEthos(id)) continue;
            ClanTrait trait = GetClan(id);
            if (trait == null) continue;
            HashSet<ClanTrait> opposites = new HashSet<ClanTrait>();
            foreach (string other in AllClanTraitIds)
            {
                if (other == id || !TraitIds.IsEthos(other)) continue;
                if (trait.opposite_list == null || !trait.opposite_list.Contains(other)) trait.addOpposite(other);
                ClanTrait asset = GetClan(other);
                if (asset != null) opposites.Add(asset);
            }
            trait.opposite_traits = opposites;
        }
    }

    private static void AddStat(string pTraitId, string pKey, float pValue)
    {
        ActorTrait trait = GetActor(pTraitId);
        if (trait == null || trait.base_stats == null) return;
        trait.base_stats[pKey] = pValue;
    }

    private static void AddClanStat(string pTraitId, string pKey, float pValue)
    {
        ClanTrait trait = GetClan(pTraitId);
        if (trait == null) return;
        AddClanStat(trait, pKey, pValue);
    }

    /// <summary>
    /// 氏族特质数值写**不带性别**的 base_stats（分则 T1.6）。
    /// Clan.recalcBaseStats 里 base（合并各特质的 base_stats）先算，再并 male/female 两份；
    /// Actor.recalcBaseStats 先吃 clan.base_stats 再按性别吃 gendered 那份，两性都生效。
    /// 写 male/female 两份会让 TooltipLibrary.showClanTrait 把两条都当额外行渲染，出现双倍显示。
    /// </summary>
    private static void AddClanStat(ClanTrait pTrait, string pKey, float pValue)
    {
        if (pTrait == null) return;
        if (pTrait.base_stats == null) pTrait.base_stats = new BaseStats();
        pTrait.base_stats[pKey] = pValue;
    }

    private static void AddOpposite(string pTraitId, string pOppositeId)
    {
        ActorTrait trait = GetActor(pTraitId);
        if (trait == null) return;
        // BaseTrait.addOpposite 只做 list.Add，不去重；Ensure 每个年度巡检都会再走一遍，
        // 不在这里挡一道，相反表会随年数线性增长（圣质每年 +3），还跟着存档一起变大（T2.6）。
        if (trait.opposite_list != null && trait.opposite_list.Contains(pOppositeId)) return;
        trait.addOpposite(pOppositeId);
    }

    /// <summary>
    /// 启动自检（分则 T7.4）：缺资产、缺图标、缺文案都在日志里点名。
    /// 由 TraitLifecycle.ReconcileAll 在第一次年度巡检时调：那时世界与文案都已就位，
    /// 不会误报；_validated 保证只跑一次，热重载不刷屏。
    /// </summary>
    internal static void ValidateOnce()
    {
        if (_validated) return;
        _validated = true;

        for (int i = 0; i < AllActorTraitIds.Length; i++)
        {
            ActorTrait trait = GetActor(AllActorTraitIds[i]);
            if (trait == null)
            {
                Debug.LogWarning("[CN_Lineage] 特质资产缺失：" + AllActorTraitIds[i]);
                continue;
            }
            CheckIcon(trait.path_icon);
            CheckLocale("trait_" + trait.id);
            CheckLocale("trait_" + trait.id + "_info");
            // 第三段（T7.4a）：has_description_2 默认为真，tooltip 会读 _info_2，缺了就是空白一段。
            CheckLocale("trait_" + trait.id + "_info_2");
            // 分组查不到 = 编辑器建按钮时 dict_groups[group_id] 抛 KeyNotFound，整个特质栏空白。
            if (trait.getGroup() == null)
            {
                Debug.LogWarning("[CN_Lineage] 特质分组未注册：" + trait.id + " → " + trait.group_id);
            }
        }

        CheckGroupRegistry(AssetManager.trait_groups, AllActorGroupIds, "人物");
        CheckGroupRegistry(AssetManager.clan_trait_groups, AllClanGroupIds, "氏族");

        for (int i = 0; i < AllClanTraitIds.Length; i++)
        {
            ClanTrait trait = GetClan(AllClanTraitIds[i]);
            if (trait == null)
            {
                Debug.LogWarning("[CN_Lineage] 氏族特质资产缺失：" + AllClanTraitIds[i]);
                continue;
            }
            CheckIcon(trait.path_icon);
            string localePrefix = TraitIds.IsEthos(trait.id) ? "trait_" : "clan_trait_";
            CheckLocale(localePrefix + trait.id);
            CheckLocale(localePrefix + trait.id + "_info");
            CheckLocale(localePrefix + trait.id + "_info_2");
        }

        for (int i = 0; i < AllGroupNames.Length; i++) CheckLocale(AllGroupNames[i]);
    }

    /// <summary>分组自检：id 能查到、表里没有 id 为空的幽灵项（幽灵项会让整个特质编辑器崩掉）。</summary>
    private static void CheckGroupRegistry<T>(AssetLibrary<T> pLibrary, string[] pIds, string pWhat)
        where T : BaseCategoryAsset
    {
        if (pLibrary == null)
        {
            Debug.LogWarning("[CN_Lineage] " + pWhat + "特质分组库为空");
            return;
        }

        for (int i = 0; i < pIds.Length; i++)
        {
            if (pLibrary.get(pIds[i]) == null)
            {
                Debug.LogWarning("[CN_Lineage] " + pWhat + "特质分组缺失：" + pIds[i]);
            }
        }

        for (int i = 0; i < pLibrary.list.Count; i++)
        {
            T group = pLibrary.list[i];
            if (group == null || string.IsNullOrEmpty(group.id))
            {
                Debug.LogWarning("[CN_Lineage] " + pWhat + "特质分组表里有空 id 项（编辑器会整窗失败）");
                break;
            }
        }
    }

    private static void CheckIcon(string pPath)
    {
        if (string.IsNullOrEmpty(pPath))
        {
            Debug.LogWarning("[CN_Lineage] 特质图标未配置（TraitButton 没有纯文字回退）");
            return;
        }

        try
        {
            if (SpriteTextureLoader.getSprite(pPath) == null)
            {
                Debug.LogWarning("[CN_Lineage] 特质图标缺失：" + pPath);
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 特质图标读取失败：" + pPath + " / " + e.Message);
        }
    }

    private static void CheckLocale(string pKey)
    {
        if (!LocalizedTextManager.stringExists(pKey))
        {
            Debug.LogWarning("[CN_Lineage] 特质文案缺失：" + pKey);
        }
    }
}
