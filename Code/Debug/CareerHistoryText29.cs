using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>人物履历、族史、列传与凌烟阁共用的史实措辞。</summary>
internal static class CareerHistoryText29
{
    internal static readonly bool ShowPeerages = true;

    internal static string PerpetualPeerageLabel => L("peerage_perpetual", "与国同休");

    internal static string PeerageWithStatus(PeerageEvent29 item)
    {
        string title = PeerageTitle(item.stem, item.grade);
        return item.perpetual ? title + " · " + PerpetualPeerageLabel : title;
    }

    internal static string PeerageGrade(int grade) => grade switch
    {
        PeerageRules29.Baron => L("peerage_baron", "男"),
        PeerageRules29.Viscount => L("peerage_viscount", "子"),
        PeerageRules29.Count => L("peerage_count", "伯"),
        PeerageRules29.Marquis => L("peerage_marquis", "侯"),
        PeerageRules29.Duke => L("peerage_duke", "国公"),
        PeerageRules29.Prince => L("peerage_prince", "郡王"),
        PeerageRules29.ImperialPrince => L("peerage_imperial_prince", "亲王"),
        _ => string.Empty
    };

    internal static string PeerageTitle(string stem, int grade)
    {
        string suffix = PeerageGrade(grade);
        if (suffix.Length == 0) return string.Empty;
        if (grade == PeerageRules29.ImperialPrince && !string.IsNullOrWhiteSpace(stem))
            suffix = L("peerage_king_suffix", "王");
        return stem + suffix;
    }

    // 爵系的承袭事件也索引到前任。谱面只取本人实授，身后荣典另列在悬停详情。
    internal static string LineageTitles(long actorId, bool deceased, IReadOnlyList<HonorEvent29> honors,
        PeerageEvent29 current, IReadOnlyList<PeerageEvent29> history, List<string> details)
    {
        string honor = string.Empty;
        if (honors.Count > 0)
        {
            AddHonor(HighestLivingHonor(honors, HonorKind29.Gallery));
            AddHonor(HighestLivingHonor(honors, HonorKind29.Military));
            AddHonor(HighestLivingHonor(honors, HonorKind29.MilitaryTitle));
            AddHonor(HighestLivingHonor(honors, HonorKind29.Civil));
        }

        PeerageEvent29 held = current;
        if (deceased && held == null)
        {
            for (int i = history.Count - 1; i >= 0; i--)
            {
                PeerageEvent29 item = history[i];
                if (item.actorId != actorId) continue;
                if (item.kind == PeerageKinds29.Strip || item.kind == PeerageKinds29.CrownPrince ||
                    item.kind == PeerageKinds29.CrownRevoked || item.kind == PeerageKinds29.Suspended)
                {
                    details.Add(Dated(item.year, Peerage(item, false, brief: true)));
                    break;
                }
                if (!LineageLedger.HoldsPeerage29(item.kind)) continue;
                held = item;
                break;
            }
        }
        string title = held == null ? string.Empty : PeerageTitle(held.stem, held.grade);
        if (held != null)
        {
            string full = PeerageWithStatus(held);
            if (held.grade == PeerageRules29.ImperialPrince && !string.IsNullOrWhiteSpace(held.stem))
                full += "（" + PeerageGrade(held.grade) + "）";
            details.Add(full);
        }
        if (deceased)
        {
            foreach (HonorEvent29 item in honors)
                if (item.posthumous) details.Add(Dated(item.year, Honor(item, false, brief: true)));
            foreach (PeerageEvent29 item in history)
                if (item.actorId == actorId && item.kind == PeerageKinds29.Posthumous)
                    details.Add(Dated(item.year, Peerage(item, false, brief: true)));
        }
        return honor.Length == 0 ? title : title.Length == 0 ? honor : honor + " · " + title;

        void AddHonor(HonorEvent29 item)
        {
            if (item == null) return;
            if (honor.Length == 0) honor = Title(item.name);
            string full = HonorName(item);
            if (!details.Contains(full)) details.Add(full);
        }
    }

    // 以这次阅读实际出现的上一条功据为准。换人或换朝后重新交代任职和战绩。
    internal sealed class AwardSeries
    {
        private (long actor, long kingdom, int dynasty) _subject;
        private string _role;
        private string[] _military;
        private string[] _civil;

        internal void Select(long actor, long kingdom, int dynasty)
        {
            if (actor >= 0 && _subject == (actor, kingdom, dynasty)) return;
            _subject = (actor, kingdom, dynasty);
            _role = null;
            _military = _civil = null;
        }

        internal string Role(string role)
        {
            if (_role == role) return string.Empty;
            _role = role;
            return string.IsNullOrWhiteSpace(role) ? string.Empty : Format("role", "时任{0}。", role);
        }

        // MeritReason29 将当时的累计数写成史文。只拆已知自动格式，敕令原话另行保留。
        internal string Merit(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason)) return string.Empty;
            bool military = reason.StartsWith("统军", StringComparison.Ordinal);
            if (!military && !reason.StartsWith("治郡", StringComparison.Ordinal)) return reason;
            string[] parts = reason.Split(new[] { '，', '、' }, military ? 6 : 4);
            if (parts.Length < (military ? 5 : 4)) return reason;
            string[] previous = military ? _military : _civil;
            if (military) _military = parts;
            else _civil = parts;

            var changes = new List<string>();
            for (int i = 1; i < parts.Length; i++)
            {
                string fact = parts[i];
                if (previous != null && i < previous.Length && previous[i] == fact) continue;
                if (fact == "斩敌军0" || fact == "敌将0" || fact == "敌王0" || fact == "守御等军功0" ||
                    fact == "民户0" || fact == "物资0" || fact == "辅政0") continue;
                if (military && (i == 2 || i == 3)) fact = Format("slew", "斩{0}", fact);
                if (previous != null && i < 5) fact = Format("cumulative", "累计{0}", fact);
                changes.Add(fact);
            }
            if (previous == null || changes.Count == 0 && previous[0] != parts[0]) changes.Insert(0, parts[0]);
            return string.Join("，", changes);
        }
    }

    internal static string Peerage(PeerageEvent29 item, bool includeActor, AwardSeries series = null, bool brief = false)
    {
        string title = PeerageTitle(item.stem, item.grade);
        string former = PeerageTitle(item.stem, item.previousGrade);
        string award = item.kind switch
        {
            PeerageKinds29.Grant => Format("peerage_grant", "始封{0}。", title),
            PeerageKinds29.Promote => Format("peerage_promote", "由{0}晋封{1}。", former, title),
            PeerageKinds29.Posthumous => Format("peerage_posthumous", "追封{0}。", title),
            PeerageKinds29.Restore => Format("peerage_restore", "复封{0}。", title),
            PeerageKinds29.Perpetual => Format("peerage_perpetual_granted", "获赐与国同休，{0}一爵原等单传。", title),
            PeerageKinds29.RevokePerpetual => Format("peerage_perpetual_revoked", "所受与国同休特授被收回。仍为{0}，下次承袭依例降等。", title),
            PeerageKinds29.Strip => Format("peerage_stripped", "被削{0}，爵系至此终止。", former),
            PeerageKinds29.Inherit when item.grade < item.previousGrade =>
                Format("peerage_inherit_lower", "承袭{0}，依例降一等为{1}。", former, title),
            PeerageKinds29.Inherit when item.perpetual =>
                Format("peerage_inherit_perpetual", "依与国同休之授，原等承袭{0}。", title),
            PeerageKinds29.Inherit => Format("peerage_inherit", "原等承袭{0}。", title),
            PeerageKinds29.Pending => Format("peerage_pending", "{0}继嗣待考。", former),
            PeerageKinds29.Extinct => Format("peerage_extinct", "{0}至此除爵。", former),
            PeerageKinds29.Suspended => Format("peerage_suspended", "{0}停传。", former),
            PeerageKinds29.CrownPrince => Format("peerage_crown", "正式立储，{0}停传。", former),
            PeerageKinds29.CrownRevoked => Format("peerage_crown_revoked", "废储，原{0}入履历。", former),
            _ => string.Empty
        };
        if (award.Length == 0) return string.Empty;
        string actor = string.IsNullOrWhiteSpace(item.actorName) ? L("peerage_unknown_actor", "姓名失载") : item.actorName;
        string text = includeActor ? actor + award : award;
        if (item.perpetual && (item.kind == PeerageKinds29.Grant || item.kind == PeerageKinds29.Promote ||
            item.kind == PeerageKinds29.Restore))
            text += L("peerage_perpetual_attached", "爵系与国同休，原等单传。");
        if (brief) return text;
        if (item.previousActorId >= 0 && item.previousActorId != item.actorId && !string.IsNullOrWhiteSpace(item.previousActorName))
            text += Format("peerage_predecessor", "前任为{0}。", item.previousActorName);
        string source = item.source switch
        {
            "AnnualMerit" => L("peerage_source_AnnualMerit", "本朝实绩"),
            "WarKill" => L("peerage_source_WarKill", "亲斩战功"),
            "DirectDecree" => L("peerage_source_DirectDecree", "天命之笔敕令"),
            PeerageSources29.AutomaticRoyal => L("peerage_source_AutomaticRoyal", "帝朝封授皇子"),
            _ => string.Empty
        };
        if (source.Length > 0 && (item.source == "DirectDecree" || string.IsNullOrWhiteSpace(item.reason)))
            text += Format("peerage_grounds", "据{0}。", source);
        string stemSource = L("peerage_stem_" + item.stemSource, string.Empty);
        if (stemSource.Length > 0 && (item.kind == PeerageKinds29.Grant || item.kind == PeerageKinds29.Posthumous))
            text += Format("peerage_name_origin", "封号取自{0}。", stemSource);
        string reason = item.source == "Lifecycle" ? LifecycleReason(item.reason) : item.reason;
        series?.Select(item.actorId, item.kingdomId, item.dynastyIndex);
        if (series != null && item.source == "AnnualMerit") reason = series.Merit(reason);
        if (!string.IsNullOrWhiteSpace(reason))
        {
            if (item.source != "DirectDecree" && item.source != "AnnualMerit") reason = L("peerage_reason_" + reason, reason);
            text += Format("reason", "事由：{0}。", reason.TrimEnd('。', '！', '？', '.'));
        }
        return text;
    }

    private static string LifecycleReason(string reason) => reason switch
    {
        "DynastyEnded" => L("peerage_reason_DynastyEnded", "原朝已终"),
        CountryEndKind.DynastyFall => L("peerage_reason_DynastyFall", "异姓改朝"),
        CountryEndKind.Removed => L("peerage_reason_Removed", "原国已亡"),
        CountryEndKind.Usurped => L("peerage_reason_Usurped", "原朝遭篡"),
        "LowestGrade" => L("peerage_reason_LowestGrade", "男爵身故"),
        "NoEligibleHeir" => L("peerage_reason_NoEligibleHeir", "本支确无合资格继嗣"),
        "GenealogyUncertain" => L("peerage_reason_GenealogyUncertain", "继嗣谱证未全"),
        _ => string.Empty
    };

    internal static string Book(BookRecord29 book, bool includeAuthor, bool brief = false)
    {
        string title = string.IsNullOrWhiteSpace(book.title) ? L("untitled", "题名失载") : book.title;
        string author = string.IsNullOrWhiteSpace(book.authorName) ? L("unknown_author", "作者失载") : book.authorName;
        string text = includeAuthor ? Format("authored_by", "{0}著《{1}》。", author, title) : Format("authored", "著《{0}》。", title);
        if (book.legacy) text += L("observed_book", "旧藏见载。");
        if (brief) return text;
        int readers = book.readerIds?.Count ?? 0;
        if (book.readCount > 0)
            text += readers > 0 ? Format("circulation", "有据读者{0}人，读毕{1}次。", readers, book.readCount)
                : Format("read_count", "有据读毕{0}次。", book.readCount);
        if (book.destroyed)
            text += book.destroyedYear >= 0 ? Format("book_lost_year", "世元{0}年毁失。", book.destroyedYear)
                : L("book_lost", "后毁失。");
        return text;
    }

    internal static string Honor(HonorEvent29 honor, bool includeActor, bool brief = false, AwardSeries series = null)
    {
        string title = HonorName(honor);
        if (title.Length == 0) return string.Empty;
        string award = honor.source == HonorSource29.DirectDecree
            ? honor.posthumous ? Format("decreed_posthumous", "奉敕追赠{0}。", title) : Format("decreed", "敕授{0}。", title)
            : honor.posthumous ? Format("posthumous", "追赠{0}。", title)
            : honor.previousGrade > 0 && honor.grade > honor.previousGrade ? Format("promoted", "晋授{0}。", title)
            : Format("awarded", "授{0}。", title);
        string text = includeActor && !string.IsNullOrWhiteSpace(honor.actorName) ? honor.actorName + award : award;
        if (honor.kind == HonorKind29.Gallery && honor.galleryRank > 0 && honor.source != HonorSource29.DirectDecree)
            text += honor.source == HonorSource29.GalleryDecree
                ? Format("decreed_seat", "敕排第{0}席后核功。", honor.galleryRank)
                : Format("award_seat", "授荣时列凌烟阁第{0}席。", honor.galleryRank);
        if (brief) return text;
        series ??= new AwardSeries();
        series.Select(honor.actorId, honor.kingdomId, honor.dynastyIndex);
        text += series.Role(honor.role);
        string reason = honor.source == HonorSource29.DirectDecree ? honor.reason : series.Merit(honor.reason);
        if (!string.IsNullOrWhiteSpace(reason))
            text += Format("reason", "事由：{0}。", reason.TrimEnd('。', '！', '？', '.'));
        return text;
    }

    internal static string HonorName(HonorEvent29 honor)
    {
        string name = Title(honor.name);
        string secondary = Title(honor.secondaryName);
        return secondary.Length == 0 ? name : name.Length == 0 ? secondary : name + " · " + secondary;
    }

    internal static string Title(string name) => string.IsNullOrWhiteSpace(name) ? string.Empty
        : L("title_" + name, name);

    internal static string Dated(int year, string text) => string.IsNullOrEmpty(text) ? string.Empty
        : year < 0 ? text : Format("dated", "世元{0}年，{1}", year, text);

    internal static string AdoptionName(long id, Func<long, string> nameOf)
    {
        string name = id > 0 ? nameOf(id) : null;
        return string.IsNullOrWhiteSpace(name) ? L("adoption_unknown", "未载") : name;
    }

    // 承嗣事实没有朝次归属，列传和族史都按立嗣原年记事。
    internal static string Adoption(HouseAdoptionRecord item, Func<long, string> nameOf)
    {
        string child = AdoptionName(item.childId, nameOf);
        string parents = item.fatherId <= 0 ? AdoptionName(item.motherId, nameOf)
            : item.motherId <= 0 ? AdoptionName(item.fatherId, nameOf)
            : Format("adoption_pair", "{0}与{1}", AdoptionName(item.fatherId, nameOf), AdoptionName(item.motherId, nameOf));
        return item.cause switch
        {
            "Living" => Format("adoption_living", "{0}立{1}为嗣。", parents, child),
            "Death" => Format("adoption_death", "{1}于丧事中入嗣{0}一房。", parents, child),
            "RestoreHouse" => Format("adoption_restore", "{1}入嗣{0}一房，续其宗祧。", parents, child),
            _ => Format("adoption_other", "{1}入嗣{0}一房。", parents, child)
        };
    }

    // 先筛选、排序，再成文，保证同一战绩在同年授勋、封爵时只写一次。
    internal static IEnumerable<string> CareerLines(long actorId, IReadOnlyList<HonorEvent29> honors,
        IReadOnlyList<PeerageEvent29> peerages, Func<long, int, int, bool> inScope, IReadOnlyList<BookRecord29> books = null)
    {
        var series = new AwardSeries();
        var facts = new List<(int year, int kind, long id, Func<string> render)>();
        foreach (BookRecord29 book in books ?? Array.Empty<BookRecord29>())
            if (inScope(book.kingdomId, book.writtenYear, -1))
                facts.Add((book.writtenYear, 0, book.bookId, () => Book(book, false)));
        foreach (HonorEvent29 honor in honors ?? Array.Empty<HonorEvent29>())
            if (inScope(honor.kingdomId, honor.year, honor.dynastyIndex))
                facts.Add((honor.year, 1, honor.id, () => Honor(honor, false, series: series)));
        foreach (PeerageEvent29 peerage in peerages ?? Array.Empty<PeerageEvent29>())
            if (inScope(peerage.kingdomId, peerage.year, peerage.dynastyIndex))
                facts.Add((peerage.year, 2, peerage.id, () => Peerage(peerage, peerage.actorId != actorId, series)));
        facts.Sort((left, right) => (left.year < 0 ? int.MaxValue : left.year, left.kind, left.id)
            .CompareTo((right.year < 0 ? int.MaxValue : right.year, right.kind, right.id)));
        foreach (var fact in facts)
        {
            string line = fact.render();
            if (line.Length > 0) yield return Dated(fact.year, line);
        }
    }

    internal static HonorEvent29 HighestLivingHonor(IReadOnlyList<HonorEvent29> honors, HonorKind29 kind,
        MeritWing track = MeritWing.Auto)
    {
        HonorEvent29 best = null;
        foreach (HonorEvent29 honor in honors)
            if (!honor.posthumous && honor.kind == kind && !string.IsNullOrWhiteSpace(honor.name)
                && (track == MeritWing.Auto || honor.track == track)
                && (best == null || honor.grade > best.grade || honor.grade == best.grade && honor.id > best.id))
                best = honor;
        return best;
    }

    internal static string Format(string key, string fallback, params object[] values) => string.Format(L(key, fallback), values);

    internal static string L(string key, string fallback) => TryLocale(key, out string text) ? text : fallback;

    private static bool TryLocale(string key, out string text)
    {
#if !LEDGER_SIM
        string locale = "cn_career29_" + key;
        if (LocalizedTextManager.stringExists(locale))
        {
            text = LocalizedTextManager.getText(locale);
            return !string.IsNullOrEmpty(text);
        }
#endif
        text = string.Empty;
        return false;
    }
}
