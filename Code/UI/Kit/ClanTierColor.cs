using UnityEngine;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 宗法身份的语义色：本宗、君统、大宗、小宗（外加失宗、已灭）。
    ///
    /// 以前大宗小宗图直接用 clan.getColor()——那是每个氏族自己的随机色，
    /// 于是「大宗」一个绿、「小宗」一个紫，同一张图上颜色不表达任何身份，
    /// 只剩下「每个族都不同」这一条信息，反而更乱（用户原话：颜色完全是混乱的）。
    /// 现在颜色只表示宗法位置，同一身份全族同色；族别靠名字区分。
    /// </summary>
    internal static class ClanTierColor
    {
        /// <summary>本宗：当前查看的这一支。</summary>
        internal static readonly Color Home = new Color(0.94f, 0.80f, 0.48f, 1f);

        /// <summary>君统：出过国王的那一支。</summary>
        internal static readonly Color Royal = new Color(0.80f, 0.36f, 0.30f, 1f);

        /// <summary>大宗：始祖直系。</summary>
        internal static readonly Color Major = new Color(0.62f, 0.81f, 0.64f, 1f);

        /// <summary>小宗：分出去的支。</summary>
        internal static readonly Color Minor = new Color(0.55f, 0.73f, 0.86f, 1f);

        /// <summary>失宗：上宗已灭、接不上谱的。</summary>
        internal static readonly Color Lost = new Color(0.60f, 0.56f, 0.50f, 1f);

        /// <summary>已灭：账本记了终年的氏族。与失宗区分——失宗是接不上，已灭是本体没了。</summary>
        internal static readonly Color Ended = new Color(0.78f, 0.77f, 0.74f, 1f);

        /// <summary>按身份取档位色。优先级：已灭 &gt; 失宗 &gt; 本宗 &gt; 君统 &gt; 大宗 &gt; 小宗。</summary>
        internal static Color Of(bool pHome, bool pRoyal, bool pMajor, bool pLost, bool pEnded)
        {
            if (pEnded) return Ended;
            if (pLost) return Lost;
            if (pHome) return Home;
            if (pRoyal) return Royal;
            return pMajor ? Major : Minor;
        }

        /// <summary>
        /// 卡片底：档位色压暗后当漆底。保留一点色相，太多就成了色卡，压不住白字。
        /// </summary>
        internal static Color Card(Color pTier, bool pFocus)
        {
            Color shadow = new Color(0.07f, 0.06f, 0.05f, 1f);
            Color fill = Color.Lerp(pTier, shadow, pFocus ? 0.60f : 0.70f);
            fill.a = pFocus ? 0.98f : 0.94f;
            return fill;
        }

        /// <summary>卡片左侧的身份条：3 单位宽，与图例同色，一眼看出宗法位置。</summary>
        internal static Color Band(Color pTier)
        {
            Color band = pTier;
            band.a = 0.95f;
            return band;
        }
    }
}
