p = r"E:/Game/WorldBox.God.Simulator/Mods/all-civ-cn-names/Code/Debug/ReignScore.cs"
s = open(p, encoding="utf-8").read()
start = s.index("    /// <summary>\n    /// 上谥、中谥优先取有典的双谥")
end_marker = "        pPhrase = Words[best].Phrase;\n        return Words[best].Word;\n    }\n"
end = s.index(end_marker) + len(end_marker)
new = open(r"E:/Game/WorldBox.God.Simulator/Mods/all-civ-cn-names/Code/Debug/_pick.txt", encoding="utf-8").read()
s = s[:start] + new + s[end:]
open(p, "w", encoding="utf-8", newline="").write(s)
s2 = open(p, encoding="utf-8").read()
print("Pick count", s2.count("internal static string Pick"))
import os; os.remove(r"E:/Game/WorldBox.God.Simulator/Mods/all-civ-cn-names/Code/Debug/_pick.txt")