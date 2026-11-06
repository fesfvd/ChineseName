using Chinese_Name.lineage;

namespace Chinese_Name.utils;

/// <summary>
/// 只剩一层适配：把 Actor 翻译成纯数据候选，排序与档位判定全部收口到宗法宪法（D26）。
/// 这里不再提供 Pick 之类的“第二套顺序”——旧实现已随宗法整合退场，
/// 谁该继位只由 PatriarchalSystem 问 PatriarchalConstitution 得出。
///
/// 已故祖先不进候选，但 GenealogyArchive 的图里必须有他们，证明链才接得上。
/// 嫡庶按「另一位父母是不是前任发妻/发夫」判断，平权两性同序。
/// </summary>
internal static class LineageRanker
{
    public static SuccessionCandidate ToSuccessionCandidate(Actor pActor, long pPrevPartner,
                                                            DescentLaw pDescent, bool pEligible)
    {
        long father = KinUtils.GetFatherId(pActor);
        long mother = KinUtils.GetMotherId(pActor);

        bool primary = false;
        if (pPrevPartner > 0L)
        {
            if (pDescent == DescentLaw.Patrilineal) primary = mother == pPrevPartner;
            else if (pDescent == DescentLaw.Matrilineal) primary = father == pPrevPartner;
            else primary = father == pPrevPartner || mother == pPrevPartner;
        }

        return new SuccessionCandidate(
            pActor.data.id,
            father,
            mother,
            pActor.data.generation,
            KinUtils.GetStoredBirthOrder(pActor),
            pActor.data.sex == ActorSex.Female,
            pActor.isAdult(),
            pActor.isAlive() && !pActor.isRekt(),
            pEligible,
            primary);
    }
}
