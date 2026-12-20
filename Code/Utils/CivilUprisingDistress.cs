namespace Chinese_Name.utils;

/// <summary>同一归属下的有据民怨，从每个实际观察年积累。</summary>
internal sealed class CivilUprisingDistress
{
    public long courtId;
    public int lastYear;
    public int years;
    public int firstPopulation;

    internal static CivilUprisingDistress Observe(CivilUprisingDistress prior, long court, int year,
        int? localLoyalty, int population, out bool ready)
    {
        ready = false;
        if (prior?.lastYear == year) return prior;
        if (localLoyalty is not < -20 || population < 0) return null;
        if (prior == null || prior.courtId != court || prior.lastYear != year - 1)
            prior = new CivilUprisingDistress { courtId = court, firstPopulation = population };
        prior.lastYear = year;
        prior.years++;
        ready = prior.years >= 5 && population < prior.firstPopulation;
        return prior;
    }
}
