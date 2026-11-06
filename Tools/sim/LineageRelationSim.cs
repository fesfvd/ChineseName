using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 世系图卡片的称谓与层标签：称谓按父母分、按代分，层标签只标方位。
        /// 这些字符串是玩家直接看到的，改动必须有人挡着。
        /// </summary>
        private static void RunLineageRelationScenarios()
        {
            Check("称谓·上一代男性写父", KinshipRules.AncestorName(1, false) == "父");
            Check("称谓·上一代女性写母", KinshipRules.AncestorName(1, true) == "母");
            Check("称谓·上两代男性写祖父", KinshipRules.AncestorName(2, false) == "祖父");
            Check("称谓·上两代女性写祖母", KinshipRules.AncestorName(2, true) == "祖母");
            Check("称谓·上三代女性写曾祖母", KinshipRules.AncestorName(3, true) == "曾祖母");
            Check("称谓·后代男性写子", KinshipRules.DescendantName(1, false) == "子");
            Check("称谓·后代女性写女", KinshipRules.DescendantName(1, true) == "女");
            Check("称谓·隔代女性写孙女", KinshipRules.DescendantName(2, true) == "孙女");
            Check("称谓·越出九族仍不塌", KinshipRules.AncestorName(12, false).Length > 0);

            Check("层标签·焦点写本世", LineageTerms.LayerSpan(0) == "本世");
            Check("层标签·上一代写方向不写称谓", LineageTerms.LayerSpan(-1) == "上 1 代");
            Check("层标签·下三代写方向", LineageTerms.LayerSpan(3) == "下 3 代");
            Check("层标签·超出九族也照样标", LineageTerms.LayerSpan(-12) == "上 12 代");
            Check("旁支·不是直系就写旁支", LineageTerms.Collateral == "旁支");

            Check("九族·上九代是鼻祖", LineageTerms.Relative(-9) == "鼻祖");
            Check("九族·下九代是耳孙", LineageTerms.Relative(9) == "耳孙");
        }
    }
}
