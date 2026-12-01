using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

internal static class HeavenlyPenCore
{
    public const int Auto = 0;
    public const int Decreed = 1;

    public static bool ValidateEraDecree(int mode, string input, IEnumerable<string> used, out string clean, out string error)
    {
        return ValidateDecree(mode, input, used, "年", out clean, out error);
    }

    public static bool ValidatePosthumousDecree(int mode, string input, IEnumerable<string> used, out string clean, out string error)
    {
        return ValidateDecree(mode, input, used, "王帝", out clean, out error);
    }

    private static bool ValidateDecree(int mode, string input, IEnumerable<string> used, string suffixes,
        out string clean, out string error)
    {
        clean = string.Empty;
        error = string.Empty;
        if (mode == Auto) return true;
        if (mode != Decreed) { error = "cn_pen_invalid_mode"; return false; }
        string name = (input ?? string.Empty).Trim();
        while (name.Length > 0 && suffixes.IndexOf(name[name.Length - 1]) >= 0)
            name = name.Substring(0, name.Length - 1);
        if (!ValidateName(name, 4, out clean, out error)) return false;
        if (used != null)
            foreach (string other in used)
                if (other == clean) { clean = string.Empty; error = "cn_pen_duplicate"; return false; }
        return true;
    }

    public static bool ValidateName(string input, int maxLength, out string clean, out string error)
    {
        string name = (input ?? string.Empty).Trim();
        clean = string.Empty;
        error = "cn_pen_invalid_name";
        if (name.Length == 0 || name.Length > maxLength) return false;
        foreach (char c in name)
            if (!(c >= '\u3400' && c <= '\u4dbf' || c >= '\u4e00' && c <= '\u9fff' || c >= '\uf900' && c <= '\ufaff'))
                return false;
        clean = name;
        error = string.Empty;
        return true;
    }

    public static string ReplaceSurnamePreservingGiven(string oldName, string oldSurname, string newSurname)
    {
        if (string.IsNullOrEmpty(oldName)) return string.Empty;
        if (!string.IsNullOrEmpty(oldSurname) && oldName.Length > oldSurname.Length &&
            oldName.StartsWith(oldSurname, StringComparison.Ordinal))
            return newSurname + oldName.Substring(oldSurname.Length);
        return newSurname + oldName;
    }

    public static string ReplaceClanNameSurname(string oldName, string oldSurname, string newSurname)
    {
        if (string.IsNullOrEmpty(oldName) || string.IsNullOrEmpty(oldSurname)) return oldName ?? string.Empty;
        int index = oldName.LastIndexOf(oldSurname, StringComparison.Ordinal);
        return index < 0 ? oldName : oldName.Substring(0, index) + newSurname + oldName.Substring(index + oldSurname.Length);
    }
}
