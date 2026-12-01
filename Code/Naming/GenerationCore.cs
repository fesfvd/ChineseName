namespace Chinese_Name.naming;

/// <summary>
/// 字辈位次（纯逻辑）：只算「本人代数 → 诗里第几个字」，不引用游戏类型，可被 Tools/naming-sim 直链。
/// </summary>
internal static class GenerationCore
{
    internal const int MaxPoemLength = 64;

    /// <summary>净诗只保留 BMP 汉字；只移除空白和明确支持的分句符，失败不返回半首。</summary>
    internal static bool TryNormalizePoem(string pInput, out string pPoem, out string pError)
    {
        pPoem = string.Empty;
        pError = "cn_generation_error_empty";
        if (string.IsNullOrEmpty(pInput)) return false;
        var clean = new System.Text.StringBuilder();
        foreach (char glyph in pInput)
        {
            if (char.IsWhiteSpace(glyph) || "，。；、,.;".IndexOf(glyph) >= 0) continue;
            if (!((glyph >= '\u3400' && glyph <= '\u4DBF') ||
                  (glyph >= '\u4E00' && glyph <= '\u9FFF') ||
                  (glyph >= '\uF900' && glyph <= '\uFAFF')))
            {
                pError = "cn_generation_error_character";
                return false;
            }
            clean.Append(glyph);
            if (clean.Length > MaxPoemLength)
            {
                pError = "cn_generation_error_long";
                return false;
            }
        }
        if (clean.Length == 0) return false;
        pPoem = clean.ToString();
        pError = string.Empty;
        return true;
    }

    /// <summary>
    /// 本人该用诗里的第几个字。始祖本人不排字（建族时名字已冻结），子辈从诗首字起，
    /// 所以步数 = 本人代数 − 始祖代数 − 1；为负按 0（与始祖同辈的族人共用首字）。
    /// 诗为空返回 -1，调用方据此跳过。
    /// </summary>
    internal static int IndexFor(int pActorGeneration, int pFounderGeneration, int pPoemLength)
    {
        if (pPoemLength <= 0) return -1;
        int steps = pActorGeneration - pFounderGeneration - 1;
        if (steps < 0) steps = 0;
        return steps % pPoemLength;
    }

    /// <summary>本人该用的字；诗为空时返回 '\0'（哨兵，表示这一代不排字）。</summary>
    internal static char CharFor(string pPoem, int pActorGeneration, int pFounderGeneration)
    {
        if (string.IsNullOrEmpty(pPoem)) return '\0';
        int index = IndexFor(pActorGeneration, pFounderGeneration, pPoem.Length);
        return index < 0 ? '\0' : pPoem[index];
    }

    /// <summary>
    /// 按字辈定式拼名：**姓 + 辈字 + 单名**，一共三字（复姓四字），这是昭穆名的定式。
    /// 单名那个字由调用方从「实字 / 虚字」词库里抽（这里不认词库），所以同一代人姓同、辈字同、名不同。
    /// 名与辈字撞字时返回空串表示这次不能拼（调用方重抽），不做「张忠忠」这种兜底。
    /// 缺姓、缺辈字、缺名一律返回空串。
    /// </summary>
    internal static string Compose(string pSurname, char pGlyph, char pPersonal)
    {
        if (string.IsNullOrEmpty(pSurname) || pGlyph == '\0' || pPersonal == '\0') return string.Empty;
        if (pGlyph == pPersonal) return string.Empty;
        return pSurname + pGlyph + pPersonal;
    }

    /// <summary>
    /// 单名留哪个字：生成器给的名字本身是「虚字 + 实字」的搭配（`{虚字}{实字}`、`{实字}{实字}`），
    /// 所以默认留名末字；名末字是虚字而名首不是时留名首（「陈应而」→「应」，不是「而」）。
    /// 谓词由调用方注入（生产侧读 `虚字` 词库），纯逻辑不认词库；谓词为空时一律留名末字。
    /// </summary>
    internal static char PickPersonal(string pGiven, System.Func<char, bool> pIsFunctionChar)
    {
        if (string.IsNullOrEmpty(pGiven)) return '\0';
        char last = pGiven[pGiven.Length - 1];
        if (pGiven.Length < 2 || pIsFunctionChar == null) return last;
        char first = pGiven[0];
        return pIsFunctionChar(last) && !pIsFunctionChar(first) ? first : last;
    }

    /// <summary>这个名字是否已经是本代定式（姓 + 辈字 + 一个字），用来做幂等判断。</summary>
    internal static bool IsComposed(string pName, string pSurname, char pGlyph)
    {
        if (string.IsNullOrEmpty(pName) || string.IsNullOrEmpty(pSurname) || pGlyph == '\0') return false;
        if (!pName.StartsWith(pSurname, System.StringComparison.Ordinal)) return false;
        string given = pName.Substring(pSurname.Length);
        return given.Length == 2 && given[0] == pGlyph;
    }
}