using System;

namespace Chinese_Name.debug;

/// <summary>
/// 朝代名。宪法 10.8.7：朝代名 = 王室姓 ＋「氏」＋ 国号 ＋「国」，
/// 例：刘 ＋ 氏 ＋ 汉 ＋ 国 ＝「刘氏汉国」。
///
/// 三层不能混：
///   - 国号属国家，跨朝代沿用——「汉」历经刘氏汉国、李氏汉国仍是汉（10.8.8）；
///   - 朝代名随王室血脉变，一朝一名，只在模组 UI 与导出里显示；
///   - 国名是词库给的完整名，含王朝／帝国／王国等通名，**不改写**。
///
/// 所以本类只做一件拼装的事，且是唯一的拼装入口：UI、导出、史书都调它，
/// 不许各自拼字符串。它产出的名字不写回 kingdom.name。
///
/// 退化规则（10.8.7 与设计稿 §4.3）：
///   姓空、国号在 → 只回国号（旧档：不回填、不推断，裁决 9）；
///   姓在、国号空 → 「某氏」；
///   两者皆空     → 空串，由调用方退回国名或「国号失载」。
///
/// 姓＝该朝太祖的姓氏，开朝时写死进 DynastyRecord.houseSurname，此后不重算：
/// 族姓后来可能变，朝代名不许跟着变。
/// </summary>
internal static class DynastyName
{
    /// <summary>朝代名末尾的「国」。只此一处。</summary>
    internal const string StateSuffix = "国";

    /// <summary>姓与国号之间的「氏」。只此一处。</summary>
    internal const string HouseMark = "氏";

    /// <summary>
    /// 拼朝代名。姓与国号都按字面处理，不做族姓回填、不猜旧档。
    /// </summary>
    public static string Build(string pHouseSurname, string pRealm)
    {
        string surname = Trim(pHouseSurname);
        string realm = TrimRealmSuffix(Trim(pRealm));

        if (surname.Length == 0) return realm;
        if (realm.Length == 0) return surname + HouseMark;
        return surname + HouseMark + realm + StateSuffix;
    }

    /// <summary>去掉国号末尾已有的「国」，只防「汉国国」。国号本身就是通名时留空。</summary>
    private static string TrimRealmSuffix(string pRealm)
    {
        string realm = pRealm;
        while (realm.Length > StateSuffix.Length && realm.EndsWith(StateSuffix, StringComparison.Ordinal))
            realm = realm.Substring(0, realm.Length - StateSuffix.Length);
        if (realm == StateSuffix) return string.Empty;
        return realm;
    }

    private static string Trim(string pText)
    {
        return pText == null ? string.Empty : pText.Trim();
    }
}
