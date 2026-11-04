namespace Chinese_Name.utils
{
    /// <summary>
    /// 亲等称谓。界面里不再写「上 2 代 / 下 3 代」这种功能化说法，
    /// 改用《尔雅·释亲》一路下来的九族称谓：父、祖、曾祖、高祖……子、孙、曾孙、玄孙……
    /// 这些都是固定古典词，简繁同形，也不该跟着界面语言翻译，所以不进 Locales。
    /// </summary>
    public static class LineageTerms
    {
        public const string Self = "本世";
        public const string Founder = "始祖";

        private static readonly string[] Ancestors =
        {
            "父", "祖父", "曾祖", "高祖", "天祖", "烈祖", "太祖", "远祖", "鼻祖"
        };

        private static readonly string[] Descendants =
        {
            "子", "孙", "曾孙", "玄孙", "来孙", "晜孙", "仍孙", "云孙", "耳孙"
        };

        /// <summary>
        /// 相对焦点往上（负）／往下（正）若干世的称谓。
        /// 超出九族返回空串，由调用方退回「上 N 代」——谱系可以很深，称谓只排到九族。
        /// </summary>
        public static string Relative(int pDelta)
        {
            if (pDelta == 0) return Self;
            int index = (pDelta < 0 ? -pDelta : pDelta) - 1;
            string[] table = pDelta < 0 ? Ancestors : Descendants;
            return index >= 0 && index < table.Length ? table[index] : string.Empty;
        }

        /// <summary>本族第 N 世：一世称始祖，其余写「第 N 世」；0 或负数表示资料缺失。</summary>
        public static string Absolute(int pGeneration)
        {
            if (pGeneration <= 0) return string.Empty;
            return pGeneration == 1 ? Founder : "第 " + pGeneration + " 世";
        }

        /// <summary>谱系层标签：九族之内用称谓，之外退回「上 N 代 / 下 N 代」。</summary>
        public static string Layer(int pDelta)
        {
            string term = Relative(pDelta);
            if (term.Length > 0) return term;
            return pDelta > 0 ? "下 " + pDelta + " 代" : "上 " + (-pDelta) + " 代";
        }
    }
}
