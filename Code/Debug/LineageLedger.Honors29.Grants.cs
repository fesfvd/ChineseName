using System;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    private static readonly bool EarnedHonors29Enabled = true;
    private static readonly string[] CivilHonorNames29 = { "中散大夫", "太中大夫", "光禄大夫", "银青光禄大夫", "金紫光禄大夫" };
    private static readonly string[] MilitaryHonorNames29 = { "武骑尉", "云骑尉", "飞骑尉", "骁骑尉", "骑都尉", "上骑都尉",
        "轻车都尉", "上轻车都尉", "护军", "上护军", "柱国", "上柱国" };
    private static readonly string[] CivilGalleryNames29 = { "特进", "仪同三司", "开府仪同三司" };
    private static readonly string[] MilitaryGalleryNames29 = { "大将军", "大司马", "大司马大将军" };
    private static readonly string[] LateGeneralNames29 = { "车骑将军", "骠骑将军" };
    private static readonly string[] GeneralHonorNames29 = { "奋武将军", "扬武将军", "振武将军", "宣武将军", "奋威将军", "鹰扬将军", "龙骧将军", "折冲将军" };
    private static readonly string[] DefensiveGeneralNames29 = { "靖边将军", "安远将军", "昭武将军" };
    private static readonly string[] OffensiveGeneralNames29 = { "破虏将军", "威远将军", "建威将军" };
    private static readonly string[] SuppressionGeneralNames29 = { "荡寇将军", "讨逆将军", "建武将军" };
    private static readonly string[] DirectionalGeneralPrefixes29 = { "平", "安", "镇", "征" };
    private static readonly string[] SeniorGeneralNames29 = { "前将军", "后将军", "左将军", "右将军" };
    private static readonly string[] Directions29 = { "东", "南", "西", "北" };

    private static void GrantAnnualHonors29(LingyanGalleryReport report, int year)
    {
        if (!EarnedHonors29Enabled) return;
        (long originKingdom, int originDynasty) = HonorOrigin29(report.kingdomId, report.polityIndex);
        foreach (MeritCandidate candidate in report.merits.candidates)
        {
            if (candidate.deceased || candidate.lingyanEligibility != LingyanEligibility.Eligible) continue;
            Actor actor = World.world?.units?.get(candidate.actorId);
            if (actor?.data == null || !actor.isAlive()) continue;
            string role = RoleAtHonor29(actor, out MeritWing office);
            if (office == MeritWing.EastCivil)
                GrantEarnedHonor29(report, candidate, actor, originKingdom, originDynasty, year,
                    HonorKind29.Civil, HonorRules29.CivilGrade(candidate), HonorSource29.Annual, role);
            if (office != MeritWing.WestMilitary && HonorRules29.CombatScore(candidate) <= 0) continue;
            int grade = HonorRules29.MilitaryGrade(candidate);
            HonorEvent29 previous = PreviousHonor29(report, candidate.actorId,
                HonorKind29.Military, false, false);
            GrantEarnedHonor29(report, candidate, actor, originKingdom, originDynasty, year,
                HonorKind29.Military, grade, HonorSource29.Annual, role);
            if (previous?.grade != 12 || grade != 12 || previous.year >= year) continue;
            HonorEvent29 title = PreviousHonor29(report, candidate.actorId,
                HonorKind29.MilitaryTitle, false, false);
            HonorEvent29 last = title ?? previous;
            if (!HonorRules29.CanAdvanceMilitaryTitle(candidate, grade, title?.grade ?? 0,
                last.majorActions, last.combatScore) || last.year >= year) continue;
            GrantEarnedHonor29(report, candidate, actor, originKingdom, originDynasty, year,
                HonorKind29.MilitaryTitle, (title?.grade ?? 0) + 1, HonorSource29.Annual, role);
        }

        foreach (MeritCandidate candidate in report.merits.ranking)
        {
            if (candidate.galleryRank > 3) break;
            // 新观察到的死亡才走年度追赠；故阁与旧档往事从敕排或直接手授进入。
            if (candidate.deceased && (_lastAnnualHonor29Year < 0 || candidate.deathAffiliationUnknown
                || !InAnnualHonorWindow29(candidate.deathYear, year))) continue;
            GrantGalleryHonor29(report, candidate, originKingdom, originDynasty, year,
                candidate.decreed ? HonorSource29.GalleryDecree : HonorSource29.Annual);
        }
    }

    private static bool GrantGalleryHonor29(LingyanGalleryReport report, MeritCandidate candidate,
        long originKingdom, int originDynasty, int year, HonorSource29 source)
    {
        if (!EarnedHonors29Enabled || candidate == null) return false;
        if (!candidate.deceased && candidate.lingyanEligibility != LingyanEligibility.Eligible) return false;
        Actor actor = candidate.deceased ? null : World.world?.units?.get(candidate.actorId);
        return GrantEarnedHonor29(report, candidate, actor, originKingdom, originDynasty, year,
            HonorKind29.Gallery, HonorRules29.GalleryGrade(candidate), source, RoleAtHonor29(actor, out _));
    }

    private static bool GrantEarnedHonor29(LingyanGalleryReport report, MeritCandidate person, Actor actor,
        long originKingdom, int originDynasty, int year, HonorKind29 kind, int grade, HonorSource29 source, string role)
    {
        if (grade <= 0 || grade > HonorGradeLimit29(kind)) return false;
        HonorEvent29 previous = PreviousHonor29(report, person.actorId, kind, person.deceased,
            false, kind == HonorKind29.Gallery);
        if (previous != null && previous.grade >= grade) return false;
        MeritWing track = kind == HonorKind29.Civil ? MeritWing.EastCivil
            : kind == HonorKind29.Gallery ? person.earnedTrack29 : MeritWing.WestMilitary;
        HonorEvent29 item = CreateHonor29(report, person, actor, originKingdom, originDynasty, year, kind, grade,
            source, track, role, MeritReason29(report, person, track), previous);
        PublishHonor29(item);
        return true;
    }

    internal static bool ValidateHonorDecree29(long kingdomId, int dynastyIndex, long actorId,
        HonorKind29 kind, int grade, string reason, out string error)
        => PrepareHonorDecree29(kingdomId, dynastyIndex, actorId, kind, grade, reason, out _, out error);

    internal static bool TryGrantHonorDecree29(long kingdomId, int dynastyIndex, long actorId,
        HonorKind29 kind, int grade, string reason, out string error)
    {
        if (!PrepareHonorDecree29(kingdomId, dynastyIndex, actorId, kind, grade, reason, out HonorEvent29 item, out error))
            return false;
        PublishHonor29(item);
        RequestChronicleFlush();
        return true;
    }

    private static bool PrepareHonorDecree29(long kingdomId, int dynastyIndex, long actorId,
        HonorKind29 kind, int grade, string reason, out HonorEvent29 item, out string error)
    {
        item = null;
        error = "heavenly_pen_unavailable";
        if (!HeavenlyPenAvailable) return false;
        error = "cn_pen_honor_invalid";
        string note = reason?.Trim() ?? string.Empty;
        if (grade <= 0 || grade > HonorGradeLimit29(kind) || note.Length == 0 || note.Length > 120) return false;
        error = "heavenly_pen_target_changed";
        if (actorId < 0 || dynastyIndex <= 0 || TempleDynasty(kingdomId, dynastyIndex) == null) return false;
        LingyanGalleryReport report = LingyanGalleryReport.Build(kingdomId, dynastyIndex);
        MeritCandidate candidate = report.merits.candidates.Find(person => person.actorId == actorId);
        if (candidate == null || (!candidate.deceased && report.context != LingyanContext.Current)) return false;
        error = MeritHallCore.LingyanEligibilityError(candidate.lingyanEligibility);
        if (error.Length != 0) return false;
        Actor actor = candidate.deceased ? null : World.world?.units?.get(actorId);
        if (!candidate.deceased && (actor?.data == null || !actor.isAlive()))
        { error = "heavenly_pen_target_changed"; return false; }
        string role = RoleAtHonor29(actor, out MeritWing office);
        MeritWing track = kind == HonorKind29.Civil ? MeritWing.EastCivil
            : kind != HonorKind29.Gallery ? MeritWing.WestMilitary
            : candidate.earnedTrack29 != MeritWing.Auto ? candidate.earnedTrack29 : office;
        if (track == MeritWing.Auto) { error = "cn_pen_honor_track_unknown"; return false; }
        (long originKingdom, int originDynasty) = HonorOrigin29(kingdomId, dynastyIndex);
        if (kind == HonorKind29.MilitaryTitle && PreviousHonor29(report, actorId,
            HonorKind29.Military, candidate.deceased, false)?.grade != 12)
        { error = "cn_pen_honor_requires_top_military"; return false; }
        HonorEvent29 previous = PreviousHonor29(report, actorId, kind, candidate.deceased,
            kind == HonorKind29.Gallery);
        if (previous != null && previous.grade >= grade) { error = "cn_pen_honor_already_granted"; return false; }
        item = CreateHonor29(report, candidate, actor, originKingdom, originDynasty, Date.getCurrentYear(), kind, grade,
            HonorSource29.DirectDecree, track, role, note, previous);
        return true;
    }

    private static int HonorGradeLimit29(HonorKind29 kind) => kind switch
    {
        HonorKind29.Civil => CivilHonorNames29.Length,
        HonorKind29.Military => MilitaryHonorNames29.Length,
        HonorKind29.MilitaryTitle => LateGeneralNames29.Length,
        HonorKind29.Gallery => CivilGalleryNames29.Length,
        _ => 0
    };

    private static (long, int) HonorOrigin29(long kingdomId, int dynastyIndex)
        => TryReadRestorationRoot(kingdomId, dynastyIndex, out var root)
            ? (root.RootKingdomId, root.RootDynastyIndex) : (kingdomId, dynastyIndex);

    private static HonorEvent29 PreviousHonor29(LingyanGalleryReport report, long actorId,
        HonorKind29 kind, bool posthumous, bool directOnly, bool earnedOnly = false)
    {
        if (!_honors29ByActor.TryGetValue(actorId, out var history)) return null;
        HonorEvent29 best = null;
        foreach (HonorEvent29 item in history)
        {
            if (item.kind != kind || item.posthumous != posthumous || !report.honorStages29.Contains((item.kingdomId, item.dynastyIndex))
                || (directOnly && item.source != HonorSource29.DirectDecree)
                || (earnedOnly && item.source == HonorSource29.DirectDecree)) continue;
            if (best == null || item.grade > best.grade || (item.grade == best.grade && item.id > best.id)) best = item;
        }
        return best;
    }

    private static HonorEvent29 CreateHonor29(LingyanGalleryReport report, MeritCandidate person, Actor actor,
        long originKingdom, int originDynasty, int year, HonorKind29 kind, int grade, HonorSource29 source,
        MeritWing track, string role, string reason, HonorEvent29 previous)
    {
        string name = kind switch
        {
            HonorKind29.Civil => CivilHonorNames29[grade - 1],
            HonorKind29.Military => MilitaryHonorNames29[grade - 1],
            HonorKind29.MilitaryTitle => LateGeneralNames29[grade - 1],
            _ => (track == MeritWing.WestMilitary ? MilitaryGalleryNames29 : CivilGalleryNames29)[grade - 1]
        };
        return new HonorEvent29
        {
            actorId = person.actorId, actorName = person.actorName, clanId = actor?.clan?.data?.id ?? -1,
            kingdomId = report.kingdomId, dynastyIndex = report.polityIndex, originKingdomId = originKingdom,
            originDynastyIndex = originDynasty, year = year, kind = kind, grade = grade, source = source, track = track,
            previousGrade = previous?.grade ?? 0,
            galleryRank = person.galleryRank > 0 ? person.galleryRank : -1, posthumous = person.deceased,
            name = name, secondaryName = kind == HonorKind29.Military ? GeneralName29(report, person, grade, previous) : string.Empty,
            role = role, reason = reason, score = track == MeritWing.WestMilitary ? person.militaryScore : person.civilScore,
            combatScore = HonorRules29.CombatScore(person), majorActions = HonorRules29.MajorActions(person),
            meritKey = source == HonorSource29.DirectDecree ? string.Empty : MeritKey29(person, track, originKingdom, originDynasty)
        };
    }

    private static void PublishHonor29(HonorEvent29 item)
    {
        item.id = _nextHonor29Id;
        _nextHonor29Id = checked(_nextHonor29Id + 1);
        AppendHonor29(item);
        _historyRevision++;
#if !CN_SHARE && !LEDGER_SIM
        if (Chinese_Name.diagnostics.RuntimeAuditBridge.ObserveEstates)
            Chinese_Name.diagnostics.RuntimeAuditBridge.QueueEstate("honor29-granted", item.Copy());
#endif
    }

    private static void CaptureAnnualHonorObservation29(LingyanGalleryReport report)
    {
#if !CN_SHARE && !LEDGER_SIM
        if (!Chinese_Name.diagnostics.RuntimeAuditBridge.ObserveEstates) return;
        var civilGrades = new int[6];
        var militaryGrades = new int[13];
        var galleryGrades = new int[4];
        int noCivilEvidence = 0, noMilitaryEvidence = 0, zeroCivil = 0, zeroMilitary = 0;
        foreach (MeritCandidate person in report.merits.candidates)
        {
            if (person.civilCoverage != MeritCoverage.Complete) noCivilEvidence++;
            else if (person.civilScore == 0) zeroCivil++;
            if (person.militaryCoverage != MeritCoverage.Complete) noMilitaryEvidence++;
            else if (person.militaryScore == 0) zeroMilitary++;
            civilGrades[HonorRules29.CivilGrade(person)]++;
            militaryGrades[HonorRules29.MilitaryGrade(person)]++;
            if (person.galleryRank is >= 1 and <= 3) galleryGrades[HonorRules29.GalleryGrade(person)]++;
        }
        Chinese_Name.diagnostics.RuntimeAuditBridge.QueueEstate("honor29-annual", new
        {
            report.kingdomId, dynastyIndex = report.polityIndex, civilGrades, militaryGrades, galleryGrades,
            noCivilEvidence, noMilitaryEvidence, zeroCivil, zeroMilitary
        });
#endif
    }

    private static string RoleAtHonor29(Actor actor, out MeritWing office)
    {
        office = MeritWing.Auto;
        if (actor?.data == null || !actor.isAlive() || actor.kingdom?.king == actor) return string.Empty;
        City city = actor.city;
        if (city?.leader == actor && city.kingdom == actor.kingdom)
        {
            office = MeritWing.EastCivil;
            return city.name + (city.isCapitalCity() ? "京尹" : "太守");
        }
        if (actor.army?.getCaptain() != actor) return string.Empty;
        office = MeritWing.WestMilitary;
        return actor.army.data.name + (actor.army.getCity()?.isCapitalCity() == true ? "禁军都尉" : "都尉");
    }

    private static string MeritKey29(MeritCandidate person, MeritWing track, long kingdom, int dynasty)
    {
        string subject = FormattableString.Invariant($"{kingdom}/{dynasty}/{person.actorId}/{(int)track}");
        // 排位改变而实绩相同，沿用原凭据。封爵及氏族奖励可按此去重。
        if (track == MeritWing.EastCivil)
            return subject + FormattableString.Invariant($"/{person.civilPopN:R}/{person.civilMaterialG:R}/{person.regentCount}");
        if (HonorRules29.CombatScore(person) <= 0)
            return subject + FormattableString.Invariant($"/service/{person.militaryYears}");
        return subject + FormattableString.Invariant($"/{person.militarySiegeA:R}/{person.defensePoints29:R}/{person.strictKillsK}/{person.strictCaptainsJ}/{person.kingsSlain}");
    }

    private static string MeritReason29(LingyanGalleryReport report, MeritCandidate person, MeritWing track)
    {
        if (track == MeritWing.EastCivil)
            return FormattableString.Invariant($"治郡{person.civilYears}年，民户{person.civilPopN:0.##}、物资{person.civilMaterialG:0.##}、辅政{person.civilRegencyR:0.##}");
        MeritSiegeDetail siege = LatestSiege29(person);
        DefenseMerit29 defense = LatestDefense29(report.kingdomId, report.polityIndex, person.actorId);
        string place = defense != null && (siege == null || defense.year >= siege.year)
            ? (defense.kind switch
            {
                DefenseMeritKind29.Relief => "，解围于",
                DefenseMeritKind29.Recovery => "，收复",
                DefenseMeritKind29.Suppression => "，平叛于",
                _ => "，守御"
            }) + defense.cityName
            : siege == null ? string.Empty : "，参与攻取" + siege.cityName;
        return FormattableString.Invariant($"统军{person.militaryYears}年，斩敌军{person.strictKillsK}、敌将{person.strictCaptainsJ}、敌王{person.kingsSlain}，守御等军功{person.defensePoints29:0.##}{place}");
    }

    private static MeritSiegeDetail LatestSiege29(MeritCandidate person)
    {
        MeritSiegeDetail latest = null;
        foreach (MeritSiegeDetail siege in person.siegeDetails)
            if (latest == null || siege.year > latest.year || siege.year == latest.year && siege.share > latest.share)
                latest = siege;
        return latest;
    }

    private static string GeneralName29(LingyanGalleryReport report, MeritCandidate person, int grade, HonorEvent29 previous)
    {
        if (grade < 3) return string.Empty;
        if (grade == 3) return "裨将军";
        if (grade == 4) return "偏将军";
        if (grade == 6 && previous?.grade == 5 && !string.IsNullOrEmpty(previous.secondaryName)) return previous.secondaryName;
        if (grade == 12) return "卫将军";
        if (grade == 11) return PickGeneralName29(report.kingdomId, person.actorId, SeniorGeneralNames29);
        DefenseMerit29 action = LatestDefense29(report.kingdomId, report.polityIndex, person.actorId);
        MeritSiegeDetail siege = LatestSiege29(person);
        if (grade >= 7)
        {
            long cityId = action != null && (siege == null || action.year >= siege.year) ? action.cityId : siege?.cityId ?? -1;
            City city = cityId < 0 ? null : World.world?.cities?.get(cityId);
            WorldTile point = city?.getTile();
            WorldTile capital = LiveSiegeKingdom(report.kingdomId)?.capital?.getTile();
            if (point != null && capital != null && (point.x != capital.x || point.y != capital.y))
            {
                int dx = point.x - capital.x, dy = point.y - capital.y;
                string direction = Math.Abs(dx) >= Math.Abs(dy) ? Directions29[dx > 0 ? 0 : 2] : Directions29[dy > 0 ? 3 : 1];
                string name = DirectionalGeneralPrefixes29[grade - 7] + direction + "将军";
                if (!GeneralNameInUse29(report.kingdomId, person.actorId, name)) return name;
            }
            return PickGeneralName29(report.kingdomId, person.actorId, GeneralHonorNames29);
        }
        if (action?.kind == DefenseMeritKind29.Suppression)
            return PickGeneralName29(report.kingdomId, person.actorId, SuppressionGeneralNames29);
        if (action?.kind == DefenseMeritKind29.Defense || action?.kind == DefenseMeritKind29.Relief)
            return PickGeneralName29(report.kingdomId, person.actorId, DefensiveGeneralNames29);
        return PickGeneralName29(report.kingdomId, person.actorId, siege == null ? GeneralHonorNames29 : OffensiveGeneralNames29);
    }

    private static string PickGeneralName29(long kingdomId, long actorId, string[] names)
    {
        int start = (int)(actorId % names.Length);
        for (int offset = 0; offset < names.Length; offset++)
        {
            string name = names[(start + offset) % names.Length];
            if (!GeneralNameInUse29(kingdomId, actorId, name)) return name;
        }
        return names[start];
    }

    private static bool GeneralNameInUse29(long kingdomId, long actorId, string name)
    {
        if (!_generalNames29.TryGetValue((kingdomId, name), out var holders)) return false;
        foreach (long holder in holders)
        {
            if (holder == actorId) continue;
            Actor other = World.world?.units?.get(holder);
            if (other?.isAlive() == true && other.kingdom?.data?.id == kingdomId) return true;
        }
        return false;
    }
}
