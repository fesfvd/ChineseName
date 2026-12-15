using Chinese_Name.debug;
using Chinese_Name.ui;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal sealed class CourtPoliticalReview
{
    internal readonly ReignPrestige? Prestige;
    internal readonly LineageLedger.PrestigeEvidence Evidence;
    internal readonly DynastyPhaseState Dynasty;
    internal readonly int? ReignYears;
    internal readonly bool Immortal;
    internal string Phase => WorldBriefingWindow.DynastyPhaseLabel(Dynasty?.phase ?? DynastyPhaseCore.Unknown);

    internal CourtPoliticalReview(Kingdom kingdom, ReignRecord reign, int year)
    {
        if (reign == null) return;
        int years = RulerPrestigeCore.ReignYears(reign.year, year);
        if (years >= 0) ReignYears = years;
        Prestige = RulerPrestigeService.Details(kingdom);
        if (Prestige.HasValue)
        {
            Evidence = LineageLedger.ReadPrestigeEvidence(reign);
            Immortal = kingdom.king.hasTrait("immortal");
        }
        if (LineageLedger.TryGetDynastyPhase(kingdom.getID(), reign.dynastyIndex, out var record) &&
            record.evidenceVersion == DynastyPhaseCore.EvidenceVersion) Dynasty = DynastyPhaseSystem.Read(record);
    }
}
