using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>v30：采集问题摘要。未知身份保留哨兵，不把一次异常猜给某位功臣；不保存逐帧栈。</summary>
internal sealed class MeritCollectionIssue
{
    public bool military;
    public long cityId = -1L, kingdomId = -1L, actorId = -1L, generalshipId = -1L;
    public int dynastyIndex = -1, firstYear = -1, lastYear = -1;
    public MeritCollectionPhase phase;
    public MeritCoverageIssue reason;
    public long count;
}

internal static partial class LineageLedger
{
    private static readonly List<MeritCollectionIssue> _meritCollectionIssues = new List<MeritCollectionIssue>();
    private static readonly Dictionary<string, MeritCollectionIssue> _meritIssueByKey = new Dictionary<string, MeritCollectionIssue>();
    private static readonly Dictionary<MeritCollectionPhase, long> _meritFailureLogCounts = new Dictionary<MeritCollectionPhase, long>();
    private static long _meritObservationEpoch;
    private static bool _meritCollectorReady;
    private static bool _generalshipCollectorReady;
    public static long MeritObservationEpoch { get { return _meritObservationEpoch; } }
    private static bool MilitaryMeritCollectorsReady { get { return _meritCollectorReady && _generalshipCollectorReady; } }

    public static void NotifyMeritCollectorReady() { _meritCollectorReady = true; }
    public static void NotifyGeneralshipCollectorReady() { _generalshipCollectorReady = true; }

    /// <summary>操作前冻结账本任期身份；异常分支不得再调用可能失效的原版 getter。</summary>
    public static long GetGeneralshipCollectionId(Army army = null, Actor actor = null)
    {
        GeneralshipRecord term;
        if (army != null && army.data != null && _activeGeneralshipByArmy.TryGetValue(army.data.id, out term)) return term.id;
        if (actor != null && actor.data != null && _activeGeneralshipByActor.TryGetValue(actor.data.id, out term)) return term.id;
        return -1L;
    }

    public static void RecordGeneralshipCollectionFailure(MeritCollectionPhase phase, Exception error,
        long generalshipId = -1L, Army army = null, Actor actor = null)
    {
        if (ReadOnly || !WorldReady) return;
        if (generalshipId < 0) generalshipId = GetGeneralshipCollectionId(army, actor);
        RecordMeritCollectionFailure(null, phase, error, actor == null ? null : actor.kingdom, actor, generalshipId);
    }

    private static string MeritIssueKey(MeritCollectionIssue issue)
    {
        return issue.military + "|" + issue.cityId + "|" + issue.kingdomId + "|" + issue.dynastyIndex
            + "|" + issue.actorId + "|" + issue.generalshipId + "|" + (int)issue.phase + "|" + (int)issue.reason;
    }

    private static void ResetMeritHealth()
    {
        _meritCollectionIssues.Clear(); _meritIssueByKey.Clear(); _meritFailureLogCounts.Clear();
        _meritObservationEpoch++;
    }

    private static void LoadMeritHealth(List<MeritCollectionIssue> issues)
    {
        if (issues == null) return;
        foreach (MeritCollectionIssue issue in issues)
        {
            if (issue == null || issue.reason == MeritCoverageIssue.None) continue;
            string key = MeritIssueKey(issue);
            if (_meritIssueByKey.ContainsKey(key)) continue;
            _meritCollectionIssues.Add(issue); _meritIssueByKey[key] = issue;
        }
    }

    public static List<MeritCollectionIssue> CopyMeritCollectionIssues()
    {
        var copy = new List<MeritCollectionIssue>(_meritCollectionIssues.Count);
        foreach (MeritCollectionIssue i in _meritCollectionIssues)
            copy.Add(new MeritCollectionIssue { military = i.military, cityId = i.cityId, kingdomId = i.kingdomId,
                dynastyIndex = i.dynastyIndex, actorId = i.actorId, generalshipId = i.generalshipId,
                firstYear = i.firstYear, lastYear = i.lastYear, phase = i.phase, reason = i.reason, count = i.count });
        return copy;
    }

    private static void AddMeritIssue(bool military, long cityId, long kingdomId, int dynastyIndex,
        long actorId, long termId, MeritCollectionPhase phase, MeritCoverageIssue reason, int year)
    {
        var candidate = new MeritCollectionIssue { military = military, cityId = cityId, kingdomId = kingdomId,
            dynastyIndex = dynastyIndex, actorId = actorId, generalshipId = termId, phase = phase, reason = reason,
            firstYear = year, lastYear = year, count = 1 };
        string key = MeritIssueKey(candidate);
        MeritCollectionIssue issue;
        if (_meritIssueByKey.TryGetValue(key, out issue))
        {
            if (issue.count < long.MaxValue) issue.count++;
            if (issue.firstYear <= 0 || (year > 0 && year < issue.firstYear)) issue.firstYear = year;
            if (year > issue.lastYear) issue.lastYear = year;
        }
        else { _meritIssueByKey[key] = candidate; _meritCollectionIssues.Add(candidate); }
        _historyRevision++;
    }

    private static void AddSiegeTermIssue(SiegeTermShare term, long cityId, MeritCollectionPhase phase, MeritCoverageIssue reason, int year)
    {
        AddMeritIssue(true, cityId, term.kingdomId, term.dynastyIndex, term.actorId, term.generalshipId, phase, reason, year);
    }

    /// <summary>挂接失败进入覆盖证据；同阶段只首次写栈，其后2的幂次写计数摘要。Reset切断世界关联。</summary>
    public static void RecordMeritCollectionFailure(City city, MeritCollectionPhase phase, Exception error,
        Kingdom attacker = null, Actor actor = null, long generalshipId = -1L)
    {
        if (ReadOnly || !WorldReady) return;
        int year = Date.getCurrentYear();
        long cityId = city != null && city.data != null ? city.data.id : -1L;
        bool military = phase >= MeritCollectionPhase.PresenceReset;
        if (military)
        {
            ActiveSiegeEpisode episode;
            bool identified = false;
            var terms = new HashSet<long>();
            var unknownKingdoms = new HashSet<long>();
            GeneralshipRecord frozenTerm;
            if (generalshipId >= 0 && _generalshipsById.TryGetValue(generalshipId, out frozenTerm))
            {
                AddMeritIssue(true, frozenTerm.cityId, frozenTerm.kingdomId, frozenTerm.dynastyIndex,
                    frozenTerm.actorId, frozenTerm.id, phase, MeritCoverageIssue.CollectionFailure, year);
                terms.Add(frozenTerm.id);
                identified = true;
            }
            if (_activeSieges.TryGetValue(cityId, out episode))
            {
                episode.failed = true;
                foreach (SiegeTermShare term in episode.termMeta.Values)
                    if (terms.Add(term.generalshipId)) { AddSiegeTermIssue(term, cityId, phase, MeritCoverageIssue.CollectionFailure, year); identified = true; }
                foreach (SiegePresenceSample sample in episode.tickPresence.Values)
                {
                    GeneralshipRecord term;
                    if (sample.generalshipId >= 0 && _generalshipsById.TryGetValue(sample.generalshipId, out term))
                    {
                        if (terms.Add(term.id))
                            AddMeritIssue(true, cityId, term.kingdomId, term.dynastyIndex, term.actorId, term.id, phase, MeritCoverageIssue.CollectionFailure, year);
                        identified = true;
                    }
                    else unknownKingdoms.Add(sample.kingdomId);
                }
            }
            GeneralshipRecord actorTerm;
            if (actor != null && actor.data != null && _activeGeneralshipByActor.TryGetValue(actor.data.id, out actorTerm) && terms.Add(actorTerm.id))
            {
                AddMeritIssue(true, cityId, actorTerm.kingdomId, actorTerm.dynastyIndex, actorTerm.actorId, actorTerm.id, phase, MeritCoverageIssue.CollectionFailure, year);
                identified = true;
            }
            if (!identified)
            {
                long kid = attacker != null && attacker.data != null ? attacker.data.id : episode == null ? -1 : episode.attackerId;
                unknownKingdoms.Add(kid);
            }
            foreach (long kid in unknownKingdoms)
            {
                CountryRecord country;
                DynastyRecord dynasty = kid >= 0 && TryGetCountry(kid, out country) ? country.Current() : null;
                AddMeritIssue(true, cityId, kid, dynasty == null ? -1 : dynasty.index, -1, -1, phase, MeritCoverageIssue.ObservationUnknown, year);
            }
        }
        else
        {
            CityMeritState state;
            if (_cityMeritById.TryGetValue(cityId, out state))
                AddMeritIssue(false, cityId, state.lastKingdomId, state.lastDynastyIndex, state.lastGovernorId, -1, phase, MeritCoverageIssue.CollectionFailure, year);
            else
                AddMeritIssue(false, cityId, -1, -1, -1, -1, phase, MeritCoverageIssue.ObservationUnknown, year);
        }
        long count; _meritFailureLogCounts.TryGetValue(phase, out count);
        if (count < long.MaxValue) count++;
        _meritFailureLogCounts[phase] = count;
        if (count != 1 && (count & (count - 1)) != 0) return;
        string context = "[CN_MeritCollection] phase=" + phase + " failures=" + count + " epoch=" + _meritObservationEpoch
            + " year=" + year + " city=" + cityId;
        string detail = count == 1 ? (error == null ? "Unknown exception" : error.ToString())
            : (error == null ? "Unknown exception" : error.GetType().FullName);
        if (detail.Length > 6000) detail = detail.Substring(0, 6000) + " [truncated]";
        ModClass.LogWarning(MeritFailureTitle(phase) + "：" + context + " " + detail);
    }

    private static string MeritFailureTitle(MeritCollectionPhase phase)
    {
        switch (phase)
        {
            case MeritCollectionPhase.WarBoundary: return "战和边界治绩快照失败";
            case MeritCollectionPhase.DynastyBoundary: return "改朝边界治绩快照失败";
            case MeritCollectionPhase.AnnualCity: return "年度城市治绩观察异常";
            case MeritCollectionPhase.LeaderBefore: return "城主换任前治绩快照失败";
            case MeritCollectionPhase.LeaderAfter: return "城主换任后治绩基线失败";
            case MeritCollectionPhase.RemovalBefore: return "城主离任前治绩快照失败";
            case MeritCollectionPhase.RemovalAfter: return "城主离任后治绩基线失败";
            case MeritCollectionPhase.TransferBefore: return "城市易手前治绩快照失败";
            case MeritCollectionPhase.TransferAfter: return "城市易手后治绩基线失败";
            case MeritCollectionPhase.CityRemoval: return "毁城治绩快照失败";
            case MeritCollectionPhase.PresenceReset: return "攻城在场清理失败";
            case MeritCollectionPhase.SiegePresence: return "攻城在场采集失败";
            case MeritCollectionPhase.SiegeProgress: return "攻城推进权重采集失败";
            case MeritCollectionPhase.SiegeCommit: return "攻城提交前置失败";
            case MeritCollectionPhase.SiegeSettlement: return "攻城份额结算失败";
            case MeritCollectionPhase.GeneralshipStart: return "将领起任采集失败";
            case MeritCollectionPhase.GeneralshipEnd: return "将领离任采集失败";
            case MeritCollectionPhase.GeneralshipDisband: return "军团裁撤采集失败";
            case MeritCollectionPhase.GeneralshipKill: return "将领军功采集失败";
            case MeritCollectionPhase.GeneralshipAllegiance: return "将领换国分任采集失败";
            default: return "攻城取消清理失败";
        }
    }
}
