using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using Chinese_Name.constants;
using Chinese_Name.naming;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

public class ActorNamePatch : IPatch
{
    // 用于在BabyMaker.makeBaby执行期间临时存储父母信息
    // 解决GodTools在父母关系建立前调用getName()的问题
    private static Actor _pendingParent1;
    private static Actor _pendingParent2;
    private static bool _name_error_logged;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(set_actor_name));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.getName)),
            prefix: new HarmonyMethod(AccessTools.Method(GetType(), nameof(set_actor_name))));
        harmony.Patch(AccessTools.Method(typeof(ActionLibrary), nameof(ActionLibrary.turnIntoZombie)),
            transpiler: new HarmonyMethod(AccessTools.Method(GetType(), nameof(undead_creature_name))));
        harmony.Patch(AccessTools.Method(typeof(ActionLibrary), nameof(ActionLibrary.turnIntoSkeleton)),
            transpiler: new HarmonyMethod(AccessTools.Method(GetType(), nameof(undead_creature_name))));

        // 在BabyMaker.makeBaby前后保存/清除父母信息
        harmony.Patch(AccessTools.Method(typeof(BabyMaker), nameof(BabyMaker.makeBaby)),
            prefix: new HarmonyMethod(AccessTools.Method(GetType(), nameof(makeBaby_prefix))),
            postfix: new HarmonyMethod(AccessTools.Method(GetType(), nameof(makeBaby_postfix))),
            finalizer: new HarmonyMethod(AccessTools.Method(GetType(), nameof(makeBaby_finalizer))));
    }

    // BabyMaker.makeBaby的Prefix：保存父母信息
    private static void makeBaby_prefix(Actor pParent1, Actor pParent2)
    {
        _pendingParent1 = pParent1;
        _pendingParent2 = pParent2;
    }

    // BabyMaker.makeBaby的Postfix：清除父母信息
    private static void makeBaby_postfix()
    {
        _pendingParent1 = null;
        _pendingParent2 = null;
    }

    // makeBaby 抛异常时 postfix 不会执行，用 finalizer 保证临时父母引用一定被清掉，
    // 否则残留的旧父母会让下一个新生儿的姓氏错挂到上一个人的父母上。
    private static void makeBaby_finalizer()
    {
        makeBaby_postfix();
    }

    [Hotfixable]
    private static bool set_actor_name(Actor __instance)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(__instance.data.name)) return true;

            string race_id = __instance.asset.id;
            string template_id = $"{race_id}_name";
            var generator = NameStyleRuntime.GetGenerator(race_id, "person", template_id, out var context);
            if (generator == null && context == null)
            {
                template_id = __instance.asset.civ ? "human_name" : "default_name";
                generator = CN_NameGeneratorLibrary.Instance.get(template_id);
            }
            if (generator == null) return true;
            var para = new Dictionary<string, string>();
            ParameterGetters.GetActorParameterGetter(generator.parameter_getter)(__instance.a, para);

            string family_name = ResolveSurname(__instance);
            para[DataS.family_name_in_template] = family_name;

            string name = NameStyleRuntime.Generate(generator, para, context);
            if (string.IsNullOrEmpty(name)) return true;
            __instance.data.name = name;

            // 模板可能在没有传入姓氏时自行从词库抽一个，取回真正用掉的那个存下来
            para.TryGetValue(DataS.family_name_in_template, out family_name);
            __instance.data.set(DataS.family_name, family_name ?? string.Empty);

            // 字辈（昭穆）：只在起名这一处拼一次，之后名字冻结——入继、改朝、换族都不重排。
            GenerationName.Apply(__instance, GenerationName.ResolveClan(__instance, _pendingParent1, _pendingParent2),
                _pendingParent1, _pendingParent2);

            return true;
        }
        catch (Exception e)
        {
            // 坏词库/坏模板不应当把每个新人的 getName 都变成异常：交回原版起名，只记一次日志
            if (!_name_error_logged)
            {
                _name_error_logged = true;
                ModClass.LogWarning("[CN_Name] set_actor_name 失败，已回退原版起名：" + e);
            }
            return true;
        }
    }

    /// <summary>
    /// 宗法定姓：族姓 &gt; 本人已定姓 &gt; 父姓 &gt; 母姓 &gt; 交回词库随机。
    /// 顺序是有意的：本人已有姓就终身不改（女性出嫁也不改），只有族姓可以覆盖它。
    /// </summary>
    private static string ResolveSurname(Actor pActor)
    {
        string surname = KinUtils.GetClanSurname(pActor.clan);
        if (!string.IsNullOrEmpty(surname)) return surname;

        surname = KinUtils.GetSurname(pActor);
        if (!string.IsNullOrEmpty(surname)) return surname;

        // 优先从已建立的父母关系获取（父姓优先）
        Actor father = KinUtils.GetFather(pActor);
        if (KinUtils.IsAvailable(father))
        {
            surname = KinUtils.GetSurname(father);
            if (!string.IsNullOrEmpty(surname)) return surname;
        }

        Actor mother = KinUtils.GetMother(pActor);
        if (KinUtils.IsAvailable(mother))
        {
            surname = KinUtils.GetSurname(mother);
            if (!string.IsNullOrEmpty(surname)) return surname;
        }

        // 父母关系尚未建立时，从makeBaby期间临时保存的父母信息获取
        if (_pendingParent1 == null && _pendingParent2 == null) return string.Empty;

        if (_pendingParent2 != null && !_pendingParent2.isRekt() && _pendingParent2.data.sex == ActorSex.Male)
        {
            surname = KinUtils.GetSurname(_pendingParent2);
        }
        if (string.IsNullOrEmpty(surname) && _pendingParent1 != null && !_pendingParent1.isRekt() && _pendingParent1.data.sex == ActorSex.Male)
        {
            surname = KinUtils.GetSurname(_pendingParent1);
        }
        if (string.IsNullOrEmpty(surname) && _pendingParent1 != null && !_pendingParent1.isRekt())
        {
            surname = KinUtils.GetSurname(_pendingParent1);
        }
        if (string.IsNullOrEmpty(surname) && _pendingParent2 != null && !_pendingParent2.isRekt())
        {
            surname = KinUtils.GetSurname(_pendingParent2);
        }

        return surname ?? string.Empty;
    }

    private static IEnumerable<CodeInstruction> undead_creature_name(IEnumerable<CodeInstruction> pIntro)
    {
        var codes = new List<CodeInstruction>(pIntro);
        var idx = codes.FindIndex(x => x.opcode == OpCodes.Ldstr && (string)x.operand == "Un");
        if (idx != -1) codes[idx].operand = "亡-";
        return codes;
    }
}
