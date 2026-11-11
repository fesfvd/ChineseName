using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 宗法亲属关系落地：
///   1. 记录父母（游戏只存两个父母槽位，不区分父母，这里补显式的 father_id / mother_id）；
///   2. 新生儿入族——原版只有「父母此刻是国王或城市领袖」才继承氏族，世系两代就断；
///   3. 家族归属跟着族属方向（父系随父、母系随母、精灵按法理层级），
///      否则「X氏家族」里全是别姓。
/// </summary>
public class PatriarchyPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(PatriarchyPatch));

        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.setParent1)),
            postfix: new HarmonyMethod(GetType(), nameof(on_set_parent1)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.setParent2)),
            postfix: new HarmonyMethod(GetType(), nameof(on_set_parent2)));
        harmony.Patch(AccessTools.Method(typeof(BabyMaker), nameof(BabyMaker.makeBaby)),
            postfix: new HarmonyMethod(GetType(), nameof(on_make_baby)));
        harmony.Patch(AccessTools.Method(typeof(BabyHelper), nameof(BabyHelper.applyParentsMeta)),
            postfix: new HarmonyMethod(GetType(), nameof(on_apply_parents_meta)));
    }

    private static void on_set_parent1(Actor __instance, Actor pParentActor)
    {
        try
        {
            KinUtils.RecordParent(__instance, pParentActor);
            GenealogyArchive.CaptureActor(pParentActor);
            GenealogyArchive.CaptureActor(__instance);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 记录父槽异常：" + e);
        }
    }

    private static void on_set_parent2(Actor __instance, Actor pActor)
    {
        try
        {
            KinUtils.RecordParent(__instance, pActor);
            GenealogyArchive.CaptureActor(pActor);
            GenealogyArchive.CaptureActor(__instance);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 记录母槽异常：" + e);
        }
    }

    private static void on_make_baby(Actor __0, Actor __1, Actor __result)
    {
        if (__result == null || __result.data == null || !__result.isSapient()) return;
        Actor father = __0 != null && __0.data.sex == ActorSex.Male ? __0
            : __1 != null && __1.data.sex == ActorSex.Male ? __1 : null;
        Actor mother = __0 != null && __0.data.sex == ActorSex.Female ? __0
            : __1 != null && __1.data.sex == ActorSex.Female ? __1 : null;
        GenealogyArchive.RecordBirthEvidence(__result, father, mother);
    }

    [Hotfixable]
    private static void on_apply_parents_meta(Actor pParent1, Actor pParent2, Actor pBaby)
    {
        try
        {
            SettleBirthMeta(pParent1, pParent2, pBaby);
        }
        catch (System.Exception e)
        {
            // 出生结算失败不能让原版 BabyHelper 崩掉。
            UnityEngine.Debug.LogWarning("[CN_Lineage] 出生宗法结算异常：" + e);
        }
    }

    private static void SettleBirthMeta(Actor pParent1, Actor pParent2, Actor pBaby)
    {
        if (pBaby == null || pBaby.data == null) return;
        if (!pBaby.isSapient()) return;

        Actor parent1 = KinUtils.IsAvailable(pParent1) ? pParent1 : null;
        Actor parent2 = KinUtils.IsAvailable(pParent2) ? pParent2 : null;
        Actor father = parent2 != null && parent2.data.sex == ActorSex.Male ? parent2
                     : parent1 != null && parent1.data.sex == ActorSex.Male ? parent1
                     : null;
        Actor mother = parent1 != null && parent1.data.sex == ActorSex.Female ? parent1
                     : parent2 != null && parent2.data.sex == ActorSex.Female ? parent2
                     : null;

        if (father == null && mother == null)
        {
            father = parent1 ?? parent2;
        }

        // applyParentsMeta 也被成年 metamorph 转化调用；出生历史只由 makeBaby 返回入口取证。
        PatriarchalSystem.MarkClanDirty(father);
        PatriarchalSystem.MarkClanDirty(mother);

        // P4：新生人口可能让空悬王位重新有合格男性，提前解除 Pending 的年度节流。
        PatriarchalSystem.MarkKingdomForRetry(father);
        PatriarchalSystem.MarkKingdomForRetry(mother);

        // 出生时一次性固化三轴法理与实际沿用的父/母；后面一岁、成年、继承都只读这份证据。
        LineageContext context = PatriarchalContextResolver.ResolveForBirth(pBaby, father, mother);
        if (!context.Valid) return;

        Actor line_parent = father != null && father.data.id == context.LineParentId ? father
                          : mother != null && mother.data.id == context.LineParentId ? mother
                          : null;
        if (!KinUtils.IsAvailable(line_parent)) return;

        // 记住本宗，供成年后「归宗 / 别子立族」使用；父辈亡故、氏族的对象被销毁后仍然有效
        long origin_clan = line_parent.hasClan() && line_parent.clan != null
            ? line_parent.clan.getID()
            : -1L;
        pBaby.data.set(DataS.origin_clan, origin_clan);

        // 出生排行：男系记「父之第几子」，母系记「母之第几女」。
        // 排行跟宗法线走，跟性别走：男系文化下的女儿不入子序。
        bool baby_female = pBaby.data.sex == ActorSex.Female;
        if (context.Gender == GenderLaw.Equal)
        {
            // 平权种族男女都入继承序，所以两性都要各记各的出生序；
            // 否则精灵的女儿没有 daughter_index，嫡庶长幼只剩儿子可比。
            bool count_sons = !baby_female;
            int order = KinUtils.GetBirthOrder(pBaby, line_parent, count_sons);
            pBaby.data.set(count_sons ? DataS.son_index : DataS.daughter_index, order);
        }
        else
        {
            bool line_female = context.Gender == GenderLaw.FemaleOnly;
            if (baby_female == line_female)
            {
                int order = KinUtils.GetBirthOrder(pBaby, line_parent, !line_female);
                pBaby.data.set(line_female ? DataS.daughter_index : DataS.son_index, order);
            }
        }

        // 入族：不看是否为统治者，只受氏族规模上限约束
        if (line_parent.hasClan() && line_parent.clan != null &&
            (!pBaby.hasClan() || pBaby.clan != line_parent.clan))
        {
            Clan clan = line_parent.clan;
            // 宗子必须有后：族长的子女不占上限名额；其余人满员则入不了族
            bool chief_child = clan.getChief() == line_parent;
            if (chief_child || !clan.isFull())
            {
                pBaby.setClan(clan);
            }
        }

        GenealogyArchive.CaptureActor(pBaby);
        GenealogyArchive.CaptureActor(father);
        GenealogyArchive.CaptureActor(mother);

        if (!line_parent.isAdult()) return;

        Family family = line_parent.family;
        if (family == null && line_parent.hasCity())
        {
            family = World.world.families.newFamily(line_parent, line_parent.current_tile, null);
        }

        if (family != null && pBaby.family != family)
        {
            pBaby.setFamily(family);
        }
    }

}
