using Chinese_Name.lineage;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunDynasticAnchor()
        {
            ProvisionalPrefersDynastic();
            ProvisionalWithoutDynasticFallsBack();
            NonProvisionalIgnoresDynastic();
            UnusableDynasticFallsBack();
            NoneIsNotUsable();
            AnchorCarriesContext();
        }

        // 临时摄理者在位时，继承仍从上一个合法君主起算（D62）。
        private static void ProvisionalPrefersDynastic()
        {
            DynasticAnchor last_king = new DynasticAnchor(900L, 1L, 2L, 3L, 7);
            DynasticAnchor dynastic = new DynasticAnchor(800L, 4L, 5L, 6L, 6);
            DynasticAnchor pick = DynasticAnchor.Choose(true, last_king, dynastic);

            Check("宗祧锚点：临时法统取朝代锚点", pick.Id == 800L);
            Check("宗祧锚点：临时法统不用摄理者", pick.Id != 900L);
        }

        private static void ProvisionalWithoutDynasticFallsBack()
        {
            DynasticAnchor last_king = new DynasticAnchor(900L, -1L, -1L, -1L, 1);
            DynasticAnchor pick = DynasticAnchor.Choose(true, last_king, DynasticAnchor.None);

            Check("宗祧锚点：无朝代锚点退回上一任", pick.Id == 900L);
        }

        private static void NonProvisionalIgnoresDynastic()
        {
            DynasticAnchor last_king = new DynasticAnchor(900L, -1L, -1L, -1L, 1);
            DynasticAnchor dynastic = new DynasticAnchor(800L, -1L, -1L, -1L, 1);
            DynasticAnchor pick = DynasticAnchor.Choose(false, last_king, dynastic);

            Check("宗祧锚点：正式法统用现任", pick.Id == 900L);
        }

        private static void UnusableDynasticFallsBack()
        {
            DynasticAnchor last_king = new DynasticAnchor(900L, -1L, -1L, -1L, 1);
            DynasticAnchor pick = DynasticAnchor.Choose(true, last_king,
                new DynasticAnchor(0L, -1L, -1L, -1L, 0));

            Check("宗祧锚点：非法朝代锚点退回上一任", pick.Id == 900L);
        }

        private static void NoneIsNotUsable()
        {
            Check("宗祧锚点：None 不可用", !DynasticAnchor.None.IsUsable);
            Check("宗祧锚点：合法 id 可用", new DynasticAnchor(1L, -1L, -1L, -1L, 0).IsUsable);
        }

        private static void AnchorCarriesContext()
        {
            DynasticAnchor anchor = new DynasticAnchor(800L, 41L, 42L, 43L, 9);
            DynasticAnchor pick = DynasticAnchor.Choose(true, DynasticAnchor.None, anchor);

            Check("宗祧锚点：带父系", pick.Father == 41L);
            Check("宗祧锚点：带母系", pick.Mother == 42L);
            Check("宗祧锚点：带配偶", pick.Partner == 43L);
            Check("宗祧锚点：带世代", pick.Generation == 9);
        }
    }
}
