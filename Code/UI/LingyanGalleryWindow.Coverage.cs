using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.ui;

internal sealed partial class LingyanGalleryWindow
{
    private static string CoverageIssueText(MeritCoverageIssue issues)
    {
        if (issues == MeritCoverageIssue.None) issues = MeritCoverageIssue.LegacyUnknown;
        var reasons = new List<string>();
        if ((issues & MeritCoverageIssue.LegacyUnknown) != 0)
            reasons.Add(L("cn_merit_reason_legacy", "旧档采集健康或缺口原因未明"));
        if ((issues & MeritCoverageIssue.SamplingGap) != 0)
            reasons.Add(L("cn_merit_reason_gap", "采样间隔缺失"));
        if ((issues & MeritCoverageIssue.CollectionFailure) != 0)
            reasons.Add(L("cn_merit_reason_collection", "相关片段采集失败"));
        if ((issues & MeritCoverageIssue.ObservationUnknown) != 0)
            reasons.Add(L("cn_merit_reason_unknown", "采集归属或边界未能核验"));
        if ((issues & MeritCoverageIssue.BeforeTracking) != 0)
            reasons.Add(L("cn_merit_reason_before", "部分任期早于累计采集"));
        if ((issues & MeritCoverageIssue.StatisticsUnknown) != 0)
            reasons.Add(L("cn_merit_reason_stats", "任期战绩字段不全"));
        return string.Join("、", reasons);
    }

    private static string CandidateCoverageSummary(MeritCandidate candidate)
    {
        var tracks = new List<string>();
        if (candidate.civilCoverage == MeritCoverage.Partial)
            tracks.Add(L("cn_temple_seal_civil", "文") + "：" + CoverageIssueText(candidate.civilIssues));
        if (candidate.militaryCoverage == MeritCoverage.Partial)
            tracks.Add(L("cn_temple_seal_martial", "武") + "：" + CoverageIssueText(candidate.militaryIssues));
        return string.Join("；", tracks);
    }
}
