using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>人物信息各自独立；工作、军职和武阶不能互相授予。</summary>
internal enum PersonIdentityAxis
{
    Occupation,
    CurrentWork,
    SocialEstate,
    ClanRole,
    Rulership,
    CivilOffice,
    MilitaryOffice,
    CivilRank,
    MilitaryRank,
    Peerage,
    Honorific,
    Bibliography
}

/// <summary>阶层分类的位置。授予、承袭和待遇由相应制度提供事实。</summary>
internal enum PersonSocialEstate
{
    Unspecified,
    ShuRen,
    Commoner,
    Meritorious,
    Noble,
    Royal,
    Imperial
}

internal static class PersonIdentityCore
{
    internal static PersonSocialEstate SocialEstate(bool royalHouse, bool empire, bool noble, bool decorated)
    {
        if (royalHouse) return empire ? PersonSocialEstate.Imperial : PersonSocialEstate.Royal;
        if (noble) return PersonSocialEstate.Noble;
        return decorated ? PersonSocialEstate.Meritorious : PersonSocialEstate.Unspecified;
    }
}

internal sealed class PersonIdentityEntry
{
    internal readonly PersonIdentityAxis Axis;
    internal readonly string Code;
    internal readonly string Text;
    internal readonly string Heading;
    internal readonly int Prominence;

    internal PersonIdentityEntry(PersonIdentityAxis pAxis, string pCode, string pText, int pProminence, string heading)
    {
        Axis = pAxis;
        Code = pCode;
        Text = pText;
        Heading = heading ?? pText;
        Prominence = pProminence;
    }
}

/// <summary>
/// 一次读取的人物事实；不持有游戏对象、不写档、不保留上一个人物的信息。
/// Prominence 仅决定顶部展示顺序，完整事实始终保留在各自信息轴。
/// </summary>
internal sealed class PersonIdentityProfile
{
    private readonly List<PersonIdentityEntry> _entries = new List<PersonIdentityEntry>();
    private string _armyCaptainTitle;

    internal long ActorId { get; }
    internal IReadOnlyList<PersonIdentityEntry> Entries => _entries;

    internal PersonIdentityProfile(long pActorId)
    {
        ActorId = pActorId;
    }

    internal void Add(PersonIdentityAxis pAxis, string pCode, string pText, int pProminence = 0, string heading = null)
    {
        if (string.IsNullOrEmpty(pCode) || string.IsNullOrWhiteSpace(pText)) return;
        foreach (PersonIdentityEntry entry in _entries)
            if (entry.Axis == pAxis && string.Equals(entry.Code, pCode, StringComparison.Ordinal)) return;
        _entries.Add(new PersonIdentityEntry(pAxis, pCode, pText, pProminence, heading));
    }

    internal void AddMilitaryOffice(string armyName, bool customName, string designation, string office, string captain)
    {
        Add(PersonIdentityAxis.MilitaryOffice, "captain", armyName + office, 300, office);
        if (customName) designation = armyName;
        else if (string.IsNullOrWhiteSpace(designation) && !string.IsNullOrWhiteSpace(armyName))
        {
            // 缺少独立番号时，从“国名-城名-军号”或单独的军号读取。
            int last = armyName.LastIndexOf('-');
            if (last > armyName.IndexOf('-')) designation = armyName.Substring(last + 1);
            else if (last < 0 && (armyName.EndsWith("军", StringComparison.Ordinal) || armyName.EndsWith("軍", StringComparison.Ordinal)))
                designation = armyName;
        }
        if (string.IsNullOrWhiteSpace(designation)) return;
        string name = designation.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ')
            .Replace('\u2028', ' ').Replace('\u2029', ' ').Trim();
        _armyCaptainTitle = name + captain;
    }

    internal string Join(PersonIdentityAxis pAxis)
    {
        List<string> parts = new List<string>();
        foreach (PersonIdentityEntry entry in _entries)
            if (entry.Axis == pAxis) parts.Add(entry.Text);
        return string.Join(" · ", parts);
    }

    internal string ComposeDisplayHeading()
    {
        PersonIdentityEntry ruler = Best(PersonIdentityAxis.Rulership);
        if (ruler != null) return ruler.Heading;

        PersonIdentityEntry honor = BestHonor();
        PersonIdentityEntry peerage = Best(PersonIdentityAxis.Peerage);
        if (honor != null && peerage != null) return honor.Heading + " · " + peerage.Heading;
        if (peerage != null && _armyCaptainTitle != null) return _armyCaptainTitle + " · " + peerage.Heading;

        PersonIdentityEntry office = Best(PersonIdentityAxis.MilitaryOffice) ?? Best(PersonIdentityAxis.CivilOffice);
        PersonIdentityEntry distinction = honor ?? peerage;
        if (office != null && distinction != null) return office.Heading + " · " + distinction.Heading;
        return (office ?? distinction ?? Best(PersonIdentityAxis.ClanRole))?.Heading ?? string.Empty;
    }

    private PersonIdentityEntry BestHonor() => Best(PersonIdentityAxis.Honorific) ??
        Better(Best(PersonIdentityAxis.CivilRank), Best(PersonIdentityAxis.MilitaryRank));

    internal string ComposeHeading(int pMaxEntries = 1)
    {
        if (pMaxEntries <= 0) return string.Empty;
        PersonIdentityEntry ruler = Best(PersonIdentityAxis.Rulership);
        if (ruler != null) return ruler.Text;

        PersonIdentityEntry honor = BestHonor();
        PersonIdentityEntry peerage = Best(PersonIdentityAxis.Peerage);
        if (honor != null || peerage != null)
        {
            if (honor != null && peerage != null && pMaxEntries > 1) return honor.Text + " · " + peerage.Text;
            return (honor ?? peerage).Text;
        }

        List<PersonIdentityEntry> titles = new List<PersonIdentityEntry>();
        foreach (PersonIdentityEntry entry in _entries)
        {
            if (entry.Prominence <= 0) continue;
            int index = 0;
            while (index < titles.Count && titles[index].Prominence >= entry.Prominence) index++;
            titles.Insert(index, entry);
        }
        int count = Math.Min(pMaxEntries, titles.Count);
        string[] parts = new string[count];
        for (int i = 0; i < count; i++) parts[i] = titles[i].Text;
        return string.Join(" · ", parts);
    }

    private PersonIdentityEntry Best(PersonIdentityAxis axis)
    {
        PersonIdentityEntry best = null;
        foreach (PersonIdentityEntry entry in _entries)
            if (entry.Axis == axis && entry.Prominence > 0) best = Better(best, entry);
        return best;
    }

    private static PersonIdentityEntry Better(PersonIdentityEntry left, PersonIdentityEntry right) =>
        left == null || right != null && right.Prominence > left.Prominence ? right : left;
}
