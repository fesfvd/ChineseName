#if !LEDGER_SIM
#if !CN_SHARE
using System;
using System.Collections.Generic;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    private sealed class PeerageAnnualAudit29
    {
        private static readonly IReadOnlyList<int> Steps = PeerageRules29.MilitaryMeritThresholds;
        private readonly Dictionary<string, int> _reasons = new();
        private readonly Dictionary<string, int> _scoreBands = new();
        private readonly Dictionary<string, int> _gaps = new();

        internal void Add(MeritCandidate person, int grade, bool empire, PeerageAnnualOutcome29 outcome)
        {
            Count(_reasons, outcome switch
            {
                PeerageAnnualOutcome29.Deceased => "deceased",
                PeerageAnnualOutcome29.Identity => "identity",
                PeerageAnnualOutcome29.MissingEvidence => "missing-evidence",
                PeerageAnnualOutcome29.OtherCourtTitle => "other-court-title",
                PeerageAnnualOutcome29.AlreadyGrantedThisYear => "already-granted-this-year",
                PeerageAnnualOutcome29.PromotionDisabled => "promotion-disabled",
                PeerageAnnualOutcome29.RoyalTrack => "royal-track",
                PeerageAnnualOutcome29.GradeCap => "grade-cap",
                PeerageAnnualOutcome29.SeatOrCourtLimit => "seat-or-court-limit",
                PeerageAnnualOutcome29.NoNewMerit => "no-new-merit",
                PeerageAnnualOutcome29.LowScore => "low-score",
                PeerageAnnualOutcome29.MeritAlreadyUsed => "merit-already-used",
                PeerageAnnualOutcome29.NoTitleName => "no-title-name",
                PeerageAnnualOutcome29.GrantRejected => "grant-rejected",
                PeerageAnnualOutcome29.Granted => "granted",
                _ => "unclassified"
            });

            double score = HonorRules29.CombatScore(person);
            string coverage = person.legacySnapshot ? "legacy-snapshot"
                : person.militaryCoverage == MeritCoverage.None ? "missing-evidence"
                : person.militaryCoverage == MeritCoverage.Partial ? "partial-evidence"
                : double.IsNaN(score) || double.IsInfinity(score) ? "invalid-score" : null;
            Count(_scoreBands, coverage ?? ScoreBand(score));
            if (grade < 0 || grade >= (empire ? PeerageRules29.Duke : PeerageRules29.Marquis))
                Count(_gaps, "not-applicable");
            else if (coverage != null)
                Count(_gaps, coverage);
            else
            {
                double gap = Steps[grade] - score;
                Count(_gaps, gap <= 0 ? "0" : gap <= 5 ? "(0,5]" : gap <= 15 ? "(5,15]"
                    : gap <= 30 ? "(15,30]" : ">30");
            }
        }

        private static string ScoreBand(double score)
        {
            if (score == 0) return "0";
            for (int i = 0; i < Steps.Count; i++)
                if (score < Steps[i]) return i == 0 ? FormattableString.Invariant($"(0,{Steps[i]})")
                    : FormattableString.Invariant($"[{Steps[i - 1]},{Steps[i]})");
            return FormattableString.Invariant($">={Steps[Steps.Count - 1]}");
        }

        private static void Count(Dictionary<string, int> counts, string key)
        {
            counts.TryGetValue(key, out int count);
            counts[key] = count + 1;
        }

        internal void Publish(LingyanGalleryReport report, int year, bool empire, int candidates) =>
            RuntimeAuditBridge.QueueEstate("peerage29-review", new
            {
                report.kingdomId, dynastyIndex = report.polityIndex, reviewYear = year, empire, candidates,
                reasons = _reasons, scoreBands = _scoreBands, gaps = _gaps, scoreThresholds = Steps
            });
    }
}
#endif
#endif
