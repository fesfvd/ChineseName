namespace Chinese_Name.debug;

/// <summary>
/// 编年事件的机器标签。只给谥法与统计用，不进入成文；文本仍在 ReignEvent.text。
/// 用 int 位标记而不是字符串：死亡时一次遍历即可统计，重算不解析中文。
/// 旧档没有标签时为 0，ReignScore 会按 kind/text 回退，不把旧档误判成「无内乱/无灾异」。
/// </summary>
internal static class ReignTag
{
    public const int None = 0;

    // 个人行事
    public const int Book = 1 << 0;
    public const int NewWar = 1 << 1;
    public const int AllianceCreate = 1 << 2;
    public const int AllianceJoin = 1 << 3;
    public const int AllianceDestroy = 1 << 4;
    public const int StopWar = 1 << 5;
    public const int NewLanguage = 1 << 6;
    public const int NewReligion = 1 << 7;
    public const int NewCulture = 1 << 8;
    public const int ChangeLanguage = 1 << 9;
    public const int ChangeCulture = 1 << 10;
    public const int ChangeReligion = 1 << 11;
    public const int NewCity = 1 << 12;
    public const int ClanAscension = 1 << 13;
    public const int CauseRebellion = 1 << 14;
    public const int DestructiveRite = 1 << 15;
    public const int MercifulRite = 1 << 16;
    public const int MadnessRite = 1 << 17;

    // 天灾
    public const int Famine = 1 << 18;
    public const int Plague = 1 << 19;
    public const int OtherDisaster = 1 << 20;

    // 内乱
    public const int CityRevolt = 1 << 21;
    public const int CivilWar = 1 << 22;
    public const int Schism = 1 << 23;

    // 营建细类（4 位，24–27）：本纪把普通营建按十年聚合时用它分类计数。
    // 这几个位不是「证据」，ReignScore 只查上面列出的证据位，不会把它们读成失德。
    public const int BuildTypeShift = 24;
    public const int BuildTypeMask = 0xF << BuildTypeShift;
    public const int BuildTypeNone = 0;
    public const int BuildTypeTemple = 1;
    public const int BuildTypeHall = 2;
    public const int BuildTypeLibrary = 3;
    public const int BuildTypeMarket = 4;
    public const int BuildTypeDocks = 5;
    public const int BuildTypeBarracks = 6;
    public const int BuildTypeWatchTower = 7;
    public const int BuildTypeStatue = 8;
    public const int BuildTypeMine = 9;
    public const int BuildTypeWell = 10;
    public const int BuildTypeWindmill = 11;
    public const int BuildTypeStockpile = 12;

    /// <summary>迁都：营建里的特殊一类，本纪单列，不并进十年聚合。</summary>
    public const int MoveCapital = 1 << 28;

    // 身后结案（bit 29）：战事收场落在该任结束年之后。句面已写「王崩后」/「王去位后」，
    // 这一位留给渲染层与统计，免得反解析中文。不进 ReignScore 的证据位。
    public const int AfterDeath = 1 << 29;

    public static bool Has(int pTag, int pBit) { return (pTag & pBit) != 0; }

    /// <summary>写入营建细类；保留其它证据位与迁都位。</summary>
    public static int WithBuildType(int pTag, int pType)
    {
        return (pTag & ~BuildTypeMask) | ((pType & 0xF) << BuildTypeShift);
    }

    /// <summary>读营建细类；0 = 未分类/旧档。</summary>
    public static int BuildTypeOf(int pTag)
    {
        return (pTag & BuildTypeMask) >> BuildTypeShift;
    }
}
