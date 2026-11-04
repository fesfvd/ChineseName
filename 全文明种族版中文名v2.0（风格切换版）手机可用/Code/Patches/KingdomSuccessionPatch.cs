using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 王位继承改为宗法顺序。
/// 原来 SuccessionTool.getKingFromRoyalClan 只是把族内按 created_time（外加各种继承文化特质）
/// 排个序取第一个，等价于「族内最年长者」，既不是嫡长也不是兄终弟及。
///
/// 这里接管选人环节：
///   候选池仍是皇家氏族成员（同王国、存活），排序交给 LineageRanker；
///   选不出来时返回 true，让原版继续走「首都城主 / 诸城自立」的兜底，不会把继承卡死。
/// </summary>
public class KingdomSuccessionPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(KingdomSuccessionPatch));

        harmony.Patch(AccessTools.Method(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromRoyalClan)),
            prefix: new HarmonyMethod(GetType(), nameof(pick_king)));

        // royal_clan_id 为 -1 时，原版不走 getKingFromRoyalClan，而是直接调这个函数用属性骰抓人。
        // 不接管它，「无王朝」阶段就仍然是掷骰决定王位。
        harmony.Patch(AccessTools.Method(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromLeaders)),
            prefix: new HarmonyMethod(GetType(), nameof(pick_from_leaders)));

        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.setKing)),
            postfix: new HarmonyMethod(GetType(), nameof(on_set_king)));

        // 缓存历代国王的血缘，供下一次继承使用
        harmony.Patch(AccessTools.Method(typeof(ai.behaviours.KingdomBehCheckKing), "execute"),
            postfix: new HarmonyMethod(GetType(), nameof(on_check_king)));

        if (LineageRules.DISABLE_SHATTERED_CROWN)
        {
            MethodInfo shattered = AccessTools.Method(typeof(ai.behaviours.KingdomBehCheckKing), "checkShatteredCrownEvent");
            if (shattered != null)
            {
                harmony.Patch(shattered, prefix: new HarmonyMethod(GetType(), nameof(skip_shattered_crown)));
            }
        }
    }

    [Hotfixable]
    private static bool pick_king(Kingdom pKingdom, Actor pExcludeActor, ref Actor __result)
    {
        if (pKingdom == null || pKingdom.data == null) return true;

        bool culture_matriarchy = pKingdom.hasCulture() && KinUtils.IsMatriarchy(pKingdom.culture);

        Clan clan = null;
        if (pKingdom.data.royal_clan_id.hasValue())
        {
            clan = World.world.clans.get(pKingdom.data.royal_clan_id);
            if (clan != null && clan.isRekt()) clan = null;
        }

        // 没有皇家氏族可依（旧朝已灭、标识被清）：仍按宗法口径从本国城主里择人，
        // 而不是交回原版用属性骰抓一个。帝国可以换朝，但不必因此碎裂。
        if (clan == null)
        {
            HeirGenderMode fallback_mode = LineageRules.ResolveGenderMode(culture_matriarchy, null);
            Actor fallback = ExtinctionFinder.Pick(pKingdom, null, fallback_mode);
            if (fallback == null) return true;

            __result = fallback;
            return false;
        }

        // 性别方向由种族决定（精灵平权、母系种族女系、其余父系），文化母系特质只在非平权种族生效
        HeirGenderMode mode = LineageRules.ResolveGenderMode(culture_matriarchy, clan.data.original_actor_asset);
        bool female_line = mode == HeirGenderMode.Female;

        ResolvePrevious(pKingdom, pExcludeActor, female_line,
            out long prev_id, out long prev_parent, out long prev_partner, out int prev_generation);

        // 没有上一任血缘（旧档首次继位、或本朝第一位国王）：仍按族内长幼选，
        // 不交回原版按 created_time 排序。血缘档会自然落空，走同代与族内档。
        if (prev_id < 0L)
        {
            Actor eldest = LineageRanker.Pick(clan, -1L, -1L, -1L, 1, mode,
                actor => clan.fitToRule(actor, pKingdom));
            if (eldest == null) eldest = ExtinctionFinder.Pick(pKingdom, clan, mode);
            if (eldest == null) return true;

            __result = eldest;
            return false;
        }

        IEnumerable<Actor> royalBlood = CollectRoyalBloodExtras(pKingdom, prev_id, prev_parent, mode);
        Actor pick = LineageRanker.Pick(clan, prev_id, prev_parent, prev_partner, prev_generation, mode,
            actor => clan.fitToRule(actor, pKingdom), SuccessionKind.Kingship, royalBlood);

        // 族内无人：先立后（女系后代 → 其子女 → 本国城主），再谈裂国。
        // 原版在这里直接返回 null，多城王国会被 checkKingdomChaos 拆成若干小国。
        if (pick == null) pick = ExtinctionFinder.Pick(pKingdom, clan, mode);

        if (pick == null) return true;

        __result = pick;
        return false;
    }

    /// <summary>
    /// 皇家血亲不一定还在 Clan.units 里：哥哥可能已入别支、被逐、或只是族外成员。
    /// 这里只补两类最近的血亲进候选池，避免「有哥哥却传妹妹」：
    ///   1. 前任的子女（父亲或母亲 == 前任）
    ///   2. 前任的兄弟姐妹（父亲或母亲 == 前任的本线 parent）
    /// 仍由 LineageRuleCore 用父母双槽和谱系证明判断，不在这里直接指定继承人。
    /// </summary>
    private static IEnumerable<Actor> CollectRoyalBloodExtras(Kingdom pKingdom, long pPrevId,
                                                              long pPrevParent, HeirGenderMode pMode)
    {
        if (pKingdom == null || (pPrevId < 0L && pPrevParent < 0L)) yield break;

        bool femaleLine = pMode == HeirGenderMode.Female;
        bool equal = pMode == HeirGenderMode.Equal;

        List<Actor> units = World.world.units.units_only_alive;
        foreach (Actor actor in units)
        {
            if (actor == null || actor.data == null) continue;
            if (actor.isRekt() || !actor.isAlive()) continue;
            if (actor.kingdom != pKingdom) continue;

            long father = KinUtils.GetFatherId(actor);
            long mother = KinUtils.GetMotherId(actor);

            // 父系只认父线，母系只认母线；平权两侧都认。
            long lineParent = femaleLine ? mother : father;
            long otherParent = femaleLine ? father : mother;

            bool childOfPrev = lineParent == pPrevId || (equal && otherParent == pPrevId);
            bool siblingOfPrev = pPrevParent >= 0L &&
                                 (lineParent == pPrevParent || (equal && otherParent == pPrevParent));
            if (childOfPrev || siblingOfPrev) yield return actor;
        }
    }

    /// <summary>
    /// 无皇家氏族时从城主里择人。与王位共用「成人优先、同档年长」的口径，
    /// 替代原版的 attributeDice 掷骰。找不到人时返回 true，交回原版走裂国兜底。
    /// </summary>
    [Hotfixable]
    private static bool pick_from_leaders(Kingdom pKingdom, ref Actor __result)
    {
        if (!LineageRules.EXTINCTION_FALLBACK) return true;
        if (pKingdom == null || pKingdom.data == null) return true;

        bool culture_matriarchy = pKingdom.hasCulture() && KinUtils.IsMatriarchy(pKingdom.culture);
        HeirGenderMode mode = LineageRules.ResolveGenderMode(culture_matriarchy, null);

        Actor pick = ExtinctionFinder.Pick(pKingdom, null, mode);
        if (pick == null) return true;

        __result = pick;
        return false;
    }

    private static void ResolvePrevious(Kingdom pKingdom, Actor pExcludeActor, bool pFemaleLine,
                                        out long pId, out long pParent, out long pPartner, out int pGeneration)
    {
        pId = -1L;
        pParent = -1L;
        pPartner = -1L;
        pGeneration = 1;

        Actor previous = pExcludeActor;
        if (previous.isRekt()) previous = null;
        if (previous == null && !pKingdom.king.isRekt()) previous = pKingdom.king;

        if (previous != null && previous.data != null)
        {
            pId = previous.data.id;
            pParent = pFemaleLine ? KinUtils.GetMotherId(previous) : KinUtils.GetFatherId(previous);
            pPartner = KinUtils.GetPrimaryPartnerId(previous);
            pGeneration = previous.data.generation;
            return;
        }

        pKingdom.data.get(DataS.last_king_id, out pId, -1L);
        if (pId < 0L) return;

        pKingdom.data.get(DataS.last_king_father, out long father, -1L);
        pKingdom.data.get(DataS.last_king_mother, out long mother, -1L);
        pKingdom.data.get(DataS.last_king_partner, out pPartner, -1L);
        pKingdom.data.get(DataS.last_king_generation, out pGeneration, 1);

        pParent = pFemaleLine ? mother : father;
    }

    [Hotfixable]
    private static void on_set_king(Kingdom __instance, Actor pActor, bool pFromLoad)
    {
        if (__instance == null || __instance.data == null) return;
        if (pActor == null || pActor.data == null) return;

        __instance.data.set(DataS.last_king_id, pActor.data.id);
        __instance.data.set(DataS.last_king_father, KinUtils.GetFatherId(pActor));
        __instance.data.set(DataS.last_king_mother, KinUtils.GetMotherId(pActor));
        __instance.data.set(DataS.last_king_partner, KinUtils.GetPrimaryPartnerId(pActor));
        __instance.data.set(DataS.last_king_generation, pActor.data.generation);
    }

    /// <summary>
    /// 原版在旧皇家氏族灭绝时会把 royal_clan_id 清成 -1，连带把 setKing 刚指过去的新王朝一起抹掉。
    /// 这里在每次检查结束时补一次，保证「有国王就有皇家氏族」。
    /// </summary>
    private static void on_check_king(Kingdom pKingdom)
    {
        if (pKingdom == null || !pKingdom.hasKing()) return;
        pKingdom.trySetRoyalClan();
    }

    private static bool skip_shattered_crown()
    {
        return false;
    }
}
