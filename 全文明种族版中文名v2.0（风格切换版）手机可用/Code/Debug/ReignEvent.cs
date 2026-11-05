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
