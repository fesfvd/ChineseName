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
    public bool away;       // 死在都城之外（都城有据时才为真）

    /// <summary>只有死因、没有别的现场：读档回放与用例构造事实时用。</summary>
    public static DeathFact Of(string pCause)
    {
        return new DeathFact { cause = pCause };
    }
}
