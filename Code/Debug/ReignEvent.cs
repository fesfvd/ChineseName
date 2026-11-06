namespace Chinese_Name.debug;

/// <summary>
/// 编年一条。写的是「哪一年发生了什么」，不是「现在是什么状态」——
/// 状态会变，事件不会。文本在发生的那一刻按当时的名字与数字拼好存下，
/// 因为王国、人物、城池之后都会改名或消失，事后拼不回来。
///
/// 存成自足的一行（kind + text）而不是一堆可变字段：
/// 本纪页只负责排版，不再参与任何判定。
/// </summary>
internal sealed class ReignEvent
{
    public const string ACCESSION = "accession";
    public const string WAR = "war";
    public const string TERRITORY = "territory";
    public const string DIVISION = "division";

    // ── 宗正史局扩充（编年粒度）────────────────────────────────
    // 只加常量，不改账本版本、不改本纪排版；UI 按 kind 分组即可。
    public const string DISASTER = "disaster";     // 灾异：饥荒 / 瘟疫 / 火山 / 雷击 / 旱涝
    public const string BUILD = "build";           // 营建：筑城 / 道路 / 奇观
    public const string DIPLOMACY = "diplomacy";   // 外交：结盟 / 和亲 / 罢兵 / 朝贡
    public const string REVOLT = "revolt";         // 内乱：叛乱 / 内战 / 篡位 / 割据
    public const string LAW = "law";               // 法理：入继 / 过继 / 复国 / 立储
    public const string PEOPLE = "people";         // 人口：大迁徙 / 暴增 / 流亡

    public int year;
    public string kind = string.Empty;
    public string text = string.Empty;

    public ReignEvent() { }

    public ReignEvent(int pYear, string pKind, string pText)
    {
        year = pYear;
        kind = pKind;
        text = pText;
    }
}
