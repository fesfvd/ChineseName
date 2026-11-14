using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    /// <summary>
    /// 宗祧空位兜底与锚点回填推演（宪法 6.4.6／6.4.7、11.25）。
    /// 链接的是 ChiefVacancyCore 本体：这里跑了什么，游戏里 EvaluateClanChief 就按什么选人。
    /// </summary>
    internal static partial class Program
    {
        private static void RunChiefVacancy()
        {
            bool relaxed;

            // 尊长：成人先于未成年，年龄大者先于年幼，同岁比 id
            List<ChiefVacancyCore.Member> pool = new List<ChiefVacancyCore.Member>();
            pool.Add(Member(11L, true, 40, false));
            pool.Add(Member(12L, true, 55, false));
            pool.Add(Member(13L, false, 9, false));
            Expect("空位·成人优先于未成年", ChiefVacancyCore.PickSenior(pool, -1L, GenderLaw.Equal, out relaxed), 12L);
            Check("空位·按族法性别可取时不放宽", !relaxed);

            pool.Add(Member(14L, true, 55, false));
            Expect("空位·同岁比 id", ChiefVacancyCore.PickSenior(pool, -1L, GenderLaw.Equal, out relaxed), 12L);

            Expect("空位·排除前任本人", ChiefVacancyCore.PickSenior(pool, 12L, GenderLaw.Equal, out relaxed), 14L);

            // 只有未成年时仍要有人在位：同为未成年，性别门先于年齿
            List<ChiefVacancyCore.Member> minors = new List<ChiefVacancyCore.Member>();
            minors.Add(Member(31L, false, 14, true));
            minors.Add(Member(32L, false, 8, false));
            Expect("空位·全族未成年时男童先于年长的女童",
                ChiefVacancyCore.PickSenior(minors, -1L, GenderLaw.MaleOnly, out relaxed), 32L);
            Check("空位·同为未成年取到男性不放宽", !relaxed);

            // 父系族：成年门槛先于性别门——成年女性尊长压过未成年男童
            List<ChiefVacancyCore.Member> maleOnly = new List<ChiefVacancyCore.Member>();
            maleOnly.Add(Member(41L, false, 10, false));
            maleOnly.Add(Member(42L, true, 70, true));
            Expect("空位·成年女性尊长先于未成年男童",
                ChiefVacancyCore.PickSenior(maleOnly, -1L, GenderLaw.MaleOnly, out relaxed), 42L);
            Check("空位·动了性别门要回标", relaxed);

            // 成年人内部才比性别：成年男优先于成年女
            List<ChiefVacancyCore.Member> adults = new List<ChiefVacancyCore.Member>();
            adults.Add(Member(43L, true, 66, true));
            adults.Add(Member(44L, true, 30, false));
            Expect("空位·成年人里男先于女",
                ChiefVacancyCore.PickSenior(adults, -1L, GenderLaw.MaleOnly, out relaxed), 44L);
            Check("空位·成年人取到男性不放宽", !relaxed);

            // 全族无男丁：放宽到女性尊长，并回传「放宽过」
            List<ChiefVacancyCore.Member> femaleOnly = new List<ChiefVacancyCore.Member>();
            femaleOnly.Add(Member(51L, true, 61, true));
            femaleOnly.Add(Member(52L, true, 45, true));
            Expect("空位·无男丁时女性尊长摄理",
                ChiefVacancyCore.PickSenior(femaleOnly, -1L, GenderLaw.MaleOnly, out relaxed), 51L);
            Check("空位·放宽性别有标记", relaxed);

            List<ChiefVacancyCore.Member> empty = new List<ChiefVacancyCore.Member>();
            Expect("空位·族中无人", ChiefVacancyCore.PickSenior(empty, -1L, GenderLaw.Equal, out relaxed), 0L);

            List<ChiefVacancyCore.Member> onlySelf = new List<ChiefVacancyCore.Member>();
            onlySelf.Add(Member(61L, true, 50, false));
            Expect("空位·只剩前任一人", ChiefVacancyCore.PickSenior(onlySelf, 61L, GenderLaw.Equal, out relaxed), 0L);

            // 锚点回填：自末向前取第一位可考者
            List<long> terms = new List<long>();
            terms.Add(100L);
            terms.Add(200L);
            terms.Add(300L);
            Expect("锚点·末位不可考取次末位",
                ChiefVacancyCore.PickLastKnown(terms, KnownOf(new long[] { 100L, 200L })), 200L);
            Expect("锚点·末位可考取末位",
                ChiefVacancyCore.PickLastKnown(terms, KnownOf(new long[] { 100L, 200L, 300L })), 300L);
            Expect("锚点·全部不可考", ChiefVacancyCore.PickLastKnown(terms, KnownOf(new long[] { 999L })), 0L);
            Expect("锚点·空任期表", ChiefVacancyCore.PickLastKnown(new List<long>(), KnownOf(new long[] { 1L })), 0L);

            List<long> withGaps = new List<long>();
            withGaps.Add(-1L);
            withGaps.Add(0L);
            withGaps.Add(401L);
            Expect("锚点·跳过非正 id", ChiefVacancyCore.PickLastKnown(withGaps, KnownOf(new long[] { 401L })), 401L);
        }

        private static ChiefVacancyCore.Member Member(long pId, bool pAdult, int pAge, bool pFemale)
        {
            ChiefVacancyCore.Member member = new ChiefVacancyCore.Member();
            member.Id = pId;
            member.Adult = pAdult;
            member.Age = pAge;
            member.Female = pFemale;
            return member;
        }

        private static Func<long, bool> KnownOf(long[] pIds)
        {
            List<long> known = new List<long>(pIds);
            return delegate(long pId) { return known.Contains(pId); };
        }
    }
}
