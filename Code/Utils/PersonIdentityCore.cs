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
    Honorific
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

internal sealed class PersonIdentityEntry
{
    internal readonly PersonIdentityAxis Axis;
    internal readonly string Code;
    internal readonly string Text;
    internal readonly int Prominence;

    internal PersonIdentityEntry(PersonIdentityAxis pAxis, string pCode, string pText, int pProminence)
    {
        Axis = pAxis;
        Code = pCode;
        Text = pText;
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

    internal long ActorId { get; }
    internal IReadOnlyList<PersonIdentityEntry> Entries => _entries;

    internal PersonIdentityProfile(long pActorId)
    {
        ActorId = pActorId;
    }

    internal void Add(PersonIdentityAxis pAxis, string pCode, string pText, int pProminence = 0)
    {
        if (string.IsNullOrEmpty(pCode) || string.IsNullOrWhiteSpace(pText)) return;
        foreach (PersonIdentityEntry entry in _entries)
            if (entry.Axis == pAxis && string.Equals(entry.Code, pCode, StringComparison.Ordinal)) return;
        _entries.Add(new PersonIdentityEntry(pAxis, pCode, pText, pProminence));
    }

    internal string Join(PersonIdentityAxis pAxis)
    {
        List<string> parts = new List<string>();
        foreach (PersonIdentityEntry entry in _entries)
            if (entry.Axis == pAxis) parts.Add(entry.Text);
        return string.Join(" · ", parts);
    }

    internal string ComposeHeading(int pMaxEntries = 1)
    {
        if (pMaxEntries <= 0) return string.Empty;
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
}
