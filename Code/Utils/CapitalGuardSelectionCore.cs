namespace Chinese_Name.utils;

internal static class CapitalGuardSelectionCore
{
    internal static int Compare(int firstLoyalty, float firstCommand, double? firstMerit, long firstId,
        int secondLoyalty, float secondCommand, double? secondMerit, long secondId, long incumbentId)
    {
        int order = CompareAbility(firstLoyalty, firstCommand, secondLoyalty, secondCommand);
        return order != 0 ? order : CompareTies(firstMerit, firstId, secondMerit, secondId, incumbentId);
    }

    internal static int CompareAbility(int firstLoyalty, float firstCommand, int secondLoyalty, float secondCommand)
    {
        int order = secondLoyalty.CompareTo(firstLoyalty);
        return order != 0 ? order : secondCommand.CompareTo(firstCommand);
    }

    internal static int CompareTies(double? firstMerit, long firstId, double? secondMerit, long secondId, long incumbentId)
    {
        // 缺载不是零军功，两边都有可比事实时才据军功换人。
        if (firstMerit.HasValue && secondMerit.HasValue)
        {
            int order = secondMerit.Value.CompareTo(firstMerit.Value);
            if (order != 0) return order;
        }
        if ((firstId == incumbentId) != (secondId == incumbentId)) return firstId == incumbentId ? -1 : 1;
        return firstId.CompareTo(secondId);
    }
}
