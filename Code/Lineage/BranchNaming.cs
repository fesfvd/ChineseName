using System;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 分宗命名纯逻辑：只处理字符串，不引用 Actor / Clan / World。
    ///
    /// 规则：
    ///   1. 以本宗（沿 parent_clan_id 上溯到根宗，而不是直接父宗）的族名为基。
    ///   2. 去掉族名末尾的通用后缀，保留根干；根后缀是「氏」「家」时，新支用「氏」，
    ///      其余种族后缀（家族/血脉/氏族/部族/部落）原样保留。
    ///   3. 根干 + 别子名 + 支后缀。中文名直接拼；带「·」/空格的西幻、精灵、兽人、
    ///      矮人名用「·」分隔。
    ///   4. 重名时先插入直接父宗的别子名，再以「二房」「三房」区分，保证新族不与
    ///      本宗、父宗或同世界其他氏族同名。
    ///
    /// 例：
    ///   玄月台武氏 + 武翰野 -> 玄月台武翰野氏
    ///   鲍氏 + 鲍乐问 -> 鲍乐问氏
    ///   灵霄阁路家 + 路子龙 -> 灵霄阁路子龙氏
    ///   绿谷家族 + 阿斯塔妮娅·绿谷 -> 绿谷·阿斯塔妮娅家族
    ///   狂战部落 + 卡扎克·哈格尔·暴熊 -> 狂战·卡扎克部落
    /// </summary>
    public static class BranchNaming
    {
        private const string Digits = "零一二三四五六七八九";

        // 长后缀必须排在短后缀前，否则「家族」会被「家」提前截断。
        private static readonly string[] ClanSuffixes =
        {
            "家族", "血脉", "氏族", "部族", "部落", "氏", "家"
        };

        /// <summary>
        /// 生成分宗名。pIsTaken 由调用方检查「这个名字是否已被别的氏族占用」；
        /// 传 null 表示不做重名检查。返回 null 表示连根干都取不到，调用方应保留原名。
        /// </summary>
        public static string Build(string pRootName, string pParentName, string pFounderName,
            string pSurname, Func<string, bool> pIsTaken)
        {
            if (string.IsNullOrEmpty(pFounderName)) return null;

            string root_suffix;
            string root_base = SplitSuffix(pRootName, out root_suffix);

            if (string.IsNullOrEmpty(root_base))
            {
                string parent_suffix;
                root_base = SplitSuffix(pParentName, out parent_suffix);
                if (string.IsNullOrEmpty(root_suffix)) root_suffix = parent_suffix;
            }

            if (string.IsNullOrEmpty(root_base)) root_base = pSurname;
            if (string.IsNullOrEmpty(root_base)) return null;

            bool western = ContainsWesternSeparator(pFounderName) || ContainsWesternSeparator(pSurname);
            string suffix = ResolveBranchSuffix(root_suffix, western);

            string given = ExtractGiven(pFounderName, pSurname);
            if (string.IsNullOrEmpty(given)) given = "别支";

            string joiner = western ? "·" : string.Empty;
            string first = root_base + joiner + given + suffix;
            if (!IsTaken(pIsTaken, first)) return first;

            // 同名时把直接父宗的别子名插进来：玄月台武氏 -> 玄月台武翰野氏
            // 再分出的「武朔风」会得到「玄月台武翰野朔风氏」，而不是第二个「玄月台武朔风氏」。
            string parent_marker = ExtractParentMarker(pParentName, root_base, pSurname);
            if (!string.IsNullOrEmpty(parent_marker))
            {
                string nested = root_base + joiner + parent_marker + joiner + given + suffix;
                if (!IsTaken(pIsTaken, nested)) return nested;
            }

            // 仍同名：用房号兜底。中文用「二房」，西幻用「·2」。
            for (int i = 2; i <= 99; i++)
            {
                string ordinal = western ? i.ToString() : ToChineseNumeral(i) + "房";
                string candidate = first + joiner + ordinal;
                if (!IsTaken(pIsTaken, candidate)) return candidate;
            }

            return first;
        }

        /// <summary>
        /// 从完整姓名中取别子名：姓在前时取后缀，姓在后时取前缀，姓在中间时去掉姓。
        /// 西幻复名只取第一段（卡扎克·哈格尔·暴熊 -> 卡扎克）。
        /// </summary>
        public static string ExtractGiven(string pFullName, string pSurname)
        {
            if (string.IsNullOrEmpty(pFullName)) return null;

            string marker = pFullName;

            if (!string.IsNullOrEmpty(pSurname))
            {
                if (pFullName.StartsWith(pSurname, StringComparison.Ordinal))
                {
                    marker = pFullName.Substring(pSurname.Length);
                }
                else if (pFullName.EndsWith(pSurname, StringComparison.Ordinal))
                {
                    marker = pFullName.Substring(0, pFullName.Length - pSurname.Length);
                }
                else
                {
                    int index = pFullName.IndexOf(pSurname, StringComparison.Ordinal);
                    if (index >= 0) marker = pFullName.Remove(index, pSurname.Length);
                }
            }

            marker = TrimSeparators(marker);
            if (string.IsNullOrEmpty(marker)) return null;

            if (ContainsWesternSeparator(marker))
            {
                int cut = marker.IndexOf('·');
                if (cut <= 0) cut = marker.IndexOf(' ');
                if (cut > 0) marker = marker.Substring(0, cut);
            }

            marker = TrimSeparators(marker);
            return string.IsNullOrEmpty(marker) ? null : marker;
        }

        /// <summary>拆出族名的根干与末尾通用后缀；没有后缀时 suffix 为空、返回原名。</summary>
        public static string SplitSuffix(string pName, out string pSuffix)
        {
            pSuffix = string.Empty;
            if (string.IsNullOrEmpty(pName)) return string.Empty;

            foreach (string suffix in ClanSuffixes)
            {
                if (!pName.EndsWith(suffix, StringComparison.Ordinal)) continue;
                pSuffix = suffix;
                return pName.Substring(0, pName.Length - suffix.Length);
            }

            return pName;
        }

        private static string ResolveBranchSuffix(string pRootSuffix, bool pWestern)
        {
            if (pRootSuffix == "家" || pRootSuffix == "氏") return "氏";
            if (!string.IsNullOrEmpty(pRootSuffix)) return pRootSuffix;
            return pWestern ? "家族" : "氏";
        }

        private static string ExtractParentMarker(string pParentName, string pRootBase, string pSurname)
        {
            if (string.IsNullOrEmpty(pParentName)) return null;

            string parent_suffix;
            string parent_base = SplitSuffix(pParentName, out parent_suffix);
            if (string.IsNullOrEmpty(parent_base)) return null;

            if (parent_base.StartsWith(pRootBase, StringComparison.Ordinal))
            {
                parent_base = parent_base.Substring(pRootBase.Length);
            }

            parent_base = TrimSeparators(parent_base);
            if (string.IsNullOrEmpty(parent_base)) return null;

            return ExtractGiven(parent_base, pSurname);
        }

        private static bool IsTaken(Func<string, bool> pIsTaken, string pName)
        {
            return pIsTaken != null && pIsTaken(pName);
        }

        private static string TrimSeparators(string pValue)
        {
            return pValue == null ? string.Empty : pValue.Trim('·', ' ', '-', '—', '–', '/', '\\', '_');
        }

        private static bool ContainsWesternSeparator(string pValue)
        {
            if (string.IsNullOrEmpty(pValue)) return false;

            foreach (char c in pValue)
            {
                if (c == '·' || c == ' ' || c == '-') return true;
            }

            return false;
        }

        private static string ToChineseNumeral(int pValue)
        {
            if (pValue < 0 || pValue >= 100) return pValue.ToString();
            if (pValue < 10) return Digits[pValue].ToString();
            if (pValue == 10) return "十";

            int tens = pValue / 10;
            int ones = pValue % 10;
            return Digits[tens].ToString() + "十" + (ones == 0 ? string.Empty : Digits[ones].ToString());
        }
    }
}
