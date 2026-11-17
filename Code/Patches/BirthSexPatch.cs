using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 出生性别比 105:100（宪法 2.8）。
/// 原版 <c>BabyMaker.makeBaby</c> 的性别段（BabyMaker.cs:254-291）一个入口干两件事：
///   1. 出生基线——先 50% 掷一次，再交给城市/物种的男女存量拉平；
///   2. 城市性别均衡——女多生男、男多生女，稳态约 50/50 略偏女。
/// 这里在入口（prefix）把「未显式指定」的出生直接定成 105:100，整段取代那两段掷骰；
/// 只有奇迹降生（makeBabyFromMiracle 显式传性别）不受影响；出芽、裂体、孢子、
/// 单性生殖传的都是 ActorSex.None，因此同样按本比例定性别。非智慧生物（野生动物）仍走原版。
/// 定性别早于原版 254 行的落值与命名（<c>getName</c> 惰性生成），不会出现姓名与性别错配。
/// </summary>
public class BirthSexPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(BirthSexPatch));
        harmony.Patch(AccessTools.Method(typeof(BabyMaker), nameof(BabyMaker.makeBaby)),
            prefix: new HarmonyMethod(GetType(), nameof(on_make_baby)));
    }

    [Hotfixable]
    private static void on_make_baby(Actor pParent1, Actor pParent2, ref ActorSex pForcedSexType)
    {
        try
        {
            // 显式指定优先：奇迹降生恒为一男一女、克隆/孢子沿用父体，都不该被比例覆盖。
            if (pForcedSexType != ActorSex.None) return;

            Actor parent = pParent1 != null ? pParent1 : pParent2;
            // 没有父母或父母非智慧生物：交回原版（游荡动物、野生种群不在此规则内）。
            if (parent == null || !parent.isSapient()) return;

            pForcedSexType = BirthSexCore.IsMale(Randy.random()) ? ActorSex.Male : ActorSex.Female;
        }
        catch (System.Exception e)
        {
            // 出生不能被这里打断；异常时保持 None，原版判定照常兜底（约 50/50）。
            UnityEngine.Debug.LogWarning("[CN_Lineage] 出生性别判定异常，回退原版：" + e);
        }
    }
}
