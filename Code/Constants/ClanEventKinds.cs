namespace Chinese_Name.constants;

/// <summary>
/// 宗族事件（LedgerEvent.kind，不挂王国）取值的唯一来源。
///
/// 与 <see cref="AccessionKinds"/> 同规矩：字符串原样落进账本，是旧档契约，
/// 只增不改；写方与读方都引这里，改名即编译期报错，不再靠全仓搜字面量。
/// </summary>
internal static class ClanEventKinds
{
    /// <summary>五服别族：父族（from）分出小宗（to）。D151 的分家关系由氏族档案派生，本事件只作史笔。</summary>
    internal const string BranchSplit = "BranchSplit";

    /// <summary>
    /// 入继（宪法 6.6，v1.41）：同宗小宗入承大宗之嗣。from = 前任宗子 id（无则 0），
    /// to = 入继者 id；源氏族另记在 data 的 adopted_from_clan 与 note 里。
    /// 只改族籍与承嗣资格，不是「改父」——father_id 与 parent 槽一概不动。
    /// </summary>
    internal const string AdoptedHeir = "AdoptedHeir";

    /// <summary>
    /// 宗祧空位（宪法 6.4.5，v1.22）：本族已无可摄理之人。空位是状态而非逐年事件，
    /// 每次「进入空位」只记一条，直到重新有人上任；逐年记会把 800 条流水挤爆。
    /// </summary>
    internal const string ChiefVacant = "ChiefVacant";
}
