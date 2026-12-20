using Chinese_Name.debug;
using Chinese_Name.constants;
using Chinese_Name.ui.kit;

namespace Chinese_Name.ui;

/// <summary>读取立族时保存的地点与缘由。</summary>
internal static class ClanFoundingUi
{
    internal static string CityText(ClanRecord record)
    {
        string name = record?.founderCityName;
        if (string.IsNullOrEmpty(name)) name = UiKit.Localize("cn_clan_index_unrecorded", "未载");
        return name;
    }

    internal static string Text(ClanRecord pRecord)
    {
        string cause = pRecord == null ? string.Empty : pRecord.foundingCause;
        switch (cause)
        {
            case ClanFoundingCauses.Autonomous:
                return UiKit.Localize("cn_clan_founding_autonomous", "自发立国");
            case ClanFoundingCauses.Usurpation:
                return UiKit.Localize("cn_clan_founding_usurpation", "篡位代立");
            case ClanFoundingCauses.Magistrate:
                return UiKit.Localize("cn_clan_founding_magistrate", "太守立族");
            case ClanFoundingCauses.MilitaryOfficer:
                return UiKit.Localize("cn_clan_founding_military_officer", "都尉立族");
            case ClanFoundingCauses.Uprising:
                return UiKit.Localize("cn_clan_founding_uprising", "起义立国");
            case ClanFoundingCauses.CleanseCourt:
                return UiKit.Localize("cn_clan_founding_cleanse_court", "清君侧");
            case ClanFoundingCauses.Subline:
                return UiKit.Localize("cn_clan_founding_subline", "分宗别子");
            default:
                return UiKit.Localize("cn_clan_index_unrecorded", "未载");
        }
    }
}
