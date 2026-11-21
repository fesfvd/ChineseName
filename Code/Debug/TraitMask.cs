using System.Collections.Generic;
using Chinese_Name.constants;

namespace Chinese_Name.debug;

/// <summary>
/// 君主个人特质的位标记。原版 ActorData.saved_traits 是字符串列表；死亡时折算成一个 int，
/// 账本每任只多 4 字节，ReignScore 不解析字符串，也不在每帧扫 Actor。
/// </summary>
internal static class TraitMask
{
    public const int Evil = 1 << 0;
    public const int Psychopath = 1 << 1;
    public const int Lustful = 1 << 2;
    public const int Greedy = 1 << 3;
    public const int Paranoid = 1 << 4;
    public const int Deceitful = 1 << 5;
    public const int Ambitious = 1 << 6;
    public const int Content = 1 << 7;
    public const int Honest = 1 << 8;
    public const int Peaceful = 1 << 9;
    public const int Wise = 1 << 10;
    public const int Genius = 1 << 11;
    public const int Stupid = 1 << 12;
    public const int Hotheaded = 1 << 13;
    public const int Thief = 1 << 14;
    public const int Madness = 1 << 15;

    // bit16–25：模组自己的禀性与德行（分则 T7.2）。身份、门第、瓜瓞不进 mask：
    // 前两者是职位与氏族状态（本纪已另有来源），后者与个人德行无关。
    public const int Prodigy = 1 << 16;
    public const int Saint = 1 << 17;
    public const int Phoenix = 1 << 18;
    public const int SunFace = 1 << 19;
    public const int Fierce = 1 << 20;
    public const int Suspicious = 1 << 21;
    public const int Filial = 1 << 22;
    public const int Thrifty = 1 << 23;
    public const int Rebel = 1 << 24;
    public const int Strategist = 1 << 25;
    public const int Mandate = 1 << 26;
    public const int Hegemon = 1 << 27;

    public static bool Has(int pMask, int pBit) { return (pMask & pBit) != 0; }

    public static int FromTraits(IEnumerable<string> pTraits)
    {
        if (pTraits == null) return 0;
        int mask = 0;
        foreach (string id in pTraits) mask |= FromId(id);
        return mask;
    }

    public static int FromId(string pId)
    {
        switch (pId)
        {
            case "evil": return Evil;
            case "psychopath": return Psychopath;
            case "lustful": return Lustful;
            case "greedy": return Greedy;
            case "paranoid": return Paranoid;
            case "deceitful": return Deceitful;
            case "ambitious": return Ambitious;
            case "content": return Content;
            case "honest": return Honest;
            case "peaceful": return Peaceful;
            case "wise": return Wise;
            case "genius": return Genius;
            case "stupid": return Stupid;
            case "hotheaded": return Hotheaded;
            case "thief": return Thief;
            case "madness": return Madness;

            case TraitIds.PRODIGY: return Prodigy;
            case TraitIds.SAINT: return Saint;
            case TraitIds.PHOENIX: return Phoenix;
            case TraitIds.SUN_FACE: return SunFace;
            case TraitIds.FIERCE: return Fierce;
            case TraitIds.SUSPICIOUS: return Suspicious;
            case TraitIds.FILIAL: return Filial;
            case TraitIds.THRIFTY: return Thrifty;
            case TraitIds.REBEL: return Rebel;
            case TraitIds.STRATEGIST: return Strategist;
            case TraitIds.MANDATE: return Mandate;
            case TraitIds.HEGEMON: return Hegemon;
            default: return 0;
        }
    }
}
