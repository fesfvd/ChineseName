namespace Chinese_Name.utils;

/// <summary>
/// 一次君主死亡现场冻结下来的死因事实（D108）。
///
/// 纯数据：只有字符串与布尔，不引用 Actor / Kingdom / Unity，
/// 所以 <see cref="ChronicleText.DeathSentence"/> 与推演工程都能直接用它。
/// 取证在 <c>DeathFacts</c>（唯一碰游戏类型的地方），造句只认这里的字段。
///
/// 语义：史书写「谁杀了他」写的是政权，不是具体哪只手。
/// <see cref="force"/> 就是「杀他的那股兵属于哪个政权」——他国之兵写敌国名，
/// 本国之兵写本国名；<see cref="killer"/> 只是限定语，缺了照写。
/// </summary>
public struct DeathFact
{
    public string cause;    // ChronicleText.DeathCause*
    public string force;    // 施加暴力的政权名（当时快照）
    public string killer;   // 动手者姓名
    public string war;      // 在册战名
    public long? foreignWarId;
    public long foreignWarVictimKingdomId;
    public bool away;       // 死在都城之外（都城有据时才为真）
    public int year;        // 死亡调用前现场快照；<=0 未知
    public int age;         // <=0 未知
    public string city;     // 死亡调用后 city 会清空，必须随事实携带
    public string detail;   // 原版 AttackType 子类，只供成句选词，不落盘
    // D213：兽害细分。foe 是类别（beast/vermin/undead/demon/other），foeId 是凶手资产 id。
    // foe 参与成句与死因短词；foeId 只落盘供事后核查，不进正文。
    public string foe;
    public string foeId;
    // D214：同一死因下的现场差别。Gravity 既可能是掉出地图，也可能是被方块压死，
    // 都写成「坠」是错的；Explosion 的「伤病不治」是病历语，不是史书语。
    // 与 detail 同待遇：只供成句，不落盘——正文冻结后不再需要现场。
    public string scene;

    /// <summary>只有死因、没有别的现场：读档回放与用例构造事实时用。</summary>
    public static DeathFact Of(string pCause)
    {
        return new DeathFact { cause = pCause };
    }

    /// <summary>死因带原版攻击类型：新死亡成句时用，冻结后不再依赖。</summary>
    public static DeathFact Of(string pCause, string pDetail)
    {
        return new DeathFact { cause = pCause, detail = pDetail };
    }
}
